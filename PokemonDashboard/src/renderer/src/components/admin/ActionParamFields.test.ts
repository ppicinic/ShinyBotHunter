import { createElement } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { describe, expect, it } from 'vitest'
import type { EventArgumentOptions, PickerMilestone } from '../../types/api'
import { ActionParamFields, launchFill, launchMilestones, listedChoices, milestoneFill, offeredMilestones } from './ActionParamFields'

function milestone(name: string, complete = false): PickerMilestone {
  return { name, modality: null, huntable: true, complete, anchor: null, anchorSet: false }
}

const milestones = [milestone('1-4 Route 30', true), milestone('1-5 Route 31'), milestone('2-1 Route 32', true)]

describe('launchMilestones', () => {
  it('lists every milestone in the server\'s order', () => {
    expect(launchMilestones(milestones, '', false).map((m) => m.name)).toEqual(['1-4 Route 30', '1-5 Route 31', '2-1 Route 32'])
  })

  it('incomplete only leaves out the complete ones', () => {
    expect(launchMilestones(milestones, '', true).map((m) => m.name)).toEqual(['1-5 Route 31'])
  })

  it('keeps the selected milestone listed when it is complete', () => {
    expect(launchMilestones(milestones, '2-1 Route 32', true).map((m) => m.name)).toEqual(['1-5 Route 31', '2-1 Route 32'])
  })
})

describe('milestoneFill', () => {
  const at = (modality: PickerMilestone['modality'], xRange: number | null, yRange = 0): PickerMilestone => ({
    ...milestone('1-4 Route 30'),
    modality,
    anchor: xRange === null ? null : { map: 34, x: 547, y: 304, xRange, yRange }
  })

  it('a headbutt location fills Headbutt with no range', () => {
    expect(milestoneFill(at('Headbutt', null))).toEqual({ EncounterType: 'Headbutt', xRange: '0', yRange: '0' })
  })

  it('an up-down spot fills Run and its ranges', () => {
    expect(milestoneFill(at('Land', 0, 6))).toEqual({ EncounterType: 'Run', xRange: '0', yRange: '6' })
  })

  it('a left-right spot fills Run and its ranges', () => {
    expect(milestoneFill(at('Land', 3, 0))).toEqual({ EncounterType: 'Run', xRange: '3', yRange: '0' })
  })

  it('a spot with no range fills Spin', () => {
    expect(milestoneFill(at('Land', 0, 0))).toEqual({ EncounterType: 'Spin', xRange: '0', yRange: '0' })
  })

  it("a file's anchor on a milestone with no location fills too", () => {
    expect(milestoneFill(at(null, 0, 1))).toEqual({ EncounterType: 'Run', xRange: '0', yRange: '1' })
  })

  it('each rod milestone fills its own type, with and without an anchor', () => {
    for (const [rod, type] of [['OldRod', 'FishOldRod'], ['GoodRod', 'FishGoodRod'], ['SuperRod', 'FishSuperRod']] as const) {
      expect(milestoneFill(at(rod, 0))).toEqual({ EncounterType: type, xRange: '0', yRange: '0' })
      expect(milestoneFill(at(rod, null))).toEqual({ EncounterType: type, xRange: '0', yRange: '0' })
    }
  })

  it('a rod milestone with no hunt yet fills as before', () => {
    expect(milestoneFill({ ...at('OldRod', 3), huntable: false })).toEqual({ EncounterType: 'Run', xRange: '3', yRange: '0' })
    expect(milestoneFill({ ...at('OldRod', null), huntable: false })).toBeNull()
  })

  it('a location with no spot, and no milestone, fill nothing', () => {
    expect(milestoneFill(at('Land', null))).toBeNull()
    expect(milestoneFill(undefined)).toBeNull()
  })
})

const wildForm: EventArgumentOptions = { name: 'Wild Encounter', requiredParameters: ['PhaseName', 'EncounterType'] }
const staticForm: EventArgumentOptions = { name: 'Static Encounter', requiredParameters: ['PhaseName', 'StaticEncounter'] }
const togepiForm: EventArgumentOptions = { name: 'HGSS Togepi Egg', requiredParameters: ['PhaseName'] }
const land: PickerMilestone = { ...milestone('1-4 Route 30'), modality: 'Land', anchor: { map: 34, x: 547, y: 304, xRange: 0, yRange: 6 } }
const headbutt: PickerMilestone = { ...milestone('1-5 Route 30 Headbutt'), modality: 'Headbutt' }
const slugma: PickerMilestone = {
  ...milestone('2-1 Slugma'), modality: 'Static', anchor: { map: 158, x: 12, y: 12, xRange: 0, yRange: 0 }, choice: "Slugma (Primo's egg)"
}
const dialga: PickerMilestone = {
  ...milestone('3-1 Dialga'), modality: 'Static', anchor: { map: 522, x: 16, y: 14, xRange: 0, yRange: 0 }, choice: 'Dialga (Sinjoh Ruins)'
}
const none = milestone('4-1 Togepi')

describe('offeredMilestones', () => {
  const all = [land, headbutt, slugma, dialga, none]

  it('the Wild Encounter form lists every milestone but one at a static location', () => {
    expect(offeredMilestones(wildForm, all)).toEqual([land, headbutt, none])
  })

  it('a static encounter form lists milestones at a static location and with none, whatever the action is called', () => {
    expect(offeredMilestones(staticForm, all)).toEqual([slugma, dialga, none])
    expect(offeredMilestones({ ...staticForm, name: 'HGSS Static Encounter' }, all)).toEqual([slugma, dialga, none])
  })

  it('the Togepi form lists milestones with no location only', () => {
    expect(offeredMilestones(togepiForm, all)).toEqual([none])
  })

  it('no form lists a Bug-Catching Contest milestone', () => {
    const contest: PickerMilestone = { ...milestone('5-1 Contest'), modality: 'BugContest' }

    for (const form of [wildForm, staticForm, togepiForm]) expect(offeredMilestones(form, [contest, none])).toEqual([none])
  })
})

