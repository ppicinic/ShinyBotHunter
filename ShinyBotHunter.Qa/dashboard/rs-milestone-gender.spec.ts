// Gender rows on Sapphire (docs/specs/milestone-evolution-coverage.md, QA): with the female Wurmple row short, the
// cheat's male Wurmple is run from while the male row is full, and stops the hunt once that row's amount is raised.
import { expect, test, type Page } from '@playwright/test'
import { backendLog, dashboardState, mongo, shotAll, step } from './driver'
import { assertLocalStores, cardWindow, clockConfig, putMilestone, seedCaught, subscribe, teardown } from './milestones'
import {
  armCheat, assertUnarmed, cancelEventAndBot, disarmCheat, ENCOUNTER, flashUnchanged, installCheat, installPristine, launchRs, OVER, parseEncounter,
  removeCheats, SHINY_PV, startWild, TARGET, teardown as rsTeardown, waitForLine
} from './rs-wild'
import { MINUTE, shutdown, startFrame, type Frame } from './static'

const ROM = 'SA-Wild'
const NAME = 'QA Route 101'
const WURMPLE = { name: 'Wurmple', speciesId: 265, formCode: 'wurmple', requireSpecificForm: false }
const encounters = (): number => backendLog().filter((l) => ENCOUNTER.test(l)).length

function caughtMales(): number {
  const found: { Pokemon: { PID: number; TID: number; SID: number } }[] = mongo(
    `db.CaughtPokemon.find({ Game: 1, GameFileName: '${ROM}', 'Pokemon.Species': 265, 'Pokemon.Gender': 1 }, { 'Pokemon.PID': 1, 'Pokemon.TID': 1, 'Pokemon.SID': 1 }).toArray()`)
  return found.filter(({ Pokemon: { PID, TID, SID } }) => (TID ^ SID ^ (PID & 0xffff) ^ (PID >>> 16)) < 8).length
}

type CardRow = { progress: string; encounters: number }
const readCard = (page: Page): Promise<Record<string, CardRow>> => page.locator('tbody tr').evaluateAll((trs) => Object.fromEntries(trs.map((tr) => {
  const td = tr.querySelectorAll('td')
  return [
    Array.from(td[1].querySelectorAll('span')).map((s) => s.textContent).join('').replace('✓', ''),
    { progress: td[4].querySelector('div')!.textContent, encounters: Number(td[2].textContent.replace(/,/g, '')) }
  ]
})))

test('rs-milestone-gender: a full male row is run from with the female row short, and stops the hunt once raised', async () => {
  test.setTimeout(20 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  removeCheats()
  installCheat(ROM)
  installPristine(ROM)
  try {
    seedCaught('RS', ROM, NAME, [{ species: 265, name: 'Wurmple', formCode: 'wurmple', gender: 2, n: 0x11 }])
    const males = caughtMales()
    step(`shiny male Wurmples caught on ${ROM}: ${males}`)
    const save = async (amount: number): Promise<void> => {
      const pokemon = [{ ...WURMPLE, amount: 0 }, { ...WURMPLE, amount: 2, gender: 2 as const }, { ...WURMPLE, amount, gender: 1 as const }]
      const res = await putMilestone({ game: 'RS', name: NAME, location: null, gameFiles: [ROM], archived: false, pokemon })
      expect(res.status, `${NAME} saved with the male row at ${amount}: ${res.text}`).toBe(200)
    }
    clockConfig(null, true)
    const admin = await startFrame(frame)
    await save(males)
    expect((await subscribe({ game: 'RS', phase: NAME, gameName: ROM })).status, `subscribe ${NAME} for ${ROM}`).toBe(200)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `RS — ${NAME} (${ROM})`) }
    const progress = async (): Promise<Record<string, string>> =>
      Object.fromEntries(Object.entries(await readCard(pages.card)).map(([name, row]) => [name, row.progress]))
    const card = await launchRs(admin, ROM, 'emulator', true, true)
    await assertUnarmed()
    await expect.poll(progress, { message: 'the card before Run', timeout: MINUTE })
      .toEqual({ Wurmple: `${males + 1}tracked`, 'Wurmple♀': '1/2', 'Wurmple♂': males === 0 ? '0tracked' : `${males}/${males}` })
    const malesBefore = (await readCard(pages.card))['Wurmple♂'].encounters
    await shotAll('01-before-run', pages)

    await startWild(card, { mode: 'Spin' }, undefined, { milestone: NAME, target: 'PhaseTarget' })
    await waitForLine(ENCOUNTER, 2, 4 * MINUTE, 'encounter 2, to arm at its action menu')
    await armCheat(true)
    const first = parseEncounter(await waitForLine(ENCOUNTER, 3, 3 * MINUTE, 'encounter 3, the shiny male'))
    expect([first.species, first.pid, first.shiny], 'encounter 3').toEqual([265, SHINY_PV, true])
    await waitForLine(OVER, 3, 3 * MINUTE, 'the shiny male run from with the male row full')
    const before = encounters()
    await save(males + 1)

    await waitForLine(TARGET, 1, 5 * MINUTE, 'the stop at a shiny male with the male row raised')
    expect(encounters(), 'the stop is at the first shiny male after the save').toBeLessThanOrEqual(before + 1)
    const stop = parseEncounter(backendLog().filter((l) => ENCOUNTER.test(l)).at(-1)!)
    expect([stop.species, stop.pid, stop.shiny], 'the stop').toEqual([265, SHINY_PV, true])
    await expect.poll(async () => (await dashboardState())?.eventState, { message: 'the event is not Waiting', timeout: MINUTE, intervals: [1000] }).toBe('Waiting')
    await expect(card.getByText('Resume', { exact: true }), 'no Resume on the card').toBeVisible({ timeout: MINUTE })
    await disarmCheat(true)

    await expect.poll(progress, { message: 'the card at the stop', timeout: 1.5 * MINUTE })
      .toEqual({ Wurmple: `${males + 1}tracked`, 'Wurmple♀': '1/2', 'Wurmple♂': `${males}/${males + 1}` })
    const met = await readCard(pages.card)
    step(`the card at the stop: ${JSON.stringify(met)}`)
    expect(met['Wurmple♂'].encounters, 'the male row gained both shiny males').toBeGreaterThanOrEqual(malesBefore + 2)
    expect(met['Wurmple♀'].encounters + met['Wurmple♂'].encounters, 'the female and the male row add up to the any row').toBe(met['Wurmple'].encounters)
    await shotAll('02-stopped', pages)

    await cancelEventAndBot(card)
    expect(flashUnchanged(ROM), `the ${ROM} SaveRAM changed`).toBe(true)
    await shutdown(frame, admin)
  } finally {
    try {
      await rsTeardown(frame, ROM)
    } finally {
      await teardown({ backend: null, app: null })
    }
  }
})
