import * as fs from 'fs'
import { expect, test, type Locator } from '@playwright/test'
import { backendLines, backendLog, clearMacro, dashboardState, readU32, runMacro, settle, shotAll, sleep, step } from './driver'
import {
  checkBattle, ENCOUNTER, FIELD_SYSTEM, flee, GAME, MILESTONE, OVER, parseEncounter, readClock, readRepel, readSlot, START, waitDp, withHunt, writeLead, writeRepel, type Scene
} from './dp-wild'
import { dpptVariant, readScreen, readTile } from './dppt-starter'
import { decodeMon } from './egg-pid'
import { cancelBot, phaseInfo, setAnchorHere } from './milestones'
import { discordMessages } from './rs-training'
import { battles, cancelEventAndBot, offered, SPIN_LINE, startWild } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

const VARIANT = dpptVariant(['clock', 'repel', 'ability', 'p', 'pt', 'pt-repel'] as const)
const { handle, rom } = VARIANT === 'p' ? { handle: 'P-Rates', rom: 'P-Starter.nds' } : { handle: `${GAME.handle}-Rates`, rom: GAME.rom }
const CROSSES_THE_HOUR = VARIANT === 'clock' || VARIANT === 'pt'
const EVENING = '2026-12-28T19:54:00'
const NIGHT = '2026-12-28T21:00:00'
const BOUNDARY = 20

type Species<T> = Record<string, T>
type Expected = { time: 'Day' | 'Night'; share: Species<number>; survive: number }
const everySpecies = <T>(value: T): Species<T> => Object.fromEntries(Object.keys(GAME.species).map((name) => [name.toLowerCase(), value]))
const SHARES: Record<'day' | 'night' | 'level3Only', Species<number>> = GAME.flavor === 'DP'
  ? { day: { starly: 0.5, bidoof: 0.5 }, night: { starly: 0.4, bidoof: 0.6 }, level3Only: { starly: 0.3, bidoof: 0.7 } }
  : { day: { starly: 0.5, bidoof: 0.5, kricketot: 0 }, night: { starly: 0.4, bidoof: 0.5, kricketot: 0.1 }, level3Only: { starly: 0.3, bidoof: 0.5, kricketot: 0.2 } }
const BY_DAY: Expected = { time: 'Day', share: SHARES.day, survive: 1 }
const BY_NIGHT: Expected = { time: 'Night', share: SHARES.night, survive: 1 }
const REPEL_LEVEL_6: Expected = { time: 'Night', share: everySpecies(0), survive: 0 }
const REPEL_LEVEL_3: Expected = { time: 'Night', share: SHARES.level3Only, survive: 0.5 }
const KEEN_EYE_LEVEL_7: Expected = { time: 'Night', share: { starly: 0.275 / 0.75, bidoof: 0.475 / 0.75 }, survive: 0.75 }

const KEEN_EYE = 51
const SPEED_THAT_ESCAPES = 30
const REPEL_STEPS = 100
const STEPS_WALKED = 6
const SPIN_MS = 60_000
const BATTLES = 4
const CARD_POLL = 150_000

type Shares = { live: boolean; timeOfDay: string | null; survive: number | null; share: Species<number | null>; reason: Species<string | null> }
async function readShares(): Promise<Shares> {
  const { json } = await phaseInfo(GAME.flavor, MILESTONE, handle)
  expect(json.location, `${MILESTONE} on ${handle}: its location's rows`).not.toBeNull()
  const names = (json.phaseInfo.pokemon as { name: string }[]).map((p) => p.name.toLowerCase())
  const rows = json.location.rows as { share: number | null; reason: string | null }[]
  return {
    live: json.live, timeOfDay: json.timeOfDay, survive: json.location.survive,
    share: Object.fromEntries(names.map((n, i) => [n, rows[i].share])), reason: Object.fromEntries(names.map((n, i) => [n, rows[i].reason]))
  }
}

const mapSpecies = <T, U>(of: Species<T>, to: (value: T) => U): Species<U> => Object.fromEntries(Object.entries(of).map(([name, value]) => [name, to(value)]))

async function expectShares({ pages }: Scene, { time, share, survive }: Expected, what: string, ms: number): Promise<void> {
  await expect.poll(async () => {
    const s = await readShares()
    return [s.live, s.timeOfDay, s.survive?.toFixed(3), mapSpecies(s.share, (n) => n?.toFixed(3) ?? null)]
  }, { message: `${what}: live, the time of day, the encounters kept, each species' share`, timeout: ms, intervals: [2000] })
    .toEqual([true, time, survive.toFixed(3), mapSpecies(share, (n) => n.toFixed(3))])
  const unmet = survive === 0 ? 'blocked by Repel' : 'morning and night only'
  expect((await readShares()).reason, `${what}: why a species has no share`).toEqual(mapSpecies(share, (n) => (n > 0 ? null : unmet)))
  if (survive === 0) {
    await expect(pages.card.locator('tbody tr'), `${what}: no row in the counts window`).toHaveCount(0, { timeout: CARD_POLL })
    return
  }
  for (const [name, expected] of Object.entries(share)) {
    const row = pages.card.locator('tbody tr', { hasText: new RegExp(name, 'i') })
    if (expected === 0) await expect(row, `${what}: no ${name} row in the counts window`).toHaveCount(0, { timeout: CARD_POLL })
    else await expect(row.getByTestId('row-share'), `${what}: ${name} in the counts window`).toHaveText(`${(expected * 100).toFixed(2)} %`, { timeout: CARD_POLL })
  }
}

