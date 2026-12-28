// docs/specs/phone-stones.md, QA: Lyra's ring left to end, Elm's pending story call and Gina's answered; nothing is collected.
import * as fs from 'fs'
import { expect, test } from '@playwright/test'
import { backendLines, shotAll, step } from './driver'
import { assertLocalStores, cancelBot, clockConfig, launchHgss, saveOf, shutdown, stageCopy, startFrame, teardown, type Frame } from './milestones'
import {
  answered, arrived, cancelHunt, checkResends, CLOCK, ELM, elmPending, forceRing, GINA, GOLDENROD, LYRA, phoneMessages, removeLyra, ringOut,
  setElmPending, startPhoneStones, waitingAt
} from './phone-stones'
import { MINUTE } from './static'

const HANDLE = 'HG-PhoneCall'

test('Phone Stones, the calls: Lyra left to ring out, Elm and Gina answered, the hunt waiting again', async () => {
  test.setTimeout(20 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-phone-stones' })
    clockConfig(CLOCK)
    const admin = await startFrame(frame)
    const card = await launchHgss(admin, HANDLE, { clock: true })
    const { at, refusal } = await startPhoneStones(card, { leaf: 1 })
    expect(refusal, 'the Start was refused').toBeNull()
    await arrived(1, GOLDENROD)
    await waitingAt(GOLDENROD)

    await forceRing([LYRA])
    const ms = await ringOut()
    expect(ms, "Lyra's ring was cut short").toBeGreaterThan(25_000)
    expect(ms, "Lyra's ring").toBeLessThan(40_000)

    await removeLyra()
    await setElmPending()
    const elm = await answered((await forceRing([ELM])).call)
    expect([elm.contact, elm.script], "Elm's call and its script").toEqual([ELM, 13])
    await waitingAt(GOLDENROD)
    expect(await elmPending(), "Elm's call is still pending").toBe(false)

    const gina = await answered((await forceRing([GINA.contact])).call)
    expect(gina.contact, "Gina's call").toBe(GINA.contact)
    if (gina.gift === 'no stone waiting') await waitingAt(GOLDENROD)
    else step(`${gina.gift}, the game's own: the hunt walks to her, so waiting again was seen after Elm's call only`)
    await shotAll('01-answered', { admin })

    await cancelHunt(card)
    await cancelBot(card)
    expect(fs.readFileSync(saveOf(HANDLE)).equals(fs.readFileSync(saveOf(HANDLE) + '.bak')), 'the SaveRAM differs from its .bak').toBe(true)
    await shutdown(frame, admin)
    expect(backendLines(/\[PhoneStones\] call from contact 4,/), "Lyra's ring was answered").toEqual([])
    expect(await phoneMessages(at), 'a message was sent').toEqual([])
    checkResends()
  } finally {
    await teardown(frame)
  }
})
