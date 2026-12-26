// The pieces the Diamond, Pearl and Platinum starter hunt scenarios share (docs/specs/dppt-starter-hunt.md, QA; #783): the
// constants from the backend's DPPt tables and shipped data, the [StarterHunt] lines and their wait, the staging of a copy
// with the spike's save and its Mongo mark, the leftover check and the teardown's cleanup, the Shiny Starter Hunt form, the
// emulator recorder that follows EmuHawk, the save file reader, the read-only RAM reads (party, tile, screen), the forced
// Method 1 shiny and the owner's battle and scene after a park.
// rs-starter uses the form, the lines, the leftover check and the cleanup too. Every RAM read goes through position 0's
// ApiHawk port (20001), the first emulator a hunt launches.
import * as fs from 'fs'
import * as path from 'path'
import { expect, type Locator, type Page } from '@playwright/test'
import {
  backendLog, dropStaged, emuHawkRunning, mongo, psql, readMemory, readU32, recordStaged, runDir, runMacro, sha256, sleep, startEmulatorRecorder, step, stopRecorder, writeU8
} from './driver'
import { decodeMon, MON_SIZE, rewritePid } from './egg-pid'
import { config, putMilestone, stageCopy } from './milestones'
import { CRASHED, hex8, MINUTE, saveOf } from './static'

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
// GameFlavor's values (ShinyBotHunter/GameIdentity/GameFlavor.cs), as PhaseStates stores Game.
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
// The lines T11b adds, as merged at c7185d8: DpptStarterHuntSteps.cs:113, the new save's own time (NFR-2's span);
// StarterSaveFiles.cs:206, :96 and :129, the wipe before a new save, a new save that differs and a trainer id clash.
export const NEW_SAVE_MADE = /\[StarterHunt\] (\S+): new save made ([\d.,]+) s after the title\.\s*$/
export const WIPING = /\[StarterHunt\] (.+): wiping (\d+) stale save file\(s\) for (\S+)\.\s*$/
export const NEW_DIFFERS = /\[StarterHunt\] (.+): the new save on (\S+) differs from the entry \((.*)\)\. Wiping and creating the save again/
export const TID_CLASH = /\[StarterHunt\] (.+): trainer id (\d+) already belongs to (\S+)\. Wiping and creating the save again/
// StarterHuntEvent.cs:128, a shiny that is not female with RequireFemale set: logged, then the reset.
export const NOT_FEMALE = /\[StarterHunt\] !!! (.+): SHINY (\S+) PID ([0-9A-F]{8}) is not female and RequireFemale is set\. Resetting past it, as configured\.\s*$/
// Resume: MultiStarterHuntEvent.cs:287 before the save is tried, DpptStarterHuntSteps.cs:455 when it is refused and :501
// when it is proven, StarterHuntEvent.cs:363, then MultiStarterHuntEvent.cs:318 and :122.
export const RESUMING = /\[StarterHunt\] Resuming (\w+) on (\S+): saving\.\s*$/
export const RESUME_REFUSED = /\[StarterHunt\] (\S+): Resume refused; the game is (.*)\.\s*$/
export const SAVED_COUNTERS = /\[StarterHunt\] (\S+): saved, save counters \((\d+), (\d+)\) -> \((\d+), (\d+)\)\.\s*$/
export const SAVED_RECORDED = /\[StarterHunt\] (.+): saved and recorded\.\s*$/
export const SAVED_ON = /\[StarterHunt\] (\w+) saved on (\S+)\. (\d+) still parked\.\s*$/
export const QUEUE_FINISHED = /\[StarterHunt\] Queue finished\.\s*$/
// DpptStarterHuntSteps.cs:456, the refusal's sentence, which the card shows from the 400 (BotController.StartAction).
export const RESUME_REFUSAL = 'Finish the battle and the scene after it, then press Resume.'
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

