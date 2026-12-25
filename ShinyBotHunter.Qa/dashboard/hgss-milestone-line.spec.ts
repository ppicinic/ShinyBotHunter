// Milestone counts with evolutions (docs/specs/milestone-evolution-coverage.md, Testing and QA): one hunt on a SoulSilver copy
// with caught records seeded, four stages, each judged on the shinies it ran from and the one it stopped at.
import { createHash } from 'crypto'
import * as fs from 'fs'
import * as path from 'path'
import { expect, test, type Page } from '@playwright/test'
import { backendLog, dashboardState, dropStaged, psql, readU16, recordStaged, repoDir, sendCheatHotkey, settle, shotAll, sleep, step } from './driver'
import {
  assertLocalStores, cancelEventAndBot, cardWindow, clockConfig, config, fleeWhileParked, launchHgss, putMilestone, saveOf, seedCaught, seen, setAnchorHere,
  shutdown, stageCopy, startFrame, startWild, subscribe, teardown, unsubscribe, type Frame, type MilestoneRow, type Subscription
} from './milestones'
import { crashLine, MINUTE } from './static'

const HANDLE = 'SS-Line'
const NAME = 'QA Line'
const TITLE = `HGSS — ${NAME} (${HANDLE})`
const CARD: Subscription = { game: 'HGSS', phase: NAME, gameName: HANDLE, followsHunt: false }
const CHEAT_SOURCE = path.join(repoDir, 'ShinyBotHunter.Qa', 'Cheats', 'hgss-usa-rev0', 'wild-shiny.cht')
const CHEAT_TARGET = path.join(path.dirname(path.dirname(saveOf(HANDLE))), 'Cheats', `${HANDLE}.cht`)
const CHEAT = fs.readFileSync(CHEAT_SOURCE, 'utf8').replace(/\r\n/g, '\n')
const CHEAT_LINE = ['file', CHEAT_TARGET, createHash('sha256').update(CHEAT).digest('hex')]
const PATCH_SITES: [number, number, number][] = [[0x02247d90, 0x2300, 0x682b], [0x02247d98, 0xfe3f, 0xfdbb]]
const FOE = /^(\S+), isShiny: (True|False)\s*$/
const LINE_SHINY = /^(Weedle|Kakuna), isShiny: True\s*$/
const LEFT_MENU = /\[Battle\] Run left the menu: /
const FOUND_FALSE = /^Found pokemon: False\s*$/

type Amounts = { weedle: number; kakuna: number; ledyba: number; male: number; female: number }
const rows = ({ weedle, kakuna, ledyba, male, female }: Amounts): MilestoneRow[] => [
  { name: 'Weedle', speciesId: 13, formCode: 'weedle', requireSpecificForm: false, amount: weedle },
  { name: 'Kakuna', speciesId: 14, formCode: 'kakuna', requireSpecificForm: false, amount: kakuna },
  { name: 'Ledyba', speciesId: 165, formCode: 'ledyba', requireSpecificForm: false, amount: ledyba },
  { name: 'Ledyba', speciesId: 165, formCode: 'ledyba', requireSpecificForm: true, amount: male },
  { name: 'Ledyba', speciesId: 165, formCode: 'ledyba;f', requireSpecificForm: true, amount: female },
  { name: 'Hoothoot', speciesId: 163, formCode: 'hoothoot', requireSpecificForm: false, amount: 1 }
]
const LINE: Amounts = { weedle: 3, kakuna: 2, ledyba: 2, male: 0, female: 0 }
async function save(amounts: Amounts, evolutionsCover: boolean): Promise<string> {
  const at = new Date().toISOString()
  const res = await putMilestone({ game: 'HGSS', name: NAME, location: '34-land', gameFiles: [HANDLE], archived: false, pokemon: rows(amounts), evolutionsCover })
  expect(res.status, `${NAME} saved: ${res.text}`).toBe(200)
  return at
}

