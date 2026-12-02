// hgss-static-milestone-seed (docs/specs/static-encounter-milestones.md, QA; #705): the four static locations in the
// Milestone Editor: New from game data's Static section, the prefilled name (FR-8), one row at 1 under Living dex and at 0
// under the other presets (FR-9), the Anchor line with nothing to set (FR-12). Then QA Dialga saved from the Dialga draft
// and, in Bot Control, the forms' milestone lists, the Static Encounter fill (FR-13) and the two refusals (FR-4). Nothing is
// saved in game. Run line: `npx playwright test hgss-static-milestone-seed`.
import * as fs from 'fs'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { shotAll, step } from './driver'
import { ACTION, API, backendLines, DIALGA, GIRATINA, LOCATIONS, MINUTE, PALKIA, saveOf } from './static'
import {
  assertLocalStores, cancelBot, cardWindow, claimMilestone, launchHgss, milestoneDoc, picker, seed, shutdown, stageCopy, startAction,
  startFrame, subscribe, teardown, WILD, type Frame, type Preset
} from './milestones'

const HANDLE = 'HG-Seed'
const MILESTONE = 'QA Dialga'
const SLUGMA = "Slugma (Primo's egg)"
// PhaseEditorTab.staticAnchorLine, with each location's Anchor and Facing from Data/HGSS/static-encounters.json.
const STAGE_ANCHOR = 'Anchor: map 522 (16, 14), facing up, from the game data'
const PRIMO_ANCHOR = 'Anchor: map 158 (12, 12), facing up, from the game data'
// The Static section of GET milestones/HGSS/locations, in its order: PhaseMetadataController.GetLocations sorts a kind by
// name but gives a static entry the key "", so the stable sort keeps static-encounters.json's order (#720). Milestone.Id
// `<map>-static-<species>`, and the file's Name.
const STATICS = [
  { id: '522-static-483', name: LOCATIONS[DIALGA], species: 483, anchor: STAGE_ANCHOR },
  { id: '522-static-484', name: LOCATIONS[PALKIA], species: 484, anchor: STAGE_ANCHOR },
  { id: '522-static-487', name: LOCATIONS[GIRATINA], species: 487, anchor: STAGE_ANCHOR },
  { id: '158-static-218', name: LOCATIONS[SLUGMA], species: 218, anchor: PRIMO_ANCHOR }
]
// BotService.StaticChoiceRefusal and EncounterTypeRefusal.
const WRONG_CHOICE = `${MILESTONE} is at ${LOCATIONS[DIALGA]}, not ${PALKIA}.`
const WRONG_ACTION = `${LOCATIONS[DIALGA]} is hunted with Static Encounter.`

type SeedRow = { speciesId: number; name: string; amount: number }
const optionValues = async (select: Locator): Promise<string[]> =>
  (await select.locator('option').evaluateAll((os) => os.map((o) => (o as HTMLOptionElement).value))).filter((v) => v !== '')
const eventState = async (): Promise<string> => (await (await fetch(`${API}/bot/getDashboardState`)).json())['0']?.eventState

