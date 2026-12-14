import { describe, expect, it } from 'vitest'
import type { BotDashboardState, PhaseInfo, RomVersion, SeedRow, StaticLocation, TreeOption } from '../../types/api'
import type { Draft } from './MilestoneEditorTab'
import {
  anchorLines, anchorRequest, botsOf, byModality, draftRows, markerLabels, nameTaken, presetsFor, sameMilestone, savePayload, staticAnchorLine,
  staticEncounterLine, toggleFile,
  treeLine, treeRow, versionsOf
} from './MilestoneEditorTab'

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

function seed(name: string, speciesId: number, amount: number, version: RomVersion | null = null, formCode?: string, hidden = false, hasFemaleForm = false): SeedRow {
  return {
    name,
    speciesId,
    amount,
    formCode: formCode ?? name.toLowerCase(),
    requireSpecificForm: formCode !== undefined,
    hasFemaleForm,
    hidden,
    version,
    times: ['Morning', 'Day']
  }
}

function draft(rows: SeedRow[], patch: Partial<Draft> = {}): Draft {
  return { location: '34-land', version: null, preset: 'LivingDex', seed: rows, edited: {}, editedHide: {}, removed: [], added: [], ...patch }
}

const amounts = (d: Draft): [string, number][] => draftRows(d).map((r) => [r.formCode, r.amount])
const ticks = (d: Draft): boolean[] => draftRows(d).map((r) => r.hidden)

// Zubat's any-form, Male and Female rows (keys '#41', 'zubat', 'zubat;f'), at amounts and Hide ticks
const zubat = (amount: [number, number, number], hidden: [boolean, boolean, boolean], version: RomVersion | null = null): SeedRow[] => [
  seed('Zubat', 41, amount[0], version, undefined, hidden[0], true),
  seed('Zubat', 41, amount[1], version, 'zubat', hidden[1], true),
  seed('Zubat', 41, amount[2], version, 'zubat;f', hidden[2], true)
]

describe('draftRows', () => {
  it('takes the seed\'s amounts', () => {
    expect(amounts(draft([seed('Pidgey', 16, 3), seed('Rattata', 19, 2)]))).toEqual([['pidgey', 3], ['rattata', 2]])
  })

  it('a change of preset replaces only amounts not typed by hand', () => {
    const living = draft([seed('Pidgey', 16, 3), seed('Rattata', 19, 2)], { edited: { '#19': 5 } })
    const none = { ...living, preset: 'None' as const, seed: [seed('Pidgey', 16, 0), seed('Rattata', 19, 0)] }
    expect(amounts(none)).toEqual([['pidgey', 0], ['rattata', 5]])
  })

  it('a typed amount and a removal survive a change of version', () => {
    const both = [seed('Pidgey', 16, 3), seed('Weedle', 13, 3, 'SoulSilver'), seed('Rattata', 19, 2)]
    const typed = draft(both, { edited: { '#13': 2 }, removed: ['#19'] })
    const heartGold = { ...typed, version: 'HeartGold' as const, seed: [seed('Pidgey', 16, 3), seed('Rattata', 19, 2)] }
    expect(amounts(heartGold)).toEqual([['pidgey', 3]])
    expect(amounts({ ...heartGold, version: null, seed: both })).toEqual([['pidgey', 3], ['weedle', 2]])
  })

  it('a form row and the any-form row are edited apart', () => {
    const female = draft([seed('Rattata', 19, 1), seed('Rattata', 19, 1, null, 'rattata;f')], { edited: { 'rattata;f': 4 } })
    expect(amounts(female)).toEqual([['rattata', 1], ['rattata;f', 4]])
  })

  it('rows added by hand come after the seed rows and survive a reseed', () => {
    const added = { name: 'Sentret', speciesId: 161, amount: 1, formCode: 'sentret', requireSpecificForm: false, hasFemaleForm: false, hidden: false }
    const d = draft([seed('Pidgey', 16, 3)], { added: [added] })
    expect(amounts(d)).toEqual([['pidgey', 3], ['sentret', 1]])
    expect(amounts({ ...d, seed: [seed('Pidgey', 16, 0)] })).toEqual([['pidgey', 0], ['sentret', 1]])
  })

  it("takes the seed's Hide ticks", () => {
    expect(ticks(draft(zubat([0, 0, 2], [true, false, false])))).toEqual([true, false, false])
  })

  it('a Hide tick changed by hand survives a change of preset and of version', () => {
    const living = draft(zubat([3, 2, 0], [false, false, false]), { editedHide: { 'zubat;f': true } })
    const female = { ...living, preset: 'FemaleForms' as const, seed: zubat([0, 0, 2], [true, false, false]) }
    expect(ticks(female)).toEqual([true, false, true])
    const heartGold = { ...female, version: 'HeartGold' as const, seed: [seed('Pidgey', 16, 0)] }
    expect(ticks({ ...heartGold, version: null, seed: zubat([0, 0, 2], [true, false, false]) })).toEqual([true, false, true])
  })

  it("the any-form, Male and Female rows of one species are edited apart", () => {
    const d = draft(zubat([3, 2, 0], [false, false, false]), { edited: { zubat: 4 }, editedHide: { '#41': true } })
    expect(amounts(d)).toEqual([['zubat', 3], ['zubat', 4], ['zubat;f', 0]])
    expect(ticks(d)).toEqual([true, false, false])
  })

  it('drops version and times from each row', () => {
    const [row] = draftRows(draft([seed('Weedle', 13, 3, 'SoulSilver')]))
    expect('version' in row).toBe(false)
    expect('times' in row).toBe(false)
  })
})

describe('savePayload', () => {
  it('a milestone from game data saves the draft\'s rows and its location', () => {
    const payload = savePayload(phase(''), draft([seed('Pidgey', 16, 3)], { location: '35-land' }), 'HGSS', 'Route 31 - Grass')
    expect(payload.name).toBe('Route 31 - Grass')
    expect(payload.location).toBe('35-land')
    expect(payload.pokemon.map((p) => p.formCode)).toEqual(['pidgey'])
  })

  it('a milestone from game data saves its Hide ticks', () => {
    const payload = savePayload(phase(''), draft(zubat([0, 0, 0], [false, true, true]), { editedHide: { zubat: false } }), 'HGSS', 'Route 32 - Grass')
    expect(payload.pokemon.map((p) => p.hidden)).toEqual([false, false, true])
  })

  it('a saved milestone saves its form rows, location, game files and archived', () => {
    const pidgey = { name: 'Pidgey', speciesId: 16, amount: 2, formCode: 'pidgey', requireSpecificForm: false, hasFemaleForm: false, hidden: true }
    const form = { ...phase('1-4 Route 30'), pokemon: [pidgey], location: '34-land', gameFiles: ['HG-1'], archived: true }
    expect(savePayload(form, null, 'HGSS', '1-4 Route 30')).toEqual(form)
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

describe('nameTaken', () => {
  it('is true for a saved milestone\'s name, trimmed', () => {
    expect(nameTaken([phase('1-4 Route 30')], '  1-4 Route 30 ')).toBe(true)
  })

  it('is false for a free name', () => {
    expect(nameTaken([phase('1-4 Route 30')], 'Route 30 - Grass')).toBe(false)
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
