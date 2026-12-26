import * as fs from 'fs'
import * as path from 'path'
import { createHash } from 'crypto'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { dropStaged, emuHawkRunning, mongo, recordStaged, runDir, sha256, shotAll, startEmulatorRecorder, step, type Json } from './driver'
import { dpptVariant, launchDppt, liveCopy } from './dppt-starter'
import { decodeMon, MON_SIZE } from './egg-pid'
import { liveBlock, liveSection, partySlot, sections, writeChecksum } from './jirachi-seed'
import {
  assertLocalStores, atNarrowWidth, cancelBot, cardWindow, launchHgss, phaseInfo, putMilestone, saveOf, seedCaught, shutdown, stageCopy, startFrame,
  subscribe, teardown, unsubscribe, type Frame, type Subscription
} from './milestones'
import { encodeRecord } from './rs-training'
import { launchRs, ROUTE101, saveOf as gbaSaveOf, SLOT_SIZE } from './rs-wild'
import { hex8, MINUTE } from './static'

const VARIANT = dpptVariant(['ss-sa', 'pt'] as const)
const SS = 'SS-Resync'
const SA = 'SA-Resync'
const PT = 'Pt-Resync'
const PT_BOXES_SHA = '61ea17f95d189d22914ffc9341d461ef65673467286980d6a9f548e5569e44ed'
const PT_PIDS = { kakuna: 0x7c41d92e, luxio: 0x3e82b105, staravia: 0xa5d30f58 }
const NO_SUCH_MILESTONE = 'QA Caught'
const INTERNAL = { ninjask: 302, shedinja: 303 }
const staged: string[][] = []

// HGSS: the general block with the party count at 0x94 and its slots from 0x98, and the storage block, which starts with box 1.
function savedPids(): { feraligatr: number; sentret: number } {
  const save = fs.readFileSync(saveOf(SS))
  const general = liveCopy(save, 0, 0xf628).live
  const party = Array.from({ length: save[general + 0x94] }, (_, i) => decodeMon(save.subarray(general + 0x98 + i * MON_SIZE)))
  const feraligatr = party.find((m) => m.species === 160)
  const sentret = decodeMon(save.subarray(liveCopy(save, 0xf700, 0x12310).live + 0xf700))
  if (!feraligatr || sentret.species !== 161) throw new Error('hgss.qa-ss-route30 has no Feraligatr in the party or no Sentret in box 1 slot 1')
  return { feraligatr: feraligatr.pid, sentret: sentret.pid }
}

function stageNinjaskAndShedinja(): number {
  const files = [gbaSaveOf(SA), gbaSaveOf(SA) + '.bak']
  expect(files.filter((f) => fs.existsSync(f)), 'left by an earlier run; delete them by hand').toEqual([])
  expect(sha256(ROUTE101.file).startsWith(ROUTE101.sha), `${ROUTE101.file} is not the pristine save`).toBe(true)
  const save = fs.readFileSync(ROUTE101.file)
  const party = liveSection(save, 1) + 0x238
  const lead = Buffer.from(save.subarray(party, party + SLOT_SIZE))
  encodeRecord(lead, { species: INTERNAL.ninjask }).copy(save, party)
  // Box 14 slot 30 is at 1780 in section 13, and a box record is a party record's first 80 bytes.
  encodeRecord(lead, { species: INTERNAL.shedinja }).copy(save, liveSection(save, 13) + 1780, 0, 80)
  for (const id of [1, 13]) writeChecksum(save, id)
  expect(sections(save, liveBlock(save)).filter((s) => s.valid), 'the edited save: 14 valid sections').toHaveLength(14)
  for (const file of files) {
    const line = ['file', file, createHash('sha256').update(save).digest('hex')]
    recordStaged(...line)
    staged.push(line)
    fs.writeFileSync(file, save)
  }
  return partySlot(save, 0).pid
}

function removeEditedSave(): void {
  if (emuHawkRunning()) return step(`cleanup: EmuHawk still running; ${staged.map((l) => l[1]).join(', ')} left on disk`)
  for (const line of staged.splice(0)) {
    if (fs.existsSync(line[1])) fs.copyFileSync(line[1], path.join(runDir, path.basename(line[1])))
    fs.rmSync(line[1], { force: true })
    dropStaged(...line)
  }
}

type Mon<G = number> = { species: number; name: string; formCode: string; gender: G }
const mon = <G extends number>(species: number, name: string, gender: G): Mon<G> => ({ species, name, formCode: name.toLowerCase(), gender })
type Half = {
  game: 'HGSS' | 'RS' | 'Pt'; handle: string; pid: number; was: Mon; became: Mon[]
  counts: string; stored: string; again: string
  launch: () => Promise<Locator>
  atDraft: (readDraft: () => Promise<void>) => Promise<void>
}

const genderOf = (pid: number, femaleBelow: number): 1 | 2 => ((pid & 0xff) < femaleBelow ? 2 : 1)
const caughtOf = (handle: string): Record<string, Json> =>
  Object.fromEntries(mongo(`db.CaughtPokemon.find({ GameFileName: '${handle}' }).toArray()`).map((d: Json) => [JSON.stringify(d._id), d]))

