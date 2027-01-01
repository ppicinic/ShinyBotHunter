// The pieces the milestone and hunt-plan scenarios share (docs/specs/hunt-plans-and-milestone-builder.md and
// milestone-builder-rework.md, QA; #525, #621): the local-stores guard, the throwaway ROM copies, the per-run clock config,
// the HGSS launch and the Wild Encounter and Plan forms, the RAM set-up (clock, Repel, the lead's level and HP, a taught
// move), the saved milestones and plans this run makes and the existing ones it changes, the REST and Mongo calls, the log
// lines and their wait, the window reads in Electron's main, the hunt's card video and the milestone messages. Every
// scenario of those features calls them, so they live here once. Every RAM call runs with the bot idle or Waiting, one
// awaited request at a time; nothing touches ApiHawk while the bot hunts.
import { spawnSync } from 'child_process'
import { createHash } from 'crypto'
import * as fs from 'fs'
import * as path from 'path'
import { expect, type ElectronApplication, type Locator, type Page } from '@playwright/test'
import {
  backendLines, backendLog, closeOwnEmuHawks, dashboardState, dropStaged, emuHawkRunning, killTree, mongo, readMemory, readU32, recordStaged, repoDir, rest, runDir, runMacro, settings,
  sha256, settle, sleep,
  startEmulatorRecorder, step, stopRecorder, SUBSCRIPTIONS, toS16, waitForLine, windowByTitle, type Json, type Res
} from './driver'
import { crypt, decodeMon, MON_SIZE, rewritePid } from './egg-pid'
import { encounterRows, Y_ADDR, type Row } from './headbutt'
import { localStoreHosts } from './local-stores'
import { RUN_FROM } from './rs-wild'
import { CLEARING, DISCORD_READY, discordMessages, HEAL_TRIP, writeLogged } from './rs-training'
import { crashLine, MINUTE, readTile, saveOf, slotAddr, type Frame } from './static'

export { CLEARING, HEAL_TRIP, RUN_FROM, saveOf }
export { shutdown, startFrame, type Frame } from './static'

export const WILD = 'Wild Encounter'
const ADMIN_TITLE = 'Pokemon Dashboard — Admin'
const MAIN_CHECKOUT = path.dirname(spawnSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { cwd: repoDir, encoding: 'utf8' }).stdout.trim())
const QA_SAVES = path.join(MAIN_CHECKOUT, '..', 'shinybothunterqasaves')
// The read-only production export of 2026-11-24, copied here by the orchestrator (20 phases, extended JSON); never committed.
export const PHASES_FIXTURE = path.join(QA_SAVES, 'mongo', 'production-phases.json')

// --- what this run made, for the teardown. Not locked: one scenario runs per worker process, on the one test thread. ---
const made = {
  local: false,
  staged: [] as string[],
  // Every handle stageCopy made, kept after unstage: only their follows-the-hunt cards are removed by game file.
  throwaway: new Set<string>(),
  plans: [] as { game: Game; name: string }[],
  // Saved milestones this run made, deleted by game and name; and the fields keepExisting saved of ones it did not make.
  milestones: [] as { game: Game; name: string }[],
  kept: [] as { game: Game; name: string; fields: Record<string, unknown> }[],
  subscriptions: [] as Subscription[],
  phaseIds: [] as string[],
  caught: [] as string[],
  clock: null as { config: string; aside: string; asideSha: string | null } | null,
  lines: [] as string[][],
  // The card window's video, saved by cardWindow once the dashboard closes; awaited by the teardown.
  cardVideo: null as Promise<void> | null
}

// --- the guard and the settings -----------------------------------------------------------------------------------

// settings() plus the two folders, read once: each read lists the user secrets. Values are never logged.
let cached: (ReturnType<typeof settings> & { romDir: string; bizHawkDir: string }) | null = null
export function config(): NonNullable<typeof cached> {
  if (cached) return cached
  const secrets = spawnSync('dotnet', ['user-secrets', 'list', '--project', path.join(repoDir, 'ShinyBotHunter')], { encoding: 'utf8' }).stdout
  const appsettings = fs.readFileSync(path.join(repoDir, 'ShinyBotHunter', 'appsettings.json'), 'utf8')
  // As settings() reads its keys: the user secrets first, then appsettings.json.
  const value = (key: string): string => {
    const secret = secrets.split(/\r?\n/).find((l) => l.startsWith(`ApplicationSettings:${key} = `))
    if (secret) return secret.slice(`ApplicationSettings:${key} = `.length).trim()
    const json = appsettings.match(new RegExp(`"${key}"\\s*:\\s*"([^"]+)"`))
    if (!json) throw new Error(`no ${key} in the backend user secrets or appsettings.json`)
    return json[1]
  }
  cached = { ...settings(), romDir: value('ROMBaseDirectory'), bizHawkDir: value('BizHawkBaseDirectory') }
  return cached
}

/** qa-automation NFR-4: fails unless the backend's Mongo and Postgres are on this PC (192.168.1.4 is production). Call it first. */
export function assertLocalStores(): void {
  const hosts = localStoreHosts()
  made.local = true
  step(`stores are local: ${JSON.stringify(hosts)}`)
}

function requireLocal(): void {
  if (!made.local) throw new Error('assertLocalStores() was not called before the first write')
}

function record(...fields: string[]): void {
  recordStaged(...fields)
  made.lines.push(fields)
}
function drop(...lead: string[]): void {
  for (const line of made.lines.filter((l) => lead.every((f, i) => l[i] === f))) {
    dropStaged(...line)
    made.lines.splice(made.lines.indexOf(line), 1)
  }
}
const textSha = (text: string): string => createHash('sha256').update(text).digest('hex')
const planText = (game: Game, name: string): string => `Plans ${JSON.stringify({ Game: game === 'HGSS' ? 0 : 1, Name: name })}`
const milestoneText = (game: Game, name: string): string => `PhaseInfos ${JSON.stringify({ GameName: game, Name: name })}`
const keptText = ({ game, name, fields }: { game: Game; name: string; fields: Record<string, unknown> }): string =>
  `${milestoneText(game, name)} back to ${JSON.stringify(fields)}, unsetting any of ${Object.keys(fields).join(', ')} not listed`
const caughtText = (filter: string): string => `CaughtPokemon ${filter}`
const phaseText = (id: string): string => `PhaseInfos {"_id":BinData(4,"${id}")}`
const subscriptionText = (s: Subscription): string =>
  [s.game, s.phase, s.gameName, s.followsHunt ? '(follows the hunt)' : null].filter((v) => v).join(' ')

// --- staging: a throwaway ROM copy per scenario, made before the backend starts (RomInfoService scans at start-up) --------

/**
 * Copies `<ROMBaseDirectory><rom>` to `<ROMBaseDirectory><handle>.<ext>` and the pristine `<save>` (`hgss.qa-route32` is
 * `../shinybothunterqasaves/hgss/qa-route32.SaveRAM`) over the handle's SaveRAM and `.bak`; `save: null` leaves the handle
 * no SaveRAM (a title-screen launch). Fails while EmuHawk runs, or if the copy already exists (a leftover to delete by hand).
 */
