import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLines, backendLog, dashboardState, readU32, runMacro, settle, shotAll, step } from './driver'
import { ENCOUNTER, flee, GAME, waitDp, withHunt, type Scene } from './dp-wild'
import { idleInField, MOVE, readMon, RUNNING, setMon, startTraining, TRAINED_OVER } from './dp-training'
import { dpptVariant, readScreen } from './dppt-starter'
import { CLEARING, HEAL_TRIP } from './milestones'
import { discordMessages, writeLogged } from './rs-training'
import { cancelEventAndBot, SPIN_LINE } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

const LOST = dpptVariant(['d', 'pt', 'lost'] as const) === 'lost'
const HANDLE = `${GAME.handle}-Train${LOST ? 'Lost' : 'Faint'}`
const LEAD = GAME.flavor === 'DP' ? 'Piplup' : 'Chimchar'
// Noon: no Kricketot, whose Bide waits before it hits.
const NOON = '2026-12-28T12:00:00'
const FALSE_SWIPE = 206
// The wild Pokémon keeps 1 HP and its first hit takes all of ours. The Flee is rolled on the fainted Pokémon's Speed.
const FAINTS = { hp: 2, maxHp: 4, defense: 1, speed: 200, moves: [FALSE_SWIPE, 0, 0, 0], pp: [40, 0, 0, 0] }

const FLEE_TOUCH = /\[DpptBattle\] the touch on Flee, \d+ ms: confirmed by the question leaving /
const STOP = /\[DpptBattle\] stopped: (.+)$/
const SCRIPT_BATTLE_LOST = /\[GameState\] .*\bScript = 5,/
const AT_THE_NURSE = /\[Orchestrator\] State: HealAtPokemonCenter\s*$/
const HOMEWARD = /\[Orchestrator\] State: ReturnToStart\s*$/
const BOT_LINE = /\[(Spin|DpptBattle|DpptLevelUp|Navigator|GameState|Orchestrator)\]/

const FLEE_FAILED = `${HANDLE}: our Pokémon fainted and the one Flee failed: the game shows "Choose a Pokémon". `
  + 'The hunt is waiting: send out a Pokémon and finish the battle by hand, then press Resume.'
const BATTLE_LOST = `${HANDLE}: the battle was lost: the game goes to a black screen and then to the last Pokémon Center. `
  + 'The hunt is waiting: press A through the black screen and the nurse, and walk back to the hunting spot, then press Resume.'

const train = (s: Scene): Promise<string> => startTraining(s.card, { trainType: 'Standard', targetLevel: 10 })

function checkFaint(what: string, lines: string[], flees: number, over: number): void {
  expect([ENCOUNTER, FLEE_TOUCH, TRAINED_OVER, RUNNING].map((p) => lines.filter((l) => p.test(l)).length),
    `${what}: one encounter, ${flees} touches on Flee, ${over} ends, no run; its lines:\n${lines.join('\n')}`).toEqual([1, flees, over, 0])
  expect(lines.some((l) => MOVE.test(l)), `${what}: our Pokémon fought before it fainted`).toBe(true)
}

async function parked(s: Scene, at: string, sentence: string): Promise<void> {
  const line = await waitDp(STOP, 1, 5 * MINUTE, 'the faint parks the hunt', undefined, STOP)
  expect(STOP.exec(line)![1].trim(), 'the stop\'s sentence').toBe(sentence)
  await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the hunt is Waiting', timeout: MINUTE, intervals: [500] }).toBe('Waiting')
  await expect(s.card.getByText('Resume', { exact: true }), 'the card offers Resume').toBeVisible({ timeout: MINUTE })
  await expect.poll(async () => (await discordMessages(at, sentence)).length, { message: 'the stop on Discord (is the backend logged into Discord?)', timeout: MINUTE, intervals: [5000] })
    .toBe(1)
  await settle(10_000, 'stability check: the parked hunt sends nothing')
  const log = backendLog()
  expect(log.slice(log.indexOf(line) + 1).filter((l) => BOT_LINE.test(l)), 'no line of the bot after its stop').toEqual([])
  expect((await discordMessages(at, sentence)).length, 'still one Discord message').toBe(1)
}

