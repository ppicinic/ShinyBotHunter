// The pieces the Diamond, Pearl and Platinum starter hunt scenarios share (docs/specs/dppt-starter-hunt.md, QA; #783): the
// constants from the backend's DPPt tables and shipped data, the [StarterHunt] lines and their wait, the staging of a copy
// with the spike's save and its Mongo mark, the leftover check and the teardown's cleanup, the Shiny Starter Hunt form, the
// emulator recorder that follows EmuHawk, the read-only RAM reads (party, tile, screen) and the forced Method 1 shiny.
// rs-starter uses the form, the lines, the leftover check and the cleanup too. Every RAM read goes through position 0's
// ApiHawk port (20001), the first emulator a hunt launches.
import * as fs from 'fs'
import * as path from 'path'
import { expect, type Locator, type Page } from '@playwright/test'
import { emuHawkRunning, readMemory, readU32, runDir, startEmulatorRecorder, step, stopRecorder, writeU8 } from './driver'
import { decodeMon, MON_SIZE, rewritePid } from './egg-pid'
import { config, mongo, putMilestone, stageCopy } from './milestones'
import { backendLog, CRASHED, hex8, MINUTE, psql, saveOf, sha256 } from './static'

const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))

// --- constants ------------------------------------------------------------------------------------------------

export type Flavor = 'DP' | 'Pt'
export type Starter = 'Turtwig' | 'Chimchar' | 'Piplup'
export const STARTERS: readonly Starter[] = ['Turtwig', 'Chimchar', 'Piplup']
// The species ids, as Data/DP|Pt/static-encounters.json and Phases/DP|Pt/*.json give them.
export const SPECIES: Record<Starter, number> = { Turtwig: 387, Chimchar: 390, Piplup: 393 }

// DpptPointerService.Dp and .Pt (ShinyBotHunter/Games/Dppt/DpptPointerService.cs).
const POINTERS: Record<Flavor, {
  anchor: number; partySize: number; partySlots: number; mapAndTile: number; fieldSystem: number; mapRunning: number
  battleOverlay: number; starterChoiceOverlay: number
}> = {
  DP: {
    anchor: 0x02106fac, partySize: 0xd2a8, partySlots: 0xd2ac, mapAndTile: 0xe44c, fieldSystem: 0x021c5a08, mapRunning: 0x64,
    battleOverlay: 11, starterChoiceOverlay: 64
  },
  Pt: {
    anchor: 0x02101d2c, partySize: 0xd090, partySlots: 0xd094, mapAndTile: 0xe274, fieldSystem: 0x021c07dc, mapRunning: 0x68,
    battleOverlay: 16, starterChoiceOverlay: 78
  }
}

export type Tile = { map: number; x: number; y: number }
// Data/DP/static-encounters.json and Data/Pt/static-encounters.json: the three starters share one anchor per game.
export const ANCHORS: Record<Flavor, Tile> = { DP: { map: 334, x: 81, y: 845 }, Pt: { map: 342, x: 113, y: 854 } }
// Phases/DP/*.json and Phases/Pt/*.json: the shipped milestones' names.
export const SHIPPED: Record<Flavor, Record<Starter, string>> = {
  DP: { Turtwig: 'Lake Verity - Turtwig', Chimchar: 'Lake Verity - Chimchar', Piplup: 'Lake Verity - Piplup' },
  Pt: { Turtwig: 'Route 201 - Turtwig', Chimchar: 'Route 201 - Chimchar', Piplup: 'Route 201 - Piplup' }
}
// GameFlavor's values (ShinyBotHunter/Macro/GameFlavor.cs), as PhaseStates stores Game.
const GAME_NUMBER: Record<'RS' | Flavor, number> = { RS: 1, DP: 2, Pt: 3 }
// The staged saves (the plan's step 1, done by the orchestrator) and their sha256.
const SAVE_SHA: Record<string, string> = {
  'dppt.d-lakefront': '574d6217ef3e980e2a5b5d0408519eb8e56ef92cfd978ad68d7818315adaf6f3',
  'dppt.pt-briefcase': '65f0b47e7ef9d84082fe8d2ded89b136e2474c1ef2c8669e1a48957438401e2c'
}

