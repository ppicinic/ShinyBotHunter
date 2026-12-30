import { test } from '@playwright/test'
import { catchAndSave } from './dp-wild'
import { MINUTE } from './static'

test('D-SaveBig: a shiny caught with six in the party, Resume finds it in a box and makes the "Saving a lot of data" save, the hunt goes on', async () => {
  test.setTimeout(15 * MINUTE)
  await catchAndSave('D-SaveBig', 'big')
})
