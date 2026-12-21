// dp-starter-newsave, pt-starter-newsave and Pearl's p-starter-cycle (docs/specs/dppt-starter-hunt.md FR-8, FR-9, FR-10,
// NFR-2, QA; #783 T11b). QA_DPPT_VARIANT `dp` (the default: D-New from D-Starter), `pt` (Pt-New from Pt-Starter) or `p`
// (P-New from P-Starter, Pearl). The source handle is staged with no save and no copy: the bot copies `<handle>1` and makes
// its save from the title with the entry QaMiXed (7 characters, mixed case), Girl, RivalQa, recording name `<handle>`.
// Asserts creating, the new save's own time, the trainer id and save created in that order, one creating line and no
// differs or clash line; NFR-2 on the bot's own time from the title to saved; the file read back once the emulator has
// closed: QaMiXed, girl, RivalQa, fast text and the logged trainer id. Then the first attempt's times and legality lines
// read Turtwig, and one row. `p` runs three Starts, one per starter, two attempts each; the save is made on the first and
// continued on the others (no creating, wiping or differs line). Each Start is under its `QA <flavor> <starter>`
// milestone with its fixed card.
// The clock: a starter hunt launches without Sound On, so EmuHawk reads the install's config.ini, which keeps the real
// clock, and no scenario can fix it. Each run makes one save on one copy, so the fixed clock's repeated trainer ID
// (research doc, T7c) does not apply; a chance clash with another save in NDS\SaveRAM fails the run naming it.
// Run lines: `npx playwright test dppt-starter-newsave` (about 10 minutes); `$env:QA_DPPT_VARIANT = "pt"` first for
// Platinum (about 11 minutes); `$env:QA_DPPT_VARIANT = "p"` for Pearl (about 20 minutes, three cards).
import { expect, test, type Page } from '@playwright/test'
import { backendLog, emuHawkRunning, shotAll, step } from './driver'
import {
  assertNoLeftovers, cancelHunt, CREATING, DIFFERS, dpptVariant, encountersSince, failOnHuntStop, followEmulator, HUNTING, LEGALITY,
  NEW_DIFFERS, NEW_SAVE_MADE, parseLegality, parseTimes, qaMilestone, SAVE_CREATED, saveOnDisk, SPECIES, stageDppt, starterCleanup, STARTERS,
  startStarterHunt, TID_CLASH, TIMES, TRAINER_ID, waitHunt, WIPING, type Flavor, type Starter
} from './dppt-starter'
import { assertLocalStores, cardWindow, subscribe, teardown } from './milestones'
import { MINUTE, saveOf, shutdown, startFrame, type Frame } from './static'

const VARIANT = dpptVariant(['dp', 'pt', 'p'] as const)
// The research doc's T7c acceptance runs at normal speed: a new save from the read that answers to saved took 232 to 253 s
// on Diamond and Pearl and 321 to 338 s on Platinum. The wait for it is 1.5 times the longest plus a minute for the launch.
const GAMES = {
  dp: { name: 'dp-starter-newsave', flavor: 'DP' as Flavor, handle: 'D-New', rom: 'D-Starter.nds', saveWait: 8 * MINUTE, starters: ['Turtwig'] as Starter[], perStart: 1, timeout: 25 },
  pt: { name: 'pt-starter-newsave', flavor: 'Pt' as Flavor, handle: 'Pt-New', rom: 'Pt-Starter.nds', saveWait: 10 * MINUTE, starters: ['Turtwig'] as Starter[], perStart: 1, timeout: 25 },
  p: { name: 'p-starter-cycle', flavor: 'DP' as Flavor, handle: 'P-New', rom: 'P-Starter.nds', saveWait: 8 * MINUTE, starters: [...STARTERS], perStart: 2, timeout: 50 }
}
const G = GAMES[VARIANT]
const COPY = `${G.handle}1`
const ENTRY = { game: G.handle, trainerName: 'QaMiXed', gender: 'Girl' as const, rival: 'RivalQa', recordingName: G.handle }
// An attempt took 88 to 90 s on Diamond and 65 to 68 s on Platinum (research doc, the attempt on the emulator): the first
// of a Start has twice the longest plus a minute for the launch, each later one twice the longest.
const FIRST_ATTEMPT = 4 * MINUTE
const NEXT_ATTEMPT = 3 * MINUTE
// NFR-2: a new save, title screen to saved, under 6.5 minutes.
const NFR2_SECONDS = 390