/** QA_DPPT_VARIANT, one of the scenario's own values; the first is the default. */
export function dpptVariant<T extends string>(allowed: readonly T[]): T {
  const value = process.env.QA_DPPT_VARIANT ?? allowed[0]
  if (!allowed.includes(value as T)) throw new Error(`QA_DPPT_VARIANT must be one of ${allowed.join(', ')}, not ${value}`)
  return value as T
}

// --- the log: each pattern matches one Console.WriteLine as merged at fb022b3 (file and line in the PR) -------------------

// MultiStarterHuntEvent.cs:148, at each wave.
export const HUNTING = /\[StarterHunt\] Hunting (\w+) on (\d+) emulator\(s\) of (.+), copies \[(.*)\]\.\s*$/
// DpptStarterHuntSteps.cs:147, at the battle menu (FR-23). F1 under the backend's culture, so a comma is read as a point.
export const TIMES = /\[StarterHunt\] (\S+): (\w+) anchor ([\d.,]+) s, given ([\d.,]+) s, out ([\d.,]+) s after the continue\.\s*$/
// StarterHuntEvent.cs:182, after the read (LogLegalityForEveryEncounter is on in both settings files). Three spaces after OK.
export const LEGALITY = /\[StarterHunt\] legality OK {3}(.+) (\S+) \(([MF-])\) PID ([0-9A-F]{8})( SHINY)?\s*$/
// DpptStarterHuntSteps.cs:100, a missed continue: counted, not a failure.
export const MISSED = /\[StarterHunt\] (\S+): the continue missed the anchor tile \((\d+), (\d+), (\d+)\); the game stayed (.*)\. Soft reset (\d+) of (\d+)\.\s*$/
// StarterHuntEvent.cs:110, then MultiStarterHuntEvent.cs:193 and :199, at a park.
export const PARK_LINE = /\[StarterHunt\] Shiny (\w+) on (.+)\. Play the battle and the scene after it until the game can be saved, then press Resume\.\s*$/
export const PARKED = /\[StarterHunt\] Shiny (\w+) parked on (\S+) \(position (\d+)\)\. (\d+) waiting\.\s*$/
export const STOPPING = /\[StarterHunt\] Stopping the (\w+) wave and moving on\.\s*$/
// StarterSaveFiles.cs:80, :116, :137 and :58, the save of a copy.
export const CREATING = /\[StarterHunt\] (.+): creating a new save on (\S+)\.\s*$/
export const TRAINER_ID = /\[StarterHunt\] (.+): trainer id (\d+) on (\S+)\.\s*$/
export const SAVE_CREATED = /\[StarterHunt\] (.+): save created on (\S+)\.\s*$/
export const DIFFERS = /\[StarterHunt\] (.+): the save on (\S+) differs from the entry \((.*)\); wiping it and making it again\.\s*$/
// Any of these fails the run at once: MultiStarterHuntEvent.cs:184, StarterHuntEvent.cs:186 and :146, and the runner's crash.
const EMULATOR_ERROR = /\[StarterHunt\] An emulator stopped with an error: /
const LEGALITY_FAIL = /\[StarterHunt\] legality FAIL /
const ILLEGAL = /\[StarterHunt\] .+: skipping illegal shiny and continuing\./

