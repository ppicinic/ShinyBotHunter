// hgss-plan-weekday (docs/specs/milestone-builder-rework.md, "Plans, as the owner redefined them"; #525 Q1b, #621 R8c2): C3b's
// midnight check, through Bot Control's Plan action. Plan QA Friday: a default, and a rule for Friday at any time, each a Wild
// Encounter step (PhaseTarget, no type, so hunted with its location's values) on a Living dex milestone ticked for the file; started at 23:50 on a Thursday. Before
// midnight the rule does not match and the default's step hunts; at the first decision past midnight the weekday and the hour
// have rolled together (research R2), the rule matches and its step walks to its anchor. One launch shows a weekday rule
// matching and not matching.
// `hg` (the default): HeartGold from the save's tile on Route 32, (474, 294): default QA Route 32 (Route 32 - Grass), Friday ->
// QA Route 30 (Route 30 - Grass). QA Route 32's anchor is set on the save's tile, so Thursday hunts there with no walk: the
// walk south to its generated anchor meets a story trigger.
// `ss`: SoulSilver from the qa-ss-route30 save's tile on Route 30, (556, 374): the two milestones swapped, so the default is the
// route the save stands on (default QA Route 30, Friday -> QA Route 32). Without the save it fails at once naming the missing file.
// QA Route 30's anchor is set first on (547, 304), up-down ±6, north of Youngster Joey: Route 30's generated spot (556, 376) is
// two tiles from the save's tile, and the walk there does not reach Joey's sight. The scenario walks there and back by macro, the walk
// the navigator took from the save's tile to (547, 304) in run 20261128-231844, with Joey's flag set for that walk only.
// `ss` also checks the trainer stop (#604), inside the default's step: on its walk Youngster Joey, unbeaten on the save, challenges on the step
// up to (552, 332) (docs/research/milestone-builder.md, "HeartGold and SoulSilver: a trainer's challenge during a navigator
// walk", R1). The bot logs `[Navigator] stopped: A trainer battle started on R30.`, sends that sentence once, parks in
// Waiting with only Resume, presses nothing, and the speech stays at its arrow; Resume during the speech parks again with no
// second message. The scenario then presses through the speech and wins, each press on the state it changes (R5), presses
// Resume, and the walk is planned again from the stop's tile to the anchor. `ss` starts at 23:45 to pay for the stop's minutes.
// The Fight and Quick Attack touches are sent again only while the same menu still reads 1 s later, 3 times at most; an A is
// never sent again.
// Before Run every other trainer is marked beaten by a RAM write, so Joey is the one trainer left unbeaten on the save: the
// walks also cross Youngster Mikey's and Bug Catcher Don's sight, and their two-Pokémon battles have no researched gates.
// `ss` ends at midnight's Friday pick, cancelled once its step's walk has found the overworld ready: on this save the Friday walk
// passes Lyra's one-time gatehouse scene (map script 1 on map 97), which the bot does not handle, so the Friday half has no
// SoulSilver run.
// Run: `npx playwright test hgss-plan-weekday`; `$env:QA_HGSS_VARIANT = "ss"` for SoulSilver.
import * as fs from 'fs'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { backendLog, dashboardState, emuHawkRunning, readParty, runMacro, shotAll, step } from './driver'
import {
  assertLocalStores, cancelEventAndBot, cardWindow, clockConfig, launchHgss, PLAN_PICK, putMilestone, putPlan, readClock, rowsFor,
  RUN_FROM, saveOf, seen, setAnchorHere, shutdown, stageCopy, startFrame, START_TILE, startPlan, subscribe, teardown, variant, WILD,
  writeLeadExtension, readRepel, writeRepel, type Clock, type Frame, type Plan
} from './milestones'
import { X_ADDR, Y_ADDR } from './headbutt'
import { beatEveryTrainerButJoey, markJoey, speechThenWin } from './joey'
import { RESUME } from './rs-training'
import { MINUTE, readTile } from './static'

