import { expect, type Locator } from '@playwright/test'
import { dashboardState, readMemory, readU16, readU32, step } from './driver'
import { ENCOUNTER, FIELD_SYSTEM, flee, GAME, MILESTONE, readSlot, waitDp, writeRecord, type SaveCopy } from './dp-wild'
import { readScreen, readTile } from './dppt-starter'
import { crypt, decodeMon, encodeBlocks, MON_SIZE, plainBlocks, rewritePid } from './egg-pid'
import { CLEARING } from './milestones'
import { expAt, refusal, writeLogged } from './rs-training'
import { readU8, startWild, type Mode } from './rs-wild'
import { hex8, MINUTE } from './static'

const GATE_START = { map: 258, x: 16, y: 23 }
// Offsets from [anchor]: variable 0x4079, the bytes of flags 1689 and 1625, the byte and bit of the rival's hide flag (410 on Diamond, 380 on Platinum). land is Oreburgh Gate 1F's level and species of each slot. nurse is the byte of flags 0x69 and 0x6A; gold is the bytes of flags 0x964 and 0x968, the Underground flags captured and the Battle Tower record streak.
const CAVE = GAME.flavor === 'DP'
  ? {
      save: { name: 'dppt.d-oreburgh-gate', sha: 'f67b3e4b497c44704ea984eaeb1ca40e2bb62bfd05c8aeafd2cd9c04602f28c9', start: GATE_START },
      starter: 393, guide: 0xe0a2, trainers: [0xe2c3, 0xe2bb], rival: { byte: 0xe223, bit: 1 << 2 },
      nurse: 0xe1fd, gold: { completed: 0xe31c, contest: 0xe31d, captured: 0x10c74, streak: 0x131de },
      land: [5, 74, 5, 74, 6, 41, 6, 41, 6, 74, 6, 74, 7, 74, 7, 74, 8, 74, 8, 74, 4, 74, 4, 74]
    }
  : {
      save: { name: 'dppt.pt-oreburgh-gate', sha: '388825ff3cd3d7eb6cae12dd2302b0e628c25c0b4840fb7a5bb812dbc122bfa1', start: GATE_START },
      starter: 390, guide: 0xde92, trainers: [0xe0b3, 0xe0ab], rival: { byte: 0xe00f, bit: 1 << 4 },
      nurse: 0xdfed, gold: { completed: 0xe10c, contest: 0xe10d, captured: 0x10cdc, streak: 0x138d4 },
      land: [5, 41, 5, 54, 6, 41, 6, 54, 5, 74, 5, 41, 7, 54, 7, 74, 7, 41, 8, 41, 7, 41, 8, 41]
    }
export const GATE_SAVE: SaveCopy = CAVE.save
export const CAVE_RATE = 10

export const RUNNING = /\[DpptBattle\] running: (.+?)\s*$/
export const SWITCH_TRY = /\[DpptBattle\] switch to slot (\d), try (\d)\s*$/
export const SWITCHED = /\[DpptBattle\] switched: battler 0 is (.+), try (\d)\s*$/
export const MOVE = /\[DpptBattle\] move (\d) (.+), HP (\d+)\/(\d+), wild HP (\d+)\s*$/
export const FIGHT_TOUCH = /\[DpptBattle\] the touch on FIGHT, \d+ ms: confirmed by the move list /
export const MOVE_TOUCH = /\[DpptBattle\] the touch on move (\d), \d+ ms: confirmed by the move list closing /
export const TRAINED_OVER = /\[DpptBattle\] battle over: (\d+) ms\s*$/
export const STAT_BOX = /\[DpptLevelUp\] T\.A at BattleExpPrompt (\d+), \d+ ms: confirmed by the prompt leaving /
export const ASKING = /\[DpptLevelUp\] asking Discord whether (.+) learns (.+) \((\d+)\); nothing is pressed until the answer\s*$/
const ANSWER = /\[DpptLevelUp\] (.+) and (.+): (keep the old moves|forget .+ \(slot \d\))\s*$/
const SENT_AGAIN = /; dropped, sent again\s*$/