export type Legality = { rec: string; name: string; gender: string; pid: string; shiny: boolean }
export function parseLegality(line: string): Legality {
  const m = LEGALITY.exec(line)
  if (!m) throw new Error(`not a legality OK line: ${line}`)
  return { rec: m[1], name: m[2], gender: m[3], pid: m[4], shiny: m[5] !== undefined }
}
export type Times = { copy: string; starter: string; anchor: number; given: number; out: number }
export function parseTimes(line: string): Times {
  const m = TIMES.exec(line)
  if (!m) throw new Error(`not a times line: ${line}`)
  const s = (v: string): number => Number(v.replace(',', '.'))
  return { copy: m[1], starter: m[2], anchor: s(m[3]), given: s(m[4]), out: s(m[5]) }
}

/** Fails at once, quoting the line, on an emulator stopped with an error, a legality FAIL, an illegal shiny or a crash. */
export function failOnHuntStop(log: string[]): void {
  const bad = log.find((l) => EMULATOR_ERROR.test(l) || LEGALITY_FAIL.test(l) || ILLEGAL.test(l) || CRASHED.test(l))
  if (bad) throw new Error(`the hunt stopped: ${bad.trim()}`)
}

/**
 * Polls backend.log every 250 ms until `pattern` has matched `n` lines from index `from` on; returns the n-th and the wall
 * time it was first seen. Fails at once on a hunt stop (failOnHuntStop).
 */
export async function waitHunt(pattern: RegExp, n: number, ms: number, from = 0): Promise<{ line: string; at: number }> {
  const deadline = Date.now() + ms
  while (true) {
    const log = backendLog().slice(from)
    failOnHuntStop(log)
    const lines = log.filter((l) => pattern.test(l))
    if (lines.length >= n) {
      step(`logged: ${lines[n - 1].trim()}`)
      return { line: lines[n - 1], at: Date.now() }
    }
    if (Date.now() > deadline) {
      const last = log.filter((l) => l.includes('[StarterHunt]')).slice(-8)
      throw new Error(`${lines.length} of ${n} lines matching ${pattern} within ${ms / 1000} s; last lines:\n${last.join('\n')}`)
    }
    await sleep(250)
  }
}

// --- staging, the leftover check and the cleanup -------------------------------------------------------------------

// What this run holds in the starter hunt's Mongo bookkeeping and on disk, for the cleanup. Not locked: one scenario per
// worker process, on the one test thread.
const run = {
  game: null as number | null,
  milestones: [] as string[],
  // The milestones that had a PhaseStates document before the run; their documents are left.
  existing: [] as string[],
  copies: [] as string[],
  // Copies the bot makes itself (rs-starter's SA-Starter1): the ROM copy and the SaveRAM files are this run's.
  botCopies: [] as { handle: string; console: 'GBA' | 'NDS'; ext: string }[]
}

const lower = (names: string[]): string[] => names.map((n) => n.toLowerCase())
const saveRamDir = (console: 'GBA' | 'NDS'): string => path.join(config().bizHawkDir, console, 'SaveRAM')

/**
 * Refuses the start, naming each leftover to delete by hand, when a PhaseStates document of `milestones` holds a completed
 * starter or a pending shiny, or `copies` are in the flavor's `Created Saves` SavesCreated or RetiredCopies, or a bot-made
 * copy's ROM file exists. Then records the milestones and copies for starterCleanup. Call it before staging.
 */
