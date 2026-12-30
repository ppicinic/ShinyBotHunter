import { test } from '@playwright/test'
import { GAME, parkAndLeave } from './dp-wild'
import { MINUTE } from './static'

const HANDLE = `${GAME.handle}-WildShiny`

test(`${HANDLE}: a forced shiny parks the hunt with one Discord alert and nothing pressed; fled, Resume neither saves nor stops`, async () => {
  test.setTimeout(15 * MINUTE)
  await parkAndLeave(HANDLE)
})
