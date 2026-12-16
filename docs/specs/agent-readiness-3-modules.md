# Agent Readiness, Phase 3: Deepen the Modules

Status: Draft, approved by the plan session at `cb86dc89` with the press work (M3) reinstated by the owner on 2026-12-15; T0's spec is written once Phase 4 is on `main`; the epic #1113 and T0 to T2 are open, no code is written
Last updated: 2026-12-15
Related: [Agent readiness plan](../plans/2026-12-agent-readiness.md) (Phase 3, "Module design", "How we will know it worked"), [Phase 4 feature doc](agent-readiness-4-layout.md) (Open questions 4 and 7, L10), [Phase 2 feature doc](agent-readiness-2-cleanup.md) ("Carried to Phase 3"), [Feature workflow](feature-workflow.md), [Engineering principles](../engineering-principles.md)

## Summary

Phase 3 of the agent readiness plan, run after Phase 4. The plan is the design: the module table and the refactors D1 to D6 are in its "Module design" section and are not repeated here. This doc says how the phase is cut into tasks, what each task starts from in the code on the Phase 4 tip, and what is run on the emulator. Where the two disagree, fix the plan.

Outcome: shared code asks a flavor a question and gets an answer; a hunt cannot read an address or reach for a service it did not declare, and every raw press is inside a macro that is checked after it, or on one of two declared lists. R10, R11, R12 and R19 are errors. R2 is an error with the two lists as its allowed sites if the count gets there; otherwise it stays a ratchet at the new low number and the plan says which sites are left and why. The measures table's targets are met, or the plan says why not.

Branch: `feature/agent-readiness-3-modules`. It is cut from the Phase 4 tip while Phase 4 waits for its merge, and holds this doc only until Phase 4 is on `main`.

Every number below was read on the Phase 4 tip (`2011dcd8`) from the source, the baselines and the measures table in the plan. Nothing was built or run for this draft.

## Requirements

| ID | Requirement | Plan task | Starts from |
|---|---|---|---|
| M0 | A spec for the game session surface (D1), reads and presses as one surface, reviewed by the owner before any 3.1 code: each flavor's session type and its questions, the profile questions U9 needs, how a flavor event receives its flavor's type, the gated operations a hunt gets, the two declared lists, how the test fakes stand in. It lists every downcast and every raw-press site with what replaces it | 3.0 | "Downcasts" and "Raw presses" below |
| M1 | U9: the seven lines of `R11.txt` are gone. Then task 4.11: R19, R10 and R11 are errors | 3.1, 4.11 | `R11.txt` 7, `R10.txt` 0, `R19.txt` 0 |
| M2 | No flavor downcast in an event, a reader or a shared file: a flavor's events are given that flavor's session type. The six in the three profile files are composition, a profile building its own readers from its own table; the 3.0 spec states what removing them costs: a type parameter on the profile's two reader factories, so they stay. A seventh is `HgssProfile`'s `RateInputs` asking the bot's own reader, `(HgssFieldSystemStateReader)bot.State`: the reader keeps the roamer offset it learns, and a session per decision would read the section table again on every encounter (T8b). The target reads "0 outside the three profile files, 7 inside, each naming its own flavor's type", and the measure prints both numbers. The profile composes; it is not bent to reach a zero. One shared site stays by decision (T18): `BotService.GetBotDashboardState`'s `is HgssPlanEvent`, which puts the plan's step name on the card; a default `StepName` member on `IBotEvent` would have one implementation (rule 2), so it is not added to reach a zero. A second stays by the same task's check (T18 group 7): slot control's refusal of a second Wishmaker hunt, `is WishmakerJirachiEvent`, because a test on the hunt's name cannot stand in for it: a wild hunt is named by its milestone, which the operator names freely, and the runner clears an entry's `Event` without its `EventName` | 3.1 | 46 in all code, 10 in shared code (47 as first printed; 46 after the measure's `Nullable<T>` correction in T0) |
| M3 | Reinstated by the owner on 2026-12-15 after he withdrew it the same day ("Withdrawn 2026-12-15, reinstated the same day" below); the shape is the plan session's ruling from his words. Macros are primary: a predetermined macro is never split to insert gates. The gate goes between macros: after a macro, on the byte that shows it landed, before the next input. Per-press gates stay only where the game waits on a menu or a message and frames do not matter, which is where they are today. Two declared lists are the exceptions: "repeat until" at exactly three sites, and "stable macro", a whole predetermined macro with no check after it, listed by file and macro name with its evidence. Every other raw press gets its check in this phase. The press primitive presses again on evidence, not on the wall clock. `ICommandClient` comes off `IBot` for hunts; memory reads stay behind a build error outside `Games/` and `Emulators/` | 3.2 | R2 at 69 calls in 23 files; 2 files outside `Games/` and `Emulators/` |
| M4 | Where a wait on a byte exists, the `...Ms` setting that is its deadline or stale time and its JSON key are deleted and the guide page updated. A sleep that paces a macro on the stable-macro list stays a setting | 3.3 | "Timing settings" below |
| M5 | The files outside `Persistence/` and `Pokedex/` that use the Mongo driver go through a store, after `StarterHuntStateStore`. R12 is an error | 3.4 | `R12.txt` 19 lines, 2 files |
| M6 | Reduced by the plan session's ruling of 2026-12-15: `BattlePositions` and `GameFlavor` are deleted and `GameState`'s members are ordered general first, then the wild loop's, battle's and navigation's as one block. D2's split is not done: R19 keeps the wild state out of `BotEvents/WildEncounter/`; the split was about 730 lines over about 33 files, 34 members to 7 plus a 26-member second record and about 50 `state.Wild!` binds, and every wild part would still take `GameState`. The target of about 6 members is not met, by decision | 3.5 | `GameState` 34 public members |
| M7 | D3: `BotService` holds slot control and is about 490 lines, by decision (T18), not 300; the registry's start delegate no longer takes a `BotService`; `PhaseMetadataController` holds routing and mapping only, except the L10 remainder kept by decision. As built (T18, #1149): `BotService` is 509 lines, every hunt's start and refusals sit beside the hunt, and `EventRegistration.Start` takes a `HuntStart`, null for Launch Bot, Launch Bot + Continue and Resume. What stays: slot control (the gate, the entry writes, the runner calls, `StartAsync`), the two Launch actions and Resume, the starter hunt's `Mode` route and the Wishmaker refusal (M2), plan save, delete and rename under the gate, `GetMilestonesAsync`, and the action catalogue with `GetPartyAsync` and the dashboard reads. Reaching 300 would move the plan operations or the catalogue, which would only forward or hand the gate across folders. In the controller `LocationRows`, `RowNames`, `IsLocation`, the `GetLocations` sort, the `GetSeed` check and the located set stay: each is mapping over `Milestones` calls with one caller | 3.6 | `BotService` 1,397 lines; L10 carried from Phase 4 |
| M8 | D4: no `IServiceProvider` and no `GetRequiredService` below `BotControl/` | 3.7 | 83 calls in 17 files |
| M9 | D5 is decided from the measures after M8, and done only if still needed | 3.8 | 15 event files call an operator-output service |
| M10 | The measures are taken on the feature tip and written into the plan; a module whose number did not move is reworked or the plan says why | 3.9 | plan, "How we will know it worked" |

