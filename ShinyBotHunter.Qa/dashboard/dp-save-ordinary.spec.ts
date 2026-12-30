import { test } from '@playwright/test'
import { catchAndSave, GAME } from './dp-wild'
import { MINUTE } from './static'

const HANDLE = `${GAME.handle}-SaveOrd`

test(`${HANDLE}: a shiny caught into the party, Resume records it and makes the ordinary save, the hunt goes on`, async () => {
  test.setTimeout(15 * MINUTE)
  await catchAndSave(HANDLE, 'ordinary')
})
