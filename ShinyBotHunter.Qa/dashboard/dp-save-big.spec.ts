import { test } from '@playwright/test'
import { catchAndSave, GAME } from './dp-wild'
import { MINUTE } from './static'

const HANDLE = `${GAME.handle}-SaveBig`

test(`${HANDLE}: a shiny caught with six in the party, Resume finds it in a box and makes the "Saving a lot of data" save, the hunt goes on`, async () => {
  test.setTimeout(15 * MINUTE)
  await catchAndSave(HANDLE, 'big')
})