Not in this feature: any change to what a hunt does, other than a macro that gains a check after it; splitting a macro to gate inside it; staging saves for the Togepi egg, the older HGSS starter hunt or Wishmaker; Phase 5 and Phase 6; closing menus then saving (#961).

## What the code looks like today

### Downcasts (M1, M2)

The measure counted 47 sites on the Phase 4 tip, 10 in shared code. T0 made it print each site; the 47th was a null check on a nullable struct, and with `Nullable<T>` unwrapped the count is 46 (open question 8). The full list, by file and line on `f0f094da`, is in [game-session.md](game-session.md), "Downcast inventory".

Shared code, 10 sites, in four groups by the question asked:

| Question | Sites | Rule line it holds |
|---|---|---|
| The rate inputs seen now (clock, Repel steps) | `OrchestratorEvent.cs:420, 422, 425` | `OrchestratorEvent -> HgssFieldSystemStateReader`, `-> HgssPointerService`, `-> RsPointerService` |
| Is a Repel message showing, and close it | `RunEncounterEvent.cs:58, 105`, with four statics that take a flavor's address table; `HgssNavigatorEvent` calls two of them | `RunEncounterEvent -> HgssPointerService`, `-> RsPointerService` |
| Where the foe's block is | `PokemonStateReader.cs:179` (the same question as `HgssBattleOrchestratorEvent.cs:363`) | `PokemonStateReader -> HgssPointerService` |
| `BotService`: the Headbutt trainer ID (`:591`), the RS first-object refusal (`:1022`), "is a Wishmaker hunt running" (`:230`), the plan step's name for the dashboard (`:1376`) | 4 sites | none; `BotControl/` is exempt from R11 |

The seventh R11 line, `OrchestratorEvent -> HgssHeadbuttEncounterEvent`, is not a downcast: `OrchestratorEvent.cs:168` builds the Headbutt event with `new`. The profile already hands out the battle, navigator and Pickup parts through factories; this is the one encounter part it does not.

Flavor files, 36 sites. Almost all are one line, `(HgssPointerService)bot.Addresses` or `(RsPointerService)bot.Addresses`, at the top of an event that was handed a general `IBot`: `HgssNavigatorEvent` 12, the three profiles 6 (building their own readers from their own table), `RsNavigatorEvent` 3, and one or two in each of `HgssBattleOrchestratorEvent`, `HgssHeadbuttEncounterEvent`, `HgssPickupTakeEvent`, `HgssPlanEvent`, `HgssPrimoEggEvent`, `HgssStaticEncounterEvent`, `HgssTogepiEggEvent`, `ShinyStarterEvent`, `RsBattleEvent`, `RsPickupTakeEvent`, `RsStarterHuntSteps` and `WishmakerJirachiEvent`. Three are reader casts for the clock (`HgssPlanEvent.cs:191`, `HgssPrimoEggEvent.cs:409`) and the RS script state (`RsNavigatorEvent.cs:134`). (Counts as read on the Phase 4 tip; `HgssBattleOrchestratorEvent.cs:363` is `:355` since T2.)

How events get their bot today: some take `IBot` in the constructor and cast there; the DI-built ones (`HgssBattleOrchestratorEvent`, `HgssNavigatorEvent`, `RsBattleEvent`, `RsNavigatorEvent`) take none and read `state.Bot` at run time. `bot.Addresses` is read in 18 files, 4 outside `Games/` (`BotService`, `StarterHuntEvent`, `OrchestratorEvent`, `RunEncounterEvent`).

### Raw presses (M3)

`Scripts/warning-baseline.json` holds R2 at 69 calls in 23 files (the plan's rule table still says 70 in 24). `Bot.cs` is 4 of them, forwarding. Of the other 22 files:

| Kind | Files | Note |
|---|---|---|
| Outside `Games/` and `Emulators/` | `BotService.cs:102` (the ContinueGame macro after launch), `RunEncounterEvent.cs:142, 178` (closing the Repel message; `:178` is a hand-rolled retry on the RS lock byte) | The measure's 2 |
| The helper | `GameStateWait.cs:131`, `PressAsync` | Its four ungated callers are below |
| A send inside a closure that is passed to `PressUntilAsync` or `TryPressUntilAsync` | `LevelUpFlow`, `HgssNavigatorEvent:176`, `HgssPrimoEggEvent:149`, `HgssHeadbuttEncounterEvent:39`, `HgssPickupTakeEvent:30`, `HgssStaticStart:180`, `HgssEggHatch:131`, `HgssEasyChatInput:150`, `HgssBattleOrchestratorEvent:264`, `DpptNewGame:228`, `DpptStarterHuntSteps:235` | Gated today, but R2 counts the call site, so each is a warning |
| A walk or route macro | `HgssNavigatorEvent:515`, `RsNavigatorEvent:191`, `HgssStaticEncounterEvent:226, 238`, `DpptStarterHuntSteps:171`, `HgssTogepiEggEvent:150` | "Walk a route" in the module table |
| A config macro followed by a wait on a byte | soft reset and continue in `HgssPrimoEggEvent`, `HgssStaticEncounterEvent`, `RsStarterHuntSteps`, `DpptStarterHuntSteps`; save in `RsStartMenuService`, `DpptStarterHuntSteps`; the switch in `HgssBattleOrchestratorEvent:295`; the nurse in `RsNavigatorEvent:302` | "Save" and "soft reset" in the module table |
| Ungated, fixed delays | `HgssTogepiEggEvent` (7, with 8 `Task.Delay`), `ShinyStarterEvent` (5, with 6), `HgssCreateSaveEvent` (1, with 1), `WishmakerJirachiEvent` (12, with 13); `MultiShinyHunterEvent` has 13 `Task.Delay` | The stable-macro list starts with these (open question 1); not gated, nothing deleted |

The four ungated presses in `RsBattleEvent` that call `GameStateWait.PressAsync` (Phase 4 open question 4):

| Site | Key, and when | What follows it today | The byte the macro file names |
|---|---|---|---|
| `:245` BattleAdvance | A at a battle message waiting for a button | A wait for the text printer to leave the window; no second press | Battle window state `0x03004226` leaving 8, 5 or 9 |
| `:381` BattleCursorToRun | Right, Down at the action menu | A wait for the cursor at 3, or one second | Action cursor `0x02024E60` at 3 |
| `:400` the missing steps | The steps the cursor read says are still owed | Sent only when the cursor is short of 3 after that second; then a wait for 3 | The same cursor byte |
| `:413` BattleConfirm | A on RUN | A wait for the screen to leave the battle menu; no second press | Controller function `0x03004330` leaving `HandleInputChooseAction` |

The press primitives, as they are:

- `TryPressUntilAsync` and `PressUntilAsync` press again when `confirm` has passed on the wall clock and the read does not match, whatever the read shows (Phase 2 carry, rule 16). 19 call sites in 11 files, `confirm` 1 to 2 s, 2 to 20 attempts.
- `PressConfirmedAsync` presses once more only when the whole snapshot still equals the one taken before the press. It is the evidence-based shape, with 17 call sites (`RsBattleEvent`, `DpptStarterHuntSteps`, `RsPickupTakeEvent`).
- `RunRepeatMacro` and `RunMacros` are not banned and so not counted by R2 (6 call sites of the first; the second has no caller in product code). They are raw presses, by the plan session's ruling. Three of the six are the declared "repeat until" sites (open question 9); the spec says what the other three become; T14 bans both. Banning them earlier would raise the R2 count, and that rise is the owner's to allow.

### Raw memory reads outside `Games/` and `Emulators/` (T14)

Calls of an `IMemoryClient` method by name, on the Phase 4 tip: 8 in 4 files.

| Site | What it reads | Removed by |
|---|---|---|
| `BotControl/BotService.cs:607` | The HGSS trainer ID chain, for the Headbutt tree | T18 |
| `BotEvents/WildEncounter/OrchestratorEvent.cs:427` | RS Repel steps, for the rate inputs | T3 |
| `BotEvents/WildEncounter/RunEncounterEvent.cs:153` | The RS lock byte and script context, for the Repel message | T4 |
| `BotEvents/StarterHunt/StarterHuntEvent.cs:220, 297, 298, 302, 303` | The anchor, for launch-ready; the party count and head, for the log | T10b: the anchor is `IStarterHuntSteps.ProbeMemoryAsync`; the party is `PokemonStateReader.DescribePartyMemoryAsync(bot)`, asked as `GetPartyState(bot)` is |

### Timing settings (M4)

A setting becomes a constant only when the wait on a byte it bounds exists. A sleep that paces a macro on the stable-macro list stays.

| Setting | Read as | Proposal |
|---|---|---|
| `StarterHuntConfig.PartyRetryFrames`, `StarterReadPollIntervalMs` | Not read; only validated | Deleted with their JSON keys (T1) |
| `PickupConfig` four `...StaleMs`, `PrimoEggConfig.HatchStaleMs`, `StaticEncounterConfig.CutsceneStaleMs`, `StarterHuntConfig.BattleWaitTimeoutMs`, `LaunchReadyTimeoutMs`, `StarterReadTimeoutMs` | The deadline or stale time of a wait on a byte that exists, in hunts with a QA scenario | Become constants beside their wait (T15), 9 settings |
| `EggHuntConfig.EggWaitTimeoutMs`, `WishmakerJirachiConfig` five `...TimeoutMs` | The deadline of a wait that exists, in the Togepi egg and Wishmaker hunts, which have no QA scenario | Stay settings, by the plan session's ruling: a constant nobody can show still works is not an improvement |
| `EggHuntConfig.StartPositionSettleMs`, `SoftResetDelayMs`, `PostContinueDelayMs`, `PostSaveDelayMs` | Fixed sleeps that pace the Togepi egg hunt's macros | Stay: that hunt is on the stable-macro list (open question 1) |
| `StarterHuntConfig.LaunchOrderDelayMs` | A sleep between launches; orders the windows, not the game | Stays |
| `StarterHuntConfig.BattlePollIntervalMs` | A poll interval | Stays |
| `WishmakerJirachiConfig.MinPlayMs`, `MaxPlayMs` | The play stretch, by design | Stays |

The guide names `LaunchReadyTimeoutMs`, `SaveTimeoutMs` and `TransferTimeoutMs` on the Wishmaker page.

### Mongo outside the stores (M5)

`R12.txt`'s 19 lines are two files. `Games/Hgss/MultiShinyHunterEvent.cs` loads and saves the HGSS starter document on `PhaseStates`. `Milestones/PhaseInfoService.cs` holds the `PhaseInfos` collection; it is also the three-in-one file of D6 (the saved-goal store, the live rate inputs per game file, the seeding helpers) and is not split: Phase 4 took only `GamePhase` out of it. The plan's D6 row says the split is "already in the move map"; that sentence is wrong and T0's PR corrects it.

The other three files D6 names, as Phase 4 left them: `BotControl/BotDtos.cs` is 57 lines and holds only the action schema (`EventArgumentOptions`, `GameFilter`, `ConditionalParameters`, `Condition`, `ConditionType`); `Dashboard/IElectronClient.cs` is 16 lines, the interface and the two Pickup response records it sends; `Pathfinding/Constants.cs` is 27 lines, the tile kinds only. Nothing is left to split in any of the three.

The database: QA and development use the local MongoDB service, database `ShinyBotHunter` ([qa-automation.md](qa-automation.md), "QA databases"). `192.168.1.4:27017` is production and read-only, and starting a backend against it counts as a write; no task, test or check in this feature points at it.

### `GameState` (M6)

34 public members. Used by every hunt: the status stack `State` with `SwapState`, `Profile` with `GameFlavor`, and, by most, `Milestone`, `TargetPokemon` (the park and catch hand-off) and `RefreshDashboard`. `Bot` is read through the state only by the wild loop, its battle and navigation parts and the plan; the other events keep their own. The remaining 24 belong to the wild loop, the battle and navigation. `BattlePositions` has no user. `GameState` is not stored in Mongo; the stored `...GameState` classes only share the word.

Resume after a parked shiny reads `State`, `TargetPokemon` and, in the wild loop, `StoppedForTrainer` and `Bot.State`. `Bot`, `Target` and `Milestone` still carry `= null!` (Phase 2 carry, #866).

As built (T17, #1147, reduced): 32 public members. `BattlePositions` and `GameFlavor` are gone; readers use `Profile.Flavor`. `Bot`, `Target` and `Milestone` keep `= null!`, because making each honest costs more null-forgiving operators than it removes (about seven for `Milestone`).

### `BotService` (M7)

1,397 lines, 74 methods. By job, in lines of method bodies: refusals and validation 345, a start method per hunt 311, milestone anchors, trees and listings 187, slot control 133, the action catalogue 123, plan operations 67, other 79. Eleven registry entries point at a `BotService` method through `EventRegistration.Create`, a `Func<BotService, NewEventArguments, int, ...>`. The slot gate is one `SemaphoreSlim` in `EmulatorSlotRegistry`, not re-entrant; every start runs under it.

Carried from Phase 4 (L10): `PhaseMetadataController` still holds `LocationRows` (43 lines, 6 parameters, 4 services), `WithFormMetadata`, `RowNames`, `IsLocation`, the `GetLocations` sort, the `GetSeed` version check and `PutPlanAsync`'s located set. `WithFormMetadata` writes onto cached rows outside `phasesLock` with no protection comment (rule 9; not a race).

### Dependencies found at run time (M8)

83 `GetRequiredService` calls below `BotControl/` in 17 files: the profiles (`RsProfile` 14, `HgssProfile` 6, `DpptProfile` 2), `StarterHuntEvent` 9, `OrchestratorEvent` 9, `HgssPrimoEggEvent` 7, `WishmakerJirachiEvent` 7, `HgssTogepiEggEvent` 5, and eleven more. 16 classes below `BotControl/` take an `IServiceProvider` in the constructor. Events are built four ways: `new` in `BotService`, from DI, by a profile factory taking the provider, and by another event.

## Tasks

A proposal, in merge order. No issue is open. T0, T1 and T2 may be planned now, from docs and planner reads only; nothing that builds runs until Phase 4 is on `main`. Sizes follow rule 11: a task over about 10 files is split at planning. "Par" marks a task that may run beside the one above it.

| # | Task | Requirement | Depends on | Notes |
|---|---|---|---|---|
| T0 | The session surface spec | M0 | none to plan; its measures step waits for Phase 4 on `main` | A doc under `docs/specs/`, written with the owner; no product code. Reads and presses in one spec. The 47th downcast and the measure's `Nullable<T>` correction; the cost of removing the profiles' six casts; the rule "macros are primary, the gate goes between macros"; the two declared lists by site; the callers of each operation by count (rule 2). Its PR corrects the plan's D6 sentence, the rule table's R2 count and task 3.0's "Done when" figures, and carries the rule 16 wording for `docs/engineering-principles.md` for the owner to read |
| T1 | Delete the two unread settings | M4 | none, Par | `PartyRetryFrames`, `StarterReadPollIntervalMs`, their JSON keys and validation |
| T2 | Break the `LevelUpFlow` cycle | plan, open item | none, Par | `MoveShorthands` moves into `LevelUpFlow`. The reviewer checks the dictionary's contents are byte-identical and that measures row 10 drops by one |
| T3 | U9: the rates question | M1 | T0 | `OrchestratorEvent`'s three sites become one question each flavor answers; `HgssPlanEvent` and `HgssPrimoEggEvent` ask for the clock the same way. Three R11 lines |
| T4 | U9: the Repel message | M1 | T0 | `RunEncounterEvent`'s two sites and four statics move to the flavors; `HgssNavigatorEvent` calls its own. Two R11 lines. The two raw presses move with their code, unchanged; the R2 keys follow the files and the sum stays 69. T13 gives them their check |
| T5 | U9: the foe block | M1 | T0 | `PokemonStateReader.cs:179` and `HgssBattleOrchestratorEvent.cs:363`. One R11 line |
| T6 | U9: the Headbutt part through the profile | M1 | T0 | One R11 line. No emulator scenario exists for Headbutt (QA gaps) |
| T7 | Task 4.11: R19, R10 and R11 are errors | M1 | T3 to T6 | The three baseline files are deleted and the tests fail on any line; the rule messages and the plan's rules table say error |
| T8 | Flavor session, HGSS navigation | M2 | T7 | `HgssNavigatorEvent`, 12 sites, first as the plan says. `WaitForSegmentEndAsync`'s arrival test stays as it is; T13b owns it. `HgssSession` takes over the statics T3 and T5 put on `HgssFieldSystemStateReader` (the clock and Repel question, the foe blocks, `GetPokemonBattleState`), so none stays there only for want of a session. The plan session's preference for the Repel steps, unless the planner finds a reason against: the call that learns the roamer offset reads the steps in the same call with one more request, so a fresh reader loses nothing; a small behaviour change the plan names, with the test that pins a null first result changed. Otherwise the question stays on `bot.State` |
| T9 | Flavor session, the other HGSS events | M2 | T8 | Split at planning: wild-loop parts (battle, Headbutt, Pickup), static and eggs, plan and starter |
| T10 | Flavor session, RS and DPPt | M2 | T8 | `RsBattleEvent`, `RsNavigatorEvent`, `RsPickupTakeEvent`, `RsStarterHuntSteps`, `WishmakerJirachiEvent`, the three profiles |
| T10b | `StarterHuntEvent`'s own reads | M2 | T10 | Its five raw reads (`:220`, the launch-ready read of the anchor; `:297` to `:303`, the party count and head for the log) and its two `bot.Addresses` uses leave it. The launch-ready read becomes `IStarterHuntSteps.ProbeMemoryAsync`, which the flavor answers; the party diagnostic reads only general addresses, so it moves to `PokemonStateReader.DescribePartyMemoryAsync(bot)`, asked as `GetPartyState(bot)` is. Added after the count for T14 showed no task owned them |
| T11 | The press primitive presses again on evidence | M3 | T10 | The 19 call sites of `TryPressUntilAsync` and `PressUntilAsync` keep their gates; the resend rule changes. The plan comment carries a row per site: the evidence that says "dropped" (the byte and the value it still holds), attempts and confirm before and after, and the emulator reading it rests on. A site with no evidence byte stays on the old rule as a counted, named exception and goes to the plan session; it is not given an invented one |
| T12 | The four `RsBattleEvent` presses gated; `PressAsync` private | M3 | T11 | The bytes are in the macro files' own notes; each is read on the emulator before the plan is approved (rule 16) |
| T13 | A check after every macro that has none | M3 | T11 | Split at planning, after the spec: per event group, each macro followed by a wait on the byte that shows it landed. No macro is split. `BotService.cs:102`, `RunEncounterEvent`'s Repel presses, the walk and config macros without a check. The sites that are already macro-then-check become the named operations. The Togepi egg, the older HGSS starter hunt and Wishmaker are not touched. Its plan lists every macro site in three columns: already macro-then-check (named, no change), gets a check now (the byte and its reading, and what a failed check does: stop, or soft reset and try again), on a declared list (which, with evidence). It adds `RepeatUntilAsync` and `RunStableMacroAsync` R2-banned, with per-file counts as their allowed sites; if that raises an R2 key, the plan shows the sum does not rise as the old calls go, otherwise it goes to the plan session. A macro swapped inside a listed file keeps its file's count, so that is the reviewer's check |
| T13b | The encounter on the last step back to the anchor (#1024) | none of M0 to M10; owner, 2026-12-15: "I want it fixed either in the refactor phases or after" | T11, beside T13 | The one intended fix of a hunt's behaviour in this phase. Reading first, with the T11 to T13 readings on the owner's word: on a QA copy, a wild encounter on the last step onto the anchor, and the byte that says the step has finished or its encounter check has run, named in the research doc. The issue's cause is read from code, not reproduced; the owner sees the halt "Only at the anchor afaict". Then arrival is decided on that byte, a battle there is fought or fled as usual and the hunt goes on with no Resume; the Run step waits for the free field before its position read, as Spin does; the Spin path is checked for the same race. Hermetic tests for the last-step encounter, Run and Spin; the plan says whether a QA scenario can stage it, else it is a listed gap. If the reading cannot reproduce it, it goes to the plan session, not a guess; if it stalls it moves to after the refactor and holds nothing up |
| T14 | `ICommandClient` off `IBot` for hunts; R2 an error or a ratchet at its low; memory reads banned outside `Games/` and `Emulators/` | M2, M3, open question 10 | T3, T4, T10b, T12, T13, T18 | Two bans. Presses: `RunRepeatMacro` and `RunMacros` join the other four; the allowed sites are the two declared lists' per-file counts, banned since T13; if a site cannot be closed for a stated reason R2 stays a ratchet and the plan names the sites; if the press ban ends as a ratchet and the read ban as an error, the plan says so and the task is not split. Reads: 8 calls in 4 files on the Phase 4 tip (below), an error if all 8 are gone; `bot.Overworld` and `bot.State` are readers and are not on the list |
| T15 | Timing settings whose wait exists | M4 | none for the nine, Par from T3; T13 for any more | The 9 settings in "Timing settings", one PR per config class, each with its guide page; then any setting whose check T13 adds. Constants keep today's default values; each plan shows that a config file still carrying a deleted key loads (`StaticEncounterConfig` disallows unknown keys) |
| T16 | Mongo behind stores | M5 | none, Par from T3 | `MultiShinyHunterEvent`'s document and `PhaseInfoService`'s collection; R12 an error. Checked hermetically (the store behind a fake, query shapes asserted) and, at the tip pass, against the local QA Mongo only; never production |
| T16b | Split `PhaseInfoService`'s live rate inputs and seeding helpers from the store | D6 | T16 | A pure split, no behaviour change, only if the planner shows the three parts do not need the one lock together. If they do, the task is dropped and the plan says why. Done for the live rates only (#1123): they move to `LiveRates` with their own lock, since no caller reads them with the milestones under one lock. The seeding half is dropped: `At`, `OnlyVersion`, `Times`, `HiddenNow` and `Seed` are static, pure and take no lock, so moving them would only rename call sites |
| T17 | Split `GameState`, reduced | M6 | T10 | `BattlePositions` and `GameFlavor` deleted; members reordered; `Bot`, `Target` and `Milestone` keep `= null!`, so the carry (#866) closes as decided, not done |
| T18 | Split `BotService`, one group per PR | M7 | T17 | Starts and refusals beside their hunts; plans to `Plans/`; anchors and trees to `Milestones/`; then the controller pieces of L10. The registry's delegate changes last. Standing check on every group PR: each moved start still runs under the one slot gate, shown by naming the acquire site in the plan comment. A question added to the hunt contract for the type tests needs three callers or two real implementations (rule 2); with one, it goes to the plan session |
| T19 | Constructor dependencies | M8 | T17, T18 | Split by folder at planning; `ServiceRegistrationTests` catches a missing registration |
| T20 | Operator output, decided | M9 | T19 | A ruling, and a task only if the ruling says so |
| T21 | Measures on the tip into the plan; docs read against the tree | M10 | all | As Phase 4's T21 |

## QA

Per the decision "QA runs once, at the end of a feature": no emulator run per task. The tip pass is the whole scenario list of Phase 4, on QA copies only.

The check for a running match is made before every scenario, never only between groups (Phase 4, 2026-12-14). No emulator starts while the owner is in a match, and none without his word while a pass he stopped is still stopped.

Harness notes from Phase 4's pass. A QA run that is stopped by hand does not run its teardown, so whoever stops it records what the run had staged (ROM copies, save files, documents, rows) at that moment, and the clean-up afterwards is that list, not an inference. `D:\ROMs` is the owner's folder even where a copy in it is the run's. When a scenario refuses to start because something might be the owner's, and he can be asked, he is asked. A stopped run's processes are stopped by their own ids, never by a name pattern.

Rule 16 applies to T11, T12 and T13: each new check is on a byte read on the real emulator and named in the research doc. Those readings are emulator runs before the task's plan is approved, not QA. They need the owner's PC, so each reading session waits for his own word, with the match check before each run.

A checkpoint after T10, on the owner's word and his to strike: when the reads are done and before any press changes, `hgss-route33`, `hgss-wild-catch-resume` hg, `rs-wild-catch-resume` and `hgss-nav-heal-return` run once, about ten minutes, in the same session as the first readings. A red tip pass over the press tasks with no earlier run is expensive to trace. This is the one planned exception to "QA runs once".

Gaps that matter more here than in Phase 4, because this phase changes their code:

- Headbutt: T6, T9 and T13 change it; none of its seven scenarios can be staged, so a new check for it cannot be read on the emulator. When T13 is planned, the list of its presses and what each has after it today goes to the owner through the plan session; the inventory says its sends are already inside press-until closures plus one return walk, so there may be little to ask. It is not on the stable-macro list.
- Wishmaker: T10 changes it; no staged save, no bonus-disc setup. On the stable-macro list.
- The Togepi egg and the HGSS starter hunt on `MultiShinyHunterEvent`: changed by T9 and T16; no scenario. On the stable-macro list. A Chained Encounter: no scenario.

Each task that changes one of these says in its PR description that no scenario exists and what the reviewer read instead.

## Open questions

1. **Raw presses (answered by the owner over 2026-12-15; his sentences in order are under "Withdrawn 2026-12-15, reinstated the same day").** The shape in M3 is the plan session's ruling from his words, labelled as its own. The Togepi egg, the older HGSS starter hunt and Wishmaker start the stable-macro list: 25 raw presses on fixed delays, no staged save, not gated, nothing deleted. "Known stable" is a claim with its evidence beside it (how long it has run in his hunts, or a QA scenario), not a label; a new site on either list needs his ruling; any other existing site a planner thinks qualifies goes to the plan session as a list with its evidence, and from there to him.
2. **Do the profiles' own casts count (answered by the plan session).** They are composition. The target and the condition under which the six stay are in M2.
3. **Which settings go (answered by the plan session, 2026-12-15).** T15 is the nine. The six deadlines in the Togepi egg and Wishmaker hunts stay settings. The owner was asked the wider question on the same day and did not answer it; his M3 ruling narrowed it to this.
4. **`PhaseInfoService`'s split (answered by the plan session).** The store part is T16; the rest is T16b, conditional on the lock. The plan's D6 sentence is corrected in T0's PR.
5. **`RunRepeatMacro` and `RunMacros` (answered by the plan session).** Raw presses; in the spec's inventory and banned in T14.
6. **The `LevelUpFlow` cycle (answered by the plan session: yes).** T2 as proposed.
7. **`BotService`'s four type tests (for T18's plan).** `is WishmakerJirachiEvent`, `is HgssPlanEvent` and two `is MultiStarterHuntEvent`. They are how slot control asks an event what it is; D3 says the start moves beside the hunt, which removes the first, and the others need a question on the hunt contract, under rule 2 as T18's row says.
8. **The 47th downcast (answered in T0, #1114, on `f0f094da`).** The measures test now prints each site. Its first printout was 47 and named `Games/Rs/RsNavigatorEvent.cs:207`, `lockedFrom is not { } from` on a `WalkRead?`, as read: a null check on a nullable struct, which the measure counted because it tested `Nullable<T>` and not the struct. By the plan session's ruling the measure unwraps `Nullable<T>`, with a test case, and the count is 46, 10 in shared code. The list is in [game-session.md](game-session.md), "Downcast inventory".
9. **The three "repeat until a screen" presses (answered by the owner, relayed by the plan session, 2026-12-15).** `HgssBattleOrchestratorEvent.cs:149, 378` and `RsStarterHuntSteps.cs:180`. Asked whether they stay a declared repeat or are gated press by press, he chose the option "Declared 'repeat until'": one named operation, allowed only where an extra press is harmless, listed as the exception to rule 16, with no emulator research. The spec names the operation, lists exactly these three sites and says why a surplus press is harmless at each; a fourth site needs his ruling.
10. **Memory reads on `IBot` (answered by the owner, relayed by the plan session, 2026-12-15).** He chose the option "Analyzer error": `IBot` keeps its memory-read methods and a build error blocks their use outside `Games/` and `Emulators/`, as raw presses are blocked. `ICommandClient` comes off `IBot` for hunts with M3; `IMemoryClient` stays, banned outside the two folders; both in T14. T0's PR restates the plan's D1 wording to that.

## Withdrawn 2026-12-15, reinstated the same day

The press work, plan task 3.2 and M3 with T11, T12, T13 and the press half of T14, in the owner's words as the plan session relayed them, in order:

1. On the three hunts with ungated presses and no staged save: "A raw button press maybe be fine if ghe macro is good. A predetermined macro may be fine if its known stable."
2. Asked what gated presses and gated macros gain and lose, concerned about losing frame tightness: "No i dont think gates always is needed. This is not a coding improvement I don't think. For now raw presses is fine as long as the macros and well tested and stable." On this the press work was withdrawn and this doc re-cut without it.
3. On rule 16: "I need to think on rule 16."
4. After looking at how the DPPt starter hunt checks its macros: "This is why its more reliable to make solid macros as a primary. But i think yes we can enact rule 16 and work on reducing the numbers."
5. Asked whether to reduce the raw-press count later outside this plan or put a lighter version back into Phase 3: "Go pretty hard on this in phase 3 or at least some phase now or after" On this the press work is back in Phase 3, after the read side, placed and shaped by the plan session as M3 says.

Rule 16's text and the R2 ratchet were not reworded at any point. The wording that records the two declared lists goes into `docs/engineering-principles.md` in T0's PR, for him to read; `AGENTS.md` is his to change.

Two older carries are owned again: Phase 2's resend rule by T11, and Phase 4's open question 4 (the four `RsBattleEvent` presses behind `GameStateWait.PressAsync`) by T12. The standing reviewer check stays until T12 merges: a new caller of `GameStateWait.PressAsync` is a finding in any PR.

Carried in unchanged from the earlier phases and not owned by a task here: the stored plan with `Legs` test gap, the two T16 review nits, the banned-IDs test (Phase 5).

## Added

Each task's PR lists its own.

- T16 (#1121): `Persistence/MongoDb/ShinyStarterStateStore.cs`, the one owner of the HGSS starter hunt's `PhaseStates` document; `Milestones/PhaseInfoStore.cs`, the one owner of `PhaseInfos`, beside its caller because a `Persistence/` file naming `PhaseInfo` would be an R19 line; `ShinyBotHunter.Tests/StoreQueryShapeTests.cs`, the hermetic check of their filters, updates and the `_t` discriminator.
- T16b (#1123): `Milestones/LiveRates.cs`, each game file's last rate inputs and whether its loop is live, under its own lock instead of the milestone cache's.

## Changelog

- 2026-12-15: draft for the plan session's review, written while the Phase 4 tip QA waits for the owner.
- 2026-12-15: the plan session's review written in: M2's target and the profiles' six casts; T16 against the local QA Mongo or hermetic, never production; T16b; T11's row per site; T18's slot-gate check; T7 deletes the baseline files; `RunRepeatMacro` and `RunMacros` are raw presses; a checkpoint run after T10; open questions 2, 4, 5 and 6 answered, 1 and 3 with the owner.
- 2026-12-15: the owner's answers on the three repeat presses and on memory reads written in as open questions 9 and 10, with M3; the 47th downcast named on reading; open question 3 planned at its default.
- 2026-12-15: the owner's words on the three hunts with ungated presses written in under open question 1 with the plan session's reading: they stay as named exceptions, and the spec gains a declared "stable macro" category.
- 2026-12-15: re-cut after the owner withdrew the press work: M3 withdrawn with his words; T11, T12 and T13 withdrawn; T14 is the memory-read ban only; T0's spec is the read side; T15 takes only settings whose wait exists; the mid-phase checkpoint dropped; R2 stays a ratchet at 69 in 23.
- 2026-12-15: the plan session approved the re-cut; T15 is the nine, the six Togepi and Wishmaker deadlines stay settings; the count for T14 (8 raw memory reads in 4 files outside the two folders) and T10b for `StarterHuntEvent`'s five; "Withdrawn with M3" added.
- 2026-12-15: the owner's words on rule 16 recorded under "Withdrawn with M3"; rule 16 and R2 unchanged; the scope question is open with him.
- 2026-12-15: the press work reinstated by the owner: M3 back with the plan session's shape (macros primary, the gate between macros, two declared lists); T11, T12, T13 and both halves of T14 back; one spec for reads and presses; the readings and the checkpoint after T10 back, on his word; the withdrawn list retitled with his five sentences in order.
- 2026-12-15: the plan session approved the reinstated version; T13's three-column plan, T14's one task with two bans, and Headbutt's list going to the owner at T13's planning written in.
- 2026-12-15: QA harness notes from Phase 4's pass added (a stopped run's staged files are recorded; ask when a refusal names the owner; stop by id).
- 2026-12-15: T1 (#1115): StarterHuntConfig.PartyRetryFrames and StarterReadPollIntervalMs deleted with their validation and their keys in the Rs, Dp and Pt starter hunt files; an older file that still has them loads, and the keys are ignored.
- 2026-12-15: T2 (#1116): MoveShorthands moves into LevelUpFlow; the HgssBattleOrchestratorEvent/LevelUpFlow type cycle is gone, measures row 10 is 1 (the Games/ root's).
- 2026-12-15: T0 (#1114): open question 8 answered from the printed sites (47, then 46 after the nullable correction); M2's cost and starting count as ruled; the spec is [game-session.md](game-session.md), a draft for the owner.
- 2026-12-15: T0 (#1114), after the orchestrator's review: the "Downcasts" paragraph restated to the printed count; T13 bans the two lists' operations with per-file counts and says what a failed check does; T14's allowed sites follow.
- 2026-12-15: T3 (#1130): the rate inputs are the profile's `RateInputs`; the three R11 lines from `OrchestratorEvent` go; downcasts 46 to 42, 7 in shared code; the clock and Repel question stays on the bot's own reader, not `HgssSession` (game-session.md corrected).
- 2026-12-15: T16 (#1121): `MultiShinyHunterEvent`'s `PhaseStates` document goes through `ShinyStarterStateStore` and `PhaseInfoService`'s `PhaseInfos` through `PhaseInfoStore`, with collection names, filters, updates and the `_t` discriminator unchanged; `R12.txt` deleted, so R12 is an error.
- 2026-12-15: T16b (#1123): `PhaseInfoService`'s live rate inputs (`RecordLive`, `EndLive`, `Seen`) move to `LiveRates` with their own lock, bodies unchanged; the seeding half is dropped because the helpers are static, pure and lock-free, so moving them would only rename call sites.
- 2026-12-15: T15 (#1125) PR 1: the four Pickup stale-timeouts leave `PickupConfig` and `Pickup.json` and become constants in `HgssPickupTakeEvent` (start menu 5 s, party menu 10 s, step 5 s, field free 10 s); an older `Pickup.json` that still has the keys loads, and the keys are ignored.
- 2026-12-15: T15 (#1125) PR 2: `PrimoEggConfig.HatchStaleMs` leaves the config and `PrimoEgg.json` and becomes the 30 s constant `HgssPrimoEggEvent.HatchStale`; an older `PrimoEgg.json` that still has `hatchStaleMs` loads, and the key is ignored.
- 2026-12-15: T15 (#1125) PR 3: `StaticEncounterConfig.CutsceneStaleMs` leaves the config and `StaticEncounter.json` and becomes the 200 s constant `HgssStaticEncounterEvent.CutsceneStale`; the config still refuses unknown keys, so an older `StaticEncounter.json` that still has `cutsceneStaleMs` is refused at Run with a message naming the file and the key.
- 2026-12-15: T15 (#1125) PR 4: `LaunchReadyTimeoutMs` and `StarterReadTimeoutMs` leave `StarterHuntConfig` and the three starter files and become the constants `StarterHuntEvent.LaunchReady` (240 s) and `StarterRead` (20 s); `BattleWaitTimeoutMs` becomes one constant per flavor, `RsStarterHuntSteps.BattleWait` (30 s, also the RS save's start-menu wait) and `DpptStarterHuntSteps.DpBattleStale` (60 s) and `PtBattleStale` (90 s); an older starter file that still has the keys loads, and the keys are ignored. T15's nine settings are done.
- 2026-12-15: T13b added for #1024 (the owner wants it fixed in the refactor or after; placed by the plan session's ruling); T8 leaves the arrival test alone.
- 2026-12-15: T4 (#1131): the Repel message is the profile's question, the two slots `IsRepelMessage` and `CloseRepelMessage`; downcasts 42 to 41, 5 in shared code.
- 2026-12-15: T5 (#1132): the battle read and the foe-block request move from `PokemonStateReader` to statics on `HgssFieldSystemStateReader` until T8, bodies and log texts unchanged; `HgssBattleOrchestratorEvent`'s foe wait builds its request there; the R11 line `PokemonStateReader -> HgssPointerService` goes; downcasts stay 41, 4 in shared code; type-level cycles inside Games/ stay 1.
- 2026-12-15: T6 (#1133): the Headbutt encounter is the profile's `CreateHeadbuttEncounter`, HGSS only; `OrchestratorEvent` names no flavor type and `R11.txt` is empty; `WildStartRefusal` waits for T18; downcasts stay 41, 4 in shared code.
- 2026-12-15: T7 (#1137): R9, R10, R11, R12 and R19 are errors with no baseline; `Rule_IsAnError` fails on a finding or on a baseline file for any of them, and `R9.txt`, `R10.txt`, `R11.txt` and `R19.txt` are deleted, so no dependency rule has a baseline.
- 2026-12-15: T8a (#1138): `HgssSession` holds the one HGSS table (moved from `HgssProfile`, a type cycle otherwise), `FoeBlocks` and the battle read; the navigator builds one per run and its 12 casts go, its table questions staying statics given `session.Addresses`; the battle event and `LevelUpFlow` build one at the call until T9; downcasts 41 to 27, 4 in shared code, 6 in the profile files; type-level cycles inside Games/ stay 1. The clock and Repel question is T8b.
- 2026-12-15: T8b (#1138): `HgssSession.ReadClockAndRepelAsync` over the session's own reader answers the plan and Primo; `HgssProfile`'s `RateInputs` asks the bot's own reader, M2's seventh profile cast, so a wild decision stays at one chain read once the roamer offset is learned; the reader's static and its cast go; the call that learns the offset reads the Repel steps with one more request, so the first read on any reader has them (the one behaviour change); `Measures_ArePrinted` no longer prints baseline lines, every rule it judges being an error; downcasts stay 27, 4 in shared code, 7 in the profile files.
- 2026-12-15: T9 (#1140) first commit: the battle event builds one `HgssSession` per run and passes it to its reads and to `LevelUpFlow`; Headbutt, Pickup, Togepi and the old starter take their table from a session; downcasts 27 to 23, 4 in shared code, 7 in the profile files.
- 2026-12-15: T9 (#1140) second commit: `HgssSession.ReadTrainerIdAsync` is the one trainer-ID read, called by `BotService` and Primo, whose failure no longer names the status and hop; Primo and the plan each hold one session for the clock; downcasts 23 to 21, 3 in shared code, 7 in the profile files; raw memory reads outside `Games/` and `Emulators/` 6 to 5.
- 2026-12-15: T9 (#1140) soft-reset PR: the HGSS soft reset is two halves on `HgssSession`, `SoftResetAsync` and `ContinueFromIntroAsync`; Primo throws the intro's stop and Static returns it after its summary wait between the halves; same macros, deadlines and order; R2 `HgssPrimoEggEvent.cs` 3 to 1, `HgssStaticEncounterEvent.cs` 5 to 3, `HgssSession.cs` 2, the sum 69 to 67; downcasts 21 to 20, 3 in shared code, 7 in the profile files, the 10 left all RS.
- 2026-12-15: T10 (#1141) first commit: `IBot.GameCode` (the ROM's game code; `FakeBot`'s is init-settable, null by default) and `RsSession` with `Addresses` (`RsPointerService.For(bot.GameCode)`) and `ReadScriptStateAsync`; the navigator's three casts and its Repel pattern on `bot.Addresses` go; downcasts 20 to 16, 3 in shared code, 7 in the profile files.
- 2026-12-15: T10 (#1141) second commit: the RS battle event, the Pickup visit, the starter steps and Wishmaker take their table from `new RsSession(bot).Addresses`, Wishmaker changing only there; downcasts 16 to 10, 3 in shared code, 7 in the profile files, 0 in other flavor files (M2 met outside `BotService`).
- 2026-12-15: T10b (#1141): `StarterHuntEvent`'s launch-ready read is `IStarterHuntSteps.ProbeMemoryAsync` (RS and DPPt) and its party diagnostic moves to `PokemonStateReader.DescribePartyMemoryAsync(bot)`, body unchanged; raw memory reads outside `Games/` and `Emulators/` 5 to 0, `bot.Addresses` outside `Games/` in 2 files.
- 2026-12-15: T17 (#1147), reduced by the plan session's ruling: `BattlePositions` and `GameFlavor` deleted, `GameState`'s members ordered general first; the split not done (R19 keeps the wild state out of `BotEvents/WildEncounter/`; the split was about 730 lines over about 33 files, 34 members to 7 plus a 26-member second record and about 50 `state.Wild!` binds, and every wild part would still take `GameState`); #866's carry closed as decided; `GameState` 34 to 32 public members, M6's target not met by decision.
- 2026-12-15: T18 (#1149) groups 1 and 2: the milestone statics move to `Milestones/` (`NoHuntYet`, `StaticChoiceRefusal`, `StaticLocations` and `StaticLocationFor` on `Milestone`, `AnchorTileStop` on `MilestoneFile`, `CrossCheckTrainerId` and its three sentences on `HeadbuttTrees`, `OffFileRefusal` on `PhaseInfoService`), bodies unchanged; `WithFormMetadata` leaves `PhaseMetadataController` for `PhaseInfoService` and writes under `phasesLock`; the profile slots `WildStartRefusal` (RS) and `ReadTrainerId` (HGSS) replace `BotService`'s object-ID cast and its `HgssSession` call; downcasts 10 to 9, 3 to 2 in shared code; `BotService.cs` 1,387 to 1,343 lines.
- 2026-12-15: T18 (#1149) groups 3 and 4: the Wild and Chained starts with every refusal they make, and the anchor and tree requests, move to `BotEvents/WildEncounter/WildStart.cs`, bodies, texts, order and log texts unchanged; each start takes a `HuntStart` (`BotEvents/NewEventArguments.cs`: the arguments, the bot, the provider, the refresh and the logger) and returns the event, its state and its name, and `BotService.StartAsync` writes the entry and calls the runner, so a refused start writes nothing and no start takes the gate; `BotService` keeps 4-line wrappers for the two requests; `BotService.cs` 1,343 to 867 lines; GetRequiredService below `BotControl/` 84 to 97, downcasts unchanged (9, 2 in shared code).
- 2026-12-15: T18 (#1149) groups 5 and 6: the Togepi, Primo and Static starts with their refusals move to their event files in `Games/Hgss/` (`StartTogepiEggAsync`; `StartPrimoEggAsync`, `EnsurePartyHasRoomForEggAsync` and `ReceivedEggRefusal` on `HgssPrimoEggEvent`; `StartStaticEncounterAsync`, `StaticEncounterRefusalAsync` with its constants and `StaticWalks` on `HgssStaticEncounterEvent`), and the plan start with `StaticStepAsync` and `RefusedAsStepAsync` to `HgssPlanEvent`; `PlanEventName` becomes `Plan.EventName`; each start runs through `BotService.StartAsync`, bodies, texts, order and log texts unchanged; `is HgssPlanEvent` stays in `BotService` and M2 names it; `BotService.cs` 867 to 618 lines.
- 2026-12-15: T18 (#1149) groups 7, 8 and 9: the Wishmaker start moves to `WishmakerJirachiEvent.StartWishmakerJirachiAsync` with its ROM filter as `WishmakerJirachiEvent.Roms`, and `GameFilter` moves down to `GameIdentity/RomInfo.cs`; the RS and DPPt starter start moves to `MultiStarterHuntEvent.StartShinyStarterHuntAsync` and the HGSS one to `MultiShinyHunterEvent.StartHgssStarterHuntAsync`, bodies, texts and order unchanged; `HuntStart` gains the position, the slots' entry names and the entry's capability check; `EventRegistration.Create` becomes `Start`, a `Func<HuntStart, ...>` that takes no `BotService`, null for the three actions slot control runs by name, and one `BotService.StartAsync` writes the entry for per-bot and owning hunts alike (the HGSS starter's entry now carries its state). The Wishmaker check failed (a wild hunt's name is its milestone, and `EventName` outlives `Event`), so its refusal stays in slot control as a type test and M2 names it. `BotService` 618 to 509 lines, M7 closed at about 490 by decision; flavor downcasts in shared code 2, unchanged; GetRequiredService below `BotControl/` 102 to 111.
- 2026-12-15: T19 (#1156) group G1 only: the types the container builds stop taking `IServiceProvider`; `BotFactory` takes `ILoggerFactory` and the shared `BizHawkReaderWriterLock` and passes settings, lock and logger to `BizHawkApiHawkLauncher`; `HgssBattleOrchestratorEvent` takes `ILogger<LevelUpFlow>`; `MultiShinyHunterEvent` drops the provider and passes the ROM folder to `HgssCreateSaveEvent`; logger categories unchanged; GetRequiredService below `BotControl/` 111 to 103. G2 to G4 and D5 wait for the plan session's ruling.
