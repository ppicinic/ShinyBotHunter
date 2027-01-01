// hgss-wild-catch-resume (#955): docs/specs/qa-automation.md has its row; the gates are reading 3b of docs/research/static-encounter-milestones.md.
import { createHash } from 'crypto'
import * as fs from 'fs'
import * as path from 'path'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { backendEntries, backendLog, dashboardState, dropStaged, mongo, psql, readMemory, readU16, readU32, recordStaged, repoDir, runMacro, sendCheatKeyByPipe, shotAll, step } from './driver'
import { decodeMon, MON_SIZE } from './egg-pid'
import {
  assertLocalStores, cancelEventAndBot, cardWindow, clockConfig, config, launchHgss, putMilestone, saveOf, setAnchorHere, shutdown, stageCopy,
  startFrame, startWild, subscribe, teardown, variant, writeLeadExtension, type Frame
} from './milestones'
import { FOUND_POKEMON } from './rs-wild'
import { DISCORD_READY, discordMessages } from './rs-training'
import { CRASHED, hex8, MINUTE, readPartyCount, readSlot } from './static'

const which = variant(['hg', 'ss'] as const)
const MENU = process.env.QA_START_MENU ?? 'closed'
if (!['closed', 'open'].includes(MENU)) throw new Error(`QA_START_MENU must be closed or open, not ${MENU}`)
const CASES = {
  hg: { handle: 'HG-CatchResume', rom: 'HG-Route32.nds', save: 'hgss.qa-route32-catch', milestone: 'QA Route 32', location: '36-land' },
  ss: { handle: 'SS-CatchResume', rom: 'Pokemon SoulSilver.nds', save: 'hgss.qa-ss-route30-catch', milestone: 'QA Route 30', location: '34-land' }
}
const { handle: HANDLE, rom: ROM, save: SAVE, milestone: NAME, location: LOCATION } = CASES[which]
const CHEAT_SOURCE = path.join(repoDir, 'ShinyBotHunter.Qa', 'Cheats', 'hgss-usa-rev0', 'wild-shiny.cht')
const CHEAT_TARGET = path.join(path.dirname(path.dirname(saveOf(HANDLE))), 'Cheats', `${HANDLE}.cht`)
const CHEAT = fs.readFileSync(CHEAT_SOURCE, 'utf8').replace(/\r\n/g, '\n')
const CHEAT_LINE = ['file', CHEAT_TARGET, createHash('sha256').update(CHEAT).digest('hex')]
const PATCH_SITES: [number, number, number][] = [[0x02247d90, 0x2300, 0x682b], [0x02247d98, 0xfe3f, 0xfdbb]]
const SUBSCRIPTIONS = path.join(process.env.LOCALAPPDATA!, 'ShinyBotHunter', 'subscriptions.json')
const FOE = /(\S+), isShiny: (True|False)\s*$/
const OWN_CAUGHT = `{ GameFileName: ${JSON.stringify(HANDLE)} }`
const OWN_ROWS = `FROM encounters WHERE "GameFileName" = '${HANDLE}'`
const OWN_COUNTS = `FROM encounter_counts WHERE "GameFileName" = '${HANDLE}'`
const CAUGHT_LINE = ['named', 'mongo', `CaughtPokemon ${OWN_CAUGHT}`]
const ROWS_LINE = ['named', 'postgres', `${OWN_ROWS}; ${OWN_COUNTS}`]
const count = (pattern: RegExp, from = 0): number => backendLog().slice(from).filter((l) => pattern.test(l)).length

const ANCHOR = 0x021d4158
const PRINTERS = 0x021d1f74
const SAVE_APP = 0x021d1124
const START_MENU_TASK = 0x0203bef1
const inRam = (p: number): boolean => p >= 0x02000000 && p < 0x02400000
const u8 = async (addr: number): Promise<number> => (await readMemory(addr, 1))[0]
const at = async (p: number, off: number): Promise<number> => (inRam(p) ? readU32(p + off) : 0)

type Read = {
  free: boolean; battle: boolean; sel?: number; command?: number; script?: number; outcome?: number; printer?: number
  getter?: number; dexReady?: number; bagState?: number; page?: number
  smFn?: string; smState?: number; counter?: number; sector?: number; saveFn?: string; saveState?: number
}
const show = (r: Read): string => JSON.stringify(r)

