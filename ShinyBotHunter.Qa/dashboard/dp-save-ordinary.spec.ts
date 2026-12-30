import { test } from '@playwright/test'
import { catchAndSave } from './dp-wild'
import { MINUTE } from './static'

test('D-SaveOrd: a shiny caught into the party, Resume records it and makes the ordinary save, the hunt goes on', async () => {
  test.setTimeout(15 * MINUTE)
  await catchAndSave('D-SaveOrd', 'ordinary')
})
