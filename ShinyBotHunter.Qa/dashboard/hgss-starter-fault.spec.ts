// hgss-starter-fault (#910): the HGSS starter hunt's failure path, on copies of its own 0-HG-Starter / 0-SS-Starter bases.
// Run: npx playwright test hgss-starter-fault (about 20 minutes at 8 DS emulators); every phase is written to steps.log.
import { spawnSync } from 'child_process'
import * as fs from 'fs'
import * as path from 'path'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { emuHawkRunning, killTree, readMemory, readU32, repoDir, runDir, shotAll, step, writeU8 } from './driver'
import { cancelHunt, followEmulator } from './dppt-starter'
import { decodeMon, MON_SIZE, rewritePid, shinyPidKeepingLow } from './egg-pid'
import { assertLocalStores, config, mongo, rest, stageCopy } from './milestones'
import { backendLog, MINUTE, psql, shutdown, startFrame, type Frame } from './static'

const HG = '0-HG-Starter'
const SS = '0-SS-Starter'
const SOURCES = { [HG]: 'HG-Route32.nds', [SS]: 'Pokemon SoulSilver.nds' }
const STATE = `{ Name: '1-1 Starters', Game: 0 }`
const SPID = /SPID: (\d+), PID: (\d+)\s*$/
const CRASH = /\[BotService\] Event 'HGSS Shiny Starter Hunt' crashed/
const STILL_RECORDED = /Shiny (\S+) found on (\S+), but the emulator failed while saving it; it is still recorded as found\./
const ANCHOR = 0x21d4158
const PREVIEW = 0x1bc00
const STARTERS = [152, 155, 158]
const OWN_ROM = /^(\d+)\|.*[\\/](0-(?:HG|SS)-Starter\d*)\.nds"(?:\s|$)/

const ours = (file: string): boolean => file.startsWith(HG) || file.startsWith(SS)
const saveRamDir = (): string => path.join(config().bizHawkDir, 'NDS', 'SaveRAM')
const ownFiles = (): string[] => [config().romDir, saveRamDir()]
  .flatMap((dir) => (fs.existsSync(dir) ? fs.readdirSync(dir).filter(ours).map((f) => path.join(dir, f)) : []))
const stateDoc = (): { State: number } | null => mongo(`db.PhaseStates.findOne(${STATE}, { _id: 0, State: 1 })`)
const caughtCount = (): number => mongo(`db.CaughtPokemon.countDocuments({ GameFileName: /^0-(HG|SS)-Starter/ })`)
const OWN_ROWS = `FROM encounters WHERE "GameFileName" LIKE '${HG}%' OR "GameFileName" LIKE '${SS}%'`
const rowCount = (): number => Number(psql(config().pg, `SELECT count(*) ${OWN_ROWS}`)[0])
const spidLines = (from: number): string[] => backendLog().slice(from).filter((l) => SPID.test(l))

function ownEmuHawks(): { pid: number; rom: string }[] {
  const script = `Get-CimInstance Win32_Process -Filter "Name='EmuHawk.exe'" | ForEach-Object { "$($_.ProcessId)|$($_.CommandLine)" }`
  const out = spawnSync('powershell', ['-NoProfile', '-EncodedCommand', Buffer.from(script, 'utf16le').toString('base64')], { encoding: 'utf8' }).stdout
  return out.split(/\r?\n/).flatMap((l) => {
    const m = OWN_ROM.exec(l.trim())
    return m ? [{ pid: Number(m[1]), rom: m[2] }] : []
  })
}

function dsEmulators(): number {
  const secrets = spawnSync('dotnet', ['user-secrets', 'list', '--project', path.join(repoDir, 'ShinyBotHunter')], { encoding: 'utf8' }).stdout
  const appsettings = fs.readFileSync(path.join(repoDir, 'ShinyBotHunter', 'appsettings.json'), 'utf8')
  const found = /^ApplicationSettings:MaxEmulators:DS = (\d+)\s*$/m.exec(secrets) ?? /"MaxEmulators"\s*:\s*\{[^}]*"DS"\s*:\s*(\d+)/.exec(appsettings)
  const n = Number(found?.[1])
  step(`MaxEmulators:DS = ${found?.[1] ?? 'not set'}: the hunt launches that many emulators per stage`)
  if (!(n >= 2)) throw new Error('ApplicationSettings:MaxEmulators:DS must be at least 2 (run 1 kills position 1); set it in the backend user secrets or appsettings.json')
  return n
}

async function until<T>(what: string, ms: number, check: () => T | null | Promise<T | null>, intervals = [250]): Promise<T> {
  let found: T | null = null
  step(`waiting up to ${ms / 1000} s: ${what}`)
  await expect.poll(async () => (found = await check()) !== null, { message: what, timeout: ms, intervals }).toBe(true)
  return found!
}