async function battleRead(): Promise<Read> {
  const fsys = await readU32(ANCHOR)
  if (!inRam(fsys)) return { free: false, battle: false }
  const [sub0, taskman, ready] = await Promise.all([readU32(fsys), readU32(fsys + 0x10), readU32(fsys + 0x6c)])
  const [app, sub8] = await Promise.all([at(sub0, 4), at(sub0, 8)])
  const free = ready === 1 && taskman === 0 && app === 0 && sub8 === 0
  if (!inRam(app) || (await readU32(app + 0x0c)) !== 12) return { free, battle: false }
  const bs = await readU32(app + 0x1c)
  if (!inRam(bs)) return { free, battle: true }
  const [ctx, bag, outcome, printers] = await Promise.all([readU32(bs + 0x30), readU32(bs + 0x19c), u8(bs + 0x2420), readU32(PRINTERS)])
  const r: Read = { free, battle: true, outcome }
  if (!inRam(ctx)) return r
  const [head, getter, printer0] = await Promise.all([readMemory(ctx, 0x0c), at(ctx, 0x178), at(printers, 0x10)])
  Object.assign(r, { sel: head[0], command: head.readUInt32LE(8), script: await at(ctx, 0xb0) })
  if (inRam(printer0)) r.printer = await u8(printer0 + 0x28)
  if (inRam(getter)) Object.assign(r, { getter: await readU32(getter + 0x28), dexReady: await at(await readU32(getter + 0x50), 0x254) })
  if (r.sel === 8 && inRam(bag)) {
    const b = await readMemory(bag + 0x114a, 3)
    Object.assign(r, { bagState: b[0], page: b[2] })
  }
  return r
}

async function saveRead(): Promise<Read> {
  const fsys = await readU32(ANCHOR)
  if (!inRam(fsys)) return { free: false, battle: false }
  const [sub0, taskman, ready, saveData, appRoot] = await Promise.all([
    readU32(fsys), readU32(fsys + 0x10), readU32(fsys + 0x6c), readU32(fsys + 0x0c), readU32(SAVE_APP)
  ])
  const [app, sub8, counter, sector, env, smFn, task] = await Promise.all([
    at(sub0, 4), at(sub0, 8), readU32(saveData + 0x23010), readU16(saveData + 0x2330a), at(taskman, 0x0c), at(taskman, 0x04), at(appRoot, 0x08)
  ])
  const [smState, saveFn, block] = await Promise.all([inRam(env) ? readU16(env + 0x26) : Promise.resolve(-1), at(task, 0x14), at(task, 0x10)])
  return {
    free: ready === 1 && taskman === 0 && app === 0 && sub8 === 0, battle: false, smFn: hex8(smFn), smState, counter, sector,
    saveFn: hex8(saveFn), saveState: await at(block, 0x0c)
  }
}

async function until(read: () => Promise<Read>, done: (r: Read) => boolean, ms: number, what: string): Promise<Read> {
  let last: Read = { free: false, battle: false }
  try {
    await expect.poll(async () => done((last = await read())), { timeout: ms, intervals: [100] }).toBe(true)
  } catch (e) {
    throw new Error(`${what}: not within ${ms / 1000} s; the last read ${show(last)}`, { cause: e })
  }
  return last
}

async function press(name: string, macro: string, gate: (r: Read) => boolean, done: (r: Read) => boolean, read = battleRead): Promise<void> {
  const g = await until(read, gate, 30_000, `the gate of ${name}`)
  const resendable = macro.includes('S.') || read === saveRead
  for (let attempt = 1; ; attempt++) {
    step(`${read === saveRead ? 'menu' : 'catch'}: ${name}${attempt > 1 ? ` again (${attempt})` : ''}: ${macro} at ${show(g)}`)
    await runMacro(macro)
    try {
      step(`  confirmed by ${show(await until(read, done, resendable ? 1000 : 5000, `${name} confirmed`))}`)
      return
    } catch (e) {
      if (!resendable || attempt === 3) throw e
    }
    const now = await read()
    if (show(now) !== show(g)) {
      step(`  moved but not yet confirmed: ${show(now)}`)
      step(`  confirmed by ${show(await until(read, done, 4000, `${name} confirmed`))}`)
      return
    }
    step(`  resend: the whole read still equals the gate's 1 s after the press: ${show(now)}`)
  }
}

