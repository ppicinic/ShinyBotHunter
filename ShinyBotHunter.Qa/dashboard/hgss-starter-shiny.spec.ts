// hgss-starter-shiny: the older HGSS starter hunt from its new saves to a shiny found, saved and alerted on HeartGold, then on SoulSilver.
// Run: npx playwright test hgss-starter-shiny (about 50 minutes at 8 DS emulators); every phase is written to steps.log.
import * as fs from 'fs'
import * as path from 'path'
import { expect, test } from '@playwright/test'
import { mongo, shotAll, step } from './driver'
import { cancelHunt, followEmulator, recordsInSave } from './dppt-starter'
import {
  alertTitles, armFreeze, caughtCount, failOnCrash, HG, installStarterCheat, killOwn, mark, messagesSince, ownEmuHawks, readTrainer, saveRamDir, setUp,
  shinyRead, shinyRows, spids, SS, starterSeed, startHunt, STARTERS, STATE, stateDoc, stoppedWithError, tearDown, until, watch
} from './hgss-starter'
import { config } from './milestones'
import { discordMode } from './rs-training'
import { hex8, MINUTE, shutdown, type Frame } from './static'

const NEW_SAVE_STOP = 'did not end on a saved new game'
const ERROR = 'stopped with an error.'
const CRASH = `Event 'HGSS Shiny Starter Hunt' crashed`
const frame: Frame = { backend: null, app: null }
let stopFollowing = async (): Promise<void> => undefined
const exists = (file: string): boolean => fs.existsSync(file)
const romOf = (copy: string): string => path.join(config().romDir, `${copy}.nds`)
const saveOf = (copy: string): string => path.join(saveRamDir(), `${copy}.SaveRAM`)
const stateCount = (query: string): number => mongo(`db.PhaseStates.countDocuments({ ...${STATE}, ${query} })`)
const newSaveStops = (since: number): string[] => messagesSince(since, '').filter((e) => `${e.Message}\n${e.Exception ?? ''}`.includes(NEW_SAVE_STOP))
  .map((e) => `${e.Message} ${(e.Exception ?? '').split(/\r?\n/)[0]}`)
function failOnStops(since: number): void {
  const stops = [...newSaveStops(since), ...messagesSince(since, ERROR).map((e) => `${e.Message} ${(e.Exception ?? '').split(/\r?\n/)[0]}`)]
  if (stops.length > 0) throw new Error(`a copy stopped: ${stops.join(' | ')}`)
  failOnCrash(since)
}

test.afterEach(async () => {
  await stopFollowing()
  await tearDown(frame)
})