function cleanupLines(): { saves: string[]; created: string[]; pending: string[] } {
  const all = [...run.copies, ...run.botCopies.map((c) => c.handle)]
  const created = run.milestones.filter((m) => !run.existing.includes(m))
  return {
    saves: ['named', 'mongo', `PhaseStates ${JSON.stringify({ Game: run.game, Name: 'Created Saves' })} with ${JSON.stringify(all)} in SavesCreated or RetiredCopies`],
    created: ['named', 'mongo', `PhaseStates ${JSON.stringify({ Game: run.game, Name: { $in: created } })}`],
    pending: ['named', 'mongo', `PhaseStates ${JSON.stringify({ Game: run.game, Name: { $in: run.existing } })} with PendingShinies on RomHandle ${JSON.stringify(all)}`]
  }
}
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
  const lines = cleanupLines()
  recordStaged(...lines.saves)
  if (run.existing.length < milestones.length) recordStaged(...lines.created)
  if (run.existing.length > 0) recordStaged(...lines.pending)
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
  const lines = cleanupLines()
  const all = [...run.copies, ...run.botCopies.map((c) => c.handle)]
  const pulled = mongo(`db.PhaseStates.updateOne({ Game: ${run.game}, Name: 'Created Saves' }, { $pull: { SavesCreated: { $in: ${JSON.stringify(all)} }, RetiredCopies: { $in: ${JSON.stringify(all)} } } }).modifiedCount`)
  dropStaged(...lines.saves)
  const created = run.milestones.filter((m) => !run.existing.includes(m))
  const deleted = mongo(`db.PhaseStates.deleteMany({ Game: ${run.game}, Name: { $in: ${JSON.stringify(created)} } }).deletedCount`)
  dropStaged(...lines.created)
  // A document that was there before is kept, but not the pending shiny a park on this run's copies added to it.
  const pending = mongo(`db.PhaseStates.updateMany({ Game: ${run.game}, Name: { $in: ${JSON.stringify(run.existing)} } }, { $pull: { PendingShinies: { RomHandle: { $in: ${JSON.stringify(all)} } } } }).modifiedCount`)
  dropStaged(...lines.pending)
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
  // Bot Control reads the milestone list once, when it opens: leaving and coming back shows a milestone saved since.
  await admin.getByRole('button', { name: 'Dashboard Config', exact: true }).click()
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

export async function launchDppt(admin: Page, flavor: Flavor, handle: string, tile: Tile): Promise<Locator> {
  await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
  const launch = admin.getByTestId('top-level-action-Launch Bot + Continue')
  await expect(launch.locator(`option[value="${handle}"]`), `${handle} is not offered to Launch Bot + Continue`).toBeAttached({ timeout: 30_000 })
  await launch.locator('select').selectOption(handle)
  const start = launch.getByRole('button', { name: 'Start', exact: true })
  await start.click()
  const card = admin.getByTestId('emulator-card-0')
  await expect(card).toBeVisible({ timeout: 5 * MINUTE })
  await expect(start, `${handle}: the launch has not returned, so the field is not free`).toBeVisible({ timeout: 5 * MINUTE })
  const want = JSON.stringify(tile)
  await expect.poll(async () => JSON.stringify(await readTile(flavor).catch(() => null)), { message: `Launch Bot + Continue did not put ${handle} on ${want}`, timeout: 3 * MINUTE, intervals: [500] })
    .toBe(want)
  step(`${handle} continued onto ${want}`)
  return card
}

/**
 * Starts the emulator recorder each time an EmuHawk appears and stops it when none runs, polled every second, so each
 * launch gets its own `emulator*.mp4`; QA_DPPT_RECORD=off records nothing, for a timed run. Returns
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

// --- the save file -----------------------------------------------------------------------------------------------

// DpptSaveFile's layouts (ShinyBotHunter/Games/Dppt/DpptSaveFile.cs): the general block's size, and in it the options byte, the
// trainer name, the trainer ID, the gender and the rival name. The two copies of the save are at 0 and 0x40000.
const SAVE_LAYOUT: Record<Flavor, { block: number; options: number; name: number; tid: number; gender: number; rival: number }> = {
  DP: { block: 0xc100, options: 0x60, name: 0x64, tid: 0x74, gender: 0x7c, rival: 0x25a8 },
  Pt: { block: 0xcf2c, options: 0x64, name: 0x68, tid: 0x78, gender: 0x80, rival: 0x27e8 }
}
const FOOTER_MAGIC = 0x20060623

export type SaveOnDisk = { counters: [number, number]; name: string; girl: boolean; rival: string; textSpeed: number; tid: number }

/** The copy (-1: none) with the magic at +12 of its 20-byte footer and the higher (save counter, block counter) pair; HGSS has no save counter and reads 0 there. */
export function liveCopy(b: Buffer, start: number, size: number): { live: number; counters: [number, number] } {
  let live = -1
  let counters: [number, number] = [0, 0]
  for (const copy of [0, 0x40000]) {
    const footer = copy + start + size - 20
    if (b.readUInt32LE(footer + 12) !== FOOTER_MAGIC) continue
    const c: [number, number] = [b.readUInt32LE(footer), b.readUInt32LE(footer + 4)]
    if (live === -1 || c[0] > counters[0] || (c[0] === counters[0] && c[1] > counters[1])) {
      live = copy
      counters = c
    }
  }
  return { live, counters }
}

