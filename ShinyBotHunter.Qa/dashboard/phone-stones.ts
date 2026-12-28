import * as fs from 'fs'
import { expect, type Locator, type Page } from '@playwright/test'
import { backendLines, backendLog, dashboardState, readMemory, readU32, shotAll, sleep, step, writeU8 } from './driver'
import {
  assertLocalStores, cancelBot, clockConfig, DROPPED, launchHgss, NOT_SENT, rowsFor, saveOf, seen, shutdown, stageCopy, startFrame, teardown,
  WILD, type Frame
} from './milestones'
import { DISCORD_READY, discordMessages, writeLogged } from './rs-training'
import { MINUTE, NAV_PRESS, readSaveCounter, readTile } from './static'

export const ACTION = 'Phone Stones'
export const CLOCK = '2026-12-27T12:00:00'
const TALK_RESEND_MS = 3000

type Place = { name: string; tile: { map: number; x: number; y: number } }
type Giver = Place & { contact: number; item: number; stone: string }
export const GINA: Giver = { name: 'Gina', tile: { map: 38, x: 367, y: 429 }, contact: 49, item: 85, stone: 'Leaf Stone' }
export const ALAN: Giver = { name: 'Alan', tile: { map: 40, x: 400, y: 248 }, contact: 50, item: 82, stone: 'Fire Stone' }
export const ROUTE35: Place = { name: 'the Route 35 anchor', tile: { map: 39, x: 378, y: 261 } }
export const GOLDENROD: Place = { name: 'the Goldenrod anchor', tile: { map: 76, x: 358, y: 382 } }
export const ELM = 1
export const LYRA = 4

const WALK = /\[PhoneStones\] walk from map \d+ \(-?\d+, -?\d+\) to (.+): ([\d.,]+) s, (\d+) battles fled\s*$/
const CALL = /\[PhoneStones\] call from contact (\d+), script (\d+): (.+), (\d+) ms\s*$/
const TOOK = /\[PhoneStones\] took a (.+): (\d+) in the bag, (\d+) ms\s*$/
const SAVED = /\[PhoneStones\] saved, save (\d+)\s*$/
const STOPPED = /\[PhoneStones\] stopped /
const RESENT = /\[PhoneStones\] (.+) sent (\d+) times\s*$/
const CLOSING_WITH_B = /\[PhoneStones\] the start menu is idle: closing it with B\s*$/
const MENU_CLOSING = /\[GameState\] the field free (?:or the start menu idle|after B): /
export const CUT_IS = /\[Navigator\] Cut is (available|not available) \(party move: (.+), Hive Badge: (.+)\), read in (\d+) ms\s*$/
export const NO_TREE = /\[Navigator\] Cut: no tree stands at \(380, 265\); nothing pressed\s*$/
const IS_CUT = /\[Navigator\] Cut: the tree at \(380, 265\) is cut in (\d+) ms, (\d+) A to start\s*$/
const TO_A_GIVER = /\[Navigator\] Returning to start map=(?:38 \(367,429\)|40 \(400,248\)) from /
const SEGMENT = /\[Navigator\] Segment (\d+): /
export const BATTLE = /, isShiny: (True|False)\s*$/

// Every address and chain here: docs/research/phone-stones.md. The game counts the registered list up to its first FF.
const fieldSystem = (): Promise<number> => readU32(0x21d4158)
export const saveData = async (): Promise<number> => readU32((await fieldSystem()) + 0x0c)
const ringManager = async (): Promise<number> => readU32((await fieldSystem()) + 0x114)
const callState = async (): Promise<number> => readU32((await ringManager()) + 0x34)
const CONTACTS = 0xbaf0 + 0x60c
const ITEMS_POCKET = 0x654
const POCKET_BYTES = 165 * 4

const countIn = (pocket: Buffer, item: number): number => {
  let count = 0
  for (let at = 0; at < POCKET_BYTES; at += 4) if (pocket.readUInt16LE(at) === item) count += pocket.readUInt16LE(at + 2)
  return count
}
const stonesInBag = async (item: number): Promise<number> => countIn(await readMemory((await saveData()) + ITEMS_POCKET, POCKET_BYTES), item)

// The newer of the save's two copies, by its footer's counter; RAM has 0x10 bytes more before the block than the file.
function stonesOnFile(handle: string, item: number): number {
  const file = fs.readFileSync(saveOf(handle))
  const live = file.readUInt32LE(0xf618) > file.readUInt32LE(0x40000 + 0xf618) ? 0 : 0x40000
  return countIn(file.subarray(live + ITEMS_POCKET - 0x10), item)
}

