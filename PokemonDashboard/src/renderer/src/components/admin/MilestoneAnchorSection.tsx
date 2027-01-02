import type { Anchor, EncounterType, LocationOption, MilestoneAnchor, Modality, PhaseInfo, StaticLocation, TreeChoice, TreeOption } from '../../types/api'
import { BUTTON, INPUT, SELECT } from './MilestoneSelectSection'
import { NO_FISHING_SPOT, type useMilestoneAnchor } from './useMilestoneAnchor'

// Matches WildStart.HowHunted's wording, so the editor, Bot Control and the backend log read the same: a headbutt milestone
// is headbutted from its anchor whatever the range.
export function anchorHunt(anchor: Anchor, modality: Modality | null, fishing: EncounterType | undefined): string {
  if (modality === 'Headbutt') return 'headbutt'
  if (fishing && modality) return `fish with the ${modality.replace('Rod', ' Rod')}`
  if (anchor.xRange > 0) return `run left-right ±${anchor.xRange}`
  if (anchor.yRange > 0) return `run up-down ±${anchor.yRange}`
  return 'spin'
}

const tile = (a: Anchor): string => `map ${a.map} (${a.x}, ${a.y})`

export function anchorLines(set: MilestoneAnchor | null, location: LocationOption | undefined, fishing: EncounterType | undefined): string[] {
  const modality = location?.modality ?? null
  const generated = location?.anchor
    ? `${tile(location.anchor)}, ${fishing ? `facing ${location.facing}, ` : ''}${anchorHunt(location.anchor, modality, fishing)}`
    : null
  if (set) {
    const lines = [`Anchor: ${tile(set.anchor)}, facing ${set.facing}, ${anchorHunt(set.anchor, modality, fishing)}, set on this milestone`]
    if (generated) lines.push(`Generated: ${generated} (not used while one is set)`)
    return lines
  }
  if (generated) return [`Anchor: ${generated}, generated`]
  return [fishing ? NO_FISHING_SPOT : 'No anchor: hunted where the bot stands']
}

// The Anchor section's one line at a static location; the tile is the encounter's, from the game data.
export function staticAnchorLine(s: StaticLocation): string {
  return `Anchor: ${tile(s.anchor)}, facing ${s.facing.toLowerCase()}, from the game data`
}

export function staticEncounterLine(s: StaticLocation | undefined): string {
  return s ? `${staticAnchorLine(s)}. The bot walks there and saves before the first attempt.` : 'Pick an encounter to see where the hunt starts.'
}

const ANCHOR_HINT = 'Reads where the selected bot stands and how it faces. Nothing is pressed. Saved on the milestone at once, for every game file that hunts it.'

export function treeLine(trees: TreeChoice[] | null | undefined): string {
  return trees?.length
    ? `Trees chosen: ${trees.map((t) => `${t.gameFile} tree ${t.tree + 1}`).join('; ')}`
    : 'No tree chosen: on each game file, Start headbutts the tree the bot is facing.'
}

const KIND_LABELS: Record<NonNullable<TreeOption['kind']>, string> = { CommonTree: 'Common', RareTree: 'Rare', SecretTree: 'Secret' }

export function treeRow(t: TreeOption): { tree: string; kind: string; species: string; stand: string } {
  const kind = t.kind ? KIND_LABELS[t.kind] : 'no Pokémon'
  return {
    tree: String(t.tree + 1),
    kind: t.useful ? kind : `${kind}, not useful`,
    species: t.species.join(', '),
    stand: `(${t.stand.x}, ${t.stand.y}) facing ${t.facing}`
  }
}

const TREE_HINT = "Lists the selected bot's trees from its trainer ID. Nothing is pressed. A pick is saved on the milestone at once, for that bot's game file only."

