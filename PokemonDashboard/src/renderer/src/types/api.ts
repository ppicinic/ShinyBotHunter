import type { Appearance, RecentWindowSetting } from '../../../shared/windowContracts'

// ============================================================
// Static App Config (loaded from config.json via IPC)
// ============================================================

export interface AppConfig {
  backendUrl: string
  apiUrl: string
  /** How often to poll the encounter rate endpoint, in milliseconds. Default: 60000 (1 min) */
  encounterRatePollingIntervalMs: number
  cards: {
    phaseCard: { enabled: boolean }
    recentPokemonCard: { enabled: boolean }
    adminCard: { enabled: boolean }
  }
}

// ============================================================
// Dynamic Dashboard Config (received via SignalR ReceiveDashboardConfig)
// Matches C# DashboardConfig in DashboardConfig.cs
// ============================================================

export interface ActiveSubscription {
  game: string
  phase: string
  gameName?: string | null
  followsHunt?: boolean
}

export interface DashboardConfig {
  // C# GamePhase[] — each has game (GameFlavor enum) and phase (string)
  gamePhases: ActiveSubscription[]
  recentEncounterCount: number
  // C# RecentWindow[]: the named Recent Encounters windows, [] when none
  recentWindows: RecentWindowSetting[]
  pickupGameFiles: string[]
  // null until the backend's first push
  appearance: Appearance | null
}

// ============================================================
// Encounter data (received via SignalR RecieveEncounters)
// Matches C# GameEncounterResponse in PokemonPersistenceService.cs
// ============================================================

export interface PokemonCounts {
  encounters: number
  shinyEncounters: number
  shiniesCaught: number
}

export interface PhaseEncounterResponse {
  allPokemonCounts: PokemonCounts
  // C# Dictionary<string, PokemonCounts> — keyed by form code, so each form counts separately
  pokemonEncounters: Record<string, PokemonCounts>
  // Number of pokemon encountered since the last shiny seen for this milestone
  phaseCount: number
  // The waiting shiny's form code, `#species` and, when it has a gender, `#species;m` or `#species;f`; or empty: its catch is not yet checked
  waitingKeys: string[]
}

export interface CaughtPokemon {
  pokemon: PokemonData
  game: string
  id: string
  phase: string
  gameFileName: string
}

export interface RowCount {
  count: number
  caught: number
  fromLater: number
  fromEarlier: number
}

// C# GameEncounterResponseBase — base encounter data (game-level or game-file-level)
export interface GameEncounterResponseBase {
  allPokemonCounts: PokemonCounts
  // C# Dictionary<string, PokemonCounts> — keyed by form code, so each form counts separately
  pokemonEncounters: Record<string, PokemonCounts>
  // C# Dictionary<string, PhaseEncounterResponse> — JSON keys are phase name strings
  phaseEncounters: Record<string, PhaseEncounterResponse>
  // C# CaughtPokemon[] — caught shinies for this scope
  caughtPokemons: CaughtPokemon[]
  rowCounts: Record<string, RowCount>
}

export interface GameEncounterResponse extends GameEncounterResponseBase {
  // C# GameFlavor — the game set this response is for
  game: GameFlavor
  // C# RecentEncounter[] — the most recent encounters for this game set, newest first
  latestEncounters: RecentEncounter[]
  // C# Dictionary<string, GameEncounterResponseBase> — per-game-file encounter data
  gameSpecificResponse: Record<string, GameEncounterResponseBase>
}

// Matches C# RecentEncounter: number rises across all game sets, from 1 at each bot start, so it orders a merge of game sets
export interface RecentEncounter {
  number: number
  pokemon: PokemonData
}

// ============================================================
// Individual Pokemon data (received in latestEncounters array)
// Matches C# PokemonData in Pokemon/PokemonData.cs
// ============================================================

