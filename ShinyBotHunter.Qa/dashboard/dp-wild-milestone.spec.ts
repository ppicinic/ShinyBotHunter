import * as fs from 'fs'
import { expect, test, type ElectronApplication, type Page } from '@playwright/test'
import { backendLines, backendLog, clearMacro, dashboardState, runMacro, shotAll, step } from './driver'
import {
  anchoredMilestone, armAndPark, checkBattle, checkRows, ENCOUNTER, flee, GAME, OVER, parseEncounter, resume, waitDp, walkTo, WALKING, withHunt, writeRepel
} from './dp-wild'
import { readTile } from './dppt-starter'
import {
  ANCHOR_HUNT, cancelBot, cardWindow, claimMilestone, milestoneDoc, milestoneMessages, putMilestone, RUN_FROM, seedCaught, subscribe, type MilestoneRow
} from './milestones'
import { battles, offered, startWild } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

const HANDLE = `${GAME.handle}-Milestone`
const ROUTE_201 = { location: '342-land', place: 'Route 201 - Grass', name: `QA ${GAME.flavor} Route 201`, species: 'Starly', seededFemale: 'starly;f', amount: 2 }
const MINE = { location: '198-land', place: 'Oreburgh Mine B1F - Cave', name: `QA ${GAME.flavor} Mine`, species: 'Geodude', seededFemale: null, amount: 1 }
const SANDGEM = { name: `QA ${GAME.flavor} Sandgem`, tile: { map: 418, x: 177, y: 843 } }

const ANCHOR = { map: 342, x: 143, y: 844 }
const RUN_MACRO = `M.Right.148.${GAME.xPosition}:H.B.1;M.Left.138.${GAME.xPosition}`
const AWAY = { map: 342, x: 156, y: 844 }
const HOME_MACRO = `M.Left.143.${GAME.xPosition}:H.B.1`
const MOST_BATTLES = 30
const FEMALE_BELOW = 127
const PRESETS = ['None (all 0)', 'LivingDex (male sprites)', 'LivingDex (female sprites)', ...(GAME.flavor === 'DP' ? ['Version exclusives'] : [])]

type Made = typeof ROUTE_201 | typeof MINE
type EditorRow = { name: string; formCode: string; requireForm: boolean }
type StoredRow = { Name: string; SpeciesId: number; Amount: number; FormCode: string; RequireSpecificForm: boolean; Hidden?: boolean; Gender?: 1 | 2 }

const storedRows = (name: string): StoredRow[] => milestoneDoc(GAME.flavor, name).Pokemon

async function makeInTheEditor(admin: Page, { location, place, name, species, seededFemale, amount }: Made): Promise<void> {
  const milestones = admin.getByRole('heading', { name: 'Select Milestone', exact: true }).locator('xpath=following-sibling::div[1]').locator('select').nth(1)
  const nameInput = admin.getByPlaceholder('New milestone name')
  const rows = admin.locator('table:has(th:text-is("Version")) tbody tr')
  const indexOf = async (match: (r: EditorRow) => boolean): Promise<number> => (await rows.evaluateAll((trs) => trs.map((tr) => {
    const [first, second] = Array.from(tr.querySelectorAll<HTMLInputElement>('td input[type="text"]'))
    return { name: first.value, formCode: second.value, requireForm: tr.querySelector<HTMLInputElement>('td input[type="checkbox"]')!.checked }
  }))).findIndex(match)
  const anyForm = (r: EditorRow): boolean => r.name === species && !r.requireForm

  await admin.getByRole('button', { name: 'New from game data', exact: true }).click()
  await admin.locator(`select:has(option[value="${location}"])`).selectOption(location)
  const preset = admin.locator('select:has(option[value="LivingDexFemale"])')
  await expect(preset, 'the preset a new milestone starts with').toHaveValue('LivingDex')
  await expect(preset.locator('option'), `the presets ${GAME.flavor} offers`).toHaveText(PRESETS)
  await expect(nameInput, `${location}: the name is prefilled`).toHaveValue(place)
  await expect.poll(() => indexOf(anyForm), { message: `${location}: a ${species} row`, timeout: 30_000 }).toBeGreaterThan(-1)
  if (seededFemale) {
    const female = (r: EditorRow): boolean => r.formCode === seededFemale
    await rows.nth(await indexOf(female)).getByTitle('Remove', { exact: true }).click()
    await expect.poll(() => indexOf(female), { message: `the seeded ${seededFemale} row removed` }).toBe(-1)
  }
  await rows.nth(await indexOf(anyForm)).getByTitle('Add a female row', { exact: true }).click()
  const added = rows.last()
  await expect(added.getByText('♀', { exact: true }), `+ ♀ adds ${species}'s female row last`).toBeVisible()
  await added.locator('td').nth(3).locator('input').fill(String(amount))
  await nameInput.fill(name)
  claimMilestone(GAME.flavor, name)
  await admin.getByRole('button', { name: 'Save Milestone', exact: true }).click()
  await expect(admin.getByText(`Saved "${name}" successfully`, { exact: true })).toBeVisible({ timeout: 30_000 })
  await expect(milestones, `the editor selects ${name} after its Save`).toHaveValue(name, { timeout: 30_000 })
}

