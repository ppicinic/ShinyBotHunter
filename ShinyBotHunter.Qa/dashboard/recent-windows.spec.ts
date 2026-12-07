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
import { runDir, shotAll, step, windowByTitle } from './driver'
import {
  assertLocalStores, cardWindow, clockConfig, launchHgss, stageCopy, startWild as startHgss, subscribe, teardown, WILD, windowInfo
} from './milestones'
import { cancelEventAndBot, installPristine, keepAndRestore, launchRs, startWild as startRs } from './rs-wild'
import { API, MINUTE, startFrame, type Frame } from './static'

const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))
const HGSS = { game: 'HGSS', phase: 'Route 29', handle: 'HG-RW', window: 'QA RW HGSS' } as const
const RS = { game: 'RS', phase: 'Route 101', handle: 'SA-Wild', window: 'QA RW RS' } as const
type GameSet = typeof HGSS | typeof RS
const SUBSCRIPTIONS = path.join(process.env.LOCALAPPDATA!, 'ShinyBotHunter', 'subscriptions.json')
const HGSS_SHOTS = path.join(runDir, 'hgss-shots')
const HGSS_STOP = path.join(runDir, 'stop-hgss-recorder')
const DEFAULT_TITLE = 'Pokemon Dashboard — Recent Encounters'
const titleOf = (set: GameSet): string => `${DEFAULT_TITLE}: ${set.window}`
const NAMED_TITLES = [titleOf(HGSS), titleOf(RS)].sort()
const SAVED_WINDOWS = [{ name: HGSS.window, games: [HGSS.game] }, { name: RS.window, games: [RS.game] }]
const SAVED = 'Recent Encounters windows saved'
// AdminService: the second name is the one the check fails on.
const REFUSED = "Two Recent Encounters windows are named 'qa rw hgss'; names must differ, ignoring case."
// RecentPokemonCard's NATURE_NAMES, by the nature number the row shows as a name.
const NATURES = ['Hardy', 'Lonely', 'Brave', 'Adamant', 'Naughty', 'Bold', 'Docile', 'Relaxed', 'Impish', 'Lax', 'Timid', 'Hasty', 'Serious',
  'Jolly', 'Naive', 'Modest', 'Mild', 'Quiet', 'Bashful', 'Rash', 'Calm', 'Gentle', 'Sassy', 'Careful', 'Quirky']

type Subscriptions = {
  gamePhases: { game: string; phase: string; gameFileName: string | null; followsHunt: boolean }[]
  recentEncounterCount: number
  recentWindows?: unknown[]
}
const readSubscriptions = (): Subscriptions | null => (fs.existsSync(SUBSCRIPTIONS) ? JSON.parse(fs.readFileSync(SUBSCRIPTIONS, 'utf8')) : null)

type Entry = { number: number; pokemon: Record<string, any> }
/** The game set's REST list (the card's GET phaseinfo), newest first. Not milestones.ts phaseInfo, which logs every poll. */
async function latest(set: GameSet): Promise<Entry[]> {
  const route = `phaseinfo/${set.game}/${encodeURIComponent(set.phase)}/${encodeURIComponent(set.handle)}`
  const res = await fetch(`${API}/${route}`)
  if (!res.ok) throw new Error(`GET ${route} -> ${res.status}`)
  return ((await res.json()) as { data: { latestEncounters: Entry[] } }).data.latestEncounters
}

// A row as the card draws it: name, level, nature, shiny value and the six IVs (the running number is not shown).
const signature = (p: Record<string, any>): string =>
  `${p.name} Lv.${p.level} ${NATURES[p.nature]} SV ${p.shinyValue} ${[p.ivHp, p.ivAtk, p.ivDef, p.ivSpAtk, p.ivSpDef, p.ivSpe].join('/')}`

async function shownRows(page: Page): Promise<string[]> {
  return page.evaluate(() => Array.from(document.querySelectorAll('.card-body > div.rounded-lg')).map((row) => {
    const t = (e: Element | null | undefined): string => (e?.textContent ?? '').trim()
    const level = Array.from(row.querySelectorAll('span')).find((s) => t(s).startsWith('Lv.'))
    const ivs = Array.from(row.querySelectorAll('.stat-value')).map(t)
    return `${t(row.querySelector('span.font-semibold'))} ${t(level)} ${t(row.querySelector('span.ml-auto'))} SV ${t(row.querySelector('span.font-bold'))} ${ivs.join('/')}`
  }))
}

/**
 * Polls until the window's rows equal its game sets' REST lists merged by running number, newest first, cut to the recent
 * count, with a row of each set (an encounter can land between the two reads); then logs the rows and checks the header.
 */
