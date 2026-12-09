// pt-starter-cycle and dp-starter-cycle (docs/specs/dppt-starter-hunt.md FR-4, FR-12, FR-13, FR-14, FR-22, NFR-1, NFR-3, QA;
// #783). QA_DPPT_VARIANT `pt` (the default: Pt-Cycle from Pt-Starter with dppt.pt-briefcase) or `dp` (D-Cycle from D-Starter
// with dppt.d-lakefront). `<handle>1` holds the staged save and is marked made, so the hunt continues it. First, Launch Bot +
// Continue on `<handle>1` reaches the anchor and the card offers no action (FR-4, FR-22). Then three Starts, one per
// starter, each under its `QA <flavor> <starter>` milestone at the shipped one's static entry, with the entry Spike / Boy /
// Barry and recording name `<handle>`; each runs to 10 legality lines of that starter, then is cancelled. Asserts 30 times
// and 30 legality lines, the chosen starter every time, 30 different PIDs and 30 rows (NFR-3); no stop and no new save;
// FR-12's trace on each Start's first attempt; NFR-1, the median of the 27 reset-to-out intervals; the SaveRAM unchanged.
// Run lines: `npx playwright test dppt-starter-cycle` (about 36 minutes); `$env:QA_DPPT_VARIANT = "dp"` first for Diamond
// (about 52 minutes); `$env:QA_DPPT_RECORD = "off"` for a rerun without the window recorder if NFR-1 misses its margin.
import { expect, test, type Locator, type Page } from '@playwright/test'
import { emuHawkRunning, shotAll, step } from './driver'
import {
  ANCHORS, assertNoLeftovers, cancelHunt, CREATING, DIFFERS, dpptVariant, encountersSince, failOnHuntStop, followEmulator, HUNTING,
  LEGALITY, MISSED, parseLegality, parseTimes, qaMilestone, readScreen, readTile, SPECIES, stageDppt, starterCleanup, STARTERS,
  startStarterHunt, TIMES, waitHunt, type Flavor, type Legality, type Screen, type Starter, type Times
} from './dppt-starter'
import { assertLocalStores, cardWindow, rest, subscribe, teardown } from './milestones'
import { backendLog, MINUTE, saveOf, sha256, shutdown, startFrame, type Frame } from './static'

const VARIANT = dpptVariant(['pt', 'dp'] as const)
// The research doc's measured cycles (about 64 s on Platinum, 86 to 100 s on Diamond) set each Start's limit: 10 attempts
// and a launch, with a margin. The limits are NFR-1's: the built cycle measured 69.3 s on Platinum and 93.8 s on Diamond
// (2026-12-09), and the owner accepted those times.
const GAMES = {
  pt: { flavor: 'Pt' as Flavor, handle: 'Pt-Cycle', rom: 'Pt-Starter.nds', save: 'dppt.pt-briefcase', perStart: 14 * MINUTE, limit: 75, timeout: 55 },
  dp: { flavor: 'DP' as Flavor, handle: 'D-Cycle', rom: 'D-Starter.nds', save: 'dppt.d-lakefront', perStart: 21 * MINUTE, limit: 100, timeout: 75 }
}
const G = GAMES[VARIANT]
const COPY = `${G.handle}1`
const ANCHOR = ANCHORS[G.flavor]
const PER_STARTER = 10
const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))
const label = (s: Screen): string => `${s.screen}${s.tile ? ` (${s.tile.map}, ${s.tile.x}, ${s.tile.y})` : ''}`
const median = (v: number[]): number => {
  const s = [...v].sort((a, b) => a - b)
  return s.length % 2 === 1 ? s[(s.length - 1) / 2] : (s[s.length / 2 - 1] + s[s.length / 2]) / 2
}

