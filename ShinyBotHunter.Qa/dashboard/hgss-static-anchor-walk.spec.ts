// hgss-static-anchor-walk (docs/specs/static-encounter-milestones.md, QA; #705): Static Encounter Run from off the anchor on
// the saved milestone QA Palkia at Sinjoh Ruins - Palkia. The walk to the anchor (16, 14), the turn to face up, one gated
// save there (FR-16 to FR-19), the first attempt to the circle and its result, the reset back onto the anchor facing up,
// and the second attempt. Run line: `npx playwright test hgss-static-anchor-walk`.
import { expect, test, type Page } from '@playwright/test'
import { runMacro, shotAll, step } from './driver'
import { X_ADDR, Y_ADDR } from './headbutt'
import {
  ATTEMPT, backendLines, backendLog, checkAttempt, failOnStop, LOCATIONS, MACROS, MINUTE, PALKIA, parseResult, parseRunLine,
  pristineSha, readSaveCounter, readTile, RESET, RESULT, RUN_LINE, runStatic, SAVED, saveOf, sha256, START_TILE, WALK, waitForLine,
  type Tile
} from './static'
import {
  assertLocalStores, cancelEventAndBot, cardWindow, launchHgss, putMilestone, rowsFor, shutdown, stageCopy, startFrame, subscribe,
  teardown, type Frame
} from './milestones'

const HANDLE = 'HG-StaticWalk'
const MILESTONE = 'QA Palkia'
// Milestone.Id of Sinjoh Ruins - Palkia, `<map>-static-<species>` (Data/HGSS/static-encounters.json).
const LOCATION = '522-static-484'
// The location's Anchor and Facing in static-encounters.json; the save's start tile is the same one (START_TILE).
const ANCHOR: Tile = { map: 522, x: 16, y: 14, facing: 'up' }
// Reading 5's start (docs/research/static-encounter-milestones.md): one step up onto (16, 13), on Giratina's walk, then
// two left onto (14, 13).
const OFF_ANCHOR: Tile = { map: 522, x: 14, y: 13, facing: 'left' }
// A pathfinder walk: M.<direction>.<coordinate>.<address> segments (PathfindingService.FormatMove). The exact walk is
// logged, not pinned: reading 5's came from the navigator, not Pathfind.
const WALK_MACRO = /^M\.\w+\.\d+\.\d+(;M\.\w+\.\d+\.\d+)*$/

const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))
const same = (a: Tile, b: Tile): boolean => JSON.stringify(a) === JSON.stringify(b)