async function expectRows(page: Page, sets: GameSet[], what: string): Promise<void> {
  let expected: (Entry & { game: string })[] = []
  await expect.poll(async () => {
    const lists = await Promise.all(sets.map(async (s) => (await latest(s)).map((e) => ({ ...e, game: s.game }))))
    const count = readSubscriptions()!.recentEncounterCount
    const merged = lists.flat().sort((a, b) => b.number - a.number)
    expected = count > 0 ? merged.slice(0, count) : merged
    const want = expected.map((e) => signature(e.pokemon))
    const shown = await shownRows(page)
    if (JSON.stringify(shown) !== JSON.stringify(want)) return `shown ${JSON.stringify(shown)}; expected ${JSON.stringify(want)}`
    const missing = sets.filter((s) => !expected.some((e) => e.game === s.game)).map((s) => s.game)
    return missing.length > 0 ? `no ${missing.join(' or ')} row among the ${expected.length} shown` : 'equal'
  }, { message: `${what}: the rows against the REST lists`, timeout: 5 * MINUTE, intervals: [1000] }).toBe('equal')
  step(`${what}: ${expected.map((e) => `#${e.number} ${e.game} ${signature(e.pokemon)}`).join('; ')}`)
  expect(expected.every((e, i) => i === 0 || expected[i - 1].number > e.number), `${what}: the running numbers are not strictly descending`).toBe(true)
  await expect(page.locator('.card-header-title'), `${what}: the card header`).toHaveText('Recent Encounters')
}

/** The video of a window, saved in the run folder once the window closes; awaited where the window is known closed. */
function keepVideo(page: Page, file: string): Promise<void> {
  const video = page.video()
  expect(video, `no video for ${file}`).not.toBeNull()
  const saving = video!.saveAs(path.join(runDir, file))
  // Handled here so a failure before it is awaited is not an unhandled rejection; the await still sees it.
  saving.catch(() => undefined)
  step(`${file}: saved when its window closes`)
  return saving
}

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

/** The Recent Encounters titles, sorted, of the visible top-level windows Windows has for the process: what OBS matches. */
function recentTitles(pid: number): string[] {
  const out = powershell(`
Add-Type @'
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class W {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  public static List<string> Titles(uint pid) {
    var titles = new List<string>();
    EnumWindows(delegate (IntPtr h, IntPtr l) {
      uint owner; GetWindowThreadProcessId(h, out owner);
      if (owner == pid && IsWindowVisible(h)) { var s = new StringBuilder(512); GetWindowText(h, s, 512); titles.Add(s.ToString()); }
      return true;
    }, IntPtr.Zero);
    return titles;
  }
}
'@
[W]::Titles(${pid}) | ForEach-Object { [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($_)) }`)
  return lines(out).map(decode).filter((t) => t.startsWith(DEFAULT_TITLE)).sort()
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
    const app = frame.app!
    const pid = app.process().pid!
    // The bot pushes a game set's encounters to a counts window's group only, so each set gets one while it hunts.
    for (const set of [HGSS, RS]) {
      expect((await subscribe({ game: set.game, phase: set.phase, gameName: set.handle })).status, `subscribe ${set.game} ${set.phase} for ${set.handle}`).toBe(200)
    }
    const pages: Record<string, Page> = {
      admin,
      hgssCounts: await windowByTitle(app, `HGSS — ${HGSS.phase} (${HGSS.handle})`, MINUTE),
      rsCounts: await windowByTitle(app, `RS — ${RS.phase} (${RS.handle})`, MINUTE),
      // Opened once the dashboard is connected to the bot; its first life is card.webm.
      default: await cardWindow(app, DEFAULT_TITLE)
    }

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

    // RW-1, RW-2: one window with both game sets, newest first by the bot's running number.
    await expect.poll(async () => {
      const [h, r] = await Promise.all([latest(HGSS), latest(RS)])
      return h.length >= 3 && r.length >= 3 ? 'ready' : `HGSS ${h.length}, RS ${r.length} entries`
    }, { message: 'three REST entries per game set', timeout: 10 * MINUTE, intervals: [2000] }).toBe('ready')
    await expectRows(pages.default, [HGSS, RS], 'the default window')
    await expect.poll(() => recentTitles(pid), { message: 'the OS titles with no named window', timeout: 30_000 }).toEqual([DEFAULT_TITLE])
    await shots('02-default-both-sets', pages)

    // RW-3, RW-6, RW-7, RW-8: two named windows, one game set each, replace the default window.
    await admin.getByRole('button', { name: 'Dashboard Config', exact: true }).click()
    const section = admin.getByRole('heading', { name: 'Recent Encounters Windows' }).locator('..')
    const entries = section.getByRole('listitem')
    for (const set of [HGSS, RS]) {
      await section.getByRole('button', { name: 'Add window', exact: true }).click()
      await entries.last().getByLabel('Window name', { exact: true }).fill(set.window)
      await entries.last().getByLabel(set.game, { exact: true }).check()
    }
    const defaultClosed = pages.default.waitForEvent('close', { timeout: MINUTE })
    await section.getByRole('button', { name: 'Save', exact: true }).click()
    await expect(admin.getByText(SAVED, { exact: true }), 'the Save of two named windows').toBeVisible()
    await defaultClosed.catch(() => { throw new Error('the default Recent Encounters window was still open 60 s after the Save of two named windows') })
    delete pages.default
    pages.hgss = await windowByTitle(app, titleOf(HGSS), MINUTE)
    pages.rs = await windowByTitle(app, titleOf(RS), MINUTE)
    const firstVideos = [keepVideo(pages.hgss, 'recent-hgss-1.webm'), keepVideo(pages.rs, 'recent-rs-1.webm')]
    await expect.poll(() => readSubscriptions()?.recentWindows, { message: 'recentWindows in subscriptions.json', timeout: 30_000 }).toEqual(SAVED_WINDOWS)
    await expectRows(pages.hgss, [HGSS], `window ${HGSS.window}`)
    await expectRows(pages.rs, [RS], `window ${RS.window}`)
    await shots('03-named', pages)

    // RW-5: the titles Windows has, which OBS matches; the BrowserWindow's and the page's are kept for the record.
    await expect.poll(() => recentTitles(pid), { message: 'the OS titles with two named windows', timeout: 30_000 }).toEqual(NAMED_TITLES)
    const titles = {
      os: recentTitles(pid),
      windows: await Promise.all([HGSS, RS].map(async (set) => ({
        browserWindow: (await windowInfo(app, titleOf(set))).title, page: await pages[set === HGSS ? 'hgss' : 'rs'].title()
      })))
    }
    fs.writeFileSync(path.join(runDir, 'titles-1.json'), JSON.stringify(titles, null, 2))
    step(`titles: ${JSON.stringify(titles)}`)

    // RW-4 through the dashboard: a name equal to another ignoring case is refused with the bot's sentence; nothing changes.
    const subscriptionsBefore = readSubscriptions()
    await section.getByRole('button', { name: 'Add window', exact: true }).click()
    await entries.nth(2).getByLabel('Window name', { exact: true }).fill('qa rw hgss')
    await entries.nth(2).getByLabel(RS.game, { exact: true }).check()
    await section.getByRole('button', { name: 'Save', exact: true }).click()
    await expect(admin.getByText(REFUSED, { exact: true }), 'the refusal of a name equal to another ignoring case').toBeVisible({ timeout: 30_000 })
    expect(readSubscriptions()?.recentWindows, 'recentWindows after the refused Save').toEqual(SAVED_WINDOWS)
    expect(readSubscriptions()?.gamePhases, 'the subscriptions after the refused Save').toEqual(subscriptionsBefore?.gamePhases)
    expect(recentTitles(pid), 'the OS titles after the refused Save').toEqual(NAMED_TITLES)
    await entries.nth(2).getByRole('button', { name: 'Remove', exact: true }).click()
    await expect(entries, 'the refused draft entry is still there after Remove').toHaveCount(2)
    await shots('04-refused', pages)

    await cancelHgss(hgssCard)
    await cancelEventAndBot(rsCard)
  } finally {
    await stopHgssRecorder()
    // Run by the teardown with the dashboard closed and EmuHawk gone, before the backend is killed.
    const cleanup = async (): Promise<void> => {
      try {
        const saved = readSubscriptions()
        if ((saved?.recentWindows ?? []).length > 0) {
          try {
            const res = await fetch(`${API}/updateRecentEncounterWindows`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '[]' })
            if (!res.ok) throw new Error(`${res.status} ${await res.text()}`)
            step('teardown: the named windows removed through the bot')
          } catch (e) {
            fs.writeFileSync(SUBSCRIPTIONS, JSON.stringify({ ...saved, recentWindows: [] }, null, 2))
            step(`teardown: the bot did not take [] (${(e as Error).message}); recentWindows [] written into subscriptions.json`)
          }
        }
      } finally {
        keepAndRestore(RS.handle)
      }
    }
    try {
      await teardown(frame, cleanup)
    } finally {
      const after = readSubscriptions()
      const same = JSON.stringify(after?.gamePhases ?? []) === JSON.stringify(before?.gamePhases ?? []) && (after?.recentWindows ?? []).length === 0
      step(`subscriptions.json after the teardown ${same ? 'equals' : 'differs from'} the one at start: ${JSON.stringify(after)}`)
    }
  }
})
