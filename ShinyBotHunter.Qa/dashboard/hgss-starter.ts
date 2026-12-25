import { spawnSync } from 'child_process'
import { createHash } from 'crypto'
import * as fs from 'fs'
import * as path from 'path'
import { expect, type Locator, type Page } from '@playwright/test'
import {
  backendEntries, discordGet, dropStaged, emuHawkRunning, killTree, mongo, ownEmulators, psql, readMemory, readU32, recordStaged, repoDir, rest, runDir,
  sendCheatHotkey, step, type BackendEntry
} from './driver'
import { decodeMon, MON_SIZE } from './egg-pid'
import { assertLocalStores, config, stageCopy } from './milestones'
import { hex8, MINUTE, startFrame, type Frame } from './static'

export const HG = '0-HG-Starter'
export const SS = '0-SS-Starter'
const SOURCES = { [HG]: 'HG-Route32.nds', [SS]: 'Pokemon SoulSilver.nds' }
export const STATE = `{ Name: '1-1 Starters', Game: 0 }`
export const STARTERS = [152, 155, 158]
const NAMES: Record<number, string> = { 152: 'Chikorita', 155: 'Cyndaquil', 158: 'Totodile' }
const CRASH = /\[BotService\] Event 'HGSS Shiny Starter Hunt' crashed/
const SPID = /^SPID: (\d+), PID: (\d+)$/
const ANCHOR = 0x21d4158
const PREVIEW = 0x1bc00
const RNG_STATE = 0x21d15a8
const OWN_ROM = /^(\d+)\|.*[\\/](0-(?:HG|SS)-Starter\d*)\.nds"(?:\s|$)/

const ours = (file: string): boolean => file.startsWith(HG) || file.startsWith(SS)
export const saveRamDir = (): string => path.join(config().bizHawkDir, 'NDS', 'SaveRAM')
const cheatDir = (): string => path.join(config().bizHawkDir, 'NDS', 'Cheats')
const ownFiles = (): string[] => [config().romDir, saveRamDir(), cheatDir()]
  .flatMap((dir) => (fs.existsSync(dir) ? fs.readdirSync(dir).filter(ours).map((f) => path.join(dir, f)) : []))
export const stateDoc = (): { State: number } | null => mongo(`db.PhaseStates.findOne(${STATE}, { _id: 0, State: 1 })`)
export const caughtCount = (): number => mongo(`db.CaughtPokemon.countDocuments({ GameFileName: /^0-(HG|SS)-Starter/ })`)
const OWN_FILES = `WHERE "GameFileName" LIKE '${HG}%' OR "GameFileName" LIKE '${SS}%'`
const OWN_ROWS = `FROM encounters ${OWN_FILES}`
const OWN_COUNTS = `FROM encounter_counts ${OWN_FILES}`
const rowCount = (): number => Number(psql(config().pg, `SELECT count(*) ${OWN_ROWS}`)[0])
const STATE_LINE = ['named', 'mongo', `PhaseStates ${STATE}`]
const CAUGHT_LINE = ['named', 'mongo', 'CaughtPokemon { GameFileName: /^0-(HG|SS)-Starter/ }']
const ROWS_LINE = ['named', 'postgres', `${OWN_ROWS}; ${OWN_COUNTS}`]
const cheatLines: string[][] = []
let staged = false

export const mark = (): number => backendEntries().length
const entriesSince = (from: number): (BackendEntry & { Scopes?: unknown[] })[] => backendEntries().slice(from)

export type Spid = { copy: string; species: number; pid: number }
export function spids(from: number, copy?: string): Spid[] {
  return entriesSince(from).flatMap((e) => {
    const m = SPID.exec(e.Message)
    const scope = e.Scopes?.findLast((s): s is { emulator: string } => typeof s === 'object' && s !== null && 'emulator' in s)
    return m && (copy === undefined || scope?.emulator === copy) ? [{ copy: scope?.emulator ?? '', species: Number(m[1]), pid: Number(m[2]) }] : []
  })
}

export const messagesSince = (from: number, text: string): BackendEntry[] => entriesSince(from).filter((e) => e.Message.includes(text))

export function ownEmuHawks(): { pid: number; rom: string }[] {
  return ownEmulators('EmuHawk.exe').own.flatMap((e) => {
    const m = OWN_ROM.exec(`${e.pid}|${e.cmd}`)
    return m ? [{ pid: Number(m[1]), rom: m[2] }] : []
  })
}

