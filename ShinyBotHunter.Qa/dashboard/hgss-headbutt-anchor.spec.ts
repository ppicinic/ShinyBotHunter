import * as fs from 'fs'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { backendLog, rest, runMacro, shotAll, step } from './driver'
import { parseFr11, X_ADDR, Y_ADDR } from './headbutt'
import { MINUTE, readTile } from './static'
import {
  ANCHOR_HUNT, assertLocalStores, cancelEventAndBot, cardWindow, CLEARING, launchHgss, milestoneDoc, phaseInfo, putMilestone, rowsFor, saveOf, seen,
  shutdown, stageCopy, startFrame, startWild, subscribe, teardown, teachMove, TRAINER_ID, WILD, writeLeadExtension, writeRepel, type Frame
} from './milestones'

// #525 Q1c: FR-21 in a hunt (B1h-b checks 1, 3 and 6) and, since #732 (HS-9), a headbutt card with the shares of Violet
// City's rare tree while it is hunted, at Violet City's headbutt
// milestone, reached going north from the save's tile on Route 32. Not Route 32's own stand to the south: that walk meets a
// one-time story NPC ("Wait up! What's the hurry?", script 3) at (475, 305), which the navigator does not handle. The
// Violet City stand no longer exercises the walk with no Rock Smash (B1h-c, #572), so that check has no emulator scenario now.
// On the saved milestone QA Violet Headbutt at Violet City - Headbutt, Living dex (#621 R8b1).
// #678 E-9 to E-12: the Milestone Editor lists bot #0's trees, Pick saves Violet City's tree for the file, Bot Control's line
// and a Start use it with one trainer ID read and the tree's kind line, and Clear, with no bot running, leaves no tree chosen.
// #688 E-13: with no tree chosen, a Start not facing one of the location's trees is refused with nothing pressed, and a Start
// facing Route 32's tree 2 (QA R32 Tree) headbutts it where the bot stands, with one trainer ID read, the kind line and no
// walk. After it, Violet City's card shows no shares: the kind counts only at the location last hunted on the file (#731).
const HANDLE = 'HG-Headbutt2'
const MILESTONE = 'QA Violet Headbutt'
const R32_TREE = 'QA R32 Tree'
const CARD = `HGSS — ${MILESTONE} (${HANDLE})`
// The full trainer ID of hgss.qa-route32 (TID 15613, SID 35374); 2318286077 % 10 = 7 makes Violet City's tree 4 rare (tiles
// (496, 279) to (497, 279)), stood on from (497, 278) facing Down, the tree the scenario picks (milestones.json.gz).
const TRAINER = ['2318286077', '15613']
const STAND = ['73', '497', '278']
// The shares on both rare trees (milestones.json.gz, 73-headbutt's and 36-headbutt's RareTree slots): Hoothoot 50 + 15 + 15
// = 80, Exeggcute 10 + 5 + 5 = 20; Pineco is in the CommonTree slots only. The lead Metapod's Shed Skin matches no rule in
// HgssRates.Compute and a Repel is cleared for headbutt, so live and not live are the plain table, and survive is 1.
const RARE: Record<number, number> = { 163: 0.8, 102: 0.2, 204: 0 }
const NAMES: Record<number, string> = { 163: 'hoothoot', 102: 'exeggcute', 204: 'pineco' }
const CARD_POLL = 150_000
const FR11 = /\[Headbutt\] start=script/
const HEADBUTT_SCRIPT = 10014
const MOVE_HEADBUTT = 29
const NONE_CHOSEN = 'No tree chosen: on each game file, Start headbutts the tree the bot is facing.'
const NO_TREE_FACED = `Violet City - Headbutt: no tree is chosen for ${HANDLE} and the bot is not facing one of its trees; choose a tree in the Milestone Editor or stand facing one.`
// Route 32's tree 2 (tiles (478, 290) and (478, 291); rare for digit 7), faced from its generated stand (477, 290): up four
// tiles of grass from the save's tile, right three, then a turn to the right.
const TO_R32_TREE = `M.Up.290.${Y_ADDR};M.Right.477.${X_ADDR};W.8;H.Right.3;W.10`
// BotService at a Start with no tree chosen, facing one of the location's trees.
const FACED = /\[BotService\] (.+?): no tree chosen for this file; headbutting tree (\d+), which the bot faces from map (\d+) \((\d+), (\d+)\)/
// BotService.HuntedTreeKindAsync at a Headbutt Start: the hunted tree, numbered from 1, and its kind on this file.
const KIND = /\[BotService\] (.+?): tree (\d+) (?:is a (\w+)|gives nothing) on this file/