const which = variant(['hg', 'ss'] as const)
// The generated anchors (milestones.json.gz, both versions): Route 32 - Grass (457, 391) left-right ±3, Route 30 - Grass
// (556, 376) left-right ±4.
const R32 = { name: 'QA Route 32', location: '36-land', at: ['36', '457', '391'], macro: /^M\.Right\.460\.\d+(:\S+)?;M\.Left\.454\.\d+$/ }
const R30 = { name: 'QA Route 30', location: '34-land', at: ['34', '556', '376'], macro: /^M\.Right\.560\.\d+(:\S+)?;M\.Left\.552\.\d+$/ }
// Route 32's anchor as the hg variant sets it on the save's tile.
const R32_HERE = { ...R32, at: ['36', '474', '294'], macro: /^M\.Up\.293\.\d+(:\S+)?;M\.Down\.295\.\d+$/ }
// Route 30's anchor as the ss variant sets it, north of Joey: Route 30's generated spot before #676, all grass and out of
// every trainer's sight.
const R30_NORTH = { ...R30, at: ['34', '547', '304'], macro: /^M\.Up\.298\.\d+(:\S+)?;M\.Down\.310\.\d+$/ }
type Stop = typeof R32
// Each version's night tables (milestones.json.gz): HG Route 32 Wooper, Rattata, Bellsprout, Mareep, Zubat; HG Route 30
// Spinarak, Rattata, Hoothoot; SS Route 30 Hoothoot, Rattata; SS Route 32 Wooper, Ekans, Bellsprout, Mareep, Zubat.
const CASES: Record<typeof which, { handle: string; rom: string; save: string; before: Stop; after: Stop; beforeNight: string[]; afterNight: string[] }> = {
  hg: {
    handle: 'HG-Weekday', rom: 'HG-Route32.nds', save: 'hgss.qa-route32', before: R32_HERE, after: R30,
    beforeNight: ['194', '19', '69', '179', '41'], afterNight: ['167', '19', '163']
  },
  ss: {
    handle: 'SS-Weekday', rom: 'Pokemon SoulSilver.nds', save: 'hgss.qa-ss-route30', before: R30_NORTH, after: R32,
    beforeNight: ['163', '19'], afterNight: ['194', '23', '69', '179', '41']
  }
}
const run = CASES[which]
const stepOf = (phaseName: string): Record<string, unknown> => ({ eventName: WILD, phaseName, targetType: 'PhaseTarget' })
const PLAN: Plan = { name: 'QA Friday', rules: [{ times: [], weekdays: ['Friday'], arguments: stepOf(run.after.name) }], default: stepOf(run.before.name), endWhenComplete: false }
const ARRIVED = /\[Navigator\] Clearing navigation path \(arrived back at start\)/
const BATTLE = /, isShiny: (True|False)\s*$/
const STATE = /\[Orchestrator\] State: (\w+)/
const FIELD_READY = /\[GameState\] the overworld ready: GameSnapshot \{ Screen = FieldFree/

const hhmm = (c: Clock): string => `${['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'][c.weekday]} ${c.hour}:${String(c.minute).padStart(2, '0')}`
const fields = (pattern: RegExp, line: string): string[] => pattern.exec(line)!.slice(1)

// --- ss: Youngster Joey on Route 30 (#604; research "HeartGold and SoulSilver: a trainer's challenge during a navigator walk") ---

// HgssNavigatorEvent.StopForTrainerAsync; ReturnToStartAsync's plan line.
const TRAINER_STOP = /\[Navigator\] stopped: A trainer battle started on (\w+)\. \((\d+), (\d+)\), (.*)$/
const RETURNING = /\[Navigator\] Returning to start map=(\d+) \((\d+),(\d+)\) from map=(\d+) \((\d+),(\d+)\)\s*$/
// R1: the challenge starts on the step from (552, 333) up to (552, 332); the tile read at the stop may still be the first.
const STOP_TILES = ['552,332', '552,333']

// The navigator's walk from the save's tile (556, 374) to (547, 304) in run 20261128-231844, in three macros, and its reverse.
const TO_NORTH = [
  `M.Right.558.${X_ADDR};M.Up.353.${Y_ADDR};M.Right.559.${X_ADDR};M.Up.333.${Y_ADDR}`,
  `M.Left.552.${X_ADDR};M.Up.326.${Y_ADDR};M.Left.550.${X_ADDR};M.Up.315.${Y_ADDR}`,
  `M.Left.548.${X_ADDR};M.Up.311.${Y_ADDR};M.Right.550.${X_ADDR};M.Up.304.${Y_ADDR};M.Left.547.${X_ADDR}`
]
const TO_SAVE = [
  `M.Right.550.${X_ADDR};M.Down.311.${Y_ADDR};M.Left.548.${X_ADDR};M.Down.315.${Y_ADDR}`,
  `M.Right.550.${X_ADDR};M.Down.326.${Y_ADDR};M.Right.552.${X_ADDR};M.Down.333.${Y_ADDR}`,
  `M.Right.559.${X_ADDR};M.Down.353.${Y_ADDR};M.Left.558.${X_ADDR};M.Down.374.${Y_ADDR};M.Left.556.${X_ADDR}`
]

/**
 * With the bot idle: QA Route 30's anchor set on (547, 304), up-down ±6, by a walk there and back with Joey's flag set and a
 * Repel so the walk starts no battle; both cleared again on the save's tile, out of Joey's sight.
 */
async function anchorNorthOfJoey(): Promise<void> {
  await markJoey(true)
  await writeRepel(250)
  expect(await readRepel(), 'the Repel steps after the write').toBe(250)
  for (const macro of TO_NORTH) await runMacro(macro)
  const north = await readTile()
  expect([north.map, north.x, north.y], 'the walk to (547, 304)').toEqual([34, 547, 304])
  const set = await setAnchorHere(0, R30_NORTH.name, 0, 6)
  expect(set.status, `Set anchor here: ${set.text}`).toBe(200)
  for (const macro of TO_SAVE) await runMacro(macro)
  const home = await readTile()
  expect([home.map, home.x, home.y], 'the walk back to the save\'s tile').toEqual([34, 556, 374])
  await writeRepel(0)
  expect(await readRepel(), 'the Repel steps after the write').toBe(0)
  await markJoey(false)
}

/**
 * The Thursday walk meets Joey: the stop line, Waiting with only Resume, one message, the speech held with nothing pressed,
 * Resume during the speech parking again, the scenario's win, then the real Resume and the walk planned again from the
 * stop's tile to the anchor.
 */
async function meetJoey(card: Locator, pages: Record<string, Page>, runStart: string): Promise<void> {
  const criterion = '"the walk stops for the trainer"'
  const stopLine = (await seen(TRAINER_STOP, 1, 5 * MINUTE)).line
  const [, map, x, y] = TRAINER_STOP.exec(stopLine)!
  expect(map, `${criterion}: the sentence's map`).toBe('R30')
  expect(STOP_TILES, `${criterion}: the stop's tile (${x}, ${y})`).toContain(`${x},${y}`)
  const at = backendLog().indexOf(stopLine)
  const parks = await speechThenWin(card, pages, runStart, at, criterion)

  // The real Resume: the leg planned again from where the player stands, to the anchor, with no new park.
  const returns = backendLog().filter((l) => RETURNING.test(l)).length
  await card.getByRole('button', { name: 'Run', exact: true }).click()
  step('Resume after the win')
  const again = RETURNING.exec((await seen(RETURNING, returns + 1, MINUTE, { waiting: true })).line)!
  expect(again.slice(1), '"the walk is planned again from where the player stands"').toEqual([...run.before.at, '34', '552', '332'])
  expect(backendLog().filter((l) => RESUME.test(l)).length, '"Resume after the win": a second park').toBe(parks)
}

test(`hgss-plan-weekday ${which}: Thursday ${which === 'ss' ? '23:45' : '23:50'} to Friday, a weekday rule not matching, then matching after midnight`, async () => {
  test.setTimeout(40 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  try {
    stageCopy(run.handle, { rom: run.rom, save: run.save })
    clockConfig(which === 'ss' ? '2026-12-03T23:45:00' : '2026-12-03T23:50:00')
    const admin = await startFrame(frame)
    for (const m of [run.before, run.after]) {
      expect((await putMilestone({ game: 'HGSS', name: m.name, location: m.location, gameFiles: [run.handle], archived: false })).status, `${m.name} saved`).toBe(200)
    }
    expect((await putPlan('HGSS', PLAN)).status, 'PUT plan').toBe(204)
    expect((await subscribe({ game: 'HGSS', phase: run.before.name, gameName: run.handle, followsHunt: true })).status, 'the follows card').toBeLessThan(300)
    const follows = await cardWindow(frame.app!, `HGSS — ${run.handle}`)
    const pages: Record<string, Page> = { admin, follows }

    const card = await launchHgss(admin, run.handle, { clock: true })
    const launchClock = await readClock()
    expect(launchClock.weekday === 4 && launchClock.hour === 23 && launchClock.minute <= 55,
      `${hhmm(launchClock)} at launch is not Thursday 23:55 or earlier; set QA_CLOCK_START earlier on that Thursday`).toBe(true)
    if (which === 'hg') {
      await writeLeadExtension({ hp: 30 })
      const set = await setAnchorHere(0, run.before.name, 0, 1)
      expect(set.status, `Set anchor here: ${set.text}`).toBe(200)
    } else {
      // No QA record of this save's party: logged, not written.
      step(`SoulSilver party: ${JSON.stringify(await readParty())}`)
      await beatEveryTrainerButJoey()
      await anchorNorthOfJoey()
    }
    await shotAll('01-launched', pages)

    const runStart = await startPlan(card, PLAN.name)
    // Thursday: the rule does not match, so the default's step: on HeartGold hunted on its anchor where the bot stands, on
    // SoulSilver walked to from the save's tile, past Youngster Joey.
    expect(fields(PLAN_PICK, (await seen(PLAN_PICK, 1, MINUTE)).line), 'the Thursday pick').toEqual([PLAN.name, 'Thursday', '23', run.before.name])
    const tile1 = fields(START_TILE, (await seen(START_TILE, 1, MINUTE)).line)
    expect(tile1.slice(0, 3), 'the default\'s step starts on the save\'s tile').toEqual(which === 'ss' ? ['34', '556', '374'] : run.before.at)
    let thursdayFrom = runStart
    if (which === 'ss') {
      expect(fields(RETURNING, (await seen(RETURNING, 1, 2 * MINUTE)).line), 'the Thursday walk')
        .toEqual([...run.before.at, '34', '556', '374'])
      await meetJoey(card, pages, runStart)
      thursdayFrom = new Date((await seen(ARRIVED, 1, 10 * MINUTE)).at).toISOString()
      expect(backendLog().filter((l) => TRAINER_STOP.test(l)), '"no second stop": the trainer stop lines').toHaveLength(1)
    }
    const from1 = RUN_FROM.exec((await seen(RUN_FROM, 1, 2 * MINUTE)).line)!
    expect([from1[1], from1[2]], `the first Run starts on ${run.before.name}'s anchor`).toEqual(run.before.at.slice(1))
    expect(from1[3], `${run.before.name}'s run line`).toMatch(run.before.macro)
    await expect(follows.locator('.card-header-title'), 'the follows window on the Thursday step').toHaveText(run.before.name, { timeout: 30_000 })

    // The first decision past midnight: Friday 0h picks the rule's step, which ends the default's hunt there, between battles.
    const pick2 = await seen(PLAN_PICK, 2, 20 * MINUTE)
    expect(fields(PLAN_PICK, pick2.line), 'the Friday pick').toEqual([PLAN.name, 'Friday', '0', run.after.name])
    const thursday = rowsFor(run.handle, run.before.name, thursdayFrom).filter((r) => r.at < pick2.at)
    expect(thursday.length, `no encounter at ${run.before.name}'s anchor before midnight (launched at ${hhmm(launchClock)}); set QA_CLOCK_START earlier`)
      .toBeGreaterThanOrEqual(1)
    for (const row of thursday) expect(run.beforeNight, `a ${row.species} at ${run.before.name}'s anchor on Thursday night`).toContain(row.species)
    const log = backendLog()
    const pick2At = log.indexOf(pick2.line)
    const before = log.slice(0, pick2At)
    expect(before.filter((l) => STATE.test(l)).at(-1), 'the last state before the switch').toMatch(/State: DecideOverworldAction/)
    expect(before.filter((l) => PLAN_PICK.test(l) && fields(PLAN_PICK, l)[3] === run.after.name), `a pick of ${run.after.name} before midnight`).toEqual([])
    const tile2 = fields(START_TILE, (await seen(START_TILE, before.filter((l) => START_TILE.test(l)).length + 1, MINUTE)).line)
    expect(tile2.slice(0, 2), `the Friday step starts on ${run.before.name}'s run line`).toEqual(run.before.at.slice(0, 2))

    if (which === 'ss') {
      // The Friday walk would meet Lyra's gatehouse scene (map script 1 on map 97): cancelled at the walk's first overworld
      // ready, before its first segment's macro has gone far.
      await seen(FIELD_READY, before.filter((l) => FIELD_READY.test(l)).length + 1, MINUTE)
      await cancelEventAndBot(card)
      expect(backendLog().slice(pick2At).filter((l) => /\[Navigator\] Warp to map/.test(l)), 'a warp on the Friday walk before the cancel').toEqual([])
    } else {
      const walk2 = fields(RETURNING, (await seen(RETURNING, before.filter((l) => RETURNING.test(l)).length + 1, MINUTE)).line)
      expect(walk2.slice(0, 5), 'the Friday walk').toEqual([...run.after.at, ...run.before.at.slice(0, 2)])
      const arrived = await seen(ARRIVED, before.filter((l) => ARRIVED.test(l)).length + 1, 15 * MINUTE)
      const battles = backendLog().filter((l) => BATTLE.test(l)).length
      await seen(BATTLE, battles + 3, 10 * MINUTE)
      const after = backendLog()
      const runs = after.slice(after.indexOf(arrived.line)).filter((l) => RUN_FROM.test(l)).map((l) => RUN_FROM.exec(l)!)
      expect([runs[0][1], runs[0][2]], `the first Run after the switch starts on ${run.after.name}'s anchor`).toEqual(run.after.at.slice(1))
      for (const r of runs) expect(r[3], `a Run line not on ${run.after.name}'s line`).toMatch(run.after.macro)
      await expect(follows.locator('.card-header-title'), 'the follows window on the Friday step').toHaveText(run.after.name, { timeout: 30_000 })
      expect((await dashboardState())?.name, 'Bot Control\'s entry').toBe(`Plan ${PLAN.name}: ${run.after.name}`)
      await shotAll('02-friday', pages)
      await cancelEventAndBot(card)
      const friday = rowsFor(run.handle, run.after.name, new Date(arrived.at).toISOString())
      expect(friday.length, `three rows under ${run.after.name} on Friday`).toBeGreaterThanOrEqual(3)
      for (const row of friday) expect(run.afterNight, `a ${row.species} at ${run.after.name}'s anchor on Friday night`).toContain(row.species)
    }

    expect(fs.readFileSync(saveOf(run.handle)).equals(fs.readFileSync(saveOf(run.handle) + '.bak')), 'the SaveRAM differs from its .bak').toBe(true)
    step('SaveRAM equals .bak')
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
