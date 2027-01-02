import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLines, backendLog, dashboardState, settle, shotAll, step } from './driver'
import { anchoredMilestone, GAME, MILESTONE, waitDp, walkTo, withHunt, type Scene } from './dp-wild'
import { GATE_SAVE, setMon, startTraining, trainersBeaten, writeGuideMet } from './dp-training'
import { dpptVariant, readTile } from './dppt-starter'
import { CLEARING, HEAL_TRIP } from './milestones'
import { discordMessages } from './rs-training'
import { cancelEventAndBot, startWild } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

const ON_A_WALK = dpptVariant(['d', 'pt'] as const) === 'pt'
const HANDLE = `${GAME.handle}-Trainer`
// The save was made by moving the player, so the cave's trainers are loaded only once the cave is entered by its door.
const OUTSIDE = { name: 'QA DP Outside', tile: { map: 45, x: 258, y: 749 } }
const BESIDE_HIS_SIGHT = { map: 258, x: 25, y: 22 }
const SEEN_AT = { map: 258, x: 24, y: 22 }

const STOP = /\[(?:DpptBattle|Navigator)\] stopped: (.+ then press Resume\.)/
const HOMEWARD = /\[Orchestrator\] State: ReturnToStart\s*$/
const BOT_LINE = /\[(Spin|Run|DpptBattle|DpptLevelUp|Navigator|GameState|Orchestrator)\]/

const sentenceAt = ({ x, y }: { x: number; y: number }): string => ON_A_WALK
  ? `${HANDLE}: the walk stopped. A trainer challenged the player on Oreburgh Gate 1F (${x}, ${y}). Finish the battle by hand, then press Resume.`
  : `${HANDLE}: a trainer challenged the player on Oreburgh Gate 1F (${x}, ${y}). The hunt is waiting: finish the battle by hand, then press Resume.`

async function startHealTrip(s: Scene): Promise<string> {
  await writeGuideMet()
  await setMon(1, { hp: 5, maxHp: 21, speed: 200 })
  const at = await startTraining(s.card, { trainType: 'Standard', targetLevel: 10 })
  const trip = await waitDp(HEAL_TRIP, 1, MINUTE, 'the heal trip starts')
  expect(HEAL_TRIP.exec(trip)!.slice(1, 4), 'the heal trip: the name, HP and max HP').toEqual(['Chimchar', '5', '21'])
  return at
}

async function startRunHunt(s: Scene): Promise<string> {
  await writeGuideMet()
  await setMon(1, { speed: 200 })
  await walkTo(s, OUTSIDE.name, OUTSIDE.tile)
  return startWild(s.card, { mode: 'Run', xRange: 1 }, undefined, { milestone: MILESTONE })
}

async function notPastHim(): Promise<void> {
  if (ON_A_WALK && backendLines(CLEARING).length > 0) throw new Error('the walk home ended and no trainer challenged the player')
}

test(`${HANDLE}: the trainer in Oreburgh Gate 1F challenges the player ${ON_A_WALK ? 'on the heal trip' : 'in a Run hunt'}, and the hunt parks`, async () => {
  test.setTimeout(30 * MINUTE)
  const before = ON_A_WALK ? undefined : (): void => {
    anchoredMilestone(HANDLE, OUTSIDE.name, OUTSIDE.tile)
    anchoredMilestone(HANDLE, MILESTONE, BESIDE_HIS_SIGHT)
  }
  await withHunt(HANDLE, GAME.rom, { save: GATE_SAVE, before }, async (s) => {
    expect(await trainersBeaten(), 'neither trainer of the cave is beaten').toEqual([false, false])
    await shotAll('01-launched', s.pages)
    const at = await (ON_A_WALK ? startHealTrip(s) : startRunHunt(s))

    const line = await waitDp(STOP, 1, ON_A_WALK ? 18 * MINUTE : 5 * MINUTE, 'the trainer\'s challenge parks the hunt', notPastHim, STOP)
    const tile = (await readTile(GAME.flavor))!
    const sentence = STOP.exec(line)![1]
    expect(sentence, 'the stop\'s sentence, with the place and the tile in RAM').toBe(sentenceAt(tile))
    const seenAt = ON_A_WALK ? [22, 23, 24].map((y) => ({ ...SEEN_AT, y })) : [SEEN_AT]
    expect(seenAt, 'the tile the trainer sees').toContainEqual(tile)
    if (ON_A_WALK) step(`stopped on the walk ${backendLines(HOMEWARD).length > 0 ? 'home' : 'out'}`)

    await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the hunt is Waiting', timeout: MINUTE, intervals: [500] }).toBe('Waiting')
    await expect(s.card.getByText('Resume', { exact: true }), 'the card offers Resume').toBeVisible({ timeout: MINUTE })
    await expect.poll(async () => (await discordMessages(at, sentence)).length, { message: 'the stop on Discord (is the backend logged into Discord?)', timeout: MINUTE, intervals: [5000] })
      .toBe(1)
    await settle(10_000, 'stability check: the parked hunt sends nothing')
    const log = backendLog()
    expect(log.slice(log.indexOf(line) + 1).filter((l) => BOT_LINE.test(l)), 'no line of the bot after its stop').toEqual([])
    expect((await discordMessages(at, sentence)).length, 'still one Discord message').toBe(1)
    await shotAll('02-parked', s.pages)

    await cancelEventAndBot(s.card)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(s.frame, s.admin)
  })
})
