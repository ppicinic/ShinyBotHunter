import { createHash } from 'crypto'
import * as fs from 'fs'
import * as path from 'path'
import { expect } from '@playwright/test'
import { backendLog, dropStaged, mongo, psql, readMemory, readU16, readU32, recordStaged, repoDir, sendCheatKeyByPipe, sleep, step } from './driver'
import { decodeMon, MON_SIZE, type Mon } from './egg-pid'
import { config, saveOf } from './milestones'
import { discordMessages } from './rs-training'
import { MINUTE } from './static'

export type Foe = { species: number; name: string; level: number }

const CHEATS = path.join(repoDir, 'ShinyBotHunter.Qa', 'Cheats', 'hgss-usa-rev0')
const cheatTarget = (handle: string): string => path.join(path.dirname(path.dirname(saveOf(handle))), 'Cheats', `${handle}.cht`)
const byte = (value: number): string => value.toString(16).toUpperCase().padStart(2, '0')
const cheatText = ({ species, level }: Foe): string =>
  ['wild-shiny.cht', 'wild-species.cht'].map((file) => fs.readFileSync(path.join(CHEATS, file), 'utf8').replace(/\r\n/g, '\n')).join('')
    .replace('{species}', byte(species)).replace('{level}', byte(level))

export async function armCheat(foe: Foe): Promise<void> {
  const sites = cheatText(foe).trim().split('\n').map((line) => line.split('\t').slice(0, 3).map((field) => parseInt(field, 16)))
  const read = (): Promise<number[]> => Promise.all(sites.map(([addr]) => readU16(addr)))
  await expect.poll(read, { message: 'the patch sites at launch', timeout: MINUTE, intervals: [500] }).toEqual(sites.map(([, , original]) => original))
  await sendCheatKeyByPipe('arm the cheat')
  await expect.poll(read, { message: 'the patch sites once armed', timeout: 10_000, intervals: [250] }).toEqual(sites.map(([, patched]) => patched))
  step(`cheat armed: every wild Pokémon is a shiny ${foe.name} Lv ${foe.level}`)
}

const ownCaught = (handle: string): string => `{ GameFileName: ${JSON.stringify(handle)} }`
const ownRows = (handle: string): string => `FROM encounters WHERE "GameFileName" = '${handle}'`
const ownCounts = (handle: string): string => `FROM encounter_counts WHERE "GameFileName" = '${handle}'`
const stagedLines = (handle: string, foe: Foe): string[][] => [
  ['file', cheatTarget(handle), createHash('sha256').update(cheatText(foe)).digest('hex')],
  ['named', 'mongo', `CaughtPokemon ${ownCaught(handle)}`],
  ['named', 'postgres', `${ownRows(handle)}; ${ownCounts(handle)}`]
]

export function stageAutoCatch(handle: string, foe: Foe): void {
  const caught = mongo(`db.CaughtPokemon.countDocuments(${ownCaught(handle)})`)
  const rows = Number(psql(config().pg, `SELECT count(*) ${ownRows(handle)}`)[0])
  if (caught + rows > 0) throw new Error(`refusing to start; remove these by hand first: ${caught} CaughtPokemon documents and ${rows} encounters rows of ${handle}`)
  for (const line of stagedLines(handle, foe)) recordStaged(...line)
  fs.writeFileSync(cheatTarget(handle), cheatText(foe))
  step(`cheat installed as ${cheatTarget(handle)}`)
}

export function cleanUp(handle: string, foe: Foe): void {
  const [cheat, caught, rows] = stagedLines(handle, foe)
  fs.rmSync(cheatTarget(handle), { force: true })
  dropStaged(...cheat)
  const docs = mongo(`db.CaughtPokemon.deleteMany(${ownCaught(handle)}).deletedCount`)
  dropStaged(...caught)
  const deleted = psql(config().pg, `WITH d AS (DELETE ${ownRows(handle)} RETURNING 1), c AS (DELETE ${ownCounts(handle)} RETURNING 1) SELECT (SELECT count(*) FROM d), (SELECT count(*) FROM c)`)[0]
  dropStaged(...rows)
  step(`cleanup: cheat removed, ${docs} CaughtPokemon documents and ${deleted} encounters|encounter_counts rows of ${handle} deleted`)
}

