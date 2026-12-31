import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLog, shotAll, step } from './driver'
import { ENCOUNTER, GAME, parseEncounter, START, waitDp, withHunt } from './dp-wild'
import {
  addMon, ASKING, checkTouches, gain, operator, readMon, setMon, startTraining, STAT_BOX, SWITCHED, TRAINED_OVER, waitTrained, type PartyMon
} from './dp-training'
import { dpptVariant } from './dppt-starter'
import { cancelBot, HEAL_TRIP } from './milestones'
import { discordMode, expAt } from './rs-training'
import { battles } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

dpptVariant(['d', 'pt'] as const)
const HANDLE = `${GAME.handle}-TrainEvolve`
// Pound 1, Scratch 10, Leer 43, Growl 45. Neither starter is offered a move in battle at its evolution's level.
const STARTER = GAME.flavor === 'DP'
  ? {
      name: 'Piplup', evolved: 'Prinplup', species: 394, level: 16, moves: [1, 45, 10, 43], pp: [35, 40, 35, 30],
      forget: 'Scratch', offered: ['Metal Claw', '232'], movesAfter: [1, 45, 232, 43]
    }
  : {
      name: 'Chimchar', evolved: 'Monferno', species: 391, level: 14, moves: [10, 43, 1, 45], pp: [35, 30, 35, 40],
      forget: 'Pound', offered: ['Mach Punch', '183'], movesAfter: [10, 43, 183, 45]
    }
const BATTLER_SLOT = 3

const ASKED_OR_OVER = new RegExp(`${ASKING.source}|${TRAINED_OVER.source}`)
const ANSWERED = /\[DpptLevelUp\] (.+ at Evolution (?:21|35)|.+ on the evolution's forget list.*), \d+ ms: confirmed by /

async function readBoth(when: string): Promise<[PartyMon, PartyMon]> {
  const both: [PartyMon, PartyMon] = [await readMon(1), await readMon(BATTLER_SLOT)]
  step(`${when}: slot 1 ${JSON.stringify(both[0])}, slot ${BATTLER_SLOT} ${JSON.stringify(both[1])}`)
  return both
}

test(`${HANDLE}: the first Pokémon and the Battler both evolve after one battle, ${STARTER.offered[0]} learned by the first and declined by the second`, async () => {
  test.setTimeout(60 * MINUTE)
  await withHunt(HANDLE, GAME.rom, {}, async (s) => {
    expect(await discordMode(), 'the operator answers in Discord, so the backend is logged in').toBe(true)
    const exp = expAt(STARTER.level) - 1
    await setMon(1, { level: STARTER.level - 1, exp, moves: STARTER.moves, pp: STARTER.pp })
    await addMon(BATTLER_SLOT, 1, { attack: 250, defense: 250, speed: 250 })
    await shotAll('01-launched', s.pages)

    const from = backendLog().length
    await startTraining(s.card, { trainType: 'Switch', targetLevel: STARTER.level, switchSlot: BATTLER_SLOT })
    const first = await operator(1, STARTER.forget)
    expect(ASKING.exec(first)!.slice(1), 'the first question').toEqual([STARTER.evolved, ...STARTER.offered])
    if (!ASKING.test(await waitDp(ASKED_OR_OVER, 2, 5 * MINUTE, 'the second evolution\'s question'))) {
      await readBoth('the battle was over with one question')
      throw new Error(`the battle was over after one evolution's question; steps.log has both Pokémon as they are then (${STARTER.species} is evolved)`)
    }
    const second = await operator(2, null)
    expect(ASKING.exec(second)!.slice(1), 'the second question').toEqual([STARTER.evolved, ...STARTER.offered])
    await waitTrained(1, 5 * MINUTE, 'one battle won and two evolutions', START)
    await shotAll('02-complete', s.pages)

    const [lead, battler] = await readBoth('at the end')
    await cancelBot(s.card)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(s.frame, s.admin)

    const lines = backendLog().slice(from)
    expect(lines.filter((l) => HEAL_TRIP.test(l)), 'no heal trip').toEqual([])
    expect(lines.filter((l) => ASKING.test(l)).length, 'two questions').toBe(2)
    const fought = battles(lines).filter((b) => b.some((l) => ENCOUNTER.test(l)))
    expect(fought.length, 'one battle').toBe(1)
    checkTouches('the battle', fought[0])
    expect(fought[0].flatMap((l) => SWITCHED.exec(l)?.[1] ?? []), 'the Battler switched in once').toEqual([STARTER.name])
    expect(fought[0].flatMap((l) => STAT_BOX.exec(l)?.[1] ?? []), 'one A at each stat box, one level each').toEqual(['11', '13', '11', '13'])
    const down = 'Down on the evolution\'s forget list'
    expect(fought[0].flatMap((l) => ANSWERED.exec(l)?.[1] ?? []), 'the presses that answer: Yes, two Downs and A on slot 3, then No and Yes').toEqual([
      'T.A at Evolution 21', down, down, 'A on the evolution\'s forget list, slot 2', 'T.B at Evolution 21', 'T.A at Evolution 35'
    ])
    const wild = parseEncounter(fought[0].find((l) => ENCOUNTER.test(l))!)
    const paid = [STARTER.species, STARTER.level, exp + gain(wild, 2)]
    expect([lead, battler].map((mon) => [mon.species, mon.level, mon.exp]), `species, level and experience of both after ${wild.name} Lv ${wild.level}`).toEqual([paid, paid])
    expect([lead.moves, battler.moves], 'the moves of the first Pokémon and of the Battler; the other way round, the game evolved the Battler first')
      .toEqual([STARTER.movesAfter, STARTER.moves])
  })
})
