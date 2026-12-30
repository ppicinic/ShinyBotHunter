import * as fs from 'fs'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { backendLines, dashboardState, shotAll, step } from './driver'
import { readRegistered } from './fishing'
import {
  assertLocalStores, cancelBot, launchHgss, milestoneDoc, putMilestone, saveOf, shutdown, stageCopy, startAction, startFrame, startWild, teardown, WILD,
  type Frame
} from './milestones'
import { MINUTE, readTile } from './static'

const HANDLE = 'HG-FishRefuse'
const CHAIN = 'Chained Encounter'
const OLD = 'QA Old Rod'
const GOOD = 'QA Good Rod'
const GRASS = 'QA Route 32'
const ROUTE4 = 'QA Route 4'
const ROUTE47 = 'QA Route 47'
const LOCATIONS = { [OLD]: '36-oldrod', [GOOD]: '36-goodrod', [GRASS]: '36-land', [ROUTE4]: '12-oldrod', [ROUTE47]: '151-oldrod' }

const NO_GOOD_ROD = 'The Good Rod is not in your Key Items.'
const KEY_ITEMS_UNREADABLE = 'The Key Items could not be read; try again once the game is in the field.'
const NO_SPOT = 'No fishing spot: Run is refused until one is set'
const TYPES = [
  ['FishOldRod', 'Fishing (Old Rod)', false],
  ['FishGoodRod', `Fishing (Good Rod) (${NO_GOOD_ROD})`, true],
  ['FishSuperRod', 'Fishing (Super Rod) (The Super Rod is not in your Key Items.)', true]
]
const RUN_CONTROLS = ['Run left-right', 'Run up-down', 'Spin', 'Range']

const typeSelect = (form: Locator): Locator => form.getByTestId('param-EncounterType').locator('select')
const fishingTypes = (form: Locator): Promise<(string | boolean | null)[][]> =>
  typeSelect(form).locator('option[value^="Fish"]').evaluateAll((os) => os.map((o) => [(o as HTMLOptionElement).value, o.textContent, (o as HTMLOptionElement).disabled]))

async function pick(form: Locator, milestone: string): Promise<void> {
  const select = form.getByTestId('param-PhaseName').locator('select')
  await expect(select.locator(`option[value="${milestone}"]`), `${milestone} is not offered`).toBeAttached({ timeout: 30_000 })
  await select.selectOption(milestone)
}

async function openForm(card: Locator, action: string): Promise<void> {
  await card.page().getByRole('button', { name: 'Bot Control', exact: true }).click()
  await card.getByRole('button', { name: action, exact: true }).click()
}

async function openEditor(admin: Page, name: string, line: string): Promise<Locator> {
  await admin.getByRole('button', { name: 'Milestone Editor', exact: true }).click()
  const selects = admin.getByRole('heading', { name: 'Select Milestone', exact: true }).locator('xpath=following-sibling::div[1]').locator('select')
  await selects.first().selectOption('HGSS')
  await selects.nth(1).selectOption(name)
  const section = admin.getByTestId('editor-anchor')
  await expect(section.getByText(line, { exact: true }), `${name}: the editor's anchor line`).toBeVisible({ timeout: 30_000 })
  return section
}

async function setAnchor(section: Locator, line: string): Promise<void> {
  await section.locator('select').selectOption('0')
  await section.getByRole('button', { name: 'Set anchor here', exact: true }).click()
  await expect(section.getByText('Saved. Read from bot #0; nothing was pressed.', { exact: true }), 'Set anchor here').toBeVisible({ timeout: 10_000 })
  await expect(section.getByText(line, { exact: true }), 'the editor\'s line for the set anchor').toBeVisible()
}

async function clearAnchor(section: Locator, name: string, message: string, line: string): Promise<void> {
  await section.getByRole('button', { name: 'Clear', exact: true }).click()
  await expect(section.getByText(message, { exact: true }), `Clear on ${name}`).toBeVisible({ timeout: 10_000 })
  await expect(section.getByText(line, { exact: true }), `${name}: the editor's anchor line after Clear`).toBeVisible()
  await expect(section.getByRole('button', { name: 'Clear', exact: true }), `${name}: Clear with no anchor set`).toHaveCount(0)
  expect(milestoneDoc('HGSS', name).Anchor ?? null, `${name}: the stored anchor after Clear`).toBeNull()
}

async function noEvent(what: string): Promise<void> {
  expect((await dashboardState())?.eventState, `${what}: an event started`).toBe('None')
  expect(backendLines(/\[(Fishing|Orchestrator|Navigator)\] (?!Cut is )/), `${what}: the hunt logged a line`).toEqual([])
}

