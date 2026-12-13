import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLines, backendLog, emuHawkRunning, readU32, shotAll, startEmulatorRecorder, step, stopRecorder, toS16, windowByTitle } from './driver'
import { builtFromTile, Y_ADDR } from './headbutt'
import { assertLocalStores, saveOf, shutdown, stageCopy, startFrame, teardown, type Frame } from './milestones'
import { ABILITY_PICKUP, fillPickupForm, readPartyRam } from './pickup'

// The Route 33 save: no party member has the Pickup ability.
const HANDLE = 'HG-PickupGreyed'
const SAVE = saveOf(HANDLE)
const API = 'http://localhost:5000/api'
const NO_PICKUP = 'No Pokémon in your party has the Pickup ability.'
const NO_TRAIN = 'Pickup needs a train mode: the Pokémon must be knocked out, not fled from.'

async function startWithPickup(extra: Record<string, unknown>): Promise<{ status: number; body: string }> {
  const res = await fetch(`${API}/bot/startAction/0`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      EventName: 'Wild Encounter', PhaseName: 'Route 33', TargetType: 'ShinyTarget', EncounterType: 'Run', xRange: 3, Pickup: true, ...extra
    })
  })
  return { status: res.status, body: await res.text() }
}

test('HGSS Pickup with no Pickup member: the checkbox is greyed with its reason, both API Starts are 400s, cancel', async () => {
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  // Before the try, so a refused stage never runs a teardown that closes an emulator this run did not start.
  stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-route33' })
  try {
    // 1.-4. Dashboard build, backend, dashboard and its windows.
    const admin = await startFrame(frame)
    const recent = await windowByTitle(frame.app!, 'Pokemon Dashboard — Recent Encounters', 60_000)
    const pages = { admin, recent }
    step('windows attached')

    // 5. Launch the bot through the top-level action.
    const launch = admin.getByTestId('top-level-action-Launch Bot + Continue')
    await launch.locator('select').selectOption(HANDLE)
    await launch.getByRole('button', { name: 'Start', exact: true }).click()
    const card = admin.getByTestId('emulator-card-0')
    const wildPicker = card.getByRole('button', { name: 'Wild Encounter', exact: true })
    await expect(wildPicker).toBeVisible({ timeout: 5 * 60 * 1000 })
    // The card appears before the Continue macro has run; the form's button reads "Starting..." until the launch request returns.
    await expect(launch.getByRole('button', { name: 'Start', exact: true })).toBeVisible({ timeout: 5 * 60 * 1000 })
    startEmulatorRecorder()
    await shotAll('01-launched', pages)

    // 6. In the field (the position reads -1 until the overworld has faded in), and no Pickup member in RAM:
    // otherwise the save is wrong, not the bot.
    await expect.poll(async () => toS16(await readU32(Y_ADDR)), { timeout: 60_000, intervals: [500] }).toBeGreaterThan(0)
    step(`tile ${await builtFromTile()}`)
    const party = await readPartyRam()
    step(`party RAM: ${JSON.stringify(party)}`)
    expect(party.filter((m) => m.ability === ABILITY_PICKUP).map((m) => m.slot), `${SAVE} has a Pickup member`).toEqual([])

    // 7. The Wild Encounter form with train Standard: Pickup disabled with the FR-3 sentence in its label.
    // The party is read with no workaround; the read-failed sentence instead is a product finding, not a pass.
    await wildPicker.click()
    const { label, disabled } = await fillPickupForm(card, { pickup: false })
    step(`Pickup checkbox: "${label}", disabled ${disabled}`)
    expect(label, `the Pickup label does not carry the no-Pickup sentence: "${label}"`).toBe(`Pickup (${NO_PICKUP})`)
    expect(disabled, 'the Pickup checkbox is enabled').toBe(true)
    await shotAll('02-greyed', pages)

    // 8. Two Starts with Pickup through the API are refused with the FR-2 sentences, and no event starts.
    // The last element is the empty string after the final newline; the first line after the POST replaces it.
    const from = backendLog().length - 1
    const noTrain = await startWithPickup({ TrainType: 'None' })
    step(`startAction with Pickup and TrainType None: ${noTrain.status} "${noTrain.body}"`)
    expect(noTrain.status, 'the Start without a train mode was not refused').toBe(400)
    expect(noTrain.body, 'the refusal is not the train-mode sentence').toBe(NO_TRAIN)
    const noMember = await startWithPickup({ TrainType: 'Standard', TargetLevel: 101 })
    step(`startAction with Pickup and TrainType Standard: ${noMember.status} "${noMember.body}"`)
    expect(noMember.status, 'the Start with no Pickup member was not refused').toBe(400)
    expect(noMember.body, 'the refusal is not the no-Pickup sentence').toBe(NO_PICKUP)
    const state = await (await fetch(`${API}/bot/getDashboardState`)).json()
    step(`dashboard state: ${JSON.stringify(state)}`)
    expect(state['0']?.eventState, 'an event started').toBe('None')
    await expect(wildPicker).toBeVisible()
    expect(backendLines(/\[Pickup\]|\[Orchestrator\] State:/, from), 'a [Pickup] or state line after the refused Starts').toEqual([])
    await shotAll('03-refused', pages)

    // 9. One cancel removes the bot (there is no event) and closes the emulator.
    await card.getByRole('button', { name: 'Cancel', exact: true }).click()
    await card.getByRole('button', { name: 'Yes', exact: true }).click()
    await expect(card).toHaveCount(0, { timeout: 60_000 })
    await stopRecorder()
    await expect.poll(emuHawkRunning, { timeout: 60_000 }).toBe(false)
    step('bot cancelled; no EmuHawk running')
    await shotAll('04-bot-cancelled', pages)

    // 10. Nothing was saved in game.
    expect(fs.readFileSync(SAVE).equals(fs.readFileSync(SAVE + '.bak')), 'SaveRAM differs from its .bak').toBe(true)
    step('SaveRAM equals .bak')

    // 11.-12. Closing Electron finalises the videos; then the documented shutdown.
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
