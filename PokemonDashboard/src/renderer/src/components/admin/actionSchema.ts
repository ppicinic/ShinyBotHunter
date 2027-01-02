import type { Condition, ConditionalParameter, EncounterType, EventArgumentOptions, GameRomInfo, Modality, NewEventLegArguments, PhoneStonesEstimate, StepArguments, TrainType, Weekday } from '../../types/api'

// Maps internal parameter names to user-friendly display labels
const PARAM_DISPLAY_NAMES: Record<string, string> = {
  PhaseName: 'Milestone',
  GameName: 'Game',
  TargetType: 'Target Type',
  SoundOn: 'Sound On',
  EncounterType: 'Encounter Type',
  xRange: 'X Range',
  yRange: 'Y Range',
  TrainType: 'Train Type',
  TargetLevel: 'Target Level (101 = no end)',
  SwitchSlot: 'Battler',
  Mode: 'Game',
  HuntPlan: 'Plan',
  StaticEncounter: 'Static Encounter',
  LeafStones: 'Leaf Stones',
  FireStones: 'Fire Stones',
  CatchShinies: 'Catch shinies automatically',
}
export const getParamLabel = (param: string): string => PARAM_DISPLAY_NAMES[param] ?? param

/** Seed value for a freshly-discovered parameter. TrainType must default to 'None' rather than ''
 *  so the Neq condition guarding TargetLevel starts out unmet. */
function defaultParamValue(param: string): string {
  switch (param.toLowerCase()) {
    case 'soundon':
      return 'false'
    case 'xrange':
    case 'yrange':
      return '0'
    case 'traintype':
      return 'None'
    case 'switchslot':
      return '2'
    default:
      return ''
  }
}

/** Evaluate whether a condition is met given the current param values. */
export function isConditionMet(condition: Condition, params: Record<string, string>): boolean {
  if (condition.conditionType === 'Eq') {
    return params[condition.name] === condition.value
  }
  if (condition.conditionType === 'Neq') {
    return params[condition.name] !== condition.value
  }
  return false
}

/** Seed values for every parameter a schema declares. */
export function initialParamsFor(schema: EventArgumentOptions): Record<string, string> {
  const params: Record<string, string> = {}
  schema.requiredParameters?.forEach((param) => {
    params[param] = ''
  })
  schema.optionalParameters?.forEach((param) => {
    params[param] = defaultParamValue(param)
  })
  schema.conditionalParameters?.forEach((cp) => {
    params[cp.name] = defaultParamValue(cp.name)
  })
  return params
}

export const STONE_PARAMS = ['LeafStones', 'FireStones']

export function stonesAsked(params: Record<string, string>): boolean {
  const ticked = STONE_PARAMS.map((p) => params[p]).filter(Boolean)
  return ticked.length > 0 && ticked.every((amount) => /^[1-9]\d?$/.test(amount))
}

export function estimateText({ hours, first, notRegistered }: PhoneStonesEstimate): string {
  if (hours === 0) return 'The bag already holds enough.'
  if (first) {
    const stones = `${first.stones} ${first.stone} Stone${first.stones === 1 ? '' : 's'}`
    const missing = notRegistered.length > 1 ? ` Not registered yet: ${notRegistered.join(' and ')}.` : ''
    return `About ${first.hours} hours. Quicker: ${first.giver} alone for ${stones}, then register ${first.then}.${missing}`
  }
  if (notRegistered.length === 0) return `About ${hours} hours.`
  const owners = notRegistered.map((name) => `${name}'s`).join(' and ')
  return `About ${hours} hours, once ${owners} ${notRegistered.length === 1 ? 'number is' : 'numbers are'} registered.`
}

/** True once every required parameter has a value and, on a form with stones, one is ticked with 1 to 99. */
export function requiredParamsFilled(schema: EventArgumentOptions, params: Record<string, string>): boolean {
  const required = schema.requiredParameters ?? []
  const asksForStones = schema.optionalParameters?.includes('LeafStones')
  return required.every((p) => params[p]?.trim()) && (!asksForStones || stonesAsked(params))
}

