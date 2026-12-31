// Shared by the dp- scenarios. The touches, bytes, waits and RAM offsets are in docs/research/dp-wild-hunt.md and
// pt-wild-hunt.md. writeLead writes the flags word last: one byte is written a frame, and a read of the half-written record sets that word's bad egg bit.
import { createHash } from 'crypto'
import * as fs from 'fs'
import * as path from 'path'
import { expect, type ElectronApplication, type Locator, type Page } from '@playwright/test'
import {
  backendLines, backendLog, dashboardState, dropStaged, mongo, psql, readMemory, readU16, readU32, recordStaged, repoDir, runMacro, sendCheatKeyByPipe, sha256, shotAll,
  settle, startEmulatorRecorder, step, waitForLine
} from './driver'
import { dpptVariant, encountersSince, launchDppt, liveCopy, readScreen, readTile, recordsInSave, type Flavor, type Row, type Tile } from './dppt-starter'
import { crypt, decodeMon, MON_SIZE } from './egg-pid'
import { alertTitles } from './hgss-starter'
import {
  assertLocalStores, cardWindow, CLEARING, claimMilestone, clockConfig, config, putMilestone, stageCopy, subscribe, teardown, type Clock
} from './milestones'
import { battles, cancelEventAndBot, FOUND_POKEMON, readU8, SPIN_LINE, startWild, writeBytes, type Mode } from './rs-wild'
import { hex8, MINUTE, saveOf, shutdown, startFrame, type Frame } from './static'

export const START: Tile = { map: 342, x: 147, y: 844 }
const DIAMOND = {
  flavor: 'DP' as Flavor,
  handle: 'D',
  rom: 'D-Starter.nds',
  save: 'dppt.d-route201',
  saveSha: 'e15452a03e7d5fe501f34c6c11970c00d391209b9af816c9d8203af17e7aa906',
  species: { Starly: 396, Bidoof: 399 } as Record<string, number>,
  pokeBalls: 14,
  anchor: 0x02106fac,
  partyCount: 0xd2a8,
  party: 0xd2ac,
  balls: 0xdef4,
  boxes: 0x19318,
  fieldSystem: 0x021c5a08,
  avatar: 0x38,
  mapObject: 0x2c,
  xPosition: 35450736,
  zPosition: 35450744,
  mapCheck: '34631596.4294908852',
  clock: 0x021c4808,
  repel: 0x145f4,
  battleOverlay: 11,
  battleResult: 0x241c,
  menuWait: 20,
  pokedexWait: 60,
  generalBlock: [0, 0xc100] as [number, number],
  boxBlock: [0xc100, 0x121e0] as [number, number],
  filePartyCount: 0x94,
  fileParty: 0x98,
  cheatFolder: 'diamond-usa-rev5',
  cheatTitle: 'Pokemon - Diamond Version (USA) (Rev 5)'
}
const PLATINUM: typeof DIAMOND = {
  flavor: 'Pt',
  handle: 'Pt',
  rom: 'Pt-Starter.nds',
  save: 'dppt.pt-route201',
  saveSha: 'b8870bb74426cb08e97bdd7f3dfa3062106855d2d1e29f4e98cf9d50d111aa18',
  species: { Starly: 396, Bidoof: 399, Kricketot: 401 },
  pokeBalls: 12,
  anchor: 0x02101d2c,
  partyCount: 0xd090,
  party: 0xd094,
  balls: 0xdce0,
  boxes: 0x19f24,
  fieldSystem: 0x021c07dc,
  avatar: 0x3c,
  mapObject: 0x30,
  xPosition: 35413220,
  zPosition: 35413228,
  mapCheck: '34610476.4294909324',
  clock: 0x021bf5c8,
  repel: 0x15067,
  battleOverlay: 16,
  battleResult: 0x2420,
  menuWait: 25,
  pokedexWait: 90,
  generalBlock: [0, 0xcf2c],
  boxBlock: [0xcf2c, 0x121e4],
  filePartyCount: 0x9c,
  fileParty: 0xa0,
  cheatFolder: 'platinum-usa-rev1',
  cheatTitle: 'Pokemon - Platinum Version (USA) (Rev 1)'
}
export const GAME = ['pt', 'pt-repel'].includes(process.env.QA_DPPT_VARIANT ?? '') ? PLATINUM : DIAMOND
const NAMES = Object.keys(GAME.species).join(' or ')

