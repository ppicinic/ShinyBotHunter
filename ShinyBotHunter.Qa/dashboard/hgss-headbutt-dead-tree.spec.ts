import { spawnSync, type ChildProcess } from 'child_process'
import * as fs from 'fs'
import * as path from 'path'
import { expect, test, type ElectronApplication } from '@playwright/test'
import {
  backendLines, backendLog, dashboardDir, emuHawkRunning, killEmuHawk, killTree, launchDashboard, readU32, runDir, runMacro, settings, sha256, shotAll,
  startBackend, startEmulatorRecorder, step, stopBackend, stopRecorder, toS16, windowByTitle
} from './driver'
import {
  builtFromTile, encounterRows, headbuttMilestone, X_ADDR, Y_ADDR
} from './headbutt'

const ROM = 'HG-Headbutt'
const SAVE = path.join('C:\\BizHawk-2.11', 'NDS', 'SaveRAM', `${ROM}.SaveRAM`)
const START = '(425,464,Down)'
// One step left, then Down: the player faces the tree at (425, 465), which gives no Pokémon for this trainer ID.
const DEAD_TREE = `M.Left.425.${X_ADDR};W.8;H.Down.3;W.10`
// The tree is not one of the location's trees and no tree is chosen, so the Start is refused (#688 E-13).
const NO_TREE_FACED = `no tree is chosen for ${ROM} and the bot is not facing one of its trees; choose a tree in the Milestone Editor or stand facing one.`