test('Static Encounter milestones from game data: the Static section, the name, one row, the fixed Anchor line, the fill and the refusals', async () => {
  test.setTimeout(15 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Static.nds', save: 'hgss.qa-sinjoh' })
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }

    // 1. The Milestone Editor, as hgss-milestone-editor drives it: New from game data, then the Static section.
    await admin.getByRole('button', { name: 'Milestone Editor', exact: true }).click()
    const selectors = admin.getByRole('heading', { name: 'Select Milestone', exact: true }).locator('xpath=following-sibling::div[1]')
    await selectors.locator('select').first().selectOption('HGSS')
    const newFromData = admin.getByRole('button', { name: 'New from game data', exact: true })
    await expect(newFromData, 'the locations did not load').toBeEnabled({ timeout: 30_000 })
    await newFromData.click()
    // In a draft the location select is the one select that lists location ids.
    const locationSelect = admin.locator(`select:has(option[value="${STATICS[0].id}"])`)
    await expect(locationSelect, 'no draft location select').toBeVisible({ timeout: 30_000 })
    const listed = await locationSelect.locator('optgroup[label="Static"] option')
      .evaluateAll((os) => os.map((o) => [(o as HTMLOptionElement).value, (o.textContent ?? '').trim()]))
    step(`the Static section: ${JSON.stringify(listed)}`)
    expect(listed, '"the Static section lists the four static locations"').toEqual(STATICS.map((s) => [s.id, s.name]))

    // 2. Each static location: the name, one row at 1 (Living dex is a new draft's preset), the Anchor line and nothing to
    // set in its section; the seed at the other presets, through the API, at 0.
    const nameInput = admin.getByPlaceholder('New milestone name')
    const rows = admin.locator('table:has(th:text-is("Version")) tbody tr')
    const section = admin.getByTestId('editor-anchor')
    for (const s of STATICS) {
      await locationSelect.selectOption(s.id)
      await expect(nameInput, `${s.name}: "the name is the location's" (FR-8)`).toHaveValue(s.name)
      const living = await seed('HGSS', s.id, 'LivingDex')
      expect(living.status, `the seed of ${s.id} at LivingDex`).toBe(200)
      const livingRows = living.json.rows as SeedRow[]
      expect(livingRows.map((r) => [r.speciesId, r.amount]), `${s.name}: the Living dex seed`).toEqual([[s.species, 1]])
      await expect(rows, `${s.name}: "one row" (FR-9)`).toHaveCount(1, { timeout: 30_000 })
      await expect(rows.first().locator('input[type="text"]').first(), `${s.name}: the row's species`).toHaveValue(livingRows[0].name)
      await expect(rows.first().locator('input[type="number"]'), `${s.name}: "amount 1 at Living dex" (FR-9)`).toHaveValue('1')
      await expect(section.locator('p').first(), `${s.name}: the Anchor line (FR-12)`).toHaveText(s.anchor)
      await expect(section.locator('button, select, input'), `${s.name}: "no button and no select" in the Anchor section (FR-12)`).toHaveCount(0)
      for (const preset of ['None', 'FemaleForms', 'VersionExclusives'] as Preset[]) {
        const other = await seed('HGSS', s.id, preset)
        expect(other.status, `the seed of ${s.id} at ${preset}`).toBe(200)
        expect((other.json.rows as SeedRow[]).map((r) => [r.speciesId, r.amount]), `${s.name}: the ${preset} seed (FR-9)`).toEqual([[s.species, 0]])
      }
      await shotAll(`01-${s.id}`, pages)
    }

    // 3. The Dialga draft saved as QA Dialga, ticked for the file; its fixed card.
    await locationSelect.selectOption(STATICS[0].id)
    await expect(nameInput).toHaveValue(STATICS[0].name)
    await nameInput.fill(MILESTONE)
    const tick = admin.getByLabel(HANDLE, { exact: true })
    await tick.click()
    await expect(tick).toBeChecked()
    claimMilestone('HGSS', MILESTONE)
    await admin.getByRole('button', { name: 'Save Milestone', exact: true }).click()
    await expect(admin.getByText(`Saved "${MILESTONE}" successfully`, { exact: true }), `"Saved "${MILESTONE}" successfully"`).toBeVisible({ timeout: 30_000 })
    const doc = milestoneDoc('HGSS', MILESTONE)
    expect([doc?.Location, doc?.GameFiles], `${MILESTONE}: Location and GameFiles`).toEqual([STATICS[0].id, [HANDLE]])
    expect((await subscribe({ game: 'HGSS', phase: MILESTONE, gameName: HANDLE })).status, 'the fixed card').toBeLessThan(300)
    pages.card = await cardWindow(frame.app!, `HGSS — ${MILESTONE} (${HANDLE})`)

    // 4. Bot Control: each form lists the picker's milestones its kind takes (ActionParamFields.offeredMilestones); only
    // Static Encounter lists QA Dialga.
    await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
    const card = await launchHgss(admin, HANDLE)
    const entries = (await picker(0)).json.milestones as { name: string; modality: string | null }[]
    expect(entries.find((e) => e.name === MILESTONE)?.modality, `${MILESTONE} on the picker`).toBe('Static')
    const milestoneSelect = card.getByTestId('param-PhaseName').first().locator('select')
    const forms: [string, string[]][] = [
      [WILD, entries.filter((e) => e.modality !== 'Static').map((e) => e.name)],
      ['HGSS Togepi Egg', entries.filter((e) => e.modality === null).map((e) => e.name)],
      [ACTION, entries.filter((e) => e.modality === 'Static' || e.modality === null).map((e) => e.name)]
    ]
    for (const [action, offered] of forms) {
      await card.getByRole('button', { name: action, exact: true }).click()
      await expect.poll(() => optionValues(milestoneSelect), { message: `${action}'s milestones`, timeout: 30_000 }).toEqual(offered)
      expect(offered.includes(MILESTONE), `${action} lists ${MILESTONE}: ${action === ACTION ? 'no' : 'yes'}`).toBe(action === ACTION)
    }
    await shotAll('02-static-form', pages)

    // 5. Picking QA Dialga fills the drop-down with Dialga (FR-13); Palkia instead is refused at Run in the card's red box.
    await milestoneSelect.selectOption(MILESTONE)
    const choice = card.getByTestId('param-StaticEncounter').locator('select')
    await expect(choice, '"picking it sets the drop-down to Dialga (Sinjoh Ruins)" (FR-13)').toHaveValue(DIALGA)
    await choice.selectOption(PALKIA)
    await card.getByRole('button', { name: 'Run', exact: true }).click()
    await expect(card.locator('div[class~="bg-red-900/20"]'), '"the red box" (FR-4)').toContainText(WRONG_CHOICE, { timeout: 30_000 })
    await shotAll('03-wrong-choice', pages)
    expect(await eventState(), 'an event started after the refusal').toBe('None')
    expect(backendLines(/\[Static\]/), 'a [Static] line after the refusal').toEqual([])

    // 6. Wild Encounter on QA Dialga, through the API: refused, as a static location is hunted only with Static Encounter.
    const wild = await startAction(0, { EventName: WILD, PhaseName: MILESTONE, TargetType: 'PhaseTarget', EncounterType: 'Run' })
    expect([wild.status, wild.text], 'the Wild Encounter Start on QA Dialga').toEqual([400, WRONG_ACTION])
    expect(await eventState(), 'an event started after the refusal').toBe('None')

    // 7. Nothing saved in game, now that EmuHawk has exited.
    await cancelBot(card)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), `${HANDLE} SaveRAM differs from its .bak`).toBe(true)
    step(`${HANDLE} SaveRAM equals .bak`)
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
