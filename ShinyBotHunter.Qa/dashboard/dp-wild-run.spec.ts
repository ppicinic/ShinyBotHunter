import { expect, test } from '@playwright/test'
import { step } from './driver'
import { fleeTen, GAME, movementCommand, START } from './dp-wild'
import { RUN_FROM } from './rs-wild'
import { MINUTE } from './static'

const HANDLE = `${GAME.handle}-WildRun`
const COLUMNS = [146, 147, 148]
const MACRO = `M.Right.148.${GAME.xPosition}:H.B.1;M.Left.146.${GAME.xPosition}`
const RUNNING_LEFT = 90
const RUNNING_RIGHT = 91
const WALKING = [12, 13, 14, 15]

test(`${HANDLE}: ten battles by Run on Route 201, x range 1, B held, the player running and never off the line`, async () => {
  test.setTimeout(15 * MINUTE)
  const commands: number[] = []
  const { log, tile } = await fleeTen(HANDLE, GAME.rom, { mode: 'Run', xRange: 1 }, async () => {
    const command = await movementCommand()
    if (command !== null) commands.push(command)
  })
  step(`the movement commands read during the seeks: ${commands.join(' ')}`)
  for (const line of log.filter((l) => RUN_FROM.test(l))) {
    const [, x, y, macro] = RUN_FROM.exec(line)!
    expect([COLUMNS.includes(Number(x)), Number(y), macro], `the seek from (${x}, ${y}) is on the line, with its macro`).toEqual([true, START.y, MACRO])
  }
  expect([commands.includes(RUNNING_LEFT), commands.includes(RUNNING_RIGHT)], 'the player ran both ways').toEqual([true, true])
  expect(commands.filter((c) => WALKING.includes(c)), 'no walking step: B was held').toEqual([])
  expect(tile && [tile.map, COLUMNS.includes(tile.x), tile.y], 'the tile between the cancels is on the line').toEqual([START.map, true, START.y])
})
