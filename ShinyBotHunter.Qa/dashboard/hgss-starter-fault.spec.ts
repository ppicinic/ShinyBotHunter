// hgss-starter-fault (#910): the HGSS starter hunt's failure path, on copies of its own 0-HG-Starter / 0-SS-Starter bases.
// Run: npx playwright test hgss-starter-fault (about 20 minutes at 8 DS emulators); every phase is written to steps.log.
import * as fs from 'fs'
import * as path from 'path'
import { expect, test } from '@playwright/test'
import { mongo, psql, readMemory, readU32, shotAll, step, writeU8 } from './driver'
import { cancelHunt, followEmulator } from './dppt-starter'
import { decodeMon, MON_SIZE, rewritePid, shinyPidKeepingLow } from './egg-pid'
import { caughtCount, failOnCrash, HG, killOwn, mark, messagesSince, ownEmuHawks, saveRamDir, setUp, spids, SS, startHunt, STARTERS, STATE, stateDoc, tearDown, until, watch } from './hgss-starter'
import { config } from './milestones'
import { MINUTE, shutdown, type Frame } from './static'

const CRASH = /\[BotService\] Event 'HGSS Shiny Starter Hunt' crashed/
const STILL_RECORDED = /Shiny (\S+) found on (\S+), but the emulator failed while saving it; it is still recorded as found\./
const ANCHOR = 0x21d4158
const PREVIEW = 0x1bc00

async function freshPreviews(from: number): Promise<{ addr: number; raw: Buffer } | null> {
  failOnCrash(from)
  const anchor = await readU32(ANCHOR).catch(() => 0)
  if (anchor < 0x02000000 || anchor >= 0x02400000) return null
  const addr = anchor + PREVIEW
  const raw = await readMemory(addr, 3 * MON_SIZE).catch(() => null)
  if (!raw || raw.length !== 3 * MON_SIZE) return null
  const mons = STARTERS.map((_, i) => decodeMon(raw.subarray(i * MON_SIZE, (i + 1) * MON_SIZE)))
  if (!mons.every((m, i) => m.checksumValid && m.species === STARTERS[i])) return null
  return spids(from).some((x) => x.pid === mons[2].pid) ? null : { addr: addr + 2 * MON_SIZE, raw: Buffer.from(raw.subarray(2 * MON_SIZE)) }
}

async function forceTotodile(from: number): Promise<{ oldPid: number; newPid: number }> {
  const { addr, raw } = await until('position 0 to show three fresh starter previews (152, 155, 158, valid checksums)', 5 * MINUTE, () => freshPreviews(from), [50])
  const mon = decodeMon(raw)
  const newPid = shinyPidKeepingLow(mon.pid, mon.tid, mon.sid)
  const rewritten = rewritePid(raw, newPid)
  const check = decodeMon(rewritten)
  expect([check.checksumValid, check.isShiny, check.species], 'the rewritten Totodile preview').toEqual([true, true, 158])
  const differing = [...rewritten.keys()].filter((i) => rewritten[i] !== raw[i])
  await Promise.all(differing.map((i) => writeU8(addr + i, rewritten[i])))
  const after = await readMemory(addr, MON_SIZE)
  step(`forced the Totodile preview on ${HG}1: PID ${mon.pid} -> ${newPid} (decimal, as the SPID line logs it), ${differing.length} bytes; ` +
    `read back ${after.equals(rewritten) ? 'as written' : `as ${after.toString('hex')}`}`)
  expect(after.equals(rewritten), 'the Totodile preview does not read back as written').toBe(true)
  return { oldPid: mon.pid, newPid }
}

const frame: Frame = { backend: null, app: null }
let stopFollowing = async (): Promise<void> => undefined

test.afterEach(async () => {
  await stopFollowing()
  await tearDown(frame)
})