/** C# DayOfWeek's order, Sunday first. */
export const WEEKDAYS: Weekday[] = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']

/** The conditional parameters currently on screen. */
export function visibleConditionalsOf(schema: EventArgumentOptions, params: Record<string, string>): ConditionalParameter[] {
  return (schema.conditionalParameters ?? []).filter((cp) => isConditionMet(cp.condition, params))
}

/** Whether this schema is offering its list of legs. An action without a leg condition always is. */
export function legsVisible(schema: EventArgumentOptions, params: Record<string, string>): boolean {
  return !schema.legCondition || isConditionMet(schema.legCondition, params)
}

/** Every parameter the form is showing, which is the set the submission is built from. */
export function visibleParamNames(schema: EventArgumentOptions, params: Record<string, string>): Set<string> {
  return new Set([
    ...(schema.requiredParameters ?? []),
    ...(schema.optionalParameters ?? []),
    ...visibleConditionalsOf(schema, params).map((cp) => cp.name)
  ])
}

/** The ROMs the schema's GameName dropdown offers: those its gameFilter admits, or all of them without one. */
export function gamesFor(schema: EventArgumentOptions, games: GameRomInfo[]): GameRomInfo[] {
  const filter = schema.gameFilter
  if (!filter) return games
  return games.filter((g) => g.flavor === filter.flavor && (!filter.testedOnly || g.revisionSupport === 'Tested'))
}

const ENCOUNTER_TYPE_OPTIONS: EncounterType[] = ['Spin', 'Run', 'Headbutt', 'FishOldRod', 'FishGoodRod', 'FishSuperRod']

const ENCOUNTER_TYPE_NAMES: Record<string, string> = {
  FishOldRod: 'Fishing (Old Rod)',
  FishGoodRod: 'Fishing (Good Rod)',
  FishSuperRod: 'Fishing (Super Rod)',
}

export const ROD_ENCOUNTER_TYPES: Partial<Record<Modality, EncounterType>> = {
  OldRod: 'FishOldRod',
  GoodRod: 'FishGoodRod',
  SuperRod: 'FishSuperRod',
}

/** One dropdown's choices for one schema: each value, with any the schema's disabledChoices names for
 *  this parameter disabled and its reason in the label (Chromium shows no tooltip on a disabled option). */
export function choiceOptions<T extends string>(
  schema: EventArgumentOptions,
  param: string,
  values: T[]
): { value: T; label: string; disabled: boolean }[] {
  const reasons = schema.disabledChoices?.[param] ?? {}
  return values.map((value) => {
    const reason = reasons[value]
    const name = ENCOUNTER_TYPE_NAMES[value] ?? value
    return { value, label: reason ? `${name} - ${reason}` : name, disabled: reason !== undefined }
  })
}

/** The encounter-type dropdown for one schema: its choiceOptions, and the selection to keep, which is ''
 *  when the selected choice is now disabled. */
export function encounterTypeChoices(
  schema: EventArgumentOptions,
  selected: string | undefined
): { options: { value: EncounterType; label: string; disabled: boolean }[]; selected: string } {
  const reasons = schema.disabledChoices?.EncounterType ?? {}
  const options = choiceOptions(schema, 'EncounterType', ENCOUNTER_TYPE_OPTIONS)
  const keep = selected ?? ''
  return { options, selected: reasons[keep] !== undefined ? '' : keep }
}

/** The Pickup checkbox for one schema: disabled with its reason in the label when the schema's
 *  disabledChoices names Pickup "true", and checked only while the value is "true" and the box is
 *  enabled, so a box that becomes disabled is cleared. */
export function pickupChoice(
  schema: EventArgumentOptions,
  value: string | undefined
): { label: string; disabled: boolean; checked: boolean } {
  const reason = schema.disabledChoices?.Pickup?.['true']
  const disabled = reason !== undefined
  return { label: disabled ? `Pickup (${reason})` : 'Pickup', disabled, checked: value === 'true' && !disabled }
}