async function refused(args: Record<string, unknown>, sentence: string): Promise<void> {
  const res = await startAction(0, { EventName: WILD, TargetType: 'ShinyTarget', ...args })
  expect([res.status, res.text], `the Start ${JSON.stringify(args)}`).toEqual([400, sentence])
  await noEvent(sentence)
}

async function refusedOnCard(card: Locator, phase: string, mode: 'Run' | 'FishOldRod', sentence: string): Promise<void> {
  await expect(startWild(card, { phase, target: 'ShinyTarget', mode, yRange: mode === 'Run' ? 1 : undefined })).rejects.toThrow(`the Run was refused: "${sentence}"`)
  await noEvent(sentence)
}

function saveUnchanged(): void {
  expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), 'the SaveRAM differs from its .bak').toBe(true)
  step('SaveRAM equals .bak')
}

test('hgss-fishing-refusals: the fishing types and fills on the forms, the anchor lines, and each refused Start', async () => {
  test.setTimeout(25 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-fishing-old' })
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }
    for (const [name, location] of Object.entries(LOCATIONS)) {
      expect((await putMilestone({ game: 'HGSS', name, location, gameFiles: [HANDLE], archived: false })).status, `${name} saved`).toBe(200)
    }
    const card = await launchHgss(admin, HANDLE)
    const start = await readTile()
    expect([start.map, start.x, start.y], 'not the save\'s start tile').toEqual([36, 468, 419])
    expect(await readRegistered(), 'the save has an item registered').toEqual([0, 0])
    const facing = start.facing[0].toUpperCase() + start.facing.slice(1)

    for (const action of [WILD, CHAIN]) {
      await openForm(card, action)
      await expect.poll(() => fishingTypes(card), { message: `${action}: the fishing types, their names and reasons`, timeout: 30_000 }).toEqual(TYPES)
      await card.getByTestId('param-TargetType').locator('select').selectOption('ShinyTarget')
      await pick(card, GRASS)
      if (action === WILD) await expect(typeSelect(card), `${GRASS} fills Run`).toHaveValue('Run')
      await pick(card, OLD)
      await expect(typeSelect(card), `${action}: ${OLD} fills its type`).toHaveValue('FishOldRod')
      await expect(card.getByTestId('param-xRange'), `${action}: X Range on a fishing type`).toHaveCount(0)
      await expect(card.getByTestId('param-yRange'), `${action}: Y Range on a fishing type`).toHaveCount(0)
      const run = card.getByRole('button', { name: 'Run', exact: true })
      await expect(run, `${action}: Run with ${OLD} filled`).toBeEnabled()
      await shotAll(`01-filled-${action.split(' ')[0]}`, pages)
      await pick(card, GOOD)
      await expect(typeSelect(card), `${action}: the greyed type ${GOOD} fills is cleared`).toHaveValue('')
      await expect(run, `${action}: Run with no type`).toBeDisabled()
      await shotAll(`02-cleared-${action.split(' ')[0]}`, pages)
    }

    await admin.getByRole('button', { name: 'Plan Editor', exact: true }).click()
    await admin.getByTestId('plan-game').selectOption('HGSS')
    const planStep = admin.getByTestId('plan-default')
    for (const [name, type] of [[OLD, 'FishOldRod'], [GOOD, 'FishGoodRod']]) {
      await pick(planStep, name)
      await expect(typeSelect(planStep), `a plan step: ${name} fills its type, with no bot to grey it`).toHaveValue(type)
    }
    await shotAll('03-plan-step', pages)

    const generated = 'map 36 (467, 392), facing Up, fish with the Old Rod'
    await openForm(card, WILD)
    const cardLine = card.getByTestId('milestone-anchor')
    await pick(card, OLD)
    await expect(cardLine, `the card's anchor line for ${OLD}`).toHaveText('Anchor: map 36 (467, 392), fish with the Old Rod, generated')
    await pick(card, ROUTE4)
    await expect(cardLine, `the card's anchor line for ${ROUTE4}`).toHaveText(`${NO_SPOT} in the Milestone Editor.`)
    await shotAll('04-card-no-spot', pages)

    let section = await openEditor(admin, GRASS, 'Anchor: map 36 (457, 391), run left-right ±3, generated')
    for (const label of RUN_CONTROLS) await expect(section.getByLabel(label, { exact: true }), `${GRASS}: ${label}`).toHaveCount(1)
    section = await openEditor(admin, OLD, `Anchor: ${generated}, generated`)
    for (const label of RUN_CONTROLS) await expect(section.getByLabel(label, { exact: true }), `${OLD}: ${label}`).toHaveCount(0)
    await expect(section, 'the editor\'s hint for a rod milestone').toContainText('Stand the bot facing the water.')
    await setAnchor(section, `Anchor: map 36 (468, 419), facing ${facing}, fish with the Old Rod, set on this milestone`)
    await expect(section.getByText(`Generated: ${generated} (not used while one is set)`, { exact: true }), 'the generated spot under the set one').toBeVisible()
    await shotAll('05-editor-set', pages)
    await refusedOnCard(card, OLD, 'FishOldRod', `Route 32 - Old Rod: the anchor (468, 419) facing ${facing} does not face water.`)
    await expect(cardLine, 'the card\'s line for the set anchor').toHaveText('Anchor: map 36 (468, 419), fish with the Old Rod, set on this milestone')
    await shotAll('06-not-facing-water', pages)
    section = await openEditor(admin, OLD, `Anchor: map 36 (468, 419), facing ${facing}, fish with the Old Rod, set on this milestone`)
    await clearAnchor(section, OLD, 'Cleared. The generated spot is used again.', `Anchor: ${generated}, generated`)

    section = await openEditor(admin, ROUTE4, `${NO_SPOT}.`)
    await setAnchor(section, `Anchor: map 36 (468, 419), facing ${facing}, fish with the Old Rod, set on this milestone`)
    await refusedOnCard(card, ROUTE4, 'FishOldRod', 'Route 4 - Old Rod: the anchor (468, 419) is on map 36, which is not part of this location.')
    await shotAll('07-another-map', pages)
    section = await openEditor(admin, ROUTE4, `Anchor: map 36 (468, 419), facing ${facing}, fish with the Old Rod, set on this milestone`)
    await clearAnchor(section, ROUTE4, `Cleared. ${NO_SPOT}.`, `${NO_SPOT}.`)
    await shotAll('08-editor-cleared', pages)
    await refusedOnCard(card, ROUTE4, 'FishOldRod', 'Route 4 - Old Rod: no fishing spot; stand facing its water and set the anchor in the Milestone Editor.')

    await refusedOnCard(card, ROUTE47, 'FishOldRod',
      'Route 47 - Old Rod: no path from where the bot stands to the anchor (131, 393). The only HM the bot uses is Cut, with the move in the party and the Hive Badge. Standing on the anchor, the hunt can start.')
    await shotAll('09-no-path', pages)

    await refusedOnCard(card, OLD, 'Run', 'Route 32 - Old Rod is not hunted with Run.')
    await refused({ PhaseName: OLD, EncounterType: 'Spin' }, 'Route 32 - Old Rod is not hunted with Spin.')
    await refused({ PhaseName: OLD, EncounterType: 'Headbutt' }, 'Route 32 - Old Rod is not hunted with Headbutt.')
    await refused({ PhaseName: OLD, EncounterType: 'FishGoodRod' }, 'Route 32 - Old Rod is not hunted with Fishing (Good Rod).')
    await refused({ PhaseName: GRASS, EncounterType: 'FishOldRod' }, 'Route 32 - Grass is not hunted with Fishing (Old Rod).')
    await refused({ PhaseName: GOOD, EncounterType: 'FishGoodRod' }, NO_GOOD_ROD)
    const leg = (PhaseName: string, EncounterType: string): Record<string, unknown> =>
      ({ EventName: CHAIN, Legs: [{ PhaseName, TargetType: 'ShinyTarget', EncounterType, yRange: 1 }] })
    await refused(leg(OLD, 'Run'), 'Route 32 - Old Rod is not hunted with Run.')
    await refused(leg(GRASS, 'FishOldRod'), 'Route 32 - Grass is not hunted with Fishing (Old Rod).')
    await refused(leg(GOOD, 'FishGoodRod'), NO_GOOD_ROD)

    expect(await readTile(), 'the player moved or turned').toEqual(start)
    expect(await readRegistered(), 'a refused Start registered a rod').toEqual([0, 0])
    await shotAll('10-all-refused', pages)
    await cancelBot(card)
    saveUnchanged()

    // Last, since the other checks are done by now: with no Continue there is no save data to read the bag from.
    const title = await launchHgss(admin, HANDLE, { continue: false })
    expect((await readTile()).map, 'the game is past the title screen').toBe(-1)
    await refused({ PhaseName: OLD, EncounterType: 'FishOldRod' }, KEY_ITEMS_UNREADABLE)
    await shotAll('11-title-screen', pages)
    await cancelBot(title)
    saveUnchanged()
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
