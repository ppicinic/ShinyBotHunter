// hgss-primo-anchor-walk (docs/specs/static-encounter-milestones.md, QA; #718): Static Encounter Run on the saved milestone
// QA Slugma at Violet City - Primo's Slugma Egg, from outside the Pokémon Center. The navigator's walk in through the door to
// Primo's tile (12, 12), facing up, one gated save there (FR-16 to FR-19), no reset before the first cycle (FR-20), and
// Primo's egg (outcome 5). A second launch then shows the save holds the anchor. Run line:
// `npx playwright test hgss-primo-anchor-walk`.
//
// The save, hgss.qa-primo-outside, HeartGold (plan approval on #705, answer 1), is made by the orchestrator from
// hgss.qa-route32 in one session: Violet City (game map 73) at (469, 258), the east end of the Primo line (PrimoEgg.json), five
// Pokémon, the Slugma egg flag 0x15B clear, no Repel steps left (so no "Repel wore off" box on the walk), the field free. Its
// pristine copy is ../shinybothunterqasaves/hgss/qa-primo-outside.SaveRAM; this scenario cannot run until it exists.
import { expect, test, type Page } from '@playwright/test'
import { shotAll, step } from './driver'
import {
  ACTION, backendLog, failOnStop, MINUTE, readPartyCount, readSaveCounter, readTile, runStatic, SAVED, sha256, waitForLine,
  type Tile
} from './static'
import {
  assertLocalStores, cancelBot, cancelEventAndBot, cardWindow, launchHgss, putMilestone, saveOf, shutdown, stageCopy, startFrame,
  subscribe, teardown, WARP, type Frame
} from './milestones'

const HANDLE = 'HG-PrimoWalk'
const MILESTONE = 'QA Slugma'
// Milestone.Id of Violet City - Primo's Slugma Egg, `<map>-static-<species>` (Data/HGSS/static-encounters.json).
const LOCATION = '158-static-218'
// static-encounters.json, the location's Choice: what picking the milestone puts in the drop-down (FR-13).
const CHOICE = "Slugma (Primo's egg)"
// static-encounters.json, the location's Anchor and Facing.
const ANCHOR: Tile = { map: 158, x: 12, y: 12, facing: 'up' }
// hgss.qa-primo-outside's tile (its facing is not part of the save's description).
const OUTSIDE = { map: 73, x: 469, y: 258 }

// --- log lines: each matches one Console.WriteLine, named beside it ---
// HgssPrimoEggEvent.ExecuteWithResultAsync, the walk it hands HgssStaticStart.RunAsync.
const WALKING = /\[PrimoEgg\] walking to the anchor at map 158, tile \(12, 12\) through the navigator\s*$/
// NavigatorEvent.ReturnToStartAsync, once the route from the save's tile is found.
const RETURNING = /\[Navigator\] Returning to start map=158 \(12,12\) from map=73 \(469,258\)\s*$/
// NavigatorEvent.ClearNavigation through FinishReturn, when the last segment is walked.
const ARRIVED = /\[Navigator\] Clearing navigation path \(arrived back at start\) at segment \d+\/\d+\s*$/
// HgssPrimoEggEvent.ExecuteWithResultAsync, after RunAsync returns.
const TRAINER = /\[PrimoEgg\] trainer ID (\d+), password (\d+) (\d+) \/ (\d+) (\d+)\s*$/
// HgssPrimoEggEvent.PromptAsync, after each prompt's words are checked.
const PROMPT_1 = /\[PrimoEgg\] after prompt 1: /
const PROMPT_2 = /\[PrimoEgg\] after prompt 2: /
// HgssPrimoEggEvent.GetEggAsync: 0x800C after prompt 2, the party count with the egg.
const OUTCOME = /\[PrimoEgg\] outcome (\d+) \(party count\)\s*$/
// HgssPrimoEggEvent.GetEggAsync, the egg found in the party.
const EGG = /\[PrimoEgg\] egg in slot (\d), pid=([0-9A-F]{8})\s*$/
// A battle on the walk: BattleOrchestratorEvent's "<name>, isShiny: <bool>", or the walk's stop sentence
// (HgssStaticStart.RunAsync) naming the walker "the navigator in BattleStart" (HgssPrimoEggEvent, NavigatorEvent.ReturnToStartAsync).
const BATTLE = /isShiny: |the navigator in BattleStart/