export const MILESTONE = `QA ${GAME.flavor} Wild`
const BATTLES = 10
const PARTY_PART = { at: 0x88, level: 4, speed: 14 }
const BOXES = { count: 18, slots: 30, size: 136 }
export const FIELD_SYSTEM = GAME.fieldSystem
const NO_FACING = 5

export const ENCOUNTER = /\[DpptBattle\] (.+) Lv (\d+) PID ([0-9A-F]{8}) shiny (True|False)\s*$/
const SHINY = /\[DpptBattle\] .+ PID [0-9A-F]{8} shiny True\s*$/
const TARGET = /\[DpptBattle\] a target: waiting at the battle menu, nothing pressed\s*$/
export const RUN_TAKEN = /\[DpptBattle\] BattleRun taken: the menu byte (1 -> 1, then )?1 -> (\d+) \(touches sent: (\d)\)\s*$/
export const OVER = /\[DpptBattle\] battle over: (\d+) ms, touches sent: (\d)\s*$/
export const WALKING = /\[Navigator\] walking to (.+?), now to (.+), (\S+): (\S+)\s*$/
export const WALK_BATTLE = /\[Navigator\] a battle on the way to /
const SAVED = /\[WildSave\] (\S+): saved, save counters \((\d+), (\d+)\) -> \((\d+), (\d+)\)\.\s*$/
const STOPPED = new RegExp([
  '\\[(DpptBattle|Navigator)\\] stopped: ', '\\[(Spin|Run)\\] (The player |Something other than a wild battle|The Repel message did not close)', '^\\[(Spin|Run)\\] $',
  'the save after the catch stopped', '\\[Orchestrator\\] (Resume: |Could not read party and boxes)', "\\[BotService\\] Event '.*' crashed"
].join('|'))

export const waitDp = (pattern: RegExp, count: number, ms: number, criterion: string, meanwhile?: () => Promise<void>, expectedStop?: RegExp): Promise<string> =>
  waitForLine(pattern, count, ms, {
    criterion,
    quote: /\[(Spin|Run|DpptBattle|WildSave|Navigator|Orchestrator)\]/,
    failOn: async (log) => {
      const stopped = log.find((l) => STOPPED.test(l) && !expectedStop?.test(l))
      if (stopped) throw new Error(`${criterion}: the hunt stopped: ${stopped.trim()}`)
      await meanwhile?.()
    }
  })

type Encounter = { name: string; level: number; pid: string; shiny: boolean }
export function parseEncounter(line: string): Encounter {
  const [, name, level, pid, shiny] = ENCOUNTER.exec(line)!
  return { name, level: Number(level), pid, shiny: shiny === 'True' }
}

export function checkBattle(b: string[], n: number): void {
  const found = [ENCOUNTER, RUN_TAKEN, OVER].map((p) => b.flatMap((l, i) => (p.test(l) ? [i] : [])))
  const what = `battle ${n}, its lines:\n${b.join('\n')}`
  expect(found.map((f) => f.length), `one encounter line, one taken touch on RUN and one battle over line: ${what}`).toEqual([1, 1, 1])
  const [encounter, taken, over] = found.map(([i]) => i)
  expect(encounter < taken && taken < over, `the encounter, the touch, the end, in that order: ${what}`).toBe(true)
  const e = parseEncounter(b[encounter])
  expect([e.name in GAME.species, [2, 3].includes(e.level), e.shiny], `a plain ${NAMES} at level 2 or 3: ${what}`).toEqual([true, true, false])
  const [, dropped, left, sent] = RUN_TAKEN.exec(b[taken])!
  expect([left !== '1', sent, OVER.exec(b[over])![2]], `the menu byte left 1, a second touch only after a dropped one: ${what}`)
    .toEqual([true, dropped ? '2' : '1', dropped ? '2' : '1'])
  if (dropped) step(`battle ${n}: the first touch on RUN was dropped, the second taken`)
}

export function checkRows(handle: string, at: string, milestone = MILESTONE, from = 0): Row[] {
  const rows = encountersSince(at)
  const logged = backendLines(ENCOUNTER, from).map(parseEncounter)
  expect(rows, 'one encounters row per encounter line, in order, on the copy and the milestone')
    .toEqual(logged.map(({ name, pid, shiny }) => ({ pid, species: GAME.species[name], shiny, file: handle, milestone })))
  return rows
}

const caught = (handle: string): string => `{ GameFileName: ${JSON.stringify(handle)} }`
const ownRows = (table: string, handle: string): string => `FROM ${table} WHERE "GameFileName" = '${handle}'`

