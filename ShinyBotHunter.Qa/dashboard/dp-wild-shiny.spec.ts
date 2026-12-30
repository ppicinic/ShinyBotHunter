import { test } from '@playwright/test'
import { parkAndLeave } from './dp-wild'
import { MINUTE } from './static'

test('D-WildShiny: a forced shiny parks the hunt with one Discord alert and nothing pressed; fled, Resume neither saves nor stops', async () => {
  test.setTimeout(15 * MINUTE)
  await parkAndLeave('D-WildShiny')
})
