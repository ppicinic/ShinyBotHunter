import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLog, shotAll, step } from './driver'
import { ENCOUNTER, GAME, parseEncounter, RUN_TAKEN, waitDp, WALK_BATTLE, WALKING, withHunt } from './dp-wild'
import {
  ASKING, CAVE_RATE, checkTouches, FIGHT_TOUCH, gain, GATE_SAVE, MOVE, readCaveRate, readMon, RUNNING, setMon, startTraining, STAT_BOX, TRAINED_OVER, waitTrained,
  writeCaveRate, writeGuideMet, writeTrainersBeaten
} from './dp-training'
import { dpptVariant, readTile } from './dppt-starter'
import { cancelBot, CLEARING, HEAL_TRIP } from './milestones'
import { battles, SPIN_LINE } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

const PIPLUP = { name: 'Piplup', level: 7, exp: 310, learns: 145 }
const CHIMCHAR = { name: 'Chimchar', level: 6, exp: 230, learns: 52 }
const GAMES = {
  d: { handle: 'D-Train', rom: 'D-Starter.nds', lead: PIPLUP },
  p: { handle: 'P-Train', rom: 'P-Starter.nds', lead: PIPLUP },
  pt: { handle: 'Pt-Train', rom: 'Pt-Starter.nds', lead: CHIMCHAR }
}
const { handle, rom, lead } = GAMES[dpptVariant(['d', 'p', 'pt'] as const)]

const SEISMIC_TOSS = 69
const GROWL = 45
const CENTER = { map: 48, x: 8, y: 6 }
const AT_THE_NURSE = /\[Orchestrator\] State: HealAtPokemonCenter\s*$/
const HOMEWARD = /\[Orchestrator\] State: ReturnToStart\s*$/
const NURSE = /\[Navigator\] the nurse's script: A at .*, confirmed by .* \(sent: (\d)\)\s*$/

function checkFledOnTheWalk(what: string, lines: string[]): number {
  const starts = lines.flatMap((l, i) => (WALK_BATTLE.test(l) ? [i] : []))
  starts.forEach((start, i) => {
    const battle = lines.slice(start, starts[i + 1])
    const read = `${what}, battle ${i + 1}, its lines:\n${battle.join('\n')}`
    const found = [ENCOUNTER, RUNNING, RUN_TAKEN, TRAINED_OVER].map((p) => battle.flatMap((l, at) => (p.test(l) ? [at] : [])))
    expect(found.map((f) => f.length), `one encounter, one decision to run, one taken touch on RUN, one end: ${read}`).toEqual([1, 1, 1, 1])
    expect(found.flat(), `in that order: ${read}`).toEqual(found.flat().sort((a, b) => a - b))
    expect(RUNNING.exec(battle[found[1][0]])![1], read).toBe('the hunt only runs from battles here')
    expect(battle.filter((l) => FIGHT_TOUCH.test(l)), `no touch on FIGHT: ${read}`).toEqual([])
    expect(battle.slice(found[3][0]).some((l) => WALKING.test(l) || CLEARING.test(l)), `the walk is planned again, or was at its end: ${read}`).toBe(true)
  })
  step(`${what}: ${starts.length} battles, each fled and the walk planned again`)
  return starts.length
}

