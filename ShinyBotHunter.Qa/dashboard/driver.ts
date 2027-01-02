import { spawn, spawnSync, type ChildProcess } from 'child_process'
import { createHash } from 'crypto'
import * as fs from 'fs'
import * as path from 'path'
import { _electron, expect, type ElectronApplication, type Page } from '@playwright/test'
import { localStoreHosts, localStores } from './local-stores'

export const repoDir = path.resolve(__dirname, '..', '..')
export const dashboardDir = path.join(repoDir, 'PokemonDashboard')

const stamp = new Date().toISOString().replace(/[-:]/g, '').replace('T', '-').slice(0, 15)
export const runDir = path.join(__dirname, 'qa-runs', `${stamp}-hgss-route33-dashboard`)
fs.mkdirSync(runDir, { recursive: true })

export function step(message: string): void {
  const line = `${new Date().toISOString()} ${message}`
  console.log(line)
  fs.appendFileSync(path.join(runDir, 'steps.log'), line + '\n')
}

export const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))
export function settle(ms: number, reason: string): Promise<void> {
  step(`fixed wait ${ms / 1000} s: ${reason}`)
  return sleep(ms)
}
export const sha256 = (file: string): string => createHash('sha256').update(fs.readFileSync(file)).digest('hex')

const STAGED = path.join(__dirname, 'qa-runs', 'qa-staged.txt')
export function recordStaged(...fields: string[]): void {
  fs.appendFileSync(STAGED, fields.join('\t') + '\r\n')
}
export function dropStaged(...fields: string[]): void {
  if (!fs.existsSync(STAGED)) return
  const lines = fs.readFileSync(STAGED, 'utf8').replace(/^\uFEFF/, '').split(/\r?\n/).filter((l) => l !== '')
  const at = lines.indexOf(fields.join('\t'))
  if (at === -1) return
  lines.splice(at, 1)
  if (lines.length === 0) fs.rmSync(STAGED)
  else fs.writeFileSync(STAGED, lines.map((l) => l + '\r\n').join(''))
}

const API = 'http://localhost:5000/api'

export async function startBackend(): Promise<ChildProcess> {
  localStoreHosts()
  if (await fetch(`${API}/getAllGames`, { signal: AbortSignal.timeout(5000) }).then(() => true, () => false)) {
    throw new Error('a backend this run did not start is answering on localhost:5000; close it first')
  }
  const log = fs.openSync(path.join(runDir, 'backend.log'), 'w')
  const proc = spawn('dotnet', ['run', '-c', 'Debug'], { cwd: path.join(repoDir, 'ShinyBotHunter'), stdio: ['pipe', log, log] })
  const deadline = Date.now() + 4 * 60 * 1000
  while (Date.now() < deadline) {
    if (proc.exitCode !== null) throw new Error(`backend exited with ${proc.exitCode}; see backend.log`)
    try {
      if (backendLines(/Now listening on: \S+:5000$/).length > 0 && (await fetch(`${API}/getAllGames`)).ok) {
        const procs = processes()
        const dotnet = procs.find((p) => p.pid === proc.pid)!
        backends.push(...procs.filter((p) => p === dotnet || (p.parent === dotnet.pid && p.created >= dotnet.created)))
        return proc
      }
    } catch {
      // not listening yet
    }
    await sleep(2000)
  }
  throw new Error('backend did not answer on localhost:5000 within 4 minutes')
}

/** Writes "end" to the backend's stdin; resolves with its exit code, or null if it is still running after 60 s. */
export function stopBackend(proc: ChildProcess): Promise<number | null> {
  return new Promise((resolve) => {
    const timer = setTimeout(() => resolve(null), 60_000)
    proc.once('exit', (code) => {
      clearTimeout(timer)
      resolve(code)
    })
    proc.stdin!.write('end\n')
  })
}

