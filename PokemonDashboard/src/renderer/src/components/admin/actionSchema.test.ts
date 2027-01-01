import { describe, expect, it } from 'vitest'
import {
  buildLegBody,
  choiceOptions,
  encounterTypeChoices,
  estimateText,
  gamesFor,
  getParamLabel,
  initialParamsFor,
  isConditionMet,
  LEG_PARAM_KEYS,
  legsVisible,
  paramsFromArguments,
  pickupChoice,
  requiredParamsFilled,
  stepArguments,
  visibleConditionalsOf,
  visibleParamNames
} from './actionSchema'
import type { EventArgumentOptions, GameRomInfo, PhoneStonesFirst } from '../../types/api'

describe('getParamLabel', () => {
  it('maps a known parameter to its display label', () => {
    expect(getParamLabel('PhaseName')).toBe('Milestone')
    expect(getParamLabel('SwitchSlot')).toBe('Battler')
    expect(getParamLabel('TargetLevel')).toBe('Target Level (101 = no end)')
    expect(getParamLabel('StaticEncounter')).toBe('Static Encounter')
  })

  it('labels the auto-catch box', () => {
    expect(getParamLabel('CatchShinies')).toBe('Catch shinies automatically')
  })

  it('returns an unknown parameter unchanged', () => {
    expect(getParamLabel('Foo')).toBe('Foo')
  })
})

describe('isConditionMet', () => {
  it('Eq holds only when the value matches', () => {
    const condition = { conditionType: 'Eq' as const, name: 'TrainType', value: 'Switch' }

    expect(isConditionMet(condition, { TrainType: 'Switch' })).toBe(true)
    expect(isConditionMet(condition, { TrainType: 'None' })).toBe(false)
  })

  it('Neq holds only when the value differs, and a missing param counts as differing', () => {
    const condition = { conditionType: 'Neq' as const, name: 'TrainType', value: 'None' }

    expect(isConditionMet(condition, { TrainType: 'Standard' })).toBe(true)
    expect(isConditionMet(condition, { TrainType: 'None' })).toBe(false)
    expect(isConditionMet(condition, {})).toBe(true)
  })
})

describe('initialParamsFor', () => {
  it('seeds required params empty and optional and conditional params with their defaults', () => {
    const schema = {
      name: 'Hunt',
      requiredParameters: ['PhaseName'],
      optionalParameters: ['SoundOn', 'xRange', 'TrainType', 'TargetType'],
      conditionalParameters: [
        {
          condition: { conditionType: 'Eq' as const, name: 'TrainType', value: 'Switch' },
          name: 'SwitchSlot',
          hideIfConditionNotMet: true
        }
      ]
    }

    expect(initialParamsFor(schema)).toEqual({
      PhaseName: '',
      SoundOn: 'false',
      xRange: '0',
      TrainType: 'None',
      TargetType: '',
      SwitchSlot: '2'
    })
  })

  it('returns an empty object for a schema with no parameter lists', () => {
    expect(initialParamsFor({ name: 'Stop' })).toEqual({})
  })
})

describe('requiredParamsFilled', () => {
  it('is false while a required param is blank or whitespace and true once all are set', () => {
    const schema = { name: 'Hunt', requiredParameters: ['PhaseName', 'TargetType'] }

    expect(requiredParamsFilled(schema, { PhaseName: 'Route 1', TargetType: '' })).toBe(false)
    expect(requiredParamsFilled(schema, { PhaseName: 'Route 1', TargetType: '   ' })).toBe(false)
    expect(requiredParamsFilled(schema, { PhaseName: 'Route 1', TargetType: 'Pidgey' })).toBe(true)
  })

  it('is true when the schema has no required parameters', () => {
    expect(requiredParamsFilled({ name: 'Stop' }, {})).toBe(true)
  })
})

describe('visibleConditionalsOf', () => {
  it('returns only conditionals whose condition holds', () => {
    const targetLevel = {
      condition: { conditionType: 'Neq' as const, name: 'TrainType', value: 'None' },
      name: 'TargetLevel',
      hideIfConditionNotMet: true
    }
    const schema = { name: 'Hunt', conditionalParameters: [targetLevel] }

    expect(visibleConditionalsOf(schema, { TrainType: 'None' })).toEqual([])
    expect(visibleConditionalsOf(schema, { TrainType: 'Standard' })).toEqual([targetLevel])
  })
})