function dsEmulators(): number {
  const secrets = spawnSync('dotnet', ['user-secrets', 'list', '--project', path.join(repoDir, 'ShinyBotHunter')], { encoding: 'utf8' }).stdout
  const appsettings = fs.readFileSync(path.join(repoDir, 'ShinyBotHunter', 'appsettings.json'), 'utf8')
  const found = /^ApplicationSettings:MaxEmulators:DS = (\d+)\s*$/m.exec(secrets) ?? /"MaxEmulators"\s*:\s*\{[^}]*"DS"\s*:\s*(\d+)/.exec(appsettings)
  const n = Number(found?.[1])
  step(`MaxEmulators:DS = ${found?.[1] ?? 'not set'}: the hunt launches that many emulators per stage`)
  if (!(n >= 2)) throw new Error('ApplicationSettings:MaxEmulators:DS must be at least 2 (a copy is killed on position 1); set it in the backend user secrets or appsettings.json')
  return n
}

export async function until<T>(what: string, ms: number, check: () => T | null | Promise<T | null>, intervals = [250]): Promise<T> {
  let found: T | null = null
  step(`waiting up to ${ms / 1000} s: ${what}`)
  await expect.poll(async () => (found = await check()) !== null, { message: what, timeout: ms, intervals }).toBe(true)
  return found!
}

export function failOnCrash(from: number): void {
  const crash = entriesSince(from).find((e) => CRASH.test(e.Message))
  if (crash) throw new Error(`the hunt crashed: ${crash.Message}`)
}

export async function watch(what: string, ms: number, broken: () => string | null): Promise<void> {
  const end = Date.now() + ms
  const outcome = await until(`${ms / 1000} s with ${what}`, ms + 30_000, () => broken() ?? (Date.now() >= end ? 'held' : null), [1000])
  expect(outcome, `${ms / 1000} s with ${what}`).toBe('held')
  step(`held for ${ms / 1000} s: ${what}`)
}

export function killOwn(rom: string): void {
  const match = ownEmuHawks().filter((e) => e.rom === rom)
  if (match.length !== 1) throw new Error(`${match.length} EmuHawks name ${rom}.nds, not 1; killing none`)
  killTree(match[0].pid)
  step(`killed EmuHawk ${match[0].pid}, the one running ${rom}.nds`)
}

export async function startHunt(admin: Page): Promise<{ card: Locator; from: number; at: string }> {
  await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
  const form = admin.getByTestId('top-level-action-Shiny Starter Hunt')
  await form.locator('select:has(option[value="Pt"])').selectOption('HGSS')
  const from = mark()
  const at = new Date().toISOString()
  await form.getByRole('button', { name: 'Start', exact: true }).click()
  const card = admin.getByTestId('emulator-card-0')
  await expect(card, 'no hunt card within 30 s of Start').toBeVisible({ timeout: 30_000 })
  step(`Shiny Starter Hunt started with Game = HeartGold / SoulSilver at ${at}`)
  return { card, from, at }
}

export async function setUp(frame: Frame): Promise<{ admin: Page; n: number }> {
  step('preconditions: local stores, no EmuHawk, no leftovers of an earlier run, the two source ROMs present')
  assertLocalStores()
  expect(emuHawkRunning(), 'an EmuHawk is already running; close every EmuHawk first').toBe(false)
  const n = dsEmulators()
  if (stateDoc()) {
    throw new Error(`refusing to start: the local Mongo holds a PhaseStates document ${STATE}. It is probably the owner's own HGSS starter hunt state: ` +
      'do NOT delete it to make this scenario run; ask the owner what to do with it')
  }
  const leftovers = [
    ...ownFiles(),
    ...(caughtCount() > 0 ? ['CaughtPokemon documents whose GameFileName starts with 0-HG-Starter or 0-SS-Starter'] : []),
    ...(rowCount() > 0 ? [`Postgres encounters rows whose GameFileName starts with ${HG} or ${SS}`] : [])
  ]
  if (leftovers.length > 0) throw new Error(`refusing to start; remove these by hand first: ${leftovers.join('; ')}`)
  for (const rom of Object.values(SOURCES)) {
    expect(fs.existsSync(path.join(config().romDir, rom)), `no ${rom} in ${config().romDir}; put the QA source ROM there`).toBe(true)
  }

  step(`staging: ${HG}.nds from ${SOURCES[HG]} and ${SS}.nds from ${SOURCES[SS]} (read only), before the backend scans the ROM folder`)
  staged = true
  recordStaged(...STATE_LINE)
  recordStaged(...CAUGHT_LINE)
  recordStaged(...ROWS_LINE)
  stageCopy(HG, { rom: SOURCES[HG], save: null })
  stageCopy(SS, { rom: SOURCES[SS], save: null })
  const admin = await startFrame(frame)
  const games: { handle: string; gameName: string }[] = (await rest('GET', 'getAllGames')).json
  const first = (game: string): string | undefined => games.find((g) => g.gameName === game)?.handle
  expect([first('Pokemon HeartGold'), first('Pokemon SoulSilver')],
    `the backend's first HeartGold and SoulSilver files must be ${HG} and ${SS}, or the hunt would copy another ROM; not starting`).toEqual([HG, SS])
  step(`getAllGames: ${HG} is the first HeartGold and ${SS} the first SoulSilver; the hunt's copies are ${HG}1..${n}`)
  return { admin, n }
}

