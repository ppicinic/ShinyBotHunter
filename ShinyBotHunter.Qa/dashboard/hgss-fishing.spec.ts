import * as fs from 'fs'
import { expect, test, type Page } from '@playwright/test'
import { backendLog, dashboardState, readU32, shotAll, step } from './driver'
import { castsIn, checkCasts, checkRows, OLD_ROD, readRegistered, SPOT, waitForBattles } from './fishing'
import {
  ANCHOR_HUNT, assertLocalStores, cancelEventAndBot, cardWindow, CLEARING, launchHgss, putMilestone, rowsFor, saveOf, seen, shutdown, stageCopy,
  startFrame, startWild, subscribe, teardown, variant, WILD, type Frame
} from './milestones'
import { MINUTE, readTile } from './static'

const VERSION = variant(['hg', 'ss'])
const [HANDLE, ROM] = { hg: ['HG-FishOld', 'HG-Route32.nds'], ss: ['SS-FishOld', 'Pokemon SoulSilver.nds'] }[VERSION]
const DRY = 'QA No Water'
const OLD = 'QA Old Rod'
const REFUSED = /\[Fishing\] The game refused the rod; the usual cause is not facing water\. Stop the hunt, face the water and Start it again\.\s*$/

// The bot's own rule (HgssFieldSystemStateReader.IsFree): no app, the map ready, no field task, not paused.
async function fieldFree(): Promise<boolean> {
  const fsys = await readU32(0x21d4158)
  const sub0 = await readU32(fsys)
  return (await readU32(sub0 + 0x04)) === 0 && (await readU32(fsys + 0x6c)) === 1 && (await readU32(fsys + 0x10)) === 0 && (await readU32(sub0 + 0x08)) === 0
}

test(`hgss-fishing (${VERSION}): the Old Rod registered, a cast off the water refused, then five battles at Route 32's anchor`, async () => {
  test.setTimeout(30 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: ROM, save: 'hgss.qa-fishing-old' })
    const admin = await startFrame(frame)
    const pokemon = [{ name: 'Magikarp', speciesId: 129, amount: 1, formCode: 'magikarp', requireSpecificForm: false }]
    expect((await putMilestone({ game: 'HGSS', name: DRY, location: null, gameFiles: [HANDLE], archived: false, pokemon })).status, `${DRY} saved`).toBe(200)
    expect((await putMilestone({ game: 'HGSS', name: OLD, location: '36-oldrod', gameFiles: [HANDLE], archived: false })).status, `${OLD} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: OLD, gameName: HANDLE, followsHunt: true })).status, 'the follows card').toBeLessThan(300)
    const pages: Record<string, Page> = { admin, follows: await cardWindow(frame.app!, `HGSS — ${HANDLE}`) }
    const card = await launchHgss(admin, HANDLE)
    const start = await readTile()
    expect([start.map, start.x, start.y], 'not the save\'s start tile').toEqual([36, 468, 419])
    expect(await readRegistered(), 'the save has an item registered').toEqual([0, 0])
    await shotAll('01-launched', pages)

    const dryStart = await startWild(card, { phase: DRY, target: 'ShinyTarget', mode: 'FishOldRod' })
    await seen(REFUSED, 1, 2 * MINUTE, { waiting: true })
    await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the park after the refused cast', timeout: 10_000 }).toBe('Waiting')
    await expect(card.getByText('Resume', { exact: true }), 'Resume after the refused cast').toBeVisible({ timeout: 30_000 })
    expect(castsIn(backendLog()), 'one cast, refused and closed with two B').toEqual(
      [{ rod: 'OldRod', slot: 1, bite: false, presses: 'H.Y.4 x1, H.B.4 x1, H.B.4 x1', end: 'refused' }])
    expect(await fieldFree(), 'the field is not free after the refusal').toBe(true)
    expect(await readTile(), 'the player moved or turned').toEqual(start)
    expect(await readRegistered(), 'the Old Rod on the Y button').toEqual([OLD_ROD, 0])
    await shotAll('02-refused', pages)
    await card.getByRole('button', { name: 'Cancel', exact: true }).click()
    await card.getByRole('button', { name: 'Yes', exact: true }).click()
    await card.getByRole('button', { name: WILD, exact: true }).click({ timeout: MINUTE })

    const milestone = card.getByTestId('param-PhaseName').locator('select')
    await expect(milestone.locator(`option[value="${OLD}"]`), `${OLD} is not offered`).toBeAttached({ timeout: 30_000 })
    await milestone.selectOption(OLD)
    await expect(card.getByTestId('milestone-anchor'), 'the card\'s anchor line')
      .toHaveText('Anchor: map 36 (467, 392), fish with the Old Rod, generated', { timeout: 10_000 })
    await shotAll('03-anchor-line', pages)
    const from = backendLog().length
    const runStart = await startWild(card, { phase: OLD, target: 'ShinyTarget', mode: 'FishOldRod' })
    expect(ANCHOR_HUNT.exec((await seen(ANCHOR_HUNT, 1, MINUTE)).line)!.slice(1), 'the anchor line in the log')
      .toEqual(['Route 32 - Old Rod', ...SPOT, 'fish with the Old Rod', 'generated'])
    expect((await seen(CLEARING, 1, 10 * MINUTE)).line, 'the walk to the anchor').toMatch(/arrived back at start/)
    await shotAll('04-at-the-anchor', pages)
    await waitForBattles(from, 5, 10 * MINUTE)
    await shotAll('05-fifth-battle', pages)
    await cancelEventAndBot(card, async () => expect(await readRegistered(), 'the registered items after the hunt').toEqual([OLD_ROD, 0]))
    const log = backendLog().slice(from)
    checkCasts(castsIn(log), 'OldRod', 1)

    expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), 'the SaveRAM differs from its .bak').toBe(true)
    step('SaveRAM equals .bak')
    await shutdown(frame, admin)
    expect(rowsFor(HANDLE, DRY, dryStart), 'a row from the refused cast').toEqual([])
    checkRows(HANDLE, OLD, runStart, log, 'OldRod')
  } finally {
    await teardown(frame)
  }
})