type CardRow = { met: number; progress: string }
async function cardRows(page: Page): Promise<Record<string, CardRow>> {
  const rows = await page.locator('tbody tr').evaluateAll((trs) => trs.map((tr) => {
    const cells = Array.from(tr.querySelectorAll('td'))
    const name = Array.from(cells[1].querySelectorAll('span')).map((s) => s.textContent!.trim()).filter((t) => t !== '✓').join(' ')
    return [name.toLowerCase(), { met: Number(cells[2].textContent!.replace(/\D/g, '')), progress: cells[4].querySelector('span')!.textContent!.trim() }] as const
  }))
  return Object.fromEntries(rows)
}
const progressOf = async (page: Page, names: string[]): Promise<(string | undefined)[]> => {
  const rows = await cardRows(page)
  return names.map((n) => rows[n]?.progress)
}

async function makeMilestones(admin: Page, app: ElectronApplication): Promise<Record<string, Page>> {
  await admin.getByRole('button', { name: 'Milestone Editor', exact: true }).click()
  await admin.getByRole('heading', { name: 'Select Milestone', exact: true }).locator('xpath=following-sibling::div[1]').locator('select').first().selectOption(GAME.flavor)
  await expect(admin.getByRole('button', { name: 'New from game data', exact: true }), `${GAME.flavor}'s locations`).toBeEnabled({ timeout: 30_000 })
  await makeInTheEditor(admin, ROUTE_201)
  await shotAll('01-editor-route-201', { admin })
  await makeInTheEditor(admin, MINE)
  await shotAll('02-editor-mine', { admin })

  expect(milestoneDoc(GAME.flavor, ROUTE_201.name).Location, `${ROUTE_201.name}'s location`).toBe(ROUTE_201.location)
  expect(storedRows(ROUTE_201.name).filter((r) => r.FormCode === 'starly;f').map((r) => [r.Name, r.Amount, r.RequireSpecificForm]), 'one female Starly row, by its look')
    .toEqual([['Starly', 2, true]])
  expect(milestoneDoc(GAME.flavor, MINE.name).Location, `${MINE.name}'s location`).toBe(MINE.location)
  expect(storedRows(MINE.name).filter((r) => r.Gender !== undefined).map((r) => [r.Name, r.Gender, r.Amount, r.RequireSpecificForm]), 'one female Geodude row, by its gender')
    .toEqual([['Geodude', 2, 1, false]])

  const pages: Record<string, Page> = {}
  for (const [key, name, file] of [['card', ROUTE_201.name, 'card.webm'], ['mine', MINE.name, 'card-2.webm']] as const) {
    expect((await subscribe({ game: GAME.flavor, phase: name, gameName: HANDLE, followsHunt: false })).status, `subscribe ${name}`).toBe(200)
    pages[key] = await cardWindow(app, `${GAME.flavor} — ${name} (${HANDLE})`, file)
  }
  await expect.poll(() => progressOf(pages.card, ['starly', 'starly ♂', 'starly ♀']), { message: 'the caught female counts for the any-form and the female row, not for the male one', timeout: 30_000 })
    .toEqual(['1/3', '0/3', '1/2'])
  await expect.poll(() => progressOf(pages.mine, ['geodude', 'geodude ♀']), { message: 'the caught female Geodude counts for its + ♀ row', timeout: 30_000 })
    .toEqual(['1/3', '1/1'])
  return pages
}

const starlyMet = (from: number): { all: number; female: number } => {
  const met = backendLines(ENCOUNTER, from).map(parseEncounter).filter((e) => e.name === 'Starly')
  return { all: met.length, female: met.filter((e) => (parseInt(e.pid, 16) & 0xff) < FEMALE_BELOW).length }
}

