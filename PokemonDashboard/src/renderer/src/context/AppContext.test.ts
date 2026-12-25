import { describe, expect, it } from 'vitest'
import { phaseCardRows } from '../components/PhaseCard'
import type { GameEncounterResponse, PhaseInfoResponse, PhasePokemonInfo, PokemonData, RecentEncounter, RowCount, SubscriptionState } from '../types/api'
import { applyEncounters, applyReread, mergeRecent, milestonesToReread, syncSubscriptions } from './AppContext'

function rowCount(count: number): RowCount {
  return { count, caught: count, fromLater: 0, fromEarlier: 0 }
}

function sub(phase: string, gameName: string | null, withData = false): SubscriptionState {
  return {
    game: 'HGSS',
    phase,
    gameName,
    encounterData: withData ? ({ gameSpecificResponse: {} } as unknown as GameEncounterResponse) : null,
    rowCounts: {},
    phaseInfo: null,
    rowNames: [],
    location: null,
    notFound: false
  }
}

function located(phase: string, gameName: string): SubscriptionState {
  return { ...sub(phase, gameName), location: { rows: [] } }
}

describe('syncSubscriptions', () => {
  it('gives two files on one milestone a subscription each', () => {
    const result = syncSubscriptions([], [
      { game: 'HGSS', phase: 'Route 30 Night', gameName: 'A' },
      { game: 'HGSS', phase: 'Route 30 Night', gameName: 'B' }
    ])

    expect(result.subscriptions.map((s) => s.gameName)).toEqual(['A', 'B'])
    expect(result.added).toEqual(result.subscriptions)
  })

  it("adds the moved follows-the-hunt card's own subscription", () => {
    const m1B = sub('M1', 'B', true)
    const m2A = sub('M2', 'A', true)

    const result = syncSubscriptions([m1B, m2A], [
      { game: 'HGSS', phase: 'M2', gameName: 'A' },
      { game: 'HGSS', phase: 'M2', gameName: 'B', followsHunt: true }
    ])

    expect(result.subscriptions).toHaveLength(2)
    expect(result.subscriptions[0]).toBe(m2A)
    expect(result.added).toEqual([sub('M2', 'B')])
    expect(result.subscriptions[1]).toBe(result.added[0])
  })

  it('keeps a card with no file as its own subscription', () => {
    const gamePhases = [
      { game: 'HGSS', phase: 'P' },
      { game: 'HGSS', phase: 'P', gameName: 'A' }
    ]

    const first = syncSubscriptions([], gamePhases)
    const second = syncSubscriptions(first.subscriptions, gamePhases)

    expect(first.subscriptions.map((s) => s.gameName)).toEqual([null, 'A'])
    expect(second.added).toEqual([])
    expect(second.subscriptions).toEqual(first.subscriptions)
  })

  it('shares one subscription between a fixed and a follows-the-hunt card on one file and milestone', () => {
    const result = syncSubscriptions([], [
      { game: 'HGSS', phase: 'P', gameName: 'A' },
      { game: 'HGSS', phase: 'P', gameName: 'A', followsHunt: true }
    ])

    expect(result.subscriptions).toEqual([sub('P', 'A')])
  })
})

describe('applyEncounters', () => {
  it('updates only the file that encountered', () => {
    const pA = sub('P', 'A')
    const pB = sub('P', 'B')
    const pNone = sub('P', null)
    const qA = sub('Q', 'A')
    const response = { gameSpecificResponse: { A: {} } } as unknown as GameEncounterResponse

    const result = applyEncounters([pA, pB, pNone, qA], response, 'HGSS', 'P')

    expect(result[0].encounterData).toBe(response)
    expect(result[1]).toBe(pB)
    expect(result[2].encounterData).toBe(response)
    expect(result[3]).toBe(qA)
  })

  it("a push gives a card its own file's row counts, and a card with no file the pooled ones", () => {
    const response = {
      rowCounts: { '#16': rowCount(3) },
      gameSpecificResponse: { A: { rowCounts: { '#16': rowCount(1) } } }
    } as unknown as GameEncounterResponse

    const result = applyEncounters([sub('P', 'A'), sub('P', null)], response, 'HGSS', 'P')

    expect(result.map((s) => s.rowCounts['#16'].count)).toEqual([1, 3])
  })
})

