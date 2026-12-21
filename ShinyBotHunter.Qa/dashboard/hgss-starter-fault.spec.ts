// hgss-starter-fault: the older HGSS starter hunt's failure paths, on copies of its own 0-HG-Starter / 0-SS-Starter bases.
// Run: npx playwright test hgss-starter-fault (about 25 minutes at 8 DS emulators); every phase is written to steps.log.
import * as fs from 'fs'
import * as path from 'path'
import { expect, test } from '@playwright/test'
import { dashboardState, mongo, shotAll, step } from './driver'
import { cancelHunt, followEmulator } from './dppt-starter'
import {
  alertTitles, armFreeze, caughtCount, failOnCrash, HG, installStarterCheat, killOwn, mark, messagesSince, ownEmuHawks, readTrainer, saveRamDir, setUp,
  shinyRead, shinyRows, spids, SS, starterSeed, startHunt, STARTERS, STATE, stateDoc, stoppedWithError, tearDown, until, watch
} from './hgss-starter'
import { config } from './milestones'
import { discordMode } from './rs-training'
import { hex8, MINUTE, shutdown, type Frame } from './static'

const frame: Frame = { backend: null, app: null }
let stopFollowing = async (): Promise<void> => undefined

test.afterEach(async () => {
  await stopFollowing()
  await tearDown(frame)
})

