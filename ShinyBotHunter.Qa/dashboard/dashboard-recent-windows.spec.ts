// dashboard-recent-windows (docs/specs/recent-encounter-windows.md, #764): an RS and an HGSS wild hunt at once, the default Recent
// Encounters window holding both game sets by the bot's running number, two named windows with one game set each, their
// titles as Windows has them, a refused list, the titles and a moved window across a dashboard restart, and the default
// window back once the list is empty. Run line: `npx playwright test dashboard-recent-windows`.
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
import { expect, test, type ElectronApplication, type Locator, type Page } from '@playwright/test'
import { dropStaged, launchDashboard, recordStaged, rest, runDir, shotAll, sleep, step, stopBackend, windowByTitle } from './driver'
import {
  assertLocalStores, cardWindow, clockConfig, launchHgss, stageCopy, startWild as startHgss, subscribe, teardown, WILD, windowInfo
} from './milestones'
import { cancelEventAndBot, installPristine, keepAndRestore, launchRs, startWild as startRs } from './rs-wild'
import { MINUTE, startFrame, type Frame } from './static'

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
const RECENT_LINE = ['named', 'subscriptions.json', 'recentWindows back to []']
const layoutLine = ({ file, before }: { file: string; before: Buffer | null }): string[] =>
  ['named', 'window-layout.json', before ? `${file} back from ${path.join(runDir, 'window-layout.before.json')}` : `${file}, absent before the run`]
const readSubscriptions = (): Subscriptions | null => (fs.existsSync(SUBSCRIPTIONS) ? JSON.parse(fs.readFileSync(SUBSCRIPTIONS, 'utf8')) : null)

type Row = { name: string; level: number; nature: number; shinyValue: number; ivHp: number; ivAtk: number; ivDef: number; ivSpAtk: number; ivSpDef: number; ivSpe: number }
type Entry = { number: number; pokemon: Row }
/** The game set's REST list (the card's GET phaseinfo), newest first. */
async function latest(set: GameSet): Promise<Entry[]> {
  const route = `phaseinfo/${set.game}/${encodeURIComponent(set.phase)}/${encodeURIComponent(set.handle)}`
  const res = await rest('GET', route)
  if (res.status !== 200) throw new Error(`GET ${route} -> ${res.status}`)
  return (res.json as { data: { latestEncounters: Entry[] } }).data.latestEncounters
}

// A row as the card draws it: name, level, nature, shiny value and the six IVs (the running number is not shown).
const signature = (p: Row): string =>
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

