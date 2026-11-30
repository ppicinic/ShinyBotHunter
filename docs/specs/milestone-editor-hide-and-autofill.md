# Milestone Editor: every row from the game, a Hide tick, plainer labels, and a launch form that fills itself

Status: Agreed by the owner on 2026-11-29 ("Go ahead"); in progress as tasks H1 to H7 under epic #508.
Last updated: 2026-11-29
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
| Living dex | the size of the species' family (Zubat 3), shown | the family members with two looks (Zubat 2: Zubat and Golbat), shown | 0, shown |
| Female forms (HGSS only) | 0, hidden for a species with two looks; 0, shown for one without | 0, shown | the family members with two looks (Zubat 2), shown |
| Version exclusives | 1 where only one version has the species at the location, else 0; shown | 0, hidden | 0, hidden |

A species with one look whose family has a member with two (Onix, with Steelix) gets only its any-form row, at the family size.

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

Tasks: **H9** is N-1 to N-7 (the generator and the regenerated data, the location's identity and name, the rates with a sound on, the dropdown section, tests, the seed and editor scenarios). The plan fixes the files and proposes a split if it passes the tripwire.

## The hunting spot rule: left-right first, then nearest (added 2026-11-29)

The owner, 2026-11-29, trying the build: "something is wrong with the anchor points. route 30 has a 3 x range but the anchor set is Y. we should be prefer X as it lags less, there is also an option much closer to the pokemon center. a shorter x range closer to the pokemon center beats a longer x range or a y range."

The owner, 2026-11-29, on #676, on whether a spot may be a 7-tile stretch of a longer run: "we should maximize the stretch distance of course to limit turns, but the stretch should be closest to the pokemon center, not the center." So a spot is always a whole maximal run with its full range, never a stretch inside one, and a run is ranked at its tile nearest a Pokémon Center, not at its middle tile.

Today's rule (research doc, "Generated land anchors"): the longest run wins, left-right before up-down only at equal length, and the route cost to a Pokémon Center only breaks ties inside the longest group. So Route 30 is an up-down run of range 6 at (547, 304) and Route 32 an up-down run of range 7.

| # | Requirement |
|---|---|
| R-1 | A generated hunting spot is chosen in this order: a left-right run before any up-down run; among left-right runs, the one whose tile nearest a Pokémon Center is cheapest to it (the middle tile, where the bot stands, still has the round trip), whatever its length; a longer run only breaks a tie in cost. Up-down runs are used only where the location has no left-right run that qualifies, and are chosen the same way. A spin spot only where there is no run at all, as today. |
| R-2 | A run qualifies as today: on the location's own tiles of its kind, clear of trainers' sight and signs, with the round trip to a Pokémon Center. The shortest left-right run that qualifies is range 3 (seven tiles), the range the owner hunts with by hand and the speed bar was measured at; where a location has no left-right run of range 3 or more, a shorter left-right run (range 1 or 2) still comes before an up-down run. The spot's range is the run's own, as today. |
| R-3 | The rule is the same for land and surf spots on HGSS. Headbutt stands, Ruby and Sapphire spots and a spot set by hand with "Set anchor here" are unchanged. |
| R-4 | The data is regenerated. The research doc records how many spots moved, how many changed direction, and Route 30's and Route 32's new spots with their cost to the Pokémon Center before and after. |

Task **H10**: the generator's rule, the regenerated `milestones.json.gz`, the tests that pin spots and counts, the scenarios that assert a generated spot's tile, range or walk, and the research doc.

## Set anchor in the Milestone Editor (added 2026-11-29)

The owner, 2026-11-29: "Set anchor is clunky in bot control. it should be in milestone editor. in milestone editor i should be able to select an active bot and click set anchor there and permenantly set it to the milestone. this should only save to milestone not the raw game data to consume from." Of the mock ([milestone-anchor-in-editor-mock.html](milestone-anchor-in-editor-mock.html)): "move it to the bottom below the pokemon list." then "yes, spec it".

Today an operator-set anchor is stored per game file (`GameFiles`, keyed by the milestone's name) and is set from Bot Control's emulator card with the Wild Encounter form's type and range.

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

## Changelog

- 2026-11-29: Drafted from the owner's requests of the same day and the agreed mock.
- 2026-11-29: Surf hunting spots added (S-1 to S-4, tasks H6 and H7), on the owner's word.
- 2026-11-29: Sound entries in the game data added (N-1 to N-7, task H9), on the owner's word.
- 2026-11-29: The hunting spot rule changed to left-right first, then nearest (R-1 to R-4, task H10), on the owner's word.
- 2026-11-29: Set anchor moves to the Milestone Editor and the anchor is stored on the milestone (E-1 to E-8, task H11), on the owner's word.
- 2026-11-29: Headbutt runs only from a chosen tree or the tree the bot stands at; no automatic choice (E-13 to E-15, task H12), on the owner's word.