test('hgss-starter-fault: a killed HeartGold copy leaves the hunt running; a shiny whose save is killed parks, Resume fails, Cancel leaves it', async () => {
  test.setTimeout(45 * MINUTE)
  const launched = new Set<number>()
  const seeOwn = (): { pid: number; rom: string }[] => {
    const own = ownEmuHawks()
    for (const e of own) launched.add(e.pid)
    return own
  }
  try {
    const { admin, n } = await setUp(frame)
    expect(await discordMode(), 'the backend is not logged in to Discord, so the alerts cannot be read').toBe(true)
    stopFollowing = followEmulator()

    step(`stage 0: the hunt makes ${HG}1..${n} and a new save in each (about 6 minutes at 8)`)
    const { card, from } = await startHunt(admin)
    await until('PhaseStates State 1 (stage 0 done)', 12 * MINUTE, () => {
      failOnCrash(from)
      if (stateDoc()?.State === 1) return 1
      seeOwn()
      return null
    }, [5000])
    step(`stage 0 done: ${launched.size} EmuHawks ran on the copies`)
    expect(launched.size, 'EmuHawks launched in stage 0').toBe(n)
    for (let id = 1; id <= n; id++) {
      for (const file of [path.join(config().romDir, `${HG}${id}.nds`), path.join(saveRamDir(), `${HG}${id}.SaveRAM`)]) {
        expect(fs.existsSync(file), `stage 0 did not make ${file}`).toBe(true)
      }
    }
    await shotAll('01-stage0-done', { admin })

    step(`run 1: every emulator reads its starters, then ${HG}2 is killed; the others hunt on`)
    launched.clear()
    await until(`${n} EmuHawks on ${HG}1..${n} and ${3 * n} SPID lines`, 5 * MINUTE, () => {
      failOnCrash(from)
      const roms = new Set(seeOwn().map((e) => e.rom))
      const read = spids(from).length
      return roms.size === n && read >= 3 * n ? read : null
    }, [2000])
    const trainer = await until(`${HG}1's trainer from its starter previews on position 0`, 2 * MINUTE, () => readTrainer(`${HG}1`, from), [500])
    const running = seeOwn()
    step(`own EmuHawks before the kill: ${JSON.stringify(running)}`)
    expect(running.length, `own EmuHawks found by command line before the kill (the backend launches ${n})`).toBe(n)
    const run1 = mark()
    killOwn(`${HG}2`)
    await stoppedWithError(`${HG}2`, run1)
    const spidsAtError = spids(from).length
    await watch(`the hunt running on without ${HG}2: no crash, ${HG}2 not relaunched, State 1`, MINUTE, () => {
      if (messagesSince(from, `Event 'HGSS Shiny Starter Hunt' crashed`).length > 0) return 'the hunt crashed'
      if (seeOwn().some((e) => e.rom === `${HG}2`)) return `${HG}2 relaunched`
      const state = stateDoc()?.State
      return state === 1 ? null : `State is ${state}`
    })
    await expect(card, 'the hunt card after the kill').toBeVisible()
    expect(spids(from).length - spidsAtError, 'SPID lines from the other copies in the minute after the kill').toBeGreaterThanOrEqual(3)
    await shotAll('02-run1-running', { admin })
    await cancelHunt(card)
    await until('no EmuHawk of this run', 3 * MINUTE, () => (seeOwn().length === 0 ? true : null), [2000])

    const { seed, pid } = starterSeed(trainer.tid, trainer.sid)
    installStarterCheat(`${HG}1`, seed)

    step(`run 2: ${HG}1 armed; once it reads the shiny, ${HG}1 is killed before the save`)
    launched.clear()
    const run2 = await startHunt(admin)
    await armFreeze(`${HG}1`, seed, run2.from)
    const { name } = await shinyRead(`${HG}1`, pid, run2.from)
    killOwn(`${HG}1`)
    const left = await until('the left-on-screen line', 3 * MINUTE, () => {
      failOnCrash(run2.from)
      return messagesSince(run2.from, `[ShinyStarter] Shiny ${name} found on ${HG}1 and left on screen: The emulator did not answer after the shiny was read (`)[0] ?? null
    }, [1000])
    step(`logged: ${left.Message}`)
    await until('the other copies closed', 3 * MINUTE, () => (seeOwn().length === 0 ? true : null), [2000])
    await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the hunt is not Waiting', timeout: MINUTE, intervals: [1000] }).toBe('Waiting')
    const run = run2.card.getByRole('button', { name: 'Run', exact: true })
    await expect(run2.card, 'the card does not offer Resume').toContainText('Resume', { timeout: MINUTE })
    await expect(run, 'the card has no Run').toBeVisible()
    await expect.poll(async () => (await alertTitles(run2.at, `Shiny ${name} found on ${HG}1, not saved: waiting for Resume!`)).length,
      { message: 'one park alert', timeout: MINUTE, intervals: [5000] }).toBe(1)
    await expect.poll(async () => (await alertTitles(run2.at, `${HG}1 stopped before the shiny ${name} (PID ${hex8(pid)}) was saved: The emulator did not answer after the shiny was read`)).length,
      { message: 'one park sentence', timeout: MINUTE, intervals: [5000] }).toBe(1)
    expect(await alertTitles(run2.at, `found and saved on ${HG}1!`), 'a found-and-saved alert: the save finished before the kill; rerun').toEqual([])
    expect(caughtCount(), 'a CaughtPokemon record: the save finished before the kill; rerun').toBe(0)
    step(`PhaseStates: ${JSON.stringify(mongo(`db.PhaseStates.findOne(${STATE}, { _id: 0, State: 1, PokemonData: 1 })`)).slice(0, 600)}`)
    expect(mongo(`db.PhaseStates.countDocuments({ ...${STATE}, State: 1, PokemonData: { $size: 0 } })`), 'State 1 with no find recorded').toBe(1)
    expect(shinyRows(`${HG}1`, pid), `${HG}1's shiny encounters rows with PID ${pid}: one per preview`).toEqual(STARTERS)
    await shotAll('03-parked', { admin })

    step('Resume: the parked copy is gone, so the save cannot run')
    await run.click()
    await expect.poll(async () => (await alertTitles(run2.at, `${HG}1: Resume did not save the shiny ${name}: The emulator did not answer while saving the shiny (`))
      .filter((t) => t.endsWith('It still waits for Resume.')).length, { message: 'one failed-Resume sentence', timeout: 3 * MINUTE, intervals: [5000] }).toBe(1)
    failOnCrash(run2.from)
    expect((await dashboardState())?.eventState, 'the hunt after the failed Resume').toBe('Waiting')
    await expect(run2.card, 'the card after the failed Resume').toContainText('Resume')
    expect(caughtCount(), 'CaughtPokemon after the failed Resume').toBe(0)
    await shotAll('04-resume-failed', { admin })

    step('Cancel at the park')
    await cancelHunt(run2.card)
    const cancelled = `${HG}1: the hunt was cancelled with the shiny ${name} (PID ${hex8(pid)}) not saved`
    await expect.poll(() => messagesSince(run2.from, `[ShinyStarter] ${cancelled}; its window is left open.`).length,
      { message: 'the Cancel line', timeout: MINUTE, intervals: [1000] }).toBe(1)
    await expect.poll(async () => (await alertTitles(run2.at, `${cancelled}. Its window is left open`)).length,
      { message: 'one Cancel sentence', timeout: MINUTE, intervals: [5000] }).toBe(1)
    await watch(`no EmuHawk of this run, no ${SS}1.nds and no crash`, MINUTE, () => {
      const own = seeOwn()
      if (own.length > 0) return `EmuHawk relaunched: ${JSON.stringify(own)}`
      if (fs.existsSync(path.join(config().romDir, `${SS}1.nds`))) return `stage 2 started: ${SS}1.nds exists`
      return messagesSince(from, `Event 'HGSS Shiny Starter Hunt' crashed`)[0]?.Message ?? null
    })
    expect([stateDoc()?.State, caughtCount()], 'State and CaughtPokemon after the Cancel').toEqual([1, 0])
    await shotAll('05-cancelled', { admin })
    await stopFollowing()
    await shutdown(frame, admin)
  } catch (e) {
    step(`FAILED: ${(e as Error).message.split('\n')[0]}`)
    throw e
  }
})