async function catchWithMasterBall(): Promise<number> {
  expect((await dashboardState())?.eventState, 'the bot is not parked while the scenario catches').toBe('Waiting')
  await press('Bag', 'W.10;S.40.172.3', (r) => r.sel === 1 && r.command === 5 && r.printer === undefined, (r) => r.sel !== 1)
  await press('the Poké Balls pocket', 'S.190.55.3', (r) => r.sel === 8 && r.page === 0 && r.bagState === 1, (r) => r.page !== 0)
  await press('the Master Ball', 'S.62.35.3', (r) => r.sel === 8 && r.page === 1 && r.bagState === 2, (r) => r.page !== 1)
  await press('USE', 'S.104.172.3', (r) => r.sel === 8 && r.page === 2 && r.bagState === 3, (r) => r.sel !== 8)
  step(`catch: the throw ${show(await until(battleRead, (r) => r.command === 22 && r.script === 11, 5000, 'battle script 11, throw ball'))}`)
  const next = await until(battleRead, (r) => r.getter === 13 || r.getter === 19, MINUTE, 'the Pokédex page or the nickname question')
  if (next.getter === 13) await press('A on the Pokédex page', 'H.A.3', (r) => r.getter === 13 && r.dexReady === 1, (r) => r.getter !== 13)
  await press('No to the nickname', 'W.10;S.128.140.3', (r) => r.getter === 19 && r.printer === undefined, (r) => r.getter !== 19)
  const done = await until(battleRead, (r) => (r.outcome ?? 0) !== 0 || r.free, 30_000, 'the battle outcome')
  step(`catch: the free field ${show(await until(battleRead, (r) => r.free, 30_000, 'the free field after the catch'))}`)
  return done.outcome ?? -1
}

async function traceSave(before: Read): Promise<Read> {
  const t0 = Date.now()
  const trace: { t: number; r: Read }[] = []
  const last = await until(async () => {
    const r = await saveRead()
    const prev = trace.at(-1)?.r
    if (!prev || show(prev) !== show(r)) {
      trace.push({ t: Date.now() - t0, r })
      step(`save trace ${Date.now() - t0} ms: ${show(r)}`)
    }
    return r
  }, (r) => r.counter! > before.counter! && r.free, 2 * MINUTE, 'the save: the counter risen and the free field')
  const tCounter = trace.find((e) => e.r.counter! > before.counter!)!.t
  const flip = trace.find((e) => e.r.sector !== before.sector)
  const menuFns = [...new Set(trace.map((e) => e.r.smFn).filter((f) => f !== hex8(0)))]
  const states = trace.map((e) => e.r.smState).filter((s, i, all) => s !== -1 && s !== all[i - 1])
  const atClose = trace.filter((e) => e.r.smState !== -1).at(-1)
  step(`save summary (${which}): start menu task function ${menuFns.join(', ')} (StartMenuTask ${hex8(START_MENU_TASK)}); start menu states ` +
    `${states.join(' > ')}; counter ${before.counter} > ${last.counter}; sector ${before.sector} > ${last.sector}; counter rise to sector flip ` +
    `${flip ? `${flip.t - tCounter} ms` : 'not seen'}; the last start menu state before the free field ${atClose?.r.smState} at ${atClose?.t} ms`)
  return last
}

const menuOpen = (r: Read): boolean => r.smFn === hex8(START_MENU_TASK) && r.smState === 3