const count = (pattern: RegExp, from = 0): number => backendLog().slice(from).filter((l) => pattern.test(l)).length

type Shares = { live: boolean; survive: number | null; rows: { species: number; share: number | null; hiddenNow: boolean }[] }
// The card's GET phaseinfo on the handle: the location's rows pair by position with the milestone's rows.
async function read(name: string): Promise<Shares> {
  const { json } = await phaseInfo('HGSS', name, HANDLE)
  expect(json.location, `${name} on ${HANDLE}: no location rows`).not.toBeNull()
  const pokemon = json.phaseInfo.pokemon as { speciesId: number }[]
  const rows = (json.location.rows as { share: number | null; hiddenNow: boolean }[])
    .map((r, i) => ({ species: pokemon[i].speciesId, share: r.share, hiddenNow: r.hiddenNow }))
  return { live: json.live, survive: json.location.survive, rows }
}

// A rare tree's shares: the table, survive 1, and Pineco at share 0 rather than hidden now (HS-6 through the zero share).
function expectRare(s: Shares, what: string): void {
  expect(s.survive, `${what}: the survive share`).toBeCloseTo(1, 3)
  for (const [species, share] of Object.entries(RARE)) {
    const r = s.rows.find((x) => x.species === Number(species))
    expect(r, `${what}: no row for species ${species}`).toBeDefined()
    expect(r!.share, `${what}: species ${species}'s share`).toBeCloseTo(share, 3)
    expect(r!.hiddenNow, `${what}: species ${species}'s hiddenNow`).toBe(false)
  }
}

// RAM-only set-up with the bot idle: full HP, and Headbutt in the lead Metapod's empty fourth move slot (no QA save on this
// PC has a Headbutt user). The cached party read is dropped and the page reloaded, so the form offers Headbutt.
async function teachHeadbutt(admin: Page): Promise<void> {
  await writeLeadExtension({ hp: 30 })
  await teachMove(1, 3, MOVE_HEADBUTT, 15)
  expect((await rest('GET', 'bot/getParty/0')).status, 'the party reload').toBe(200)
  await admin.reload()
  await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
}

// The Milestone Editor on the milestone; returns its Anchor section.
async function openEditor(admin: Page): Promise<Locator> {
  await admin.getByRole('button', { name: 'Milestone Editor', exact: true }).click()
  const selects = admin.getByRole('heading', { name: 'Select Milestone', exact: true }).locator('xpath=following-sibling::div[1]').locator('select')
  await selects.first().selectOption('HGSS')
  await selects.nth(1).selectOption(MILESTONE)
  const section = admin.getByTestId('editor-anchor')
  await expect(section, `${MILESTONE}'s Anchor section`).toBeVisible({ timeout: 30_000 })
  return section
}

// Bot Control's anchor line on the Wild Encounter form with the milestone picked, without a Run.
async function anchorLine(card: Locator): Promise<Locator> {
  await card.page().getByRole('button', { name: 'Bot Control', exact: true }).click()
  await card.getByRole('button', { name: WILD, exact: true }).click()
  const select = card.getByTestId('param-PhaseName').locator('select').last()
  await expect(select.locator(`option[value="${MILESTONE}"]`), `${MILESTONE} is not offered`).toBeAttached({ timeout: 30_000 })
  await select.selectOption(MILESTONE)
  return card.getByTestId('milestone-anchor')
}