async function setGift({ name, contact, item }: Giver): Promise<void> {
  await writeLogged(`${name}'s stone waiting`, (await callState()) + 4 * contact, Buffer.from([6, 0, item, 0]))
}

export async function removeLyra(): Promise<void> {
  const addr = (await saveData()) + CONTACTS
  const listed = [...(await readMemory(addr, 75))].filter((id) => id !== 0xff)
  expect(listed, 'Lyra is not on the registered list').toContain(LYRA)
  await writeLogged('the registered list without Lyra', addr, Buffer.from([...listed.filter((id) => id !== LYRA), 0xff]))
}

const elmAddr = async (): Promise<number> => (await callState()) + 0x14e
export const elmPending = async (): Promise<boolean> => ((await readMemory(await elmAddr(), 1))[0] & 1) === 1
export async function setElmPending(): Promise<void> {
  const addr = await elmAddr()
  await writeLogged("Elm's call pending", addr, Buffer.from([(await readMemory(addr, 1))[0] | 1]))
}

async function fieldFree(): Promise<boolean> {
  const field = await readMemory(await fieldSystem(), 0x70)
  const apps = await readMemory(field.readUInt32LE(0), 12)
  return field.readUInt32LE(0x10) === 0 && field.readUInt32LE(0x6c) === 1 && apps.readUInt32LE(4) === 0 && apps.readUInt32LE(8) === 0
}

export async function waitingAt(anchor: Place): Promise<void> {
  await expect.poll(async () => {
    const { map, x, y } = await readTile()
    return { state: (await dashboardState())?.eventState, map, x, y, free: await fieldFree() }
  }, { message: `the hunt waiting at ${anchor.name}`, timeout: 30_000, intervals: [500] }).toEqual({ state: 'Running', ...anchor.tile, free: true })
  step(`waiting at ${anchor.name}, the field free`)
}

type Call = { contact: number; script: number; gift: string }
export async function answered(n: number): Promise<Call> {
  const m = CALL.exec((await seen(CALL, n, MINUTE)).line)!
  return { contact: Number(m[1]), script: Number(m[2]), gift: m[3] }
}

async function readRing(): Promise<{ active: boolean; caller: number; counter: number }> {
  const b = await readMemory(await ringManager(), 12)
  return { active: (b[0] & 1) === 1, caller: b[2], counter: b.readInt32LE(8) }
}

export async function ringOut(): Promise<number> {
  const from = Date.now()
  while ((await readRing()).active) {
    expect(await fieldFree(), 'the field while the ring is left alone').toBe(true)
    if (Date.now() - from > MINUTE) throw new Error('still ringing after 60 s')
    await sleep(250)
  }
  const ms = Date.now() - from
  step(`the ring ended by itself after ${ms} ms`)
  return ms
}

export async function forceRing(accept: number[]): Promise<{ contact: number; call: number; passed: Call[] }> {
  const passed: Call[] = []
  for (let n = 1; n <= 100; n++) {
    const calls = backendLines(CALL).length
    await writeU8((await ringManager()) + 8, 10)
    const deadline = Date.now() + 3000
    let ring = await readRing()
    while (!ring.active && ring.counter >= 10) {
      if (Date.now() > deadline) throw new Error(`forced try ${n} did nothing within 3 s: ${JSON.stringify(ring)}`)
      await sleep(20)
      ring = await readRing()
    }
    if (!ring.active) continue
    step(`forced try ${n}: contact ${ring.caller} rings`)
    if (accept.includes(ring.caller)) return { contact: ring.caller, call: calls + 1, passed }
    if (ring.caller === LYRA) {
      await ringOut()
      continue
    }
    const call = await answered(calls + 1)
    if (call.gift.endsWith('is waiting')) throw new Error(`contact ${call.contact} gave a stone of the game's own and the hunt left its anchor: run the scenario again`)
    passed.push(call)
  }
  throw new Error(`none of the contacts ${accept.join(', ')} rang in 100 forced tries`)
}