function deleteRecords(handle: string): void {
  const docs = mongo(`db.CaughtPokemon.deleteMany(${caught(handle)}).deletedCount`)
  for (const table of ['encounters', 'encounter_counts']) psql(config().pg, `DELETE ${ownRows(table, handle)}`)
  step(`${handle}: ${docs} CaughtPokemon documents and its encounters and encounter_counts rows deleted`)
}

const CHEAT = fs.readFileSync(path.join(repoDir, 'ShinyBotHunter.Qa', 'Cheats', GAME.cheatFolder, 'wild-shiny.cht'), 'utf8').replace(/\r\n/g, '\n')
const SITES = CHEAT.trim().split('\n').map((line) => line.split('\t')).map(([addr, , original]) => ({ addr: parseInt(addr, 16), original }))

async function readSites(): Promise<string[]> {
  const read: string[] = []
  for (const { addr } of SITES) read.push((await readU16(addr)).toString(16).toUpperCase().padStart(4, '0'))
  step(`the cheat's six addresses read ${read.join(' ')}`)
  return read
}

async function expectOriginals(when: string): Promise<void> {
  expect(await readSites(), `the cheat's six addresses ${when}`).toEqual(SITES.map((s) => s.original))
}

async function toggleCheat(what: 'arm' | 'disarm'): Promise<void> {
  await sendCheatKeyByPipe(`${what} the cheat`)
}

export type Scene = { handle: string; frame: Frame; admin: Page; card: Locator; pages: Record<string, Page>; staged: Buffer }
export type SaveCopy = { name: string; sha: string; start: Tile }
type Options = {
  save?: SaveCopy
  cheat?: boolean
  clock?: string
  location?: string
  before?: () => void
  open?: (admin: Page, app: ElectronApplication) => Promise<Record<string, Page>>
}

async function openWild(handle: string, location: string | null, app: ElectronApplication): Promise<Record<string, Page>> {
  const pokemon = Object.entries(GAME.species).map(([name, speciesId]) => ({ name, speciesId, amount: 2, formCode: name.toLowerCase(), requireSpecificForm: false }))
  const milestone = { game: GAME.flavor, name: MILESTONE, location, gameFiles: [handle], archived: false }
  expect((await putMilestone(location === null ? { ...milestone, pokemon } : milestone)).status, `${MILESTONE} saved`).toBe(200)
  expect((await subscribe({ game: GAME.flavor, phase: MILESTONE, gameName: handle, followsHunt: false })).status, `subscribe ${MILESTONE}`).toBe(200)
  return { card: await cardWindow(app, `${GAME.flavor} — ${MILESTONE} (${handle})`) }
}

const ROUTE_201: SaveCopy = { name: GAME.save, sha: GAME.saveSha, start: START }

export async function withHunt(
  handle: string, rom: string, { save = ROUTE_201, cheat = false, clock, location, before, open }: Options, body: (s: Scene) => Promise<void>
): Promise<void> {
  if (cheat) dpptVariant(['d', 'pt'] as const)
  const frame: Frame = { backend: null, app: null }
  const target = path.join(path.dirname(path.dirname(saveOf(handle))), 'Cheats', `${GAME.cheatTitle}.cht`)
  const lines = [
    ['named', 'mongo', `CaughtPokemon ${caught(handle)}`],
    ['named', 'postgres', `${ownRows('encounters', handle)}; ${ownRows('encounter_counts', handle)}`],
    ...(cheat ? [['file', target, createHash('sha256').update(CHEAT).digest('hex')]] : [])
  ]
  assertLocalStores()
  if (cheat) {
    expect(fs.existsSync(target), `${target} is already there and this scenario did not make it. BizHawk names a cheat after its game database's title, not the ROM file, so every copy of the game shares this file; if a stopped run left it, its line is in qa-runs/qa-staged.txt`).toBe(false)
  }
  try {
    for (const line of lines) recordStaged(...line)
    deleteRecords(handle)
    before?.()
    stageCopy(handle, { rom, save: save.name })
    expect(sha256(saveOf(handle)), `${save.name} is not the save docs/specs/qa-automation.md names`).toBe(save.sha)
    const staged = fs.readFileSync(saveOf(handle))
    if (cheat) {
      fs.mkdirSync(path.dirname(target), { recursive: true })
      fs.writeFileSync(target, CHEAT)
      step(`cheat installed as ${target}`)
    }
    if (cheat || clock) clockConfig(clock ?? null, cheat)
    const admin = await startFrame(frame)
    const pages = { admin, ...(open ? await open(admin, frame.app!) : await openWild(handle, location ?? null, frame.app!)) }
    if (cheat || clock) {
      await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
      const sound = admin.getByTestId('top-level-action-Launch Bot + Continue').locator('input[type="checkbox"]')
      await sound.click()
      await expect(sound, 'Sound On, so the launch reads the config copy made for this run').toBeChecked()
    }
    const card = await launchDppt(admin, GAME.flavor, handle, save.start)
    startEmulatorRecorder('emulator')
    await body({ handle, frame, admin, card, pages, staged })
  } finally {
    await teardown(frame, () => {
      if (cheat) fs.rmSync(target, { force: true })
      deleteRecords(handle)
      for (const line of lines) dropStaged(...line)
    })
  }
}

