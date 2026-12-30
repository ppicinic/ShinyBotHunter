import { describe, expect, it } from 'vitest'
import type { GoalPreset, PhaseInfo, PhasePokemonInfo, RomVersion, RowDefault, SeedRow } from '../../types/api'
import type { Draft } from './milestoneSaveRules'
import { draftRows, evolutionsCover, genderRows, genderSign, nameTaken, renamed, resetAmount, resetDraftRow, rowKey, saveRefusal, savePayload } from './milestoneSaveRules'

function phase(name: string): PhaseInfo {
  return { gameName: 'HGSS', name, pokemon: [], isStatic: false, location: null, gameFiles: [], archived: false }
}

function seed(name: string, speciesId: number, amount: number, version: RomVersion | null = null, formCode?: string, hidden = false, hasFemaleForm = false): SeedRow {
  return {
    name,
    speciesId,
    amount,
    formCode: formCode ?? name.toLowerCase(),
    requireSpecificForm: formCode !== undefined,
    hasFemaleForm,
    hidden,
    version,
    times: ['Morning', 'Day']
  }
}

function draft(rows: SeedRow[], patch: Partial<Draft> = {}): Draft {
  return { location: '34-land', version: null, preset: 'LivingDex', seed: rows, edited: {}, editedHide: {}, editedCover: {}, evolutionsCover: null, removed: [], added: [], ...patch }
}

const amounts = (d: Draft): [string, number][] => draftRows(d).map((r) => [r.formCode, r.amount])
const ticks = (d: Draft): boolean[] => draftRows(d).map((r) => r.hidden)

// Zubat's any-form, Male and Female rows (keys '#41', 'zubat', 'zubat;f'), at amounts and Hide ticks
const zubat = (amount: [number, number, number], hidden: [boolean, boolean, boolean], version: RomVersion | null = null): SeedRow[] => [
  seed('Zubat', 41, amount[0], version, undefined, hidden[0], true),
  seed('Zubat', 41, amount[1], version, 'zubat', hidden[1], true),
  seed('Zubat', 41, amount[2], version, 'zubat;f', hidden[2], true)
]

function saved(name: string, speciesId: number, patch: Partial<PhasePokemonInfo> = {}): PhasePokemonInfo {
  return { name, speciesId, amount: 1, formCode: name.toLowerCase(), requireSpecificForm: false, hasFemaleForm: false, hidden: false, ...patch }
}

describe('rowKey', () => {
  it('a gender row, a form row and the any-form row differ', () => {
    const rows = [saved('Weedle', 13), saved('Weedle', 13, { gender: 0 }), saved('Weedle', 13, { gender: 1 }), saved('Weedle', 13, { gender: 2 })]
    expect(rows.map(rowKey)).toEqual(['#13', '#13', '#13;m', '#13;f'])
    expect(rowKey(saved('Zubat', 41, { formCode: 'zubat;f', requireSpecificForm: true, gender: 1 }))).toBe('zubat;f')
  })
})

describe('genderSign', () => {
  it('♀ and ♂ for gender rows and for form rows', () => {
    const form = { requireSpecificForm: true, hasFemaleForm: true }
    const rows = [saved('Weedle', 13, { gender: 2 }), saved('Weedle', 13, { gender: 1 }), saved('Zubat', 41, { ...form, formCode: 'zubat;f' }), saved('Zubat', 41, form)]
    expect(rows.map(genderSign)).toEqual(['♀', '♂', '♀', '♂'])
  })

  it('none for an any-form row, an Unown letter and a required form that also has a gender', () => {
    const rows = [
      saved('Zubat', 41, { hasFemaleForm: true }),
      saved('Unown', 201, { formCode: 'unown-f', requireSpecificForm: true }),
      saved('Weedle', 13, { requireSpecificForm: true, gender: 2 })
    ]
    expect(rows.map(genderSign)).toEqual(['', '', ''])
  })
})

