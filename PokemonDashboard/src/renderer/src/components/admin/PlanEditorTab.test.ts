import { describe, expect, it } from 'vitest'
import type { Anchor, EventArgumentOptions, LocationOption, PhaseInfo, Plan, StepArguments } from '../../types/api'
import { initialParamsFor } from './actionSchema'
import { editorMilestones, formOf, moveRule, planBody, stepSchemas, toggled, withAction } from './PlanEditorTab'
import type { PlanForm, StepForm } from './PlanEditorTab'

// GET api/plans/steps as R6a serves it.
const wild: EventArgumentOptions = {
  name: 'Wild Encounter',
  requiredParameters: ['PhaseName', 'TargetType', 'EncounterType'],
  optionalParameters: ['TrainType', 'CatchShinies'],
  conditionalParameters: [
    { condition: { conditionType: 'Eq', name: 'EncounterType', value: 'Run' }, name: 'xRange', hideIfConditionNotMet: true, required: false },
    { condition: { conditionType: 'Eq', name: 'EncounterType', value: 'Run' }, name: 'yRange', hideIfConditionNotMet: true, required: false },
    { condition: { conditionType: 'Neq', name: 'TrainType', value: 'None' }, name: 'TargetLevel', hideIfConditionNotMet: true, required: false },
    { condition: { conditionType: 'Eq', name: 'TrainType', value: 'Switch' }, name: 'SwitchSlot', hideIfConditionNotMet: true, required: false },
    { condition: { conditionType: 'Neq', name: 'TrainType', value: 'None' }, name: 'Pickup', hideIfConditionNotMet: true, required: false }
  ],
  disabledChoices: null,
  choices: null
}
const wait: EventArgumentOptions = { name: 'Wait', conditionalParameters: [] }
const steps = [wild, wait]

const nulls = { phaseName: null, targetType: null, encounterType: null, xRange: null, yRange: null, trainType: null, targetLevel: null, switchSlot: null, pickup: null, catchShinies: null, huntPlan: null }

// R6a's example body.
const saved: Plan = {
  game: 'HGSS',
  name: 'Johto nights',
  rules: [
    { times: ['Night'], weekdays: [], arguments: { ...nulls, eventName: 'Wild Encounter', phaseName: '1-4 Route 30', targetType: 'PhaseTarget', encounterType: 'Run', xRange: 2, yRange: 2, trainType: 'None' } },
    { times: ['Morning'], weekdays: ['Friday'], arguments: { ...nulls, eventName: 'Wait' } }
  ],
  default: { ...nulls, eventName: 'Wild Encounter', phaseName: '2-1 Route 32', targetType: 'ShinyTarget', encounterType: 'Spin', trainType: 'Standard', targetLevel: 101, pickup: true, catchShinies: true },
  endWhenComplete: false
}

const withoutNulls = (body: Record<string, unknown>): Record<string, unknown> => Object.fromEntries(Object.entries(body).filter(([, v]) => v !== null))

const step = (action: string, params: Record<string, string>, times: StepForm['times'] = [], weekdays: StepForm['weekdays'] = []): StepForm => ({ times, weekdays, action, params })

describe('formOf', () => {
  it("loads each rule's times, days, action and params, and the default", () => {
    const form = formOf(saved, steps, [])

    expect(form.name).toBe('Johto nights')
    expect(form.endWhenComplete).toBe(false)
    expect(form.rules).toEqual([
      step('Wild Encounter', { PhaseName: '1-4 Route 30', TargetType: 'PhaseTarget', EncounterType: 'Run', TrainType: 'None', CatchShinies: '', xRange: '2', yRange: '2', TargetLevel: '', SwitchSlot: '2', Pickup: '' }, ['Night']),
      step('Wait', {}, ['Morning'], ['Friday'])
    ])
    expect(form.default).toEqual(
      step('Wild Encounter', { PhaseName: '2-1 Route 32', TargetType: 'ShinyTarget', EncounterType: 'Spin', TrainType: 'Standard', CatchShinies: 'true', xRange: '0', yRange: '0', TargetLevel: '101', SwitchSlot: '2', Pickup: 'true' })
    )
  })
})

