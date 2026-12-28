// docs/specs/phone-stones.md, QA: refused for Gina's missing number, then for the Radio Tower flag set in RAM.
import { expect, test } from '@playwright/test'
import { backendLines, dashboardState, readMemory, shotAll } from './driver'
import { assertLocalStores, cancelBot, clockConfig, launchHgss, shutdown, stageCopy, startAction, startFrame, teardown, type Frame } from './milestones'
import { ACTION, CLOCK, saveData, startPhoneStones } from './phone-stones'
import { writeLogged } from './rs-training'
import { MINUTE } from './static'

const HANDLE = 'HG-PhoneRefuse'
const RADIO_TOWER = 0xc6

test('Phone Stones refused: Gina not registered, then a save past the Radio Tower', async () => {
  test.setTimeout(15 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-cut' })
    clockConfig(CLOCK)
    const admin = await startFrame(frame)
    const card = await launchHgss(admin, HANDLE, { clock: true })
    const notStarted = async (): Promise<void> => {
      expect((await dashboardState())?.eventState, 'an event after the refusal').toBe('None')
      expect(backendLines(/\[PhoneStones\]/), 'a line of the hunt after the refusal').toEqual([])
    }

    const { refusal } = await startPhoneStones(card, { leaf: 1 })
    expect(refusal, "the card's red box").toContain("Gina's number is not registered: she gives the Leaf Stones.")
    await notStarted()
    await shotAll('01-refused', { admin })

    const addr = (await saveData()) + 0x10d4 + (RADIO_TOWER >> 3)
    await writeLogged('the Radio Tower flag set', addr, Buffer.from([(await readMemory(addr, 1))[0] | (1 << (RADIO_TOWER & 7))]))
    const past = await startAction(0, { EventName: ACTION, FireStones: 1 })
    expect([past.status, past.text], 'the Start past the Radio Tower').toEqual(
      [400, 'Phone Stones runs before the Radio Tower is cleared: after it these trainers call for rematches instead.'])
    await notStarted()

    await cancelBot(card)
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