export function stageCopy(handle: string, { rom, save }: { rom: string; save: string | null }): void {
  requireLocal()
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  const { romDir } = config()
  const copy = path.join(romDir, handle + path.extname(rom))
  if (fs.existsSync(copy)) throw new Error(`${copy} already exists: a leftover of an earlier run? Delete it by hand`)
  made.staged.push(copy)
  made.throwaway.add(handle)
  if (save === null) {
    for (const file of [saveOf(handle), saveOf(handle) + '.bak']) fs.rmSync(file, { force: true })
    step(`${handle}: no SaveRAM`)
  } else {
    const pristine = path.join(QA_SAVES, ...save.split('.', 2)) + '.SaveRAM'
    expect(fs.existsSync(pristine), `missing ${pristine}`).toBe(true)
    for (const file of [saveOf(handle), saveOf(handle) + '.bak']) record('file', file, sha256(pristine))
    fs.copyFileSync(pristine, saveOf(handle))
    fs.copyFileSync(pristine, saveOf(handle) + '.bak')
    step(`${handle}: ${save} installed: SaveRAM sha256 ${sha256(saveOf(handle))}, .bak sha256 ${sha256(saveOf(handle) + '.bak')}`)
  }
  record('file', copy, sha256(path.join(romDir, rom)))
  fs.copyFileSync(path.join(romDir, rom), copy)
  step(`${handle}: ${rom} copied to ${copy}`)
}

/** Once EmuHawk has exited: keeps the end-state SaveRAM and .bak in the run folder, then deletes the copy, SaveRAM and .bak. */
export function unstage(handle: string): void {
  expect(emuHawkRunning(), `unstage ${handle}: EmuHawk is still running`).toBe(false)
  for (const file of [saveOf(handle), saveOf(handle) + '.bak']) {
    if (fs.existsSync(file)) {
      fs.copyFileSync(file, path.join(runDir, path.basename(file)))
      fs.rmSync(file)
    }
    drop('file', file)
  }
  const copy = made.staged.find((c) => path.parse(c).name === handle)!
  fs.rmSync(copy, { force: true })
  drop('file', copy)
  made.staged.splice(made.staged.indexOf(copy), 1)
  step(`${handle}: unstaged (end-state SaveRAM kept in the run folder)`)
}

// --- the clock: a Sound On launch reads <BizHawk>config_sound_on.ini (BizHawkApiHawkLauncher), so that file carries it ---

/**
 * Writes `<BizHawkBaseDirectory>config_sound_on.ini` from the QA install's config.ini, which is only read (its sound stays off).
 * A clock replaces `UseRealTime` and `InitialTime` in the NDS+NDSSyncSettings section, each exactly once (QA_CLOCK_START
 * overrides it). `cheatKey` puts Toggle All Cheats on F24, lets background keys in and empties every other hotkey, NDS and GBA binding.
 * An existing file is moved aside to `.qa-aside` and put back by removeClockConfig; a `.qa-aside` left by an earlier run, or
 * an existing file with a fixed clock or that F24 (this helper's own, left by a killed run), refuses the start.
 */