describe('planBody', () => {
  const form: PlanForm = {
    name: 'Pickup days',
    rules: [
      step('Wait', {}, ['Night'], ['Sunday']),
      step('Wild Encounter', { ...initialParamsFor(wild), PhaseName: '1-4 Route 30', TargetType: 'PhaseTarget', EncounterType: 'Spin' }, ['Day'])
    ],
    default: step('Wild Encounter', { ...initialParamsFor(wild), PhaseName: '2-1 Route 32', TargetType: 'ShinyTarget', EncounterType: 'Run', xRange: '3' }),
    endWhenComplete: false
  }

  it("builds R6a's Plan shape, rules in order, default without times", () => {
    expect(planBody(form, 'HGSS', steps, [])).toStrictEqual({
      game: 'HGSS',
      name: 'Pickup days',
      rules: [
        { times: ['Night'], weekdays: ['Sunday'], arguments: { eventName: 'Wait' } },
        { times: ['Day'], weekdays: [], arguments: { eventName: 'Wild Encounter', phaseName: '1-4 Route 30', targetType: 'PhaseTarget', encounterType: 'Spin', trainType: 'None' } }
      ],
      default: { eventName: 'Wild Encounter', phaseName: '2-1 Route 32', targetType: 'ShinyTarget', encounterType: 'Run', xRange: 3, yRange: 0, trainType: 'None' },
      endWhenComplete: false
    })
  })

  it('carries endWhenComplete', () => {
    expect(planBody({ ...form, endWhenComplete: true }, 'HGSS', steps, []).endWhenComplete).toBe(true)
  })

  it('a loaded plan saves back to the body it came from, minus nulls', () => {
    const body = planBody(formOf(saved, steps, []), 'HGSS', steps, [])

    expect(body.rules.map((r) => r.arguments)).toStrictEqual(saved.rules.map((r) => withoutNulls(r.arguments)))
    expect(body.rules.map((r) => [r.times, r.weekdays])).toEqual(saved.rules.map((r) => [r.times, r.weekdays]))
    expect(body.default).toStrictEqual(withoutNulls(saved.default))
  })
})

describe('withAction', () => {
  it("changing a rule's action resets its params and keeps its times and days", () => {
    const rule = step('Wild Encounter', { ...initialParamsFor(wild), PhaseName: '1-4 Route 30' }, ['Night'], ['Friday'])

    const toWait = withAction(rule, wait)
    const back = withAction(toWait, wild)

    expect(toWait).toEqual(step('Wait', {}, ['Night'], ['Friday']))
    expect(back).toEqual(step('Wild Encounter', initialParamsFor(wild), ['Night'], ['Friday']))
  })
})

describe('moveRule', () => {
  const a = step('Wait', {}, ['Morning'])
  const b = step('Wait', {}, ['Day'])
  const c = step('Wait', {}, ['Night'])

  it('up swaps with the rule above', () => {
    expect(moveRule([a, b, c], 1, -1)).toEqual([b, a, c])
  })

  it('down swaps with the rule below', () => {
    expect(moveRule([a, b, c], 1, 1)).toEqual([a, c, b])
  })

  it('the first cannot go up and the last cannot go down', () => {
    const rules = [a, b, c]

    expect(moveRule(rules, 0, -1)).toBe(rules)
    expect(moveRule(rules, 2, 1)).toBe(rules)
  })
})

describe('toggled', () => {
  const times = ['Morning', 'Day', 'Night']

  it('adds and removes a chip in Morning, Day, Night order', () => {
    expect(toggled(['Night'], 'Morning', times)).toEqual(['Morning', 'Night'])
    expect(toggled(['Morning', 'Night'], 'Night', times)).toEqual(['Morning'])
  })

  it('keeps weekdays in Sunday-first order', () => {
    const days = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']

    expect(toggled(['Saturday', 'Monday'], 'Sunday', days)).toEqual(['Sunday', 'Monday', 'Saturday'])
  })
})