const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms))
const same = (a: Tile, b: Tile): boolean => JSON.stringify(a) === JSON.stringify(b)

test('Static Encounter Slugma (Primo\'s egg) from outside the Center: the navigator\'s walk through the door, one save facing Primo, outcome 5; the save holds the anchor', async () => {
  test.setTimeout(15 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    stageCopy(HANDLE, { rom: 'HG-Route32.nds', save: 'hgss.qa-primo-outside' })
    // The staged SaveRAM is the reference: the save at Primo writes it, and the .bak moves on every flush.
    const pristine = sha256(saveOf(HANDLE))
    const admin = await startFrame(frame)
    expect((await putMilestone({ game: 'HGSS', name: MILESTONE, location: LOCATION, gameFiles: [HANDLE], archived: false })).status, `${MILESTONE} saved`).toBe(200)
    expect((await subscribe({ game: 'HGSS', phase: MILESTONE, gameName: HANDLE })).status, 'the fixed card').toBeLessThan(300)
    const pages: Record<string, Page> = { admin, card: await cardWindow(frame.app!, `HGSS — ${MILESTONE} (${HANDLE})`) }
    let card = await launchHgss(admin, HANDLE)
    const start = await readTile()
    expect({ map: start.map, x: start.x, y: start.y }, 'not hgss.qa-primo-outside\'s tile').toEqual(OUTSIDE)
    expect(await readPartyCount(), 'the save\'s party is not five').toBe(5)
    const counter = await readSaveCounter()
    step(`save counter before Run: ${counter}`)
    await shotAll('01-outside', pages)

    // 1. Picking QA Slugma fills the drop-down with its location's choice (FR-13); then Run.
    await card.getByRole('button', { name: ACTION, exact: true }).click()
    const phase = card.getByTestId('param-PhaseName').locator('select')
    await expect(phase.locator(`option[value="${MILESTONE}"]`), `${MILESTONE} is not offered`).toHaveCount(1, { timeout: 30_000 })
    await phase.selectOption(MILESTONE)
    await expect(card.getByTestId('param-StaticEncounter').locator('select'), 'the pick did not fill Primo\'s choice').toHaveValue(CHOICE)
    await runStatic(card, CHOICE, MILESTONE)

    // 2. The walk in and the turn log nothing on success, so the tile is read, then the log, every 250 ms from the Run until
    // the log holds the save line; every new tile goes to steps.log. The walk is about 14 s (the line walk's length), the
    // save up to 17.1 s of write (reading 3), and the save line is printed after the flush and the 10 s post-save wait, while
    // the player stands on the anchor until Primo's egg. A tile read before a log read that did not hold the line was read
    // before the line was written: the last such tile is where the turn (FR-18) left the player.
    let before: Tile | null = null
    const deadline = Date.now() + 3 * MINUTE
    while (true) {
      const tile = await readTile()
      if (before === null || !same(tile, before)) step(`tile ${JSON.stringify(tile)}`)
      const log = backendLog()
      if (log.some((l) => SAVED.test(l))) break
      failOnStop(log)
      if (Date.now() > deadline) throw new Error(`no save line within 3 minutes of the Run; last tile ${JSON.stringify(tile)}`)
      before = tile
      await sleep(250)
    }
    expect(before, 'the last tile read before the save line: not Primo\'s tile facing up').toEqual(ANCHOR)
    const saved = SAVED.exec(await waitForLine(SAVED, 1, MINUTE))!.slice(1).map(Number)
    expect(saved, 'the save line: Primo\'s tile and the counter one higher than before Run').toEqual([158, 12, 12, counter + 1])
    await shotAll('02-saved-at-primo', pages)

    // 3. Primo's egg with no reset first (FR-20): the password, two prompts (51 s in the spike), outcome 5, the egg in slot 6.
    await waitForLine(TRAINER, 1, MINUTE)
    expect(Number(OUTCOME.exec(await waitForLine(OUTCOME, 1, 3 * MINUTE))![1]), 'not outcome 5').toBe(5)
    expect(Number(EGG.exec(await waitForLine(EGG, 1, MINUTE))![1]), 'the egg is not in slot 6').toBe(6)
    await shotAll('03-egg', pages)
    await cancelEventAndBot(card)

    // 4. The log: the walk handed to the navigator, its route from the save's tile, a warp onto the Center with the field
    // free (the door), the arrival, the one save, then Primo; no battle on the walk.
    const log = backendLog()
    const all = (pattern: RegExp): number[] => log.flatMap((l, i) => (pattern.test(l) ? [i] : []))
    expect(all(WALKING).length, 'not exactly one walk to the anchor').toBe(1)
    expect(all(RETURNING).length, 'not exactly one route from the save\'s tile').toBe(1)
    expect(all(SAVED).length, 'not exactly one save at the anchor').toBe(1)
    const order = [WALKING, RETURNING, ARRIVED, SAVED, TRAINER, OUTCOME, EGG].map((pattern) => all(pattern)[0] ?? -1)
    step(`log lines: walking ${order[0]}, returning ${order[1]}, arrived ${order[2]}, saved ${order[3]}, trainer ID ${order[4]}, outcome ${order[5]}, egg ${order[6]}`)
    expect(order.filter((i) => i < 0).length, 'a line of the walk, the save or the egg is missing').toBe(0)
    expect(order, 'the walk, the arrival, the save and Primo\'s lines are not in that order').toEqual([...order].sort((a, b) => a - b))
    const door = log.slice(order[1], order[2]).filter((l) => WARP.exec(l)?.[2] === '158' && /Screen = FieldFree/.test(l))
    for (const line of door) step(`door: ${line.trim()}`)
    expect(door.length, 'no warp onto the Center (map 158) with the field free during the walk').toBeGreaterThan(0)
    expect(log.filter((l) => BATTLE.test(l)), 'a battle on the walk').toEqual([])
    // From the walk to the egg, only these [PrimoEgg] lines: nothing between the save and the password (no reset, FR-20).
    const primo = log.slice(order[0], order[6] + 1).filter((l) => l.includes('[PrimoEgg]'))
    const expected = [WALKING, TRAINER, PROMPT_1, PROMPT_2, OUTCOME, EGG]
    expect(primo.length, `the [PrimoEgg] lines from the walk to the egg:\n${primo.join('\n')}`).toBe(expected.length)
    primo.forEach((l, i) => expect(l, `[PrimoEgg] line ${i + 1} from the walk to the egg`).toMatch(expected[i]))

    // 5. The save reached the SaveRAM, now that EmuHawk has exited.
    expect(sha256(saveOf(HANDLE)), `${HANDLE} SaveRAM still equals the staged qa-primo-outside`).not.toBe(pristine)
    step(`${HANDLE} SaveRAM sha256 ${sha256(saveOf(HANDLE))} differs from the staged copy (${pristine})`)

    // 6. The save holds the anchor: Launch Bot + Continue on the same copy loads on Primo's tile facing up, with five Pokémon
    // (the egg came after the save).
    card = await launchHgss(admin, HANDLE)
    expect(await readTile(), 'the relaunch is not on Primo\'s tile facing up').toEqual(ANCHOR)
    expect(await readPartyCount(), 'the relaunched party is not five').toBe(5)
    await shotAll('04-relaunched', pages)
    await cancelBot(card)
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