const PARTY_PART = 0x88
const LEVEL = 4
const MOVES = 32
const PP = MOVES + 8
const EXPERIENCE = 8
const POKERUS = 96 + 0x1a
const STATS = { hp: 6, maxHp: 8, attack: 10, defense: 12, speed: 14, spAtk: 16, spDef: 18 } as const
type Stats = Record<keyof typeof STATS, number>
export type PartyMon = { pid: string; species: number; exp: number; moves: number[]; pp: number[]; pokerus: number; status: number; level: number } & Stats
export type Changes = Partial<Omit<PartyMon, 'pid' | 'species'>>

const statNames = Object.keys(STATS) as (keyof Stats)[]

function decode(raw: Buffer): PartyMon {
  const pid = raw.readUInt32LE(0)
  const plain = plainBlocks(raw)
  const part = crypt(raw.subarray(PARTY_PART, MON_SIZE), pid)
  return {
    pid: hex8(pid), species: plain.readUInt16LE(0), exp: plain.readUInt32LE(EXPERIENCE),
    moves: [0, 1, 2, 3].map((i) => plain.readUInt16LE(MOVES + 2 * i)), pp: [0, 1, 2, 3].map((i) => plain[PP + i]),
    pokerus: plain[POKERUS], status: part.readUInt32LE(0), level: part[LEVEL],
    ...(Object.fromEntries(statNames.map((name) => [name, part.readUInt16LE(STATS[name])])) as Stats)
  }
}

function encode(raw: Buffer, changes: Changes): Buffer {
  const pid = raw.readUInt32LE(0)
  const plain = plainBlocks(raw)
  if (changes.exp !== undefined) plain.writeUInt32LE(changes.exp, EXPERIENCE)
  changes.moves?.forEach((move, i) => plain.writeUInt16LE(move, MOVES + 2 * i))
  changes.pp?.forEach((pp, i) => plain.writeUInt8(pp, PP + i))
  if (changes.pokerus !== undefined) plain[POKERUS] = changes.pokerus
  const part = crypt(raw.subarray(PARTY_PART, MON_SIZE), pid)
  if (changes.status !== undefined) part.writeUInt32LE(changes.status, 0)
  if (changes.level !== undefined) part[LEVEL] = changes.level
  for (const name of statNames) if (changes[name] !== undefined) part.writeUInt16LE(changes[name], STATS[name])
  const out = encodeBlocks(raw, pid, plain)
  crypt(part, pid).copy(out, PARTY_PART)
  return out
}

export const readMon = async (slot: number): Promise<PartyMon> => decode(await readSlot(slot - 1))

async function writeMon(slot: number, record: Buffer, changes: Changes): Promise<void> {
  step(`set-up: slot ${slot}: ${JSON.stringify(changes)}`)
  await writeRecord(slot - 1, record)
  expect(await readMon(slot), `slot ${slot} as written`).toMatchObject(changes)
}

export async function setMon(slot: number, changes: Changes): Promise<void> {
  await writeMon(slot, encode(await readSlot(slot - 1), changes), changes)
}

export async function addMon(slot: number, from: number, changes: Changes): Promise<void> {
  const raw = await readSlot(from - 1)
  const record = encode(rewritePid(raw, (raw.readUInt32LE(0) ^ (slot << 24)) >>> 0), changes)
  expect(decodeMon(record).isShiny, `the copy for slot ${slot} is not shiny`).toBe(false)
  await writeMon(slot, record, changes)
  const count = (await readU32(GAME.anchor)) + GAME.partyCount
  if ((await readU8(count)) < slot) await writeLogged('party count', count, Buffer.from([slot]))
}

export const BATTLER = {
  level: 20, exp: expAt(20), moves: [17, 0, 0, 0], pp: [35, 0, 0, 0], status: 0, hp: 400, maxHp: 400, attack: 250, defense: 250, speed: 200, spDef: 250
} satisfies Changes

