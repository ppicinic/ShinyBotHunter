// pt-starter-shiny, dp-starter-shiny and pt-starter-shiny-male (docs/specs/dppt-starter-hunt.md FR-16, FR-17, FR-18, QA;
// #783 T11b). QA_DPPT_VARIANT `pt` (the default: Pt-Shiny1 holding dppt.pt-briefcase, Piplup), `dp` (D-Shiny1 holding
// dppt.d-lakefront, Turtwig) or `pt-male` (Pt-Male1 holding dppt.pt-briefcase, Chimchar, RequireFemale). The copy is
// marked made; the entry is Spike / Boy / Barry under `QA <flavor> <starter>`, recording name `<handle>`, with its fixed
// card. The first attempt is rewritten to a Method 1 shiny once it is in the party (forceShiny; male for `pt-male`).
// `pt`, `dp`: the shiny's legality line, the park instruction, the park and the wave's stop; one Discord alert since the
// Start, its title naming the starter, the copy and Resume (#834); Waiting, and the card offers
// Resume with Run. Run at the battle menu is refused with FR-18's sentence on the card: the bot logs Resuming and the
// refusal, the hunt stays Waiting, the copy is not retired and the shiny stays pending. The scenario then plays the battle
// and the scene (playBattleAndScene) and presses Run again: the save counters rise (the bot's line, then the file read by
// the scenario), saved and recorded, saved on the copy with 0 still parked, the queue finished and the card gone, EmuHawk
// closed; the copy retired, the starter completed under the milestone with the PID and no pending shiny, one new
// CaughtPokemon with the PID, a record with the PID in the file, and one shiny row.
// `pt-male`: the shiny's legality line, then the !!! line with its PID, the next attempt's times and legality lines (not
// shiny), the card's Chimchar row reading 1 missed, and two rows, the first the shiny; on Discord since the Start, one
// message with the !!! text and the PID and no shiny alert (#834). The Discord reads use the user-secret token, never logged.
// Resume's GameState: BotService.ResumeAsync passes a new GameState with the RS profile, but MultiStarterHuntEvent reads only
// its state stack and resumes the parked hunt with that hunt's own GameState and steps (the DPPt profile), so nothing here
// depends on the RS profile.
// Run lines: `npx playwright test dppt-starter-shiny` (about 7 minutes); `$env:QA_DPPT_VARIANT = "dp"` first for Diamond
// (about 9 minutes); `$env:QA_DPPT_VARIANT = "pt-male"` for the male variant (about 5 minutes).
import { spawnSync } from 'child_process'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { emuHawkRunning, shotAll, step } from './driver'
import {
  assertNoLeftovers, cancelHunt, dpptVariant, encountersSince, failOnHuntStop, followEmulator, forceShiny, HUNTING, LEGALITY, NOT_FEMALE,
  PARK_LINE, PARKED, parseLegality, parseTimes, partyPid, playBattleAndScene, QUEUE_FINISHED, qaMilestone, recordsInSave, RESUME_REFUSAL, RESUME_REFUSED,
  RESUMING, SAVED_COUNTERS, SAVED_ON, SAVED_RECORDED, saveOnDisk, SPECIES, stageDppt, starterCleanup, startStarterHunt, STOPPING, TIMES,
  waitHunt, type Flavor, type Starter
} from './dppt-starter'
import { assertLocalStores, cardWindow, config, mongo, subscribe, teardown } from './milestones'
import { dashboardState } from './rs-wild'
import { discordMessages } from './rs-training'
import { backendLog, MINUTE, psql, saveOf, shutdown, startFrame, type Frame } from './static'

