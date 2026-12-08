// dppt-starter-queue (docs/specs/dppt-starter-hunt.md FR-6's milestone per entry, FR-17, QA; #783): Platinum, two boxes on
// Pt-Queue, Piplup under the shipped `Route 201 - Piplup`, then Turtwig under the shipped `Route 201 - Turtwig`, each with
// its fixed card (card.webm, card-2.webm). Pt-Queue1 and Pt-Queue2 hold dppt.pt-briefcase, marked made. Piplup's first
// attempt is rewritten to a Method 1 shiny once it is in the party (forceShiny); it parks on Pt-Queue1, and the Turtwig wave
// starts on Pt-Queue2 while it is still parked. Asserts the park lines, the second wave's line while Waiting, its first
// legality line, and each starter's rows under its own milestone. The teardown deletes the two milestones' PhaseStates
// documents this run made, in the local Mongo.
// Run line: `npx playwright test dppt-starter-queue` (about 7 minutes); compose with -Card "card.webm,card-2.webm".
import { spawn, spawnSync, type ChildProcess } from 'child_process'
import * as fs from 'fs'
import * as path from 'path'
import { expect, test, type Page } from '@playwright/test'
import { emuHawkRunning, runDir, shotAll, step } from './driver'
import {
  assertNoLeftovers, cancelHunt, encountersSince, followEmulator, forceShiny, HUNTING, LEGALITY, PARK_LINE, PARKED, parseLegality, SHIPPED,
  SPECIES, stageDppt, starterCleanup, startStarterHunt, STOPPING, waitHunt
} from './dppt-starter'
import { assertLocalStores, cardWindow, subscribe, teardown } from './milestones'
import { dashboardState } from './rs-wild'
import { backendLog, MINUTE, shutdown, startFrame, type Frame } from './static'

const HANDLE = 'Pt-Queue'
const [Q1, Q2] = [`${HANDLE}1`, `${HANDLE}2`]
const PIPLUP = SHIPPED.Pt.Piplup
const TURTWIG = SHIPPED.Pt.Turtwig
const ENTRY = { game: HANDLE, trainerName: 'Spike', gender: 'Boy' as const, rival: 'Barry' }
const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))

// The second wave's emulator, recorded by its window title (record-window.ps1 -TitleMatch) as q2-emulator.mp4. Set once by
// the test and cleared by stopQ2, on the one test thread.
const Q2_STOP = path.join(runDir, 'stop-q2-recorder')
let q2: ChildProcess | null = null
async function stopQ2(): Promise<void> {
  if (!q2) return
  const proc = q2
  q2 = null
  if (proc.exitCode === null) {
    const exited = new Promise((resolve) => proc.once('exit', resolve))
    fs.writeFileSync(Q2_STOP, '')
    await exited
  }
  step(`q2 emulator recorder stopped (exit ${proc.exitCode})`)
}
const emuHawkTitles = (): string[] => spawnSync('powershell', ['-NoProfile', '-Command',
  'Get-Process EmuHawk -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | ForEach-Object { $_.MainWindowTitle }'],
{ encoding: 'utf8' }).stdout.split(/\r?\n/).filter((t) => t.trim() !== '')