type CardRow = { progress: string; encounters: number }
const readCard = (page: Page): Promise<Record<string, CardRow>> => page.locator('tbody tr').evaluateAll((trs) => Object.fromEntries(trs.map((tr) => {
  const td = tr.querySelectorAll('td')
  const progress = td[4].querySelector('div')!
  const count = progress.querySelector('span')!
  const dotted = count.classList.contains('border-dotted') ? 'dotted' : ''
  return [
    Array.from(td[1].querySelectorAll('span')).map((s) => s.textContent).join('').replace('✓', ''),
    { progress: [progress.textContent, count.title, dotted].filter((x) => x !== '').join(', '), encounters: Number(td[2].textContent.replace(/,/g, '')) }
  ]
})))
const progress = async (page: Page): Promise<Record<string, string>> =>
  Object.fromEntries(Object.entries(await readCard(page)).map(([name, row]) => [name, row.progress]))
const lineEncounters = async (page: Page): Promise<number> => {
  const card = await readCard(page)
  return card['Weedle'].encounters + card['Kakuna'].encounters
}
const ALONE = { Weedle: '1/3', Kakuna: '1/2', Ledyba: '2/2', 'Ledyba♂': '0tracked', 'Ledyba♀': '2tracked' }
const COVERED = {
  ...ALONE, Weedle: '3/3, 1 caught · 2 from later evolutions, dotted', Kakuna: '2/2, 1 caught · 1 from later evolutions, dotted'
}

const count = (pattern: RegExp): number => backendLog().filter((l) => pattern.test(l)).length
type Met = { mon: string; shiny: boolean }
const metSince = (since: string): Met[] =>
  psql(config().pg, `SELECT "Species","Gender","IsShiny" FROM encounters WHERE "GameFileName"='${HANDLE}' AND "Milestone"='${NAME}' AND "Timestamp" >= '${since}' ORDER BY "Timestamp"`)
    .map((l) => l.split('|')).map(([species, gender, shiny]) => ({ mon: `${species} ${gender === '2' ? 'female' : 'male'}`, shiny: shiny === 't' }))
const shiniesSince = (since: string): string[] => metSince(since).filter((m) => m.shiny).map((m) => m.mon)

async function stopsAt(stage: string, stops: string[], since: string, foesBefore: number): Promise<void> {
  const deadline = Date.now() + 15 * MINUTE
  while (count(FOE) === foesBefore || (await dashboardState())?.eventState !== 'Waiting') {
    const crash = crashLine(backendLog())
    if (crash) throw new Error(`${stage}: the event crashed: ${crash}`)
    if (Date.now() > deadline) throw new Error(`${stage}: no stop at ${stops.join(' or ')} within 15 minutes; shinies met: ${shiniesSince(since).join(', ')}`)
    await sleep(2000)
  }
  await expect.poll(() => metSince(since).length, { message: `${stage}: one encounters row per battle`, timeout: MINUTE }).toBe(count(FOE) - foesBefore)
  const shinies = shiniesSince(since)
  step(`${stage}: shinies met: ${shinies.join(', ')}`)
  expect(shinies.slice(0, -1).filter((m) => stops.includes(m)), `${stage}: run from, but short`).toEqual([])
  expect(stops, `${stage}: the one it stopped at`).toContain(shinies.at(-1))
}

