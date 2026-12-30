import type { Dispatch, SetStateAction } from 'react'
import type { GameFlavor, GoalPreset, LocationOption, PhaseInfo, RomVersion } from '../../types/api'
import type { Draft } from './milestoneSaveRules'

// Only HeartGold and SoulSilver offer female forms; Platinum, with no paired version, has no version exclusives.
export function presetsFor(game: string): GoalPreset[] {
  if (game === 'DP') return ['None', 'LivingDex', 'LivingDexFemale', 'VersionExclusives']
  if (game === 'Pt') return ['None', 'LivingDex', 'LivingDexFemale']
  if (game === 'RS') return ['None', 'LivingDex', 'VersionExclusives']
  return ['None', 'LivingDex', 'FemaleForms', 'VersionExclusives']
}

const VERSIONS: Record<GameFlavor, RomVersion[]> = {
  HGSS: ['HeartGold', 'SoulSilver'],
  RS: ['Ruby', 'Sapphire'],
  DP: ['Diamond', 'Pearl'],
  Pt: ['Platinum']
}

export function versionsOf(game: string): RomVersion[] {
  return VERSIONS[game as GameFlavor]
}

export function byModality(locations: LocationOption[]): [string, LocationOption[]][] {
  const groups = new Map<string, LocationOption[]>()
  for (const l of locations) {
    const key = l.sound ?? l.modality
    groups.set(key, [...(groups.get(key) ?? []), l])
  }
  return Array.from(groups)
}

const PRESET_LABELS: Record<GoalPreset, string> = {
  None: 'None (all 0)',
  LivingDex: 'Living dex',
  FemaleForms: 'Female forms',
  VersionExclusives: 'Version exclusives',
  LivingDexFemale: 'LivingDex (female sprites)'
}

export function presetLabel(game: string, preset: GoalPreset): string {
  return (game === 'DP' || game === 'Pt') && preset === 'LivingDex' ? 'LivingDex (male sprites)' : PRESET_LABELS[preset]
}

export const INPUT = 'bg-card-border text-white text-xs rounded px-2 py-1 border border-slate-600 focus:outline-none focus:border-indigo-500 placeholder-slate-500 disabled:opacity-50'
export const SELECT = 'bg-card-border text-white text-sm rounded px-2 py-1.5 border border-slate-600 focus:outline-none focus:border-indigo-500'
export const BUTTON = 'text-xs px-2 py-1 rounded border border-slate-600 text-slate-300 hover:text-white disabled:opacity-50'

function LocationSelect({ value, onChange, locations, suggested, placeholder }: {
  value: string
  onChange: (id: string) => void
  locations: LocationOption[]
  suggested: string | null
  placeholder?: string
}): JSX.Element {
  return (
    <select value={value} onChange={(e) => onChange(e.target.value)} className={`flex-1 min-w-0 ${SELECT}`}>
      {placeholder && <option value="">{placeholder}</option>}
      {byModality(locations).map(([modality, group]) => (
        <optgroup key={modality} label={modality.replace(/\B([A-Z])/g, ' $1')}>
          {group.map((l) => (
            <option key={l.id} value={l.id}>{l.id === suggested ? `${l.name} (suggested)` : l.name}</option>
          ))}
        </optgroup>
      ))}
    </select>
  )
}

