# Agent Readiness, Phase 7: Old Hunts, Open Bugs and Large Files

Status: Implemented, on `main` (epic #1228). Go-ahead from the owner 2026-12-20
Last updated: 2027-01-01
Related: [Agent readiness plan](../plans/2026-12-agent-readiness.md), [Checked presses](agent-readiness-3b-presses.md), [Game session spec](game-session.md) (the "stable macro" list), [Press readings](../research/press-readings.md)

## Summary

Phase 3b left 25 macros with no check after them, on the "stable macro" list, and about 40 fixed delays beside them, in four files. The owner, 2026-12-20: "The macros should all get checked." This phase gives each one a check, or the checked operation another hunt already has, so the list ends empty. The owner added the open bugs that can lose or not announce a shiny, the lint warnings, and the three largest files that were in no earlier phase. It ends with a full regression.

## Items

| # | Item | Where | Today |
|---|---|---|---|
| 1 | HGSS new save | `Games/Hgss/HgssCreateSaveEvent.cs` | A fixed 10 s after launch, the whole `CreateNewSave` macro with no check, then the save is flushed and the emulator closed whether or not the game saved |
| 2 | Older HGSS starter hunt | `Games/Hgss/ShinyStarterEvent.cs`, `MultiShinyHunterEvent.cs` | 5 unchecked macros (select, soft reset, Left, Right, save) and 19 fixed delays of 2 s to 2 min |
| 3 | Togepi egg | `Games/Hgss/HgssTogepiEggEvent.cs` | 7 unchecked macros (walk, face, save twice, receive egg, soft reset, continue) and 8 fixed delays |
| 4 | Wishmaker Jirachi | `Games/Rs/WishmakerJirachiEvent.cs` | 12 unchecked macros (continue, start menu, text boxes, save, cursor moves) and 13 fixed delays |
| 5 | Close the list | `Games/GameStateWait.cs`, `BannedSymbols.txt`, `Scripts/warning-baseline.json`, `game-session.md` | `RunStableMacroAsync` deleted and the "stable macro" list removed; R2 falls from 33 to 8 (4 forwarding, 3 "repeat until", `W.60`) |

Added by the owner on 2026-12-20:

| # | Item | Where | Today | Target |
|---|---|---|---|---|
| 6 | Bugs in the older HGSS starter hunt, fixed with its rewrite (item 2). The plan session's reading of "Lets fix"; the owner may strike it | #916, #836, #893, #876 | No Discord alert on a find; a failed save carried on as saved; emulators left open on a fault | Each closed, with a test |
| 7 | Dashboard and QA lint warnings | `PokemonDashboard/`, `ShinyBotHunter.Qa/dashboard` | 63 dashboard and 26 QA warnings, held by the ratchet | 0, and each rule becomes an error |
| 8 | Broad catches | 16 `catch (Exception)` in 10 files, held at 16 | The count | Each one that can name its exceptions does. The ones that keep a loop or a dispose alive by design (rule 10) stay, as a named list. Confirmed by the owner 2026-12-20 ("Include it") |
| 9 | Discord alerts (owner, 2026-12-20: "Lets fix the open bugs too") | #1035, #1036, #25 (and #916, #836 in item 6) | One failed send silently ends every later alert; a parked shiny on the static, Primo and crash-park paths, and the starter hunts, send none | A failed send is logged and the next alert still goes; every path that parks on a shiny alerts ([alert parity](../decisions/global.md)) |
| 10 | Starter hunt records | #1034, #1019 | A throw in the queue loop removes a slot with a parked shiny and closes its emulator with no alert; two writers replace the milestone document whole, so a pending shiny or a completed starter can be dropped | A parked shiny survives a fault in the queue and is alerted; one writer, or field updates, so neither write can drop the other's |
| 11 | Wishmaker's shiny record | #697 | The catch is recorded under the `-WISHMKR` file name, so the milestone never completes and the card count drops to 0 | Recorded under the hunt's game file; the milestone completes |
| 12 | Split the Milestone Editor file (owner, 2026-12-20) | `PokemonDashboard/src/renderer/src/components/admin/MilestoneEditorTab.tsx`, 1,094 lines | One file holds the tab, its forms and its rules for what may be saved | The tab, one file per form section, and the save rules as plain functions with unit tests. No new library. #182 (Save writes an empty Pokémon row and the backend then refuses to start) is fixed in those rules |
| 13 | Split the pathfinder | `Pathfinding/PathfindingService.cs`, 1,192 lines, eight types | See "The pathfinder" below | `PathfindingService` keeps its five members that callers use and is under about 150 lines; no file over about 350 |
| 14 | Split the HGSS navigator | `Games/Hgss/HgssNavigatorEvent.cs`, 887 lines | See "The HGSS navigator" below | The event is under about 350 lines; the helpers other hunts call live under their own name |

Not in this phase: `GameState`'s 32 members stay, as decided in Phase 3 (owner, 2026-12-20: "we decided the 32 wasnt worth it nvm").

## The pathfinder (item 13)

`PathfindingService.cs` does three jobs behind five members that callers use (`Pathfind`, `FindNodePath`, `FindClosestPokemonCenter`, `ASearch`, and `GetAdjacentPortalTarget`, which the HGSS navigator calls). The split keeps those five and moves each job to its own file. No behaviour changes: every macro string it writes must come out byte for byte the same.

1. **Tests first.** `PathfindingTests` gains fixed routes over the real generated maps, with the macro string each gives today written into the test: a plain walk, a warp through a door, an exit that overshoots, a boulder pushed with Strength, a Whirlpool, a route with tile penalties, and a route across maps to a Pokémon Center. These are the guard for every step after.
2. **The small types move out**, one file each or one file together: `MapPoint`, `PlayerState`, `BoulderState`, `MoveAction`, `CapabilityType`, `Capability`, `NodePoint`. Moves only.
3. **The search between maps** (`FindNodePath`, `Djitriska`, `BuildBeginningNode`, `BuildEndingNode`, the graph neighbours) becomes one class.
4. **The search on one map** (`ASearch`, the tile neighbours, penalties, boulder states) becomes one class.
5. **The macro writer** (`CreateMacro`, 260 lines, and `FormatMove`) becomes one class. Then, as its own PR, its repeated block (end the straight run, turn, press the HM's keys), copied once per field move, becomes one helper that takes the keys. Step 1's strings guard it.
6. `PathfindingService` is left as the front that calls the three.

Not done: no interface for any of the three (one implementation each, rule 2). No merge with `RouteSearch`, the RS search, which is separate by design. Misspelled names (`Djitriska`, `GetNeighoringPoints`) are corrected only in the lines a step moves.

## The HGSS navigator (item 14)

`HgssNavigatorEvent.cs` holds the navigation loop and four other things. Each moves out under its own name, in `Games/Hgss/`, as moves with no behaviour change; `HgssNavigatorEventTests` (1,167 lines) changes only the type names it calls.

1. **Field-script presses**: `PressThroughScriptAsync`, `IsSign`, `CloseSignAsync`, `WaitForFieldFreeOrSignAsync`, `IsTrainerChallenge`, `IsRepelMessage`, `CloseRepelMessageAsync`. Headbutt, Primo, the static hunt and the profile call these through the navigator's name today (ten call sites). They are not navigation.
2. **The poison watch**: `PartySnapshot`, `PoisonEvent`, the validated party reads, `FindPoisonEvent`, `WaitForPoisonEventAsync`, `ClearPoisonScriptAsync`, about 170 lines.
3. **Walking one segment**: `ExecuteSegmentMacroAsync`, `WaitForSegmentEndAsync`, `WaitForSegmentSettledAsync`, `WaitForStallAsync`, `WaitForWarpAsync`, with the `SegmentOutcome` they return.
4. **The Pokémon Center**: `GoToPokemonCenterAsync`, `BuildHealTileNode`, `HealAtPokemonCenterAsync`.
5. Last, `ExecuteNavigationAsync` (154 lines, one loop) is cut into its three steps: plan the next segment, walk it, act on the outcome. This is the one step that edits logic and not only where it lives, so it is its own PR.

Each helper stays a static class or a small class taking the session, as the code is today; none gets an interface. `RsNavigatorEvent` (468 lines) is left.

QA for 13 and 14 at the tip: the navigation scenarios (`hgss-nav-heal-return`, the `hgss-*-walk` set, `hgss-plan-night`, `hgss-milestone-anchor`) and one static hunt, since it uses both.

## Dashboard tests

The owner, 2026-12-20: "I wonder if more unit tests are needed for the UI but integration tests we run in qa are probably better." Kept as the rule: the QA scenarios are the dashboard's tests. Unit tests are added only for plain functions with rules in them, as `actionSchema.test.ts` and `theme.test.ts` are, and item 12's save rules. No component test library.

## Conditions

- Rule 16 as it stands: each check is the memory value the macro changes, read on the emulator and written in the research doc first. No macro is split.
- Where a checked operation already exists it is used, not written again: the HGSS save sequence in `HgssStaticStart`, the HGSS intro wait in `HgssSession`, the RS start menu and save in `RsStartMenuService`, the RS continue and soft reset checks in `RsStarterHuntSteps`. `RsStartMenuService`'s START check was on bytes that survive a closed menu; #1248 moves it to the start-menu input-task check from `rs-pickup.md` before Wishmaker reuses it.
- A failed check after a Pokémon may exist never soft resets or closes the emulator by itself (Phase 3b, ruling 5).
- Readings and the tip pass need the owner's word for emulators. Only QA copies are used.

## QA

A full regression runs at the end of the phase, on the feature tip, every scenario, the Discord-click and foreground-hotkey ones deferred from the earlier phases included. For each bug it finds, the orchestrator creates a task and fixes it in this phase, through the usual loop, and the failed scenarios run again; the phase is not complete while one is open (owner, 2026-12-20).

The Togepi egg and Wishmaker have scenarios (`hgss-togepi-egg-hatch`, `rs-jirachi-*`). The older HGSS starter hunt and the new save had none; #1280 added `hgss-starter-fault` and `hgss-starter-shiny`, whose stage 0 makes the new saves.

### Results (2026-12-21 to 2026-12-23)

Every scenario has passed on this branch. Most passes are on earlier tips than the last one: a fix reran the scenarios it touched, not the whole set. The last two, `rs-jirachi-shiny` and `rs-jirachi-soak`, passed on `dae56ab6`.

#1314 (`bae69ad0`) changed how every store queue ends on a clean stop. These passed on it or later: `hgss-wild-catch-resume` (all three), `hgss-starter-fault`, `hgss-starter-shiny`, `hgss-headbutt`, `rs-jirachi-setup-refusals`, `rs-jirachi-shiny` and `rs-jirachi-soak`. The other scenarios last passed before it, every Diamond, Pearl and Platinum one among them.

#1324 changed how every batch of encounters is written: the rows are committed first and their counts after. One emulator scenario has run since, on the owner's word: `hgss-wild-catch-resume` on HeartGold passed on `1b692c34` (2026-12-24, run `20261225-044446`). Read once a second during the run, the stored rows and their counts were equal at every change, up to 4 encounters and 2 shinies. The failure path is covered by a run of the real writer on a throwaway database container, whose source and output are in the task's PR. `ci-local -Smoke` starts the bot and records no encounter.

What the regression found, each fixed in the phase:

- In the product: a shiny alert's title differed by hunt (#1299), a clean stop could lose the last queued encounter (#1314), and Dolphin's update dialog stopped the Jirachi hunt (#1319).
- In the QA code: #1302, #1304, #1308, #1309, #1312, #1313, #1318.
- In a limit: a DPPt new save may take 6.5 minutes, not 6 (#1305, the owner).
- On the QA PC: the local database lacked Phase 6's three migrations, and Dolphin was 2606a, not 2609a ([Wishmaker Jirachi](wishmaker-jirachi.md#what-diverged)).

Carried over from earlier phases, and what the regression showed:

| Carry-over | Result |
|---|---|
| The encounter on the last step back to the anchor (#1024) | Gap. No walk in the regression ended in a battle on its last step, so the fix rests on the 2026-12-16 readings and its unit tests |
| `rs-starter` on Ruby | Gap. It runs on Sapphire only; on Ruby, `rs-wild-ruby` passed |
| The navigator on SoulSilver | Covered on one map: `hgss-plan-weekday:ss` walked back to its anchor on Route 30, past a trainer. Its walk across maps was planned but cancelled at the start |
| A headbutt that gives no Pokémon | Gap. All 42 headbutts in the regression gave one. `hgss-headbutt-dead-tree` covers only the refusal at the Start |
| Reading C, the egg hatch frame by frame (#1148) | Gap as a reading: it was to be taken on a new save with an egg one step from hatching, which was not made. The hatch itself passed in the two Togepi scenarios, `hgss-primo-egg-hatch` and `hgss-primo-egg-shiny` |
| `qa.ps1 clean` after a stopped run | Covered by two real stops, of `hgss-starter-shiny` and `rs-jirachi-soak` on 2026-12-22. It named what it left each time |

Known gaps, none seen to fail:

- Item 7 took the lint warnings to 0, but the QA driver's wire JSON is still untyped: `Json` in `driver.ts` is `any` under another name (#1239).
- `hgss-plan-night` can meet a battle between its cancel and its plan Start, the race fixed in `hgss-milestone-anchor` (#1302).
- Several specs make one raw checksum read, which can hit the frame in which the party is decrypted. Closed for `writeLeadExtension` and `teachMove` in `milestones.ts` by #1605, which polls the read.
- `rs-jirachi-soak` passed on exactly its floor of 20 rows. The floor is from before the summary view; at 174 to 192 s a cycle the hour holds 19, and the 20th comes from the cycle the scenario waits out.
- The static scenarios' `02-summary-emulator.png` is often white, because it is taken as the summary fades in. Their checks read RAM.
- Recorded runs from before #1304 ran slow, by about 4 % on RS and 12 % on DS, because the old recorder slowed the emulator, so their durations read long. The two speed scenarios run with no recorder and are not affected.

## Decisions (owner, 2026-12-20)

- The older HGSS starter hunt keeps how it works: one reset shows all three starters ("The old hgss hunt needs to work the way it works since you can see all three starters as it is"). Its code is brought to today's standards: checked operations, waits on state, no fixed delay. It does not move to the shared starter hunt.
- The fixed delays in the emulator launch code stay for good ("Emulator launch code can stay forever. We have no better way i think"). Out of scope.
- The "repeat until" list stays as it is ("Thats by design for speed"). Out of scope.
- All items ship as one phase; the bug fixes do not go first on their own branch ("include them all together I've not seen these bugs commonly i can live for awhile").

## Open questions

None yet.

## Changelog

- 2026-12-20: first draft, from the owner's word to start a Phase 7.
- 2026-12-20: the owner's three answers recorded as decisions.
- 2026-12-20: items 6 to 14 added on the owner's word; the pathfinder and navigator splits planned; a full regression at the end, with each bug it finds fixed in the phase.
- 2026-12-20: go-ahead; item 8 confirmed; no release before this phase (owner). Epic #1228, tasks #1229 to #1245.
- 2026-12-20: item 13 names five caller-used members, not four (`GetAdjacentPortalTarget` was missed; found at #1240's plan review).
- 2026-12-20: Conditions note the Wishmaker exception to reusing `RsStartMenuService`, and #1248 for its START check (found at #1233's plan review).
- 2026-12-20: #1248 goes before Wishmaker's save, which then reuses the fixed `RsStartMenuService` (#1248's plan review).
- 2026-12-20: #1252 added: the backend stores a milestone before validating it (found at #1238's plan review); item 12 split into #1238 and #1251.
- 2026-12-21: item 14 step 4 moves only BuildHealTileNode and HealAtPokemonCenterAsync; GoToPokemonCenterAsync stays on the navigator because it calls the navigator's own loop (#1243 plan review). Moved code in items 12 to 14 follows the Phase 4 baseline rules (agent-readiness-4-layout.md, keys re-keyed by hand, sums unchanged).
- 2026-12-21: item 7: the QA driver's wire JSON stays untyped under an exported \`Json\` type (typing it reaches about 47 spec files; not in this phase); every lint rule is an error with no exemption (#1239 plan review).
- 2026-12-21: item 9: every shiny alert is titled `Shiny <name> found on <copy>!`, and a shiny reset past under RequireFemale sends nothing to Discord (owner; #1299, the decision [One shiny alert title; nothing on Discord for a shiny reset past](../decisions/global.md#one-shiny-alert-title-nothing-on-discord-for-a-shiny-reset-past)).
- 2026-12-21: two tasks added on the owner's word during the regression: the QA recorder no longer slows the emulator (#1304), and a DPPt new save may take 6.5 minutes (NFR-2 of dppt-starter-hunt.md, #1305).
- 2026-12-22: #1312 added from the regression: the starter scenarios matched no log line to its copy, because the check read the event's log scope and not the copy's.
- 2026-12-22: #1313 added from the regression: two QA teardowns deleted their encounters and left the matching `encounter_counts` rows.
- 2026-12-22: #1314 added (found at #1313's planning): a clean stop waits until each store queue's loop has finished its last item.
- 2026-12-22: #1318 and #1319 added from the regression: the Jirachi shiny scenario never armed its cheat, and Dolphin's update dialog stopped the hunt.
- 2026-12-23: the regression is complete; Results added; status Implemented on the feature branch.
- 2026-12-23: Results name the carry-overs, the scenarios run after #1314 and the untyped `Json` (the plan session's review).
- 2026-12-23: #1324 added (owner, relayed by the plan session): encounter rows are committed before their counts, so a failed count no longer loses the batch.
- 2026-12-24: `hgss-wild-catch-resume` passed after #1324; Results say so. Merged to `main` on the owner's word.
- 2027-01-01: the known gap on raw checksum reads is closed for `writeLeadExtension` and `teachMove` (#1605).
