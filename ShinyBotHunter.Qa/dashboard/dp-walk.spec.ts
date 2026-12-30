import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLines, clearMacro, dashboardState, readMemory, readU32, runMacro, shotAll, step } from './driver'
import {
  anchoredMilestone, checkBattle, FIELD_SYSTEM, GAME, movementCommand, OVER, START, waitDp, walkTo, WALK_BATTLE, WALKING, withHunt
} from './dp-wild'
import { dpptVariant, readScreen, readTile, type Tile } from './dppt-starter'
import { cancelBot } from './milestones'
import { discordMessages } from './rs-training'
import { cancelEventAndBot, startWild, writeBytes } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

const VARIANT = dpptVariant(['walk', 'gate', 'pt'] as const)

const MAP_CHECK = `.${GAME.mapCheck}.`
const SANDGEM_AREA = '3.334.342.343.344.345.391.392.411.418.467'
const HOLD = ':H.B.1'
const warp = (run: string, ids: string): string => `M.${run}${MAP_CHECK}${ids}${HOLD}`

const RUNNING = [90, 91]
const WALKING_STEPS = [12, 13, 14, 15]
const ROUNDS = 5

const UP = { name: `QA ${GAME.flavor} Center Upstairs`, tile: { map: 421, x: 3, y: 10 }, warps: [warp(`Up.842.${GAME.zPosition}`, '420'), warp(`Left.1.${GAME.xPosition}`, '421')] }
const DOWN = { name: `QA ${GAME.flavor} Far Grass`, tile: { map: 342, x: 138, y: 843 }, warps: [warp(`Left.1.${GAME.xPosition}`, '420'), warp(`Down.13.${GAME.zPosition}`, SANDGEM_AREA)] }
const PERSON = { name: `QA ${GAME.flavor} Person`, tile: { map: 420, x: 13, y: 10 } }

const SANDGEM = { name: 'QA DP Sandgem', tile: { map: 418, x: 177, y: 843 }, warps: [] }
const ROUTE_208 = { name: 'QA DP Route 208', tile: { map: 354, x: 447, y: 726 }, warps: [warp('Left.453.35450736', '109'), warp('Left.0.35450736', '354')] }
const HEARTHOME = { name: 'QA DP Hearthome', tile: { map: 86, x: 454, y: 726 }, warps: [warp('Right.448.35450736', '109'), warp('Right.11.35450736', '86')] }
const CENTER_DOOR = [177, 842, 420, 0]
const HEARTHOME_WARP = [86, 14]

const u16s = (values: number[]): Buffer => Buffer.from(Uint16Array.from(values).buffer)

function checkMacros(name: string, lines: string[], warps: string[]): void {
  const runs = lines.flatMap((l) => WALKING.exec(l)?.[4] ?? []).filter((macro) => macro !== '(null)').flatMap((macro) => macro.split(';'))
  expect(runs.filter((r) => !r.endsWith(HOLD)), `${name}: every run of every macro holds B; the runs: ${runs.join(' ')}`).toEqual([])
  expect([...new Set(runs.filter((r) => r.includes(MAP_CHECK)))], `${name}: the warps, in order`).toEqual(warps)
}

function checkWalkBattles(name: string, lines: string[]): boolean {
  const starts = lines.flatMap((l, i) => (WALK_BATTLE.test(l) ? [i] : []))
  const met = starts.map((start, i) => lines.slice(start, starts[i + 1]))
  met.forEach((b, i) => checkBattle(b, i + 1))
  const resumed = met.filter((b) => b.slice(b.findIndex((l) => OVER.test(l))).some((l) => WALKING.test(l))).length
  step(`${name}: ${met.length} battles on the walk, ${resumed} with a new walking line after them`)
  return resumed > 0
}

async function pointCenterDoorAt(destination: number[]): Promise<void> {
  const events = await readU32((await readU32(FIELD_SYSTEM)) + 0x14)
  const at = (await readMemory(events, 0x2000)).indexOf(u16s(CENTER_DOOR))
  expect(at, `the Pokémon Center's door ${CENTER_DOOR.join(', ')} in the map's event list`).toBeGreaterThan(-1)
  await writeBytes(events + at + 4, u16s(destination))
  step(`the Pokémon Center's door leads to map ${destination[0]}, warp ${destination[1]}`)
}

