// hgss-plan-editor-tab (docs/specs/milestone-builder-rework.md, "Plans, as the owner redefined them"; #621 R8c1): the
// Admin > Plan Editor tab with no emulator. A new HGSS plan with a Night rule and a default, each a whole Wild Encounter
// hunt; its stored body read back; the form as saved on reselect; a Wait rule; Up and Down; the taken name; rename and
// delete; the server's refusal sentences in the tab; and what a step's milestone and action selects offer, a Static
// Encounter step's included (docs/specs/static-encounter-milestones.md, "Plan steps": its fields, the Sinjoh choices greyed,
// the fill on a pick and the hint line). Run line: `npx playwright test hgss-plan-editor-tab`.
import { expect, test, type Locator, type Page } from '@playwright/test'
import { shotAll, step } from './driver'
import { assertLocalStores, putMilestone, putPlan, shutdown, startFrame, teardown, type Frame, type Game } from './milestones'
import { API, MINUTE } from './static'

const PLAN = 'QA Nights'
const RENAMED = 'QA Nights 2'
const BAD = 'QA Bad Step'
const RS_PLAN = 'QA RS Plan'
const R30 = 'QA Route 30'
const R32 = 'QA Route 32'
const ARCHIVED = 'QA Plan Archived'
// A file no bot runs: QA Route 32 is ticked for it only, and the editor offers it anyway.
const OTHER_FILE = 'HG-PlanTabOther'
// At Violet City - Primo's Slugma Egg and Sinjoh Ruins - Dialga (Milestone.Id `<map>-static-<species>`).
const SLUGMA = 'QA Plan Slugma'
const DIALGA = 'QA Plan Dialga'
// GET plans/steps: Plan.StepActions in its order (HuntPlan.cs).
const STEP_ACTIONS = ['Wild Encounter', 'Static Encounter', 'Wait']
// The Static Encounter step's choices select: ActionParamFields' "Select..." option, then PlanEditorTab.stepSchemas' choices in
// GET milestones/HGSS/locations' order (Data/HGSS/static-encounters.json), each one that cannot be walked to greyed and read
// "<choice> - cannot be walked to" (ActionParamFields.listedChoices): [value, text, disabled].
const STATIC_CHOICES = [
  ['', 'Select...', false],
  ['Dialga (Sinjoh Ruins)', 'Dialga (Sinjoh Ruins) - cannot be walked to', true],
  ['Palkia (Sinjoh Ruins)', 'Palkia (Sinjoh Ruins) - cannot be walked to', true],
  ['Giratina (Sinjoh Ruins)', 'Giratina (Sinjoh Ruins) - cannot be walked to', true],
  ["Slugma (Primo's egg)", "Slugma (Primo's egg)", false]
]
// PlanEditorTab's plan-static-hint, shown while any step is a Static Encounter.
const STATIC_HINT = "A Static Encounter step walks to Primo, saves on the anchor and hatches eggs. It can leave only after a cycle's reset, " +
  'so a rule can run up to one cycle (about 14 minutes) late.'

type Stored = { status: number; json: any }
async function stored(game: Game, name: string): Promise<Stored> {
  const res = await fetch(`${API}/plans/${game}/${encodeURIComponent(name)}`)
  const text = await res.text()
  step(`GET plans/${game}/${name} -> ${res.status} ${text.slice(0, 600)}`)
  return { status: res.status, json: res.status === 200 ? JSON.parse(text) : null }
}

// The stored step's fields other than the action, set or not (the API writes an unset field as null).
const setFields = (args: Record<string, unknown>): Record<string, unknown> =>
  Object.fromEntries(Object.entries(args).filter(([k, v]) => k !== 'eventName' && v !== null))

const values = (select: Locator): Promise<string[]> =>
  select.locator('option').evaluateAll((os) => os.map((o) => (o as HTMLOptionElement).value).filter((v) => v !== ''))

