import * as fs from 'fs'
import { expect, test, type Page } from '@playwright/test'
import { backendLog, shotAll, step } from './driver'
import { castsIn, checkCasts, OLD_ROD, readRegistered, waitForBattles } from './fishing'
import {
  ANCHOR_HUNT, assertLocalStores, cancelEventAndBot, cardWindow, CLEARING, launchHgss, putMilestone, rowsFor, saveOf, seen, shutdown, stageCopy, startFrame,
  startWild, subscribe, teardown, WARP, type Frame
} from './milestones'
import { MINUTE, readTile } from './static'

const HANDLE = 'HG-FishWalk'
const MILESTONE = 'QA Union Cave'
// Union Cave 1F's Old Rod table on both versions (milestones.json.gz): Magikarp and Goldeen; it has no fishing swarm.
const TABLE = ['129', '118']
const FOE = /, isShiny: (True|False)\s*$/

test('hgss-fishing-walk: a Start on Route 32 walks to Union Cave 1F\'s anchor and fishes there with the Old Rod', async () => {
  test.setTimeout(25 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-fishing-old' })
    const admin = await startFrame(frame)
    expect((await putMilestone({ game: 'HGSS', name: MILESTONE, location: '99-oldrod', gameFiles: [HANDLE], archived: false })).status, `${MILESTONE} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: MILESTONE, gameName: HANDLE, followsHunt: true })).status, 'the follows card').toBeLessThan(300)
    const pages: Record<string, Page> = { admin, follows: await cardWindow(frame.app!, `HGSS — ${HANDLE}`) }
    const card = await launchHgss(admin, HANDLE)
    const start = await readTile()
    expect([start.map, start.x, start.y], 'not the save\'s start tile').toEqual([36, 468, 419])
    await shotAll('01-launched', pages)

    const from = backendLog().length
    const since = await startWild(card, { phase: MILESTONE, target: 'ShinyTarget', mode: 'FishOldRod' })
    expect(ANCHOR_HUNT.exec((await seen(ANCHOR_HUNT, 1, MINUTE)).line)!.slice(1), 'the anchor line in the log')
      .toEqual(['Union Cave 1F and B1F - Old Rod', '99', '22', '43', 'fish with the Old Rod', 'generated'])
    expect((await seen(CLEARING, 1, 10 * MINUTE)).line, 'the walk to the anchor').toMatch(/arrived back at start/)
    await shotAll('02-at-the-anchor', pages)
    await waitForBattles(from, 2, 6 * MINUTE)
    await shotAll('03-second-battle', pages)
    await cancelEventAndBot(card, async () => expect(await readRegistered(), 'the registered items after the hunt').toEqual([OLD_ROD, 0]))

    const log = backendLog().slice(from)
    const arrivedAt = log.findIndex((l) => CLEARING.test(l))
    const warps = log.slice(0, arrivedAt).flatMap((l) => { const m = WARP.exec(l); return m ? [m[2]] : [] })
    expect(warps.at(-1), 'the map the walk\'s last warp wait ended on').toBe('99')
    expect(castsIn(log.slice(0, arrivedAt)), 'a cast before the walk was over').toEqual([])
    checkCasts(castsIn(log), 'OldRod', 1)

    expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), 'the SaveRAM differs from its .bak').toBe(true)
    step('SaveRAM equals .bak')
    await shutdown(frame, admin)
    const rows = rowsFor(HANDLE, MILESTONE, since)
    expect(rows.length, 'one row for each foe line').toBe(log.filter((l) => FOE.test(l)).length)
    const walked = log.slice(0, arrivedAt).filter((l) => FOE.test(l)).length
    for (const row of rows.slice(walked)) expect(TABLE, `a ${row.species} hooked with the Old Rod`).toContain(row.species)
  } finally {
    await teardown(frame)
  }
})