test('dppt-starter-queue: a forced shiny Piplup parks on Pt-Queue1, the Turtwig wave starts on Pt-Queue2 while it waits, each under its own milestone', async () => {
  test.setTimeout(20 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  let stopFollowing = async (): Promise<void> => undefined
  assertLocalStores()
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  try {
    assertNoLeftovers('Pt', [PIPLUP, TURTWIG], [Q1, Q2])
    stageDppt('Pt', HANDLE, 'Pt-Starter.nds', 'dppt.pt-briefcase', 2)
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }
    for (const [i, m] of [PIPLUP, TURTWIG].entries()) {
      expect((await subscribe({ game: 'Pt', phase: m, gameName: HANDLE })).status, `the ${m} card`).toBeLessThan(300)
      pages[`card-${i + 1}`] = await cardWindow(frame.app!, `Pt — ${m} (${HANDLE})`, i === 0 ? 'card.webm' : 'card-2.webm')
    }
    stopFollowing = followEmulator()

    const from = backendLog().length
    const { card, at } = await startStarterHunt(admin, 'Pt', [{ ...ENTRY, starter: 'Piplup', milestone: PIPLUP }, { ...ENTRY, starter: 'Turtwig', milestone: TURTWIG }])
    expect(HUNTING.exec((await waitHunt(HUNTING, 1, MINUTE, from)).line)!.slice(1, 5), 'the first wave').toEqual(['Piplup', '1', HANDLE, Q1])

    // The shiny, before the bot reads at the battle menu.
    const forced = await forceShiny('Pt', SPECIES.Piplup, from, 5 * MINUTE)
    const shiny = parseLegality((await waitHunt(LEGALITY, 1, 3 * MINUTE, from)).line)
    if (shiny.pid === forced.oldPid) throw new Error('the bot read slot 1 before the rewrite landed; rerun')
    expect([shiny.rec, shiny.name, shiny.pid, shiny.shiny], 'the first attempt\'s legality line').toEqual([HANDLE, 'Piplup', forced.newPid, true])
    expect(PARK_LINE.exec((await waitHunt(PARK_LINE, 1, MINUTE, from)).line)!.slice(1, 3), 'the park instruction').toEqual(['Piplup', HANDLE])
    expect(PARKED.exec((await waitHunt(PARKED, 1, MINUTE, from)).line)!.slice(1, 5), 'the park').toEqual(['Piplup', Q1, '0', '1'])
    expect(STOPPING.exec((await waitHunt(STOPPING, 1, MINUTE, from)).line)![1], 'the wave stop').toBe('Piplup')
    await shotAll('01-parked', pages)

    // The second wave, on the next copy, while the first is parked.
    expect(HUNTING.exec((await waitHunt(HUNTING, 2, 2 * MINUTE, from)).line)!.slice(1, 5), 'the second wave').toEqual(['Turtwig', '1', HANDLE, Q2])
    expect((await dashboardState())?.eventState, 'the hunt once the second wave started').toBe('Waiting')
    const deadline = Date.now() + MINUTE
    let title = ''
    while (title === '' && Date.now() < deadline) {
      title = emuHawkTitles().find((t) => t.includes(Q2)) ?? ''
      if (title === '') await sleep(1000)
    }
    if (title === '') {
      step(`warning: no EmuHawk window titled with ${Q2} within 60 s (${JSON.stringify(emuHawkTitles())}); q2-emulator.mp4 not recorded`)
    } else {
      fs.mkdirSync(path.join(runDir, 'q2-shots'), { recursive: true })
      fs.rmSync(Q2_STOP, { force: true })
      q2 = spawn('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', path.join(__dirname, 'record-window.ps1'), '-ProcessName', 'EmuHawk',
        '-TitleMatch', Q2, '-OutFile', path.join(runDir, 'q2-emulator.mp4'), '-StopFile', Q2_STOP, '-ShotDir', path.join(runDir, 'q2-shots')], { stdio: 'ignore' })
      step(`q2 emulator recorder started on "${title}": q2-emulator.mp4`)
    }

    const turtwig = parseLegality((await waitHunt(LEGALITY, 2, 4 * MINUTE, from)).line)
    expect([turtwig.rec, turtwig.name, turtwig.shiny], 'the second wave\'s first legality line').toEqual([HANDLE, 'Turtwig', false])
    await shotAll('02-second-wave', pages)

    await cancelHunt(card)
    await stopQ2()
    // A Cancel leaves a parked emulator open; it is asked to close (CloseMainWindow, as the teardown does) before the shutdown.
    step(`after the Cancel: EmuHawk windows ${JSON.stringify(emuHawkTitles())}`)
    spawnSync('powershell', ['-NoProfile', '-Command', 'Get-Process EmuHawk -ErrorAction SilentlyContinue | ForEach-Object { [void]$_.CloseMainWindow() }'])
    await expect.poll(emuHawkRunning, { message: 'EmuHawk still runs 60 s after it was asked to close', timeout: MINUTE }).toBe(false)
    await stopFollowing()
    await shutdown(frame, admin)

    const rows = encountersSince(at)
    expect(rows.every((r) => r.file === HANDLE), `rows on another file: ${JSON.stringify(rows)}`).toBe(true)
    expect(rows.filter((r) => r.species === SPECIES.Piplup).map((r) => [r.pid, r.shiny, r.milestone]), 'the Piplup row')
      .toEqual([[forced.newPid, true, PIPLUP]])
    const turtwigs = rows.filter((r) => r.species === SPECIES.Turtwig)
    expect(turtwigs.length, 'no Turtwig row').toBeGreaterThan(0)
    expect(turtwigs.every((r) => r.milestone === TURTWIG && !r.shiny), `the Turtwig rows: ${JSON.stringify(turtwigs)}`).toBe(true)
    expect(rows.length, 'rows of another species').toBe(1 + turtwigs.length)
  } finally {
    await stopQ2()
    await stopFollowing()
    await teardown(frame, starterCleanup)
  }
})