describe('legsVisible', () => {
  it('is true without a legCondition', () => {
    expect(legsVisible({ name: 'Chain' }, {})).toBe(true)
  })

  it('follows the legCondition when present', () => {
    const schema = {
      name: 'Chain',
      legCondition: { conditionType: 'Eq' as const, name: 'Mode', value: 'Legs' }
    }

    expect(legsVisible(schema, { Mode: 'Legs' })).toBe(true)
    expect(legsVisible(schema, { Mode: 'Single' })).toBe(false)
  })
})

describe('visibleParamNames', () => {
  it('is required plus optional plus the visible conditionals', () => {
    const schema = {
      name: 'Hunt',
      requiredParameters: ['PhaseName'],
      optionalParameters: ['TrainType'],
      conditionalParameters: [
        {
          condition: { conditionType: 'Neq' as const, name: 'TrainType', value: 'None' },
          name: 'TargetLevel',
          hideIfConditionNotMet: true
        },
        {
          condition: { conditionType: 'Eq' as const, name: 'TrainType', value: 'Switch' },
          name: 'SwitchSlot',
          hideIfConditionNotMet: true
        }
      ]
    }

    expect(visibleParamNames(schema, { TrainType: 'Standard' })).toEqual(
      new Set(['PhaseName', 'TrainType', 'TargetLevel'])
    )
  })
})

describe('gamesFor', () => {
  const rom = (handle: string, flavor: string | null, revisionSupport: string): GameRomInfo => ({
    handle,
    console: 'GBA',
    flavor,
    gameName: handle,
    gameCode: '',
    language: 'English',
    revision: 0,
    displayName: handle,
    revisionSupport
  })
  const games = [
    rom('Sapphire', 'RS', 'Tested'),
    rom('Ruby', 'RS', 'SupportedUntested'),
    rom('HeartGold', 'HGSS', 'Tested')
  ]

  it('keeps only tested RS when the schema has an RS tested-only gameFilter', () => {
    const schema = { name: 'Wishmaker Jirachi Hunt', gameFilter: { flavor: 'RS', testedOnly: true } }

    expect(gamesFor(schema, games).map((g) => g.handle)).toEqual(['Sapphire'])
  })

  it('returns every game when gameFilter is null or absent', () => {
    expect(gamesFor({ name: 'Launch Bot', gameFilter: null }, games)).toEqual(games)
    expect(gamesFor({ name: 'Launch Bot' }, games)).toEqual(games)
  })
})

describe('buildLegBody', () => {
  it('maps known params onto the leg fields', () => {
    const leg = buildLegBody({
      PhaseName: 'Route 1',
      TargetType: 'Pidgey',
      EncounterType: 'Run',
      xRange: '3',
      yRange: 'x',
      TrainType: 'Standard',
      TargetLevel: '50'
    })

    expect(leg).toEqual({
      phaseName: 'Route 1',
      targetType: 'Pidgey',
      encounterType: 'Run',
      xRange: 3,
      yRange: 0,
      trainType: 'Standard',
      targetLevel: 50
    })
  })

  it('omits encounterType and targetLevel when blank, and targetLevel when 0', () => {
    expect(buildLegBody({ EncounterType: '', TargetLevel: '' })).toEqual({})
    expect(buildLegBody({ TargetLevel: '0' })).toEqual({})
  })

  it('sets switchSlot only in Switch train mode', () => {
    expect(buildLegBody({ TrainType: 'Switch', SwitchSlot: '3' })).toEqual({ trainType: 'Switch', switchSlot: 3 })
    expect(buildLegBody({ TrainType: 'Standard', SwitchSlot: '3' })).toEqual({ trainType: 'Standard' })
  })

  it('sends pickup as a boolean and omits it when unset', () => {
    expect(buildLegBody({ TrainType: 'Standard', Pickup: 'true' })).toEqual({ trainType: 'Standard', pickup: true })
    expect(buildLegBody({ TrainType: 'Standard', Pickup: 'false' })).toEqual({ trainType: 'Standard', pickup: false })
    expect(buildLegBody({ TrainType: 'Standard', Pickup: '' })).toEqual({ trainType: 'Standard' })
    expect(buildLegBody({ TrainType: 'Standard' })).toEqual({ trainType: 'Standard' })
    expect(buildLegBody({ TrainType: 'None', Pickup: 'true' })).toEqual({ trainType: 'None' })
  })

  it('sends catchShinies as a boolean and omits it when unset', () => {
    expect(buildLegBody({ CatchShinies: 'true' })).toEqual({ catchShinies: true })
    expect(buildLegBody({ CatchShinies: 'false' })).toEqual({ catchShinies: false })
    expect(buildLegBody({ CatchShinies: '' })).toEqual({})
    expect(buildLegBody({})).toEqual({})
    expect(buildLegBody({ TrainType: 'None', CatchShinies: 'true' })).toEqual({ trainType: 'None', catchShinies: true })
  })

  it('LEG_PARAM_KEYS has CatchShinies', () => {
    expect(LEG_PARAM_KEYS.has('CatchShinies')).toBe(true)
  })

  it('LEG_PARAM_KEYS has Pickup', () => {
    expect(LEG_PARAM_KEYS.has('Pickup')).toBe(true)
  })

  it("passes params outside LEG_PARAM_KEYS through, skipping blanks and turning 'true'/'false' into booleans", () => {
    expect(buildLegBody({ Extra: 'abc', Flag: 'true', Off: 'false', Empty: '' })).toEqual({
      Extra: 'abc',
      Flag: true,
      Off: false
    })
  })
})