test(`${handle}: a heal trip out of Oreburgh Gate and back, then a battle fought to a level-up and a move into an open slot`, async () => {
  test.setTimeout(30 * MINUTE)
  await withHunt(handle, rom, { save: GATE_SAVE }, async (s) => {
    await writeGuideMet()
    await writeTrainersBeaten()
    await setMon(1, {
      level: lead.level, exp: lead.exp, moves: [SEISMIC_TOSS, GROWL, 0, 0], pp: [20, 1, 0, 0], hp: 50, maxHp: 200, speed: 200, defense: 250, spDef: 250
    })
    await writeCaveRate(100)
    await shotAll('01-launched', s.pages)

    await startTraining(s.card, { trainType: 'Standard', targetLevel: lead.level + 1 })
    const trip = await waitDp(HEAL_TRIP, 1, MINUTE, 'the heal trip starts')
    expect(HEAL_TRIP.exec(trip)!.slice(1), 'the heal trip: the name, HP, max HP and damaging PP').toEqual([lead.name, '50', '200', '20'])
    await waitDp(AT_THE_NURSE, 1, 8 * MINUTE, 'the walk to Oreburgh\'s Pokémon Center')
    expect(await readTile(GAME.flavor), 'the tile below the nurse').toEqual(CENTER)
    await shotAll('02-nurse', s.pages)
    await waitDp(HOMEWARD, 1, 2 * MINUTE, 'the nurse heals the party')
    const healed = await readMon(1)
    expect([healed.hp, healed.pp], 'HP and PP as the walk home starts').toEqual([200, [20, 40, 0, 0]])
    await waitDp(CLEARING, 1, 8 * MINUTE, 'the walk home')
    await waitTrained(2, 8 * MINUTE, 'one battle won at the hunting spot')
    await shotAll('03-complete', s.pages)

    const trained = await readMon(1)
    step(`slot 1 at the end: ${JSON.stringify(trained)}`)
    step(`the cave's encounter rate at the end: ${await readCaveRate()}; ${CAVE_RATE} is expected, as the game reads it again when the cave is entered`)
    await cancelBot(s.card)
    expect(fs.readFileSync(saveOf(handle)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(s.frame, s.admin)

    const log = backendLog()
    expect(log.filter((l) => HEAL_TRIP.test(l)).length, 'one heal trip').toBe(1)
    expect(log.filter((l) => ASKING.test(l)), 'an open slot asks nothing').toEqual([])
    const [nurse, home] = [AT_THE_NURSE, CLEARING].map((p) => log.findIndex((l) => p.test(l)))
    const [out, back] = [log.slice(0, nurse), log.slice(nurse, home + 1)]
    const goals = (lines: string[]): string[] => [...new Set(lines.flatMap((l) => WALKING.exec(l)?.[1] ?? []))]
    expect([goals(out), goals(back)], 'the goals of the two walks').toEqual([['Oreburgh City, indoors (8, 6)'], ['Oreburgh Gate 1F (16, 23)']])
    expect(checkFledOnTheWalk('the walk out', out), 'battles on the walk out: eleven cave tiles at rate 100 meet none about once in 280 runs').toBeGreaterThan(0)
    checkFledOnTheWalk('the walk home', back)
    const presses = back.flatMap((l) => NURSE.exec(l)?.[1] ?? [])
    expect(presses.length, 'the nurse\'s lines').toBeGreaterThan(0)
    step(`the nurse: ${presses.length} confirmed presses of A after the first, sent ${presses.join(' ')}`)

    const hunt = log.slice(home)
    expect(hunt.some((l) => SPIN_LINE.test(l)), 'the hunt goes on with Spin').toBe(true)
    const fought = battles(hunt).filter((b) => b.some((l) => ENCOUNTER.test(l)))
    expect(fought.length, 'one battle at the hunting spot').toBe(1)
    const turns = checkTouches('the fought battle', fought[0])
    expect(turns, 'three turns or more: Seismic Toss does the level\'s damage and nothing there has under 17 HP').toBeGreaterThanOrEqual(3)
    expect(fought[0].flatMap((l) => MOVE.exec(l)?.[1] ?? []), 'move 1 every turn').toEqual(Array(turns).fill('1'))
    expect(fought[0].flatMap((l) => STAT_BOX.exec(l)?.[1] ?? []), 'one A at each stat box').toEqual(['11', '13'])
    const wild = parseEncounter(fought[0].find((l) => ENCOUNTER.test(l))!)
    expect([trained.level, trained.exp, trained.moves], `level, experience and moves after ${wild.name} Lv ${wild.level}`)
      .toEqual([lead.level + 1, lead.exp + gain(wild), [SEISMIC_TOSS, GROWL, lead.learns, 0]])
  })
})
