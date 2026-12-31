import { createElement } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { describe, expect, it } from 'vitest'
import type { GameEncounterResponse, GameEncounterResponseBase, MilestoneLocation, PhaseEncounterResponse, PhasePokemonInfo, PlanTime, RowCount } from '../types/api'
import { floorHeight, PhaseCard, phaseCardRows, rowHeightFor } from './PhaseCard'

function counts(encounters: number, shinyEncounters: number, shiniesCaught: number): { encounters: number; shinyEncounters: number; shiniesCaught: number } {
  return { encounters, shinyEncounters, shiniesCaught }
}

function pokemon(name: string, speciesId: number): PhasePokemonInfo {
  return { name, speciesId, amount: 1, formCode: name.toLowerCase(), requireSpecificForm: false, hasFemaleForm: false, hidden: false }
}

function sent(count: number, caught = count, fromLater = 0, fromEarlier = 0): RowCount {
  return { count, caught, fromLater, fromEarlier }
}

function card(
  rows: PhasePokemonInfo[],
  location: MilestoneLocation | null,
  encounterData: GameEncounterResponse | null = null,
  rowCounts: Record<string, RowCount> = {}
): string {
  const phaseInfo = { gameName: 'HGSS', name: 'Route 30', pokemon: rows, isStatic: false, location: null, gameFiles: [], archived: false }
  const subscription = { game: 'HGSS', phase: 'Route 30', gameName: 'HG-QA', encounterData, rowCounts, phaseInfo, rowNames: rows.map((r) => r.name), location, notFound: false }
  return renderToStaticMarkup(createElement(PhaseCard, { subscription }))
}

function at(key: string, times: PlanTime[], share: number | null, hiddenNow = false): MilestoneLocation['rows'][number] {
  return { key, version: null, times, share, hiddenNow }
}

// The card's header, up to the body below it
function header(html: string): string {
  return html.slice(html.indexOf('card-header'), html.indexOf('flex-1 overflow-hidden'))
}

// The card's footer, below the body
function footer(html: string): string {
  return html.slice(html.indexOf('border-t border-card-border'))
}