/** FR-4 and FR-22: Launch Bot + Continue on the copy reaches the anchor tile, and the bot is offered no action; then one Cancel. */
async function launchAndContinue(admin: Page, pages: Record<string, Page>): Promise<void> {
  await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
  const launch = admin.getByTestId('top-level-action-Launch Bot + Continue')
  await expect(launch.locator(`option[value="${COPY}"]`), `${COPY} is not offered to Launch Bot + Continue`).toBeAttached({ timeout: 30_000 })
  await launch.locator('select').selectOption(COPY)
  await launch.getByRole('button', { name: 'Start', exact: true }).click()
  const card: Locator = admin.getByTestId('emulator-card-0')
  await expect(card).toBeVisible({ timeout: 5 * MINUTE })
  await expect.poll(async () => JSON.stringify(await readTile(G.flavor).catch(() => null)), { message: 'Launch Bot + Continue did not reach the anchor', timeout: 3 * MINUTE, intervals: [500] })
    .toBe(JSON.stringify(ANCHOR))
  step(`${COPY} continued onto the anchor ${JSON.stringify(ANCHOR)}`)
  const actions = await rest('GET', 'bot/getBotActions/0')
  expect([actions.status, actions.json], 'the actions offered to a bot on this flavor').toEqual([200, []])
  await expect(card.getByRole('button', { name: 'Run', exact: true }), 'the card offers an action').toHaveCount(0)
  await shotAll('01-continued', pages)
  await card.getByRole('button', { name: 'Cancel', exact: true }).click()
  await card.getByRole('button', { name: 'Yes', exact: true }).click()
  await expect(card).toHaveCount(0, { timeout: MINUTE })
  await expect.poll(emuHawkRunning, { message: 'EmuHawk still runs after the Cancel', timeout: MINUTE }).toBe(false)
  step('bot cancelled; no EmuHawk running')
}

type Attempt = { starter: Starter; legality: Legality; legalityAt: number; times: Times; timesAt: number }

/**
 * One Start for `starter`, run to 10 legality lines and cancelled. Every 250 ms it reads the log (each times and legality
 * line stamped with the poll that first saw it) and, until the first legality line, reads the screen back to back between
 * those log reads, for FR-12's trace.
 */
async function huntStarter(admin: Page, pages: Record<string, Page>, starter: Starter, milestone: string): Promise<Attempt[]> {
  const from = backendLog().length
  const { card } = await startStarterHunt(admin, G.flavor, [{
    game: G.handle, starter, milestone, trainerName: 'Spike', gender: 'Boy', rival: 'Barry', recordingName: G.handle
  }])
  const hunting = HUNTING.exec((await waitHunt(HUNTING, 1, MINUTE, from)).line)!
  expect(hunting.slice(1, 5), 'the wave line').toEqual([starter, '1', G.handle, COPY])

  const seenAt = new Map<number, number>()
  const trace: string[] = []
  const deadline = Date.now() + G.perStart
  while (true) {
    const log = backendLog().slice(from)
    failOnHuntStop(log)
    const fresh = log.find((l) => CREATING.test(l) || DIFFERS.test(l))
    if (fresh) throw new Error(`the staged save on ${COPY} was not continued: ${fresh.trim()}`)
    log.forEach((l, i) => {
      if (!seenAt.has(i) && (TIMES.test(l) || LEGALITY.test(l))) seenAt.set(i, Date.now())
    })
    const legalities = log.filter((l) => LEGALITY.test(l)).length
    if (legalities >= PER_STARTER) break
    if (Date.now() > deadline) throw new Error(`${legalities} of ${PER_STARTER} ${starter} attempts within ${G.perStart / MINUTE} minutes`)
    if (legalities > 0) {
      await sleep(250)
      continue
    }
    // Free to move on the anchor lasts from the continue's end to the starter macro's first A (W.5;H.A.4) plus the bot's
    // own reads, a few hundred ms at most: one read every 250 ms can miss it, so until the first legality line the screen
    // is read back to back between the log reads.
    const until = Date.now() + 250
    while (Date.now() < until) {
      const now = label(await readScreen(G.flavor))
      if (trace.at(-1) !== now) {
        trace.push(now)
        step(`trace ${starter}: ${now}`)
      }
    }
  }
  await shotAll(`02-${starter.toLowerCase()}`, pages)
  await cancelHunt(card)
  await expect.poll(emuHawkRunning, { message: 'EmuHawk still runs after the Cancel', timeout: MINUTE }).toBe(false)

  // FR-12: free to move on the anchor's map, then the battle opening, then the menu, on the first attempt. A read takes
  // about 100 ms and free on the anchor tile lasts a few frames, so the first free seen can be on a later tile of the walk
  // (Diamond, Piplup, 2026-12-09: FieldTask on the anchor, then FieldFree on the tile above).
  const free = trace.findIndex((t) => t.startsWith(`FieldFree (${ANCHOR.map}, `))
  const opening = trace.findIndex((t, i) => i > free && t === 'BattleStarting')
  const menu = trace.findIndex((t, i) => i > opening && t === 'BattleMenu')
  expect(free >= 0 && opening > free && menu > opening, `FR-12's order on the first ${starter} attempt: ${trace.join(' > ')}`).toBe(true)

  const log = backendLog().slice(from)
  failOnHuntStop(log)
  const at = (pattern: RegExp): number[] => log.flatMap((l, i) => (pattern.test(l) ? [i] : []))
  const times = at(TIMES)
  const legality = at(LEGALITY)
  expect([times.length, legality.length], `${starter}: times and legality lines`).toEqual([PER_STARTER, PER_STARTER])
  const missed = log.filter((l) => MISSED.test(l))
  step(`${starter}: ${missed.length} missed continue(s)${missed.length > 0 ? `: ${missed.map((l) => l.trim()).join(' | ')}` : ''}`)
  return times.map((t, n) => {
    expect(t < legality[n] && (n === 0 || legality[n - 1] < t), `${starter} attempt ${n + 1}: the times line is not between the legality lines`).toBe(true)
    return { starter, times: parseTimes(log[t]), timesAt: seenAt.get(t)!, legality: parseLegality(log[legality[n]]), legalityAt: seenAt.get(legality[n])! }
  })
}

