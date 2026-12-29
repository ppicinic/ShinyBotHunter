import type { CoverCap, GoalPreset, PhaseInfo, PhasePokemonInfo, RomVersion, RowDefault, SeedRow } from '../../types/api'

// A new milestone's name may not be a saved one's: the save route upserts by name, so it would replace that milestone.
export function nameTaken(phases: PhaseInfo[], name: string): boolean {
  return phases.some((p) => p.name === name.trim())
}

export function rowKey(p: PhasePokemonInfo): string {
  return p.requireSpecificForm ? p.formCode : `#${p.speciesId}${['', ';m', ';f'][p.gender ?? 0]}`
}

export function genderSign(p: PhasePokemonInfo): '♀' | '♂' | '' {
  const key = rowKey(p)
  if (key.endsWith(';f')) return '♀'
  return key.endsWith(';m') || (p.requireSpecificForm && p.hasFemaleForm) ? '♂' : ''
}

export function genderRows(row: PhasePokemonInfo, rows: PhasePokemonInfo[], defaults: Record<string, RowDefault>): PhasePokemonInfo[] {
  if (row.requireSpecificForm || row.gender) return []
  const added = { ...row, amount: 1, hidden: false, coveredBy: null }
  const form = { ...added, requireSpecificForm: true, hasFemaleForm: true }
  return [{ ...added, gender: 2 as const }, { ...form, formCode: `${row.formCode};f` }, { ...added, gender: 1 as const }, form]
    .filter((r) => defaults[rowKey(r)]?.amount > 0 && !rows.some((o) => rowKey(o) === rowKey(r)))
}

export function renamed(row: PhasePokemonInfo, name: string): Partial<PhasePokemonInfo> {
  return row.speciesId === 0 ? { name } : { name, speciesId: 0, formCode: '', requireSpecificForm: false, gender: 0, coveredBy: null }
}

export interface Draft {
  location: string
  version: RomVersion | null
  preset: GoalPreset
  seed: SeedRow[]
  edited: Record<string, number>
  editedHide: Record<string, boolean>
  editedCover: Record<string, CoverCap[] | null>
  evolutionsCover: boolean | null
  removed: string[]
  added: PhasePokemonInfo[]
}

export function draftRows(draft: Draft): PhasePokemonInfo[] {
  const seeded = draft.seed
    .filter((r) => !draft.removed.includes(rowKey(r)))
    .map((r) => ({
      name: r.name,
      speciesId: r.speciesId,
      amount: draft.edited[rowKey(r)] ?? r.amount,
      formCode: r.formCode,
      requireSpecificForm: r.requireSpecificForm,
      hasFemaleForm: r.hasFemaleForm,
      hidden: draft.editedHide[rowKey(r)] ?? r.hidden,
      coveredBy: draft.editedCover[rowKey(r)]
    }))
  return [...seeded, ...draft.added]
}

export function resetDraftRow(draft: Draft, key: string): Draft {
  const without = <T>(edits: Record<string, T>): Record<string, T> => Object.fromEntries(Object.entries(edits).filter(([k]) => k !== key))
  return { ...draft, edited: without(draft.edited), editedCover: without(draft.editedCover) }
}

export function resetAmount(row: PhasePokemonInfo, entry: RowDefault, isStatic: boolean): number {
  if (row.amount === 0) return 0
  return isStatic ? 1 : entry.amount
}

export function evolutionsCover(form: PhaseInfo, draft: Draft | null): boolean {
  return draft ? draft.evolutionsCover ?? (draft.preset === 'LivingDex' || draft.preset === 'LivingDexFemale') : form.evolutionsCover ?? false
}

export function savePayload(form: PhaseInfo, draft: Draft | null, gameName: string, name: string): PhaseInfo {
  return draft
    ? { ...form, gameName, name, location: draft.location, pokemon: draftRows(draft), evolutionsCover: evolutionsCover(form, draft) }
    : { ...form, gameName, name }
}

// No rows is allowed: a milestone with no requirements is already met, so it is the bucket for training encounters.
export function saveRefusal(payload: PhaseInfo, isNew: boolean, phases: PhaseInfo[]): string | null {
  if (!payload.name) return 'Milestone name is required'
  if (isNew && nameTaken(phases, payload.name)) return `A milestone named "${payload.name}" already exists; choose another name.`
  const empty = payload.pokemon.findIndex((p) => p.speciesId === 0 && p.name.trim() === '')
  return empty === -1 ? null : `Row ${empty + 1} has no Pokémon: type its name or remove the row.`
}
