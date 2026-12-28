// docs/specs/phone-stones.md, QA: Alan's stone from the Route 35 anchor, reached from Goldenrod through the Cut tree.
import { expect, test } from '@playwright/test'
import { collect, cutsIn } from './phone-stones'
import { MINUTE } from './static'

test('Phone Stones, Alan: 1 Fire Stone from the Route 35 anchor, the tree cut once on the way there', async () => {
  test.setTimeout(20 * MINUTE)
  const walks = await collect({
    handle: 'HG-PhoneAlan', rom: 'HG-Route32.nds', save: 'hgss.qa-phone-stones', fire: 1,
    done: 'Phone Stones: 1 Fire Stone is in the bag on HG-PhoneAlan.'
  })
  expect(walks.map((lines) => cutsIn(lines).length), 'the cuts on the walk to the anchor and to Alan').toEqual([1, 0])
})