const VARIANT = dpptVariant(['pt', 'dp', 'pt-male', 'pt-cancel'] as const)
const GAMES = {
  pt: { flavor: 'Pt' as Flavor, handle: 'Pt-Shiny', rom: 'Pt-Starter.nds', save: 'dppt.pt-briefcase', starter: 'Piplup' as Starter, male: false, timeout: 20 },
  dp: { flavor: 'DP' as Flavor, handle: 'D-Shiny', rom: 'D-Starter.nds', save: 'dppt.d-lakefront', starter: 'Turtwig' as Starter, male: false, timeout: 25 },
  'pt-cancel': { flavor: 'Pt' as Flavor, handle: 'Pt-Shiny', rom: 'Pt-Starter.nds', save: 'dppt.pt-briefcase', starter: 'Piplup' as Starter, male: false, timeout: 12 },
  'pt-male': { flavor: 'Pt' as Flavor, handle: 'Pt-Male', rom: 'Pt-Starter.nds', save: 'dppt.pt-briefcase', starter: 'Chimchar' as Starter, male: true, timeout: 15 }
}
const G = GAMES[VARIANT]
const COPY = `${G.handle}1`
const GAME_NUMBER = G.flavor === 'DP' ? 2 : 3
// The starter is in the party about 1.5 minutes after the launch at most (the continue's 17 s to the anchor, then 37 s on
// Platinum to the battle menu); an attempt took 65 to 68 s on Platinum and 88 to 90 s on Diamond (research doc, the attempt
// on the emulator). The waits: 5 minutes for the party (as dppt-starter-queue), 3 minutes for an attempt's lines.
const PARTY_WAIT = 5 * MINUTE
const ATTEMPT_WAIT = 3 * MINUTE
// The save after a shiny took 10.4 to 11.0 s from SaveGame to free to move (research doc, "The proof with the counter pair").
const SAVE_WAIT = MINUTE
const WAITING = /\[StarterHunt\] 1 shiny battle\(s\) waiting to be played out and resumed\.\s*$/

const caught = (milestone: string, pid: string): number =>
  mongo(`db.CaughtPokemon.countDocuments({ Phase: ${JSON.stringify(milestone)}, GameFileName: ${JSON.stringify(G.handle)}, 'Pokemon.PID': ${parseInt(pid, 16)} })`)
const retired = (): number => mongo(`db.PhaseStates.countDocuments({ Game: ${GAME_NUMBER}, Name: 'Created Saves', RetiredCopies: ${JSON.stringify(COPY)} })`)
const pending = (milestone: string): number =>
  mongo(`db.PhaseStates.countDocuments({ Game: ${GAME_NUMBER}, Name: ${JSON.stringify(milestone)}, 'PendingShinies.RomHandle': ${JSON.stringify(COPY)} })`)

/** The card's missed count on the starter's row, as PhaseCard draws it: `(n missed)` in the row's red span, else 0. */
async function missedOnCard(page: Page): Promise<number> {
  const rows = await page.evaluate(() => Array.from(document.querySelectorAll('tbody tr')).map((tr) => {
    const td = tr.querySelectorAll('td')
    return { name: (td[1]?.querySelector('span')?.textContent ?? '').trim().toLowerCase(), missed: (td[4]?.querySelector('.text-red-400')?.textContent ?? '').trim() }
  }))
  const row = rows.filter((r) => r.name === G.starter.toLowerCase())
  if (row.length !== 1) throw new Error(`${row.length} ${G.starter} rows on the card, not 1; rows: ${rows.map((r) => r.name).join(', ')}`)
  return Number(/\((\d+) missed\)/.exec(row[0].missed)?.[1] ?? 0)
}

/** The shiny log channel's embed titles (a message without one: its text) since `sinceIso` containing `text`. */
async function discordTitles(sinceIso: string, text: string): Promise<string[]> {
  const { discordToken, channel } = config()
  const res = await fetch(`https://discord.com/api/v10/channels/${channel}/messages?limit=20`, { headers: { Authorization: `Bot ${discordToken}` } })
  if (!res.ok) throw new Error(`Discord GET channel messages: HTTP ${res.status}`)
  const messages = (await res.json()) as { timestamp: string; content?: string; embeds?: { title?: string }[] }[]
  const found = messages.filter((m) => Date.parse(m.timestamp) > Date.parse(sinceIso))
    .map((m) => m.embeds?.[0]?.title ?? m.content ?? '').filter((t) => t.includes(text))
  step(`Discord: ${found.length} titles since ${sinceIso} containing "${text}": ${JSON.stringify(found)}`)
  return found
}

