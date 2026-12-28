// hgss-wild-trainer: a Run hunt on SoulSilver whose line crosses Youngster Joey's sight (docs/research/milestone-builder.md,
// "HeartGold and SoulSilver: a trainer's challenge during a navigator walk", R1). The bot stops at his speech, sends one
// message, parks in Waiting with only Resume and presses nothing; Resume during the speech parks again; the scenario wins,
// and Resume puts the hunt back on its line. The line has no grass, so no wild battle can end the seek first.
import * as fs from 'fs'
import { expect, test, type Page } from '@playwright/test'
import { backendLog, runMacro, settle, shotAll, step } from './driver'
import { X_ADDR, Y_ADDR } from './headbutt'
import { beatEveryTrainerButJoey, JOEY_TILE, speechThenWin } from './joey'
import {
  assertLocalStores, cancelEventAndBot, cardWindow, clockConfig, launchHgss, putMilestone, readRepel, RUN_FROM, saveOf, seen, shutdown, stageCopy,
  startFrame, startWild, subscribe, teardown, writeRepel, type Frame
} from './milestones'
import { RESUME } from './rs-training'
import { MINUTE, readTile } from './static'

const HANDLE = 'SS-Trainer'
const NAME = 'QA Trainer'
const Y_RANGE = 3
// Row 333 and column 552 below it are out of his sight, which covers row 332.
const START = { map: 34, x: 552, y: 335 }
const TO_START = [
  `M.Right.558.${X_ADDR};M.Up.353.${Y_ADDR};M.Right.559.${X_ADDR};M.Up.333.${Y_ADDR}`,
  `M.Left.552.${X_ADDR};M.Down.335.${Y_ADDR}`
]
const LINE = /^M\.Up\.332\.\d+(:\S+)?;M\.Down\.338\.\d+$/
const TRAINER_STOP = /\[Battle\] stopped: A trainer battle started on (\w+)\. (GameSnapshot .*)$/
const NOT_WILD = /Something other than a wild battle started\./

const tileNow = async (): Promise<typeof START> => {
  const { map, x, y } = await readTile()
  return { map, x, y }
}

test('hgss-wild-trainer: a trainer on the Run line parks the hunt at his speech, and Resume carries on', async () => {
  test.setTimeout(20 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'Pokemon SoulSilver.nds', save: 'hgss.qa-ss-route30' })
    clockConfig('2026-12-03T12:00:00')
    const admin = await startFrame(frame)
    // No location, so the hunt starts where the player stands, with no walk to an anchor.
    const rows = [{ name: 'Pidgey', speciesId: 16, amount: 1, formCode: 'pidgey', requireSpecificForm: false }]
    expect((await putMilestone({ game: 'HGSS', name: NAME, location: null, gameFiles: [HANDLE], archived: false, pokemon: rows })).status, `${NAME} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: NAME, gameName: HANDLE, followsHunt: false })).status, `subscribe ${NAME}`).toBe(200)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `HGSS — ${NAME} (${HANDLE})`) }
    const card = await launchHgss(admin, HANDLE, { clock: true })
    await beatEveryTrainerButJoey()
    await writeRepel(250)
    for (const macro of TO_START) await runMacro(macro)
    expect(await tileNow(), 'the walk to the run line').toEqual(START)
    await writeRepel(0)
    expect(await readRepel(), 'the Repel steps after the write').toBe(0)
    await shotAll('01-on-the-line', pages)

    const runStart = await startWild(card, { phase: NAME, mode: 'Run', xRange: 0, yRange: Y_RANGE })
    const criterion = '"the Run hunt stops for the trainer"'
    const stopLine = (await seen(TRAINER_STOP, 1, 2 * MINUTE)).line
    const [, map, state] = TRAINER_STOP.exec(stopLine)!
    expect(map, `${criterion}: the sentence's map`).toBe('R30')
    expect(state, `${criterion}: the script on screen`).toMatch(/Screen = FieldTask\b.*Script = 3739\b/)
    const at = backendLog().indexOf(stopLine)
    const from = RUN_FROM.exec(backendLog().slice(0, at).filter((l) => RUN_FROM.test(l)).at(-1)!)!
    expect([Number(from[1]), Number(from[2])], `${criterion}: the seek's start`).toEqual([START.x, START.y])
    expect(from[3], `${criterion}: the run line`).toMatch(LINE)
    const parks = await speechThenWin(card, pages, runStart, at, criterion)

    const seeks = backendLog().filter((l) => RUN_FROM.test(l)).length
    await card.getByRole('button', { name: 'Run', exact: true }).click()
    step('Resume after the win')
    const next = RUN_FROM.exec((await seen(RUN_FROM, seeks + 1, MINUTE, { waiting: true })).line)!
    expect([Number(next[1]), Number(next[2])], '"the hunt carries on": from the stop\'s tile').toEqual([JOEY_TILE.x, JOEY_TILE.y])
    expect(next[3], '"the hunt carries on": on the same line').toMatch(LINE)
    await settle(20_000, 'negative check: no second stop, and no 15 s stop on the resumed line')
    const log = backendLog()
    expect(log.filter((l) => TRAINER_STOP.test(l)), '"no second stop"').toHaveLength(1)
    expect(log.filter((l) => RESUME.test(l)).length, '"Resume after the win": a second park').toBe(parks)
    expect(log.filter((l) => NOT_WILD.test(l)), 'the 15 s stop it replaces').toEqual([])
    await shotAll('04-resumed', pages)

    await cancelEventAndBot(card)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), 'the SaveRAM differs from its .bak').toBe(true)
    step('SaveRAM equals .bak')
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
