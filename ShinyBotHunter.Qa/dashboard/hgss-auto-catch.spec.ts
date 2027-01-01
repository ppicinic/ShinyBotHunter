import { expect, test, type Locator, type Page } from '@playwright/test'
import { backendLog, dashboardState, shotAll, step } from './driver'
import {
  armCheat, BALL_LIST, battlesOf, checkRecords, cleanUp, END, FOE, NICKNAME, oneMessage, POKEDEX_PAGE, savedGame, stageAutoCatch, stepsOf, watchScreens, type Foe
} from './auto-catch'
import {
  assertLocalStores, cancelEventAndBot, cancelOnce, cardWindow, clockConfig, launchHgss, putMilestone, saveOf, seen, setAnchorHere, shutdown, stageCopy,
  startFrame, startWild, subscribe, teardown, tickCatchShinies, variant, type Frame
} from './milestones'
import { FOUND_POKEMON } from './rs-wild'
import { MINUTE, readPartyCount } from './static'

const which = variant(['hg', 'ss'] as const)
const CASES = {
  hg: { handle: 'HG-AutoCatch', rom: 'HG-Route32.nds', save: 'hgss.qa-auto-catch', milestone: 'QA Route 32', location: '36-land', level: 29, ball: { id: 13, name: 'Dusk Ball' } },
  ss: { handle: 'SS-AutoCatch', rom: 'Pokemon SoulSilver.nds', save: 'hgss.qa-ss-auto-catch', milestone: 'QA Route 30', location: '34-land', level: 14, ball: { id: 2, name: 'Ultra Ball' } }
}
const { handle: HANDLE, rom: ROM, save: SAVE, milestone: NAME, location: LOCATION, level: LEVEL, ball: BALL } = CASES[which]
const MAGIKARP: Foe = { species: 129, name: 'Magikarp', level: LEVEL }
const QUESTION_MS = 10_000

async function startLeg(card: Locator): Promise<void> {
  const chain = card.getByRole('button', { name: 'Chained Encounter', exact: true })
  await chain.click()
  const milestone = card.getByTestId('param-PhaseName').locator('select')
  await expect(milestone.locator(`option[value="${NAME}"]`), `${NAME} is not offered`).toBeAttached({ timeout: 30_000 })
  await milestone.selectOption(NAME)
  await card.getByTestId('param-TargetType').locator('select').selectOption('ShinyTarget')
  await card.getByTestId('param-EncounterType').locator('select').selectOption('Spin')
  await tickCatchShinies(card)
  await card.getByRole('button', { name: 'Run', exact: true }).click()
  await expect(chain, 'the Chained Encounter did not start').toHaveCount(0, { timeout: 30_000 })
}

