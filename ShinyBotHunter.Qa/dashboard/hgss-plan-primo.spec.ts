// hgss-plan-primo (docs/specs/static-encounter-milestones.md, "Plan steps" and QA; #719): a plan with a Static Encounter step.
// Plan QA Primo: rule Night -> Static Encounter on QA Slugma (Violet City - Primo's Slugma Egg); default Wild Encounter on QA
// Route 32 (Route 32 - Grass, PhaseTarget, hunted from its anchor, set on the save's tile (474, 294)). HG-PlanPrimo on
// hgss.qa-route32: five Pokémon, the egg not received. One launch and one fixed clock per variant (answer 5 on #705).
// `evening` (the default), 19:48 on a Sunday: the wild step until its first decision past 20:00, then the static step: the
// orchestrator's walk to Primo's tile (FR-27), the Primo event's own walk, which walks nowhere, the turn, one save on the
// anchor (FR-17 to FR-19) and the egg.
// `dawn`, 03:50 on the Monday after: the static step first; the walk, the save, one cycle to the hatch, the reset, and there
// the plan leaves (FR-29, FR-30) for the wild step, which walks back to Route 32 with no egg in the party. A fixed clock that
// went back across the reset fails the run naming E11 (answer 7).
// A battle on either walk in is filed under QA Slugma; a run with none passes and says FR-27's "an encounter on the walk is
// logged under it" was not exercised (answer 8).
// Run: `npx playwright test hgss-plan-primo`; `$env:QA_HGSS_VARIANT = "dawn"` for the second.
import { expect, test, type Locator, type Page } from '@playwright/test'
import { readMemory, shotAll, step } from './driver'
import { decodeMon } from './egg-pid'
import {
  assertLocalStores, cancelEventAndBot, cardWindow, clockConfig, launchHgss, PLAN_PICK, putMilestone, putPlan, readClock, rowsFor, seen,
  setAnchorHere, shutdown, stageCopy, startFrame, startPlan, subscribe, teardown, variant, WARP, WILD, writeLeadExtension,
  type Clock, type Frame, type Plan
} from './milestones'
import { dashboardState } from './rs-wild'
import { backendLog, failOnStop, MINUTE, readPartyCount, readSaveCounter, readSlot, readTile, SAVED, type Tile } from './static'

const which = variant(['evening', 'dawn'] as const)
const HANDLE = 'HG-PlanPrimo'
const R32 = { name: 'QA Route 32', location: '36-land' }
// Milestone.Id `<map>-static-<species>` of Violet City - Primo's Slugma Egg, and its Choice (Data/HGSS/static-encounters.json).
const SLUGMA = { name: 'QA Slugma', location: '158-static-218' }
const CHOICE = "Slugma (Primo's egg)"
const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']
const PLAN: Plan = {
  name: 'QA Primo',
  rules: [{ times: ['Night'], weekdays: [], arguments: { eventName: 'Static Encounter', phaseName: SLUGMA.name, staticEncounter: CHOICE } }],
  default: { eventName: WILD, phaseName: R32.name, targetType: 'PhaseTarget' },
  endWhenComplete: false
}
// hgss.qa-route32's tile (qa-automation.md, QA save files), and the static location's Anchor and Facing.
const SAVE_TILE: Tile = { map: 36, x: 474, y: 294, facing: 'up' }
const ANCHOR: Tile = { map: 158, x: 12, y: 12, facing: 'up' }
// windowContracts.ts phaseWindowTitle for a follows-the-hunt card.
const FOLLOWS_TITLE = `HGSS — ${HANDLE}`

