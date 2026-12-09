import { describe, expect, it } from 'vitest'
import type { Condition, EventArgumentOptions, GameRomInfo } from '../../types/api'
import { legsVisible, visibleConditionalsOf } from './actionSchema'
import { boxConditionals, boxFilled, boxGames, boxParams, boxSchema, MODE_OPTIONS } from './TopLevelActionForm'

const neq = (value: string): Condition => ({ conditionType: 'Neq', name: 'Mode', value })

// The Shiny Starter Hunt entry of EventRegistry.cs, as the server sends it.
const starterHunt: EventArgumentOptions = {
  name: 'Shiny Starter Hunt',
  requiredParameters: ['Mode'],
  conditionalParameters: [
    { name: 'PhaseName', required: true, hideIfConditionNotMet: true, condition: { conditionType: 'Eq', name: 'Mode', value: 'RS' } },
    { name: 'Emulators', required: false, hideIfConditionNotMet: true, condition: neq('HGSS') }
  ],
  legCondition: neq('HGSS'),
  legParameters: {
    name: 'Starter',
    requiredParameters: ['GameName', 'Starter'],
    optionalParameters: ['RecordingName', 'RequireFemale'],
    conditionalParameters: [
      { name: 'PhaseName', required: true, hideIfConditionNotMet: true, condition: neq('RS') },
      { name: 'TrainerName', required: true, hideIfConditionNotMet: true, condition: neq('RS') },
      { name: 'TrainerGender', required: false, hideIfConditionNotMet: true, condition: neq('RS') },
      { name: 'RivalName', required: true, hideIfConditionNotMet: true, condition: neq('RS') }
    ],
    choices: {
      Starter: ['Treecko', 'Torchic', 'Mudkip', 'Turtwig', 'Chimchar', 'Piplup'],
      TrainerGender: ['Boy', 'Girl']
    },
    modeChoices: {
      RS: { Starter: ['Treecko', 'Torchic', 'Mudkip'] },
      DP: { Starter: ['Turtwig', 'Chimchar', 'Piplup'] },
      Pt: { Starter: ['Turtwig', 'Chimchar', 'Piplup'] }
    }
  }
}
const box = starterHunt.legParameters!

function rom(handle: string, flavor: string | null): GameRomInfo {
  return { handle, console: '', flavor, gameName: '', gameCode: '', language: '', revision: 0, displayName: '', revisionSupport: 'Tested' }
}

describe('MODE_OPTIONS', () => {
  it('offers the four game families', () => {
    expect(MODE_OPTIONS).toEqual([
      { value: 'HGSS', label: 'HeartGold / SoulSilver' },
      { value: 'RS', label: 'Ruby / Sapphire' },
      { value: 'DP', label: 'Diamond / Pearl' },
      { value: 'Pt', label: 'Platinum' }
    ])
  })
})

describe('the starter hunt\'s own fields', () => {
  it.each(['RS', 'DP', 'Pt'])('shows the boxes and Emulators on %s', (mode) => {
    expect(legsVisible(starterHunt, { Mode: mode })).toBe(true)
    expect(visibleConditionalsOf(starterHunt, { Mode: mode }).map((cp) => cp.name)).toContain('Emulators')
  })

  it('shows neither on HGSS', () => {
    expect(legsVisible(starterHunt, { Mode: 'HGSS' })).toBe(false)
    expect(visibleConditionalsOf(starterHunt, { Mode: 'HGSS' })).toEqual([])
  })

  it('shows the hunt\'s Milestone on RS only', () => {
    expect(visibleConditionalsOf(starterHunt, { Mode: 'RS' }).map((cp) => cp.name)).toContain('PhaseName')
    for (const mode of ['DP', 'Pt']) {
      expect(visibleConditionalsOf(starterHunt, { Mode: mode }).map((cp) => cp.name)).not.toContain('PhaseName')
    }
  })
})

describe('boxConditionals', () => {
  it.each(['DP', 'Pt'])('names the save\'s fields on %s', (mode) => {
    expect(boxConditionals(box, { GameName: '', Starter: '' }, { Mode: mode }).map((cp) => cp.name))
      .toEqual(['PhaseName', 'TrainerName', 'TrainerGender', 'RivalName'])
  })

  it('names none on RS, even with the hunt\'s Milestone filled', () => {
    expect(boxConditionals(box, { GameName: '', Starter: '' }, { Mode: 'RS', PhaseName: '1-1 Littleroot' })).toEqual([])
  })
})

