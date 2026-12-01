# Spec: static encounters as one action, with game data and anchors

Status: Approved by the owner, 2026-11-30 (the doc, not the coding). No code yet.
Last updated: 2026-11-30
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

New save needed: `hgss.qa-primo-outside`, made from `hgss.qa-primo` in one emulator session (walk out, save).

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
