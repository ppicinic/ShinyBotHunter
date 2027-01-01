import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLog, shotAll, step } from './driver'
import { GAME, readClock, START, waitDp, withHunt, type Scene } from './dp-wild'
import { readMon, readNurseFlags, setMon, startTraining, waitTrained, writeGoldCard } from './dp-training'
import { dpptVariant, readTile } from './dppt-starter'
import { cancelBot, CLEARING, HEAL_TRIP } from './milestones'
import { expAt } from './rs-training'
import { MINUTE, saveOf, shutdown } from './static'

dpptVariant(['d', 'pt'] as const)
const HANDLE = `${GAME.handle}-TrainNurse`
const LEAD = GAME.flavor === 'DP' ? { maxHp: 23, move: 1 } : { maxHp: 21, move: 10 }
const MORNING = '2026-12-28T06:00:00'
const CENTER = { map: 420, x: 8, y: 6 }

const AT_THE_NURSE = /\[Orchestrator\] State: HealAtPokemonCenter\s*$/
const HOMEWARD = /\[Orchestrator\] State: ReturnToStart\s*$/
const NURSE = /\[Navigator\] the nurse's script: A at .*, confirmed by .* \(sent: (\d)\)\s*$/

// Counted from the log, not from the trip's number: a wild battle fled on a walk adds a ReturnToStart line.
const seen = (pattern: RegExp, upTo?: RegExp): number => {
  const log = backendLog()
  return log.slice(0, upTo ? log.findLastIndex((l) => upTo.test(l)) + 1 : log.length).filter((l) => pattern.test(l)).length
}

type Trip = { what: string; morning: boolean; setUp?: () => Promise<void>; presses: number; goldCardSeen: boolean; pokerusIdentified: boolean }
// The order is fixed: trip 3 has nine presses only because trip 2 set the Pokérus flag, and trip 4 needs the gold card flag of trip 3.
const TRIPS: Trip[] = [
  { what: 'the morning greeting', morning: true, presses: 6, goldCardSeen: false, pokerusIdentified: false },
  { what: 'Pokérus', morning: true, setUp: () => setMon(1, { pokerus: 0x12 }), presses: 7, goldCardSeen: false, pokerusIdentified: true },
  { what: 'the gold card, first visit', morning: false, setUp: writeGoldCard, presses: 9, goldCardSeen: true, pokerusIdentified: true },
  { what: 'the gold card, seen before', morning: false, presses: 2, goldCardSeen: true, pokerusIdentified: true }
]

async function healTrip(s: Scene, n: number, { what, morning, setUp, ...expected }: Trip): Promise<void> {
  const trip = `trip ${n}, ${what}`
  await setUp?.()
  await setMon(1, { hp: 3, status: 0, speed: 200, level: 9, exp: expAt(10) - 1, maxHp: LEAD.maxHp, attack: 250, moves: [LEAD.move, 0, 0, 0], pp: [35, 0, 0, 0] })
  const from = backendLog().length
  await startTraining(s.card, { trainType: 'Standard', targetLevel: 10, mode: { mode: 'Run', xRange: 1 } })
  await waitDp(HEAL_TRIP, n, MINUTE, `${trip}: the heal trip starts`)
  await waitDp(AT_THE_NURSE, n, 8 * MINUTE, `${trip}: the walk to Sandgem's nurse`)
  expect(await readTile(GAME.flavor), `${trip}: the tile below the nurse`).toEqual(CENTER)
  const { hour } = await readClock()
  step(`${trip}: the game's hour at the nurse is ${hour}`)
  if (morning) expect(hour >= 4 && hour <= 9, `${trip}: hour ${hour} is in the morning, 4 to 9`).toBe(true)

  await waitDp(HOMEWARD, seen(HOMEWARD, AT_THE_NURSE) + 1, 2 * MINUTE, `${trip}: the nurse heals the party`)
  const presses = backendLog().slice(from).filter((l) => NURSE.test(l))
  step(`${trip}: ${presses.length} confirmed presses of A after the first, sent ${presses.map((l) => NURSE.exec(l)![1]).join(' ')}`)
  for (const line of presses.filter((l) => NURSE.exec(l)![1] !== '1')) step(`GATE FINDING, to report with the run: ${trip}: an A was sent twice: ${line.trim()}`)
  expect({ presses: presses.length, ...(await readNurseFlags()) }, `${trip}: the presses after the first and the nurse's two flags; its presses:\n${presses.join('\n')}`).toEqual(expected)
  expect((await readMon(1)).hp, `${trip}: HP as the walk home starts`).toBe(LEAD.maxHp)

  const home = seen(CLEARING) + 1
  await waitDp(CLEARING, home, 8 * MINUTE, `${trip}: the walk home`)
  await waitTrained(home + 1, 8 * MINUTE, `${trip}: one battle won after the heal`, START)
  const lines = backendLog().slice(from)
  expect([HEAL_TRIP, AT_THE_NURSE].map((p) => lines.filter((l) => p.test(l)).length), `${trip}: one heal trip and one visit to the nurse`).toEqual([1, 1])
  await shotAll(`0${n + 1}-trip-${n}`, s.pages)
}

test(`${HANDLE}: four heal trips through the nurse's other conversations: morning, Pokérus, the gold Trainer Card new and seen`, async () => {
  test.setTimeout(45 * MINUTE)
  await withHunt(HANDLE, GAME.rom, { clock: MORNING }, async (s) => {
    await shotAll('01-launched', s.pages)
    expect(await readNurseFlags(), 'neither of the nurse\'s flags is set in the save').toEqual({ goldCardSeen: false, pokerusIdentified: false })
    for (const [i, trip] of TRIPS.entries()) await healTrip(s, i + 1, trip)
    await cancelBot(s.card)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(s.frame, s.admin)
  })
})
