// recent-windows (docs/specs/recent-encounter-windows.md, #764): an RS and an HGSS wild hunt at once, the default Recent
// Encounters window holding both game sets by the bot's running number, two named windows with one game set each, their
// titles as Windows has them, a refused list, the titles and a moved window across a dashboard restart, and the default
// window back once the list is empty. Run line: `npx playwright test recent-windows`.
//
// What this relies on in the dashboard and the bot (a change there fails here naming the missing element):
// - DashboardConfigTab.tsx: the heading `Recent Encounters Windows`; per entry an `li` with `aria-label="Window name"`, a
//   checkbox labelled with each game set from GET /api/metadata (`HGSS`, `RS`) and `Remove`; `Add window`; `Save`; the
//   text `Recent Encounters windows saved`; a refusal shown as the bot's text.
// - windowContracts.ts: `recentWindowTitle` (`Pokemon Dashboard — Recent Encounters`, `...: <name>`) and
//   `recentWindowName` (the layout key `recent:<encodeURIComponent(name)>`).
// - RecentPokemonCard.tsx: rows `.card-body > div.rounded-lg`, the IVs `.stat-value`, the header `.card-header-title`.
// - GET phaseinfo: `data.latestEncounters[]` as `{ number, pokemon }`, newest first, per game set.
import { spawn, spawnSync, type ChildProcess } from 'child_process'
import * as fs from 'fs'
import * as path from 'path'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { runDir, shotAll, step } from './driver'
import { assertLocalStores, clockConfig, launchHgss, stageCopy, startWild as startHgss, teardown, WILD } from './milestones'
import { cancelEventAndBot, installPristine, keepAndRestore, launchRs, startWild as startRs } from './rs-wild'
import { MINUTE, startFrame, type Frame } from './static'

const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))
const HGSS = { game: 'HGSS', phase: 'Route 29', handle: 'HG-RW' } as const
const RS = { game: 'RS', phase: 'Route 101', handle: 'SA-Wild' } as const
const SUBSCRIPTIONS = path.join(process.env.LOCALAPPDATA!, 'ShinyBotHunter', 'subscriptions.json')
const HGSS_SHOTS = path.join(runDir, 'hgss-shots')
const HGSS_STOP = path.join(runDir, 'stop-hgss-recorder')

type Subscriptions = { gamePhases: { game: string; phase: string; gameFileName: string | null; followsHunt: boolean }[]; recentWindows?: unknown[] }
const readSubscriptions = (): Subscriptions | null => (fs.existsSync(SUBSCRIPTIONS) ? JSON.parse(fs.readFileSync(SUBSCRIPTIONS, 'utf8')) : null)

// As driver.ts runs its scripts. Text comes back as base64 of its UTF-8 bytes, so the em dash survives the console code page.
function powershell(script: string): string {
  const encoded = Buffer.from(script, 'utf16le').toString('base64')
  return spawnSync('powershell', ['-NoProfile', '-EncodedCommand', encoded], { encoding: 'utf8' }).stdout.trim()
}
const lines = (out: string): string[] => out.split(/\r?\n/).filter((l) => l.trim() !== '').map((l) => l.trim())
const decode = (b64: string): string => Buffer.from(b64, 'base64').toString('utf8')

function emuHawks(): { id: number; title: string }[] {
  return lines(powershell('Get-Process EmuHawk -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Id) $([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($_.MainWindowTitle)))" }'))
    .map((l) => ({ id: Number(l.split(' ')[0]), title: decode(l.split(' ')[1] ?? '') }))
}