describe('genderRows', () => {
  const amountsByKey = (byKey: Record<string, number>): Record<string, RowDefault> =>
    Object.fromEntries(Object.entries(byKey).map(([key, amount]) => [key, { name: key, amount, coveredBy: [] }]))
  const hgss = amountsByKey({ '#13': 3, '#13;m': 3, '#13;f': 3, '#41': 3, zubat: 2, 'zubat;f': 2, '#100': 2, '#113': 2, '#113;m': 0, '#113;f': 2 })
  const zubat = saved('Zubat', 41)
  const zubatMale = { ...zubat, requireSpecificForm: true, hasFemaleForm: true }
  const zubatFemale = { ...zubatMale, formCode: 'zubat;f' }

  it('a one-look species gets gender rows at 1, shown and with no list of its own', () => {
    const weedle = saved('Weedle', 13, { amount: 3, hidden: true, coveredBy: [] })
    const female = saved('Weedle', 13, { gender: 2, coveredBy: null })
    const male = saved('Weedle', 13, { gender: 1, coveredBy: null })
    expect(genderRows(weedle, [weedle], hgss)).toEqual([female, male])
    expect(genderRows(weedle, [weedle, female], hgss)).toEqual([male])
    expect(genderRows(zubat, [zubat], amountsByKey({ '#41': 3, '#41;m': 3, '#41;f': 3 })).map(rowKey)).toEqual(['#41;f', '#41;m'])
  })

  it('a two-look species gets back only the form row it lacks', () => {
    expect(genderRows(zubat, [zubat, zubatMale], hgss)).toEqual([{ ...zubatFemale, coveredBy: null }])
    expect(genderRows(zubat, [zubat, zubatFemale], hgss)).toEqual([{ ...zubatMale, coveredBy: null }])
    expect(genderRows(zubat, [zubat, zubatMale, zubatFemale], hgss)).toEqual([])
  })

  it('none for a genderless species, a gender at 0, a gender or form row, an unknown species, or before the defaults arrive', () => {
    const keys = (row: PhasePokemonInfo, defaults = hgss): string[] => genderRows(row, [row], defaults).map(rowKey)
    expect(keys(saved('Voltorb', 100))).toEqual([])
    expect(keys(saved('Chansey', 113))).toEqual(['#113;f'])
    expect(keys(saved('Weedle', 13, { gender: 2 }))).toEqual([])
    expect(keys(zubatMale)).toEqual([])
    expect(keys(saved('', 0))).toEqual([])
    expect(keys(saved('Weedle', 13), {})).toEqual([])
  })

  it('an added female row is saved with its gender and survives a change of preset', () => {
    const d = draft([seed('Weedle', 13, 3)])
    const [female] = genderRows(draftRows(d)[0], draftRows(d), hgss)
    const none = { ...d, preset: 'None' as const, seed: [seed('Weedle', 13, 0)], added: [female] }
    expect(savePayload(phase(''), none, 'HGSS', 'Route 30 - Grass').pokemon).toMatchObject([{ amount: 0 }, { speciesId: 13, amount: 1, gender: 2, requireSpecificForm: false }])
  })
})