type Bounds = { x: number; y: number; width: number; height: number }
const sameBounds = (a: Bounds | null | undefined, b: Bounds): boolean => !!a && a.x === b.x && a.y === b.y && a.width === b.width && a.height === b.height
/** The BrowserWindow's bounds, read in Electron's main; not windowInfo, which logs every poll. */
async function boundsOf(app: ElectronApplication, title: string): Promise<Bounds> {
  return app.evaluate(({ BrowserWindow }, t) => {
    const win = BrowserWindow.getAllWindows().find((w: { getTitle(): string }) => w.getTitle() === t)
    if (!win) throw new Error(`no window titled "${t}"`)
    return win.getBounds()
  }, title)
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
  // The dashboard's window-layout.json (the real user data folder) and its bytes before the run, put back by the cleanup.
  let layout: { file: string; before: Buffer | null } | null = null

  assertLocalStores()
  const before = readSubscriptions()
  expect(before?.recentWindows ?? [], `${SUBSCRIPTIONS} has named Recent Encounters windows: a leftover to remove by hand`).toEqual([])
  for (const set of [HGSS, RS]) {
    expect(before?.gamePhases.some((p) => !p.followsHunt && p.game === set.game && p.phase === set.phase && p.gameFileName === set.handle) ?? false,
      `${SUBSCRIPTIONS} already has ${set.game} ${set.phase} (${set.handle}): a leftover to remove by hand`).toBe(false)
  }
  const bizHawkConfig = 'C:\\BizHawk-2.11\\config.ini'
  expect(fs.readFileSync(bizHawkConfig, 'utf8').includes('"SoundEnabled": false'), `${bizHawkConfig} does not have "SoundEnabled": false`).toBe(true)
  // Before the try: it refuses while any EmuHawk runs, so the teardown never closes an emulator this run did not start.
  installPristine(RS.handle)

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
    stageCopy(HGSS.handle, { rom: 'Pokemon HeartGold.nds', save: 'hgss.qa-route29' })
    clockConfig('2026-12-07T12:00:00')
    const admin = await startFrame(frame)
    const app = frame.app!
    const pid = await app.evaluate(() => process.pid)
    const layoutFile = path.join(await app.evaluate(({ app: electron }) => electron.getPath('userData')), 'window-layout.json')
    layout = { file: layoutFile, before: fs.existsSync(layoutFile) ? fs.readFileSync(layoutFile) : null }
    if (layout.before) fs.writeFileSync(path.join(runDir, 'window-layout.before.json'), layout.before)
    step(`${layoutFile} ${layout.before ? 'kept as window-layout.before.json' : 'absent'} before anything moves`)
    recordStaged(...layoutLine(layout))
    recordStaged(...RECENT_LINE)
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
    const hgssPos = (await hgssCard.getAttribute('data-testid'))!.replace('emulator-card-', '')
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
    await expect.poll(async () => await admin.getByText(SAVED, { exact: true }).isVisible()
      ? 'saved' : `the bot answered ${JSON.stringify(await admin.locator('.text-red-400').allInnerTexts())}`, { message: 'the Save of two named windows' }).toBe('saved')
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

    // RW-9: move the RS window; the move is saved after two 500 ms debounces, so the saved state is waited for.
    const rsKey = `recent:${encodeURIComponent(RS.window)}`
    const unmoved = await boundsOf(app, titleOf(RS))
    await app.evaluate(({ BrowserWindow, screen }, t) => {
      const win = BrowserWindow.getAllWindows().find((w: { getTitle(): string }) => w.getTitle() === t)
      if (!win) throw new Error(`no window titled "${t}"`)
      const area = screen.getPrimaryDisplay().workArea
      const b = win.getBounds()
      const d = b.x === area.x + 120 && b.y === area.y + 90 ? 200 : 0
      win.setPosition(area.x + 120 + d, area.y + 90 + d)
    }, titleOf(RS))
    let moved = unmoved
    await expect.poll(async () => {
      moved = await boundsOf(app, titleOf(RS))
      const saved: Bounds | null = fs.existsSync(layoutFile) ? (JSON.parse(fs.readFileSync(layoutFile, 'utf8')).windows?.[rsKey] ?? null) : null
      if (sameBounds(moved, unmoved)) return `the window has not moved from ${JSON.stringify(unmoved)}`
      return sameBounds(saved, moved) ? 'saved' : `bounds ${JSON.stringify(moved)}, ${rsKey} saved as ${JSON.stringify(saved)}`
    }, { message: `the moved ${RS.window} window in window-layout.json`, timeout: 30_000, intervals: [500] }).toBe('saved')
    step(`${RS.window} moved from ${JSON.stringify(unmoved)} to ${JSON.stringify(moved)}, saved`)

    // RW-5, RW-9 across a restart: the dashboard closes while both bots hunt, then starts again.
    const highest = async (): Promise<number> => Math.max(0, ...(await Promise.all([latest(HGSS), latest(RS)])).flat().map((e) => e.number))
    const beforeClose = await highest()
    const adminVideo = admin.video()
    expect(adminVideo, 'no video for the Admin window').not.toBeNull()
    await app.close()
    frame.app = null
    await adminVideo!.saveAs(path.join(runDir, 'admin.webm'))
    await Promise.all(firstVideos)
    step(`dashboard closed; admin.webm, recent-hgss-1.webm and recent-rs-1.webm saved; highest running number ${beforeClose}`)
    const state = (await rest('GET', 'bot/getDashboardState')).json as Record<string, { eventState: string }>
    for (const pos of ['0', hgssPos]) {
      expect(['None', 'Waiting', 'no bot'], `the bot at position ${pos} while the dashboard is closed: ${JSON.stringify(state)}`)
        .not.toContain(state[pos]?.eventState ?? 'no bot')
    }

    frame.app = await launchDashboard(path.join(runDir, 'videos-2'))
    const app2 = frame.app
    const pid2 = await app2.evaluate(() => process.pid)
    const admin2 = await windowByTitle(app2, 'Pokemon Dashboard — Admin', MINUTE)
    const pages2: Record<string, Page> = {
      admin: admin2, hgss: await windowByTitle(app2, titleOf(HGSS), MINUTE), rs: await windowByTitle(app2, titleOf(RS), MINUTE)
    }
    const secondVideos = [keepVideo(pages2.hgss, 'recent-hgss-2.webm'), keepVideo(pages2.rs, 'recent-rs-2.webm')]
    await expect.poll(() => recentTitles(pid2), { message: 'the OS titles after the restart (the default window not back)', timeout: 30_000 }).toEqual(titles.os)
    const titles2 = { pid: pid2, pidBefore: pid, os: recentTitles(pid2) }
    fs.writeFileSync(path.join(runDir, 'titles-2.json'), JSON.stringify(titles2, null, 2))
    step(`titles after the restart: ${JSON.stringify(titles2)}`)
    const back = await boundsOf(app2, titleOf(RS))
    expect(sameBounds(back, moved), `${RS.window} after the restart at ${JSON.stringify(back)}, saved at ${JSON.stringify(moved)}`).toBe(true)
    await expect.poll(async () => {
      const now = await highest()
      return now > beforeClose ? 'higher' : `highest running number ${now}, ${beforeClose} before the close`
    }, { message: 'the bots recorded while the dashboard was closed', timeout: 5 * MINUTE, intervals: [2000] }).toBe('higher')
    await expectRows(pages2.hgss, [HGSS], `window ${HGSS.window} after the restart`)
    await expectRows(pages2.rs, [RS], `window ${RS.window} after the restart`)
    await shots('05-after-restart', pages2)

    // RW-8 the other way: both entries removed, the default window opens again.
    await admin2.getByRole('button', { name: 'Dashboard Config', exact: true }).click()
    const section2 = admin2.getByRole('heading', { name: 'Recent Encounters Windows' }).locator('..')
    const entries2 = section2.getByRole('listitem')
    await expect(entries2, 'the named windows in the new Admin\'s Dashboard Config').toHaveCount(2)
    for (let i = 0; i < 2; i++) await entries2.first().getByRole('button', { name: 'Remove', exact: true }).click()
    await expect(entries2, 'entries left after two Removes').toHaveCount(0)
    await section2.getByRole('button', { name: 'Save', exact: true }).click()
    await expect(admin2.getByText(SAVED, { exact: true }), 'the Save of an empty list').toBeVisible()
    const default2 = await windowByTitle(app2, DEFAULT_TITLE, MINUTE)
    const defaultVideo = keepVideo(default2, 'recent-default-2.webm')
    await expect.poll(() => recentTitles(pid2), { message: 'the OS titles with the list empty', timeout: 30_000 }).toEqual([DEFAULT_TITLE])
    await expect.poll(() => readSubscriptions()?.recentWindows, { message: 'recentWindows in subscriptions.json', timeout: 30_000 }).toEqual([])
    await shots('06-default-back', { admin: admin2, default: default2 })

    await cancelHgss(admin2.getByTestId(`emulator-card-${hgssPos}`))
    await cancelEventAndBot(admin2.getByTestId('emulator-card-0'))
    const admin2Video = admin2.video()
    expect(admin2Video, 'no video for the second Admin window').not.toBeNull()
    await app2.close()
    frame.app = null
    await admin2Video!.saveAs(path.join(runDir, 'admin-2.webm'))
    await Promise.all([...secondVideos, defaultVideo])
    step('admin-2.webm, recent-hgss-2.webm, recent-rs-2.webm and recent-default-2.webm saved')
    const exitCode = await stopBackend(frame.backend!)
    expect(exitCode, 'backend did not exit within 60 s of "end"').not.toBeNull()
    frame.backend = null
    step(`backend exited with ${exitCode}`)
  } finally {
    await stopHgssRecorder()
    // Run by the teardown with the dashboard closed and EmuHawk gone, before the backend is killed.
    const cleanup = async (): Promise<void> => {
      try {
        const saved = readSubscriptions()
        if ((saved?.recentWindows ?? []).length > 0) {
          try {
            const res = await rest('POST', 'updateRecentEncounterWindows', [])
            if (res.status !== 200) throw new Error(`${res.status} ${res.text}`)
            step('teardown: the named windows removed through the bot')
          } catch (e) {
            fs.writeFileSync(SUBSCRIPTIONS, JSON.stringify({ ...saved, recentWindows: [] }, null, 2))
            step(`teardown: the bot did not take [] (${(e as Error).message}); recentWindows [] written into subscriptions.json`)
          }
        }
        dropStaged(...RECENT_LINE)
      } finally {
        try {
          keepAndRestore(RS.handle)
        } finally {
          // After the last dashboard has closed: its before-quit writes the layout once more.
          if (!layout) step('window-layout.json not read at start, so not restored')
          else if (layout.before) fs.writeFileSync(layout.file, layout.before)
          else fs.rmSync(layout.file, { force: true })
          if (layout) {
            dropStaged(...layoutLine(layout))
            step(`${layout.file} ${layout.before ? 'restored byte for byte' : 'deleted, as it was absent at start'}`)
          }
        }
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
