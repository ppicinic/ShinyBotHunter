# Agent Readiness, Phase 4: Layout Moves and One Dependency Direction

Status: In progress; shape and task order approved by the plan session on 2026-12-14
Last updated: 2026-12-14
Related: [Agent readiness plan](../plans/2026-12-agent-readiness.md) (Phase 4, "Source layout", "How we will know it worked"), [Phase 2 feature doc](agent-readiness-2-cleanup.md) ("Deferred to Phase 4 by R19"), [Phase 1 feature doc](agent-readiness-1-checks.md) (baseline mechanics), [Feature workflow](feature-workflow.md), [Engineering principles](../engineering-principles.md)

## Summary

Phase 4 of the agent readiness plan, run before Phase 3. The plan is the design: the order table, the target tree, the move map and the changes U1 to U10 are in its "Source layout" section and are not repeated here. This doc says how the phase is cut into tasks, how a move PR is checked, how the baselines behave when a file changes folder, and what is run on the emulator. Where the two disagree, fix the plan.

Outcome: every backend folder has a place in the one order, and `Service/`, `Context/`, `Util/`, `Bot/`, `Scripts/` and `Tools/` are gone. The R19 baseline holds no `legacy` line. What stays backward is only what the plan gives to Phase 3 task 3.1 (U9), so task 4.11, which turns R19, R10 and R11 into errors, is not part of this feature.

Branch: `feature/agent-readiness-4-layout`, from `main` at `b22358f0`.

## Requirements

| ID | Requirement | Plan task |
|---|---|---|
| L0 | One script prints every row of the plan's "How we will know it worked" table from the compiled code; today's numbers are written into the plan before any move | 4.0 |
| L1 | U1, U2, U3, U4, U5 and U8 are done, each in its own PR, before the move that needs it | 4.1 |
| L2 | `GameIdentity/` exists; `Context/` and `Util/` are gone; `Direction`, `GraphService`, `BoulderData` are in `Pathfinding/`; `RateInputs` is in `Milestones/` | 4.2 |
| L3 | The low half of `Service/` is in `Pokemon/`, `Pokedex/`, `Persistence/`, `Discord/`, `Milestones/` and `Dashboard/`, with the file splits the move map names | 4.3 |
| L4 | `Bot/` is gone; `Games/` holds the running game and the hunt contracts and uses nothing in `BotEvents/` except `StarterHuntEntry -> NewEventLegArguments`, which U6 closes after T12; the two Gen 4 parsers are renamed | 4.4 |
| L5 | Each flavor's files are in `Games/Hgss/`, `Games/Rs/`, `Games/Dppt/`; the six unprefixed HGSS events carry the `Hgss` prefix; `R13.txt` is empty | 4.5 |
| L6 | `BotEvents/` holds `WildEncounter/`, `StarterHunt/`, `Plans/`, the shared targets and the request records; `BotEvents/Factories/` is gone; U6 is done | 4.6 |
| L7 | U7 is done; `Service/` is gone; `BotControl/` exists and nothing below it uses it | 4.7 |
| L8 | `Scripts/` and `Tools/` are merged into `Generators/`; `R9.txt` stays empty | 4.8 |
| L9 | The four admin tab files are in `components/admin/`; `PhaseEditorTab` is `MilestoneEditorTab`; the QA specs that break their prefix are renamed | 4.9 |
| L10 | U10: `PhaseMetadataController` and `BotController` hold routing and mapping only | 4.10 |
| L11 | The four placements "Deferred to Phase 4 by R19" in the Phase 2 feature doc are made, each in its own PR after the move that gives its folder a rank | Phase 2 carry |
| L12 | The measures are taken again on the feature tip and written into the plan beside the first numbers | plan, "Sequence" |

Not in this feature: task 4.11 and U9 (they need Phase 3 task 3.1), every Phase 3 refactor, and any change to what a hunt does other than L11's three wait conversions.

## How a move PR is built and checked

A move PR is two commits, in this order, and nothing else:

1. **The move.** `git mv` only, plus the file splits the move map names for that task. The code still builds, because C# ignores folders. Check: `git show --stat -M100% <commit>` lists every moved file as a rename at 100%; a split file is the one exception and is named in the plan comment.
2. **The names.** `namespace` lines in the moved files and `using` lines (plain, alias and `using static`) and partly qualified names everywhere else. Check: every changed line in `.cs` files is a `namespace` line, a `using` line or a qualified name the plan comment lists.

A rename the move map asks for (the two Gen 4 parsers, the six HGSS events) is a third commit of its own, with the tests that name the type.

The reviewer runs those two checks from the diff and does not need a build. The coder runs `ci-local` once, on the PR tip.

**Size.** A move PR is over ten files by its nature, and its `using` changes reach most of the backend and tests. Rule 11's tripwire is read here as "one row of the move map per PR, or one target folder where the plan says so". A move PR that needs a behaviour change to build stops and reports; that change is a U task that should have merged first.

**One coder at a time.** Every move PR edits `using` lines across the backend and the tests, so no two move PRs have disjoint file lists. Moves run in sequence, one coder building at a time. In parallel with a move: only 4.0, 4.9 and a docs task, which touch no backend `.cs` file.