export async function checkRecords(handle: string, foe: Foe): Promise<number[]> {
  const battles = battlesOf()
  const read = (): string[][] => psql(config().pg, `SELECT "PID", "Species", "IsShiny" ${ownRows(handle)} ORDER BY "Timestamp"`).map((row) => row.split('|'))
  await expect.poll(() => read().map(([, species, shiny]) => `${species} ${shiny}`), { message: 'one encounters row a battle', timeout: MINUTE, intervals: [1000] })
    .toEqual(battles.map(() => `${foe.species} t`))
  const pids = read().map(([pid]) => Number(pid) >>> 0)
  const sorted = (values: number[]): number[] => [...values].sort((a, b) => a - b)
  await expect.poll(() => sorted(mongo(`db.CaughtPokemon.find(${ownCaught(handle)}).toArray().map((d) => Number(d.Pokemon.PID))`)),
    { message: 'CaughtPokemon holds the caught shinies and no other', timeout: MINUTE, intervals: [2000] })
    .toEqual(sorted(pids.filter((_, i) => battles[i].end?.kind === 'Caught')))
  return pids
}

export const oneMessage = (since: string, text: string): Promise<void> =>
  expect.poll(async () => (await discordMessages(since, text)).length, { message: `one Discord message "${text}"`, timeout: MINUTE, intervals: [5000] }).toBe(1)

const withAccent = (line: string): string => line.replace(/Pok.{1,2}mon/g, 'Pokémon')
export const FOE = /(\S+), isShiny: (True|False)\s*$/
const TURN = /\[AutoCatch\] Turn \d+: ours (\d+)\/\d+ HP, wild (\d+)\/(\d+) HP, status 0x([0-9A-F]+); (\w+ -?\d+): (.*?)\s*$/
const THROW = /\[AutoCatch\] Throw \d+: (.+), catch value (\d+), did not read: (.+); (caught|not caught)\s*$/
export const END = /\[Battle\] Auto-catch ended, (\w+): (.*?)\s*$/

// `action` is the action and its slot, from 0: "Switch 3", "Move 0"; "Throw -1" has no slot.
export type Turn = { ourHp: number; wildHp: number; wildMaxHp: number; status: number; action: string; why: string }
export type Battle = { name: string; shiny: boolean; turns: Turn[]; throws: { ball: string; value: number; caught: boolean }[]; end?: { kind: string; sentence: string } }

export function battlesOf(log = backendLog()): Battle[] {
  const starts = log.flatMap((line, i) => (FOE.test(line) ? [i] : []))
  return starts.map((start, i) => {
    const lines = log.slice(start, starts[i + 1]).map(withAccent)
    const all = (pattern: RegExp): string[][] => lines.flatMap((line) => { const m = pattern.exec(line); return m ? [m.slice(1)] : [] })
    const [[name, shiny]] = all(FOE)
    return {
      name, shiny: shiny === 'True',
      turns: all(TURN).map(([ourHp, wildHp, wildMaxHp, status, action, why]) =>
        ({ ourHp: Number(ourHp), wildHp: Number(wildHp), wildMaxHp: Number(wildMaxHp), status: parseInt(status, 16), action, why })),
      throws: all(THROW).map(([ball, value, , result]) => ({ ball, value: Number(value), caught: result === 'caught' })),
      end: all(END).map(([kind, sentence]) => ({ kind, sentence }))[0]
    }
  })
}

export const stepsOf = (battle: Battle): string[] => battle.turns.map((t) => t.action).filter((a, i, all) => a !== all[i - 1])

const ANCHOR = 0x021d4158
const TASK_QUEUE = 0x021d1124
const BAG_TASK = 0x02222671
const TASK_SIZE = 0x1c
const TASKS = 160
const WILD_BATTLER = 0x25eec
const inRam = (p: number): boolean => p >= 0x02000000 && p < 0x02400000
const at = async (p: number, offset: number): Promise<number> => (inRam(p) ? readU32(p + offset) : 0)

export const wildBattler = async (): Promise<number> => (await readU32(ANCHOR)) + WILD_BATTLER