/** The new save on the first Start, from `from` in the log: its lines, NFR-2 and the file the bot left. */
async function newSave(from: number, pages: Record<string, Page>): Promise<void> {
  const creating = await waitHunt(CREATING, 1, 2 * MINUTE, from)
  expect(CREATING.exec(creating.line)!.slice(1, 3), 'the creating line').toEqual([G.handle, COPY])
  const made = NEW_SAVE_MADE.exec((await waitHunt(NEW_SAVE_MADE, 1, G.saveWait, from)).line)!
  const trainer = TRAINER_ID.exec((await waitHunt(TRAINER_ID, 1, MINUTE, from)).line)!
  const created = await waitHunt(SAVE_CREATED, 1, MINUTE, from)
  expect([made[1], trainer[1], trainer[3], ...SAVE_CREATED.exec(created.line)!.slice(1, 3)], 'the new save, trainer id and save created lines')
    .toEqual([COPY, G.handle, COPY, G.handle, COPY])
  await shotAll('01-save-created', pages)

  // One save, as the entry asks, the first time: in order, with no second creating line and no differs or clash line.
  const log = backendLog().slice(from)
  const order = [CREATING, NEW_SAVE_MADE, TRAINER_ID, SAVE_CREATED].map((p) => log.findIndex((l) => p.test(l)))
  expect(order.every((at, i) => i === 0 || at > order[i - 1]), `the save lines out of order: ${JSON.stringify(order)}`).toBe(true)
  const remade = log.filter((l) => CREATING.test(l) || DIFFERS.test(l) || NEW_DIFFERS.test(l) || TID_CLASH.test(l)).map((l) => l.trim())
  expect(remade, 'one creating line and no differs or trainer id clash line').toEqual([creating.line.trim()])
  const wiped = log.filter((l) => WIPING.test(l)).map((l) => l.trim())
  step(`${COPY}: ${wiped.length > 0 ? wiped.join(' | ') : 'no stale save file wiped'}`)

  const seconds = Number(made[2].replace(',', '.'))
  step(`NFR-2: the bot's new save ${seconds} s from the title to saved; creating to save created ${Math.round((created.at - creating.at) / 1000)} s by the scenario's polls`)
  expect(seconds, `NFR-2: the new save on ${G.flavor}, title to saved, in seconds`).toBeLessThan(NFR2_SECONDS)

  // FR-10's read, done by the scenario: the bot closed the emulator before it read the trainer id.
  const save = saveOnDisk(G.flavor, saveOf(COPY))
  expect([save.name, save.girl, save.rival, save.textSpeed, save.tid], `${COPY}'s save: name, girl, rival, text speed, trainer id`)
    .toEqual([ENTRY.trainerName, true, ENTRY.rival, 2, Number(trainer[2])])
}

test(`${G.name}: a new save from the title on ${COPY}, read back from the file, then ${G.perStart} attempt(s) per starter`, async () => {
  test.setTimeout(G.timeout * MINUTE)
  const frame: Frame = { backend: null, app: null }
  let stopFollowing = async (): Promise<void> => undefined
  assertLocalStores()
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  try {
    assertNoLeftovers(G.flavor, G.starters.map((s) => `QA ${G.flavor} ${s}`), [COPY], [{ handle: COPY, console: 'NDS', ext: '.nds' }])
    stageDppt(G.flavor, G.handle, G.rom, null)
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }
    const milestones = {} as Record<Starter, string>
    for (const [i, s] of G.starters.entries()) {
      milestones[s] = await qaMilestone(G.flavor, s)
      expect((await subscribe({ game: G.flavor, phase: milestones[s], gameName: G.handle })).status, `the ${s} card`).toBeLessThan(300)
      pages[s] = await cardWindow(frame.app!, `${G.flavor} — ${milestones[s]} (${G.handle})`, i === 0 ? 'card.webm' : `card-${i + 1}.webm`)
    }
    stopFollowing = followEmulator()

    const firstStart = new Date().toISOString()
    const pids: { starter: Starter; pid: string }[] = []
    for (const [i, s] of G.starters.entries()) {
      const from = backendLog().length
      const { card } = await startStarterHunt(admin, G.flavor, [{ ...ENTRY, starter: s, milestone: milestones[s] }])
      expect(HUNTING.exec((await waitHunt(HUNTING, 1, MINUTE, from)).line)!.slice(1, 5), 'the wave line').toEqual([s, '1', G.handle, COPY])
      if (i === 0) await newSave(from, pages)
      await waitHunt(LEGALITY, G.perStart, FIRST_ATTEMPT + (G.perStart - 1) * NEXT_ATTEMPT, from)
      await shotAll(`02-${s.toLowerCase()}`, pages)
      await cancelHunt(card)
      await expect.poll(emuHawkRunning, { message: 'EmuHawk still runs after the Cancel', timeout: MINUTE }).toBe(false)

      const log = backendLog().slice(from)
      failOnHuntStop(log)
      if (i > 0) {
        expect(log.filter((l) => CREATING.test(l) || WIPING.test(l) || DIFFERS.test(l)).map((l) => l.trim()), `the ${s} Start did not continue the save`).toEqual([])
      }
      // The chosen starter on the copy each time: every times line before its legality line.
      const times = log.flatMap((l, n) => (TIMES.test(l) ? [n] : []))
      const legality = log.flatMap((l, n) => (LEGALITY.test(l) ? [n] : []))
      for (const [n, at] of legality.entries()) {
        expect(times[n] < at, `${s} attempt ${n + 1}: no times line before its legality line`).toBe(true)
        const t = parseTimes(log[times[n]])
        const l = parseLegality(log[at])
        expect([t.copy, t.starter, l.rec, l.name, l.shiny], `${s} attempt ${n + 1}`).toEqual([COPY, s, G.handle, s, false])
        pids.push({ starter: s, pid: l.pid })
      }
    }
    expect(new Set(pids.map((p) => p.pid)).size, 'two attempts gave the same PID').toBe(pids.length)
    await stopFollowing()
    await shutdown(frame, admin)

    const rows = encountersSince(firstStart)
    expect(rows.map((r) => [r.pid, r.species, r.shiny, r.file, r.milestone].join(' ')).sort(), 'one encounters row per attempt')
      .toEqual(pids.map((p) => [p.pid, SPECIES[p.starter], false, G.handle, milestones[p.starter]].join(' ')).sort())
  } finally {
    await stopFollowing()
    await teardown(frame, starterCleanup)
  }
})