/** FR-17 and FR-18: the park, Resume refused at the battle menu, the battle and the scene played, Resume saves and records. */
async function parkAndResume(card: Locator, pages: Record<string, Page>, milestone: string, newPid: string, from: number, at: string): Promise<void> {
  expect(PARK_LINE.exec((await waitHunt(PARK_LINE, 1, MINUTE, from)).line)!.slice(1, 3), 'the park instruction').toEqual([G.starter, G.handle])
  expect(PARKED.exec((await waitHunt(PARKED, 1, MINUTE, from)).line)!.slice(1, 5), 'the park').toEqual([G.starter, COPY, '0', '1'])
  expect(STOPPING.exec((await waitHunt(STOPPING, 1, MINUTE, from)).line)![1], 'the wave stop').toBe(G.starter)
  // #834: one Discord alert for the parked shiny, naming the copy and what it waits for.
  await expect.poll(async () => (await discordTitles(at, `Shiny ${G.starter}`)).length, { message: `one Discord alert for the shiny ${G.starter}`, timeout: MINUTE, intervals: [5000] }).toBe(1)
  const [alert] = await discordTitles(at, `Shiny ${G.starter}`)
  expect([alert.includes(COPY), alert.includes('Resume')], `the alert names ${COPY} and Resume: ${alert}`).toEqual([true, true])
  await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the hunt is not Waiting', timeout: MINUTE, intervals: [1000] }).toBe('Waiting')
  const run = card.getByRole('button', { name: 'Run', exact: true })
  await expect(card, 'the card does not offer Resume').toContainText('Resume', { timeout: MINUTE })
  await expect(run, 'the card has no Run').toBeVisible()
  expect(pending(milestone), 'the parked shiny is not pending').toBe(1)
  const staged = saveOnDisk(G.flavor, saveOf(COPY))
  await shotAll('01-parked', pages)

  // Resume at the battle menu: refused, the shiny still parked (DpptStarterHuntSteps.SaveAfterShinyAsync's first check).
  await run.click()
  await expect(card.locator('div.text-red-400'), 'the refusal on the card').toContainText(RESUME_REFUSAL, { timeout: MINUTE })
  expect(RESUMING.exec((await waitHunt(RESUMING, 1, MINUTE, from)).line)!.slice(1, 3), 'the refused Resume\'s first line').toEqual([G.starter, COPY])
  const refused = RESUME_REFUSED.exec((await waitHunt(RESUME_REFUSED, 1, MINUTE, from)).line)!
  expect([refused[1], refused[2].includes('Screen = BattleMenu')], `the refusal line: ${refused[0]}`).toEqual([COPY, true])
  expect(backendLog().slice(from).filter((l) => SAVED_COUNTERS.test(l) || SAVED_RECORDED.test(l)), 'a save after the refused Resume').toEqual([])
  expect((await dashboardState())?.eventState, 'the hunt after the refused Resume').toBe('Waiting')
  expect([retired(), pending(milestone)], 'retired and pending after the refused Resume').toEqual([0, 1])
  await shotAll('02-refused', pages)

  // The owner's hands, then Resume again.
  const tile = await playBattleAndScene(G.flavor)
  step(`the scene ended free to move on ${JSON.stringify(tile)}`)
  await shotAll('03-played', pages)
  // The battle works on its own copy of the party, taken before the rewrite, and writes it back at its end: on the first
  // run (Diamond, 2026-12-09) the saved record had the old PID. The rewrite is done again, so the record saved is the shiny.
  const back = await partyPid(G.flavor)
  if (back !== newPid) {
    step(`slot 1 reads PID ${back} after the battle, not ${newPid}: rewriting it again`)
    expect((await forceShiny(G.flavor, SPECIES[G.starter], from, MINUTE, G.male)).newPid, 'the PID of the second rewrite').toBe(newPid)
  }
  const caughtBefore = caught(milestone, newPid)
  await run.click()
  step('Resume run after the scene')
  expect(RESUMING.exec((await waitHunt(RESUMING, 2, MINUTE, from)).line)!.slice(1, 3), 'the second Resuming line').toEqual([G.starter, COPY])
  const [, savedCopy, ...counters] = SAVED_COUNTERS.exec((await waitHunt(SAVED_COUNTERS, 1, SAVE_WAIT, from)).line)!
  expect(savedCopy, 'the saved line\'s copy').toBe(COPY)
  expect(SAVED_RECORDED.exec((await waitHunt(SAVED_RECORDED, 1, MINUTE, from)).line)![1], 'saved and recorded').toBe(G.handle)
  expect(SAVED_ON.exec((await waitHunt(SAVED_ON, 1, MINUTE, from)).line)!.slice(1, 4), 'saved on the copy').toEqual([G.starter, COPY, '0'])
  await waitHunt(QUEUE_FINISHED, 1, MINUTE, from)
  expect(backendLog().slice(from).filter((l) => SAVED_COUNTERS.test(l)).length, 'one save in the run').toBe(1)
  await expect(card, 'the hunt\'s card after the queue finished').toHaveCount(0, { timeout: MINUTE })
  await expect.poll(emuHawkRunning, { message: 'EmuHawk still runs after the save', timeout: MINUTE }).toBe(false)
  await shotAll('04-saved', pages)

  // FR-18's proof, read by the scenario too: the file's live counters were the staged ones before and are the bot's after.
  const saved = saveOnDisk(G.flavor, saveOf(COPY))
  expect(counters.map(Number), `the bot's counters against the file's (${counters.join(', ')})`).toEqual([...staged.counters, ...saved.counters])
  const rose = saved.counters[0] > staged.counters[0] || (saved.counters[0] === staged.counters[0] && saved.counters[1] > staged.counters[1])
  expect(rose, `the save counters did not rise: ${JSON.stringify(staged.counters)} -> ${JSON.stringify(saved.counters)}`).toBe(true)
  expect(recordsInSave(saveOf(COPY), newPid, SPECIES[G.starter]), `no record with PID ${newPid} in ${COPY}'s save`).toBeGreaterThan(0)

  // Recorded and retired, in the local Mongo.
  expect(retired(), `${COPY} not in RetiredCopies`).toBe(1)
  const done = mongo(`db.PhaseStates.countDocuments({ Game: ${GAME_NUMBER}, Name: ${JSON.stringify(milestone)}, CompletedStarters: ${JSON.stringify(G.starter)}, ` +
    `CompletedFinds: { $elemMatch: { Starter: ${JSON.stringify(G.starter)}, CopyHandle: ${JSON.stringify(COPY)}, PID: ${parseInt(newPid, 16)} } } })`)
  expect([done, pending(milestone)], 'the starter completed with the PID, and no pending shiny').toEqual([1, 0])
  await expect.poll(() => caught(milestone, newPid), { message: `one new CaughtPokemon with PID ${newPid}`, timeout: MINUTE, intervals: [2000] })
    .toBe(caughtBefore + 1)
}

