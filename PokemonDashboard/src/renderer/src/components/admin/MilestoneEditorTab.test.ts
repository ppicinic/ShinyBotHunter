import { describe, expect, it } from 'vitest'
import type { BotDashboardState, PhaseInfo, StaticLocation, TreeOption } from '../../types/api'
import { anchorLines, staticAnchorLine, staticEncounterLine, treeLine, treeRow } from './MilestoneAnchorSection'
import { sameMilestone } from './MilestoneEditorTab'
import { toggleFile } from './MilestoneGameFilesSection'
import { markerLabels } from './MilestonePokemonSection'
import { byModality, presetsFor, versionsOf } from './MilestoneSelectSection'
import { anchorRequest, botsOf } from './useMilestoneAnchor'

function phase(name: string): PhaseInfo {
  return { gameName: 'HGSS', name, pokemon: [], isStatic: false, location: null, gameFiles: [], archived: false }
}

describe('presetsFor', () => {
  it('gives HeartGold and SoulSilver none and the three presets', () => {
    expect(presetsFor('HGSS')).toEqual(['None', 'LivingDex', 'FemaleForms', 'VersionExclusives'])
  })

  it('gives Ruby and Sapphire no female forms preset', () => {
    expect(presetsFor('RS')).toEqual(['None', 'LivingDex', 'VersionExclusives'])
  })

  it('gives Diamond and Pearl all three presets', () => {
    expect(presetsFor('DP')).toEqual(['None', 'LivingDex', 'FemaleForms', 'VersionExclusives'])
  })

  it('gives Platinum no version exclusives preset', () => {
    expect(presetsFor('Pt')).toEqual(['None', 'LivingDex', 'FemaleForms'])
  })
})

describe('versionsOf', () => {
  it('HGSS is HeartGold and SoulSilver; RS is Ruby and Sapphire; DP is Diamond and Pearl; Pt is Platinum', () => {
    expect(versionsOf('HGSS')).toEqual(['HeartGold', 'SoulSilver'])
    expect(versionsOf('RS')).toEqual(['Ruby', 'Sapphire'])
    expect(versionsOf('DP')).toEqual(['Diamond', 'Pearl'])
    expect(versionsOf('Pt')).toEqual(['Platinum'])
  })
})

describe('markerLabels', () => {
  it('lists one or two times in Morning, Day, Night order', () => {
    expect(markerLabels(['Morning', 'Day'], true)).toEqual(['morning', 'day'])
    expect(markerLabels(['Night'], true)).toEqual(['night'])
  })

  it('reads all day for all three when another row is timed', () => {
    expect(markerLabels(['Morning', 'Day', 'Night'], true)).toEqual(['all day'])
  })

  it('gives nothing when no row is timed', () => {
    expect(markerLabels(['Morning', 'Day', 'Night'], false)).toEqual([])
  })

  it('gives nothing for a row outside the slots', () => {
    expect(markerLabels([], true)).toEqual([])
  })
})