test(`${HANDLE}: a milestone made with + ♀, the walk to its anchor, the hunt, a shiny, and the walk home when it completes`, async () => {
  test.setTimeout(30 * MINUTE)
  const before = (): void => {
    anchoredMilestone(HANDLE, SANDGEM.name, SANDGEM.tile)
    seedCaught(GAME.flavor, HANDLE, ROUTE_201.name, [
      { species: 396, name: 'Starly', formCode: 'starly;f', gender: 2, n: 1 },
      { species: 74, name: 'Geodude', formCode: 'geodude', gender: 2, n: 2 }
    ])
  }
  await withHunt(HANDLE, GAME.rom, { cheat: true, before, open: makeMilestones }, async (s) => {
    await walkTo(s, SANDGEM.name, SANDGEM.tile)
    await shotAll('03-in-sandgem', s.pages)

    await offered(s.card).locator('select').selectOption(ROUTE_201.name)
    await expect(s.card.getByTestId('param-EncounterType').locator('select'), 'the pick fills Run').toHaveValue('Run')
    await expect(s.card.getByTestId('param-xRange').locator('input'), 'the pick fills X').toHaveValue('5')
    await expect(s.card.getByTestId('param-yRange').locator('input'), 'the pick fills Y').toHaveValue('0')
    const from = backendLog().length
    const anchors = backendLines(ANCHOR_HUNT).length
    const at = await startWild(s.card, { mode: 'Run', xRange: 5 }, undefined, { milestone: ROUTE_201.name, target: 'PhaseTarget' })
    const hunt = ANCHOR_HUNT.exec(await waitDp(ANCHOR_HUNT, anchors + 1, MINUTE, 'the anchor line'))!
    expect(hunt.slice(1, 7), 'the anchor line').toEqual([ROUTE_201.place, '342', '143', '844', 'run left-right ±5', 'generated'])
    const first = RUN_FROM.exec(await waitDp(RUN_FROM, 1, 5 * MINUTE, 'the walk to the anchor, then the first Run'))!
    expect(first.slice(1, 4), 'the first Run, from the anchor').toEqual(['143', '844', RUN_MACRO])

    const onTheWalk = backendLines(OVER).length
    let met = { all: 0, female: 0 }
    for (let n = 1; n <= MOST_BATTLES && (met.female === 0 || met.female === met.all); n++) {
      await waitDp(OVER, onTheWalk + n, 3 * MINUTE, `battle ${n} of the hunt`)
      checkBattle(battles(backendLog())[n - 1], n)
      met = starlyMet(from)
    }
    step(`Starly met: ${met.all}, ${met.female} of them female`)
    expect(met.female > 0 && met.female < met.all, `a female and a male Starly within ${MOST_BATTLES} battles`).toBe(true)
    await expect.poll(async () => {
      const [rows, now] = [await cardRows(s.pages.card), starlyMet(from)]
      return { all: rows.starly.met - now.all, female: rows['starly ♀'].met - now.female }
    }, { message: 'the card\'s encounters less the log\'s, for all Starly and for the females', timeout: 30_000, intervals: [500] }).toEqual({ all: 0, female: 0 })
    await shotAll('04-hunting', s.pages)

    await waitDp(OVER, backendLines(OVER).length + 1, 3 * MINUTE, 'the end of a battle, to arm the cheat after')
    const { shiny } = await armAndPark(s, false, at)
    await flee()
    await writeRepel(100)
    await runMacro(`M.Right.${AWAY.x}.${GAME.xPosition}:H.B.1`)
    await clearMacro()
    await expect.poll(() => readTile(GAME.flavor), { message: 'the player 13 tiles from the anchor', timeout: 10_000, intervals: [250] }).toEqual(AWAY)
    const emptied = storedRows(ROUTE_201.name).map((r): MilestoneRow =>
      ({ name: r.Name, speciesId: r.SpeciesId, amount: 0, formCode: r.FormCode, requireSpecificForm: r.RequireSpecificForm, hidden: r.Hidden, gender: r.Gender }))
    expect((await putMilestone({ game: GAME.flavor, name: ROUTE_201.name, location: ROUTE_201.location, gameFiles: [], archived: false, pokemon: emptied })).status, 'every amount saved as 0').toBe(200)

    const walks = backendLines(WALKING).length
    await resume(s, false)
    const home = WALKING.exec(await waitDp(WALKING, walks + 1, MINUTE, 'the walk home'))!
    expect([home[1], home[4]], 'the walk home').toEqual(['Route 201 (143, 844)', HOME_MACRO])
    await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the hunt is Complete', timeout: 2 * MINUTE, intervals: [1000] }).toBe('Complete')
    expect(await readTile(GAME.flavor), 'the player is back on the anchor').toEqual(ANCHOR)
    await expect.poll(async () => (await milestoneMessages(at)).length, { message: 'the milestone message', timeout: MINUTE, intervals: [5000] }).toBeGreaterThan(0)
    const messages = await milestoneMessages(at)
    expect(messages.map((m) => m.endsWith(`${ROUTE_201.name} is complete on ${HANDLE}.`)), `one milestone message: ${JSON.stringify(messages)}`).toEqual([true])
    await shotAll('05-complete', s.pages)

    await cancelBot(s.card)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(s.frame, s.admin)
    expect(checkRows(HANDLE, at, ROUTE_201.name, from).filter((r) => r.shiny).map((r) => r.pid), 'one shiny row, the parked one').toEqual([shiny.pid])
  })
})