/**
 * DpptSaveFile.Read in TypeScript: from the live copy the names (u16 codes to 0xFFFF, 0-9 A-Z a-z, anything else U+FFFD),
 * the gender byte, the text speed (the options byte's low 4 bits) and the trainer ID. Fails when no copy holds the magic.
 */
export function saveOnDisk(flavor: Flavor, file: string): SaveOnDisk {
  const b = fs.readFileSync(file)
  const l = SAVE_LAYOUT[flavor]
  if (b.length < 0x40000 + l.block) throw new Error(`${file} is ${b.length} bytes: too short to hold a ${flavor} save`)
  const { live, counters } = liveCopy(b, 0, l.block)
  if (live === -1) throw new Error(`${file} holds no ${flavor} save (no footer magic)`)
  const name = (at: number): string => {
    let text = ''
    for (let i = 0; i < 8; i++) {
      const code = b.readUInt16LE(live + at + i * 2)
      if (code === 0xffff) break
      text += code >= 0x121 && code <= 0x12a ? String.fromCharCode(48 + code - 0x121)
        : code >= 0x12b && code <= 0x144 ? String.fromCharCode(65 + code - 0x12b)
          : code >= 0x145 && code <= 0x15e ? String.fromCharCode(97 + code - 0x145) : '�'
    }
    return text
  }
  const save = {
    counters, name: name(l.name), girl: b[live + l.gender] === 1, rival: name(l.rival), textSpeed: b[live + l.options] & 0x0f,
    tid: b.readUInt16LE(live + l.tid)
  }
  step(`${path.basename(file)}: the live copy at 0x${live.toString(16)}: ${JSON.stringify(save)}`)
  return save
}