**What each move PR also updates** is the plan's list ("What a move PR must update"): the guide's `Derived from` headers, `system-overview.md`, the repo map in `AGENTS.md`, `engineering-principles.md`, the area globs in `qa-automation.md`, the path comments in the dashboard's `types/api.ts`. Decisions, research, reviews, finished plans and the Implemented feature docs of Phases 1 and 2 are history and keep the old paths.

**EF.** `Persistence/PostgreSQL/` and `Migrations/` do not move. The per-PR check is from the diff: no file under either folder changes except `using` lines. `dotnet ef migrations has-pending-model-changes` runs once, on the feature tip, by the orchestrator, and only if the source shows that the design-time path builds no host that touches Mongo (the production Mongo rule). If that cannot be shown, the command is not run and the check is the diff alone: no change under either folder beyond `using` lines, and the snapshot file byte-identical to `main`'s; the doc then records that as the check.

## Baselines when a file changes folder

- **`R19.txt`** has 669 lines today: 644 `R19 legacy A -> B` and 25 ranked `R19 A -> B`. When a file leaves a legacy folder, each of its `legacy` lines either goes (the reference now points forward) or the same type pair is now a ranked backward reference. For the second case the line is rewritten without the word `legacy`: the same crossing under its true name, a hand edit, named pair by pair in the plan comment. No type pair that is not in the baseline today may appear. The conditions, set by the plan session on 2026-12-14:
  - (a) the same type pair only, named pair by pair in the plan comment, each with the U change that closes it (U6, U7, U9 or U10);
  - (b) a relabelled or R11 line that no U change covers stops the PR and is reported to the plan session; it is not added;
  - (c) the total of `R19.txt` plus `R11.txt` lines falls in every move PR, and the reviewer checks (a) from the diff;
  - (d) on the tip, what remains in `R19.txt` and `R11.txt` is U9's references only, and the count is written into the plan beside the plan's 7.
  - (e) a new `R19 legacy A -> B` line is allowed only for a reference that already exists in the code and that R19 could not see because both ends shared a legacy folder: one of A, B leaves that folder in this PR and the other still sits in it. The pair must point forward in the final order; a newly visible pair that is backward there is a real crossing, stops the PR and goes to the plan session with the U change that would close it, or the fact that none does. The plan comment names each pair and the later task whose move removes it, and the pair is entered in "Legacy lines made visible" below. The reviewer's check that commit 2 changes only `namespace`, `using` and listed qualified names is what proves the PR added no reference, and the review says so. When the removing task merges, its reviewer checks the listed pairs are gone. (Plan session, 2026-12-14.)
  - (f) a `legacy` line may become a ranked backward line for the same type pair when a named later move PR in this feature closes it. It is entered in the table below (pair, the PR that relabelled it, the task that removes it); the removing task's reviewer checks it is gone; the table is empty on the tip. A pair that only a code change could close is still under (a) and (b).
- **`R11.txt`, `R12.txt`** are type pairs without paths and do not change on a move. A reference from shared code to a flavor type that was an `R19 legacy` line becomes visible to R11 when the flavor type lands in `Games/<flavor>/`; it is added to `R11.txt` under the same rule as above (same pair, named in the plan comment), and belongs to U9.
- **`R13.txt`** lists paths of flavor-named files outside `Games/<flavor>/` and `Generators/`. Lines go as files move; it is empty after 4.5.
- **`R17.txt`** is keyed by file name without a path, so a move does not touch it. A split, or a method that moves to another file with its comment, moves comment lines from one key to another: the receiving key is raised by hand by exactly the lines that left the other key, the plan comment names both, and the reviewer checks that the sum did not rise.
- **`Scripts/warning-baseline.json`** keys R1, R2 and R5 by file path. A moved file's key is renamed by hand with its count unchanged; `-UpdateBaseline` cannot do that, since to it the new path is a file with a limit of 0. The plan comment lists each renamed key, and the reviewer checks from the diff that each renamed key carries the same count and that no other count changed.
- **Stored documents (T5, T9c, T12).** The plan comment lists every moved or split document type, and the reviewer checks from the diff that each class's simple name is unchanged.
- **IDE0130** (namespace matches folder) is at 0 and stays there; it is what proves commit 2 is complete.

## Legacy lines made visible

Pairs added under condition (e), and pairs relabelled backward under condition (f). Empty on the tip.