export async function readTrainer(copy: string, from: number): Promise<{ tid: number; sid: number } | null> {
  failOnCrash(from)
  const anchor = await readU32(ANCHOR).catch(() => 0)
  if (anchor < 0x02000000 || anchor >= 0x02400000) return null
  const raw = await readMemory(anchor + PREVIEW, 3 * MON_SIZE).catch(() => null)
  if (!raw || raw.length !== 3 * MON_SIZE) return null
  const mons = STARTERS.map((_, i) => decodeMon(raw.subarray(i * MON_SIZE, (i + 1) * MON_SIZE)))
  if (!mons.every((m, i) => m.checksumValid && m.species === STARTERS[i] && m.tid === mons[0].tid && m.sid === mons[0].sid)) return null
  if (!spids(from, copy).some((s) => s.pid === mons[0].pid)) return null
  step(`${copy}: trainer ${mons[0].tid} / ${mons[0].sid} from its starter previews (PIDs ${mons.map((m) => hex8(m.pid)).join(' / ')}) on position 0`)
  return { tid: mons[0].tid, sid: mons[0].sid }
}

const next = (s: number): number => (Math.imul(s, 0x41c64e6d) + 0x6073) >>> 0
export function starterSeed(tid: number, sid: number): { seed: number; pid: number } {
  for (let i = 0; i < 0x10000; i++) {
    const low = (0x5eed + i) & 0xffff
    for (let x = 0; x < 0x10000; x++) {
      const first = ((low << 16) | x) >>> 0
      const high = next(first) >>> 16
      if ((tid ^ sid ^ high ^ low) < 8) {
        const seed = Math.imul((first - 0x6073) >>> 0, 0xeeb9eb65) >>> 0
        step(`trainer ${tid} / ${sid}: seed ${hex8(seed)} gives PID ${hex8(((high << 16) | low) >>> 0)} (outputs 1 and 2, low half first)`)
        return { seed, pid: ((high << 16) | low) >>> 0 }
      }
    }
  }
  throw new Error(`no seed gives a shiny PID for trainer ${tid} / ${sid}`)
}

export function installStarterCheat(copy: string, seed: number): void {
  const file = path.join(cheatDir(), `${copy}.cht`)
  const text = ['21D15A8', seed.toString(16).toUpperCase(), 'N', 'ARM9 System Bus', '1', 'starter rng freeze', 'd', 'h', '0', 'None'].join('\t') + '\n'
  const line = ['file', file, createHash('sha256').update(text).digest('hex')]
  recordStaged(...line)
  cheatLines.push(line)
  fs.mkdirSync(cheatDir(), { recursive: true })
  fs.writeFileSync(file, text)
  fs.copyFileSync(file, path.join(runDir, path.basename(file)))
  step(`cheat written: ${file}, 0x021D15A8 frozen at ${hex8(seed)}; EmuHawk loads it disabled, armed by the hotkey`)
}

export async function armFreeze(copy: string, seed: number, from: number, n: number): Promise<void> {
  const lastUp = `Using http://127.0.0.1:${20000 + 2 * (n - 1)}/`
  const emulator = await until(`all ${n} EmuHawks up, the last one's "${lastUp}" logged and ${copy}'s game running (0x021D15A8 on position 0 answering, not 0)`, 5 * MINUTE, async () => {
    failOnCrash(from)
    const all = ownEmuHawks()
    const own = all.find((e) => e.rom === copy)
    return own && all.length === n && messagesSince(from, lastUp).length > 0 && (await readU32(RNG_STATE).catch(() => 0)) !== 0 ? own : null
  }, [500])
  const hotkey = sendCheatHotkey(emulator.pid)
  expect(hotkey.sent, `${copy}'s EmuHawk ${emulator.pid} was not the foreground window when the hotkey was sent; the foreground was ${hotkey.foreground}`).toBe(true)
  await expect.poll(() => readU32(RNG_STATE).catch(() => -1), {
    message: `the RNG freeze did not take on ${copy}: 0x021D15A8 does not read the seed ${hex8(seed)} after Toggle All Cheats`, timeout: 15_000, intervals: [250]
  }).toBe(seed)
  step(`${copy}: armed, 0x021D15A8 reads the seed ${hex8(seed)}`)
}