test('hgss-plan-editor-tab: a new plan of whole hunts, stored, reselected, Wait, order, rename, delete, refusals, the selects', async () => {
  test.setTimeout(15 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  assertLocalStores()
  try {
    const admin = await startFrame(frame)
    const pages: Record<string, Page> = { admin }
    expect((await putMilestone({ game: 'HGSS', name: R30, location: '34-land', gameFiles: [], archived: false })).status, `save ${R30}`).toBe(200)
    expect((await putMilestone({ game: 'HGSS', name: R32, location: '36-land', gameFiles: [OTHER_FILE], archived: false })).status, `save ${R32}`).toBe(200)
    expect((await putMilestone({ game: 'HGSS', name: ARCHIVED, location: '34-land', gameFiles: [], archived: true })).status, `save ${ARCHIVED}`).toBe(200)
    expect((await putMilestone({ game: 'HGSS', name: SLUGMA, location: '158-static-218', gameFiles: [], archived: false })).status, `save ${SLUGMA}`).toBe(200)
    expect((await putMilestone({ game: 'HGSS', name: DIALGA, location: '522-static-483', gameFiles: [], archived: false })).status, `save ${DIALGA}`).toBe(200)
    // The tab saves these names itself. putPlan claims a name for the teardown before its PUT, and fails on a name this run did
    // not make; this body (a default with no milestone) is refused, so nothing is stored and the tab's new plan is new.
    for (const name of [PLAN, RENAMED, BAD]) {
      const res = await putPlan('HGSS', { name, rules: [], default: { eventName: 'Wild Encounter' }, endWhenComplete: false })
      expect([res.status, res.text], `the claim of ${name}`).toEqual([400, 'The default: Wild Encounter needs PhaseName.'])
    }
    // RS has no plans at all: the REST refusal, which claims the name the tab tries below.
    const rs = await putPlan('RS', { name: RS_PLAN, rules: [], default: { eventName: 'Wait' }, endWhenComplete: false })
    expect([rs.status, rs.text], 'PUT an RS plan').toEqual([400, 'RS has no in-game clock, so it has no plans.'])

    // The tab mounts on its click and reads the metadata then, so after the fixtures.
    const metadata = (await (await fetch(`${API}/metadata`)).json()) as { games: Record<string, { phases: { name: string; archived: boolean; location: string | null }[] }> }
    const locations = (await (await fetch(`${API}/milestones/HGSS/locations`)).json()) as { id: string; modality: string; static?: { walkable: boolean } | null }[]
    const at = (p: { location: string | null }): (typeof locations)[number] | undefined => locations.find((l) => l.id === p.location)
    const live = metadata.games.HGSS.phases.filter((p) => !p.archived)
    // ActionParamFields.offeredMilestones: a Wild Encounter step lists every milestone but those at a static location; a Static
    // Encounter step lists those and the ones with no location (or one the locations do not hold), except a static location
    // that cannot be walked to, which PlanEditorTab.editorMilestones leaves out of every step.
    const offered = live.filter((p) => at(p)?.modality !== 'Static').map((p) => p.name).sort()
    const staticOffered = live.filter((p) => at(p) === undefined || (at(p)!.modality === 'Static' && at(p)!.static?.walkable !== false)).map((p) => p.name).sort()
    await admin.getByRole('button', { name: 'Plan Editor', exact: true }).click()
    const tab = (id: string): Locator => admin.getByTestId(id)
    // getByTestId matches the whole id, so plan-rule-1 is the first rule's container and never plan-rule-up.
    const rule = (n: number): Locator => tab(`plan-rule-${n}`)
    const deflt = tab('plan-default')
    const field = (scope: Locator, param: string): Locator => scope.getByTestId(`param-${param}`)
    const milestone = (scope: Locator): Locator => field(scope, 'PhaseName').locator('select')
    const select = tab('plan-select')
    const save = tab('plan-save')
    // A Save, Rename or Delete puts back the form as it was at its click once its response is handled, and only then reads
    // "Save plan" again (busy cleared): the next edit waits for that, so the response cannot undo it.
    const settled = (what: string): Promise<void> => expect(save, `${what}: the response handled`).toHaveText('Save plan', { timeout: 30_000 })
    await tab('plan-game').selectOption('HGSS')
    await expect(select, 'a new plan is open').toHaveValue('', { timeout: 30_000 })

    // A step's selects: every non-archived HGSS milestone whatever its ticks but those at a static location, no Incomplete
    // only; the actions GET plans/steps sends.
    expect((await values(milestone(deflt))).sort(), '"every non-archived HGSS milestone whatever its ticks", none at a static location').toEqual(offered)
    expect(offered, `${R32}, ticked only for ${OTHER_FILE}, is offered`).toContain(R32)
    expect(offered, `"not an archived one": ${ARCHIVED}`).not.toContain(ARCHIVED)
    expect(offered, `${SLUGMA}, at a static location, is offered to a Wild Encounter step`).not.toContain(SLUGMA)
    await expect(admin.getByText('Incomplete only'), '"shows no Incomplete only"').toHaveCount(0)
    expect(await values(deflt.getByTestId('plan-step-action')), 'the action select: GET plans/steps').toEqual(STEP_ACTIONS)
    await expect(tab('plan-static-hint'), 'the Static Encounter hint with no such step').toHaveCount(0)
    await shotAll('01-new-plan', pages)

    // A Static Encounter step: its two fields, the milestones at Primo's egg and with no location, the Sinjoh choices greyed,
    // the fill on a pick (ActionParamFields.launchFill) and the hint; then removed, so the plan below is as before.
    await tab('plan-add-rule').click()
    await rule(1).getByTestId('plan-step-action').selectOption('Static Encounter')
    await expect(tab('plan-static-hint'), 'the Static Encounter hint').toHaveText(STATIC_HINT)
    await expect(rule(1).locator('[data-testid^="param-"]'), 'the Static Encounter step\'s fields').toHaveCount(2)
    const choices = field(rule(1), 'StaticEncounter').locator('select')
    await expect(choices, 'the Static Encounter choice before a pick').toHaveValue('')
    expect(await choices.locator('option').evaluateAll((os) => os.map((o) => [(o as HTMLOptionElement).value, (o.textContent ?? '').trim(), (o as HTMLOptionElement).disabled])),
      'the Static Encounter choices: the Sinjoh ones greyed').toEqual(STATIC_CHOICES)
    expect((await values(milestone(rule(1)))).sort(), 'the Static Encounter step\'s milestones').toEqual(staticOffered)
    expect(staticOffered, `${SLUGMA}, at Primo's egg, is offered to a Static Encounter step`).toContain(SLUGMA)
    expect(staticOffered, `${DIALGA}, at a stage that cannot be walked to, is offered`).not.toContain(DIALGA)
    expect(staticOffered, `${R30}, at a land location, is offered to a Static Encounter step`).not.toContain(R30)
    await milestone(rule(1)).selectOption(SLUGMA)
    await expect(choices, `the pick of ${SLUGMA} fills its choice`).toHaveValue("Slugma (Primo's egg)")
    await shotAll('01b-static-step', pages)
    await rule(1).getByTestId('plan-rule-remove').click()
    await expect(rule(1), 'the Static Encounter rule removed').toHaveCount(0)
    await expect(tab('plan-static-hint'), 'the Static Encounter hint after the rule\'s removal').toHaveCount(0)

    // A pick fills Encounter Type and the range from the milestone's generated spot (A-5): Route 30 - Grass runs left-right 4,
    // Route 32 - Grass left-right 3.
    const expectFill = async (scope: Locator, what: string, x: string): Promise<void> => {
      await expect(field(scope, 'EncounterType').locator('select'), `${what}: the filled Encounter Type`).toHaveValue('Run')
      await expect(field(scope, 'xRange').locator('input'), `${what}: the filled X range`).toHaveValue(x)
      await expect(field(scope, 'yRange').locator('input'), `${what}: the filled Y range`).toHaveValue('0')
    }

    // A new plan: rule 1 Night, Wild Encounter QA Route 30, PhaseTarget, Run, x 1 (edited); the default QA Route 32 as filled,
    // Standard 30, Pickup.
    await tab('plan-name').fill(PLAN)
    await tab('plan-add-rule').click()
    await rule(1).getByTestId('plan-time-Night').click()
    await expect(rule(1).getByTestId('plan-time-Night')).toHaveAttribute('aria-pressed', 'true')
    await milestone(rule(1)).selectOption(R30)
    await expectFill(rule(1), `rule 1 on ${R30}`, '4')
    await field(rule(1), 'TargetType').locator('select').selectOption('PhaseTarget')
    await field(rule(1), 'xRange').locator('input').fill('1')
    await milestone(deflt).selectOption(R32)
    await expectFill(deflt, `the default on ${R32}`, '3')
    await field(deflt, 'TargetType').locator('select').selectOption('PhaseTarget')
    await field(deflt, 'TrainType').locator('select').selectOption('Standard')
    await field(deflt, 'TargetLevel').locator('input').fill('30')
    const pickup = field(deflt, 'Pickup').locator('input[type="checkbox"]')
    await pickup.click()
    await expect(pickup).toBeChecked()
    await shotAll('02-filled', pages)
    await save.click()
    // The select shows the saved name once the list read after the Save holds it.
    await expect(select, `the plan select after the Save of ${PLAN}`).toHaveValue(PLAN, { timeout: 30_000 })
    await settled(`the Save of ${PLAN}`)

    const first = await stored('HGSS', PLAN)
    expect(first.status, `GET plans/HGSS/${PLAN}`).toBe(200)
    expect([first.json.rules.length, first.json.endWhenComplete], 'one rule; Plan ends Never').toEqual([1, false])
    const [r1] = first.json.rules
    expect([r1.times, r1.weekdays], '"the rule is { times: [Night], weekdays: [] }"').toEqual([['Night'], []])
    expect([r1.arguments.eventName, setFields(r1.arguments)], 'the rule\'s step').toEqual(['Wild Encounter',
      { phaseName: R30, targetType: 'PhaseTarget', encounterType: 'Run', xRange: 1, yRange: 0, trainType: 'None' }])
    expect([first.json.default.eventName, setFields(first.json.default)], '"the unedited default stores no encounter type or range"').toEqual(['Wild Encounter',
      { phaseName: R32, targetType: 'PhaseTarget', trainType: 'Standard', targetLevel: 30, pickup: true }])

    // The taken name: a new plan named as a saved one cannot be saved.
    await select.selectOption('')
    await tab('plan-name').fill(PLAN)
    await expect(save, 'Save for a new plan under a saved name').toBeDisabled()
    await expect(admin.getByText('already a plan', { exact: true }), 'the "already a plan" note').toBeVisible()

    // Reselect: the fields are as saved.
    await select.selectOption(PLAN)
    await expect(tab('plan-name')).toHaveValue(PLAN)
    for (const [time, on] of [['Morning', 'false'], ['Day', 'false'], ['Night', 'true']]) {
      await expect(rule(1).getByTestId(`plan-time-${time}`), `rule 1 ${time} as saved`).toHaveAttribute('aria-pressed', on)
    }
    await expect(milestone(rule(1)), 'rule 1\'s milestone as saved').toHaveValue(R30)
    await expect(field(rule(1), 'EncounterType').locator('select')).toHaveValue('Run')
    await expect(field(rule(1), 'xRange').locator('input')).toHaveValue('1')
    await expect(milestone(deflt), 'the default\'s milestone as saved').toHaveValue(R32)
    await expectFill(deflt, 'the default reselected, stored with no encounter type', '3')
    await expect(field(deflt, 'TrainType').locator('select')).toHaveValue('Standard')
    await expect(field(deflt, 'TargetLevel').locator('input')).toHaveValue('30')
    await expect(pickup, 'Pickup as saved').toBeChecked()
    await expect(tab('plan-ends')).toHaveValue('never')
    await shotAll('03-reselected', pages)

    // A second rule, Friday Morning with Wait, stored as { eventName: 'Wait' } and nothing else.
    await tab('plan-add-rule').click()
    await rule(2).getByTestId('plan-step-action').selectOption('Wait')
    await expect(rule(2).getByText('(this step has no options)', { exact: true })).toBeVisible()
    await rule(2).getByTestId('plan-time-Morning').click()
    await expect(rule(2).getByTestId('plan-time-Morning')).toHaveAttribute('aria-pressed', 'true')
    await rule(2).getByTestId('plan-day-Friday').click()
    await expect(rule(2).getByTestId('plan-day-Friday')).toHaveAttribute('aria-pressed', 'true')
    const order = async (): Promise<string[]> => ((await stored('HGSS', PLAN)).json?.rules ?? []).map((r: any) => r.arguments.eventName)
    await save.click()
    await expect.poll(order, { message: 'the Save of the Wait rule', timeout: 30_000 }).toEqual(['Wild Encounter', 'Wait'])
    await settled('the Save of the Wait rule')
    const wait = (await stored('HGSS', PLAN)).json.rules[1]
    expect([wait.times, wait.weekdays, wait.arguments.eventName, setFields(wait.arguments)], '"saved as { eventName: Wait }"')
      .toEqual([['Morning'], ['Friday'], 'Wait', {}])

    // Up and Down change the stored order; Up is disabled on the first rule (and Down on the last).
    await expect(rule(1).getByTestId('plan-rule-up'), '"Up is disabled on the first rule"').toBeDisabled()
    await expect(rule(2).getByTestId('plan-rule-down')).toBeDisabled()
    await rule(2).getByTestId('plan-rule-up').click()
    await expect(rule(1).getByTestId('plan-step-action'), 'rule 1 after Up').toHaveValue('Wait')
    await save.click()
    await expect.poll(order, { message: 'the stored order after Up', timeout: 30_000 }).toEqual(['Wait', 'Wild Encounter'])
    await settled('the Save after Up')
    await rule(1).getByTestId('plan-rule-down').click()
    await expect(rule(1).getByTestId('plan-step-action'), 'rule 1 after Down').toHaveValue('Wild Encounter')
    await save.click()
    await expect.poll(order, { message: 'the stored order after Down', timeout: 30_000 }).toEqual(['Wild Encounter', 'Wait'])
    await settled('the Save after Down')
    await shotAll('04-order', pages)

    // Rename, then Delete with Yes.
    await tab('plan-name').fill(RENAMED)
    await tab('plan-rename').click()
    await expect(select, `the plan select after the rename to ${RENAMED}`).toHaveValue(RENAMED, { timeout: 30_000 })
    await settled('the rename')
    expect((await stored('HGSS', PLAN)).status, '"the old name is 404"').toBe(404)
    expect((await stored('HGSS', RENAMED)).status, '"the new 200"').toBe(200)
    await tab('plan-delete').click()
    await tab('plan-delete-yes').click()
    await expect(select, 'a new plan after the delete').toHaveValue('', { timeout: 30_000 })
    await settled('the delete')
    await expect.poll(async () => (await stored('HGSS', RENAMED)).status, { message: '"Delete with Yes: gone"', timeout: 30_000 }).toBe(404)
    await shotAll('05-deleted', pages)

    // The red refusals: a rule with no encounter type on a milestone with no location (one at a location fills and may leave it
    // out), and any plan on RS.
    const unlocated = metadata.games.HGSS.phases.find((p) => !p.archived && p.location === null)
    expect(unlocated, 'an HGSS milestone with no location').toBeDefined()
    await tab('plan-name').fill(BAD)
    await tab('plan-add-rule').click()
    await milestone(rule(1)).selectOption(unlocated!.name)
    await field(rule(1), 'TargetType').locator('select').selectOption('PhaseTarget')
    await save.click()
    await expect(tab('plan-error'), 'the refusal of a rule with no EncounterType').toHaveText('Rule 1: Wild Encounter needs EncounterType.', { timeout: 30_000 })
    await settled(`the refused Save of ${BAD}`)
    expect((await stored('HGSS', BAD)).status, `${BAD} was stored`).toBe(404)
    await shotAll('06-refused-step', pages)
    await tab('plan-game').selectOption('RS')
    await tab('plan-name').fill(RS_PLAN)
    await save.click()
    await expect(tab('plan-error'), 'the refusal on RS').toHaveText('RS has no in-game clock, so it has no plans.', { timeout: 30_000 })
    expect((await stored('RS', RS_PLAN)).status, `${RS_PLAN} was stored`).toBe(404)
    await shotAll('07-refused-rs', pages)

    await shutdown(frame, admin)
  } finally {
    await teardown(frame)
  }
})
