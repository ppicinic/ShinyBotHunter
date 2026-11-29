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