describe('draftRows', () => {
  it('takes the seed\'s amounts', () => {
    expect(amounts(draft([seed('Pidgey', 16, 3), seed('Rattata', 19, 2)]))).toEqual([['pidgey', 3], ['rattata', 2]])
  })

  it('a change of preset replaces only amounts not typed by hand', () => {
    const living = draft([seed('Pidgey', 16, 3), seed('Rattata', 19, 2)], { edited: { '#19': 5 } })
    const none = { ...living, preset: 'None' as const, seed: [seed('Pidgey', 16, 0), seed('Rattata', 19, 0)] }
    expect(amounts(none)).toEqual([['pidgey', 0], ['rattata', 5]])
  })

  it('a typed amount and a removal survive a change of version', () => {
    const both = [seed('Pidgey', 16, 3), seed('Weedle', 13, 3, 'SoulSilver'), seed('Rattata', 19, 2)]
    const typed = draft(both, { edited: { '#13': 2 }, removed: ['#19'] })
    const heartGold = { ...typed, version: 'HeartGold' as const, seed: [seed('Pidgey', 16, 3), seed('Rattata', 19, 2)] }
    expect(amounts(heartGold)).toEqual([['pidgey', 3]])
    expect(amounts({ ...heartGold, version: null, seed: both })).toEqual([['pidgey', 3], ['weedle', 2]])
  })

  it('a form row and the any-form row are edited apart', () => {
    const female = draft([seed('Rattata', 19, 1), seed('Rattata', 19, 1, null, 'rattata;f')], { edited: { 'rattata;f': 4 } })
    expect(amounts(female)).toEqual([['rattata', 1], ['rattata;f', 4]])
  })

  it('rows added by hand come after the seed rows and survive a reseed', () => {
    const added = { name: 'Sentret', speciesId: 161, amount: 1, formCode: 'sentret', requireSpecificForm: false, hasFemaleForm: false, hidden: false }
    const d = draft([seed('Pidgey', 16, 3)], { added: [added] })
    expect(amounts(d)).toEqual([['pidgey', 3], ['sentret', 1]])
    expect(amounts({ ...d, seed: [seed('Pidgey', 16, 0)] })).toEqual([['pidgey', 0], ['sentret', 1]])
  })

  it("takes the seed's Hide ticks", () => {
    expect(ticks(draft(zubat([0, 0, 2], [true, false, false])))).toEqual([true, false, false])
  })

  it('a Hide tick changed by hand survives a change of preset and of version', () => {
    const living = draft(zubat([3, 2, 0], [false, false, false]), { editedHide: { 'zubat;f': true } })
    const female = { ...living, preset: 'FemaleForms' as const, seed: zubat([0, 0, 2], [true, false, false]) }
    expect(ticks(female)).toEqual([true, false, true])
    const heartGold = { ...female, version: 'HeartGold' as const, seed: [seed('Pidgey', 16, 0)] }
    expect(ticks({ ...heartGold, version: null, seed: zubat([0, 0, 2], [true, false, false]) })).toEqual([true, false, true])
  })

  it("the any-form, Male and Female rows of one species are edited apart", () => {
    const d = draft(zubat([3, 2, 0], [false, false, false]), { edited: { zubat: 4 }, editedHide: { '#41': true } })
    expect(amounts(d)).toEqual([['zubat', 3], ['zubat', 4], ['zubat;f', 0]])
    expect(ticks(d)).toEqual([true, false, false])
  })

  it("a row's choice is saved, by itself as an empty list and an own list with its zeros", () => {
    const own = [{ speciesId: 291, upTo: 1 }, { speciesId: 292, upTo: 0 }]
    const d = draft([seed('Kakuna', 14, 2), seed('Nincada', 290, 2)], { editedCover: { '#14': [], '#290': own } })
    expect(draftRows(d).map((r) => r.coveredBy)).toEqual([[], own])
  })

  it('a row that follows the line stores no choice', () => {
    const d = draft([seed('Weedle', 13, 3), seed('Kakuna', 14, 2)], { editedCover: { '#14': null } })
    expect(draftRows(d).map((r) => r.coveredBy ?? null)).toEqual([null, null])
  })

  it('a choice survives a reseed, an amount of 0 and the switch off', () => {
    const d = draft([seed('Kakuna', 14, 2)], { editedCover: { '#14': [] } })
    expect(draftRows({ ...d, preset: 'None', seed: [seed('Kakuna', 14, 0)] })[0]).toMatchObject({ amount: 0, coveredBy: [] })
    expect(draftRows({ ...d, evolutionsCover: false })[0].coveredBy).toEqual([])
  })

  it('drops version and times from each row', () => {
    const [row] = draftRows(draft([seed('Weedle', 13, 3, 'SoulSilver')]))
    expect('version' in row).toBe(false)
    expect('times' in row).toBe(false)
  })
})

describe('resetDraftRow', () => {
  it('the row follows the preset again, now and after a change of preset; its Hide tick and the other rows stay', () => {
    const d = draft([seed('Weedle', 13, 3), seed('Kakuna', 14, 2)], {
      edited: { '#13': 5, '#14': 4 }, editedHide: { '#13': true }, editedCover: { '#13': [], '#14': [] }
    })
    const reset = resetDraftRow(d, '#13')
    expect(draftRows(reset)).toMatchObject([{ amount: 3, hidden: true, coveredBy: undefined }, { amount: 4, coveredBy: [] }])
    expect(amounts({ ...reset, preset: 'None', seed: [seed('Weedle', 13, 0), seed('Kakuna', 14, 0)] })).toEqual([['weedle', 0], ['kakuna', 4]])
  })
})

