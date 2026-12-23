import { spawnSync, type ChildProcess } from 'child_process'
import { createHash } from 'crypto'
import * as fs from 'fs'
import * as path from 'path'
import { expect, test } from '@playwright/test'
import {
  backendLines, backendLog, discordGet, dolphinRunning, dropStaged, emuHawkRunning, killDolphin, killEmuHawk, killTree, mongo, ownEmulators, psql, readU16,
  readU32, recordStaged, repoDir, rest, runDir, sendCheatHotkey, settings, sha256, shotAll, settle, sleep, startBackend, startEmulatorRecorder, step, stopBackend,
  stopRecorder, waitForLine
} from './driver'
import { craftSeed, firstBlockSeed, GSAVEBLOCK2, liveBlock, partyCount, partySlot, sections, cheatFile, type Frozen } from './jirachi-seed'
import { config } from './milestones'

const ROM = 'Pokemon - Sapphire Version (USA, Europe) (Rev 2)'
const RESULT_ROM = `${ROM}-WISHMKR`
const BIZHAWK = 'C:\\BizHawk-2.11'
const SAVERAM = path.join(BIZHAWK, 'GBA', 'SaveRAM')
const HUNT_SAVE = path.join(SAVERAM, `${ROM}.SaveRAM`)
const HUNT_SAVE_BAK = HUNT_SAVE + '.bak'
const BACKUP = HUNT_SAVE + '.wishmaker.bak'
const RESULT_SAVE = path.join(SAVERAM, `${RESULT_ROM}.SaveRAM`)
const RESULT_SAVE_BAK = RESULT_SAVE + '.bak'
const CHEAT = path.join(BIZHAWK, 'GBA', 'Cheats', `${ROM}.cht`)
// Beside the main checkout, found through git so a worktree resolves it too.
const MAIN_CHECKOUT = path.dirname(spawnSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { cwd: repoDir, encoding: 'utf8' }).stdout.trim())
const PRISTINE = path.join(MAIN_CHECKOUT, '..', 'shinybothunterqasaves', 'rs', 'qa-jirachi.SaveRAM')
const PHASE = 'Jirachi'
const SEED = 0xecdd
const SHINY_PID = '987ED636'
const OT_TID = 20043
const MINUTE = 60 * 1000

const crashed = (): string[] => backendLines(/\[BotService\] Event '.*' crashed/)
const hex8 = (pid: number): string => (pid >>> 0).toString(16).toUpperCase().padStart(8, '0')

const caughtFilter = `{ Phase: '${PHASE}', GameFileName: '${ROM}', 'Pokemon.PID': NumberLong('${parseInt(SHINY_PID, 16)}') }`

/** The frozen fields as they are in RAM now. */
async function readFields(): Promise<Frozen> {
  const play = await readU32(GSAVEBLOCK2 + 0x10)
  const berry = await readU32(GSAVEBLOCK2 + 0xa0)
  const day = berry & 0xffff
  return {
    hours: await readU16(GSAVEBLOCK2 + 0x0e), minutes: play & 0xff, seconds: (play >>> 8) & 0xff, frames: (play >>> 16) & 0xff,
    day: day >= 0x8000 ? day - 0x10000 : day, berryHours: (berry >>> 16) & 0xff, berryMinutes: berry >>> 24,
    berrySeconds: (await readU16(GSAVEBLOCK2 + 0xa4)) & 0xff
  }
}
/** Section 0 of the hunt save's first block, as the fields: what the game last saved there. */
function savedFields(save: Buffer): Frozen {
  const s = sections(save, 0).find((x) => x.id === 0)!.start
  return {
    hours: save.readUInt16LE(s + 0x0e), minutes: save[s + 0x10], seconds: save[s + 0x11], frames: save[s + 0x12],
    day: save.readInt16LE(s + 0xa0), berryHours: save[s + 0xa2], berryMinutes: save[s + 0xa3], berrySeconds: save[s + 0xa4]
  }
}
const show = (f: Frozen | null): string => JSON.stringify(f)

