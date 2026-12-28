// docs/specs/phone-stones.md, QA: both stones in one hunt. The save remembers Alan as answered, so Gina rings first and the
// tree is crossed three times: in to the anchor, out to Gina and back.
import { expect, test } from '@playwright/test'
import { step } from './driver'
import { collect, cutsIn, NO_TREE } from './phone-stones'
import { MINUTE } from './static'

test('Phone Stones on SoulSilver: 1 Leaf and 1 Fire Stone in one hunt, the tree crossed three times', async () => {
  test.setTimeout(25 * MINUTE)
  const walks = await collect({
    handle: 'SS-PhoneBoth', rom: 'Pokemon SoulSilver.nds', save: 'hgss.qa-ss-phone-stones', leaf: 1, fire: 1,
    done: 'Phone Stones: 1 Leaf Stone and 1 Fire Stone are in the bag on SS-PhoneBoth.'
  })
  const [first, second, third, toAlan] = walks.map(cutsIn)
  expect([first.length, third.length, toAlan.length], 'the cuts on the walks in, back from Gina and to Alan').toEqual([1, 1, 0])
  const gone = walks[1].filter((l) => NO_TREE.test(l)).length
  expect(second.length + gone, 'the second crossing: exactly one of "is cut" and "no tree stands"').toBe(1)
  step(`the second crossing: ${gone === 1 ? 'no tree stood, nothing pressed' : 'the tree stood again and was cut'}`)
  const cuts = [...first, ...second, ...third]
  expect(cuts.every((c) => c.a > 1), 'the A at the tree was sent again on every cut: a failed gate').toBe(false)
  expect(cuts.every((c) => c.b > 1), 'the B at "used Cut!" was sent again on every cut: a failed gate').toBe(false)
})