export interface PokemonData {
  pid: number
  checksum: number
  species: number
  gender: number
  formCode: string
  name: string
  formIndex: number
  heldItem: number
  otId: number
  tid: number
  sid: number
  ability: number
  move1: number
  move2: number
  move3: number
  move4: number
  nickname: string
  otName: string
  nature: number
  level: number
  hp: number
  attack: number
  defense: number
  speed: number
  spAttack: number
  spDefense: number
  // Computed fields (C# computed properties serialized to JSON)
  ivHp: number
  ivAtk: number
  ivDef: number
  ivSpe: number
  ivSpAtk: number
  ivSpDef: number
  shinyValue: number
  isShiny: boolean
}

// ============================================================
// Phase info (fetched from REST API /api/phaseinfo/{game}/{phase})
// Matches C# PhaseInfo / PhasePokemonInfo
// ============================================================

export interface PhasePokemonInfo {
  name: string
  speciesId: number
  amount: number
  formCode: string
  requireSpecificForm: boolean
  gender?: 0 | 1 | 2
  // Derived server-side: lets a male form be told apart from a genderless one, which the form code
  // alone cannot express (only ";f" is ever appended).
  hasFemaleForm: boolean
  // Not drawn on the counts card; false when stored without it
  hidden: boolean
  coveredBy?: CoverCap[] | null
}

export interface CoverCap {
  speciesId: number
  upTo: number
}

export interface RowDefault {
  name: string
  amount: number
  coveredBy: CoverCap[]
  spareFrom?: string | null
  spareGender?: 1 | 2 | null
}

export interface PhaseInfo {
  gameName: string
  name: string
  pokemon: PhasePokemonInfo[]
  isStatic: boolean
  // A location id ("34-land"), or null for none
  location: string | null
  // The game files it is offered on; empty is every file
  gameFiles: string[]
  // Hidden from the launch form only
  archived: boolean
  // Set on this milestone, used on every game file before the generated spot; null or absent when none. Written only by the
  // anchor routes: a Save keeps the stored one whatever it posts.
  anchor?: MilestoneAnchor | null
  // At a headbutt location, the tree chosen per game file; null or absent when none. Written only by the tree routes.
  trees?: TreeChoice[] | null
  evolutionsCover?: boolean
}

// Matches C# TreeChoice (Goal.cs): tree is the 0-based index in the location's tree list, shown as tree + 1.
export interface TreeChoice {
  gameFile: string
  tree: number
}

// GET /api/milestones/{game}/{name}/trees?pos=N, a row of TreeOption (HeadbuttTrees.cs) with the species by name: the trees
// with a stand, useful first. kind is null for a tree that gives no Pokémon on this file, and species is then empty.
export interface TreeOption {
  tree: number
  kind: 'CommonTree' | 'RareTree' | 'SecretTree' | null
  species: string[]
  stand: Anchor
  facing: MilestoneAnchor['facing']
  useful: boolean
}

// Returned by GET /api/phaseinfo/{game}/{phase}[/{gameFileName}]
// Matches the response of GetPhaseInfo in PhaseMetadataController.cs; only the fields the card reads
export interface PhaseInfoResponse {
  phaseInfo: PhaseInfo
  // The card's name of each phaseInfo.pokemon row, in the same order: "Unown (A)" for a letter row
  rowNames: string[]
  data: GameEncounterResponse
  // Null for a milestone with no location, or a file whose ROM version is not known
  location: MilestoneLocation | null
  // The location the editor offers to attach a milestone with none to; null when it has one or there is no suggestion
  suggestedLocation: string | null
}

// The location block of PhaseInfoResponse: one row per phaseInfo.pokemon row, in the same order
export interface MilestoneLocation {
  rows: {
    key: string
    // The only version the species is met in here; null when both
    version: RomVersion | null
    // When the species can be met here, in Morning, Day, Night order; empty when not at all
    times: PlanTime[]
    // The expected share now; null when there are no shares
    share: number | null
    hiddenNow: boolean
  }[]
}

