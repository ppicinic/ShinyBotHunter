// dppt-starter-rename (docs/specs/dppt-starter-hunt.md FR-10, FR-11, QA; #783 T11b): Diamond, D-Rename1 holding
// dppt.d-lakefront (trainer Spike, boy, rival Barry, fast text), marked made, started with the entry Renamed / Boy / Barry,
// Turtwig under `QA DP Turtwig`, recording name D-Rename, with its fixed card. The bot finds the save made with another
// trainer name, wipes it (the SaveRAM and the .bak stageCopy installed) and makes it again. Asserts the differs line naming
// only the trainer name, then the wipe of 2 files, creating, the new save, the trainer id and save created, in that order,
// with one creating line and no clash; the file read back: Renamed, boy, Barry, fast text, the logged trainer id; then the
// first attempt's times and legality lines read Turtwig, and one row.
// The clock: as dppt-starter-newsave, the real one (config.ini); one save on one copy.
// Run line: `npx playwright test dppt-starter-rename` (about 11 minutes).
import { expect, test, type Page } from '@playwright/test'
import { backendLog, emuHawkRunning, shotAll, step } from './driver'
import {
  assertNoLeftovers, cancelHunt, CREATING, DIFFERS, encountersSince, failOnHuntStop, followEmulator, HUNTING, LEGALITY, NEW_DIFFERS,
  NEW_SAVE_MADE, parseLegality, parseTimes, qaMilestone, SAVE_CREATED, saveOnDisk, SPECIES, stageDppt, starterCleanup, startStarterHunt,
  TID_CLASH, TIMES, TRAINER_ID, waitHunt, WIPING
} from './dppt-starter'
import { assertLocalStores, cardWindow, subscribe, teardown } from './milestones'
import { MINUTE, saveOf, shutdown, startFrame, type Frame } from './static'

const HANDLE = 'D-Rename'
const COPY = `${HANDLE}1`
const ENTRY = { game: HANDLE, starter: 'Turtwig', trainerName: 'Renamed', gender: 'Boy' as const, rival: 'Barry', recordingName: HANDLE }
// DpptSaveFile.Difference's sentence for the staged save (Spike) against the entry: the name alone differs.
const DIFFERENCE = 'trainer name "Spike", the entry has "Renamed"'
// The research doc's T7c runs: a Diamond new save with a 7-letter boy's name took 244 to 253 s, an attempt 88 to 90 s.
// The waits: 1.5 times the save plus a minute for the launch; twice the attempt plus a minute for the launch.
const SAVE_WAIT = 8 * MINUTE
const FIRST_ATTEMPT = 4 * MINUTE

test('dppt-starter-rename: the staged save made as Spike is wiped and made again as Renamed, then hunted', async () => {
  test.setTimeout(25 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  let stopFollowing = async (): Promise<void> => undefined
  assertLocalStores()
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  try {
    assertNoLeftovers('DP', ['QA DP Turtwig'], [COPY])
    stageDppt('DP', HANDLE, 'D-Starter.nds', 'dppt.d-lakefront')
    const admin = await startFrame(frame)
    const milestone = await qaMilestone('DP', 'Turtwig')
    expect((await subscribe({ game: 'DP', phase: milestone, gameName: HANDLE })).status, 'the card').toBeLessThan(300)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `DP — ${milestone} (${HANDLE})`) }
    stopFollowing = followEmulator()

    const from = backendLog().length
    const { card, at } = await startStarterHunt(admin, 'DP', [{ ...ENTRY, milestone }])
    expect(HUNTING.exec((await waitHunt(HUNTING, 1, MINUTE, from)).line)!.slice(1, 5), 'the wave line').toEqual(['Turtwig', '1', HANDLE, COPY])

    // FR-11: the save made with another name is wiped (its SaveRAM and .bak) and made again for the entry.
    expect(DIFFERS.exec((await waitHunt(DIFFERS, 1, MINUTE, from)).line)!.slice(1, 4), 'the differs line').toEqual([HANDLE, COPY, DIFFERENCE])
    expect(WIPING.exec((await waitHunt(WIPING, 1, MINUTE, from)).line)!.slice(1, 4), 'the wipe').toEqual([HANDLE, '2', COPY])
    const creating = await waitHunt(CREATING, 1, MINUTE, from)
    const made = NEW_SAVE_MADE.exec((await waitHunt(NEW_SAVE_MADE, 1, SAVE_WAIT, from)).line)!
    const trainer = TRAINER_ID.exec((await waitHunt(TRAINER_ID, 1, MINUTE, from)).line)!
    const created = await waitHunt(SAVE_CREATED, 1, MINUTE, from)
    expect([...CREATING.exec(creating.line)!.slice(1, 3), made[1], trainer[1], trainer[3], ...SAVE_CREATED.exec(created.line)!.slice(1, 3)],
      'the creating, new save, trainer id and save created lines').toEqual([HANDLE, COPY, COPY, HANDLE, COPY, HANDLE, COPY])
    let log = backendLog().slice(from)
    const order = [DIFFERS, WIPING, CREATING, NEW_SAVE_MADE, TRAINER_ID, SAVE_CREATED].map((p) => log.findIndex((l) => p.test(l)))
    expect(order.every((i, n) => n === 0 || i > order[n - 1]), `the save lines out of order: ${JSON.stringify(order)}`).toBe(true)
    expect(log.filter((l) => CREATING.test(l) || DIFFERS.test(l) || NEW_DIFFERS.test(l) || TID_CLASH.test(l)).length,
      'one differs line, one creating line, no differs after the new save and no trainer id clash').toBe(2)
    step(`${COPY}: made again as ${ENTRY.trainerName}, ${made[2]} s from the title to saved, trainer id ${trainer[2]}`)
    const save = saveOnDisk('DP', saveOf(COPY))
    expect([save.name, save.girl, save.rival, save.textSpeed, save.tid], `${COPY}'s save: name, girl, rival, text speed, trainer id`)
      .toEqual([ENTRY.trainerName, false, ENTRY.rival, 2, Number(trainer[2])])
    await shotAll('01-made-again', pages)

    await waitHunt(LEGALITY, 1, FIRST_ATTEMPT, from)
    await shotAll('02-attempt', pages)
    await cancelHunt(card)
    await expect.poll(emuHawkRunning, { message: 'EmuHawk still runs after the Cancel', timeout: MINUTE }).toBe(false)
    log = backendLog().slice(from)
    failOnHuntStop(log)
    const times = parseTimes(log.find((l) => TIMES.test(l))!)
    const legality = log.filter((l) => LEGALITY.test(l)).map(parseLegality)
    expect([times.copy, times.starter, legality[0].rec, legality[0].name, legality[0].shiny], 'the first attempt').toEqual([COPY, 'Turtwig', HANDLE, 'Turtwig', false])
    await stopFollowing()
    await shutdown(frame, admin)

    const rows = encountersSince(at)
    expect(rows.map((r) => [r.pid, r.species, r.shiny, r.file, r.milestone]), 'one row per attempt')
      .toEqual(legality.map((l) => [l.pid, SPECIES.Turtwig, false, HANDLE, milestone]))
  } finally {
    await stopFollowing()
    await teardown(frame, starterCleanup)
  }
})