const BASE_EXPERIENCE: Record<string, number> = { Geodude: 73, Zubat: 54, Psyduck: 80, Starly: 56, Bidoof: 58, Kricketot: 54 }
export function gain({ name, level }: { name: string; level: number }, sharedBy: 1 | 2 = 1): number {
  expect(Object.keys(BASE_EXPERIENCE), 'a wild Pokémon whose experience this scenario knows').toContain(name)
  return Math.floor(Math.floor((BASE_EXPERIENCE[name] * level) / 7) / sharedBy)
}

async function saveAddress(offset: number): Promise<number> {
  const base = await readU32(GAME.anchor)
  const starterVariable = CAVE.guide - 2 * (0x4079 - 0x4030)
  expect(await readU16(base + starterVariable), 'variable 0x4030 is the starter, so the save data is where the offsets say').toBe(CAVE.starter)
  return base + offset
}

export async function writeGuideMet(): Promise<void> {
  await writeLogged('variable 0x4079, Oreburgh City\'s guide has been met,', await saveAddress(CAVE.guide), Buffer.from([1, 0]))
  // The rival stands on (282, 757), on the way to the Pokémon Center, until the story hides him in the mine.
  const rival = await saveAddress(CAVE.rival.byte)
  await writeLogged('the rival in front of Oreburgh\'s Gym is hidden', rival, Buffer.from([(await readU8(rival)) | CAVE.rival.bit]))
}

export async function readNurseFlags(): Promise<{ goldCardSeen: boolean; pokerusIdentified: boolean }> {
  const flags = await readU8(await saveAddress(CAVE.nurse))
  return { goldCardSeen: (flags & (1 << 1)) !== 0, pokerusIdentified: (flags & (1 << 2)) !== 0 }
}

export async function writeGoldCard(): Promise<void> {
  const { completed, contest, captured, streak } = CAVE.gold
  const [completedAt, contestAt] = [await saveAddress(completed), await saveAddress(contest)]
  await writeLogged('the game is completed', completedAt, Buffer.from([(await readU8(completedAt)) | (1 << 4)]))
  await writeLogged('a Cool contest is won at master rank', contestAt, Buffer.from([(await readU8(contestAt)) | 1]))
  await writeLogged('50 Underground flags are captured', await saveAddress(captured), Buffer.from([50]))
  await writeLogged('the Battle Tower record streak is 100', await saveAddress(streak), Buffer.from([100]))
}

const TRAINER_BIT = 1 << 1
export async function trainersBeaten(): Promise<boolean[]> {
  const beaten: boolean[] = []
  for (const flag of CAVE.trainers) beaten.push(((await readU8(await saveAddress(flag))) & TRAINER_BIT) !== 0)
  return beaten
}
export async function writeTrainersBeaten(): Promise<void> {
  for (const flag of CAVE.trainers) {
    const addr = await saveAddress(flag)
    await writeLogged('a trainer of Oreburgh Gate 1F is beaten', addr, Buffer.from([(await readU8(addr)) | TRAINER_BIT]))
  }
}

async function rateAddress(): Promise<number> {
  const mapData = await readU32((await readU32(FIELD_SYSTEM)) + 0x14)
  const at = (await readMemory(mapData, 0x1000)).indexOf(Buffer.from(Uint32Array.from(CAVE.land).buffer))
  expect(at, 'Oreburgh Gate 1F\'s encounters in the loaded map data').toBeGreaterThan(-1)
  return mapData + at - 4
}
export const readCaveRate = async (): Promise<number> => readU32(await rateAddress())
export async function writeCaveRate(rate: number): Promise<void> {
  const addr = await rateAddress()
  expect(await readU32(addr), 'the cave\'s encounter rate').toBe(CAVE_RATE)
  await writeLogged('the cave\'s encounter rate', addr, Buffer.from([rate]))
}