// A row of GET /api/milestones/{game}/locations/{locationId}/seed: the row to save, plus the only version it is met in
// (null: both) and when it is met, in Morning, Day, Night order
export interface SeedRow {
  name: string
  speciesId: number
  amount: number
  formCode: string
  requireSpecificForm: boolean
  hasFemaleForm: boolean
  hidden: boolean
  version: RomVersion | null
  times: PlanTime[]
}

// ============================================================
// Subscription state (internal frontend state)
// ============================================================

export interface SubscriptionState {
  game: string
  phase: string
  gameName: string | null
  encounterData: GameEncounterResponse | null
  rowCounts: Record<string, RowCount>
  phaseInfo: PhaseInfo | null
  rowNames: string[]
  location: MilestoneLocation | null
  // The endpoint does not know the milestone, so the card says so instead of loading forever
  notFound: boolean
}

// ============================================================
// Admin metadata (fetched from REST API GET /api/metadata)
// Matches C# AdminMetadata / GameMetadata in AdminController.cs
// ============================================================

export interface GameMetadata {
  // Full PhaseInfo objects — includes name, gameName, pokemon, isStatic
  phases: PhaseInfo[]
}

export interface AdminMetadata {
  // key = game name (e.g. "HGSS")
  games: Record<string, GameMetadata>
  // Backend ApplicationSettings.EnableMacroRecording — gates the dev-mode recorder tab.
  macroRecordingEnabled: boolean
}

// ============================================================
// Milestone picker (GET /api/bot/milestones/{pos})
// Matches C# PickerMilestone (MilestonePicker.cs) and BotMilestones (ViewRecords.cs)
// ============================================================

export type Modality = 'Land' | 'Surf' | 'OldRod' | 'GoodRod' | 'SuperRod' | 'RockSmash' | 'Headbutt' | 'BugContest' | 'Static'

// Matches C# RomVersion (RomInfo.cs)
export type RomVersion = 'HeartGold' | 'SoulSilver' | 'Ruby' | 'Sapphire' | 'Diamond' | 'Pearl' | 'Platinum'

// GET /api/milestones/{game}/locations: one entry per location id, by modality then name
export interface LocationOption {
  id: string
  name: string
  modality: Modality
  // Set on a land table's entry with that sound playing on the radio (HGSS); null on every other entry
  sound: 'HoennSound' | 'SinnohSound' | null
  // The first version's generated spot, identical across versions today, and at a rod place the way it faces; null with none
  anchor: Anchor | null
  facing?: 'Up' | 'Down' | 'Left' | 'Right' | null
  // The entry at a static location; null or absent on every other
  static?: StaticLocation | null
}

// Matches C# StaticLocation (Milestone.cs): a static location's entry in static-encounters.json.
export interface StaticLocation {
  name: string
  choice: string
  kind: 'Gift' | 'Egg'
  species: number
  anchor: Anchor
  facing: 'Up' | 'Down' | 'Left' | 'Right'
  walkable: boolean
}

// Matches C# Anchor (Milestone.cs): a tile on game map `map`, run left-right xRange or up-down yRange tiles each way, or with both 0 a spin.
export interface Anchor {
  map: number
  x: number
  y: number
  xRange: number
  yRange: number
}

// Matches C# MilestoneAnchor (Goal.cs): the anchor and the way the bot faced when it was set ('None' for a generated one).
export interface MilestoneAnchor {
  anchor: Anchor
  facing: 'Up' | 'Down' | 'Left' | 'Right' | 'None'
}