describe('milestonesToReread', () => {
  it('re-reads the location of a milestone on a push to its file', () => {
    const mA = located('M', 'A')
    const response = { gameSpecificResponse: { A: {} } } as unknown as GameEncounterResponse

    const result = milestonesToReread([mA, sub('P', 'A'), located('M', 'B')], response, 'HGSS', 'M')

    expect(result).toEqual([mA])
  })

  it('does not re-read a milestone with no location', () => {
    const response = { gameSpecificResponse: { A: {} } } as unknown as GameEncounterResponse

    const result = milestonesToReread([sub('P', 'A'), sub('P', null), located('M', 'A')], response, 'HGSS', 'P')

    expect(result).toEqual([])
  })
})

describe('applyReread', () => {
  function pokemon(name: string, speciesId: number): PhasePokemonInfo {
    return { name, speciesId, amount: 1, formCode: name.toLowerCase(), requireSpecificForm: false, hasFemaleForm: false, hidden: false }
  }

  it('leaves every share on its own species after a row is removed and the rest reordered', () => {
    const counts = { gameSpecificResponse: { A: {} } } as unknown as GameEncounterResponse
    const before: SubscriptionState = {
      ...sub('M', 'A'),
      encounterData: counts,
      phaseInfo: { gameName: 'HGSS', name: 'M', pokemon: [pokemon('Pidgey', 16), pokemon('Rattata', 19), pokemon('Sentret', 161)], isStatic: false, location: null, gameFiles: [], archived: false },
      rowNames: ['Pidgey', 'Rattata', 'Sentret'],
      location: {
        rows: [
          { key: '#16', version: null, times: ['Morning', 'Day'], share: 0.5, hiddenNow: false },
          { key: '#19', version: null, times: ['Morning', 'Day', 'Night'], share: 0.3, hiddenNow: false },
          { key: '#161', version: null, times: ['Morning', 'Day'], share: 0.2, hiddenNow: false }
        ]
      }
    }
    const response = {
      phaseInfo: { gameName: 'HGSS', name: 'M', pokemon: [pokemon('Sentret', 161), pokemon('Pidgey', 16)], isStatic: false },
      rowNames: ['Sentret', 'Pidgey'],
      data: { gameSpecificResponse: { A: { rowCounts: {} } } },
      location: {
        rows: [
          { key: '#161', times: ['Morning', 'Day'], share: 0.25, hiddenNow: false },
          { key: '#16', times: ['Morning', 'Day'], share: 0.75, hiddenNow: false }
        ]
      }
    } as unknown as PhaseInfoResponse

    const [after] = applyReread([before], sub('M', 'A'), response)
    const rows = phaseCardRows(after.phaseInfo?.pokemon ?? [], after.rowNames, undefined, undefined, after.location)

    expect(rows.map((r) => [r.name, r.share])).toEqual([['Sentret', 0.25], ['Pidgey', 0.75]])
    expect(after.encounterData).toBe(counts)
  })

  it('names the rows from the same response after a letter row is removed', () => {
    const unown = (letter: string): PhasePokemonInfo => ({ ...pokemon('Unown', 201), formCode: `unown-${letter}`, requireSpecificForm: true })
    const before: SubscriptionState = {
      ...sub('M', 'A'),
      phaseInfo: { gameName: 'HGSS', name: 'M', pokemon: [unown('a'), unown('b')], isStatic: false, location: null, gameFiles: [], archived: false },
      rowNames: ['Unown (A)', 'Unown (B)']
    }
    const response = {
      phaseInfo: { gameName: 'HGSS', name: 'M', pokemon: [unown('b')], isStatic: false },
      rowNames: ['Unown (B)'],
      data: { gameSpecificResponse: { A: { rowCounts: {} } } },
      location: null
    } as unknown as PhaseInfoResponse

    const [after] = applyReread([before], sub('M', 'A'), response)
    const rows = phaseCardRows(after.phaseInfo?.pokemon ?? [], after.rowNames, undefined, undefined, after.location)

    expect(rows.map((r) => [r.key, r.name])).toEqual([['unown-b', 'Unown (B)']])
  })

  it('gives a milestone with no location the location an attach made', () => {
    const before: SubscriptionState = {
      ...sub('M', 'A'),
      phaseInfo: { gameName: 'HGSS', name: 'M', pokemon: [pokemon('Pidgey', 16)], isStatic: false, location: null, gameFiles: [], archived: false },
      rowNames: ['Pidgey']
    }
    const location = { rows: [{ key: '#16', version: null, times: ['Morning', 'Day'], share: 1, hiddenNow: false }] }
    const response = {
      phaseInfo: { gameName: 'HGSS', name: 'M', pokemon: [pokemon('Pidgey', 16)], isStatic: false },
      rowNames: ['Pidgey'],
      data: { gameSpecificResponse: { A: { rowCounts: {} } } },
      location
    } as unknown as PhaseInfoResponse

    const [after] = applyReread([before], sub('M', 'A'), response)

    expect(after.location).toEqual(location)
  })

  it("a re-read replaces the row counts with the rows and keeps the push's encounter counts", () => {
    const before: SubscriptionState = { ...sub('M', 'A', true), rowCounts: { '#16': rowCount(1) } }
    const phaseInfo = { gameName: 'HGSS', name: 'M', pokemon: [pokemon('Rattata', 19)], isStatic: false }
    const response = {
      phaseInfo,
      rowNames: ['Rattata'],
      data: { gameSpecificResponse: { A: { rowCounts: { '#19': rowCount(2) } } } },
      location: null
    } as unknown as PhaseInfoResponse

    const [after] = applyReread([before], sub('M', 'A'), response)

    expect(after.phaseInfo).toBe(phaseInfo)
    expect(after.rowCounts).toEqual({ '#19': rowCount(2) })
    expect(after.encounterData).toBe(before.encounterData)
  })
})