async function cancelAtPark(card: Locator, pages: Record<string, Page>, milestone: string, from: number): Promise<void> {
  expect(PARKED.exec((await waitHunt(PARKED, 1, MINUTE, from)).line)!.slice(1, 5), 'the park').toEqual([G.starter, COPY, '0', '1'])
  await waitHunt(WAITING, 1, MINUTE, from)
  await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the hunt is not Waiting', timeout: MINUTE, intervals: [1000] }).toBe('Waiting')
  expect(pending(milestone), 'the parked shiny is not pending').toBe(1)
  await shotAll('01-parked', pages)

  await cancelHunt(card)
  const log = backendLog().slice(from)
  failOnHuntStop(log)
  expect(log.filter((l) => WAITING.test(l)).length, 'the waiting lines').toBe(1)
  expect(log.filter((l) => HUNTING.test(l)).length, 'the wave lines').toBe(1)
  expect(log.filter((l) => RESUMING.test(l) || SAVED_COUNTERS.test(l)), 'a Resuming or save line').toEqual([])
  expect([retired(), pending(milestone)], 'retired and pending after the Cancel').toEqual([0, 1])
  expect(emuHawkRunning(), 'the parked shiny\'s EmuHawk after the Cancel').toBe(true)
  spawnSync('powershell', ['-NoProfile', '-Command', 'Get-Process EmuHawk -ErrorAction SilentlyContinue | ForEach-Object { [void]$_.CloseMainWindow() }'])
  await expect.poll(emuHawkRunning, { message: 'EmuHawk still runs 60 s after it was asked to close', timeout: MINUTE }).toBe(false)
}

