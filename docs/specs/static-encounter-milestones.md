# Spec: static encounters as one action, with game data and anchors

Status: Implemented on `feature/static-encounters` (epic #699), 2026-12-01: every code task is merged (D1 #707, D2 #710, D3a #711, D3b #717, D4 #709, D4b-1 #720, D4b-2 #715). The end-of-feature QA ran on English HeartGold on 2026-12-01 at `c9130c9` and every scenario in [Evidence](#evidence) passed; E2, E3 and E13 were read the same day ([Readings of 2026-12-01](#readings-of-2026-12-01)); Primo's flag on SoulSilver and on a save that already had the egg is still unread. The QA scenarios are D5a #721, D5b #724 and D5c #725, the docs are merged (D6 #722), and so is D7 (#726), the guard so that Run never saves a game that has already received the egg. Not merged to `main`.
Last updated: 2026-12-01
Owner: Phil
Related: [research: the spike](../research/static-encounter-milestones.md), [mock](static-encounter-milestones-mock.html), [Sinjoh static spec](sinjoh-static.md), [Primo egg spec](primo-egg-hunt.md), [hunt plans and the milestone builder](hunt-plans-and-milestone-builder.md), [Milestone Editor follow-up](milestone-editor-hide-and-autofill.md), the decision [a plan saves at the anchor for the soft-reset hunts](../decisions/hunt-plans-and-milestones.md#2026-11-29-a-plan-saves-at-the-anchor-for-the-soft-reset-hunts-a-follow-up-feature), issue #614.

## Summary

Today Dialga, Palkia and Giratina are one action with a drop-down, Primo's Slugma egg is another action, and none of the four exists in the game data: each is hunted under a hand-typed milestone with no location and no anchor.

This makes them one action, **Static Encounter**, with a drop-down of the four. Each of the four becomes a location in the game data with its own species and a known anchor, so "New from game data" in the Milestone Editor makes its milestone. At Run the bot walks to the encounter's anchor, faces the way it needs, saves once, and hunts from there; every soft reset comes back to that save. When it finds a shiny it saves again, so the shiny is in the save.

The two hunts themselves (the circle and cutscene, Primo's password and the hatch) do not change. Togepi's egg stays its own action.

Primo's egg can also be a step of a hunt plan: the plan walks there, saves on the anchor, and hunts until its time rule picks something else.

The walks, the turn, Primo's tile and the save were read on the emulator (research doc, "Readings on the emulator"); the hunts themselves were not rerun.

## Goals

- G1: one action for the four, picked from a drop-down.
- G2: each of the four is a location in the game data, hand-written, with its own species and its anchor.
- G3: a milestone for any of the four is made with "New from game data", like a wild one.
- G4: the bot saves on the anchor at the start, so the operator does not have to stand on the exact tile and save by hand.
- G5: existing milestones and their logged encounters keep working with no stored data changed.

## Non-goals

- Togepi's egg. It is story progression and forced (owner, 2026-11-29).
- Changing either hunt's cycle, timings or shiny ending.
- Primo's Mareep and Wooper eggs, and any other static encounter. The data file takes more entries; none is added here.
- Ruby and Sapphire (the Wishmaker Jirachi and the starters stay as they are).
- Changing the `SaveGame` macro or the other hunts that use it (Togepi, the wild hunts). This feature's two saves, at the anchor and on a shiny, are one gated step (FR-19, FR-20a).
- The Sinjoh trio as a plan step: the game does not allow it (FR-25).

## Requirements

### The action

| ID | Requirement | Verified by |
|---|---|---|
| FR-1 | One registry entry, `Static Encounter`: required parameters `PhaseName` and `StaticEncounter`; requires `HasStaticEncounter`; `OwnsEmulators: false`. The entries `HGSS Static Encounter` and `HGSS Primo Egg` are deleted with `StartPrimoEggAsync`'s registration (AGENTS rule 7). `HGSS Togepi Egg` stays. | Unit test: listed for an idle HGSS bot with four choices; the two old names are not listed; absent for RS. |
| FR-2 | The drop-down's choices are the static locations of the game data (FR-5), in the data file's order: `Dialga (Sinjoh Ruins)`, `Palkia (Sinjoh Ruins)`, `Giratina (Sinjoh Ruins)`, `Slugma (Primo's egg)`. The first three keep today's wording. | Unit test. |
| FR-3 | `StartStaticEncounterAsync` starts `HgssStaticEncounterEvent` for a gift entry and `HgssPrimoEggEvent` for the egg entry, by the entry's kind. No interface or base class is added over the two events. | Unit test per kind. |
| FR-4 | A milestone at a static location must match the drop-down: Start with another choice is refused, `<milestone> is at <location>, not <choice>.` A milestone with no location is accepted with any choice, as today. A Wild Encounter Start, and a Wild Encounter plan step, at a static location is refused: `<location> is hunted with Static Encounter.` | Unit tests. |

### The game data

| ID | Requirement | Verified by |
|---|---|---|
| FR-5 | A hand-written, committed file `ShinyBotHunter/Data/HGSS/static-encounters.json` holds the four entries below. `MilestoneFile.Load` reads it and adds the entries to both versions' locations. It is never generated and the milestone generator does not touch it. | Unit test: both versions have the four; the generated entries are unchanged in count and content. |
| FR-6 | `Modality` gains `Static`. A static location has one slot: its species, level 1 to 1, weight 100, no condition. Its id is `<map>-static-<species>`. | Unit test: the three ids on map 522 differ. |
| FR-7 | Each entry carries its anchor: map, tile and facing, no range. | Unit test. |
| FR-8 | A static location's name is `<place> - <Pokémon>` (the table below), used as every location name is: the dropdown, the "Location:" line, a new milestone's prefilled name, refusals, log lines. The editor's dropdown gains a group heading "Static". | Unit test; dashboard test. |

| Id | Name | Choice | Kind | Species | Anchor |
|---|---|---|---|---|---|
| `522-static-483` | Sinjoh Ruins - Dialga | Dialga (Sinjoh Ruins) | gift | 483 | map 522 (16, 14), facing up |
| `522-static-484` | Sinjoh Ruins - Palkia | Palkia (Sinjoh Ruins) | gift | 484 | map 522 (16, 14), facing up |
| `522-static-487` | Sinjoh Ruins - Giratina | Giratina (Sinjoh Ruins) | gift | 487 | map 522 (16, 14), facing up |
| `158-static-218` | Violet City - Primo's Slugma Egg | Slugma (Primo's egg) | egg | 218 | map 158 (12, 12), facing up |

The entry is the one place the anchor is written. `PrimoEgg.json` loses `startMapId`, `startX`, `startY` and `startFacing`, and `PrimoEggConfig` their properties and checks. `StaticEncounter.json`'s entries lose `name` and `mapId` and are found by `species`; they keep the circle and the touch points, which are the hunt's and not the location's.

### Milestones

| ID | Requirement | Verified by |
|---|---|---|
| FR-9 | "New from game data" on a static location seeds one any-form row. Its amount is 1 under the living dex preset and 0 under the others: the game gives the Pokémon once per save, so the size of the evolution line (2 for Slugma) could never be reached. The amount stays editable. | Unit tests `Seed_PrimoSlugma_LivingDex_One`, `Seed_Dialga_LivingDex_One`. |
| FR-10 | Attach and Detach work on a static location as on any other (the main spec's FR-7c), so an existing hand-typed milestone can be attached and keep its name and counts. | Unit test. |
| FR-11 | The counts card of a milestone at a static location shows no share: its one row is always the whole table. | Unit test on `MilestoneRows`. |
| FR-12 | The Milestone Editor's Anchor section on a milestone at a static location shows the data's anchor as a line, `Anchor: map 158 (12, 12), facing up, from the game data`, with no bot, Run, Spin, range, Set or Clear. A static location has no free anchor, as a headbutt location has none. | Dashboard test. |
| FR-13 | The launch form: the Static Encounter form lists milestones at a static location and milestones with no location; picking one at a static location sets the drop-down to its encounter. The Wild Encounter form no longer lists milestones at a static location. The Togepi form lists milestones with no location, as today. | Dashboard tests. |

### The anchor and the save

| ID | Requirement | Verified by |
|---|---|---|
| FR-14 | The anchor is the chosen encounter's, from the data, whether or not the milestone has a location. An anchor set on the milestone (the follow-up spec's E-1) is not used by Static Encounter. | Unit test. |
| FR-15 | Run's checks that do not depend on the tile stay as they are and still refuse with a 400: the trio's map, free field, one Arceus and event Arceus checks; Primo's free party slot. Primo's "Stand facing Primo" refusal is deleted: the bot walks there. | Unit tests. |
| FR-16 | **Trio.** Start makes two pathfinder calls on map 522: from the player's tile to the anchor, and from the anchor facing up to the circle. Either returning nothing is the existing 400, "No path from here to the circle. Stand on the stage in front of the circles." The event walks the first macro (nothing to walk when already there), turns to the anchor's facing, saves once, then replays the second on every attempt as today. | Unit test: two `Pathfind` calls per run; QA `hgss-static-anchor-walk`. |
| FR-17 | **Primo.** The event walks to the anchor with the navigator, the call `WalkToLineAsync` already makes for the walk out, and confirms the tile by position; ending anywhere else stops the hunt with the tile and the navigator's state, as that walk does. Then the turn, then the save. Start does not search for the path (the main spec's FR-35). | Unit test; QA `hgss-primo-anchor-walk`. |
| FR-18 | The turn: the navigator leaves the player facing the way its last step went (read on the stage: down). When the facing read is not the anchor's, one `H.<facing>.3`, confirmed by the facing read being the anchor's with the tile unchanged (0.20 s in the reading). A press that does not turn within its wait stops the hunt with what was read; it is pressed again only when the facing is still the old one and the tile is unchanged (AGENTS rule 16). | Unit test; QA. |
| FR-19 | The save: once per Run, on the anchor, as a gated step, not the `SaveGame` macro. Each press is confirmed by the byte the research doc's reading 3 names: the touch on Save by the start menu task's state reading 7; the first A ("Would you like to save the game?") by the save app's state leaving 4; the second A (the overwrite question, app state 7) by `saveCounter` going up by one; then nothing is pressed until `lastGoodSector` has flipped and the start menu's state is 3; one B, confirmed by the field being free. Then the flush. A file with no save yet has no overwrite question: the first A is then confirmed by the counter. Every wait has a stale-timeout naming what it read (the write took 8.4 to 17.1 s). The log line is `[Static] saved at the anchor map <m> (<x>, <y>), save <counter>` for both kinds. | Unit test over scripted reads; QA: exactly one such line per run; the SaveRAM differs from the pristine copy. |
| FR-20 | After the save both hunts go straight on from the anchor. Primo was in front of the tile on arrival, a minute later, after two idle minutes and after a reset, so the first cycle needs no reset of its own. | QA `hgss-primo-anchor-walk`. |
| FR-20a | **The save on a shiny.** Both hunts soft reset, so a shiny that is not saved is lost at the next reset or power-off. When the result is shiny the hunt saves before it records the catch and completes: the trio after backing out of the summary to the free field, Primo where the egg hatched. It is the same gated step as FR-19, from a free field, in place of the `SaveGame` macro these two shiny endings use today; the rest of each ending (the alert, the caught record, the flush, Complete) is unchanged. If the save's gates fail, the hunt parks in Waiting with the game left as it is and what was read, and never resets. | Unit test: the shiny path calls the save and a failed gate parks without a reset; QA `hgss-static-shiny`, `hgss-primo-egg-shiny`: the save counter is one higher and the SaveRAM holds the shiny. |
| FR-21 | A stop after the save leaves the bot idle with Run offered again (the Sinjoh spec's rule); Run again walks nowhere and saves again. | QA. |

### Docs and QA

| ID | Requirement |
|---|---|
| FR-22 | Guide pages `06-primo-egg.md` and `07-static-encounter.md` are rewritten for the one action: what each of the four needs, that the bot walks to the anchor and saves once at the start, and that Primo no longer needs a save on the tile. Their lines in `03-dashboard.md` follow. |
| FR-23 | `docs/specs/sinjoh-static.md` and `primo-egg-hunt.md` get a changelog line pointing here; the architecture overview's sentence on the registry is corrected. |

## Design

### Why the data file is the list

There are three lists of these encounters today: the registry's two entries, `StaticEncounter.json`'s names, and whatever milestones were typed. After this there is one, the data file, and the drop-down, the editor's locations and the anchor all read it. The two config files keep only what the hunt itself needs.

### Why the events stay two

The trio and Primo share the start (walk, turn, save), the soft reset and the shiny ending's shape, and nothing in between. The shared start is one static method with two callers; it is not given an interface (AGENTS rule 2).

### Why the save is its own gated step

AGENTS rule 16 asks for every press to be confirmed by the byte it changes. The `SaveGame` macro is three A and two B on timers; the readings show the game takes two A and one B, and that the write runs 8 to 17 s. The bytes are now known, so the save this feature adds is gated on them. The same step saves a shiny in these two hunts (FR-20a, owner 2026-11-30). The macro and the other hunts that use it are left as they are (AGENTS rule 14).

The first A is the one press whose byte sits in the save app's own block, reached through a pointer chain seen in one session (research, reading 3). The task that builds FR-19 confirms that chain on the emulator first; if it does not hold, that A is confirmed by the app state the next read shows and the plan says how the block is found.

### What the operator does now

| | Before | After |
|---|---|---|
| Trio | Stand on the stage with a path to the circle, press Run; the bot saves there | Stand anywhere on the stage, press Run; the bot walks to (16, 14), faces up, saves |
| Primo | Stand on (12, 12) facing Primo, save by hand, press Run | Stand anywhere the navigator can route from, with a free party slot, press Run; the bot walks in, faces Primo, saves |

## Plan steps

The owner, 2026-11-30: "Yes as part of a plan should be allowed." A Static Encounter can be a step of a plan, where the game allows it.

| ID | Requirement | Verified by |
|---|---|---|
| FR-24 | `Static Encounter` is a plan step action beside Wild Encounter and Wait. The Plan Editor's Do list gains it, with the fields Bot Control shows for it: Milestone and Static Encounter. | Unit test on `Plan.StepActions`; dashboard test. |
| FR-25 | Only an encounter that can be walked to can be a step. Each entry of the data file says whether it can; today that is Slugma only. The Mystri Stage has no walking connection to Johto and needs a party of one Arceus, so the three Sinjoh choices are listed greyed in the Plan Editor with the reason, and `PUT plans` refuses a step with one: `<choice> cannot be a plan step: the Mystri Stage cannot be walked to.` | Unit tests; dashboard test. |
| FR-26 | Plan Start refuses a Static Encounter step as its own Start would (FR-4, FR-15), with `Rule <n>: ` or `The default: ` in front, as the main spec's FR-31c. | Unit test; QA `hgss-plan-refusals`. |
| FR-27 | When the plan picks the step: the step is applied first (the card that follows the hunt shows its milestone, and an encounter on the walk is logged under it), then the walk to the anchor, the turn, the gated save, the cycle (FR-17 to FR-20). The save at the anchor is what keeps the levels and Pickup items the wild step before it earned: without it the egg hunt's first reset would undo them (the 2026-11-29 decision). | QA `hgss-plan-primo`. |
| FR-28 | The party is read again when the step begins. With no free slot the step parks in Waiting with the full-party sentence; nothing is saved. | Unit test. |
| FR-29 | The plan is asked once per cycle: after a not-shiny result's soft reset and Continue, with the player back on the anchor and the place check passed, on the clock read then, before Primo is talked to. If it picks another step, the Primo step ends there with nothing pressed. It is never asked between taking the egg and the reset: leaving then would carry the hatched Slugma and the spent egg flag into the next save. A time rule can therefore run late by up to one cycle, about 14 minutes. | Unit test: the hook is called only after a reset; QA `hgss-plan-primo`. |
| FR-30 | The clock read after a reset is the live one, which carries on through the reset (research, reading 6). | QA `hgss-plan-primo`. |
| FR-31 | A step left this way is not done; returning to it walks, turns and saves again, then hunts. A step whose shiny hatched is done: the game is saved (FR-20a) and the plan goes on with what the clock picks. | Unit test. |
| FR-32 | A Static Encounter step whose milestone is already complete on the game file is done from the start of the run and is never begun: the game gives this Pokémon once per save, and walking in would end at Primo's "already received". | Unit test. |
| FR-33 | "Plan ends: once every shiny hunt is done" counts a Static Encounter step as a shiny hunt. | Unit test. |

### How it fits the plan's run

`PlanEvent` today begins a step by building a wild leg and running the orchestrator. A Static Encounter step runs `HgssPrimoEggEvent` instead, handed the same kind of hook the wild hunt gets ("does the plan pick another step now?"), which the event calls at FR-29's point. That is one more branch where the step begins and one optional delegate on the event; no interface over the two kinds of step (AGENTS rule 2).

### What a plan with Primo looks like

By day hunt Route 32; at night hatch Slugma. At 20:00 the wild hunt ends at its next decision; the bot walks into the Violet City Center, faces Primo, saves, and cycles. At 4:00 the cycle in progress finishes, resets, and the bot walks back to Route 32. Nothing of the day's training is lost, because the night began with a save.

## QA

All on the feature tip, through the dashboard, recorded with the milestone card, the Admin window and the emulator in one video.

| Scenario | Flow | Passes when |
|---|---|---|
| `hgss-static-refusals`, `-dialga`, `-giratina`, `-shiny` | As today, started with `Static Encounter` | As today; the save line is FR-19's |
| `hgss-static-anchor-walk` | `qa-sinjoh` moved two tiles off (16, 14) by `runMacro`; Run Palkia; one attempt; cancel | the walk to the anchor is logged; one save line; the attempt reaches the circle; the reset lands on (16, 14) facing up |
| `hgss-primo-egg-refusals` | The full party save | the full-party sentence; no "Stand facing Primo" case |
| `hgss-primo-egg-password`, `-hatch`, `-shiny` | As today, started with `Static Encounter` and `Slugma (Primo's egg)` | As today, plus one save line |
| `hgss-primo-anchor-walk` | A new save standing in Violet City outside the Center with five Pokémon and the egg not received; Run; wait for the first egg; cancel | the navigator's walk through the door; on (12, 12); facing up; one save line; outcome 5 |
| `hgss-plan-primo` | A plan: Wild Encounter on Route 32 by default, Static Encounter (Slugma) at night; a fixed clock a few minutes before 20:00 and a save with a free slot and the egg not received. Run until the bot has left Route 32, saved at Primo and taken an egg; then a second run started inside the night rule a few minutes before 4:00 | the wild step ends at 20:00; the walk; one save line; the egg; in the second run the cycle's reset is followed by the plan's pick and the walk back to Route 32 with no egg in the party; the clock after the reset is past the boundary (FR-30) |
| `hgss-plan-refusals` | A plan step with Dialga through `PUT plans` | refused with FR-25's sentence |
| `hgss-static-milestone-seed` | Milestone Editor: New from game data, each of the four; save one; pick it in Bot Control | one row at 1; the Anchor line of FR-12; the drop-down fills (FR-13); a mismatch is refused (FR-4) |

New save needed: `hgss.qa-primo-outside`, made on HeartGold from `hgss.qa-route32` in one emulator session (walk to Violet City, stand on the Primo line's east end, save). Amended 2026-12-01 (#705, answer 1): the spec first said from the SoulSilver `hgss.qa-primo`, but the SoulSilver saves are not on the QA PC and SoulSilver's save addresses are unread (E2).

## Suggested task split

| Task | Scope | Depends on |
|---|---|---|
| D1 | The data: `Modality.Static`, the file, `MilestoneFile.Load`, the id, the name, every `Modality` switch the research doc lists, the seed amount (FR-5 to FR-11) | none |
| D2 | The action: the one registry entry, the choices from the data, the dispatch, the refusals; the two config files trimmed (FR-1 to FR-4, FR-14, FR-15) | D1 |
| D3 | The start and the shiny save: walk, turn and the gated save for both events, at the anchor and on a shiny (FR-20a), with the save's address members and the state reader spec's rows (FR-16 to FR-21) | D2 |
| D4 | The dashboard: the launch form's lists and fill, the editor's group and Anchor line (FR-12, FR-13) | D1 |
| D4b | Plan steps: `Plan.StepActions`, the refusals, the step's begin and the hook in `PlanEvent` and the Primo event, the Plan Editor's Do list (FR-24 to FR-33) | D3, D4 |
| D5 | QA scenarios, the new save, `qa-automation.md` | D3, D4, D4b |
| D6 | Guide and close-out docs (FR-22, FR-23) | D3 |

D2 and D3 both edit `BotService.cs` and the two events; they run one after the other.

## As built

On `feature/static-encounters` at c6720d5. Each requirement and where it is.

| ID | Built as |
|---|---|
| FR-1 | `EventRegistry.All`'s `Static Encounter` entry (`PhaseName`, `StaticEncounter`; `HasStaticEncounter`; `OwnsEmulators: false`). `HGSS Static Encounter`, `HGSS Primo Egg` and `StartPrimoEggAsync`'s registration are deleted; `StartPrimoEggAsync` is now the private egg branch. `HGSS Togepi Egg` is unchanged. |
| FR-2 | `BotService.GetBotActionsAsync` fills `Choices["StaticEncounter"]` from `BotService.StaticLocations(profile)`, the profile's static locations in the data file's order. |
| FR-3 | `BotService.StartStaticEncounterAsync` dispatches on `StaticLocation.Kind`: `StaticKind.Egg` goes to `StartPrimoEggAsync` (`HgssPrimoEggEvent`), `StaticKind.Gift` to `HgssStaticEncounterEvent`. No interface or base class. |
| FR-4 | `BotService.StaticLocationFor` (an unknown choice: `'<choice>' is not a static encounter. Choose one of: ...`), `BotService.StaticChoiceRefusal` (`<milestone> is at <location>, not <choice>.`), and the `(Modality.Static, _)` arm of `BotService.EncounterTypeRefusal` (`<location> is hunted with Static Encounter.`), which `BuildWildLegAsync` reaches for a Wild Encounter Start and a plan's Wild Encounter step. |
| FR-5 | `ShinyBotHunter/Data/HGSS/static-encounters.json`, read by `MilestoneFile.Load` and appended after the generated entries of every version, when the folder has the file. |
| FR-6 | `Modality.Static`; `Milestone.Static` (the entry); `Milestone.Id` gives `<map>-static-<species>`; one `Slot(0, species, 1, 1, 100, None)`. |
| FR-7 | The record `StaticLocation(Name, Choice, Kind, Species, Anchor, Facing, Walkable)` in `Milestone.cs`. |
| FR-8 | `StaticLocation.Name` is the milestone's `Name`; the Milestone Editor's `byModality` gives the group `Static`, after Headbutt and before the sound sections. |
| FR-9 | `PhaseInfoService.Seed`: a static location's one species at 1 under `GoalPreset.LivingDex`, else 0. |
| FR-10 | The attach and detach routes, unchanged; a static location id is a location like any other. |
| FR-11 | `MilestoneRows.Shares` returns null for `Modality.Static`. |
| FR-12 | `PhaseEditorTab.staticAnchorLine` and the static Anchor section in `PhaseEditorTab`, with its hint; the Set anchor route refuses a static milestone in `BotService.AnchorRefusal` (`<name> is at a static location; its anchor is the game data's.`). |
| FR-13 | `ActionParamFields.offeredMilestones` and `launchFill`; `PickerMilestone.Choice` from `MilestonePicker`; the line under the drop-down, `PhaseEditorTab.staticEncounterLine`, in `EmulatorCard`, from the locations `BotControlTab` reads once per game. |
| FR-14 | `MilestoneAnchor.For` (`Goal.cs`) returns the data's anchor and facing at a static location; both events take the `StaticLocation`'s anchor. |
| FR-15 | `BotService.StaticEncounterRefusalAsync` (now keyed on the location's map) and `EnsurePartyHasRoomForEggAsync`; `HgssPrimoEggEvent.StandFacingPrimo` and the Primo place check at Start are deleted. |
| FR-16 | `BotService.StaticWalks` (the two searches) and `HgssStaticEncounterEvent.WalkToAnchorAsync` (the first walk, polled by tile with a 5 s stale). |
| FR-17 | `HgssPrimoEggEvent.ExecuteWithResultAsync` walks with `NavigateAsync` (the navigator's `ReturnToStart`); `HgssStaticStart.RunAsync` checks the tile for both kinds. |
| FR-18 | `HgssStaticStart.TurnAsync`: at most three presses of `H.<facing>.3` (`TurnPresses`), each confirmed within 1 s (`TurnConfirm`). |
| FR-19 | `HgssStaticStart.SaveAsync`, with the save members of `HgssPointerService` (`StartMenuSaving`, `SaveCounterOffset`, `LastGoodSectorOffset`, `SaveAppTaskRoot`, `SaveAppTaskOffset`, `SaveAppTaskFunctionOffset`, `SaveAppTaskFunction`, `SaveAppDataOffset`, `SaveAppStateOffset`, `SaveAppAskSave`, `SaveAppAskOverwrite`) and the state reader spec's R42 and R44 to R46. Stale 10 s, the write's 30 s. |
| FR-20 | `HgssPrimoEggEvent` goes from the save to `GetEggAsync` with no reset. |
| FR-20a | `HgssStaticEncounterEvent.SaveShinyAsync` and `HgssPrimoEggEvent.SaveShinyAsync` call `HgssStaticStart.SaveAsync` uncancellably; the unsaved shiny is kept in `GameState.TargetPokemon`, and a set one sends Resume straight to the save. |
| FR-21 | The trio's `Stop` swaps `EventState.None`; Primo's start throws, which also leaves the bot idle with Run offered. |
| FR-22, FR-23 | The guide pages, `03-dashboard.md`, the two older specs' changelogs and the architecture overview (#706). |
| FR-24 | `Plan.StepActions`; the Plan Editor's Do list from `GET plans/steps`. |
| FR-25 | `StaticLocation.Walkable`; `PhaseMetadataController.StepError`; the Plan Editor's `stepSchemas` and `ActionParamFields.listedChoices` (greyed, `<choice> - cannot be walked to`); `editorMilestones` leaves out milestones at an unwalkable location. |
| FR-26 | `BotService.StaticStepAsync`, through `RefusedAsStepAsync`. |
| FR-27 | `BotService.StartPlanAsync` gives a static step a walk leg (`ShinyTarget`, the step's milestone) and the location's anchor; `PlanEvent.WalkThen` runs that orchestrator, ended by a hook at its first decision, then the Primo event. |
| FR-28 | `HgssPrimoEggEvent.ParkOnFullParty`, with `BotService.PartyFull`'s sentence. |
| FR-29 | `HgssPrimoEggEvent.PlanLeavesAsync`, called only after `SoftResetAsync`; `PlanEvent.EndsAt`. |
| FR-30 | `PlanLeavesAsync` reads `ReadClockAndRepelAsync` live. |
| FR-31 | `PlanEvent`'s `switching` keeps a left step out of `done`; a shiny step is added to it. |
| FR-32 | `StaticStepAsync` reports the milestone complete; `StartPlanAsync` hands it to `PlanEvent` as done at Start and logs `[Plan] <plan>: <label>, <milestone>, is complete on <file>; it is never begun`. |
| FR-33 | The walk leg's `ShinyTarget` counts the step in `PlanEvent`'s ending check. |

## What diverged

Each item with the decision that made it.

- **Not built from the mock: the mismatch preview and the Bot Control card's footnote** (#703, the approval comment, 1b and 1c). Bot Control has no client-side refusal preview and no footnote line; the server's FR-4 refusal shows on the card. Built beyond FR-12 and FR-13, as the mock draws them: the line under the Static Encounter drop-down (#703, 1a), the hint under the editor's Pokémon table at a static location (1c), and the static Anchor section on a new milestone before its first Save (2).
- **The task split.** D3 became D3a (#702, the gated steps, #711) and D3b (#708, the wiring, #717); D4b became D4b-1 (#704, the backend, #720) and D4b-2 (#714, the Plan Editor, #715); D5 became D5a (#705), D5b (#718) and D5c (#719). Each split was for the size tripwire, with disjoint file lists.
- **FR-16's two pathfinder calls hold only off the anchor.** On (16, 14) the walk to the anchor is the empty macro and no search is made for it (`BotService.StaticWalks`): the pathfinder has no macro for a walk of no steps.
- **The first A has no fallback** (Design, "Why the save is its own gated step"). Its gate is the save app's state through the chain seen once; a chain that does not resolve, or another task function, ends in the stale stop with no A pressed (#702, out of scope; AGENTS rule 16). E1 and E2 confirm the chain.
- **"How it fits the plan's run" is now the walk, then the egg** (`PlanEvent.WalkThen`, #704 amendment and answer 2). The step does not start `HgssPrimoEggEvent` straight away: a fresh `OrchestratorEvent` walks to the anchor as a wild step's Init does, with a hook that ends it at its first decision, then the egg event runs; its own navigator walk then finds the player on the tile and presses nothing.
- **FR-27's encounter on the walk is logged under the step**, through that wild walk: a battle on the way is fled and logged under the step's milestone, and a shiny or a trainer parks the plan with Resume carrying on the walk (#704 amendment). No path parks it too, but Resume does not walk on: the walk's hook ends it at once, and the Primo event's own navigator walk runs, where a battle or no path throws and ends the whole plan (`OrchestratorEvent.AnchorWalkGoesOn`; #720's review, item (c)). The first plan would have stopped on any battle.
- **FR-28's party read happens on arrival**, inside the Primo event, before the save, not when the step begins (#704 amendment, question 2).
- **Resume after a failed shiny save redoes only the save** (#702, answer 3; #708, answer 2): the event keeps the shiny in `GameState.TargetPokemon`, and Resume saves from the free field, then records and completes. FR-20a did not say what Resume does. No caught record is made until the save has succeeded (#702, answer 4).
- **The trio's failed closing B stays an idle stop** (#708, answer 3): only the save's gates park; a B that does not close the summary, the party list or the menu stops with Run offered, and the operator saves by hand.
- **Primo's start stops by throwing** (#702, answer 5): it shows as `[BotService] Event '...' crashed` with the sentence, where the trio logs `[Static] stopped:`. Both leave the bot idle with Run offered (FR-21).
- **SoulSilver addresses are unread and one shared table is used** (#702, answer 2): every save value is HeartGold's, commented "HeartGold read; SoulSilver unread (E2)". E2 decides whether HGSS needs a per-game part.
- **FR-4 also refuses a milestone at a wild location** in Static Encounter, with the same sentence (#701, answer 2). The trio's log lines, stop sentences and event name use the location's name (`Sinjoh Ruins - Dialga`), not the choice (#701, answer 4).
- **FR-25's sentence carries the step's label**, `Rule <n>: ` or `The default: `, as every `PUT plans` refusal does (#704, question 4, accepted).
- **FR-32**: a complete step skips the free-slot check, and a step naming no saved milestone counts as complete (#704, question 3, accepted).
- **FR-2's order** is also the locations route's for the static entries, so the Milestone Editor's Static group and the Plan Editor read Dialga, Palkia, Giratina, Slugma (#704, answer 5). D1 had sorted them by name.
- **The Plan Editor leaves out milestones at the Sinjoh Ruins** from every step's Milestone list (`editorMilestones`), and its hint shows while any step is Static Encounter, worded for Primo (#704, question 7).
- **A Chained Encounter leg at a static location is not refused by the server**; the dashboard does not offer one (#700, out of scope: FR-4 names only Wild Encounter).
- **`hgss.qa-primo-outside` is made on HeartGold from `hgss.qa-route32`**, not from the SoulSilver `hgss.qa-primo` (#705, answer 1; the QA section's line is amended). **The Primo scenarios move to HeartGold**: `hgss-primo-egg-refusals` to the HeartGold full-party save, `-password` and `-hatch` to HeartGold copies of `qa-primo-outside`; `-shiny` moves too unless it depends on its SoulSilver save's trainer ID or seed, and then stays, blocked on the owner's SoulSilver saves and E2 (#705, answers 2 and 3; D5b, #718).
- **FR-21 has no QA scenario**; the unit tests cover it (#705, answer 4). `hgss-plan-primo` is two variants, `evening` and `dawn`, each one launch with one clock (#705, answer 5).
- **Primo's start refuses a game that has already had the egg** (#723, raised from #722's review; not in the approved spec). A Slugma or a Slugma egg in the party, the operator's own included, is taken as received: Run is refused with a 400 before the full-party check, a plan is refused at Start with the step's label (a party it cannot read included, since a wild step's shiny save comes before the event's read), and the event checks again before the walk, where Run stops and a plan's step parks in Waiting; nothing is saved, and a failed party read there stops the hunt. The shiny save and its Resume do not pass through the check, and the trio is unchanged. The game's flag is not read yet (E13), so one hole stays open: an egg or Slugma taken since the last in-game save and then put in the PC (or released) before Run. After E13 the flag replaces the party check (#723, answers 1 and 2).

## Emulator work owed

The end-of-feature QA of 2026-12-01 ([Evidence](#evidence)) ran the whole of both hunts on English HeartGold, so the readings below that a passing scenario depends on held there: the save chain and its states (E1, E4, E5, E6), the walks and the turn (E7 to E9, Primo's walk in from Violet City), and the plan's walk, clock read and walk back (E10 to E12). E2, E3 and E13 (HeartGold) are read below. Still owed, on no run yet: E13 on SoulSilver and on a save that has already had the egg, a battle on the plan's walk to Primo (FR-27's logging), and the review items from #720, which no scenario checks. The list is kept as written. A reading that differs sends its task back to planning.

From the #702 plan (https://github.com/ppicinic/ShinyBotHunter/issues/702#issuecomment-7302337580):

- E1: the save app chain on English HeartGold in a new session: after the Save touch, `[[0x021D1124] + 0x08]` is a task with function `0x0225D701`, its state 4 at "Would you like to save the game?", 7 at the overwrite question; the state's width; on map 522 at (16, 14), on map 158 at (12, 12), after a reset, after the trio's three B and after a hatch. From #711's review: also that `lastGoodSector` flips on a file's first save (with E3).
- E2: SoulSilver English: the start menu task, its states 6, 7 and 3, E1's chain and function, the save counter and `lastGoodSector`, the Save touch and the closing B. SoulSilver decides whether HGSS needs a per-game address part.
- E3: a file with no save yet: the first A raises the counter with no overwrite question.
- E4: the snapshot through the save reads `FieldTask` with the start menu task and states 6, 7, ..., 3.
- E5: the whole save on the stage at (16, 14), and the first save after loading within 30 s.
- E6: the shiny paths: right after the trio's three B and right after a hatch the snapshot reads `FieldFree` and the touch reaches state 7.

From the #708 plan (https://github.com/ppicinic/ShinyBotHunter/issues/708#issuecomment-7302752777):

- E7: the trio's walk to the anchor from (14, 13) facing left on map 522 reads (16, 14) only at the macro's end, and the facing then.
- E8: Primo's navigator walk in from inside map 158 ends on (12, 12), and the turn faces up.
- E9: the circle macro, searched from (16, 14) facing up and walked right after the save's B, reaches the circle's script.

From the #704 plan and its amendment:

- E10: the walk into the Center is the orchestrator's `ReturnToStart` from the Route 32 anchor right after a fled battle, ending on (12, 12) with the field free; a battle met on it is fled and logged; the Primo event's navigator call from (12, 12) then presses nothing.
- E11: the live clock read on map 158 right after the reset and Continue gives the post-reset time under QA's fixed-clock config.
- E12: the wild step's Init walk from (12, 12) inside the Center to its Route 32 anchor, right after a reset.

From #717's review:

- Whether the tile reads the anchor at the start or the end of the walk's last step (a turn pressed mid-step would show as `TurnAsync`'s "moved the player" stop).
- Whether a walk across the stage to (16, 14) steps onto another circle and starts its script.
- Primo's walk in from outside Violet City.
- A parked shiny followed by Resume cannot be forced on the emulator; it is covered by unit tests only.

From #720's review (https://github.com/ppicinic/ShinyBotHunter/pull/720#pullrequestreview-6126828936):

- (a) The plan walk's first decision inside the Center reads the party and the clock and records live rates: the card does not change.
- (b) The Primo event's navigator call from (12, 12) logs "already at start", presses nothing, and the turn then faces Primo.
- (c) Resume after a walk with no path goes to the event's own walk, where a battle stops the plan.
- (d) A shiny met on the walk is saved by the wild step's existing ungated `SaveGame` macro.
- (e) Resume after depositing from a full party.
- (f) The first night cycle always runs in full before the plan is first asked.

From #723:

- E13 (#723): Primo's flag on English HeartGold and English SoulSilver.
  - (a) The save section table entry 4 (`SAVE_FLAGS`) at `[[0x021D4158] + 0x0C] + 0x23014 + 0x40` reads id 4, size 0x450, offset 0xDE4.
  - (b) The byte at `[[0x021D4158] + 0x0C] + 0x10FF`, bit 3 (mask 0x08):
    - clear on map 158 at (12, 12) before Primo is spoken to, on a save that has not had the egg;
    - set once message 18 prints and the egg is in the party;
    - still set after the hatch;
    - clear again after the soft reset and Continue to the anchor save;
    - set from the first field read on a save that has already had the egg.
  - (c) No other bit of that byte changes across the conversation.

### Readings of 2026-12-01

Taken by the orchestrator with throwaway scenarios (not committed) at `320925e`. For E2 and E3 the scenario sent the save's own macros (`S.125.75.3`, `W.5;H.A.6`, `W.5;H.B.6`) and read the chains `HgssStaticStart.ReadSaveAsync` reads every 40 ms; the bot's own save step was not what pressed.

- **E2, SoulSilver English rev 0** (`hgss.qa-ss-route30`, Route 30; run `20261202-020234-hgss-route33-dashboard`): every value is HeartGold's. After the Save touch the start menu task is `0x0203BEF1` with state 6, then 7; the save app's function is `0x0225D701`, state 2, then 4 at "Would you like to save the game?"; after the first A 5, 2, 6, then 7 at the overwrite question; after the second A the counter went 33 to 34 within 1.1 s; the last good sector went 1 to 0 after 7.5 s of write; the start menu read 3 and B left the field free. HGSS needs no per-game address part for the save.
- **E3, a file with no save** (HeartGold, a new game saved in the player's house once Mom has given the menu; run `20261202-020353-hgss-route33-dashboard`): the save app reads 4 at the question; the first A takes it to 10, never 7, and the counter went 0 to 1 3.6 s after that A; the last good sector went 0 to 1 after 16.5 s of write (it does flip on a file's first save); the start menu read 3 and B left the field free. Before Mom's talk the menu has no Save and the touch does nothing.
- **E13, English HeartGold** (`hgss.qa-primo-outside`, one full cycle of `hgss-primo-egg-hatch` with the byte polled each second; run `20261202-014513-hgss-route33-dashboard`): (a) the table entry reads id 4, size 0x450, offset 0xDE4. (b) the byte at `+ 0x10FF` read 0x00 from Violet City to Primo's tile, 0x08 from the egg (logged within a second of `outcome 5`), 0x08 through the walk and the hatch, and 0x00 after the soft reset and Continue. (c) no other bit changed. Not read: a save that has already had the egg, and SoulSilver.

## Evidence

PRs into `feature/static-encounters`: #707 (D1), #710 (D2), #711 (D3a), #717 (D3b), #709 (D4), #720 (D4b-1), #715 (D4b-2), and this one (D6). The QA scenarios are D5a to D5c (#705, #718, #719). The end-of-feature QA fills this table: one run of each on the feature tip, recorded with the milestone card, the Admin window and the emulator in one video. Run on 2026-12-01 at `c9130c9`, HeartGold, under `ShinyBotHunter.Qa/dashboard/qa-runs/` (not committed).

| Scenario | Save | Run folder | Result |
|---|---|---|---|
| `hgss-static-refusals` | `hgss.qa-sinjoh` `20261201-222537-hgss-route33-dashboard` | Pass |
| `hgss-static-dialga` | `hgss.qa-sinjoh` `20261201-220230-hgss-route33-dashboard` | Pass |
| `hgss-static-giratina` | `hgss.qa-sinjoh` `20261201-221132-hgss-route33-dashboard` | Pass |
| `hgss-static-shiny` | `hgss.qa-sinjoh` `20261201-222051-hgss-route33-dashboard` | Pass |
| `hgss-static-anchor-walk` | `hgss.qa-sinjoh` `20261201-221555-hgss-route33-dashboard` | Pass |
| `hgss-static-milestone-seed` | `hgss.qa-sinjoh` `20261201-222641-hgss-route33-dashboard` | Pass |
| `hgss-milestone-refusals` | as today `20261202-005411-hgss-route33-dashboard` | Pass |
| `hgss-primo-egg-refusals` | the HeartGold full-party save `20261201-222916-hgss-route33-dashboard` | Pass |
| `hgss-primo-egg-password` | a HeartGold copy of `hgss.qa-primo-outside` `20261201-223800-hgss-route33-dashboard` | Pass |
| `hgss-primo-egg-hatch` | a HeartGold copy of `hgss.qa-primo-outside` `20261202-001434-hgss-route33-dashboard` | Pass on the second run; the first failed only on the scenario's own `psql` path |
| `hgss-primo-egg-shiny` | per D5b (#718) `20261201-235850-hgss-route33-dashboard` | Pass on the second run; the first failed only on the scenario's own `psql` path |
| `hgss-primo-anchor-walk` | `hgss.qa-primo-outside` `20261201-223537-hgss-route33-dashboard` | Pass |
| `hgss-plan-refusals` | the HeartGold full-party save `20261202-005520-hgss-route33-dashboard` | Pass |
| `hgss-plan-editor-tab` | as today `20261202-005502-hgss-route33-dashboard` | Pass |
| `hgss-plan-primo` (`evening`) | `hgss.qa-route32` `20261201-225531-hgss-route33-dashboard` | Pass; no battle on the walk, so FR-27's logging was not seen |
| `hgss-plan-primo` (`dawn`) | `hgss.qa-route32` `20261201-234047-hgss-route33-dashboard` | Pass; no battle on the walk, so FR-27's logging was not seen |

## Not proved by the spike

1. The pointer chain to the save app's block, seen in one session on English HeartGold (FR-19's first A).
2. SoulSilver: the readings are HeartGold only, and Primo's QA saves are SoulSilver.
3. A file with no save yet was not run.
4. The two hunts were not run from a walked-in start; the walk, the turn, the save and the reset were each read by themselves.

## Decided

From the owner, 2026-11-30:

- A Static Encounter is allowed as part of a plan ("Yes as part of a plan should be allowed.").
- Existing hand-typed milestones for the four are attached to their locations by hand (FR-10); no suggested mapping.
- The start saves at the anchor and a shiny is saved when found.
- The defaults below "all look fine".

## Defaults, confirmed by the owner 2026-11-30

1. The action is named `Static Encounter` (no "HGSS"); the Slugma choice reads `Slugma (Primo's egg)`.
2. The location names: `Sinjoh Ruins - Dialga`, `- Palkia`, `- Giratina`, `Violet City - Primo's Slugma Egg`.
3. The trio's anchor is (16, 14) facing up, the tile of the owner's save.
4. A static milestone seeds at 1 under living dex, 0 under the other presets.
5. No share on a static milestone's card.
6. The data's anchor always wins for Static Encounter; one set on the milestone is not used and the editor offers none.
7. The old action names are removed, not kept as aliases. Nothing stored refers to them: a plan's steps can only be Wild Encounter or Wait.

## Open questions

None.

## Changelog

- 2026-11-30: drafted from the spike.
- 2026-11-30: the owner's answers: plan steps are in (FR-24 to FR-33, task D4b, `hgss-plan-primo`), with the clock read across a reset on the emulator; attach by hand; the defaults confirmed; open questions closed.
- 2026-11-30: the owner: save at the anchor at the start and save on a shiny. FR-20a added; the shiny endings of the two hunts use the gated save.
- 2026-11-30: after the emulator readings (owner: "you can open and spike with the emulator to resolve the not proved"): the save is a gated step (FR-19); Primo's reset before the first egg is dropped, since he stays on his tile (FR-20); the turn is confirmed needed and read (FR-18); "Not proved" rewritten.
- 2026-11-30: approved by the owner.
- 2026-12-01: E2, E3 and E13 (HeartGold) read; "Readings of 2026-12-01" added.
- 2026-12-01: the end-of-feature QA ran on HeartGold and passed; the Evidence table filled, Status and "Emulator work owed" updated. 
- 2026-12-01: implemented on `feature/static-encounters` (D1 to D4b-2); not yet run on an emulator. Status updated; "As built", "What diverged", "Emulator work owed" and "Evidence" added (#706).
- 2026-12-01: QA, `hgss.qa-primo-outside` is made on HeartGold from `hgss.qa-route32`, not from `hgss.qa-primo` (#705, answer 1).
- 2026-12-12 (#952 part B): the wild hunts' save after a catch is the gated save too (`HgssProfile`'s `SaveGame` calls `HgssStaticStart.SaveAsync`), so (d) under #720's review no longer holds: a shiny met on a plan's walk and caught is saved with the gated save. The save's values were read on SoulSilver as well (research doc, readings 3a and 3b).
