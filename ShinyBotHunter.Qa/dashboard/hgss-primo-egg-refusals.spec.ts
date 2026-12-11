import * as fs from 'fs'
import * as path from 'path'
import { expect, test, type Page } from '@playwright/test'
import { emuHawkRunning, readU16, readU32, runDir, shotAll, startEmulatorRecorder, step, stopRecorder, toS16 } from './driver'
import { assertLocalStores, saveOf, shutdown, stageCopy, startFrame, teardown, type Frame } from './milestones'
import { ACTION } from './static'

// hgss.qa-route33: six Pokémon, on Route 33. Start no longer checks where the player stands (FR-15),
// so only the party check can refuse (plan approval on #705, answer 2).
const HANDLE = 'HG-PrimoRefuse'
const ANCHOR_ADDR = 0x21d4158
const MAP_ID_OFFSET = -0x22da4
const X_ADDR = 0x21da6f4
const Y_ADDR = 0x21da6fc
const PHASE = 'Primo Slugma'
// Data/HGSS/static-encounters.json, Primo's Choice. Primo Slugma has no location, so picking it fills nothing (FR-13).
const CHOICE = "Slugma (Primo's egg)"
// BotService.PartyFull(6), thrown by EnsurePartyHasRoomForEggAsync from StartPrimoEggAsync before the event starts. StartPrimoEggAsync
// refuses a Slugma or a Slugma egg in the party first (#723), so the save's six must hold no Slugma.
const FULL_SENTENCE = 'Party is full (6/6). The egg needs a free party slot or the NPC will not hand it over. Deposit or release a pokemon before starting this hunt.'

const backendLines = (pattern: RegExp): string[] =>
  fs.readFileSync(path.join(runDir, 'backend.log'), 'utf8').split(/\r?\n/).filter((l) => pattern.test(l))

async function readTile(): Promise<{ map: number; x: number; y: number }> {
  const map = await readU16((await readU32(ANCHOR_ADDR)) + MAP_ID_OFFSET)
  return { map, x: toS16(await readU32(X_ADDR)), y: toS16(await readU32(Y_ADDR)) }
}

test('Static Encounter Slugma (Primo\'s egg) through the dashboard: a full party is refused at Run', async () => {
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  // Before the try, so a refused stage never runs a teardown that closes an emulator this run did not start.
  stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-route33' })
  try {
    // 1.-3. Dashboard build, backend, dashboard, Bot Control.
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }
    const launch = admin.getByTestId('top-level-action-Launch Bot + Continue')
    const card = admin.getByTestId('emulator-card-0')
    const picker = card.getByRole('button', { name: ACTION, exact: true })

    const launchBot = async (rom: string, recording: string): Promise<void> => {
      await launch.locator('select').selectOption(rom)
      await launch.getByRole('button', { name: 'Start', exact: true }).click()
      await expect(picker).toBeVisible({ timeout: 5 * 60 * 1000 })
      // The card appears before the Continue macro has run; the form's button reads "Starting..." until the launch request returns.
      await expect(launch.getByRole('button', { name: 'Start', exact: true })).toBeVisible({ timeout: 5 * 60 * 1000 })
      startEmulatorRecorder(recording)
      // The position reads -1 until the overworld has faded in.
      await expect.poll(async () => toS16(await readU32(Y_ADDR)), { timeout: 60_000, intervals: [500] }).toBeGreaterThan(0)
      step(`${rom} launched: ${JSON.stringify(await readTile())}`)
    }

    // Run, then the card's red message holds the sentence; the card still offers its actions and no event started.
    const runRefused = async (name: string, sentence: string): Promise<string> => {
      await picker.click()
      await card.getByTestId('param-PhaseName').locator('select').selectOption(PHASE)
      await card.getByTestId('param-StaticEncounter').locator('select').selectOption(CHOICE)
      await card.getByRole('button', { name: 'Run', exact: true }).click()
      const message = card.locator('div.text-red-400')
      await expect(message).toContainText(sentence, { timeout: 60_000 })
      const text = (await message.textContent())!.trim()
      step(`${name}: ${text}`)
      await expect(picker).toBeVisible()
      const state = await (await fetch('http://localhost:5000/api/bot/getDashboardState')).json()
      step(`${name}: dashboard state ${JSON.stringify(state)}`)
      expect(state['0']?.eventState, `${name}: an event is running`).toBe('None')
      expect(backendLines(/\[PrimoEgg\]/), `${name}: the Primo event logged`).toEqual([])
      expect(backendLines(/\[Static\]/), `${name}: the start logged`).toEqual([])
      await shotAll(name, pages)
      return text
    }

    // One Cancel removes the idle bot and closes its emulator; the save is untouched.
    const cancelBot = async (rom: string): Promise<void> => {
      await card.getByRole('button', { name: 'Cancel', exact: true }).click()
      await card.getByRole('button', { name: 'Yes', exact: true }).click()
      await expect(card).toHaveCount(0, { timeout: 60_000 })
      await stopRecorder()
      await expect.poll(emuHawkRunning, { timeout: 60_000 }).toBe(false)
      expect(fs.readFileSync(saveOf(rom)).equals(fs.readFileSync(saveOf(rom) + '.bak')), `${rom} SaveRAM differs from its .bak`).toBe(true)
      step(`${rom}: bot cancelled, no EmuHawk, SaveRAM equals .bak`)
    }

    // 4. A full party (FR-2). Start checks for a Slugma or a Slugma egg in the party first (#723), then the free slot.
    await launchBot(HANDLE, 'refusal-full')
    await shotAll('01-full-launched', pages)
    expect(await runRefused('02-full-party', FULL_SENTENCE), 'the full-party message is not exactly the sentence').toBe(FULL_SENTENCE)
    await cancelBot(HANDLE)

    // 5.-6. Closing Electron finalises the videos; then the documented shutdown.
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
