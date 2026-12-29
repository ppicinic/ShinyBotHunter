import * as fs from 'fs'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { backendLog, shotAll, step } from './driver'
import { castsIn, checkCasts, checkRows, GOOD_ROD, OLD_ROD, readRegistered, REPLACED, SPOT, SUPER_ROD, waitForBattles, type Rod } from './fishing'
import {
  ANCHOR_HUNT, assertLocalStores, cancelEventAndBot, cardWindow, launchHgss, putMilestone, putPlan, saveOf, shutdown, stageCopy, startFrame, startPlan,
  startWild, subscribe, teardown, WILD, type Frame, type Plan
} from './milestones'
import { MINUTE, readTile } from './static'

// Route 32's Good and Super Rod bite rates, 50 and 75, gain 50 while a lead of friendship 250 or more follows; this save's has 255.
// So each of their casts bites, and one that ends with nothing is a missed fish, unless the lead does not follow.
const HANDLE = 'HG-FishRods'
const NAMES: Record<Rod, string> = { SuperRod: 'QA Super Rod', GoodRod: 'QA Good Rod', OldRod: 'QA Old Rod' }
const PLAN: Plan = { name: 'QA Rods', rules: [], default: { eventName: WILD, phaseName: NAMES.OldRod, targetType: 'ShinyTarget' }, endWhenComplete: false }
const SAVED = [SUPER_ROD, GOOD_ROD]

async function startLeg(card: Locator): Promise<string> {
  const chain = card.getByRole('button', { name: 'Chained Encounter', exact: true })
  await chain.click()
  const milestone = card.getByTestId('param-PhaseName').locator('select')
  await expect(milestone.locator(`option[value="${NAMES.GoodRod}"]`), `${NAMES.GoodRod} is not offered`).toBeAttached({ timeout: 30_000 })
  await milestone.selectOption(NAMES.GoodRod)
  await card.getByTestId('param-TargetType').locator('select').selectOption('ShinyTarget')
  await card.getByTestId('param-EncounterType').locator('select').selectOption('FishGoodRod')
  const runStart = new Date().toISOString()
  await card.getByRole('button', { name: 'Run', exact: true }).click()
  await expect(chain, 'the Chained Encounter did not start').toHaveCount(0, { timeout: 30_000 })
  step(`Chained Encounter started at ${runStart}`)
  return runStart
}

const RUNS: { rod: Rod; slot: 1 | 2; battles: number; after: number[]; start: (card: Locator) => Promise<string> }[] = [
  { rod: 'SuperRod', slot: 1, battles: 10, after: SAVED, start: (card) => startWild(card, { phase: NAMES.SuperRod, target: 'ShinyTarget', mode: 'FishSuperRod' }) },
  { rod: 'GoodRod', slot: 2, battles: 5, after: SAVED, start: startLeg },
  { rod: 'OldRod', slot: 2, battles: 2, after: [GOOD_ROD, OLD_ROD], start: (card) => startPlan(card, PLAN.name) }
]

test('hgss-fishing-rods: the Super Rod on Y, the Good Rod on the touch button, the Old Rod with both slots taken', async () => {
  test.setTimeout(45 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-fishing-rods' })
    const admin = await startFrame(frame)
    for (const [rod, name] of Object.entries(NAMES)) {
      expect((await putMilestone({ game: 'HGSS', name, location: `36-${rod.toLowerCase()}`, gameFiles: [HANDLE], archived: false })).status, `${name} saved`).toBe(200)
    }
    expect((await putPlan('HGSS', PLAN)).status, 'PUT plan').toBe(204)
    expect((await subscribe({ game: 'HGSS', phase: NAMES.SuperRod, gameName: HANDLE, followsHunt: true })).status, 'the follows card').toBeLessThan(300)
    const pages: Record<string, Page> = { admin, follows: await cardWindow(frame.app!, `HGSS — ${HANDLE}`) }

    const ran: { rod: Rod; since: string; log: string[] }[] = []
    for (const { rod, slot, battles, after, start } of RUNS) {
      const card = await launchHgss(admin, HANDLE)
      expect(await readTile(), 'not the save\'s start tile').toEqual({ map: 36, x: 467, y: 392, facing: 'up' })
      expect(await readRegistered(), 'the save\'s registered items').toEqual(SAVED)
      await shotAll(`${rod}-1-launched`, pages)
      const from = backendLog().length
      const since = await start(card)
      await waitForBattles(from, battles, 10 * MINUTE)
      await shotAll(`${rod}-2-last-battle`, pages)
      await cancelEventAndBot(card, async () => expect(await readRegistered(), `the registered items after the ${rod}`).toEqual(after))
      const log = backendLog().slice(from)
      ran.push({ rod, since, log })
      const casts = castsIn(log)
      checkCasts(casts, rod, slot)

      const anchors = log.flatMap((l) => { const m = ANCHOR_HUNT.exec(l); return m ? [m.slice(1)] : [] })
      const spot = [`Route 32 - ${rod.replace('Rod', ' Rod')}`, ...SPOT, `fish with the ${rod.replace('Rod', ' Rod')}`, 'generated']
      expect(anchors, `${rod}: the anchor lines (a chain leg hunts where the bot stands, so has none)`).toEqual(rod === 'GoodRod' ? [] : [spot])

      const beforeCast = log.slice(0, log.findIndex((l) => castsIn([l]).length > 0))
      const replaced = beforeCast.flatMap((l) => { const m = REPLACED.exec(l); return m ? [m.slice(1).map(Number)] : [] })
      if (rod === 'OldRod') {
        expect(replaced, 'the item replaced for the Old Rod').toEqual([[SUPER_ROD, OLD_ROD]])
      } else {
        expect(beforeCast.filter((l) => REPLACED.test(l) || /start menu|\bthe bag\b/i.test(l)), `${rod} is registered, yet the bag was opened (both slots are taken, so every trip through it logs the replaced item)`).toEqual([])
        expect(casts.filter((c) => c.end !== 'battle'), `${rod}: a missed fish, or the lead does not follow (see ${rod}-1-launched-emulator.png)`).toEqual([])
      }
    }

    expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), 'the SaveRAM differs from its .bak').toBe(true)
    step('SaveRAM equals .bak')
    await shutdown(frame, admin)
    for (const { rod, since, log } of ran) checkRows(HANDLE, NAMES[rod], since, log, rod)
  } finally {
    await teardown(frame)
  }
})