test('hgss-starter-fault: a killed emulator stops the whole HGSS starter hunt, and a find whose save is killed stays recorded', async () => {
  test.setTimeout(40 * MINUTE)
  const launched = new Set<number>()
  const seeOwn = (): { pid: number; rom: string }[] => {
    const own = ownEmuHawks()
    for (const e of own) launched.add(e.pid)
    return own
  }
  try {
    const { admin, n } = await setUp(frame)
    stopFollowing = followEmulator()

    step(`stage 0: the hunt makes ${HG}1..${n} and a new save in each (about 6 minutes at 8)`)
    const { card, from } = await startHunt(admin)
    await until('PhaseStates State 1 (stage 0 done)', 12 * MINUTE, () => {
      failOnCrash(from)
      if (stateDoc()?.State === 1) return 1
      seeOwn()
      return null
    }, [5000])
    step(`stage 0 done: ${launched.size} EmuHawks ran on the copies`)
    expect(launched.size, 'EmuHawks launched in stage 0').toBe(n)
    for (let id = 1; id <= n; id++) {
      for (const file of [path.join(config().romDir, `${HG}${id}.nds`), path.join(saveRamDir(), `${HG}${id}.SaveRAM`)]) {
        expect(fs.existsSync(file), `stage 0 did not make ${file}`).toBe(true)
      }
    }
    await shotAll('01-stage0-done', { admin })

    step(`run 1: every emulator reads its starters, then ${HG}2 is killed before any find`)
    launched.clear()
    await until(`${n} EmuHawks on ${HG}1..${n} and ${3 * n} SPID lines`, 5 * MINUTE, () => {
      failOnCrash(from)
      const roms = new Set(seeOwn().map((e) => e.rom))
      const read = spids(from).length
      return roms.size === n && read >= 3 * n ? read : null
    }, [2000])
    step(`stage 1 running: ${launched.size} EmuHawks`)
    const running = seeOwn()
    step(`own EmuHawks before the kill: ${JSON.stringify(running)}`)
    expect(running.length, `own EmuHawks found by command line before the first kill (the backend launches ${n})`).toBe(n)
    const run1 = mark()
    killOwn(`${HG}2`)
    const crash = await until('the crash line', 2 * MINUTE, () => messagesSince(run1, '').find((e) => CRASH.test(e.Message)) ?? null)
    step(`logged: ${crash.Message} / ${(crash.Exception ?? '').split(/\r?\n/).slice(0, 5).map((l) => l.trim()).join(' / ')}`)
    expect(crash.Exception ?? '', 'an HttpRequestException on the crash entry').toContain('HttpRequestException')
    await expect(card, 'the hunt card after the crash').toHaveCount(0, { timeout: 2 * MINUTE })
    await until('no EmuHawk of this run', 3 * MINUTE, () => (seeOwn().length === 0 ? true : null), [2000])
    const spidsAfterCrash = spids(from).length
    await watch('no EmuHawk of this run, no new SPID line and State still 1', MINUTE, () => {
      const own = seeOwn()
      if (own.length > 0) return `EmuHawk relaunched: ${JSON.stringify(own)}`
      if (spids(from).length !== spidsAfterCrash) return 'a new SPID line after the crash'
      const state = stateDoc()?.State
      return state === 1 ? null : `State is ${state}`
    })
    await shotAll('02-run1-stopped', { admin })

    step(`run 2: the hunt resumes stage 1; ${HG}1's Totodile preview is made shiny, and ${HG}1 is killed while it saves`)
    launched.clear()
    const run2 = await startHunt(admin)
    const forced = await forceTotodile(run2.from)
    const read = await until(`the SPID line for Totodile with PID ${forced.newPid} or ${forced.oldPid}`, 3 * MINUTE, () => {
      failOnCrash(run2.from)
      const pids = spids(run2.from).filter((x) => x.species === 158).map((x) => x.pid)
      return pids.includes(forced.newPid) ? 'forced' : pids.includes(forced.oldPid) ? 'original' : null
    }, [100])
    expect(read, `the bot read the original preview PID ${forced.oldPid}: the rewrite did not land before the read`).toBe('forced')
    killOwn(`${HG}1`)
    const recorded = STILL_RECORDED.exec(await until('the still-recorded line', 2 * MINUTE, () => {
      failOnCrash(run2.from)
      return messagesSince(run2.from, '').find((e) => STILL_RECORDED.test(e.Message))?.Message ?? null
    }))!
    step(`logged: ${recorded[0]}`)
    expect([recorded[1].toLowerCase(), recorded[2]], 'the still-recorded line').toEqual(['totodile', `${HG}1`])
    await until('PhaseStates State 3 with the find, before Cancel (the hunt then waits for its emulators and pauses 20 s)', 2 * MINUTE, () => {
      failOnCrash(run2.from)
      return stateDoc()?.State === 3 ? 3 : null
    }, [500])
    await cancelHunt(run2.card)
    await until('no EmuHawk of this run', 3 * MINUTE, () => (seeOwn().length === 0 ? true : null), [2000])
    step(`run 2 launched ${launched.size} EmuHawks`)
    await watch(`no EmuHawk of this run, no ${SS}1.nds and no crash`, MINUTE, () => {
      const own = seeOwn()
      if (own.length > 0) return `EmuHawk relaunched: ${JSON.stringify(own)}`
      if (fs.existsSync(path.join(config().romDir, `${SS}1.nds`))) return `stage 3 started: ${SS}1.nds exists`
      return messagesSince(run2.from, '').find((e) => CRASH.test(e.Message))?.Message ?? null
    })
    await shotAll('03-run2-stopped', { admin })

    step('run 2 records: the hunt state, the encounter row, and no caught record')
    step(`PhaseStates: ${JSON.stringify(mongo(`db.PhaseStates.findOne(${STATE}, { _id: 0, State: 1, PokemonData: 1 })`)).slice(0, 600)}`)
    const find = `{ ...${STATE}, State: 3, PokemonData: { $size: 1, $elemMatch: { 'PokemonData.PID': ${forced.newPid}, 'PokemonData.Species': 158, GameId: '1', Game: '${HG}' } } }`
    expect(mongo(`db.PhaseStates.countDocuments(${find})`), 'the hunt state holds State 3 and the one find').toBe(1)
    step(`${HG}1's Totodile rows: ${JSON.stringify(psql(config().pg, `SELECT "PID","IsShiny","Milestone" FROM encounters WHERE "GameFileName" = '${HG}1' AND "Species" = 158`))}`)
    await expect.poll(() => Number(psql(config().pg, `SELECT count(*) FROM encounters WHERE "GameFileName" = '${HG}1' AND "Milestone" = '1-1 Starters' ` +
      `AND "PID" = ${forced.newPid | 0} AND "Species" = 158 AND "IsShiny"`)[0]), { message: 'the shiny Totodile encounters row', timeout: MINUTE, intervals: [2000] }).toBe(1)
    expect(caughtCount(), 'a CaughtPokemon record: the save was not killed in time, so FlushSave ran').toBe(0)
    step('the find is in PhaseStates and encounters, and not in CaughtPokemon')
    await stopFollowing()
    await shutdown(frame, admin)
  } catch (e) {
    step(`FAILED: ${(e as Error).message.split('\n')[0]}`)
    throw e
  }
})