describe('editorMilestones', () => {
  const phase = (name: string, archived = false, gameFiles: string[] = []): PhaseInfo => ({
    gameName: 'HGSS', name, pokemon: [], isStatic: false, location: null, gameFiles, archived
  })

  it("lists the game's milestones in natural order", () => {
    const names = editorMilestones([phase('1-10 Route 46'), phase('2-1 Route 32'), phase('1-4 Route 30')], [], []).map((m) => m.name)

    expect(names).toEqual(['1-4 Route 30', '1-10 Route 46', '2-1 Route 32'])
  })

  it('leaves out archived ones unless a step uses one', () => {
    const phases = [phase('1-4 Route 30', true), phase('2-1 Route 32')]

    expect(editorMilestones(phases, [], []).map((m) => m.name)).toEqual(['2-1 Route 32'])
    expect(editorMilestones(phases, ['1-4 Route 30'], []).map((m) => m.name)).toEqual(['1-4 Route 30', '2-1 Route 32'])
  })

  it('ignores game-file ticks', () => {
    const milestones = editorMilestones([phase('1-4 Route 30', false, ['HeartGold.nds']), phase('2-1 Route 32', false, [])], [], [])

    expect(milestones).toEqual([
      { name: '1-4 Route 30', modality: null, huntable: true, complete: false, anchor: null, anchorSet: false, choice: null },
      { name: '2-1 Route 32', modality: null, huntable: true, complete: false, anchor: null, anchorSet: false, choice: null }
    ])
  })
})

