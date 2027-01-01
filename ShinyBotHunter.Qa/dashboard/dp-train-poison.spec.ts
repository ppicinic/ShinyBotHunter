import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLog, shotAll, step } from './driver'
import { checkBattle, ENCOUNTER, GAME, MILESTONE, OVER, parseEncounter, START, waitDp, WALKING, withHunt } from './dp-wild'
import { ASKING, BATTLER, checkTouches, gain, readMon, setMon, startTraining, TRAINED_OVER, waitTrained } from './dp-training'
import { dpptVariant, readTile } from './dppt-starter'
import { CLEARING, HEAL_TRIP } from './milestones'
import { expAt } from './rs-training'
import { battles, cancelEventAndBot, startWild } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

dpptVariant(['d', 'pt'] as const)
const HANDLE = `${GAME.handle}-TrainPoison`
const LEAD = GAME.flavor === 'DP' ? { name: 'Piplup', maxHp: 23, move: 1 } : { name: 'Chimchar', maxHp: 21, move: 10 }
const POISONED = { hp: 3, status: 8, speed: 200 }
const RUN = { mode: 'Run', xRange: 1 } as const
const CENTER = { map: 420, x: 8, y: 6 }

const POISON = /\[Navigator\] the poison message: A at .*, confirmed by .* \(sent: (\d)\)\s*$/
const POISON_ON_THE_WALK = /\[Navigator\] field script 2003 on the way to /
const AT_THE_NURSE = /\[Orchestrator\] State: HealAtPokemonCenter\s*$/
const HOMEWARD = /\[Orchestrator\] State: ReturnToStart\s*$/

function poisonAt(what: string, lines: string[]): number {
  const passed = lines.filter((l) => POISON.test(l))
  expect(passed.length, `${what}: one A passes the poison message; its lines:\n${passed.join('\n')}`).toBe(1)
  step(`${what}: the poison message passed, A sent ${POISON.exec(passed[0])![1]} time(s)`)
  return lines.indexOf(passed[0])
}

const met = (lines: string[]): string[][] => battles(lines).filter((b) => b.some((l) => ENCOUNTER.test(l))).map((b) => b.slice(0, b.findIndex((l) => TRAINED_OVER.test(l)) + 1))

test(`${HANDLE}: a poisoned first Pokémon at 3 HP in a Run hunt that trains, on the walk to heal, and in a Run hunt that does not train`, async () => {
  test.setTimeout(35 * MINUTE)
  await withHunt(HANDLE, GAME.rom, {}, async (s) => {
    await shotAll('01-launched', s.pages)

    const training = 'the Run hunt with training'
    await setMon(1, { ...POISONED, level: 9, exp: expAt(10) - 25, maxHp: LEAD.maxHp })
    await setMon(2, BATTLER)
    let from = backendLog().length
    await startTraining(s.card, { trainType: 'Switch', targetLevel: 10, switchSlot: 2, mode: RUN })
    await waitTrained(1, 10 * MINUTE, training, START)
    await shotAll('02-trained', s.pages)
    let lines = backendLog().slice(from)
    expect(lines.filter((l) => HEAL_TRIP.test(l) || ASKING.test(l)), `${training}: no heal trip and no question`).toEqual([])
    expect(lines.slice(poisonAt(training, lines)).some((l) => ENCOUNTER.test(l)), `${training}: a battle after the message; the poison ends within eight steps, and three seeks nearly always take fifteen`).toBe(true)
    met(lines).forEach((b, i) => checkTouches(`${training}, battle ${i + 1}`, b))
    let lead = await readMon(1)
    expect([lead.level, lead.status], `${training}: the first Pokémon's level and status`).toEqual([10, 0])

    const walk = 'the walk to heal'
    const exp = expAt(10) - 1
    await setMon(1, { ...POISONED, level: 9, exp, maxHp: LEAD.maxHp, attack: 250, moves: [LEAD.move, 0, 0, 0], pp: [35, 0, 0, 0] })
    from = backendLog().length
    await startTraining(s.card, { trainType: 'Standard', targetLevel: 10, mode: RUN })
    const trip = await waitDp(HEAL_TRIP, 1, MINUTE, 'the heal trip starts')
    expect(HEAL_TRIP.exec(trip)!.slice(1), 'the heal trip: the name, HP, max HP and damaging PP').toEqual([LEAD.name, '3', String(LEAD.maxHp), '35'])
    await waitDp(AT_THE_NURSE, 1, 8 * MINUTE, `${walk}, in Sandgem`)
    expect(await readTile(GAME.flavor), 'the tile below the nurse').toEqual(CENTER)
    await waitDp(HOMEWARD, 2, 2 * MINUTE, 'the nurse heals the party; the first hunt ended on one such line')
    lead = await readMon(1)
    expect([lead.hp, lead.status], 'HP and status as the walk home starts').toEqual([LEAD.maxHp, 0])
    await waitDp(CLEARING, 2, 8 * MINUTE, 'the walk home')
    await waitTrained(3, 8 * MINUTE, 'one battle won after the heal', START)
    await shotAll('03-healed-and-trained', s.pages)
    lines = backendLog().slice(from)
    const [nurse, home] = [AT_THE_NURSE, CLEARING].map((p) => lines.findIndex((l) => p.test(l)))
    const out = lines.slice(0, nurse)
    const passed = poisonAt(walk, lines)
    const script = out.findIndex((l) => POISON_ON_THE_WALK.test(l))
    expect(script > -1 && script < passed && passed < nurse, `${walk}: field script 2003 stops the walk, then the A, then the nurse:\n${out.join('\n')}`).toBe(true)
    expect(out.slice(passed).some((l) => WALKING.test(l)), `${walk}: planned again after the message`).toBe(true)
    const fought = met(lines.slice(home))
    expect(fought.length, 'one battle at the hunting spot').toBe(1)
    checkTouches('the battle after the heal', fought[0])
    const wild = parseEncounter(fought[0].find((l) => ENCOUNTER.test(l))!)
    lead = await readMon(1)
    expect([lead.level, lead.exp], `level and experience after ${wild.name} Lv ${wild.level}`).toEqual([10, exp + gain(wild)])

    const plain = 'the Run hunt without training'
    await setMon(1, POISONED)
    from = backendLog().length
    await startWild(s.card, RUN, async () => {
      await s.card.getByTestId('param-TrainType').locator('select').selectOption('None')
    }, { milestone: MILESTONE })
    const third = await waitDp(POISON, 3, 5 * MINUTE, `${plain}: the poison message`)
    const log = backendLog()
    const before = log.slice(0, log.lastIndexOf(third)).filter((l) => OVER.test(l)).length
    await waitDp(OVER, before + 1, 3 * MINUTE, `${plain}: a battle after the message, and its end`)
    await shotAll('04-hunting', s.pages)
    await cancelEventAndBot(s.card, async () => {
      const { hp, status } = await readMon(1)
      expect([hp, status], `${plain}: HP and status`).toEqual([1, 0])
    })
    expect(fs.readFileSync(saveOf(HANDLE)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(s.frame, s.admin)
    lines = backendLog().slice(from)
    poisonAt(plain, lines)
    battles(lines).filter((b) => b.some((l) => OVER.test(l))).forEach((b, i) => checkBattle(b, i + 1))
  })
})