export function assertNoLeftovers(game: 'RS' | Flavor, milestones: string[], copies: string[],
  botCopies: { handle: string; console: 'GBA' | 'NDS'; ext: string }[] = []): void {
  const g = GAME_NUMBER[game]
  const docs: { Name: string; CompletedStarters?: string[]; PendingShinies?: unknown[] }[] = mongo(
    `db.PhaseStates.find({ Game: ${g}, Name: { $in: ${JSON.stringify(milestones)} } }, { _id: 0, Name: 1, CompletedStarters: 1, PendingShinies: 1 }).toArray()`)
  const leftovers = docs.filter((d) => (d.CompletedStarters?.length ?? 0) > 0 || (d.PendingShinies?.length ?? 0) > 0)
    .map((d) => `PhaseStates (${game}, "${d.Name}") holds ${JSON.stringify({ CompletedStarters: d.CompletedStarters, PendingShinies: d.PendingShinies?.length })}`)
  const saves: { SavesCreated?: string[]; RetiredCopies?: string[] } | null = mongo(
    `db.PhaseStates.findOne({ Game: ${g}, Name: 'Created Saves' }, { _id: 0, SavesCreated: 1, RetiredCopies: 1 })`)
  for (const field of ['SavesCreated', 'RetiredCopies'] as const) {
    const held = (saves?.[field] ?? []).filter((c) => lower(copies).includes(c.toLowerCase()))
    if (held.length > 0) leftovers.push(`PhaseStates (${game}, "Created Saves") ${field} holds ${held.join(', ')}`)
  }
  for (const c of botCopies) {
    const rom = path.join(config().romDir, c.handle + c.ext)
    if (fs.existsSync(rom)) leftovers.push(rom)
  }
  if (leftovers.length > 0) throw new Error(`leftovers of an earlier run; delete them by hand (local Mongo, ROM folder): ${leftovers.join('; ')}`)
  run.game = g
  run.milestones = milestones
  run.existing = docs.map((d) => d.Name)
  run.copies = copies
  run.botCopies = botCopies
  step(`no leftovers for ${game}: milestones ${JSON.stringify(milestones)} (documents already there: ${JSON.stringify(run.existing)}), copies ${JSON.stringify(copies)}`)
}

/**
 * The source handle as a copy of `rom` with no save (`stageCopy`) and, with `save` (`dppt.pt-briefcase`), `<handle>1` to
 * `<handle><copies>` each with that save, checked by its sha256 and marked made in the flavor's `Created Saves` as the bot's
 * MarkSaveCreatedAsync does, so the hunt continues it rather than making a new one. After assertNoLeftovers.
 */
export function stageDppt(flavor: Flavor, handle: string, rom: string, save: string | null, copies = 1): void {
  stageCopy(handle, { rom, save: null })
  if (save === null) return
  for (let id = 1; id <= copies; id++) {
    const copy = `${handle}${id}`
    stageCopy(copy, { rom, save })
    expect(sha256(saveOf(copy)), `${copy}: ${save} is not the save the plan names`).toBe(SAVE_SHA[save])
    mongo(`db.PhaseStates.updateOne({ Name: 'Created Saves', Game: ${GAME_NUMBER[flavor]} }, { $addToSet: { SavesCreated: ${JSON.stringify(copy)} }, $setOnInsert: { _id: UUID() } }, { upsert: true }).acknowledged`)
    step(`${copy}: marked made in PhaseStates (${flavor}, "Created Saves")`)
  }
}

/**
 * The teardown's scenario cleanup. With no EmuHawk running, each bot-made copy's SaveRAM files are kept in the run folder
 * and deleted with its ROM copy. Then this run's copies are pulled from the flavor's `Created Saves` lists and the
 * PhaseStates documents of the milestones that had none before the run are deleted; from those that had one, the pending
 * shinies on this run's copies are pulled. All in the local Mongo.
 */