async function parkWithMenuOpen(card: Locator, before: Read, pid: number): Promise<void> {
  await press('X, the start menu', 'H.X.6', (r) => r.free, menuOpen, saveRead)
  const open = await saveRead()
  const found = count(FOUND_POKEMON)
  const since = new Date().toISOString()
  await card.getByRole('button', { name: 'Run', exact: true }).click()
  step('Resume run with the start menu open')
  const stop = new RegExp(`^\\s*${HANDLE}: the save after the catch stopped\\. Waited for a free field to save from; .*press Resume again`)
  await expect.poll(() => {
    const crash = backendLog().find((l) => CRASHED.test(l))
    if (crash) throw new Error(`the event crashed: ${crash}`)
    return count(stop)
  }, { message: 'the stop line after Resume with the start menu open', timeout: 2 * MINUTE, intervals: [1000] }).toBe(1)
  const log = backendLog()
  const entry = backendEntries().find((e) => stop.test(e.Message))!
  step(`the stop, logged: ${entry.LogLevel} ${entry.Category} / ${entry.Message}`)
  expect([entry.LogLevel, entry.Category], 'the stop is a warning of the orchestrator').toEqual(['Warning', 'ShinyBotHunter.BotEvents.WildEncounter.OrchestratorEvent'])
  expect(log.filter((l) => FOUND_POKEMON.test(l))[found], 'the catch check\'s line before the stop').toMatch(/Found pokemon: True/)
  await expect.poll(async () => (await dashboardState())?.eventState, { message: 'parked in Waiting after the stop', timeout: 30_000, intervals: [1000] })
    .toBe('Waiting')
  await expect(card.getByText('Resume', { exact: true }), 'Resume offered after the stop').toBeVisible()
  const parked = await saveRead()
  step(`the parked read: ${show(parked)}`)
  expect([parked.counter, parked.sector, menuOpen(parked)], 'no press by the bot: the counter, the sector, the start menu still open')
    .toEqual([before.counter, before.sector, true])
  expect(show(parked), 'no press by the bot: the whole read equals the one with the menu just open').toBe(show(open))
  expect(mongo(`db.CaughtPokemon.countDocuments(${OWN_CAUGHT})`), 'no CaughtPokemon document yet').toBe(0)
  expect(Number(psql(config().pg, `SELECT count(*) ${OWN_ROWS} AND "PID" = ${pid | 0}`)[0]), 'the encounter\'s own row alone').toBe(1)
  expect(log.some((l) => DISCORD_READY.test(l)), 'the backend is logged into Discord').toBe(true)
  await expect.poll(async () => (await discordMessages(since, `${HANDLE}: the save after the catch stopped`)).length,
    { message: 'one Discord message for the stop', timeout: MINUTE, intervals: [5000] }).toBe(1)
  await press('B, the start menu closed', 'W.5;H.B.6', menuOpen, (r) => r.free, saveRead)
}

function liveCopy(file: string): { at: number; counter: number; party: number; slot: (i: number) => Buffer } {
  const b = fs.readFileSync(file)
  const copies = [0, 0x40000].filter((c) => b.readUInt32LE(c + 0xf628 - 0x10 + 8) === 0x20060623)
  expect(copies.length, `${file}: no copy holds the footer magic`).toBeGreaterThan(0)
  const live = copies.reduce((a, c) => (b.readUInt32LE(c + 0xf618) > b.readUInt32LE(a + 0xf618) ? c : a))
  const copy = { at: live, counter: b.readUInt32LE(live + 0xf618), party: b[live + 0x94], slot: (i: number) => b.subarray(live + 0x98 + i * MON_SIZE, live + 0x98 + (i + 1) * MON_SIZE) }
  step(`${path.basename(file)}: the live copy at 0x${live.toString(16)}: counter ${copy.counter}, party ${copy.party}`)
  return copy
}