test('hgss-starter-shiny: new saves on both games, a frozen-RNG shiny found, saved and alerted on each, and a SoulSilver copy retired by a fault', async () => {
  test.setTimeout(80 * MINUTE)
  const launched = new Set<number>()
  const allGone = (): Promise<true> => until('no EmuHawk of this run', 3 * MINUTE, () => (ownEmuHawks().length === 0 ? true : null), [2000])
  try {
    const { admin, n } = await setUp(frame)
    expect(await discordMode(), 'the backend is not logged in to Discord, so the alerts cannot be read').toBe(true)
    stopFollowing = followEmulator()

    step(`stage 0, the new save: the hunt makes ${HG}1..${n} and a new save in each (about 6 minutes at 8)`)
    const { card, from } = await startHunt(admin)
    await until('PhaseStates State 1 (stage 0 done)', 12 * MINUTE, () => {
      failOnStops(from)
      const listedBeforeState = ownEmuHawks()
      if (stateDoc()?.State === 1) return 1
      for (const e of listedBeforeState) launched.add(e.pid)
      return null
    }, [5000])
    step(`stage 0 done: ${launched.size} EmuHawks ran on the copies`)
    expect(launched.size, 'EmuHawks launched in stage 0').toBe(n)
    expect(newSaveStops(from), 'a CreateNewSave stop in stage 0').toEqual([])
    for (let id = 1; id <= n; id++) {
      for (const file of [romOf(`${HG}${id}`), saveOf(`${HG}${id}`)]) expect(exists(file), `stage 0 did not make ${file}`).toBe(true)
    }
    await shotAll('01-stage0-done', { admin })

    step(`run A: every new HeartGold save loads to the starter screen and reads three previews`)
    await until(`${n} EmuHawks on ${HG}1..${n}, each with 3 SPID lines`, 5 * MINUTE, () => {
      failOnCrash(from)
      const roms = new Set(ownEmuHawks().map((e) => e.rom))
      return roms.size === n && Array.from({ length: n }, (_, i) => spids(from, `${HG}${i + 1}`).length >= 3).every((ok) => ok) ? true : null
    }, [2000])
    expect(messagesSince(from, ERROR).map((e) => e.Message), 'a copy stopped with an error in stage 1').toEqual([])
    const hgTrainer = await until(`${HG}1's trainer from its starter previews on position 0`, 2 * MINUTE, () => readTrainer(`${HG}1`, from), [500])
    await cancelHunt(card)
    await allGone()
    const hg = starterSeed(hgTrainer.tid, hgTrainer.sid)
    installStarterCheat(`${HG}1`, hg.seed)

    step(`run B: ${HG}1 armed; its shiny is found, saved and alerted, then stage 2 makes the SoulSilver saves`)
    const runB = await startHunt(admin)
    await armFreeze(`${HG}1`, hg.seed, runB.from, n)
    const hgShiny = await shinyRead(`${HG}1`, hg.pid, runB.from)
    await expect.poll(async () => (await alertTitles(runB.at, `Shiny ${hgShiny.name} found on ${HG}1!`)).length,
      { message: 'one found-and-saved alert for HeartGold', timeout: 3 * MINUTE, intervals: [5000] }).toBe(1)
    expect(messagesSince(runB.from, 'and left on screen').map((e) => e.Message), 'a stop between the find and the save').toEqual([])
    await until('PhaseStates State 3 with the HeartGold find', 2 * MINUTE, () => (stateCount(`State: 3, PokemonData: { $size: 1, $elemMatch: ` +
      `{ 'PokemonData.PID': ${hg.pid}, 'PokemonData.Species': ${hgShiny.species}, GameId: '1', Game: '${HG}' } }`) === 1 ? true : null), [2000])
    expect(caughtCount(), 'CaughtPokemon after the HeartGold find').toBe(1)
    expect(shinyRows(`${HG}1`, hg.pid), `${HG}1's shiny encounters rows with PID ${hg.pid}: one per preview`).toEqual(STARTERS)
    await until(`${HG}1's EmuHawk closed after its save`, 3 * MINUTE, () => (ownEmuHawks().some((e) => e.rom === `${HG}1`) ? null : true), [1000])
    expect(recordsInSave(saveOf(`${HG}1`), hex8(hg.pid), hgShiny.species), `${HG}1's SaveRAM holds no record with PID ${hex8(hg.pid)}: the in-game save`)
      .toBeGreaterThan(0)
    await shotAll('02-heartgold-found', { admin })

    step(`stage 2, the SoulSilver new saves: ${SS}1..${n}, each saved and hunting`)
    await until(`${n} EmuHawks on ${SS}1..${n}, each with 3 SPID lines`, 15 * MINUTE, () => {
      failOnStops(runB.from)
      const roms = new Set(ownEmuHawks().map((e) => e.rom).filter((r) => r.startsWith(SS)))
      return roms.size === n && Array.from({ length: n }, (_, i) => spids(runB.from, `${SS}${i + 1}`).length >= 3).every((ok) => ok) ? true : null
    }, [5000])
    expect(newSaveStops(runB.from), 'a CreateNewSave stop in stage 2').toEqual([])
    expect(messagesSince(runB.from, ERROR).map((e) => e.Message), 'a copy stopped with an error in run B').toEqual([])
    for (let id = 1; id <= n; id++) {
      for (const file of [romOf(`${SS}${id}`), saveOf(`${SS}${id}`)]) expect(exists(file), `stage 2 did not make ${file}`).toBe(true)
    }
    const ssTrainer = await until(`${SS}1's trainer from its starter previews on position 0`, 2 * MINUTE, () => readTrainer(`${SS}1`, runB.from), [500])
    await cancelHunt(runB.card)
    await allGone()
    const ss = starterSeed(ssTrainer.tid, ssTrainer.sid)
    installStarterCheat(`${SS}1`, ss.seed)
    await shotAll('03-soulsilver-saves', { admin })

    step(`run C: ${SS}1 armed; its shiny is found, saved and alerted, and placement 0 refilled by ${SS}${n + 1}`)
    const runC = await startHunt(admin)
    await armFreeze(`${SS}1`, ss.seed, runC.from, n)
    const ssShiny = await shinyRead(`${SS}1`, ss.pid, runC.from)
    await expect.poll(async () => (await alertTitles(runC.at, `Shiny ${ssShiny.name} found on ${SS}1!`)).length,
      { message: 'one found-and-saved alert for SoulSilver', timeout: 3 * MINUTE, intervals: [5000] }).toBe(1)
    await until('PhaseStates with both finds and copy 1 retired', 2 * MINUTE, () => (stateCount(`State: 3, PokemonData: { $size: 2 }, ` +
      `'PokemonData.1.PokemonData.PID': ${ss.pid}, 'PokemonData.1.GameId': '1', 'PokemonData.1.Game': '${SS}', GameIds: { $elemMatch: { k: 1, v: true } }`) === 1 ? true : null), [2000])
    expect(caughtCount(), 'CaughtPokemon after the SoulSilver find').toBe(2)
    expect(shinyRows(`${SS}1`, ss.pid), `${SS}1's shiny encounters rows with PID ${ss.pid}: one per preview`).toEqual(STARTERS)
    await until(`${SS}${n + 1} made and launched on placement 0`, 3 * MINUTE, () => {
      failOnCrash(runC.from)
      return exists(romOf(`${SS}${n + 1}`)) && ownEmuHawks().some((e) => e.rom === `${SS}${n + 1}`) ? true : null
    }, [2000])
    await shotAll('04-soulsilver-found', { admin })

    step(`the stage-2 fault: ${SS}2 is killed, retired and not refilled; the others hunt on`)
    const kill = mark()
    killOwn(`${SS}2`)
    await stoppedWithError(`${SS}2`, kill)
    await until(`GameIds marks ${SS}2 retired`, MINUTE, () => (stateCount(`GameIds: { $elemMatch: { k: 2, v: true } }`) === 1 ? true : null), [2000])
    const spidsAtError = spids(kill).length
    await watch(`no crash, ${SS}2 not relaunched and no ${SS}${n + 2}.nds`, MINUTE, () => {
      if (messagesSince(from, CRASH).length > 0) return 'the hunt crashed'
      if (ownEmuHawks().some((e) => e.rom === `${SS}2`)) return `${SS}2 relaunched`
      return exists(romOf(`${SS}${n + 2}`)) ? `placement 1 refilled: ${SS}${n + 2}.nds exists` : null
    })
    expect(spids(kill).length - spidsAtError, 'SPID lines from the other copies in the minute after the kill').toBeGreaterThanOrEqual(3)
    await until(`${SS}${n + 1}'s new save made and its 3 SPID lines`, 5 * MINUTE, () => {
      failOnCrash(runC.from)
      const stops = newSaveStops(runC.from)
      if (stops.length > 0) throw new Error(`a new save stopped: ${stops.join(' | ')}`)
      return spids(runC.from, `${SS}${n + 1}`).length >= 3 ? true : null
    }, [2000])
    expect(messagesSince(runC.from, ERROR).map((e) => e.Message), 'the error entries in run C').toEqual([`[ShinyStarter] ${SS}2 ${ERROR}`])
    await shotAll('05-soulsilver-retired', { admin })
    await cancelHunt(runC.card)
    await allGone()
    expect(messagesSince(from, CRASH).map((e) => e.Message), 'a crash in any run').toEqual([])
    await stopFollowing()
    await shutdown(frame, admin)
  } catch (e) {
    step(`FAILED: ${(e as Error).message.split('\n')[0]}`)
    throw e
  }
})