// NavigatorEvent: FinishReturn's two reasons (ClearNavigation), and the return walk's start (ReturnToStart).
const ARRIVED = /\[Navigator\] Clearing navigation path \(arrived back at start\)/
const ALREADY = /\[Navigator\] Clearing navigation path \(already at start\)/
const RETURNING = /\[Navigator\] Returning to start map=(\d+) \((\d+),(\d+)\) from map=(\d+) \((\d+),(\d+)\)\s*$/
// BattleOrchestratorEvent, once a wild battle starts; OrchestratorEvent's state loop.
const BATTLE = /, isShiny: (True|False)\s*$/
const STATE = /\[Orchestrator\] State: (\w+)/
// HgssPrimoEggEvent.ExecuteWithResultAsync, the walk the static start is given.
const WALKING_IN = /\[PrimoEgg\] walking to the anchor at map 158, tile \(12, 12\) through the navigator\s*$/
// HgssPrimoEggEvent.GetEggAsync: the script's result after prompt 2, and the egg found in the party.
const OUTCOME = /\[PrimoEgg\] outcome (\d+) \(party count\)\s*$/
const EGG = /\[PrimoEgg\] egg in slot (\d+), pid=([0-9A-F]{8})\s*$/
// HgssEggHatch.HatchAsync, the hatched slot; HgssPrimoEggEvent.ExecuteWithResultAsync after its encounters row.
// HgssEggHatch.PressAsync, once the A at "Oh?" (its const A, `H.A.4`) is taken; the A on No is `W.5;H.A.4` and does not match.
const OH_A = /\[EggHatch\] H\.A\.4: /
const HATCH = /\[EggHatch\] slot (\d+): (.+) \(species (\d+)\), pid ([0-9A-F]{8})\s*$/
const HATCHED = /\[PrimoEgg\] Hatched (.+), shinyValue=(\d+), shiny=(True|False)\s*$/
// HgssPrimoEggEvent.PlanLeavesAsync, after the reset when the plan picks another step (FR-29).
const LEAVES = /\[PrimoEgg\] after the reset the clock reads (\w+) (\d+)h; the plan picks another step\s*$/
// Primo's script begun again: HgssEasyChatInput's word and confirm lines, HgssPrimoEggEvent.PromptAsync's variables line.
const PRIMO_SCRIPT = /\[EasyChat\]|\[PrimoEgg\] after prompt/

// milestones.ts readClock's address (LIVE_CLOCK, research R1). readClock refuses while the bot hunts, and FR-30's two reads
// fall inside the Primo cycle, so the seven u32 are read here: weekday 0 is Sunday, hour 0 to 23.
const LIVE_CLOCK = 0x021d1058
async function liveClock(): Promise<Clock> {
  const b = await readMemory(LIVE_CLOCK, 28)
  const [year, month, day, weekday, hour, minute, second] = [0, 1, 2, 3, 4, 5, 6].map((i) => b.readUInt32LE(4 * i))
  return { year, month, day, weekday, hour, minute, second }
}
const stamp = (c: Clock): string =>
  `${c.year}-${c.month}-${c.day} ${WEEKDAYS[c.weekday]} ${String(c.hour).padStart(2, '0')}:${String(c.minute).padStart(2, '0')}:${String(c.second).padStart(2, '0')}`
/** The clock, or a failure naming `what` when its bytes are no time (zero or half-written): never taken for E11. */
function plausible(c: Clock, what: string): Clock {
  const ok = c.year > 0 && c.month >= 1 && c.month <= 12 && c.day >= 1 && c.day <= 31 && c.weekday <= 6 && c.hour <= 23 && c.minute <= 59 && c.second <= 59
  if (!ok) throw new Error(`${what} is not a time: ${JSON.stringify(c)}`)
  return c
}
const later = (a: Clock, b: Clock): boolean => {
  const ka = [a.year, a.month, a.day, a.hour, a.minute, a.second]
  const kb = [b.year, b.month, b.day, b.hour, b.minute, b.second]
  const i = ka.findIndex((v, j) => v !== kb[j])
  return i !== -1 && ka[i] > kb[i]
}

type Seen = { line: string; at: number }
const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))
const same = (a: Tile, b: Tile): boolean => JSON.stringify(a) === JSON.stringify(b)
const heading = (page: Page): Locator => page.locator('.card-header-title')
const fields = (pattern: RegExp, line: string): string[] => pattern.exec(line)!.slice(1)
const entryName = async (): Promise<string> => (await dashboardState())?.name
/** The log index of the n-th line matching `pattern` (1-based), or undefined. */
const nth = (log: string[], pattern: RegExp, n: number): number => log.flatMap((l, i) => (pattern.test(l) ? [i] : []))[n - 1]

/**
 * The static step's walk in, from the `pickN`-th pick on: the orchestrator's walk from Route 32 through the Center's door to
 * (12, 12) (FR-27), then the Primo event's own walk, which walks nowhere, the turn and one save on the anchor at counter c0 + 1
 * (FR-17 to FR-19). Returns the arrival and how many battles the walk had.
 */