export async function startPhoneStones(card: Locator, { leaf, fire }: { leaf?: number; fire?: number }): Promise<{ at: string; refusal: string | null }> {
  const action = card.getByRole('button', { name: ACTION, exact: true })
  await action.click()
  for (const [param, amount] of [['param-LeafStones', leaf], ['param-FireStones', fire]] as const) {
    if (amount === undefined) continue
    const row = card.getByTestId(param)
    await row.locator('input[type="checkbox"]').click()
    await row.locator('input[type="number"]').fill(String(amount))
  }
  const estimate = card.getByTestId('phone-stones-estimate')
  await expect(estimate, 'the estimate').toHaveText(/\d/, { timeout: 30_000 })
  step(`estimate: ${(await estimate.innerText()).trim()}`)
  const at = new Date().toISOString()
  await card.getByRole('button', { name: 'Run', exact: true }).click()
  const box = card.locator('div[class~="bg-red-900/20"]')
  await expect.poll(async () => (await action.count()) === 0 || (await box.count()) > 0, { timeout: 30_000 }).toBe(true)
  const refusal = (await box.count()) > 0 ? (await box.innerText()).trim() : null
  step(`${ACTION} ${JSON.stringify({ leaf, fire })} at ${at}: ${refusal ?? 'started'}`)
  return { at, refusal }
}

export async function cancelHunt(card: Locator): Promise<void> {
  await card.getByRole('button', { name: 'Cancel', exact: true }).click()
  await card.getByRole('button', { name: 'Yes', exact: true }).click()
  await expect(card.getByRole('button', { name: WILD, exact: true })).toBeVisible({ timeout: MINUTE })
  step('event cancelled')
}

export async function phoneMessages(sinceIso: string): Promise<string[]> {
  const log = backendLog()
  expect(log.filter((l) => NOT_SENT.test(l)), 'a message was not sent').toEqual([])
  if (log.some((l) => DISCORD_READY.test(l))) return discordMessages(sinceIso, ACTION)
  const dropped = log.flatMap((l) => DROPPED.exec(l)?.[1] ?? []).filter((m) => m.includes(ACTION))
  step(`Discord not logged in: ${dropped.length} dropped messages: ${JSON.stringify(dropped)}`)
  return dropped
}

export function checkResends(): void {
  const calls: string[][] = []
  let lines: string[] = []
  for (const line of backendLog()) {
    lines.push(line)
    const call = CALL.exec(line)
    if (!call) continue
    const resent = lines.map((l) => RESENT.exec(l)).filter((m) => m !== null)
    calls.push(resent.map((m) => m[1]))
    step(`call ${calls.length}, contact ${call[1]}: sent again: ${resent.map((m) => `${m[1]} x${m[2]}`).join(', ') || 'nothing'}; ` +
      `B after the Pokégear closed: ${lines.some((l) => CLOSING_WITH_B.test(l)) ? 'sent' : 'not sent'}`)
    for (const l of lines.filter((x) => MENU_CLOSING.test(x))) step(`  ${l.trim()}`)
    lines = []
  }
  const everyTime = calls.length < 2 ? [] : calls[0].filter((press) => calls.every((c) => c.includes(press)))
  expect(everyTime, 'presses sent again on every answered call: a failed gate').toEqual([])
}

export function cutsIn(lines: string[]): { a: number; b: number }[] {
  const cuts: { a: number; b: number }[] = []
  let presses: number[] = []
  for (const line of lines) {
    const press = NAV_PRESS.exec(line)
    if (press?.[1] === 'the Cut script' && press[2] === 'T.B') {
      step(`  ${line.trim()}`)
      presses.push(Number(/after (\d+) press\(es\)/.exec(press[4])![1]))
    }
    const cut = IS_CUT.exec(line)
    if (!cut) continue
    expect(presses.length, `no B closed the Cut script before: ${line.trim()}`).toBeGreaterThan(0)
    cuts.push({ a: Number(cut[2]), b: Math.max(...presses) })
    step(`cut in ${cut[1]} ms: ${cut[2]} A to start, at most ${Math.max(...presses)} presses for a B`)
    presses = []
  }
  return cuts
}

function reportGrass(walks: string[][]): void {
  for (const lines of walks.filter((w) => WALK.exec(w.at(-1)!)![1] === GINA.name)) {
    const segments = lines.flatMap((l) => SEGMENT.exec(l)?.[1] ?? [])
    const last = lines.findIndex((l) => SEGMENT.exec(l)?.[1] === segments.at(-1))
    step(`FR-8, Gina's grass: ${lines.slice(last).filter((l) => BATTLE.test(l)).length} fled`)
  }
}

export async function arrived(n: number, place: Place): Promise<void> {
  expect(WALK.exec((await seen(WALK, n, 5 * MINUTE)).line)![1], `walk ${n}`).toBe(place.name)
}

