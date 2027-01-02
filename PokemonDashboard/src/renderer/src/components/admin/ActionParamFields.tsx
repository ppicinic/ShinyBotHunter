import React, { useEffect, useState } from 'react'
import type { ConditionalParameter, EventArgumentOptions, GameRomInfo, PartySlotInfo, PickerMilestone } from '../../types/api'
import { romLabel } from '../../types/api'
import { choiceOptions, encounterTypeChoices, getParamLabel, isConditionMet, pickupChoice, ROD_ENCOUNTER_TYPES, STONE_PARAMS } from './actionSchema'

const TRAIN_TYPE_OPTIONS = ['None', 'Standard', 'Switch']

const TARGET_TYPE_OPTIONS = ['PhaseTarget', 'ShinyTarget', 'NoTarget']

// The selected milestone stays listed whatever the box says, so the select never shows one milestone while holding another.
export function launchMilestones(milestones: PickerMilestone[], selected: string, incompleteOnly: boolean): PickerMilestone[] {
  return milestones.filter((m) => m.name === selected || !incompleteOnly || !m.complete)
}

function rodFill(m: PickerMilestone | undefined): Record<string, string> | null {
  const type = m?.huntable && m.modality ? ROD_ENCOUNTER_TYPES[m.modality] : undefined
  return type ? { EncounterType: type, xRange: '0', yRange: '0' } : null
}

// What picking a milestone puts in a Wild Encounter form: its rodFill, or Headbutt at a headbutt location, else its anchor's
// Spin (both ranges 0) or Run with the anchor's ranges; null with none of them, so the pick changes nothing else.
export function milestoneFill(m: PickerMilestone | undefined): Record<string, string> | null {
  const rod = rodFill(m)
  if (rod) return rod
  if (m?.modality === 'Headbutt') return { EncounterType: 'Headbutt', xRange: '0', yRange: '0' }
  if (!m?.anchor) return null
  const { xRange, yRange } = m.anchor
  return { EncounterType: xRange === 0 && yRange === 0 ? 'Spin' : 'Run', xRange: String(xRange), yRange: String(yRange) }
}

// Which milestones a form lists. An encounter form (Wild Encounter, a chain's leg) lists all but those at a static location
// or a Bug-Catching Contest, which have their own actions; a static encounter form lists those and the ones with no location; any other
// (Togepi) only those with no location.
export function offeredMilestones(schema: EventArgumentOptions, milestones: PickerMilestone[]): PickerMilestone[] {
  const params = schema.requiredParameters ?? []
  if (params.includes('EncounterType')) return milestones.filter((m) => m.modality !== 'Static' && m.modality !== 'BugContest')
  if (params.includes('StaticEncounter')) return milestones.filter((m) => m.modality === 'Static' || m.modality === null)
  return milestones.filter((m) => m.modality === null)
}

// What picking a milestone puts in the form: a Wild Encounter form's milestoneFill; a static encounter form's drop-down set
// to the milestone's encounter, nothing for one with no location; a chain's leg is hunted where the bot stands, so only its rodFill.
export function launchFill(schema: EventArgumentOptions, m: PickerMilestone | undefined): Record<string, string> | null {
  if (schema.name === 'Wild Encounter') return milestoneFill(m)
  if (schema.requiredParameters?.includes('EncounterType')) return rodFill(m)
  if (schema.requiredParameters?.includes('StaticEncounter') && m?.choice) return { StaticEncounter: m.choice }
  return null
}

// A choices select's options: a choice the schema gives a reason for is greyed and reads "<choice> - <reason>".
export function listedChoices(schema: EventArgumentOptions, param: string): { value: string; label: string; disabled: boolean }[] {
  const reasons = schema.disabledChoices?.[param] ?? {}
  return (schema.choices?.[param] ?? []).map((value) => {
    const reason = reasons[value]
    return { value, label: reason ? `${value} - ${reason}` : value, disabled: reason !== undefined }
  })
}

/**
 * The inputs for one set of encounter parameters, driven entirely by the schema the server sent.
 * Rendered once for a single action and once per leg of a chained action.
 */
