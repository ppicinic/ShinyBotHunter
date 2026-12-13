import * as fs from 'fs'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { readMemory, runMacro, shotAll, step } from './driver'
import { partyCount, partySlot } from './jirachi-seed'
import {
  ARM_AT, armAndWaitOnShiny, assertUnarmed, cancelBot, cancelEventAndBot, caughtCount, dashboardState, failOnStop, fieldBattleBit,
  fieldLock, FLASH, flashUnchanged, FOUND_POKEMON, installCheat, installPristine, launchRs, LOCK, masterBallAndDex, OUTCOME, PARTY,
  PARTY_COUNT, pollWhileWaiting, PRISTINE, psqlRows, readU32, readU8, removeCheats, resumeAndSave, saveOf, SHINY_PV, SLOT_SIZE,
  SPIN_LINE, startWild, teardown, throwBall, withCrashText
} from './rs-wild'
import { DISCORD_READY, discordMessages } from './rs-training'
import { backendLog, CRASHED, hex8, MINUTE, settings, shutdown, startFrame, type Frame } from './static'

const ROM = 'SA-Wild'
const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))
// QA_START_MENU=open: Resume first with the start menu open, which parks; the scenario closes it and presses Resume again.
const MENU = process.env.QA_START_MENU ?? 'closed'

// The start menu takes input once its task (StartMenuInputTask, Sapphire) reads data[0] 1 in gTasks: 16 tasks of 0x28, the
// function at + 0, isActive at + 4, data[0] at + 8 (docs/research/rs-pickup.md).
const TASKS = 0x03004b20
const START_MENU_TASK = 0x080712d9
type MenuRead = { lock: number; menu: number }
const show = (r: MenuRead): string => JSON.stringify(r)
async function menuRead(): Promise<MenuRead> {
  const lock = await readU8(LOCK)
  const tasks = await readMemory(TASKS, 16 * 0x28)
  const slot = Array.from({ length: 16 }, (_, i) => i * 0x28).find((t) => tasks.readUInt32LE(t) === START_MENU_TASK && tasks[t + 4] === 1)
  return { lock, menu: slot === undefined ? -1 : tasks.readInt16LE(slot + 8) }
}
const menuOpen = (r: MenuRead): boolean => r.lock === 1 && r.menu === 1

async function untilMenu(done: (r: MenuRead) => boolean, ms: number, what: string): Promise<MenuRead> {
  let last: MenuRead = { lock: -1, menu: -1 }
  try {
    await expect.poll(async () => done((last = await menuRead())), { timeout: ms, intervals: [100] }).toBe(true)
  } catch (e) {
    throw new Error(`${what}: not within ${ms / 1000} s; the last read ${show(last)}`, { cause: e })
  }
  return last
}

/** A press in the field, gated and confirmed on menuRead; sent again only while the whole read still equals the gate's. */
async function menuPress(name: string, macro: string, gate: (r: MenuRead) => boolean, done: (r: MenuRead) => boolean): Promise<void> {
  const g = await untilMenu(gate, 30_000, `the gate of ${name}`)
  for (let attempt = 1; ; attempt++) {
    step(`menu: ${name}${attempt > 1 ? ` again (${attempt})` : ''}: ${macro} at ${show(g)}`)
    await runMacro(macro)
    try {
      step(`  confirmed by ${show(await untilMenu(done, 1000, `${name} confirmed`))}`)
      return
    } catch (e) {
      if (attempt === 3) throw e
    }
    const now = await menuRead()
    if (show(now) !== show(g)) {
      step(`  moved but not yet confirmed: ${show(now)}`)
      step(`  confirmed by ${show(await untilMenu(done, 4000, `${name} confirmed`))}`)
      return
    }
    step(`  resend: the whole read still equals the gate's 1 s after the press: ${show(now)}`)
  }
}

/**
 * QA_START_MENU=open: Start opens the start menu, Resume parks with nothing pressed and nothing recorded, the stop is
 * logged and sent to Discord once; then B closes the menu as the operator would.
 */