describe('the location fill', () => {
  // Route 30 - Grass's generated spot: run up-down 6 from (547, 304).
  const spot = { map: 34, x: 547, y: 304, xRange: 0, yRange: 6 }
  const locations: LocationOption[] = [{ id: '34-land', name: 'Route 30 - Grass', modality: 'Land', sound: null, anchor: spot }]
  const phase = (name: string, location: string | null): PhaseInfo => ({
    gameName: 'HGSS', name, pokemon: [], isStatic: false, location, gameFiles: [], archived: false
  })
  // 1-4 Route 30 is at Route 30 - Grass; 1-5 Route 31 has no location.
  const milestones = editorMilestones([phase('1-4 Route 30', '34-land'), phase('1-5 Route 31', null)], [], locations)
  const wildArgs = (args: Record<string, unknown>): StepArguments => ({ ...nulls, eventName: 'Wild Encounter', targetType: 'PhaseTarget', trainType: 'None', ...args })
  const planOf = (args: StepArguments): Plan => ({ game: 'HGSS', name: 'Fill', rules: [], default: args, endWhenComplete: false })
  const formWith = (params: Record<string, string>): PlanForm =>
    ({ name: 'Fill', rules: [], default: step('Wild Encounter', { ...initialParamsFor(wild), TargetType: 'PhaseTarget', ...params }), endWhenComplete: false })
  const unedited = { eventName: 'Wild Encounter', phaseName: '1-4 Route 30', targetType: 'PhaseTarget', trainType: 'None' }

  it("editorMilestones gives each milestone its location's modality and spot, and null for none or an unknown id", () => {
    const list = editorMilestones([phase('1-4 Route 30', '34-land'), phase('1-5 Route 31', null), phase('1-6 Route 32', '99-land')], [], locations)

    expect(list.map((m) => [m.name, m.modality, m.anchor])).toEqual([['1-4 Route 30', 'Land', spot], ['1-5 Route 31', null, null], ['1-6 Route 32', null, null]])
  })

  it('a set anchor wins over the generated spot, with or without a location, and an unedited step at it stores no type', () => {
    const set = { map: 36, x: 471, y: 292, xRange: 0, yRange: 1 }
    const withSet = editorMilestones([
      { ...phase('1-4 Route 30', '34-land'), anchor: { anchor: set, facing: 'Left' } },
      { ...phase('1-5 Route 31', null), anchor: { anchor: { ...set, yRange: 0 }, facing: 'Up' } }
    ], [], locations)

    expect(withSet.map((m) => [m.name, m.anchor, m.anchorSet])).toEqual([
      ['1-4 Route 30', set, true], ['1-5 Route 31', { ...set, yRange: 0 }, true]
    ])
    expect(milestones.map((m) => m.anchorSet)).toEqual([false, false])
    expect(planBody(formWith({ PhaseName: '1-4 Route 30', EncounterType: 'Run', xRange: '0', yRange: '1' }), 'HGSS', steps, withSet).default).toStrictEqual(unedited)
    expect(planBody(formWith({ PhaseName: '1-5 Route 31', EncounterType: 'Spin' }), 'HGSS', steps, withSet).default)
      .toStrictEqual({ ...unedited, phaseName: '1-5 Route 31' })
  })

  it('a step stored with no encounter type loads with the fill', () => {
    const form = formOf(planOf(wildArgs({ phaseName: '1-4 Route 30' })), steps, milestones)

    expect([form.default.params['EncounterType'], form.default.params['xRange'], form.default.params['yRange']]).toEqual(['Run', '0', '6'])
  })

  it('an edited stored step loads as stored', () => {
    const form = formOf(planOf(wildArgs({ phaseName: '1-4 Route 30', encounterType: 'Run', xRange: 0, yRange: 1 })), steps, milestones)

    expect([form.default.params['EncounterType'], form.default.params['xRange'], form.default.params['yRange']]).toEqual(['Run', '0', '1'])
  })

  it('a step equal to its fill stores no encounter type or range', () => {
    expect(planBody(formWith({ PhaseName: '1-4 Route 30', EncounterType: 'Run', xRange: '0', yRange: '6' }), 'HGSS', steps, milestones).default).toStrictEqual(unedited)
  })

  it('one range edited stores all three', () => {
    expect(planBody(formWith({ PhaseName: '1-4 Route 30', EncounterType: 'Run', xRange: '0', yRange: '1' }), 'HGSS', steps, milestones).default)
      .toStrictEqual({ ...unedited, encounterType: 'Run', xRange: 0, yRange: 1 })
  })

  it('Spin at a Run spot stores Spin and no range', () => {
    expect(planBody(formWith({ PhaseName: '1-4 Route 30', EncounterType: 'Spin' }), 'HGSS', steps, milestones).default).toStrictEqual({ ...unedited, encounterType: 'Spin' })
  })

  it('a milestone with no location keeps its type', () => {
    expect(planBody(formWith({ PhaseName: '1-5 Route 31', EncounterType: 'Spin' }), 'HGSS', steps, milestones).default)
      .toStrictEqual({ ...unedited, phaseName: '1-5 Route 31', encounterType: 'Spin' })
  })

  it('an unedited stored step saves back with no encounter type or range', () => {
    expect(planBody(formOf(planOf(wildArgs({ phaseName: '1-4 Route 30' })), steps, milestones), 'HGSS', steps, milestones).default).toStrictEqual(unedited)
  })

  describe('at a rod milestone', () => {
    const rodSpot = { map: 36, x: 467, y: 392, xRange: 0, yRange: 0 }
    const rods = editorMilestones([phase('2-1 Route 32', '36-oldrod')], [], [{ id: '36-oldrod', name: 'Route 32 - Old Rod', modality: 'OldRod', sound: null, anchor: rodSpot }])
    const uneditedRod = { ...unedited, phaseName: '2-1 Route 32' }

    it('an unedited fishing step stores no type', () => {
      expect(planBody(formWith({ PhaseName: '2-1 Route 32', EncounterType: 'FishOldRod' }), 'HGSS', steps, rods).default).toStrictEqual(uneditedRod)
    })

    it("another rod's type is stored", () => {
      expect(planBody(formWith({ PhaseName: '2-1 Route 32', EncounterType: 'FishGoodRod' }), 'HGSS', steps, rods).default)
        .toStrictEqual({ ...uneditedRod, encounterType: 'FishGoodRod' })
    })

    it('a fishing step stored with no type loads with its type', () => {
      const form = formOf(planOf(wildArgs({ phaseName: '2-1 Route 32' })), steps, rods)

      expect([form.default.params['EncounterType'], form.default.params['xRange'], form.default.params['yRange']]).toEqual(['FishOldRod', '0', '0'])
    })
  })
})