type TrainForm = { trainType: 'Standard' | 'Switch'; targetLevel: number; switchSlot?: number; mode?: Mode }
export async function startTraining(card: Locator, { trainType, targetLevel, switchSlot, mode = { mode: 'Spin' } }: TrainForm): Promise<string> {
  step(`training form: ${JSON.stringify({ trainType, targetLevel, switchSlot, mode })}`)
  try {
    return await startWild(card, mode, async () => {
      await card.getByTestId('param-TargetType').locator('select').selectOption('NoTarget')
      await card.getByTestId('param-TrainType').locator('select').selectOption(trainType)
      await card.getByTestId('param-TargetLevel').locator('input').fill(String(targetLevel))
      if (switchSlot !== undefined) {
        const field = card.getByTestId('param-SwitchSlot')
        await field.getByTitle('Reload party from the running game').click()
        await field.locator('select').selectOption(String(switchSlot))
      }
    }, { milestone: MILESTONE })
  } catch (e) {
    if ((await refusal(card).count()) > 0) throw new Error(`the Run was refused: "${(await refusal(card).innerText()).trim()}"`, { cause: e })
    throw e
  }
}

export async function waitTrained(walksHome: number, ms: number, what: string, start = GATE_START): Promise<void> {
  await waitDp(CLEARING, walksHome, ms, what)
  await expect.poll(async () => (await dashboardState())?.eventState, { message: `${what}: the hunt is Complete`, timeout: MINUTE, intervals: [500] }).toBe('Complete')
  expect(await readTile(GAME.flavor), `${what}: the tile it ends on`).toEqual(start)
}

export function checkTouches(what: string, lines: string[]): number {
  const [fights, moves, touches] = [FIGHT_TOUCH, MOVE, MOVE_TOUCH].map((p) => lines.filter((l) => p.test(l)).length)
  const read = `${what}, its lines:\n${lines.join('\n')}`
  expect(fights, `at least one touch on FIGHT: ${read}`).toBeGreaterThan(0)
  expect([moves, touches], `a move picked and its touch confirmed after each of the ${fights} touches on FIGHT: ${read}`).toEqual([fights, fights])
  expect([ENCOUNTER, TRAINED_OVER, RUNNING].map((p) => lines.filter((l) => p.test(l)).length), `one encounter, one end, no run: ${read}`).toEqual([1, 1, 0])
  for (const line of lines.filter((l) => SENT_AGAIN.test(l))) step(`${what}: a press was dropped and sent again: ${line.trim()}`)
  return fights
}

export async function operator(n: number, forget: string | null): Promise<string> {
  const asked = await waitDp(ASKING, n, 10 * MINUTE, `move prompt ${n}`)
  const [, name, move] = ASKING.exec(asked)!
  step(`OPERATOR: in Discord's new-move channel, on the newest "${name} - New Move" message (learning ${move}), click "${forget ?? 'Do Not Learn'}", ` +
    'then "Confirm Choice". Within 10 minutes; a missed or wrong click is a rerun.')
  const [, learner, learned, answer] = ANSWER.exec(await waitDp(ANSWER, n, 10 * MINUTE, `move prompt ${n}: no click within 10 minutes; rerun`))!
  expect([learner, learned, answer.replace(/ \(slot \d\)$/, '')], `move prompt ${n}: the operator's answer; a wrong click is a rerun`)
    .toEqual([name, move, forget === null ? 'keep the old moves' : `forget ${forget}`])
  return asked
}

export async function idleInField(card: Locator): Promise<void> {
  await card.getByRole('button', { name: 'Cancel', exact: true }).click()
  await card.getByRole('button', { name: 'Yes', exact: true }).click()
  await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the event is cancelled', timeout: MINUTE, intervals: [250] }).toBe('None')
  let screen = ''
  await expect.poll(async () => (screen = (await readScreen(GAME.flavor)).screen), { message: 'the free field or the battle menu after the cancel', timeout: MINUTE, intervals: [250] })
    .toMatch(/^(FieldFree|BattleMenu)$/)
  if (screen === 'BattleMenu') await flee()
}
