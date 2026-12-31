import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLog, shotAll, step } from './driver'
import { ENCOUNTER, parseEncounter, withHunt, type Scene } from './dp-wild'
import {
  addMon, ASKING, BATTLER, checkTouches, FIGHT_TOUCH, gain, GATE_SAVE, readMon, setMon, startTraining, SWITCH_TRY, SWITCHED, waitTrained, type PartyMon
} from './dp-training'
import { dpptVariant } from './dppt-starter'
import { cancelBot, HEAL_TRIP } from './milestones'
import { expAt } from './rs-training'
import { battles } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

const GAMES = {
  d: { handle: 'D-TrainSwitch', rom: 'D-Starter.nds', slotOfSix: 5 },
  p: { handle: 'P-TrainSwitch', rom: 'P-Starter.nds', slotOfSix: 3 },
  pt: { handle: 'Pt-TrainSwitch', rom: 'Pt-Starter.nds', slotOfSix: 6 }
}
const { handle, rom, slotOfSix } = GAMES[dpptVariant(['d', 'p', 'pt'] as const)]
const TARGET = 10

const partyInRam = async (size: number): Promise<PartyMon[]> => {
  const party: PartyMon[] = []
  for (let slot = 1; slot <= size; slot++) party.push(await readMon(slot))
  return party
}

function checkSwitch(what: string, lines: string[], slot: number): void {
  const read = `${what}, its lines:\n${lines.join('\n')}`
  const tries = lines.flatMap((l) => (SWITCH_TRY.test(l) ? [SWITCH_TRY.exec(l)!.slice(1).map(Number)] : []))
  const switched = lines.findIndex((l) => SWITCHED.test(l))
  expect([[1], [1, 2]], `one switch, or a second after a first that did not land: ${read}`).toContainEqual(tries.map(([, n]) => n))
  expect(tries.map(([to]) => to), `every try is to slot ${slot}: ${read}`).toEqual(tries.map(() => slot))
  expect(lines.filter((l) => SWITCHED.test(l)).map((l) => SWITCHED.exec(l)!.slice(1)), `one switch that landed: ${read}`).toEqual([['Starly', String(tries.length)]])
  expect(switched < lines.findIndex((l) => FIGHT_TOUCH.test(l)), `the switch landed before the first touch on FIGHT: ${read}`).toBe(true)
  if (tries.length > 1) step(`${what}: the first switch did not land, the second did`)
  checkTouches(what, lines)
}

async function stage(s: Scene, n: number, slot: number, size: number, short: number, battlesWanted: number[]): Promise<void> {
  const what = `stage ${n}, the Battler in slot ${slot} of ${size}`
  const exp = expAt(TARGET) - short
  await setMon(1, { level: TARGET - 1, exp })
  const before = await partyInRam(size)
  const from = backendLog().length
  await startTraining(s.card, { trainType: 'Switch', targetLevel: TARGET, switchSlot: slot })
  await waitTrained(n, 10 * MINUTE, what)
  await shotAll(`0${n + 1}-stage-${n}`, s.pages)

  const lines = backendLog().slice(from)
  expect(lines.filter((l) => HEAL_TRIP.test(l) || ASKING.test(l)), `${what}: no heal trip and no question`).toEqual([])
  const fought = battles(lines).filter((b) => b.some((l) => ENCOUNTER.test(l)))
  expect(battlesWanted, `${what}: the battles it took`).toContain(fought.length)
  fought.forEach((b, i) => checkSwitch(`${what}, battle ${i + 1}`, b, slot))
  const wild = fought.map((b) => parseEncounter(b.find((l) => ENCOUNTER.test(l))!))
  const paid = wild.reduce((sum, w) => sum + gain(w, 2), 0)
  const after = await partyInRam(size)
  step(`${what}: ${wild.map((w) => `${w.name} Lv ${w.level}`).join(', ')} paid ${paid} to each; the party: ${JSON.stringify(after)}`)
  expect([after[0].level, after[0].exp], `${what}: the first Pokémon's level and experience`).toEqual([TARGET, exp + paid])
  expect([after[slot - 1].level, after[slot - 1].exp], `${what}: the Battler's level and experience`).toEqual([BATTLER.level, BATTLER.exp + paid])
  const others = (party: PartyMon[]): PartyMon[] => party.filter((_, i) => i !== 0 && i !== slot - 1)
  expect(others(after), `${what}: the others are as they were`).toEqual(others(before))
}

test(`${handle}: the Battler switched in from slot 2 of two, then from slot ${slotOfSix} of six, both paid`, async () => {
  test.setTimeout(25 * MINUTE)
  await withHunt(handle, rom, { save: GATE_SAVE }, async (s) => {
    await shotAll('01-launched', s.pages)
    await setMon(2, BATTLER)
    await stage(s, 1, 2, 2, 1, [1])
    for (const slot of [3, 4, 5, 6]) await addMon(slot, 2, slot === slotOfSix ? BATTLER : {})
    await stage(s, 2, slotOfSix, 6, 45, [2, 3])
    await cancelBot(s.card)
    expect(fs.readFileSync(saveOf(handle)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(s.frame, s.admin)
  })
})