export function ActionParamFields({
  schema,
  params,
  onChange,
  availablePhases,
  party,
  onReloadParty,
  partyLoading,
  games,
  offerIncompleteOnly = true,
  trainTypeNote
}: {
  schema: EventArgumentOptions
  params: Record<string, string>
  onChange: (param: string, value: string) => void
  availablePhases: PickerMilestone[]
  party: PartySlotInfo[] | undefined
  // Absent where there is no bot, so no party to reload.
  onReloadParty?: () => void
  partyLoading: boolean
  // Detected ROMs, for schemas whose entries pick a game (the starter hunt's legs do). When absent,
  // GameName falls through to a plain text input like any other parameter.
  games?: GameRomInfo[]
  // False in the Plan Editor, where no milestone reads as complete.
  offerIncompleteOnly?: boolean
  trainTypeNote?: JSX.Element
}): JSX.Element {
  const [incompleteOnly, setIncompleteOnly] = useState(false)
  const offered = offeredMilestones(schema, availablePhases)
  const shownMilestones = launchMilestones(offered, params['PhaseName'] ?? '', incompleteOnly)
  const encounter = encounterTypeChoices(schema, params['EncounterType'])
  useEffect(() => {
    if (params['EncounterType'] && encounter.selected !== params['EncounterType']) onChange('EncounterType', '')
  }, [encounter.selected, params['EncounterType']])
  const pickup = pickupChoice(schema, params['Pickup'])
  useEffect(() => {
    if (params['Pickup'] === 'true' && !pickup.checked) onChange('Pickup', 'false')
  }, [pickup.checked, params['Pickup']])
  const catchHidden = schema.disabledChoices?.CatchShinies?.['true'] !== undefined
  useEffect(() => {
    if (catchHidden && params['CatchShinies'] === 'true') onChange('CatchShinies', 'false')
  }, [catchHidden, params['CatchShinies']])
  const optionalParameters = (schema.optionalParameters ?? []).filter((param) => param !== 'CatchShinies' || !catchHidden)
  const visibleConditionals = (schema.conditionalParameters ?? []).filter((cp: ConditionalParameter) => {
    return isConditionMet(cp.condition, params) || !cp.hideIfConditionNotMet
  })
  const asksForStones = schema.optionalParameters?.includes('LeafStones')
  return (
    <>
      {schema.requiredParameters?.map((param) => (
        // The milestone picker carries param-PhaseName on the wrapper of its one milestone select, not on the row, so
        // the row's Incomplete only box is not inside it.
        <div key={param} data-testid={param === 'PhaseName' ? undefined : `param-${param}`} className="flex items-center gap-2">
          <label className="text-xs text-slate-500 w-20 flex-shrink-0">{getParamLabel(param)}</label>
          {param === 'GameName' && games ? (
            <select
              value={params[param] ?? ''}
              onChange={(e) => onChange(param, e.target.value)}
              className="flex-1 bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500"
            >
              <option value="">Select a game...</option>
              {games.map((game) => (
                <option key={game.handle} value={game.handle}>{romLabel(game)}</option>
              ))}
            </select>
          ) : param === 'PhaseName' ? (
            <div className="flex-1 space-y-1">
              <div data-testid="param-PhaseName" className="space-y-1">
                {/* A "no hunt yet" milestone stays selectable, so Start shows the server's reason. */}
                <select
                  value={params[param] ?? ''}
                  onChange={(e) => {
                    onChange(param, e.target.value)
                    const fill = launchFill(schema, availablePhases.find((m) => m.name === e.target.value))
                    if (fill) Object.entries(fill).forEach(([key, value]) => onChange(key, value))
                  }}
                  className="w-full bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500"
                >
                  <option value="">Select a milestone...</option>
                  {shownMilestones.map((m) => (
                    <option key={m.name} value={m.name}>
                      {`${m.name}${m.huntable ? '' : ' (no hunt yet)'}`}
                    </option>
                  ))}
                </select>
              </div>
              {offerIncompleteOnly && (
                <label className="flex items-center gap-1 text-xs text-slate-500">
                  <input type="checkbox" checked={incompleteOnly} onChange={(e) => setIncompleteOnly(e.target.checked)} className="w-3 h-3 accent-indigo-500" />
                  Incomplete only
                </label>
              )}
            </div>
          ) : param === 'TargetType' ? (
            <select
              value={params[param] ?? ''}
              onChange={(e) => onChange(param, e.target.value)}
              className="flex-1 bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500"
            >
              <option value="">Select target type...</option>
              {choiceOptions(schema, 'TargetType', TARGET_TYPE_OPTIONS).map((o) => (
                <option key={o.value} value={o.value} disabled={o.disabled}>{o.label}</option>
              ))}
            </select>
          ) : param === 'EncounterType' ? (
            <select
              value={params[param] ?? ''}
              onChange={(e) => onChange(param, e.target.value)}
              className="flex-1 bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500"
            >
              <option value="">Select encounter type...</option>
              {encounter.options.map((o) => (
                <option key={o.value} value={o.value} disabled={o.disabled}>{o.label}</option>
              ))}
            </select>
          ) : schema.choices?.[param] ? (
            <select
              value={params[param] ?? ''}
              onChange={(e) => onChange(param, e.target.value)}
              className="flex-1 bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500"
            >
              <option value="">Select...</option>
              {listedChoices(schema, param).map((o) => (
                <option key={o.value} value={o.value} disabled={o.disabled}>{o.label}</option>
              ))}
            </select>
          ) : (
            <input
              type="text"
              value={params[param] ?? ''}
              onChange={(e) => onChange(param, e.target.value)}
              placeholder={param}
              className="flex-1 bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500 placeholder-slate-500"
            />
          )}
        </div>
      ))}
      {asksForStones && STONE_PARAMS.map((param) => (
        <div key={param} data-testid={`param-${param}`} className="flex items-center gap-2 text-xs text-slate-500">
          <label className="flex items-center gap-2 w-24 flex-shrink-0">
            <input
              type="checkbox"
              checked={!!params[param]}
              onChange={(e) => onChange(param, e.target.checked ? '1' : '')}
              className="w-4 h-4 accent-indigo-500"
            />
            {getParamLabel(param)}
          </label>
          {params[param] && (
            <>
              <input
                type="number"
                min={1}
                max={99}
                value={params[param] === '0' ? '' : params[param]}
                onChange={(e) => onChange(param, e.target.value || '0')}
                className="w-16 bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500"
              />
              in the bag
            </>
          )}
        </div>
      ))}
      {!asksForStones && optionalParameters.length > 0 && (
        <div className="pt-0.5 border-t border-slate-700/30">
          <span className="text-xs text-slate-600">Optional</span>
          {optionalParameters.map((param) => (
            <div key={param} data-testid={`param-${param}`} className="flex items-center gap-2 mt-0.5">
              <label className="text-xs text-slate-500 w-20 flex-shrink-0">{getParamLabel(param)}</label>
              {param.toLowerCase() === 'soundon' || param === 'RequireFemale' || param === 'CatchShinies' ? (
                <input
                  type="checkbox"
                  checked={params[param] === 'true'}
                  onChange={(e) => onChange(param, e.target.checked ? 'true' : 'false')}
                  className="w-4 h-4 accent-indigo-500"
                />
              ) : param === 'TrainType' ? (
                <select
                  value={params[param] ?? 'None'}
                  onChange={(e) => onChange(param, e.target.value)}
                  className="flex-1 bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500"
                >
                  {choiceOptions(schema, 'TrainType', TRAIN_TYPE_OPTIONS).map((o) => (
                    <option key={o.value} value={o.value} disabled={o.disabled}>{o.label}</option>
                  ))}
                </select>
              ) : (
                <input
                  type="text"
                  value={params[param] ?? ''}
                  onChange={(e) => onChange(param, e.target.value)}
                  placeholder={param}
                  className="flex-1 bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500 placeholder-slate-500"
                />
              )}
            </div>
          ))}
          {trainTypeNote}
        </div>
      )}
      {visibleConditionals.length > 0 && (
        <div className="pt-0.5 border-t border-slate-700/30">
          <span className="text-xs text-slate-600">Conditional</span>
          {visibleConditionals.map((cp: ConditionalParameter) => {
            const condMet = isConditionMet(cp.condition, params)
            // The battler picker lists the bot's live party. Slot 1 is the trainee
            // and is never selectable.
            const isBattlerPicker = cp.name === 'SwitchSlot' && party !== undefined && party.length > 0
            return (
              <div key={cp.name} data-testid={`param-${cp.name}`} className="flex items-center gap-2 mt-0.5">
                <label className="text-xs text-slate-500 w-20 flex-shrink-0">
                  {cp.name === 'Pickup' ? pickup.label : getParamLabel(cp.name)}
                </label>
                {cp.name === 'Pickup' ? (
                  <input
                    type="checkbox"
                    checked={pickup.checked}
                    onChange={(e) => onChange(cp.name, e.target.checked ? 'true' : 'false')}
                    disabled={!condMet || pickup.disabled}
                    className="w-4 h-4 accent-indigo-500 disabled:opacity-40"
                  />
                ) : isBattlerPicker ? (
                  <select
                    value={params[cp.name] ?? '2'}
                    onChange={(e) => onChange(cp.name, e.target.value)}
                    disabled={!condMet}
                    className="flex-1 bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500 disabled:opacity-40"
                  >
                    {party.filter((p) => p.slot > 1).map((p) => (
                      <option key={p.slot} value={String(p.slot)}>
                        {`Slot ${p.slot} — ${p.name} (Lv ${p.level})`}
                      </option>
                    ))}
                  </select>
                ) : (
                  <input
                    type="number"
                    value={params[cp.name] ?? '0'}
                    onChange={(e) => onChange(cp.name, e.target.value)}
                    disabled={!condMet}
                    max={cp.name === 'TargetLevel' ? 101 : undefined}
                    placeholder="0"
                    className="flex-1 bg-card-border text-white text-xs rounded px-2 py-0.5 border border-slate-600 focus:outline-none focus:border-indigo-500 placeholder-slate-500 disabled:opacity-40"
                  />
                )}
                {cp.name === 'SwitchSlot' && onReloadParty && (
                  <button
                    type="button"
                    onClick={onReloadParty}
                    disabled={partyLoading}
                    title="Reload party from the running game"
                    className="text-xs text-slate-400 hover:text-white px-1.5 py-0.5 rounded border border-slate-600 disabled:opacity-40"
                  >
                    {partyLoading ? '…' : '⟳'}
                  </button>
                )}
              </div>
            )
          })}
        </div>
      )}
    </>
  )
}