export function MilestoneAnchorSection({ anchor, form, location, staticAt, isNewPhase, selectedGame, saving }: {
  anchor: ReturnType<typeof useMilestoneAnchor>
  form: PhaseInfo
  location: LocationOption | undefined
  staticAt: StaticLocation | null
  isNewPhase: boolean
  selectedGame: string
  saving: boolean
}): JSX.Element {
  const {
    setAnchorBot, anchorHow, setAnchorHow, anchorRange, setAnchorRange, anchoring, treeList, anchorMsg,
    handleAnchor, handleTree, gameBots, botChoice, headbutt, fishing, chosenHere, unlisted
  } = anchor
  return (
    <>
      {/* At a static location the tile is the encounter's, shown on a draft too, with nothing to set. */}
      {staticAt && (
        <div data-testid="editor-anchor" className="mt-3 space-y-1.5 border border-slate-700/60 rounded px-2 py-2">
          <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-400">Anchor</h3>
          <p className="text-xs text-slate-300">{staticAnchorLine(staticAt)}</p>
          <p className="text-xs text-slate-500">
            No bot, Run, Spin, range, Set or Clear here: the tile is fixed by the encounter.{' '}
            {selectedGame === 'DP' || selectedGame === 'Pt'
              ? "The starter hunt makes each copy's save on it and starts every attempt from it."
              : 'The bot walks to it, turns, and saves once before the first attempt.'}
          </p>
        </div>
      )}

      {/* A new milestone has no Anchor section until its first Save; a Bug-Catching Contest never has one. */}
      {!isNewPhase && !staticAt && location?.modality !== 'BugContest' && (
        <div data-testid="editor-anchor" className="mt-3 space-y-1.5 border border-slate-700/60 rounded px-2 py-2">
          <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-400">Anchor</h3>
          {headbutt ? (
            <div className="flex flex-wrap items-center gap-2">
              <p className="text-xs text-slate-300">{treeLine(form.trees)}</p>
              {unlisted.map((c) => (
                <span key={c.gameFile} className="flex items-center gap-2">
                  {/* The listed file's choice is missing from its list only when its tree has no stand any more. */}
                  {c.gameFile === treeList?.gameFileName && (
                    <span className="text-xs text-amber-400">{`${c.gameFile} tree ${c.tree + 1}: no stand any more; choose a tree again.`}</span>
                  )}
                  <button onClick={() => void handleTree(c.gameFile, null)} disabled={anchoring || saving} className={BUTTON}>
                    {`Clear ${c.gameFile}`}
                  </button>
                </span>
              ))}
            </div>
          ) : (
            anchorLines(form.anchor ?? null, location, fishing).map((line, i) => (
              <p key={line} className={`text-xs ${i === 0 ? 'text-slate-300' : 'text-slate-500'}`}>{line}</p>
            ))
          )}
          <div className="flex flex-wrap items-center gap-2">
            <label className="flex items-center gap-2 text-xs text-slate-500">
              Bot
              <select value={botChoice} onChange={(e) => setAnchorBot(e.target.value)} className={SELECT}>
                <option value="">Select an active bot...</option>
                {gameBots.map((b) => (
                  <option key={b.pos} value={String(b.pos)}>{`#${b.pos} ${b.name}`}</option>
                ))}
              </select>
            </label>
            {!headbutt && !fishing && (
              <>
                {([['leftRight', 'Run left-right'], ['upDown', 'Run up-down'], ['spin', 'Spin']] as const).map(([how, label]) => (
                  <label key={how} className="flex items-center gap-1 text-xs text-slate-300">
                    <input
                      type="radio"
                      name="anchor-how"
                      checked={anchorHow === how}
                      onChange={() => setAnchorHow(how)}
                      className="accent-indigo-500"
                    />
                    {label}
                  </label>
                ))}
                <label className="flex items-center gap-1 text-xs text-slate-500">
                  Range
                  <input
                    type="number"
                    min={1}
                    value={anchorRange}
                    onChange={(e) => setAnchorRange(Number(e.target.value))}
                    disabled={anchorHow === 'spin'}
                    className={`w-14 ${INPUT}`}
                  />
                </label>
              </>
            )}
            {!headbutt && (
              <>
                <button
                  onClick={() => void handleAnchor(Number(botChoice), !!location?.anchor)}
                  disabled={botChoice === '' || anchoring || saving}
                  className={BUTTON}
                >
                  Set anchor here
                </button>
                {form.anchor && (
                  <button onClick={() => void handleAnchor(null, !!location?.anchor)} disabled={anchoring || saving} className={BUTTON}>
                    Clear
                  </button>
                )}
              </>
            )}
          </div>
          {treeList && (
            <table className="w-full text-xs">
              <thead>
                <tr className="text-left text-slate-500">
                  <th className="font-normal pb-1 w-12">Tree</th>
                  <th className="font-normal pb-1">Kind</th>
                  <th className="font-normal pb-1">Pokémon</th>
                  <th className="font-normal pb-1">Stand</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {treeList.trees.map((t) => {
                  const cells = treeRow(t)
                  return (
                    <tr key={t.tree} data-testid="tree-row" className={`border-t border-slate-700/40 ${t.useful ? 'text-slate-300' : 'text-slate-500'}`}>
                      <td data-testid="tree-number" className="py-1 pr-2">{cells.tree}</td>
                      <td data-testid="tree-kind" className="py-1 pr-2">{cells.kind}</td>
                      <td className="py-1 pr-2">{cells.species}</td>
                      <td data-testid="tree-stand" className="py-1 pr-2">{cells.stand}</td>
                      <td className="py-1 text-right whitespace-nowrap">
                        {t.tree === chosenHere ? (
                          <>
                            <span className="mr-2">{`chosen for ${treeList.gameFileName}`}</span>
                            <button onClick={() => void handleTree(treeList.gameFileName, null)} disabled={anchoring || saving} className={BUTTON}>Clear</button>
                          </>
                        ) : (
                          <button onClick={() => void handleTree(treeList.gameFileName, t.tree)} disabled={anchoring || saving} className={BUTTON}>Pick</button>
                        )}
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          )}
          <p className={`text-xs ${anchorMsg?.isError ? 'text-red-400' : 'text-slate-500'}`}>{anchorMsg?.msg ?? (headbutt ? TREE_HINT : fishing ? `Stand the bot facing the water. ${ANCHOR_HINT}` : ANCHOR_HINT)}</p>
        </div>
      )}
    </>
  )
}