export function starterCleanup(): void {
  if (emuHawkRunning()) {
    step(`cleanup: EmuHawk still running; bot-made copies ${JSON.stringify(run.botCopies)} left on disk`)
  } else {
    for (const c of run.botCopies) {
      const dir = saveRamDir(c.console)
      for (const file of fs.existsSync(dir) ? fs.readdirSync(dir).filter((f) => f.startsWith(`${c.handle}.SaveRAM`)) : []) {
        fs.copyFileSync(path.join(dir, file), path.join(runDir, file))
        fs.rmSync(path.join(dir, file))
      }
      fs.rmSync(path.join(config().romDir, c.handle + c.ext), { force: true })
      step(`cleanup: ${c.handle} deleted (its SaveRAM files kept in the run folder)`)
    }
  }
  if (run.game === null) return
  const all = [...run.copies, ...run.botCopies.map((c) => c.handle)]
  const pulled = mongo(`db.PhaseStates.updateOne({ Game: ${run.game}, Name: 'Created Saves' }, { $pull: { SavesCreated: { $in: ${JSON.stringify(all)} }, RetiredCopies: { $in: ${JSON.stringify(all)} } } }).modifiedCount`)
  const created = run.milestones.filter((m) => !run.existing.includes(m))
  const deleted = mongo(`db.PhaseStates.deleteMany({ Game: ${run.game}, Name: { $in: ${JSON.stringify(created)} } }).deletedCount`)
  // A document that was there before is kept, but not the pending shiny a park on this run's copies added to it.
  const pending = mongo(`db.PhaseStates.updateMany({ Game: ${run.game}, Name: { $in: ${JSON.stringify(run.existing)} } }, { $pull: { PendingShinies: { RomHandle: { $in: ${JSON.stringify(all)} } } } }).modifiedCount`)
  step(`cleanup: ${JSON.stringify(all)} pulled from "Created Saves" (${pulled} modified); PhaseStates of ${JSON.stringify(created)} deleted (${deleted}); ` +
    `their pending shinies pulled from ${JSON.stringify(run.existing)} (${pending} modified)`)
}

/** A `QA <flavor> <starter>` milestone at the shipped one's static entry (`<map>-static-<species>`), for the run only. */
export async function qaMilestone(flavor: Flavor, starter: Starter): Promise<string> {
  const name = `QA ${flavor} ${starter}`
  const location = `${ANCHORS[flavor].map}-static-${SPECIES[starter]}`
  expect((await putMilestone({ game: flavor, name, location, gameFiles: [], archived: false })).status, `${name} at ${location} saved`).toBe(200)
  return name
}

// --- the Shiny Starter Hunt form (TopLevelActionForm) ---------------------------------------------------------------

export type Box = {
  game: string; starter: string; milestone?: string; trainerName?: string; gender?: 'Boy' | 'Girl'; rival?: string
  recordingName?: string; requireFemale?: boolean
}

const choose = async (field: Locator, value: string): Promise<void> => {
  await expect(field.locator(`option[value="${value}"]`), `${value} is not offered`).toBeAttached({ timeout: 30_000 })
  await field.selectOption(value)
}

/**
 * Fills Start Action's Shiny Starter Hunt form: Game (the mode), one box per entry (+ Starter for each more), Emulators and,
 * for Ruby / Sapphire, the hunt's Milestone. A box's Milestone, TrainerName, TrainerGender and RivalName are filled only
 * off Ruby / Sapphire. Returns the form's Start button, not pressed.
 */
export async function fillStarterHunt(admin: Page, mode: 'RS' | Flavor, boxes: Box[], { emulators = 1, milestone }: { emulators?: number; milestone?: string } = {}): Promise<Locator> {
  await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
  const form = admin.getByTestId('top-level-action-Shiny Starter Hunt')
  await form.locator('select:has(option[value="Pt"])').selectOption(mode)
  const boxAt = (i: number): Locator => form.locator(':scope > div.border').nth(i)
  while ((await form.locator(':scope > div.border').count()) < boxes.length) await form.getByRole('button', { name: '+ Starter', exact: true }).click()
  for (const [i, b] of boxes.entries()) {
    const box = boxAt(i)
    const row = (label: string): Locator => box.locator('div.flex.items-center', { has: admin.locator('label', { hasText: new RegExp(`^${label}$`) }) })
    await choose(box.getByTestId('param-GameName').locator('select'), b.game)
    await box.getByTestId('param-Starter').locator('select').selectOption(b.starter)
    await box.getByTestId('param-RecordingName').locator('input').fill(b.recordingName ?? '')
    const female = box.getByTestId('param-RequireFemale').locator('input')
    if ((await female.isChecked()) !== (b.requireFemale ?? false)) await female.click()
    if (mode === 'RS') continue
    if (b.milestone !== undefined) await choose(row('Milestone').locator('select'), b.milestone)
    await box.getByPlaceholder('TrainerName', { exact: true }).fill(b.trainerName ?? '')
    await row('TrainerGender').locator('select').selectOption(b.gender ?? 'Boy')
    await box.getByPlaceholder('RivalName', { exact: true }).fill(b.rival ?? '')
  }
  await form.getByPlaceholder('Emulators', { exact: true }).fill(String(emulators))
  if (milestone !== undefined) {
    await choose(form.locator(':scope > div.flex', { has: admin.locator('label', { hasText: /^Milestone$/ }) }).locator('select'), milestone)
  }
  step(`Shiny Starter Hunt filled: ${mode}, ${JSON.stringify(boxes)}, emulators ${emulators}${milestone ? `, milestone ${milestone}` : ''}`)
  return form.getByRole('button', { name: 'Start', exact: true })
}