describe('the Static Encounter step', () => {
  // GET plans/steps once D4b-1 lists it, between Wild Encounter and Wait.
  const staticStep: EventArgumentOptions = { name: 'Static Encounter', requiredParameters: ['PhaseName', 'StaticEncounter'], choices: null, disabledChoices: null }
  const allSteps = [wild, staticStep, wait]
  // GET milestones/{game}/locations' static entries, in the data file's order, after a wild one.
  const at = (map: number, x: number, y: number): Anchor => ({ map, x, y, xRange: 0, yRange: 0 })
  const staticAt = (name: string, choice: string, species: number, walkable: boolean): LocationOption => {
    const anchor = walkable ? at(158, 12, 12) : at(522, 16, 14)
    return {
      id: `${anchor.map}-static-${species}`, name, modality: 'Static', sound: null, anchor,
      static: { name, choice, kind: walkable ? 'Egg' : 'Gift', species, anchor, facing: 'Up', walkable }
    }
  }
  const locations: LocationOption[] = [
    { id: '34-land', name: 'Route 30 - Grass', modality: 'Land', sound: null, anchor: null },
    staticAt('Sinjoh Ruins - Dialga', 'Dialga (Sinjoh Ruins)', 483, false),
    staticAt('Sinjoh Ruins - Palkia', 'Palkia (Sinjoh Ruins)', 484, false),
    staticAt('Sinjoh Ruins - Giratina', 'Giratina (Sinjoh Ruins)', 487, false),
    staticAt("Violet City - Primo's Slugma Egg", "Slugma (Primo's egg)", 218, true)
  ]
  const phase = (name: string, location: string | null): PhaseInfo => ({
    gameName: 'HGSS', name, pokemon: [], isStatic: false, location, gameFiles: [], archived: false
  })

  it("stepSchemas gives Static Encounter the game's choices in the server's order and greys the three Sinjoh ones", () => {
    const [wildSchema, staticSchema, waitSchema] = stepSchemas(allSteps, locations)

    expect(staticSchema.choices).toEqual({ StaticEncounter: ['Dialga (Sinjoh Ruins)', 'Palkia (Sinjoh Ruins)', 'Giratina (Sinjoh Ruins)', "Slugma (Primo's egg)"] })
    expect(staticSchema.disabledChoices).toEqual({
      StaticEncounter: {
        'Dialga (Sinjoh Ruins)': 'cannot be walked to',
        'Palkia (Sinjoh Ruins)': 'cannot be walked to',
        'Giratina (Sinjoh Ruins)': 'cannot be walked to'
      }
    })
    expect(wildSchema).toBe(wild)
    expect(waitSchema).toBe(wait)
  })

  it('editorMilestones gives a static milestone its choice and leaves out one at an unwalkable location', () => {
    const list = editorMilestones([phase('2-1 Slugma', '158-static-218'), phase('3-1 Dialga', '522-static-483'), phase('1-4 Route 30', '34-land')], [], locations)

    expect(list.map((m) => [m.name, m.modality, m.choice])).toEqual([['1-4 Route 30', 'Land', null], ['2-1 Slugma', 'Static', "Slugma (Primo's egg)"]])
  })

  it('a Static Encounter step loads and saves back to its body', () => {
    const args: StepArguments = { ...nulls, eventName: 'Static Encounter', phaseName: '2-1 Slugma', staticEncounter: "Slugma (Primo's egg)" }
    const plan: Plan = { game: 'HGSS', name: 'Primo nights', rules: [{ times: ['Night'], weekdays: [], arguments: args }], default: { ...nulls, eventName: 'Wait' }, endWhenComplete: false }

    const form = formOf(plan, allSteps, [])

    expect(form.rules[0]).toEqual(step('Static Encounter', { PhaseName: '2-1 Slugma', StaticEncounter: "Slugma (Primo's egg)" }, ['Night']))
    expect(planBody(form, 'HGSS', allSteps, []).rules[0].arguments)
      .toStrictEqual({ eventName: 'Static Encounter', phaseName: '2-1 Slugma', StaticEncounter: "Slugma (Primo's egg)" })
  })

  it('withAction to Static Encounter seeds PhaseName and StaticEncounter', () => {
    expect(withAction(step('Wild Encounter', initialParamsFor(wild), ['Night']), staticStep))
      .toEqual(step('Static Encounter', { PhaseName: '', StaticEncounter: '' }, ['Night']))
  })
})
