import { expect, test, type Page } from '@playwright/test'
import { backendLines, backendLog, dashboardState, readMemory, shotAll, step } from './driver'
import { armCheat, battlesOf, checkRecords, cleanUp, END, fieldFree, FOE, oneMessage, stageAutoCatch, wildBattler, type Battle, type Foe } from './auto-catch'
import {
  assertLocalStores, cancelEventAndBot, cancelOnce, cardWindow, clockConfig, fleeWhileParked, launchHgss, putMilestone, putPlan, seen, setAnchorHere,
  shutdown, stageCopy, startFrame, startPlan, subscribe, teardown, WILD, writeLeadExtension, type Frame, type Plan
} from './milestones'
import { writeLogged } from './rs-training'
import { MINUTE, readPartyCount } from './static'

const HANDLE = 'HG-AutoCatchFaint'
const NAME = 'QA Route 32'
const PLAN: Plan = {
  name: 'QA Auto-catch', rules: [], endWhenComplete: false,
  default: { eventName: WILD, phaseName: NAME, targetType: 'ShinyTarget', encounterType: 'Spin', catchShinies: true }
}
const POLIWRATH: Foe = { species: 62, name: 'Poliwrath', level: 8 }
const MAX_SHINIES = 5
const STATUS_SWITCH = /\[AutoCatch\] Turn .*; Switch \d+: it has a status move\s*$/
const MOVE = /\[AutoCatch\] Turn .*; Move \d+: /
const ended = (): Battle[] => battlesOf().filter((b) => b.end)
const state = async (): Promise<string> => (await dashboardState())?.eventState

