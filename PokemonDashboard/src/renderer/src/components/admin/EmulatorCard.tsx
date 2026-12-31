import React, { useEffect, useState } from 'react'
import type { Dispatch } from 'react'
import type { Anchor, BotMilestones, EventArgumentOptions, LocationOption, PartySlotInfo, PhoneStonesEstimate, PickerMilestone } from '../../types/api'
import { useAppContext } from '../../context/AppContext'
import { getCenterWarning, getPhoneStonesEstimate } from '../../services/apiClient'
import { estimateText, requiredParamsFilled, ROD_ENCOUNTER_TYPES, stonesAsked } from './actionSchema'
import { ActionParamFields } from './ActionParamFields'
import type { BotPositionsAction } from './botPositions'
import { anchorHunt, staticEncounterLine } from './MilestoneAnchorSection'

// The Wild Encounter form's anchor line. At a headbutt location it names the file's tree chosen in the Milestone Editor, or
// says the bot headbutts the tree it faces (E-13); a chosen tree with no stand any more has no anchor.
export function anchorLine(m: PickerMilestone): string {
  const tile = m.anchor && `map ${m.anchor.map} (${m.anchor.x}, ${m.anchor.y})`
  if (m.modality === 'Headbutt') {
    if (m.tree == null) return 'No tree chosen: headbutts the tree the bot is facing'
    return tile
      ? `Anchor: ${tile}, headbutt, tree ${m.tree + 1}, chosen for this file`
      : `Tree ${m.tree + 1} chosen for this file has no stand; choose a tree again in the Milestone Editor.`
  }
  const fishing = m.huntable && m.modality ? ROD_ENCOUNTER_TYPES[m.modality] : undefined
  if (fishing && !tile) return 'No fishing spot: Run is refused until one is set in the Milestone Editor.'
  return m.anchor
    ? `Anchor: ${tile}, ${anchorHunt(m.anchor, m.modality, fishing)}, ${m.anchorSet ? 'set on this milestone' : 'generated'}`
    : 'No anchor: hunted where the bot stands'
}

function PhoneStonesLine({ pos, leaf, fire }: { pos: number; leaf: string; fire: string }): JSX.Element | null {
  const { config } = useAppContext()
  const apiUrl = config?.apiUrl ?? ''
  const [text, setText] = useState('')
  useEffect(() => {
    let dropped = false
    const load = async (): Promise<void> => {
      try {
        const r = await getPhoneStonesEstimate(apiUrl, pos, leaf, fire)
        if (!r.ok && r.status !== 400) throw new Error(`Server returned ${r.status}`)
        const line = r.ok ? estimateText(await r.json() as PhoneStonesEstimate) : await r.text()
        if (!dropped) setText(line)
      } catch (err) {
        console.error(`Failed to load the Phone Stones estimate for pos ${pos}:`, err)
      }
    }
    setText('')
    void load()
    return () => {
      dropped = true
    }
  }, [apiUrl, pos, leaf, fire])
  return text ? <div data-testid="phone-stones-estimate" className="text-xs text-slate-400">{text}</div> : null
}

function CenterWarningLine({ pos, anchor }: { pos: number; anchor: Anchor | null }): JSX.Element | null {
  const { config } = useAppContext()
  const apiUrl = config?.apiUrl ?? ''
  const [text, setText] = useState('')
  useEffect(() => {
    let dropped = false
    const load = async (): Promise<void> => {
      try {
        const r = await getCenterWarning(apiUrl, pos, anchor)
        if (!r.ok) throw new Error(`Server returned ${r.status}`)
        const line = await r.text()
        if (!dropped) setText(line)
      } catch (err) {
        console.error(`Failed to check the way to a Pokémon Center for pos ${pos}:`, err)
      }
    }
    void load()
    return () => {
      dropped = true
    }
  }, [apiUrl, pos, anchor?.map, anchor?.x, anchor?.y])
  return text ? <div data-testid="center-warning" className="text-xs text-amber-400">{text}</div> : null
}