export interface BackendEntry { LogLevel: string; Category: string; Message: string; Exception?: string }
const entryThenText = (line: string): (string | BackendEntry)[] => {
  for (let end = line.lastIndexOf('}'); end > 0; end = line.lastIndexOf('}', end - 1)) {
    try {
      const entry = JSON.parse(line.slice(0, end + 1)) as BackendEntry
      return end + 1 < line.length ? [entry, line.slice(end + 1)] : [entry]
    } catch {
      continue
    }
  }
  return [line]
}
const backendRead = (): (string | BackendEntry)[] =>
  fs.readFileSync(path.join(runDir, 'backend.log'), 'utf8').split(/\r?\n/).slice(0, -1)
    .flatMap((line) => (line.startsWith('{"') ? entryThenText(line) : [line]))
export const backendEntries = (): BackendEntry[] => backendRead().filter((e): e is BackendEntry => typeof e !== 'string')
export const backendLog = (): string[] =>
  backendRead().flatMap((e) => (typeof e === 'string' ? [e] : (e.Exception === undefined ? e.Message : `${e.Message}\n${e.Exception}`).split(/\r?\n/)))
export const backendLines = (pattern: RegExp, from = 0): string[] => backendLog().slice(from).filter((l) => pattern.test(l))

export async function waitForLine(
  pattern: RegExp, count: number, timeoutMs: number,
  { criterion, failOn, quote }: { criterion?: string; failOn: (log: string[]) => void | Promise<void>; quote?: RegExp }
): Promise<string> {
  const deadline = Date.now() + timeoutMs
  while (true) {
    const log = backendLog()
    const found = log.filter((l) => pattern.test(l))
    if (found.length >= count) {
      step(`logged: ${found[count - 1].trim()}`)
      return found[count - 1]
    }
    await failOn(log)
    if (Date.now() > deadline) {
      const last = (quote ? log.filter((l) => quote.test(l)) : log).slice(-10).join('\n')
      throw new Error(`${criterion ? `${criterion}: ` : ''}${found.length} of ${count} lines matching ${pattern} within ${timeoutMs / 1000} s; last lines:\n${last}`)
    }
    await sleep(250)
  }
}

export type PartySlot = { slot: number; name: string; level: number; hp: number; maxHp: number; isShiny: boolean }
export async function readParty(): Promise<PartySlot[]> {
  const res = await fetch(`${API}/bot/getParty/0`)
  return res.ok ? ((await res.json()) as PartySlot[]) : []
}