test('RS Wishmaker Jirachi shiny: a crafted ECDD save and a QA cheat give a real shiny; the event parks in Waiting', async () => {
  test.setTimeout(30 * MINUTE)
  let backend: ChildProcess | null = null
  let cheatLine: string[] = []
  // Before the try, so the finally block never kills an emulator or restores over a save this run did not touch.
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  expect(dolphinRunning(), 'a Dolphin is already running; close it first').toBe(false)
  expect(fs.existsSync(PRISTINE), `missing ${PRISTINE}`).toBe(true)
  const { pg, channel } = settings()
  const absentBefore = [path.join(config().romDir, `${RESULT_ROM}.gba`), HUNT_SAVE_BAK].filter((f) => !fs.existsSync(f))
  try {
    // 1. Stale artefacts of an earlier run.
    for (const stale of [BACKUP, RESULT_SAVE, RESULT_SAVE_BAK, CHEAT]) {
      if (fs.existsSync(stale)) {
        fs.rmSync(stale)
        step(`deleted stale ${stale}`)
      }
    }

    // 2. The crafted hunt save and the cheat that keeps its section 0 through the bot's own saves.
    const crafted = craftSeed(fs.readFileSync(PRISTINE), SEED)
    const live = sections(crafted.save, liveBlock(crafted.save))
    expect(live.every((s) => s.valid), 'the crafted live block is not valid').toBe(true)
    expect(live.find((s) => s.id === 0)!.stored, 'the crafted section 0 checksum is not ECDD').toBe(SEED)
    fs.writeFileSync(HUNT_SAVE, crafted.save)
    step(`crafted hunt save installed: fields ${show(crafted.fields)}, sha256 ${sha256(HUNT_SAVE)}`)
    fs.mkdirSync(path.dirname(CHEAT), { recursive: true })
    const cheat = cheatFile(crafted.fields)
    cheatLine = ['file', CHEAT, createHash('sha256').update(cheat).digest('hex')]
    recordStaged(...cheatLine)
    fs.writeFileSync(CHEAT, cheat)
    fs.copyFileSync(CHEAT, path.join(runDir, path.basename(CHEAT)))
    step(`cheat installed at ${CHEAT}`)

    // 3. The catches already recorded, since a CaughtPokemon document has no timestamp.
    const caughtBefore = mongo(`db.CaughtPokemon.countDocuments(${caughtFilter})`) as number
    step(`${caughtBefore} matching CaughtPokemon documents before the run`)

    // 4. Start the event through REST, as the dashboard's form does.
    backend = await startBackend()
    step('backend up on localhost:5000')
    const runStart = new Date().toISOString()
    const started = await rest('POST', 'startTopLevelAction', { EventName: 'Wishmaker Jirachi Hunt', GameName: ROM, PhaseName: PHASE })
    const startBody = started.text
    expect(started.status, `Start refused: ${startBody}`).toBe(200)
    expect(Object.keys(JSON.parse(startBody)), 'the event is not at position 0').toEqual(['0'])
    step(`event started at ${runStart}`)

    // 5. The cheat, armed in the first save's start menu: the hotkey's Shift is the GBA's Select, which opens a message
    //    in the free field and, by the decompilation, does nothing in the start menu and the save dialog.
    await waitForLine(/\[StartMenu\] START, \d+ ms: confirmed by the start menu taking keys/, 1, 3 * MINUTE,
      { failOn: () => expect(crashed(), 'the event crashed; see backend.log').toEqual([]) })
    const before = await readFields()
    step(`fields before the hotkey ${show(before)}`)
    expect(before, 'the fields still read the crafted values before the hotkey: the cheat loaded armed, or play time is not running').not.toEqual(crafted.fields)
    const hotkey = sendCheatHotkey()
    expect(hotkey.sent, `EmuHawk was not the foreground window when the arming hotkey was sent; the foreground was ${hotkey.foreground}`).toBe(true)
    const first = await readFields()
    await settle(1500, 'measurement: the interval between two reads')
    const second = await readFields()
    const seen = `before the hotkey ${show(before)}, after it ${show(first)} then ${show(second)}, crafted ${show(crafted.fields)}`
    step(`frozen fields: ${seen}`)
    expect(first, `the cheat is not armed: ${seen}`).toEqual(crafted.fields)
    expect(second, `the cheat is not holding the fields: ${seen}`).toEqual(crafted.fields)

    // 6. Hold point: the first cycle's seed. Anything but ECDD stops here; the finally tears down, no second cycle.
    let lastRead: Frozen | null = second
    const seedDeadline = Date.now() + 5 * MINUTE
    let seedLine: string | undefined
    while (!(seedLine = backendLines(/\[Wishmaker\] Seed [0-9A-F]{4} predicts/)[0])) {
      expect(crashed(), 'the event crashed; see backend.log').toEqual([])
      if (Date.now() > seedDeadline) throw new Error(`no Seed line within 5 min; last fields read ${show(lastRead)}`)
      try {
        lastRead = await readFields()
      } catch {
        // EmuHawk closed after the save.
      }
      await sleep(2000)
    }
    step(`logged: ${seedLine.trim()}`)
    const seed = seedLine.match(/Seed ([0-9A-F]{4})/)![1]
    if (parseInt(seed, 16) !== SEED) {
      throw new Error(`hold point: seed ${seed}, not ECDD. Crafted ${show(crafted.fields)}; last RAM read ${show(lastRead)}; ` +
        `the hunt save's first-block section 0 ${show(savedFields(fs.readFileSync(HUNT_SAVE)))}`)
    }
    expect(seedLine, 'ECDD does not predict 987ED636').toContain(`predicts PID ${SHINY_PID}`)

    // 7. The shiny and the park, then the log order.
    const parkDeadline = Date.now() + 8 * MINUTE
    while (backendLines(new RegExp(`\\[Wishmaker\\] SHINY Jirachi PID ${SHINY_PID}`)).length === 0) {
      expect(crashed(), 'the event crashed; see backend.log').toEqual([])
      if (Date.now() > parkDeadline) throw new Error('no SHINY park line within 8 min of the seed')
      await sleep(2000)
    }
    const log = backendLog()
    const at = (pattern: RegExp): number => log.findIndex((l) => pattern.test(l))
    const order = [
      at(new RegExp(`Seed ECDD predicts PID ${SHINY_PID}`)), at(/Bonus Disc: power prompt/), at(/\[Wishmaker\] summary on view/),
      at(new RegExp(`predicted ${SHINY_PID} got ${SHINY_PID} SHINY`)), at(new RegExp(`SHINY Jirachi PID ${SHINY_PID}`))
    ]
    step(`log order (line numbers): ${order.join(', ')}`)
    expect(order.every((i) => i >= 0), 'a line of the shiny path is missing').toBe(true)
    expect([...order].sort((a, b) => a - b), 'the shiny path is out of order').toEqual(order)

    // 8. Waiting.
    const state = (await rest('GET', 'bot/getDashboardState')).json
    step(`dashboard state: ${JSON.stringify(state)}`)
    expect(state['0']?.eventState, 'the event is not in Waiting').toBe('Waiting')

    // 9. One EmuHawk, on the result ROM, and no Dolphin.
    expect(dolphinRunning(), 'Dolphin is running at the park').toBe(false)
    const cim = spawnSync('powershell', ['-NoProfile', '-Command',
      "Get-CimInstance Win32_Process -Filter \"Name='EmuHawk.exe'\" | ForEach-Object { $_.CommandLine }"], { encoding: 'utf8' })
    const emuHawks = cim.stdout.split(/\r?\n/).filter((l) => l.trim() !== '')
    step(`EmuHawk command lines: ${emuHawks.join(' | ')}`)
    expect(emuHawks.length, 'not exactly one EmuHawk at the park').toBe(1)
    expect(emuHawks[0], 'the parked EmuHawk is not on the result ROM').toContain(`${RESULT_ROM}.gba`)

    // 10. Evidence of the park at the summary.
    startEmulatorRecorder()
    await settle(3000, 'the recorder starting; kept: this spec runs the owner\'s ROM, so no judge can run a poll')
    await shotAll('01-parked', {})
    await stopRecorder()

    // 11. The saves: Jirachi in slot 2 of the result, one member in the hunt save, whose first block is ECDD.
    const result = fs.readFileSync(RESULT_SAVE)
    const slot = partySlot(result, 1)
    step(`result save: party ${partyCount(result)}, slot 2 PID ${hex8(slot.pid)} OT ${slot.tid}/${slot.sid}`)
    expect(partyCount(result), 'the result save party is not 2').toBe(2)
    expect(hex8(slot.pid), 'slot 2 is not the shiny Jirachi').toBe(SHINY_PID)
    expect([slot.tid, slot.sid], 'slot 2 OT is not WISHMKR 20043/0').toEqual([OT_TID, 0])
    const hunt = fs.readFileSync(HUNT_SAVE)
    step(`hunt save: party ${partyCount(hunt)}, first-block seed ${firstBlockSeed(hunt).toString(16).toUpperCase()}`)
    expect(partyCount(hunt), 'the hunt save party is not 1').toBe(1)
    expect(firstBlockSeed(hunt), 'the hunt save first block is not ECDD after the bot saves').toBe(SEED)

    // 12. Mongo: one new CaughtPokemon for the shiny. The backend queues the insert behind its cache load, so poll.
    const findCaught = () => mongo(`(() => {
      const d = db.CaughtPokemon.find(${caughtFilter}).toArray()
      return { count: d.length, last: d.at(-1)?.Pokemon }
    })()`)
    await expect.poll(() => findCaught().count, { message: 'no new CaughtPokemon document', timeout: 60_000, intervals: [2000] })
      .toBe(caughtBefore + 1)
    const caught = findCaught()
    step(`CaughtPokemon: ${caught.count} matching; newest species ${caught.last?.Species}, IsShiny ${caught.last?.IsShiny}`)
    expect(caught.last.Species, 'the CaughtPokemon is not Jirachi').toBe(385)
    expect(caught.last.IsShiny, 'the CaughtPokemon is not shiny').toBe(true)

    // 13. Discord: the shiny channel's latest message is the Jirachi alert, sent after the Start.
    let title = 'none'
    let sentAt = ''
    const discordDeadline = Date.now() + 60_000
    while (Date.now() < discordDeadline) {
      const [latest] = await discordGet(`channels/${channel}/messages?limit=1`)
      title = latest?.embeds?.[0]?.title ?? latest?.content ?? 'none'
      sentAt = latest?.timestamp ?? ''
      if (title.includes('Shiny Jirachi') && Date.parse(sentAt) > Date.parse(runStart)) break
      await sleep(5000)
    }
    step(`Discord latest: "${title}" at ${sentAt}`)
    expect(title, 'the latest shiny-channel message is not the Jirachi alert').toContain('Shiny Jirachi')
    expect(Date.parse(sentAt), 'the Jirachi alert is older than the Start').toBeGreaterThan(Date.parse(runStart))

    // 14. Cancel once (a second cancel of a removed position is a 500); nothing may be left running.
    const cancel = await rest('POST', 'bot/cancelAction', 0)
    expect(cancel.status, 'Cancel failed').toBe(200)
    await expect.poll(async () => Object.keys((await rest('GET', 'bot/getDashboardState')).json).length, { timeout: 60_000 }).toBe(0)
    await expect.poll(() => emuHawkRunning() || dolphinRunning(), { timeout: 60_000 }).toBe(false)
    step('cancelled; no event, no EmuHawk, no Dolphin')

    // 15. The documented shutdown, so the encounter is written, then Postgres.
    const exitCode = await stopBackend(backend)
    expect(exitCode, 'backend did not exit within 60 s of "end"').not.toBeNull()
    backend = null
    step(`backend exited with ${exitCode}`)
    const rows = psql(pg, `SELECT "PID","Species","IsShiny","GameFileName" FROM encounters WHERE "Milestone"='${PHASE}' AND "Timestamp" >= '${runStart}'`)
    step(`encounter rows since the Start: ${rows.join(' ; ')}`)
    expect(rows.length, 'not exactly one encounter row').toBe(1)
    const [pid, species, shiny, file] = rows[0].split('|')
    expect([hex8(Number(pid)), species, shiny, file], 'the encounter row is not the shiny Jirachi').toEqual([SHINY_PID, '385', 't', ROM])
  } finally {
    // The backend first, so it cannot launch another emulator; then the cheat goes, the end state is kept as
    // evidence, the bot's artefacts are deleted and the pristine hunt save goes back.
    if (backend && backend.exitCode === null) killTree(backend.pid!)
    await stopRecorder()
    if (emuHawkRunning()) killEmuHawk()
    if (dolphinRunning()) killDolphin()
    if (fs.existsSync(CHEAT)) {
      fs.rmSync(CHEAT)
      dropStaged(...cheatLine)
      step(`cheat removed: ${CHEAT}`)
    }
    await expect.poll(() => [...ownEmulators('EmuHawk.exe').own, ...ownEmulators('Dolphin.exe').own].map((e) => e.pid), {
      message: `this run's emulators are still running: ${HUNT_SAVE} is not restored to qa-jirachi, and left where present: ${[BACKUP, RESULT_SAVE, RESULT_SAVE_BAK, ...absentBefore].join(', ')}`,
      timeout: 60_000
    }).toEqual([])
    for (const file of [HUNT_SAVE, BACKUP, RESULT_SAVE, RESULT_SAVE_BAK]) {
      if (fs.existsSync(file)) fs.copyFileSync(file, path.join(runDir, path.basename(file)))
    }
    for (const file of [BACKUP, RESULT_SAVE, RESULT_SAVE_BAK]) {
      if (fs.existsSync(file)) fs.rmSync(file)
    }
    for (const file of absentBefore.filter((f) => fs.existsSync(f))) {
      fs.rmSync(file)
      step(`removed ${file}, not there before the run`)
    }
    fs.copyFileSync(PRISTINE, HUNT_SAVE)
    step(`hunt save restored: sha256 ${sha256(HUNT_SAVE)}, pristine sha256 ${sha256(PRISTINE)}`)
    expect(sha256(HUNT_SAVE), 'the restored hunt save differs from the pristine copy').toBe(sha256(PRISTINE))
  }
})
