import { describe, expect, it } from 'vitest'
import type { PickerMilestone } from '../../types/api'
import { launchMilestones, milestoneFill } from './ActionParamFields'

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

  it('a location with no spot, and no milestone, fill nothing', () => {
    expect(milestoneFill(at('Land', null))).toBeNull()
    expect(milestoneFill(undefined)).toBeNull()
  })
})
