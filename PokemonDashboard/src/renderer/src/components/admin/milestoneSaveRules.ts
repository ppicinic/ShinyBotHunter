import type { GoalPreset, PhaseInfo, PhasePokemonInfo, RomVersion, SeedRow } from '../../types/api'

// A new milestone's name may not be a saved one's: the save route upserts by name, so it would replace that milestone.
export function nameTaken(phases: PhaseInfo[], name: string): boolean {
  return phases.some((p) => p.name === name.trim())
}

export function rowKey(p: PhasePokemonInfo): string {
  return p.requireSpecificForm ? p.formCode : `#${p.speciesId}`
}

export function renamed(row: PhasePokemonInfo, name: string): Partial<PhasePokemonInfo> {
  return row.speciesId === 0 ? { name } : { name, speciesId: 0, formCode: '', coveredBy: null }
}

export interface Draft {
  location: string
  version: RomVersion | null
  preset: GoalPreset
  seed: SeedRow[]
  edited: Record<string, number>
  editedHide: Record<string, boolean>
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
      hidden: draft.editedHide[rowKey(r)] ?? r.hidden
    }))
  return [...seeded, ...draft.added]
}

export function evolutionsCover(form: PhaseInfo, draft: Draft | null): boolean {
  return draft ? draft.evolutionsCover ?? draft.preset === 'LivingDex' : form.evolutionsCover ?? false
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
