// rs-milestone-seed (docs/specs/milestone-builder-rework.md, model 1 to 3, 7 and default 12; #621 R8a): no emulator, the
// backend and the dashboard only. The Milestone Editor on Ruby and Sapphire: no Female forms preset (in the select and from
// the seed route), Route 102's rows and version marks at Living dex and Version exclusives, no When marker, the Save; then a
// female and a male Wurmple row on Route 101 (milestone-evolution-coverage.md). Run line: `npx playwright test rs-milestone-seed`.
import { expect, test, type Page } from '@playwright/test'
import { shotAll, step } from './driver'
import { assertLocalStores, claimMilestone, milestoneDoc, seed, shutdown, startFrame, teardown, type Frame } from './milestones'
import { MINUTE } from './static'

// Route 102 - Grass, in Data/RS/milestones.json.gz: Seedot only on Ruby, Lotad only on Sapphire.
const ROUTE102 = '17-land'
const NAME = 'QA RS Route 102'
const SHARED = ['Zigzagoon', 'Wurmple', 'Poochyena', 'Ralts', 'Surskit']
const VERSION: Record<string, string> = { Seedot: 'Ruby', Lotad: 'Sapphire' }
const SHARED_LATER = ['Linoone', 'Silcoon', 'Beautifly', 'Cascoon', 'Dustox', 'Mightyena', 'Kirlia', 'Gardevoir', 'Masquerain']
const LATER: Record<string, string[]> = { Seedot: ['Nuzleaf', 'Shiftry'], Lotad: ['Lombre', 'Ludicolo'] }
const ROUTE101 = '16-land'
const GENDERS = 'QA RS Genders'

type EditorRow = { name: string; sign: string; requireForm: boolean; markers: string[]; version: string; amount: number; hidden: boolean }

/** The editor's Pokémon table, read from the DOM: the name input, the gender sign and Require form, the When pills, the Version cell, the amount, Hide. */
function editorRows(admin: Page): Promise<EditorRow[]> {
  return admin.locator('table:has(th:text-is("Version")) tbody tr').evaluateAll((trs) => trs.map((tr) => {
    const td = tr.querySelectorAll('td')
    return {
      name: (td[0].querySelector('input[type="text"]') as HTMLInputElement).value,
      sign: td[0].querySelector('span')?.textContent ?? '',
      requireForm: (td[0].querySelector('input[type="checkbox"]') as HTMLInputElement).checked,
      markers: Array.from(td[1].querySelectorAll('span')).map((s) => (s.textContent ?? '').trim()),
      version: (td[2].textContent ?? '').trim(), amount: Number((td[3].querySelector('input') as HTMLInputElement).value),
      hidden: (td[4].querySelector('input') as HTMLInputElement).checked
    }
  }))
}

