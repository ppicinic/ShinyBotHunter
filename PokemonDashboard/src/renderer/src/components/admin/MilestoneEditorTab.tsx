import React, { useEffect, useRef, useState } from 'react'
import { useAppContext } from '../../context/AppContext'
import * as api from '../../services/apiClient'
import type {
  AdminMetadata,
  Anchor,
  BotDashboardState,
  GameFlavor,
  GameRomInfo,
  GoalPreset,
  LocationOption,
  MilestoneAnchor,
  MilestoneLocation,
  Modality,
  PhaseInfo,
  PhaseInfoResponse,
  PhasePokemonInfo,
  PlanTime,
  RomVersion,
  SeedRow,
  StaticLocation,
  TreeChoice,
  TreeOption
} from '../../types/api'

// Ruby and Sapphire have no female forms preset; Platinum, with no paired version, no version exclusives.
export function presetsFor(game: string): GoalPreset[] {
  const all: GoalPreset[] = ['None', 'LivingDex', 'FemaleForms', 'VersionExclusives']
  return all.filter((p) => !(game === 'RS' && p === 'FemaleForms') && !(game === 'Pt' && p === 'VersionExclusives'))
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

// A new milestone's name may not be a saved one's: the save route upserts by name, so it would replace that milestone.
export function nameTaken(phases: PhaseInfo[], name: string): boolean {
  return phases.some((p) => p.name === name.trim())
}

// The reread after Attach or Detach is applied only to the milestone it was asked for, not to one opened meanwhile.
export function sameMilestone(open: PhaseInfo, reread: PhaseInfo): boolean {
  return open.gameName === reread.gameName && open.name === reread.name
}

export function toggleFile(gameFiles: string[], handle: string, on: boolean): string[] {
  const others = gameFiles.filter((f) => f !== handle)
  return on ? [...others, handle] : others
}

// The location dropdown's groups, each kind in the server's order, a sound entry under its sound.
export function byModality(locations: LocationOption[]): [string, LocationOption[]][] {
  const groups = new Map<string, LocationOption[]>()
  for (const l of locations) {
    const key = l.sound ?? l.modality
    groups.set(key, [...(groups.get(key) ?? []), l])
  }
  return Array.from(groups)
}

// A row's markers. A milestone with no row met at only one or two times carries none (Ruby and Sapphire, a location met
// all day), nor does a row met at no time here.
export function markerLabels(times: PlanTime[], anyTimed: boolean): string[] {
  if (!anyTimed || times.length === 0) return []
  if (times.length === 3) return ['all day']
  return times.map((t) => t.toLowerCase())
}

// Matches BotService.HowHunted's wording, so the editor, Bot Control and the backend log read the same: a headbutt milestone
// is headbutted from its anchor whatever the range.
export function anchorHunt(anchor: Anchor, modality: Modality | null): string {
  if (modality === 'Headbutt') return 'headbutt'
  if (anchor.xRange > 0) return `run left-right ±${anchor.xRange}`
  if (anchor.yRange > 0) return `run up-down ±${anchor.yRange}`
  return 'spin'
}

const tile = (a: Anchor): string => `map ${a.map} (${a.x}, ${a.y})`

// The Anchor section's line, and with one set the generated spot it replaces, named as not used.
export function anchorLines(set: MilestoneAnchor | null, generated: Anchor | null, modality: Modality | null): string[] {
  if (set) {
    const lines = [`Anchor: ${tile(set.anchor)}, facing ${set.facing}, ${anchorHunt(set.anchor, modality)}, set on this milestone`]
    if (generated) lines.push(`Generated: ${tile(generated)}, ${anchorHunt(generated, modality)} (not used while one is set)`)
    return lines
  }
  return [generated ? `Anchor: ${tile(generated)}, ${anchorHunt(generated, modality)}, generated` : 'No anchor: hunted where the bot stands']
}

// FR-12: the Anchor section's one line at a static location; the tile is the encounter's, from the game data.
export function staticAnchorLine(s: StaticLocation): string {
  return `Anchor: ${tile(s.anchor)}, facing ${s.facing.toLowerCase()}, from the game data`
}

// Bot Control's line under the Static Encounter drop-down: where the chosen encounter's hunt starts, or a prompt with none chosen.
export function staticEncounterLine(s: StaticLocation | undefined): string {
  return s ? `${staticAnchorLine(s)}. The bot walks there and saves before the first attempt.` : 'Pick an encounter to see where the hunt starts.'
}

type AnchorHow = 'leftRight' | 'upDown' | 'spin'

// The Set anchor here query: a run on one axis with the range, or a spin with none.
export function anchorRequest(how: AnchorHow, range: number): { type: 'Run' | 'Spin'; xRange: number; yRange: number } {
  if (how === 'leftRight') return { type: 'Run', xRange: range, yRange: 0 }
  if (how === 'upDown') return { type: 'Run', xRange: 0, yRange: range }
  return { type: 'Spin', xRange: 0, yRange: 0 }
}

// The bot dropdown: every active bot playing the milestone's game, mid-hunt included, by position.
export function botsOf(state: BotDashboardState, game: string): { pos: number; name: string }[] {
  return Object.entries(state)
    .filter(([, s]) => s.gameFlavor === game)
    .map(([pos, s]) => ({ pos: Number(pos), name: s.name }))
    .sort((a, b) => a.pos - b.pos)
}

const ANCHOR_HINT = 'Reads where the selected bot stands and how it faces. Nothing is pressed. Saved on the milestone at once, for every game file that hunts it.'

// The headbutt Anchor section's line: the tree chosen for each game file, by number, or the tree the bot faces at Start.
export function treeLine(trees: TreeChoice[] | null | undefined): string {
  return trees?.length
    ? `Trees chosen: ${trees.map((t) => `${t.gameFile} tree ${t.tree + 1}`).join('; ')}`
    : 'No tree chosen: on each game file, Start headbutts the tree the bot is facing.'
}

const KIND_LABELS: Record<NonNullable<TreeOption['kind']>, string> = { CommonTree: 'Common', RareTree: 'Rare', SecretTree: 'Secret' }

// A tree list row's cells: its number, its kind on the bot's file (marked when it holds none of the rows still short), the
// species that kind gives, and the stand.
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

// The count key the backend uses for a row.
function rowKey(p: PhasePokemonInfo): string {
  return p.requireSpecificForm ? p.formCode : `#${p.speciesId}`
}

const isTimed = (times: PlanTime[]): boolean => times.length === 1 || times.length === 2

// A milestone made from game data, until Save. Changing the preset or the version replaces only the seed, so typed amounts,
// removals and added rows stay; changing the location starts over.
export interface Draft {
  // The seed's location id
  location: string
  // Null: both versions
  version: RomVersion | null
  preset: GoalPreset
  // The last seed fetched for location, version and preset
  seed: SeedRow[]
  // Amounts typed by hand, by row key
  edited: Record<string, number>
  // Hide ticks changed by hand, by row key
  editedHide: Record<string, boolean>
  // Keys of seed rows removed by hand
  removed: string[]
  // Rows added by hand, drawn after the seed rows
  added: PhasePokemonInfo[]
}

// The rows to show and save: the seed rows not removed, at the typed amount and Hide tick if any, then the added rows.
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

export function savePayload(form: PhaseInfo, draft: Draft | null, gameName: string, name: string): PhaseInfo {
  return draft
    ? { ...form, gameName, name, location: draft.location, pokemon: draftRows(draft) }
    : { ...form, gameName, name }
}

const PRESET_LABELS: Record<GoalPreset, string> = {
  None: 'None (all 0)',
  LivingDex: 'Living dex',
  FemaleForms: 'Female forms',
  VersionExclusives: 'Version exclusives'
}

// The card's pill colours, by marker
const PILL_COLORS: Record<string, string> = {
  morning: 'text-amber-300 border-amber-300/40',
  day: 'text-sky-300 border-sky-300/40',
  night: 'text-violet-300 border-violet-300/40',
  'all day': 'text-slate-400 border-card-border'
}

const INPUT = 'bg-card-border text-white text-xs rounded px-2 py-1 border border-slate-600 focus:outline-none focus:border-indigo-500 placeholder-slate-500 disabled:opacity-50'
const SELECT = 'bg-card-border text-white text-sm rounded px-2 py-1.5 border border-slate-600 focus:outline-none focus:border-indigo-500'
// A hidden row's name and form code are greyed, as in the mock; important, as Tailwind emits INPUT's text-white after slate.
const hiddenText = (row: EditorRow): string => (row.pokemon.hidden ? '!text-slate-500' : '')
const BUTTON = 'text-xs px-2 py-1 rounded border border-slate-600 text-slate-300 hover:text-white disabled:opacity-50'

const EMPTY_POKEMON = (): PhasePokemonInfo => ({
  name: '',
  speciesId: 0,
  amount: 1,
  formCode: '',
  hasFemaleForm: false,
  requireSpecificForm: false,
  hidden: false
})

const EMPTY_PHASE = (gameName: string, phaseName: string): PhaseInfo => ({
  gameName,
  name: phaseName,
  pokemon: [EMPTY_POKEMON()],
  isStatic: false,
  location: null,
  gameFiles: [],
  archived: false
})

// One drawn row: a saved milestone's, a draft's seed row (only its amount is typed) or a draft's added row.
interface EditorRow {
  key: string
  pokemon: PhasePokemonInfo
  // Undefined for a row with no location data: drawn with empty When and Version cells
  mark: { version: RomVersion | null; times: PlanTime[] } | undefined
  seeded: boolean
  patch: (patch: Partial<PhasePokemonInfo>) => void
  remove: () => void
}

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

export function MilestoneEditorTab(): JSX.Element {
  const { config, signalR } = useAppContext()
  const apiUrl = config?.apiUrl ?? ''

  // ── selection state ──────────────────────────────────────────
  const [metadata, setMetadata] = useState<AdminMetadata | null>(null)
  const [roms, setRoms] = useState<GameRomInfo[]>([])
  const [locations, setLocations] = useState<LocationOption[]>([])
  const [selectedGame, setSelectedGame] = useState<string>('')
  const [selectedPhase, setSelectedPhase] = useState<string>('')
  const [isNewPhase, setIsNewPhase] = useState(false)
  const [newPhaseName, setNewPhaseName] = useState('')

  // ── editor state ─────────────────────────────────────────────
  const [form, setForm] = useState<PhaseInfo | null>(null)
  // The form as last rendered, for the Attach and Detach handler to check after its round trips; written only by render,
  // read only on the UI thread.
  const openForm = useRef<PhaseInfo | null>(null)
  openForm.current = form
  // Set while a new milestone is made from game data; its rows are drawn from it, not from form
  const [draft, setDraft] = useState<Draft | null>(null)
  // A saved milestone's markers and version marks, by row key; null without a location
  const [savedLocation, setSavedLocation] = useState<MilestoneLocation | null>(null)
  const [suggested, setSuggested] = useState<string | null>(null)
  const [attachChoice, setAttachChoice] = useState('')
  const [loadingPhase, setLoadingPhase] = useState(false)
  const [saving, setSaving] = useState(false)
  // The Anchor section. Set, Pick and Clear are disabled while a Save or one of them is in flight and Save while any of them
  // is, so none lands between a Save's read and write of the milestone, and one Pick or Clear runs at a time, since
  // SetTreeAsync reads the choices, awaits Mongo and writes them back (PhaseInfoService's phaseInfos comment).
  const [bots, setBots] = useState<BotDashboardState>({})
  const [anchorBot, setAnchorBot] = useState('')
  const [anchorHow, setAnchorHow] = useState<AnchorHow>('leftRight')
  const [anchorRange, setAnchorRange] = useState(3)
  const [anchoring, setAnchoring] = useState(false)
  // At a headbutt location, the chosen bot's game file and its trees; null until read
  const [treeList, setTreeList] = useState<{ gameFileName: string; trees: TreeOption[] } | null>(null)
  // Replaces the hint after a Set, Pick or Clear, or a refused tree list; null shows the hint
  const [anchorMsg, setAnchorMsg] = useState<{ msg: string; isError: boolean } | null>(null)
  const [feedback, setFeedback] = useState<{ msg: string; isError: boolean } | null>(null)

  const showFeedback = (msg: string, isError = false): void => {
    setFeedback({ msg, isError })
    if (!isError) setTimeout(() => setFeedback(null), 3000)
  }

  const showLocation = (data: PhaseInfoResponse): void => {
    setSavedLocation(data.location)
    setSuggested(data.suggestedLocation)
    setAttachChoice(data.suggestedLocation ?? '')
  }

  // Load metadata on mount
  useEffect(() => {
    if (!apiUrl) return
    api.getMetadata(apiUrl)
      .then((r) => r.json())
      .then((data: AdminMetadata) => {
        setMetadata(data)
        const firstGame = Object.keys(data.games ?? {})[0] ?? ''
        setSelectedGame(firstGame)
        const firstPhase = data.games[firstGame]?.phases[0]?.name ?? ''
        setSelectedPhase(firstPhase)
      })
      .catch((err) => showFeedback(err instanceof Error ? err.message : 'Failed to load metadata', true))
    api.getAllGames(apiUrl)
      .then((r) => r.json())
      .then((data: GameRomInfo[]) => setRoms(data))
      .catch((err) => showFeedback(err instanceof Error ? err.message : 'Failed to load the game files', true))
  }, [apiUrl])

  // The bots the Anchor section offers, kept current as Bot Control keeps its cards
  useEffect(() => {
    if (!apiUrl) return
    api.getDashboardState(apiUrl)
      .then((r) => {
        if (!r.ok) throw new Error(`Server returned ${r.status} for the bots`)
        return r.json()
      })
      .then((data: BotDashboardState) => setBots(data))
      .catch((err) => showFeedback(err instanceof Error ? err.message : 'Failed to load the bots', true))
  }, [apiUrl])

  useEffect(() => {
    if (!signalR) return
    return signalR.onDashboardState((state: BotDashboardState) => setBots(state))
  }, [signalR])

  // The game's locations, for "New from game data" and for attaching
  useEffect(() => {
    if (!apiUrl || !selectedGame) return
    setLocations([])
    api.getLocations(apiUrl, selectedGame)
      .then((r) => {
        if (!r.ok) throw new Error(`Server returned ${r.status} for the locations`)
        return r.json()
      })
      .then((data: LocationOption[]) => setLocations(data))
      .catch((err) => showFeedback(err instanceof Error ? err.message : 'Failed to load the locations', true))
  }, [apiUrl, selectedGame])

  // Load phase info when selection changes (and not creating new)
  useEffect(() => {
    if (!apiUrl || !selectedGame || !selectedPhase || isNewPhase) return
    const controller = new AbortController()
    setForm(null)
    setLoadingPhase(true)
    api.getPhaseInfo(apiUrl, selectedGame, selectedPhase, controller.signal)
      .then((r) => {
        if (!r.ok) throw new Error(`Server returned ${r.status}`)
        return r.json()
      })
      .then((data: PhaseInfoResponse) => {
        setForm(data.phaseInfo)
        showLocation(data)
      })
      .catch((err) => {
        if (err instanceof Error && err.name === 'AbortError') return
        showFeedback(err instanceof Error ? err.message : 'Failed to load milestone', true)
      })
      .finally(() => setLoadingPhase(false))
    return () => controller.abort()
  }, [apiUrl, selectedGame, selectedPhase, isNewPhase])

  // Refetch the seed on each change of location, version or preset. A response is kept only while the draft still asks for
  // it, so a slow one for an earlier choice is dropped.
  const seedLocation = draft?.location
  const seedVersion = draft?.version
  const seedPreset = draft?.preset
  useEffect(() => {
    if (!apiUrl || seedLocation === undefined || seedVersion === undefined || seedPreset === undefined) return
    api.getSeed(apiUrl, selectedGame, seedLocation, seedPreset, seedVersion)
      .then(async (r) => {
        if (!r.ok) throw new Error((await r.text()) || `Server returned ${r.status}`)
        return r.json()
      })
      .then((data: { name: string; location: string; rows: SeedRow[] }) => setDraft((d) =>
        d && d.location === seedLocation && d.version === seedVersion && d.preset === seedPreset ? { ...d, seed: data.rows } : d))
      .catch((err) => showFeedback(err instanceof Error ? err.message : 'Failed to load the game data', true))
  }, [apiUrl, selectedGame, seedLocation, seedVersion, seedPreset])

  const handleGameChange = (game: string): void => {
    setSelectedGame(game)
    const firstPhase = metadata?.games[game]?.phases[0]?.name ?? ''
    setSelectedPhase(firstPhase)
    setIsNewPhase(false)
    setNewPhaseName('')
    setDraft(null)
    setAnchorBot('')
    setAnchorMsg(null)
  }

  const handleSelectPhase = (phase: string): void => {
    setSelectedPhase(phase)
    setIsNewPhase(false)
    setNewPhaseName('')
    setDraft(null)
    setFeedback(null)
    setAnchorMsg(null)
  }

  const handleNewPhase = (): void => {
    setIsNewPhase(true)
    setSelectedPhase('')
    setNewPhaseName('')
    setForm(EMPTY_PHASE(selectedGame, ''))
    setDraft(null)
    setSavedLocation(null)
    setFeedback(null)
    setAnchorMsg(null)
  }

  // A new location starts the draft over, its name prefilled; the version and preset stay.
  const startDraft = (location: LocationOption): void => {
    setDraft((d) => ({ location: location.id, version: d?.version ?? null, preset: d?.preset ?? 'LivingDex', seed: [], edited: {}, editedHide: {}, removed: [], added: [] }))
    setNewPhaseName(location.name)
  }

  const handleNewFromData = (): void => {
    handleNewPhase()
    startDraft(locations[0])
  }

  const handleNewPhaseNameChange = (name: string): void => {
    setNewPhaseName(name)
    setForm((prev) => prev ? { ...prev, name } : null)
  }

  // Attach and detach change only the location: the reread replaces form.location and the markers, so unsaved row edits stay.
  const handleLocation = async (locationId: string | null): Promise<void> => {
    setFeedback(null)
    try {
      const r = locationId
        ? await api.attachLocation(apiUrl, selectedGame, selectedPhase, locationId)
        : await api.detachLocation(apiUrl, selectedGame, selectedPhase)
      if (!r.ok) throw new Error((await r.text()) || `Server returned ${r.status}`)
      const reread = await api.getPhaseInfo(apiUrl, selectedGame, selectedPhase, new AbortController().signal)
      if (!reread.ok) throw new Error(`Server returned ${reread.status}`)
      const data = await reread.json() as PhaseInfoResponse
      if (!openForm.current || !sameMilestone(openForm.current, data.phaseInfo)) return
      // The backend keeps the anchor and drops the tree choices when the location changes; both are taken from the reread.
      setForm((prev) => prev && { ...prev, location: data.phaseInfo.location, anchor: data.phaseInfo.anchor, trees: data.phaseInfo.trees })
      showLocation(data)
    } catch (err) {
      showFeedback(err instanceof Error ? err.message : 'Failed to change the location', true)
    }
  }

  // Set and Clear save at once and change only form.anchor, so unsaved edits stay; applied only while the same milestone is open.
  const handleAnchor = async (pos: number | null, hasSpot: boolean): Promise<void> => {
    const game = selectedGame
    const name = selectedPhase
    const { type, xRange, yRange } = anchorRequest(anchorHow, anchorRange)
    const stillOpen = (): boolean => !!openForm.current && openForm.current.gameName === game && openForm.current.name === name
    setAnchoring(true)
    setAnchorMsg(null)
    try {
      const r = pos !== null
        ? await api.setAnchor(apiUrl, game, name, pos, type, xRange, yRange)
        : await api.clearAnchor(apiUrl, game, name)
      if (!r.ok) throw new Error((await r.text()) || `Server returned ${r.status}`)
      const anchor = pos !== null ? await r.json() as MilestoneAnchor : null
      if (!stillOpen()) return
      setForm((prev) => prev && { ...prev, anchor })
      setAnchorMsg({
        msg: pos !== null
          ? `Saved. Read from bot #${pos}; nothing was pressed.`
          : hasSpot ? 'Cleared. The generated spot is used again.' : 'Cleared. Hunted where the bot stands.',
        isError: false
      })
    } catch (err) {
      if (stillOpen()) setAnchorMsg({ msg: err instanceof Error ? err.message : 'Failed to save the anchor', isError: true })
    } finally {
      setAnchoring(false)
    }
  }

  // Pick and Clear save the file's tree at once and change only form.trees, as handleAnchor changes form.anchor.
  const handleTree = async (gameFile: string, tree: number | null): Promise<void> => {
    const game = selectedGame
    const name = selectedPhase
    const stillOpen = (): boolean => !!openForm.current && openForm.current.gameName === game && openForm.current.name === name
    setAnchoring(true)
    setAnchorMsg(null)
    try {
      const r = tree !== null
        ? await api.pickTree(apiUrl, game, name, gameFile, tree)
        : await api.clearTree(apiUrl, game, name, gameFile)
      if (!r.ok) throw new Error((await r.text()) || `Server returned ${r.status}`)
      if (!stillOpen()) return
      setForm((prev) => prev && {
        ...prev,
        trees: [...(prev.trees ?? []).filter((c) => c.gameFile !== gameFile), ...(tree !== null ? [{ gameFile, tree }] : [])]
      })
      setAnchorMsg({
        msg: tree !== null ? `Saved. Tree ${tree + 1} for ${gameFile}.` : `Cleared. ${gameFile} headbutts the tree its bot is facing at Start.`,
        isError: false
      })
    } catch (err) {
      if (stillOpen()) setAnchorMsg({ msg: err instanceof Error ? err.message : 'Failed to save the tree', isError: true })
    } finally {
      setAnchoring(false)
    }
  }

  // ── pokemon list helpers ──────────────────────────────────────
  const updatePokemon = (idx: number, patch: Partial<PhasePokemonInfo>): void => {
    setForm((prev) => {
      if (!prev) return prev
      const pokemon = prev.pokemon.map((p, i) => i === idx ? { ...p, ...patch } : p)
      return { ...prev, pokemon }
    })
  }

  const addPokemon = (): void => {
    if (draft) setDraft((d) => d && { ...d, added: [...d.added, EMPTY_POKEMON()] })
    else setForm((prev) => prev ? { ...prev, pokemon: [...prev.pokemon, EMPTY_POKEMON()] } : prev)
  }

  const removePokemon = (idx: number): void => {
    setForm((prev) => {
      if (!prev) return prev
      return { ...prev, pokemon: prev.pokemon.filter((_, i) => i !== idx) }
    })
  }

  // ── save ─────────────────────────────────────────────────────
  const handleSave = async (): Promise<void> => {
    if (!form) return
    const phaseName = isNewPhase ? newPhaseName.trim() : selectedPhase
    if (!phaseName) { showFeedback('Milestone name is required', true); return }
    if (isNewPhase && nameTaken(availablePhases, phaseName)) {
      showFeedback(`A milestone named "${phaseName}" already exists; choose another name.`, true)
      return
    }
    // An empty milestone is legitimate: with no requirements UpdateMilestoneState treats it as
    // already satisfied, so it never blocks a run. That makes it the catch-all bucket for training,
    // keeping those encounters out of a real milestone's phase counters.

    setSaving(true)
    setFeedback(null)
    try {
      const payload = savePayload(form, draft, selectedGame, phaseName)
      const res = await api.updatePhaseInfo(apiUrl, selectedGame, phaseName, payload)
      if (!res.ok) {
        const text = await res.text()
        throw new Error(text || `Server returned ${res.status}`)
      }
      const saved = await res.json() as PhaseInfo
      setForm(saved)
      showFeedback(`Saved "${phaseName}" successfully`)
      // Refresh metadata so new phase appears in dropdown
      if (isNewPhase) {
        const metaRes = await api.getMetadata(apiUrl)
        if (metaRes.ok) {
          const data = await metaRes.json() as AdminMetadata
          setMetadata(data)
        }
        setIsNewPhase(false)
        setSelectedPhase(phaseName)
        setNewPhaseName('')
        setDraft(null)
      }
    } catch (err) {
      showFeedback(err instanceof Error ? err.message : 'Save failed', true)
    } finally {
      setSaving(false)
    }
  }

  const availableGames = Object.keys(metadata?.games ?? {})
  const availablePhases = selectedGame ? (metadata?.games[selectedGame]?.phases ?? []) : []
  const selectedPhaseInfo = availablePhases.find((p) => p.name === selectedPhase)
  // A seeded milestone's Pokémon are locked; its game files, Archived and location are not.
  const isReadOnly = !isNewPhase && (selectedPhaseInfo?.isStatic ?? form?.isStatic ?? false)
  const gameRoms = roms.filter((r) => r.flavor === selectedGame)
  const locationName = (id: string): string => locations.find((l) => l.id === id)?.name ?? id
  const location = locations.find((l) => l.id === form?.location)
  const gameBots = botsOf(bots, selectedGame)
  // A bot that has closed since it was chosen is no longer offered.
  const botChoice = gameBots.some((b) => String(b.pos) === anchorBot) ? anchorBot : ''
  const headbutt = !isNewPhase && location?.modality === 'Headbutt'
  const staticAt = locations.find((l) => l.id === (isNewPhase ? draft?.location : form?.location))?.static ?? null
  const treeLocation = form?.location

  // E-9: at a headbutt location, the chosen bot's trees, read again for each milestone, location and bot; a slow answer for
  // an earlier choice is dropped.
  useEffect(() => {
    setTreeList(null)
    if (!apiUrl || !headbutt || botChoice === '') return
    let current = true
    setAnchorMsg(null)
    api.getTrees(apiUrl, selectedGame, selectedPhase, Number(botChoice))
      .then(async (r) => {
        if (!r.ok) throw new Error((await r.text()) || `Server returned ${r.status}`)
        return r.json()
      })
      .then((data: { gameFileName: string; trees: TreeOption[] }) => { if (current) setTreeList(data) })
      .catch((err) => { if (current) setAnchorMsg({ msg: err instanceof Error ? err.message : 'Failed to read the trees', isError: true }) })
    return () => { current = false }
  }, [apiUrl, selectedGame, selectedPhase, treeLocation, headbutt, botChoice])
  // The file's choice, marked in the list; every other stored choice gets its own Clear, so it can be cleared without its bot.
  const chosenHere = treeList ? form?.trees?.find((c) => c.gameFile === treeList.gameFileName)?.tree : undefined
  const unlisted = (form?.trees ?? []).filter((c) => c.gameFile !== treeList?.gameFileName || !treeList.trees.some((t) => t.tree === c.tree))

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
            pokemon: { ...r, amount: draft.edited[key] ?? r.amount, hidden: draft.editedHide[key] ?? r.hidden },
            mark: r,
            seeded: true,
            patch: (patch) => {
              if (patch.amount !== undefined) setDraft((d) => d && { ...d, edited: { ...d.edited, [key]: patch.amount! } })
              if (patch.hidden !== undefined) setDraft((d) => d && { ...d, editedHide: { ...d.editedHide, [key]: patch.hidden! } })
            },
            remove: () => setDraft((d) => d && { ...d, removed: [...d.removed, key] })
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
    : (form?.pokemon ?? []).map((p, i): EditorRow => ({
        key: `row-${i}`,
        pokemon: p,
        mark: marks.get(rowKey(p)),
        seeded: false,
        patch: (patch) => updatePokemon(i, patch),
        remove: () => removePokemon(i)
      }))

  return (
    <div className="p-3 space-y-4">
      {/* Game + Phase selector */}
      <div>
        <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-400 mb-2">
          Select Milestone
        </h3>
        <div className="flex gap-2 flex-wrap">
          <select
            value={selectedGame}
            onChange={(e) => handleGameChange(e.target.value)}
            className={SELECT}
          >
            {availableGames.length === 0 && <option value="">Loading...</option>}
            {availableGames.map((g) => (
              <option key={g} value={g}>{g}</option>
            ))}
          </select>

          <select
            value={isNewPhase ? '' : selectedPhase}
            onChange={(e) => handleSelectPhase(e.target.value)}
            className={`flex-1 ${SELECT}`}
            disabled={!selectedGame}
          >
            {isNewPhase && <option value="">New milestone</option>}
            {availablePhases.map((p) => (
              <option key={p.name} value={p.name}>{p.name}</option>
            ))}
          </select>
          <button onClick={handleNewFromData} disabled={locations.length === 0} className={BUTTON}>New from game data</button>
          <button onClick={handleNewPhase} disabled={!selectedGame} className={BUTTON}>New empty</button>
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
                  <option key={p} value={p}>{PRESET_LABELS[p]}</option>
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
              onChange={(e) => handleNewPhaseNameChange(e.target.value)}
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
                <button onClick={() => handleLocation(null)} className={BUTTON}>Detach</button>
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
                  <button onClick={() => handleLocation(attachChoice)} disabled={!attachChoice} className={BUTTON}>
                    Attach to a location
                  </button>
                </div>
              </>
            )}
          </div>
        )}
      </div>

      {/* Pokemon list editor */}
      {loadingPhase ? (
        <p className="text-slate-500 text-sm">Loading milestone...</p>
      ) : form !== null ? (
        <div>
          <div className="flex items-center justify-between mb-2">
            <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-400">
              Pokémon
            </h3>
            {!isReadOnly && (
              <button
                onClick={addPokemon}
                className="text-xs px-2 py-1 bg-indigo-700 hover:bg-indigo-600 text-white rounded transition-colors"
              >
                + Add
              </button>
            )}
          </div>

          {rows.length === 0 ? (
            <p className="text-slate-500 text-sm">No Pokémon defined.</p>
          ) : (
            <table className="w-full text-xs">
              <thead>
                <tr className="text-left text-slate-500">
                  <th className="font-normal pb-1">Pokémon</th>
                  <th className="font-normal pb-1">When</th>
                  <th className="font-normal pb-1">Version</th>
                  {/* 0 is meaningful: the pokemon is tracked in the phase stats but not required,
                      so it never blocks the milestone and the bot never stops for it. */}
                  <th className="font-normal pb-1 w-16">Amount</th>
                  <th className="font-normal pb-1 w-16 text-center">Hide</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {rows.map((row) => (
                  <tr key={row.key} className="border-t border-slate-700/40 align-top">
                    <td className="py-1 pr-2 space-y-1">
                      <input
                        type="text"
                        value={row.pokemon.name}
                        onChange={(e) => row.patch({ name: e.target.value })}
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
                        className={`w-full ${INPUT}`}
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
              ? 'One row, at 1: the game gives this Pokémon once per save. Amount 0: shown and counted, never a target.'
              : 'Amount 0: shown and counted, never a target. Hide: not drawn on the counts card.'}
          </p>

          {/* FR-12: at a static location the tile is the encounter's, shown on a draft too, with nothing to set. */}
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

          {/* E-8: a new milestone has no Anchor section until its first Save. */}
          {!isNewPhase && !staticAt && (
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
                      <button onClick={() => handleTree(c.gameFile, null)} disabled={anchoring || saving} className={BUTTON}>
                        {`Clear ${c.gameFile}`}
                      </button>
                    </span>
                  ))}
                </div>
              ) : (
                anchorLines(form.anchor ?? null, location?.anchor ?? null, location?.modality ?? null).map((line, i) => (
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
                {!headbutt && (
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
                    <button
                      onClick={() => handleAnchor(Number(botChoice), !!location?.anchor)}
                      disabled={botChoice === '' || anchoring || saving}
                      className={BUTTON}
                    >
                      Set anchor here
                    </button>
                    {form.anchor && (
                      <button onClick={() => handleAnchor(null, !!location?.anchor)} disabled={anchoring || saving} className={BUTTON}>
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
                                <button onClick={() => handleTree(treeList.gameFileName, null)} disabled={anchoring || saving} className={BUTTON}>Clear</button>
                              </>
                            ) : (
                              <button onClick={() => handleTree(treeList.gameFileName, t.tree)} disabled={anchoring || saving} className={BUTTON}>Pick</button>
                            )}
                          </td>
                        </tr>
                      )
                    })}
                  </tbody>
                </table>
              )}
              <p className={`text-xs ${anchorMsg?.isError ? 'text-red-400' : 'text-slate-500'}`}>{anchorMsg?.msg ?? (headbutt ? TREE_HINT : ANCHOR_HINT)}</p>
            </div>
          )}

          <div className="pt-3 space-y-1">
            <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-400">Game files</h3>
            <div className="flex flex-wrap gap-x-3 gap-y-1">
              {gameRoms.map((rom) => (
                <label key={rom.handle} className="flex items-center gap-1.5 text-xs text-slate-300">
                  <input
                    type="checkbox"
                    checked={form.gameFiles.includes(rom.handle)}
                    onChange={(e) => setForm((prev) => prev && { ...prev, gameFiles: toggleFile(prev.gameFiles, rom.handle, e.target.checked) })}
                    className="accent-indigo-500"
                  />
                  {rom.handle}
                </label>
              ))}
            </div>
            <p className="text-xs text-slate-500">None ticked: offered on every game file.</p>
            <label className="flex items-center gap-1.5 text-xs text-slate-300">
              <input
                type="checkbox"
                checked={form.archived}
                onChange={(e) => setForm((prev) => prev && { ...prev, archived: e.target.checked })}
                className="accent-indigo-500"
              />
              Archived: hide from the launch form
            </label>
          </div>

          {/* Save button */}
          <div className="pt-2">
            <button
              onClick={handleSave}
              disabled={saving || anchoring}
              className="w-full px-3 py-2 bg-indigo-600 hover:bg-indigo-500 disabled:opacity-50 text-white text-sm rounded transition-colors font-medium"
            >
              {saving ? 'Saving...' : 'Save Milestone'}
            </button>
            {draft && <p className="mt-1 text-xs text-slate-500">Nothing is stored before Save.</p>}
          </div>
        </div>
      ) : null}

      {/* Feedback */}
      {feedback && (
        <div
          className={`text-xs rounded px-3 py-2 ${
            feedback.isError
              ? 'text-red-400 bg-red-900/20 border border-red-700/30'
              : 'text-green-400 bg-green-900/20 border border-green-700/30'
          }`}
        >
          {feedback.msg}
        </div>
      )}
    </div>
  )
}