describe('boxFilled', () => {
  const games = [rom('Ruby.gba', 'RS'), rom('Diamond.nds', 'DP'), rom('Platinum.nds', 'Pt')]
  const offered = (mode: string): GameRomInfo[] => boxGames(starterHunt, { Mode: mode }, games)
  const picked = { GameName: 'Diamond.nds', Starter: 'Turtwig', PhaseName: '', TrainerName: '', TrainerGender: '', RivalName: '' }

  it('is false for a DP box with only Game and Starter', () => {
    expect(boxFilled(box, picked, { Mode: 'DP' }, offered('DP'))).toBe(false)
  })

  it('is true for a DP box with Milestone, TrainerName and RivalName, TrainerGender left empty', () => {
    const leg = { ...picked, PhaseName: '1-1 Lake Verity', TrainerName: 'Lucas', RivalName: 'Barry' }

    expect(boxFilled(box, leg, { Mode: 'DP' }, offered('DP'))).toBe(true)
  })

  it('is true for an RS box with Game and Starter', () => {
    expect(boxFilled(box, { ...picked, GameName: 'Ruby.gba', Starter: 'Treecko' }, { Mode: 'RS' }, offered('RS'))).toBe(true)
  })

  it('is false once the Mode no longer offers the box\'s Game', () => {
    const leg = { GameName: 'Platinum.nds', Starter: 'Piplup', PhaseName: '1-1 Lake Verity', TrainerName: 'Dawn', TrainerGender: '', RivalName: 'Barry' }

    expect(boxFilled(box, leg, { Mode: 'Pt' }, offered('Pt'))).toBe(true)
    expect(boxFilled(box, leg, { Mode: 'DP' }, offered('DP'))).toBe(false)
    expect(boxFilled(box, leg, { Mode: 'RS' }, offered('RS'))).toBe(false)
  })

  it('is false once the Mode no longer offers the box\'s Starter', () => {
    const leg = { ...picked, GameName: 'Ruby.gba', Starter: 'Piplup' }

    expect(boxFilled(box, leg, { Mode: 'RS' }, offered('RS'))).toBe(false)
    expect(boxFilled(box, { ...leg, Starter: 'Mudkip' }, { Mode: 'RS' }, offered('RS'))).toBe(true)
  })

  it('is false for a starter the Mode does not offer even with every other field filled', () => {
    const leg = { GameName: 'Diamond.nds', Starter: 'Treecko', PhaseName: '1-1 Lake Verity', TrainerName: 'Lucas', TrainerGender: 'Boy', RivalName: 'Barry' }

    expect(boxFilled(box, leg, { Mode: 'DP' }, offered('DP'))).toBe(false)
  })
})

describe('boxSchema', () => {
  it('offers Treecko, Torchic and Mudkip on RS', () => {
    expect(boxSchema(box, { Mode: 'RS' }).choices?.['Starter']).toEqual(['Treecko', 'Torchic', 'Mudkip'])
  })

  it.each(['DP', 'Pt'])('offers Turtwig, Chimchar and Piplup on %s', (mode) => {
    expect(boxSchema(box, { Mode: mode }).choices?.['Starter']).toEqual(['Turtwig', 'Chimchar', 'Piplup'])
  })

  it('keeps the full list with no Mode picked', () => {
    expect(boxSchema(box, {}).choices?.['Starter']).toEqual(['Treecko', 'Torchic', 'Mudkip', 'Turtwig', 'Chimchar', 'Piplup'])
  })

  it('keeps TrainerGender\'s list on every Mode', () => {
    for (const mode of ['RS', 'DP', 'Pt']) {
      expect(boxSchema(box, { Mode: mode }).choices?.['TrainerGender']).toEqual(['Boy', 'Girl'])
    }
  })

  it('returns a schema without modeChoices unchanged', () => {
    const leg: EventArgumentOptions = { name: 'Leg', requiredParameters: ['PhaseName'] }

    expect(boxSchema(leg, { Mode: 'DP' })).toBe(leg)
  })
})

describe('boxParams', () => {
  const leg = { GameName: 'Platinum.nds', Starter: 'Piplup', RecordingName: '', RequireFemale: 'false', PhaseName: '', TrainerName: 'Dawn', TrainerGender: '', RivalName: '' }

  it('drops a TrainerName in RS mode', () => {
    expect(boxParams(box, leg, { Mode: 'RS' })).not.toHaveProperty('TrainerName')
    expect(boxParams(box, leg, { Mode: 'RS' })).not.toHaveProperty('PhaseName')
  })

  it('keeps it in Pt mode', () => {
    expect(boxParams(box, leg, { Mode: 'Pt' })).toMatchObject({ GameName: 'Platinum.nds', Starter: 'Piplup', TrainerName: 'Dawn' })
  })
})

describe('boxGames', () => {
  const games = [rom('Ruby.gba', 'RS'), rom('Diamond.nds', 'DP'), rom('Platinum.nds', 'Pt'), rom('Other.gba', null)]

  it('offers only the chosen Mode\'s ROMs', () => {
    expect(boxGames(starterHunt, { Mode: 'DP' }, games).map((g) => g.handle)).toEqual(['Diamond.nds'])
    expect(boxGames(starterHunt, { Mode: 'RS' }, games).map((g) => g.handle)).toEqual(['Ruby.gba'])
  })

  it('offers every ROM on an action without a Mode', () => {
    expect(boxGames({ name: 'Chained Encounter' }, {}, games)).toEqual(games)
  })
})