test('HGSS headbutt anchor: a picked tree and the walk there, then no tree chosen: refused off a tree, three headbutt battles facing one', async () => {
  test.setTimeout(45 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-route32' })
    const admin = await startFrame(frame)
    expect((await putMilestone({ game: 'HGSS', name: MILESTONE, location: '73-headbutt', gameFiles: [HANDLE], archived: false })).status, `${MILESTONE} saved`).toBe(200)
    expect((await putMilestone({ game: 'HGSS', name: R32_TREE, location: '36-headbutt', gameFiles: [HANDLE], archived: false })).status, `${R32_TREE} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: MILESTONE, gameName: HANDLE })).status, 'the fixed card').toBeLessThan(300)
    const fixed: Page = await cardWindow(frame.app!, CARD)
    const pages = { admin, card: fixed }
    let card = await launchHgss(admin, HANDLE)
    expect(await readTile(), 'not the save\'s start tile').toEqual({ map: 36, x: 474, y: 294, facing: 'up' })

    // 1. The set-up; the party must hold Headbutt before the tree list is read.
    await teachHeadbutt(admin)

    // 2. The Milestone Editor (E-9, E-10): no Run, Spin or Set anchor here; bot #0's trees from its trainer ID, Violet City's
    // stand useful and ahead of every not useful tree; Pick saves it for the file, and Bot Control's line names it.
    let section = await openEditor(admin)
    await expect(section).toContainText(NONE_CHOSEN)
    await expect(section.getByRole('radio'), 'a Run or Spin choice at a headbutt location').toHaveCount(0)
    await expect(section.getByRole('button', { name: 'Set anchor here', exact: true }), 'Set anchor here at a headbutt location').toHaveCount(0)
    const idsListed = count(TRAINER_ID)
    await section.locator('select').selectOption('0')
    const rows = section.getByTestId('tree-row')
    await expect(rows.first(), 'the tree list').toBeVisible({ timeout: 30_000 })
    const listed = TRAINER_ID.exec((await seen(TRAINER_ID, idsListed + 1, MINUTE)).line)!
    expect([listed[1], listed[2]], 'the tree list\'s trainer ID line').toEqual(TRAINER)
    const cells = async (id: string): Promise<string[]> => (await rows.getByTestId(id).allTextContents()).map((t) => t.trim())
    const [numbers, kinds, stands] = [await cells('tree-number'), await cells('tree-kind'), await cells('tree-stand')]
    step(`trees: ${numbers.map((n, i) => `${n} ${kinds[i]} ${stands[i]}`).join('; ')}`)
    const at = stands.indexOf(`(${STAND[1]}, ${STAND[2]}) facing Down`)
    expect(at, `no tree stood on from (${STAND[1]}, ${STAND[2]}) facing Down`).toBeGreaterThanOrEqual(0)
    expect(kinds[at], 'Violet City\'s stand').not.toContain('not useful')
    expect(kinds[at], 'the kind of Violet City\'s picked tree on this file').toContain('Rare')
    // The picked row's Pokémon cell (the third; it has no test id) names the species that tree's kind gives on this file.
    const given = (await rows.nth(at).locator('td').nth(2).innerText()).split(',')
      .map((t) => Number(Object.keys(NAMES).find((id) => NAMES[Number(id)] === t.trim().toLowerCase())))
    expect([...given].sort((a, b) => a - b), 'the species of the picked tree').toEqual([102, 163])
    const firstUseless = kinds.findIndex((k) => k.includes('not useful'))
    expect(firstUseless < 0 ? [] : kinds.slice(firstUseless).filter((k) => !k.includes('not useful')), 'a useful tree after a not useful one').toEqual([])
    const tree = Number(numbers[at])
    await rows.nth(at).getByRole('button', { name: 'Pick', exact: true }).click()
    await expect(section).toContainText(`Trees chosen: ${HANDLE} tree ${tree}`, { timeout: 10_000 })
    await expect(section).toContainText(`Saved. Tree ${tree} for ${HANDLE}.`)
    await expect(rows.nth(at), 'the picked row').toContainText(`chosen for ${HANDLE}`)
    await expect(rows.nth(at).getByRole('button', { name: 'Clear', exact: true }), 'the picked row\'s Clear').toBeVisible()
    expect(milestoneDoc('HGSS', MILESTONE)?.Trees, `${MILESTONE}'s stored Trees after the Pick`).toEqual([{ GameFile: HANDLE, Tree: tree - 1 }])
    const standLine = `Anchor: map ${STAND[0]} (${STAND[1]}, ${STAND[2]}), headbutt, tree ${tree}`
    await expect(await anchorLine(card), "Bot Control's line after the Pick").toHaveText(`${standLine}, chosen for this file`, { timeout: 10_000 })
    await shotAll('01-tree-picked', pages)

    // 3. A Start from the chosen tree (E-11): one trainer ID read and the tree's kind (HS-1), the walk to its stand, a headbutt
    // battle; the rare tree's shares on the endpoint and the card while it runs, and still after it stops (HS-4 to HS-6).
    const idsChosen = count(TRAINER_ID)
    const kindsChosen = count(KIND)
    const fr11Chosen = count(FR11)
    await startWild(card, { phase: MILESTONE, mode: 'Headbutt' })
    const chosen = ANCHOR_HUNT.exec((await seen(ANCHOR_HUNT, 1, MINUTE)).line)!
    expect(chosen.slice(1, 7), 'the anchor line of the chosen tree').toEqual(['Violet City - Headbutt', ...STAND, 'headbutt', 'chosen for this file'])
    expect((await seen(CLEARING, 1, 15 * MINUTE)).line, 'the walk to the chosen stand').toMatch(/arrived back at start/)
    await seen(FR11, fr11Chosen + 1, 8 * MINUTE)
    const first = parseFr11(backendLog().filter((l) => FR11.test(l))[fr11Chosen])!
    step(`chosen tree, cycle 1: start=script ${first.script} presses=${first.presses} end=${first.end} return=${first.ret}`)
    expect(first.script, 'the chosen tree\'s cycle ran another script').toBe(HEADBUTT_SCRIPT)
    expect(first.end, 'the chosen tree at (497, 279) gave no Pokémon').toBe('battle')
    expect(count(TRAINER_ID), 'trainer ID lines after a Start from a chosen tree').toBe(idsChosen + 1)
    const chosenId = TRAINER_ID.exec(backendLog().filter((l) => TRAINER_ID.test(l))[idsChosen])!
    expect([chosenId[1], chosenId[2]], 'the chosen tree Start\'s trainer ID line').toEqual(TRAINER)
    const chosenKind = KIND.exec((await seen(KIND, kindsChosen + 1, MINUTE)).line)!
    expect(chosenKind.slice(1, 4), 'the chosen tree\'s kind line').toEqual(['Violet City - Headbutt', String(tree), 'RareTree'])
    await expect.poll(async () => (await read(MILESTONE)).live, { timeout: 2 * MINUTE, intervals: [2000] }).toBe(true)
    const running = await read(MILESTONE)
    expectRare(running, 'the chosen tree, running')
    expect(running.rows.filter((r) => (r.share ?? 0) > 0 && !r.hiddenNow).map((r) => r.species).sort(), 'the rows drawn while running')
      .toEqual([...given].sort())
    for (const species of given) {
      await expect(fixed.locator('tbody tr', { hasText: new RegExp(NAMES[species], 'i') }).getByTestId('row-share'), `${NAMES[species]} on the card`)
        .toHaveText(`${(RARE[species] * 100).toFixed(2)} %`, { timeout: CARD_POLL })
    }
    await expect(fixed.locator('tbody tr'), 'the rows drawn on the card of a rare tree').toHaveCount(given.length)
    await expect(fixed.locator('tbody tr', { hasText: /pineco/i }), 'Pineco on the card of a rare tree').toHaveCount(0)
    await shotAll('02-chosen-tree-start', pages)
    await cancelEventAndBot(card)
    await expect.poll(async () => (await read(MILESTONE)).live, { timeout: 10_000, intervals: [1000] }).toBe(false)
    expectRare(await read(MILESTONE), 'the chosen tree, stopped')

    // 4. Clear with no bot running (E-10): the stored choice's own Clear; no Trees element is left.
    section = await openEditor(admin)
    await expect(section).toContainText(`Trees chosen: ${HANDLE} tree ${tree}`)
    await section.getByRole('button', { name: `Clear ${HANDLE}`, exact: true }).click()
    await expect(section).toContainText(NONE_CHOSEN, { timeout: 10_000 })
    await expect(section).toContainText(`Cleared. ${HANDLE} headbutts the tree its bot is facing at Start.`)
    expect(milestoneDoc('HGSS', MILESTONE)?.Trees ?? null, `${MILESTONE}'s stored Trees after the Clear`).toBeNull()

    // 5. From the save's tile again, set up as in 1; Bot Control's line says no tree is chosen.
    await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
    card = await launchHgss(admin, HANDLE)
    expect(await readTile(), 'not the save\'s start tile after the relaunch').toEqual({ map: 36, x: 474, y: 294, facing: 'up' })
    await teachHeadbutt(admin)
    await expect(await anchorLine(card), "Bot Control's line after the Clear").toHaveText('No tree chosen: headbutts the tree the bot is facing', { timeout: 10_000 })

    // 6. A Start facing none of Violet City's trees is refused with nothing pressed: no trainer ID read, no anchor, no cycle.
    const idsRefused = count(TRAINER_ID)
    const huntsRefused = count(ANCHOR_HUNT)
    const fr11Refused = count(FR11)
    await expect(startWild(card, { phase: MILESTONE, mode: 'Headbutt' })).rejects.toThrow(NO_TREE_FACED)
    expect([count(TRAINER_ID), count(ANCHOR_HUNT), count(FR11)], 'a trainer ID, anchor or FR-11 line after the refusal').toEqual([idsRefused, huntsRefused, fr11Refused])
    await expect(card.getByRole('button', { name: WILD, exact: true }), 'the card after the refusal').toBeVisible({ timeout: MINUTE })

    // 7. A Repel so the grass starts no battle (a Repel does not apply to headbutt), then the walk to face Route 32's tree 2.
    await writeRepel(250)
    await runMacro(TO_R32_TREE)
    expect(await readTile(), 'not facing Route 32\'s tree 2').toEqual({ map: 36, x: 477, y: 290, facing: 'right' })

    // 8. Start on QA R32 Tree: the faced line, one trainer ID line and the kind line, no anchor or walk, three cycles with a
    // battle each. A fourth FR-11
    // line means the third battle's foe was logged (a cycle's line comes before its battle), as hgss-headbutt waits.
    const idsBefore = count(TRAINER_ID)
    const huntsBefore = count(ANCHOR_HUNT)
    const arrivalsBefore = count(CLEARING)
    const facedBefore = count(FACED)
    const kindsBefore = count(KIND)
    const fr11Before = count(FR11)
    const runStart = await startWild(card, { phase: R32_TREE, mode: 'Headbutt' })
    const faced = FACED.exec((await seen(FACED, facedBefore + 1, MINUTE)).line)!
    expect(faced.slice(1, 6), 'the faced line').toEqual(['Route 32 - Headbutt', '2', '36', '477', '290'])
    const facedId = TRAINER_ID.exec((await seen(TRAINER_ID, idsBefore + 1, MINUTE)).line)!
    expect([facedId[1], facedId[2]], 'the faced tree Start\'s trainer ID line').toEqual(TRAINER)
    const facedKind = KIND.exec((await seen(KIND, kindsBefore + 1, MINUTE)).line)!
    expect(facedKind.slice(1, 4), 'the faced tree\'s kind line').toEqual(['Route 32 - Headbutt', '2', 'RareTree'])
    await seen(FR11, fr11Before + 4, 8 * MINUTE)
    const cycles = backendLog().filter((l) => FR11.test(l)).slice(fr11Before, fr11Before + 3).map((l) => parseFr11(l)!)
    for (const [i, c] of cycles.entries()) {
      step(`cycle ${i + 1}: start=script ${c.script} presses=${c.presses} end=${c.end} return=${c.ret}`)
      expect(c.script, `cycle ${i + 1} ran another script`).toBe(HEADBUTT_SCRIPT)
      expect(c.end, `cycle ${i + 1}: Route 32's tree 2 gave no Pokémon`).toBe('battle')
    }
    // The first return: none when the bot still faces the tree, otherwise built from a tile beside (477, 290).
    expect(cycles[0].ret, 'the first return').toMatch(/^(none|(re)?built from \((476,290|477,289|477,291),\w+\))$/)
    expect([count(TRAINER_ID), count(ANCHOR_HUNT), count(CLEARING)], 'trainer ID, anchor and walk lines after the Start').toEqual([idsBefore + 1, huntsBefore, arrivalsBefore])
    await shotAll('03-three-cycles', pages)
    await cancelEventAndBot(card)

    // 9. Violet City's card: no share under a name and every row drawn, since the last hunt on the file was Route 32's and the
    // kind counts only at the location hunted (MilestoneRows.Shares, #731 answer 2). Route 32's own milestone keeps its rare
    // tree's shares, not live.
    const violet = await read(MILESTONE)
    expect([violet.survive, violet.rows.every((r) => r.share === null)], `shares on ${MILESTONE} after the Route 32 hunt`).toEqual([null, true])
    await expect(fixed.getByTestId('row-share'), 'a share on the headbutt card').toHaveCount(0, { timeout: CARD_POLL })
    for (const name of Object.values(NAMES)) {
      await expect(fixed.locator('tbody tr', { hasText: new RegExp(name, 'i') }), `${name} on the card after the Route 32 hunt`).toHaveCount(1)
    }
    const r32 = await read(R32_TREE)
    expect(r32.live, `${R32_TREE} live after the hunt`).toBe(false)
    expectRare(r32, `${R32_TREE} after the hunt`)
    await shotAll('04-card', pages)

    expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), 'SaveRAM differs from its .bak').toBe(true)
    await shutdown(frame, admin)
    // No walk ran and the grass starts no battle under the Repel, so every row since the Start is the tree's: a species its
    // rare kind does not give (Pineco) contradicts HeadbuttTrees.Kind.
    const found = rowsFor(HANDLE, R32_TREE, runStart)
    expect(found.length, 'fewer than 3 headbutt rows').toBeGreaterThanOrEqual(3)
    const given32 = Object.keys(RARE).filter((s) => RARE[Number(s)] > 0)
    for (const r of found) expect(given32, `species ${r.species} is not given by Route 32's rare tree 2`).toContain(String(r.species))
  } finally {
    await teardown(frame)
  }
})
