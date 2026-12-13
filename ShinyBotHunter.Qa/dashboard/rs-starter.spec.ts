// rs-starter (docs/specs/dppt-starter-hunt.md FR-5, QA; #783): the Ruby and Sapphire starter hunt still runs after its three
// classes stopped naming RS. On SA-Starter, a throwaway copy of SA-Wild.gba with no save, with the QA milestone
// `QA RS Starter` (Mudkip) and the fixed card `RS — QA RS Starter (SA-Starter)`: one box, Mudkip, Emulators 1. The bot copies
// SA-Starter1, makes its new save and resets three times. Asserts the save lines in order, four legality OK lines with four
// different PIDs, four encounters rows, and no stop, and logs each attempt's seconds and the trainer id for comparing runs.
// The bot-made copy, its saves and its Mongo bookkeeping are removed. Run line: `npx playwright test rs-starter` (about 10 minutes).
import * as fs from 'fs'
import { expect, test, type Page } from '@playwright/test'
import { backendLog, emuHawkRunning, shotAll, step } from './driver'
import {
  assertNoLeftovers, cancelHunt, CREATING, encountersSince, failOnHuntStop, followEmulator, LEGALITY, parseLegality, SAVE_CREATED, starterCleanup,
  startStarterHunt, TRAINER_ID, waitHunt
} from './dppt-starter'
import { sections } from './jirachi-seed'
import { assertLocalStores, cardWindow, putMilestone, stageCopy, subscribe, teardown } from './milestones'
import { saveOf } from './rs-wild'
import { MINUTE, shutdown, startFrame, type Frame } from './static'

const HANDLE = 'SA-Starter'
const COPY = `${HANDLE}1`
const MILESTONE = 'QA RS Starter'
const MUDKIP = 258
const ATTEMPTS = 4

test('rs-starter: a new save on the bot\'s copy, then four Mudkip attempts with four PIDs, recorded, no stop', async () => {
  test.setTimeout(25 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  let stopFollowing = async (): Promise<void> => undefined
  assertLocalStores()
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  try {
    assertNoLeftovers('RS', [MILESTONE], [COPY], [{ handle: COPY, console: 'GBA', ext: '.gba' }])
    stageCopy(HANDLE, { rom: 'SA-Wild.gba', save: null })
    const admin = await startFrame(frame)
    expect((await putMilestone({
      game: 'RS', name: MILESTONE, location: null, gameFiles: [], archived: false,
      pokemon: [{ name: 'Mudkip', speciesId: MUDKIP, amount: 1, formCode: 'mudkip', requireSpecificForm: false }]
    })).status, `${MILESTONE} saved`).toBe(200)
    expect((await subscribe({ game: 'RS', phase: MILESTONE, gameName: HANDLE })).status, 'the fixed card').toBeLessThan(300)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `RS — ${MILESTONE} (${HANDLE})`) }

    stopFollowing = followEmulator()
    const from = backendLog().length
    const { card, at } = await startStarterHunt(admin, 'RS', [{ game: HANDLE, starter: 'Mudkip' }], { milestone: MILESTONE })

    // The new save, in order: creating, the trainer id (after any clash lines), created.
    const creating = await waitHunt(CREATING, 1, 2 * MINUTE, from)
    expect(CREATING.exec(creating.line)!.slice(1, 3), 'the creating line').toEqual([HANDLE, COPY])
    const trainer = TRAINER_ID.exec((await waitHunt(TRAINER_ID, 1, 10 * MINUTE, from)).line)!
    expect([trainer[1], trainer[3]], 'the trainer id line').toEqual([HANDLE, COPY])
    const created = await waitHunt(SAVE_CREATED, 1, 2 * MINUTE, from)
    expect(SAVE_CREATED.exec(created.line)!.slice(1, 3), 'the save created line').toEqual([HANDLE, COPY])
    const save = fs.readFileSync(saveOf(COPY))
    expect([0, 0xe000].some((b) => sections(save, b).every((s) => s.valid && s.counter === 1)), `${COPY}: a block with 14 valid sections at counter 1`)
      .toBe(true)
    step(`new save on ${COPY}: trainer id ${trainer[2]}, ${Math.round((created.at - creating.at) / 1000)} s from creating to created`)
    await shotAll('01-save-created', pages)

    let previous = created.at
    for (let n = 1; n <= ATTEMPTS; n++) {
      const attempt = await waitHunt(LEGALITY, n, 10 * MINUTE, from)
      step(`attempt ${n}: ${((attempt.at - previous) / 1000).toFixed(1)} s after the ${n === 1 ? 'save' : 'attempt before'}`)
      previous = attempt.at
    }
    await shotAll('02-attempts', pages)
    await cancelHunt(card)
    await expect.poll(emuHawkRunning, { message: 'EmuHawk still runs after the Cancel', timeout: MINUTE }).toBe(false)

    const log = backendLog().slice(from)
    failOnHuntStop(log)
    const legality = log.filter((l) => LEGALITY.test(l)).map(parseLegality)
    step(`legality lines: ${JSON.stringify(legality)}`)
    expect(legality.slice(0, ATTEMPTS).map((l) => [l.rec, l.name]), 'the attempts\' recording name and species')
      .toEqual(Array(ATTEMPTS).fill([HANDLE, 'Mudkip']))
    const pids = legality.map((l) => l.pid)
    expect(new Set(pids).size, 'two attempts gave the same PID').toBe(pids.length)
    await shotAll('03-cancelled', pages)
    await stopFollowing()
    await shutdown(frame, admin)

    const rows = encountersSince(at)
    expect(rows.map((r) => [r.pid, r.species, r.file, r.milestone]), 'one encounters row per attempt')
      .toEqual(pids.map((pid) => [pid, MUDKIP, HANDLE, MILESTONE]))
  } finally {
    await stopFollowing()
    await teardown(frame, starterCleanup)
  }
})