/** fillStarterHunt, then Start; returns the hunt's card (position 0) and the click's ISO time once the card shows. */
export async function startStarterHunt(admin: Page, mode: 'RS' | Flavor, boxes: Box[], opts: { emulators?: number; milestone?: string } = {}): Promise<{ card: Locator; at: string }> {
  const start = await fillStarterHunt(admin, mode, boxes, opts)
  await expect(start, 'Start is disabled with the form filled').toBeEnabled()
  const at = new Date().toISOString()
  await start.click()
  const card = admin.getByTestId('emulator-card-0')
  try {
    await expect(card).toBeVisible({ timeout: 30_000 })
  } catch {
    const form = admin.getByTestId('top-level-action-Shiny Starter Hunt')
    throw new Error(`no hunt card within 30 s of Start; the form reads: ${(await form.innerText()).replace(/\s+/g, ' ').slice(0, 400)}`)
  }
  step(`Shiny Starter Hunt started at ${at}`)
  return { card, at }
}

/** One Cancel on the hunt's card: the event ends and its card goes (removeWhenDone). EmuHawk is not waited for here. */
export async function cancelHunt(card: Locator): Promise<void> {
  await card.page().getByRole('button', { name: 'Bot Control', exact: true }).click()
  await card.getByRole('button', { name: 'Cancel', exact: true }).click()
  await card.getByRole('button', { name: 'Yes', exact: true }).click()
  await expect(card).toHaveCount(0, { timeout: 2 * MINUTE })
  step('hunt cancelled; its card is gone')
}

/**
 * Starts the emulator recorder each time an EmuHawk appears and stops it when none runs, polled every second, so each
 * launch gets its own `emulator*.mp4`; QA_DPPT_RECORD=off records nothing (the window recorder slows the emulator). Returns
 * the call that ends the polling and stops the recorder; call it before the teardown.
 */
export function followEmulator(): () => Promise<void> {
  if (process.env.QA_DPPT_RECORD === 'off') {
    step('emulator recorder off (QA_DPPT_RECORD=off)')
    return async () => undefined
  }
  let on = true
  let recording = false
  const loop = (async () => {
    while (on) {
      const running = emuHawkRunning()
      if (running && !recording) {
        startEmulatorRecorder('emulator')
        recording = true
      } else if (!running && recording) {
        await stopRecorder()
        recording = false
      }
      await sleep(1000)
    }
  })()
  return async () => {
    on = false
    await loop
    await stopRecorder()
  }
}

// --- Postgres ---------------------------------------------------------------------------------------------------

export type Row = { pid: string; species: number; shiny: boolean; file: string; milestone: string }
/** The encounters rows since `sinceIso`, oldest first. */
export function encountersSince(sinceIso: string): Row[] {
  const rows = psql(config().pg, `SELECT "PID","Species","IsShiny","GameFileName","Milestone" FROM encounters WHERE "Timestamp" >= '${sinceIso}' ORDER BY "Timestamp"`)
  step(`encounter rows since ${sinceIso}: ${rows.join(' ; ')}`)
  return rows.map((r) => {
    const [pid, species, shiny, file, milestone] = r.split('|')
    return { pid: hex8(Number(pid)), species: Number(species), shiny: shiny === 't', file, milestone }
  })
}