| Pair | Added by | Removed by |
|---|---|---|
| `BotAndOrEvent -> PokemonState` | T9a (#1062) | T14 (4.7, `EmulatorSlotRegistry.cs` to `BotControl/`) |
| `BotService -> AdminService` | T9f (#1067) | T14 |
| `BotService -> ElectronHub` | T9f (#1067) | T14 |
| `BotService -> HgssPlanEvent` | T11a (#1081), R11 under (f) | T14 |
| `BotService -> HgssPointerService` | T11a (#1081), R11, made visible | T14 |
| `BotService -> HgssPrimoEggEvent` | T11a (#1081), R11 under (f) | T14 |
| `BotService -> HgssStaticEncounterEvent` | T11a (#1081), R11 under (f) | T14 |
| `BotService -> HgssTogepiEggEvent` | T11a (#1081), R11 under (f) | T14 |
| `BotService -> IElectronClient` | T9f (#1067) | T14 |
| `BotService -> MultiShinyHunterEvent` | T11a (#1081), R11 under (f) | T14 |
| `BotService -> NewEventArguments` | T12 (#1088) | T14 |
| `BotService -> NewEventLegArguments` | T12 (#1088) | T14 |
| `BotService -> PhaseInfo` | T9e (#1066) | T14 |
| `BotService -> PhaseInfoService` | T9e (#1066) | T14 |
| `BotService -> PokemonMetadataService` | T9b (#1063) | T14 |
| `BotService -> PokemonPersistenceService` | T9c (#1064) | T14 |
| `BotService -> PokemonState` | T9a (#1062) | T14 |
| `BotService -> PokemonStateReader` | T10d (#1075) | T14 |
| `BotService -> PrimoEggConfig` | T11a (#1081), R11 under (f) | T14 |
| `BotService -> RomInfo` | T7 (#1054) | T14 (4.7, `BotService` to `BotControl/`) |
| `BotService -> RomInfoService` | T7 (#1054) | T14 |
| `BotService -> StaticEncounterConfig` | T11a (#1081), R11 under (f) | T14 |
| `BotService -> StaticEncounterConfig.Entry` | T11a (#1081), R11 under (f) | T14 |
| `BotService -> WishmakerJirachiConfig` | T11b (#1082), R11 under (f) | T14 |
| `BotService -> WishmakerJirachiEvent` | T11b (#1082), R11 under (f) | T14 |
| `EventRegistration -> NewEventArguments` | T12 (#1088), ranked backward under (f) | T14 (4.7, `EventRegistration.cs` to `BotControl/`) |
| `GameFilter -> RevisionSupport` | T7 (#1054) | T14 (the action schema left in `BotDtos.cs` to `BotControl/`) |
| `GameFilter -> RomInfo` | T7 (#1054) | T14 |
| `IElectronClient -> EmulatorState` | T9f (#1067) | T14 (the view records split out of `BotDtos.cs` to `Dashboard/`) |

`R11 BotService -> RsOverworldReader` is a pre-existing R11 line (before Phase 4) that T14 removes, so after T14 `R11.txt` holds U9's seven lines only.

## Tasks

In merge order. "Par" marks a task that may run beside the one above it.

| # | Task | Requirement | Depends on | Notes |
|---|---|---|---|---|
| T0 | Measuring script, baseline numbers into the plan | L0 | none | Extends `Measures_ArePrinted` or a script beside it; no product code |
| T1 | U1: `MaxEmulatorsFor` to its caller | L1 | none | |
| T2 | U3: delete the duplicate `MapLookup` | L1 | in T8 | Folded into T8 at planning (issue 1046 closed). Alone it removes no line and adds four `R19 legacy ... -> MapLookup` pairs, because the four generator files in `Scripts/Maps/` would then use `Pathfinding.MapLookup` across a legacy folder |
| T3 | U2: `RouteSearch` takes its two addresses and the hold macro | L1 | none | Behaviour-neutral, but on the navigation path: in the tip QA |
| T4 | U4: three pure functions onto `MilestoneRows` | L1 | none | 9 files |
| T5 | U5: the three starter state classes to `Persistence/MongoDb/` | L1 | none | Stored documents: class names unchanged, checked in review |
| T6 | U8: `PressConfirmedAsync` to `GameStateWait`, `FinishReturn` to the wild loop | L1 | T10 | On the RS battle and HGSS return paths: in the tip QA. After T10, not before: `PressConfirmedAsync` takes its private `PressAsync` along, which uses `IBot`, and until `IBot` is in `Games/` that would be a new `R19 legacy GameStateWait -> IBot` line. It closes no line today; it prevents two R10 lines when the flavors move |
| T7 | 4.2: the bottom of the order, without `GraphService` and `BoulderData` | L2 | T1, T3, T4 | Widest `using` change (`GameFlavor`); `Constants.cs` split by member |
| T8 | 4.8: `Generators/`, with `GraphService` and `BoulderData` to `Pathfinding/` and U3 | L8, L2, L1 | T7 | Once `Scripts/` is `Generators/` (rank 16), the generator files use `Pathfinding.MapLookup` forward, so deleting the duplicate adds no line. U3 is its own commit |
| T9a to T9f | 4.3: one PR per target folder: `Pokemon/`, `Pokedex/`, `Persistence/`, `Discord/`, `Milestones/`, `Dashboard/` | L3 | T7, T5 | The splits of `IElectronClient.cs`, `PhaseInfoService.cs` and `PokemonStateReader.cs` are in the PR of the folder that receives the split-off types; the view records leave `BotDtos.cs` in T14 |
| T10b, T10c, T10d | 4.4: `Games/` becomes the running game, in three PRs: the hunt contracts (#1077); the Gen 4 parsers with the rename as its own commit (#1078); `Bot/`, `IPointerService` and `PokemonStateReader` (#1075) | L4 | T9 | T10d adds `R19 legacy PokemonStateReader -> HgssPointerService`: an (a) line closed by U9 (Phase 3 task 3.1); it becomes an R11 line at T11a and leaves the legacy table there |
| T11a to T11c | 4.5: one PR per flavor: HGSS, RS, DPPt | L5 | T10, T6 | HGSS event rename as its own commit; docs and guide pages that name the six classes |
| T12 | 4.6: shared hunts grouped | L6 | T11 | `Plan` is a stored document, name unchanged. Relabels `StarterHuntEntry -> NewEventLegArguments` under (a) with U6 as closer. Updates the two QA specs that pin the log category `ShinyBotHunter.BotEvents.OrchestratorEvent` (`hgss-wild-catch-resume.spec.ts:174`, `rs-wild-catch-resume.spec.ts:77`) and corrects the plan's log-category row |
| T12b | U6: `StarterHuntEntry.From` to `MultiStarterHuntEvent` (#1074), directly after T12 and before T13 | L6 | T12 | The method keeps its name |
| T13 | U7: `GameState.BotService` becomes a refresh callback | L7 | T12 | About 10 files; behaviour: the dashboard refresh. In the tip QA with the card watched |
| T14 | 4.7: `BotControl/` | L7 | T13 | `Service/` is deleted in this PR. The view records (`EmulatorState`, `BotMilestones`, `PartySlotInfo`, `TargetType`) split out of `BotDtos.cs` to `Dashboard/` |
| T15 | 4.10: U10, thin controllers | L10 | T14 | The plan validation moves to `BotControl/` here; its tests stay with it. The moved validation keeps its tests |
| T15b | Root files ranked in the checker: `ApplicationSettings` at the bottom, `Startup` and `Program` at the top | L12 | T14 | The 19 `R19 legacy X -> ApplicationSettings` and `X -> Startup` lines can go only once the two have a rank. Every line that turns backward is listed for the plan session before a coder starts |
| T16 | L11a: `PokemonStateReader`'s two retry loops onto the wait primitive | L11 | T10 | Two R1 sites off the ratchet; rule 16 applies; emulator run before merge is not needed, it is in the tip QA |
| T17 | L11b: `WaitForStartMenuAsync` onto `GameStateWait.TryUntilAsync` | L11 | T11b | One R1 site (#973) |
| T18 | L11c: the Gen 3 save gate beside `Gen3SaveFile`; the SaveRAM path rule in one place | L11 | T11b | Three callers today |
| T19 | L11d: the HGSS intro gate's four addresses into `HgssPointerService` | L11 | T11a | Four comment lines, by the owner's ruling |
| T20 | 4.9: dashboard admin tabs and QA spec names | L9 | none | Par with any backend task: no backend file |
| T21 | Measures on the tip into the plan; architecture doc and repo map read once against the tree | L12 | all | Docs only |

About 27 PRs. T1 to T6 are small and run at most two at a time, where their files are disjoint (T1 with T2; T4 with T5). From T7 on, one coder and one build at a time.

**T16 and T17 change a wait (rule 16).** Each plan comment gives, before and after, the timeout, the poll interval and the number of attempts, and the stop sentence. A changed retry rate is a finding, not a detail.

**T19 goes ahead** by the owner's ruling on open question 2 (2026-12-14, his words: "allow the four lines, count can rise"). One provenance line per address, four lines: `HgssPointerService.cs` from 137 to 141 in `R17.txt` and the sum up by exactly four. A second line on any of them is not covered: the wording is cut to fit, or it goes back to the plan session. It stays last; nothing depends on it.

## QA

Per the decision "QA runs once, at the end of a feature": no emulator run per task. A pure move cannot change behaviour, and `ServiceRegistrationTests` catches a registration a move broke. The tasks that touch a path a hunt runs are T3, T6, T13, T16, T17 and T18.

Proposed tip pass, on QA copies only, when the owner is not in a match:

| Scenario | Covers |
|---|---|
| `hgss-route33` | Wild loop, dashboard refresh (T13), start |
| `hgss-wild-catch-resume` hg, and with `QA_START_MENU=open` | Catch check and party reads (T16), park and Resume |
| `rs-wild-catch-resume`, and with `QA_START_MENU=open` | RS battle presses (T6), start-menu wait (T17), Gen 3 save gate (T18) |
| `hgss-nav-heal-return`, `rs-nav-heal-return` | `RouteSearch` arguments (T3), `FinishReturn` (T6) |
| `hgss-static-shiny`, `hgss-primo-egg-shiny` | Static and Primo after the flavor move, the intro gate addresses (T19) |
| `rs-starter`, `dppt-starter-shiny` pt, `hgss-starter-fault` | Starter hunts on three flavors, the Gen 3 save gate, U5's documents |
| `hgss-plan-weekday` hg | Plans after 4.6 and U10 |
| `hgss-milestone-complete` | `IsPhaseComplete` and `FindMilestone` on `MilestoneRows` (T4) |
| `hgss-pickup-take`, `rs-pickup-take` | The Pickup events after their move and the HGSS rename |

Emulator runs happen only when the owner is not in a match.

Gaps, not runs; argued again at the full regression: Headbutt after its move and rename (no staged save); Wishmaker after its move (no staged save, no Sapphire bonus-disc setup); `PartyFull` after U7 moves it to the Primo event, since `hgss-primo-egg-shiny` starts with room in the party and never reaches it, and Togepi does not call it (unit tests only); the refresh after each leg of a Chained Encounter, since no scenario above runs one.

For T13 the run is watched for the Bot Control emulator card (`ReceiveDashboardState`) updating during the hunt, which is what U7 can break. One recording with the milestone card, the Admin UI and the emulator, as for Phase 2.

## Open questions

1. **Relabelled baseline lines (answered: confirmed, with conditions (a) to (d) under "Baselines"; the plan session tells the owner the reading).** The plan says every PR "removes lines from the R19 baseline and adds none". Read literally, a `legacy` line cannot become a ranked line. This doc reads it as "no new type pair" and lets the same pair lose the word `legacy`, or move to `R11.txt`, by a named hand edit. Without that, every such reference would have to be fixed before its file moves, which pulls U9 (Phase 3 task 3.1) in front of Phase 4. For the plan session to confirm.
2. **T19 and R17 (answered by the owner: "allow the four lines, count can rise"; T19 goes ahead with four lines).** The four intro-gate addresses need a provenance comment once they are `HgssPointerService` members, which raises that file's R17 count by four or more lines. R17 only falls. Either the owner rules the rise, as he did for the RS tags, or T19 is dropped and the constants stay where they are. For the owner, through the plan session.
3. **QA spec renames (T20) and old docs (answered: confirmed).** The Implemented feature docs of Phases 1 and 2 name the old spec files. This doc treats them as history and leaves them; the guide and `qa-automation.md` are updated. For the plan session to confirm.
4. **Four ungated presses behind an internal helper (open, for Phase 3 task 3.2).** Four ungated presses in `RsBattleEvent` call `GameStateWait.PressAsync` and are invisible to R2; the helper is `internal`, so a new caller would be too. Since T6 (#1050) its only callers are `GameStateWait.PressConfirmedAsync` and those four sites, and a fifth caller is a review finding in every PR.
5. **Banned IDs that resolve (open, proposed for Phase 5).** A test that every ID in `ShinyBotHunter/BannedSymbols.txt` resolves to a symbol, so a move or rename cannot silently turn a ban off.
6. **Test gap (open).** `HuntPlanTests` stores no plan with `Legs`, so `NewEventLegArguments` has no BSON round-trip test.

## Added

`GameIdentity/` exists as of T7 (#1054); `Generators/`, `Generators/Maps/` and `Generators/Milestones/` as of T8 (#1058), replacing `Scripts/` and `Tools/`. The file `Pokemon/PokemonState.cs` as of T9a (#1062), holding `PokemonState` and `PokemonBattleState` split out of `Service/PokemonStateReader.cs`, as the target tree places them. `Pokedex/` as of T9b (#1063), holding the metadata documents, `MongoDbMetadataDao`, `PokemonMetadataService` and `SmogonDamageService`. The files `Persistence/DashboardConfig.cs` and `Persistence/GamePhase.cs` as of T9c (#1064): the stored dashboard config types split out of `Service/IElectronClient.cs`, and `GamePhase` split out of `Service/PhaseInfoService.cs` as a top-level type; each is its own file so that no R17 key rises. `Dashboard/` as of T9f (#1067), holding `ElectronHub.cs`, `IElectronClient.cs`, `AdminService.cs`, `NotificationService.cs` and `PickupTally.cs`. `BotEvents/WildEncounter/`, `BotEvents/StarterHunt/` and `BotEvents/Plans/` as of T12 (#1088), each from the plan's target tree, and the file `BotEvents/NewEventArguments.cs`, holding `NewEventArguments` and `NewEventLegArguments` split out of `Service/BotDtos.cs`; `BotEvents/Factories/` is gone. Expected: the folder `BotControl/`, from the plan's target tree. T0 added no script: the measures are test output, and the one command is named in the plan's "How we will know it worked". No package, interface, project or config key.

## Changelog

- 2026-12-14: first draft, after Phase 2 merged to `main` in PR 1042.
- 2026-12-14: the plan session's review of `eb979aad`: yes to the shape and order; its conditions on the R19 relabel, the reviewer checks for renamed keys and stored documents, the T16 and T17 plan contents, the EF fallback, three added scenarios and the gap list written in. T19 held for the owner.
- 2026-12-14: T6 (U8) moved behind T10, found at planning: before `IBot` sits in `Games/` the move would add a legacy line. A comment that moves with its method moves its R17 count by a named hand edit, sum unchanged.
- 2026-12-14: U3 folded into T8, with the `GraphService` and `BoulderData` move, found at planning: alone it adds four legacy lines.
- 2026-12-14: T0 done: `Measures_ArePrinted` prints the ten measures, run with `dotnet test ShinyBotHunter.Tests/ShinyBotHunter.Tests.csproj -c Release --filter "FullyQualifiedName~DependencyRulesTests.Measures_ArePrinted" --logger "console;verbosity=detailed"`; the numbers before Phase 4 are in the plan.
- 2026-12-14: condition (e) added by the plan session's ruling, found at planning of T7: a reference inside one legacy folder becomes a visible legacy line when one end moves out; the running table "Legacy lines made visible" added.
- 2026-12-14: the owner's ruling on T19, relayed by the plan session: "allow the four lines, count can rise". T19 goes ahead with one provenance line per address; R17 rises by exactly four when it lands. He did not object to the R11 relabel reading or to condition (e).
- 2026-12-14: two findings from T8's planning, ruled by the plan session. `Generators/` is exempt from R13 by name, as its own commit in T8's PR; the four generator lines leave `R13.txt` there, and L5 stands. The root files get the ranks the plan's order table states in words, in T15b after T14; the outcome "R19 holds no legacy line" stands and is reached by that task.
- 2026-12-14: T7 (#1054) entered the five pairs its move of `RomInfo.cs` and `RomInfoService.cs` out of `Service/` made visible in "Legacy lines made visible".
- 2026-12-14: T8 (#1058): `ShinyBotHunter/Scripts/` and `Tools/` became `Generators/`, `GraphService` and `BoulderData` moved to `Pathfinding/`, U3 deleted the duplicate `MapLookup`, and R13 exempts `Generators/` by name (`R13.txt` 23 to 19). R19 594 to 507, R11 10 to 9, R12 27 to 19; no pair made visible.
- 2026-12-14: T9 planned as six PRs in the order a to f (T9c before T9e and T9f). Condition (f) added by the plan session's ruling, found at planning of T9b: `Gen3PokemonParser -> PokemonMetadataService` (closed by T11b) and `HgssPokemonParser -> PokemonMetadataService` (closed by T10) turn backward when `PokemonMetadataService` reaches `Pokedex/`. The view-record split out of `BotDtos.cs` moves from 4.3 to 4.7 (T14), because in T9f it would make two lines backward until T10 and T14; T9f's PR edits the plan's move map. `GamePhase` becomes a top-level type in T9c: simple name and members unchanged, and the plan session read that no serializer writes its type name.
- 2026-12-14: T9a (#1062): `BattlePokemon.cs`, `IBattlePokemonParser.cs` and `LegalityService.cs` moved to `Pokemon/`, and `PokemonState` and `PokemonBattleState` split out of `PokemonStateReader.cs` into `Pokemon/PokemonState.cs`. R19 507 to 484 (33 removed, 10 made visible and entered in "Legacy lines made visible"), R11 9, R12 19 and R13 19 unchanged; R17 `PokemonStateReader.cs` 16 to 14.
- 2026-12-14: T9b (#1063): the metadata documents, `MongoDbMetadataDao`, `PokemonMetadataService` and `SmogonDamageService` moved to `Pokedex/`. R19 484 to 465, R11 9; three pairs entered under (e), the two parser pairs under (f), and T9a's two `SmogonDamageService` rows removed.
- 2026-12-14: T9c (#1064): `PokemonPersistenceService.cs` and `INotify.cs` moved to `Persistence/`, the stored dashboard config types split out of `IElectronClient.cs` into `Persistence/DashboardConfig.cs`, and `GamePhase` split out of `PhaseInfoService.cs` into `Persistence/GamePhase.cs` as a top-level type. R19 465 to 427 (53 removed, 15 made visible under (e) and entered in "Legacy lines made visible"), R11 9, R12 19 and R13 19 unchanged; R17 `PhaseInfoService.cs` 35 to 34.
- 2026-12-14: T9d (#1065): `DiscordBotService.cs` and `ShinyAlertService.cs` moved to `Discord/`, and the `.editorconfig` CA1031 section followed `DiscordBotService.cs` (R3 still 16). R19 427 to 405 (22 removed, none added), R11 9, R12 19 and R13 19 unchanged; T9b's `DiscordBotService -> PokemonMetadataService` row removed.
- 2026-12-14: T9e (#1066): `PhaseInfoService.cs` moved to `Milestones/`, with `PhaseInfo` and `PhasePokemonInfo` under their simple names. R19 405 to 375 (35 removed, 5 made visible under (e) and entered in "Legacy lines made visible"), R11 9, R12 19, R13 19 and R17 unchanged; the four `PhaseInfoService` rows of T7, T9b and T9c removed.
- 2026-12-14: T9f (#1067): `ElectronHub.cs`, `IElectronClient.cs`, `AdminService.cs`, `NotificationService.cs` and `PickupTally.cs` moved to `Dashboard/`, and the `.editorconfig` CA1031 section followed `AdminService.cs` (R3 still 16); no split, the view records stay in `BotDtos.cs` until T14. R19 375 to 349 (30 removed, 4 made visible under (e) and entered in "Legacy lines made visible"), R11 9, R12 19, R13 19 and R17 unchanged; the fifteen T9f rows of T9c and T9e removed.
- 2026-12-14: T10 planned as three PRs (T10b, T10c, T10d). U6 moves from before T10 to directly after T12 (T12b), agreed by the plan session: today the move would add a pair by a code change, and T10 does not need it; L4 and L6 restated. T10d's `PokemonStateReader -> HgssPointerService` is an (a) line with U9 as closer. From T10 on, each move PR's plan comment lists the pinned namespace strings it changes: a search of `ShinyBotHunter.Qa`, `Scripts` and `PokemonDashboard/src` on `a5d011fc` finds two, both `ShinyBotHunter.BotEvents.OrchestratorEvent`, both still true until T12.
- 2026-12-14: T10b (#1077): `IBotEvent.cs`, `GameState.cs`, `ITarget.cs`, `StarterHuntConfig.cs` and `StarterHuntEntry.cs` moved to `Games/`, which breaks the `GameProfile` to `IBotEvent` and `GameState` cycle. R19 349 to 345 (the four ranked `GameProfile ->` lines removed, none added), R11 9, R12 19, R13 19 and R17 unchanged; no pair made visible.
- 2026-12-14: T10c (#1078): `HgssPokemonParser.cs` and `HgssBattlePokemonParser.cs` moved to `Games/`, then renamed `Gen4PokemonParser` and `Gen4BattlePokemonParser` (with `Gen4PokemonParserTests`) in a commit of their own; `Service/BattlePokemonParser/` is gone. R19 345 to 339 (6 removed, none added), R13 19 to 17, R11 9, R12 19 and the R17 sum unchanged (one key renamed); the two `HgssBattlePokemonParser` rows of T9a and the (f) row `HgssPokemonParser -> PokemonMetadataService` of T9b removed. Pinned namespace strings changed: none.
- 2026-12-14: T10d (#1075): `Bot.cs`, `BotFactory.cs`, `IBot.cs`, `IPointerService.cs` and `PokemonStateReader.cs` moved to `Games/`, and the `.editorconfig` CA1031 section followed `Bot.cs` (R3 still 16); `Bot/` is gone, `Service/Pointers/` keeps `HgssPointerService.cs` and `RsPointerService.cs` until T11a and T11b. R19 339 to 232 (113 removed, 6 added: five made visible under (e), and `PokemonStateReader -> HgssPointerService` under (a), closed by U9), R11 9, R12 19, R13 17 and R17 unchanged; three `warning-baseline.json` keys renamed with their counts; T9a's four `PokemonStateReader` rows removed. Pinned namespace strings changed: none.
- 2026-12-14: T6 (#1050, U8): `PressConfirmedAsync` and its helper `PressAsync` moved from `RsBattleEvent` to `Games/GameStateWait.cs`, and `FinishReturn` and `ClearNavigation` from `NavigatorEvent` to `OrchestratorEvent`, bodies unchanged; `PressAsync` and `ClearNavigation` widened from `private` to `internal`. R19 232, R11 9, R12 19 and R13 17 unchanged; the R2 key `RsBattleEvent.cs: 1` became `GameStateWait.cs: 1`; R17 `RsBattleEvent.cs` 68 to 66, `GameStateWait.cs` 7 to 9, `NavigatorEvent.cs` 63 to 62, `OrchestratorEvent.cs` 35 to 36, sum 3,966. Open questions 4 and 5 added by the plan session's ruling. Pinned namespace strings changed: none.
- 2026-12-14: #1059 (run between moves, not a move): the species and data labels removed from `PokemonNames.Names`, `HoennInternalIndicesMapToNationalDex` and `RsPickupMember_IsTheSpeciesInItsSlot`, comments only (DLLs byte-identical); R17 sum from 3,966 to 2,796.
- 2026-12-14: T11a (#1081): `HgssPointerService.cs`, `HgssRates.cs`, the HGSS events and configs and `HgssShinyStarterEventFactory.cs` moved to `Games/Hgss/`, then `BattleOrchestratorEvent`, `NavigatorEvent`, `HeadbuttEncounterEvent`, `PickupTakeEvent`, `PlanEvent` and `CreateSaveEvent` renamed with the `Hgss` prefix (with four test classes) in a commit of their own; `Service/Pointers/` keeps `RsPointerService.cs` and `BotEvents/Factories/` keeps `EncounterParams.cs`. R19 232 to 200 (36 removed, the four lines of the renamed classes re-entered under their new names), R11 9 to 18 (4 removed, 13 added: `OrchestratorEvent -> HgssPointerService`, `RunEncounterEvent -> HgssPointerService`, `PokemonStateReader -> HgssPointerService` and `OrchestratorEvent -> HgssHeadbuttEncounterEvent` under (a), closed by U9; the nine `BotService ->` lines entered in "Legacy lines made visible" with T14 as remover), R13 17 to 9 (no HGSS line left), R10 0, R12 19; R17 and `warning-baseline.json` keys renamed with their counts (R17 sum 2,796); T10d's three `HgssPointerService` and `PokemonStateReader` rows removed. Pinned namespace strings changed: none.
- 2026-12-14: T11b (#1082): `RsPointerService.cs`, `RsRates.cs`, `Gen3SaveFile.cs`, `RsStartMenuService.cs`, `Gen3PokemonParser.cs`, `RsBattleEvent.cs`, `RsNavigatorEvent.cs`, `RsPickupTakeEvent.cs`, `WishmakerJirachiEvent.cs` and `WishmakerJirachiConfig.cs` moved to `Games/Rs/`, no rename; `Service/Pointers/` is gone. R19 200 to 170 (30 removed, none added), R11 18 to 19 (3 removed, 4 added: `OrchestratorEvent -> RsPointerService` and `RunEncounterEvent -> RsPointerService` under (a), closed by U9; `BotService -> WishmakerJirachiConfig` and `BotService -> WishmakerJirachiEvent` entered in "Legacy lines made visible" with T14 as remover), R13 9 to 1 (`DpptSaveFile.cs` left for T11c), R10 0, R12 19, R17 unchanged; five `warning-baseline.json` keys renamed with their counts; T9b's (f) row `Gen3PokemonParser -> PokemonMetadataService` and T10d's two `RsPointerService` rows removed. Pinned namespace strings changed: none.
- 2026-12-14: T11c (#1083): `DpptSaveFile.cs` moved to `Games/Dppt/`, no rename. L5 is met: each flavor's files are in its folder, the six HGSS events carry the `Hgss` prefix, and `R13.txt` is empty (1 to 0). R19 170 to 167 (3 removed, none added), R11 19, R10 0, R12 19, R17 and `warning-baseline.json` unchanged; no pair made visible. Pinned namespace strings changed: none.
- 2026-12-14: T12 (#1088): `OrchestratorEvent.cs`, `ChainedOrchestratorEvent.cs`, `SpinEncounterEvent.cs` and `RunEncounterEvent.cs` moved to `BotEvents/WildEncounter/`; `MultiStarterHuntEvent.cs`, `StarterHuntEvent.cs`, `StarterSaveFiles.cs`, `StarterHuntGameState.cs` and `StarterHuntStateStore.cs` to `BotEvents/StarterHunt/`; `HuntPlan.cs` and `MongoHuntPlanDao.cs` to `BotEvents/Plans/`; `EncounterParams.cs` to the `BotEvents/` root, so `BotEvents/Factories/` is gone; `NewEventArguments` and `NewEventLegArguments` split out of `BotDtos.cs` into `BotEvents/NewEventArguments.cs`. No rename; stored documents keep their simple names. R19 167 to 151 (20 removed, 4 added: `StarterHuntEntry -> NewEventLegArguments` under (a), closed by U6 in T12b; `EventRegistration -> NewEventArguments` under (f) and the two `BotService ->` request-record lines under (e), all three removed by T14), R11 19, R10 0, R12 19, R13 0; R17 `BotDtos.cs` 12 to 9 and `NewEventArguments.cs` 3, sum 2,796; two `warning-baseline.json` keys and the `.editorconfig` CA1031 section renamed with their counts. By the plan session's ruling the plan validation stays in `PhaseMetadataController` and moves to `BotControl/` in T15 (U10), since it reads the event registry and the action schema, which rank above `Plans/`; T12 and T15 rows say so. Pinned namespace strings changed: `ShinyBotHunter.BotEvents.OrchestratorEvent` to `ShinyBotHunter.BotEvents.WildEncounter.OrchestratorEvent` in `hgss-wild-catch-resume.spec.ts`, `rs-wild-catch-resume.spec.ts` and two guide pages.
- 2026-12-14: T12b (#1074): U6 done. `StarterHuntEntry.From` and its private `IsGameName` moved, text unchanged and name kept, from `Games/StarterHuntEntry.cs` to `MultiStarterHuntEvent` in `BotEvents/StarterHunt/`; the record stays in `Games/`, whose only remaining line into `BotEvents/` is `EventRegistration -> NewEventArguments`, removed by T14. R19 151 to 150 (`StarterHuntEntry -> NewEventLegArguments` removed, none added; its row leaves "Legacy lines made visible"), R11 19, R10 0, R12 19, R13 0; R17 `StarterHuntEntry.cs` 3 removed and `MultiStarterHuntEvent.cs` 25 to 26 (the comment above the method moved with it), sum 2,796 to 2,794; `warning-baseline.json` unchanged. The plan's modules table now puts plan validation under `BotControl/`, not `BotEvents/Plans/`, matching the T12 ruling (moved by 4.10, U10). Pinned namespace strings changed: none; `dppt-starter-refusals.spec.ts` and `qa-automation.md` name `MultiStarterHuntEvent.From`.
- 2026-12-14: T16 (#1091): `PokemonStateReader`'s two retry loops onto `GameStateWait.TryUntilAsync` at 100 ms. The foe loop keeps its 2 s and returns null, now with a Warning naming the last read; the box-slot re-read gains a 2 s bound per slot, then `PartyReadUnavailableException`, and takes the hunt's token (`OrchestratorEvent`'s catch check passes it). The R1 key `PokemonStateReader.cs: 2` leaves `warning-baseline.json`; R17 and the dependency baselines unchanged. Open question 6 added by the plan session's ruling.
- 2026-12-14: T18 (#1093): the Gen 3 save gate `TryUntilSavedAsync` moved, text unchanged, from `RsStarterHuntSteps` to `Gen3SaveFile`; the SaveRAM path rule is `GameContext.SaveRamDirectory` and `SaveRamFile`, called by `StarterSaveFiles`, `RsProfile` and `WishmakerJirachiEvent.PathsFor`. R17 `StarterSaveFiles.cs` 16 to 14; no dependency baseline line changed.
- 2026-12-14: T13 (#1096, U7): `GameState.BotService` became `RefreshDashboard`, the `Func<Task>` `BotEventRunner` already takes, called at the same points; `MultiStarterHuntEvent` calls its own state's callback instead of resolving `BotService` and the hub; `PartyFull` moved, body unchanged, to `HgssPrimoEggEvent`; by the plan session's ruling `StaticEncounterRefusalAsync` stays in `BotService` and the static event takes it as a delegate. R19 150 to 142 (the 8 event-to-`BotService` lines removed, none added), R11 19, R10 0, R12 19, R13 0, R17 and `warning-baseline.json` unchanged. Pinned namespace or log-category strings changed: none.