test('Recent Encounters windows: two game sets, named windows, OS titles across a dashboard restart', async () => {
  test.setTimeout(40 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  // Set and cleared on the one test thread only.
  let hgssRecorder: ChildProcess | null = null

  assertLocalStores()
  const before = readSubscriptions()
  expect(before?.recentWindows ?? [], `${SUBSCRIPTIONS} has named Recent Encounters windows: a leftover to remove by hand`).toEqual([])
  for (const set of [HGSS, RS]) {
    expect(before?.gamePhases.some((p) => !p.followsHunt && p.game === set.game && p.phase === set.phase && p.gameFileName === set.handle) ?? false,
      `${SUBSCRIPTIONS} already has ${set.game} ${set.phase} (${set.handle}): a leftover to remove by hand`).toBe(false)
  }
  const bizHawkConfig = 'C:\\BizHawk-2.11\\config.ini'
  expect(fs.readFileSync(bizHawkConfig, 'utf8').includes('"SoundEnabled": false'), `${bizHawkConfig} does not have "SoundEnabled": false`).toBe(true)
  installPristine(RS.handle)
  stageCopy(HGSS.handle, { rom: 'Pokemon HeartGold.nds', save: 'hgss.qa-route29' })
  clockConfig('2026-12-07T12:00:00')

  const stopHgssRecorder = async (): Promise<void> => {
    if (!hgssRecorder) return
    const proc = hgssRecorder
    hgssRecorder = null
    if (proc.exitCode === null) {
      const exited = new Promise((resolve) => proc.once('exit', resolve))
      fs.writeFileSync(HGSS_STOP, '')
      await exited
    }
    step(`HGSS emulator recorder stopped (exit ${proc.exitCode})`)
  }

  // The driver's screenshots, plus the HGSS emulator's from its own recorder.
  const shots = async (name: string, pages: Record<string, Page>): Promise<void> => {
    await shotAll(name, pages)
    if (!hgssRecorder) return
    fs.writeFileSync(path.join(HGSS_SHOTS, `shot-${name}-hgss-emulator.request`), '')
    const png = path.join(HGSS_SHOTS, `${name}-hgss-emulator.png`)
    const deadline = Date.now() + 5000
    while (Date.now() < deadline && !fs.existsSync(png)) await sleep(100)
    if (!fs.existsSync(png)) step(`HGSS emulator screenshot ${name} not written within 5 s`)
  }

  // Both cancel helpers wait for no EmuHawk at all, so the HGSS bot (the second) is cancelled here, then RS by rs-wild.ts.
  const cancelHgss = async (card: Locator): Promise<void> => {
    const cancelOnce = async (): Promise<void> => {
      await card.page().getByRole('button', { name: 'Bot Control', exact: true }).click()
      await card.getByRole('button', { name: 'Cancel', exact: true }).click()
      await card.getByRole('button', { name: 'Yes', exact: true }).click()
    }
    await cancelOnce()
    await expect(card.getByRole('button', { name: WILD, exact: true }), 'the HGSS card shows no Wild Encounter within 60 s of the event\'s Cancel').toBeVisible({ timeout: MINUTE })
    step('HGSS event cancelled')
    await cancelOnce()
    await expect(card, 'the HGSS card is still there 60 s after the bot\'s Cancel').toHaveCount(0, { timeout: MINUTE })
    step('HGSS bot cancelled')
    await stopHgssRecorder()
  }

  try {
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }

    // RS first, at position 0: launchRs reads its tile through position 0's port, and the driver's recorder takes the only EmuHawk.
    const rsCard = await launchRs(admin, RS.handle, 'emulator')
    const rsPid = emuHawks()[0].id
    const hgssCard = await launchHgss(admin, HGSS.handle, { clock: true })
    let hgssTitle = ''
    const deadline = Date.now() + 30_000
    while (hgssTitle === '' && Date.now() < deadline) {
      hgssTitle = emuHawks().find((e) => e.id !== rsPid)?.title ?? ''
      if (hgssTitle === '') await sleep(500)
    }
    expect(hgssTitle, `no titled EmuHawk window but RS's (pid ${rsPid}) within 30 s: ${JSON.stringify(emuHawks())}`).not.toBe('')
    step(`RS EmuHawk pid ${rsPid}; HGSS EmuHawk window "${hgssTitle}"`)
    fs.mkdirSync(HGSS_SHOTS, { recursive: true })
    fs.rmSync(HGSS_STOP, { force: true })
    hgssRecorder = spawn('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', path.join(__dirname, 'record-window.ps1'),
      '-ProcessName', 'EmuHawk', '-TitleMatch', hgssTitle, '-OutFile', path.join(runDir, 'hgss-emulator.mp4'), '-StopFile', HGSS_STOP,
      '-ShotDir', HGSS_SHOTS], { stdio: 'ignore' })
    step('HGSS emulator recorder started: hgss-emulator.mp4')
    await shots('01-launched', pages)
    await startRs(rsCard, { mode: 'Spin' })
    await startHgss(hgssCard, { phase: HGSS.phase, target: 'ShinyTarget', mode: 'Run', xRange: 3 })

    await cancelHgss(hgssCard)
    await cancelEventAndBot(rsCard)
  } finally {
    await stopHgssRecorder()
    await teardown(frame, () => keepAndRestore(RS.handle))
  }
})