function failOnCrash(from: number): void {
  const crash = backendLog().slice(from).find((l) => CRASH.test(l))
  if (crash) throw new Error(`the hunt crashed: ${crash}`)
}

async function watch(what: string, ms: number, broken: () => string | null): Promise<void> {
  const end = Date.now() + ms
  const outcome = await until(`${ms / 1000} s with ${what}`, ms + 30_000, () => broken() ?? (Date.now() >= end ? 'held' : null), [1000])
  expect(outcome, `${ms / 1000} s with ${what}`).toBe('held')
  step(`held for ${ms / 1000} s: ${what}`)
}

function killOwn(rom: string): void {
  const match = ownEmuHawks().filter((e) => e.rom === rom)
  if (match.length !== 1) throw new Error(`${match.length} EmuHawks name ${rom}.nds, not 1; killing none`)
  killTree(match[0].pid)
  step(`killed EmuHawk ${match[0].pid}, the one running ${rom}.nds`)
}

async function startHunt(admin: Page): Promise<{ card: Locator; from: number }> {
  await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
  const form = admin.getByTestId('top-level-action-Shiny Starter Hunt')
  await form.locator('select:has(option[value="Pt"])').selectOption('HGSS')
  const from = backendLog().length
  await form.getByRole('button', { name: 'Start', exact: true }).click()
  const card = admin.getByTestId('emulator-card-0')
  await expect(card, 'no hunt card within 30 s of Start').toBeVisible({ timeout: 30_000 })
  step('Shiny Starter Hunt started with Game = HeartGold / SoulSilver')
  return { card, from }
}

async function freshPreviews(from: number): Promise<{ addr: number; raw: Buffer } | null> {
  failOnCrash(from)
  const anchor = await readU32(ANCHOR).catch(() => 0)
  if (anchor < 0x02000000 || anchor >= 0x02400000) return null
  const addr = anchor + PREVIEW
  const raw = await readMemory(addr, 3 * MON_SIZE).catch(() => null)
  if (!raw || raw.length !== 3 * MON_SIZE) return null
  const mons = STARTERS.map((_, i) => decodeMon(raw.subarray(i * MON_SIZE, (i + 1) * MON_SIZE)))
  if (!mons.every((m, i) => m.checksumValid && m.species === STARTERS[i])) return null
  const logged = spidLines(from).map((l) => Number(SPID.exec(l)![2]))
  return logged.includes(mons[2].pid) ? null : { addr: addr + 2 * MON_SIZE, raw: Buffer.from(raw.subarray(2 * MON_SIZE)) }
}

async function forceTotodile(from: number): Promise<{ oldPid: number; newPid: number }> {
  const { addr, raw } = await until('position 0 to show three fresh starter previews (152, 155, 158, valid checksums)', 5 * MINUTE, () => freshPreviews(from), [50])
  const mon = decodeMon(raw)
  const newPid = shinyPidKeepingLow(mon.pid, mon.tid, mon.sid)
  const rewritten = rewritePid(raw, newPid)
  const check = decodeMon(rewritten)
  expect([check.checksumValid, check.isShiny, check.species], 'the rewritten Totodile preview').toEqual([true, true, 158])
  const differing = [...rewritten.keys()].filter((i) => rewritten[i] !== raw[i])
  await Promise.all(differing.map((i) => writeU8(addr + i, rewritten[i])))
  const after = await readMemory(addr, MON_SIZE)
  step(`forced the Totodile preview on ${HG}1: PID ${mon.pid} -> ${newPid} (decimal, as the SPID line logs it), ${differing.length} bytes; ` +
    `read back ${after.equals(rewritten) ? 'as written' : `as ${after.toString('hex')}`}`)
  expect(after.equals(rewritten), 'the Totodile preview does not read back as written').toBe(true)
  return { oldPid: mon.pid, newPid }
}

const frame: Frame = { backend: null, app: null }
let stopFollowing = async (): Promise<void> => undefined
let mine = false

test.afterEach(async () => {
  await stopFollowing()
  if (mine) await cleanUp(frame)
  else step('teardown: the run refused before staging; nothing of this run to remove')
})

