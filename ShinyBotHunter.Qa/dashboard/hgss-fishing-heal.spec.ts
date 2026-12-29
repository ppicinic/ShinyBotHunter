import * as fs from 'fs'
import { expect, test, type Page } from '@playwright/test'
import { backendLog, readParty, rest, runMacro, shotAll, step } from './driver'
import { castsIn, checkCasts, checkRows, GOOD_ROD, readRegistered, SUPER_ROD, waitForBattles } from './fishing'
import { X_ADDR, Y_ADDR } from './headbutt'
import {
  ANCHOR_HUNT, assertLocalStores, cancelEventAndBot, cardWindow, CLEARING, HEAL_TRIP, HEALING, launchHgss, putMilestone, saveOf, seen, shutdown, stageCopy,
  startFrame, startWild, subscribe, teardown, writeLeadExtension, type Frame
} from './milestones'
import { MINUTE, readTile } from './static'

const HANDLE = 'HG-FishHeal'
const MILESTONE = 'QA Super Rod'
const SAVED = [SUPER_ROD, GOOD_ROD]
// Floor with water at (467, 391). The walk back from the Pokémon Center ends going Up, so the cast needs the turn Left.
const ANCHOR = { map: 36, x: 468, y: 391, facing: 'left' }
const ONTO_ANCHOR = `M.Right.468.${X_ADDR};M.Up.391.${Y_ADDR};W.8;H.Left.3;W.10`

test('hgss-fishing-heal: a lead at 1 HP takes a heal trip, back on the anchor the bot turns to the water and fishes', async () => {
  test.setTimeout(30 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-fishing-rods' })
    const admin = await startFrame(frame)
    expect((await putMilestone({ game: 'HGSS', name: MILESTONE, location: '36-superrod', gameFiles: [HANDLE], archived: false })).status, `${MILESTONE} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: MILESTONE, gameName: HANDLE, followsHunt: true })).status, 'the follows card').toBeLessThan(300)
    const pages: Record<string, Page> = { admin, follows: await cardWindow(frame.app!, `HGSS — ${HANDLE}`) }
    const card = await launchHgss(admin, HANDLE)
    expect(await readTile(), 'not the save\'s start tile').toEqual({ map: 36, x: 467, y: 392, facing: 'up' })
    expect(await readRegistered(), 'the save\'s registered items').toEqual(SAVED)

    await runMacro(ONTO_ANCHOR)
    expect(await readTile(), 'not on (468, 391) facing Left after the walk').toEqual(ANCHOR)
    const set = await rest('PUT', `milestones/HGSS/${encodeURIComponent(MILESTONE)}/anchor?pos=0&encounterType=FishSuperRod&xRange=0&yRange=0`)
    expect(set.status, `Set anchor here: ${set.text}`).toBe(200)
    expect(set.json, 'the anchor stored').toMatchObject({ anchor: { map: 36, x: 468, y: 391 }, facing: 'Left' })
    const lead = (await readParty())[0]
    await writeLeadExtension({ hp: 1 })
    await shotAll('01-on-the-anchor', pages)

    const from = backendLog().length
    const since = await startWild(card, { phase: MILESTONE, target: 'ShinyTarget', mode: 'FishSuperRod', train: { type: 'Standard', targetLevel: lead.level + 1 } })
    expect(ANCHOR_HUNT.exec((await seen(ANCHOR_HUNT, 1, MINUTE)).line)!.slice(1), 'the anchor line in the log')
      .toEqual(['Route 32 - Super Rod', '36', '468', '391', 'fish with the Super Rod', 'set on this milestone'])
    expect((await seen(CLEARING, 1, MINUTE)).line, 'the Start on the anchor').toMatch(/already at start/)
    const trip = HEAL_TRIP.exec((await seen(HEAL_TRIP, 1, MINUTE)).line)!
    expect([trip[2], trip[3]], `the heal trip's lead HP (${trip[1]})`).toEqual(['1', String(lead.maxHp)])
    await seen(HEALING, 1, 10 * MINUTE)
    await shotAll('02-healing', pages)
    expect((await seen(CLEARING, 2, 10 * MINUTE)).line, 'the walk back to the anchor').toMatch(/arrived back at start/)
    await shotAll('03-back-on-the-anchor', pages)
    await waitForBattles(from, 1, 5 * MINUTE)
    await shotAll('04-battle', pages)
    await cancelEventAndBot(card, async () => expect(await readRegistered(), 'the registered items after the hunt').toEqual(SAVED))

    const log = backendLog().slice(from)
    const backAt = log.findIndex((l) => CLEARING.test(l) && l.includes('arrived back at start'))
    expect(castsIn(log.slice(0, backAt)), 'a cast before the heal trip was over').toEqual([])
    const casts = castsIn(log)
    expect(casts[0].presses, 'the first cast after the heal trip: the turn Left, then the cast').toMatch(/^H\.Left\.3 x1, H\.Y\.4 x1(,|$)/)
    checkCasts(casts, 'SuperRod', 1)
    expect(log.filter((l) => HEAL_TRIP.test(l)).length, 'not exactly one heal trip').toBe(1)
    expect(log.filter((l) => HEALING.test(l)).length, 'not exactly one heal').toBe(1)

    expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), 'the SaveRAM differs from its .bak').toBe(true)
    step('SaveRAM equals .bak')
    await shutdown(frame, admin)
    checkRows(HANDLE, MILESTONE, since, log, 'SuperRod')
  } finally {
    await teardown(frame)
  }
})