async function walkIn(pickN: number, c0: number, pages: Record<string, Page>): Promise<{ arrived: Seen; battles: number }> {
  const atPick = backendLog()
  const pickAt = nth(atPick, PLAN_PICK, pickN)
  const arrivedN = atPick.slice(0, pickAt).filter((l) => ARRIVED.test(l)).length + 1
  const arrived = await seen(ARRIVED, arrivedN, 15 * MINUTE)
  await shotAll(`walk-in-arrived-${which}`, pages)

  // The turn logs nothing on success (HgssStaticStart.TurnAsync), so the tile is read, then the log, every 250 ms until the log
  // holds the save line, as hgss-static-anchor-walk does. From the arrival the walk leg's last decision, the Primo event's walk
  // and the turn come first, then the save (up to 17.1 s to write), the flush and the 10 s post-save wait before the line: the
  // last tile read before a log read without the line is where the turn left the player.
  let before: Tile | null = null
  const deadline = Date.now() + 3 * MINUTE
  while (true) {
    const tile = await readTile()
    if (before === null || !same(tile, before)) step(`tile ${JSON.stringify(tile)}`)
    const log = backendLog()
    if (log.some((l) => SAVED.test(l))) break
    failOnStop(log)
    if (Date.now() > deadline) throw new Error(`no save line within 3 minutes of the arrival; last tile ${JSON.stringify(tile)}`)
    before = tile
    await sleep(250)
  }
  expect(before, 'the last tile read before the save line: not (12, 12) facing up').toEqual(ANCHOR)
  const saved = fields(SAVED, (await seen(SAVED, 1, MINUTE)).line).map(Number)
  expect(saved, 'the save line: the anchor and the counter one higher than before Run').toEqual([158, 12, 12, c0 + 1])

  const log = backendLog()
  const [arrivedAt, walkingAt, savedAt] = [nth(log, ARRIVED, arrivedN), nth(log, WALKING_IN, 1), nth(log, SAVED, 1)]
  expect([pickAt < arrivedAt, arrivedAt < walkingAt, walkingAt < savedAt], 'the pick, the arrival, the Primo event\'s walk and the save are not in that order')
    .toEqual([true, true, true])
  const walk = log.slice(pickAt, arrivedAt)
  // The orchestrator's walk (the D4b-1 amendment): from Route 32 to the anchor; the wild step ran up-down ±1 around (474, 294).
  const returning = walk.find((l) => RETURNING.test(l))
  expect(returning, 'no walk to the anchor after the pick').toBeDefined()
  const from = fields(RETURNING, returning!)
  expect(from.slice(0, 5), 'the walk to the anchor').toEqual(['158', '12', '12', '36', '474'])
  expect(['293', '294', '295'], `the walk to the anchor starts at y ${from[5]}`).toContain(from[5])
  // NavigatorEvent.WaitForWarpAsync through the Center's door: a wait to map 158 that ended there with the field free.
  const door = walk.filter((l) => WARP.test(l)).some((l) => {
    const [dest, on, rest] = fields(WARP, l)
    return dest.split('/').includes('158') && on === '158' && /Screen = FieldFree/.test(rest)
  })
  expect(door, '"through the door": no warp onto map 158 with the field free on the walk').toBe(true)
  // The Primo event's walk to (12, 12) from (12, 12): the navigator's short circuit, no walk.
  const primoWalk = log.slice(walkingAt, savedAt)
  expect(primoWalk.filter((l) => ALREADY.test(l)).length, '"walks nowhere": the Primo event\'s walk is not the navigator\'s "already at start"').toBe(1)
  expect(primoWalk.filter((l) => RETURNING.test(l)), '"walks nowhere": the Primo event\'s walk walked').toEqual([])
  const battles = walk.filter((l) => BATTLE.test(l)).length
  step(`battles on the walk in: ${battles}`)
  return { arrived, battles }
}

/**
 * FR-27's "an encounter on the walk is logged under it": every encounters row from the pick to the arrival is under QA Slugma,
 * one a battle, and none under QA Route 32. Read once the bot is gone, so every row is written. With no battle it is said, not
 * claimed (answer 8).
 */