describe('resetAmount', () => {
  const weedle = (amount: number): PhasePokemonInfo =>
    ({ name: 'Weedle', speciesId: 13, amount, formCode: 'weedle', requireSpecificForm: false, hasFemaleForm: false, hidden: false })
  const entry = { name: 'Weedle', amount: 3, coveredBy: [{ speciesId: 14, upTo: 2 }] }

  it("the species' default, or 1 at a static place", () => {
    expect([5, 1].map((amount) => resetAmount(weedle(amount), entry, false))).toEqual([3, 3])
    expect(resetAmount(weedle(2), entry, true)).toBe(1)
  })

  it('a row at 0 stays at 0', () => {
    expect([false, true].map((isStatic) => resetAmount(weedle(0), entry, isStatic))).toEqual([0, 0])
  })
})

describe('evolutionsCover', () => {
  it('on for a draft of either Living dex, off for each other preset', () => {
    const presets: GoalPreset[] = ['LivingDex', 'LivingDexFemale', 'None', 'FemaleForms', 'VersionExclusives']
    expect(presets.map((preset) => evolutionsCover(phase(''), draft([], { preset })))).toEqual([true, true, false, false, false])
  })

  it('a switch clicked by hand survives a change of preset and of version', () => {
    const off = draft([], { evolutionsCover: false })
    const on = draft([], { preset: 'None', evolutionsCover: true })
    expect(evolutionsCover(phase(''), { ...off, version: 'HeartGold' })).toBe(false)
    expect(evolutionsCover(phase(''), { ...on, preset: 'FemaleForms', version: 'HeartGold' })).toBe(true)
  })

  it('a saved milestone shows its stored switch, and off when stored without one', () => {
    expect(evolutionsCover({ ...phase('Route 30'), evolutionsCover: true }, null)).toBe(true)
    expect(evolutionsCover({ ...phase('Route 30'), evolutionsCover: false }, null)).toBe(false)
    expect(evolutionsCover(phase('Route 30'), null)).toBe(false)
  })
})

describe('savePayload', () => {
  it('a milestone from game data saves the draft\'s rows and its location', () => {
    const payload = savePayload(phase(''), draft([seed('Pidgey', 16, 3)], { location: '35-land' }), 'HGSS', 'Route 31 - Grass')
    expect(payload.name).toBe('Route 31 - Grass')
    expect(payload.location).toBe('35-land')
    expect(payload.pokemon.map((p) => p.formCode)).toEqual(['pidgey'])
  })

  it('a milestone from game data saves its Hide ticks', () => {
    const payload = savePayload(phase(''), draft(zubat([0, 0, 0], [false, true, true]), { editedHide: { zubat: false } }), 'HGSS', 'Route 32 - Grass')
    expect(payload.pokemon.map((p) => p.hidden)).toEqual([false, false, true])
  })

  it('a draft saves its switch', () => {
    expect(savePayload(phase(''), draft([]), 'HGSS', 'Route 30 - Grass').evolutionsCover).toBe(true)
    expect(savePayload(phase(''), draft([], { evolutionsCover: false }), 'HGSS', 'Route 30 - Grass').evolutionsCover).toBe(false)
  })

  it("a saved milestone keeps its switch and each row's own choice", () => {
    const weedle = { name: 'Weedle', speciesId: 13, amount: 3, formCode: 'weedle', requireSpecificForm: false, hasFemaleForm: false, hidden: false }
    const form = { ...phase('Route 30'), evolutionsCover: true, pokemon: [weedle, { ...weedle, coveredBy: [] }, { ...weedle, coveredBy: [{ speciesId: 14, upTo: 1 }] }] }
    expect(savePayload(form, null, 'HGSS', 'Route 30')).toEqual(form)
  })

  it('a saved milestone saves its form rows, location, game files and archived', () => {
    const pidgey = { name: 'Pidgey', speciesId: 16, amount: 2, formCode: 'pidgey', requireSpecificForm: false, hasFemaleForm: false, hidden: true }
    const form = { ...phase('1-4 Route 30'), pokemon: [pidgey], location: '34-land', gameFiles: ['HG-1'], archived: true }
    expect(savePayload(form, null, 'HGSS', '1-4 Route 30')).toEqual(form)
  })

  it('a saved Platinum milestone made with Female forms keeps its rows', () => {
    const zubatForm = { requireSpecificForm: true, hasFemaleForm: true }
    const rows = [
      saved('Zubat', 41, { amount: 0, hasFemaleForm: true, hidden: true }),
      saved('Zubat', 41, { ...zubatForm, amount: 0 }),
      saved('Zubat', 41, { ...zubatForm, amount: 2, formCode: 'zubat;f' })
    ]
    const form = { ...phase('Route 203'), gameName: 'Pt', pokemon: rows }
    expect(savePayload(form, null, 'Pt', 'Route 203')).toEqual(form)
  })
})

