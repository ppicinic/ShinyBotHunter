# Agent Readiness Plan

Status: Draft. Owner decisions of 2026-12-09 and 2026-12-10 are recorded under "Decisions". Phase 6 (query speed) was added 2026-12-10. "Source layout" and Phase 4 were redesigned 2026-12-10 around one dependency direction, and "Module design" was added the same day with Phase 3 extended to match. No questions are open. The owner gave the go-ahead to implement on 2026-12-10; how the work is run is under "Execution". Phases 1 to 5 are merged to `main`, Phase 3's press work (task 3.2) as its own feature, `docs/specs/agent-readiness-3b-presses.md`, on 2026-12-18, and Phase 5 (`docs/specs/agent-readiness-5-tooling.md`) on 2026-12-19. Phase 6 (`docs/specs/agent-readiness-6-query-speed.md`) followed on 2026-12-20. Phase 7 is implemented on `feature/agent-readiness-7-old-hunts`, waiting for the owner's word for `main` (`docs/specs/agent-readiness-7-old-hunts.md`).
Last updated: 2026-12-23
Related: [Count queries spec](../specs/count-queries.md), [Engineering principles](../engineering-principles.md), [System architecture](../architecture/system-overview.md), [Cleanup and hardening plan](2026-10-cleanup-and-hardening.md), [Feature workflow](../specs/feature-workflow.md), [QA automation spec](../specs/qa-automation.md)

## Goal

Make the repo one where a coding agent gets things right because the code and the build leave it little choice, not because it read and followed a paragraph. A correction goes in the strongest place that can hold it:

1. API design that makes the mistake impossible to write.
2. Analyzers, lint rules, types and tests that catch it at build time, with an error message that says what to do instead.
3. Runtime verification the agent can run itself.
4. Prose rules and skills, only for what the first three cannot cover.

Three supporting ideas shape the plan. Agents copy what exists, so old workarounds are removed, not annotated. Modules should be deep: a small interface that hides a lot, so an agent has few ways to hold it wrong. And comments are kept to very few: they go stale, and a comment that explains a workaround helps the workaround get copied.

Nothing here adds a tier, a store or a framework. One dev-only analyzer package is proposed, one more is to be trialled, and logging gains two settings (section "Added, with reasons").

## Scope

In: the .NET backend, the dashboard, the QA specs, the agent instruction files, `Scripts/ci-local.ps1`. Phase 6 adds a separate concern, the speed of the first counts load, at the owner's request (2026-12-10); it depends on nothing in phases 1 to 5 and can be lifted into its own plan file.
Out: new hunts or flavors, behaviour changes to any hunt beyond replacing a timed wait with a state gate, ApiHawk and the BizHawk fork (findings noted, no work planned), the design of the HGSS starter hunt (it checks all three starters per reset and stays its own event; owner, 2026-12-08).

## Decisions