function walkRows(sinceMs: number, arrived: Seen, battles: number): void {
  const since = new Date(sinceMs).toISOString()
  const within = (r: { at: number }): boolean => r.at <= arrived.at
  expect(rowsFor(HANDLE, R32.name, since).filter(within), `a ${R32.name} row on the walk to Primo`).toEqual([])
  expect(rowsFor(HANDLE, SLUGMA.name, since).filter(within).length, `the ${SLUGMA.name} rows on the walk against its ${battles} battles`).toBe(battles)
  if (battles === 0) step('FR-27\'s "an encounter on the walk is logged under it" was not exercised in this run: no battle on the walk')
}

test(`hgss-plan-primo ${which}: a plan's Static Encounter step on Primo's egg, the walk, one save, ${which === 'evening' ? 'the egg' : 'the leave after the reset and the walk back'}`, async () => {
  // evening about 30 minutes in all, dawn about 50 (one cycle about 13:45, primo-egg-hunt.md, plus the walks).
  test.setTimeout((which === 'evening' ? 30 : 50) * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-route32' })
    // Each variant's own fixed start: a Sunday evening, and 03:50 on a Monday.
    clockConfig(which === 'evening' ? '2026-11-29T19:48:00' : '2026-11-30T03:50:00')
    const admin = await startFrame(frame)
    for (const m of [R32, SLUGMA]) {
      expect((await putMilestone({ game: 'HGSS', name: m.name, location: m.location, gameFiles: [HANDLE], archived: false })).status, `${m.name} saved`).toBe(200)
    }
    expect((await putPlan('HGSS', PLAN)).status, 'PUT plan').toBe(204)
    expect((await subscribe({ game: 'HGSS', phase: R32.name, gameName: HANDLE, followsHunt: true })).status, 'the follows card').toBeLessThan(300)
    const follows = await cardWindow(frame.app!, FOLLOWS_TITLE)
    const pages: Record<string, Page> = { admin, follows }

    const card = await launchHgss(admin, HANDLE, { clock: true })
    expect(await readTile(), 'not hgss.qa-route32\'s tile').toEqual(SAVE_TILE)
    // The lead Metapod is at 1 HP on this save, as hgss-plan-night has it.
    await writeLeadExtension({ hp: 30 })
    const set = await setAnchorHere(0, R32.name, 0, 1)
    expect(set.status, `Set anchor here: ${set.text}`).toBe(200)
    expect(await readPartyCount(), 'the party before Run: not five, so no free slot').toBe(5)
    const c0 = await readSaveCounter()
    step(`save counter before Run: ${c0}`)
    const runClock = await readClock()
    const day = WEEKDAYS[runClock.weekday]
    await shotAll('01-launched', pages)

    if (which === 'evening') {
      const left = 20 * 60 - (runClock.hour * 60 + runClock.minute)
      expect(runClock.hour === 19 && left >= 4, `${stamp(runClock)} at Run leaves under 4 minutes of day; set QA_CLOCK_START earlier`).toBe(true)
      const runStart = await startPlan(card, PLAN.name)

      // The day picks the default, hunted from its anchor here.
      expect(fields(PLAN_PICK, (await seen(PLAN_PICK, 1, MINUTE)).line), 'the first pick').toEqual([PLAN.name, day, '19', R32.name])
      await expect(heading(follows), 'the follows window on the wild step').toHaveText(R32.name, { timeout: 30_000 })
      await shotAll('02-route32', pages)

      // "The wild step ends at 20:00": the first decision past 20:00 picks the static step, between battles.
      const pick2 = await seen(PLAN_PICK, 2, 20 * MINUTE)
      expect(fields(PLAN_PICK, pick2.line), 'the second pick').toEqual([PLAN.name, day, '20', SLUGMA.name])
      const atPick2 = backendLog()
      const before = atPick2.slice(0, atPick2.indexOf(pick2.line))
      expect(before.filter((l) => STATE.test(l)).at(-1), 'the last state before the switch').toMatch(/State: DecideOverworldAction/)
      expect(rowsFor(HANDLE, R32.name, runStart).length, `no encounter under ${R32.name} before 20:00; set QA_CLOCK_START earlier`).toBeGreaterThan(0)
      // FR-27: the card follows the step's milestone, and Bot Control names it (PlanEvent.BeginPickedStepAsync, before the walk).
      await expect(heading(follows), 'the follows window on the static step').toHaveText(SLUGMA.name, { timeout: 30_000 })
      await expect.poll(entryName, { message: 'Bot Control\'s entry', timeout: 30_000, intervals: [1000] }).toBe(`Plan ${PLAN.name}: ${SLUGMA.name}`)
      await shotAll('03-static-step', pages)

      const { arrived, battles } = await walkIn(2, c0, pages)
      expect(fields(OUTCOME, (await seen(OUTCOME, 1, 5 * MINUTE)).line), 'Primo\'s outcome').toEqual(['5'])
      expect(fields(EGG, (await seen(EGG, 1, 2 * MINUTE)).line)[0], 'the egg\'s slot').toBe('6')
      await shotAll('04-egg', pages)
      await cancelEventAndBot(card, async () => {
        expect(await readPartyCount(), 'the party after the egg').toBe(6)
      })
      const log = backendLog()
      expect(log.filter((l) => SAVED.test(l)).length, 'not exactly one save at the anchor').toBe(1)
      expect(log.filter((l) => LEAVES.test(l)), 'the plan left the static step').toEqual([])
      await shutdown(frame, admin)
      walkRows(pick2.at, arrived, battles)
    } else {
      expect(runClock.hour, `${stamp(runClock)} at Run is not in the 3 o'clock hour; check QA_CLOCK_START`).toBe(3)
      const runStart = await startPlan(card, PLAN.name)

      // The night picks the static step first, before any walk.
      const pick1 = await seen(PLAN_PICK, 1, MINUTE)
      expect(fields(PLAN_PICK, pick1.line), 'the first pick').toEqual([PLAN.name, day, '3', SLUGMA.name])
      await expect(heading(follows), 'the follows window on the static step').toHaveText(SLUGMA.name, { timeout: 30_000 })
      await expect.poll(entryName, { message: 'Bot Control\'s entry', timeout: 30_000, intervals: [1000] }).toBe(`Plan ${PLAN.name}: ${SLUGMA.name}`)
      const { arrived, battles } = await walkIn(1, c0, pages)
      expect(fields(OUTCOME, (await seen(OUTCOME, 1, 5 * MINUTE)).line), 'Primo\'s outcome').toEqual(['5'])
      expect(fields(EGG, (await seen(EGG, 1, 2 * MINUTE)).line)[0], 'the egg\'s slot').toBe('6')

      // Each cycle: the hatch, the reset back onto the anchor, the clock read on each side of it. The `[EggHatch] slot` line is
      // followed within about 50 ms by the soft reset (a 3-frame tap), faster than seen() polls, so the clock before the reset is
      // read at the A at "Oh?" (HgssEggHatch.HatchAsync, logged by PressAsync once taken), on the field about 15 s before the
      // reset, and the tile poll starts there too. FieldSystem then reads 0 through the 15 s softResetDelayMs and the title
      // screen (map -1), and the anchor shows from the Continue on, before the hook's own clock read. A cycle the hook keeps
      // (the reset landed before 04:00) begins Primo's script again.
      let cycle = 0
      while (true) {
        cycle++
        await seen(OH_A, cycle, 20 * MINUTE)
        const before = plausible(await liveClock(), `cycle ${cycle}: the clock read at the A at "Oh?"`)
        let reset = false
        const resetDeadline = Date.now() + 2 * MINUTE
        while (true) {
          const tile = await readTile()
          if (tile.map === -1) reset = true
          if (reset && same(tile, ANCHOR)) break
          failOnStop(backendLog())
          if (Date.now() > resetDeadline) throw new Error(`cycle ${cycle}: the reset did not land on (12, 12) facing up within 2 minutes (reset seen ${reset}); last ${JSON.stringify(tile)}`)
          await sleep(250)
        }
        const after = plausible(await liveClock(), `cycle ${cycle}: the clock read back on the anchor`)
        const hatch = fields(HATCH, (await seen(HATCH, cycle, MINUTE)).line)
        expect([hatch[0], hatch[2]], `cycle ${cycle}'s hatch: slot and species`).toEqual(['6', '218'])
        step(`cycle ${cycle}: the clock ${stamp(before)} at the A at "Oh?", ${stamp(after)} back on the anchor`)
        if (later(before, after)) throw new Error(`E11: the fixed clock went back across the soft reset (before ${stamp(before)}, after ${stamp(after)})`)
        expect(later(after, before), `cycle ${cycle}: the clock did not move on across the reset (${stamp(before)}, then ${stamp(after)})`).toBe(true)
        // The hook's line, or Primo's script begun again.
        const hatchedAt = nth(backendLog(), HATCHED, cycle)
        const decided = Date.now() + 2 * MINUTE
        let leaves = false
        while (true) {
          const log = backendLog()
          leaves = log.some((l) => LEAVES.test(l))
          if (leaves || log.slice(hatchedAt).some((l) => PRIMO_SCRIPT.test(l))) break
          failOnStop(log)
          if (Date.now() > decided) throw new Error(`cycle ${cycle}: neither the leave nor Primo's script within 2 minutes of the reset`)
          await sleep(250)
        }
        if (leaves) {
          // FR-30: the hook's own read, a moment after this one, is the leave line's hour, asserted below.
          step(`cycle ${cycle}: the plan left; the clock read back on the anchor ${stamp(after)}`)
          break
        }
        expect(after.hour, `cycle ${cycle}: Primo's script begun again with the clock at ${stamp(after)}`).toBe(3)
        step(`cycle ${cycle}: the reset landed before 04:00, so the hook kept the step`)
      }
      await shotAll('02-reset', pages)

      // The leave (FR-29): the hook's line, then the plan's pick of the default, with nothing of Primo's script after the last
      // hatch: no word entered, no prompt read.
      expect(fields(LEAVES, (await seen(LEAVES, 1, MINUTE)).line), 'the leave').toEqual([day, '4'])
      const pick2 = await seen(PLAN_PICK, 2, MINUTE)
      expect(fields(PLAN_PICK, pick2.line), 'the pick after the leave').toEqual([PLAN.name, day, '4', R32.name])
      const log = backendLog()
      const [lastHatched, leaveAt, pick2At] = [nth(log, HATCHED, cycle), nth(log, LEAVES, 1), nth(log, PLAN_PICK, 2)]
      expect([lastHatched < leaveAt, leaveAt < pick2At], 'the last hatch, the leave and the pick are not in that order').toEqual([true, true])
      expect(log.slice(lastHatched).filter((l) => PRIMO_SCRIPT.test(l)), 'Primo\'s script after the last hatch').toEqual([])
      await expect(heading(follows), 'the follows window back on the wild step').toHaveText(R32.name, { timeout: 30_000 })
      await expect.poll(entryName, { message: 'Bot Control\'s entry', timeout: 30_000, intervals: [1000] }).toBe(`Plan ${PLAN.name}: ${R32.name}`)

      // The walk back to QA Route 32's anchor, set on the save's tile.
      const arrivedBack = await seen(ARRIVED, log.slice(0, pick2At).filter((l) => ARRIVED.test(l)).length + 1, 15 * MINUTE)
      const backLog = backendLog()
      const back = backLog.slice(pick2At, backLog.indexOf(arrivedBack.line, pick2At)).find((l) => RETURNING.test(l))
      expect(back && fields(RETURNING, back), 'the walk back to Route 32').toEqual(['36', '474', '294', '158', '12', '12'])
      await shotAll('03-back-on-route32', pages)

      // "No egg in the party": five, each decoding as no egg (GET getParty may leave eggs out). The hook's leave saved nothing.
      await cancelEventAndBot(card, async () => {
        expect(await readPartyCount(), 'the party after the walk back').toBe(5)
        for (let i = 0; i < 5; i++) {
          const mon = decodeMon(await readSlot(i))
          expect([mon.checksumValid, mon.isEgg], `slot ${i + 1} (species ${mon.species}): checksum valid, not an egg`).toEqual([true, false])
        }
      })
      expect(backendLog().filter((l) => SAVED.test(l)).length, 'not exactly one save in the run: the leave saved').toBe(1)
      await shutdown(frame, admin)
      // Nothing hunts before the first pick, so the Run click bounds the walk's rows.
      walkRows(Date.parse(runStart), arrived, battles)
      expect(rowsFor(HANDLE, SLUGMA.name, runStart).filter((r) => r.species === '218').length, `the hatched Slugma rows under ${SLUGMA.name}`).toBe(cycle)
    }
  } finally {
    await teardown(frame)
  }
})