test('hgss-milestone-line: the counts with evolutions, on the card and in the hunt', async () => {
  test.setTimeout(75 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'Pokemon SoulSilver.nds', save: 'hgss.qa-ss-route30' })
    clockConfig('2026-11-30T04:05:00')
    recordStaged(...CHEAT_LINE)
    fs.writeFileSync(CHEAT_TARGET, CHEAT)
    step(`cheat copied to ${CHEAT_TARGET}`)
    seedCaught('HGSS', HANDLE, NAME, [
      { species: 13, name: 'Weedle', formCode: 'weedle', gender: 1, n: 0xf1 },
      { species: 14, name: 'Kakuna', formCode: 'kakuna', gender: 1, n: 0xf2 },
      { species: 15, name: 'Beedrill', formCode: 'beedrill', gender: 1, n: 0xf3 },
      { species: 165, name: 'Ledyba', formCode: 'ledyba;f', gender: 2, n: 0x11 },
      { species: 165, name: 'Ledyba', formCode: 'ledyba;f', gender: 2, n: 0x12 }
    ])
    const admin = await startFrame(frame)
    await save(LINE, false)
    expect((await subscribe(CARD)).status, `subscribe ${NAME}`).toBe(200)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, TITLE) }
    const card = await launchHgss(admin, HANDLE, { clock: true })
    for (const [addr, original, patched] of PATCH_SITES) {
      await expect.poll(async () => [original, patched].includes(await readU16(addr)), { timeout: MINUTE, intervals: [500] }).toBe(true)
      expect(await readU16(addr), `patch site ${addr.toString(16)} active at launch`).toBe(original)
    }

    await expect.poll(() => progress(pages.card), { message: 'the card with the switch off', timeout: MINUTE }).toMatchObject(ALONE)
    await save(LINE, true)
    await expect.poll(() => progress(pages.card), { message: 'the card re-read with the switch on', timeout: 1.5 * MINUTE }).toMatchObject(COVERED)
    await shotAll('01-covered', pages)

    const set = await setAnchorHere(0, NAME, 0, 0)
    expect(set.status, `Set anchor here: ${set.text}`).toBe(200)
    await startWild(card, { phase: NAME, mode: 'Spin' })
    await seen(FOE, 2, 10 * MINUTE)
    const armedAt = new Date().toISOString()
    const hotkey = sendCheatHotkey()
    expect(hotkey.sent, `EmuHawk was not the foreground window when the hotkey was sent; the foreground was ${hotkey.foreground}`).toBe(true)
    const metBefore = await lineEncounters(pages.card)
    await seen(LINE_SHINY, 1, 15 * MINUTE)
    await expect.poll(() => lineEncounters(pages.card), { message: 'A: the encounter pushed to the card', timeout: MINUTE }).toBeGreaterThan(metBefore)
    expect(await progress(pages.card), 'A: the card after the push').toMatchObject(COVERED)
    const first = pages.card
    expect((await unsubscribe(CARD)).status, `unsubscribe ${NAME}`).toBe(200)
    await expect.poll(() => first.isClosed(), { message: 'A: the card closed', timeout: MINUTE }).toBe(true)
    expect((await subscribe(CARD)).status, `subscribe ${NAME} again`).toBe(200)
    pages.card = await cardWindow(frame.app!, TITLE, 'card-reopened.webm')
    await expect.poll(() => progress(pages.card), { message: 'A: the card reopened', timeout: MINUTE }).toMatchObject(COVERED)
    await shotAll('02-line', pages)

    await seen(LEFT_MENU, count(LEFT_MENU) + 1, 5 * MINUTE)
    const ranFrom = shiniesSince(armedAt)
    step(`A: shinies run from: ${ranFrom.join(', ')}`)
    expect(ranFrom.filter((m) => /^1[34] /.test(m)), 'A: a Weedle or a Kakuna run from').not.toEqual([])

    let foes = count(FOE)
    await stopsAt('B', ['13 male', '13 female'], await save({ ...LINE, weedle: 4 }, true), foes)
    await shotAll('03-raised', pages)

    const stages: [string, string[], Amounts, boolean][] = [
      ['C', ['165 male'], { ...LINE, male: 2 }, true],
      ['D', ['165 female'], { weedle: 0, kakuna: 0, ledyba: 0, male: 0, female: 3 }, false]
    ]
    for (const [i, [stage, stops, amounts, evolutionsCover]] of stages.entries()) {
      await fleeWhileParked()
      await settle(3000, 'after the flee; the awaited state is not known')
      foes = count(FOE)
      const since = await save(amounts, evolutionsCover)
      await card.getByRole('button', { name: 'Run', exact: true }).click()
      step(`${stage}: Resume run`)
      await seen(FOUND_FALSE, i + 1, 2 * MINUTE, { waiting: true })
      await stopsAt(stage, stops, since, foes)
      await shotAll(`0${i + 4}-${stage}`, pages)
    }
    await expect.poll(() => progress(pages.card), { message: 'D: the female row on the card', timeout: 1.5 * MINUTE }).toMatchObject({ 'Ledyba♀': '2/3' })

    await cancelEventAndBot(card)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), 'SaveRAM differs from its .bak').toBe(true)
    await shutdown(frame, admin)
  } finally {
    await teardown(frame, () => {
      fs.rmSync(CHEAT_TARGET, { force: true })
      dropStaged(...CHEAT_LINE)
      step(`cheat removed: ${CHEAT_TARGET}`)
    })
  }
})