// --- RAM, read-only but for forceShiny: position 0's emulator ---------------------------------------------------------

// Main RAM; a pointer outside it is NULL or a read across a reset.
const inRam = (p: number): boolean => p >= 0x02000000 && p < 0x02400000

/** The party count and slot 1's record at [Anchor] + PartySize and + PartySlots; null while the anchor is not set. */
export async function readParty(flavor: Flavor): Promise<{ count: number; raw: Buffer; addr: number } | null> {
  const p = POINTERS[flavor]
  const anchor = await readU32(p.anchor)
  if (!inRam(anchor)) return null
  const count = (await readMemory(anchor + p.partySize, 1))[0]
  return { count, raw: await readMemory(anchor + p.partySlots, MON_SIZE), addr: anchor + p.partySlots }
}

/** The save data's map and tile: [Anchor] + MapAndTileOffset, u32 map, 4 bytes skipped, i32 x, i32 y; null with no anchor. */
export async function readTile(flavor: Flavor): Promise<Tile | null> {
  const anchor = await readU32(POINTERS[flavor].anchor)
  if (!inRam(anchor)) return null
  const b = await readMemory(anchor + POINTERS[flavor].mapAndTile, 16)
  return { map: b.readUInt32LE(0), x: b.readInt32LE(8), y: b.readInt32LE(12) }
}

export type Screen = { screen: 'NoEmulator' | 'Transitioning' | 'FieldFree' | 'FieldTask' | 'StarterChoice' | 'OtherApp' | 'BattleStarting' | 'BattleMenu'; tile?: Tile; app?: string }

/**
 * DpptStateReader's classification, ported for the screens the trace needs, from single reads (not one frame): a NULL
 * root is Transitioning; the launched app is the starter choice, the battle (the menu when app state 9, command 5 and menu
 * byte 1) or another; with none, the field map running with a task is FieldTask, without a task and not paused FieldFree,
 * each with the save data's tile. NoEmulator while ApiHawk does not answer.
 */
export async function readScreen(flavor: Flavor): Promise<Screen> {
  const p = POINTERS[flavor]
  try {
    const fsys = await readU32(p.fieldSystem)
    if (!inRam(fsys)) return { screen: 'Transitioning' }
    const slots = await readU32(fsys)
    if (!inRam(slots)) return { screen: 'Transitioning' }
    const s = await readMemory(slots, 12)
    const app = s.readUInt32LE(4)
    if (app !== 0) {
      if (!inRam(app)) return { screen: 'Transitioning' }
      const a = await readMemory(app, 0x20)
      const overlay = a.readUInt32LE(0x0c)
      const state = a.readUInt32LE(0x14)
      const tag = `overlay ${overlay} state ${state}`
      if (overlay === p.starterChoiceOverlay) return { screen: 'StarterChoice', app: tag }
      if (overlay !== p.battleOverlay) return { screen: 'OtherApp', app: tag }
      if (state !== 9) return { screen: 'BattleStarting', app: tag }
      const work = a.readUInt32LE(0x1c)
      const ctx = inRam(work) ? await readU32(work + 0x30) : 0
      if (!inRam(ctx)) return { screen: 'Transitioning' }
      const c = await readMemory(ctx, 12)
      return { screen: c.readUInt32LE(8) === 5 && c[0] === 1 ? 'BattleMenu' : 'BattleStarting', app: tag }
    }
    const f = await readMemory(fsys, p.mapRunning + 4)
    if (f.readUInt32LE(p.mapRunning) !== 1) return { screen: 'Transitioning' }
    const tile = await readTile(flavor)
    if (tile === null) return { screen: 'Transitioning' }
    if (f.readUInt32LE(0x10) !== 0) return { screen: 'FieldTask', tile }
    return s.readUInt32LE(8) === 0 ? { screen: 'FieldFree', tile } : { screen: 'Transitioning' }
  } catch {
    return { screen: 'NoEmulator' }
  }
}