export async function fieldFree(): Promise<boolean> {
  const fsys = await readU32(ANCHOR)
  return (await at(await at(fsys, 0), 4)) === 0 && (await at(fsys, 0x10)) === 0 && (await at(fsys, 0x6c)) === 1
}

async function bagScreen(): Promise<string> {
  const tasks = await at(await readU32(TASK_QUEUE), 0x24)
  if (!inRam(tasks)) return ''
  const half = (TASKS / 2) * TASK_SIZE
  const all = Buffer.concat([await readMemory(tasks, half), await readMemory(tasks + half, half)])
  const bag = Array.from({ length: TASKS }, (_, i) => i * TASK_SIZE).find((task) => all.readUInt32LE(task + 0x14) === BAG_TASK)
  if (bag === undefined) return ''
  const data = all.readUInt32LE(bag + 0x10)
  const args = await at(data, 0)
  return inRam(args) ? `bag ${(await readMemory(data + 0x114a, 1))[0]} page ${(await readMemory(args + 0x2e, 1))[0] + 1}` : ''
}

async function battleScreen(): Promise<string | null> {
  const app = await at(await at(await readU32(ANCHOR), 0), 4)
  if ((await at(app, 0x0c)) !== 12) return null
  const ctx = await at(await at(app, 0x1c), 0x30)
  if (!inRam(ctx)) return ''
  const read = await readMemory(ctx, 0x17c)
  const getter = read.readUInt32LE(0x178)
  if (read.readUInt32LE(0x08) === 22 && read.readUInt32LE(0xb0) === 11 && inRam(getter)) return `catch ${await readU32(getter + 0x28)}`
  return read[0] === 8 ? bagScreen() : ''
}

export const NICKNAME = 'catch 19'
export const POKEDEX_PAGE = 'catch 13'
export type Screen = { what: string; from: number; to: number }

// `from` is the read before a screen was first seen and `to` the one after it was last seen: `to - from` is never under the time it was up.
export function watchScreens(): () => Promise<Screen[]> {
  const screens: Screen[] = []
  let watching = true
  const watch = (async () => {
    let open: Screen | null = null
    let before = Date.now()
    while (watching) {
      const start = Date.now()
      const what = await battleScreen()
      if (open && open.what !== what) {
        open.to = Date.now()
        step(`screen: ${open.what} for at most ${open.to - open.from} ms`)
        open = null
      }
      if (!open && what) screens.push((open = { what, from: before, to: Date.now() }))
      before = start
      await sleep(what === null ? 250 : 10)
    }
  })()
  watch.catch(() => undefined)
  return async () => {
    watching = false
    await watch
    return screens
  }
}

export function savedGame(file: string): { counter: number; party: Mon[]; balls: number[][]; holds: (pid: number) => boolean } {
  const save = fs.readFileSync(file)
  const copies = [0, 0x40000].filter((c) => save.readUInt32LE(c + 0xf620) === 0x20060623)
  expect(copies.length, `${file}: no copy holds the footer magic`).toBeGreaterThan(0)
  const live = copies.reduce((a, c) => (save.readUInt32LE(c + 0xf618) > save.readUInt32LE(a + 0xf618) ? c : a))
  const pocket = Array.from({ length: 24 }, (_, i) => live + 0xd04 + 4 * i).map((ball) => [save.readUInt16LE(ball), save.readUInt16LE(ball + 2)])
  return {
    counter: save.readUInt32LE(live + 0xf618),
    party: Array.from({ length: save[live + 0x94] }, (_, i) => live + 0x98 + i * MON_SIZE).map((mon) => decodeMon(save.subarray(mon, mon + MON_SIZE))),
    balls: pocket.filter(([item]) => item !== 0),
    holds: (pid) => {
      const bytes = Buffer.alloc(4)
      bytes.writeUInt32LE(pid)
      for (let i = save.indexOf(bytes); i !== -1 && i + MON_SIZE <= save.length; i = save.indexOf(bytes, i + 1)) {
        if (decodeMon(save.subarray(i, i + MON_SIZE)).checksumValid) return true
      }
      return false
    }
  }
}