export function MilestoneSelectSection({
  availableGames, availablePhases, selectedGame, selectedPhase, isNewPhase, newPhaseName, locations, draft, setDraft, form,
  isReadOnly, attachChoice, setAttachChoice, suggested, onGameChange, onSelectPhase, onNewFromData, onNewPhase, startDraft,
  onNewPhaseNameChange, onLocation
}: {
  availableGames: string[]
  availablePhases: PhaseInfo[]
  selectedGame: string
  selectedPhase: string
  isNewPhase: boolean
  newPhaseName: string
  locations: LocationOption[]
  draft: Draft | null
  setDraft: Dispatch<SetStateAction<Draft | null>>
  form: PhaseInfo | null
  isReadOnly: boolean
  attachChoice: string
  setAttachChoice: (id: string) => void
  suggested: string | null
  onGameChange: (game: string) => void
  onSelectPhase: (phase: string) => void
  onNewFromData: () => void
  onNewPhase: () => void
  startDraft: (location: LocationOption) => void
  onNewPhaseNameChange: (name: string) => void
  onLocation: (id: string | null) => Promise<void>
}): JSX.Element {
  const locationName = (id: string): string => locations.find((l) => l.id === id)?.name ?? id
  return (
    <div>
      <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-400 mb-2">
        Select Milestone
      </h3>
      <div className="flex gap-2 flex-wrap">
        <select
          value={selectedGame}
          onChange={(e) => onGameChange(e.target.value)}
          className={SELECT}
        >
          {availableGames.length === 0 && <option value="">Loading...</option>}
          {availableGames.map((g) => (
            <option key={g} value={g}>{g}</option>
          ))}
        </select>

        <select
          value={isNewPhase ? '' : selectedPhase}
          onChange={(e) => onSelectPhase(e.target.value)}
          className={`flex-1 ${SELECT}`}
          disabled={!selectedGame}
        >
          {isNewPhase && <option value="">New milestone</option>}
          {availablePhases.map((p) => (
            <option key={p.name} value={p.name}>{p.name}</option>
          ))}
        </select>
        <button onClick={onNewFromData} disabled={locations.length === 0} className={BUTTON}>New from game data</button>
        <button onClick={onNewPhase} disabled={!selectedGame} className={BUTTON}>New empty</button>
      </div>

      {draft && (
        <div className="mt-2 space-y-2">
          <div className="flex items-center gap-2">
            <span className="text-xs text-slate-500 w-24 flex-shrink-0">Location</span>
            <LocationSelect
              value={draft.location}
              onChange={(id) => startDraft(locations.find((l) => l.id === id)!)}
              locations={locations}
              suggested={null}
            />
          </div>
          <div className="flex items-center gap-1">
            <span className="text-xs text-slate-500 w-24 flex-shrink-0">Load species of</span>
            {[null, ...versionsOf(selectedGame)].map((v) => (
              <button
                key={v ?? 'both'}
                onClick={() => setDraft((d) => d && { ...d, version: v })}
                className={`px-2 py-0.5 text-xs rounded transition-colors ${
                  draft.version === v ? 'bg-indigo-700 text-white' : 'bg-card-border text-slate-400 hover:text-white'
                }`}
              >
                {v ? `${v} only` : 'Both versions'}
              </button>
            ))}
          </div>
          <div className="flex items-center gap-2">
            <span className="text-xs text-slate-500 w-24 flex-shrink-0">Preset</span>
            <select
              value={draft.preset}
              onChange={(e) => setDraft((d) => d && { ...d, preset: e.target.value as GoalPreset })}
              className={SELECT}
            >
              {presetsFor(selectedGame).map((p) => (
                <option key={p} value={p}>{presetLabel(selectedGame, p)}</option>
              ))}
            </select>
            <span className="text-xs text-slate-500">Fills the amounts and the Hide ticks. One you changed yourself is kept.</span>
          </div>
        </div>
      )}

      {isNewPhase && (
        <div className="mt-2">
          <input
            type="text"
            value={newPhaseName}
            onChange={(e) => onNewPhaseNameChange(e.target.value)}
            placeholder="New milestone name"
            className={`w-full ${SELECT} placeholder-slate-500`}
          />
        </div>
      )}

      {isReadOnly && (
        <p className="mt-1.5 text-xs text-amber-400 bg-amber-900/20 border border-amber-700/30 rounded px-2 py-1">
          This milestone is loaded from disk: its Pokémon cannot be edited.
        </p>
      )}

      {/* A new empty milestone is attached after its first Save. */}
      {!isNewPhase && form && (
        <div className="mt-2 space-y-1">
          {form.location ? (
            <div className="flex items-center gap-2">
              <span className="flex-1 text-xs text-slate-300">Location: {locationName(form.location)}</span>
              <button onClick={() => void onLocation(null)} className={BUTTON}>Detach</button>
            </div>
          ) : (
            <>
              <p className="text-xs text-slate-400">Location: none. No anchor, no shares, no markers.</p>
              <div className="flex items-center gap-2">
                <LocationSelect
                  value={attachChoice}
                  onChange={setAttachChoice}
                  locations={locations}
                  suggested={suggested}
                  placeholder={suggested ? undefined : 'Pick a location...'}
                />
                <button onClick={() => void onLocation(attachChoice)} disabled={!attachChoice} className={BUTTON}>
                  Attach to a location
                </button>
              </div>
            </>
          )}
        </div>
      )}
    </div>
  )
}