async function anchorHere(): Promise<void> {
  const set = await setAnchorHere(0, MILESTONE, 0, 0, GAME.flavor)
  expect(set.status, `Set anchor here: ${set.text}`).toBe(200)
  expect(set.json.anchor, 'the anchor set').toMatchObject({ ...START, xRange: 0, yRange: 0 })
}

const spin = (s: Scene): Promise<string> => startWild(s.card, { mode: 'Spin' }, undefined, { milestone: MILESTONE })

async function cancelEvent(card: Locator): Promise<void> {
  await card.page().getByRole('button', { name: 'Bot Control', exact: true }).click()
  await card.getByRole('button', { name: 'Cancel', exact: true }).click()
  await card.getByRole('button', { name: 'Yes', exact: true }).click()
  await expect(offered(card)).toBeVisible({ timeout: MINUTE })
  step('event cancelled')
}

async function finish(s: Scene): Promise<void> {
  expect(fs.readFileSync(saveOf(handle)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
  await shutdown(s.frame, s.admin)
}

async function overTheHour(s: Scene): Promise<void> {
  const clock = await readClock()
  const minutes = BOUNDARY * 60 - (clock.hour * 60 + clock.minute)
  step(`the clock after the launch: ${JSON.stringify(clock)}, ${minutes} minutes to ${BOUNDARY}:00`)
  expect(minutes >= 3 && minutes <= 60, `the launch left ${minutes} minutes to ${BOUNDARY}:00, not 3 or more; set QA_CLOCK_START earlier`).toBe(true)
  const none = await readShares()
  expect([none.live, none.timeOfDay, none.survive, none.share], 'before the first hunt nothing was read').toEqual([false, null, null, everySpecies(null)])
  await expect(s.pages.card.getByTestId('row-share'), 'no share in the counts window before the first hunt').toHaveCount(0)
  await anchorHere()

  await spin(s)
  await expectShares(s, BY_DAY, 'by day', 2 * MINUTE)
  await shotAll('02-day', s.pages)
  await expect.poll(async () => (await readShares()).timeOfDay, { message: 'the hunt reads the night after 20:00', timeout: (minutes + 5) * MINUTE, intervals: [2000] }).toBe('Night')
  await expectShares(s, BY_NIGHT, 'by night, the same hunt', MINUTE)
  await shotAll('03-night', s.pages)
  await cancelEventAndBot(s.card, async () => expect(await readTile(GAME.flavor), 'the tile between the cancels is the start tile').toEqual(START))
  await finish(s)
}

async function withARepel(s: Scene): Promise<void> {
  const clock = await readClock()
  step(`the clock after the launch: ${JSON.stringify(clock)}`)
  expect(clock, 'the clock in RAM is the one the run set').toMatchObject({ year: 26, month: 12, day: 28, weekday: 1, hour: 21 })
  await anchorHere()
  expect(await readRepel(), 'no Repel in the save').toBe(0)
  await writeRepel(REPEL_STEPS)
  expect(await readRepel(), 'the Repel steps written').toBe(REPEL_STEPS)
  await runMacro(`M.Right.${START.x + 3}.${GAME.xPosition}:H.B.1;M.Left.${START.x}.${GAME.xPosition}`)
  await clearMacro()
  await expect.poll(async () => [await readTile(GAME.flavor), await readRepel()], { message: '3 tiles out and 3 back, counted by the game', timeout: 10_000, intervals: [250] })
    .toEqual([START, REPEL_STEPS - STEPS_WALKED])

  const turning = backendLog().length
  await spin(s)
  await waitDp(SPIN_LINE, 1, MINUTE, 'the first turn under the Repel')
  const since = Date.now()
  await expectShares(s, REPEL_LEVEL_6, 'a Repel, the level 6 starter first', MINUTE)
  await shotAll('02-all-blocked', s.pages)
  await settle(Math.max(0, SPIN_MS - (Date.now() - since)), 'measurement: 60 s of Spin under a Repel that blocks every level')
  const lines = backendLog().slice(turning)
  expect([lines.filter((l) => l.includes('[Spin]')).length, lines.filter((l) => l.includes('[DpptBattle]'))], 'one [Spin] line and no battle in the 60 s').toEqual([1, []])
  await cancelEvent(s.card)
  expect([await readTile(GAME.flavor), await readRepel()], 'Spin took no step and no Repel step').toEqual([START, REPEL_STEPS - STEPS_WALKED])

  await writeLead(1, { level: 3 })
  const from = backendLog().length
  const over = backendLines(OVER).length
  await spin(s)
  await expectShares(s, REPEL_LEVEL_3, 'the Repel trick, a level 3 starter first', 2 * MINUTE)
  await shotAll('03-repel-trick', s.pages)
  await waitDp(OVER, over + BATTLES, 6 * MINUTE, `${BATTLES} battles under the Repel`)
  battles(backendLog().slice(from)).slice(0, BATTLES).forEach((b, i) => checkBattle(b, i + 1))
  const levels = backendLines(ENCOUNTER, from).map((l) => parseEncounter(l).level)
  expect(levels.filter((l) => l !== 3), `only level 3 under the Repel: ${levels.join(' ')}`).toEqual([])
  await cancelEvent(s.card)
  expect(await readRepel(), 'the battles took no Repel step').toBe(REPEL_STEPS - STEPS_WALKED)
}

async function ontoTheFreeField(): Promise<void> {
  await settle(1000, 'a battle the last turn started leaves the free field')
  const screens = ['FieldFree', 'BattleMenu']
  await expect.poll(async () => screens.includes((await readScreen(GAME.flavor)).screen), { message: 'the free field or the battle menu', timeout: 30_000, intervals: [250] }).toBe(true)
  if ((await readScreen(GAME.flavor)).screen === 'BattleMenu') await flee()
}

async function snapshot(): Promise<{ repel: number; free: boolean; label: string }> {
  const { screen, tile, app } = await readScreen(GAME.flavor)
  const task = await readU32((await readU32(FIELD_SYSTEM)) + 0x10)
  const taskFunction = screen === 'FieldTask' && task !== 0 ? `0x${(await readU32(task + 4)).toString(16)}` : undefined
  const [repel, free] = [await readRepel(), screen === 'FieldFree']
  return { repel, free, label: JSON.stringify({ screen, tile: free ? undefined : tile, app, taskFunction, repel, bot: (await dashboardState())?.eventState }) }
}

async function lookAtARepelRunningOut(s: Scene): Promise<void> {
  try {
    await ontoTheFreeField()
    await writeLead(1, { level: 6 })
    await writeRepel(10)
    const from = backendLog().length
    const at = await startWild(s.card, { mode: 'Run', xRange: 3 }, undefined, { milestone: MILESTONE })
    let [last, shot, ended] = ['', false, 'neither a stop nor a battle in 90 s']
    const deadline = Date.now() + 90_000
    while (Date.now() < deadline) {
      const now = await snapshot()
      if (now.label !== last) step(`look: ${(last = now.label)}`)
      if (now.repel === 0 && !now.free && !shot) {
        shot = true
        await shotAll('04-look-repel-ran-out', s.pages)
      }
      if ((await dashboardState())?.eventState === 'Waiting') ended = 'the hunt stopped'
      else if (backendLines(OVER, from).length > 0) ended = 'the hunt went on, through a battle'
      else {
        await sleep(100)
        continue
      }
      break
    }
    step(`look: ${ended}; the Repel byte reads ${await readRepel()}`)
    await shotAll('05-look-end', s.pages)
    for (const line of backendLines(/\[(Run|DpptBattle|Orchestrator|BotService)\]|GameSnapshot/, from)) step(`look, the bot: ${line.trim()}`)
    await settle(10_000, 'a Discord message of the stop, if there is one')
    step(`look, on Discord: ${JSON.stringify(await discordMessages(at, handle))}`)
  } catch (e) {
    step(`look: not finished, and nothing is asserted on it: ${(e as Error).message}`)
  }
}

test(`${handle} (${VARIANT}): the counts window's shares follow the hour, a Repel and the first Pokémon`, async () => {
  test.setTimeout((CROSSES_THE_HOUR ? 25 : VARIANT === 'ability' ? 12 : 20) * MINUTE)
  await withHunt(handle, rom, { clock: CROSSES_THE_HOUR ? EVENING : NIGHT, location: '342-land' }, async (s) => {
    await shotAll('01-launched', s.pages)
    if (CROSSES_THE_HOUR) return overTheHour(s)
    if (VARIANT === 'ability') {
      await anchorHere()
      await writeLead(2, { level: 7, speed: SPEED_THAT_ESCAPES })
      expect(decodeMon(await readSlot(0)).ability, 'the first Pokémon has Keen Eye').toBe(KEEN_EYE)
      await spin(s)
      await expectShares(s, KEEN_EYE_LEVEL_7, 'a level 7 Starly with Keen Eye first', 2 * MINUTE)
      await shotAll('02-keen-eye', s.pages)
      await cancelEventAndBot(s.card)
      return finish(s)
    }
    await withARepel(s)
    if (VARIANT === 'repel') await lookAtARepelRunningOut(s)
    const idle = (await dashboardState())?.eventState === 'None'
    await (idle ? cancelBot : cancelEventAndBot)(s.card)
    await finish(s)
  })
})