describe('encounterTypeChoices', () => {
  const disabled: EventArgumentOptions = {
    name: 'Wild Encounter',
    disabledChoices: { EncounterType: { Headbutt: 'No Pokémon in your party knows Headbutt.' } }
  }

  it('offers Spin, Run, Headbutt and the three fishing types in that order, by name, all enabled without disabledChoices', () => {
    for (const schema of [{ name: 'Wild Encounter' }, { name: 'Wild Encounter', disabledChoices: null }]) {
      const { options } = encounterTypeChoices(schema, undefined)

      expect(options.map((o) => o.value)).toEqual(['Spin', 'Run', 'Headbutt', 'FishOldRod', 'FishGoodRod', 'FishSuperRod'])
      expect(options.map((o) => o.label)).toEqual(['Spin', 'Run', 'Headbutt', 'Fishing (Old Rod)', 'Fishing (Good Rod)', 'Fishing (Super Rod)'])
      expect(options.some((o) => o.disabled)).toBe(false)
    }
  })

  it('greys a choice named in disabledChoices.EncounterType with its reason in the label', () => {
    const { options } = encounterTypeChoices(disabled, undefined)

    expect(options).toEqual([
      { value: 'Spin', label: 'Spin', disabled: false },
      { value: 'Run', label: 'Run', disabled: false },
      { value: 'Headbutt', label: 'Headbutt - No Pokémon in your party knows Headbutt.', disabled: true },
      { value: 'FishOldRod', label: 'Fishing (Old Rod)', disabled: false },
      { value: 'FishGoodRod', label: 'Fishing (Good Rod)', disabled: false },
      { value: 'FishSuperRod', label: 'Fishing (Super Rod)', disabled: false }
    ])
  })

  it("greys a rod's type with its reason after its name", () => {
    const schema: EventArgumentOptions = { name: 'Wild Encounter', disabledChoices: { EncounterType: { FishGoodRod: 'The Good Rod is not in your Key Items.' } } }

    const { options } = encounterTypeChoices(schema, undefined)

    expect(options.filter((o) => o.disabled)).toEqual([
      { value: 'FishGoodRod', label: 'Fishing (Good Rod) - The Good Rod is not in your Key Items.', disabled: true }
    ])
  })

  it('greys the three on Ruby and Sapphire', () => {
    const noFishing = 'This game has no fishing hunt yet.'
    const schema: EventArgumentOptions = {
      name: 'Wild Encounter',
      disabledChoices: { EncounterType: { FishOldRod: noFishing, FishGoodRod: noFishing, FishSuperRod: noFishing } }
    }

    const { options } = encounterTypeChoices(schema, undefined)

    expect(options.filter((o) => o.disabled).map((o) => o.label)).toEqual([
      'Fishing (Old Rod) - This game has no fishing hunt yet.',
      'Fishing (Good Rod) - This game has no fishing hunt yet.',
      'Fishing (Super Rod) - This game has no fishing hunt yet.'
    ])
  })

  it('clears a selected fishing type that is now disabled', () => {
    const schema: EventArgumentOptions = { name: 'Wild Encounter', disabledChoices: { EncounterType: { FishGoodRod: 'The Good Rod is not in your Key Items.' } } }

    expect(encounterTypeChoices(schema, 'FishGoodRod').selected).toBe('')
    expect(encounterTypeChoices(schema, 'FishOldRod').selected).toBe('FishOldRod')
  })

  it('uses the disabledChoices of the leg schema', () => {
    const action: EventArgumentOptions = { name: 'Chained Encounter', legParameters: { ...disabled, name: 'Leg' } }

    const leg = encounterTypeChoices(action.legParameters!, undefined)
    const parent = encounterTypeChoices(action, undefined)

    expect(leg.options.find((o) => o.value === 'Headbutt')!.disabled).toBe(true)
    expect(parent.options.find((o) => o.value === 'Headbutt')!.disabled).toBe(false)
  })

  it('clears a selected value that is now disabled and keeps an enabled one', () => {
    expect(encounterTypeChoices(disabled, 'Headbutt').selected).toBe('')
    expect(encounterTypeChoices(disabled, 'Run').selected).toBe('Run')
    expect(encounterTypeChoices(disabled, undefined).selected).toBe('')
  })
})