test(`hgss-auto-catch ${which}: two forced shinies caught through the bag, recorded and saved, and the hunt goes on`, async () => {
  test.setTimeout(30 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  stageAutoCatch(HANDLE, MAGIKARP)
  try {
    stageCopy(HANDLE, { rom: ROM, save: SAVE })
    const before = savedGame(saveOf(HANDLE) + '.bak')
    clockConfig(null, true)
    const admin = await startFrame(frame)
    expect((await putMilestone({ game: 'HGSS', name: NAME, location: LOCATION, gameFiles: [HANDLE], archived: false })).status, `${NAME} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: NAME, gameName: HANDLE, followsHunt: false })).status, `subscribe ${NAME}`).toBe(200)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `HGSS — ${NAME} (${HANDLE})`) }
    const card = await launchHgss(admin, HANDLE, { clock: true })
    expect(await readPartyCount(), 'the save\'s party, with one slot free').toBe(5)
    await armCheat(MAGIKARP)

    const stopWatching = watchScreens()
    let stillOne: (() => Promise<void>) | undefined
    const since = new Date().toISOString()
    if (which === 'hg') {
      expect((await setAnchorHere(0, NAME, 0, 0)).status, 'Set anchor here').toBe(200)
      await startWild(card, { phase: NAME, target: 'ShinyTarget', mode: 'Spin', catchShinies: true })
    } else {
      await startLeg(card)
    }
    await seen(FOE, 1, 3 * MINUTE)
    expect(battlesOf()[0], 'the first wild Pokémon is the one the cheat asks for').toMatchObject({ name: 'Magikarp', shiny: true })
    for (const n of [1, 2]) {
      await seen(END, n, 6 * MINUTE)
      await shotAll(`0${n}-caught`, pages)
    }
    await seen(FOE, 3, 3 * MINUTE)
    if (which === 'ss') await seen(END, 3, 3 * MINUTE)
    const screens = await stopWatching()
    const battles = battlesOf()
    step(`battles: ${JSON.stringify(battles)}`)
    const caught = battles.slice(0, 2)

    expect(caught.map((b) => b.end?.kind), 'both shinies caught').toEqual(['Caught', 'Caught'])
    expect(caught.flatMap((b) => b.throws).filter((t) => t.ball !== BALL.name), `a ball other than the ${BALL.name} thrown`).toEqual([])
    expect(battles.flatMap((b) => b.turns).filter((t) => t.wildHp === 0), 'the wild Pokémon at 0 HP').toEqual([])
    if (which === 'hg') {
      // The attacker, the False Swipe user and the Spore user of the save, party slots 1 to 3 from 0.
      expect(stepsOf(caught[0]).slice(0, 7), 'the first battle').toEqual(['Switch 1', 'Move 0', 'Switch 2', 'Move 0', 'Switch 3', 'Move 0', 'Throw -1'])
      for (const t of caught.flatMap((b) => b.turns).filter((t) => t.action === 'Throw -1')) {
        expect([(t.status & 7) !== 0, t.wildHp <= 1 + Math.floor(t.wildMaxHp / 16)], `asleep and weakened at the throw: ${JSON.stringify(t)}`).toEqual([true, true])
      }
    } else {
      expect(backendLog().filter((l) => /\[Chain\] Starting leg 1\/1/.test(l)).length, 'the chain\'s one leg').toBe(1)
      expect(battles.map(stepsOf), 'paralysed, then thrown at').toEqual([['Move 0', 'Throw -1'], ['Move 0', 'Throw -1'], ['Move 0', 'Throw -1']])
      expect(caught.map((b) => b.turns.at(-1)!.status), 'the status at the throws').toEqual([0x40, 0x40])
      expect([battles[2].throws, battles[2].end], 'the third shiny').toEqual([[], { kind: 'Parked', sentence: 'no ball is left to throw' }])
      await expect.poll(async () => (await dashboardState())?.eventState, { message: 'parked at the third shiny', timeout: MINUTE }).toBe('Waiting')
      await expect(card.getByText('Resume', { exact: true }), 'Resume offered').toBeVisible()
      stillOne = await oneMessage(since, `${HANDLE}: the shiny Magikarp is waiting for you, auto-catch stopped: no ball is left to throw. Finish the battle by hand`)
    }

    const questions = screens.filter((s) => s.what === NICKNAME)
    expect(questions.length, 'one nickname question a catch').toBe(2)
    step(`the nickname questions were up for at most ${questions.map((s) => s.to - s.from).join(' and ')} ms; a No is sent again only after 2000 ms`)
    expect(questions.filter((s) => s.to - s.from >= QUESTION_MS), 'a nickname question not gone within 10 s').toEqual([])
    const dexPages = screens.filter((s) => s.what === POKEDEX_PAGE)
    expect([dexPages.length, dexPages[0]?.to <= questions[0].from], 'the Pokédex page at the first catch alone: the second species is already caught').toEqual([1, true])
    const ballLists = screens.filter((s) => s.what === BALL_LIST)
    expect(ballLists.length, 'the ball list opened for the first throw').toBeGreaterThan(0)
    expect(ballLists.filter((s) => s.to > questions[0].from), 'the ball list opened at the second shiny, where the last used button is enough').toEqual([])
    expect(backendLog().filter((l) => FOUND_POKEMON.test(l)).length, 'one catch check a catch').toBe(2)
    await shotAll('03-third-shiny', pages)

    if (which === 'hg') {
      await cancelOnce(card)
      await expect(card.getByText('Resume', { exact: true }), 'the hunt cancelled at a shiny waits').toBeVisible({ timeout: MINUTE })
    }
    await cancelEventAndBot(card)
    await stillOne?.()
    const pids = await checkRecords(HANDLE, MAGIKARP)
    const after = savedGame(saveOf(HANDLE))
    expect([after.counter, after.party.length], 'the saved file: two saves, six in the party').toEqual([before.counter + 2, 6])
    expect([after.party[5].pid, after.party[5].checksumValid], 'the first catch in the free party slot').toEqual([pids[0], true])
    expect(after.holds(pids[1]), 'the second catch in the PC').toBe(true)
    const thrown = caught.flatMap((b) => b.throws).length
    expect(after.balls, `the ball pocket: ${thrown} ${BALL.name} fewer and nothing else`)
      .toEqual(before.balls.map(([item, count]) => [item, item === BALL.id ? count - thrown : count]).filter(([, count]) => count > 0))
    await shutdown(frame, admin)
  } finally {
    await teardown(frame, () => cleanUp(HANDLE, MAGIKARP))
  }
})