describe('PhaseCard', () => {
  it("a milestone with no location draws today's rows and the phase count in the footer", () => {
    const encounterData = {
      gameSpecificResponse: { 'HG-QA': { pokemonEncounters: { '#16': counts(12, 0, 0) }, phaseEncounters: { 'Route 30': { phaseCount: 7, pokemonEncounters: { '#16': counts(5, 0, 0) } } } } }
    } as unknown as GameEncounterResponse

    const html = card([pokemon('Pidgey', 16), pokemon('Rattata', 19)], null, encounterData)

    expect([html.includes('Pidgey'), html.includes('Rattata'), html.includes('>5<'), html.includes('>12<')]).toEqual([true, true, true, true])
    expect(html.includes('row-share')).toBe(false)
    expect(footer(html)).toMatch(/Phase: <span[^>]*>7<\/span>/)
    expect(header(html)).not.toContain('Phase:')
  })

  it('draws the phase count and the rate in the footer and no "not live" anywhere', () => {
    const encounterData = { gameSpecificResponse: { 'HG-QA': { phaseEncounters: { 'Route 30': { phaseCount: 42 } } } } } as unknown as GameEncounterResponse
    const location = { rows: [at('#16', ['Morning', 'Day'], null)] }

    const html = card([pokemon('Pidgey', 16)], location, encounterData)

    expect(footer(html)).toMatch(/Phase: <span[^>]*>42<\/span>/)
    expect(footer(html)).toMatch(/Rate: <span[^>]*>—<\/span>/)
    expect([header(html).includes('Rate:'), html.includes('not live')]).toEqual([false, false])
  })

  it('draws the share under the name for a milestone with a location', () => {
    const location = { rows: [at('#69', ['Morning', 'Day', 'Night'], 0.308)] }

    const html = card([pokemon('Bellsprout', 69)], location)

    expect(html).toMatch(/Bellsprout<\/span><div data-testid="row-share"[^>]*>30.80 %<\/div><\/td>/)
    expect(html).not.toContain('>Share<')
  })

  it('draws no time-of-day label on a timed row', () => {
    const location = { rows: [at('#16', ['Morning', 'Day'], 0.4), at('#19', ['Morning', 'Day', 'Night'], 0.25)] }

    const html = card([pokemon('Pidgey', 16), pokemon('Rattata', 19)], location)

    expect([html.includes('row-share'), html.includes('time-pill'), html.includes('morning'), html.includes('all day')]).toEqual([true, false, false, false])
  })

  it('draws no row and no summary for the rows hidden now', () => {
    const location = { rows: [at('#16', ['Morning', 'Day'], 0.6), at('#163', ['Night'], null, true), at('#167', ['Night'], null, true), at('#19', ['Morning', 'Day', 'Night'], 0.4)] }

    const html = card([pokemon('Pidgey', 16), pokemon('Hoothoot', 163), pokemon('Spinarak', 167), pokemon('Rattata', 19)], location)

    expect([html.includes('Hoothoot'), html.includes('Spinarak'), html.includes('more at')]).toEqual([false, false, false])
    expect(html.match(/<tr/g)).toHaveLength(3)
  })

  it('keeps the table with only its headings when every row is hidden now', () => {
    const location = { rows: [at('#163', ['Night'], null, true)] }

    const html = card([pokemon('Hoothoot', 163)], location)

    expect([html.includes('<table'), html.includes('No Pokémon')]).toEqual([true, false])
    expect(html.match(/<tr/g)).toHaveLength(1)
  })

  it('does not draw a row blocked by Repel', () => {
    const location = { rows: [at('#19', ['Morning', 'Day', 'Night'], 0), at('#16', ['Morning', 'Day'], 1)] }

    const html = card([pokemon('Rattata', 19), pokemon('Pidgey', 16)], location)

    expect([html.includes('Rattata'), html.includes('Pidgey')]).toEqual([false, true])
  })

  it('a hidden row is not drawn and Encounters and Phase are unchanged', () => {
    const encounterData = {
      gameSpecificResponse: {
        'HG-QA': {
          pokemonEncounters: { '#16': counts(12, 0, 0), '#19': counts(30, 0, 0) },
          phaseEncounters: { 'Route 30': { phaseCount: 9, allPokemonCounts: counts(25, 0, 0), pokemonEncounters: { '#16': counts(5, 0, 0), '#19': counts(20, 0, 0) } } }
        }
      }
    } as unknown as GameEncounterResponse

    const html = card([pokemon('Pidgey', 16), { ...pokemon('Rattata', 19), hidden: true }], null, encounterData)

    expect([html.includes('Pidgey'), html.includes('Rattata')]).toEqual([true, false])
    expect(header(html)).toMatch(/phase-encounter-count"[^>]*>25</)
    expect(footer(html)).toMatch(/Phase: <span[^>]*>9<\/span>/)
  })

  it('draws the sent count over the amount, with the split on hover', () => {
    const rows = [
      { ...pokemon('Weedle', 13), amount: 3 },
      { ...pokemon('Kakuna', 14), amount: 2 },
      pokemon('Beedrill', 15),
      { ...pokemon('Pidgey', 16), amount: 3 }
    ]

    const html = card(rows, null, null, { '#13': sent(2, 0, 2), '#14': sent(2, 1, 1), '#15': sent(1), '#16': sent(3, 1, 1, 1) })

    expect(html).toContain('>Progress</th>')
    expect(html).toMatch(/<span title="0 caught · 2 from later evolutions" class="[^"]*border-dotted[^"]*">2\/3<\/span>/)
    expect(html).toMatch(/<span title="1 caught · 1 from later evolutions" class="[^"]*border-dotted[^"]*">2\/2<\/span>/)
    expect(html).toContain('<span>1/1</span>')
    expect(html).toMatch(/<span title="1 caught · 1 from later evolutions · 1 from earlier evolutions" class="[^"]*border-dotted[^"]*">3\/3<\/span>/)
    expect(html.match(/✓/g)).toHaveLength(3)
  })

  it('a row filled only by earlier evolutions says so on hover', () => {
    const rows = [{ ...pokemon('Weedle', 13), amount: 3 }, { ...pokemon('Kakuna', 14), amount: 2 }]

    const html = card(rows, null, null, { '#13': sent(3), '#14': sent(2, 0, 0, 2) })

    expect(html).toContain('<span>3/3</span>')
    expect(html).toMatch(/<span title="0 caught · 2 from earlier evolutions" class="[^"]*border-dotted[^"]*">2\/2<\/span>/)
  })

  it('a row with no count sent reads 0', () => {
    const html = card([pokemon('Pidgey', 16)], null)

    expect(html).toContain('<span>0/1</span>')
    expect(html).not.toContain('✓')
  })

  it('a row at 0 reads tracked and is never complete', () => {
    const rows = [{ ...pokemon('Pidgey', 16), amount: 0 }, { ...pokemon('Rattata', 19), amount: 0 }]

    const html = card(rows, null, null, { '#16': sent(2) })

    expect(html).toMatch(/<div>2<span[^>]*>tracked<\/span>/)
    expect(html).toMatch(/<div>0<span[^>]*>tracked<\/span>/)
    expect(html).not.toContain('✓')
  })

  it('a count above the amount is complete', () => {
    const html = card([{ ...pokemon('Pidgey', 16), amount: 2 }], null, null, { '#16': sent(3) })

    expect(html).toContain('<span>3/2</span>')
    expect(html).toContain('✓')
  })

  it('a caught spare is not missed', () => {
    const encounterData = { gameSpecificResponse: { 'HG-QA': { pokemonEncounters: { '#16': counts(20, 3, 3) } } } } as unknown as GameEncounterResponse

    const html = card([pokemon('Pidgey', 16)], null, encounterData, { '#16': sent(1) })

    expect(html).toContain('<span>1/1</span>')
    expect(html).not.toContain('missed')
  })
})

describe('phaseCardRows', () => {
  it("a stored phase's rows are today's", () => {
    const pokemon: PhasePokemonInfo[] = [
      { name: 'Spinarak', speciesId: 167, amount: 2, formCode: 'spinarak', requireSpecificForm: false, hasFemaleForm: false, hidden: false },
      { name: 'Bidoof', speciesId: 399, amount: 1, formCode: 'bidoof;f', requireSpecificForm: true, hasFemaleForm: true, hidden: false },
      { name: 'Bidoof', speciesId: 399, amount: 0, formCode: 'bidoof', requireSpecificForm: true, hasFemaleForm: true, hidden: false }
    ]
    const phaseData = { pokemonEncounters: { '#167': counts(4, 0, 0), 'bidoof;f': counts(2, 0, 0) } } as unknown as PhaseEncounterResponse
    const scopedData = {
      pokemonEncounters: { '#167': counts(10, 3, 1), 'bidoof;f': counts(6, 1, 1), bidoof: counts(7, 0, 0) }
    } as unknown as GameEncounterResponseBase

    const result = phaseCardRows(pokemon, ['Spinarak', 'Bidoof', 'Bidoof'], phaseData, scopedData, null)

    expect(result).toEqual([
      { key: '#167', name: 'Spinarak', sprite: 'spinarak', genderSymbol: '', amount: 2, encountersHere: 4, encountersOnFile: 10, missed: 2, share: null },
      { key: 'bidoof;f', name: 'Bidoof', sprite: 'bidoof;f', genderSymbol: '♀', amount: 1, encountersHere: 2, encountersOnFile: 6, missed: 0, share: null },
      { key: 'bidoof', name: 'Bidoof', sprite: 'bidoof', genderSymbol: '♂', amount: 0, encountersHere: 0, encountersOnFile: 7, missed: 0, share: null }
    ])
  })

  it("takes each row's share from the location by position", () => {
    const location = { rows: [at('#16', ['Morning', 'Day'], 0.4), at('#19', [], null)] }

    const result = phaseCardRows([pokemon('Pidgey', 16), pokemon('Rattata', 19)], ['Pidgey', 'Rattata'], undefined, undefined, location)

    expect(result.map((r) => [r.key, r.share])).toEqual([['#16', 0.4], ['#19', null]])
  })

  it('drops a row hidden now and a row at a zero share', () => {
    const location = {
      rows: [at('#16', ['Morning', 'Day'], 0.4), at('#163', ['Night'], null, true), at('#19', ['Morning', 'Day', 'Night'], 0), at('#21', ['Morning', 'Day'], 0.6)]
    }

    const result = phaseCardRows([pokemon('Pidgey', 16), pokemon('Hoothoot', 163), pokemon('Rattata', 19), pokemon('Spearow', 21)], ['Pidgey', 'Hoothoot', 'Rattata', 'Spearow'], undefined, undefined, location)

    expect(result.map((r) => r.key)).toEqual(['#16', '#21'])
  })

  it('drops a row the operator hid, with or without a location', () => {
    const rows = [pokemon('Pidgey', 16), { ...pokemon('Hoothoot', 163), hidden: true }, pokemon('Rattata', 19)]
    const location = { rows: [at('#16', ['Morning', 'Day'], 0.4), at('#163', ['Night'], 0.2), at('#19', ['Morning', 'Day', 'Night'], 0.3)] }

    expect(phaseCardRows(rows, ['Pidgey', 'Hoothoot', 'Rattata'], undefined, undefined, null).map((r) => r.key)).toEqual(['#16', '#19'])
    expect(phaseCardRows(rows, ['Pidgey', 'Hoothoot', 'Rattata'], undefined, undefined, location).map((r) => [r.key, r.share])).toEqual([['#16', 0.4], ['#19', 0.3]])
  })

  it("marks a two-look species' any-form, Male and Female rows '', ♂, ♀", () => {
    const zubat = (formCode: string, requireSpecificForm: boolean): PhasePokemonInfo => ({ ...pokemon('Zubat', 41), formCode, requireSpecificForm, hasFemaleForm: true })

    const result = phaseCardRows([zubat('zubat', false), zubat('zubat', true), zubat('zubat;f', true)], ['Zubat', 'Zubat', 'Zubat'], undefined, undefined, null)

    expect(result.map((r) => [r.key, r.genderSymbol])).toEqual([['#41', ''], ['zubat', '♂'], ['zubat;f', '♀']])
  })

  it('a gender row is counted and signed by its key', () => {
    const rows: PhasePokemonInfo[] = [pokemon('Weedle', 13), { ...pokemon('Weedle', 13), gender: 2 }, { ...pokemon('Weedle', 13), gender: 1 }]
    const phaseData = {
      pokemonEncounters: { '#13': counts(9, 1, 0), '#13;f': counts(4, 1, 0), '#13;m': counts(5, 0, 0) },
      waitingKeys: ['weedle', '#13', '#13;f']
    } as unknown as PhaseEncounterResponse
    const scopedData = {
      pokemonEncounters: { '#13': counts(30, 2, 0), '#13;f': counts(14, 1, 0), '#13;m': counts(16, 1, 0) }
    } as unknown as GameEncounterResponseBase

    const result = phaseCardRows(rows, ['Weedle', 'Weedle', 'Weedle'], phaseData, scopedData, null)

    expect(result.map((r) => [r.key, r.genderSymbol, r.encountersHere, r.encountersOnFile, r.missed]))
      .toEqual([['#13', '', 9, 30, 1], ['#13;f', '♀', 4, 14, 0], ['#13;m', '♂', 5, 16, 1]])
  })

  it('keeps every row without a location', () => {
    const result = phaseCardRows([pokemon('Pidgey', 16), pokemon('Hoothoot', 163), pokemon('Rattata', 19)], ['Pidgey', 'Hoothoot', 'Rattata'], undefined, undefined, null)

    expect(result.map((r) => r.key)).toEqual(['#16', '#163', '#19'])
  })

  it("names each row with the response's row name, not the stored name", () => {
    const unown = (letter: string): PhasePokemonInfo => ({ ...pokemon('Unown', 201), formCode: `unown-${letter}`, requireSpecificForm: true })

    const result = phaseCardRows([unown('a'), unown('question'), pokemon('Unown', 201)], ['Unown (A)', 'Unown (?)', 'Unown'], undefined, undefined, null)

    expect(result.map((r) => [r.key, r.name])).toEqual([['unown-a', 'Unown (A)'], ['unown-question', 'Unown (?)'], ['#201', 'Unown']])
  })

  it("leaves a waiting shiny out of its row's missed number and changes nothing else", () => {
    const pokemon: PhasePokemonInfo[] = [
      { name: 'Spinarak', speciesId: 167, amount: 1, formCode: 'spinarak', requireSpecificForm: false, hasFemaleForm: false, hidden: false },
      { name: 'Bidoof', speciesId: 399, amount: 1, formCode: 'bidoof;f', requireSpecificForm: true, hasFemaleForm: true, hidden: false }
    ]
    const pokemonEncounters = { '#167': counts(4, 1, 0), 'bidoof;f': counts(2, 0, 0) }
    const scopedData = { pokemonEncounters: { '#167': counts(10, 3, 1), 'bidoof;f': counts(6, 2, 1) } } as unknown as GameEncounterResponseBase
    const notWaiting = { pokemonEncounters } as unknown as PhaseEncounterResponse
    const waiting = { pokemonEncounters, waitingKeys: ['#167', 'spinarak'] } as unknown as PhaseEncounterResponse

    const before = phaseCardRows(pokemon, ['Spinarak', 'Bidoof'], notWaiting, scopedData, null)
    const result = phaseCardRows(pokemon, ['Spinarak', 'Bidoof'], waiting, scopedData, null)

    expect(before.map((r) => r.missed)).toEqual([2, 1])
    expect(result.map((r) => r.missed)).toEqual([1, 1])
    expect(result.map((r) => ({ ...r, missed: 0 }))).toEqual(before.map((r) => ({ ...r, missed: 0 })))
  })

  it('a waiting shiny never makes missed negative', () => {
    const phaseData = { pokemonEncounters: { '#167': counts(1, 1, 0) }, waitingKeys: ['spinarak', '#167'] } as unknown as PhaseEncounterResponse
    const scopedData = { pokemonEncounters: { '#167': counts(5, 1, 1) } } as unknown as GameEncounterResponseBase

    const result = phaseCardRows([pokemon('Spinarak', 167)], ['Spinarak'], phaseData, scopedData, null)

    expect(result[0].missed).toBe(0)
  })
})

describe('row height and window floor', () => {
  it('rowHeightFor: the rows never take more than the space, down to the least row height', () => {
    for (const [space, rows] of [[42, 1], [300, 1], [126, 3], [200, 3], [336, 8], [341, 8], [607, 8]]) {
      expect(rows * rowHeightFor(space, rows)).toBeLessThanOrEqual(space)
    }
    expect(rowHeightFor(200, 3)).toBe(66)
  })

  it('rowHeightFor: a row is never shorter than 42 px', () => {
    expect(rowHeightFor(335, 8)).toBe(42)
    expect(rowHeightFor(-10, 1)).toBe(42)
  })

  it('floorHeight: 1, 3 and 8 rows', () => {
    for (const windowHeight of [150, 700]) {
      const space = windowHeight - 100
      expect([1, 3, 8].map((rows) => floorHeight(windowHeight, space, rows))).toEqual([142, 226, 436])
    }
  })
})