test('Static Encounter from off the anchor: the walk to Sinjoh Ruins - Palkia\'s anchor, the turn, one save there, an attempt and a reset onto it', async () => {
  test.setTimeout(20 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Static.nds', save: 'hgss.qa-sinjoh' })
    const admin = await startFrame(frame)
    expect((await putMilestone({ game: 'HGSS', name: MILESTONE, location: LOCATION, gameFiles: [HANDLE], archived: false })).status, `${MILESTONE} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: MILESTONE, gameName: HANDLE })).status, 'the fixed card').toBeLessThan(300)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `HGSS — ${MILESTONE} (${HANDLE})`) }
    const card = await launchHgss(admin, HANDLE)
    expect(await readTile(), 'not the save\'s start tile').toEqual(START_TILE)

    // 1. Off the anchor, with the bot idle; then the save counter before Run.
    await runMacro(`M.Up.13.${Y_ADDR};M.Left.14.${X_ADDR}`)
    expect(await readTile(), 'not on (14, 13) facing left after the walk off the anchor').toEqual(OFF_ANCHOR)
    const counter = await readSaveCounter()
    step(`save counter before Run: ${counter}`)
    await shotAll('01-off-the-anchor', pages)
    const runStart = await runStatic(card, PALKIA, MILESTONE)

    // 2. The Run line (HgssStaticEncounterEvent.HuntAsync): a walk to the anchor, the anchor's facing, the walk from it.
    const run = parseRunLine(await waitForLine(RUN_LINE, 1, MINUTE))
    step(`the walk to the anchor: ${run.toAnchor}`)
    expect(run.toAnchor, 'the Run line\'s walk to the anchor is not a pathfinder walk').toMatch(WALK_MACRO)
    expect({ ...run, toAnchor: '' }, 'the Run line').toEqual({
      name: LOCATIONS[PALKIA], species: 484, circle: [20, 15], map: 522, toAnchor: '', facing: 'up', macro: MACROS[PALKIA]
    })

    // 3. The walk and the turn log nothing on success (HgssStaticStart.RunAsync, TurnAsync), so the tile is read, then the
    // log, every 250 ms until the log holds the save line; every new tile goes to steps.log. The save line is printed after
    // the save, the flush and the 10 s post-save wait, before the attempt's walk. A tile read before a log read that did not
    // hold the line was read before the line was written: the last such tile is where the turn (FR-18) left the player.
    let before: Tile | null = null
    const deadline = Date.now() + 3 * MINUTE
    while (true) {
      const tile = await readTile()
      if (before === null || !same(tile, before)) step(`tile ${JSON.stringify(tile)}`)
      const log = backendLog()
      if (log.some((l) => SAVED.test(l))) break
      failOnStop(log)
      if (Date.now() > deadline) throw new Error(`no save line within 3 minutes of the Run line; last tile ${JSON.stringify(tile)}`)
      before = tile
      await sleep(250)
    }
    expect(before, 'the last tile read before the save line: not the anchor facing up').toEqual(ANCHOR)
    const saved = SAVED.exec(await waitForLine(SAVED, 1, MINUTE))!.slice(1).map(Number)
    expect(saved, 'the save line: the anchor and the counter one higher than before Run').toEqual([522, 16, 14, counter + 1])
    await shotAll('02-saved-at-the-anchor', pages)

    // 4. Attempt 1: the walk reaches the circle (its script started, WalkAsync), and the result is Palkia.
    await waitForLine(ATTEMPT, 1, MINUTE)
    await waitForLine(WALK, 1, 2 * MINUTE)
    const result = parseResult(await waitForLine(RESULT, 1, 6 * MINUTE))
    expect([result.species, result.shiny], 'attempt 1\'s result').toEqual([484, false])

    // 5. The reset (ResetAsync) lands back on the anchor facing up. Polled from the result line, while the player is still on
    // the circle (20, 15), so the poll cannot pass early: the soft reset reads map -1, then the anchor shows through the
    // post-Continue wait (postContinueDelayMs) and Run's checks, after which the reset line is printed and attempt 2's walk
    // leaves at once. Its own wrong-tile stop fails the poll at once.
    const resetDeadline = Date.now() + 90_000
    let tile = await readTile()
    while (!same(tile, ANCHOR)) {
      failOnStop(backendLog())
      if (Date.now() > resetDeadline) throw new Error(`the reset did not land on the anchor within 90 s; last ${JSON.stringify(tile)}`)
      await sleep(250)
      tile = await readTile()
    }
    step('reset back on the anchor facing up')
    await waitForLine(RESET, 1, MINUTE)
    // Attempt 2: Run's checks passed after the reset.
    await waitForLine(ATTEMPT, 2, 90_000)
    await shotAll('03-attempt-2', pages)
    await cancelEventAndBot(card)

    // 6. The log: one Run line and one save, and the lines in order; attempt 1 whole (static.ts checkAttempt).
    const log = backendLog()
    expect(backendLines(RUN_LINE).length, 'not exactly one Run line').toBe(1)
    expect(backendLines(SAVED).length, 'not exactly one save at the anchor').toBe(1)
    const nth = (pattern: RegExp, n: number): number => log.flatMap((l, i) => (pattern.test(l) ? [i] : []))[n - 1]
    const order = [nth(RUN_LINE, 1), nth(SAVED, 1), nth(ATTEMPT, 1), nth(WALK, 1), nth(RESULT, 1), nth(RESET, 1), nth(ATTEMPT, 2)]
    step(`log lines: Run ${order[0]}, saved ${order[1]}, attempt 1 ${order[2]}, walk ${order[3]}, result ${order[4]}, reset ${order[5]}, attempt 2 ${order[6]}`)
    expect(order, 'the Run line, the save, attempt 1, its walk, its result, the reset and attempt 2 are not in that order').toEqual([...order].sort((a, b) => a - b))
    checkAttempt(log, 1)

    // 7. The save reached the SaveRAM, now that EmuHawk has exited; then one encounter row, Palkia.
    expect(sha256(saveOf(HANDLE)), `${HANDLE} SaveRAM still equals the pristine qa-sinjoh`).not.toBe(pristineSha())
    step(`${HANDLE} SaveRAM sha256 ${sha256(saveOf(HANDLE))} differs from the pristine copy`)
    await shutdown(frame, admin)
    const rows = rowsFor(HANDLE, MILESTONE, runStart)
    expect(rows.map((r) => [r.species, r.shiny]), `the encounter rows under ${MILESTONE}`).toEqual([['484', false]])
  } finally {
    await teardown(frame)
  }
})
