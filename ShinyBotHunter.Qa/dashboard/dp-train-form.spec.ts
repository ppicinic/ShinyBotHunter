import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLines, dashboardState, rest, settle, shotAll } from './driver'
import { anchoredMilestone, GAME, MILESTONE, START, waitDp, WALKING, withHunt } from './dp-wild'
import { dpptVariant, readScreen, readTile } from './dppt-starter'
import { ACTION, cancelEventAndBot, startWild } from './rs-wild'
import { MINUTE, saveOf, shutdown } from './static'

const PLATINUM = dpptVariant(['d', 'pt'] as const) === 'pt'
const HANDLE = `${GAME.handle}-TrainForm`
const NO_WAY = `QA ${GAME.flavor} Mountainside`
const NO_WAY_TILE = { map: 211, x: 12, y: 36 }
const NO_WAY_PLACE = `${PLATINUM ? 'Mt. Coronet Outside South' : 'Mt. Coronet South Mountainside'} (12, 36)`

const NO_PICKUP = PLATINUM ? 'Platinum has no Pickup yet.' : 'Diamond and Pearl have no Pickup yet.'
const WARNING = `No way on foot to a Pokémon Center and back from ${NO_WAY_PLACE}. When a heal is due, the hunt stops and waits for you.`
const STOP = /\[Navigator\] stopped: (.+ then press Resume\.)/
const STOP_SENTENCE = `${HANDLE}: the walk stopped. No way on foot from Route 201 (147, 844) to ${NO_WAY_PLACE} is known. ` +
  'Walk the player to the hunting spot by hand, then press Resume.'

test(`${HANDLE}: the training fields, Pickup greyed with its reason, the amber line, and a Run with the line showing`, async () => {
  test.setTimeout(20 * MINUTE)
  await withHunt(HANDLE, GAME.rom, { before: () => anchoredMilestone(HANDLE, NO_WAY, NO_WAY_TILE) }, async ({ card, pages, staged, frame, admin }) => {
    const select = (param: string) => card.getByTestId(`param-${param}`).locator('select')
    const warning = card.getByTestId('center-warning')
    const expectFields = async (trainType: string, shown: string[]): Promise<void> => {
      await select('TrainType').selectOption(trainType)
      for (const param of ['TargetLevel', 'SwitchSlot', 'Pickup']) {
        await expect(card.getByTestId(`param-${param}`), `${param} with Train Type ${trainType}`).toHaveCount(shown.includes(param) ? 1 : 0)
      }
    }
    await shotAll('01-launched', pages)

    await select('PhaseName').selectOption(MILESTONE)
    const trainTypes = select('TrainType').locator('option')
    await expect(trainTypes, 'the Train Type choices, none with a reason').toHaveText(['None', 'Standard', 'Switch'])
    for (const option of await trainTypes.all()) await expect(option, 'a Train Type choice is not greyed').toBeEnabled()
    await expectFields('None', [])
    await expect(warning, 'no line with Train Type None').toHaveCount(0)
    await expectFields('Switch', ['TargetLevel', 'SwitchSlot', 'Pickup'])
    await expectFields('Standard', ['TargetLevel', 'Pickup'])
    await select('TargetType').selectOption('NoTarget')
    await expect(select('TargetType'), 'No Target is picked with Standard').toHaveValue('NoTarget')

    const pickup = card.getByTestId('param-Pickup')
    await expect(pickup.locator('label'), 'the Pickup label carries its reason').toHaveText(`Pickup (${NO_PICKUP})`)
    await expect(pickup.locator('input[type="checkbox"]'), 'the Pickup box is greyed').toBeDisabled()
    const refused = await rest('POST', 'bot/startAction/0', {
      EventName: ACTION, PhaseName: MILESTONE, TargetType: 'NoTarget', EncounterType: 'Spin', TrainType: 'Standard', TargetLevel: 10, Pickup: true
    })
    expect([refused.status, refused.text], 'the Start with Pickup').toEqual([400, NO_PICKUP])
    expect((await dashboardState())?.eventState, 'no event started').toBe('None')

    expect(await readScreen(GAME.flavor), 'the player is free on the start tile, so the line is worked out from it').toEqual({ screen: 'FieldFree', tile: START })
    expect((await rest('GET', 'bot/centerWarning/0')).status, 'Route 201 has a way to a center and back: no content').toBe(204)
    await settle(3000, 'stability check: the form asks on its own and shows nothing for an answer without content')
    await expect(warning, 'no line on Route 201 with Standard').toHaveCount(0)
    await shotAll('02-route-201', pages)

    await select('PhaseName').selectOption(NO_WAY)
    await expect(warning, 'the line for an anchor with no way').toHaveText(WARNING, { timeout: MINUTE })
    await expect(warning, 'the line is amber').toHaveClass(/\btext-amber-400\b/)
    await select('TrainType').selectOption('None')
    await expect(warning, 'no line with Train Type None on the same anchor').toHaveCount(0)

    await startWild(card, { mode: 'Spin' }, async () => {
      await select('TargetType').selectOption('NoTarget')
      await select('TrainType').selectOption('Standard')
      await card.getByTestId('param-TargetLevel').locator('input').fill('10')
      await expect(warning, 'the line shows when Run is pressed').toHaveText(WARNING, { timeout: MINUTE })
      await shotAll('03-warned', pages)
    }, { milestone: NO_WAY })

    const line = await waitDp(STOP, 1, MINUTE, 'the walk to an anchor with no way parks', undefined, STOP)
    expect(STOP.exec(line)![1], 'the stop\'s sentence').toBe(STOP_SENTENCE)
    await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the hunt is Waiting', timeout: MINUTE, intervals: [500] }).toBe('Waiting')
    expect(backendLines(WALKING), 'no walk was started').toEqual([])
    expect(await readTile(GAME.flavor), 'the player has not moved').toEqual(START)
    await shotAll('04-parked', pages)

    await cancelEventAndBot(card)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(staged), 'the SaveRAM is byte for byte the staged one').toBe(true)
    await shutdown(frame, admin)
  })
})