test(`${VARIANT}-starter-cycle: 30 attempts, 10 per starter, from the staged save; the chosen starter each time, 30 PIDs, NFR-1, FR-12, FR-22`, async () => {
  test.setTimeout(G.timeout * MINUTE)
  const frame: Frame = { backend: null, app: null }
  let stopFollowing = async (): Promise<void> => undefined
  assertLocalStores()
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  try {
    assertNoLeftovers(G.flavor, STARTERS.map((s) => `QA ${G.flavor} ${s}`), [COPY])
    stageDppt(G.flavor, G.handle, G.rom, G.save)
    const staged = sha256(saveOf(COPY))
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }
    const milestones = {} as Record<Starter, string>
    for (const [i, s] of STARTERS.entries()) {
      milestones[s] = await qaMilestone(G.flavor, s)
      expect((await subscribe({ game: G.flavor, phase: milestones[s], gameName: G.handle })).status, `the ${s} card`).toBeLessThan(300)
      pages[s] = await cardWindow(frame.app!, `${G.flavor} — ${milestones[s]} (${G.handle})`, i === 0 ? 'card.webm' : `card-${i + 1}.webm`)
    }
    stopFollowing = followEmulator()

    await launchAndContinue(admin, pages)

    const firstStart = new Date().toISOString()
    const attempts: Attempt[] = []
    for (const s of STARTERS) attempts.push(...await huntStarter(admin, pages, s, milestones[s]))

    // NFR-3: the chosen starter every time, 30 different personality values.
    for (const a of attempts) {
      expect([a.legality.rec, a.legality.name, a.times.copy, a.times.starter], 'an attempt\'s names').toEqual([G.handle, a.starter, COPY, a.starter])
    }
    const pids = attempts.map((a) => a.legality.pid)
    expect(new Set(pids).size, 'two attempts gave the same PID').toBe(3 * PER_STARTER)
    step(`the bot's out times (s): ${JSON.stringify(attempts.map((a) => a.times.out))}`)

    // NFR-1: from the read before the reset (attempt n - 1's legality line) to the starter out (attempt n's times line).
    const intervals = attempts.flatMap((a, i) => (i % PER_STARTER === 0 ? [] : [(a.timesAt - attempts[i - 1].legalityAt) / 1000]))
    step(`NFR-1: ${intervals.length} reset-to-out intervals (s): ${JSON.stringify(intervals.map((v) => Math.round(v * 10) / 10))}; median ${median(intervals).toFixed(1)}`)
    // Soft: a miss fails the run at its end, after the save, shutdown and encounter checks below have run.
    expect.soft(median(intervals), `NFR-1: the median reset to the starter out on ${G.flavor}, in seconds`).toBeLessThan(G.limit)

    // No save in-game: the copy's SaveRAM is the staged one.
    expect(sha256(saveOf(COPY)), `${COPY}'s SaveRAM changed`).toBe(staged)
    await stopFollowing()
    await shutdown(frame, admin)

    const rows = encountersSince(firstStart)
    const expected = attempts.map((a) => [a.legality.pid, SPECIES[a.starter], false, G.handle, milestones[a.starter]].join(' '))
    expect(rows.map((r) => [r.pid, r.species, r.shiny, r.file, r.milestone].join(' ')).sort(), 'one encounters row per attempt').toEqual(expected.sort())
  } finally {
    await stopFollowing()
    await teardown(frame, starterCleanup)
  }
})