describe('byModality', () => {
  it('groups the locations by modality in the server\'s order', () => {
    const route29 = { id: '33-land', name: 'Route 29 - Grass', modality: 'Land' as const, sound: null, anchor: null }
    const route30 = { id: '34-land', name: 'Route 30 - Grass', modality: 'Land' as const, sound: null, anchor: null }
    const tree = { id: '34-headbutt', name: 'Route 30 - Headbutt', modality: 'Headbutt' as const, sound: null, anchor: null }
    expect(byModality([route29, route30, tree])).toEqual([['Land', [route29, route30]], ['Headbutt', [tree]]])
  })

  it('puts the sound entries in a Hoenn Sound then a Sinnoh Sound section after the plain ones', () => {
    const route30 = { id: '34-land', name: 'Route 30 - Grass', modality: 'Land' as const, sound: null, anchor: null }
    const tree = { id: '34-headbutt', name: 'Route 30 - Headbutt', modality: 'Headbutt' as const, sound: null, anchor: null }
    const hoenn = { id: '34-land-hoennsound', name: 'Route 30 - Grass - Hoenn Sound', modality: 'Land' as const, sound: 'HoennSound' as const, anchor: null }
    const sinnoh = { id: '34-land-sinnohsound', name: 'Route 30 - Grass - Sinnoh Sound', modality: 'Land' as const, sound: 'SinnohSound' as const, anchor: null }
    expect(byModality([route30, tree, hoenn, sinnoh])).toEqual([['Land', [route30]], ['Headbutt', [tree]], ['HoennSound', [hoenn]], ['SinnohSound', [sinnoh]]])
  })

  it('puts the static locations under a Static heading after Headbutt and before the sound sections, in the order of the data file, as the server sends them', () => {
    const route30 = { id: '34-land', name: 'Route 30 - Grass', modality: 'Land' as const, sound: null, anchor: null }
    const tree = { id: '34-headbutt', name: 'Route 30 - Headbutt', modality: 'Headbutt' as const, sound: null, anchor: null }
    const statics = ['Sinjoh Ruins - Dialga', 'Sinjoh Ruins - Palkia', 'Sinjoh Ruins - Giratina', "Violet City - Primo's Slugma Egg"]
      .map((name, i) => ({ id: `static-${i}`, name, modality: 'Static' as const, sound: null, anchor: null, static: null }))
    const hoenn = { id: '34-land-hoennsound', name: 'Route 30 - Grass - Hoenn Sound', modality: 'Land' as const, sound: 'HoennSound' as const, anchor: null }
    expect(byModality([route30, tree, ...statics, hoenn])).toEqual([['Land', [route30]], ['Headbutt', [tree]], ['Static', statics], ['HoennSound', [hoenn]]])
  })
})

describe('staticAnchorLine', () => {
  const entry = (map: number, x: number, y: number): StaticLocation => ({
    name: '', choice: '', kind: 'Gift', species: 0, anchor: { map, x, y, xRange: 0, yRange: 0 }, facing: 'Up', walkable: false
  })

  it('the data\'s tile and facing, from the game data', () => {
    expect(staticAnchorLine(entry(158, 12, 12))).toBe('Anchor: map 158 (12, 12), facing up, from the game data')
    expect(staticAnchorLine(entry(522, 16, 14))).toBe('Anchor: map 522 (16, 14), facing up, from the game data')
  })

  it("Bot Control's line names the chosen encounter's tile, or asks for one", () => {
    expect(staticEncounterLine(entry(522, 16, 14)))
      .toBe('Anchor: map 522 (16, 14), facing up, from the game data. The bot walks there and saves before the first attempt.')
    expect(staticEncounterLine(undefined)).toBe('Pick an encounter to see where the hunt starts.')
  })
})

describe('sameMilestone', () => {
  it('drops a reread for a milestone no longer open', () => {
    expect(sameMilestone(phase('1-4 Route 30'), phase('1-4 Route 30'))).toBe(true)
    expect(sameMilestone(phase('1-5 Route 31'), phase('1-4 Route 30'))).toBe(false)
  })
})

describe('toggleFile', () => {
  it('ticking adds the file, unticking removes it, others are kept', () => {
    expect(toggleFile(['HG-1'], 'HG-2', true)).toEqual(['HG-1', 'HG-2'])
    expect(toggleFile(['HG-1', 'HG-2'], 'HG-1', false)).toEqual(['HG-2'])
  })
})