export async function shinyRead(copy: string, pid: number, from: number): Promise<{ species: number; name: string }> {
  const read = await until(`${copy}'s SPID lines with the frozen PID ${pid} (${hex8(pid)})`, 3 * MINUTE, () => {
    failOnCrash(from)
    return spids(from, copy).find((x) => x.pid === pid) ?? null
  }, [100])
  step(`${copy} read the shiny first as species ${read.species}, ${NAMES[read.species]}`)
  return { species: read.species, name: NAMES[read.species] }
}

export const shinyRows = (copy: string, pid: number): number[] => psql(config().pg, `SELECT "Species" FROM encounters WHERE "GameFileName" = '${copy}' ` +
  `AND "Milestone" = '1-1 Starters' AND "PID" = ${pid | 0} AND "IsShiny" ORDER BY "Species"`).map(Number)

export async function stoppedWithError(copy: string, from: number): Promise<void> {
  const text = `[ShinyStarter] ${copy} stopped with an error.`
  const entry = await until(text, 3 * MINUTE, () => {
    failOnCrash(from)
    return messagesSince(from, text)[0] ?? null
  }, [1000])
  const trace = (entry.Exception ?? '').split(/\r?\n/).slice(0, 3).map((l) => l.trim()).join(' / ')
  step(`logged: ${entry.Message} / ${trace}`)
  expect(/HttpRequestException|IOException/.test(entry.Exception ?? ''), `the exception on ${copy}'s error entry: ${trace}`).toBe(true)
}

export async function alertTitles(sinceIso: string, text: string): Promise<string[]> {
  const messages = (await discordGet(`channels/${config().channel}/messages?limit=50`)) as { timestamp: string; content?: string; embeds?: { title?: string }[] }[]
  const found = messages.filter((m) => Date.parse(m.timestamp) > Date.parse(sinceIso))
    .map((m) => m.embeds?.[0]?.title ?? m.content ?? '').filter((t) => t.includes(text))
  step(`Discord: ${found.length} messages since ${sinceIso} containing "${text}": ${JSON.stringify(found)}`)
  return found
}

export async function tearDown(frame: Frame): Promise<void> {
  if (!staged) {
    step('teardown: the run refused before staging; nothing of this run to remove')
    return
  }
  const left: string[] = []
  step('teardown: the dashboard, this run\'s EmuHawks and backend, then its files, hunt state, caught records, encounters and encounter_counts rows')
  if (frame.app) await frame.app.close().catch(() => undefined)
  for (const e of ownEmuHawks()) killTree(e.pid)
  if (frame.backend && frame.backend.exitCode === null) killTree(frame.backend.pid!)
  for (const e of ownEmuHawks()) killTree(e.pid)
  const own = await until('no EmuHawk of this run', MINUTE, () => (ownEmuHawks().length === 0 ? [] : null), [2000]).catch(() => ownEmuHawks())
  if (own.length > 0) {
    left.push(`EmuHawks ${JSON.stringify(own)} and every file: ${ownFiles().join(', ')}`)
  } else {
    for (const file of ownFiles()) {
      try {
        if (file.includes('.SaveRAM')) fs.copyFileSync(file, path.join(runDir, path.basename(file)))
        fs.rmSync(file)
      } catch (e) {
        left.push(`${file}: ${(e as Error).message}`)
      }
    }
    for (const line of cheatLines.splice(0).filter((l) => !fs.existsSync(l[1]))) dropStaged(...line)
    step('teardown: ROM copies, SaveRAM files and cheats removed (SaveRAM kept in the run folder)')
  }
  try {
    const states = mongo(`db.PhaseStates.deleteMany(${STATE}).deletedCount`)
    dropStaged(...STATE_LINE)
    const caught = mongo(`db.CaughtPokemon.deleteMany({ GameFileName: /^0-(HG|SS)-Starter/ }).deletedCount`)
    dropStaged(...CAUGHT_LINE)
    const [rows, counts] = psql(config().pg, `WITH d AS (DELETE ${OWN_ROWS} RETURNING 1), c AS (DELETE ${OWN_COUNTS} RETURNING 1) SELECT (SELECT count(*) FROM d), (SELECT count(*) FROM c)`)[0].split('|')
    dropStaged(...ROWS_LINE)
    step(`teardown: deleted ${states} PhaseStates, ${caught} CaughtPokemon, ${rows} encounters rows, ${counts} encounter_counts rows`)
  } catch (e) {
    left.push(`database cleanup: ${(e as Error).message}`)
  }
  if (left.length > 0) {
    step(`teardown: LEFT BEHIND, remove by hand: ${left.join('; ')}`)
    throw new Error(`teardown left behind: ${left.join('; ')}`)
  }
  step('teardown: nothing left behind')
}