export async function collect({ handle, rom, save, leaf, fire, done, atEnd }: {
  handle: string; rom: string; save: string; leaf?: number; fire?: number; done: string; atEnd?: () => Promise<void>
}): Promise<string[][]> {
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(handle, { rom, save })
    clockConfig(CLOCK)
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }
    const card = await launchHgss(admin, handle, { clock: true })
    const left: Giver[] = [...Array<Giver>(leaf ?? 0).fill(GINA), ...Array<Giver>(fire ?? 0).fill(ALAN)]
    const givers = [GINA, ALAN].filter((g) => left.includes(g))
    const trips: Giver[] = []
    const held = (giver: Giver): number => trips.filter((g) => g === giver).length
    await removeLyra()
    for (const giver of givers) await setGift(giver)
    const counter = await readSaveCounter()
    const checkRam = async (): Promise<void> => {
      expect(await readSaveCounter(), 'the save counter in RAM').toBe(counter + trips.length)
      for (const g of givers) expect(await stonesInBag(g.item), `${g.stone}s in the bag`).toBe(held(g))
    }
    await checkRam()
    const { at, refusal } = await startPhoneStones(card, { leaf, fire })
    expect(refusal, 'the Start was refused').toBeNull()

    while (left.length > 0) {
      const trip = trips.length + 1
      const anchor = left.includes(ALAN) ? ROUTE35 : GOLDENROD
      await arrived(2 * trip - 1, anchor)
      await waitingAt(anchor)
      await checkRam()
      const last = trips.at(-1)
      if (last && left.includes(last)) await setGift(last)
      const ring = await forceRing(left.map((g) => g.contact))
      for (const call of ring.passed) expect(call.gift, `the call from contact ${call.contact}`).toBe('no stone wanted from this caller')
      expect(backendLines(TO_A_GIVER).length, 'a walk to a giver was planned before the call').toBe(trips.length)
      const giver = givers.find((g) => g.contact === ring.contact)!
      const call = await answered(ring.call)
      expect([call.contact, call.gift], 'the call').toEqual([giver.contact, `a ${giver.stone} is waiting`])

      await arrived(2 * trip, giver)
      const took = TOOK.exec((await seen(TOOK, trip, MINUTE)).line)!
      trips.push(giver)
      left.splice(left.indexOf(giver), 1)
      expect([took[1], Number(took[2])], 'the stone taken and its count').toEqual([giver.stone, held(giver)])
      if (Number(took[3]) > TALK_RESEND_MS) step(`the talk of trip ${trip} with ${giver.name} took ${took[3]} ms to start: over 3 s, so a second A went out`)
      expect(Number(SAVED.exec((await seen(SAVED, trip, MINUTE)).line)![1]), 'the save counter on the saved line').toBe(counter + trip)
    }

    await expect.poll(async () => (await dashboardState())?.eventState, { timeout: MINUTE, intervals: [500] }).toBe('Complete')
    await checkRam()
    const end = await readTile()
    expect({ map: end.map, x: end.x, y: end.y }, 'the last trip\'s tile').toEqual(trips.at(-1)!.tile)
    for (const g of givers) expect(stonesOnFile(handle, g.item), `${g.stone}s in the SaveRAM file`).toBe(held(g))
    await expect.poll(async () => (await phoneMessages(at)).length, { timeout: MINUTE, intervals: [5000] }).toBeGreaterThanOrEqual(1)
    await atEnd?.()
    await shotAll('01-complete', pages)
    await cancelBot(card)
    await shutdown(frame, admin)

    const messages = await phoneMessages(at)
    expect(messages.length, `not exactly one message: ${JSON.stringify(messages)}`).toBe(1)
    expect(messages[0], 'the done message').toContain(done)
    const log = backendLog()
    expect(log.filter((l) => STOPPED.test(l)), 'the hunt stopped').toEqual([])
    const ends = log.flatMap((l, i) => (WALK.test(l) ? [i] : []))
    const walks = ends.map((e, i) => log.slice(i === 0 ? 0 : ends[i - 1] + 1, e + 1))
    const fled = ends.reduce((sum, e) => sum + Number(WALK.exec(log[e])![3]), 0)
    expect(rowsFor(handle, 'Other', at).length, 'the rows under Other against the battles fled').toBe(fled)
    for (const line of log.filter((l) => CUT_IS.test(l))) step(line.trim())
    reportGrass(walks)
    checkResends()
    const talks = log.flatMap((l) => TOOK.exec(l)?.[3] ?? []).map(Number)
    expect(talks.length > 1 && talks.every((ms) => ms > TALK_RESEND_MS), `every talk took over 3 s to start: ${talks.join(', ')} ms`).toBe(false)
    return walks
  } finally {
    await teardown(frame)
  }
}