describe('anchorLines', () => {
  // Route 30 - Grass's generated spot, and an anchor set on the milestone from where a bot stood.
  const generated = { map: 34, x: 547, y: 304, xRange: 0, yRange: 6 }
  const set = { anchor: { map: 34, x: 552, y: 311, xRange: 3, yRange: 0 }, facing: 'Down' as const }

  it('names a set anchor, and the generated spot as not used', () => {
    expect(anchorLines(set, generated, 'Land')).toEqual([
      'Anchor: map 34 (552, 311), facing Down, run left-right ±3, set on this milestone',
      'Generated: map 34 (547, 304), run up-down ±6 (not used while one is set)'
    ])
  })

  it('a set anchor with no generated spot has one line', () => {
    expect(anchorLines({ ...set, anchor: { ...set.anchor, xRange: 0 } }, null, null)).toEqual(['Anchor: map 34 (552, 311), facing Down, spin, set on this milestone'])
  })

  it('the generated spot when none is set', () => {
    expect(anchorLines(null, generated, 'Land')).toEqual(['Anchor: map 34 (547, 304), run up-down ±6, generated'])
  })

  it('neither: hunted where the bot stands', () => {
    expect(anchorLines(null, null, null)).toEqual(['No anchor: hunted where the bot stands'])
  })
})

describe('anchorRequest', () => {
  it('a run on the chosen axis with the range, a spin with none', () => {
    expect(anchorRequest('leftRight', 3)).toEqual({ type: 'Run', xRange: 3, yRange: 0 })
    expect(anchorRequest('upDown', 1)).toEqual({ type: 'Run', xRange: 0, yRange: 1 })
    expect(anchorRequest('spin', 3)).toEqual({ type: 'Spin', xRange: 0, yRange: 0 })
  })
})

describe('botsOf', () => {
  it("the milestone's game's bots, mid-hunt included, by position", () => {
    const state: BotDashboardState = {
      2: { name: 'HG-Route32', eventState: 'Running', gameFlavor: 'HGSS' },
      0: { name: 'Pokemon HeartGold', eventState: 'Waiting', gameFlavor: 'HGSS' },
      1: { name: 'Ruby', eventState: 'Waiting', gameFlavor: 'RS' }
    }

    expect(botsOf(state, 'HGSS')).toEqual([{ pos: 0, name: 'Pokemon HeartGold' }, { pos: 2, name: 'HG-Route32' }])
    expect(botsOf(state, 'RS')).toEqual([{ pos: 1, name: 'Ruby' }])
  })
})

describe('treeLine', () => {
  it('none chosen: Start headbutts the tree the bot is facing', () => {
    expect(treeLine(undefined)).toBe('No tree chosen: on each game file, Start headbutts the tree the bot is facing.')
    expect(treeLine([])).toBe('No tree chosen: on each game file, Start headbutts the tree the bot is facing.')
  })

  it('each file with its tree, numbered from 1', () => {
    expect(treeLine([{ gameFile: 'HG-Headbutt2', tree: 3 }, { gameFile: 'SS-Azalea', tree: 0 }])).toBe('Trees chosen: HG-Headbutt2 tree 4; SS-Azalea tree 1')
  })
})

describe('treeRow', () => {
  // Violet City's tree at (497, 279), stood on from (497, 278) facing Down.
  const rare: TreeOption = {
    tree: 3, kind: 'RareTree', species: ['Hoothoot', 'Exeggcute'], stand: { map: 73, x: 497, y: 278, xRange: 0, yRange: 0 }, facing: 'Down', useful: true
  }

  it('the number from 1, the kind, the species and the stand', () => {
    expect(treeRow(rare)).toEqual({ tree: '4', kind: 'Rare', species: 'Hoothoot, Exeggcute', stand: '(497, 278) facing Down' })
    expect(treeRow({ ...rare, kind: 'CommonTree' }).kind).toBe('Common')
    expect(treeRow({ ...rare, kind: 'SecretTree' }).kind).toBe('Secret')
  })

  it('a tree that gives nothing has no species', () => {
    expect(treeRow({ ...rare, kind: null, species: [], useful: false }))
      .toEqual({ tree: '4', kind: 'no Pokémon, not useful', species: '', stand: '(497, 278) facing Down' })
  })

  it('the kind marked not useful', () => {
    expect(treeRow({ ...rare, useful: false }).kind).toBe('Rare, not useful')
  })
})