async function parkWithMenuOpen(card: Locator, mongoUri: string, caughtBefore: number, runStart: string): Promise<void> {
  await menuPress('Start, the start menu', 'H.Start.2', (r) => r.lock === 0 && r.menu === -1, menuOpen)
  const open = await menuRead()
  const startMenuLines = backendLog().filter((l) => /\[StartMenu\]/.test(l)).length
  const found = backendLog().filter((l) => FOUND_POKEMON.test(l)).length
  const since = new Date().toISOString()
  await card.getByRole('button', { name: 'Run', exact: true }).click()
  step('Resume run with the start menu open')
  const stop = new RegExp(`^\\s*${ROM}: the save after the catch stopped\\. Waited for a free field to save from; .*press Resume again`)
  await expect.poll(() => {
    const crash = backendLog().find((l) => CRASHED.test(l))
    if (crash) throw new Error(`the event crashed: ${crash}`)
    return backendLog().filter((l) => stop.test(l)).length
  }, { message: 'the stop line after Resume with the start menu open', timeout: 2 * MINUTE, intervals: [1000] }).toBe(1)
  const log = backendLog()
  const at = log.findIndex((l) => stop.test(l))
  step(`the stop, logged: ${log[at - 1].trim()} / ${log[at].trim()}`)
  expect(log[at - 1], 'the stop is a warning of the orchestrator').toMatch(/^warn: ShinyBotHunter\.BotEvents\.OrchestratorEvent/)
  expect(log.filter((l) => FOUND_POKEMON.test(l))[found], 'the catch check\'s line before the stop').toMatch(/Found pokemon: True/)
  await expect.poll(async () => (await dashboardState())?.eventState, { message: 'parked in Waiting after the stop', timeout: 30_000, intervals: [1000] })
    .toBe('Waiting')
  await expect(card.getByText('Resume', { exact: true }), 'Resume offered after the stop').toBeVisible()
  const parked = await menuRead()
  step(`the parked read: ${show(parked)}`)
  expect(show(parked), 'no press by the bot: the start menu read equals the one with the menu just open').toBe(show(open))
  expect(log.filter((l) => /\[StartMenu\]/.test(l)).length, 'no press by the bot: a [StartMenu] line').toBe(startMenuLines)
  expect(flashUnchanged(ROM), 'nothing saved: the flash equals the pristine copy').toBe(true)
  expect(caughtCount(mongoUri, ROM), 'no new CaughtPokemon document yet').toBe(caughtBefore)
  expect(shinyRows(runStart), 'the encounter\'s own row alone').toBe(1)
  expect(log.some((l) => DISCORD_READY.test(l)), 'the backend is logged into Discord').toBe(true)
  await expect.poll(async () => (await discordMessages(since, `${ROM}: the save after the catch stopped`)).length,
    { message: 'one Discord message for the stop', timeout: MINUTE, intervals: [5000] }).toBe(1)
  await menuPress('B, the start menu closed', 'H.B.2', menuOpen, (r) => r.lock === 0)
}
const shinyRows = (runStart: string): number => psqlRows(settings().pg, runStart, ROM).filter((r) => hex8(Number(r[0])) === SHINY_PV).length