export function clockConfig(initialTime: string | null, cheatKey = false): void {
  requireLocal()
  const dir = config().bizHawkDir
  const target = path.join(dir, 'config_sound_on.ini')
  const aside = target + '.qa-aside'
  if (fs.existsSync(aside)) throw new Error(`${aside} is left from an earlier run: put it back as ${target} by hand, then run again`)
  const section = (text: string): [number, number] => {
    const from = text.indexOf('NDS+NDSSyncSettings')
    return [from, text.indexOf('}', from)]
  }
  let text = fs.readFileSync(path.join(dir, 'config.ini'), 'utf8')
  const changes: string[] = []
  if (initialTime !== null) {
    const time = process.env.QA_CLOCK_START ?? initialTime
    const [from, to] = section(text)
    expect(from, 'config.ini has no NDS+NDSSyncSettings section').toBeGreaterThan(-1)
    let body = text.slice(from, to)
    for (const [pattern, replacement] of [[/"InitialTime": "[^"]*"/g, `"InitialTime": "${time}"`], [/"UseRealTime": true/g, '"UseRealTime": false']] as const) {
      expect(body.match(pattern)?.length ?? 0, `config.ini's NDS sync settings: ${pattern} not found exactly once`).toBe(1)
      body = body.replace(pattern, replacement)
    }
    text = text.slice(0, from) + body + text.slice(to)
    changes.push(`InitialTime ${time}${process.env.QA_CLOCK_START ? ' (QA_CLOCK_START)' : ''}`)
  }
  if (cheatKey) {
    text = withCheatKey(text)
    changes.push('Toggle All Cheats on F24, no other hotkey, NDS or GBA binding')
  }
  let asideSha: string | null = null
  if (fs.existsSync(target)) {
    const existing = fs.readFileSync(target, 'utf8')
    const [at, end] = section(existing)
    if (at !== -1 && existing.slice(at, end).includes('"UseRealTime": false')) {
      throw new Error(`${target} has a fixed clock ("UseRealTime": false): a leftover of a killed run? Delete it by hand`)
    }
    if (existing.includes('"Toggle All Cheats": "F24"')) {
      throw new Error(`${target} has Toggle All Cheats on F24: a leftover of a killed run? Delete it by hand`)
    }
    asideSha = sha256(target)
    record('replaced', target, textSha(text), aside, asideSha)
    fs.renameSync(target, aside)
    step(`the existing ${target} moved aside (sha256 ${asideSha})`)
  } else {
    record('file', target, textSha(text))
  }
  made.clock = { config: target, aside, asideSha }
  fs.writeFileSync(target, text)
  step(`${target} written with ${changes.join('; ')}`)
}

function withCheatKey(text: string): string {
  const c = JSON.parse(text)
  c.AcceptBackgroundInput = true
  c.AcceptBackgroundInputControllerOnly = false
  for (const name of Object.keys(c.HotkeyBindings)) c.HotkeyBindings[name] = ''
  c.HotkeyBindings['Toggle All Cheats'] = 'F24'
  for (const controller of ['NDS Controller', 'GBA Controller']) {
    for (const bindings of [c.AllTrollers[controller], c.AllTrollersAutoFire[controller]]) {
      for (const button of Object.keys(bindings)) bindings[button] = ''
    }
    for (const axis of Object.values<Json>(c.AllTrollersAnalog[controller])) {
      axis.Value = axis.ButtonBindPositive = axis.ButtonBindNegative = ''
    }
  }
  return JSON.stringify(c, null, 2)
}

/** Deletes this run's config_sound_on.ini and puts a moved-aside one back, checked byte for byte by its sha256. */
export function removeClockConfig(): void {
  if (!made.clock) return
  const { config: target, aside, asideSha } = made.clock
  fs.rmSync(target, { force: true })
  if (asideSha !== null) {
    fs.renameSync(aside, target)
    expect(sha256(target), `${target} restored with other bytes`).toBe(asideSha)
  }
  drop(asideSha === null ? 'file' : 'replaced', target)
  made.clock = null
  step(`config_sound_on.ini ${asideSha === null ? 'deleted' : 'restored'}`)
}

// --- the frame -------------------------------------------------------------------------------------------------

/** QA_HGSS_VARIANT, one of the spec's own values; the first is the default. */
export function variant<T extends string>(allowed: readonly T[]): T {
  const value = process.env.QA_HGSS_VARIANT ?? allowed[0]
  if (!allowed.includes(value as T)) throw new Error(`QA_HGSS_VARIANT must be one of ${allowed.join(', ')}, not ${value}`)
  return value as T
}

const positions = async (): Promise<string[]> => Object.keys((await rest('GET', 'bot/getDashboardState')).json)

/**
 * Launch Bot + Continue on the handle (Launch Bot alone with `continue: false`, the title screen), with Sound On ticked
 * when `clock` is set (clockConfig first). Returns the new bot's card once the launch request has returned and, after a
 * Continue, the overworld has faded in. For position 0 it then starts the recorder and reads and logs the live clock once.
 */
export async function launchHgss(admin: Page, handle: string, { clock = false, continue: cont = true }: { clock?: boolean; continue?: boolean } = {}): Promise<Locator> {
  const before = await positions()
  const launch = admin.getByTestId(`top-level-action-${cont ? 'Launch Bot + Continue' : 'Launch Bot'}`)
  await launch.locator('select').selectOption(handle)
  if (clock) {
    // A controlled checkbox that keeps its value while Bot Control stays open (a second launch finds it ticked): click only
    // when unticked, then wait for React's re-render to show it checked.
    const sound = launch.locator('input[type="checkbox"]')
    if (!(await sound.isChecked())) await sound.click()
    await expect(sound).toBeChecked()
  }
  await launch.getByRole('button', { name: 'Start', exact: true }).click()
  // The form's button reads "Starting..." until the launch request, which waits for the free field, returns.
  await expect(launch.getByRole('button', { name: 'Start', exact: true })).toBeVisible({ timeout: 5 * MINUTE })
  const pos = (await positions()).find((p) => !before.includes(p))
  expect(pos, `${handle}: no new bot position after the launch`).toBeDefined()
  const card = admin.getByTestId(`emulator-card-${pos}`)
  await expect(cont ? card.getByRole('button', { name: WILD, exact: true }) : card).toBeVisible({ timeout: 5 * MINUTE })
  if (pos !== '0') {
    step(`${handle} launched at position ${pos} (no recorder or RAM read: ApiHawk's ports are position 0's)`)
    return card
  }
  startEmulatorRecorder('emulator')
  // The position reads -1 until the overworld has faded in.
  if (cont) await expect.poll(async () => toS16(await readU32(Y_ADDR)), { timeout: MINUTE, intervals: [500] }).toBeGreaterThan(0)
  step(`${handle} launched at position 0: ${JSON.stringify(cont ? await readTile() : 'title screen')}, clock ${JSON.stringify(await readClock())}`)
  return card
}

export type WildForm = {
  phase: string; target?: 'PhaseTarget' | 'ShinyTarget' | 'NoTarget'; mode?: 'Run' | 'Spin' | 'Headbutt' | 'FishOldRod' | 'FishGoodRod' | 'FishSuperRod'
  xRange?: number; yRange?: number; train?: { type: 'Standard' | 'Switch'; targetLevel: number }; catchShinies?: boolean
}

const choose = async (field: Locator, value: string): Promise<void> => {
  await expect(field.locator(`option[value="${value}"]`), `${value} is not offered`).toBeAttached({ timeout: 30_000 })
  await field.selectOption(value)
}

export async function tickCatchShinies(card: Locator): Promise<void> {
  const box = card.getByTestId('param-CatchShinies').locator('input')
  await expect(box, 'the auto-catch box is unticked at first').not.toBeChecked()
  await box.click()
  await expect(box).toBeChecked()
}

/** Clicks the form's Run; returns its ISO time once the action's button is gone, or throws the card's red refusal. */
async function run(card: Locator, action: Locator, what: string): Promise<string> {
  const runStart = new Date().toISOString()
  await card.getByRole('button', { name: 'Run', exact: true }).click()
  const refusal = card.locator('div[class~="bg-red-900/20"]')
  await expect.poll(async () => (await action.count()) === 0 || (await refusal.count()) > 0, { timeout: 30_000 }).toBe(true)
  if ((await refusal.count()) > 0) throw new Error(`the Run was refused: "${(await refusal.innerText()).trim()}"`)
  step(`${what} started at ${runStart}`)
  return runStart
}

/**
 * The card's Wild Encounter form through its `param-*` test ids: the saved milestone by its name; the target (PhaseTarget
 * by default), the mode (Run by default), the ranges, the training and the auto-catch box. Returns the Run click's ISO time; a refusal in the
 * card's red box throws `the Run was refused: "<the server's sentence>"`.
 */
export async function startWild(card: Locator, form: WildForm): Promise<string> {
  await card.page().getByRole('button', { name: 'Bot Control', exact: true }).click()
  const picker = card.getByRole('button', { name: WILD, exact: true })
  await picker.click()
  // The milestone picker's one select.
  await choose(card.getByTestId('param-PhaseName').locator('select').last(), form.phase)
  await card.getByTestId('param-TargetType').locator('select').selectOption(form.target ?? 'PhaseTarget')
  await card.getByTestId('param-EncounterType').locator('select').selectOption(form.mode ?? 'Run')
  if (form.xRange !== undefined) await card.getByTestId('param-xRange').locator('input').fill(String(form.xRange))
  if (form.yRange !== undefined) await card.getByTestId('param-yRange').locator('input').fill(String(form.yRange))
  if (form.train) {
    await card.getByTestId('param-TrainType').locator('select').selectOption(form.train.type)
    await card.getByTestId('param-TargetLevel').locator('input').fill(String(form.train.targetLevel))
  }
  if (form.catchShinies) await tickCatchShinies(card)
  return run(card, picker, `${WILD} ${JSON.stringify(form)}`)
}

/** The card's "Plan" action: the saved plan in `param-HuntPlan`'s select, then Run; returns and throws as startWild. */
export async function startPlan(card: Locator, name: string): Promise<string> {
  await card.page().getByRole('button', { name: 'Bot Control', exact: true }).click()
  const picker = card.getByRole('button', { name: 'Plan', exact: true })
  await picker.click()
  await choose(card.getByTestId('param-HuntPlan').locator('select'), name)
  return run(card, picker, `Plan ${name}`)
}

export async function cancelOnce(card: Locator): Promise<void> {
  await card.page().getByRole('button', { name: 'Bot Control', exact: true }).click()
  await card.getByRole('button', { name: 'Cancel', exact: true }).click()
  await card.getByRole('button', { name: 'Yes', exact: true }).click()
}

/** One Cancel for an idle or finished bot: the card goes, the recorder stops and no EmuHawk runs. */
export async function cancelBot(card: Locator): Promise<void> {
  await cancelOnce(card)
  await expect(card).toHaveCount(0, { timeout: MINUTE })
  await stopRecorder()
  await expect.poll(emuHawkRunning, { timeout: MINUTE }).toBe(false)
  step('bot cancelled; no EmuHawk running')
}

/** A running event: the first Cancel ends it and leaves the bot idle, then `between` runs, then cancelBot. */
export async function cancelEventAndBot(card: Locator, between?: () => Promise<void>): Promise<void> {
  await cancelOnce(card)
  await expect(card.getByRole('button', { name: WILD, exact: true })).toBeVisible({ timeout: MINUTE })
  step('event cancelled')
  if (between) await between()
  await cancelBot(card)
}

/** For the teardown: up to two cancels through card 0 while it shows Cancel; a missing window, card or button ends it. */
async function cancelLeftovers(app: ElectronApplication): Promise<void> {
  for (let attempt = 1; attempt <= 2; attempt++) {
    try {
      const admin = await windowByTitle(app, ADMIN_TITLE, 5000)
      const card = admin.getByTestId('emulator-card-0')
      await admin.getByRole('button', { name: 'Bot Control', exact: true }).click({ timeout: 5000 })
      const cancel = card.getByRole('button', { name: 'Cancel', exact: true })
      if (!(await cancel.isVisible())) return
      await cancel.click({ timeout: 5000 })
      await card.getByRole('button', { name: 'Yes', exact: true }).click({ timeout: 5000 })
      await expect.poll(async () => (await card.count()) === 0 || (await card.getByRole('button', { name: WILD, exact: true }).isVisible()),
        { timeout: MINUTE }).toBe(true)
      step(`teardown: cancel ${attempt} sent through the card`)
    } catch (e) {
      step(`teardown: cancel ${attempt} not made: ${(e as Error).message.split('\n')[0]}`)
      return
    }
  }
}

/** Asks EmuHawk to close (CloseMainWindow, which flushes SaveRAM), never kills it, and waits 60 s for it to exit. */
async function closeEmuHawk(): Promise<void> {
  closeOwnEmuHawks()
  const deadline = Date.now() + MINUTE
  while (emuHawkRunning() && Date.now() < deadline) await sleep(1000)
  step(`EmuHawk asked to close: ${emuHawkRunning() ? 'still running after 60 s' : 'exited'}`)
}

/**
 * The finally, on every outcome. Up to two cancels through the card, the recorder and the dashboard closed, the card's
 * video saved, EmuHawk asked to close, then the scenario's own `cleanup` (a cheat file, say). Once EmuHawk has exited: the
 * backend's tree killed, every staged copy unstaged and the clock config removed. Then, after the backend (it caches the
 * milestones and writes the subscriptions), all this run put in Mongo and subscriptions.json is removed and the fields
 * keepExisting saved are put back. If EmuHawk still runs after 60 s, the backend, EmuHawk, the copies and the clock config are
 * left (EmuHawk writes its config on close). Every part is tried; the failures are thrown together at the end.
 */
export async function teardown(frame: Frame, cleanup?: () => Promise<void> | void): Promise<void> {
  const failures: string[] = []
  const attempt = async (what: string, part: () => Promise<void> | void): Promise<void> => {
    try {
      await part()
    } catch (e) {
      failures.push(`${what}: ${(e as Error).message}`)
      step(`teardown: ${what} failed: ${(e as Error).message}`)
    }
  }
  if (frame.app) await cancelLeftovers(frame.app)
  await stopRecorder()
  if (frame.app) await frame.app.close().catch(() => undefined)
  if (made.cardVideo) {
    await attempt('the card video', async () => {
      await made.cardVideo
      step('card videos saved')
    })
    made.cardVideo = null
  }
  if (emuHawkRunning()) await closeEmuHawk()
  if (cleanup) await attempt('the scenario cleanup', cleanup)
  if (emuHawkRunning()) {
    step(`EmuHawk still running after 60 s; the backend, EmuHawk, ${made.staged.join(', ') || 'no copies'} and the clock config left alone`)
  } else {
    if (frame.backend && frame.backend.exitCode === null) killTree(frame.backend.pid!)
    for (const copy of [...made.staged]) await attempt(`unstage ${copy}`, () => unstage(path.parse(copy).name))
    await attempt('the clock config', removeClockConfig)
  }
  if (made.plans.length > 0) {
    await attempt('the plans', () => {
      for (const { game, name } of made.plans) {
        mongo(`db.Plans.deleteMany({ Game: ${game === 'HGSS' ? 0 : 1}, Name: ${JSON.stringify(name)} }).deletedCount`)
        drop('named', 'mongo', planText(game, name))
      }
      step(`teardown: plans deleted: ${made.plans.map((p) => p.name).join(', ')}`)
      made.plans = []
    })
  }
  if (made.kept.length > 0) {
    await attempt('the existing milestones', () => {
      for (const kept of made.kept) {
        const { game, name, fields } = kept
        // A field the document did not have is unset again, so it reads as it did.
        const set = Object.fromEntries(Object.entries(fields).filter(([, v]) => v !== undefined))
        const unset = Object.fromEntries(Object.keys(fields).filter((k) => fields[k] === undefined).map((k) => [k, '']))
        const update = { ...(Object.keys(set).length > 0 ? { $set: set } : {}), ...(Object.keys(unset).length > 0 ? { $unset: unset } : {}) }
        mongo(`db.PhaseInfos.updateOne({ GameName: ${JSON.stringify(game)}, Name: ${JSON.stringify(name)} }, ${JSON.stringify(update)}).matchedCount`)
        drop('named', 'mongo', keptText(kept))
      }
      step(`teardown: existing milestones put back: ${JSON.stringify(made.kept)}`)
      made.kept = []
    })
  }
  if (made.milestones.length > 0) {
    await attempt('the milestones', () => {
      for (const { game, name } of made.milestones) {
        mongo(`db.PhaseInfos.deleteMany({ GameName: ${JSON.stringify(game)}, Name: ${JSON.stringify(name)} }).deletedCount`)
        drop('named', 'mongo', milestoneText(game, name))
      }
      step(`teardown: milestones deleted: ${made.milestones.map((m) => m.name).join(', ')}`)
      made.milestones = []
    })
  }
  if (made.subscriptions.length > 0) {
    await attempt('the subscriptions', () => {
      if (!fs.existsSync(SUBSCRIPTIONS)) {
        step(`teardown: warning: no subscriptions.json; subscriptions ${JSON.stringify(made.subscriptions)} not removed`)
        return
      }
      const saved: { gamePhases: { game: Game; phase: string; gameFileName: string | null; followsHunt: boolean }[] } = JSON.parse(fs.readFileSync(SUBSCRIPTIONS, 'utf8'))
      const removed: Subscription[] = []
      for (const s of made.subscriptions) {
        // A follows-the-hunt card is moved by the hunt, so it is matched by its game file whatever milestone it holds now,
        // as unsubscribe does; only on this run's throwaway copies, so no other card is ever removed.
        if (s.followsHunt && !made.throwaway.has(s.gameName!)) {
          step(`teardown: warning: follows-the-hunt card of ${s.gameName} not removed: not a copy this run staged`)
          continue
        }
        const before = saved.gamePhases.length
        saved.gamePhases = saved.gamePhases.filter((p) => !(s.followsHunt
          ? p.followsHunt && p.game === s.game && p.gameFileName === s.gameName
          : !p.followsHunt && p.game === s.game && p.phase === s.phase && (p.gameFileName ?? null) === (s.gameName ?? null)))
        if (saved.gamePhases.length === before) step(`teardown: warning: subscription ${JSON.stringify(s)} not found in subscriptions.json`)
        removed.push(s)
      }
      // The whole object goes back, so the recent count is kept.
      fs.writeFileSync(SUBSCRIPTIONS, JSON.stringify(saved, null, 2))
      for (const s of removed) drop('named', 'subscriptions.json', subscriptionText(s))
      step(`teardown: subscriptions removed: ${JSON.stringify(made.subscriptions)}`)
      made.subscriptions = []
    })
  }
  if (made.phaseIds.length > 0) await attempt('the imported phases', () => removePhases([...made.phaseIds]))
  if (made.caught.length > 0) {
    await attempt('the seeded caught records', () => {
      for (const filter of made.caught) {
        const deleted = mongo(`db.CaughtPokemon.deleteMany(${filter}).deletedCount`)
        drop('named', 'mongo', caughtText(filter))
        step(`teardown: ${deleted} seeded caught records deleted`)
      }
      made.caught = []
    })
  }
  if (failures.length > 0) throw new Error(`teardown: ${failures.join('; ')}`)
}

// --- RAM, HGSS: only with the bot idle (after the launch, before Run) or Waiting -------------------------------------

const ANCHOR_ADDR = 0x21d4158
const LIVE_CLOCK = 0x021d1058
// RoamerSaveData.repelSteps: the roamer section + 0x65, save data [[anchor] + 0x0C] + 0x6919 (research R4).
const REPEL_OFFSET = 0x6919
// The party extension (battle stats), encrypted with the PID as seed: level at + 4, current HP at + 6 (Gen4PokemonParser).
const EXTENSION = 0x88
const BLOCK_B = 32

/** Fails unless the bot at position 0 is idle or Waiting: no scenario reads or writes the emulator while the bot hunts. */
async function idle(what: string): Promise<void> {
  const state = (await dashboardState())?.eventState
  if (!['None', 'NotStarted', 'Waiting', 'Complete'].includes(state)) throw new Error(`${what} while the bot hunts (eventState ${state})`)
}

export type Clock = { year: number; month: number; day: number; weekday: number; hour: number; minute: number; second: number }
/** The live clock, seven u32 at 0x021D1058 (research R1): weekday 0 is Sunday, hour 0 to 23. */
export async function readClock(): Promise<Clock> {
  await idle('readClock')
  const b = await readMemory(LIVE_CLOCK, 28)
  const [year, month, day, weekday, hour, minute, second] = [0, 1, 2, 3, 4, 5, 6].map((i) => b.readUInt32LE(4 * i))
  return { year, month, day, weekday, hour, minute, second }
}

// The save data moves across a soft reset (research R3), so the address is read again on every call.
const repelAddr = async (): Promise<number> => (await readU32((await readU32(ANCHOR_ADDR)) + 0x0c)) + REPEL_OFFSET

export async function readRepel(): Promise<number> {
  await idle('readRepel')
  const value = (await readMemory(await repelAddr(), 1))[0]
  step(`Repel steps read ${value}`)
  return value
}

/** The Repel counter (u8) written, logged with its address and old and new bytes, and read back. */
export async function writeRepel(steps: number): Promise<void> {
  await idle('writeRepel')
  await writeLogged(`Repel steps ${steps}`, await repelAddr(), Buffer.from([steps]))
}

async function validRecord(slot: number, addr: number): Promise<Buffer> {
  let raw: Buffer = Buffer.alloc(0)
  await expect.poll(async () => decodeMon((raw = await readMemory(addr, MON_SIZE))).checksumValid,
    { message: `slot ${slot} passes its checksum before the write (the game decrypts a record in place while it uses it)`, timeout: 5_000, intervals: [100] }).toBe(true)
    .catch((e: unknown) => {
      step(`slot ${slot} fails its checksum for 5 s: flags word bytes ${raw.subarray(FLAGS, FLAGS + 2).toString('hex')}, record ${raw.toString('hex')}`)
      throw e
    })
  return raw
}

const extensionOf = (raw: Buffer): Buffer => crypt(raw.subarray(EXTENSION, MON_SIZE), raw.readUInt32LE(0))

/** The level and current HP in the party extension of slot `slot` (1-based, the lead by default): re-encrypted, only the differing bytes written, decoded back. */
export async function writeLeadExtension({ hp, level }: { hp?: number; level?: number }, slot = 1): Promise<void> {
  await idle('writeLeadExtension')
  const addr = await slotAddr(slot - 1)
  const raw = await validRecord(slot, addr)
  const ext = extensionOf(raw)
  step(`slot ${slot} before: level ${ext[4]}, HP ${ext.readUInt16LE(6)}/${ext.readUInt16LE(8)}`)
  if (level !== undefined) ext[4] = level
  if (hp !== undefined) ext.writeUInt16LE(hp, 6)
  const out = Buffer.from(raw)
  crypt(ext, raw.readUInt32LE(0)).copy(out, EXTENSION)
  await writeLogged(`slot ${slot} extension ${JSON.stringify({ hp, level })}`, addr, out)
  const after = extensionOf(await readMemory(addr, MON_SIZE))
  if (level !== undefined) expect(after[4], `slot ${slot}'s level after the write`).toBe(level)
  if (hp !== undefined) expect(after.readUInt16LE(6), `slot ${slot}'s HP after the write`).toBe(hp)
}

// Blocks A to D in that order, decrypted: under a PID whose shuffle is 0 the stored order is ABCD, so rewritePid to such a
// PID and one crypt with the checksum as seed give them.
const flatPid = (pid: number): number => (pid & ~0x3e000) >>> 0
const plainOf = (raw: Buffer): { flat: Buffer; plain: Buffer } => {
  const flat = rewritePid(raw, flatPid(raw.readUInt32LE(0)))
  return { flat, plain: crypt(flat.subarray(0x08, EXTENSION), flat.readUInt16LE(6)) }
}

// The record's flags word (+ 4, outside the encryption): bit 2 is set by the game when a record fails its checksum.
const FLAGS = 4

/**
 * Party slot `slot` (1-based) knows `move` with `pp` in move slot `index` (0-based): block B re-encoded with a new checksum.
 * The new checksum re-encrypts all four blocks, about 130 bytes, and ApiHawk writes one byte a frame: a game read of the
 * half-written record (the lead is read within the 2 s) fails its checksum and sets the flags word's bit 2, a bad egg
 * (measured on HG-Route32, #525). So the checksum and blocks are written first, then the flags word as it was before, and
 * read again 3 s later, unchanged.
 */
export async function teachMove(slot: number, index: number, move: number, pp: number): Promise<void> {
  await idle('teachMove')
  const addr = await slotAddr(slot - 1)
  const raw = await validRecord(slot, addr)
  const { flat, plain } = plainOf(raw)
  step(`slot ${slot} move ${index}: ${plain.readUInt16LE(BLOCK_B + 2 * index)} PP ${plain[BLOCK_B + 8 + index]} -> ${move} PP ${pp}`)
  plain.writeUInt16LE(move, BLOCK_B + 2 * index)
  plain[BLOCK_B + 8 + index] = pp
  // Encrypted again under the old checksum, so rewritePid back to the PID reads the changed blocks and sums them anew.
  crypt(plain, flat.readUInt16LE(6)).copy(flat, 0x08)
  const record = rewritePid(flat, raw.readUInt32LE(0))
  await writeLogged(`slot ${slot} move ${index} = ${move}`, addr + FLAGS + 2, record.subarray(FLAGS + 2))
  await writeLogged(`slot ${slot} flags word back`, addr + FLAGS, raw.subarray(FLAGS, FLAGS + 2))
  await settle(3000, 'stability check: the game does not overwrite the write')
  const after = await readMemory(addr, MON_SIZE)
  expect(after.equals(record), `slot ${slot} changed by the game within 3 s of the write: ${after.toString('hex')}`).toBe(true)
  expect(decodeMon(after).checksumValid, `slot ${slot} fails its checksum after the write`).toBe(true)
  const read = plainOf(after).plain
  expect([read.readUInt16LE(BLOCK_B + 2 * index), read[BLOCK_B + 8 + index]], `slot ${slot}'s move ${index} after the write`).toEqual([move, pp])
}

// --- REST: each call logged with its status and the start of its body ---------------------------------------------

export type Game = 'HGSS' | 'RS' | 'DP' | 'Pt'
export type Preset = 'None' | 'LivingDex' | 'FemaleForms' | 'VersionExclusives'
export type Version = 'HeartGold' | 'SoulSilver' | 'Ruby' | 'Sapphire'
export type Weekday = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday'
// A saved milestone's row as updatePhaseInfo takes it (PhasePokemonInfo); the server fills the name, species and form code.
export type MilestoneRow = { name: string; speciesId: number; amount: number; formCode: string; requireSpecificForm: boolean; hidden?: boolean; gender?: 1 | 2 }
// A plan step's body is the one Bot Control posts to bot/startAction (NewEventArguments: EventName, PhaseName, ...).
export type PlanStep = { times: ('Morning' | 'Day' | 'Night')[]; weekdays: Weekday[]; arguments: Record<string, unknown> }
export type Plan = { name: string; rules: PlanStep[]; default: Record<string, unknown>; endWhenComplete: boolean }
export type Subscription = { game: Game; phase: string; gameName?: string | null; followsHunt?: boolean }

const q = encodeURIComponent

/** "New from game data": the location's rows at the preset's amounts, for one version or both. Stores nothing. */
export const seed = (game: Game, location: string, preset: Preset, version?: Version): Promise<Res> =>
  rest('GET', `milestones/${game}/locations/${q(location)}/seed?preset=${preset}${version ? `&version=${version}` : ''}`)

/**
 * A seed's rows without an HGSS two-look species' Male and Female rows and without Living dex's hidden rows at 0 for the
 * evolutions the place does not have: one row a species met there (Unown one a letter), which the fixtures are written against.
 */
export const anyFormRows = <R extends MilestoneRow & { hasFemaleForm: boolean }>(rows: R[]): R[] =>
  rows.filter((r) => !(r.hasFemaleForm && r.requireSpecificForm) && !(r.hidden && r.amount === 0))

/**
 * Records a saved milestone as this run's, for the teardown to delete; fails at once if a milestone of that game and name
 * exists that this run did not make, so the owner's milestone is never overwritten or deleted. For one a scenario saves
 * through the editor, before its Save.
 */
export function claimMilestone(game: Game, name: string): void {
  if (made.milestones.some((m) => m.game === game && m.name === name)) return
  const count = mongo(`db.PhaseInfos.countDocuments({ GameName: ${JSON.stringify(game)}, Name: ${JSON.stringify(name)} })`)
  if (count !== 0) throw new Error(`a ${game} milestone named "${name}" exists and this run did not make it; rename the fixture or delete it by hand`)
  record('named', 'mongo', milestoneText(game, name))
  made.milestones.push({ game, name })
  step(`milestone ${game} "${name}" claimed for this run`)
}

/**
 * Saves a milestone through updatePhaseInfo, claimed first. Without `pokemon` its rows are the location's seed at `preset`
 * (Living dex by default), for both versions, any-form rows only (anyFormRows).
 */
export async function putMilestone({ game, name, location, gameFiles, archived, pokemon, preset = 'LivingDex', evolutionsCover = false }: {
  game: Game; name: string; location: string | null; gameFiles: string[]; archived: boolean; pokemon?: MilestoneRow[]; preset?: Preset; evolutionsCover?: boolean
}): Promise<Res> {
  claimMilestone(game, name)
  let rows = pokemon
  if (!rows) {
    const seeded = await seed(game, location!, preset)
    expect(seeded.status, `the seed of ${location} at ${preset}`).toBe(200)
    rows = anyFormRows(seeded.json.rows).map(({ name: n, speciesId, amount, formCode, requireSpecificForm }) => ({ name: n, speciesId, amount, formCode, requireSpecificForm }))
  }
  return rest('POST', `updatePhaseInfo/${game}/${q(name)}`, { gameName: game, name, pokemon: rows, isStatic: false, location, gameFiles, archived, evolutionsCover })
}

/**
 * For a milestone this run did not make and will change (attach, detach, ticks, archive, anchor): saves its `Location`,
 * `GameFiles`, `Archived`, `Anchor` and `Trees` as stored, for the teardown to put back (a field the document lacked is unset again).
 */
export function keepExisting(game: Game, name: string): void {
  const doc = milestoneDoc(game, name)
  if (doc === null) throw new Error(`keepExisting: no ${game} milestone named "${name}"`)
  const fields = { Location: doc.Location, GameFiles: doc.GameFiles, Archived: doc.Archived, Anchor: doc.Anchor, Trees: doc.Trees }
  record('named', 'mongo', keptText({ game, name, fields }))
  made.kept.push({ game, name, fields })
  step(`milestone ${game} "${name}" kept: ${JSON.stringify(fields)}`)
}

/** The card's GET phaseinfo: the rows, `location` (its rows' version marks, times and shares), `live`, `timeOfDay`. */
export const phaseInfo = (game: Game, name: string, handle?: string): Promise<Res> =>
  rest('GET', `phaseinfo/${game}/${q(name)}${handle ? `/${q(handle)}` : ''}`)
export const attach = (game: Game, name: string, location: string): Promise<Res> => rest('PUT', `milestones/${game}/${q(name)}/location/${q(location)}`)
export const detach = (game: Game, name: string): Promise<Res> => rest('DELETE', `milestones/${game}/${q(name)}/location`)

/** PUT plans/{game}/{name}; fails at once on a plan of that name this run did not make, which is never overwritten. */
export async function putPlan(game: Game, plan: Plan): Promise<Res> {
  const { name } = plan
  if (!made.plans.some((p) => p.game === game && p.name === name)) {
    const existing = await rest('GET', `plans/${game}/${q(name)}`)
    if (existing.status !== 404) throw new Error(`a ${game} plan named "${name}" exists and this run did not make it; rename the fixture or delete it by hand`)
    record('named', 'mongo', planText(game, name))
    made.plans.push({ game, name })
  }
  // The body is the whole Plan record, as the dashboard's Save sends it: without Name (non-nullable) MVC answers 400 before the action.
  return rest('PUT', `plans/${game}/${q(name)}`, { game, ...plan })
}
export async function deletePlan(game: Game, name: string): Promise<Res> {
  const res = await rest('DELETE', `plans/${game}/${q(name)}`)
  if (res.status === 204) {
    made.plans = made.plans.filter((p) => !(p.game === game && p.name === name))
    drop('named', 'mongo', planText(game, name))
  }
  return res
}
export async function renamePlan(game: Game, name: string, to: string): Promise<Res> {
  record('named', 'mongo', planText(game, to))
  const res = await rest('POST', `plans/${game}/${q(name)}/rename?to=${q(to)}`)
  if (res.status === 204) made.plans = made.plans.map((p) => (p.game === game && p.name === name ? { game, name: to } : p))
  drop('named', 'mongo', planText(game, res.status === 204 ? name : to))
  return res
}
/** Set anchor here: the bot's tile and facing become the milestone's anchor, for every game file (E-3); a Spin with no range. */
export const setAnchorHere = (pos: number, milestone: string, xRange: number, yRange: number, game: Game = 'HGSS'): Promise<Res> =>
  rest('PUT', `milestones/${game}/${q(milestone)}/anchor?pos=${pos}&encounterType=${xRange > 0 || yRange > 0 ? 'Run' : 'Spin'}&xRange=${xRange}&yRange=${yRange}`)
export const clearAnchor = (game: Game, milestone: string): Promise<Res> => rest('DELETE', `milestones/${game}/${q(milestone)}/anchor`)
/** GET bot/milestones/{pos}: the picker's milestones for the bot's file. */
export const picker = (pos: number): Promise<Res> => rest('GET', `bot/milestones/${pos}`)
export async function subscribe(sub: Subscription): Promise<Res> {
  record('named', 'subscriptions.json', subscriptionText(sub))
  made.subscriptions.push(sub)
  return rest('POST', 'subcribeGamePhase', sub)
}
export async function unsubscribe(sub: Subscription): Promise<Res> {
  const res = await rest('POST', 'unsubcribeGamePhase', sub)
  made.subscriptions = made.subscriptions.filter((s) => JSON.stringify(s) !== JSON.stringify(sub))
  if (res.status < 300) drop('named', 'subscriptions.json', subscriptionText(sub))
  return res
}
/** POST bot/startAction/{pos}, for the refusal Starts: `args` as NewEventArguments (EventName, PhaseName, HuntPlan, ...). */
export const startAction = (pos: number, args: Record<string, unknown>): Promise<Res> => rest('POST', `bot/startAction/${pos}`, args)

// --- Mongo through mongosh, on the asserted local URI -----------------------------------------------------------

/** The saved milestone's PhaseInfos document without its _id (Pokemon, Location, GameFiles, Archived, ...), or null. */
export function milestoneDoc(game: Game, name: string): Json {
  const doc = mongo(`db.PhaseInfos.findOne({ GameName: ${JSON.stringify(game)}, Name: ${JSON.stringify(name)} }, { _id: 0 })`)
  step(`PhaseInfos ${game} "${name}": ${JSON.stringify(doc).slice(0, 300)}`)
  return doc
}

/**
 * Inserts the export's documents (extended JSON) whose game and name the QA PhaseInfos lacks, before the backend starts (it
 * reads phases once at start-up). Returns their ids (the UUIDs' base64), which the teardown removes if removePhases does not.
 */
export function importPhases(file: string): string[] {
  const absent = `EJSON.parse(require('fs').readFileSync(${JSON.stringify(file)}, 'utf8')).filter((d) => db.PhaseInfos.countDocuments({ GameName: d.GameName, Name: d.Name }) === 0)`
  const toAdd: { $binary: { base64: string } }[] = mongo(`${absent}.map((d) => d._id)`)
  for (const id of toAdd) record('named', 'mongo', phaseText(id.$binary.base64))
  const added: { $binary: { base64: string } }[] = mongo(`${absent}.map((d) => db.PhaseInfos.insertOne(d).insertedId)`)
  const ids = added.map((id) => id.$binary.base64)
  made.phaseIds.push(...ids)
  step(`phases imported from ${file}: ${ids.length}`)
  return ids
}

export function removePhases(ids: string[]): void {
  const deleted = mongo(`db.PhaseInfos.deleteMany({ _id: { $in: ${JSON.stringify(ids)}.map((b) => BinData(4, b)) } }).deletedCount`)
  made.phaseIds = made.phaseIds.filter((id) => !ids.includes(id))
  step(`phases removed: ${deleted} of ${ids.length}`)
  expect(deleted, 'phases removed').toBe(ids.length)
  for (const id of ids) drop('named', 'mongo', phaseText(id))
}

type SeededCatch = { species: number; name: string; formCode: string; gender: 1 | 2 } & ({ n: number } | { pid: number })
// Before the backend starts: it reads the caught records once. The TID makes any PID shiny, and is 0 for n's PID of n * 0x10001; n's low byte must agree with the gender.
export function seedCaught(game: Game, file: string, milestone: string, catches: SeededCatch[]): void {
  requireLocal()
  const pidOf = (c: SeededCatch): number => ('pid' in c ? c.pid : c.n * 0x10001)
  const long = (pid: number): string => `NumberLong('${pid}')`
  const filter = `{ GameFileName: ${JSON.stringify(file)}, 'Pokemon.PID': { $in: [${catches.map((c) => long(pidOf(c))).join(', ')}] } }`
  record('named', 'mongo', caughtText(filter))
  made.caught.push(filter)
  const left = mongo(`db.CaughtPokemon.deleteMany(${filter}).deletedCount`)
  const docs = catches.map((c) =>
    `{ _id: UUID(), Pokemon: { PID: ${long(pidOf(c))}, Species: ${c.species}, Gender: ${c.gender}, FormCode: ${JSON.stringify(c.formCode)}, Name: ${JSON.stringify(c.name)}, ` +
    `TID: ${(pidOf(c) >>> 16) ^ (pidOf(c) & 0xffff)}, SID: 0 }, Game: ${{ HGSS: 0, RS: 1, DP: 2, Pt: 3 }[game]}, Phase: ${JSON.stringify(milestone)}, GameFileName: ${JSON.stringify(file)} }`)
  mongo(`db.CaughtPokemon.insertMany([${docs.join(', ')}]).acknowledged`)
  step(`caught records seeded for ${file} (${left} left by an earlier run deleted): ${JSON.stringify(catches)}`)
}

// --- Postgres -------------------------------------------------------------------------------------------------

/** The milestone's encounters rows on the file since `sinceIso`, oldest first (headbutt.ts encounterRows). */
export const rowsFor = (handle: string, milestone: string, sinceIso: string): Row[] => encounterRows(config().pg, handle, milestone, sinceIso)

// --- log lines the asserts rest on (code at 13a752c); the comment names where each is written ---------------------

// HgssPlanEvent: the step the clock picks (a milestone's name, or Wait) at Start, after each step's hunt ends, when a Wait begins
// and when a Wait's poll picks a step; and the Wait parked when the clock has not moved.
export const PLAN_PICK = /\[Plan\] (.+?): (\w+) (\d+)h picks (.+?)\s*$/
export const PLAN_STALE = /\[Plan\] (.+?): the in-game clock stayed at (\w+) (\d+)h for (\d+) minutes; waiting for Resume\./
// BotService, at Start with an anchor (FR-23): `set on this milestone`, `chosen for this file` (a headbutt tree, E-11) or
// `generated` at the end.
export const ANCHOR_HUNT = /\[BotService\] (.+?): hunting from the anchor map (\d+) \((\d+), (\d+)\), (.*) \((set on this milestone|chosen for this file|generated)\)\s*$/
// OrchestratorEvent at Init: where the hunt starts, after any walk to the anchor.
export const START_TILE = /\[Orchestrator\] Start tile captured: map=(\d+) \((-?\d+),(-?\d+)\) facing=(\w+)/
// BotService, a headbutt milestone's trainer ID (B1h).
export const TRAINER_ID = /\[BotService\] Trainer ID (\d+) \(visible (\d+)\), (.*)$/
// OrchestratorEvent, no route to the anchor (B2a).
export const NO_PATH = /\[Orchestrator\] (.+?): no path to the anchor \((\d+), (\d+)\)\./
// RunEncounterEvent: the Repel message closed (HGSS Run and navigator; then RS), and the close that failed.
export const REPEL_CLOSED = /\[Repel\] Repel's effect wore off: closed with (\d+) A, confirmed by (.*)$/
export const RS_REPEL_CLOSED = /\[Run\] REPEL's effect wore off: closed with (\d+) A, confirmed by lock 0 \((.*)\)\s*$/
export const REPEL_NOT_CLOSED = /\[Run\] The Repel message did not close\./
// HgssNavigatorEvent: the message on a walk, a warp wait, the nurse.
export const NAV_REPEL = /\[Navigator\] Repel message seen: (.*)$/
// The first group is every destination id, joined by "/" (WaitForWarpAsync).
export const WARP = /\[Navigator\] Warp to map (\d+(?:\/\d+)*): on map (\d+), (.*)$/
export const HEALING = /\[Navigator\] Healing with/
// DiscordBotService with no login, and OrchestratorEvent.TellAsync's failed send (FR-34a).
export const DROPPED = /Discord is not logged in; dropping message: (.*)$/
export const NOT_SENT = /\[Orchestrator\] The milestone message was not sent: (.*)$/

/**
 * Polls backend.log every 250 ms until `pattern` has matched `n` lines; returns the n-th and the wall time it was first
 * seen (backend.log has no timestamps; a row's Timestamp is compared with it). Fails at once on a crash, a
 * stale-timeout that is not a park, or position 0 Waiting with the line not logged, unless `waiting` says the park is expected.
 */
export async function seen(pattern: RegExp, n: number, ms: number, { waiting = false }: { waiting?: boolean } = {}): Promise<{ line: string; at: number }> {
  const line = await waitForLine(pattern, n, ms, {
    failOn: async (log) => {
      const crashed = crashLine(log)
      if (crashed) throw new Error(`the event crashed: ${crashed}`)
      // The log is read again after the state, since a line is written before the park it explains.
      if (!waiting && (await dashboardState())?.eventState === 'Waiting' && backendLines(pattern).length < n) {
        throw new Error(`the bot is Waiting with ${backendLines(pattern).length} of ${n} lines matching ${pattern}; last lines:\n${log.slice(-10).join('\n')}`)
      }
    }
  })
  return { line, at: Date.now() }
}

// The touch on Run the bot's flee makes. The field position reads (0, 0) in a battle; a failed escape brings the menu back.
export async function fleeWhileParked(): Promise<void> {
  for (let attempt = 1; attempt <= 12; attempt++) {
    expect((await dashboardState())?.eventState, 'the bot is not parked while the scenario flees').toBe('Waiting')
    await runMacro('S.125.175.3')
    const deadline = Date.now() + 10_000
    while (Date.now() < deadline) {
      if (toS16(await readU32(Y_ADDR)) > 0) {
        step(`fled the parked battle with touch ${attempt}`)
        return
      }
      await sleep(250)
    }
    step(`touch ${attempt} on Run: still in the battle after 10 s (a failed escape, or the touch not taken)`)
  }
  throw new Error('the parked battle did not end after 12 touches on Run')
}

// --- windows, from Electron's main ----------------------------------------------------------------------------

export type WindowInfo = { id: number; handle: string; bounds: { x: number; y: number; width: number; height: number }; title: string }
/** The BrowserWindow titled `title`: its id, getNativeWindowHandle() as hex, bounds and title. */
export async function windowInfo(app: ElectronApplication, title: string): Promise<WindowInfo> {
  const info = await app.evaluate(({ BrowserWindow }, t) => {
    const w = BrowserWindow.getAllWindows().find((x) => x.getTitle() === t)
    if (!w) throw new Error(`no window titled "${t}"`)
    return { id: w.id, handle: '0x' + w.getNativeWindowHandle().readBigUInt64LE(0).toString(16), bounds: w.getBounds(), title: w.getTitle() }
  }, title)
  step(`window ${JSON.stringify(info)}`)
  return info
}

/**
 * The counts card window titled `title` (`HGSS — <milestone> (<handle>)` for a fixed card, `HGSS — <handle>` for one that
 * follows the hunt), once open; its video is saved as `file` (`card.webm` by default) in the run folder when the dashboard
 * closes, for compose-run-video.ps1. A second card in a run takes another file name.
 */
export async function cardWindow(app: ElectronApplication, title: string, file = 'card.webm'): Promise<Page> {
  const page = await windowByTitle(app, title, MINUTE)
  const video = page.video()
  expect(video, `no video for the card window "${title}"`).not.toBeNull()
  const saving = video!.saveAs(path.join(runDir, file))
  // Handled here so a failure before the teardown awaits it is not an unhandled rejection; the teardown still sees it.
  saving.catch(() => undefined)
  if (made.cardVideo) {
    const all = Promise.all([made.cardVideo, saving]).then(() => undefined)
    all.catch(() => undefined)
    made.cardVideo = all
  } else {
    made.cardVideo = saving
  }
  step(`card window "${title}" open; its video is saved as ${file} when the dashboard closes`)
  return page
}

// Admin's bounds before cover; set by cover, cleared by uncover, on the one test thread.
let adminBounds: WindowInfo['bounds'] | null = null

/** Puts the Admin window over the window titled `title`, always on top. */
export async function cover(app: ElectronApplication, title: string): Promise<void> {
  adminBounds = await app.evaluate(({ BrowserWindow }, t) => {
    const all = BrowserWindow.getAllWindows()
    const target = all.find((x) => x.getTitle() === t.title)
    const admin = all.find((x) => x.getTitle() === t.admin)
    if (!target || !admin) throw new Error(`no window titled "${target ? t.admin : t.title}"`)
    const before = admin.getBounds()
    admin.setBounds(target.getBounds())
    admin.setAlwaysOnTop(true)
    admin.moveTop()
    return before
  }, { title, admin: ADMIN_TITLE })
  step(`Admin covers "${title}" (Admin was at ${JSON.stringify(adminBounds)})`)
}

/** Admin back where cover found it, no longer on top. */
export async function uncover(app: ElectronApplication): Promise<void> {
  await app.evaluate(({ BrowserWindow }, t) => {
    const admin = BrowserWindow.getAllWindows().find((x) => x.getTitle() === t.admin)!
    admin.setAlwaysOnTop(false)
    admin.setBounds(t.bounds)
  }, { admin: ADMIN_TITLE, bounds: adminBounds! })
  adminBounds = null
  step('Admin uncovered')
}

export async function atNarrowWidth(app: ElectronApplication, admin: Page, check: () => Promise<void>): Promise<void> {
  const win = await app.browserWindow(admin)
  const bounds = await win.evaluate((w) => {
    const before = w.getBounds()
    w.setBounds({ ...before, width: 520 })
    return before
  })
  try {
    await expect.poll(() => admin.evaluate(() => window.innerWidth), { message: 'the Admin window at its smallest width' }).toBeLessThanOrEqual(520)
    await check()
  } finally {
    await win.evaluate((w, before) => w.setBounds(before), bounds)
  }
}

/** Saves the window's webContents.capturePage() as `png` in the run folder; true when the image has more than one colour. */
export async function capture(app: ElectronApplication, title: string, png: string): Promise<boolean> {
  const shot = await app.evaluate(async ({ BrowserWindow }, t) => {
    const w = BrowserWindow.getAllWindows().find((x) => x.getTitle() === t)
    if (!w) throw new Error(`no window titled "${t}"`)
    const image = await w.webContents.capturePage()
    const bitmap = image.toBitmap()
    let colours = false
    for (let i = 4; i < bitmap.length && !colours; i += 4) colours = bitmap.readUInt32LE(i) !== bitmap.readUInt32LE(0)
    return { png: image.toPNG().toString('base64'), colours }
  }, title)
  fs.writeFileSync(path.join(runDir, png), Buffer.from(shot.png, 'base64'))
  step(`captured "${title}" as ${png}: ${shot.colours ? 'more than one colour' : 'one colour'}`)
  return shot.colours
}

// --- the milestone messages (FR-34a) ------------------------------------------------------------------------------

/**
 * The milestone messages since the Start: with the backend logged into Discord, the shiny log channel's messages that
 * contain `is complete on` (Discord's REST API with the user-secret token, never logged; the backend logs no line for a
 * sent message); not logged in, the `dropping message:` lines that do. A `The milestone message was not sent:` line fails.
 */
export async function milestoneMessages(sinceIso: string): Promise<string[]> {
  const log = backendLog()
  const notSent = log.find((l) => NOT_SENT.test(l))
  if (notSent) throw new Error(`a milestone message was not sent: ${notSent}`)
  if (log.some((l) => DISCORD_READY.test(l))) return discordMessages(sinceIso, 'is complete on')
  const dropped = log.flatMap((l) => DROPPED.exec(l)?.[1] ?? []).filter((m) => m.includes('is complete on'))
  step(`Discord not logged in: ${dropped.length} dropped milestone messages: ${JSON.stringify(dropped)}`)
  return dropped
}
