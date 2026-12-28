// docs/specs/navigator-cut.md, QA. Every walk but the first stays on Route 35: a cut tree is back once its map loads again.
// The one uncaught milestone row keeps a hunt going after its walk, until the scenario cancels it.
import { randomUUID } from 'crypto'
import * as fs from 'fs'
import * as path from 'path'
import { expect, test } from '@playwright/test'
import { backendLines, backendLog, readMemory, runDir, sha256, shotAll, step } from './driver'
import {
  assertLocalStores, cancelBot, clockConfig, importPhases, launchHgss, saveOf, seen, shutdown, stageCopy, startFrame, startWild, teardown, type Frame
} from './milestones'
import { BATTLE, cancelHunt, CLOCK, CUT_IS, cutsIn, NO_TREE, saveData } from './phone-stones'
import { writeLogged } from './rs-training'
import { MINUTE, readTile } from './static'

const HANDLE = 'HG-CutWalk'
const SOUTH = { name: 'QA Cut South', map: 39, x: 366, y: 268 }
const NORTH = { name: 'QA Cut North', map: 39, x: 378, y: 261 }
const HIVE_BADGE = 0x02
const NO_FACING = 5

const ROUTE = /\[Navigator\] Return path found: (.*)$/
const SEGMENT = /\[Navigator\] Segment \d+: /
const CUT_STEP = /\[Navigator\] Cut: /
const CUT_SCRIPT = /the Cut script/
const ARRIVED = /\[Navigator\] Clearing navigation path \(arrived back at start\)/

const milestone = ({ name, map, x, y }: typeof SOUTH): object => ({
  _id: { $binary: { base64: Buffer.from(randomUUID().replace(/-/g, ''), 'hex').toString('base64'), subType: '04' } },
  GameName: 'HGSS', Name: name, IsStatic: false, Location: null, GameFiles: [HANDLE], Archived: false,
  Pokemon: [{ Name: 'Yanma', SpeciesId: 193, Amount: 1, FormCode: '', RequireSpecificForm: false }],
  Anchor: { Anchor: { Map: map, X: x, Y: y, XRange: 0, YRange: 0 }, Facing: NO_FACING }
})

const cutIs = (lines: string[]): string[][] => lines.map((l) => CUT_IS.exec(l)).filter((m) => m !== null).map((m) => {
  step(m[0].trim())
  return m.slice(1, 4)
})

test('hgss-nav-cut: the tree cut, walked through while gone, and gone round without the badge', async () => {
  test.setTimeout(20 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-cut' })
    const staged = sha256(saveOf(HANDLE))
    clockConfig(CLOCK)
    const file = path.join(runDir, 'cut-milestones.json')
    fs.writeFileSync(file, JSON.stringify([SOUTH, NORTH].map(milestone)))
    expect(importPhases(file).length, `${SOUTH.name} or ${NORTH.name} exists and this run did not make it`).toBe(2)
    const admin = await startFrame(frame)
    const card = await launchHgss(admin, HANDLE, { clock: true })
    const walk = async (n: number, to: typeof SOUTH): Promise<string[]> => {
      const from = backendLog().length
      await startWild(card, { phase: to.name, mode: 'Spin' })
      await seen(ARRIVED, n, 5 * MINUTE)
      const lines = backendLog().slice(from)
      await cancelHunt(card)
      const { map, x, y } = await readTile()
      expect({ map, x, y }, `walk ${n} ends on ${to.name}`).toEqual({ map: to.map, x: to.x, y: to.y })
      await shotAll(`0${n}-walk`, { admin })
      expect(cutIs(lines), `walk ${n}: what the navigator read of Cut`).toEqual([['available', 'yes', 'yes']])
      return lines
    }

    expect(cutsIn(await walk(1, SOUTH)).length, 'walk 1: the cuts').toBe(1)
    const back = await walk(2, NORTH)
    const cutsBack = cutsIn(back).length
    const read = back.filter((l) => NO_TREE.test(l)).length
    const battle = back.slice(0, back.findIndex((l) => CUT_STEP.test(l))).some((l) => BATTLE.test(l))
    step(`walk 2: ${battle ? 'a' : 'no'} battle came before the tree, which ${cutsBack > 0 ? 'was cut again' : 'was gone'}`)
    if (battle) expect(cutsBack + read, 'walk 2, a battle first: neither a cut nor a tree read as gone').toBeGreaterThan(0)
    else expect([cutsBack, read], 'walk 2, no battle first: cuts, and trees read as gone').toEqual([0, 1])

    const gone = await walk(3, SOUTH)
    expect(gone.filter((l) => NO_TREE.test(l)).length, 'walk 3: the tree read as gone').toBe(1)
    expect([cutsIn(gone).length, gone.filter((l) => CUT_SCRIPT.test(l)).length], 'walk 3: cuts, and lines of the Cut script').toEqual([0, 0])

    const badges = (await saveData()) + 0x8e
    await writeLogged('the Hive Badge cleared', badges, Buffer.from([(await readMemory(badges, 1))[0] & ~HIVE_BADGE]))
    const from = backendLog().length
    await startWild(card, { phase: NORTH.name, mode: 'Spin' })
    const route = ROUTE.exec((await seen(ROUTE, 4, MINUTE)).line)![1]
    await expect.poll(() => backendLines(SEGMENT, from).length, { timeout: MINUTE, intervals: [250] }).toBeGreaterThan(0)
    await cancelHunt(card)
    const round = backendLog().slice(from)
    expect(cutIs(round), 'walk 4: what the navigator read of Cut').toEqual([['not available', 'yes', 'no']])
    expect(route, 'walk 4: the Route 35 gatehouse').toContain('map=60(')
    expect(route, 'walk 4: the Route 36 gatehouse').toContain('map=62(')
    expect(round.filter((l) => CUT_STEP.test(l)), 'walk 4: a Cut step').toEqual([])

    await cancelBot(card)
    expect(sha256(saveOf(HANDLE)), 'the SaveRAM is not the staged save: the game was saved').toBe(staged)
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
