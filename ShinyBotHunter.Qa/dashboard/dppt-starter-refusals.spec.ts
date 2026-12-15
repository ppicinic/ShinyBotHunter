// dppt-starter-refusals (docs/specs/dppt-starter-hunt.md FR-7, QA; #783): no emulator. Each case POSTs startTopLevelAction
// and must come back a 400 with exactly the sentence MultiStarterHuntEvent.From throws (the sentences StarterHuntEntryTests
// checks); then, through the Admin UI, Start stays disabled on a Platinum box with no rival name. Afterwards no EmuHawk runs
// and the PhaseStates collection has no new document. Needs Pt-Starter, D-Starter and SA-Wild in the ROM folder.
// Run line: `npx playwright test dppt-starter-refusals` (about 3 minutes).
import * as fs from 'fs'
import * as path from 'path'
import { expect, test } from '@playwright/test'
import { emuHawkRunning, mongo, rest, step } from './driver'
import { fillStarterHunt, SHIPPED } from './dppt-starter'
import { assertLocalStores, config, milestoneDoc, teardown } from './milestones'
import { MINUTE, shutdown, startFrame, type Frame } from './static'

const ACTION = 'Shiny Starter Hunt'
// A Platinum box that Start accepts; each case changes one thing.
const BOX = { gameName: 'Pt-Starter', starter: 'Turtwig', phaseName: SHIPPED.Pt.Turtwig, trainerName: 'Spike', trainerGender: 'Boy', rivalName: 'Barry' }
const body = (mode: string, legs: Record<string, unknown>[], phaseName?: string): Record<string, unknown> =>
  ({ eventName: ACTION, mode, emulators: 1, legs, ...(phaseName ? { phaseName } : {}) })

// The sentences of MultiStarterHuntEvent.From, in the order of CASES.
const CASES: { name: string; body: Record<string, unknown>; sentence: string }[] = [
  {
    name: 'no trainer name (Diamond)', body: body('DP', [{ ...BOX, gameName: 'D-Starter', phaseName: SHIPPED.DP.Turtwig, trainerName: '' }]),
    sentence: 'Every Diamond, Pearl or Platinum starter needs a trainer name.'
  },
  { name: 'no rival name', body: body('Pt', [{ ...BOX, rivalName: '' }]), sentence: 'Every Diamond, Pearl or Platinum starter needs a rival name.' },
  { name: 'a bad name', body: body('Pt', [{ ...BOX, trainerName: 'Bad Name' }]), sentence: 'TrainerName must be 1 to 7 letters or digits.' },
  {
    name: 'Turtwig under Chimchar\'s milestone', body: body('Pt', [{ ...BOX, phaseName: SHIPPED.Pt.Chimchar }]),
    sentence: 'That milestone is for Chimchar at Route 201.'
  },
  {
    name: 'a Ruby / Sapphire entry with a trainer name', body: body('RS', [{ gameName: 'SA-Wild', starter: 'Mudkip', trainerName: 'Brendan' }], 'Route 101'),
    sentence: 'Milestone per starter, trainer name, gender and rival name are for Diamond, Pearl and Platinum.'
  },
  { name: 'Piplup on a Sapphire ROM', body: body('RS', [{ gameName: 'SA-Wild', starter: 'Piplup' }], 'Route 101'), sentence: 'Sapphire has Treecko, Torchic and Mudkip.' }
]

test('dppt-starter-refusals: every FR-7 refusal is a 400 with its sentence, and Start stays disabled with no rival name', async () => {
  test.setTimeout(10 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  expect(emuHawkRunning(), 'an EmuHawk is already running; close it first').toBe(false)
  for (const rom of ['Pt-Starter.nds', 'D-Starter.nds', 'SA-Wild.gba']) {
    expect(fs.existsSync(path.join(config().romDir, rom)), `${rom} is not in the ROM folder (the plan's step 1 stages it)`).toBe(true)
  }
  const phaseStates = (): number => mongo('db.PhaseStates.countDocuments({})')
  const before = phaseStates()
  step(`${before} PhaseStates documents before the run`)
  try {
    const admin = await startFrame(frame)
    // The milestone case needs the shipped milestone at its place: without a location the Start would be accepted.
    expect(milestoneDoc('Pt', SHIPPED.Pt.Chimchar)?.Location, `${SHIPPED.Pt.Chimchar} is not in Mongo at its static entry`).toBe('342-static-390')

    for (const c of CASES) {
      const res = await rest('POST', 'startTopLevelAction', c.body)
      expect([res.status, res.text], c.name).toEqual([400, c.sentence])
    }

    // Through the Admin UI: Milestone and TrainerName set, RivalName empty.
    const start = await fillStarterHunt(admin, 'Pt', [{ game: 'Pt-Starter', starter: 'Piplup', milestone: SHIPPED.Pt.Piplup, trainerName: 'Spike', rival: '' }])
    await expect(start, 'Start with no rival name').toBeDisabled()
    step('Start is disabled with RivalName empty')

    expect(emuHawkRunning(), 'an EmuHawk runs after the refusals').toBe(false)
    expect(phaseStates(), 'a PhaseStates document was written by a refused Start').toBe(before)
    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
