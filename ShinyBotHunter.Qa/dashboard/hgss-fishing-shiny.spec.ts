import { createHash } from 'crypto'
import * as fs from 'fs'
import * as path from 'path'
import { expect, test, type Page } from '@playwright/test'
import { backendLog, dashboardState, discordGet, dropStaged, readU16, recordStaged, repoDir, sendCheatHotkey, settings, shotAll, step } from './driver'
import { castsIn, checkCasts, checkRows, waitForBattles } from './fishing'
import {
  assertLocalStores, cancelEventAndBot, cardWindow, launchHgss, putMilestone, rowsFor, saveOf, seen, shutdown, stageCopy, startFrame, startWild, subscribe,
  teardown, type Frame
} from './milestones'
import { MINUTE, readTile } from './static'

const HANDLE = 'HG-FishShiny'
const MILESTONE = 'QA Super Rod'
const CHEAT_SOURCE = path.join(repoDir, 'ShinyBotHunter.Qa', 'Cheats', 'hgss-usa-rev0', 'wild-shiny.cht')
const CHEAT_TARGET = path.join(path.dirname(path.dirname(saveOf(HANDLE))), 'Cheats', `${HANDLE}.cht`)
const CHEAT = fs.readFileSync(CHEAT_SOURCE, 'utf8').replace(/\r\n/g, '\n')
const CHEAT_LINE = ['file', CHEAT_TARGET, createHash('sha256').update(CHEAT).digest('hex')]
// [address, original, patched] for the two halfwords of the wild-shiny cheat.
const PATCH_SITES: [number, number, number][] = [[0x02247d90, 0x2300, 0x682b], [0x02247d98, 0xfe3f, 0xfdbb]]
const SPECIES: Record<string, string> = { Magikarp: '129', Tentacool: '72', Qwilfish: '211' }
const FOE = /(\S+), isShiny: (True|False)\s*$/
const SHINY = /, isShiny: True\s*$/

const foes = (): { name: string; shiny: boolean }[] => backendLog().flatMap((l) => {
  const m = FOE.exec(l)
  return m ? [{ name: m[1], shiny: m[2] === 'True' }] : []
})

async function alertTitle(since: string): Promise<string> {
  const messages = (await discordGet(`channels/${settings().channel}/messages?limit=10`)) as { timestamp: string; embeds?: { title?: string }[] }[]
  return messages.filter((m) => Date.parse(m.timestamp) > Date.parse(since)).flatMap((m) => m.embeds ?? []).map((e) => e.title ?? '')
    .find((t) => t.includes(HANDLE)) ?? 'none'
}

test('hgss-fishing-shiny: wild-shiny armed after two hooked foes reaches a Super Rod cast; the park, the alert and the row', async () => {
  test.setTimeout(25 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-fishing-rods' })
    recordStaged(...CHEAT_LINE)
    fs.writeFileSync(CHEAT_TARGET, CHEAT)
    step(`cheat copied to ${CHEAT_TARGET}`)
    const admin = await startFrame(frame)
    expect((await putMilestone({ game: 'HGSS', name: MILESTONE, location: '36-superrod', gameFiles: [HANDLE], archived: false })).status, `${MILESTONE} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: MILESTONE, gameName: HANDLE, followsHunt: true })).status, 'the follows card').toBeLessThan(300)
    const pages: Record<string, Page> = { admin, follows: await cardWindow(frame.app!, `HGSS — ${HANDLE}`) }
    const card = await launchHgss(admin, HANDLE)
    expect(await readTile(), 'not the save\'s start tile').toEqual({ map: 36, x: 467, y: 392, facing: 'up' })
    for (const [addr, original, patched] of PATCH_SITES) {
      await expect.poll(async () => [original, patched].includes(await readU16(addr)), { timeout: MINUTE, intervals: [500] }).toBe(true)
      expect(await readU16(addr), `patch site ${addr.toString(16)} active at launch`).toBe(original)
    }
    await shotAll('01-launched', pages)

    const from = backendLog().length
    const since = await startWild(card, { phase: MILESTONE, target: 'ShinyTarget', mode: 'FishSuperRod' })
    await waitForBattles(from, 2, 5 * MINUTE)
    const before = foes()
    expect(before.filter((f) => f.shiny), 'a shiny before the cheat was armed').toEqual([])
    const armAt = new Date().toISOString()
    const hotkey = sendCheatHotkey()
    expect(hotkey.sent, `EmuHawk was not the foreground window when the hotkey was sent; the foreground was ${hotkey.foreground}`).toBe(true)
    for (const [addr] of PATCH_SITES) step(`patch site ${addr.toString(16)} after hotkey = ${(await readU16(addr)).toString(16)}`)
    step(`armed at ${armAt}`)
    await shotAll('02-armed', pages)

    await seen(SHINY, 1, 5 * MINUTE)
    await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the park on the shiny', timeout: 30_000 }).toBe('Waiting')
    await expect(card.getByText('Resume', { exact: true }), 'Resume on the card').toBeVisible({ timeout: 30_000 })
    await shotAll('03-parked', pages)
    const after = foes().slice(before.length)
    step(`foes after the arm: ${JSON.stringify(after)}`)
    expect(after.slice(0, -1).length, 'more than the one ordinary foe a cast already under way can give').toBeLessThanOrEqual(1)
    const found = after.at(-1)!
    expect(found.shiny, 'the last foe is not shiny').toBe(true)

    let title = 'none'
    await expect.poll(async () => (title = await alertTitle(armAt)), { message: `no alert for ${HANDLE} in the shiny channel`, timeout: MINUTE, intervals: [5000] })
      .not.toBe('none')
    step(`Discord alert title: "${title}"`)
    expect(title, 'the alert\'s title').toBe(`:sparkles: Shiny ${found.name} found on ${HANDLE}! :sparkles:`)

    await cancelEventAndBot(card)
    const log = backendLog().slice(from)
    checkCasts(castsIn(log), 'SuperRod', 1)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), 'the SaveRAM differs from its .bak').toBe(true)
    step('SaveRAM equals .bak')
    await shutdown(frame, admin)
    checkRows(HANDLE, MILESTONE, since, log, 'SuperRod')
    const rows = rowsFor(HANDLE, MILESTONE, since)
    expect(rows.filter((r) => r.shiny).length, 'not exactly one shiny row').toBe(1)
    const newest = rows.at(-1)!
    expect([newest.species, newest.shiny], `the newest row is not the shiny ${found.name}`).toEqual([SPECIES[found.name], true])
  } finally {
    await teardown(frame, () => {
      if (fs.existsSync(CHEAT_TARGET)) {
        fs.rmSync(CHEAT_TARGET)
        dropStaged(...CHEAT_LINE)
        step(`cheat removed: ${CHEAT_TARGET}`)
      }
    })
  }
})