if (VARIANT !== 'gate') {
  test(`${GAME.handle}-Walk: from the grass to the Pokémon Center's second floor and back, through a battle, then stopped by a person`, async () => {
    test.setTimeout(20 * MINUTE)
    const handle = `${GAME.handle}-Walk`
    const before = (): void => [UP, DOWN, PERSON].forEach(({ name, tile }) => anchoredMilestone(handle, name, tile))
    await withHunt(handle, GAME.rom, { before }, async (s) => {
      await shotAll('01-launched', s.pages)
      const onRoute201: number[] = []
      const elsewhere: string[] = []
      const sample = async (): Promise<void> => {
        const { tile } = await readScreen(GAME.flavor)
        const command = await movementCommand()
        if (!tile || command === null) return
        if (tile.map === START.map) onRoute201.push(command)
        else elsewhere.push(`${tile.map}:${command}`)
      }

      let battled = false
      for (let round = 1; round <= ROUNDS && !battled; round++) {
        for (const { name, tile, warps } of [UP, DOWN]) {
          const lines = await walkTo(s, name, tile, sample)
          checkMacros(name, lines, warps)
          battled = checkWalkBattles(name, lines) || battled
          if (round === 1) await shotAll(tile === UP.tile ? '02-upstairs' : '03-back-on-the-grass', s.pages)
        }
      }
      expect(battled, `a battle on the walk, and the walk planned again after it, in ${ROUNDS} rounds`).toBe(true)
      step(`the movement commands off Route 201, as map:command: ${elsewhere.join(' ')}`)
      step(`the movement commands on Route 201: ${onRoute201.join(' ')}`)
      expect(onRoute201.filter((c) => RUNNING.includes(c)).length, 'running steps left or right on Route 201').toBeGreaterThan(0)
      expect(onRoute201.filter((c) => WALKING_STEPS.includes(c)), 'no walking step on Route 201: B was held in the game').toEqual([])

      const at = await startWild(s.card, { mode: 'Spin' }, undefined, { milestone: PERSON.name, target: 'PhaseTarget' })
      await waitDp(/\[Navigator\] walking to .+, now to Sandgem Town, indoors \(13, 10\), /, 1, 5 * MINUTE, 'the walk to the person\'s tile, inside the Pokémon Center')
      await expect.poll(async () => {
        const state = (await dashboardState())?.eventState
        if (state === 'Complete') throw new Error('the walk reached (13, 10): the person who stands there in the spike is absent')
        return state
      }, { message: 'the walk parks in front of the person', timeout: 90_000, intervals: [1000] }).toBe('Waiting')
      const sentence = /\[Navigator\] stopped: (.+ then press Resume\.) \(/.exec(backendLines(/\[Navigator\] stopped: /)[0])![1]
      const told = new RegExp(`^${handle}: the walk stopped\\. Stuck walking to Sandgem Town, indoors \\(13, 10\\): the player stands on Sandgem Town, indoors \\((\\d+), (\\d+)\\), free to move, `
        + 'and has not got any further for 20 s\\. Walk the player on by hand, then press Resume\\.$').exec(sentence)
      expect(told, `the stop's sentence: ${sentence}`).not.toBeNull()
      const [x, y] = told!.slice(1).map(Number)
      expect(await readTile(GAME.flavor), 'the tile the stop names').toEqual({ map: PERSON.tile.map, x, y })
      expect(Math.abs(x - PERSON.tile.x) + Math.abs(y - PERSON.tile.y), `(${x}, ${y}) is beside the person`).toBe(1)
      await shotAll('04-stopped', s.pages)
      const messages = (): Promise<string[]> => discordMessages(at, `${handle}: the walk stopped`)
      await expect.poll(async () => (await messages()).length, { message: 'the stop on Discord (is the backend logged into Discord?)', timeout: MINUTE, intervals: [5000] }).toBeGreaterThan(0)

      await cancelEventAndBot(s.card)
      expect(fs.readFileSync(saveOf(handle)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
      const sent = await messages()
      expect(sent.map((m) => m.endsWith(sentence)), `one message, with the stop's sentence: ${JSON.stringify(sent)}`).toEqual([true])
      await shutdown(s.frame, s.admin)
    })
  })
} else {
  test('D-Gate: through Hearthome\'s gatehouse to Route 208 and back, two areas of the split overworld', async () => {
    test.setTimeout(12 * MINUTE)
    const handle = 'D-Gate'
    const before = (): void => [SANDGEM, ROUTE_208, HEARTHOME].forEach(({ name, tile }) => anchoredMilestone(handle, name, tile))
    await withHunt(handle, GAME.rom, { before }, async (s) => {
      const walk = async ({ name, tile, warps }: { name: string; tile: Tile; warps: string[] }): Promise<void> =>
        checkMacros(name, await walkTo(s, name, tile), warps)
      await walk(SANDGEM)

      await pointCenterDoorAt(HEARTHOME_WARP)
      await runMacro(warp('Up.842.35450744', '86'))
      await clearMacro()
      await expect.poll(() => readScreen('DP'), { message: 'the player free on Hearthome\'s side of the gatehouse', timeout: 30_000, intervals: [250] })
        .toEqual({ screen: 'FieldFree', tile: HEARTHOME.tile })
      await shotAll('01-hearthome', s.pages)

      await walk(ROUTE_208)
      await shotAll('02-route-208', s.pages)
      await walk(HEARTHOME)
      await shotAll('03-back-in-hearthome', s.pages)
      await cancelBot(s.card)
      expect(fs.readFileSync(saveOf(handle)).equals(s.staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
      await shutdown(s.frame, s.admin)
    })
  })
}