test('rs-milestone-seed: no Female forms on RS, Route 102 for both versions and each, Version exclusives, no markers, Save', async () => {
  test.setTimeout(10 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }
    const newFromData = admin.getByRole('button', { name: 'New from game data', exact: true })
    const presetSelect = admin.locator('select:has(option[value="VersionExclusives"])')
    const rowsShown = async (species: string[], later: string[], what: string): Promise<EditorRow[]> => {
      await expect.poll(async () => (await editorRows(admin)).map((r) => `${r.name} ${r.hidden}`).sort(), { message: what, timeout: 30_000 })
        .toEqual([...species.map((name) => `${name} false`), ...later.map((name) => `${name} true`)].sort())
      const rows = await editorRows(admin)
      expect(rows.filter((r) => r.markers.length > 0), `"no RS row has a When marker" (default 12): ${what}`).toEqual([])
      expect(rows.filter((r) => r.requireForm || r.sign !== '' || (r.hidden && r.amount !== 0)), `"every RS row is an any-form row, a hidden one at 0" (H-7): ${what}`).toEqual([])
      return rows
    }

    // The seed route refuses the female forms preset on RS.
    const refused = await seed('RS', ROUTE102, 'FemaleForms')
    expect(refused.status, 'seed RS FemaleForms: the status').toBe(400)
    expect(refused.text, 'seed RS FemaleForms: the sentence').toMatch(/^(Ruby|Sapphire) has no female forms preset$/)

    await admin.getByRole('button', { name: 'Milestone Editor', exact: true }).click()
    await admin.getByRole('heading', { name: 'Select Milestone', exact: true }).locator('xpath=following-sibling::div[1]').locator('select').first().selectOption('RS')
    await expect(newFromData, 'the RS locations did not load').toBeEnabled({ timeout: 30_000 })
    await newFromData.click()
    const locationSelect = admin.locator(`select:has(option[value="${ROUTE102}"])`)
    await locationSelect.selectOption(ROUTE102)
    expect(await presetSelect.locator('option').evaluateAll((os) => os.map((o) => (o as HTMLOptionElement).value)), '"None, Living dex and Version exclusives: no Female forms"')
      .toEqual(['None', 'LivingDex', 'VersionExclusives'])

    await expect(admin.locator('table:has(th:text-is("Version")) th:text-is("Hide")'), '"the table has one Hide column"').toHaveCount(1)

    // Route 102: seven species for both versions (five shared, Seedot and Lotad marked), six for each, and their later evolutions hidden.
    const species = [...SHARED, 'Seedot', 'Lotad']
    const later = [...SHARED_LATER, ...LATER.Seedot, ...LATER.Lotad]
    const both = await rowsShown(species, later, '"Both versions gives 7 species and their later evolutions"')
    step(`Route 102, both versions: ${JSON.stringify(both)}`)
    for (const r of both) expect(r.version, `the version mark of ${r.name}`).toBe(VERSION[r.name] ?? 'both')
    await shotAll('01-route102-both', pages)
    for (const [own, version] of Object.entries(VERSION)) {
      await admin.getByRole('button', { name: `${version} only`, exact: true }).click()
      await rowsShown([...SHARED, own], [...SHARED_LATER, ...LATER[own]], `"${version} only gives 6: the shared five and ${own}"`)
    }
    await admin.getByRole('button', { name: 'Both versions', exact: true }).click()
    await rowsShown(species, later, 'back to both versions')

    // Version exclusives: Seedot and Lotad at 1, the rest at 0.
    await presetSelect.selectOption('VersionExclusives')
    const amounts = (rows: { name: string; amount: number }[]): string[] => rows.map((r) => `${r.name} ${r.amount}`).sort()
    const exclusives = species.map((name) => ({ name, amount: name in VERSION ? 1 : 0 }))
    await expect.poll(async () => amounts(await editorRows(admin)), { message: '"Version exclusives puts Seedot and Lotad at 1 and the rest at 0"', timeout: 30_000 })
      .toEqual(amounts(exclusives))
    await rowsShown(species, [], 'Version exclusives')
    await shotAll('02-version-exclusives', pages)

    await admin.getByPlaceholder('New milestone name').fill(NAME)
    claimMilestone('RS', NAME)
    await admin.getByRole('button', { name: 'Save Milestone', exact: true }).click()
    await expect(admin.getByText(`Saved "${NAME}" successfully`, { exact: true }), `"Saved "${NAME}" successfully"`).toBeVisible({ timeout: 30_000 })
    const doc = milestoneDoc('RS', NAME)
    expect(doc?.Location, `${NAME}: Location`).toBe(ROUTE102)
    expect(amounts(doc.Pokemon.map((p: { Name: string; Amount: number }) => ({ name: p.Name, amount: p.Amount }))), `${NAME}: the stored rows`).toEqual(amounts(exclusives))
    expect(doc.Pokemon.filter((p: object) => 'Hidden' in p), `${NAME}: "no stored row has a Hidden key"`).toEqual([])
    await shotAll('03-saved', pages)

    // Route 101: a female and a male Wurmple row added by hand, kept over a change of preset, saved and reopened.
    const milestoneSelect = admin.locator(`select:has(option[value="${NAME}"])`)
    await expect(milestoneSelect, `the editor did not select ${NAME} after its Save`).toHaveValue(NAME, { timeout: 30_000 })
    await newFromData.click()
    await locationSelect.selectOption(ROUTE101)
    const wurmples = async (): Promise<(string | number | boolean)[][]> =>
      (await editorRows(admin)).filter((r) => r.name === 'Wurmple').map((r) => [r.sign, r.amount, r.requireForm])
    await expect.poll(wurmples, { message: 'Route 101 at Living dex: one Wurmple row at 5', timeout: 30_000 }).toEqual([['', 5, false]])
    const rows = admin.locator('table:has(th:text-is("Version")) tbody tr')
    const wurmple = rows.nth((await editorRows(admin)).findIndex((r) => r.name === 'Wurmple'))
    await wurmple.locator('input[type="number"]').fill('0')
    await wurmple.getByTitle('Add a female row', { exact: true }).click()
    await wurmple.getByTitle('Add a male row', { exact: true }).click()
    await expect(wurmple.getByTitle(/^Add a (fe)?male row$/), '"both buttons go"').toHaveCount(0)
    await rows.last().locator('input[type="number"]').fill('0')
    const genderRows = [['', 0, false], ['♀', 1, false], ['♂', 0, false]]
    for (const preset of ['VersionExclusives', 'LivingDex']) {
      await presetSelect.selectOption(preset)
      await expect.poll(async () => (await editorRows(admin)).some((r) => r.hidden), { message: `${preset}'s rows`, timeout: 30_000 }).toBe(preset === 'LivingDex')
      expect(await wurmples(), `"any 0, ♀ 1, ♂ 0" at ${preset}`).toEqual(genderRows)
    }
    await shotAll('04-genders', pages)
    await admin.getByPlaceholder('New milestone name').fill(GENDERS)
    claimMilestone('RS', GENDERS)
    await admin.getByRole('button', { name: 'Save Milestone', exact: true }).click()
    await expect(admin.getByText(`Saved "${GENDERS}" successfully`, { exact: true })).toBeVisible({ timeout: 30_000 })
    type Stored = { Name: string; Amount: number; RequireSpecificForm: boolean; Gender?: number }
    expect((milestoneDoc('RS', GENDERS).Pokemon as Stored[]).filter((p) => p.Name === 'Wurmple').map((p) => [p.Gender ?? null, p.Amount, p.RequireSpecificForm]),
      `${GENDERS}: "Gender 2 and 1, no required form"`).toEqual([[null, 0, false], [2, 1, false], [1, 0, false]])
    await milestoneSelect.selectOption(NAME)
    await expect(admin.getByText('Location: Route 102 - Grass', { exact: true })).toBeVisible({ timeout: 30_000 })
    await milestoneSelect.selectOption(GENDERS)
    await expect(admin.getByText('Location: Route 101 - Grass', { exact: true })).toBeVisible({ timeout: 30_000 })
    expect(await wurmples(), `${GENDERS} reopened: "both signs"`).toEqual(genderRows)
    await shotAll('05-genders-reopened', pages)
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