describe('choiceOptions', () => {
  const noTarget = 'No Target needs a train mode, which Ruby and Sapphire do not have yet.'
  const training = 'Training is not available on Ruby and Sapphire yet.'
  const rs: EventArgumentOptions = {
    name: 'Wild Encounter',
    disabledChoices: {
      TargetType: { NoTarget: noTarget },
      TrainType: { Standard: training, Switch: training }
    }
  }

  it('greys TargetType NoTarget with its reason', () => {
    expect(choiceOptions(rs, 'TargetType', ['PhaseTarget', 'ShinyTarget', 'NoTarget'])).toEqual([
      { value: 'PhaseTarget', label: 'PhaseTarget', disabled: false },
      { value: 'ShinyTarget', label: 'ShinyTarget', disabled: false },
      { value: 'NoTarget', label: `NoTarget - ${noTarget}`, disabled: true }
    ])
  })

  it('greys TrainType Standard and Switch with their reason', () => {
    expect(choiceOptions(rs, 'TrainType', ['None', 'Standard', 'Switch'])).toEqual([
      { value: 'None', label: 'None', disabled: false },
      { value: 'Standard', label: `Standard - ${training}`, disabled: true },
      { value: 'Switch', label: `Switch - ${training}`, disabled: true }
    ])
  })

  it('enables everything without disabledChoices', () => {
    for (const schema of [{ name: 'Wild Encounter' }, { name: 'Wild Encounter', disabledChoices: null }]) {
      for (const param of ['TargetType', 'TrainType']) {
        const options = choiceOptions(schema, param, ['None', 'Standard', 'NoTarget'])

        expect(options.every((o) => !o.disabled && o.label === o.value)).toBe(true)
      }
    }
  })
})

describe('pickupChoice', () => {
  const reason = 'No Pokémon in your party has the Pickup ability.'
  const disabled: EventArgumentOptions = { name: 'Wild Encounter', disabledChoices: { Pickup: { true: reason } } }

  it('is enabled and labelled Pickup without disabledChoices', () => {
    for (const schema of [{ name: 'Wild Encounter' }, { name: 'Wild Encounter', disabledChoices: null }]) {
      expect(pickupChoice(schema, undefined)).toEqual({ label: 'Pickup', disabled: false, checked: false })
    }
  })

  it('is disabled with the reason in the label', () => {
    const choice = pickupChoice(disabled, undefined)

    expect(choice.label).toBe(`Pickup (${reason})`)
    expect(choice.disabled).toBe(true)
  })

  it('uses the disabledChoices of the leg schema', () => {
    const action: EventArgumentOptions = { name: 'Chained Encounter', legParameters: { ...disabled, name: 'Leg' } }

    expect(pickupChoice(action.legParameters!, undefined).disabled).toBe(true)
    expect(pickupChoice(action, undefined).disabled).toBe(false)
  })

  it('clears a checked box that is now disabled', () => {
    expect(pickupChoice(disabled, 'true').checked).toBe(false)
    expect(pickupChoice({ name: 'Wild Encounter' }, 'true').checked).toBe(true)
    expect(pickupChoice({ name: 'Wild Encounter' }, undefined).checked).toBe(false)
    expect(pickupChoice({ name: 'Wild Encounter' }, 'false').checked).toBe(false)
  })
})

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