async function read(admin: Page, until: Locator): Promise<void> {
  const message = admin.getByTestId('resync-message')
  const clicked = Date.now()
  await admin.getByTestId('resync-read').click()
  await expect(until.or(message).first(), 'no answer to Resync').toBeVisible({ timeout: MINUTE })
  step(`Resync answered ${Date.now() - clicked} ms after the click`)
  expect(await message.allTextContents(), 'a message in place of the draft').toEqual([])
}

async function resync(frame: Frame, admin: Page, half: Half): Promise<void> {
  const { game, handle, was, became } = half
  const milestone = `QA Resync ${game}`
  const rows = [was, ...became]
  const pokemon = rows.map((m) => ({ name: m.name, speciesId: m.species, formCode: m.formCode, requireSpecificForm: false, amount: 0 }))
  expect((await putMilestone({ game, name: milestone, location: null, gameFiles: [], archived: false, pokemon, evolutionsCover: true })).status).toBe(200)
  const sub: Subscription = { game, phase: milestone, gameName: handle, followsHunt: false }
  expect((await subscribe(sub)).status, `subscribe ${milestone}`).toBe(200)
  const pages = { admin, card: await cardWindow(frame.app!, `${game} — ${milestone} (${handle})`, `card-${handle}.webm`) }
  const bot = await half.launch()
  const draft = admin.getByTestId('resync-draft')
  const countOf = (m: Mon, stored: boolean): number => ((m === was) === stored ? 0 : 1)
  const rowsAre = async (stored: boolean, timeout: number): Promise<void> => {
    for (const m of rows) await expect(pages.card.locator('tbody tr', { hasText: m.name }).locator('td').nth(4), `${m.name} on the card`).toHaveText(`${countOf(m, stored)}tracked`, { timeout })
  }
  const changes = became.map((m, i) => (i === 0 ? `${was.name} → ${m.name}` : `New${m.name}from the same ${was.name}`))
  const readDraft = async (): Promise<void> => {
    await read(admin, draft)
    const lines = await draft.locator('tbody tr').evaluateAll((trs) => trs.map((tr) => Array.from(tr.querySelectorAll('td')).map((td) => td.textContent)))
    expect(lines, `${handle}: the draft`).toEqual(changes.map((c) => [c, NO_SUCH_MILESTONE, hex8(half.pid)]))
    await expect(draft.locator('p'), `${handle}: the counts line`).toHaveText(half.counts)
  }
  const fileCounts = async (): Promise<Json> => (await phaseInfo(game, milestone, handle)).json.data.gameSpecificResponse[handle]
  await rowsAre(false, 30_000)
  const before = caughtOf(handle)
  const { allPokemonCounts, pokemonEncounters } = await fileCounts()
  expect(allPokemonCounts.shiniesCaught, `${handle}: the seeded catches are counted`).toBe(Object.keys(before).length)
  await admin.locator('.tab-btn', { hasText: /^Resync$/ }).click()
  await admin.getByTestId('resync-bot').selectOption({ label: `Bot 0: ${handle}` })
  await readDraft()
  await shotAll(`${handle}-1-draft`, pages)
  await half.atDraft(readDraft)
  expect(caughtOf(handle), `${handle}: a document changed before the Commit`).toEqual(before)

  const pushes = await pages.card.evaluateHandle(() => {
    const got: Json[] = []
    ;(window as Json).api.onEncounters((p: Json) => { got.push(p) })
    return got
  })
  await admin.getByTestId('resync-commit').click()
  await expect(admin.getByTestId('resync-message'), `${handle}: the Commit's message`).toHaveText(half.stored, { timeout: MINUTE })
  const firstPush = (): Promise<Json> => pushes.evaluate((got, name) => got.find((p) => p.phase === name), milestone)
  await expect.poll(async () => (await firstPush())?.response.gameSpecificResponse[handle].rowCounts ?? {}, { message: `the row counts in the first push of ${milestone}`, timeout: 30_000 })
    .toMatchObject(Object.fromEntries(rows.map((m) => [`#${m.species}`, { count: countOf(m, true) }])))
  await rowsAre(true, 5_000)

  const oldId = Object.keys(before).find((id) => before[id].Pokemon.Species === was.species)!
  const { [oldId]: old, ...others } = before
  const { [oldId]: changed, ...rest } = caughtOf(handle)
  const [evolved, ...added] = became.map((m) => ({
    Phase: NO_SUCH_MILESTONE, Game: old.Game, GameFileName: handle, Original: old.Pokemon,
    Pokemon: { ...old.Pokemon, Species: m.species, Name: m.name, FormCode: m.formCode, Gender: m.gender }
  }))
  expect(changed, `${handle}: the changed document`).toMatchObject(evolved)
  expect(Object.keys(rest).filter((id) => !(id in others)).map((id) => rest[id]), `${handle}: the new documents`).toMatchObject(added)
  for (const id of Object.keys(others)) expect(rest[id], `${handle}: an unchanged document`).toEqual(others[id])
  expect(await fileCounts(), `${handle}: the encounters or the shinies caught moved`).toMatchObject({ allPokemonCounts, pokemonEncounters })
  await shotAll(`${handle}-2-committed`, pages)

  await read(admin, admin.getByText(half.again, { exact: true }))
  await expect(admin.getByTestId('resync-commit'), 'a Commit with no changes').toHaveCount(0)
  await shotAll(`${handle}-3-no-changes`, pages)
  await cancelBot(bot)
  expect((await unsubscribe(sub)).status, `unsubscribe ${milestone}`).toBe(200)
}