export type Json = ReturnType<typeof JSON.parse>
export type Res = { status: number; text: string; json: Json }
// Not locked: specs run on one worker, one test at a time.
let storesLocal = false
let suspendedEmuHawk: number | null = null
const backends: Proc[] = []
export async function rest(method: string, route: string, body?: unknown): Promise<Res> {
  if (method !== 'GET' && !storesLocal) {
    localStoreHosts()
    storesLocal = true
  }
  const res = await fetch(`${API}/${route}`, {
    method, headers: body === undefined ? undefined : { 'Content-Type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body)
  })
  const text = await res.text()
  let json: Json
  try {
    json = JSON.parse(text)
  } catch {
    json = null
  }
  step(`${method} ${route} -> ${res.status}${text ? ` ${text.slice(0, 300)}` : ''}`)
  return { status: res.status, text, json }
}

export const dashboardState = async (): Promise<Json> => (await (await fetch(`${API}/bot/getDashboardState`)).json())['0']

// Not locked: specs run on one worker, one test at a time.
let settingsRead: ReturnType<typeof settings> | null = null
export function settings(): { pg: NodeJS.ProcessEnv; discordToken: string; channel: string; mongoUri: string } {
  if (settingsRead) return settingsRead
  const stores = localStores()
  const { host, port, database, user, password } = stores.pg
  settingsRead = {
    pg: {
      ...Object.fromEntries(Object.entries(process.env).filter(([key]) => !/^PG/i.test(key))),
      PGTZ: 'UTC', PGHOST: host, PGPORT: port ?? '5432', PGDATABASE: database, PGUSER: user, PGPASSWORD: password
    },
    discordToken: stores.value('ApplicationSettings', 'DiscordToken'),
    channel: stores.value('ApplicationSettings', 'ShinyLogChannel'),
    mongoUri: stores.mongoUri
  }
  return settingsRead
}

const PSQL_PATHS = ['C:\\Tools\\pgsql\\bin\\psql.exe', 'C:\\Program Files\\PostgreSQL\\17\\bin\\psql.exe']
export function psql(env: NodeJS.ProcessEnv, sql: string): string[] {
  const exe = PSQL_PATHS.find((p) => fs.existsSync(p))
  if (!exe) throw new Error(`no psql at ${PSQL_PATHS.join(' or ')}`)
  const res = spawnSync(exe, ['-X', '-At', '-F', '|', '-c', sql], { env, encoding: 'utf8' })
  if (res.status !== 0) throw new Error(`psql exited with ${res.status}: ${res.stderr}`)
  return res.stdout.split(/\r?\n/).filter((l) => l !== '')
}

const MONGOSH = path.join(process.env.LOCALAPPDATA!, 'Programs', 'mongosh', 'mongosh.exe')
export function mongo(script: string): Json {
  const { mongoUri } = settings()
  const env = Object.fromEntries(Object.entries(process.env).filter(([key]) => !/^MONGO/i.test(key)))
  const res = spawnSync(MONGOSH, [mongoUri, '--norc', '--quiet', '--eval', `print(EJSON.stringify(${script}))`], { encoding: 'utf8', env })
  if (res.status !== 0) throw new Error(`mongosh exited with ${res.status}: ${res.stderr}`)
  return JSON.parse(res.stdout.trim().split(/\r?\n/).at(-1)!)
}

export async function discordGet(route: string): Promise<Json> {
  const res = await fetch(`https://discord.com/api/v10/${route}`, { headers: { Authorization: `Bot ${settings().discordToken}` } })
  if (!res.ok) throw new Error(`Discord GET ${route.split('?')[0]}: HTTP ${res.status}`)
  return res.json()
}

export function launchQuietly(
  dashboard: string, userData: string, log: string, recordVideo?: { dir: string; size: { width: number; height: number } }
): Promise<ElectronApplication> {
  const env: Record<string, string> = { ...(process.env as Record<string, string>), NODE_ENV: 'development' }
  delete env.ELECTRON_RENDERER_URL
  const emulatorX = localStores().value('ApplicationSettings', 'WidthOffset:DS')
  // Launched by folder so app.getAppPath() is PokemonDashboard/, where the dev config is read from;
  // Electron then runs out/main/index.js through package.json "main".
  return _electron.launch({
    executablePath: path.join(dashboard, 'node_modules', 'electron', 'dist', 'electron.exe'),
    args: ['-r', path.join(__dirname, 'quiet-windows.js'), dashboard, `--user-data-dir=${userData}`, `--qa-emulator-x=${emulatorX}`, `--qa-steps-log=${log}`],
    cwd: dashboard,
    env,
    recordVideo
  })
}

const OWNER_LAYOUT = path.join(process.env.APPDATA!, 'pokemon-dashboard', 'window-layout.json')
export function launchDashboard(videoDir: string): Promise<ElectronApplication> {
  const userData = path.join(runDir, 'userdata')
  if (!fs.existsSync(userData)) {
    fs.mkdirSync(userData)
    if (fs.existsSync(OWNER_LAYOUT)) fs.copyFileSync(OWNER_LAYOUT, path.join(userData, 'window-layout.json'))
  }
  return launchQuietly(dashboardDir, userData, path.join(runDir, 'steps.log'), { dir: videoDir, size: { width: 820, height: 900 } })
}

export async function windowByTitle(app: ElectronApplication, title: string, timeoutMs: number): Promise<Page> {
  const deadline = Date.now() + timeoutMs
  while (Date.now() < deadline) {
    for (const page of app.windows()) {
      if ((await page.title()) === title) return page
    }
    await sleep(500)
  }
  throw new Error(`no window titled "${title}" within ${timeoutMs / 1000} s`)
}

export const SUBSCRIPTIONS = path.join(process.env.LOCALAPPDATA!, 'ShinyBotHunter', 'subscriptions.json')
export async function shownSubscriptions(admin: Page): Promise<string[]> {
  const saved = fs.existsSync(SUBSCRIPTIONS) ? (JSON.parse(fs.readFileSync(SUBSCRIPTIONS, 'utf8')) as { gamePhases: unknown[] }).gamePhases.length : 0
  const rows = admin.getByRole('heading', { name: 'Active Subscriptions' }).locator('..').locator('li')
  await expect(rows, `Active Subscriptions rows, against the ${saved} in ${SUBSCRIPTIONS}`).toHaveCount(saved, { timeout: 30_000 })
  return rows.allTextContents()
}

/** A screenshot of every dashboard window, plus the emulator while the recorder runs. */
export async function shotAll(name: string, pages: Record<string, Page>): Promise<void> {
  for (const [window, page] of Object.entries(pages)) {
    await page.screenshot({ path: path.join(runDir, `${name}-${window}.png`) })
  }
  await shotEmulator(`${name}-emulator`)
  step(`screenshots ${name}`)
}

// --- emulator over ApiHawk (position 0 listens on 20000 for commands and 20001 for memory) ---------

export async function apiHawk(body: Buffer<ArrayBuffer>): Promise<Buffer> {
  const res = await fetch('http://127.0.0.1:20001/', { method: 'POST', body })
  return Buffer.from(await res.arrayBuffer())
}

export async function readMemory(addr: number, length: number): Promise<Buffer> {
  const body = Buffer.alloc(9)
  body.writeUInt8(1, 0)
  body.writeUInt32LE(addr, 1)
  body.writeUInt32LE(length, 5)
  return apiHawk(body)
}

/** One byte through ApiHawk cmd 0x02; ApiHawk acknowledges with 0x01 once the frame thread has written it. */
export async function writeU8(addr: number, value: number): Promise<void> {
  const body = Buffer.alloc(9)
  body.writeUInt8(2, 0)
  body.writeUInt32LE(addr, 1)
  body.writeUInt32LE(value & 0xff, 5)
  const ack = await apiHawk(body)
  if (ack.length !== 1 || ack[0] !== 1) throw new Error(`write of ${value} at ${addr.toString(16)} not acknowledged: ${ack.toString('hex')}`)
}

export async function readU16(addr: number): Promise<number> {
  return (await readMemory(addr, 2)).readUInt16LE(0)
}

export async function readU32(addr: number): Promise<number> {
  return (await readMemory(addr, 4)).readUInt32LE(0)
}

export function toS16(v: number): number {
  return ((Math.floor(v / 65536) + 32768) % 65536) - 32768
}

export async function runMacro(macro: string): Promise<void> {
  await fetch('http://127.0.0.1:20000/command', { method: 'POST', body: 'macro_string_' + macro })
  const deadline = Date.now() + 30_000
  while (Date.now() < deadline) {
    const res = await fetch('http://127.0.0.1:20000/wait-macro', { method: 'POST', body: '' })
    if ((await res.text()).trim() === 'done') return
  }
  throw new Error(`macro ${macro} did not finish within 30 s`)
}

/** Clears the macro, as the bot's ClearMacro does: lets go of anything it still holds (a navigator segment's B). */
export async function clearMacro(): Promise<void> {
  await fetch('http://127.0.0.1:20000/command', { method: 'POST', body: 'macro_clear' })
}

// --- Windows: hotkey, recorder, processes ----------------------------------------------------------

function powershell(script: string): string {
  const encoded = Buffer.from(script, 'utf16le').toString('base64')
  return spawnSync('powershell', ['-NoProfile', '-EncodedCommand', encoded], { encoding: 'utf8' }).stdout.trim()
}

/**
 * Focuses EmuHawk (process `pid` when given) and, only when it then holds the foreground, sends Ctrl+Shift+F12 (Toggle All Cheats in the QA install).
 * `sent` is false when another window kept the foreground; `foreground` names that window's process and title.
 */
export function sendCheatHotkey(pid?: number): { sent: boolean; foreground: string } {
  const out = powershell(`
Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public static class K {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
}
'@
$h = (Get-Process ${pid === undefined ? 'EmuHawk' : `-Id ${pid}`} | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1).MainWindowHandle
[void][K]::SetForegroundWindow($h); Start-Sleep -Milliseconds 300
$fg = [K]::GetForegroundWindow()
if ($fg -ne $h) {
  $fgPid = [uint32]0; [void][K]::GetWindowThreadProcessId($fg, [ref]$fgPid)
  $title = New-Object System.Text.StringBuilder 256; [void][K]::GetWindowText($fg, $title, 256)
  "not sent, foreground=$((Get-Process -Id $fgPid).ProcessName) ""$title"""
  exit
}
foreach ($vk in 0x11,0x10,0x7B) { [K]::keybd_event([byte]$vk, [byte][K]::MapVirtualKey($vk,0), 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 30 }
Start-Sleep -Milliseconds 120
foreach ($vk in 0x7B,0x10,0x11) { [K]::keybd_event([byte]$vk, [byte][K]::MapVirtualKey($vk,0), 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 30 }
"sent, foreground=EmuHawk"`)
  step(`hotkey: ${out}`)
  return { sent: out.startsWith('sent,'), foreground: out.replace(/^(not )?sent, foreground=/, '') }
}

const DISTINCT_KEY = { F24: 113, LeftShift: 116, RightShift: 117, LeftCtrl: 118, RightCtrl: 119, LeftAlt: 120, RightAlt: 121 }
const PRESSED = 0x80000000

export async function sendCheatKeyByPipe(what: string): Promise<void> {
  const { own } = ownEmulators('EmuHawk.exe')
  if (own.length !== 1) throw new Error(`this run started ${own.length} EmuHawks, not one; no key sent to ${what}`)
  const name = `\\\\.\\pipe\\bizhawk-pid-${own[0].pid}-IPCKeyInput`
  let pipe: number
  try {
    pipe = fs.openSync(name, fs.constants.O_WRONLY)
  } catch (e) {
    throw new Error(`the key pipe of EmuHawk ${own[0].pid} (${name}) did not open; no key sent to ${what}`, { cause: e })
  }
  const send = (event: number): void => {
    const bytes = Buffer.alloc(4)
    bytes.writeUInt32LE(event)
    fs.writeSync(pipe, bytes)
  }
  try {
    const { F24, ...modifiers } = DISTINCT_KEY
    for (const key of Object.values(modifiers)) send(key)
    send(F24 + PRESSED)
    await sleep(120)
    send(F24)
  } finally {
    fs.closeSync(pipe)
  }
  step(`F24 (Toggle All Cheats) sent through the key pipe of EmuHawk ${own[0].pid} to ${what}`)
}

// Not locked: one scenario runs per worker process. The test sets this once, and stopRecorder clears it
// (called by the test and again by its finally block), never concurrently.
let recorder: ChildProcess | null = null
const stopFile = path.join(runDir, 'stop-recorder')

/**
 * Records EmuHawk to `<name>.mp4`, or to `<name>-2.mp4`, `<name>-3.mp4`, ... when an earlier recording in this run took the
 * name, so a second launch never overwrites the first; a stop file left by an earlier recording is removed first.
 */
export function startEmulatorRecorder(name = 'emulator'): void {
  fs.rmSync(stopFile, { force: true })
  let file = name
  for (let n = 2; fs.existsSync(path.join(runDir, `${file}.mp4`)); n++) file = `${name}-${n}`
  recorder = spawn('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', path.join(__dirname, 'record-window.ps1'),
    '-ProcessName', 'EmuHawk', '-OutFile', path.join(runDir, `${file}.mp4`), '-StopFile', stopFile, '-ShotDir', runDir], { stdio: 'ignore' })
  step(`emulator recorder started: ${file}.mp4`)
}