describe('stepArguments', () => {
  it("a Run step is Bot Control's body with eventName", () => {
    const params = { ...initialParamsFor(wild), PhaseName: '1-4 Route 30', TargetType: 'PhaseTarget', EncounterType: 'Run', xRange: '2', TrainType: 'Standard', Pickup: 'true' }

    expect(stepArguments(wild, params)).toStrictEqual({
      eventName: 'Wild Encounter',
      phaseName: '1-4 Route 30',
      targetType: 'PhaseTarget',
      encounterType: 'Run',
      xRange: 2,
      yRange: 0,
      trainType: 'Standard',
      pickup: true
    })
  })

  it('a Spin step sends no ranges', () => {
    const params = { ...initialParamsFor(wild), PhaseName: '2-1 Route 32', TargetType: 'ShinyTarget', EncounterType: 'Spin' }

    expect(initialParamsFor(wild).xRange).toBe('0')
    expect(stepArguments(wild, params)).toStrictEqual({
      eventName: 'Wild Encounter',
      phaseName: '2-1 Route 32',
      targetType: 'ShinyTarget',
      encounterType: 'Spin',
      trainType: 'None'
    })
  })

  it('a fishing step sends its type and no ranges', () => {
    const params = { ...initialParamsFor(wild), PhaseName: '2-1 Route 32', TargetType: 'ShinyTarget', EncounterType: 'FishOldRod' }

    expect(stepArguments(wild, params)).toStrictEqual({
      eventName: 'Wild Encounter',
      phaseName: '2-1 Route 32',
      targetType: 'ShinyTarget',
      encounterType: 'FishOldRod',
      trainType: 'None'
    })
  })

  it('TrainType None sends no Pickup, TargetLevel or SwitchSlot', () => {
    const params = { ...initialParamsFor(wild), PhaseName: '2-1 Route 32', TargetType: 'ShinyTarget', EncounterType: 'Spin', TargetLevel: '50', Pickup: 'true' }

    const body = stepArguments(wild, params)

    expect(body).not.toHaveProperty('pickup')
    expect(body).not.toHaveProperty('targetLevel')
    expect(body).not.toHaveProperty('switchSlot')
  })

  it('Wait is its eventName only', () => {
    expect(stepArguments(wait, initialParamsFor(wait))).toStrictEqual({ eventName: 'Wait' })
  })
})

describe('paramsFromArguments', () => {
  const nulls = { phaseName: null, targetType: null, encounterType: null, xRange: null, yRange: null, trainType: null, targetLevel: null, switchSlot: null, pickup: null, catchShinies: null, huntPlan: null, soundOn: null }
  const withoutNulls = (body: Record<string, unknown>): Record<string, unknown> => Object.fromEntries(Object.entries(body).filter(([, v]) => v !== null))

  it("reads R6a's camelCase body with nulls back into the form's params", () => {
    const body = { ...nulls, eventName: 'Wild Encounter', phaseName: '1-4 Route 30', targetType: 'PhaseTarget', encounterType: 'Run', xRange: 2, yRange: 0, trainType: 'Standard', pickup: true }

    expect(paramsFromArguments(wild, body)).toEqual({
      PhaseName: '1-4 Route 30',
      TargetType: 'PhaseTarget',
      EncounterType: 'Run',
      TrainType: 'Standard',
      CatchShinies: '',
      xRange: '2',
      yRange: '0',
      TargetLevel: '',
      SwitchSlot: '2',
      Pickup: 'true'
    })
  })

  it('round-trips', () => {
    const run = { ...nulls, eventName: 'Wild Encounter', phaseName: '1-4 Route 30', targetType: 'PhaseTarget', encounterType: 'Run', xRange: 2, yRange: 2, trainType: 'Standard', targetLevel: 101, pickup: true, catchShinies: true }
    const spin = { ...nulls, eventName: 'Wild Encounter', phaseName: '2-1 Route 32', targetType: 'ShinyTarget', encounterType: 'Spin', trainType: 'None' }
    const waitBody = { ...nulls, eventName: 'Wait' }

    for (const [schema, body] of [[wild, run], [wild, spin], [wait, waitBody]] as const) {
      expect(stepArguments(schema, paramsFromArguments(schema, body))).toStrictEqual(withoutNulls(body))
    }
  })
})