test(`hgss-wild-catch-resume ${which}${MENU === 'open' ? ' start menu open' : ''}: a forced shiny caught with a Master Ball while Waiting, Resume finds it and saves`, async () => {
  test.setTimeout(25 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  const leftovers = [
    ...(mongo(`db.CaughtPokemon.countDocuments(${OWN_CAUGHT})`) > 0 ? [`CaughtPokemon documents of ${HANDLE}`] : []),
    ...(Number(psql(config().pg, `SELECT count(*) ${OWN_ROWS}`)[0]) > 0 ? [`encounters rows of ${HANDLE}`] : [])
  ]
  if (leftovers.length > 0) throw new Error(`refusing to start; remove these by hand first: ${leftovers.join('; ')}`)
  recordStaged(...CAUGHT_LINE)
  recordStaged(...ROWS_LINE)
  try {
    stageCopy(HANDLE, { rom: ROM, save: SAVE })
    const pristine = liveCopy(saveOf(HANDLE) + '.bak')
    recordStaged(...CHEAT_LINE)
    fs.writeFileSync(CHEAT_TARGET, CHEAT)
    step(`cheat copied to ${CHEAT_TARGET}`)
    clockConfig(null, true)
    const admin = await startFrame(frame)
    expect((await putMilestone({ game: 'HGSS', name: NAME, location: LOCATION, gameFiles: [HANDLE], archived: false })).status, `${NAME} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: NAME, gameName: HANDLE, followsHunt: false })).status, `subscribe ${NAME}`).toBe(200)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `HGSS — ${NAME} (${HANDLE})`) }
    const card = await launchHgss(admin, HANDLE, { clock: true })
    for (const [addr, original, patched] of PATCH_SITES) {
      await expect.poll(async () => [original, patched].includes(await readU16(addr)), { timeout: MINUTE, intervals: [500] }).toBe(true)
      expect(await readU16(addr), `patch site ${addr.toString(16)} active at launch`).toBe(original)
    }
    if (which === 'hg') await writeLeadExtension({ hp: 30 })
    const party = await readPartyCount()
    const species = await Promise.all(Array.from({ length: party }, async (_, i) => decodeMon(await readSlot(i)).species))
    step(`party at launch: ${party}, species ${species.join(', ')}`)
    expect(party, 'the twin save\'s party').toBe(5)
    const before = await saveRead()
    step(`save values at launch: ${show(before)}`)
    expect(before.counter, 'the RAM counter at launch equals the pristine file\'s').toBe(pristine.counter)

    const set = await setAnchorHere(0, NAME, 0, 0)
    expect(set.status, `Set anchor here: ${set.text}`).toBe(200)
    await startWild(card, { phase: NAME, target: 'ShinyTarget', mode: 'Spin' })
    await expect.poll(() => count(FOE), { timeout: 10 * MINUTE, intervals: [2000] }).toBeGreaterThanOrEqual(2)
    await sendCheatKeyByPipe('arm the cheat')
    const resume = card.getByText('Resume', { exact: true })
    await expect.poll(async () => {
      const crash = backendLog().find((l) => CRASHED.test(l))
      if (crash) throw new Error(`the event crashed: ${crash}`)
      return resume.isVisible()
    }, { timeout: 10 * MINUTE, intervals: [2000] }).toBe(true)
    expect((await dashboardState())?.eventState, 'not parked in Waiting').toBe('Waiting')
    const foe = FOE.exec(backendLog().filter((l) => FOE.test(l)).at(-1)!)!
    step(`the foe that parked the hunt: ${foe[0].trim()}`)
    expect(foe[2], 'the last foe is not shiny').toBe('True')
    await shotAll('01-parked', pages)

    const outcome = await catchWithMasterBall()
    const caught = decodeMon(await readSlot(5))
    step(`after the catch: outcome ${outcome}, party ${await readPartyCount()}, slot 6 ${JSON.stringify({ ...caught, pid: hex8(caught.pid) })}`)
    expect(outcome, 'the battle outcome (4 caught)').toBe(4)
    expect(await readPartyCount(), 'the party after the catch').toBe(6)
    expect([caught.checksumValid, caught.isShiny], 'slot 6: checksum valid, shiny').toEqual([true, true])
    const newest = psql(config().pg, `SELECT "PID","Species" ${OWN_ROWS} AND "IsShiny" ORDER BY "Timestamp" DESC LIMIT 1`)[0]
    step(`the newest shiny encounters row: ${newest}`)
    expect(newest, 'the newest shiny encounters row is the catch (PID|species)').toBe(`${caught.pid | 0}|${caught.species}`)
    await shotAll('02-caught', pages)

    const foesBefore = count(FOE)
    if (MENU === 'open') {
      await parkWithMenuOpen(card, before, caught.pid)
      await shotAll('02b-parked-menu-closed', pages)
    }
    const found = count(FOUND_POKEMON)
    await card.getByRole('button', { name: 'Run', exact: true }).click()
    step('Resume run')
    const after = await traceSave(before)
    const line = backendLog().filter((l) => FOUND_POKEMON.test(l))[found]
    expect(line, 'the catch check\'s line').toMatch(/Found pokemon: True/)
    expect([after.counter, after.sector], 'the save landed: counter + 1, the sector flipped').toEqual([before.counter! + 1, 1 - before.sector!])
    await expect.poll(() => count(FOE), { message: 'the hunt goes on: an encounter after Resume', timeout: 5 * MINUTE, intervals: [2000] })
      .toBeGreaterThan(foesBefore)
    expect(backendLog().filter((l) => CRASHED.test(l) || l.includes('GameStateTimeoutException')), 'a crash after Resume').toEqual([])
    expect(count(/\[AutoCatch\]/), 'auto-catch ran with its box off').toBe(0)
    await shotAll('03-resumed', pages)

    await expect.poll(() => mongo(`db.CaughtPokemon.countDocuments({ GameFileName: ${JSON.stringify(HANDLE)}, 'Pokemon.PID': ${caught.pid} })`),
      { message: 'one CaughtPokemon document with the catch\'s PID', timeout: MINUTE, intervals: [2000] }).toBe(1)
    expect(Number(psql(config().pg, `SELECT count(*) ${OWN_ROWS} AND "PID" = ${caught.pid | 0}`)[0]), 'one encounters row with the catch\'s PID').toBe(1)
    await cancelEventAndBot(card)
    const saved = liveCopy(saveOf(HANDLE))
    const slot6 = decodeMon(saved.slot(5))
    step(`saved slot 6: PID ${hex8(slot6.pid)}, species ${slot6.species}, checksum ${slot6.checksumValid ? 'valid' : 'invalid'}`)
    expect([saved.counter, saved.party], 'the saved file: counter + 1, party 6').toEqual([pristine.counter + 1, 6])
    expect([hex8(slot6.pid), slot6.species, slot6.checksumValid], 'the saved party slot 6 holds the catch').toEqual([hex8(caught.pid), caught.species, true])
    await shutdown(frame, admin)
  } finally {
    await teardown(frame, () => {
      fs.rmSync(CHEAT_TARGET, { force: true })
      dropStaged(...CHEAT_LINE)
      const docs = mongo(`db.CaughtPokemon.deleteMany(${OWN_CAUGHT}).deletedCount`)
      dropStaged(...CAUGHT_LINE)
      const [rows, counts] = psql(config().pg, `WITH d AS (DELETE ${OWN_ROWS} RETURNING 1), c AS (DELETE ${OWN_COUNTS} RETURNING 1) SELECT (SELECT count(*) FROM d), (SELECT count(*) FROM c)`)[0].split('|')
      dropStaged(...ROWS_LINE)
      step(`cleanup: cheat removed, ${docs} CaughtPokemon documents, ${rows} encounters rows and ${counts} encounter_counts rows of ${HANDLE} deleted`)
    })
    const left = [
      ...fs.readdirSync(config().romDir).filter((f) => f.startsWith(`${HANDLE}.`)),
      ...fs.readdirSync(path.dirname(saveOf(HANDLE))).filter((f) => f.startsWith(`${HANDLE}.`)),
      ...(fs.existsSync(CHEAT_TARGET) ? [CHEAT_TARGET] : []),
      ...(mongo(`db.PhaseInfos.countDocuments({ GameName: 'HGSS', Name: ${JSON.stringify(NAME)} })`) > 0 ? [`milestone ${NAME}`] : []),
      ...(fs.readFileSync(SUBSCRIPTIONS, 'utf8').includes(`"${HANDLE}"`) ? [`a subscription of ${HANDLE}`] : []),
      ...(mongo(`db.CaughtPokemon.countDocuments(${OWN_CAUGHT})`) > 0 ? ['CaughtPokemon documents'] : []),
      ...(Number(psql(config().pg, `SELECT count(*) ${OWN_ROWS}`)[0]) > 0 ? ['encounters rows'] : []),
      ...(Number(psql(config().pg, `SELECT count(*) ${OWN_COUNTS}`)[0]) > 0 ? ['encounter_counts rows'] : [])
    ]
    step(`leftovers: ${left.length === 0 ? 'none' : left.join('; ')}`)
    expect(left, 'left behind').toEqual([])
  }
})