export interface PickerMilestone {
  // A saved milestone's name. Sent as PhaseName at Start.
  name: string
  // Its location's modality on this file's version; null with no location.
  modality: Modality | null
  huntable: boolean
  complete: boolean
  // Where the hunt starts on this file; null is hunted where the bot stands.
  anchor: Anchor | null
  // True when the anchor is set on this milestone, false when it is the generated one; at a headbutt location, true when
  // the tree is chosen for this file.
  anchorSet: boolean
  // At a headbutt location the tree chosen for this file, 0-based; null elsewhere and when none is chosen. A chosen tree
  // with no stand any more has this set and anchor null. Optional: the Plan Editor's list has none.
  tree?: number | null
  // At a static location the Static Encounter drop-down's value for it, null elsewhere. Bot Control's list and the Plan Editor's both set it.
  choice?: string | null
}

export interface BotMilestones {
  gameFileName: string
  // The saved milestones ticked for this file, or for none, and not archived; natural order by name.
  milestones: PickerMilestone[]
}

export interface ResyncChange {
  from: string | null
  to: string
  caughtAs: string | null
  milestone: string
  pid: string
}

export interface ResyncDraft {
  changes: ResyncChange[]
  matching: number
  notFound: number
  stored: boolean
}

// ============================================================
// Detected ROMs (GET /api/getAllGames, POST /api/refreshGames)
// Matches C# GameRomInfo in AdminController.cs
// ============================================================

export interface GameRomInfo {
  // The ROM's base filename. This is the value to post back as GameName — it says which
  // file an emulator opens, and the bot copies a ROM per instance so each gets its own save.
  handle: string
  // Everything below is read from the ROM header, not the filename.
  console: string
  flavor: string | null
  gameName: string
  gameCode: string
  language: string
  revision: number
  displayName: string
  revisionSupport: string
}

/**
 * Label for a ROM in a picker: the filename, which is what the user picked it by. The header's
 * game name and revision used to be appended to disambiguate per-instance copies, but the handle
 * already does that -- copies differ only by filename -- so the suffix was noise on every row.
 */
export function romLabel(rom: GameRomInfo): string {
  return rom.handle
}

// ============================================================
// Macro recorder types (dev mode)
// Matches C# MacroRecordResult / MacroRecordStatus in MacroRecordingService.cs
// ============================================================

export interface MacroRecordResult {
  yaml: string
  frameCount: number
  stepCount: number
}

export interface MacroRecordStatus {
  recording: boolean
  runCount: number
  frameCount: number
}

// Matches C# LocationInfo in LocationService.cs.
// mapId is the raw game map id — the value Pathfind and the M. warp guard use.
// botMapId is the shared internal layout id, null when the raw id is not in the lookup table.
export interface LocationInfo {
  mapId: number
  botMapId: number | null
  internalName: string | null
  x: number
  y: number
  facing: number
  facingName: string
}

// ============================================================
// Bot control types (fetched from REST API GET /api/getTopLevelActions)
// Matches C# EventArgumentOptions (BotDtos.cs) / NewEventArguments (NewEventArguments.cs)
// Note: the API returns an array of EventArgumentOptions
// ============================================================

export type ConditionType = 'Eq' | 'Neq'

// Matches C# TrainType enum in GameState.cs
export type TrainType = 'None' | 'Standard' | 'Switch'

// Matches C# EncounterType enum
export type EncounterType = 'Spin' | 'Run' | 'Headbutt' | 'FishOldRod' | 'FishGoodRod' | 'FishSuperRod'

export interface Condition {
  conditionType: ConditionType
  name: string
  value: string
}

export interface ConditionalParameter {
  condition: Condition
  name: string
  hideIfConditionNotMet: boolean
  // Must be filled before the action can start, while its condition holds.
  required?: boolean
}