async function shotEmulator(name: string): Promise<void> {
  if (!recorder) return
  fs.writeFileSync(path.join(runDir, `shot-${name}.request`), '')
  const png = path.join(runDir, `${name}.png`)
  const deadline = Date.now() + 5000
  while (Date.now() < deadline && !fs.existsSync(png)) await sleep(100)
  if (!fs.existsSync(png)) step(`emulator screenshot ${name} not written within 5 s`)
}

export async function stopRecorder(): Promise<void> {
  if (!recorder) return
  const proc = recorder
  recorder = null
  if (proc.exitCode === null) {
    const exited = new Promise((resolve) => proc.once('exit', resolve))
    fs.writeFileSync(stopFile, '')
    await exited
  }
  step(`emulator recorder stopped (exit ${proc.exitCode})`)
}

export function emuHawkRunning(): boolean {
  return spawnSync('tasklist', ['/FI', 'IMAGENAME eq EmuHawk.exe', '/NH'], { encoding: 'utf8' }).stdout.includes('EmuHawk.exe')
}

export function killTree(pid: number): void {
  spawnSync('taskkill', ['/T', '/F', '/PID', String(pid)])
}

interface Proc { pid: number; parent: number; created: number; name: string; cmd: string }

function processes(): Proc[] {
  return powershell('Get-CimInstance Win32_Process | ForEach-Object { "$($_.ProcessId)|$($_.ParentProcessId)|$([long]($_.CreationDate.ToFileTimeUtc() / 10000))|$($_.Name)|$($_.CommandLine)" }')
    .split(/\r?\n/).map((line) => {
      const [pid, parent, created, name, ...cmd] = line.split('|')
      return { pid: Number(pid), parent: Number(parent), created: Number(created), name, cmd: cmd.join('|') }
    })
}