describe('the Plan action', () => {
  const plan: EventArgumentOptions = { name: 'Plan', requiredParameters: ['HuntPlan'], choices: { HuntPlan: ['Johto nights', 'Pickup days'] } }

  it('labels the field Plan', () => {
    expect(getParamLabel('HuntPlan')).toBe('Plan')
  })

  it('a Plan action with no plan picked is not filled, and with one it is', () => {
    expect(requiredParamsFilled(plan, initialParamsFor(plan))).toBe(false)
    expect(requiredParamsFilled(plan, { HuntPlan: 'Johto nights' })).toBe(true)
  })

  it('the Start body carries the picked plan', () => {
    expect(buildLegBody({ HuntPlan: 'Johto nights' })).toStrictEqual({ HuntPlan: 'Johto nights' })
  })
})

describe('the Phone Stones action', () => {
  const phoneStones: EventArgumentOptions = { name: 'Phone Stones', optionalParameters: ['LeafStones', 'FireStones'] }
  const canRun = (LeafStones: string, FireStones: string): boolean => requiredParamsFilled(phoneStones, { LeafStones, FireStones })

  it('labels the two fields Leaf Stones and Fire Stones', () => {
    expect(phoneStones.optionalParameters!.map(getParamLabel)).toEqual(['Leaf Stones', 'Fire Stones'])
  })

  it('starts with neither ticked, and cannot run', () => {
    expect(initialParamsFor(phoneStones)).toEqual({ LeafStones: '', FireStones: '' })
    expect(requiredParamsFilled(phoneStones, initialParamsFor(phoneStones))).toBe(false)
  })

  it('runs with one stone or both ticked, each at 1 to 99', () => {
    expect(canRun('3', '')).toBe(true)
    expect(canRun('', '1')).toBe(true)
    expect(canRun('99', '1')).toBe(true)
  })

  it('does not run with an emptied number, held as 0, or one that is not 1 to 99', () => {
    expect(canRun('3', '0')).toBe(false)
    for (const amount of ['0', '100', '-1', '1.5']) {
      expect(canRun(amount, '')).toBe(false)
    }
  })

  it('the Start body leaves out an unticked stone', () => {
    expect(buildLegBody({ LeafStones: '3', FireStones: '' })).toStrictEqual({ LeafStones: '3' })
  })
})

describe('estimateText', () => {
  const ginaFirst: PhoneStonesFirst = { giver: 'Gina', stone: 'Leaf', stones: 2, then: 'Alan', hours: 71 }

  it('says so when the bag already holds enough', () => {
    expect(estimateText({ hours: 0, first: null, notRegistered: [] })).toBe('The bag already holds enough.')
  })

  it('gives the hours alone when every number is registered', () => {
    expect(estimateText({ hours: 88, first: null, notRegistered: [] })).toBe('About 88 hours.')
  })

  it('names the numbers still to register', () => {
    expect(estimateText({ hours: 88, first: null, notRegistered: ['Gina'] })).toBe("About 88 hours, once Gina's number is registered.")
    expect(estimateText({ hours: 116, first: null, notRegistered: ['Gina', 'Alan'] })).toBe("About 116 hours, once Gina's and Alan's numbers are registered.")
  })

  it('gives the quicker order with its own hours', () => {
    expect(estimateText({ hours: 91, first: ginaFirst, notRegistered: ['Alan'] })).toBe('About 71 hours. Quicker: Gina alone for 2 Leaf Stones, then register Alan.')
  })

  it('adds who is missing when neither giver of the quicker order is registered', () => {
    expect(estimateText({ hours: 91, first: ginaFirst, notRegistered: ['Gina', 'Alan'] })).toBe(
      'About 71 hours. Quicker: Gina alone for 2 Leaf Stones, then register Alan. Not registered yet: Gina and Alan.'
    )
  })

  it('names one stone in the singular, and Alan first for Fire Stones', () => {
    expect(estimateText({ hours: 91, first: { ...ginaFirst, stones: 1 }, notRegistered: ['Alan'] })).toBe('About 71 hours. Quicker: Gina alone for 1 Leaf Stone, then register Alan.')
    expect(estimateText({ hours: 151, first: { giver: 'Alan', stone: 'Fire', stones: 3, then: 'Gina', hours: 120 }, notRegistered: ['Gina'] })).toBe(
      'About 120 hours. Quicker: Alan alone for 3 Fire Stones, then register Gina.'
    )
  })
})