export async function fleeTen(handle: string, rom: string, mode: Mode, meanwhile?: () => Promise<void>): Promise<{ log: string[]; tile: Tile | null }> {
  let tile: Tile | null = null
  await withHunt(handle, rom, {}, async (s) => {
    await shotAll('01-launched', s.pages)
    const at = await startWild(s.card, mode, undefined, { milestone: MILESTONE })
    await waitDp(OVER, BATTLES, 8 * MINUTE, `${BATTLES} fled battles`, meanwhile)
    await shotAll('02-hunting', s.pages)
    await cancelEventAndBot(s.card, async () => {
      tile = await readTile(GAME.flavor)
      step(`the tile between the cancels: ${JSON.stringify(tile)}`)
    })
    expect(fs.readFileSync(saveOf(handle)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(s.frame, s.admin)
    battles(backendLog()).slice(0, BATTLES).forEach((b, i) => checkBattle(b, i + 1))
    expect(checkRows(handle, at).filter((r) => r.shiny), 'no shiny row').toEqual([])
  })
  return { log: backendLog(), tile }
}

export function anchoredMilestone(handle: string, name: string, tile: Tile): void {
  claimMilestone(GAME.flavor, name)
  const row = { Name: 'Starly', SpeciesId: GAME.species.Starly, Amount: 0, FormCode: 'starly', RequireSpecificForm: false }
  const anchor = { Anchor: { Map: tile.map, X: tile.x, Y: tile.y, XRange: 0, YRange: 0 }, Facing: NO_FACING }
  const fields = { GameName: GAME.flavor, Name: name, Pokemon: [row], IsStatic: false, Location: null, GameFiles: [handle], Archived: false, Anchor: anchor }
  mongo(`db.PhaseInfos.insertOne({ _id: UUID(), ...${JSON.stringify(fields)} }).acknowledged`)
  step(`milestone ${name}: anchored on ${JSON.stringify(tile)}, every amount 0`)
}

export async function walkTo(s: Scene, name: string, tile: Tile, meanwhile?: () => Promise<void>): Promise<string[]> {
  const from = backendLog().length
  const cleared = backendLines(CLEARING).length
  await startWild(s.card, { mode: 'Spin' }, undefined, { milestone: name, target: 'PhaseTarget' })
  await waitDp(CLEARING, cleared + 1, 5 * MINUTE, `${name}: the walk to ${JSON.stringify(tile)}`, meanwhile)
  await expect.poll(async () => (await dashboardState())?.eventState, { message: `${name}: the hunt is Complete at its anchor`, timeout: MINUTE, intervals: [500] }).toBe('Complete')
  expect(await readTile(GAME.flavor), `${name}: the tile the walk ends on`).toEqual(tile)
  const lines = backendLog().slice(from)
  expect(lines.filter((l) => SPIN_LINE.test(l)), `${name}: no Spin on a complete milestone`).toEqual([])
  return lines
}

export async function readClock(): Promise<Clock> {
  const [date, time] = [await readMemory(GAME.clock + 0x10, 16), await readMemory(GAME.clock + 0x20, 12)]
  const [year, month, day, weekday] = [0, 4, 8, 12].map((at) => date.readInt32LE(at))
  const [hour, minute, second] = [0, 4, 8].map((at) => time.readInt32LE(at))
  return { year, month, day, weekday, hour, minute, second }
}

const repelAt = async (): Promise<number> => (await readU32(GAME.anchor)) + GAME.repel
export const readRepel = async (): Promise<number> => readU8(await repelAt())
export async function writeRepel(steps: number): Promise<void> {
  await writeBytes(await repelAt(), Buffer.from([steps]))
  step(`Repel steps written: ${steps}`)
}

export async function writeLead(from: number, { level, speed }: { level: number; speed?: number }): Promise<void> {
  const record = await readSlot(from - 1)
  const pid = record.readUInt32LE(0)
  const part = crypt(record.subarray(PARTY_PART.at, MON_SIZE), pid)
  step(`slot ${from} into slot 1: level ${part[PARTY_PART.level]} -> ${level}, Speed ${part.readUInt16LE(PARTY_PART.speed)} -> ${speed ?? 'kept'}`)
  part[PARTY_PART.level] = level
  if (speed !== undefined) part.writeUInt16LE(speed, PARTY_PART.speed)
  crypt(part, pid).copy(record, PARTY_PART.at)
  await writeRecord(0, record)
}

export async function writeRecord(i: number, record: Buffer): Promise<void> {
  const addr = (await readU32(GAME.anchor)) + GAME.party + i * MON_SIZE
  step(`slot ${i + 1} at 0x${hex8(addr)}: ${(await readMemory(addr, MON_SIZE)).toString('hex')} -> ${record.toString('hex')}`)
  await writeBytes(addr + 6, record.subarray(6))
  await writeBytes(addr, record.subarray(0, 4))
  await writeBytes(addr + 4, record.subarray(4, 6))
  await settle(3000, 'stability check: the game does not change the written record')
  expect((await readSlot(i)).equals(record), `slot ${i + 1} is the written record 3 s later, its flags word too`).toBe(true)
}

const inRam = (p: number): boolean => p >= 0x02000000 && p < 0x02400000
const follow = async (p: number, offset: number): Promise<number> => (inRam(p) ? readU32(p + offset) : 0)

export async function movementCommand(): Promise<number | null> {
  if ((await readScreen(GAME.flavor)).screen !== 'FieldFree') return null
  const avatar = await follow(await follow(FIELD_SYSTEM, 0), GAME.avatar)
  const command = await follow(await follow(avatar, GAME.mapObject), 0xa4)
  return (await readScreen(GAME.flavor)).screen === 'FieldFree' ? command : null
}

type Battle = { menu?: number; bag?: number; page?: number; capture?: number; result?: number }

async function readBattle(): Promise<Battle> {
  const app = await follow(await follow(await follow(FIELD_SYSTEM, 0), 0), 4)
  if ((await follow(app, 0x0c)) !== GAME.battleOverlay) return {}
  const work = await follow(app, 0x1c)
  const ctx = await follow(work, 0x30)
  if (!inRam(ctx)) return {}
  const bag = await follow(work, 0x19c)
  const capture = await follow(ctx, 0x178)
  return {
    menu: await readU8(ctx),
    ...(inRam(bag) ? { bag: await readU8(bag + 0x114a), page: await readU8(bag + 0x114c) } : {}),
    ...(inRam(capture) ? { capture: await readU32(capture + 0x28) } : {}),
    result: await readU8(work + GAME.battleResult)
  }
}

async function until(done: (b: Battle) => boolean, ms: number, what: string): Promise<Battle> {
  let last: Battle = {}
  try {
    await expect.poll(async () => done((last = await readBattle())), { timeout: ms, intervals: [100] }).toBe(true)
  } catch (e) {
    throw new Error(`${what}: not within ${ms / 1000} s; the last read ${JSON.stringify(last)}`, { cause: e })
  }
  return last
}

type Press = { name: string; macro: string; on: (b: Battle) => boolean; confirmed: (b: Battle) => boolean; resend?: boolean }

async function press({ name, macro, on, confirmed, resend = false }: Press): Promise<void> {
  expect(['Waiting', 'None'], `${name}: the bot is neither parked nor idle`).toContain((await dashboardState())?.eventState)
  step(`${name}: ${macro} on ${JSON.stringify(await until(on, 10_000, `${name}: the read it is sent on`))}`)
  await runMacro(macro)
  if (resend) {
    const moved = await until((b) => !on(b), 1000, name).then(() => true, () => false)
    if (!moved && on(await readBattle())) {
      step(`${name}: dropped, the read has not moved in 1 s; sent once more`)
      await runMacro(macro)
    }
  }
  step(`${name}: confirmed by ${JSON.stringify(await until(confirmed, 10_000, `${name}: its confirming read`))}`)
}

async function untilFieldFree(what: string): Promise<void> {
  await expect.poll(async () => (await readScreen(GAME.flavor)).screen, { message: what, timeout: 30_000, intervals: [100] }).toBe('FieldFree')
}

export async function flee(): Promise<void> {
  await press({ name: 'RUN', macro: `W.${GAME.menuWait};S.128.170.3`, on: (b) => b.menu === 1, confirmed: (b) => b.menu !== undefined && b.menu !== 1, resend: true })
  await untilFieldFree('the free field after the scenario fled')
}

async function catchIt(): Promise<void> {
  const bagAt = (state: number, page: number) => (b: Battle): boolean => b.menu !== undefined && b.menu !== 1 && b.bag === state && b.page === page
  const capture = (b: Battle): number => b.capture ?? 0
  await press({ name: 'BAG', macro: `W.${GAME.menuWait};S.40.170.3`, on: (b) => b.menu === 1, confirmed: bagAt(1, 0), resend: true })
  await press({ name: 'the Poké Balls', macro: 'S.192.50.3', on: bagAt(1, 0), confirmed: bagAt(2, 1) })
  await press({ name: 'the Master Ball', macro: 'S.64.30.3', on: bagAt(2, 1), confirmed: bagAt(3, 2) })
  await press({ name: 'USE', macro: 'W.20;S.100.180.3', on: bagAt(3, 2), confirmed: (b) => capture(b) >= 1 && capture(b) <= 12 })
  const next = await until((b) => [13, 19].includes(capture(b)), MINUTE, 'the Pokédex page or the nickname question')
  if (capture(next) === 13) {
    await press({ name: 'A on the Pokédex page', macro: `W.${GAME.pokedexWait};H.A.4`, on: (b) => capture(b) === 13, confirmed: (b) => capture(b) > 13, resend: true })
    await until((b) => capture(b) === 19, 30_000, 'the nickname question')
  }
  await press({ name: 'No to the nickname', macro: 'W.30;S.128.155.3', on: (b) => capture(b) === 19, confirmed: (b) => capture(b) > 19, resend: true })
  const end = await until((b) => (b.result ?? 0) !== 0, 30_000, 'the battle result')
  expect(end.result, 'the battle result (4 is a catch, 5 an escape)').toBe(4)
  await untilFieldFree('the free field after the catch')
}

export async function readSlot(i: number): Promise<Buffer> {
  const addr = (await readU32(GAME.anchor)) + GAME.party + i * MON_SIZE
  let raw: Buffer = Buffer.alloc(MON_SIZE)
  await expect.poll(async () => decodeMon((raw = await readMemory(addr, MON_SIZE))).checksumValid, { message: `party slot ${i + 1} passes its checksum`, timeout: 10_000, intervals: [100] })
    .toBe(true)
  return raw
}

const readPartyCount = async (): Promise<number> => readU8((await readU32(GAME.anchor)) + GAME.partyCount)

async function giveMasterBall(): Promise<void> {
  const slot = (await readU32(GAME.anchor)) + GAME.balls
  expect([await readU16(slot), await readU16(slot + 2)], `the first Balls slot holds ${GAME.pokeBalls} Poké Balls`).toEqual([4, GAME.pokeBalls])
  await writeBytes(slot, Buffer.from([1, 0]))
}

async function fillParty(): Promise<void> {
  const base = await readU32(GAME.anchor)
  const lead = await readSlot(0)
  for (let i = 2; i < 6; i++) await writeBytes(base + GAME.party + i * MON_SIZE, lead)
  await writeBytes(base + GAME.partyCount, Buffer.from([6]))
  for (let i = 0; i < 6; i++) await readSlot(i)
  step('six in the party, each passing its checksum')
}

async function findInBoxes(pid: string): Promise<void> {
  const boxes = (await readU32(GAME.anchor)) + GAME.boxes
  for (let box = 0; box < BOXES.count; box++) {
    const bytes = await readMemory(boxes + box * BOXES.slots * BOXES.size, BOXES.slots * BOXES.size)
    for (let slot = 0; slot < BOXES.slots; slot++) {
      const raw = bytes.subarray(slot * BOXES.size, (slot + 1) * BOXES.size)
      if (hex8(raw.readUInt32LE(0)) !== pid) continue
      const mon = decodeMon(raw)
      step(`PID ${pid} in box ${box + 1}, slot ${slot + 1}`)
      expect([mon.checksumValid, mon.isShiny], `the record in box ${box + 1}, slot ${slot + 1}: its checksum, shiny`).toEqual([true, true])
      return
    }
  }
  throw new Error(`PID ${pid} is in none of the ${BOXES.count} boxes`)
}

async function expectNothingPressed(when: string): Promise<void> {
  const log = backendLog()
  expect(log.slice(log.findIndex((l) => TARGET.test(l)) + 1).filter((l) => l.includes('[DpptBattle]')), `${when}: a battle line after the target line`).toEqual([])
  expect((await readScreen(GAME.flavor)).screen, `${when}: the battle menu is still up`).toBe('BattleMenu')
}

export async function armAndPark(s: Scene, alert: boolean, started?: string): Promise<{ at: string; shiny: Encounter }> {
  const at = started ?? (await startWild(s.card, { mode: 'Spin' }, undefined, { milestone: MILESTONE }))
  await waitDp(OVER, 1, 3 * MINUTE, 'one plain battle before the cheat')
  checkBattle(battles(backendLog())[0], 1)
  await toggleCheat('arm')
  let line: string
  try {
    line = await waitDp(SHINY, 1, 5 * MINUTE, 'a shiny encounter with the cheat armed')
  } catch (e) {
    throw new Error(`${(e as Error).message}\nthe cheat's six addresses read ${(await readSites()).join(' ')}`, { cause: e })
  }
  const shiny = parseEncounter(line)
  expect([shiny.name in GAME.species, [2, 3].includes(shiny.level)], `the shiny is a ${NAMES} at level 2 or 3: ${line}`).toEqual([true, true])
  await waitDp(TARGET, 1, MINUTE, 'the bot parks on the shiny')
  await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the hunt is Waiting', timeout: MINUTE, intervals: [1000] }).toBe('Waiting')
  await expect(s.card.getByText('Resume', { exact: true }), 'the card offers Resume').toBeVisible({ timeout: MINUTE })
  await expectNothingPressed('at the park')
  await shotAll('02-parked', s.pages)
  if (alert) {
    const title = `Shiny ${shiny.name} found on ${s.handle}!`
    await expect.poll(async () => (await alertTitles(at, title)).length, { message: `one Discord message "${title}" (is the backend logged into Discord?)`, timeout: MINUTE, intervals: [5000] })
      .toBe(1)
    await expectNothingPressed('after the Discord read')
  }
  await toggleCheat('disarm')
  return { at, shiny }
}

export async function resume(s: Scene, found: boolean): Promise<void> {
  await expectOriginals('on the free field before Resume, the cheat disarmed')
  await s.card.getByRole('button', { name: 'Run', exact: true }).click()
  step('Resume run')
  const line = await waitDp(FOUND_POKEMON, 1, MINUTE, 'the catch check after Resume')
  expect(FOUND_POKEMON.exec(line)![1], 'the catch check').toBe(found ? 'True' : 'False')
}

const goesOn = (seeks: number): Promise<string> => waitDp(SPIN_LINE, seeks + 1, MINUTE, 'the hunt goes on after Resume: a new [Spin] line')

export async function parkAndLeave(handle: string): Promise<void> {
  await withHunt(handle, GAME.rom, { cheat: true }, async (s) => {
    await expectOriginals('at launch, the cheat loaded disabled')
    await shotAll('01-launched', s.pages)
    const { at, shiny } = await armAndPark(s, true)
    const seeks = backendLines(SPIN_LINE).length
    await flee()
    await resume(s, false)
    await goesOn(seeks)
    await shotAll('03-resumed', s.pages)
    await cancelEventAndBot(s.card)
    expect(fs.readFileSync(saveOf(handle)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(s.frame, s.admin)
    expect(backendLines(/\[WildSave\]/), 'no save for a shiny that was not caught').toEqual([])
    expect(mongo(`db.CaughtPokemon.countDocuments(${caught(handle)})`), 'no caught record').toBe(0)
    expect(checkRows(handle, at).filter((r) => r.shiny).map((r) => r.pid), 'one shiny row, with the parked shiny\'s personality value').toEqual([shiny.pid])
  })
}

export async function catchAndSave(handle: string, save: 'ordinary' | 'big'): Promise<void> {
  const big = save === 'big'
  await withHunt(handle, GAME.rom, { cheat: true }, async (s) => {
    await expectOriginals('at launch, the cheat loaded disabled')
    await giveMasterBall()
    if (big) await fillParty()
    await shotAll('01-launched', s.pages)
    const { at, shiny } = await armAndPark(s, !big)
    const seeks = backendLines(SPIN_LINE).length

    await catchIt()
    expect(await readPartyCount(), 'the party count after the catch').toBe(big ? 6 : 3)
    if (big) {
      await findInBoxes(shiny.pid)
    } else {
      const slot3 = decodeMon(await readSlot(2))
      expect([hex8(slot3.pid), slot3.species, slot3.isShiny], 'party slot 3 is the shiny').toEqual([shiny.pid, GAME.species[shiny.name], true])
    }
    await shotAll('03-caught', s.pages)

    await resume(s, true)
    const checkedAt = Date.now()
    const [, copy, ...counters] = SAVED.exec(await waitDp(SAVED, 1, 2 * MINUTE, `the ${save} save after the catch`))!
    step(`the ${save} save: ${((Date.now() - checkedAt) / 1000).toFixed(1)} s from the catch check to the saved line`)
    expect(copy, 'the saved line\'s copy').toBe(handle)
    await goesOn(seeks)
    const count = (filter: string): number => mongo(`db.CaughtPokemon.countDocuments(${filter})`)
    await expect.poll(() => count(caught(handle)), { message: 'one caught record on the copy', timeout: MINUTE, intervals: [2000] }).toBe(1)
    expect(count(`{ GameFileName: ${JSON.stringify(handle)}, 'Pokemon.PID': ${parseInt(shiny.pid, 16)} }`), 'the caught record is the shiny').toBe(1)
    await shotAll('04-resumed', s.pages)
    await cancelEventAndBot(s.card)
    await shutdown(s.frame, s.admin)

    expect(backendLines(SAVED).length, 'one save in the run').toBe(1)
    expect(checkRows(handle, at).filter((r) => r.shiny).map((r) => r.pid), 'one shiny row, with the shiny\'s personality value').toEqual([shiny.pid])
    checkFile(s, save, shiny, counters.map(Number))
  })
}

function checkFile({ handle, staged }: Scene, save: 'ordinary' | 'big', shiny: Encounter, logged: number[]): void {
  const file = fs.readFileSync(saveOf(handle))
  const [general, generalBefore] = [file, staged].map((b) => liveCopy(b, ...GAME.generalBlock))
  const [boxes, boxesBefore] = [file, staged].map((b) => liveCopy(b, ...GAME.boxBlock))
  step(`the file: general block ${JSON.stringify([generalBefore, general])}, box block ${JSON.stringify([boxesBefore, boxes])}`)
  expect(logged, 'the saved line\'s counters are the staged file\'s, then the file\'s now').toEqual([...generalBefore.counters, ...general.counters])
  expect(recordsInSave(saveOf(handle), shiny.pid, GAME.species[shiny.name]), `the file holds the shiny ${shiny.pid}`).toBeGreaterThan(0)
  if (save === 'ordinary') {
    const footers = (b: Buffer): string[] => [0, 0x40000].map((copy) => copy + GAME.boxBlock[0] + GAME.boxBlock[1]).map((end) => b.subarray(end - 20, end).toString('hex'))
    expect(general.counters[0], 'an ordinary save leaves the save counter').toBe(generalBefore.counters[0])
    expect(general.counters[1], 'an ordinary save raises the block counter').toBeGreaterThan(generalBefore.counters[1])
    expect(footers(file), 'an ordinary save writes neither box block').toEqual(footers(staged))
    return
  }
  expect(general.counters[0], '"Saving a lot of data" raises the save counter').toBeGreaterThan(generalBefore.counters[0])
  expect(boxes.counters[0], '"Saving a lot of data" writes the boxes: the newest box footer rose').toBeGreaterThan(boxesBefore.counters[0])
  const pids = [0, 1, 2, 3, 4, 5].map((i) => hex8(file.readUInt32LE(general.live + GAME.fileParty + i * MON_SIZE)))
  expect([file[general.live + GAME.filePartyCount], pids.includes(shiny.pid)], `the file's party is six others: ${pids.join(', ')}`).toEqual([6, false])
  if (GAME === PLATINUM) {
    const [start, size] = GAME.boxBlock
    const block = file.subarray(boxes.live + start, boxes.live + start + size)
    const pid = Buffer.alloc(4)
    pid.writeUInt32LE(parseInt(shiny.pid, 16))
    const at = block.indexOf(pid)
    expect(at, `the newer box block, in the copy at 0x${boxes.live.toString(16)}, holds the shiny ${shiny.pid}`).toBeGreaterThan(-1)
    const boxed = decodeMon(block.subarray(at, at + BOXES.size))
    expect([boxed.checksumValid, boxed.isShiny], 'the boxed record in the file: its checksum, shiny').toEqual([true, true])
  }
}