test('caught-resync: the draft, Cancel, Commit and a second Resync, on SoulSilver and on Sapphire', async () => {
  test.skip(VARIANT !== 'ss-sa')
  test.setTimeout(20 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(SS, { rom: 'Pokemon SoulSilver.nds', save: 'hgss.qa-ss-route30' })
    const { feraligatr, sentret } = savedPids()
    stageCopy(SA, { rom: 'SA-Wild.gba', save: null })
    const pair = stageNinjaskAndShedinja()
    const totodile = mon(158, 'Totodile', genderOf(feraligatr, 31))
    const nincada = mon(290, 'Nincada', genderOf(pair, 127))
    seedCaught('HGSS', SS, NO_SUCH_MILESTONE, [
      { ...totodile, pid: feraligatr }, { ...mon(161, 'Sentret', genderOf(sentret, 127)), pid: sentret }, { ...mon(13, 'Weedle', 1), n: 0xf1 }
    ])
    seedCaught('RS', SA, NO_SUCH_MILESTONE, [{ ...nincada, pid: pair }])
    const admin = await startFrame(frame)

    await resync(frame, admin, {
      game: 'HGSS', handle: SS, pid: feraligatr, was: totodile, became: [mon(160, 'Feraligatr', totodile.gender)],
      counts: '1 already matches. 1 not found in the party or boxes: left alone.', stored: 'Stored 1 change.',
      again: 'No changes. 2 already match. 1 not found in the party or boxes: left alone.',
      launch: () => launchHgss(admin, SS),
      atDraft: async (readDraft) => {
        await admin.getByTestId('resync-cancel').click()
        await expect(admin.getByTestId('resync-draft'), 'the draft after Cancel').toHaveCount(0)
        await readDraft()
      }
    })
    await resync(frame, admin, {
      game: 'RS', handle: SA, pid: pair, was: nincada, became: [mon(291, 'Ninjask', nincada.gender), mon(292, 'Shedinja', 0)],
      counts: '0 already match. 0 not found in the party or boxes: left alone.', stored: 'Stored 2 changes.',
      again: 'No changes. 2 already match. 0 not found in the party or boxes: left alone.',
      launch: () => launchRs(admin, SA, 'emulator'),
      atDraft: () => atNarrowWidth(frame.app!, admin, async () => {
        const outside = await admin.locator('.tab-btn, [data-testid="resync-draft"], [data-testid="resync-draft"] td, [data-testid="resync-commit"]')
          .evaluateAll((els) => els.filter((e) => e.getBoundingClientRect().right > window.innerWidth).map((e) => e.textContent))
        expect(outside, 'past the right edge at 520 wide').toEqual([])
        await shotAll(`${SA}-1b-narrow`, { admin })
      })
    })
    await shutdown(frame, admin)
  } finally {
    await teardown(frame, removeEditedSave)
  }
})

test('caught-resync:pt: the draft, Commit and a second Resync on Platinum, with the first and the last box slot filled', async () => {
  test.skip(VARIANT !== 'pt')
  test.setTimeout(20 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(PT, { rom: 'Pt-Starter.nds', save: 'dppt.pt-boxes' })
    expect(sha256(saveOf(PT)), 'dppt.pt-boxes is not the save its row in qa-automation.md names').toBe(PT_BOXES_SHA)
    const { kakuna, luxio, staravia } = PT_PIDS
    const weedle = mon(13, 'Weedle', genderOf(kakuna, 127))
    seedCaught('Pt', PT, NO_SUCH_MILESTONE, [
      { ...weedle, pid: kakuna }, { ...mon(404, 'Luxio', genderOf(luxio, 127)), pid: luxio }, { ...mon(397, 'Staravia', genderOf(staravia, 127)), pid: staravia }
    ])
    const admin = await startFrame(frame)

    await resync(frame, admin, {
      game: 'Pt', handle: PT, pid: kakuna, was: weedle, became: [mon(14, 'Kakuna', weedle.gender)],
      counts: '2 already match. 0 not found in the party or boxes: left alone.', stored: 'Stored 1 change.',
      again: 'No changes. 3 already match. 0 not found in the party or boxes: left alone.',
      launch: async () => {
        const card = await launchDppt(admin, 'Pt', PT, { map: 420, x: 12, y: 4 })
        startEmulatorRecorder('emulator')
        return card
      },
      atDraft: async () => undefined
    })
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