export function EmulatorCard({
  pos,
  name,
  milestones,
  locations,
  actions: availableActions,
  params: posParams,
  legs: posLegs,
  selected,
  party,
  partyLoading,
  inFlight,
  confirmingCancel,
  onConfirmCancel,
  onCancel,
  onRun,
  onReloadParty,
  dispatch,
  feedback
}: {
  pos: number
  name: string
  milestones: BotMilestones | undefined
  // The bot's game's locations, for the Static Encounter form's anchor line.
  locations: LocationOption[]
  actions: EventArgumentOptions[]
  params: Record<string, Record<string, string>>
  legs: Record<string, Record<string, string>[]>
  selected: string | undefined
  party: PartySlotInfo[] | undefined
  partyLoading: boolean
  inFlight: 'run' | 'cancel' | undefined
  confirmingCancel: boolean
  onConfirmCancel: (pos: number | null) => void
  onCancel: () => void
  onRun: (action: EventArgumentOptions) => void
  onReloadParty: () => void
  dispatch: Dispatch<BotPositionsAction>
  feedback: JSX.Element | null
}): JSX.Element {
  const selectedActionName = selected ?? availableActions[0]?.name
  const availablePhases = milestones?.milestones ?? []
  return (
    <li
      data-testid={`emulator-card-${pos}`}
      className="bg-card-border/30 rounded px-3 py-2 space-y-1.5"
    >
      <div className="flex items-center justify-between">
        <span className="text-sm text-white">
          <span className="text-slate-400 text-xs mr-2">#{pos}</span>
          {name}
        </span>
        {confirmingCancel ? (
          <span className="flex items-center gap-1.5">
            <span className="text-xs text-slate-300">Confirm?</span>
            <button
              onClick={() => onCancel()}
              disabled={!!inFlight}
              className="text-xs text-red-400 hover:text-red-300 disabled:opacity-50 transition-colors font-semibold"
            >
              Yes
            </button>
            <button
              onClick={() => onConfirmCancel(null)}
              className="text-xs text-slate-400 hover:text-slate-300 transition-colors"
            >
              No
            </button>
          </span>
        ) : (
          <button
            onClick={() => onConfirmCancel(pos)}
            disabled={!!inFlight}
            className="text-xs text-red-400 hover:text-red-300 disabled:opacity-50 transition-colors"
          >
            {inFlight === 'cancel' ? 'Cancelling...' : 'Cancel'}
          </button>
        )}
      </div>
      {availableActions.length > 0 && (
        <div className="space-y-1 pt-1 border-t border-slate-700/50">
          {availableActions.length > 1 && (
            <div className="flex items-center gap-1">
              {availableActions.map((action) => (
                <button
                  key={action.name}
                  onClick={() => dispatch({ type: 'actionSelected', pos, actionName: action.name })}
                  className={`px-2 py-0.5 text-xs rounded transition-colors disabled:opacity-50 ${
                    selectedActionName === action.name
                      ? 'bg-indigo-700 text-white'
                      : 'bg-card-border text-slate-400 hover:text-white'
                  }`}
                >
                  {action.name}
                </button>
              ))}
            </div>
          )}
          {/* Only the selected action's form renders, so its Run button is unambiguous. */}
          {availableActions.filter((action) => action.name === selectedActionName).map((action) => {
            const params = posParams[action.name] ?? {}
            const legs = posLegs[action.name] ?? []
            const allFilled = action.legParameters
              ? legs.length > 0 && legs.every((leg) => requiredParamsFilled(action.legParameters!, leg))
              : requiredParamsFilled(action, params)
            // FR-22: only the Wild Encounter form hunts from an anchor; a chain's legs hunt where the bot stands.
            const anchorMilestone = action.name === 'Wild Encounter'
              ? availablePhases.find((m) => m.name === params['PhaseName'])
              : undefined
            return (
              <div key={action.name} className="space-y-1">
                <div className="flex items-center justify-between">
                  <span className="text-xs text-slate-300">{action.name}</span>
                  <div className="flex items-center gap-1.5">
                    {action.legParameters && (
                      <button
                        onClick={() => dispatch({ type: 'legAdded', pos, action })}
                        className="px-2 py-0.5 bg-slate-700 hover:bg-slate-600 text-white text-xs rounded transition-colors"
                      >
                        + Leg
                      </button>
                    )}
                    <button
                      onClick={() => onRun(action)}
                      disabled={!allFilled || !!inFlight}
                      className="px-2 py-0.5 bg-indigo-700 hover:bg-indigo-600 disabled:opacity-50 text-white text-xs rounded transition-colors"
                    >
                      {inFlight === 'run' ? 'Running...' : 'Run'}
                    </button>
                  </div>
                </div>
                {action.legParameters ? (
                  legs.map((leg, legIndex) => (
                    <div key={legIndex} className="border border-slate-700/60 rounded px-2 py-1 space-y-1">
                      <div className="flex items-center justify-between">
                        <span className="text-xs text-slate-400">Leg {legIndex + 1}</span>
                        {legs.length > 1 && (
                          <button
                            onClick={() => dispatch({ type: 'legRemoved', pos, actionName: action.name, legIndex })}
                            className="text-xs text-red-400 hover:text-red-300 transition-colors"
                          >
                            Remove
                          </button>
                        )}
                      </div>
                      <ActionParamFields
                        schema={action.legParameters!}
                        params={leg}
                        onChange={(param, value) => dispatch({ type: 'legParamChanged', pos, actionName: action.name, legIndex, param, value })}
                        availablePhases={availablePhases}
                        party={party}
                        onReloadParty={onReloadParty}
                        partyLoading={partyLoading}
                      />
                    </div>
                  ))
                ) : (
                  <ActionParamFields
                    schema={action}
                    params={params}
                    onChange={(param, value) => dispatch({ type: 'paramChanged', pos, actionName: action.name, param, value })}
                    availablePhases={availablePhases}
                    party={party}
                    onReloadParty={onReloadParty}
                    partyLoading={partyLoading}
                    trainTypeNote={anchorMilestone && (params['TrainType'] ?? 'None') !== 'None' ? (
                      <CenterWarningLine key={`${anchorMilestone.name} ${anchorLine(anchorMilestone)}`} pos={pos} anchor={anchorMilestone.anchor} />
                    ) : undefined}
                  />
                )}
                {action.name === 'Phone Stones' && stonesAsked(params) && (
                  <PhoneStonesLine pos={pos} leaf={params['LeafStones']} fire={params['FireStones']} />
                )}
                {anchorMilestone && (
                  <div data-testid="milestone-anchor" className="text-xs text-slate-400">
                    {anchorLine(anchorMilestone)}
                  </div>
                )}
                {action.requiredParameters?.includes('StaticEncounter') && (
                  <div data-testid="milestone-anchor" className="text-xs text-slate-400">
                    {staticEncounterLine(locations.find((l) => l.static?.choice === params['StaticEncounter'])?.static ?? undefined)}
                  </div>
                )}
              </div>
            )
          })}
        </div>
      )}
      {feedback}
    </li>
  )
}
