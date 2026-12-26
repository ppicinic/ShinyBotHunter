import type { Dispatch, SetStateAction } from 'react'
import type { CoverCap, MilestoneLocation, PhaseInfo, PhasePokemonInfo, PlanTime, RomVersion, RowDefault, StaticLocation } from '../../types/api'
import type { Draft } from './milestoneSaveRules'
import { draftRows, evolutionsCover, genderRows, genderSign, renamed, resetAmount, resetDraftRow, rowKey } from './milestoneSaveRules'
import { BUTTON, INPUT } from './MilestoneSelectSection'

// A row's markers. A milestone with no row met at only one or two times carries none (Ruby and Sapphire, a location met
// all day), nor does a row met at no time here.
export function markerLabels(times: PlanTime[], anyTimed: boolean): string[] {
  if (!anyTimed || times.length === 0) return []
  if (times.length === 3) return ['all day']
  return times.map((t) => t.toLowerCase())
}

export function coveredByText(row: PhasePokemonInfo, defaults: Record<string, RowDefault>): string {
  const entry = defaults[rowKey(row)]
  if (!entry) return ''
  return (row.coveredBy ?? entry.coveredBy)
    .map((c) => ({ name: defaults[`#${c.speciesId}`].name, upTo: Math.min(c.upTo, row.amount || entry.amount) }))
    .filter((c) => c.upTo > 0)
    .map((c) => `${c.name}, up to ${c.upTo}`)
    .join('; ')
}

export function spareText(row: PhasePokemonInfo, rows: PhasePokemonInfo[], defaults: Record<string, RowDefault>): string {
  const entry = defaults[rowKey(row)]
  if (!entry?.spareFrom) return ''
  const earlier = defaults[entry.spareFrom]
  const earlierRows = rows.filter((r) => rowKey(r) === entry.spareFrom)
  const limits = (earlierRows.find((r) => r.amount > 0) ?? earlierRows[0])?.coveredBy ?? earlier.coveredBy
  if (!limits.some((c) => c.speciesId === row.speciesId && c.upTo > 0)) return ''
  const gender = ['', 'male ', 'female '][entry.spareGender ?? 0]
  return `${entry.coveredBy.length > 0 ? '+ spare' : 'Spare'} ${gender}${earlier.name}`
}

const isTimed = (times: PlanTime[]): boolean => times.length === 1 || times.length === 2

const PILL_COLORS: Record<string, string> = {
  morning: 'text-amber-300 border-amber-300/40',
  day: 'text-sky-300 border-sky-300/40',
  night: 'text-violet-300 border-violet-300/40',
  'all day': 'text-slate-400 border-card-border'
}

// A hidden row's name and form code are greyed, as in the mock; important, as Tailwind emits INPUT's text-white after slate.
const hiddenText = (row: EditorRow): string => (row.pokemon.hidden ? '!text-slate-500' : '')

interface EditorRow {
  key: string
  pokemon: PhasePokemonInfo
  mark: { version: RomVersion | null; times: PlanTime[] } | undefined
  seeded: boolean
  patch: (patch: Partial<PhasePokemonInfo>) => void
  remove: () => void
  reset?: () => void
}

function CoveredByCell({ row, defaults, isStatic }: { row: EditorRow; defaults: Record<string, RowDefault>; isStatic: boolean }): JSX.Element | null {
  const entry = defaults[rowKey(row.pokemon)]
  if (!entry || entry.coveredBy.length === 0) return null
  const own = row.pokemon.coveredBy ?? null
  const choices: Record<string, CoverCap[] | null> = { line: null, itself: [], own: entry.coveredBy }
  const reset = row.reset ?? (() => row.patch({ amount: resetAmount(row.pokemon, entry, isStatic), coveredBy: null }))
  return (
    <details data-testid="covered-by">
      <summary className="cursor-pointer">{coveredByText(row.pokemon, defaults) || 'Nothing'}</summary>
      <div className="mt-1 space-y-1">
        <select
          value={own === null ? 'line' : own.length === 0 ? 'itself' : 'own'}
          onChange={(e) => row.patch({ coveredBy: choices[e.target.value] })}
          className={`w-full ${INPUT}`}
        >
          <option value="line">Evolution line</option>
          <option value="itself">Nothing: count this row by itself</option>
          <option value="own">My own limits</option>
        </select>
        {own?.map((c) => (
          <label key={c.speciesId} className="flex items-center gap-1">
            <span className="flex-1">{defaults[`#${c.speciesId}`].name}, up to</span>
            <input
              type="number"
              min={0}
              value={c.upTo}
              onChange={(e) => row.patch({ coveredBy: own.map((o) => (o === c ? { ...o, upTo: Number(e.target.value) } : o)) })}
              className={`w-12 ${INPUT}`}
            />
          </label>
        ))}
        <button onClick={reset} className={BUTTON}>Reset row to default</button>
      </div>
    </details>
  )
}