function sortEmulators(procs: Proc[], image: string, recorded: Proc[]): { own: Proc[]; foreign: Proc[] } {
  const parentTookPidFirst = (b: Proc, e: Proc): boolean => procs.every((p) => p.pid !== b.pid || p.created === b.created || p.created > e.created)
  const isOwn = (e: Proc): boolean => recorded.some((b) => b.pid === e.parent && b.created < e.created && parentTookPidFirst(b, e))
  const emulators = procs.filter((p) => p.name === image)
  return { own: emulators.filter(isOwn), foreign: emulators.filter((e) => !isOwn(e)) }
}

export function ownEmulators(image: string): { own: Proc[]; foreign: Proc[] } {
  return sortEmulators(processes(), image, backends)
}

function ownOnly(image: string): Proc[] {
  const { own, foreign } = ownEmulators(image)
  for (const e of foreign) step(`${image} ${e.pid} (parent ${e.parent}) was not started by this run; left open: ${e.cmd}`)
  expect.soft(foreign.map((e) => e.pid), `${image} this run did not start is running; left open`).toEqual([])
  return own
}

export function killEmuHawk(): void {
  for (const e of ownOnly('EmuHawk.exe')) killTree(e.pid)
}

export function closeOwnEmuHawks(): void {
  const own = ownOnly('EmuHawk.exe')
  if (own.length > 0) powershell(own.map((e) => `[void](Get-Process -Id ${e.pid}).CloseMainWindow()`).join('; '))
}