describe('launchFill', () => {
  it('picking a milestone at a static location sets the drop-down to its encounter', () => {
    expect(launchFill(staticForm, slugma)).toEqual({ StaticEncounter: "Slugma (Primo's egg)" })
    expect(launchFill(staticForm, dialga)).toEqual({ StaticEncounter: 'Dialga (Sinjoh Ruins)' })
  })

  it('a milestone with no location fills nothing in a static encounter form', () => {
    expect(launchFill(staticForm, none)).toBeNull()
    expect(launchFill(staticForm, { ...none, anchor: { map: 34, x: 547, y: 304, xRange: 0, yRange: 1 } })).toBeNull()
  })

  it('the Wild Encounter form fills as milestoneFill', () => {
    expect(launchFill(wildForm, land)).toEqual({ EncounterType: 'Run', xRange: '0', yRange: '6' })
  })

  it("a chain's leg fills from a rod milestone and from no other", () => {
    const leg = { ...wildForm, name: 'Leg' }

    expect(launchFill(leg, { ...land, modality: 'OldRod' })).toEqual({ EncounterType: 'FishOldRod', xRange: '0', yRange: '0' })
    expect(launchFill(leg, land)).toBeNull()
    expect(launchFill(leg, headbutt)).toBeNull()
  })

  it('the Togepi form fills nothing', () => {
    expect(launchFill(togepiForm, none)).toBeNull()
  })
})

describe('the auto-catch box', () => {
  const form: EventArgumentOptions = { name: 'Wild Encounter', optionalParameters: ['TrainType', 'CatchShinies'] }
  const draw = (schema: EventArgumentOptions, CatchShinies: string): string => renderToStaticMarkup(createElement(ActionParamFields, {
    schema, params: { TrainType: 'None', CatchShinies }, onChange: () => undefined, availablePhases: [], party: undefined, partyLoading: false
  }))

  it('is drawn unticked with its label', () => {
    const html = draw(form, '')

    expect(html).toContain('data-testid="param-CatchShinies"')
    expect(html).toContain('Catch shinies automatically')
    expect(html).toContain('type="checkbox"')
    expect(html).not.toContain('checked=""')
  })

  it('a ticked value draws it ticked', () => {
    expect(draw(form, 'true')).toContain('checked=""')
  })

  it('a schema whose disabledChoices names it draws no box', () => {
    const html = draw({ ...form, disabledChoices: { CatchShinies: { true: 'Ruby and Sapphire have no auto-catch.' } } }, '')

    expect(html).not.toContain('param-CatchShinies')
    expect(html).toContain('data-testid="param-TrainType"')
  })
})

describe('listedChoices', () => {
  it('labels a disabled choice "<choice> - <reason>" and disables it; a choice with no reason is plain', () => {
    const schema: EventArgumentOptions = {
      ...staticForm,
      choices: { StaticEncounter: ['Dialga (Sinjoh Ruins)', "Slugma (Primo's egg)"] },
      disabledChoices: { StaticEncounter: { 'Dialga (Sinjoh Ruins)': 'cannot be walked to' } }
    }

    expect(listedChoices(schema, 'StaticEncounter')).toEqual([
      { value: 'Dialga (Sinjoh Ruins)', label: 'Dialga (Sinjoh Ruins) - cannot be walked to', disabled: true },
      { value: "Slugma (Primo's egg)", label: "Slugma (Primo's egg)", disabled: false }
    ])
  })

  it("Bot Control's drop-down, with no disabledChoices, lists every choice plain", () => {
    expect(listedChoices({ ...staticForm, choices: { StaticEncounter: ['Dialga (Sinjoh Ruins)'] } }, 'StaticEncounter'))
      .toEqual([{ value: 'Dialga (Sinjoh Ruins)', label: 'Dialga (Sinjoh Ruins)', disabled: false }])
  })
})

describe('the note under Train Type', () => {
  const trainForm: EventArgumentOptions = {
    ...wildForm,
    optionalParameters: ['TrainType'],
    conditionalParameters: [{ name: 'TargetLevel', condition: { conditionType: 'Neq', name: 'TrainType', value: 'None' }, hideIfConditionNotMet: false }]
  }

  function form(trainTypeNote?: JSX.Element): string {
    return renderToStaticMarkup(createElement(ActionParamFields, {
      schema: trainForm, params: { TrainType: 'Standard' }, onChange: () => undefined, availablePhases: [], party: undefined, partyLoading: false, trainTypeNote
    }))
  }

  it('is shown after Train Type and before Target Level', () => {
    const html = form(createElement('p', null, 'No way on foot'))

    const order = ['param-TrainType', '<p>No way on foot</p>', 'param-TargetLevel'].map((part) => html.indexOf(part))
    expect(order[0]).toBeGreaterThan(-1)
    expect(order[1]).toBeGreaterThan(order[0])
    expect(order[2]).toBeGreaterThan(order[1])
  })

  it('adds nothing when there is none', () => {
    const note = '<p>No way on foot</p>'

    expect(form()).toBe(form(createElement('p', null, 'No way on foot')).replace(note, ''))
  })
})