describe('renamed', () => {
  it("another name over a saved row drops the old Pokémon's species, form, gender and own list", () => {
    const golbat = { name: 'Golbat', speciesId: 42, amount: 2, formCode: 'golbat', requireSpecificForm: true, hasFemaleForm: true, gender: 2 as const, hidden: true, coveredBy: [{ speciesId: 169, upTo: 1 }] }
    const typed = { ...golbat, ...renamed(golbat, 'Weedl') }
    expect(typed).toEqual({ ...golbat, name: 'Weedl', speciesId: 0, formCode: '', requireSpecificForm: false, gender: 0, coveredBy: null })
    const withForm = { ...typed, formCode: 'weedle' }
    expect({ ...withForm, ...renamed(withForm, 'Weedle') }).toEqual({ ...withForm, name: 'Weedle' })
  })
})

describe('nameTaken', () => {
  it('is true for a saved milestone\'s name, trimmed', () => {
    expect(nameTaken([phase('1-4 Route 30')], '  1-4 Route 30 ')).toBe(true)
  })

  it('is false for a free name', () => {
    expect(nameTaken([phase('1-4 Route 30')], 'Route 30 - Grass')).toBe(false)
  })
})

describe('saveRefusal', () => {
  const row = (name: string, speciesId: number): PhasePokemonInfo =>
    ({ name, speciesId, amount: 1, formCode: '', requireSpecificForm: false, hasFemaleForm: false, hidden: false })
  const named = (name: string, ...pokemon: PhasePokemonInfo[]): PhaseInfo => ({ ...phase(name), pokemon })
  const emptyRow = 'Row 1 has no Pokémon: type its name or remove the row.'

  it("refuses a new milestone's default empty Pokémon row", () => {
    expect(saveRefusal(named('Jirachi', row('', 0)), true, [])).toBe(emptyRow)
  })

  it('refuses a row whose name is only spaces', () => {
    expect(saveRefusal(named('Jirachi', row('  ', 0)), true, [])).toBe(emptyRow)
  })

  it('names the first empty row', () => {
    expect(saveRefusal(named('Route 1', row('Pidgey', 16), row('', 0)), true, [])).toBe('Row 2 has no Pokémon: type its name or remove the row.')
  })

  it('refuses an empty row added to a draft', () => {
    const payload = savePayload(phase(''), draft([seed('Pidgey', 16, 3)], { added: [row('', 0)] }), 'HGSS', 'Route 29 - Grass')
    expect(saveRefusal(payload, true, [])).toBe('Row 2 has no Pokémon: type its name or remove the row.')
  })

  it('accepts a draft made from game data whose form still holds the default empty row', () => {
    const form = named('', row('', 0))
    expect(saveRefusal(savePayload(form, draft([seed('Pidgey', 16, 3)]), 'HGSS', 'Route 29 - Grass'), true, [])).toBeNull()
  })

  it('accepts a typed name with no species yet', () => {
    expect(saveRefusal(named('Route 1', row('Pidgey', 0)), true, [])).toBeNull()
  })

  it('accepts a milestone with no rows', () => {
    expect(saveRefusal(named('Training'), true, [])).toBeNull()
  })

  it('asks for a name first', () => {
    expect(saveRefusal(named('', row('', 0)), true, [])).toBe('Milestone name is required')
  })

  it('refuses a taken name before an empty row', () => {
    expect(saveRefusal(named('1-4 Route 30', row('', 0)), true, [phase('1-4 Route 30')]))
      .toBe('A milestone named "1-4 Route 30" already exists; choose another name.')
  })

  it('lets a saved milestone keep its own name', () => {
    expect(saveRefusal(named('1-4 Route 30', row('Pidgey', 16)), false, [phase('1-4 Route 30')])).toBeNull()
  })
})
