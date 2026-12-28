// docs/specs/phone-stones.md, QA: two forced calls of Gina's with her stone waiting, two trips, two saves; then a Start for the
// same amount refused.
import { expect, test } from '@playwright/test'
import { startAction } from './milestones'
import { ACTION, collect } from './phone-stones'
import { MINUTE } from './static'

test('Phone Stones, Gina: 2 Leaf Stones in two trips, then the same amount refused', async () => {
  test.setTimeout(25 * MINUTE)
  await collect({
    handle: 'HG-PhoneGina', rom: 'HG-Route32.nds', save: 'hgss.qa-phone-stones', leaf: 2,
    done: 'Phone Stones: 2 Leaf Stones are in the bag on HG-PhoneGina.',
    atEnd: async () => {
      const again = await startAction(0, { EventName: ACTION, LeafStones: 2 })
      expect([again.status, again.text], 'the second Start').toEqual([400, 'The bag already holds 2 Leaf Stones.'])
    }
  })
})