test('HGSS Headbutt facing a tree with no Pokémon: the Start is refused with nothing pressed, cancel', async () => {
  let backend: ChildProcess | null = null
  let app: ElectronApplication | null = null
  // Before the try, so the finally block never kills an emulator this run did not start.
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  const { pg } = settings()
  try {
    // 1. Build the dashboard so out/ carries the current test ids.
    const build = spawnSync('npm run build', { cwd: dashboardDir, shell: true, encoding: 'utf8' })
    fs.writeFileSync(path.join(runDir, 'dashboard-build.log'), build.stdout + build.stderr)
    expect(build.status, 'npm run build in PokemonDashboard failed; see dashboard-build.log').toBe(0)

    // 2. Preconditions.
    expect(fs.existsSync(SAVE), `missing ${SAVE}`).toBe(true)
    expect(fs.existsSync(SAVE + '.bak'), `missing ${SAVE}.bak`).toBe(true)
    step(`SaveRAM sha256 ${sha256(SAVE)}, .bak sha256 ${sha256(SAVE + '.bak')}`)

    // 3. Backend.
    backend = await startBackend()
    step('backend up on localhost:5000')

    // 4. Dashboard and its windows. Counts come from backend.log and Postgres, so no milestone window.
    app = await launchDashboard(path.join(runDir, 'videos'))
    const admin = await windowByTitle(app, 'Pokemon Dashboard — Admin', 60_000)
    const recent = await windowByTitle(app, 'Pokemon Dashboard — Recent Encounters', 60_000)
    const pages = { admin, recent }
    step('windows attached')

    // 5. Launch the bot through the top-level action.
    await admin.getByRole('button', { name: 'Bot Control', exact: true }).click()
    const launch = admin.getByTestId('top-level-action-Launch Bot + Continue')
    await launch.locator('select').selectOption(ROM)
    await launch.getByRole('button', { name: 'Start', exact: true }).click()
    const card = admin.getByTestId('emulator-card-0')
    const wildPicker = card.getByRole('button', { name: 'Wild Encounter', exact: true })
    await expect(wildPicker).toBeVisible({ timeout: 5 * 60 * 1000 })
    // The card appears before the Continue macro has run; the form's button reads "Starting..." until the launch request returns.
    await expect(launch.getByRole('button', { name: 'Start', exact: true })).toBeVisible({ timeout: 5 * 60 * 1000 })
    startEmulatorRecorder()
    await shotAll('01-launched', pages)

    // 6. Face the dead tree, once the overworld has faded in (the position reads -1 until then).
    await expect.poll(async () => toS16(await readU32(Y_ADDR)), { timeout: 60_000, intervals: [500] }).toBeGreaterThan(0)
    step(`save's tile ${await builtFromTile()}`)
    await runMacro(DEAD_TREE)
    const startTile = await builtFromTile()
    step(`start tile after ${DEAD_TREE}: ${startTile}`)
    expect(startTile, 'the setup macro did not leave the player facing the dead tree').toBe(START)
    await shotAll('01-dead-tree', pages)

    // 7. Wild Encounter, ShinyTarget, Headbutt, TrainType left at None. Headbutt must be offered with no workaround.
    await wildPicker.click()
    const milestone = await headbuttMilestone(card)
    await card.getByTestId('param-PhaseName').locator('select').selectOption(milestone)
    await card.getByTestId('param-TargetType').locator('select').selectOption('ShinyTarget')
    const headbutt = card.getByTestId('param-EncounterType').locator('option[value="Headbutt"]')
    await expect(headbutt).toBeAttached({ timeout: 30_000 })
    const label = (await headbutt.textContent()) ?? ''
    step(`Headbutt option: "${label}", disabled ${await headbutt.isDisabled()}`)
    expect(await headbutt.isDisabled(), `Headbutt is not offered: "${label}"`).toBe(false)
    await card.getByTestId('param-EncounterType').locator('select').selectOption('Headbutt')
    const runStart = new Date().toISOString()
    // The last element is the empty string after the final newline; the first line after the click replaces it.
    const from = backendLog().length - 1
    await card.getByRole('button', { name: 'Run', exact: true }).click()
    step(`Run clicked at ${runStart}: ${milestone}, ShinyTarget, Headbutt`)

    // 8. The Start is refused in the card's red box, with nothing pressed: no cycle, no start tile, the player where it stood.
    const refusal = card.locator('div[class~="bg-red-900/20"]')
    await expect(refusal).toContainText(NO_TREE_FACED, { timeout: 30_000 })
    step(`refused: "${(await refusal.innerText()).trim()}"`)
    await shotAll('02-refused', pages)
    expect(backendLines(/\[Headbutt\] start=|\[Orchestrator\] Start tile captured:/, from), 'a cycle or start tile after the refusal').toEqual([])
    expect(await builtFromTile(), 'the player moved after the refusal').toBe(START)
    expect(backendLines(/crashed/, from), 'a crash after the Start').toEqual([])
    await expect(wildPicker, 'the card after the refusal').toBeVisible({ timeout: 60_000 })

    // 9. Cancel removes the bot and closes the emulator.
    await card.getByRole('button', { name: 'Cancel', exact: true }).click()
    await card.getByRole('button', { name: 'Yes', exact: true }).click()
    await expect(card).toHaveCount(0, { timeout: 60_000 })
    await stopRecorder()
    await expect.poll(emuHawkRunning, { timeout: 60_000 }).toBe(false)
    step('bot cancelled; no EmuHawk running')
    await shotAll('05-bot-cancelled', pages)

    // 10. Nothing was saved in game.
    expect(fs.readFileSync(SAVE).equals(fs.readFileSync(SAVE + '.bak')), 'SaveRAM differs from its .bak').toBe(true)
    step(`SaveRAM equals .bak (sha256 ${sha256(SAVE)})`)

    // 11. Closing Electron finalises the videos.
    const video = admin.video()
    expect(video, 'no video for the Admin window').not.toBeNull()
    await app.close()
    app = null
    await video!.saveAs(path.join(runDir, 'admin.webm'))
    step('admin.webm saved')

    // 12. The documented shutdown, then no row.
    const exitCode = await stopBackend(backend)
    expect(exitCode, 'backend did not exit within 60 s of "end"').not.toBeNull()
    backend = null
    step(`backend exited with ${exitCode}`)
    expect(encounterRows(pg, ROM, milestone, runStart).length, 'a row after a refused Start').toBe(0)
  } finally {
    // Failure path: leave nothing running. A forced kill does not flush SaveRAM.
    await stopRecorder()
    if (app) await app.close().catch(() => undefined)
    if (backend && backend.exitCode === null) killTree(backend.pid!)
    if (emuHawkRunning()) killEmuHawk()
    // On every outcome: a forced kill must not have changed the save either.
    if (fs.existsSync(SAVE) && fs.existsSync(SAVE + '.bak')) {
      const same = fs.readFileSync(SAVE).equals(fs.readFileSync(SAVE + '.bak'))
      step(`after teardown: SaveRAM ${same ? 'equals' : 'DIFFERS FROM'} .bak (SaveRAM sha256 ${sha256(SAVE)}, .bak sha256 ${sha256(SAVE + '.bak')})`)
    }
  }
})
