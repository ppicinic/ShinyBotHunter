import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLog, shotAll, step } from './driver'
import { ENCOUNTER, GAME, parseEncounter, START, waitDp, withHunt } from './dp-wild'
import { ASKING, checkTouches, gain, operator, readMon, setMon, startTraining, STAT_BOX, waitTrained, writeTextSpeedSlow } from './dp-training'
import { dpptVariant } from './dppt-starter'
import { cancelBot, HEAL_TRIP } from './milestones'
import { discordMode, expAt } from './rs-training'
import { battles } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

dpptVariant(['d', 'pt'] as const)
const HANDLE = `${GAME.handle}-TrainLearn`
// Pound 1, Scratch 10, Leer 43, Growl 45. One point short of target, so one battle gives every level.
const LEAD = GAME.flavor === 'DP'
  ? {
      name: 'Piplup', level: 7, target: 11, moves: [1, 45, 10, 43], pp: [35, 40, 35, 30],
      forget: 'Growl', learned: ['Bubble', '145'], declined: ['Water Sport', '346'], movesAfter: [1, 145, 10, 43]
    }
  : {
      name: 'Chimchar', level: 6, target: 9, moves: [10, 43, 1, 45], pp: [35, 30, 35, 40],
      forget: 'Pound', learned: ['Ember', '52'], declined: ['Taunt', '269'], movesAfter: [10, 43, 52, 45]
    }

const GAME_STATE = /\[GameState\] /
const LIST_CLOSED = /\[GameState\] the forget list to close after slot \d: /
const ANSWERED = /\[DpptLevelUp\] (.+ at BattleMoveLearnPrompt \d+), \d+ ms: confirmed by /

async function logTimeAfterForget(): Promise<void> {
  const closed = await waitDp(LIST_CLOSED, 1, 2 * MINUTE, 'the forget list closes')
  const from = Date.now()
  const log = backendLog()
  const seen = log.slice(0, log.indexOf(closed) + 1).filter((l) => GAME_STATE.test(l)).length
  await waitDp(GAME_STATE, seen + 1, 2 * MINUTE, 'the messages after the Forget end')
  step(`after the Forget the game state stayed unchanged for ${((Date.now() - from) / 1000).toFixed(1)} s at text speed SLOW. ` +
    'DpptLevelUp stops at 60 s; near 45 s means raising that to 90 s. 33 s was measured on Platinum')
}

test(`${HANDLE}: at text speed SLOW one battle gives ${LEAD.target - LEAD.level} levels, ${LEAD.learned[0]} learned over ${LEAD.forget} and ${LEAD.declined[0]} declined`, async () => {
  test.setTimeout(60 * MINUTE)
  await withHunt(HANDLE, GAME.rom, {}, async (s) => {
    expect(await discordMode(), 'the operator answers in Discord, so the backend is logged in').toBe(true)
    await writeTextSpeedSlow()
    const exp = expAt(LEAD.target) - 1
    await setMon(1, { level: LEAD.level, exp, moves: LEAD.moves, pp: LEAD.pp, attack: 250, speed: 200 })
    await shotAll('01-launched', s.pages)

    const from = backendLog().length
    await startTraining(s.card, { trainType: 'Standard', targetLevel: LEAD.target })
    const first = await operator(1, LEAD.forget)
    expect(ASKING.exec(first)!.slice(1), 'the first question').toEqual([LEAD.name, ...LEAD.learned])
    await logTimeAfterForget()
    const second = await operator(2, null)
    expect(ASKING.exec(second)!.slice(1), 'the second question').toEqual([LEAD.name, ...LEAD.declined])
    await waitTrained(1, 5 * MINUTE, 'one battle won', START)
    await shotAll('02-complete', s.pages)

    const trained = await readMon(1)
    step(`slot 1 at the end: ${JSON.stringify(trained)}`)
    await cancelBot(s.card)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(s.frame, s.admin)

    const lines = backendLog().slice(from)
    expect(lines.filter((l) => HEAL_TRIP.test(l)), 'no heal trip').toEqual([])
    expect(lines.filter((l) => ASKING.test(l)).length, 'two questions').toBe(2)
    const fought = battles(lines).filter((b) => b.some((l) => ENCOUNTER.test(l)))
    expect(fought.length, 'one battle').toBe(1)
    checkTouches('the battle', fought[0])
    expect(fought[0].flatMap((l) => STAT_BOX.exec(l)?.[1] ?? []), 'one A at each stat box of each level')
      .toEqual(Array(LEAD.target - LEAD.level).fill(['11', '13']).flat())
    expect(fought[0].flatMap((l) => ANSWERED.exec(l)?.[1] ?? []), 'the touches that answer: Forget at the first question, then Keep and Give up at the second').toEqual([
      'W.5;S.NewMove at BattleMoveLearnPrompt 21', 'W.5;S.DoNotLearn at BattleMoveLearnPrompt 21', 'W.5;S.DoNotLearnComplete at BattleMoveLearnPrompt 34'
    ])
    const wild = parseEncounter(fought[0].find((l) => ENCOUNTER.test(l))!)
    expect([trained.level, trained.exp, trained.moves], `level, experience and moves after ${wild.name} Lv ${wild.level}`)
      .toEqual([LEAD.target, exp + gain(wild), LEAD.movesAfter])
  })
})
