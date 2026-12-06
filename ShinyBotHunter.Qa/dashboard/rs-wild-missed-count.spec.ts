// rs-wild-missed-count (docs/specs/missed-count-waits.md MC-2, MC-3b and MC-4; docs/specs/phase-count-holds-after-shiny.md
// PC-1 and PC-2; #754), on SA-Wild with the pristine rs.qa-route101 save and rs-wild.ts's frame, with the fixed card
// `RS — Route 101 (SA-Wild)` open for the whole run. QA_RS_VARIANT:
// - `catch` (the default): the shiny Wurmple caught by the scenario while the bot is Waiting, then Resume; the row never reads
//   a miss above its baseline, from the press to the recorded catch.
// - `flee`: the shiny fled by the scenario, then Resume; the miss appears with `Found pokemon: False`, before the next encounter.
// Run lines: `npx playwright test rs-wild-missed-count`; `$env:QA_RS_VARIANT = "flee"; npx playwright test rs-wild-missed-count`.
import { expect, test, type Page } from '@playwright/test'
import { runMacro, shotAll, step } from './driver'
import { assertLocalStores, cardWindow, subscribe, teardown } from './milestones'
import {
  ARM_AT, armAndWaitOnShiny, assertUnarmed, BUTTON_WAITS, cancelBot, cancelEventAndBot, caughtCount, CURSOR, dashboardState, ENCOUNTER,
  failOnStop, fieldBattleBit, fieldLock, flashUnchanged, FOUND_POKEMON, installCheat, installPristine, launchRs, LOCK, masterBallAndDex,
  OUTCOME, PARTY, PARTY_COUNT, PHASE, pollWhileWaiting, readBattleBit, readU16, readU32, readU8, removeCheats, resumeAndSave, SHINY_PV,
  SLOT_SIZE, SPIN_LINE, startWild, teardown as rsTeardown, throwBall, waitForLine, WINDOW, withCrashText
} from './rs-wild'
import { variant } from './rs-training'
import { backendLog, hex8, MINUTE, psql, settings, shutdown, startFrame, type Frame } from './static'

const ROM = 'SA-Wild'
const VARIANT = variant(['catch', 'flee'] as const)
const TITLE = `RS — ${PHASE} (${ROM})`
const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))
const encounters = (): number => backendLog().filter((l) => ENCOUNTER.test(l)).length

// The Wurmple row's caught and missed, and the footer's Phase, as PhaseCard draws them (it has no test ids for these).
type Card = { caught: number; missed: number; phase: number }
async function readCard(page: Page): Promise<Card> {
  const view = await page.evaluate(() => {
    const t = (e: Element | null | undefined): string => (e?.textContent ?? '').replace(/\s+/g, ' ').trim()
    const rows = Array.from(document.querySelectorAll('tbody tr')).map((tr) => {
      const td = tr.querySelectorAll('td')
      return { name: t(td[1]?.querySelector('span')).toLowerCase(), caught: t(td[4]?.querySelector('div')), missed: t(td[4]?.querySelector('.text-red-400')) }
    })
    const footer = Array.from(document.querySelectorAll('span')).find((s) => t(s).startsWith('Phase:'))
    return { rows, phase: t(footer?.querySelector('.font-semibold')) }
  })
  const wurmple = view.rows.filter((r) => r.name === 'wurmple')
  if (wurmple.length !== 1) throw new Error(`${wurmple.length} Wurmple rows on the card, not 1; rows: ${view.rows.map((r) => r.name).join(', ')}`)
  const caught = /^(\d+)/.exec(wurmple[0].caught)
  if (!caught) throw new Error(`the Wurmple row's caught reads "${wurmple[0].caught}"`)
  const phase = view.phase.replace(/,/g, '')
  if (!/^\d+$/.test(phase)) throw new Error(`the card's Phase reads "${view.phase}"`)
  return { caught: Number(caught[1]), missed: Number(/\((\d+) missed\)/.exec(wurmple[0].missed)?.[1] ?? 0), phase: Number(phase) }
}

// One card read, then the encounter lines after the shiny's (`after`): card first, so `after` 0 proves the sample had no next
// encounter in it. Every 250 ms from before the Resume press to stop(), and once more in stop(), after the caller's own read saw
// the change, so the change is always in a sample; each distinct value goes to steps.log.
type Sample = Card & { after: number }
type Watcher = { stop: () => Promise<Sample[]> }
function watch(page: Page, n: number): Watcher {
  const samples: Sample[] = []
  // Read and written on the test's one thread: the loop below and stop().
  let running = true
  let last = ''
  const take = async (): Promise<void> => {
    const sample = { ...(await readCard(page)), after: encounters() - n }
    samples.push(sample)
    const value = JSON.stringify(sample)
    if (value !== last) step(`card sample: ${value}`)
    last = value
  }
  const loop = (async () => {
    while (running) {
      await take()
      await sleep(250)
    }
  })()
  // Settled here so a read error is not an unhandled rejection; stop() rethrows it.
  const done = loop.then(() => null, (e: unknown) => e)
  return {
    stop: async () => {
      running = false
      const failure = await done
      if (failure) throw failure
      await take()
      step(`watcher stopped after ${samples.length} samples`)
      return samples
    }
  }
}

