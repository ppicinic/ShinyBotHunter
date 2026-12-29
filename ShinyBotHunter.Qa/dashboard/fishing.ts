import { expect } from '@playwright/test'
import { backendLog, dashboardState, readMemory, readU32, step } from './driver'
import { rowsFor, seen } from './milestones'
import { MINUTE } from './static'

const ANCHOR_ADDR = 0x21d4158
const SAVE_DATA_OFFSET = 0x0c
const REGISTERED_OFFSET = 0xdec

export const OLD_ROD = 445
export const GOOD_ROD = 446
export const SUPER_ROD = 447
// Route 32's rod tables on both versions (milestones.json.gz); its fishing swarm, not in that data, is Qwilfish (fishSwarm in gs_enc_data.json).
const QWILFISH = '211'
const TABLES = { OldRod: ['129', '72', QWILFISH], GoodRod: ['129', '72', QWILFISH], SuperRod: ['129', '72', QWILFISH] }
export type Rod = keyof typeof TABLES
export const SPOT = ['36', '467', '392']

const CAST = /\[Fishing\] rod=(\w+) slot=(\d) bite=(True|False) presses=(.+) end=(battle|nothing|refused)\s*$/
const BATTLE_CAST = /\[Fishing\] rod=.* end=battle\s*$/
export const REPLACED = /\[Fishing\] Both registered slots were taken; deselected item (\d+) from slot 1 for rod (\d+)\s*$/
const FOE = /, isShiny: (True|False)\s*$/

export type Cast = { rod: string; slot: number; bite: boolean; presses: string; end: string }
export const castsIn = (log: string[]): Cast[] => log.flatMap((l) => {
  const m = CAST.exec(l)
  return m ? [{ rod: m[1], slot: Number(m[2]), bite: m[3] === 'True', presses: m[4], end: m[5] }] : []
})

const count = (log: string[], pattern: RegExp): number => log.filter((l) => pattern.test(l)).length

export async function waitForBattles(from: number, n: number, ms: number): Promise<void> {
  const nth = count(backendLog().slice(0, from), BATTLE_CAST) + n
  await seen(BATTLE_CAST, nth, ms)
  const log = backendLog()
  const last = log.flatMap((l, i) => (BATTLE_CAST.test(l) ? [i] : []))[nth - 1]
  await seen(FOE, count(log.slice(0, last), FOE) + 1, MINUTE)
}

// Two u16, the Y button's item then the touch button's, 0 for none.
export async function readRegistered(): Promise<number[]> {
  const state = (await dashboardState())?.eventState
  expect(['None', 'NotStarted', 'Waiting', 'Complete'], 'the registered items read while the bot hunts').toContain(state)
  const pair = await readMemory((await readU32((await readU32(ANCHOR_ADDR)) + SAVE_DATA_OFFSET)) + REGISTERED_OFFSET, 4)
  const items = [pair.readUInt16LE(0), pair.readUInt16LE(2)]
  step(`registered items: ${items.join(', ')}`)
  return items
}

export function checkCasts(casts: Cast[], rod: Rod, slot: 1 | 2): void {
  step(`${casts.length} casts: ${casts.map((c) => `${c.end} (bite ${c.bite}: ${c.presses})`).join('; ')}`)
  const press = slot === 1 ? 'H\\.Y\\.4 x1' : 'S\\.224\\.64\\.5 x1'
  for (const [i, c] of casts.entries()) {
    expect([c.rod, c.slot], `cast ${i + 1}'s rod and slot`).toEqual([rod, slot])
    if (c.bite) expect(c.end, `cast ${i + 1}: a bite seen and the fish lost (${c.presses})`).toBe('battle')
    const turn = i === 0 ? '(H\\.(Up|Down|Left|Right)\\.3 x1, )?' : ''
    const hook = c.bite ? ', H\\.A\\.4 x1' : ''
    const close = c.end === 'battle' ? ', H\\.A\\.4 x1' : '(, H\\.B\\.4 x1)?'
    expect(c.presses, `cast ${i + 1}, bite ${c.bite}, end ${c.end}: a press missing, extra or sent again (only the first cast may turn)`).toMatch(new RegExp(`^${turn}${press}${hook}${close}$`))
  }
}

export function checkRows(handle: string, milestone: string, since: string, log: string[], rod: Rod): void {
  const rows = rowsFor(handle, milestone, since)
  expect(rows.length, `${milestone}: one row for each foe line`).toBe(count(log, FOE))
  const walked = count(log.slice(0, log.findIndex((l) => CAST.test(l))), FOE)
  for (const row of rows.slice(walked)) expect(TABLES[rod], `${milestone}: a ${row.species} hooked with the ${rod}`).toContain(row.species)
}