test('hgss-auto-catch-faint: the lead faints and the tankiest catches, a shiny lost, a cancel in the battle, no Pokémon left', async () => {
  test.setTimeout(45 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  stageAutoCatch(HANDLE, POLIWRATH)
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-auto-catch-faint' })
    clockConfig(null, true)
    const admin = await startFrame(frame)
    expect((await putMilestone({ game: 'HGSS', name: NAME, location: '36-land', gameFiles: [HANDLE], archived: false })).status, `${NAME} saved`).toBe(200)
    expect((await putPlan('HGSS', PLAN)).status, 'PUT plan').toBe(204)
    expect((await subscribe({ game: 'HGSS', phase: NAME, gameName: HANDLE, followsHunt: false })).status, `subscribe ${NAME}`).toBe(200)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `HGSS — ${NAME} (${HANDLE})`) }
    const card = await launchHgss(admin, HANDLE, { clock: true })
    await armCheat(POLIWRATH)
    expect((await setAnchorHere(0, NAME, 0, 0)).status, 'Set anchor here').toBe(200)
    const resume = card.getByText('Resume', { exact: true })
    const since = new Date().toISOString()

    async function untilEnd(what: string, done: (b: Battle) => boolean): Promise<Battle> {
      for (let n = 1; n <= MAX_SHINIES; n++) {
        const count = ended().length + 1
        await seen(END, count, 6 * MINUTE)
        const battle = ended()[count - 1]
        step(`battle ${count}: ${JSON.stringify(battle)}`)
        if (done(battle)) return battle
        expect(battle.end!.kind, `${what}: a shiny that ended before it`).toBe('Caught')
      }
      throw new Error(`${what}: not within ${MAX_SHINIES} shinies`)
    }

    await startPlan(card, PLAN.name)
    await seen(FOE, 1, 3 * MINUTE)
    expect(battlesOf()[0], 'the first wild Pokémon is the one the cheat asks for').toMatchObject({ name: 'Poliwrath', shiny: true })
    const fainted = await untilEnd('part 1, the lead faints', (b) => b.turns.some((t) => t.ourHp === 0))
    const at = fainted.turns.findIndex((t) => t.ourHp === 0)
    expect(fainted.turns.slice(0, at).map((t) => [t.action, t.why.startsWith('in danger: a hit of up to ')]), 'the lead at 1 HP only throws')
      .toEqual(fainted.turns.slice(0, at).map(() => ['Throw -1', true]))
    expect([fainted.turns[at].action, fainted.turns[at].why], 'slot 4 is sent out, not the first one alive')
      .toEqual(['Switch 3', 'the active Pokémon fainted; this one loses the smallest share of its HP'])
    const next = fainted.turns[at + 1]
    expect([next.action, next.why], 'Spore comes first').toEqual(['Move 1', 'the wild Pokémon has no status'])
    expect(next.wildHp, 'the wild Pokémon has HP that False Swipe could take').toBeGreaterThan(1 + Math.floor(next.wildMaxHp / 16))
    expect(fainted.throws.filter((t) => t.ball !== 'Level Ball'), 'a ball other than the Level Ball').toEqual([])
    expect([fainted.throws[0].caught, fainted.throws.at(-1)!.caught, fainted.end!.kind], 'a ball fails, a later one catches').toEqual([false, true, 'Caught'])
    await shotAll('01-fainted-then-caught', pages)

    // Written once the switch is chosen, so the game's own poison makes the wild Pokémon faint when that turn ends.
    await seen(STATUS_SWITCH, 1, 6 * MINUTE)
    const wild = await wildBattler()
    expect((await readMemory(wild, 2)).readUInt16LE(0), 'the wild battle struct\'s species').toBe(POLIWRATH.species)
    await writeLogged('the wild Pokémon\'s HP 1', wild + 0x4c, Buffer.from([1, 0]))
    await writeLogged('the wild Pokémon poisoned', wild + 0x6c, Buffer.from([0x08]))
    const lostCount = ended().length + 1
    await seen(END, lostCount, 3 * MINUTE)
    expect(ended()[lostCount - 1].end, 'the shiny is lost').toEqual({ kind: 'Lost', sentence: 'the wild Pokémon fainted' })
    const moves = backendLines(MOVE).length
    await seen(FOE, battlesOf().length + 1, 5 * MINUTE)
    const log = backendLog()
    const afterLoss = log.slice(log.findIndex((l) => END.exec(l)?.[1] === 'Lost'))
    const places = [/\[Orchestrator\] State: BattleComplete\s*$/, /\[Orchestrator\] State: Encountering\s*$/, FOE].map((p) => afterLoss.findIndex((l) => p.test(l)))
    expect(places[0], 'the hunt reaches the field after the loss').toBeGreaterThan(0)
    expect(places, 'the battle complete, then a new encounter').toEqual([...places].sort((a, b) => a - b))
    const lostOnce = await oneMessage(since, `${HANDLE}: the shiny Poliwrath was not caught: the wild Pokémon fainted. It stays on record as not caught. The hunt goes on.`)

    // While Spore is used: from there fleeWhileParked's touch hits only Run or the move list's back, and the turn outlasts the clicks.
    await seen(MOVE, moves + 1, 3 * MINUTE)
    await cancelOnce(card)
    await expect.poll(state, { message: 'the cancelled hunt parks', timeout: MINUTE, intervals: [500] }).toBe('Waiting')
    await expect(resume, 'Resume offered after the cancel').toBeVisible({ timeout: 30_000 })
    const cancelledOnce = await oneMessage(since, 'stopped with Poliwrath in the game and not recorded. Press Resume once the game stands in the field to record it.')
    await shotAll('02-cancelled', pages)
    await fleeWhileParked()
    await expect.poll(fieldFree, { message: 'the free field after the flee', timeout: MINUTE, intervals: [250] }).toBe(true)
    await cancelOnce(card)
    await expect(card.getByRole('button', { name: WILD, exact: true }), 'the bot is idle').toBeVisible({ timeout: MINUTE })

    await writeLeadExtension({ hp: 1 })
    for (let slot = 2; slot <= (await readPartyCount()); slot++) await writeLeadExtension({ hp: 0 }, slot)
    await startPlan(card, PLAN.name)
    const last = await untilEnd('part 4, no Pokémon is left', (b) => b.end!.kind === 'NoneLeft')
    expect(last.end!.sentence, 'how it ended').toBe('no Pokémon was left to fight')
    expect(last.turns.filter((t) => t.action !== 'Throw -1'), 'the lead alone only throws').toEqual([])
    await expect.poll(state, { message: 'parked with no Pokémon left', timeout: MINUTE, intervals: [500] }).toBe('Waiting')
    await expect(resume, 'Resume offered').toBeVisible({ timeout: 30_000 })
    const noneLeftOnce = await oneMessage(since, `${HANDLE}: the shiny Poliwrath was not caught: no Pokémon was left to fight. It stays on record as not caught. The hunt is waiting: `)
    await shotAll('03-none-left', pages)

    expect(battlesOf().flatMap((b) => b.turns).filter((t) => t.action.startsWith('Move') && t.action !== 'Move 1'), 'an attack on a Pokémon with a recoil move').toEqual([])
    await cancelEventAndBot(card)
    for (const stillOne of [lostOnce, cancelledOnce, noneLeftOnce]) await stillOne()
    await checkRecords(HANDLE, POLIWRATH)
    await shutdown(frame, admin)
  } finally {
    await teardown(frame, () => cleanUp(HANDLE, POLIWRATH))
  }
})