export function MilestonePokemonSection({ draft, setDraft, form, setForm, savedLocation, isReadOnly, staticAt, defaults, onAdd }: {
  draft: Draft | null
  setDraft: Dispatch<SetStateAction<Draft | null>>
  form: PhaseInfo
  setForm: Dispatch<SetStateAction<PhaseInfo | null>>
  savedLocation: MilestoneLocation | null
  isReadOnly: boolean
  staticAt: StaticLocation | null
  defaults: Record<string, RowDefault>
  onAdd: (pokemon?: PhasePokemonInfo) => void
}): JSX.Element {
  const updatePokemon = (idx: number, patch: Partial<PhasePokemonInfo>): void => {
    setForm((prev) => {
      if (!prev) return prev
      const pokemon = prev.pokemon.map((p, i) => i === idx ? { ...p, ...patch } : p)
      return { ...prev, pokemon }
    })
  }

  const removePokemon = (idx: number): void => {
    setForm((prev) => {
      if (!prev) return prev
      return { ...prev, pokemon: prev.pokemon.filter((_, i) => i !== idx) }
    })
  }

  const covers = evolutionsCover(form, draft)
  const setEvolutionsCover = (on: boolean): void => {
    if (draft) setDraft((d) => d && { ...d, evolutionsCover: on })
    else setForm((prev) => prev && { ...prev, evolutionsCover: on })
  }

  // Each row's markers and version mark: a draft's from its seed, a saved milestone's looked up by key, since adding or
  // removing rows shifts positions.
  const marks = new Map((savedLocation?.rows ?? []).map((r) => [r.key, r]))
  const anyTimed = draft ? draft.seed.some((r) => isTimed(r.times)) : (savedLocation?.rows ?? []).some((r) => isTimed(r.times))
  const rows: EditorRow[] = draft
    ? [
        ...draft.seed.filter((r) => !draft.removed.includes(rowKey(r))).map((r): EditorRow => {
          const key = rowKey(r)
          return {
            key,
            pokemon: { ...r, amount: draft.edited[key] ?? r.amount, hidden: draft.editedHide[key] ?? r.hidden, coveredBy: draft.editedCover[key] },
            mark: r,
            seeded: true,
            patch: (patch) => {
              if (patch.amount !== undefined) setDraft((d) => d && { ...d, edited: { ...d.edited, [key]: patch.amount! } })
              if (patch.hidden !== undefined) setDraft((d) => d && { ...d, editedHide: { ...d.editedHide, [key]: patch.hidden! } })
              if (patch.coveredBy !== undefined) setDraft((d) => d && { ...d, editedCover: { ...d.editedCover, [key]: patch.coveredBy! } })
            },
            remove: () => setDraft((d) => d && { ...d, removed: [...d.removed, key] }),
            reset: () => setDraft((d) => d && resetDraftRow(d, key))
          }
        }),
        ...draft.added.map((a, i): EditorRow => ({
          key: `added-${i}`,
          pokemon: a,
          mark: undefined,
          seeded: false,
          patch: (patch) => setDraft((d) => d && { ...d, added: d.added.map((x, j) => (j === i ? { ...x, ...patch } : x)) }),
          remove: () => setDraft((d) => d && { ...d, added: d.added.filter((_, j) => j !== i) })
        }))
      ]
    : form.pokemon.map((p, i): EditorRow => ({
        key: `row-${i}`,
        pokemon: p,
        mark: marks.get(rowKey(p)),
        seeded: false,
        patch: (patch) => updatePokemon(i, patch),
        remove: () => removePokemon(i)
      }))
  const pokemon = draft ? draftRows(draft) : form.pokemon

  return (
    <>
      <div className="flex items-center justify-between mb-2">
        <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-400">
          Pokémon
        </h3>
        {!isReadOnly && (
          <button
            onClick={() => onAdd()}
            className="text-xs px-2 py-1 bg-indigo-700 hover:bg-indigo-600 text-white rounded transition-colors"
          >
            + Add
          </button>
        )}
      </div>

      <label className="flex items-center gap-1 mb-2 text-xs text-slate-400 select-none">
        <input
          type="checkbox"
          data-testid="evolutions-cover"
          checked={covers}
          onChange={(e) => setEvolutionsCover(e.target.checked)}
          disabled={isReadOnly}
          className="accent-indigo-500 disabled:opacity-50"
        />
        Later evolutions cover earlier ones
      </label>

      {rows.length === 0 ? (
        <p className="text-slate-500 text-sm">No Pokémon defined.</p>
      ) : (
        <table className="w-full text-xs">
          <thead>
            <tr className="text-left text-slate-500">
              <th className="font-normal pb-1">Pokémon</th>
              <th className="font-normal pb-1">When</th>
              <th className="font-normal pb-1">Version</th>
              {/* 0 is meaningful: the pokemon is tracked in the phase stats but not required, so it never blocks
                  the milestone, and the bot stops for it only when it counts for another row that is short. */}
              <th className="font-normal pb-1 w-16">Amount</th>
              <th className="font-normal pb-1 w-16 text-center">Hide</th>
              {covers && <th className="font-normal pb-1 w-32">Covered by</th>}
              <th />
            </tr>
          </thead>
          <tbody>
            {rows.map((row, i) => (
              <tr key={row.key} className="border-t border-slate-700/40 align-top">
                <td className="py-1 pr-2 space-y-1">
                  <input
                    type="text"
                    value={row.pokemon.name}
                    onChange={(e) => row.patch(renamed(row.pokemon, e.target.value))}
                    placeholder="e.g. Rattata"
                    disabled={isReadOnly || row.seeded}
                    className={`w-full ${INPUT} ${hiddenText(row)}`}
                  />
                  <div className="flex gap-2 items-center">
                    <input
                      type="text"
                      value={row.pokemon.formCode}
                      onChange={(e) => row.patch({ formCode: e.target.value })}
                      placeholder="form code, e.g. rattata (optional)"
                      disabled={isReadOnly || row.seeded}
                      className={`flex-1 min-w-0 ${INPUT} ${hiddenText(row)}`}
                    />
                    <label className="flex items-center gap-1 text-slate-400 select-none">
                      <input
                        type="checkbox"
                        checked={row.pokemon.requireSpecificForm}
                        onChange={(e) => row.patch({ requireSpecificForm: e.target.checked })}
                        disabled={isReadOnly || row.seeded}
                        className="accent-indigo-500 disabled:opacity-50"
                      />
                      Require form
                    </label>
                    {genderSign(row.pokemon) && <span className="text-slate-400">{genderSign(row.pokemon)}</span>}
                    {!isReadOnly && genderRows(pokemon[i], pokemon, defaults).map((added) => (
                      <button
                        key={genderSign(added)}
                        onClick={() => onAdd(added)}
                        className={`whitespace-nowrap ${BUTTON}`}
                        title={genderSign(added) === '♀' ? 'Add a female row' : 'Add a male row'}
                      >
                        + {genderSign(added)}
                      </button>
                    ))}
                  </div>
                </td>
                <td className="py-1 pr-2">
                  {markerLabels(row.mark?.times ?? [], anyTimed).map((m) => (
                    <span key={m} className={`mr-1 px-1 rounded border ${PILL_COLORS[m]}`}>{m}</span>
                  ))}
                </td>
                <td className="py-1 pr-2">{row.mark && (row.mark.version ?? <span className="text-slate-500">both</span>)}</td>
                <td className="py-1 pr-2">
                  <input
                    type="number"
                    min={0}
                    value={row.pokemon.amount}
                    onChange={(e) => row.patch({ amount: Number(e.target.value) })}
                    disabled={isReadOnly}
                    className={`w-full min-w-14 ${INPUT}`}
                  />
                </td>
                <td className="py-1 pr-2 text-center">
                  <input
                    type="checkbox"
                    checked={row.pokemon.hidden}
                    onChange={(e) => row.patch({ hidden: e.target.checked })}
                    disabled={isReadOnly}
                    className="accent-indigo-500 disabled:opacity-50"
                  />
                </td>
                {covers && (
                  <td className="py-1 pr-2 text-slate-400">
                    <CoveredByCell row={row} defaults={defaults} isStatic={staticAt !== null} />
                    <div className="text-slate-500 [details+&]:pl-3.5">{spareText(row.pokemon, pokemon, defaults)}</div>
                  </td>
                )}
                <td className="py-1">
                  {!isReadOnly && (
                    <button
                      onClick={row.remove}
                      className="text-red-400 hover:text-red-300 transition-colors px-1"
                      title="Remove"
                    >
                      ✕
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <p className="mt-1 text-xs text-slate-500">
        {staticAt
          ? 'One row, at 1: the game gives this Pokémon once per save. Amount 0: shown and counted, not required.'
          : 'Amount 0: shown and counted, not required. Hide: not drawn on the counts card.'}
      </p>
    </>
  )
}