/** Maps one form's parameter values onto the JSON body of an encounter leg. */
/**
 * Parameter names buildLegBody knows how to place. Anything outside this set is passed through
 * verbatim, so an action with a new parameter reaches the server without a dashboard change --
 * previously such a parameter rendered an input and was then silently dropped on submit.
 */
export const LEG_PARAM_KEYS = new Set([
  'PhaseName', 'TargetType', 'EncounterType', 'xRange', 'yRange', 'TrainType', 'TargetLevel', 'SwitchSlot', 'Pickup', 'CatchShinies'
])

export function buildLegBody(params: Record<string, string>): NewEventLegArguments {
  const leg: NewEventLegArguments = {}
  if (params['PhaseName'] !== undefined) {
    leg.phaseName = params['PhaseName']
  }
  if (params['TargetType'] !== undefined) {
    leg.targetType = params['TargetType']
  }
  if (params['EncounterType'] !== undefined && params['EncounterType'] !== '') {
    leg.encounterType = params['EncounterType'] as EncounterType
  }
  if (params['xRange'] !== undefined) {
    leg.xRange = parseInt(params['xRange'], 10) || 0
  }
  if (params['yRange'] !== undefined) {
    leg.yRange = parseInt(params['yRange'], 10) || 0
  }
  if (params['TrainType'] !== undefined) {
    leg.trainType = params['TrainType'] as TrainType
  }
  if (params['TargetLevel'] !== undefined && params['TargetLevel'] !== '' && params['TargetLevel'] !== '0') {
    leg.targetLevel = parseInt(params['TargetLevel'], 10)
  }
  if (params['TrainType'] === 'Switch' && params['SwitchSlot'] !== undefined && params['SwitchSlot'] !== '') {
    leg.switchSlot = parseInt(params['SwitchSlot'], 10)
  }
  // Pickup shows only with a train mode, so a box ticked and then hidden by TrainType None is not sent.
  if (params['TrainType'] !== 'None' && params['Pickup'] !== undefined && params['Pickup'] !== '') {
    leg.pickup = params['Pickup'] === 'true'
  }
  if (params['CatchShinies'] !== undefined && params['CatchShinies'] !== '') {
    leg.catchShinies = params['CatchShinies'] === 'true'
  }
  // Same rule as the flat forms: anything the allowlist does not model goes through under its own
  // name, so a schema with new leg parameters works without another silent-drop bug here.
  // Checkbox values travel as booleans, since a server-side bool? cannot bind the string "true".
  for (const [key, value] of Object.entries(params)) {
    if (LEG_PARAM_KEYS.has(key)) continue
    if (value === '') continue
    ;(leg as Record<string, unknown>)[key] = value === 'true' ? true : value === 'false' ? false : value
  }
  return leg
}

/** A plan step's body: the action's Start body built from only the fields the form shows, since the plan's save refuses a
 *  conditional sent while its condition is unmet (a Spin step's seeded ranges). */
export function stepArguments(schema: EventArgumentOptions, params: Record<string, string>): StepArguments {
  const visible = visibleParamNames(schema, params)
  const shown = Object.fromEntries(Object.entries(params).filter(([key]) => visible.has(key)))
  return { eventName: schema.name, ...buildLegBody(shown) }
}

/** A saved step's body back into the form's params: the schema's seeds, overwritten by each field the body sets. The body is
 *  camelCase with null for every unset field. */
export function paramsFromArguments(schema: EventArgumentOptions, args: Record<string, unknown>): Record<string, string> {
  const params = initialParamsFor(schema)
  for (const param of Object.keys(params)) {
    const key = Object.keys(args).find((k) => k.toLowerCase() === param.toLowerCase())
    const value = key === undefined ? null : args[key]
    if (value === null || value === undefined) continue
    params[param] = `${value as string | number | boolean}`
  }
  return params
}