| Date | Decision |
|---|---|
| 2026-12-08 | The HGSS starter hunt stays its own event. Its timed waits and whole-body catch are fixed in place. |
| 2026-12-10 | Scope is the whole roadmap, phases 1 to 5. |
| 2026-12-10 | Logging moves to `ILogger`. Two modes chosen in `appsettings.json`: a development mode that writes to the console in a form that is cheap for an agent and the QA specs to read, and a production mode that writes files to a log directory. The mode and the directory are settings. The file output is a small hand-written provider, not a package. |
| 2026-12-10 | `Task.Delay` is allowed in `GameStateWait` and in the code that launches and exits the emulator, and nowhere else. |
| 2026-12-10 | Flavor-named events move under `Games/<flavor>/`. `BotEvents/` holds shared events only. |
| 2026-12-10 | No new .NET projects. The namespace-dependency check is the enforcement. |
| 2026-12-10 | Path-scoped instructions use nested `AGENTS.md` files so any agent reads them. |
| 2026-12-10 | Comments are cut heavily and new ones are held down by a per-file ratchet plus pattern bans. |
| 2026-12-10 | The backend smoke test brings up its own databases with Docker and tears them down. |
| 2026-12-10 | `PokemonDashboard/Requirements.md` and `PokemonDashboard/docs/MULTI_WINDOW_EXECUTION_PLAN.md` are deleted. |
| 2026-12-10 | Log lines are one JSON object per line in both modes, with fixed field names (level, event, emulator, flavor) on every line. QA checks match on fields, not message text. |
| 2026-12-10 | The comment keep-list in "Comments" is confirmed: four kinds, one or two lines each. |
| 2026-12-10 | The delays around starting and closing emulators stay as delays and move from the two multi-hunt events into the launch and exit code. The launch stagger: As built: not done, ruled kept as design on #972: `MultiStarterHuntEvent`'s `LaunchOrderDelayMs` stays in the event, because each run claims its screen position before its first await and the stagger only makes the windows appear in copy order; see "Sleeps kept" in the [feature doc](../specs/agent-readiness-2-cleanup.md). |
| 2026-12-10 | Query speed: totals come from a counts table in Postgres, updated in the same transaction as the encounter insert. Not Mongo, which cannot share that transaction. The encounter table stays the source of truth and becomes analytical. **Superseded** in part 2026-12-23: [Encounter rows are committed before their counts](../decisions/global.md#encounter-rows-are-committed-before-their-counts). |
| 2026-12-10 | Query speed: no continuous aggregate. The owner's concern is accuracy, and the counts table is exact by construction and faster. |
| 2026-12-10 | Query speed: the encounter table stays a hypertable, moved to monthly chunks. A plain table was measured and is not needed once totals leave it. |
| 2026-12-10 | Layout: the bottom folder is `GameIdentity/`, not `Roms/`, so nothing suggests the repo holds ROM files. `Pokedex/`, `Dashboard/`, `BotControl/` and `Generators/` stand. |
| 2026-12-10 | Layout: the hunt contracts (`IBotEvent`, `GameState`, `EventState`, `ITarget`) move into `Games/` beside the profile. `GameProfile` is not split, so "the profile composes; it does not behave" stands. |
| 2026-12-10 | Layout: events that are HGSS-only in practice move to `Games/Hgss/` and gain the `Hgss` prefix. |
| 2026-12-10 | Reorganisation is not only moving files: modules are refactored where good organisation needs it ("Module design"). Because nobody can be sure in advance it is enough, the work is measured before, after the moves and after the refactors, and the plan is revised against the numbers. |
| 2026-12-10 | Go-ahead to implement, with the rules under "Execution": a feature branch per phase, the orchestrator owns the task breakdown, target review per feature, negotiated QA with a full regression at the end, fail forward, feature freeze. |
| 2026-12-10 | Query speed: the backend compares the counts table with the raw rows in the background at startup (owner: yes). When it finds them out of step, it logs an error naming the rebuild command. It does not rebuild by itself; the operator runs the rebuild. |
| 2026-12-23 | Query speed: a batch's encounter rows are committed first and its counts are updated after, so a failed count never loses an encounter. This replaces the "same transaction" part of the 2026-12-10 row: [Encounter rows are committed before their counts](../decisions/global.md#encounter-rows-are-committed-before-their-counts). |

## Evidence

Measured on `main` at `0ff346e` (2026-12-09) unless a row says otherwise. "Inferred" marks a judgement that was not confirmed by reading every site or by an emulator run. The build and tests were not run for this review.

### What already works

- `Scripts/ci-local.ps1` is one command for build, unit tests, typecheck, lint and the dashboard build.
- 100 hermetic unit-test files, with `FakeMemoryClient` as the model for a fake.
- `Games/GameStateWait.cs` is a real wait primitive: it ends in the state, in cancellation, or in a timeout that names what it saw.
- Deep modules already exist and are the examples to copy: `IGameStateReader` (1 method over 196 to 365 lines per flavor), `IStarterHuntSteps` (8 members over about 880 lines for DPPt), `StarterHuntStateStore`, `MacroRegistry`.
- The dashboard renderer has no direct `fetch`, no `any`, no lint suppressions. The backend has no hand-written warning suppressions and no sync-over-async in production code.

### Problems

| # | Finding | Spread | Example |
|---|---|---|---|
| F1 | Rules are prose only: no `.editorconfig`, no analyzer config, no banned-API list; ESLint is the bare recommended set; QA has no lint or tsconfig | whole repo | `PokemonDashboard/eslint.config.mjs` |
| F2 | `Console.WriteLine` is the logger, against principle 2.10 | 385 lines against 17 `ILogger` calls in 7 files | `Games/Dppt/DpptStarterHuntSteps.cs` |
| F3 | Flavor downcasts and type switches in shared code | 43 sites, 12 in `BotEvents/NavigatorEvent.cs` | `BotEvents/OrchestratorEvent.cs:434-443` |
| F4 | Pointer services are wide address tables | 133, 88 and 29 public members against 15 on `IPointerService`; 15 files in `BotEvents/` read `.Addresses` | `Service/Pointers/HgssPointerService.cs` |
| F5 | `IBot` hands every event raw presses and raw memory | about 35 members; 65 raw `RunMacroString` calls against 19 gated `PressUntilAsync` | `Bot/IBot.cs` |
| F6 | Hand-rolled wait loops beside `GameStateWait` | about 44 (counted 2026-12-08), 4 of them near-copies of the primitive | `BotEvents/HgssEggHatch.cs:137` |
| F7 | Fixed sleeps standing in for a state check | about 56 `Task.Delay` sites (2026-12-08), 32 with bare literals; the R1 analyzer count is 118 calls (2026-12-10), the R1 baseline | `BotEvents/CreateSaveEvent.cs:30,33` |
| F8 | Timing pushed up to config | 31 `...Ms` settings across event configs, 20 knobs in `StarterHuntConfig` | `BotEvents/StarterHuntConfig.cs` |
| F9 | Catch logs `ex.Message` only, then continues | 19 backend sites | `BotEvents/MultiStarterHuntEvent.cs` |
| F10 | Bare `catch { }` | 10 backend sites; two wrap real work | `BotEvents/ShinyStarterEvent.cs:108` |
| F11 | Controller errors in three shapes; `ApiControllerBase` is empty | 12 catches, 28 error returns | `Controllers/PhaseMetadataController.cs:229` |
| F12 | Event config loader copy-pasted | 6 copies | `BotEvents/EggHuntConfig.cs:87` |
| F13 | `GameState` has 37 public mutable members, 5 initialised with `= null!` | passed to every event | `BotEvents/GameState.cs` |
| F14 | `types/api.ts` is hand-synced with C#; the principles say a test checks it and none does | 523 lines, 23 unchecked casts on responses | `PokemonDashboard/src/renderer/src/types/api.ts` |
| F15 | QA helpers redefined per spec | `sleep` in 39 files, `readParty` 16, `readTile` 11, 82 inline backend fetches, 12 identical `waitForTimeout(2000)` | `ShinyBotHunter.Qa/dashboard/hgss-route33*.spec.ts` |
| F16 | Too many comments, and the commonest kind narrates history and requirement IDs | 9.6% of C# lines are comments (about 6,070 lines); about 270 `FR-n` and 51 `#issue` references; 69 section banners | `Service/BotService.cs` |
| F17 | Folder graph is cyclic and the flavor seam is half applied | `Games` references `BotEvents` and `Service` and both reference it back; 23 flavor-named files outside `Games/`; Mongo driver used in 10 files outside `Persistence/`; 13 files in the global namespace | section "Source layout" |
| F18 | Offline generators ship inside the app | `ShinyBotHunter/Scripts/`, 4,285 lines | `Scripts/PokeApiParser.cs` |
| F19 | Instruction files state things that are not true | `qa select --changed` does not exist; "when `ci-local.ps1` exists"; "when `ShinyBotHunter.Qa` exists"; architecture doc has no DPPt | `AGENTS.md:60` |
| F20 | Small dead bits | nested `ShinyBotHunter/ShinyBotHunter.slnx`, stale `<Folder>` items in the csproj, about 25 commented-out lines, 15 TODOs | `Pathfinding/PathfindingService.cs:1177-1181` |
| F21 | `BotService.ResumeAsync` builds its state with the RS profile for any starter hunt | 1 site; harmless today because neither starter event reads it | `Service/BotService.cs:856` |

### Workarounds that became patterns, ranked by copies

| Rank | Pattern | Copies | Where it started and why | Is the cause still there? | Root-cause fix | Task |
|---|---|---|---|---|---|---|
| 1 | Downcast to a concrete flavor type | 43 | The profile lacked a member, so the event reached through | Yes, and it grows with each flavor | Flavor readers that answer questions | 3.1 |
| 2 | Hand-rolled wait loop | ~44 | `GameStateWait` only takes a `GameSnapshot` (inferred from signatures) | Yes for the 4 copies that wait on a tuple; the rest predate the primitive | Make the primitive generic over what it reads | 2.3 |
| 3 | QA local `sleep` and helpers | 39 + 16 + 11 | `driver.ts` defines `sleep` and does not export it | Yes | Export shared helpers from `driver.ts` | 2.8 |
| 4 | `ex.Message`-only catch | 19 | Retry logging in `Emulators/BizHawkClientBase.cs` (2026-06-30) | The copies are unrelated event loops | Log the exception object | 2.2 |
| 5 | Fixed sleep after a press | ~15 | `ShinyStarterEvent`, initial commit, no stated reason | The cursor copies read the byte but re-press on time, not on proof | `PressUntilAsync` | 2.4 |
| 6 | Post-save "safety" sleep | ~14 | Initial commit: emulator closed before the save finished | Newer copies already gate on the save counter (inferred redundant) | One gated save-and-flush | 2.4 |
| 7 | `waitForTimeout(2000)` for SignalR | 12 identical | `hgss-route33.spec.ts`, 2026-10-21 | Yes | Poll the subscription list | 2.8 |
| 8 | Launch settle sleep | ~10 | Initial commit; a later commit called it "a guess" and fixed one site | Yes elsewhere | Launch returns when memory is readable | 2.4 |
| 9 | Bare `catch { }` | 10 | Dispose cleanup in `Bot/Bot.cs` | Fine for dispose; two copies wrap real work | Narrow to dispose; remove the two wide ones | 2.2 |
| 10 | Soft-reset and continue settle | ~9 | Initial commit, 15 s then 4 s | DPPt copies were replaced by gates in #807; the HGSS ones remain | Gate on title-screen state | 2.4 |
| 11 | Event config loader | 6 | `EggHuntConfig`, 2026-08-24 | Not a workaround; plain duplication | One loader | 2.6 |

Helpers and names that make a workaround look official: `WishmakerJirachiEvent.PressAsync(bot, macro, waitMs)`, `MultiStarterHuntEvent.DisposeQuietly`, and the settings `PostSaveDelayMs`, `SaveSettleMs`, `LaunchSettleMs`, `SoftResetDelayMs`. A named or configurable sleep is still a sleep.

### Query speed spike (2026-12-10)

The first counts load of a game takes about 4 s on production today (the backend logs 39xx ms). That time is one stopwatch around four steps run in sequence in `PokemonPersistenceService.LoadGameCacheAsync`: the grouped counts query, the since-last-shiny progress query, the Mongo caught list, and building the tree. The card's "Loading milestone requirements..." text waits on the same call. After the first load a game is served from memory; the only repeating query is the per-hour rate, measured at under 10 ms.

Measured in a throwaway TimescaleDB container (same versions as the September backup), on that backup plus synthetic rows. Production was not touched. All times are for a warm database; they exclude the Mongo read and the backend's first-query startup. Volume assumption from the owner: nine emulators hunting 24/7, about 100 million rows in five years.

One game's first load, both Postgres queries:

| Encounter table | Rows read | Today's queries | Rewritten progress query | Totals from a counts table |
|---|---|---|---|---|
| Daily chunks (today), 165 chunks | 1.5 M | 1.65 s | not measured | not measured |
| Monthly chunks | 1.5 M | 0.96 s | 0.52 s | not measured |
| Monthly chunks | 33 M of 100 M | 15.6 s | 8.1 s | about 0.12 s |
| Plain table, today's index | 33 M of 100 M | 17.8 s | 10.4 s | about 0.04 s |

- Daily chunks cost planning time (about 0.2 s per load at 165 chunks) and a scan per chunk. Merging 165 daily chunks into 7 monthly ones in place took 6 s with the row count unchanged.
- The progress query reads a game's rows about four times. A version that finds each file's last encounter and last shiny by index lookup and counts only the rows after it returned the same rows as today's query on every table tried, in 0.04 s (plain) and 0.12 s (monthly hypertable) at 100 M rows. It needs a shiny-only index, 720 kB at 100 M rows.
- A counts table with one row per game, milestone, file, form and species held 1,008 rows for a game; reading them took 0.15 ms. The owner's estimate of the full size is about 12,000 rows for nine games, 73,000 at most.
- The count update added no measurable time to an insert: 1.6 to 1.8 ms per single-encounter transaction with or without it.
- A deliberate drift of 10,000 uncounted inserts was reported exactly by a check query (1.2 s). After a rebuild and 5,000 more counted inserts, table and raw rows matched on all 15,980 keys.
- Rebuilding the counts table from 100 M rows on the monthly hypertable with today's index took about 20 s cold and 6 s warm. A plain `INSERT ... SELECT` ran without parallel workers (6.8 s against 1.3 s); building beside and swapping avoids that.
- Also measured and not chosen: a continuous aggregate (0.65 s at 100 M, exact with real-time mode on), a compact counts index with grouping statistics (counts query 6.8 s to 0.7 s on a plain table with 6 workers, 1.7 s with 2), and the same on the hypertable (1.0 s once `timescaledb.enable_chunkwise_aggregation` is off for the query).
- Analytics: ranking every shiny by perfect IVs and IV total took 1.9 s cold through the shiny-only index at 100 M rows; a grouped query over all 100 M rows took 4.9 s with 2 workers.

## Execution

Decided by the owner on 2026-12-10.

- **Go-ahead.** The whole plan is to be implemented.
- **One feature branch per phase**, run through [the feature workflow](../specs/feature-workflow.md) by the orchestrator session. The owner merges each feature to `main`.
- **The tasks below are a proposal.** The orchestrator decides the tasks and their scope and may create more or fewer. What binds is each phase's outcome, the "Decisions" table, the target layout, the module table and the measures table.
- **Target review.** The session that wrote this plan reviews each feature branch against those targets and sends the orchestrator what is missing and what to improve. This is on top of the per-task PR reviews, not in place of them.
- **QA.** When to run emulator QA and what to run is argued out between the orchestrator and the plan session, per feature. A full regression QA runs once at the end, on the final tip.
- **Fail forward.** No dry run or prototype. When something turns out wrong, it is fixed with new commits and the lesson is recorded here; commits are not reverted.
- **Feature freeze.** No new feature work starts until this plan is complete. Bug fixes branch from the latest version tag.
- **Afterwards.** When the refactors are done, the repo is swept and reviewed again against the goal. The owner reviews any further proposed changes at that time.

## Phases

Order: 1, 2, 4, 3, 5, 6. Checks first, then the old examples those checks flag, then the layout moves, then the deeper modules on the new layout, then verification tooling and instruction files, then query speed.

Sizes on tasks (S, M, L) are relative only and say nothing about duration.

### Phase 1: Checks on, as warnings, with baselines

Outcome: every rule below runs in `ci-local.ps1` and reports. Nothing fails yet except new violations where a baseline exists. Rule IDs and messages are in "Rules and their messages".

| # | Task | Details | Depends on | Size | Done when | What could break |
|---|---|---|---|---|---|---|
| 1.1 | `.editorconfig` and analyzer settings | Root `.editorconfig` and `Directory.Build.props`; SDK analyzers on; IDE0130 (namespace matches folder) and CA1031 (general catch) as warnings; record the warning count as the baseline | none | S | Build output lists the baseline count | Noisy build output |
| 1.2 | Banned-API list | `Microsoft.CodeAnalysis.BannedApiAnalyzers` with `BannedSymbols.txt` for R1, R2, R5, R6; allowed sites carried in the per-file baseline in `Scripts/warning-baseline.json` (RS0030 is one ID for four rules, so a path exemption cannot separate them); warnings | 1.1 | S | Each banned symbol reports with its message | Nothing at warning level |
| 1.3 | Namespace-dependency check | Trial NsDepCop on net10: can it express R9 to R12 and the folder order of R19, including a child folder ranked above its parent's siblings (`Games/Hgss` above `BotEvents`), and carry our messages? If yes, add it with today's crossings as the baseline. If no, fall back to a Roslyn-based xUnit test over the compiled symbols, not a scan of `using` lines | 1.1 | M | A new cross-folder reference fails the build with the rule's message | A wrong baseline blocks unrelated PRs |
| 1.4 | Repo-rules test | One plain xUnit file: no QA reference in deployable projects (R4); package allowlist (R7); no `#pragma warning disable` or `eslint-disable` outside generated code (R16); flavor-named files live under `Games/<flavor>/` (R13); every command named in `AGENTS.md` and the agent files exists (R14). Each with a shrinking baseline | none | S | Test passes on `main` and fails on a planted violation | False positives on file names |
| 1.5 | ESLint for dashboard and QA | Typed linting and `noImplicitAny: true` for the dashboard; a tsconfig and ESLint config for `ShinyBotHunter.Qa/dashboard`; R8 and R15 as warnings; add both to `ci-local.ps1` | none | M | `npm run lint` reports in both projects | About 230 QA findings to baseline |
| 1.6 | Comment baseline | Repo-rules test records each file's comment-line count (R17) and records a per-file count of the pattern bans (R18) that may not rise | 1.4 | S | The baseline file exists; adding a comment line to any file fails the test | A baseline that is tedious to update; kept to one generated file |
| 1.7 | Correct the instruction files | Remove `qa select --changed`, the "when it exists" conditionals and the stale CI sentence; add DPPt to the architecture doc | none | S | R14 passes with no baseline | Nothing |

Warning baselines (`Scripts/warning-baseline.json`), 2026-12-10:

| Rule | Count | Counted |
|---|---|---|
| R1 (RS0030) | 118 in 35 files | per file |
| R2 (RS0030) | 70 in 24 files (69 in 23 since #952) | per file |
| R3 (CA1031) | 36 | total |
| R5 (RS0030) | 375 | total |
| R6 (RS0030) | 0 | total |
| IDE0130 | 0 | total |
| Dashboard ESLint | 63: `no-misused-promises` 33, `no-floating-promises` 18, `no-unnecessary-type-assertion` 5, `no-base-to-string` 3, `no-unsafe-return` 2, `no-unsafe-argument` 1, `require-await` 1; R8 0 | per rule ID |
| QA ESLint | 216: R15 (`no-restricted-syntax`) 186, `no-explicit-any` 23, `preserve-caught-error` 6, `no-useless-assignment` 1 | per rule ID |

### Phase 2: Clean up the old examples

Outcome: each pattern in the ranked table is gone and its rule is switched from warning to error in the same PR. Any task that replaces a timed wait with a gate is checked on the emulator before merge.

As built: not every pattern is gone and not every rule is an error. Errors: R3 (CA1031 is `error` in `.editorconfig`, its allowed files set back to `warning` and pinned at 16), R15 (ESLint `error`, at 0) and R18 (`R18.txt` is empty, so one new entry fails `ci-local`). Ratchets: R1 at 66 in 17 files, R5 at 67 in its 11 kept files (any other file has a limit of 0) and R17 at 2,797 (3,972 at the Phase 2 merge). RS0030, which reports R1, R2, R5 and R6, stays a warning carried by the ratchet until R2 is gone in Phase 3. Rows 2.3, 2.4, 2.9 and 2.10 say what was not met.

| # | Task | Details | Depends on | Size | Done when | What could break |
|---|---|---|---|---|---|---|
| 2.1 | Dead bits | F20: nested solution file, stale `<Folder>` items, commented-out code, unused usings; each TODO becomes an issue or goes; delete `PokemonDashboard/Requirements.md` and `PokemonDashboard/docs/MULTI_WINDOW_EXECUTION_PLAN.md`. As built: eight TODO lines stay in `Macro/Configs/HGSS/` (two in `switch_pokemon_init.yaml`, one in each of `switch_to_slot_1.yaml` to `switch_to_slot_6.yaml`), kept and tracked on #892 until the switch taps and waits are measured; the deleted "TODO Implement losing our pokemon" is #894, open | 1.1 | S | Net negative lines; build clean | Nothing |
| 2.2 | Catches | `ex.Message` to the exception object at 19 sites; bare `catch { }` kept only around dispose; the whole-body catches in `ShinyStarterEvent.cs:108` and `MultiShinyHunterEvent.cs:144` are narrowed, not removed (see the changelog, 2026-12-11) | 1.1 | S | CA1031 is an error outside its exemptions | Faults that were hidden now surface |
| 2.3 | Generic wait primitive | `GameStateWait.UntilAsync` and `PressUntilAsync` take any read function; delete the 4 copies (`HgssEggHatch`, `HgssStaticStart`, `RunEncounterEvent`); convert the remaining loops one file per PR. As built: not done, missed and held. Polls on `Task.Delay` remain outside the primitive: deferred, `NavigatorEvent.PressThroughScriptAsync` (its own task); held, the polls in `HgssTogepiEggEvent.cs`, `WishmakerJirachiEvent.cs` and the Dolphin files. Each is a pinned per-file R1 count, carried as the named follow-up in "Where wave C ends" and "Deferred to Phase 4 by R19" in the [feature doc](../specs/agent-readiness-2-cleanup.md). `PokemonStateReader.cs`'s two retry loops went onto `TryUntilAsync` in Phase 4 (T16, #1091), and `RsStartMenuService.WaitForStartMenuAsync` (T17, #1092) | 1.2 | L, split per file | No wait loop outside `Games/GameStateWait.cs` and the emulator launch and exit code (not met, as built) | Timing of every converted wait |
| 2.4 | Gated save, launch and soft reset | Save returns when the save counter moves; launch returns when memory is readable; soft reset returns at the title screen. The launch stagger and the shutdown waits move out of the events into the launch and exit code, the one place besides the primitive where a delay is allowed. The launch stagger: As built: not done, ruled kept as design on #972: `MultiStarterHuntEvent`'s `LaunchOrderDelayMs` stays in the event, because each run claims its screen position before its first await and the stagger only makes the windows appear in copy order; see "Sleeps kept" in the [feature doc](../specs/agent-readiness-2-cleanup.md). Apply to the HGSS starter hunt in place, then eggs, static, Wishmaker. Remove each sleep only after an emulator run without it. As built: not done, missed and held. Ranks 5, 6, 8 and 10 are not zero: their sites remain in the held files (`ShinyStarterEvent.cs`, `MultiShinyHunterEvent.cs`, `WishmakerJirachiEvent.cs`, `HgssTogepiEggEvent.cs`), in `CreateSaveEvent.cs`'s 10 s after launch and in `Bot.LaunchAsync`'s 5 s, ruled kept for now on #979. R1 is a ratchet at 66 in 17 files, not an error. Carried as the named follow-up in "Where wave C ends" in the [feature doc](../specs/agent-readiness-2-cleanup.md) | 2.3 | M per hunt | Ranks 5, 6, 8, 10 are zero; R1 is an error (not met, as built) | A lost save if a sleep was load-bearing |
| 2.5 | Controller errors | One exception filter maps `ArgumentException` and `InvalidOperationException` to a 400 with the message; remove the 12 catches; settle one error shape | none | S | Controllers contain no catch | Dashboard code that reads the error body |
| 2.6 | One config loader | The 6 `Load` copies call one loader (meets the three-call-site rule) | none | S | One `JsonSerializerOptions` for event configs | Nothing; covered by the config tests |
| 2.7a | Logging setup | Two modes read from `appsettings.json`: the mode is `ApplicationSettings:LogMode` (`Development` or `Production`) and the directory `ApplicationSettings:LogDirectory`. Both modes write JSON lines to the console with the built-in JSON console formatter; Production also writes dated files to that directory through a small hand-written `ILoggerProvider` (about 80 lines). A file write that fails is reported once on the console and never throws into the caller (as built; see "Logging ledger" in the [feature doc](../specs/agent-readiness-2-cleanup.md)). Both write one JSON object per line with the same fixed fields (level, event, emulator, flavor) | none | M | Both modes run; the guide's configure page documents the two settings | Losing log lines on a crash if the file is not flushed |
| 2.7b | Convert to `ILogger` | Replace the 373 `Console` sites (372 `Console.Write*` lines and the `Console.ReadLine` in `Startup.cs`), not 385, in nine PRs (987 to 995) merged in order in pairs, not one folder per PR: 306 converted (in PRs 987 to 994) and 67 kept in 11 files (the eight generators under `Scripts/`, `Tools/SetupCommands.cs`, `Pathfinding/MapService.cs`, the `Console.ReadLine` in `Startup.cs`); update the QA line matchers in the same PR as the lines they read; "R5 is an error" is built as per-file R5 keys in the ratchet, with RS0030 as `error` in `.editorconfig` waiting for R2 in Phase 3 (as built; see "Logging ledger", "2.7b done (#986)", in the [feature doc](../specs/agent-readiness-2-cleanup.md)) | 2.7a | L by line count, mechanical | No `Console` use outside the 11 kept files (as built) | QA specs that match backend output lines |
| 2.8 | QA shared helpers | `sleep`, `readParty`, `readTile`, `waitForLine`, database helpers and the backend client move to `driver.ts`; the 12 `waitForTimeout(2000)` become a poll. As built: #983 (the backend log reader, PR 985) and #996 in PRs 998, 999, 1003, 1015 and 1026, merged, 1026 as `71ececa2` (the subscription poll for the 12 waits, the 21 kept fixed waits as `settle(ms, reason)` calls, R15 as an error at 0). The five game memory readers (`readTile` in `static.ts`, `dppt-starter.ts` and `rs-wild.ts`, `readParty` in `dppt-starter.ts` and `rs-training.ts`) stay in their game modules as kept sites. PR 1026 defers six conversions: the five `dashboard-themes` settles and `hgss-rates-clock`'s 2-minute wait. `LevelUpFlow`'s move question stays a run with the owner present (see "QA shared helpers (2.8)" and "Open" in the [feature doc](../specs/agent-readiness-2-cleanup.md)) | 1.5 | M | R15 is an error | Only provable by running the QA specs |
| 2.9 | Comment reduction | One folder per PR, comments only, no code edits. Everything goes except the keep-list in "Comments" below; each kept comment is cut to one or two lines. The PR regenerates the ratchet baseline downward. Then R18 is an error. As built: 17 PRs (1000, 1004, 1007, 1008, 1009, 1010, 1011, 1012, 1014, 1016, 1017, 1018, 1020, 1021, 1022, 1023, 1025). The sum of `R17.txt` went from 7,262 to 3,916. The measure was at most half of 7,365, which is 3,682; 3,916 is 234 above it, because the owner ruled on 2026-12-13 that data labels on lookup-table rows and one comment line per pointer-service member are kept, about 1,300 and 257 lines. Missed, and accepted by the owner on 2026-12-13, his words: "accept the count at 3,917" (the count he was given before the last two PRs merged; the final sum is 3,916). No trimming pass and no change to how R17 counts; R17 stays a ratchet at 3,972, after the owner's ruling on the RS and HGSS pointer tags added 56 second lines (feature doc, "Wave D ledger (2.9)"). `R18.txt` is empty, so R18 is an error by the ratchet (see "Wave D ledger (2.9)" in the [feature doc](../specs/agent-readiness-2-cleanup.md)). Owner ruling of 2026-12-14, his words: "i actually think the species and data label comments can be all removed UNLESS there is some mapping thats nonobvious. like RSE has its internal dex to national dex mapping." and, on the two test tables the planner marked unsure, "Remove both"; #1059 removed the labels on three lookup tables and kept those whose mapping cannot be read from the row, so the sum of `R17.txt` is 2,796 and the measure (at most 3,682) is now met | 1.6 | L by line count, split per folder | Comment lines are at or under half of today's count (missed by 234 and accepted, as built); R17 and R18 hold | A dropped comment that held a real memory fact; mitigated by the keep-list and by moving long provenance into the research doc it came from |
| 2.10 | `GameState` construction | The 5 `= null!` properties become `required`. As built: not done, carried. `Profile` is `required` and `BotService` is nullable; `Bot`, `Target` and `Milestone` keep `= null!`, because the starter, Wishmaker, plan and Primo-walk states have no honest value for them; plan task 3.5 was reduced on 2026-12-15 and they stay, so the carry closes as decided, not done (see "Carried to Phase 3" in the [feature doc](../specs/agent-readiness-2-cleanup.md)) | none | S | A half-built `GameState` does not compile (not met, as built) | Test code that builds partial states |

### Phase 3: Deepen the modules

Outcome: each module in "Module design" has the small surface that section gives it. Shared code asks a flavor a question and gets an answer; a hunt cannot send a raw press, read an address or reach for a service it did not declare. This phase runs after Phase 4, so each refactor happens in the module's final home.

| # | Task | Details | Depends on | Size | Done when | What could break |
|---|---|---|---|---|---|---|
| 3.0 | Design the game session surface | A short spec for D1: the gated operations every hunt gets, each flavor's session type and its questions, how a flavor event receives its flavor's type, how `FakeBot` and `FakeMemoryClient` stand in. Reviewed by the owner before 3.1 | Phase 4 | S, a doc | The spec lists every one of the 46 downcasts and 23 raw-press files (43 and 22 when the plan was written) with the operation that replaces it | Getting the surface wrong costs every later task |
| 3.1 | Game session surface, reads | D1 for questions: for each downcast, the question moves to the flavor's session type or reader and is implemented per flavor. `HgssNavigatorEvent` first (12 sites) | 3.0, 2.3 | L, split per event | Zero downcasts; R10 and R11 are errors | Rates, navigation and battle reads per flavor |
| 3.2 | Game session surface, actions | D1 for presses: hunts receive gated operations (press until, save, soft reset, walk). Raw `RunMacroString`, `Tap`, `Hold` and raw memory reads are callable only from `Games/` and `Emulators/`; `IBot` no longer exposes them to hunts. The press primitive presses again on the evidence that the press was dropped, not on a timer: `GameStateWait.TryPressUntilAsync` presses again once `confirm` has passed on the wall clock, which cannot tell "not yet changed" from "dropped" (rule 16) Withdrawn and reinstated by the owner on 2026-12-15 ("Go pretty hard on this in phase 3 or at least some phase now or after"). Shape, by the plan session's ruling from his words that day: macros are primary and are never split to insert gates; the gate goes between macros, on the byte that shows the macro landed; two declared lists are the exceptions ("repeat until" at three sites, "stable macro" by file and macro name with its evidence); R2 is an error with those lists as its allowed sites, or a ratchet at its new low with the remaining sites named. Memory reads stay on `IBot` behind a build error outside `Games/` and `Emulators/` | 3.1 | L, split per event | R2 is an error | Any event still relying on an ungated press |
| 3.3 | Timing owned by the module | Where a gate exists, delete the matching `...Ms` setting and its JSON key; update the guide page for each config. | 2.4 | M | Only poll intervals and deliberate display times remain as settings | A machine that depended on a tuned value |
| 3.4 | Mongo behind stores | The files outside `Persistence/` and `Pokedex/` that use the driver go through a store, following `StarterHuntStateStore` | none | M | R12 is an error | Query shapes; needs the dev database |
| 3.5 | Split `GameState` | D2: a small run record for every hunt; the wild loop's fields move to a state owned by `BotEvents/WildEncounter/`. As built: reduced by the plan session's ruling of 2026-12-15 to deleting `BattlePositions` and `GameFlavor` and ordering the members general first (T17, #1147); the split is not done: R19 keeps the wild state out of `BotEvents/WildEncounter/`; the split was about 730 lines over about 33 files, 34 members to 7 plus a 26-member second record and about 50 `state.Wild!` binds, and every wild part would still take `GameState` | 3.1 | M | The record every hunt receives has about 6 members (not met, by decision: 32) | Resume after a parked shiny reads this state |
| 3.6 | Split `BotService` | D3: start methods and refusals beside their hunts; plan operations to `Plans/`; anchors and trees to `Milestones/`; slot control stays | 4.7 | L, one group per PR | `BotService` is about 300 lines; the registry's start delegate no longer takes a `BotService` | The single lock that orders slot changes must still cover every start |
| 3.7 | Constructor dependencies | D4: events and flavor parts take what they need in the constructor | 3.5, 3.6 | M | No `IServiceProvider` below `BotControl/` (as ruled on 2026-12-16: no type the container builds takes it; per-run events receive it through their start; measures row 9) | `Startup` registrations; a missing registration fails at start, which `ServiceRegistrationTests` catches |
| 3.8 | Operator output, if still needed | D5 | 3.7 | S | Decided from the measures after 3.7 (decided no on 2026-12-16: 20 calls in 15 files, at most three per hunt) | Nothing |
| 3.9 | Measure and revise | Re-run the measures in "How we will know it worked"; rework any module whose number did not move | 3.7 | S | The table's targets are met, or the plan says why not | Nothing |

Task 3.2's R2 inventory includes the four ungated presses in `RsBattleEvent` (BattleAdvance, BattleCursorToRun, the missing steps, BattleConfirm) that call `GameStateWait.PressAsync` since U8 (#1050). R2 counts only that helper's one `RunMacroString`, not its callers; when the four are gated, `PressAsync` goes back to `private` or is banned.

Closed: the type cycle `HgssBattleOrchestratorEvent` and `LevelUpFlow` inside `Games/Hgss/`, existing before Phase 4 (measures row 10), is broken by T2 (#1116), which moves `MoveShorthands` into `LevelUpFlow`.

### Phase 4: Layout moves and one dependency direction

Outcome: every backend folder has a place in one order, nothing points backward except U9's seven references, which stay until U9 (3.1), and the folder names say what is in them. `Service/`, `Context/`, `Util/`, `Bot/`, `Scripts/` and `Tools/` are gone. Design, target tree, move map and the changes U1 to U10 are in "Source layout".

How each task runs:

- Moves are pure: no behaviour change in the same PR, one area per PR, `ci-local.ps1` green after each.
- A move PR is two commits: `git mv` alone (C# still builds, since it ignores folders), then the namespace and `using` changes.
- A code change from the U list is its own PR, before the move that needs it.
- Every PR removes lines from the R19 baseline and adds none.
- Each move PR updates what "What a move PR must update" lists, and checks that EF reports no pending model change.

Sequence: this phase needs only the dependency rule from task 1.3 and runs before Phase 3, so every refactor in Phase 3 happens in the module's final home. The last backward references close with task 3.1. The measures in "How we will know it worked" are taken before this phase starts and again when it ends.

| # | Task | Details | Depends on | Size | Done when | What could break |
|---|---|---|---|---|---|---|
| 4.1 | Small untangling changes | U1 to U5 and U8: move pure functions and types to the folder they belong to; pass `RouteSearch` its addresses; delete the duplicate `MapLookup` | 1.3 | S each, 6 PRs | The 11 references they cover are off the baseline | U5 moves Mongo document classes: names must not change |
| 4.2 | The bottom of the order | `GameIdentity/` created; `Context/` and `Util/` dissolved; `Direction`, `GraphService`, `BoulderData` into `Pathfinding/`; `RateInputs` into `Milestones/` | 4.1 | M | `Context/` and `Util/` are gone; `GameFlavor` is no longer in `Macro/` | `GameFlavor` is used in about 70 backend files and 37 tests, so this is the widest `using` change |
| 4.3 | `Service/`, the low half | Files to `Pokemon/`, `Pokedex/`, `Persistence/`, `Discord/`, `Milestones/` and `Dashboard/`, with the file splits the move map names (`IElectronClient.cs`, `GamePhase`, the state records) | 4.2 | M, one target folder per PR | Those six folders match the target tree | Splitting a file that holds stored documents: class names must not change |
| 4.4 | `Games/` becomes the running game | `Bot/` merged in; `IPointerService` and `PokemonStateReader` in; the hunt contracts moved down from `BotEvents/`; the Gen 4 parsers in, renamed | 4.3 | M | `Bot/` is gone; `Games/` no longer uses `BotEvents/` except `StarterHuntEntry -> NewEventLegArguments`, which U6 closes after 4.6 | The rename of the two parsers touches both flavors' profiles |
| 4.5 | Flavor folders | Address tables, rates, save files and flavor events into `Games/Hgss/`, `Games/Rs/`, `Games/Dppt/`, one flavor per PR. The six unprefixed HGSS events gain the `Hgss` prefix in a separate commit; none is a stored document, and the registry's event names are strings that do not change | 4.4, U8 | M each | R13 passes with no baseline; no flavor uses another | `Startup` registrations, test usings, guide headers, docs that name the old class names |
| 4.6 | Shared hunts grouped | `BotEvents/WildEncounter/`, `StarterHunt/`, `Plans/`; request records to the `BotEvents/` root; `BotEvents/Factories/` removed; then U6 | 4.5 | M | `BotEvents/` holds only hunts that run on more than one flavor | Plans: `Plan` is a stored document, name unchanged |
| 4.7 | `BotControl/` | The rest of `Service/` plus the event registry, with the view records split out of `BotDtos.cs` to `Dashboard/`; U7 first, so events no longer hold a `BotService` | 4.6, U7 | M | `Service/` is gone; nothing below `BotControl/` uses it | U7 changes how the dashboard refresh is triggered: check the cards still update on a real run |
| 4.8 | `Generators/` | `Scripts/` and `Tools/` merged; `CustomLoadZoneMappings` in | 4.2 | S | R9 is an error; the name no longer collides with the root `Scripts/` folder | `Startup`'s setup-command check; guide pages that name the switches |
| 4.9 | Dashboard and QA names | Four admin tab files into `components/admin/`; `PhaseEditorTab` renamed `MilestoneEditorTab`; about 10 QA specs renamed to fit their prefix | none | S | Every admin tab is in one folder; a QA prefix selects a whole area | Docs that name the old files (about 12) |
| 4.10 | Thin controllers | U10 | 4.6, 4.7 | M | U10 moved the plan-name patch, the tree validation and the plan validation; `PhaseMetadataController` still holds `LocationRows`, `WithFormMetadata`, `RowNames`, `IsLocation`, the `GetLocations` sort, the `GetSeed` version check and `PutPlanAsync`'s located set, which are D3's in Phase 3. 'Routing and mapping only' is not met in Phase 4 and is carried (`PhaseMetadataController.cs` 396 to 300 lines, `BotController.cs` 77 to 68) | The moved validation is tested by calling `EventRegistry.PlanError` and `HeadbuttTrees.TreeError` directly (`HuntPlanTests`, `HeadbuttTreesTests`), not through the controller |
| 4.0 | Measures test | `DependencyRulesTests.Measures_ArePrinted` prints the measures in "How we will know it worked" from the compiled code; run once now for the baseline | 1.3 | S | Today's numbers are in the plan | Nothing |
| 4.11 | Close the order | With task 3.1 done (U9), the R19, R10 and R11 baselines are empty and the rules become errors | 3.1, 4.7 | S | A backward reference fails the build | Nothing |

### Phase 5: Verification tooling, instruction files and automation

Outcome: an agent can check its own work further than the unit tests, and the prose shrinks to what cannot be checked.

| # | Task | Details | Depends on | Size | Done when | What could break |
|---|---|---|---|---|---|---|
| 5.1 | QA entry point | `Scripts/qa.ps1` lists scenarios, selects by changed area, runs one or the selected set; a README in `ShinyBotHunter.Qa/dashboard`; `AGENTS.md` names this command | 2.8 | M | An agent can run the right scenarios from one command | Nothing |
| 5.2 | `api.ts` contract test | A test compares the C# response records with `types/api.ts` by property name | none | M | Renaming a C# property fails the test | False positives on naming |
| 5.3 | Backend smoke test | A script brings up Postgres and Mongo in Docker, starts the backend against them with no emulator, calls the read endpoints and tears everything down. It refuses to start if either address is not local, so it can never reach the production Mongo | 2.7a | M | `ci-local.ps1 -Smoke` passes on the dev PC | Needs Docker running; image pulls on first run |
| 5.4 | Instruction file layout | Per "Instruction files" below; principles 2.5, 2.9 and 2.10 updated for the comment and logging decisions | Phase 4 | S | Root file is about 40 lines; nested files follow the new tree | An agent missing a rule that moved |
| 5.5 | Skills | `qa-run`; the feature-workflow loop as a skill the orchestrator loads | 5.1 | S | Both load on demand | Nothing |
| 5.6 | Hooks and reviewer | No stop hook, by the owner's ruling of 2026-12-19 ("no hook"); the `pr-reviewer` checklist drops every item a rule now covers | Phases 1 to 3 | S | Reviewer checklist lists only judgement items | A dropped item that a check holds only in part |

### Phase 6: Query speed (independent of phases 1 to 5)

Outcome: the first counts load of a game takes milliseconds and stays flat as the encounter table grows; the encounter table is read only for the since-last-shiny counts, the per-hour rate and analytics.

| # | Task | Details | Depends on | Size | Done when | What could break |
|---|---|---|---|---|---|---|
| 6.1 | Measure production | Log the four steps of the cold load separately. Read, without changing anything, production's chunk count, whether old chunks are vacuumed (`Heap Fetches` in `EXPLAIN (ANALYZE, BUFFERS)`), and `max_parallel_workers_per_gather` | none | S | The 39xx ms is split by step on a real cold start | Nothing |
| 6.2 | Monthly chunks | One migration that rewrites the table into a new hypertable with a one-month (30-day) interval, since `merge_chunks` refuses chunks with gaps (owner, 2026-12-20); the entity's `ChunkTimeInterval` becomes `"1 month"`. Run with the bot stopped | none | S | Chunks are 30 days long; every row unchanged | Writes wait about 8 s on today's table if run with the bot up |
| 6.3 | Shiny-only index | Partial index on (`Game`, `Milestone`, `GameFileName`, `Timestamp` descending) where `IsShiny` | none | S | The index exists; shiny analytics use it | Nothing; under 1 MB |
| 6.4 | Progress query without a full pass | `GetPhaseProgressAsync` finds each file's last encounter and last shiny by index lookup and counts only the rows after the last shiny. Same result shape | 6.3 | S | Returns the same rows as the current query on a copy of production data | A semantic slip in the Held case; covered by the equality check |
| 6.5 | Counts table | New table `encounter_counts`: key (`Game`, `Milestone`, `GameFileName`, `FormCode`, `Species`), columns `Encounters` and `ShinyEncounters`. The migration creates and fills it from the encounter table. `PostgreSQLEncounterDao.ProcessAsync` adds each batch to it with an upsert in the same transaction as the encounter insert. `GetCountsAsync` reads it. `BuildGameCache` and everything above it are unchanged: the table holds the rows that query returns today. Changed 2026-12-23 (#1324): the insert is committed first and the upserts run after it | none | M | Cold load reads the table; a killed backend never leaves the two out of step. Changed 2026-12-23 (#1324): it can leave the totals behind, which the check at start reports and the rebuild repairs | A write path that bypasses the upsert; mitigated by 6.6 |
| 6.6 | Rebuild and check | A setup command rebuilds the counts beside the old ones and swaps them in one transaction. At startup a background check compares the table with the raw rows and logs an error naming the rebuild command on any mismatch | 6.5 | S | A hand-made mismatch is logged; the rebuild clears it | Check time grows with the table: about 20 s cold at 100 M rows, in the background |
| 6.8 | Warm the counts cache at startup | The backend loads each game's counts when it starts, so the first card never waits. Marginal once 6.5 is in; a few lines | none | S | The first card after a restart shows counts at once | A slower start if the load is slow, which 6.2 to 6.5 remove |
| 6.7 | Docs | Count queries spec, the persistence section of the system overview, the guide's data, updating and versions pages | 6.2 to 6.6 | S | Docs describe the counts table and the migration | Nothing |

Order: 6.1 first; 6.2 to 6.4 fix today's wait on their own; 6.5 and 6.6 make it flat. The since-last-shiny counts stay a query on the raw rows, not stored state.

Not planned, with the condition that would change it:

- A continuous aggregate. Not needed with the counts table.
- A plain table in place of the hypertable. Monthly chunks keep time-range pruning and leave columnar compression available; revisit only to remove TimescaleDB altogether.
- The compact counts index. It only speeds the rebuild and the check (20 s to 2 s at 100 M rows) for 0.7 GB; add it if that time becomes a nuisance.
- Raising parallel workers. Not needed once totals leave the encounter table.

### Phase 7: Old hunts, open bugs and large files

Added by the owner on 2026-12-20, after phases 1 to 6 were on `main`. Its items, decisions and the two split plans are in [agent-readiness-7-old-hunts.md](../specs/agent-readiness-7-old-hunts.md).

## Rules and their messages

The message is what an agent reads at the moment it breaks the rule, so each one names the problem and the alternative.

| ID | Rule | Mechanism | Allowed in | Draft message |
|---|---|---|---|---|
| R1 | No `Task.Delay` or `Thread.Sleep` | Banned API | `Games/GameStateWait.cs`; the emulator launch and exit code in `Emulators/`; the transport retry backoff in `Emulators/BizHawkClientBase.cs`; press lengths in the Dolphin pad and window; Wishmaker's play stretch and summary view, which are the hunt's design | "A fixed delay does not prove the game reached a state. Wait on the byte with GameStateWait.UntilAsync, or press with PressUntilAsync. If no byte is known, find it on the emulator and name it in the research doc." |
| R2 | No raw `RunMacroString`, `Tap`, `Hold`, `HoldFrames` | Banned API | As built, the "R2 allowed sites" in `Scripts/warning-baseline.json`, 8 calls in 5 files, each named (T14b, #1190; the stable-macro list closed in Phase 7, #1234): `ShinyBotHunter/Games/Bot.cs` 2 (forwards `IBot` to the emulator client), `ShinyBotHunter/Games/GameStateWait.cs` 2 (under the operations), the repeat-until list's `HgssBattleOrchestratorEvent.cs` 2 and `RsStarterHuntSteps.cs` 1, and `HgssNavigatorEvent.cs` 1 (`W.60` after a warp, a frame wait with no key). No folder is exempt, `Games/<flavor>/` included: every other R2 entry is counted, the flavor events and their helpers until plan task 3.2 gates them, and `ShinyBotHunter/Games/GameStateWait.cs` for its `PressAsync` helper. | "A press must be confirmed by the memory value it changes. Use PressUntilAsync with this press's gate. An ungated press plus a retry is a doubled press (#260)." |
| R3 | No general or empty catch | CA1031 | the final save flush before EmuHawk closes: `Games/Bot.cs`; the runner's keep-alive loop: `BotControl/BotEventRunner.cs`; one emulator's fault does not end the wave, and a failed save of the pending shiny leaves it parked: `BotEvents/StarterHunt/MultiStarterHuntEvent.cs`; a background loop restarts: `Persistence/BackgroundLoop.cs`; Discord registration and shutdown still start the pump and flush: `Discord/DiscordBotService.cs`; a PKHeX throw does not fail a hunt at a shiny: `Pokemon/LegalityService.cs`. Each is set back to `warning` in `.editorconfig` and pinned at 9 by the ratchet; the 9 sites are listed in [Broad catches kept by design](../decisions/global.md#broad-catches-kept-by-design) | "Catching everything hides the bug. Catch the type you can handle, or log the exception object (not ex.Message) and rethrow." |
| R4 | No deployable project references QA code or cheats | Repo-rules test | none | "{file} references ShinyBotHunter.Qa. QA forces a shiny inside the emulator so production code sees a real one; no QA switch lives in shipped code." |
| R5 | No `Console.Write` | Banned API | As built, the 11 files keyed in `Scripts/warning-baseline.json`: `Generators/PokeApiParser.cs`, `Generators/Maps/RsMapProcessor.cs`, `Generators/Maps/MatrixProcessor.cs`, `Generators/Maps/GraphProcessor.cs`, `Generators/Maps/MapProcessor.cs`, `Pathfinding/GraphService.cs`, `Generators/Milestones/RsMilestoneProcessor.cs`, `Generators/Milestones/HgssMilestoneProcessor.cs`, `Generators/SetupCommands.cs`, `Pathfinding/MapService.cs`, `Startup.cs` (see "Logging ledger" in the [feature doc](../specs/agent-readiness-2-cleanup.md)) | As built (`ShinyBotHunter/BannedSymbols.txt`): "Log through ILogger. A line written with Console carries no level, event, emulator or flavor and does not reach the log files. The files kept on Console are listed in Scripts/warning-baseline.json." |
| R6 | No `Task.Result`, `Task.Wait`, `GetAwaiter().GetResult()` | Banned API | none | "Blocking on async can stall the bot loop. Await it." |
| R7 | Packages come from an allowlist | Repo-rules test | the allowlist file | "{package} is not on the allowlist. Say what the code looks like without it. If it is needed, add it here and to docs/decisions/global.md." |
| R8 | Dashboard calls the backend through one client | ESLint restricted syntax | `services/apiClient.ts`, `src/main/` | "Call the backend through services/apiClient.ts so URLs and error handling live in one place." |
| R9 | Nothing references `Generators/` | Namespace check; an error, no baseline | none | "Generators are offline tools. Runtime code that needs {type} should own it; move the type out of Generators/." |
| R10 | Flavors do not reference each other | Namespace check; an error, no baseline | none | "{file} in Games/{A} uses Games/{B}. Flavors are independent. Move the shared part to Games/ or the profile." |
| R11 | Nothing below the flavor folders in the order names a flavor type | Namespace check; an error, no baseline | `Startup.cs`, `BotControl/`, `Controllers/`, `Generators/` (all above the flavors) | "{file} names {type}. Shared code must work for every flavor: add the question to the flavor's reader or profile and implement it per flavor." |
| R12 | `MongoDB.Driver` only in `Persistence/`, `Pokedex/`, `Generators/` and store files | Namespace check; an error, no baseline | those three, and files named `*Store.cs` or `*Dao.cs` | "Go through a store so collection names and document shapes have one owner." |
| R13 | No file named `Hgss*`, `Rs*`, `Dppt*`, `Gen3*` lives outside `Games/<flavor>/` and `Generators/` | Repo-rules test | none | "Flavor-specific code outside Games/{flavor}/ and Generators/ belongs in Games/{flavor}/ so the next flavor has one place to look." |
| R14 | Commands named in instruction files exist | Repo-rules test | none | "{file} tells agents to run '{command}', which does not exist. Fix the instruction or add the command." |
| R15 | QA specs use shared helpers and polls | ESLint | `driver.ts` | "Import this from driver.ts. A fixed wait passes on a fast day and fails on a slow one; poll the state with expect.poll." |
| R16 | No `#pragma warning disable` or `eslint-disable` | Repo-rules test | EF-generated `Migrations/` | "Suppressing a rule hides the problem it found. Fix the code, or if the rule is wrong here, change the rule's exemption list in a PR that says why." |
| R17 | A file's comment-line count may not rise | Repo-rules test with a generated baseline | new files get a small allowance | "{file} has {n} comment lines; the limit is {m}. Say it in the code (a name, a type, a test) instead. If the comment records a memory fact, a measured value or how a field is protected, keep it to one line and raise the baseline in this PR." As built (`ShinyBotHunter.Tests/CommentRulesTests.cs`), it no longer says to raise the baseline: "{file} has {n} comment lines; the limit is {m}. Say it in the code (a name, a type, a test) instead, or cut another comment in this file. Baselines only shrink: if a memory fact, a measured value or how a field is protected needs the line, report it to the owner; do not raise the baseline." (see the 2026-12-13 #997 P16 changelog line in the [feature doc](../specs/agent-readiness-2-cleanup.md)) |
| R19 | Folders depend in one direction, following the order in "Source layout" | Namespace check, with the order table as data; an error, no baseline | `Startup.cs`, `Program.cs` | "{file} in {A} uses {type} from {B}, which sits later in the order. Move {type} down if it is plain data, pass it in as an argument, or move this code up. docs/architecture/system-overview.md has the order." |
| R18 | No requirement or issue IDs, section banners, or history words in comments; no XML docs on non-public members | Repo-rules test | none | "Comments describe what is true now. History and requirement links belong in the PR and the spec; git blame finds them. Remove '{match}'." |
| R20 | No raw memory read outside `Games/` and `Emulators/`: a reference, call or method group, to an `IMemoryClient` read method or `WriteByteAsync`, through any receiver (`IMemoryClient`, `IBot`, `Bot`, a concrete client), resolved to the interface member it implements | Dependency test (`DependencyRulesTests`), not RS0030, which four rules share with no per-path exemption; an error, no baseline | `Games/`, flavor folders included, and `Emulators/` | "{file} reads the emulator's memory directly. Ask the flavor's session (HgssSession, RsSession), a reader (bot.Overworld, bot.State, PokemonStateReader) or a GameProfile question, and put the read there." |

Already enforced and leaving the prose: "never lock across an await" is a compiler error in C#.

## Comments

Target: at most half of today's comment lines after task 2.9, and falling after that.

Keep-list (confirmed 2026-12-10), each kept to one or two lines:

| Kept | Why it cannot be code |
|---|---|
| Game memory facts | What an address or byte value means and where it was observed. Long provenance moves to the research doc; the code keeps one line. |
| Measured values | Why a constant is that number when it was measured on the emulator. |
| How a shared mutable field is protected | Principle 2.9. One line at the declaration. |
| A non-obvious why | A short reason the code is not the obvious version. |

Everything else goes: comments that restate the code, section banners, history and changelog narration, requirement and issue IDs, XML docs that repeat the member name, and any comment that justifies a workaround. If a workaround needs a comment to defend it, the workaround is the thing to fix.

Held down by R17 (the count per file can only fall) and R18 (the recognisable bad kinds are banned outright).

## Module design

Added 2026-12-10. The owner's direction: reorganisation is not only moving files; where a module or submodule has to be refactored to be well organised, refactor it. So the folders in "Source layout" are the homes, and this section says what each module is: the small surface other code uses, and what it hides. A folder rule cannot see a tangle inside one folder, so the surfaces are what make the layout real.

### What the measurements say

| Finding | Evidence |
|---|---|
| `IBot` hides nothing | It inherits the three emulator client interfaces and hands out the profile, the address table and both readers. `bot.RunMacroString` is called from 22 files, `bot.Addresses` from 18, `bot.Profile` from 15, `bot.State` from 19. This is where the 43 flavor downcasts come from: an event is given a general bot and casts its way to the flavor |
| `GameState` is the wild hunt's state under a shared name | 33 public members. About 6 are general (the status stack, the bot, the target, the milestone, the found Pokémon). The rest belong to the wild loop and its battle and navigation steps: start tile and facing, navigation path, switch slot, train type, battle mode. Every hunt receives all of it |
| `BotService` is five jobs | 1,520 lines, 72 methods. Slot control (launch, run, cancel, resume); a start method and its refusals for each hunt; plan create, rename and delete; milestone anchors, trees and listings; the action catalogue and its schema |
| Events find their dependencies at run time | 99 `GetRequiredService` calls; 11 event files take an `IServiceProvider`. What an event depends on is not visible in its constructor, to a reader or to a rule |
| Events talk to the operator through five services | `ShinyAlertService` (10 event files), `DiscordBotService`, `PickupTally`, `AdminService.FollowHuntAsync`, the SignalR hub |
| `PhaseInfoService` is three things | The saved-goal store, the live rate inputs per game file, and static goal-seeding helpers |

### The modules

| Module | Home | Surface other code uses | What it hides |
|---|---|---|---|
| Game identity | `GameIdentity/` | Flavor, console, ROM info lookup | ROM header parsing, the game-code table |
| Emulator | `Emulators/` | Launch, send input, read memory | HTTP, retries, window placement, Dolphin's pad and memory mapping |
| Game session | `Games/` | For a hunt: where the game is (`State`), where the player is (`Overworld`), the party and battle, and gated actions: press until, wait until, save, soft reset, walk a route | The emulator clients, address tables, macro strings, poll timing. A hunt cannot send a raw press or read a raw address |
| Flavor | `Games/<flavor>/` | The flavor's own session type with that flavor's questions (Repel steps, start menu, easy-chat, clock), its profile, its events | Addresses, save layout, menu geometry |
| Hunt contract | `Games/` | `IBotEvent`, and a small run record: status stack, game session, target, milestone, a refresh callback | Nothing; it is deliberately small |
| Wild encounter | `BotEvents/WildEncounter/` | Start a wild hunt from a request; the wild hunt's own state | The seek, battle, heal and Pickup loop; which flavor part runs each step |
| Starter hunt | `BotEvents/StarterHunt/` | Start a starter hunt from a request; resume | Waves, copies, save files, its Mongo state |
| Plans | `BotEvents/Plans/` | Plan store, the rule that picks a step | The Mongo collection |
| Hunt control | `BotControl/` | Start, cancel and resume what runs on a slot; the action catalogue; plan validation | The slot gate and map, the runner, launch ordering |
| Encounter log and counts | `Persistence/` | Record an encounter or a catch; counts for a game | Postgres, Mongo, the write queue, the cache, the counts table |
| Pokedex | `Pokedex/` | Species, form, gender, move lookups; best move | Mongo documents, the damage calculator's script engine |
| Maps | `Pathfinding/` | A route between two places as walkable steps | Map files, the graph, both searches |
| Milestones and goals | `Milestones/` | Encounter data and shares; saved goals; what is still needed | Data files, rate maths, the goal store |
| Operator output | `Dashboard/`, `Discord/` | Report a shiny, a stop, Pickup items, a state change | SignalR, Discord, dashboard config |

### The refactors this needs

Each keeps behaviour the same. Unlike the moves, each needs an emulator run for the hunts it touches.

| ID | Refactor | What changes | Replaces or extends |
|---|---|---|---|
| D1 | The game session surface | `ICommandClient` goes from `IBot`; memory reads stay on `IBot` behind an analyzer error outside `Games/` and `Emulators/`. Hunts get gated operations only. Each flavor has its own session type carrying that flavor's questions; a flavor's events are given that type directly, so there is nothing to downcast. Shared events get the general session and can ask only what every flavor answers | Tasks 3.1 and 3.2, designed as one. Makes R2, R10 and R11 structural instead of policed. The type cycle `GameProfile`, `GameState`, `IBot`, `IBotEvent` in the `Games/` root (measures row 10) stays at 1 for good: `GameProfile`'s delegates take an `IBot`, and `IBot.Profile` is the `GameProfile` |
| D2 | Split `GameState` | A small run record for every hunt; the wild loop's fields move to a wild-hunt state owned by `BotEvents/WildEncounter/`. Not done, by the plan session's ruling of 2026-12-15 (task 3.5) | New |
| D3 | Split `BotService` | Slot control stays (roughly 300 lines). Each hunt's start method and its refusals move beside that hunt, and the registry entry points there instead of at `BotService`. Plan operations go to `Plans/`; anchors, trees and listings to `Milestones/`; the catalogue stays in `BotControl/`. `LocationRows` and the other logic left in `PhaseMetadataController` (`WithFormMetadata`, `RowNames`, `IsLocation`, the `GetLocations` sort, the `GetSeed` version check, `PutPlanAsync`'s located set) go to `Milestones/`; a static taking nine parameters written only to satisfy a rank is worse than the code staying, so `LocationRows`' shape is a design question decided here. `WithFormMetadata` writes onto cached rows with no comment saying how that write is protected (rule 9); it is not a race, since every writer writes the same `HasFemaleForm` from metadata loaded once before the host starts | Extends U7 and U10 |
| D4 | Constructor dependencies | Events and flavor parts name what they need in their constructor; no `IServiceProvider` below `BotControl/` | New. Lets the dependency rule see real dependencies |
| D5 | One operator-output surface for hunts | Hunts call one class to report a shiny, a stop, Pickup items or a refresh, in place of five services | New. Lowest priority; do it only if D1 to D4 leave the five calls looking scattered |
| D6 | Split the three-in-one files | `PhaseInfoService` (store, live rate inputs, seeding), `BotDtos.cs`, `IElectronClient.cs`, `Constants.cs` | `BotDtos.cs`, `IElectronClient.cs` and `Constants.cs` were split by the Phase 4 moves; nothing is left in them to split. `PhaseInfoService` is not split: Phase 4 moved only `GamePhase` out of it. Its store left in Phase 3 T16 and its live rate inputs leave in T16b; the seeding helpers stay, being static, pure and lock-free, so moving them would only rename call sites ([feature doc](../specs/agent-readiness-3-modules.md)) |
| U1 to U10 | The small untangling changes | As listed in "Source layout" | Unchanged |

### How we will know it worked

The owner's point: we cannot be sure in advance that this reorganisation is enough, so measure, do it, and measure again. These numbers come from the compiled code, as the output of one test, run before the work starts and after every phase:

```
dotnet test ShinyBotHunter.Tests/ShinyBotHunter.Tests.csproj -c Release --filter "FullyQualifiedName~DependencyRulesTests.Measures_ArePrinted" --logger "console;verbosity=detailed"
```

| Measure | 2026-12-10 | 2026-12-14, before Phase 4 | 2026-12-14, Phase 4 tip (`45ff6948`) | 2026-12-16, Phase 3 without the press work (`17546e96`) | Target |
|---|---|---|---|---|---|
| Top-level folders in a dependency cycle | 13 of 16 | 13 of 16 (15 of 19 with flavor folders separate) | 3 of 15 (5 of 18 with flavor folders separate) | 3 of 15 (0 of 18 with flavor folders separate) | 0 with flavor folders separate |
| Folder pairs that use each other | 20 | 20 (23 with flavor folders separate) | 2 (3 with flavor folders separate) | 2 (0 with flavor folders separate) | 0 with flavor folders separate |
| References that point backward in the order | 33 | 33 | 7 | 0 | 0 |
| Flavor downcasts in shared code | 43 | 27 (45 in all code) | 10 (47 in all code) | 2 (9 in all code, 7 of them in the profile files) | 0; 2 named sites in `BotService` stay, by decision (M2) |
| Files outside `Games/` and `Emulators/` that send a raw press | 18 | 18 (22 in all code) | 2 (22 in all code) | 1 (22 in all code) | 0 |
| Files outside `Games/` that read `bot.Addresses` | 17 | 17 (18 in all code) | 4 (18 in all code) | 2 (3 in all code) | 0 |
| Public members on the record every hunt receives | 33 | 34 | 34 | 32 | about 6; not met, by decision (32 after T17, task 3.5) |
| `BotService` lines | 1,520 | 1,385 | 1,397 | 509 | about 490, by decision (M7) |
| `GetRequiredService` calls below `BotControl/` | about 95 | 108 (26 in unranked folders) | 83 (0 in unranked folders) | 103 (0 in unranked folders) | 103, by decision (3.7) |
| Type-level cycles inside `Games/` | not yet measured | 0 (0 in the `Games/` root alone) | 2 (1 in the `Games/` root alone) | 1 (the `Games/` root alone) | 1, by decision (D1) |

Cause of each Phase 4 tip number, and the Phase 3 task that owns what is left:

- Rows 1 and 2: the moves and U1 to U8 and U10 removed `Service/`, `Context/`, `Util/`, `Bot/`, `Scripts/` and `Tools/` and added `GameIdentity/`, `Pokedex/`, `Dashboard/`, `BotControl/` and `Generators/`. The folded count (3 of 15: `BotEvents`, `Dashboard`, `Games`; 2 pairs) can never reach 0: `Games/` and its flavor folders sit on both sides of `BotEvents/` by design, so a flavor file's allowed use of `BotEvents/` or `Dashboard/` reads as `Games` using them. With flavor folders separate, the cycle (`BotEvents`, `Dashboard`, `Games`, `Games/Hgss`, `Games/Rs`) is held only by U9's seven references; without them there is no cycle. It closes with U9 (3.1).
- Row 3: the moves and U1 to U8 and U10. The 7 left are U9's: exactly the seven lines of `R11.txt`, with `R19.txt` empty (3.1).
- Row 4: the HGSS and RS events moved into their flavor folders. All code rose from 45 to 47 because `BotService`'s `is WishmakerJirachiEvent` and `is HgssPlanEvent` name types that the move put in flavor folders (3.1; `BotService` 3.6).
- Row 5: moves only. The 2 are `BotControl/BotService.cs` and `BotEvents/WildEncounter/RunEncounterEvent.cs` (3.2).
- Row 6: moves only. The 4 are `BotService`, `StarterHuntEvent`, `OrchestratorEvent` and `RunEncounterEvent` (3.1).
- Row 7: unchanged; U7 replaced `GameState.BotService` with `RefreshDashboard`, one for one (3.5).
- Row 8 rose by 12: the moves' `using` changes and U7 gave 1,386, and T15 (U10) moved the plan-name patch into `BotService` (3.6).
- Row 9: `BotService` moved to `BotControl/`, which is not below itself, and every folder now has a rank (3.7). Phase 3 T18 moved the starts below `BotControl/` (111); T19 (#1156) took the provider out of every type the container builds (103). The target is 103 by the plan session's ruling of 2026-12-16: per-run events receive the provider through their start, because the five `GameProfile` delegates, the flavor axis's input, take it; moving the lookups into constructors (`WildStart` and `PhaseTarget`, the per-run events, the profile delegates) would move calls without removing them, or cost 91 test `Create` calls or a service bag. `ServiceRegistrationTests` checks that every looked-up type is registered (T14a, #1157).
- Row 10 rose from 0 to 2: the moves brought two cycles that existed before Phase 4 into `Games/` and added no edge. `GameProfile`, `GameState`, `IBot`, `IBotEvent` in the `Games/` root ran across `Games/`, `BotEvents/` and `Bot/` before; it stays at 1 for good: `GameProfile`'s delegates take an `IBot`, and `IBot.Profile` is the `GameProfile`. `HgssBattleOrchestratorEvent`, `LevelUpFlow` in `Games/Hgss/` were both in `BotEvents/` before, outside this measure; T2 (#1116) closes it by moving `MoveShorthands` into `LevelUpFlow` (see the closed item under Phase 3).

How each row is counted. A flavor file is one under `Games/<flavor>/` or one whose name starts with `Hgss`, `Rs`, `Dppt` or `Gen3` and a capital (R13's test).

- Rows 1 to 3: as task 1.3 counts them, over the top-level folders and the ranks in `DependencyRulesTests`. The second count on rows 1 and 2 treats `Games/Hgss`, `Games/Rs` and `Games/Dppt` as folders of their own; root files are left out of both.
- Downcasts: an explicit reference cast, an `as`, an `is` or a type, declaration or recursive pattern whose target type is declared in a flavor file and whose source type is not. A nullable value type counts as its underlying type, so a null check on a nullable flavor struct is not a downcast (T0, #1114: 47 as first printed, 46 after the nullable correction). Shared code is any site outside a flavor file; the parenthesis counts every site. The test prints each site as `file:line`.
- Raw presses: distinct files that name `RunMacroString` or `RunRepeatMacro` of `IBot`, method groups included (since T14b, #1190; `Bot` forwards to `ICommandClient`, so it is not counted). The parenthesis counts the files in every folder.
- `bot.Addresses`: distinct files that name `Addresses` of `IBot`, outside a type that implements `IBot`. The parenthesis counts the files in every folder.
- Public members: the public, declared properties, fields, events and methods of `GameState`, without constructors and accessors. The test fails if there is no `GameState` or two, so the task that splits it repoints this row.
- `BotService` lines: the lines of every file that declares `BotService`, as `wc -l` counts them; 0 when the type is gone.
- `GetRequiredService`: calls of the DI extension from a folder that ranks below `BotControl/` or has no rank yet; root files do not count. The parenthesis is the part in unranked folders.
- Type-level cycles: strongly connected groups of more than one type among the references inside `Games/`, flavor folders included, each nested type counted as its outermost type. The test prints each group's types on a line. The parenthesis is the count inside the `Games/` root alone.

Rows 4, 5, 6 and 9 also fall on a move alone, with no code changed: an HGSS event that lands in `Games/Hgss/` leaves shared code, and `BotService` landing in `BotControl/` leaves "below". The parentheses show that, so a fall that is only a move is not read as progress.

After Phase 4 and again after Phase 3, the measures test is re-run and the plan is revised against what it shows. If a number has not moved the way the design expects, that module's design is wrong and is reworked before more is built on it.

## Source layout

Rewritten 2026-12-10 after the owner asked for a harder look and for no cyclic dependencies. Six read-only reviews covered `Service/`, the `Games`/`BotEvents`/`Bot` knot, every event file, the low-level folders, what a move touches outside the moved files, and the dashboard, QA and test trees. Their claims were spot-checked against the source, and the target tree below was run through a class-level dependency graph of the backend (190 files, about 1,300 file-to-file references, built from declared type names; it can miss a type reached only through `var` or a fully qualified name).

### How the code is organised today

By technical layer (`BotEvents`, `Service`, `Persistence`, `Controllers`) with one feature-style seam, `Games/<flavor>`, half applied.

| Feature | Files that mention it | Directories | Findable from folder names alone? |
|---|---|---|---|
| Headbutt | 76 | 16 | No; only by the `Headbutt*` file prefix |
| Pickup | 73 | 20 | No |
| Starter hunt | 40 | 11 | Partly (`Games/Dppt`) |
| Wishmaker Jirachi | 36 | 15 | No |

Counts are from 2026-12-08 and include tests, QA specs and dashboard files.

### Dependency cycles today

- 15 of the 17 top-level backend folders are in one cycle when measured by type usage. Only `Controllers` and `Discord` are outside it.
- 21 pairs of folders use each other in both directions. The backward direction is small each time: `BotEvents` uses `Service` from 27 files and `Service` uses `BotEvents` from 5.
- Causes, in order of weight:
  - `Service/` is five different layers in one folder: game identity (`RomInfo`), Pokémon metadata, per-flavor address tables and save readers, dashboard and Discord push, and the hunt orchestration (`BotService`).
  - About eight small types are declared too high: `GameFlavor` (in `Macro/`), `ConsoleType` (`Context/`), `RomInfo` and `RomVersion` (`Service/`), `Direction` and `RateInputs` (`Games/`), `IPointerService` (`Service/Pointers/`), `EventState` (`BotEvents/`).
  - One real type-level cycle: `IBot.Profile` returns `GameProfile`, whose factory delegates return `IBotEvent<GameState>`, and `GameState.Bot` is an `IBot`. No file move breaks it while those types sit in three folders.
  - Events hold a `BotService` (`GameState.BotService`) almost only to ask it to refresh the dashboard.
  - Shared events name flavor types: `OrchestratorEvent` and `RunEncounterEvent` name `HgssPointerService`, `RsPointerService`, `HgssFieldSystemStateReader` and `HeadbuttEncounterEvent`.
- Only a few events are truly shared: the wild loop (4 files), the soft-reset starter hunt (6 files) and the hunt contracts. Six unprefixed events are HGSS-only in practice.

### The design: one direction

Every folder has a place in one order. A folder may use folders above it in this table and nothing below it. The build fails on a reference that points the other way (rule R19).

| # | Folder | Holds | New? |
|---|---|---|---|
| 0 | `ApplicationSettings.cs` | Settings bound from appsettings.json; names no project type | Existing |
| 1 | `GameIdentity/` | Which game a file is: `GameFlavor`, `ConsoleType`, `RomInfo`, `RomVersion`, `RomInfoService` | New |
| 2 | `Pokemon/` | Decoded Pokémon records and the parser contracts, battle and party state records, legality check, nature names | Existing |
| 3 | `Macro/` | The macro YAML library, the command preprocessor, the recorder's encoder. `Macro/Configs/` stays here | Existing |
| 4 | `Emulators/` | BizHawk and Dolphin transport and process control, `GameContext` | Existing |
| 5 | `Persistence/` | Postgres, Mongo connection, the per-PC JSON files, the documents they store, the encounter write queue and counts cache | Existing |
| 6 | `Pokedex/` | Species and move metadata: its documents, its store, `PokemonMetadataService`, the damage calculator | New |
| 7 | `Discord/` | The Discord client and the shiny alert | Existing, was one file |
| 8 | `Pathfinding/` | Map data, the route graph, both searches, `Direction`, the tile-kind constants | Existing |
| 9 | `Milestones/` | Encounter data, rate inputs, saved goals and the picker, `PhaseInfoService` | Existing |
| 10 | `Games/` | What a running game is and what a hunt must implement: `IBot`, `Bot`, `BotFactory`, `GameProfile`, the reader and address contracts, `PokemonStateReader`, `GameStateWait`, `GameState`, `IBotEvent`, `EventState`, `ITarget`, `IStarterHuntSteps`, the Gen 4 parsers shared by HGSS and DPPt | Existing |
| 11 | `Dashboard/` | What is pushed to the dashboard: the SignalR hub and its client contract, dashboard config, encounter notifications, the Pickup tally | New |
| 12 | `BotEvents/` | Hunts that run on more than one flavor, in `WildEncounter/`, `StarterHunt/` and `Plans/`, with the shared targets and request records at the root | Existing, three new subfolders |
| 13 | `Games/Hgss/`, `Games/Rs/`, `Games/Dppt/` | Everything for one flavor: address table, readers, save files, rates, profile, and that flavor's events. Flavors do not use each other | Existing |
| 14 | `BotControl/` | What the Bot Control tab talks to: `BotService`, the event runner, the slot registry, the event registry, the action schema, the two dev tools | New |
| 15 | `Controllers/` | HTTP boundary | Existing |
| 16 | `Generators/` | Offline data generators and their command-line switches | New (was `Scripts/` and `Tools/`) |
| 17 | `Startup.cs`, `Program.cs`, `FileLoggerProvider.cs` | Composition. May use everything; nothing uses them | Existing |

A file whose folder, or whose own name for a root file, has no row fails `EverySourceFile_HasARank`.

Three points that are not obvious from the table:

- **Flavor folders sit above the shared events.** `Games/` (row 10) is shared and low; `Games/Hgss/` (row 13) is high. A flavor folder uses the shared contracts and the shared hunts; nothing shared uses a flavor folder. Shared code reaches a flavor only through the `GameProfile` it was handed. This is what lets a flavor's events live beside its address table, which the owner asked for.
- **The hunt contracts sit beside the profile.** `IBotEvent`, `GameState`, `EventState`, `ITarget`, `StarterHuntEntry` and `StarterHuntConfig` move down into `Games/`. That breaks the folder cycle of `IBot`, `GameProfile`, `IBotEvent` and `GameState` without changing `GameProfile`; the type cycle stays, inside `Games/`, and the type-level cycles row in "How we will know it worked" measures it. So the decision "the profile composes; it does not behave" stands. The alternative considered, splitting the event factories off the profile into a second per-flavor record, is about 300 lines across 17 files and needs a new decision.
- **`Service/`, `Context/`, `Util/`, `Bot/`, `Scripts/` and `Tools/` are gone** when this is done.

### Target tree

As built on the Phase 4 tip (T21). A lowercase entry stands for several files.

```
ShinyBotHunter/
  Startup.cs  Program.cs  ApplicationSettings.cs  FileLoggerProvider.cs
  GameIdentity/  GameFlavor  ConsoleType  RomInfo  RomInfoService
  Pokemon/       PokemonData  PersistPokemonData  IPokemonParser  IBattlePokemonParser
                 BattlePokemon  PokemonState  LegalityService  nature names
  Macro/         MacroRegistry  CommandPreprocessor  RecordedMacroEncoder  definitions  Configs/
  Emulators/     BizHawk clients and launcher  GameContext  Dolphin/
  Persistence/   MongoDb/  PostgreSQL/  AppearanceFile  SubscriptionsFile
                 PokemonPersistenceService  dashboard config documents
                 GamePhase  INotify  BackgroundLoop  CountRows  IEncounterDao
  Pokedex/       PokemonMetadata  PokemonFormMetadata  MongoDbMetadataDao  PokemonMetadataService  SmogonDamageService
  Discord/       DiscordBotService  ShinyAlertService  Interactions/
  Pathfinding/   MapService  PathfindingService  RouteSearch  GraphService  Direction  tile constants
  Milestones/    Milestone  MilestoneFile  HeadbuttTrees  Backfill  RateInputs
                 Goal  GoalPresets  MilestoneRows  MilestonePicker  PhaseInfoService
  Games/         IBot  Bot  BotFactory  GameProfile  GameProfiles  GameCapabilities
                 IGameStateReader  IOverworldReader  IPointerService  GameSnapshot  GameScreen
                 GameStateWait  PokemonStateReader  BattleOutcome
                 GameState  IBotEvent  EventState  ITarget  IStarterHuntSteps
                 StarterHuntEntry  StarterHuntConfig  Gen 4 parsers  Overworld  EventConfigFile
    Hgss/        pointer table, readers, rates, profile, easy-chat input, Primo password
                 battle, level-up, navigator, headbutt, Pickup, plan, static, egg and legacy starter events
    Rs/          pointer table, readers, rates, profile, save file, start menu, Gen 3 parser
                 battle, navigator, Pickup and Wishmaker events
    Dppt/        pointer table, reader, profile, save file, new game, starter steps
  Dashboard/     ElectronHub  IElectronClient  AdminService  NotificationService  PickupTally  ViewRecords
  BotEvents/     AbstractBotEvent  BattleReadiness  EncounterParams  NewEventArguments (request records)
                 Target/ (ShinyTarget, NoTarget, PhaseTarget)
    WildEncounter/   OrchestratorEvent  ChainedOrchestratorEvent  SpinEncounterEvent  RunEncounterEvent
    StarterHunt/     MultiStarterHuntEvent  StarterHuntEvent  StarterSaveFiles
                     StarterHuntGameState  StarterHuntStateStore
    Plans/           Plan  MongoHuntPlanDao
  BotControl/    BotService  BotEventRunner  EmulatorSlotRegistry  EventRegistry  EventRegistration
                 action schema  plan validation  LocationService  MacroRecordingService
  Controllers/
  Generators/    PokeApiParser  Maps/  Milestones/  SetupCommands
```

93 of the 190 backend files change folder. The data folders (`Configs/Events/`, `Macro/Configs/`, `Phases/`, `Data/`) do not move; `Migrations/` (EF, excluded from the checker) and `Properties/` (`launchSettings.json`) stay at the project root and hold no ranked code.

### Move map

| Task | From | To |
|---|---|---|
| 4.2 | `Macro/GameFlavor.cs`, `Context/ConsoleType.cs`, `Service/RomInfo.cs`, `Service/RomInfoService.cs` | `GameIdentity/` |
| 4.2 | `Context/GameContext.cs` | `Emulators/` |
| 4.2 | `Util/Constants.cs`, split by member | `Pathfinding/` (tile kinds), `Pokemon/` (nature names), `Games/GameStateWait.cs` (poll interval) |
| 4.2 | `Util/Overworld.cs` | `Games/` |
| 4.2 | `Games/Direction.cs`, `Scripts/Maps/GraphService.cs`, `BoulderData` out of `Scripts/Maps/MapProcessor.cs` | `Pathfinding/` |
| 4.2 | `Games/RateInputs.cs` | `Milestones/` |
| 4.3 | `Service/BattlePokemonParser/BattlePokemon.cs`, `IBattlePokemonParser.cs`, `Service/LegalityService.cs`, `PokemonState` and `PokemonBattleState` out of `PokemonStateReader.cs` | `Pokemon/` |
| 4.3 | `Persistence/MongoDb/PokemonMetadata.cs`, `PokemonFormMetadata.cs`, `MongoDbMetadataDao.cs`, `Service/PokemonMetadataService.cs`, `Service/SmogonDamageService.cs` | `Pokedex/` |
| 4.3 | `Service/PokemonPersistenceService.cs`, `Service/INotify.cs`, the stored dashboard config types out of `IElectronClient.cs`, `GamePhase` out of `PhaseInfoService.cs` | `Persistence/` |
| 4.3 | `Service/DiscordBotService.cs`, `Service/ShinyAlertService.cs` | `Discord/` |
| 4.3 | `Service/PhaseInfoService.cs` | `Milestones/` |
| 4.3 | `Service/ElectronHub.cs`, `IElectronClient.cs`, `AdminService.cs`, `NotificationService.cs`, `PickupTally.cs` | `Dashboard/` |
| 4.4 | `Bot/Bot.cs`, `BotFactory.cs`, `IBot.cs`, `Service/Pointers/IPointerService.cs`, `Service/PokemonStateReader.cs` | `Games/` |
| 4.4 | `BotEvents/IBotEvent.cs`, `GameState.cs`, `Target/ITarget.cs`, `StarterHuntConfig.cs`, `StarterHuntEntry.cs` | `Games/` |
| 4.4 | `Pokemon/HgssPokemonParser.cs`, `Service/BattlePokemonParser/HgssBattlePokemonParser.cs` (both used by HGSS and DPPt; renamed `Gen4...` in the same PR) | `Games/` |
| 4.5 | `Service/Pointers/HgssPointerService.cs`, `Milestones/HgssRates.cs` | `Games/Hgss/` |
| 4.5 | (the six unprefixed events are renamed `HgssBattleOrchestratorEvent`, `HgssNavigatorEvent`, `HgssHeadbuttEncounterEvent`, `HgssPickupTakeEvent`, `HgssPlanEvent`, `HgssCreateSaveEvent` in a commit of their own, with their tests) `BotEvents/BattleOrchestratorEvent.cs`, `LevelUpFlow.cs`, `NavigatorEvent.cs`, `HeadbuttEncounterEvent.cs`, `PickupTakeEvent.cs`, `PickupConfig.cs`, `PlanEvent.cs`, `HgssStaticEncounterEvent.cs`, `HgssStaticStart.cs`, `StaticEncounterConfig.cs`, `HgssPrimoEggEvent.cs`, `PrimoEggConfig.cs`, `HgssTogepiEggEvent.cs`, `EggHuntConfig.cs`, `HgssEggHatch.cs`, `MultiShinyHunterEvent.cs`, `ShinyStarterEvent.cs`, `CreateSaveEvent.cs`, `Factories/HgssShinyStarterEventFactory.cs` | `Games/Hgss/` |
| 4.5 | `Service/Pointers/RsPointerService.cs`, `Milestones/RsRates.cs`, `Service/Gen3SaveFile.cs`, `Service/RsStartMenuService.cs`, `Pokemon/Gen3PokemonParser.cs` | `Games/Rs/` |
| 4.5 | `BotEvents/RsBattleEvent.cs`, `RsNavigatorEvent.cs`, `RsPickupTakeEvent.cs`, `WishmakerJirachiEvent.cs`, `WishmakerJirachiConfig.cs` | `Games/Rs/` |
| 4.5 | `Service/DpptSaveFile.cs` | `Games/Dppt/` |
| 4.6 | `BotEvents/OrchestratorEvent.cs`, `ChainedOrchestratorEvent.cs`, `SpinEncounterEvent.cs`, `RunEncounterEvent.cs` | `BotEvents/WildEncounter/` |
| 4.6 | `BotEvents/MultiStarterHuntEvent.cs`, `StarterHuntEvent.cs`, `StarterSaveFiles.cs`, `StarterHuntGameState.cs`, `Service/StarterHuntStateStore.cs` | `BotEvents/StarterHunt/` |
| 4.6 | `Milestones/HuntPlan.cs`, `Persistence/MongoDb/MongoHuntPlanDao.cs` | `BotEvents/Plans/` |
| 4.6 | `BotEvents/Factories/EncounterParams.cs`, the request records out of `BotDtos.cs` (`NewEventArguments`, `NewEventLegArguments`) | `BotEvents/` |
| 4.7 | `Service/BotService.cs`, `BotEventRunner.cs`, `EmulatorSlotRegistry.cs`, `LocationService.cs`, `MacroRecordingService.cs`, the action schema left in `BotDtos.cs`, `Games/EventRegistry.cs`, `Games/EventRegistration.cs` | `BotControl/` |
| 4.7 | The view records out of `BotDtos.cs` (`EmulatorState`, `BotMilestones`, `PartySlotInfo`, `TargetType`) | `Dashboard/` |
| 4.8 | `Scripts/PokeApiParser.cs`, `Scripts/Maps/*`, `Scripts/Milestones/*`, `Tools/SetupCommands.cs`, `Pathfinding/CustomLoadZoneMappings.cs` | `Generators/` |

As built: U3 was done in 4.8 (T8). The view records moved in 4.7 (T14). `CustomLoadZoneMappings` is in `Generators/Maps/`. The poll interval moved last (T22, #1111): `PollIntervalMs` is in `Games/GameStateWait.cs`, with the owner's allowance of one comment line. T7 split off the nature names, onto `PokemonData`.

### Code changes the order needs

Moves alone leave 25 backward references in 14 files (graph result on the target tree). Each is closed by one of these changes. None changes what a hunt does.

| ID | Change | Backward references it closes | Size |
|---|---|---|---|
| U1 | `ApplicationSettings.MaxEmulatorsFor(ConsoleType)` moves to its caller, so the settings class names no project type | settings and `GameIdentity/` using each other | A few lines |
| U2 | `RouteSearch` takes the two run-watch addresses and the hold macro as arguments, as `PathfindingService` already does | `Pathfinding` using `IPointerService` and `MacroRegistry` | 3 files |
| U3 | Delete the duplicate `MapLookup` in `Scripts/Maps/MatrixProcessor.cs` | `GraphService` binding to a generator type | 1 file |
| U4 | `PhaseTarget.FindMilestone`, `OrchestratorEvent.IsPhaseComplete` and `Plan.TimeOfDay` move onto `MilestoneRows`: all three are pure functions over milestone data | `Milestones` using `BotEvents` (4 references) | About 15 lines in 9 files |
| U5 | `ShinyStarterGameState`, `ShinyStarterStates` and `StarterPokemonData` move from `MultiShinyHunterEvent.cs` to `Persistence/MongoDb/`, beside the base class that lists them. Class names unchanged, so stored documents are unaffected | `Persistence` using a concrete hunt | About 30 lines |
| U6 | `StarterHuntEntry.From` (the validation that needs `PhaseTarget` and the request record) moves to `BotEvents/StarterHunt/`, directly after 4.6; the record stays in `Games/` | `Games` using `BotEvents` (2) | 1 method |
| U7 | `GameState.BotService` becomes a refresh callback, which `BotEventRunner` already takes. `BotService.PartyFull` moves to the Primo egg event; `StaticEncounterRefusalAsync` stays in `BotService`, and the static event takes it as a delegate. `MultiStarterHuntEvent` stops resolving `BotService` from the service provider | Events using `BotService` (8) | About 10 files |
| U8 | `PressConfirmedAsync` moves from `RsBattleEvent` to `Games/GameStateWait.cs`; `NavigatorEvent.FinishReturn` moves to the shared wild loop | `Games/Dppt` using `Games/Rs`, `Games/Rs` using `Games/Hgss` | 2 methods |
| U9 | Already task 3.1: the flavor questions `OrchestratorEvent`, `RunEncounterEvent` and `PokemonStateReader` ask by naming flavor types go onto the flavor's reader or profile | Shared code using flavor folders (7; on the Phase 4 tip `R11.txt` holds exactly these 7 and `R19.txt` 0, condition (d)) | In 3.1 |
| U10 | Controller logic that belongs lower moves with its feature: the plan-name patch in `BotController.GetBotActions` to `BotService`; the tree validation in `PhaseMetadataController.PickTreeAsync` to `Milestones/`; the plan validation (`StepSchema`, `StepJson`, `PlanError`, `StepError`) to `BotControl/`, beside the event registry and the action schema it reads | None; it keeps controllers thin once the folders exist | About 150 lines moved |

### How it is enforced

- **R19** carries the order table as data. A reference from a folder to one below it in the table fails the build, naming both folders.
- **R10** and **R11** cover the flavor folders: flavors do not use each other, and nothing below row 13 names a flavor type.
- **R9** keeps everything out of `Generators/`.
- Each rule starts with today's backward references as its baseline. Every task in Phase 4 shrinks it; the baseline file can only lose lines.
- Whether the checker can express a child folder ranked above its parent's siblings (`Games/Hgss` above `BotEvents`) is part of the task 1.3 trial. The fallback is the Roslyn-based test, which can.

### What a move PR must update

From the survey of everything outside the moved files:

- `namespace` in each moved file and `using` lines across the backend. Also the alias and static forms a search for `using X;` misses: `using Route = ShinyBotHunter.Pathfinding.Route;` (2 files), `using static ShinyBotHunter.Service.PhaseInfoService;` (3 backend files, 2 tests), and `Service.Pointers.RsPointerService` written inline 8 times in `WishmakerJirachiEvent.cs`.
- Tests: 461 `using` lines over 100 flat files, and 7 partly qualified names (`Pathfinding.MapService`, `Games.Dppt.DpptProfile`, `Milestones.Plan`).
- The guide's `Derived from` headers: 272 path tokens on 18 pages. Two are already stale and get fixed on the way.
- `docs/architecture/system-overview.md`, the repo map in `AGENTS.md`, `docs/engineering-principles.md`, the area globs in `docs/specs/qa-automation.md`, and three path comments in the dashboard's `types/api.ts`.
- Not updated: decisions, research, reviews and finished plans. They are history.

What must not change, and why it will not:

| Thing | Depends on a namespace? |
|---|---|
| Mongo documents | No. No class maps or custom discriminators; the driver's default discriminator is the class's simple name. Classes are moved, never renamed, except the two Gen 4 parsers and the six HGSS events, none of which is stored |
| Postgres schema | No. Table, key and index names are explicit. `Persistence/PostgreSQL/` and `Migrations/` do not move, so the entity name written in the EF snapshot stays true and `/version-bump` sees no migration change |
| Routes, the SignalR hub path, config section, JSON names | No. All are literals or member names |
| Data folder paths | No. All 14 path literals are relative to the working folder, not to the code file. `Macro/Configs/` stays where it is |
| Log categories | Yes. A category is the type's full name, so a move changes it. Two QA specs assert the category of the wild loop's save-stop warning (`hgss-wild-catch-resume`, `rs-wild-catch-resume`), and two guide pages quote it; the PR that moves `OrchestratorEvent` updates them (T12). Nothing else filters or parses on them |

Check after each move PR: `dotnet ef migrations has-pending-model-changes` reports none.

### Dashboard, QA and tests

| Area | Verdict | Evidence |
|---|---|---|
| Dashboard top level | Leave | No file cycles; production imports form a clean order; `main` and `preload` import only `shared` |
| Dashboard `components/` | Two targeted moves (task 4.9) | Four admin tab files (`WindowLayoutTab`, `DevModeTab`, `MacroRecordTab`, `LocationPanel`) sit outside `components/admin/`. The tab labelled "Milestone Editor" lives in `PhaseEditorTab.tsx`, so a search for "milestone" finds nothing |
| Dashboard feature folders | No | Every feature traced crosses main, preload, shared and renderer; about 35 files and 120 import lines would move to fix no cycle |
| QA specs | Leave flat; rename about 10 (task 4.9) | Specs are selected by file-name prefix, which Playwright already filters on. Ten names break their prefix (`dp-starter-rename`, `rs-training-codec`, the `hgss-*-walk` navigation specs) |
| QA helpers | Already task 2.8, with more detail now | `static.ts` is the common module under a hunt's name; `sleep` is copied into 30 specs, `sha256` into 31, `readParty` into 14 |
| Unit tests | Leave flat | 78 of 97 test files are found by the class name; the other 19 are named after a behaviour, which folders would not fix. Mirroring would move every test twice |

### Left where it is, and why

- The data folders, for the reasons above.
- `Emulators/` stays one folder with `Dolphin/` inside. `BonusDisc.cs` stays there: `DolphinLauncher` uses it.
- `Pathfinding/` keeps its name. `Maps/` would be more accurate, but the rename buys no dependency.
- `Persistence/PostgreSQL/` and `Migrations/`, so the EF snapshot stays true.
- `ShinyBotHunter.Tests/`, the dashboard tree apart from task 4.9, and the QA spec folder.

### Is a full reorganisation worth it?

Yes, of this kind. The earlier answer of "no" was to feature folders, and that still holds: features cross every layer, and the profile and registry design already gives the two axes that matter. What changed is the measurement: nearly every backend folder is in one dependency cycle, held together by a few dozen references, and half the files are in a folder whose name does not say what they are. Half the backend moving is a large change, but each move is mechanical, the backend is 190 files with one developer, and every new hunt adds to the knot. It is cheaper now than it will be again.

## Instruction files

Written against the target tree.

**Root `AGENTS.md`, about 40 lines:** what the project is; the repo map; the one check command; the rules that need judgement (smallest change, no speculative abstraction, do not defend against the impossible, do not touch adjacent code, the size tripwire, Elm's call); the workflow pointer. Rules that a check now holds shrink to one line naming the check.

**Folder-scoped rules** as nested `AGENTS.md` files, so any agent reads them when it works in that folder. Each has a one-line `CLAUDE.md` beside it that imports it, as the root does today. Each is under about 20 lines.

| File | Content |
|---|---|
| `ShinyBotHunter/BotEvents/AGENTS.md` | Shared events only; how to find and name a gate byte; when a frame-timed macro is acceptable |
| `ShinyBotHunter/Games/AGENTS.md` | What a new flavor supplies; flavors do not reference each other; shared code asks the reader or profile |
| `ShinyBotHunter/Generators/AGENTS.md` | Offline only; output goes to `Data/` |
| `PokemonDashboard/AGENTS.md` | `types/api.ts` sync; the IPC proxy |
| `ShinyBotHunter.Qa/AGENTS.md` | How to run a scenario; the rig; shared helpers |
| `docs/AGENTS.md` | Plan size; guide "Derived from" headers |

**Skills:** keep `version-bump` and `shinybot-setup`; add `qa-run`; move the orchestration loop from the 366-line feature-workflow spec into a skill.

**What stays prose:** scope and size judgement, "do not defend against the impossible", Elm's call, the docs-first workflow.

## Added, with reasons

| Added | Kind | Reason |
|---|---|---|
| `Microsoft.CodeAnalysis.BannedApiAnalyzers` | dev-only analyzer package | Per-symbol bans with our own messages and folder exemptions; the stack has no built-in equivalent |
| NsDepCop, if the 1.3 trial passes | dev-only analyzer package | Symbol-based folder dependency rules at build time; a text scan of usings misses qualified names and global usings |
| `.editorconfig`, `Directory.Build.props`, `BannedSymbols.txt` | config files | Hold the rules |
| `ShinyBotHunter/GameIdentity/`, `Pokedex/`, `Dashboard/`, `BotControl/`, `Generators/` | five top-level folders | Each replaces part of `Service/`, `Context/`, `Util/`, `Bot/`, `Scripts/` or `Tools/`, six folders that go away. |
| `BotEvents/WildEncounter/`, `StarterHunt/`, `Plans/` | three subfolders | A shared hunt's files are found by folder name; `BotEvents/Factories/` goes away |
| Nested `AGENTS.md` and `CLAUDE.md` files | instruction files | Folder-scoped instructions any agent reads |
| Log mode and log directory | two config keys in `appsettings.json` | They differ between the dev PC and a production PC, which is the test in principle 2.5 |
| A file `ILoggerProvider` | one class, about 80 lines | The built-in logger has no file output; chosen over a Serilog sink per principle 2.16 |
| Docker, for the smoke test only | tool on the dev PC | Throwaway Postgres and Mongo that cannot be the production instance |
| `Scripts/qa.ps1` | script | The QA entry point the docs already promise |
| `encounter_counts` | Postgres table, with its migration | Totals that do not grow with the encounter table, checked against it at start and rebuilt from it (Phase 6). Same store, no new one |
| Shiny-only index on `encounters` | partial index, with its migration | The progress query's lookups and shiny analytics |
| A counts rebuild command | one setup command beside the existing ones | Recovery after a manual edit to the encounter table |

No runtime package, store or tier is added. Phase 6 adds one table and one index to Postgres. Two config keys are added for logging; Phase 3.3 removes more than that.

## Testing strategy

- Every PR passes `Scripts/ci-local.ps1`.
- A PR that removes or replaces a timed wait runs the QA scenario for that hunt on the emulator before merge and links the run folder.
- Move PRs change no behaviour: the diff is renames and namespace lines only.
- A rule is switched to error in the PR that brings its count to zero, so it cannot regress.
- Phase 6: the unit tests stay hermetic, so the new progress query and the counts table are compared with the current queries on a throwaway Docker database loaded from a production dump, and every row must match. This joins the smoke test when task 5.3 exists.

## Risks

| Risk | Mitigation |
|---|---|
| A sleep that looks redundant is load-bearing (the 10 s after `FlushSave`, the HGSS soft-reset wait, the multi-emulator launch stagger) | One sleep per PR, each with an emulator run; the stagger stays a delay, moved into the launch code. As built: not done, ruled kept as design on #972: `MultiStarterHuntEvent`'s `LaunchOrderDelayMs` stays in the event, because each run claims its screen position before its first await and the stagger only makes the windows appear in copy order; see "Sleeps kept" in the [feature doc](../specs/agent-readiness-2-cleanup.md). |
| Baselines hide real problems | Baselines only shrink; the test fails if a file is added to one |
| The plan outgrows the problem (principle 2.18) | Six phases; phases 1 and 2 stand on their own and can be the whole plan; Phase 6 is independent |
| Agents suppress a rule to get past it | `#pragma warning disable` and `eslint-disable` are themselves banned outside generated code |
| The counts table drifts from the encounter rows | The rows are committed first, so only the totals can be behind; startup check that logs loudly; rebuild command; the raw rows stay the source of truth |
| The spike's data is synthetic, so real timings differ | Task 6.1 measures production first; the equality check runs on a real dump |
| A move changes stored data or the wire format | Nothing stored or sent depends on a namespace (survey in "Source layout"); classes are moved, never renamed; `Persistence/PostgreSQL/` and `Migrations/` stay put; EF pending-changes check after each move |
| Half the backend moving collides with other work in flight | Feature freeze until the plan is complete; bug fixes branch from the latest version tag and are carried forward onto the moved files |
| The dependency graph missed a reference | It was a planning tool. The build-time rule from task 1.3 is the judge, and its baseline is taken from the compiler's symbols |
| Phase 3 turns into a rewrite | One event per PR, `NavigatorEvent` first; stop and report at the size tripwire |

## Open questions

None. All questions raised in review are recorded under "Decisions".

## Changelog

- 2026-12-09: first draft, from the read-only reviews of 2026-12-08 and 2026-12-09.
- 2026-12-10: owner decisions recorded; logging modes, comment reduction with R17 and R18, flavor events under `Games/` (M4), nested `AGENTS.md`, Docker smoke test; the optional projects task removed.
- 2026-12-10: last three questions closed: JSON log lines in both modes, comment keep-list confirmed, launch stagger moves into the launch and exit code. (The stagger move: As built: not done, ruled kept as design on #972: `MultiStarterHuntEvent`'s `LaunchOrderDelayMs` stays in the event, because each run claims its screen position before its first await and the stagger only makes the windows appear in copy order; see "Sleeps kept" in the [feature doc](../specs/agent-readiness-2-cleanup.md).)
- 2026-12-10: Phase 6 added from the query speed spike: monthly chunks, shiny-only index, progress query without a full pass, counts table with rebuild and check.
- 2026-12-10: Phase 6 question closed: a counts mismatch is logged as an error and the rebuild is left to the operator.
- 2026-12-10: "Source layout" and Phase 4 rewritten around one dependency direction, after six read-only reviews and a class-level dependency graph: 93 of 190 backend files move, ten small code changes (U1 to U10), new rule R19; dashboard and QA get targeted renames only.
- 2026-12-10: layout questions closed: `GameIdentity/` in place of `Roms/`; hunt contracts beside the profile; HGSS-only events move and gain the `Hgss` prefix.
- 2026-12-10: task 6.8 added (warm the counts cache at startup; marginal). Phase 6 stays last: it is the smallest gain.
- 2026-12-10: "Module design" added (module surfaces, refactors D1 to D6, a measures table); Phase 3 extended with tasks 3.0 and 3.5 to 3.9 and moved after Phase 4; task 4.0 adds the measuring script.
- 2026-12-10: owner go-ahead; "Execution" added (feature branch per phase, orchestrator owns tasks, target review, negotiated QA, fail forward, feature freeze); phase order line corrected to 1, 2, 4, 3, 5, 6.
- 2026-12-10: Phase 1 started ([feature doc](../specs/agent-readiness-1-checks.md)). Task 1.3: NsDepCop ruled out from its documentation without a trial run (no per-rule message, no baseline of specific references, no file-name rules for R12, namespaces where the rules are folders), so the dependency rules are the Roslyn-based xUnit test. "Fails the build" for R9 to R12 and R19 therefore reads "fails `ci-local`". Analyzer warnings get a ratchet in `ci-local`, stricter than "record the count". The dependency test prints the first three measures, which brings most of task 4.0 forward.
- 2026-12-10: Task 1.3 measured the first three rows of "How we will know it worked" with the compiler walk in `DependencyRulesTests`; these replace the earlier text-graph estimates. Migrations are excluded (16 top-level folders); a backward reference is a distinct source-to-target type pair between two ranked folders, judged on today's tree.
- 2026-12-10: Task T8: `ci-local` runs the QA typecheck and lint and a warning ratchet against `Scripts/warning-baseline.json`; tasks 1.2 and 1.6 reworded; baseline numbers under Phase 1.
- 2026-12-11: Phase 1 merged to `main` (PR 860). Phase 2 started ([feature doc](../specs/agent-readiness-2-cleanup.md)), with these changes from the Phase 1 review: task 2.8 also moves a Discord read helper and the ApiHawk POST into `driver.ts` (9 of the 76 flagged `fetch(` calls are not backend calls); task 2.9 measures against the test's 5,731 backend and 1,634 test comment lines, after R18 is widened and TypeScript comments are counted; #853 is fixed first; a rule becomes an error through the ratchet at zero, then RS0030 and CA1031 go to `error` with the allowed files set back to `warning` and pinned by count (not `none`); poll pauses leave R1 only by moving their loop onto `GameStateWait`; the catches (2.2) run before the timing tasks and all logging after them. Task 4.11 gains an assert that every backend file declares a namespace, since IDE0130 does not report a missing one. Task 4.0 still owes the measure rows other than the first three. The HGSS starter hunt has no QA scenario.
- 2026-12-11: Task 2.2 done: CA1031 is `error`; R3's allowed list widened to ten named files (16 sites), each set back to `warning` in `.editorconfig`.
- 2026-12-11: Phase 2's first wave (catches, dead code, unused usings, the controller exception filter) is merged to the feature branch.
- 2026-12-11: task 2.2 corrected. The whole-body catch in `ShinyStarterEvent` was not only hiding faults: it also kept a shiny that had been found when the emulator failed during the save. Removing it would have dropped the find. It is now a typed catch after detection that logs the error and still returns the shiny; `MultiShinyHunterEvent` tells its own timeout from a cancel with a linked token. Checked on the emulator with `hgss-starter-fault`.
- 2026-12-11: lessons from the Phase 2 reviews. (1) Before a catch is removed or narrowed, the PR says what the catch was keeping alive, not only what it was hiding. (2) A catch on `OperationCanceledException` checks whose token fired. (3) Tests that passed only because a catch swallowed a fake's wrong answer are fixed at the fake.
- 2026-12-11: QA scenario survey for Phase 2. Runnable on staged copies: the HGSS milestone, Repel, static, Primo egg and wild-speed scenarios, the RS wild, heal-return and starter scenarios, and the DPPt starter scenarios. Not runnable: the HGSS Route 33 training and heal scenarios (they launch the owner's game copies; #909 restages them), the Togepi egg and Wishmaker scenarios (staged saves missing), and six older HGSS specs. The HGSS starter hunt had no scenario; #910 added one for its failure paths. Baseline results are in the Phase 2 feature doc.
- 2026-12-11: order inside task 2.4 changed: hunts with a runnable scenario go first (Primo egg, static, HGSS wild, RS wild, RS starter, DPPt starter); the HGSS starter hunt and the hunts without a scenario wait for one.
- 2026-12-11: R1's allowed sites widened by the wave C ledger in the Phase 2 feature doc: the transport retry backoff, Dolphin press lengths, and Wishmaker's two designed pauses. Task 2.3's primitive is `GameStateWait.TryUntilAsync<T>` and `TryPressUntilAsync<T>` beside the snapshot overloads (PR 921); R1 is at 114.
- 2026-12-11: lesson. A fix commit the orchestrator adds to a reviewed PR gets the full `ci-local` before the merge; one added comment line broke the R17-ts ratchet on the feature tip and stopped two coders.
- 2026-12-13: Phase 2 as built, before the plan session's review of the feature branch: task rows 2.7a (both modes write the JSON console, Production adds dated files, a failed file write never throws), 2.7b (373 sites, nine PRs in pairs, 306 converted and 67 kept in 11 files, R5 keyed per file), 2.8 (PRs 985, 998, 999, 1003 and 1015 merged, 1026 open, six conversions deferred) and 2.9 (17 PRs; the sum of `R17.txt` is 3,916 against the measure of 3,682, 234 above it, the owner's decision open; R18 an error) corrected to what was built; the R5 allowed list and message and the R17 message as they now read; the launch stagger move marked not done, ruled kept as design.
- 2026-12-13: Phase 2 review: "As built" sentences for the Phase 2 outcome and rows 2.1, 2.3, 2.4 and 2.10; row 2.8 says PR 1026 merged and R15 is an error; task 3.2's press primitive presses again on the dropped-press evidence, not a timer.
- 2026-12-14: Task 4.0 (Phase 4 T0): the ten measures are printed by `Measures_ArePrinted` from the compiled code; no script was added, the command is named in "How we will know it worked". The 2026-12-10 column keeps the first numbers. The hand counts differ from the compiled ones: the 43 downcasts included flavor files (the compiled count is 27 in shared code, 45 in all code), and "about 95" `GetRequiredService` calls was a text count (108 compiled). `BotService` fell from 1,520 to 1,385 lines in Phase 2; `GameState` has 34 public members by the counted rule. `Games/` has no type-level cycle today.
- 2026-12-14: Phase 4 T9f planning: the view-record split out of `BotDtos.cs` (`EmulatorState`, `BotMilestones`, `PartySlotInfo`, `TargetType`) moves from task 4.3 to 4.7, by the plan session's ruling. In 4.3 it would have turned two existing references into ranked backward lines, `EmulatorState -> EventState` (Dashboard to BotEvents) and `EventRegistration -> EmulatorState` (Games to Dashboard). They would have been backward only between T9f and T10 (which moves `EventState` to `Games/`) and T14 (which moves `EventRegistration` to `BotControl/`). In 4.7 both point forward. The target tree is unchanged.
- 2026-12-14: Phase 4 T10 planning: U6 moves from task 4.4 to directly after 4.6, agreed by the plan session. Before 4.6 the move adds a pair by a code change (`MultiStarterHuntEvent -> NewEventLegArguments`), and 4.4 does not need it: U4 removed the `PhaseTarget` half, and `NewEventLegArguments` stays in `Service/` until 4.6.
- 2026-12-14: Phase 4, #1059: row 2.9 records the owner's 2026-12-14 ruling on data labels; the labels on three lookup tables removed, R17 sum 2,796, so the 2.9 measure (at most 3,682) is met.
- 2026-12-14: Phase 4 T12 (#1088), by the plan session's ruling: the plan validation (`StepSchema`, `StepJson`, `PlanError`, `StepError`) goes to `BotControl/` in 4.10 (U10), not to `BotEvents/Plans/` in 4.6, because it reads the event registry and the action schema, which rank above `Plans/`; the target tree, move-map row 4.6 and U10 say so. The "Log categories" row corrected: two QA specs and two guide pages pin the wild loop's category, updated by T12.
- 2026-12-14: Phase 4 T15b (#1099): the root files have rows in the order table, `ApplicationSettings.cs` 0 and `Startup.cs`, `Program.cs`, `FileLoggerProvider.cs` 17, and the checker ranks them; `EverySourceFile_HasARank` fails on any source file with no row. `SetupCommands` reads user secrets from its own assembly instead of naming `Startup`. R19 19 to 0. The R3 row names `BotEvents/StarterHunt/MultiStarterHuntEvent.cs`, where T12 moved it.
- 2026-12-14: Phase 4 T15 (#1098, U10): row 4.10 and the U10 row restated: the plan-name patch, the tree validation and the plan validation moved; `LocationRows` and the rest of `PhaseMetadataController`'s logic join D3, by the plan session's ruling. "Routing and mapping only" is carried to Phase 3.
- 2026-12-14: Phase 4 T21 (#1106): the measures taken on the Phase 4 tip (`45ff6948`) and written beside the numbers before Phase 4, with a cause per row; rows 1 and 2 also printed with the flavor folders as folders of their own, and their target of 0 applies to that count, by the plan session's ruling. The type cycle `HgssBattleOrchestratorEvent`/`LevelUpFlow` is an open item under Phase 3; the `Games/` root cycle is D1's with D2. The R2 row says what `Scripts/warning-baseline.json` allows. The Phase 4 outcome, the hunt-contracts point, U9 (condition (d)), row 4.0 (a test, not a script), row 4.10's risk, the target tree and the move map restated as built; the poll-interval move is carried to 3.3.
- 2026-12-15: Phase 4 T22 (#1111): the move map's poll interval is built: `PollIntervalMs` moved to `Games/GameStateWait.cs` with its comment line, by the owner's ruling "Sure one line is ok."; R17 at 2,797 (2,792 before T19's four lines and this one); the carry to 3.3 is dropped.
- 2026-12-15: Phase 3: task 3.2 withdrawn by the owner (no new gating work; raw presses stay as they are while the macros are tested and stable); the raw-press measure's target withdrawn with it.
- 2026-12-15: Phase 3: task 3.2 reinstated by the owner the same day, shaped as its row now says; the raw-press measure's target is 0 again.
- 2026-12-15: Phase 3 T0 (#1114): the downcast measure prints its sites and unwraps `Nullable<T>` (47 as first printed, 46 after); D6's sentence corrected; R2's baseline row given its current count; task 3.0's figures; D1 restated to the owner's answer on memory reads; the spec is [game-session.md](../specs/game-session.md).
- 2026-12-15: Phase 3 T17 (#1147): task 3.5 and D2 reduced by the plan session's ruling: `BattlePositions` and `GameFlavor` deleted, `GameState`'s members ordered general first, the split not done (R19 keeps the wild state out of `BotEvents/WildEncounter/`; the split was about 730 lines over about 33 files, 34 members to 7 plus a 26-member second record and about 50 `state.Wild!` binds, and every wild part would still take `GameState`); the members measure's target not met, by decision (34 to 32); row 2.10's carry closed as decided; D1 and the row 10 cause no longer lean on D2, and row 10 stays at 1.
- 2026-12-16: Phase 3 T14a (#1157): rule R20, no raw memory read outside `Games/` and `Emulators/`, is an error in `DependencyRulesTests` with no baseline, at 0; task 3.7 and measures row 9 restated as ruled (no type the container builds takes the provider, per-run events receive it through their start, target 103 by decision); task 3.8 decided no; `ServiceRegistrationTests` checks that every looked-up type is registered.
- 2026-12-16: Phase 3 T21: the measures on `17546e96`. Task 3.2, the press work, is split into its own feature after Phase 3 by the plan session's ruling, since it waits for emulator readings the owner has put off.
- 2026-12-19: Phase 5 S6 (#1202): task 5.6 has no stop hook, by the owner's ruling ("no hook"); the reviewer checklist alone meets its done-when.
- 2026-12-20: Phase 7 added (owner): checks for the four old hunts, the shiny-loss and alert bugs, lint warnings to 0, and the Milestone Editor, pathfinder and HGSS navigator splits; a full regression at its end.
- 2026-12-23: #1324 (owner): the encounter rows are committed before their counts. The 2026-12-10 row marked, a Decisions row added; row 6.5, the `encounter_counts` row and the drift risk restated.