export interface EventArgumentOptions {
  name: string
  requiredParameters?: string[]
  optionalParameters?: string[]
  conditionalParameters?: ConditionalParameter[]
  // Present on actions that take a list of legs. Its fields are rendered once per leg.
  legParameters?: EventArgumentOptions
  // When present, the legs are only offered while this holds.
  legCondition?: Condition
  // When present, the GameName dropdown offers only the ROMs this admits.
  gameFilter?: GameFilter | null
  // Parameter name to choice to the reason it is unavailable; null when nothing is disabled.
  disabledChoices?: Record<string, Record<string, string>> | null
  // Parameter name to the values it allows, rendered as a dropdown; null when the server offers no list.
  choices?: Record<string, string[]> | null
  // Mode value to parameter name to the values it allows under that Mode, in place of choices' list; null when none.
  modeChoices?: Record<string, Record<string, string[]>> | null
}

// Matches C# GameFilter in BotDtos.cs. testedOnly admits only ROMs whose revisionSupport is "Tested".
export interface GameFilter {
  flavor: string
  testedOnly: boolean
}

// Matches C# NewEventLegArguments in NewEventArguments.cs -- one leg of a chained action.
export interface NewEventLegArguments {
  phaseName?: string
  targetType?: string
  encounterType?: EncounterType
  xRange?: number
  yRange?: number
  trainType?: TrainType
  targetLevel?: number
  // 1-based party slot of the battler to swap to, Switch train mode only
  switchSlot?: number
  // Take the Pickup Pokémon's held items after a won battle; sent only with a train mode
  pickup?: boolean
  catchShinies?: boolean
}

// Matches C# PartySlotInfo record in ViewRecords.cs (GET /api/bot/getParty/{pos})
export interface PartySlotInfo {
  slot: number
  name: string
  level: number
  hp: number
  maxHp: number
  isShiny: boolean
}

export interface PhoneStonesFirst {
  giver: string
  stone: string
  stones: number
  then: string
  hours: number
}

export interface PhoneStonesEstimate {
  hours: number
  first: PhoneStonesFirst | null
  notRegistered: string[]
}

// Matches C# EmulatorState record in ViewRecords.cs
export interface EmulatorState {
  name: string
  // C# EventState name, e.g. 'Waiting'
  eventState: string
  gameFlavor: GameFlavor
}

// Matches C# GameFlavor enum in GameIdentity/GameFlavor.cs
export type GameFlavor = 'HGSS' | 'RS' | 'DP' | 'Pt'

// Bot dashboard state returned by GET /api/bot/getDashboardState,
// POST /api/startTopLevelAction, and POST /api/bot/cancelAction.
// Maps emulator position (int) -> EmulatorState
// JSON keys are numbers serialized as strings by System.Text.Json
export type BotDashboardState = Record<number, EmulatorState>

// ============================================================
// The preset a milestone's seed is filled by (GET /api/milestones/{game}/locations/{locationId}/seed)
// Matches C# GoalPreset (GoalPresets.cs)
// ============================================================

export type GoalPreset = 'None' | 'LivingDex' | 'FemaleForms' | 'VersionExclusives' | 'LivingDexFemale'

// ============================================================
// Saved plans: GET /api/plans/steps, GET /api/plans/{game}, and GET, PUT, DELETE and POST .../rename?to= on /api/plans/{game}/{name}
// Matches C# PlanStep and Plan (BotEvents/Plans/HuntPlan.cs)
// ============================================================

// The SlotCondition values a rule uses: morning 4 to 10, day 10 to 20, night 20 to 4.
export type PlanTime = 'Morning' | 'Day' | 'Night'

// C# DayOfWeek as JsonStringEnumConverter writes it.
export type Weekday = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday'

// A step's body: exactly the Start body Bot Control posts for that action, eventName included; null for every unset field.
export type StepArguments = { eventName: string } & Record<string, unknown>

// An empty times or weekdays matches any.
export interface PlanStep {
  times: PlanTime[]
  weekdays: Weekday[]
  arguments: StepArguments
}

// Rules are checked in order and the first match wins; default runs when none matches. A PUT's game and name are the route's.
export interface Plan {
  game: GameFlavor
  name: string
  rules: PlanStep[]
  default: StepArguments
  endWhenComplete: boolean
}
