import { expect, test, type Page } from '@playwright/test'
import * as path from 'path'
import { backendEntries, backendLines, dashboardState, resumeOwnEmuHawk, runDir, settle, shotAll, step, suspendOwnEmuHawk } from './driver'
import {
  assertLocalStores, cancelEventAndBot, cardWindow, launchHgss, putMilestone, RUN_FROM, seen, shutdown, stageCopy, startFrame, startWild, subscribe,
  teardown, WILD, writeRepel, type Frame
} from './milestones'
import { MINUTE, readTile } from './static'

const HANDLE = 'HG-Frozen'
const NAME = 'QA Frozen'
const REFUSAL = 'The emulator did not answer within 10 s. Check its window, then start again.'
const NO_ANSWER = /did not answer a read within 10 s/

test('hgss-start-frozen: a Start on a frozen emulator is refused after 10 s, and runs once it thaws', async () => {
  test.setTimeout(15 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'Pokemon HeartGold.nds', save: 'hgss.qa-route29' })
    const admin = await startFrame(frame)
    const pokemon = [{ name: 'Pidgey', speciesId: 16, amount: 1, formCode: 'pidgey', requireSpecificForm: false }]
    expect((await putMilestone({ game: 'HGSS', name: NAME, location: null, gameFiles: [HANDLE], archived: false, pokemon })).status, `${NAME} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: NAME, gameName: HANDLE, followsHunt: false })).status, `subscribe ${NAME}`).toBe(200)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `HGSS — ${NAME} (${HANDLE})`) }
    const card = await launchHgss(admin, HANDLE)
    await writeRepel(250)

    await startWild(card, { phase: NAME, mode: 'Run', xRange: 1, yRange: 0 })
    await seen(RUN_FROM, 1, MINUTE)
    await settle(5_000, 'the healthy hunt on the video')
    await shotAll('01-healthy', pages)
    await card.getByRole('button', { name: 'Cancel', exact: true }).click()
    await card.getByRole('button', { name: 'Yes', exact: true }).click()
    const wild = card.getByRole('button', { name: WILD, exact: true })
    await wild.click({ timeout: MINUTE })
    const run = card.getByRole('button', { name: 'Run', exact: true })
    await expect(run, 'Run after the cancel').toBeEnabled({ timeout: MINUTE })
    expect(backendEntries().filter((e) => NO_ANSWER.test(e.Message)), 'a warning while healthy').toEqual([])
    const seeks = backendLines(RUN_FROM).length

    suspendOwnEmuHawk()
    const clicked = Date.now()
    await run.click()
    await expect(card.locator('div[class~="bg-red-900/20"]'), 'the refusal on the card').toHaveText(REFUSAL, { timeout: 30_000 })
    const seconds = (Date.now() - clicked) / 1000
    step(`refused ${seconds} s after the click`)
    expect(seconds, 'seconds from the click to the refusal').toBeGreaterThanOrEqual(9)
    expect(seconds, 'seconds from the click to the refusal').toBeLessThanOrEqual(15)
    const warnings = backendEntries().filter((e) => NO_ANSWER.test(e.Message))
    expect(warnings.map((e) => e.LogLevel), 'the warnings while frozen').toEqual(['Warning'])
    expect(warnings[0].Exception, 'the warning\'s exception').toBeTruthy()
    step(`${warnings[0].Message}: ${warnings[0].Exception!.split(/\r?\n/)[0]}`)
    expect(backendLines(RUN_FROM).length, 'a hunt started while frozen').toBe(seeks)
    expect((await dashboardState()).eventState, 'the bot is not idle after the refusal').toBe('None')
    await expect(wild, 'the bot\'s actions after the refusal').toBeVisible()
    await admin.screenshot({ path: path.join(runDir, '02-frozen-admin.png') })

    resumeOwnEmuHawk()
    await run.click()
    const from = RUN_FROM.exec((await seen(RUN_FROM, seeks + 1, MINUTE)).line)!
    await expect.poll(async () => (await readTile()).x, { message: 'the player does not move after the thaw', timeout: 10_000 }).not.toBe(Number(from[1]))
    await settle(5_000, 'the thawed hunt on the video')
    await shotAll('03-thawed', pages)

    await cancelEventAndBot(card)
    await shutdown(frame, admin)
  } finally {
    try {
      resumeOwnEmuHawk()
    } finally {
      await teardown(frame)
    }
  }
})
