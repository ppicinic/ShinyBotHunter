import { describe, expect, it } from 'vitest'
import type { BotDashboardState, CoverCap, LocationOption, PhaseInfo, PhasePokemonInfo, PickerMilestone, RowDefault, StaticLocation, TreeOption } from '../../types/api'
import { anchorLine } from './EmulatorCard'
import { anchorLines, staticAnchorLine, staticEncounterLine, treeLine, treeRow } from './MilestoneAnchorSection'
import { sameMilestone } from './MilestoneEditorTab'
import { toggleFile } from './MilestoneGameFilesSection'
import { coveredByText, markerLabels, spareText } from './MilestonePokemonSection'
import { byModality, presetLabel, presetsFor, versionsOf } from './MilestoneSelectSection'
import { anchorRequest, botsOf, editorFishing } from './useMilestoneAnchor'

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

  it('gives Diamond and Pearl both Living dex presets and no female forms', () => {
    expect(presetsFor('DP')).toEqual(['None', 'LivingDex', 'LivingDexFemale', 'VersionExclusives'])
  })

  it('gives Platinum both Living dex presets, no female forms and no version exclusives', () => {
    expect(presetsFor('Pt')).toEqual(['None', 'LivingDex', 'LivingDexFemale'])
  })
})

describe('presetLabel', () => {
  it('names the two sprite sets on Diamond, Pearl and Platinum only', () => {
    expect(presetLabel('DP', 'LivingDex')).toBe('LivingDex (male sprites)')
    expect(presetLabel('DP', 'LivingDexFemale')).toBe('LivingDex (female sprites)')
    expect(presetLabel('Pt', 'LivingDex')).toBe('LivingDex (male sprites)')
    expect(presetLabel('Pt', 'LivingDexFemale')).toBe('LivingDex (female sprites)')
    expect(['HGSS', 'RS'].map((game) => presetLabel(game, 'LivingDex'))).toEqual(['Living dex', 'Living dex'])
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

describe('the Covered by cell', () => {
  const defaults: Record<string, RowDefault> = {
    '#13': { name: 'Weedle', amount: 3, coveredBy: [{ speciesId: 14, upTo: 2 }] },
    '#14': { name: 'Kakuna', amount: 2, coveredBy: [{ speciesId: 15, upTo: 1 }], spareFrom: '#13', spareGender: null },
    '#15': { name: 'Beedrill', amount: 1, coveredBy: [], spareFrom: '#14' },
    '#17': { name: 'Pidgeotto', amount: 2, coveredBy: [{ speciesId: 18, upTo: 1 }], spareFrom: '#16' },
    '#18': { name: 'Pidgeot', amount: 1, coveredBy: [], spareFrom: '#17' },
    '#42': { name: 'Golbat', amount: 2, coveredBy: [{ speciesId: 169, upTo: 1 }] },
    '#169': { name: 'Crobat', amount: 1, coveredBy: [] },
    zubat: { name: 'Zubat', amount: 2, coveredBy: [{ speciesId: 42, upTo: 1 }] },
    golbat: { name: 'Golbat', amount: 1, coveredBy: [{ speciesId: 169, upTo: 0 }] },
    '#265': { name: 'Wurmple', amount: 5, coveredBy: [{ speciesId: 266, upTo: 2 }, { speciesId: 268, upTo: 2 }] },
    '#266': { name: 'Silcoon', amount: 2, coveredBy: [] },
    '#268': { name: 'Cascoon', amount: 2, coveredBy: [] },
    '#290': { name: 'Nincada', amount: 2, coveredBy: [{ speciesId: 291, upTo: 1 }, { speciesId: 292, upTo: 0 }] },
    '#291': { name: 'Ninjask', amount: 1, coveredBy: [] },
    '#292': { name: 'Shedinja', amount: 1, coveredBy: [], spareFrom: '#290' },
    '#281': { name: 'Kirlia', amount: 3, coveredBy: [{ speciesId: 282, upTo: 1 }, { speciesId: 475, upTo: 1 }] },
    '#282': { name: 'Gardevoir', amount: 1, coveredBy: [], spareFrom: '#281' },
    '#475': { name: 'Gallade', amount: 1, coveredBy: [], spareFrom: '#281', spareGender: 1 },
    '#361': { name: 'Snorunt', amount: 3, coveredBy: [{ speciesId: 362, upTo: 1 }, { speciesId: 478, upTo: 1 }] },
    '#478': { name: 'Froslass', amount: 1, coveredBy: [], spareFrom: '#361', spareGender: 2 },
    '#172;m': { name: 'Pichu', amount: 3, coveredBy: [{ speciesId: 25, upTo: 2 }] },
    pikachu: { name: 'Pikachu', amount: 2, coveredBy: [{ speciesId: 26, upTo: 1 }], spareFrom: '#172;m' }
  }
  const row = (speciesId: number, amount: number, formCode?: string, coveredBy?: CoverCap[]): PhasePokemonInfo => ({
    name: '', speciesId, amount, formCode: formCode ?? '', requireSpecificForm: formCode !== undefined, hasFemaleForm: false, hidden: false, coveredBy
  })

  it('one evolution', () => {
    expect(coveredByText(row(13, 3), defaults)).toBe('Kakuna, up to 2')
  })

  it('two branches', () => {
    expect(coveredByText(row(265, 5), defaults)).toBe('Silcoon, up to 2; Cascoon, up to 2')
  })

  it('a cap of 0 is not shown', () => {
    expect(coveredByText(row(290, 2), defaults)).toBe('Ninjask, up to 1')
  })

  it("a male row has that gender's own", () => {
    expect(coveredByText(row(41, 2, 'zubat'), defaults)).toBe('Golbat, up to 1')
    expect(coveredByText(row(42, 1, 'golbat'), defaults)).toBe('')
  })

  it('no evolution', () => {
    expect(coveredByText(row(15, 1), defaults)).toBe('')
  })

  it('a row at amount 0 names what it passes along', () => {
    expect(coveredByText(row(17, 0), defaults)).toBe('Pidgeot, up to 1')
    expect(coveredByText(row(17, 0, undefined, []), defaults)).toBe('')
    expect(coveredByText(row(17, 0, undefined, [{ speciesId: 18, upTo: 0 }]), defaults)).toBe('')
  })

  it('an amount under the cap', () => {
    expect(coveredByText(row(13, 1), defaults)).toBe('Kakuna, up to 1')
  })

  it('a row added by hand, before Save gives it its species', () => {
    expect(coveredByText({ ...row(0, 3), name: 'Weedle' }, defaults)).toBe('')
  })

  it('a stored list, and an empty one', () => {
    expect(coveredByText(row(13, 3, undefined, [{ speciesId: 14, upTo: 1 }]), defaults)).toBe('Kakuna, up to 1')
    expect(coveredByText(row(13, 3, undefined, []), defaults)).toBe('')
  })

  it('nothing loaded', () => {
    expect(coveredByText(row(13, 3), {})).toBe('')
    expect(spareText(row(14, 2), [], {})).toBe('')
  })

  it('a spare of the species before it, at any amount', () => {
    expect(spareText(row(14, 2), [row(13, 3), row(14, 2)], defaults)).toBe('+ spare Weedle')
    expect(spareText(row(14, 0), [row(13, 0), row(14, 0)], defaults)).toBe('+ spare Weedle')
    expect(spareText(row(14, 2), [row(14, 2)], defaults)).toBe('+ spare Weedle')
    expect(spareText(row(14, 2, undefined, []), [row(13, 3)], defaults)).toBe('+ spare Weedle')
  })

  it('a last evolution has the line alone', () => {
    expect(spareText(row(15, 1), [row(14, 2)], defaults)).toBe('Spare Kakuna')
  })

  it('the gender that can fill it, when only one can', () => {
    expect(spareText(row(475, 1), [], defaults)).toBe('Spare male Kirlia')
    expect(spareText(row(478, 1), [], defaults)).toBe('Spare female Snorunt')
    expect(spareText(row(282, 1), [], defaults)).toBe('Spare Kirlia')
  })

  it('no spare from no earlier species, a Wurmple, or a limit of 0', () => {
    expect(spareText(row(13, 3), [], defaults)).toBe('')
    expect(spareText(row(266, 2), [row(265, 5)], defaults)).toBe('')
    expect(spareText(row(292, 1), [row(290, 2)], defaults)).toBe('')
    expect(spareText(row(14, 2), [row(13, 3, undefined, [{ speciesId: 14, upTo: 0 }])], defaults)).toBe('')
    expect(spareText(row(14, 2), [row(13, 3, undefined, [])], defaults)).toBe('')
  })

  it('two rows of the earlier species: the one above 0 before the one at 0, then the first', () => {
    const [byItself, onTheLine] = [row(13, 0, undefined, []), row(13, 3)]
    expect(spareText(row(14, 2), [byItself, onTheLine], defaults)).toBe('+ spare Weedle')
    expect(spareText(row(14, 2), [byItself, row(13, 0)], defaults)).toBe('')
  })

  it('a male-look row takes its spare from the row of the same gender', () => {
    const pichu = (amount: number, gender: 0 | 1, coveredBy?: CoverCap[]): PhasePokemonInfo => ({ ...row(172, amount, undefined, coveredBy), gender })
    expect(spareText(row(25, 1, 'pikachu'), [pichu(3, 0, [])], defaults)).toBe('+ spare Pichu')
    expect(spareText(row(25, 1, 'pikachu'), [pichu(2, 1, [])], defaults)).toBe('')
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
  const route30: LocationOption = { id: '34-land', name: 'Route 30 - Grass', modality: 'Land', sound: null, anchor: { map: 34, x: 547, y: 304, xRange: 0, yRange: 6 } }
  const set = { anchor: { map: 34, x: 552, y: 311, xRange: 3, yRange: 0 }, facing: 'Down' as const }

  it('names a set anchor, and the generated spot as not used', () => {
    expect(anchorLines(set, route30, undefined)).toEqual([
      'Anchor: map 34 (552, 311), facing Down, run left-right ±3, set on this milestone',
      'Generated: map 34 (547, 304), run up-down ±6 (not used while one is set)'
    ])
  })

  it('a set anchor with no generated spot has one line', () => {
    expect(anchorLines({ ...set, anchor: { ...set.anchor, xRange: 0 } }, undefined, undefined)).toEqual(['Anchor: map 34 (552, 311), facing Down, spin, set on this milestone'])
  })

  it('the generated spot when none is set', () => {
    expect(anchorLines(null, route30, undefined)).toEqual(['Anchor: map 34 (547, 304), run up-down ±6, generated'])
  })

  it('neither: hunted where the bot stands', () => {
    expect(anchorLines(null, undefined, undefined)).toEqual(['No anchor: hunted where the bot stands'])
  })
})

describe('the anchor of a rod milestone', () => {
  const spot = { map: 36, x: 467, y: 392, xRange: 0, yRange: 0 }
  const rod: LocationOption = { id: '36-oldrod', name: 'Route 32 - Old Rod', modality: 'OldRod', sound: null, anchor: spot, facing: 'Up' }
  const set = { anchor: { ...spot, x: 470, y: 390 }, facing: 'Left' as const }
  const picked: PickerMilestone = { name: 'Route 32 - Old Rod', modality: 'OldRod', huntable: true, complete: false, anchor: spot, anchorSet: false }

  it("a rod's generated anchor has its facing and its rod", () => {
    expect(anchorLines(null, rod, editorFishing('HGSS', rod))).toEqual(['Anchor: map 36 (467, 392), facing Up, fish with the Old Rod, generated'])
  })

  it('a set anchor at a rod milestone, with the generated one as not used', () => {
    expect(anchorLines(set, rod, editorFishing('HGSS', rod))).toEqual([
      'Anchor: map 36 (470, 390), facing Left, fish with the Old Rod, set on this milestone',
      'Generated: map 36 (467, 392), facing Up, fish with the Old Rod (not used while one is set)'
    ])
  })

  it('a rod milestone with no spot says Run is refused', () => {
    const none = { ...rod, anchor: null, facing: null }
    expect(anchorLines(null, none, editorFishing('HGSS', none))).toEqual(['No fishing spot: Run is refused until one is set.'])
    expect(anchorLine({ ...picked, anchor: null })).toBe('No fishing spot: Run is refused until one is set in the Milestone Editor.')
  })

  it("a Ruby and Sapphire rod milestone's anchor reads as today", () => {
    const rs = { ...rod, facing: null }
    expect(editorFishing('RS', rs)).toBeUndefined()
    expect(anchorLines(set, rs, editorFishing('RS', rs))).toEqual([
      'Anchor: map 36 (470, 390), facing Left, spin, set on this milestone',
      'Generated: map 36 (467, 392), spin (not used while one is set)'
    ])
    expect(anchorLines(null, { ...rs, anchor: null }, editorFishing('RS', rs))).toEqual(['No anchor: hunted where the bot stands'])
    expect(anchorLine({ ...picked, huntable: false })).toBe('Anchor: map 36 (467, 392), spin, generated')
    expect(anchorLine({ ...picked, huntable: false, anchor: null })).toBe('No anchor: hunted where the bot stands')
  })

  it("the card's line names the rod and whether the anchor is set", () => {
    expect(anchorLine(picked)).toBe('Anchor: map 36 (467, 392), fish with the Old Rod, generated')
    expect(anchorLine({ ...picked, modality: 'SuperRod', anchorSet: true })).toBe('Anchor: map 36 (467, 392), fish with the Super Rod, set on this milestone')
  })

  it("a fishing anchor is sent as the rod's type with no range", () => {
    expect(anchorRequest('leftRight', 3, editorFishing('HGSS', { ...rod, modality: 'GoodRod' }))).toEqual({ type: 'FishGoodRod', xRange: 0, yRange: 0 })
  })
})

describe('anchorRequest', () => {
  it('a run on the chosen axis with the range, a spin with none', () => {
    expect(anchorRequest('leftRight', 3, undefined)).toEqual({ type: 'Run', xRange: 3, yRange: 0 })
    expect(anchorRequest('upDown', 1, undefined)).toEqual({ type: 'Run', xRange: 0, yRange: 1 })
    expect(anchorRequest('spin', 3, undefined)).toEqual({ type: 'Spin', xRange: 0, yRange: 0 })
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