if (LOST) {
  test(`${HANDLE}: the only Pokémon faints, and the lost battle parks the hunt`, async () => {
    test.setTimeout(15 * MINUTE)
    await withHunt(HANDLE, GAME.rom, { clock: NOON }, async (s) => {
      await setMon(1, FAINTS)
      await writeLogged('party count', (await readU32(GAME.anchor)) + GAME.partyCount, Buffer.from([1]))
      await shotAll('01-launched', s.pages)
      const from = backendLog().length
      await parked(s, await train(s), BATTLE_LOST)
      await shotAll('02-parked', s.pages)
      const lines = backendLog().slice(from)
      checkFaint('the lost battle', lines, 0, 0)
      expect(lines.some((l) => SCRIPT_BATTLE_LOST.test(l)), 'the battle\'s script 5 in the log').toBe(true)
      await cancelEventAndBot(s.card)
      expect(fs.readFileSync(saveOf(HANDLE)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
      await shutdown(s.frame, s.admin)
    })
  })
} else {
  test(`${HANDLE}: a faint fled, healed and hunted on, then a faint whose Flee fails, parked and resumed`, async () => {
    test.setTimeout(30 * MINUTE)
    await withHunt(HANDLE, GAME.rom, { clock: NOON }, async (s) => {
      await setMon(1, FAINTS)
      await setMon(2, { speed: 200 })
      await shotAll('01-launched', s.pages)

      let from = backendLog().length
      await train(s)
      const trip = await waitDp(HEAL_TRIP, 1, 5 * MINUTE, 'the faint, then the heal trip')
      expect(HEAL_TRIP.exec(trip)!.slice(1, 4), 'the heal trip: the name, HP and max HP').toEqual([LEAD, '0', '4'])
      const log = backendLog()
      checkFaint('the fled faint', log.slice(from, log.indexOf(trip)), 1, 1)
      const seeks = backendLines(SPIN_LINE).length
      await waitDp(AT_THE_NURSE, 1, 8 * MINUTE, 'the walk to the nurse')
      await waitDp(HOMEWARD, 1, 2 * MINUTE, 'the nurse heals the party')
      const healed = await readMon(1)
      expect([healed.hp, healed.pp[0]], 'HP and PP as the walk home starts').toEqual([4, 40])
      await waitDp(CLEARING, 1, 8 * MINUTE, 'the walk home')
      await waitDp(SPIN_LINE, seeks + 1, MINUTE, 'the hunt goes on: a new [Spin] line')
      await shotAll('02-healed', s.pages)

      await idleInField(s.card)
      await setMon(1, { speed: 0 })
      from = backendLog().length
      await parked(s, await train(s), FLEE_FAILED)
      checkFaint('the faint whose Flee fails', backendLog().slice(from), 1, 0)
      await shotAll('03-parked', s.pages)

      step('the scenario sends out the Starly and runs')
      await runMacro('S.192.32.3;W.20;S.128.80.3')
      await expect.poll(async () => (await readScreen(GAME.flavor)).screen, { message: 'the battle menu with the Starly out', timeout: MINUTE, intervals: [250] }).toBe('BattleMenu')
      await flee()
      const resumed = backendLog().length
      await s.card.getByRole('button', { name: 'Run', exact: true }).click()
      step('Resume run')
      const again = await waitDp(HEAL_TRIP, 2, MINUTE, 'the heal trip after Resume', undefined, STOP)
      expect(HEAL_TRIP.exec(again)!.slice(1, 4), 'the heal trip after Resume: the name, HP and max HP').toEqual([LEAD, '0', '4'])
      const after = backendLog().slice(resumed)
      expect(after.slice(0, after.indexOf(again)).filter((l) => SPIN_LINE.test(l) || ENCOUNTER.test(l)), 'no seek between Resume and the heal trip').toEqual([])
      await shotAll('04-resumed', s.pages)

      await cancelEventAndBot(s.card)
      expect(fs.readFileSync(saveOf(HANDLE)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
      await shutdown(s.frame, s.admin)
    })
  })
}