/** The records in `file` that start with `pid` and decode as `species` with a valid checksum, at any 4-byte offset. */
export function recordsInSave(file: string, pid: string, species: number): number {
  const b = fs.readFileSync(file)
  let found = 0
  for (let at = 0; at + MON_SIZE <= b.length; at += 4) {
    if (hex8(b.readUInt32LE(at)) !== pid) continue
    const m = decodeMon(b.subarray(at, at + MON_SIZE))
    step(`${path.basename(file)}: a record with PID ${pid} at 0x${at.toString(16)}: species ${m.species}, checksum ${m.checksumValid ? 'valid' : 'invalid'}`)
    if (m.checksumValid && m.species === species) found++
  }
  return found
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

/** Slot 1's PID as the legality line prints it; null while the anchor is not set. */
export async function partyPid(flavor: Flavor): Promise<string | null> {
  const party = await readParty(flavor)
  return party ? hex8(decodeMon(party.raw).pid) : null
}

/** The save data's map and tile: [Anchor] + MapAndTileOffset, u32 map, 4 bytes skipped, i32 x, i32 y; null with no anchor. */
export async function readTile(flavor: Flavor): Promise<Tile | null> {
  const anchor = await readU32(POINTERS[flavor].anchor)
  if (!inRam(anchor)) return null
  const b = await readMemory(anchor + POINTERS[flavor].mapAndTile, 16)
  return { map: b.readUInt32LE(0), x: b.readInt32LE(8), y: b.readInt32LE(12) }
}

export type Screen = { screen: 'NoEmulator' | 'Transitioning' | 'FieldFree' | 'FieldTask' | 'StarterChoice' | 'OtherApp' | 'BattleStarting' | 'BattleMenu' | 'BattleMoveList'; tile?: Tile; app?: string }
// The battle context's menu byte while the move list waits for the player (research doc, "The pointer chain": 1 is the
// FIGHT / BAG / POKéMON / RUN menu, the move list 3 on Diamond, 4 on Platinum). Only playBattleAndScene presses there.
const MOVE_LIST: Record<Flavor, number> = { DP: 3, Pt: 4 }

/**
 * DpptStateReader's classification, ported for the screens the trace needs, from single reads (not one frame): a NULL
 * root is Transitioning; the launched app is the starter choice, the battle (the menu when app state 9, command 5 and menu
 * byte 1; the move list, which DpptStateReader does not name, at menu byte MOVE_LIST) or another; with none, the field map running with a task is FieldTask, without a task and not paused FieldFree,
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
      const waiting = c.readUInt32LE(8) === 5
      return { screen: waiting && c[0] === 1 ? 'BattleMenu' : waiting && c[0] === MOVE_LIST[flavor] ? 'BattleMoveList' : 'BattleStarting', app: tag }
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

// A screen as one string, its tile or app included, for playBattleAndScene's steps and stale check.
const screenLabel = (s: Screen): string => `${s.screen}${s.tile ? ` (${s.tile.map}, ${s.tile.x}, ${s.tile.y})` : ''}${s.app ? ` [${s.app}]` : ''}`

// The owner's hands after a park (research doc, "Reaching 'after the first battle and the scene' (E0)"): the battle's
// longest stretch with no menu is its opening, about 10.5 s, so 20 s with one battle screen was taken as a stop. In E0 the battle app
// closed 7167 (Diamond) and 8958 (Platinum) frames, 2 and 2.5 minutes, after the continue, the first minute or more of
// that before the battle menu, so the battle was given 3 minutes from the call (the scenario calls it once Resume has been
// refused, with the battle menu still up). The scene took 36 to 38 s from the battle's end, and reads free to move for 2
// frames inside it, so it is done only after 900 frames (15 s) of free to move; it has 2 minutes. A menu A is taken by its
// byte within the bot's 1 s drop window or sent again (DpptStarterHuntSteps.DropWindow).
// The first run on the emulator (2026-12-09) corrected the two battle limits. Platinum's battle is the rival's Turtwig,
// not a wild Starly: Piplup's Pound took 16 menus and 100 s, and its end (the faint, the experience, the level, the rival's
// speech) keeps one battle screen for more than 20 s. Diamond's took 5 menus and 41 s. So one battle screen may stand 60 s,
// and the battle has 6 minutes from the call.
const BATTLE_STALE = 60_000
const DROP_WINDOW = 1000
const BATTLE_LIMIT = 6 * MINUTE
const SCENE_LIMIT = 2 * MINUTE
const FREE_FOR_GOOD = 15_000

/**
 * Plays the parked battle and the scene after it, as the owner would, while the bot waits. In the battle: A at the menu
 * (FIGHT) and at the move list (the first move), each read from the battle context's menu byte and sent again only when
 * that byte has not moved within 1 s; on every other battle screen, and on a Transitioning read before the battle has
 * ended, B every 400 ms (24 frames). A is never pressed off those two screens, so none lands after the battle app has
 * closed. After the battle, B every 400 ms while the screen is not free to move and nothing while it is, until free to
 * move has held for 15 s. A battle screen unchanged for 60 s, a battle not over within 6 minutes of the call, or a scene
 * not done within 2 minutes of the battle's end fails, naming the screen. Returns the tile it ended on.
 */
export async function playBattleAndScene(flavor: Flavor): Promise<Tile> {
  const battle = (s: Screen): boolean => s.screen === 'BattleStarting' || s.screen === 'BattleMenu' || s.screen === 'BattleMoveList'
  const started = Date.now()
  let last = ''
  let unchangedSince = Date.now()
  let battleOverAt: number | null = null
  let freeSince: number | null = null
  let menus = 0
  while (true) {
    const s = await readScreen(flavor)
    const now = screenLabel(s)
    if (now !== last) {
      step(`play: ${now}`)
      last = now
      unchangedSince = Date.now()
    }
    if (s.screen === 'NoEmulator') throw new Error('play: the parked emulator does not answer')
    // A read across a battle screen's change can be Transitioning; the battle is over only on a field screen or another app.
    if (battleOverAt === null && (battle(s) || s.screen === 'Transitioning')) {
      if (Date.now() - unchangedSince > BATTLE_STALE) throw new Error(`play: the battle stayed ${now} for ${BATTLE_STALE / 1000} s`)
      if (Date.now() - started > BATTLE_LIMIT) throw new Error(`play: the battle not over ${BATTLE_LIMIT / MINUTE} minutes after the call (${menus} menus); the screen is ${now}`)
      if (s.screen === 'BattleMenu' || s.screen === 'BattleMoveList') {
        // A on FIGHT, or on the first move (where the list's cursor starts). Each A is gated on the menu byte: an A that
        // has not moved it off this screen within the drop window is sent again on the next pass; the 60 s stale above
        // stops a screen that never leaves.
        if (s.screen === 'BattleMenu') menus++
        await runMacro('H.A.4')
        const window = Date.now() + DROP_WINDOW
        while ((await readScreen(flavor)).screen === s.screen && Date.now() < window) await sleep(50)
        step(`play: menu ${menus}: A on ${s.screen === 'BattleMenu' ? 'FIGHT' : 'the first move'}`)
      } else {
        await runMacro('H.B.4')
        await sleep(400)
      }
      continue
    }
    battleOverAt ??= Date.now()
    if (Date.now() - battleOverAt > SCENE_LIMIT) throw new Error(`play: the scene was not done ${SCENE_LIMIT / MINUTE} minutes after the battle; the screen is ${now}`)
    if (s.screen === 'FieldFree') {
      freeSince ??= Date.now()
      if (Date.now() - freeSince >= FREE_FOR_GOOD) {
        step(`play: free to move for ${FREE_FOR_GOOD / 1000} s on ${now}, ${menus} battle menu(s), the scene ${Math.round((freeSince - battleOverAt) / 1000)} s`)
        return s.tile!
      }
      await sleep(100)
    } else {
      freeSince = null
      await runMacro('H.B.4')
      await sleep(400)
    }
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
 * checksum, then rewrites it as a Method 1 shiny keeping the PID's low half, read back. The writes span frames and a game
 * read between them sets byte 4's bad-checksum bit, so byte 4 is written alone once the rest are acked. With `male`, a low
 * byte under 31 (the starters' gender threshold) is raised by 31, and the stored gender (block B +0x18, bits 1 and 2) is
 * written male to agree. Fails on a hunt stop in the log from `from` on, or after `ms`.
 */
export async function forceShiny(flavor: Flavor, species: number, from: number, ms: number, male = false): Promise<{ oldPid: string; newPid: string }> {
  const deadline = Date.now() + ms
  while (true) {
    failOnHuntStop(backendLog().slice(from))
    if (Date.now() > deadline) throw new Error(`the party never read one ${species} with a valid checksum within ${ms / 1000} s`)
    const party = await readParty(flavor).catch(() => null)
    const mon = party?.count === 1 ? decodeMon(party.raw) : null
    if (party && mon?.checksumValid && mon.species === species) {
      const seenAt = Date.now()
      const low = mon.pid & 0xffff
      const raised = male && (low & 0xff) < 31
      const { pid, ivWord } = method1Shiny(raised ? low + 31 : low, mon.tid, mon.sid, mon.ivWord)
      // A raised low byte turns a female PID male, so the stored gender is written male (0) with it.
      const rewritten = rewritePid(party.raw, pid, ivWord, raised ? 0 : undefined)
      const check = decodeMon(rewritten)
      expect([check.checksumValid, check.isShiny, check.species, check.ivWord, check.storedGender], 'the rewritten record')
        .toEqual([true, true, species, ivWord, raised ? 0 : mon.storedGender])
      if (male) expect(check.storedGender, 'the male shiny\'s stored gender').toBe(0)
      const differing = [...rewritten.keys()].filter((i) => rewritten[i] !== party.raw[i])
      const sent = performance.now()
      const acks: number[] = []
      const write = async (i: number): Promise<void> => {
        await writeU8(party.addr + i, rewritten[i])
        acks.push(performance.now() - sent)
      }
      await Promise.all(differing.filter((i) => i !== 4).map(write))
      await write(4)
      const after = await readMemory(party.addr, MON_SIZE)
      const bursts = acks.filter((t, k) => k === 0 || t - acks[k - 1] > 8).length
      const misread = [...after.keys()].filter((i) => after[i] !== rewritten[i]).map((i) => `${i}:${party.raw[i]}:${rewritten[i]}:${after[i]}`).join(', ')
      step(`forced shiny: PID ${hex8(mon.pid)} IVs ${hex8(mon.ivWord)} -> PID ${hex8(pid)} IVs ${hex8(ivWord)}; ${differing.length} bytes written ` +
        `${Date.now() - seenAt} ms after slot 1 read as ${species}; acks over ${Math.round(acks[acks.length - 1])} ms in ${bursts} bursts; ` +
        `differing [offset:old:wrote:read]: [${misread}]`)
      expect(misread, `slot 1 does not read back as written; differing [offset:old:wrote:read]: ${misread}`).toBe('')
      return { oldPid: hex8(mon.pid), newPid: hex8(pid) }
    }
    await sleep(50)
  }
}