test('hgss-starter-fault: a killed emulator stops the whole HGSS starter hunt, and a find whose save is killed stays recorded', async () => {
  test.setTimeout(40 * MINUTE)
  const launched = new Set<number>()
  const seeOwn = (): { pid: number; rom: string }[] => {
    const own = ownEmuHawks()
    for (const e of own) launched.add(e.pid)
    return own
  }
  step('preconditions: local stores, no EmuHawk, no leftovers of an earlier run, the two source ROMs present')
  assertLocalStores()
  try {
    expect(emuHawkRunning(), 'an EmuHawk is already running; close every EmuHawk first').toBe(false)
    const answering = await rest('GET', 'getAllGames').then(() => true, () => false)
    expect(answering, 'something already answers on localhost:5000: a backend started before staging would list ROMs without this run\'s bases; stop it first').toBe(false)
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
    mine = true
    stageCopy(HG, { rom: SOURCES[HG], save: null })
    stageCopy(SS, { rom: SOURCES[SS], save: null })
    const admin = await startFrame(frame)
    const games: { handle: string; gameName: string }[] = (await rest('GET', 'getAllGames')).json
    const first = (game: string): string | undefined => games.find((g) => g.gameName === game)?.handle
    expect([first('Pokemon HeartGold'), first('Pokemon SoulSilver')],
      `the backend's first HeartGold and SoulSilver files must be ${HG} and ${SS}, or the hunt would copy another ROM; not starting`).toEqual([HG, SS])
    step(`getAllGames: ${HG} is the first HeartGold and ${SS} the first SoulSilver; the hunt's copies are ${HG}1..${n}`)
    stopFollowing = followEmulator()

    step(`stage 0: the hunt makes ${HG}1..${n} and a new save in each (about 6 minutes at 8)`)
    const { card, from } = await startHunt(admin)
    await until('PhaseStates State 1 (stage 0 done)', 12 * MINUTE, () => {
      failOnCrash(from)
      if (stateDoc()?.State === 1) return 1
      seeOwn()
      return null
    }, [5000])
    step(`stage 0 done: ${launched.size} EmuHawks ran on the copies`)
    expect(launched.size, 'EmuHawks launched in stage 0').toBe(n)
    for (let id = 1; id <= n; id++) {
      for (const file of [path.join(config().romDir, `${HG}${id}.nds`), path.join(saveRamDir(), `${HG}${id}.SaveRAM`)]) {
        expect(fs.existsSync(file), `stage 0 did not make ${file}`).toBe(true)
      }
    }
    await shotAll('01-stage0-done', { admin })

    step(`run 1: every emulator reads its starters, then ${HG}2 is killed before any find`)
    launched.clear()
    await until(`${n} EmuHawks on ${HG}1..${n} and ${3 * n} SPID lines`, 5 * MINUTE, () => {
      failOnCrash(from)
      const roms = new Set(seeOwn().map((e) => e.rom))
      const spids = spidLines(from).length
      return roms.size === n && spids >= 3 * n ? spids : null
    }, [2000])
    step(`stage 1 running: ${launched.size} EmuHawks`)
    const running = seeOwn()
    step(`own EmuHawks before the kill: ${JSON.stringify(running)}`)
    expect(running.length, `own EmuHawks found by command line before the first kill (the backend launches ${n})`).toBe(n)
    const run1 = backendLog().length
    killOwn(`${HG}2`)
    const crashAt = await until('the crash line', 2 * MINUTE, () => {
      const log = backendLog()
      const i = log.findIndex((l, k) => k >= run1 && CRASH.test(l))
      return i >= 0 && i + 5 < log.length ? i : null
    })
    const [crash, ...trace] = backendLog().slice(crashAt, crashAt + 6)
    step(`logged: ${crash.trim()} / ${trace.map((l) => l.trim()).join(' / ')}`)
    expect(trace.some((l) => l.includes('HttpRequestException')), 'an HttpRequestException within 5 lines of the crash line').toBe(true)
    await expect(card, 'the hunt card after the crash').toHaveCount(0, { timeout: 2 * MINUTE })
    await until('no EmuHawk of this run', 3 * MINUTE, () => (seeOwn().length === 0 ? true : null), [2000])
    const spidsAfterCrash = spidLines(from).length
    await watch('no EmuHawk of this run, no new SPID line and State still 1', MINUTE, () => {
      const own = seeOwn()
      if (own.length > 0) return `EmuHawk relaunched: ${JSON.stringify(own)}`
      if (spidLines(from).length !== spidsAfterCrash) return 'a new SPID line after the crash'
      const state = stateDoc()?.State
      return state === 1 ? null : `State is ${state}`
    })
    await shotAll('02-run1-stopped', { admin })

    step(`run 2: the hunt resumes stage 1; ${HG}1's Totodile preview is made shiny, and ${HG}1 is killed while it saves`)
    launched.clear()
    const run2 = await startHunt(admin)
    const forced = await forceTotodile(run2.from)
    const read = await until(`the SPID line for Totodile with PID ${forced.newPid} or ${forced.oldPid}`, 3 * MINUTE, () => {
      failOnCrash(run2.from)
      const pids = spidLines(run2.from).map((l) => SPID.exec(l)!).filter((m) => m[1] === '158').map((m) => Number(m[2]))
      return pids.includes(forced.newPid) ? 'forced' : pids.includes(forced.oldPid) ? 'original' : null
    }, [100])
    expect(read, `the bot read the original preview PID ${forced.oldPid}: the rewrite did not land before the read`).toBe('forced')
    killOwn(`${HG}1`)
    const recorded = STILL_RECORDED.exec(await until('the still-recorded line', 2 * MINUTE, () => {
      failOnCrash(run2.from)
      return backendLog().slice(run2.from).find((l) => STILL_RECORDED.test(l)) ?? null
    }))!
    step(`logged: ${recorded[0]}`)
    expect([recorded[1].toLowerCase(), recorded[2]], 'the still-recorded line').toEqual(['totodile', `${HG}1`])
    await until('PhaseStates State 3 with the find, before Cancel (the hunt then waits for its emulators and pauses 20 s)', 2 * MINUTE, () => {
      failOnCrash(run2.from)
      return stateDoc()?.State === 3 ? 3 : null
    }, [500])
    await cancelHunt(run2.card)
    await until('no EmuHawk of this run', 3 * MINUTE, () => (seeOwn().length === 0 ? true : null), [2000])
    step(`run 2 launched ${launched.size} EmuHawks`)
    await watch(`no EmuHawk of this run, no ${SS}1.nds and no crash`, MINUTE, () => {
      const own = seeOwn()
      if (own.length > 0) return `EmuHawk relaunched: ${JSON.stringify(own)}`
      if (fs.existsSync(path.join(config().romDir, `${SS}1.nds`))) return `stage 3 started: ${SS}1.nds exists`
      return backendLog().slice(run2.from).find((l) => CRASH.test(l)) ?? null
    })
    await shotAll('03-run2-stopped', { admin })

    step('run 2 records: the hunt state, the encounter row, and no caught record')
    step(`PhaseStates: ${JSON.stringify(mongo(`db.PhaseStates.findOne(${STATE}, { _id: 0, State: 1, PokemonData: 1 })`)).slice(0, 600)}`)
    const find = `{ ...${STATE}, State: 3, PokemonData: { $size: 1, $elemMatch: { 'PokemonData.PID': ${forced.newPid}, 'PokemonData.Species': 158, GameId: '1', Game: '${HG}' } } }`
    expect(mongo(`db.PhaseStates.countDocuments(${find})`), 'the hunt state holds State 3 and the one find').toBe(1)
    // The encounters PID column is a signed 32-bit integer.
    step(`${HG}1's Totodile rows: ${JSON.stringify(psql(config().pg, `SELECT "PID","IsShiny","Milestone" FROM encounters WHERE "GameFileName" = '${HG}1' AND "Species" = 158`))}`)
    await expect.poll(() => Number(psql(config().pg, `SELECT count(*) FROM encounters WHERE "GameFileName" = '${HG}1' AND "Milestone" = '1-1 Starters' ` +
      `AND "PID" = ${forced.newPid | 0} AND "Species" = 158 AND "IsShiny"`)[0]), { message: 'the shiny Totodile encounters row', timeout: MINUTE, intervals: [2000] }).toBe(1)
    expect(caughtCount(), 'a CaughtPokemon record: the save was not killed in time, so FlushSave ran').toBe(0)
    step('the find is in PhaseStates and encounters, and not in CaughtPokemon')
    await stopFollowing()
    await shutdown(frame, admin)
  } catch (e) {
    step(`FAILED: ${(e as Error).message.split('\n')[0]}`)
    throw e
  }
})

async function cleanUp(frame: Frame): Promise<void> {
  const left: string[] = []
  step('teardown: the dashboard, this run\'s EmuHawks and backend, then its files, hunt state, caught records and encounters rows')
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
    step('teardown: ROM copies and SaveRAM files removed (SaveRAM kept in the run folder)')
  }
  try {
    const states = mongo(`db.PhaseStates.deleteMany(${STATE}).deletedCount`)
    const caught = mongo(`db.CaughtPokemon.deleteMany({ GameFileName: /^0-(HG|SS)-Starter/ }).deletedCount`)
    const rows = psql(config().pg, `WITH d AS (DELETE ${OWN_ROWS} RETURNING 1) SELECT count(*) FROM d`)[0]
    step(`teardown: deleted ${states} PhaseStates, ${caught} CaughtPokemon, ${rows} encounters rows`)
  } catch (e) {
    left.push(`database cleanup: ${(e as Error).message}`)
  }
  if (left.length > 0) {
    step(`teardown: LEFT BEHIND, remove by hand: ${left.join('; ')}`)
    throw new Error(`teardown left behind: ${left.join('; ')}`)
  }
  step('teardown: nothing left behind')
}
