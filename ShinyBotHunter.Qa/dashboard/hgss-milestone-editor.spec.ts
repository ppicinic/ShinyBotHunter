// hgss-milestone-editor (docs/specs/milestone-builder-rework.md, model 1 to 7 and defaults 1, 2, 5; #621 R8a): a milestone
// made from the game data end to end. The Milestone Editor with no emulator: New from game data on Route 30 - Grass, the
// version filter and its marks, the When markers, the presets' amounts and Hide ticks, Zubat's three rows on Route 32, Ruins
// of Alph's 28 Unown rows, the Save and the taken name, the game-file ticks and Archived read back from Mongo; the evolution
// line's switch, a row's choice and its reset, and the gender buttons (milestone-evolution-coverage.md); the milestone's fixed
// card; then the launch list of two copies at the title screen. Run line: `npx playwright test hgss-milestone-editor`.
import { expect, test, type Locator, type Page } from '@playwright/test'
import { rest, shotAll, step } from './driver'
import {
  assertLocalStores, cancelBot, cardWindow, claimMilestone, launchHgss, milestoneDoc, phaseInfo, picker, seed, shutdown, stageCopy,
  startFrame, subscribe, teardown, WILD, type Frame
} from './milestones'
import { MINUTE } from './static'

const HG = 'HG-Edit'
const SS = 'SS-Edit'
// Route 30 - Grass and Ruins of Alph (underground hall), in Data/HGSS/milestones.json.gz.
const ROUTE30 = '34-land'
const ROUTE30_NAME = 'Route 30 - Grass'
const ALPH = '315-land'
// Route 32 - Grass, where Zubat is met in both versions.
const ROUTE32 = '36-land'
// Route 30 - Grass with the Hoenn Sound playing: Route 30's species and the sound's two, met all day in both versions.
const ROUTE30_HOENN = '34-land-hoennsound'
const HOENN_SPECIES = ['Whismur', 'Linoone']
const SAVED = 'QA Edit Route 30'
const ARCHIVED = 'QA Edit Archived'
const ANY = 'QA Edit Any'
const SS_ONLY = 'QA Edit SS'
const LINE = 'QA Edit Line'
const FROM_DISK = '1-1 Starters'
// Route 30's species in the data file: each version's slots and their conditions.
const MARKERS: Record<string, string[]> = {
  Pidgey: ['morning', 'day'], Caterpie: ['morning', 'day'], Metapod: ['morning', 'day'], Weedle: ['morning', 'day'], Kakuna: ['morning', 'day'],
  Rattata: ['night'], Hoothoot: ['night'], Spinarak: ['night'], Ledyba: ['morning']
}
const VERSION: Record<string, string> = {
  Caterpie: 'HeartGold', Metapod: 'HeartGold', Spinarak: 'HeartGold', Weedle: 'SoulSilver', Kakuna: 'SoulSilver', Ledyba: 'SoulSilver'
}
const LATER_EVOLUTIONS = ['Pidgeotto', 'Pidgeot', 'Butterfree', 'Beedrill', 'Raticate', 'Noctowl', 'Ledian', 'Ariados']
const LEDYBA = 165
const KAKUNA = 14
const EEVEE = 133

type EditorRow = { name: string; formCode: string; requireForm: boolean; markers: string[]; version: string; amount: number; hidden: boolean }
type SeedRow = { speciesId: number; name: string; formCode: string; requireSpecificForm: boolean; hasFemaleForm: boolean; amount: number; hidden: boolean }
type Preset = 'None' | 'LivingDex' | 'FemaleForms' | 'VersionExclusives'

const sorted = (xs: string[]): string[] => [...xs].sort()
// One row as the table and the seed both have it, so the two can be compared
const view = (r: { name: string; formCode: string; requireForm: boolean; amount: number; hidden: boolean }): string =>
  `${r.name}|${r.formCode}|${r.requireForm}|${r.amount}|${r.hidden}`
const seedView = (r: SeedRow): string => view({ ...r, requireForm: r.requireSpecificForm })

/** The editor's Pokémon table, read from the DOM: the name and form inputs and Require form, the When pills, the Version cell, the amount, Hide. */
function editorRows(admin: Page): Promise<EditorRow[]> {
  return admin.locator('table:has(th:text-is("Version")) tbody tr').evaluateAll((trs) => trs.map((tr) => {
    const td = tr.querySelectorAll('td')
    const texts = td[0].querySelectorAll('input[type="text"]')
    return {
      name: (texts[0] as HTMLInputElement).value, formCode: (texts[1] as HTMLInputElement).value,
      requireForm: (td[0].querySelector('input[type="checkbox"]') as HTMLInputElement).checked,
      markers: Array.from(td[1].querySelectorAll('span')).map((s) => (s.textContent ?? '').trim()),
      version: (td[2].textContent ?? '').trim(), amount: Number((td[3].querySelector('input') as HTMLInputElement).value),
      hidden: (td[4].querySelector('input') as HTMLInputElement).checked
    }
  }))
}

