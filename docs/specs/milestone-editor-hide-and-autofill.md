# Milestone Editor: every row from the game, a Hide tick, plainer labels, and a launch form that fills itself

Status: Agreed by the owner on 2026-11-29 ("Go ahead"). Built on `feature/hunt-plans-milestones` by H1 to H4 and H6 (PRs #661, #662, #664, #665, #666, #663); H7 parked by the owner on 2026-11-29; H9 (sound entries, #671) built as H9a and H9b (PRs #672, #673); H10 (the spot rule, #676) built as H10a and H10b (PRs #681, #685); H11 (the anchor in the Milestone Editor, #678) built as H11a to H11e (PRs #680, #682, #683, #684, #686); H12 (headbutt from a chosen or a faced tree, #688) built as H12a and H12b (PRs #690, #689); H13 (Male and Female rows' shares, #692) built by PRs #693 and #694; the end-of-feature QA passed on 2026-11-30 (Evidence). See "As built".
Last updated: 2026-11-30
Adds to [hunt plans and the milestone builder](hunt-plans-and-milestone-builder.md) (epic #508, PR #611 not merged) and its [rework](milestone-builder-rework.md).
Mock: [milestone-editor-hidden-rows-mock.html](milestone-editor-hidden-rows-mock.html), agreed by the owner on 2026-11-29 ("mock is right").

## Why

The owner tried the feature tip by hand on 2026-11-29. His words:

- "the living dex is wrong. it should be living dex, but where there is female/male variants it should be male. There is some caveats. like zubat and golbat, have a male form, but crobat doesn't so we'd have 3 zubat no form, 2 male and 0 female."
- "I would prefer - instead of ·" and "also capitalize Grass, Surf, Cave, Headbutt, Old Rod, etc."
- "there is no way to keep and entry and just have a checkbox whether its shown or hidden. I want a checkbox that if checked is hidden on the active card. Default is unchecked. Actually we should have all entries from game data, and the mode would set which ones are hidden. Like in female version we would hide zubat no form as its redundant, but in living dex we keep all. in version exclusive we'd hide all gender forms and keep the no form one."
- "These fixes should require minimal new QA."
- "if i select a milestone attached to a location in plan editor (or even bot control) it should automatically set the encounter type and x/y range. since I don't know it. this should work even if I talk an existing milestone and attach it to a location."
- On whether the filled fields are greyed out: "Keep editable". On whether an edit wins at Start: "yes edits win".

## Terms

- **Any-form row**: a row with "Require form" unticked. It counts every shiny of the species.
- **Male row, Female row**: rows with "Require form" ticked, on the plain form code and on the `;f` form code. They exist only for a species that has two looks in the game.
- The rows overlap by design: a male shiny Zubat counts on the any-form row and on the Male row.
- **Two looks**: the species has a distinct female form in the game (`HasFemaleForm`). Ruby and Sapphire have none.
- **The location's values**: the encounter type and ranges of the hunting spot a Start uses today for a milestone with a location: the file's own replacement if one is set, else the generated one; Headbutt for a headbutt location.

## Goals

- "New from game data" lists every row the location can give, and the preset decides amounts and which rows the card hides.
- One checkbox per row hides it from the counts card and nothing else.
- Location labels read "Azalea Town - Headbutt".
- Picking a milestone with a location fills Encounter Type and the X and Y range, in Bot Control and in the Plan Editor; a value the operator changes wins at Start.

## Non-goals

- No change to how a row counts, to completion, to targets or to the headbutt tree choice. A hidden row with an amount above 0 is still a target.
- No change to the card other than leaving hidden rows out.
- No migration. Production's 20 stored milestones are unchanged (FR-42 of the feature doc): a row stored without the tick reads as not hidden.
- Nothing for eggs, static encounters or saving at the anchor; that is the follow-up feature decided on 2026-11-29.

## Requirements

### Rows and presets

| # | Requirement |
|---|---|
| H-1 | A stored milestone row gains one field, **Hidden**, false when absent. The Milestone Editor shows it as a **Hide** checkbox column on every row, of a saved milestone and of a new one, unticked by default. The line under the table gains "Hide: not drawn on the counts card." |
| H-2 | The counts card does not draw a row whose Hidden is true. The row still counts in Encounters, Phase, completion and targets exactly as before. |
| H-3 | "New from game data" seeds, for every species of the location and the chosen versions: its any-form row; and, on HeartGold and SoulSilver, for a species with two looks, a Male row and a Female row after it. Unown stays as today: one row per letter. |
| H-4 | The preset sets each seeded row's amount and Hide tick by the table below. An amount or a tick the operator changed is kept when the preset, the version filter or nothing else about the row changes, as amounts are today. |
| H-5 | The preset hint reads "Fills the amounts and the Hide ticks. One you changed yourself is kept." |
| H-6 | The three rows of one species can be told apart in the editor (by "Require form" and the form code, as today) and on the card (the Male and Female rows carry their gender mark; the any-form row carries none). The plan states how the card draws each today and changes only what is needed. |
| H-7 | Ruby and Sapphire seed any-form rows only, keep their three presets, and get the Hide column. |

| Preset | Any-form row | Male row | Female row |
|---|---|---|---|
| None | 0, shown | 0, shown | 0, shown |
| Living dex | the species itself and everything it can evolve into in that game (Zubat 3, Golbat 2, Crobat 1), shown | those of them with two looks that can be male (Zubat 2: Zubat and Golbat; Golbat 1), shown | 0, shown |
| Female forms (HGSS only) | 0, hidden for a species with two looks; 0, shown for one without | 0, shown | the species itself and what it can evolve into, those with two looks (Zubat 2, Golbat 1), shown |
| Version exclusives | 1 where the species is in this version's tables and in none of the other version's, over the whole game (with both versions loaded, either version's), else 0; shown | 0, hidden | 0, hidden |

A species with one look that evolves into one with two (Onix, into Steelix) gets only its any-form row, at the same count (Onix 2) (changed 2026-12-25, see the changelog; before that every row counted the whole family, so Golbat and Crobat were 3 as Zubat is).

### Labels

| # | Requirement |
|---|---|
| L-1 | A location's name is "<place> - <Kind>" with a hyphen and the kind capitalised: Grass, Cave, Surf, Old Rod, Good Rod, Super Rod, Rock Smash, Headbutt. This is the one name used in the location dropdown, the "Location:" line, a new milestone's prefilled name, refusal messages and log lines. |
| L-2 | The dropdown's group headings are capitalised the same way. |
| L-3 | A saved milestone's own name is never rewritten: one saved as "Route 32 · grass" keeps that name. |

### The launch form fills itself

| # | Requirement |
|---|---|
| A-1 | In Bot Control's Wild Encounter form and in a Wild Encounter step of the Plan Editor, picking a milestone that has a location sets Encounter Type and the X and Y range to the location's values: Headbutt for a headbutt location; else Spin when the spot has no range, else Run with the spot's range. Picking a milestone with no location changes nothing. |
| A-2 | The fill reads the milestone's location when it is picked, so a milestone attached to a location after it was made fills like any other. |
| A-3 | The filled fields stay editable. |
| A-4 | **Edits win.** At Start, an Encounter Type or range that differs from the location's values is used as given. Where the request carries the location's values, or none, Start uses the location's values as today. The existing refusals stay: a headbutt location is not hunted by Run or Spin and the reverse; Run needs exactly one range; ranges are not negative. |
| A-5 | Bot Control fills from the game file's spot (its replacement if it has one). The Plan Editor has no game file, so it fills from the generated spot; a plan step stores Encounter Type and ranges only when they differ from that fill, so at Start a file's own replacement spot and a headbutt tree chosen by trainer ID still apply to an unedited step. |
| A-6 | The Plan Editor receives, for each milestone it lists, what it needs for the fill (the location's kind and generated spot). No new store; one read added to an existing route or one new read-only route, named in the plan. |

## Surf hunting spots (added 2026-11-29)

The owner, 2026-11-29, on the 63 HGSS surf locations that have no hunting spot: "Surf is obvious its the same as grass. It can be done if we consider the surf capability on pathfinding." "Surf works on hgss if it wasnt fucked up". "Assume it works and add the anchors. Even if it doesn't work that doesnt mean the anchors are wrong."

| # | Requirement |
|---|---|
| S-1 | `--generatemilestoneshgss` gives each HGSS surf location a generated hunting spot on a water tile of its map, by the rule land spots use (a tile of the location's own kind with a range to run in, clear of trainers' sight, with a round trip to a Pokémon Center), with Surf allowed in the route search. A location with no such tile has none, and the count with and without is recorded. |
| S-2 | Walking across water is assumed to work as the HGSS navigator has it; it is not rebuilt here. The first emulator run that crosses water is the check, and a failure there is a navigator bug, not a reason to remove the spots. |
| S-3 | A surf location with a spot is hunted by Run or Spin like a land one: Start no longer refuses it as "no hunt yet", walks to the spot and hunts there. Start refuses, in one sentence, when the party cannot Surf. A surf location without a spot is refused as today. |
| S-4 | Ruby and Sapphire, the rods and Rock Smash are unchanged. |

Tasks: **H6** generates the spots and commits the regenerated data (the generator under `Scripts/Milestones/`, `Data/HGSS/milestones.json.gz`, their tests); no dependency. **H7** is S-3 (`Service/BotService.cs`, `Milestones/Milestone.cs`, tests, one scenario that walks to a surf spot and hunts); it depends on H4 and H6. End QA adds that one scenario.

**2026-11-29: S-3 (H7, #660) parked by the owner ("Park it").** S-1 is built (H6, #663): 53 of the 63 HGSS surf locations have a generated spot, and the 10 without one are listed with the reason in the [research doc](../research/milestone-builder.md#generated-surf-spots-2026-11-29). S-2's assumption did not hold: the HGSS navigator never searches with Surf. It passes an empty `Capability` at all three route searches (`BotEvents/NavigatorEvent.cs:135`, `:344`, `:466`), the pathfinder's Surf step is a timed macro with no byte gate (`Pathfinding/PathfindingService.cs:843`), nothing builds the capability from the party and the badges, and no QA save has the Fog Badge with a Surf user. All of that is phase P3 of the [pathfinder spec](pathfinder-maps-flags-hms.md) (FR-8 to FR-11), and H7 waits for it; its plan on #660 stands for then. It is not part of epic #508's remaining work. Until then a surf location keeps "no hunt yet" at Start, though it now has a generated spot, which the anchor line and the fill show. The end QA has no surf scenario.

## Sound entries in the game data (added 2026-11-29)

The owner, 2026-11-29, on how Hoenn Sound and Sinnoh Sound are handled: "sound species I think should be its own game data entry in its own section (unsure if sound applies to more than grass) but probably something like Route 32 - Grass - Sinnoh Sound". On reading whether the radio is playing: "this is something we can add later, but the game data entries should be now."

From the generated data: all 90 HGSS land locations (49 grass, 41 cave) have Hoenn Sound and Sinnoh Sound slots, and no other kind of location has any. In 89 of the 90 the sound species are in no other slot of the location.

| # | Requirement |
|---|---|
| N-1 | The HGSS game data gains, for each land location, a Hoenn Sound entry and a Sinnoh Sound entry: "<place> - <Kind> - Hoenn Sound", "<place> - <Kind> - Sinnoh Sound" (180 entries per version). An entry's table is the location's table with that sound playing: slots 2 to 5 are the two sound species, the other slots follow the time of day as on the plain entry. |
| N-2 | The location dropdown lists the sound entries in their own section, after the plain ones, never mixed into Land. |
| N-3 | The plain entry no longer carries the sound species: "New from game data" does not seed them there, and its shares are computed with no sound, as today. |
| N-4 | A milestone at a sound entry seeds that entry's species, and its shares on the card are computed with that sound on. Attaching a milestone to a sound entry is the operator saying the radio is tuned; the bot does not tune the radio and does not read whether a sound is playing. Both are a later feature. The guide says so in one sentence where the sound entries are described. |
| N-5 | A sound entry is hunted exactly as its plain entry is: the same generated hunting spot, the same fill of Encounter Type and ranges, the same refusals. A land location with no spot has sound entries with no spot. |
| N-6 | A saved milestone already attached to a plain entry is not changed. Rows for sound species it already holds stay as rows; on the card they are drawn with no share, as a species the location does not have is today. |
| N-7 | Ruby and Sapphire, and the other kinds of location, are unchanged. |

Not known, and not needed for the entries: whether a tuned sound keeps playing through a run of encounters and a walk to the spot. It is the first reading of the later radio feature.

Tasks: **H9** is N-1 to N-7, built in two halves. **H9a** (#672): the entries made at load from the sound slots already in the data (`MilestoneFile.Load`, `WithSounds`), the location's identity and name, the locations route's `sound` and order, the rates and the seed through the entries, tests. **H9b** (#673): the dropdown's sections, the guide, `hgss-milestone-editor` and `hgss-rates-clock`. The generator and `Data/HGSS/milestones.json.gz` are not touched (corrected 2026-11-29; this line first said "the generator and the regenerated data").

## The hunting spot rule: left-right first, then nearest (added 2026-11-29)

The owner, 2026-11-29, trying the build: "something is wrong with the anchor points. route 30 has a 3 x range but the anchor set is Y. we should be prefer X as it lags less, there is also an option much closer to the pokemon center. a shorter x range closer to the pokemon center beats a longer x range or a y range."

The owner, 2026-11-29, on #676, on whether a spot may be a 7-tile stretch of a longer run: "we should maximize the stretch distance of course to limit turns, but the stretch should be closest to the pokemon center, not the center." So a spot is always a whole maximal run with its full range, never a stretch inside one, and a run is ranked at its tile nearest a Pokémon Center, not at its middle tile.

Before H10 (research doc, "Generated land anchors"): the longest run wins, left-right before up-down only at equal length, and the route cost to a Pokémon Center only breaks ties inside the longest group. So Route 30 was an up-down run of range 6 at (547, 304) and Route 32 an up-down run of range 7. Since H10 they are (556, 376) left-right range 4 and (457, 391) left-right range 3.

| # | Requirement |
|---|---|
| R-1 | A generated hunting spot is chosen in this order: a left-right run before any up-down run; among left-right runs, the one whose tile nearest a Pokémon Center is cheapest to it (the middle tile, where the bot stands, still has the round trip), whatever its length; a longer run only breaks a tie in cost. Up-down runs are used only where the location has no left-right run that qualifies, and are chosen the same way. A spin spot only where there is no run at all, as today. |
| R-2 | A run qualifies as today: on the location's own tiles of its kind, clear of trainers' sight and signs, with the round trip to a Pokémon Center. The shortest left-right run that qualifies is range 3 (seven tiles), the range the owner hunts with by hand and the speed bar was measured at; where a location has no left-right run of range 3 or more, a shorter left-right run (range 1 or 2) still comes before an up-down run. The spot's range is the run's own, as today. |
| R-3 | The rule is the same for land and surf spots on HGSS. Headbutt stands, Ruby and Sapphire spots and a spot set by hand with "Set anchor here" are unchanged. |
| R-4 | The data is regenerated. The research doc records how many spots moved, how many changed direction, and Route 30's and Route 32's new spots with their cost to the Pokémon Center before and after. |

**Confirmed by the owner, 2026-11-29:** a left-right run always wins over an up-down one, whatever the distance: "yes left-right always wins. we discussed this". It is not open. Route 32 surf moving from a nearest-tile cost of 119 to 132 is the rule working as intended.

Task **H10**: the generator's rule, the regenerated `milestones.json.gz`, the tests that pin spots and counts, the scenarios that assert a generated spot's tile, range or walk, and the research doc.

## Set anchor in the Milestone Editor (added 2026-11-29)

The owner, 2026-11-29: "Set anchor is clunky in bot control. it should be in milestone editor. in milestone editor i should be able to select an active bot and click set anchor there and permenantly set it to the milestone. this should only save to milestone not the raw game data to consume from." Of the mock ([milestone-anchor-in-editor-mock.html](milestone-anchor-in-editor-mock.html)): "move it to the bottom below the pokemon list." then "yes, spec it".

Before H11, an operator-set anchor was stored per game file (`GameFiles`, keyed by the milestone's name) and was set from Bot Control's emulator card with the Wild Encounter form's type and range.

| # | Requirement |
|---|---|
| E-1 | A saved milestone can hold an anchor of its own: map, tile, facing, and how it is hunted (run left-right, run up-down or spin, with the range). It is a field of the stored milestone, absent when none is set; no migration. The generated game data is only read. |
| E-2 | The Milestone Editor shows an **Anchor** section on a saved milestone, below the Pokémon list and its hint line and above Game files: the line "Anchor: map N (x, y), <how>" with "set on this milestone" or "generated", or "No anchor: hunted where the bot stands"; a dropdown of the active bots of the milestone's game; the choice Run left-right, Run up-down or Spin, with a range for a run; **Set anchor here**; and **Clear** while one is set. With one set, the generated spot is still named on a second line as not used. |
| E-3 | Set anchor here reads where the chosen bot stands and how it faces and presses nothing. It saves on the milestone at once, not with Save Milestone. It is refused, in one sentence each, when the bot is not standing in the field, when the bot's game is not the milestone's, when the game cannot walk to an anchor, and when a run has no range. |
| E-4 | Clear removes the milestone's anchor at once; the generated spot applies again, or none. |
| E-5 | The milestone's anchor applies on every game file that hunts the milestone. Start uses it before the generated spot, with or without a location, (a headbutt location is E-9 to E-12). Everything that reads "the milestone's spot" follows: the walk, the fill of Encounter Type and ranges in Bot Control and in the Plan Editor (which can now show the set anchor, since it no longer depends on a game file), and the anchor line in Bot Control. |
| E-6 | Bot Control keeps its anchor line and loses its Set anchor here and Clear buttons. |
| E-7 | The per-game-file anchor store is deleted with its routes, DAO code and collection use (AGENTS rule 7). An anchor already set on a file locally is not carried over; the scenarios that set one set it on the milestone instead. |
| E-8 | A new milestone that is not saved yet has no Anchor section; it appears after the first Save, as "Attach to a location" does. |

**Headbutt, corrected by the owner on 2026-11-29**: "i dont think there should be anchors for headbutt, or we should have all anchors and when we click a game to set the anchor it filters which ones are available." Asked which, he chose: pick from a filtered list. So a headbutt milestone does not take a free "Set anchor here"; E-5's "in place of the tree chosen by trainer ID" is withdrawn and replaced by E-9 to E-12.

| # | Requirement |
|---|---|
| E-9 | On a milestone at a headbutt location, the Anchor section has no Run, Spin or range choice and no free Set anchor here. Choosing an active bot lists that location's trees for the bot's game file: every tree with a generated stand, each with its kind on that file (worked out from the trainer ID read from the bot, as Start does today), the species that kind gives there, and its stand's tile; trees whose kind holds none of the milestone's rows still short on that file are listed last and marked as not useful. |
| E-10 | Picking a tree saves it on the milestone for that game file, at once. The milestone holds one chosen tree per game file; nothing is written to the generated data and the trainer ID is not stored. Clear removes that file's choice. |
| E-11 | At Start on a headbutt milestone, a tree chosen for the bot's game file is used; with none, Start chooses automatically as today (the cheapest useful tree). A chosen tree that has become useless (its species are no longer short) is still used: the operator chose it. |
| E-12 | Bot Control's anchor line on a headbutt milestone says which tree the file uses and whether it was chosen or automatic. |

**Headbutt at Start, corrected by the owner on 2026-11-29**: "headbutt can run if standing at a tree or a tree is selected." E-11's automatic choice (the orchestrator's default) is withdrawn and replaced by E-13 to E-15. On short runs, the same day: "a 2 range is better than spin, even a 1 range is.", which confirms R-2's order (a run of range 1 or 2 comes before a spin) and needs no change.

| # | Requirement |
|---|---|
| E-13 | A Headbutt Start on a milestone at a headbutt location runs in exactly two cases: a tree is chosen for the bot's game file, and the bot walks to that tree's stand as E-11 says; or no tree is chosen and the bot is standing at a tree, facing it, and it headbutts that tree where it stands. Nothing is chosen automatically from the trainer ID at Start. |
| E-14 | With no tree chosen and the bot not standing at a tree, Start is refused before anything is pressed, in one sentence that says to choose a tree in the Milestone Editor or stand facing one. |
| E-15 | The texts follow: the editor's line with none chosen and Bot Control's line no longer speak of a tree chosen at Start from the trainer ID or of "automatic". The tree list in the editor still marks which trees are useful for a game file from its trainer ID (E-9); that is advice for the pick, not a choice. The code that chose a tree automatically is deleted with what it leaves dead (AGENTS rule 7). |

Task **H12**: E-13 to E-15, after H11e.

Defaults the orchestrator chose, for the owner to correct: one anchor per milestone for every game file, except headbutt, which is per game file (E-5, E-10); an immediate save (E-3); the direction and range chosen in the editor (E-2); a milestone with no location can have one (E-5); no carry-over of file anchors (E-7); no automatic choice (E-13, the owner's correction).

Task **H11**: E-1 to E-8. The plan fixes the files and proposes a split if it passes the tripwire.

## Male and Female rows' shares (added 2026-11-30)

The owner, 2026-11-30, with a screenshot of the counts card on Route 32 - Grass, where Rattata, Rattata ♂ and Rattata ♀ each showed 30.0 %: "the encounter rates for male/female are wrong. need to get the split data and scale it based on that." (#692)

Built by H13 (#692, PR #693):
- **The rule.** A Male row's share on the card is its species' share times the male fraction, and a Female row's is the share times the female fraction. The female fraction is the species' gender ratio / 256, or 1 for an always-female species, as `GetGender` reads a PID; the male fraction is the rest. The code is `MilestoneRows.GenderFraction` (`ShinyBotHunter/Milestones/MilestoneRows.cs:57-72`), applied in `phaseinfo`'s location rows (`ShinyBotHunter/Controllers/PhaseMetadataController.cs:125`).
- **Unchanged rows.** Any-form rows and the rows of a species with one look keep the species' share. A Male or Female row whose fraction is 0 has a share of 0 and is not drawn. The reason stays the species'.
- **Display.** Since #694, the card shows a share with two decimals, such as `53.85 %`. The scenarios that read a share, `hgss-rates-clock`, `hgss-rates-repel`, `rs-milestone-anchor` and `rs-rates-repel`, format it the same way.
- **Known limits.** The lead's Cute Charm, which changes the gender odds in the game, is not modelled. An Unown letter row shows the whole Unown share, not its letter's part.

## Non-functional

- NF-1: Encounters an hour do not fall (feature doc, NFR-1). A-4 changes which range a hunt uses only when the operator typed a different one.
- NF-2: Every press stays gated on its byte (AGENTS rule 16). Nothing here adds a press.

## Design notes

- Today `BotService.AnchorLeg` replaces the request's encounter type and ranges with the spot's for every land milestone with a location. A-4 narrows that to the unedited case. A stored plan step and a QA scenario that send a range for a located milestone will now be hunted with that range; the plan lists each one and what it should send.
- The Male row and the any-form row share a name and a form code and differ only in "Require form". The editor's row key and the seed's de-duplication (`DistinctBy(e => e.Key)`) must tell them apart; the plan says how.
- `GoalPresets.Entries` and `PhaseInfoService.Seed` are where the rows and amounts come from; the seed response's rows gain `hidden`.
- `MilestoneFile` builds the location name (`Place · word`); the label change is there and in the dashboard's group headings.

## QA

Kept small, as asked. No new scenario file unless a plan shows one is cheaper than an edit.

| Scenario | Change | Run at the end |
|---|---|---|
| `hgss-milestone-editor` | The seeded rows and amounts per preset (Zubat 3, 2, 0); a ticked Hide row is not on the card and still counts | yes |
| `rs-milestone-seed` | Any-form rows only, Hide column present | yes |
| `hgss-milestone-anchor` | The form shows the fill after the pick; a typed range is the one hunted | yes |
| `hgss-plan-editor-tab` | A step fills on pick; an unedited step stores no encounter type or range, an edited one stores it | yes |
| Every scenario that asserts a location name ("Route 32 · grass") | The new label | `hgss-milestone-refusals`, `hgss-plan-refusals` |
| `hgss-wild-speed`, `rs-wild-speed` | None expected | only if a plan shows A-4 changes the range either one hunts with |

## Task split

Tasks under epic #508 on `feature/hunt-plans-milestones`, file lists disjoint, in this order where one depends on another.

| Task | What | Files (indicative; the plan fixes them) | Depends on |
|---|---|---|---|
| H1 | Hidden on the stored row; the seed's rows and the presets (H-1 backend, H-3, H-4 backend, H-7) | `Service/PhaseInfoService.cs`, `Milestones/GoalPresets.cs`, `Controllers/PhaseMetadataController.cs`, their tests | none |
| H2 | Labels (L-1 to L-3) and the scenario strings that assert them | `Milestones/MilestoneFile.cs`, its tests, the location dropdown's headings, the scenarios that assert a name | none |
| H3 | The Hide column, the hint, and the card leaving hidden rows out (H-1 dashboard, H-2, H-5, H-6); `hgss-milestone-editor`, `rs-milestone-seed` | `PhaseEditorTab.tsx`, `PhaseCard.tsx`, `types/api.ts`, their tests, the two scenarios | H1 |
| H4 | The fill and "edits win" (A-1 to A-6); `hgss-milestone-anchor`, `hgss-plan-editor-tab` | `Service/BotService.cs`, `ActionParamFields.tsx`, `PlanEditorTab.tsx`, the route A-6 names, their tests, the two scenarios | H3 (shares `types/api.ts`) |
| H5 | Docs: the feature doc's requirement rows and As built, the decisions doc, the guide pages for the editor, the card and the launch form | `docs/` | H1 to H4 |

End-of-feature QA for these tasks runs once on the tip, the scenarios marked "yes" above. PR #611 goes back to draft until then.

## Defaults the orchestrator chose, for the owner to correct

1. This is done on the hunt plans feature branch before PR #611 merges, as five small tasks, not as a separate feature after the merge.
2. Female forms sets the any-form and Male rows to 0 (the mock). A species without two looks keeps its any-form row shown at 0 under that preset.
3. Version exclusives keeps a non-exclusive species' any-form row shown at 0, as today.
4. Unown is unchanged: 28 letter rows, no any-form row.
5. A-5: an unedited plan step stores no encounter type or range, so it follows the location; this is what lets a file's own spot apply.
6. L-3: existing saved names are not rewritten, including the ones QA or the owner already saved with "·".

## Open questions

None blocking. The owner's answers to the defaults above are welcome before or during the tasks.

## As built

Built on `feature/hunt-plans-milestones` by:
- H1 (#653, PR #661), H2 (#654, PR #662), H3 (#655, PR #664);
- H4a and H4b (#656, PRs #665 and #666);
- H6 (#659, PR #663);
- H9a and H9b (#671, PRs #672 and #673);
- H10a and H10b (#676, PRs #681 and #685);
- H11a to H11e (#678, PRs #680, #682, #683, #684 and #686);
- H12a and H12b (#688, PRs #690 and #689).

H7 (S-3) is parked. The docs are H5 (#657).

Paths are under `ShinyBotHunter/` for the backend and `PokemonDashboard/src/renderer/src/` for the dashboard. Decisions: [hunt plans and milestones](../decisions/hunt-plans-and-milestones.md), the eight sections dated 2026-11-29 after the one on saving at the anchor.

| # | Where |
|---|---|
| H-1 | The stored field `PhasePokemonInfo.Hidden`, `[BsonIgnoreIfDefault]`, so a row stored without it reads false and false is not written (`Service/PhaseInfoService.cs:389`); `hidden` on the dashboard's row type (`types/api.ts:145`). The Hide column after Amount (`components/admin/PhaseEditorTab.tsx:806`, the checkbox `:862-863`) on every row, saved or new; a hidden row's name and form code are greyed (`:196`). The line under the table: "Amount 0: shown and counted, never a target. Hide: not drawn on the counts card." (`:884`). |
| H-2 | The card drops a row whose `hidden` is true before anything else (`components/PhaseCard.tsx:41`); Encounters, Phase, completion and targets read the stored rows and do not look at it. |
| H-3 | `PhaseInfoService.Seed` (`Service/PhaseInfoService.cs:312-324`) takes each species of the location, in slot order, through `GoalPresets.Rows` (`Milestones/GoalPresets.cs:69-83`): the any-form row, then for a species with two looks (`TwoLooks`, `:86-87`, HeartGold and SoulSilver only) its Male row and its Female row. Unown is 28 letter rows under Living dex and one any-form row under the other presets, as before. The seed route returns each row's `hidden` (`Controllers/PhaseMetadataController.cs:195`). |
| H-4 | The amounts come from `GoalPresets.Entries` (`Milestones/GoalPresets.cs:40-45`: Living dex gains the Male entry at the family's two-look count; `:52-57` Female forms; `:59-60` Version exclusives, the whole game's tables); the Hide ticks from `Rows` (`:77-82`). The editor keeps a typed amount and a changed tick by row key across a change of preset or version (`PhaseEditorTab.tsx:167`, `:625`, `:630`; `Draft.editedHide`, `:149`). |
| H-5 | The hint beside Preset: "Fills the amounts and the Hide ticks. One you changed yourself is kept." (`PhaseEditorTab.tsx:723`). |
| H-6 | In the editor the rows of one species differ by "Require form" and the form code; the row key is the form code for a pinned row and `#<species>` for an any-form row (`PhaseEditorTab.tsx:130-132`), as the seed's amounts are keyed (`GoalEntry.Key`, `Milestones/Goal.cs:12`). On the card the any-form row carries no mark, the Male row ♂ and the Female row ♀ (`PhaseCard.tsx:57-63`), unchanged. |
| H-7 | Ruby and Sapphire have no two looks (`GoalPresets.cs:86-87`), so they seed any-form rows only, nothing hidden; the Hide column is the same component. |
| L-1 | `MilestoneFile.Load` names a location `<place> - <Kind>` (`Milestones/MilestoneFile.cs:22`), the kind from `Word` (`:56-66`): Grass, Cave, Surf, Old Rod, Good Rod, Super Rod, Rock Smash, Headbutt. Every reader of `Milestone.Name` takes it, including the anchor-tile refusal, which now ends `is not Grass.` or `is not Cave.` (`Service/BotService.cs:1085-1086`). |
| L-2 | The dropdown's group headings split the modality at its capitals: Land, Surf, Old Rod, Good Rod, Super Rod, Rock Smash, Headbutt (`PhaseEditorTab.tsx:241`). |
| L-3 | Nothing reads or rewrites a stored milestone's name; one saved as "Route 32 · grass" keeps it. |
| A-1 | `milestoneFill` (`components/admin/ActionParamFields.tsx:17-22`): Headbutt with ranges 0 for a headbutt location; else, from the milestone's anchor, Spin when both ranges are 0, else Run with them; nothing without an anchor. The pick handler applies it on a Wild Encounter form only (`:96-99`), which is Bot Control's form and a Plan Editor step's (`components/admin/PlanEditorTab.tsx:158-162`). |
| A-2 | Bot Control fills from the picker entry of the pick, which `bot/milestones/{pos}` works out on each request (`Milestones/MilestonePicker.cs:30-43`); the Plan Editor from the milestone and its location as the tab reads them (`PlanEditorTab.tsx:101-109`). |
| A-3 | No field is disabled by the fill. |
| A-4 | `BotService.BuildWildLegAsync` (`Service/BotService.cs:353-386`): a request or step with no Encounter Type, on a milestone with a location or with an anchor set, takes the type and ranges from `LocationValues` (`:1092-1101`); a request that carries a type is used as given, ranges included. The tile and facing always come from the anchor (`AnchoredLeg`, `:528-543`). The type rule (`EncounterTypeRefusal`, `:1077-1081`), the range rules and "no hunt yet" (`:1120`) are unchanged. `BotService.AnchorLeg` is deleted. |
| A-5 | Bot Control's picker anchor is `MilestoneAnchor.For` (`Milestones/Goal.cs:27-34`): at a headbutt location the stand of the tree chosen for the file, else none; elsewhere the anchor set on the milestone, else the generated spot. The Plan Editor fills from the milestone's set anchor, else the generated spot (`PlanEditorTab.tsx:101-109`, `:33-34`). `planBody` leaves Encounter Type and both ranges out of a stored step when all three equal the fill, and stores all three when any differs (`:57-73`). `formOf` shows the fill again for a step stored with no type (`:37-53`). `PUT plans` lets a step on a milestone with a location leave out Encounter Type (`Controllers/PhaseMetadataController.cs:324`, `:448-449`). |
| A-6 | `GET milestones/{game}/locations` returns each location's `anchor`, the generated spot (`Controllers/PhaseMetadataController.cs:153-154`); `LocationOption.anchor` (`types/api.ts:261-269`); `editorMilestones` carries it (`PlanEditorTab.tsx:101-109`). No new route or store. |
| S-1 | `HgssMilestoneProcessor` finds a spot for Land and Surf groups (`Scripts/Milestones/HgssMilestoneProcessor.cs:119-122`), kind `MAP_Surf` for surf; `HgssAnchorFinder.FindAsync` searches with Surf only first, then every HM (`Scripts/Milestones/HgssAnchorFinder.cs:39-44`). `Data/HGSS/milestones.json.gz` regenerated: 53 of 63 surf locations have a spot. Tests `Route32Surf_Anchor`, `SurfAnchors_Counts`, `Anchors_LieOnTheirKind` (`ShinyBotHunter.Tests/HgssMilestoneDataTests.cs:161`, `:180`, `:202`). |
| N-1 | `MilestoneFile.Load` passes each version's named entries through `WithSounds` (`Milestones/MilestoneFile.cs:22`, `:25-44`): every table with Hoenn Sound slots gains an entry with that sound playing, and every table with Sinnoh Sound slots one more. Its slots are the Morning, Day and Night slots with each index the sound has (2 to 5) taken from the sound's slot. Its name is the plain name plus ` - Hoenn Sound` or ` - Sinnoh Sound`. `Milestone.Sound` marks it (`Milestones/Milestone.cs:52-54`, not stored in the file) and gives its id (`:48-50`). Only the 90 land tables per version have sound slots, so there are 90 entries of each sound per version. Tests `SoundEntries_OnePerSoundPerLandTable`, `Route32HoennSound_SpeciesAndSharesByTime`, `Counts_PerVersion` (`ShinyBotHunter.Tests/HgssMilestoneDataTests.cs:69`, `:96`, `:300`). |
| N-2 | The locations route returns each entry's `sound` and orders the plain entries first (`Controllers/PhaseMetadataController.cs:153-154`); `LocationOption.sound` (`types/api.ts:266`). `byModality` groups a sound entry under its sound (`components/admin/PhaseEditorTab.tsx:49-56`), and the heading rule of L-2 reads it as "Hoenn Sound" or "Sinnoh Sound" (`:241`). The "Attach to a location" list uses the same select. |
| N-3 | `WithSounds` drops the sound slots from every plain entry (`MilestoneFile.cs:31`), so the seed and the shares of a plain entry have no sound species. Tests `Route32Grass_PlainEntry_NoSoundSpecies` (`HgssMilestoneDataTests.cs:123`), `Seed_Route32Grass_NoSoundSpecies` (`MilestoneLocationTests.cs:263`). |
| N-4 | The seed and the shares read the entry's own slots like any location's (`PhaseInfoService.Seed`, `HgssRates.Compute`); test `Seed_Route30HoennSound` (`MilestoneLocationTests.cs:271`). Nothing reads or tunes the radio (`Milestones/HgssRates.cs:12-13`). The guide's sentence is in the Location step of [the dashboard page](../guide/03-dashboard.md#from-the-games-data). |
| N-5 | A sound entry is the plain entry with other slots and name, so it keeps its maps, grass flag, modality and generated anchor, and is huntable, filled and refused as the plain one. Test `SoundEntry_HuntedAsItsPlainEntry` (`ShinyBotHunter.Tests/MilestoneAnchorTests.cs:183`). |
| N-6 | A stored milestone at a plain entry is unchanged. `MilestoneRows.Counted` keeps a row whose species no version has at the location (`Milestones/MilestoneRows.cs:18-19`), so a sound species' row still counts and completion is unchanged; test `Counted_PlainEntry_KeepsSavedSoundSpeciesRows` (`ShinyBotHunter.Tests/MilestoneRowsTests.cs:135`). |
| N-7 | Ruby and Sapphire have no sound slots, so `WithSounds` adds nothing there; every other kind of location has none either. |
| R-1 | `HgssAnchorFinder.FindAsync` (`Scripts/Milestones/HgssAnchorFinder.cs:187-227`) groups the whole maximal runs of 3 tiles or more into four tiers and takes the first tier with a run that qualifies (`:190-191`): left-right of range 3 or more, left-right of range 1 or 2, then up-down in the same two tiers. Each tile of a run is scored by its cost to the nearest Pokémon Center, one way, with the middle tile's round trip still required (`:199-213`). The run with the cheapest tile wins, a longer run breaks a tie (`:214`), and then map order and row-major order. A spin spot only where no run qualifies (`Cheapest`, `:226`). The rule is described at `:13-14`. |
| R-2 | A run qualifies as before: the location's own tiles of its kind, clear of trainers' sight and signs, with the round trip from its middle tile (`:199-203`). Its range is `(length - 1) / 2` (`:197`). |
| R-3 | One finder for land and surf (`Scripts/Milestones/HgssMilestoneProcessor.cs:119-122`); headbutt stands, Ruby and Sapphire and an anchor set on a milestone are not touched. |
| R-4 | `Data/HGSS/milestones.json.gz` regenerated; only land and surf anchors changed. The [research doc](../research/milestone-builder.md#generated-land-anchors-2026-11-24) has the counts, the spots that moved and Route 30's and Route 32's costs before and after. Tests `Route30Grass_Anchor` (`ShinyBotHunter.Tests/HgssMilestoneDataTests.cs:55`, (556, 376) left-right range 4), `Anchors_CountsByDirection` (`:191`). |
| E-1 | `PhaseInfo.Anchor`, `[BsonIgnoreIfNull]`, a `MilestoneAnchor(Anchor, Facing)` (`Service/PhaseInfoService.cs:376`; `Milestones/Goal.cs:21`); written only by `PhaseInfoService.SetAnchorAsync` (`:149`), kept by `updatePhaseInfo` (`WithAnchor`, `:213`). The generated data is only read. |
| E-2 | The Anchor section (`components/admin/PhaseEditorTab.tsx:887-998`), below the Pokémon list's hint line and above Game files. Its line (`anchorLines`, `:78-85`) is "Anchor: map N (x, y), facing F, <how>, set on this milestone", with a second line "Generated: map N (x, y), <how> (not used while one is set)" when there is a generated spot; else "Anchor: map N (x, y), <how>, generated", or "No anchor: hunted where the bot stands". The Bot dropdown ("Select an active bot..."; `botsOf`, `:97-102`) lists every bot of the milestone's game, mid-hunt included. Then Run left-right, Run up-down, Spin, Range (3 to start), **Set anchor here** and, with one set, **Clear**. The hint reads "Reads where the selected bot stands and how it faces. Nothing is pressed. Saved on the milestone at once, for every game file that hunts it." (`:104`). |
| E-3 | `PUT milestones/{game}/{name}/anchor` (`Controllers/PhaseMetadataController.cs:221-233`) calls `BotService.SetAnchorAsync` (`Service/BotService.cs:1137-1164`), which reads the map, tile and facing and presses nothing. The refusals (`AnchorRefusal`, `:1195-1223`; the field check `:1155-1158`):<br>- "There is no bot at position: N"<br>- "Bot #N plays G; NAME is a G milestone."<br>- "NAME is at a headbutt location; pick a tree instead."<br>- "G cannot walk to an anchor."<br>- the leg's range sentences<br>- "Close any menu or message and stand in the field."<br>The editor shows "Saved. Read from bot #N; nothing was pressed." (`PhaseEditorTab.tsx:460-486`). |
| E-4 | `DELETE milestones/{game}/{name}/anchor` (`PhaseMetadataController.cs:236-238`), needing no bot. The editor says "Cleared. The generated spot is used again." or "Cleared. Hunted where the bot stands." |
| E-5 | `MilestoneAnchor.For` (`Milestones/Goal.cs:27-34`) gives the set anchor before the generated spot, with or without a location, except at a headbutt location. It feeds the Start (`Service/BotService.cs:353-386`, `:528-543`), `LocationValues` (`:1092-1101`), the picker (`Milestones/MilestonePicker.cs:30-43`) and the Plan Editor's fill (`PlanEditorTab.tsx:101-109`). |
| E-6 | Bot Control's line only (`anchorLine`, `components/admin/EmulatorCard.tsx:11-22`, drawn at `:189-191`): "Anchor: map N (x, y), <how>, set on this milestone" or "... generated", or "No anchor: hunted where the bot stands". Its Set anchor here and Clear buttons are deleted. |
| E-7 | Deleted with #680: `GameFile`, `MongoGameFileDao`, its registration, `PUT` and `DELETE bot/anchor/{pos}`, and every read of the `GameFiles` collection. Documents already in it are left and not read. The scenarios set anchors through the milestone routes (`ShinyBotHunter.Qa/dashboard/milestones.ts`, #682). |
| E-8 | The section is drawn only on a saved milestone (`PhaseEditorTab.tsx:887`). |
| E-9 | `GET milestones/{game}/{name}/trees?pos=` (`Controllers/PhaseMetadataController.cs:241-268`) through `BotService.TreeOptionsAsync` (`Service/BotService.cs:1168-1191`), which reads the party and the trainer ID as the Headbutt check does (`HeadbuttTreeInputsAsync`, `:557`). The list is `HeadbuttTrees.Options` (`Milestones/HeadbuttTrees.cs:55`): every tree with a stand, its kind, its species and its stand and facing, useful ones first. A set anchor is refused at a headbutt location (E-3). In the editor (`components/admin/PhaseEditorTab.tsx:887-998`), a headbutt milestone's section keeps the Bot dropdown and draws no Run, Spin, Range or Set anchor here. Choosing a bot reads its file's trees (`:597-610`) into a table with the columns Tree, Kind, Pokémon and Stand, and a last column (`:960-995`; the cells from `treeRow`, `:117-125`):<br>- Kind is Common, Rare, Secret or "no Pokémon", with ", not useful" on a dimmed row whose kind holds no row still short on the file;<br>- Stand reads "(x, y) facing F".<br>The hint reads "Lists the selected bot's trees from its trainer ID. Nothing is pressed. A pick is saved on the milestone at once, for that bot's game file only." (`:127`). |
| E-10 | `PUT milestones/{game}/{name}/tree?gameFile=&tree=` and `DELETE ...?gameFile=` (`PhaseMetadataController.cs:272-290`, `:293-295`), needing no bot. They go through `PhaseInfoService.SetTreeAsync` (`Service/PhaseInfoService.cs:169-192`) into `PhaseInfo.Trees` (`:378`), one `TreeChoice(GameFile, Tree)` per file (`Milestones/Goal.cs:17`), `Tree` the index in the location's tree list. A PUT for a tree with no stand is refused.<br>In the editor (`handleTree`, `components/admin/PhaseEditorTab.tsx:489-514`):<br>- **Pick** on a row saves it for the bot's file: "Saved. Tree n for FILE."<br>- The chosen row reads "chosen for FILE" with **Clear**: "Cleared. FILE headbutts the tree its bot is facing at Start."<br>- The line above names every choice: "Trees chosen: FILE tree n; ...", or "No tree chosen: on each game file, Start headbutts the tree the bot is facing." (`treeLine`, `:107-111`).<br>- A choice not drawn as a chosen row has its own **Clear FILE** button, so it can be cleared with no bot running (`:893-903`).<br>- A choice of the listed file whose tree has no stand any more shows, in amber, "FILE tree n: no stand any more; choose a tree again." (`:897`). |
| E-11 | Start reads the file's choice (`Service/BotService.cs:373-375`), and `MilestoneAnchor.For` uses its stand even when its species are no longer short (`Goal.cs:27-34`). A chosen tree left with no stand is refused (`Goal.cs:32`). The default "with none, Start chooses automatically" is withdrawn by E-13. |
| E-12 | The picker entry carries `Tree`, the index chosen for this file, null when none is, and `AnchorSet` true for a chosen one (`Milestones/MilestonePicker.cs:15`, `:35-42`). Bot Control's line (`anchorLine`, `components/admin/EmulatorCard.tsx:11-22`):<br>- "Anchor: map N (x, y), headbutt, tree n, chosen for this file";<br>- "No tree chosen: headbutts the tree the bot is facing";<br>- for a stale choice, "Tree n chosen for this file has no stand; choose a tree again in the Milestone Editor." |
| E-13 | `BuildWildLegAsync` (`Service/BotService.cs:371-384`). A headbutt location with a tree chosen for the file walks to its stand. With none chosen, the bot's map, tile and facing are read, with no press. `HeadbuttTrees.Faced` (`Milestones/HeadbuttTrees.cs:30-45`) gives the first tree in list order with the tile one step ahead among its tiles, on one of the location's maps. The hunt headbutts that tree where the bot stands, with the backend line "[BotService] PLACE: no tree chosen for this file; headbutting tree n, which the bot faces from map M (x, y)" (`:383`). The trainer ID is no longer read at Start; only the tree list reads it (E-9). |
| E-14 | With no tree chosen and no tree faced, Start is refused before any press: "PLACE: no tree is chosen for FILE and the bot is not facing one of its trees; choose a tree in the Milestone Editor or stand facing one." (`NoTreeFaced`, `Service/BotService.cs:548-549`). A plan step at a headbutt location with no tree chosen is refused at plan Start whatever the bot faces: "PLACE: no tree is chosen for FILE, and a plan walks between its steps; choose a tree in the Milestone Editor." (`PlanStepNeedsTree`, `:552-553`; `:378`). |
| E-15 | The editor's line, its Clear message and Bot Control's line say "the tree the bot is facing" (E-10, E-12). The trainer ID refusal now reads "The trainer ID could not be read; list the trees once the game is in the field." (`TrainerIdUnreadable`, `Service/BotService.cs:545`). The automatic choice (`HeadbuttTrees.Choose`, `AnchorFor`, `NeedsTrainerId`) is deleted (#690). A milestone with no location is unchanged. |

### What diverged

1. H4 was split in two: H4a the backend rule (#665), H4b the two forms (#666). Between the two, Bot Control sent what its unfilled form showed and it was hunted as given.
2. A-4 as built: the backend never compares a sent type or range with the location's values. A sent type is used as given; only a request or step with no type follows the location. Bot Control always sends a type, and the Plan Editor leaves the three fields out when they equal its fill, which gives the spec's result for an unedited form.
3. A-1: Bot Control fills from an anchor set on a milestone with no location too, since its picker entry has that anchor. Since H11, so does the Plan Editor (E-5).
4. A-5: the Plan Editor's generated spot is the first version's in the game's data, since the locations route gives one entry per location id across the versions (`PhaseMetadataController.cs:153`). Every generated land and surf spot is the same in both versions.
5. A milestone with no anchor (no set one and no generated spot), Started with no Encounter Type (a plan step left empty), is refused at Start, named by its step in a plan: `<location>: no hunting spot; choose Run or Spin.` (`BotService.cs:1099`). Before H11 the sentence read "no hunting spot on this file".
6. Female forms seeds the Male row before the Female row, as every preset does; before H1 the seed put the Female row first.
7. Default 4: Unown is 28 letter rows under Living dex only; under None, Female forms and Version exclusives it is one any-form row, as it was before this feature's change.
8. L-2: the dropdown keeps grouping by modality, so a land location is under Land, not under Grass or Cave; a sound entry is under its sound (12).
9. A plan step saved before H4b whose type and ranges equal the generated spot loses them on an untouched re-save, and then follows the milestone's spot (A-5 as written): an anchor set on the milestone later applies to it.
10. H6: a surf location now has a generated spot, which Bot Control's anchor line shows and the fill uses, while Start still refuses it "no hunt yet" (S-3 parked). An anchor set on a surf milestone is refused the same way.
11. H9 was split in two: H9a the backend (#672), H9b the dropdown, the scenarios and the guide (#673). The entries are made at load (N-1); the generator and the data file are unchanged, unlike the first Tasks line.
12. N-2: the sound entries are in two sections, "Hoenn Sound" then "Sinnoh Sound", after the plain ones, not one.
13. N-1: a sound entry's id is `<map>-<modality>-hoennsound` or `-sinnohsound`, such as `34-land-hoennsound`.
14. N-1: the sound species are the same in HeartGold and SoulSilver at every land table, but the sound slots' levels differ between the versions on `34-land`, `35-land` and `44-land`; each version's entry has its own levels.
15. N-6 as built: `MilestoneRows.Counted` kept a saved sound-species row before H9 (the species was in the plain entry's slots) and keeps it now (no version has it there), so completion is unchanged. The card changed: before H9 the row had a share of 0 with the reason "needs Hoenn Sound" or "needs Sinnoh Sound" and was not drawn; now the species has no share at the plain entry and the row is drawn with no share. The two reasons are deleted (`MilestoneRows.cs:75`).
16. H10 was split in two: H10a the rule, the data and the tests (#681), H10b the scenarios and the guide (#685).
17. R-1 as built:
    - every tile of a run is scored, not only its middle;
    - the left-right tiers are range 3 or more, then range 1 or 2, and the up-down ones the same;
    - a tie in cost goes to the longer run.
18. Every generated spot came out left-right:
    - land 71 left-right, 0 up-down, 0 spin, 19 none; surf 53, 0, 0, 10;
    - 49 land and 40 surf spots moved, 24 and 25 of them changing direction;
    - the generator now takes about 8 minutes.
19. **Confirmed by the owner, 2026-11-29: a left-right run always wins over an up-down one, whatever the distance** ("yes left-right always wins. we discussed this"). Route 32 surf's nearest tile moving from cost 119 to 132 is the rule working as intended.
20. H11 was built in five parts:
    - H11a: the anchor on the milestone, backend (#680);
    - H11b: the scenarios' anchor helpers (#682);
    - H11c: the editor's Anchor section on land, with Bot Control keeping its line (#683);
    - H11d: the tree choice, backend (#684);
    - H11e: the tree list and Bot Control's tree line (#686).
21. The anchor is read once, when Start builds the leg (`BotService.cs:353-377`). An anchor set or cleared while a hunt or a plan runs applies from the next Start.
22. Tree choices:
    - stored by index in the location's tree list;
    - dropped when the milestone's location changes (`KeptTrees`, `PhaseInfoService.cs:194`);
    - an index left with no stand by a data change is refused at Start (`<location>: tree n chosen for FILE has no stand; choose another in the Milestone Editor.`, `Goal.cs:32`) and listed in the picker with no anchor (`MilestonePicker.cs:37-39`).
23. A known race, not fixed: a Set, a Clear or an attach that lands inside a Save can leave the in-memory milestones and Mongo disagreeing until a restart. The editor disables Set anchor here and Clear while a Save is in flight, and Save while either runs (`PhaseEditorTab.tsx:947`, `:953`, `:1031`). Pick and Clear on the tree list obey the same lockout.
24. E-7: the `GameFiles` collection is no longer read or written; nothing is migrated from it.
25. H12 (#690, #689): E-11's automatic choice at Start, the orchestrator's default, is withdrawn on the owner's word: "headbutt can run if standing at a tree or a tree is selected." A headbutt hunt with no tree chosen now runs only facing a tree, where the bot stands, and never walks.
26. A plan step at a headbutt location needs a chosen tree: the bot cannot face a tree after a plan's walk between steps.
27. The tree list in the editor is the only reader of the trainer ID; its kinds and "not useful" marks are advice for the pick (E-15).
    - 2026-12-01: no longer the only reader. A Headbutt Start reads the ID once, for the kind of the tree it hunts, and is refused on the tree list's sentences (#731, [headbutt shares on the card](headbutt-shares-on-card.md)).

## Evidence

The end-of-feature QA runs once on the feature tip (the scenarios the H5 issue's last comment names). Filled in from that run. `hgss-milestone-editor` also covers the sound sections (#673): the location select's headings end Hoenn Sound and Sinnoh Sound, and Route 30's Hoenn Sound entry prefills its name and adds Whismur and Linoone. `hgss-rates-clock` lost its dead sound checks. Since H10 and H11, the scenarios that assert a generated spot assert the new left-right ones (#685), the ones that set an anchor set it on the milestone (#682), and `hgss-milestone-refusals` (e) sets and clears it in the Milestone Editor (#683). `hgss-headbutt-anchor` runs the tree list, Pick, both lines, a Start from the chosen tree and a Clear with no bot running (#686), then, with H12 (#689), a Start from the save's tile with no tree chosen, refused, the walk to (477, 290) and a Start facing the tree on the fixture `QA R32 Tree`; `hgss-milestone-refusals` (b) reads the picker's headbutt entry with no tree chosen.

| Scenario | Variant | Run folder | Tip | Result |
|---|---|---|---|---|
| `hgss-milestone-editor` | | `qa-runs/20261130-211029-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `rs-milestone-seed` | | `qa-runs/20261130-191926-hgss-route33-dashboard` | c7cd460 | passed |
| `hgss-milestone-complete` | `no-plan` | `qa-runs/20261130-225953-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-milestone-complete` | `plan` | `qa-runs/20261130-212322-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-plan-ending` | `end` | `qa-runs/20261130-212512-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-plan-ending` | `runs-on` | `qa-runs/20261130-212555-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-milestone-anchor` | | `qa-runs/20261130-211229-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-plan-editor-tab` | | `qa-runs/20261130-191906-hgss-route33-dashboard` | c7cd460 | passed |
| `hgss-anchor-repel-walk` | | `qa-runs/20261130-211728-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-milestone-refusals` | | `qa-runs/20261130-211134-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-plan-refusals` | | `qa-runs/20261130-192015-hgss-route33-dashboard` | c7cd460 | passed |
| `hgss-plan-morning-back` | | `qa-runs/20261130-223329-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-plan-night` | `night` | `qa-runs/20261130-214855-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-plan-night` | `start-on-rule` | `qa-runs/20261130-213052-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-plan-pickup-switch` | | `qa-runs/20261130-214049-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-plan-weekday` | `hg` | `qa-runs/20261130-220444-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-plan-weekday` | `ss` | `qa-runs/20261130-221729-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-rates-clock` | `20` | `qa-runs/20261130-230534-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-rates-clock` | `4` | `qa-runs/20261130-231449-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-rates-clock` | `10` | `qa-runs/20261130-232342-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `rs-milestone-anchor` | `anchor` | `qa-runs/20261130-192101-hgss-route33-dashboard` | c7cd460 | passed |
| `rs-milestone-anchor` | `no-route` | `qa-runs/20261130-192252-hgss-route33-dashboard` | c7cd460 | passed |
| `hgss-existing-milestones` | | `qa-runs/20261130-225707-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-headbutt-anchor` | the tree list, Pick and the two lines | `qa-runs/20261130-211937-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-headbutt-anchor` | a Start from the chosen tree | `qa-runs/20261130-211937-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-headbutt-anchor` | Clear with no bot running | `qa-runs/20261130-211937-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-headbutt-anchor` | a Start from the save's tile with no tree chosen, refused | `qa-runs/20261130-211937-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-headbutt-anchor` | the walk to (477, 290) and a Start facing the tree on `QA R32 Tree` | `qa-runs/20261130-211937-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-plan-wait` | | `qa-runs/20261130-213330-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-rates-repel` | `run` | `qa-runs/20261130-230142-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `hgss-rates-repel` | `spin` | `qa-runs/20261130-212842-hgss-route33-dashboard` | c7cd460 with the scenario fixes of #696 (tip 70033bf) | passed |
| `rs-rates-repel` | | `qa-runs/20261130-192331-hgss-route33-dashboard` | c7cd460 | passed |

**Run 2026-11-30.** All 28 feature variants passed:
- **On `c7cd460` as it was:** six, `hgss-plan-editor-tab`, `hgss-plan-refusals`, `rs-milestone-seed`, `rs-milestone-anchor` (`anchor`, `no-route`) and `rs-rates-repel`.
- **On `c7cd460` with the scenario-only fixes that became #696 (tip `70033bf`):** the other 22. `hgss-milestone-editor` removes every Caterpie row instead of every Rattata row, since Rattata is HeartGold's only two-look species on Route 30. `hgss-headbutt-anchor` clicks Bot Control before its relaunch. `hgss-existing-milestones`, `hgss-milestone-complete`, `hgss-rates-clock` and `hgss-rates-repel` type X range 0 beside Y range 1, since the form had filled X 3 from Route 32's left-right spot. No product code changed between `c7cd460` and `70033bf`; `git diff --stat` shows six scenario files only.
- **First-pass failures** were not product faults: a fixed-clock `config_sound_on.ini` and a `QA Done` milestone left by a killed run of 2026-11-29, a staged `HG-Exist.nds` left by the first pass, and the scenario bugs #696 fixed.
- **Regression on `c7cd460`:** all passed:
  - `rs-wild-refusals` `qa-runs/20261130-192721-hgss-route33-dashboard`, `hgss-sign-walk` `qa-runs/20261130-192800-hgss-route33-dashboard`, `hgss-navigate-heal-return` `qa-runs/20261130-192931-hgss-route33-dashboard`;
  - `hgss-heal-variants` 6, 7 and 8 `qa-runs/20261130-193104-hgss-route33-dashboard`, `qa-runs/20261130-193234-hgss-route33-dashboard`, `qa-runs/20261130-193402-hgss-route33-dashboard`;
  - `hgss-static-dialga` `qa-runs/20261130-193530-hgss-route33-dashboard`, `hgss-static-giratina` `qa-runs/20261130-194403-hgss-route33-dashboard`.
- **Speed on `c7cd460`:** HGSS Run 191.7 an hour against the bar of 189, and HGSS Spin 178.0, reported only (`qa-runs/20261130-194816-hgss-route33-dashboard`). RS Spin 271.9 and Run 270.3 against the floor of 265 (`qa-runs/20261130-202918-hgss-route33-dashboard`).

(Superseded: "Not run yet (2026-11-29)". A first attempt on `576294d` was stopped by the owner after 14 of the 28 variants and counted for nothing.)

## Changelog

- 2026-11-29: Drafted from the owner's requests of the same day and the agreed mock.
- 2026-11-29: Surf hunting spots added (S-1 to S-4, tasks H6 and H7), on the owner's word.
- 2026-11-29: Sound entries in the game data added (N-1 to N-7, task H9), on the owner's word.
- 2026-11-29: The hunting spot rule changed to left-right first, then nearest (R-1 to R-4, task H10), on the owner's word.
- 2026-11-29: Set anchor moves to the Milestone Editor and the anchor is stored on the milestone (E-1 to E-8, task H11), on the owner's word.
- 2026-11-29: Headbutt runs only from a chosen tree or the tree the bot stands at; no automatic choice (E-13 to E-15, task H12), on the owner's word.
- 2026-11-29: S-3 (H7, #660) parked by the owner ("Park it") until phase P3 of the pathfinder spec; S-2's assumption did not hold. Recorded under "Surf hunting spots" and in the decisions doc.
- 2026-11-29 (H5, #657): status line; the preset table's Version exclusives wording corrected to the rule as built (the whole game's tables, not the location's); As built, What diverged and the Evidence table, its rows waiting for the end-of-feature QA.
- 2026-11-29 (H5, #657, after H9): status line; the Sound entries' Tasks line corrected (made at load, split H9a and H9b); As built N-1 to N-7; What diverged 11 to 15; Evidence notes the sound checks and that the end QA has not run (a first attempt on `576294d` was stopped and counts for nothing).
- 2026-11-29 (H5, #657, after H10 and H11): status line; "Today's rule" relabelled "Before H10" and the owner's confirmation that left-right always wins; As built R-1 to R-4 and E-1 to E-12 (E-9 to E-12's dashboard pending H11e); What diverged 16 to 24; the Evidence rows for `hgss-headbutt-anchor`'s new steps.
- 2026-11-29 (H5, #657, after H11e and H12): status line; As built E-9 to E-15 from the merged code, with the editor's and Bot Control's texts; E-11's automatic choice marked withdrawn; What diverged 25 to 27; the Evidence rows for `hgss-headbutt-anchor`'s steps as the scenario now is.
- 2026-11-30 (H5, #657): "Male and Female rows' shares" added from #692, #693 and #694: the gender split of a Male or Female row's share, two decimals on the card, and the known limits (Cute Charm, Unown letter rows).
- 2026-11-30 (H5, #657): the Evidence table filled from the end-of-feature run of 2026-11-30, all 28 variants passed, with the regression and speed results.
- 2026-12-25 (MC-1, #1330): the preset table's amounts count the species itself and what it can evolve into, in place of its whole family, from [milestone amounts](milestone-evolution-coverage.md) Part 1. Nincada is 2, and the male row of a species that is never male is 0.