// PC-2: the Resume press released the held count to 0, seen before the next encounter; then Phase counts the encounters after
// the shiny, on a read with no encounter logged during it.
async function phaseChecks(page: Page, n: number, samples: Sample[]): Promise<void> {
  expect(samples.some((s) => s.phase === 0 && s.after === 0), '"PC-2": no sample with Phase 0 before the next encounter').toBe(true)
  const stable = async (): Promise<string> => {
    const before = encounters()
    const { phase } = await readCard(page)
    const after = encounters()
    if (after !== before) return 'the log moved during the read'
    return phase === after - n ? 'equal' : `Phase ${phase}, ${after - n} encounters after the shiny`
  }
  await expect.poll(stable, { message: '"PC-2": Phase counts the encounters after the shiny', timeout: 30_000 }).toBe('equal')
}

test(`rs-wild-missed-count ${VARIANT}: the shiny ${VARIANT === 'catch' ? 'caught never reads as missed' : 'fled reads as missed at the catch check'}`, async () => {
  expect(['menu', 'found'], 'QA_RS_ARM_AT must be menu or found').toContain(ARM_AT)
  test.setTimeout(25 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  const { pg, mongoUri } = settings()
  let watcher: Watcher | null = null
  assertLocalStores()
  removeCheats()
  installCheat(ROM)
  installPristine(ROM)
  try {
    const caughtBefore = VARIANT === 'catch' ? caughtCount(mongoUri, ROM) : 0
    const admin = await startFrame(frame)
    expect((await subscribe({ game: 'RS', phase: PHASE, gameName: ROM })).status, `subscribe ${PHASE} for ${ROM}`).toBe(200)
    const cardPage = await cardWindow(frame.app!, TITLE)
    const pages: Record<string, Page> = { admin, card: cardPage }
    const card = await launchRs(admin, ROM, 'emulator')
    await assertUnarmed()
    const newSpecies = VARIANT === 'catch' ? await masterBallAndDex() : false
    await shotAll('01-launched', pages)

    // The baselines: the card once the Wurmple row is drawn, and whether the count loaded held on a shiny (PC-5).
    await expect.poll(async () => readCard(cardPage).then(() => 'drawn', (e: Error) => e.message), { message: 'the Wurmple row on the card before Run', timeout: MINUTE })
      .toBe('drawn')
    const base = await readCard(cardPage)
    const lastRow = psql(pg, `SELECT "IsShiny","Timestamp" FROM encounters WHERE "GameFileName"='${ROM}' AND "Milestone"='${PHASE}' ORDER BY "Timestamp" DESC LIMIT 1`)
    const start = lastRow[0]?.startsWith('t|') ? 0 : base.phase
    step(`baseline: ${JSON.stringify(base)}; last encounter row ${lastRow[0] ?? 'none'}; the phase counts from ${start}`)
    const at = `baseline ${JSON.stringify(base)}`

    await startWild(card, { mode: 'Spin' })
    await armAndWaitOnShiny(card)

    // PC-1 and MC-2 at Waiting: the shiny counted on Phase and held; caught and missed as before it.
    const n = encounters()
    step(`${n} encounters this run, the shiny's included`)
    await expect.poll(async () => readCard(cardPage), { message: `"PC-1, MC-2" at Waiting: Phase ${start} + ${n}, caught and missed as the ${at}`, timeout: 30_000 })
      .toEqual({ caught: base.caught, missed: base.missed, phase: start + n })
    await shotAll('02-waiting', pages)

    if (VARIANT === 'catch') {
      // As rs-wild-catch-resume: the catch, pressed by the scenario while the bot is Waiting.
      await throwBall(newSpecies)
      const criterion = '"the scenario catches it itself"'
      await runMacro('W.60;H.B.2')
      step('the nickname question: 60 frames, B (no byte known)')
      await pollWhileWaiting(fieldLock, (v) => v === 0, 30_000, `${criterion}: the free field after B at the nickname (lock 0)`)
      await pollWhileWaiting(fieldBattleBit, (v) => v === 0, 5000, `${criterion}: the free field after B at the nickname (battle bit 0)`)
      const outcome = await readU8(OUTCOME)
      const count = await readU8(PARTY_COUNT)
      const pid = await readU32(PARTY + SLOT_SIZE)
      step(`after the catch: outcome ${outcome}, party count ${count}, slot 2 PID ${hex8(pid)}`)
      expect([outcome, count, hex8(pid)], `${criterion}: outcome, party count, slot 2 PID`).toEqual([7, 2, SHINY_PV])
      const caughtInGame = await readCard(cardPage)
      expect([caughtInGame.caught, caughtInGame.missed], `"MC-2": caught and missed after the catch in game alone, ${at}`).toEqual([base.caught, base.missed])
      await shotAll('03-caught', pages)

      // Resume, then the hunt carries on or completes, then the catch recorded and the wait ended.
      watcher = watch(cardPage, n)
      const seeksBefore = await resumeAndSave(card)
      const ended = await withCrashText('"the hunt carries on or completes by the milestone"', async () => {
        const deadline = Date.now() + 3 * MINUTE
        while (Date.now() < deadline) {
          if ((await dashboardState())?.eventState === 'Complete') return 'Complete'
          const log = backendLog()
          failOnStop(log)
          if (log.filter((l) => SPIN_LINE.test(l)).length > seeksBefore) return 'a new seek'
          await sleep(2000)
        }
        throw new Error('neither a new [Spin] seek line nor Complete within 180 s')
      })
      step(`after Resume: ${ended}`)
      await expect.poll(async () => [caughtCount(mongoUri, ROM), ...(await readCard(cardPage).then((c) => [c.caught, c.missed]))],
        { message: `the catch recorded and on the card: CaughtPokemon ${caughtBefore + 1}, caught ${base.caught + 1}, missed ${base.missed}; ${at}`, timeout: MINUTE, intervals: [2000] })
        .toEqual([caughtBefore + 1, base.caught + 1, base.missed])
      const samples = await watcher.stop()

      // MC-4: every sample reads the baseline miss.
      const off = samples.filter((s) => s.missed !== base.missed)
      expect(off, `"MC-4": samples with missed other than ${base.missed}, ${at}`).toEqual([])
      await phaseChecks(cardPage, n, samples)
      await shotAll('04-recorded', pages)
      if (ended === 'Complete') await cancelBot(card)
      else await cancelEventAndBot(card)
    } else {
      // As rs-wild-shiny: the scenario flees the shiny's battle itself, pressing only while the bot is Waiting.
      const fled = '"the battle fled by the scenario"'
      await runMacro('H.Right.2;H.Down.2')
      await pollWhileWaiting(() => readU8(CURSOR), (v) => v === 3, 2000, `${fled}: the cursor on RUN`)
      await runMacro('H.A.2')
      await pollWhileWaiting(() => readU16(WINDOW), (v) => BUTTON_WAITS.includes(v), 10_000, `${fled}: "Got away safely!" waiting for A`)
      await runMacro('H.A.2')
      await pollWhileWaiting(readBattleBit, (v) => v === 0, 20_000, `${fled}: the battle bit cleared`)
      await pollWhileWaiting(() => readU8(LOCK), (v) => v === 0, 20_000, `${fled}: the field free`)
      expect((await readCard(cardPage)).missed, `"MC-2": missed after the flee, before the check, ${at}`).toBe(base.missed)
      await shotAll('03-fled', pages)

      // Resume: the catch check finds nothing, and the miss appears.
      watcher = watch(cardPage, n)
      await card.getByRole('button', { name: 'Run', exact: true }).click()
      step('Resume run')
      const check = '"MC-3b": the catch check on Resume'
      const found = await withCrashText(check, () => waitForLine(FOUND_POKEMON, 1, 2 * MINUTE, check))
      expect(found.trim(), `${check} found a catch: "${found.trim()}"`).toMatch(/False$/)
      await expect.poll(async () => (await readCard(cardPage)).missed, { message: `"MC-3b": missed ${base.missed + 1} after the check, ${at}`, timeout: MINUTE })
        .toBe(base.missed + 1)
      const samples = await watcher.stop()

      // MC-3b: the miss came from the check, not from the next encounter (MC-3c).
      const first = samples.find((s) => s.missed === base.missed + 1)
      expect(first?.after, `"MC-3b": encounters after the shiny in the first sample with missed ${base.missed + 1}`).toBe(0)
      await phaseChecks(cardPage, n, samples)
      await shotAll('04-checked', pages)
      await cancelEventAndBot(card)
      expect(flashUnchanged(ROM), `"the save's first 131,072 bytes unchanged": the ${ROM} SaveRAM changed`).toBe(true)
    }
    await shutdown(frame, admin)

  } finally {
    await watcher?.stop().catch(() => undefined)
    try {
      await rsTeardown(frame, ROM)
    } finally {
      // The subscription and the card video; the frame is already down.
      await teardown({ backend: null, app: null })
    }
  }
})