describe('mergeRecent', () => {
  const recent = (...numbers: number[]): RecentEncounter[] =>
    numbers.map((number) => ({ number, pokemon: { pid: number } as PokemonData }))
  const byGame = { HGSS: recent(5, 3, 1), RS: recent(4, 2) }
  const numbers = (rows: RecentEncounter[]): number[] => rows.map((r) => r.number)

  it('merges two game sets by running number, newest first', () => {
    const merged = mergeRecent(byGame, null, 0)

    expect(numbers(merged)).toEqual([5, 4, 3, 2, 1])
    expect(merged[1].pokemon).toBe(byGame.RS[0].pokemon)
  })

  it('cuts the merge to the recent count', () => {
    expect(numbers(mergeRecent(byGame, null, 3))).toEqual([5, 4, 3])
  })

  it("keeps the other game set's rows when one set's list is replaced", () => {
    const replaced = { ...byGame, HGSS: recent(7, 5, 3) }

    expect(numbers(mergeRecent(replaced, null, 5))).toEqual([7, 5, 4, 3, 2])
  })

  it('gives a named window only its own game sets', () => {
    expect(numbers(mergeRecent(byGame, ['RS'], 0))).toEqual([4, 2])
    expect(numbers(mergeRecent(byGame, ['RS', 'HGSS'], 0))).toEqual([5, 4, 3, 2, 1])
  })

  it('gives no rows for a game set with no list yet', () => {
    expect(mergeRecent({ HGSS: byGame.HGSS }, ['RS'], 0)).toEqual([])
  })
})
