import * as path from 'path'
import { expect, test, type Page } from '@playwright/test'
import { backendLines, dashboardState, runDir, shotAll, step } from './driver'
import { armCheat, battlesOf, checkRecords, cleanUp, END, FOE, oneMessage, stageAutoCatch, type Foe } from './auto-catch'
import {
  assertLocalStores, cancelEventAndBot, cardWindow, clockConfig, launchHgss, putMilestone, seen, setAnchorHere, shutdown, stageCopy, startFrame, startWild,
  subscribe, teardown, WILD, type Frame
} from './milestones'
import {
  cancelEventAndBot as rsCancelEventAndBot, ENCOUNTER, flashUnchanged, installPristine, launchRs, startWild as rsStartWild, teardown as rsTeardown, waitForLine
} from './rs-wild'
import { MINUTE } from './static'

const HANDLE = 'HG-AutoCatchParks'
const NAME = 'QA Route 32'
const RUBY = 'RU-Wild'
const ABRA: Foe = { species: 63, name: 'Abra', level: 10 }

test('hgss-auto-catch-parks: a wild Abra with Teleport parks the hunt; the ticked box is gone on Ruby and Run is taken', async () => {
  test.setTimeout(25 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  installPristine(RUBY)
  stageAutoCatch(HANDLE, ABRA)
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-route32-catch' })
    clockConfig(null, true)
    const admin = await startFrame(frame)
    expect((await putMilestone({ game: 'HGSS', name: NAME, location: '36-land', gameFiles: [HANDLE], archived: false })).status, `${NAME} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: NAME, gameName: HANDLE, followsHunt: false })).status, `subscribe ${NAME}`).toBe(200)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `HGSS — ${NAME} (${HANDLE})`) }
    const card = await launchHgss(admin, HANDLE, { clock: true })
    await armCheat(ABRA)
    expect((await setAnchorHere(0, NAME, 0, 0)).status, 'Set anchor here').toBe(200)

    await card.getByRole('button', { name: WILD, exact: true }).click()
    const box = card.getByTestId('param-CatchShinies')
    await expect(box, 'the box\'s label').toContainText('Catch shinies automatically')
    await box.scrollIntoViewIfNeeded()
    await card.screenshot({ path: path.join(runDir, '01-form-label.png') })
    const since = new Date().toISOString()
    await startWild(card, { phase: NAME, target: 'ShinyTarget', mode: 'Spin', catchShinies: true })
    await seen(FOE, 1, 3 * MINUTE)
    expect(battlesOf()[0], 'the first wild Pokémon is the one the cheat asks for').toMatchObject({ name: 'Abra', shiny: true })
    await seen(END, 1, MINUTE)
    await expect.poll(async () => (await dashboardState())?.eventState, { message: 'parked', timeout: MINUTE, intervals: [500] }).toBe('Waiting')
    await expect(card.getByText('Resume', { exact: true }), 'Resume offered').toBeVisible({ timeout: 30_000 })
    const stillOne = await oneMessage(since, `${HANDLE}: the shiny Abra is waiting for you, auto-catch stopped: the wild Pokémon knows Teleport. Finish the battle by hand, then press Resume`)
    const battles = battlesOf()
    step(`battles: ${JSON.stringify(battles)}`)
    expect(battles.length, 'one encounter').toBe(1)
    expect(battles[0].end, 'how it ended').toEqual({ kind: 'Parked', sentence: 'the wild Pokémon knows Teleport' })
    expect([battles[0].turns.map((t) => t.action), battles[0].throws], 'parked at the first menu: no move, switch or throw').toEqual([['Park 0'], []])
    await shotAll('02-parked', pages)
    await cancelEventAndBot(card)
    await checkRecords(HANDLE, ABRA)

    // Sound On is still ticked from the launch above, so Ruby too reads the config copy of this run.
    const ruby = await launchRs(admin, RUBY, 'emulator')
    await expect(ruby.getByTestId('param-TrainType'), 'Ruby\'s form is drawn').toBeVisible()
    await expect(ruby.getByTestId('param-CatchShinies'), 'the auto-catch box on Ruby').toHaveCount(0)
    await shotAll('03-ruby-form', pages)
    await rsStartWild(ruby, { mode: 'Spin' })
    await waitForLine(ENCOUNTER, 1, 4 * MINUTE, 'Ruby hunts after the Run')
    expect(backendLines(/\[AutoCatch\]/).length, 'an [AutoCatch] line from Ruby').toBe(battles[0].turns.length)
    await rsCancelEventAndBot(ruby)
    await stillOne()
    expect(flashUnchanged(RUBY), `the ${RUBY} SaveRAM changed`).toBe(true)
    await shutdown(frame, admin)
  } finally {
    try {
      await rsTeardown(frame, RUBY)
    } finally {
      await teardown({ backend: null, app: null }, () => cleanUp(HANDLE, ABRA))
    }
  }
})
