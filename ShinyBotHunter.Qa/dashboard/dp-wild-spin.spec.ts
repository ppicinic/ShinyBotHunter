import { expect, test } from '@playwright/test'
import { fleeTen, START } from './dp-wild'
import { dpptVariant } from './dppt-starter'
import { SPIN_LINE } from './rs-wild'
import { MINUTE } from './static'

const TURNS = ['Up', 'Left', 'Down', 'Right']
const GAMES = {
  d: { handle: 'D-WildSpin', rom: 'D-Starter.nds' },
  p: { handle: 'P-WildSpin', rom: 'P-Starter.nds' },
  pt: { handle: 'Pt-WildSpin', rom: 'Pt-Starter.nds' }
}
const { handle, rom } = GAMES[dpptVariant(['d', 'p', 'pt'] as const)]

test(`${handle}: ten battles by Spin on Route 201, each fled with one checked touch, the turns in order on one tile`, async () => {
  test.setTimeout(15 * MINUTE)
  const { log, tile } = await fleeTen(handle, rom, { mode: 'Spin' })
  for (const line of log.filter((l) => SPIN_LINE.test(l))) {
    const [, facing, macro] = SPIN_LINE.exec(line)!
    const from = TURNS.indexOf(facing) + 1
    expect(macro, `the turns Up, Left, Down, Right, starting after ${facing}`).toBe([...TURNS.slice(from), ...TURNS.slice(0, from)].map((d) => `T.${d};W.5`).join(';'))
  }
  expect(tile, 'the tile between the cancels is the start tile').toEqual(START)
})