async function seedRows(location: string, preset: Preset, version?: 'HeartGold' | 'SoulSilver'): Promise<SeedRow[]> {
  const res = await seed('HGSS', location, preset, version)
  expect(res.status, `the seed of ${location} at ${preset}`).toBe(200)
  return res.json.rows as SeedRow[]
}

test('hgss-milestone-editor: New from game data, presets, Save, ticks and archive, the card, the launch lists', async () => {
  test.setTimeout(20 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  stageCopy(HG, { rom: 'HG-Route32.nds', save: null })
  stageCopy(SS, { rom: 'Pokemon SoulSilver.nds', save: null })
  try {
    const admin = await startFrame(frame)
    const app = frame.app!
    const pages: Record<string, Page> = { admin }
    const table = admin.locator('table:has(th:text-is("Version")) tbody tr')
    const selectors = admin.getByRole('heading', { name: 'Select Milestone', exact: true }).locator('xpath=following-sibling::div[1]')
    const milestoneSelect = selectors.locator('select').nth(1)
    const newFromData = admin.getByRole('button', { name: 'New from game data', exact: true })
    // In a draft the location select is the one select that lists location ids; the preset select the one with Female forms.
    const locationSelect = admin.locator(`select:has(option[value="${ROUTE30}"])`)
    const presetSelect = admin.locator('select:has(option[value="VersionExclusives"])')
    const nameInput = admin.getByPlaceholder('New milestone name')
    const save = admin.getByRole('button', { name: 'Save Milestone', exact: true })
    const saved = (name: string): Locator => admin.getByText(`Saved "${name}" successfully`, { exact: true })
    // A new milestone's Save shows its sentence, then rereads the metadata before it selects the saved milestone and drops
    // the draft; the next click waits for that, so a late reset cannot undo it.
    const savedNew = async (name: string): Promise<void> => {
      await expect(saved(name), `"Saved "${name}" successfully"`).toBeVisible({ timeout: 30_000 })
      await expect(milestoneSelect, `the editor did not select ${name} after its Save`).toHaveValue(name, { timeout: 30_000 })
    }
    const rowsShown = async (n: number, what: string): Promise<EditorRow[]> => {
      await expect.poll(async () => (await editorRows(admin)).length, { message: what, timeout: 30_000 }).toBe(n)
      return editorRows(admin)
    }
    // The species' first row, its any-form row, as the seed puts it first; with a form code, that form's.
    const rowOf = async (name: string, formCode?: string): Promise<Locator> => {
      const i = (await editorRows(admin)).findIndex((r) => r.name === name && (formCode === undefined || r.formCode === formCode))
      expect(i, `no ${formCode ?? name} row in the editor`).toBeGreaterThan(-1)
      return table.nth(i)
    }
    const openEditor = async (): Promise<void> => {
      await admin.getByRole('button', { name: 'Milestone Editor', exact: true }).click()
      await selectors.locator('select').first().selectOption('HGSS')
      await expect(newFromData, 'the locations did not load').toBeEnabled({ timeout: 30_000 })
    }
    const hide = async (name: string): Promise<void> => {
      const box = (await rowOf(name)).locator('td').nth(4).locator('input')
      await box.check()
      await expect(box, `${name}'s Hide is ticked`).toBeChecked()
    }
    const startDraft = async (location: string): Promise<void> => {
      await newFromData.click()
      await locationSelect.selectOption(location)
    }

    // (a) New from game data on Route 30 - Grass: the prefilled name; for both versions the seed's rows, one any-form row for
    // each of the 9 species, with their marks and markers (a Male or Female row shares its species' marks), then the hidden ones.
    await openEditor()
    await startDraft(ROUTE30)
    await expect(nameInput, '"the name is prefilled"').toHaveValue(ROUTE30_NAME)
    const livingDex = await seedRows(ROUTE30, 'LivingDex')
    const both = await rowsShown(livingDex.length, `"Both versions: the seed's ${livingDex.length} rows"`)
    step(`Route 30, both versions: ${JSON.stringify(both)}`)
    const met = both.filter((r) => !r.hidden)
    expect(sorted(met.filter((r) => !r.requireForm).map((r) => r.name)), '"Route 30\'s 9 species, one any-form row each"').toEqual(sorted(Object.keys(MARKERS)))
    expect(sorted(both.filter((r) => r.hidden).map((r) => `${r.name} ${r.requireForm} ${r.amount}`)), '"their later evolutions, any-form, hidden at 0"')
      .toEqual(sorted(LATER_EVOLUTIONS.map((name) => `${name} false 0`)))
    for (const r of met) {
      expect(r.version, `"the version marks": ${r.name}`).toBe(VERSION[r.name] ?? 'both')
      expect(r.markers, `"the When markers": ${r.name}`).toEqual(MARKERS[r.name])
    }
    await shotAll('01-route30-both', pages)
    for (const version of ['HeartGold', 'SoulSilver'] as const) {
      await admin.getByRole('button', { name: `${version} only`, exact: true }).click()
      const seeded = await seedRows(ROUTE30, 'LivingDex', version)
      await expect.poll(async () => (await editorRows(admin)).map(view), { message: `"${version} only: that version's seed"`, timeout: 30_000 })
        .toEqual(seeded.map(seedView))
      const only = await editorRows(admin)
      expect(only.filter((r) => !r.requireForm && !r.hidden).length, `"${version} only: 6 any-form rows shown"`).toBe(6)
      expect(only.filter((r) => r.version !== 'both' && r.version !== version), `${version} only: rows of the other version`).toEqual([])
    }
    await admin.getByRole('button', { name: 'Both versions', exact: true }).click()
    await rowsShown(livingDex.length, 'back to both versions')
    // The species with two looks, from the seed: their Male and Female rows follow the any-form row.
    const twoLooks = [...new Set(livingDex.filter((r) => r.hasFemaleForm && !r.hidden).map((r) => r.name))]
    step(`Route 30's species with two looks: ${twoLooks.join(', ')}`)
    expect(twoLooks.length, 'Route 30 has a species with two looks').toBeGreaterThan(0)

    // (b) Presets (H-4): a typed amount and a changed Hide tick kept across a change of preset and of version; four presets;
    // Female forms; Zubat's three rows on Route 32 under each preset; 28 Unown rows on Ruins of Alph. Pidgey has one look, so
    // every preset seeds it shown.
    await expect(presetSelect, 'a new draft is Living dex').toHaveValue('LivingDex')
    await (await rowOf('Pidgey')).locator('input[type="number"]').fill('5')
    await hide('Pidgey')
    const want = (rows: SeedRow[]): string[] => rows.map((r) => r.name === 'Pidgey' ? view({ ...r, requireForm: false, amount: 5, hidden: true }) : seedView(r))
    const tableIs = (rows: SeedRow[], what: string): Promise<void> =>
      expect.poll(async () => (await editorRows(admin)).map(view), { message: what, timeout: 30_000 }).toEqual(want(rows))
    await presetSelect.selectOption('VersionExclusives')
    const exclusives = await seedRows(ROUTE30, 'VersionExclusives')
    await tableIs(exclusives, '"Pidgey stays 5 and hidden, and every other row equals the Version exclusives seed"')
    await admin.getByRole('button', { name: 'HeartGold only', exact: true }).click()
    await tableIs(await seedRows(ROUTE30, 'VersionExclusives', 'HeartGold'), '"HeartGold only: Pidgey stays 5 and hidden"')
    await admin.getByRole('button', { name: 'Both versions', exact: true }).click()
    await tableIs(exclusives, '"back to both versions: Pidgey stays 5 and hidden"')
    expect(await presetSelect.locator('option').evaluateAll((os) => os.map((o) => (o as HTMLOptionElement).value)), '"the preset select offers 4 options"')
      .toEqual(['None', 'LivingDex', 'FemaleForms', 'VersionExclusives'])
    await shotAll('02-version-exclusives', pages)
    await presetSelect.selectOption('FemaleForms')
    await tableIs(await seedRows(ROUTE30, 'FemaleForms'), '"the Female forms rows, Pidgey still 5 and hidden"')
    const femaleRows = await editorRows(admin)
    step(`Female forms: ${JSON.stringify(femaleRows)}`)
    for (const name of twoLooks) {
      const forms = femaleRows.filter((r) => r.name === name)
      expect(forms.filter((r) => !r.requireForm).map((r) => [r.amount, r.hidden]), `"${name}'s any-form row at 0, hidden"`).toEqual([[0, true]])
      expect(forms.filter((r) => r.requireForm && !r.formCode.endsWith(';f')).map((r) => [r.amount, r.hidden]), `"${name}'s Male row at 0, shown"`).toEqual([[0, false]])
      expect(forms.filter((r) => r.formCode.endsWith(';f')).map((r) => r.amount >= 1 && !r.hidden), `"${name}'s Female row at 1 or more, shown"`).toEqual([true])
    }
    const oneLook = femaleRows.filter((r) => !twoLooks.includes(r.name) && r.name !== 'Pidgey')
    expect(oneLook.map((r) => [r.name, r.requireForm, r.amount, r.hidden]), '"every one-look species: its any-form row, at 0, shown"')
      .toEqual(oneLook.map((r) => [r.name, false, 0, false]))
    await shotAll('03-female-forms', pages)

    // Route 32 (H-3, H-4, H-6): Zubat's any-form, Male and Female rows as [form code, Require form, amount, Hide].
    await locationSelect.selectOption(ROUTE32)
    const zubat: [Preset, (string | boolean | number)[][]][] = [
      ['LivingDex', [['zubat', false, 3, false], ['zubat', true, 2, false], ['zubat;f', true, 0, false]]],
      ['FemaleForms', [['zubat', false, 0, true], ['zubat', true, 0, false], ['zubat;f', true, 2, false]]],
      ['VersionExclusives', [['zubat', false, 0, false], ['zubat', true, 0, true], ['zubat;f', true, 0, true]]],
      ['None', [['zubat', false, 0, false], ['zubat', true, 0, false], ['zubat;f', true, 0, false]]]
    ]
    for (const [preset, rows] of zubat) {
      await presetSelect.selectOption(preset)
      const seeded = await seedRows(ROUTE32, preset)
      await expect.poll(async () => (await editorRows(admin)).map(view), { message: `"Route 32 at ${preset} equals its seed"`, timeout: 30_000 })
        .toEqual(seeded.map(seedView))
      expect((await editorRows(admin)).filter((r) => r.name === 'Zubat').map((r) => [r.formCode, r.requireForm, r.amount, r.hidden]), `"Zubat's three rows at ${preset}"`)
        .toEqual(rows)
      if (preset === 'LivingDex') await shotAll('04-zubat', pages)
    }
    await presetSelect.selectOption('LivingDex')
    await locationSelect.selectOption(ALPH)
    const unown = await rowsShown(28, '"28 Unown rows"')
    expect(unown.map((r) => `${r.name} ${r.amount} ${r.hidden}`), '"28 Unown rows at 1, none hidden"').toEqual(Array(28).fill('Unown 1 false'))
    expect(new Set(unown.map((r) => r.formCode)).size, '"with distinct form codes"').toBe(28)
    await shotAll('05-alph', pages)

    // The sound entries: the location select's sections, the plain kinds then the two sounds; Route 30 with the Hoenn Sound,
    // its name prefilled, with Route 30's species and Whismur and Linoone, both all day and in both versions, and no Sinnoh
    // Sound species (Buizel, Bidoof). Static follows Headbutt: PhaseMetadataController.GetLocations sorts by sound (none
    // first), then by the Modality enum, where Static is last; MilestoneSelectSection.byModality keeps the server's order.
    expect(await locationSelect.locator('optgroup').evaluateAll((gs) => gs.map((g) => (g as HTMLOptGroupElement).label)), '"the location select\'s sections"')
      .toEqual(['Land', 'Surf', 'Old Rod', 'Good Rod', 'Super Rod', 'Rock Smash', 'Headbutt', 'Static', 'Hoenn Sound', 'Sinnoh Sound'])
    await locationSelect.selectOption(ROUTE30_HOENN)
    await expect(nameInput, '"the name is prefilled"').toHaveValue(`${ROUTE30_NAME} - Hoenn Sound`)
    const hoenn = await rowsShown((await seedRows(ROUTE30_HOENN, 'LivingDex')).length, `"${ROUTE30_HOENN}: the seed's rows"`)
    step(`Route 30 with the Hoenn Sound, both versions: ${JSON.stringify(hoenn)}`)
    expect(sorted(hoenn.filter((r) => !r.requireForm && !r.hidden).map((r) => r.name)), '"Route 30\'s 9 species and Whismur and Linoone, one any-form row each"')
      .toEqual(sorted([...Object.keys(MARKERS), ...HOENN_SPECIES]))
    for (const name of HOENN_SPECIES) {
      expect(hoenn.filter((r) => !r.requireForm && r.name === name).map((r) => [r.markers, r.version]), `"${name}: all day, both versions"`)
        .toEqual([[['all day'], 'both']])
    }
    await shotAll('05b-hoenn-sound', pages)

    // (c) Save: every Caterpie row removed, Ditto added, Pidgey's Hide ticked, renamed; nothing stored before Save; the taken name refused.
    await locationSelect.selectOption(ROUTE30)
    await rowsShown(livingDex.length, 'Route 30 again')
    const caterpies = async (): Promise<number> => (await editorRows(admin)).filter((r) => r.name === 'Caterpie').length
    for (let n = await caterpies(); n > 0; n--) {
      await (await rowOf('Caterpie')).getByTitle('Remove', { exact: true }).click()
      await expect.poll(caterpies, { message: `"${n - 1} Caterpie rows left"`, timeout: 30_000 }).toBe(n - 1)
    }
    await admin.getByRole('button', { name: '+ Add', exact: true }).click()
    await table.last().locator('input[type="text"]').first().fill('Ditto')
    await hide('Pidgey')
    await nameInput.fill(SAVED)
    // Fails unless the PhaseInfos count for the name is 0, so it is the "before Save" check too.
    claimMilestone('HGSS', SAVED)
    await save.click()
    await savedNew(SAVED)
    const doc = milestoneDoc('HGSS', SAVED)
    expect(doc?.Location, `${SAVED}: Location`).toBe(ROUTE30)
    expect(doc.Pokemon.map((p: { Name: string }) => p.Name), `${SAVED}: "Ditto and no Caterpie"`).toContain('Ditto')
    expect(doc.Pokemon.map((p: { Name: string }) => p.Name), `${SAVED}: "no Caterpie"`).not.toContain('Caterpie')
    // False is not written (FR-42): only the ticked rows have the key.
    expect(sorted(doc.Pokemon.filter((p: object) => 'Hidden' in p).map((p: { Name: string; Hidden: boolean }) => `${p.Name} ${p.Hidden}`)),
      `${SAVED}: "Pidgey and the later evolutions Hidden, no other row with the key"`).toEqual(sorted(['Pidgey', ...LATER_EVOLUTIONS].map((name) => `${name} true`)))
    await shotAll('06-saved', pages)
    await admin.getByRole('button', { name: 'New empty', exact: true }).click()
    await nameInput.fill(SAVED)
    await save.click()
    await expect(admin.getByText(`A milestone named "${SAVED}" already exists; choose another name.`, { exact: true }), '"the taken name"')
      .toBeVisible({ timeout: 30_000 })

    // (d) Ticks and archive, each read back from Mongo.
    await milestoneSelect.selectOption(SAVED)
    await expect(admin.getByText(`Location: ${ROUTE30_NAME}`, { exact: true }), `${SAVED} did not load`).toBeVisible({ timeout: 30_000 })
    const tick = admin.getByLabel(HG, { exact: true })
    await tick.click()
    await expect(tick).toBeChecked()
    await save.click()
    await expect(saved(SAVED)).toBeVisible({ timeout: 30_000 })
    expect(milestoneDoc('HGSS', SAVED).GameFiles, `"${SAVED} ticked for ${HG} only"`).toEqual([HG])
    for (const [name, archived] of [[ARCHIVED, true], [ANY, false]] as const) {
      await admin.getByRole('button', { name: 'New empty', exact: true }).click()
      await nameInput.fill(name)
      await table.first().locator('input[type="text"]').first().fill('Pidgey')
      if (archived) {
        const box = admin.getByLabel('Archived: hide from the launch form', { exact: true })
        await box.click()
        await expect(box).toBeChecked()
      }
      claimMilestone('HGSS', name)
      await save.click()
      await savedNew(name)
      const stored = milestoneDoc('HGSS', name)
      expect([stored.Location, stored.GameFiles, stored.Archived], `${name}: Location, GameFiles, Archived`).toEqual([null, [], archived])
    }
    await startDraft(ROUTE30)
    await presetSelect.selectOption('None')
    const none = await seedRows(ROUTE30, 'None')
    await expect.poll(async () => (await editorRows(admin)).map((r) => r.amount), { message: 'None: every amount 0', timeout: 30_000 }).toEqual(Array(none.length).fill(0))
    await (await rowOf('Ledyba')).locator('input[type="number"]').fill('1')
    await hide('Ledyba')
    await nameInput.fill(SS_ONLY)
    claimMilestone('HGSS', SS_ONLY)
    await save.click()
    await savedNew(SS_ONLY)
    const ssDoc = milestoneDoc('HGSS', SS_ONLY)
    expect([ssDoc.Location, ssDoc.GameFiles], `${SS_ONLY}: Location and no ticks`).toEqual([ROUTE30, []])
    type Stored = {
      Name: string; SpeciesId: number; FormCode: string; RequireSpecificForm: boolean; Amount: number; Hidden?: boolean; Gender?: number
      CoveredBy?: { SpeciesId: number; UpTo: number }[]
    }
    expect(ssDoc.Pokemon.map((p: Stored) => `${p.Name}|${p.RequireSpecificForm}|${p.Amount}|${p.Hidden ?? '-'}`).sort(),
      `"${SS_ONLY}: Ledyba's any-form row 1 and hidden, every other row 0 with no Hidden"`)
      .toEqual(none.map((r) => r.name === 'Ledyba' && !r.requireSpecificForm ? 'Ledyba|false|1|true' : `${r.name}|${r.requireSpecificForm}|0|-`).sort())
    await shotAll('07-ticks-archive', pages)

    // (e) The evolution line, on a new Route 30 draft: the switch, then the gender buttons, then the rows' choices.
    const covers = admin.getByTestId('evolutions-cover')
    const switchIs = async (on: boolean, what: string): Promise<void> => {
      await expect(covers, `"the switch is ${on ? 'on' : 'off'}": ${what}`).toBeChecked({ checked: on })
      await expect(admin.locator('th:text-is("Covered by")'), `the Covered by column: ${what}`).toHaveCount(on ? 1 : 0)
    }
    await startDraft(ROUTE30)
    await rowsShown(livingDex.length, 'Route 30 at Living dex')
    await switchIs(true, 'Living dex')
    await presetSelect.selectOption('None')
    await switchIs(false, 'None')
    await covers.click()
    await switchIs(true, 'clicked')
    await presetSelect.selectOption('VersionExclusives')
    await switchIs(true, 'the click kept over a change of preset')
    await locationSelect.selectOption(ROUTE32)
    await switchIs(false, 'the click reset by another place')
    await locationSelect.selectOption(ROUTE30)
    await presetSelect.selectOption('LivingDex')
    await rowsShown(livingDex.length, 'Route 30 at Living dex again')

    const genderButtons = async (name: string, n: number): Promise<void> =>
      expect((await rowOf(name)).getByTitle(/^Add a (fe)?male row$/), `"${name}: ${n} of + ♀ and + ♂"`).toHaveCount(n)
    await genderButtons('Weedle', 2)
    await genderButtons('Rattata', 0)
    await genderButtons('Raticate', 2)
    await (await rowOf('Rattata', 'rattata;f')).getByTitle('Remove', { exact: true }).click()
    await genderButtons('Rattata', 1)
    for (const [name, left] of [['Rattata', 0], ['Raticate', 1]] as const) {
      await (await rowOf(name)).getByTitle('Add a female row', { exact: true }).click()
      await genderButtons(name, left)
      expect(view((await editorRows(admin)).at(-1)!), `"${name}'s female row is last, at 1"`).toBe(`${name}|${name.toLowerCase()};f|true|1|false`)
    }

    const amountOf = async (name: string): Promise<Locator> => (await rowOf(name)).locator('td').nth(3).locator('input')
    const openCover = async (name: string): Promise<Locator> => {
      const cell = (await rowOf(name)).getByTestId('covered-by')
      if (!(await cell.evaluate((d) => (d as HTMLDetailsElement).open))) await cell.locator('summary').click()
      return cell
    }
    const coverIs = async (name: string, choice: 'line' | 'itself' | 'own', text: string, amount: number): Promise<void> => {
      const cell = await openCover(name)
      await expect(cell.locator('select'), `${name}'s choice`).toHaveValue(choice)
      await expect(cell.locator('summary'), `${name}'s Covered by`).toHaveText(text)
      await expect(await amountOf(name), `${name}'s amount`).toHaveValue(String(amount))
    }
    const spareIs = async (name: string, text: string): Promise<void> =>
      expect((await rowOf(name)).locator('td').nth(5).locator(':scope > div'), `${name}'s spare line`).toHaveText(text)
    const reopen = async (name: string): Promise<void> => {
      await milestoneSelect.selectOption(ANY)
      await expect(admin.getByText(/^Location: none\./), `${ANY} did not load`).toBeVisible({ timeout: 30_000 })
      await milestoneSelect.selectOption(name)
      await expect(admin.getByText(`Location: ${ROUTE30_NAME}`, { exact: true }), `${name} did not load`).toBeVisible({ timeout: 30_000 })
    }
    const shotNarrow = async (name: string, cell: Locator): Promise<void> => {
      const win = await app.browserWindow(admin)
      const bounds = await win.evaluate((w) => {
        const before = w.getBounds()
        w.setBounds({ ...before, width: 520 })
        return before
      })
      try {
        await expect.poll(() => admin.evaluate(() => window.innerWidth), { message: 'the Admin window at its smallest width' }).toBeLessThanOrEqual(520)
        await cell.scrollIntoViewIfNeeded()
        await shotAll(name, { admin })
      } finally {
        await win.evaluate((w, before) => w.setBounds(before), bounds)
      }
    }
    for (const [name, text] of [['Weedle', ''], ['Kakuna', '+ spare Weedle'], ['Beedrill', 'Spare Kakuna'], ['Pidgeotto', '+ spare Pidgey'], ['Pidgeot', 'Spare Pidgeotto']] as const) {
      await spareIs(name, text)
    }
    await (await amountOf('Weedle')).fill('5')
    await coverIs('Weedle', 'line', 'Kakuna, up to 2', 5)
    const weedle = await openCover('Weedle')
    await weedle.locator('select').selectOption('own')
    await weedle.locator('input').fill('1')
    await coverIs('Weedle', 'own', 'Kakuna, up to 1', 5)
    await (await openCover('Kakuna')).locator('select').selectOption('itself')
    await coverIs('Kakuna', 'itself', 'Nothing', 2)
    await spareIs('Kakuna', '+ spare Weedle')
    await spareIs('Beedrill', '')
    await shotNarrow('07b-line-narrow', weedle)
    await nameInput.fill(LINE)
    claimMilestone('HGSS', LINE)
    await save.click()
    await savedNew(LINE)
    const lineDoc = milestoneDoc('HGSS', LINE)
    const lineRows = lineDoc.Pokemon as Stored[]
    expect(lineDoc.EvolutionsCover, `${LINE}: the switch is stored`).toBe(true)
    expect(lineRows.filter((p) => 'CoveredBy' in p).map((p) => [p.Name, p.Amount, p.CoveredBy]), `${LINE}: only the two changed rows store a choice`)
      .toEqual([['Weedle', 5, [{ SpeciesId: KAKUNA, UpTo: 1 }]], ['Kakuna', 2, []]])
    expect(lineRows.slice(-2).map((p) => [p.FormCode, p.RequireSpecificForm, p.Amount, 'Gender' in p]), `${LINE}: the female rows are Require form rows with no Gender`)
      .toEqual([['rattata;f', true, 1, false], ['raticate;f', true, 1, false]])

    await reopen(LINE)
    await switchIs(true, `${LINE} reopened`)
    await coverIs('Weedle', 'own', 'Kakuna, up to 1', 5)
    await coverIs('Kakuna', 'itself', 'Nothing', 2)
    await coverIs('Pidgey', 'line', 'Pidgeotto, up to 2', 3)
    for (const [name, text, amount] of [['Weedle', 'Kakuna, up to 2', 3], ['Kakuna', 'Beedrill, up to 1', 2], ['Pidgeotto', 'Pidgeot, up to 1', 0]] as const) {
      await (await openCover(name)).getByRole('button', { name: 'Reset row to default', exact: true }).click()
      await coverIs(name, 'line', text, amount)
    }
    await spareIs('Beedrill', 'Spare Kakuna')
    await (await rowOf('Rattata', 'rattata;f')).locator('input[type="text"]').first().fill('Eevee')
    await save.click()
    const storedLine = (): Stored[] => milestoneDoc('HGSS', LINE).Pokemon
    await expect.poll(() => storedLine().some((p) => p.Name === 'Eevee'), { message: `${LINE}: the second Save stores Eevee`, timeout: 30_000 }).toBe(true)
    const resetRows = storedLine()
    expect(resetRows.filter((p) => 'CoveredBy' in p), `${LINE}: "no CoveredBy after the resets"`).toEqual([])
    expect(resetRows.filter((p) => ['Weedle', 'Kakuna', 'Pidgeotto'].includes(p.Name)).map((p) => `${p.Name} ${p.Amount} ${p.Hidden ?? false}`), `${LINE}: the reset amounts`)
      .toEqual(['Weedle 3 false', 'Kakuna 2 false', 'Pidgeotto 0 true'])
    expect(resetRows.filter((p) => p.Name === 'Eevee').map((p) => [p.SpeciesId, p.FormCode, p.RequireSpecificForm]), `${LINE}: "stored as the new Pokémon, Require form unticked"`)
      .toEqual([[EEVEE, 'eevee', false]])
    await reopen(LINE)
    await coverIs('Weedle', 'line', 'Kakuna, up to 2', 3)
    await coverIs('Kakuna', 'line', 'Beedrill, up to 1', 2)
    await shotNarrow('07c-eevee-narrow', await openCover('Eevee'))
    expect('EvolutionsCover' in ssDoc, `${SS_ONLY} is stored without the switch`).toBe(false)
    await reopen(SS_ONLY)
    await switchIs(false, `${SS_ONLY}, stored without the field`)
    await milestoneSelect.selectOption(FROM_DISK)
    await expect(admin.getByText('This milestone is loaded from disk: its Pokémon cannot be edited.', { exact: true })).toBeVisible({ timeout: 30_000 })
    await expect(covers, `"greyed on ${FROM_DISK}"`).toBeDisabled({ timeout: 30_000 })

    // (f) The fixed card on HG-Edit: HeartGold's rows, SoulSilver's rows and the hidden Pidgey not drawn (H-2), each look of a
    // two-look species with its gender mark (H-6); no time pill, no "not live", no share, no hidden row.
    expect((await subscribe({ game: 'HGSS', phase: SAVED, gameName: HG })).status, `subscribe ${SAVED} for ${HG}`).toBe(200)
    const card = await cardWindow(app, `HGSS — ${SAVED} (${HG})`)
    pages.card = card
    const heartGold = new Set((await seedRows(ROUTE30, 'LivingDex', 'HeartGold')).map((r) => r.speciesId))
    const info = await phaseInfo('HGSS', SAVED, HG)
    expect(info.status, `GET phaseinfo ${SAVED} ${HG}`).toBe(200)
    const pokemon = info.json.phaseInfo.pokemon as { name: string; speciesId: number; hidden: boolean }[]
    expect(sorted(pokemon.filter((p) => p.hidden).map((p) => p.name)), `phaseinfo ${SAVED}: "Pidgey and the later evolutions are hidden"`)
      .toEqual(sorted(['Pidgey', ...LATER_EVOLUTIONS]))
    // A row only SoulSilver has here (Ledyba, Weedle, Kakuna) is not drawn on a HeartGold file's card (#637); a hand-added row is.
    const bothVersions = new Set(livingDex.map((r) => r.speciesId))
    const drawn = pokemon.filter((p) => !p.hidden && (heartGold.has(p.speciesId) || !bothVersions.has(p.speciesId)))
    // Each row's name and its gender mark, '' for none
    const cardRows = (): Promise<{ name: string; mark: string }[]> => card.locator('tbody tr').evaluateAll((trs) => trs.map((tr) => {
      const spans = Array.from(tr.querySelectorAll('td')[1].querySelectorAll('span')).map((s) => (s.textContent ?? '').trim())
      return { name: spans[0] ?? '', mark: spans.find((t) => t === '♂' || t === '♀') ?? '' }
    }))
    await expect.poll(async () => (await cardRows()).map((r) => r.name), { message: '"the card draws HeartGold\'s rows, not Pidgey"', timeout: MINUTE })
      .toEqual(drawn.map((p) => p.name))
    const drawnTwoLooks = twoLooks.filter((name) => drawn.some((p) => p.name === name))
    expect(drawnTwoLooks.length, 'the card draws a species with two looks').toBeGreaterThan(0)
    const shown = await cardRows()
    for (const name of drawnTwoLooks) {
      expect(shown.filter((r) => r.name === name).map((r) => r.mark), `"${name}'s any-form, Male and Female rows are marked '', ♂, ♀"`).toEqual(['', '♂', '♀'])
    }
    await expect(card.getByTestId('time-pill'), '"no time-pill"').toHaveCount(0)
    expect(drawn.map((p) => p.speciesId), '"Ledyba, a SoulSilver row, is not drawn"').not.toContain(LEDYBA)
    await expect(card.getByText(/not live/), '"no not live"').toHaveCount(0)
    await expect(card.getByTestId('row-share'), '"no row-share"').toHaveCount(0)
    await expect(card.getByTestId('hidden-summary'), '"no hidden-summary"').toHaveCount(0)
    await shotAll('08-card', pages)

    // (g) The launch list at the title screen, on each file: the saved milestones offered there, and the form's select.
    const metadata = (await rest('GET', 'metadata')).json as { games: Record<string, { phases: { name: string }[] }> }
    const savedNames = metadata.games.HGSS.phases.map((p) => p.name)
    const locationIds = ((await rest('GET', 'milestones/HGSS/locations')).json as { id: string }[]).map((l) => l.id)
    await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
    for (const [handle, listed, unlisted, ssComplete] of [[HG, [SAVED, ANY], [ARCHIVED], true], [SS, [ANY], [SAVED, ARCHIVED], false]] as const) {
      const bot = await launchHgss(admin, handle, { continue: false })
      const pos = Number((await bot.getAttribute('data-testid'))!.replace('emulator-card-', ''))
      const res = await picker(pos)
      expect(res.status, `GET bot/milestones/${pos}`).toBe(200)
      const list = res.json.milestones as { name: string; complete: boolean }[]
      const names = list.map((m) => m.name)
      for (const name of listed) expect(names, `"${handle} lists ${name}"`).toContain(name)
      for (const name of unlisted) expect(names, `"${handle} does not list ${name}"`).not.toContain(name)
      expect(names.filter((n) => !savedNames.includes(n)), `"every entry on ${handle} is a saved milestone of the metadata"`).toEqual([])
      expect(names.filter((n) => locationIds.includes(n)), `"none of the locations is listed" on ${handle}`).toEqual([])
      // On SoulSilver the hidden Ledyba row is still a target (H-2): it is the milestone's only row above 0, so false there proves it.
      expect(list.find((m) => m.name === SS_ONLY)?.complete, `"${SS_ONLY} is complete: ${ssComplete} on ${handle}" (default 5)`).toBe(ssComplete)
      await bot.getByRole('button', { name: WILD, exact: true }).click()
      const options = bot.getByTestId('param-PhaseName').locator('select option')
      await expect.poll(async () => (await options.evaluateAll((os) => os.map((o) => (o as HTMLOptionElement).value))).filter((v) => v !== ''),
        { message: `"the card's param-PhaseName options equal the picker" on ${handle}`, timeout: 30_000 }).toEqual(names)
      await shotAll(`09-launch-${handle}`, pages)
      await cancelBot(bot)
    }
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