function ntProcess(call: 'NtSuspendProcess' | 'NtResumeProcess', pid: number): void {
  const status = powershell(`
Add-Type -Namespace Nt -Name Native -MemberDefinition '[DllImport("ntdll.dll")] public static extern int ${call}(IntPtr process);'
[Nt.Native]::${call}((Get-Process -Id ${pid}).Handle)`)
  if (status !== '0') throw new Error(`${call} on EmuHawk ${pid} answered "${status}", not 0`)
  step(`${call} on EmuHawk ${pid}`)
}

export function suspendOwnEmuHawk(): void {
  const { own } = ownEmulators('EmuHawk.exe')
  if (own.length !== 1) throw new Error(`this run started ${own.length} EmuHawks, not one; none suspended`)
  suspendedEmuHawk = own[0].pid
  ntProcess('NtSuspendProcess', suspendedEmuHawk)
}

export function resumeOwnEmuHawk(): void {
  if (suspendedEmuHawk === null) return
  ntProcess('NtResumeProcess', suspendedEmuHawk)
  suspendedEmuHawk = null
}

export function dolphinRunning(): boolean {
  return spawnSync('tasklist', ['/FI', 'IMAGENAME eq Dolphin.exe', '/NH'], { encoding: 'utf8' }).stdout.includes('Dolphin.exe')
}

export function killDolphin(): void {
  for (const e of ownOnly('Dolphin.exe')) killTree(e.pid)
}