// --- the forced shiny (QA only): a Method 1 shiny that matches its own IVs, so PKHeX passes it ----------------------------

const next = (s: number): number => (Math.imul(s, 0x41c64e6d) + 0x6073) >>> 0

/**
 * A shiny PID for tid/sid with `lo` as its low half, and the IV word Method 1 draws after it: for each of the 8 shiny high
 * halves, the 65,536 states s1 = lo << 16 | x with hi == next(s1) >> 16; iv1 = next(s2) >> 16, iv2 = next(s3) >> 16. The
 * egg and nickname bits of `oldIvWord` are kept.
 */
export function method1Shiny(lo: number, tid: number, sid: number, oldIvWord: number): { pid: number; ivWord: number } {
  for (let k = 0; k < 8; k++) {
    const hi = (tid ^ sid ^ lo ^ k) & 0xffff
    for (let x = 0; x < 0x10000; x++) {
      const s2 = next(((lo << 16) | x) >>> 0)
      if (s2 >>> 16 !== hi) continue
      const s3 = next(s2)
      const iv1 = s3 >>> 16
      const iv2 = next(s3) >>> 16
      return { pid: ((hi << 16) | lo) >>> 0, ivWord: ((iv1 & 0x7fff) | ((iv2 & 0x7fff) << 15) | (oldIvWord & 0xc0000000)) >>> 0 }
    }
  }
  throw new Error(`no Method 1 shiny for low half ${lo.toString(16)}, TID ${tid}, SID ${sid}`)
}

/**
 * From the Start: polls position 0's party every 50 ms until the count reads 1 and slot 1 decodes as `species` with a valid
 * checksum, then rewrites it at once as a Method 1 shiny keeping the PID's low half (gender and ability), only the
 * differing bytes written, read back. Fails on a hunt stop in the log from `from` on, or after `ms`.
 */
export async function forceShiny(flavor: Flavor, species: number, from: number, ms: number): Promise<{ oldPid: string; newPid: string }> {
  const deadline = Date.now() + ms
  while (true) {
    failOnHuntStop(backendLog().slice(from))
    if (Date.now() > deadline) throw new Error(`the party never read one ${species} with a valid checksum within ${ms / 1000} s`)
    const party = await readParty(flavor).catch(() => null)
    const mon = party?.count === 1 ? decodeMon(party.raw) : null
    if (party && mon?.checksumValid && mon.species === species) {
      const seenAt = Date.now()
      const { pid, ivWord } = method1Shiny(mon.pid & 0xffff, mon.tid, mon.sid, mon.ivWord)
      const rewritten = rewritePid(party.raw, pid, ivWord)
      const check = decodeMon(rewritten)
      expect([check.checksumValid, check.isShiny, check.species, check.ivWord], 'the rewritten record').toEqual([true, true, species, ivWord])
      const differing = [...rewritten.keys()].filter((i) => rewritten[i] !== party.raw[i])
      await Promise.all(differing.map((i) => writeU8(party.addr + i, rewritten[i])))
      const after = await readMemory(party.addr, MON_SIZE)
      step(`forced shiny: PID ${hex8(mon.pid)} IVs ${hex8(mon.ivWord)} -> PID ${hex8(pid)} IVs ${hex8(ivWord)}; ${differing.length} bytes written ` +
        `${Date.now() - seenAt} ms after slot 1 read as ${species}`)
      expect(after.equals(rewritten), 'slot 1 does not read back as written').toBe(true)
      return { oldPid: hex8(mon.pid), newPid: hex8(pid) }
    }
    await sleep(50)
  }
}