const TITLE = { pt: 'pt-starter-shiny', dp: 'dp-starter-shiny', 'pt-male': 'pt-starter-shiny-male', 'pt-cancel': 'pt-starter-shiny-cancel' }[VARIANT]
test(`${TITLE}: a forced shiny ${G.starter} on ${COPY}`, async () => {
  test.setTimeout(G.timeout * MINUTE)
  const frame: Frame = { backend: null, app: null }
  let stopFollowing = async (): Promise<void> => undefined
  assertLocalStores()
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  try {
    assertNoLeftovers(G.flavor, [`QA ${G.flavor} ${G.starter}`], [COPY])
    stageDppt(G.flavor, G.handle, G.rom, G.save)
    const admin = await startFrame(frame)
    const milestone = await qaMilestone(G.flavor, G.starter)
    expect((await subscribe({ game: G.flavor, phase: milestone, gameName: G.handle })).status, 'the card').toBeLessThan(300)
    const cardPage = await cardWindow(frame.app!, `${G.flavor} — ${milestone} (${G.handle})`)
    const pages: Record<string, Page> = { admin, card: cardPage }
    stopFollowing = followEmulator()

    // The encounters table keeps earlier runs' rows, and the card's missed number counts the milestone's shiny rows: an
    // earlier pt-male run's shiny is already there (second run, 2026-12-09: 2 missed), so the count is taken before Start.
    const missedBefore = Number(psql(config().pg, `SELECT count(*) FROM encounters WHERE "Milestone" = '${milestone}' AND "IsShiny"`)[0])
    step(`shiny rows under ${milestone} before the run: ${missedBefore}`)
    const from = backendLog().length
    const { card, at } = await startStarterHunt(admin, G.flavor, [{
      game: G.handle, starter: G.starter, milestone, trainerName: 'Spike', gender: 'Boy', rival: 'Barry', recordingName: G.handle, requireFemale: G.male
    }])
    expect(HUNTING.exec((await waitHunt(HUNTING, 1, MINUTE, from)).line)!.slice(1, 5), 'the wave line').toEqual([G.starter, '1', G.handle, COPY])

    // The shiny, before the bot reads at the battle menu.
    const forced = await forceShiny(G.flavor, SPECIES[G.starter], from, PARTY_WAIT, G.male)
    const shiny = parseLegality((await waitHunt(LEGALITY, 1, ATTEMPT_WAIT, from)).line)
    if (shiny.pid === forced.oldPid) throw new Error('the bot read slot 1 before the rewrite landed; rerun')
    expect([shiny.rec, shiny.name, shiny.pid, shiny.shiny], 'the first attempt\'s legality line').toEqual([G.handle, G.starter, forced.newPid, true])

    let rows: { pid: string; shiny: boolean }[]
    if (G.male) {
      // FR-16: a shiny male with RequireFemale is reset past, loudly, and counts as missed.
      expect(shiny.gender, 'the forced shiny\'s gender').toBe('M')
      const loud = NOT_FEMALE.exec((await waitHunt(NOT_FEMALE, 1, MINUTE, from)).line)!
      expect(loud.slice(1, 4), 'the !!! line').toEqual([G.handle, G.starter, forced.newPid])
      await waitHunt(TIMES, 2, ATTEMPT_WAIT, from)
      const next = parseLegality((await waitHunt(LEGALITY, 2, ATTEMPT_WAIT, from)).line)
      const log = backendLog().slice(from)
      const times = parseTimes(log.filter((l) => TIMES.test(l))[1])
      expect([times.copy, times.starter, next.rec, next.name, next.shiny], 'the next attempt').toEqual([COPY, G.starter, G.handle, G.starter, false])
      expect(log.filter((l) => PARK_LINE.test(l) || PARKED.test(l)), 'a park').toEqual([])
      // #834: the !!! text on Discord, once, and no shiny alert.
      await expect.poll(async () => (await discordMessages(at, `SHINY ${G.starter} PID ${forced.newPid}`)).length, { message: 'one Discord message with the !!! text', timeout: MINUTE, intervals: [5000] }).toBe(1)
      const [told] = await discordMessages(at, `SHINY ${G.starter} PID ${forced.newPid}`)
      expect(told, 'the Discord message').toContain('not female')
      expect(await discordTitles(at, `Shiny ${G.starter}`), 'a Discord shiny alert').toEqual([])
      await expect.poll(() => missedOnCard(cardPage), { message: `the card's ${G.starter} row: ${missedBefore + 1} missed`, timeout: MINUTE, intervals: [1000] }).toBe(missedBefore + 1)
      await shotAll('01-missed', pages)
      await cancelHunt(card)
      await expect.poll(emuHawkRunning, { message: 'EmuHawk still runs after the Cancel', timeout: MINUTE }).toBe(false)
      rows = [{ pid: forced.newPid, shiny: true }, { pid: next.pid, shiny: false }]
    } else if (VARIANT === 'pt-cancel') {
      await cancelAtPark(card, pages, milestone, from)
      rows = [{ pid: forced.newPid, shiny: true }]
    } else {
      await parkAndResume(card, pages, milestone, forced.newPid, from, at)
      rows = [{ pid: forced.newPid, shiny: true }]
    }
    failOnHuntStop(backendLog().slice(from))
    await stopFollowing()
    await shutdown(frame, admin)

    const found = encountersSince(at)
    expect(found.slice(0, rows.length).map((r) => [r.pid, r.species, r.shiny, r.file, r.milestone]), 'the encounters rows')
      .toEqual(rows.map((r) => [r.pid, SPECIES[G.starter], r.shiny, G.handle, milestone]))
    if (!G.male) expect(found.length, 'rows after the shiny').toBe(1)
  } finally {
    await stopFollowing()
    await teardown(frame, starterCleanup)
  }
})