test(`RS Wild Encounter catch and Resume${MENU === 'open' ? ', start menu open' : ''}: the shiny caught with a Master Ball, saved through the start menu, recorded, in party slot 2`, async () => {
  expect(['menu', 'found'], 'QA_RS_ARM_AT must be menu or found').toContain(ARM_AT)
  expect(['closed', 'open'], 'QA_START_MENU must be closed or open').toContain(MENU)
  test.setTimeout(25 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  const { mongoUri } = settings()
  removeCheats()
  installCheat(ROM)
  installPristine(ROM)
  step('SA-Wild.SaveRAM and .bak restored from the pristine copy before the run')
  try {
    const caughtBefore = caughtCount(mongoUri, ROM)
    step(`${caughtBefore} matching CaughtPokemon documents before the run`)
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }
    const card = await launchRs(admin, ROM, 'emulator')
    await assertUnarmed()

    // 1. With the bot idle: the Master Ball, and whether Wurmple is a new species.
    const newSpecies = await masterBallAndDex()
    await shotAll('01-launched', pages)
    const runStart = await startWild(card, { mode: 'Spin' })

    // 2. Arm as rs-wild-shiny does; the shiny parks the bot at its action menu.
    await armAndWaitOnShiny(card)
    await shotAll('02-waiting', pages)

    // 3. The catch, pressed by the scenario while the bot is Waiting (no bot press then).
    await throwBall(newSpecies)
    // The nickname question is a yes/no, not a button wait: a fixed wait for it, then B.
    const criterion = '"the scenario catches it itself"'
    await runMacro('W.60;H.B.2')
    step('the nickname question: 60 frames, B (no byte known)')
    await pollWhileWaiting(fieldLock, (v) => v === 0, 30_000, `${criterion}: the free field after B at the nickname (lock 0)`)
    await pollWhileWaiting(fieldBattleBit, (v) => v === 0, 5000, `${criterion}: the free field after B at the nickname (battle bit 0)`)
    const outcome = await readU8(OUTCOME)
    const count = await readU8(PARTY_COUNT)
    const pid = await readU32(PARTY + SLOT_SIZE)
    step(`after the catch: outcome ${outcome}, party count ${count}, slot 2 PID ${hex8(pid)}`)
    expect([outcome, count, hex8(pid)], '"the scenario catches it itself": outcome, party count, slot 2 PID').toEqual([7, 2, SHINY_PV])
    await shotAll('03-caught', pages)

    // 4. Resume: the action's Run beside its "Resume" label. With QA_START_MENU=open, first the park with the menu open.
    if (MENU === 'open') {
      await parkWithMenuOpen(card, mongoUri, caughtBefore, runStart)
      await shotAll('03b-parked-menu-closed', pages)
    }
    const seeksBefore = await resumeAndSave(card)
    if (MENU === 'open') {
      expect(backendLog().flatMap((l) => FOUND_POKEMON.exec(l)?.[1] ?? []), 'the two catch checks').toEqual(['True', 'True'])
    }

    // 5. "the hunt carries on or completes by the milestone": the next seek line, or Complete.
    const carries = '"the hunt carries on or completes by the milestone"'
    const ended = await withCrashText(carries, async () => {
      const deadline = Date.now() + 3 * MINUTE
      while (Date.now() < deadline) {
        if ((await dashboardState())?.eventState === 'Complete') return 'Complete'
        const log = backendLog()
        failOnStop(log)
        if (log.filter((l) => SPIN_LINE.test(l)).length > seeksBefore) return 'a new seek'
        await sleep(2000)
      }
      throw new Error('neither a new [Spin] seek line nor Complete within 180 s')
    })
    step(`after Resume: ${ended}`)
    await shotAll('04-resumed', pages)

    // 6. "one new CaughtPokemon with personality value CD631295". The insert is queued, so poll.
    await expect.poll(() => caughtCount(mongoUri, ROM),
      { message: `"one new CaughtPokemon with personality value ${SHINY_PV}"`, timeout: MINUTE, intervals: [2000] }).toBe(caughtBefore + 1)
    step('one new CaughtPokemon document')
    if (MENU === 'open') expect(shinyRows(runStart), 'one encounters row with the catch\'s PID').toBe(1)

    // 7. The cancels close the emulator, which leaves the flushed SaveRAM; then "the saved SaveRAM holds it in party slot 2".
    if (ended === 'Complete') await cancelBot(card)
    else await cancelEventAndBot(card)
    const saved = '"the saved SaveRAM holds it in party slot 2"'
    const save = fs.readFileSync(saveOf(ROM))
    const slot2 = partySlot(save, 1)
    step(`saved SaveRAM: party count ${partyCount(save)}, slot 2 PID ${hex8(slot2.pid)}`)
    expect(save.subarray(0, FLASH).equals(fs.readFileSync(PRISTINE).subarray(0, FLASH)), `${saved}: the flash equals the pristine copy`).toBe(false)
    expect([partyCount(save), hex8(slot2.pid)], `${saved}: party count and slot 2 PID`).toEqual([2, SHINY_PV])
    await shutdown(frame, admin)
  } finally {
    // Keeps the end-state save in the run folder and restores SA-Wild.SaveRAM and .bak from the pristine copy once EmuHawk has exited.
    await teardown(frame, ROM)
  }
})
