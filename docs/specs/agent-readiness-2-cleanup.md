# Agent Readiness, Phase 2: Clean Up the Old Examples

Status: In progress
Last updated: 2026-12-11
Related: [Agent readiness plan](../plans/2026-12-agent-readiness.md) (Phase 2, the ranked pattern table, "Rules and their messages", "Comments"), [Phase 1 feature doc](agent-readiness-1-checks.md), [Feature workflow](feature-workflow.md), [Engineering principles](../engineering-principles.md)

## Summary

Phase 2 of the agent readiness plan. The plan is the design; this doc says how the phase is run. Where the two disagree, fix the plan.

Outcome: each pattern in the plan's ranked table is gone, and its rule cannot regress. No hunt changes what it does; a timed wait becomes a wait on the state it stood in for.

## Requirements

The requirement IDs are the plan's rule IDs (R1 to R19) and task numbers (2.1 to 2.10). A task issue names the ones it satisfies.

## How a rule becomes an error

- **Interim: the ratchet at zero.** A key absent from `Scripts/warning-baseline.json` has limit 0, and a test baseline with no line allows none. The PR that brings a count to zero deletes the key or the line, and from then on one new violation fails `ci-local`.
- **End state for analyzer rules: error by default, warning in the allowed files.** RS0030 is one diagnostic for R1, R2, R5 and R6, so a path exemption with `severity = none` would free all four in that path. Instead RS0030 becomes `error` in `.editorconfig`, and the sections for the allowed files set it back to `warning`. Those warnings keep going through the ratchet with their per-rule counts, so an allowed file is pinned, not free. The flip happens when every site outside the allowed files is gone for all four rules; R2 reaches that in Phase 3, so until then the ratchet carries RS0030.
- **CA1031 (R3)** follows the same shape in this phase: `error` by default, `warning` in the allowed files, their count pinned by the ratchet at 16. The files are the dispose paths (`Bot/Bot.cs`, `Emulators/BizHawkApiHawkLauncher.cs`, `Emulators/BizHawkClientBase.cs`), the runner's keep-alive loop (`Service/BotEventRunner.cs`), and the loop and shutdown sites the catches task kept because removing them changes behaviour: `BotEvents/MultiStarterHuntEvent.cs` (the wave keep-alive, and the pending-shiny bookkeeping, where naming a Mongo exception type would break R12), `Persistence/BackgroundLoop.cs`, the dashboard pushes in `Service/AdminService.cs` and `Service/PokemonPersistenceService.cs`, Discord registration and shutdown in `Service/DiscordBotService.cs`, and `Service/LegalityService.cs`.
- **A timed-out party read at a Start (#1002).** PR 886 narrowed `BotService.ReadPartyAsync`'s catch to `HttpRequestException`, `IOException`, `TaskCanceledException`, `PartyReadUnavailableException` and `ObjectDisposedException`. The real client cannot throw `TimeoutException` there: `HttpClient` reports its 15 s `Timeout` as a `TaskCanceledException` with the `TimeoutException` inside, a refused connection (the emulator gone) as an `HttpRequestException` around the `SocketException`, and `BizHawkClientBase.ExecuteWithRetryAsync` rethrows the last one unchanged after 10 retries. None is missing, so no product code changed; the Headbutt and Pickup Starts are 400 with the "could not read" sentence, as on `main`, and `HeadbuttAvailabilityTests` covers both with that `TaskCanceledException`. Since PR 886 an `InvalidOperationException` from the client (an empty body from an old `BotServer.dll`, a bad slot count) or the parser escapes as a 400 with its own message, where `main` gave the sentence. Deliberate, ruled by the plan session on 2026-12-13: since PR 886 an `InvalidOperationException` from the party read (an empty body from an old `BotServer.dll`, a bad slot count or length, the parser disagreeing with the validator) reaches the operator as a 400 with the exception's own message, not the 'could not be read' sentence. Those are not 'the game is not in the field' cases, and the read sentence would tell the operator to retry something that will never work. The exception shape in #1002's two tests (`TaskCanceledException` with an inner `TimeoutException`, as `HttpClient` reports a timeout) is reasoned from the code, not watched on an emulator. A hung emulator holds a Start for about 3 minutes (11 attempts of 15 s) before the refusal; filed as backlog issue 1006.
- **ESLint rules** go to `error` in the config in the PR that brings them to zero.
- **IDE0005 (unused usings)** is a `warning` in both .NET projects and `none` in `Migrations/`, held at 0 by the ratchet. The build reports it only with `GenerateDocumentationFile` on, so `Directory.Build.props` sets it, silences the XML-doc warnings it switches on, and keeps the `.xml` file out of publish.

## R1: there is one allowed-site list

`Task.Delay` is allowed in `Games/GameStateWait.cs` and in the emulator launch and exit code, and nowhere else. A poll pause inside a hand-written wait loop is not a second kind of allowed site: it leaves by moving the loop onto `GameStateWait`, which removes the call. No task rewrites a poll pause in place, and no task adds a file to the allowed list. The launch stagger and the shutdown waits stay delays and move into the launch and exit code (plan decision, 2026-12-10).

## Wave C needs the byte before the plan

Principle 16: a gate is the memory value the press or the save changes, found on the real emulator and named in the research doc. A read-only planner cannot find it. So each task that replaces a sleep starts with a research step on the emulator; its result goes into the hunt's research doc under `docs/research/` before the plan is written.

If no byte is found for a sleep, the sleep stays. It is listed below under "Sleeps kept" with what was tried, and it keeps its baseline count. A gate on a convenient byte that passes through a retry is a doubled press (#260) and is worse than the sleep. A longer poll on such a byte is the same thing.

Every wave C plan is checked at plan review against "hunts act as a human would" and principles 16 and 17: a gated action that goes faster than a person could, or anything that dismisses Elm's call, is a finding.

## Baselines while several PRs are open

- A PR that removes a warning runs `ci-local -UpdateBaseline`; a PR that edits a comment or closes a test-baseline line regenerates that baseline. Both refuse to raise a count or add a line (the test side from task A10 on).
- Two open PRs can conflict in the baseline files even when their source files are disjoint. A coder merges the feature branch in and regenerates last. At merge the orchestrator regenerates on the merged tree and reads the baseline diff: an added line or a raised count stops the merge.

## Order

1. **Wave A**, no timing changes: A1 the load-sensitive test (#853); A2 typescript-eslint to 8.75.0; A4 controller errors (2.5); A5 one config loader (2.6); A6 `GameState` construction (2.10); A9 rules upkeep (R18 widened, comments on preprocessor lines, a TypeScript comment count); A10 test-side baseline guard; B1 catches (2.2); A3 dead bits (2.1) last, because it touches many files.
2. **Baseline QA run** on the feature tip (below).
3. **Wave C**, timing: C1 the generic wait primitive (2.3) and its per-file loop conversions; C2 gated save, launch and soft reset per hunt (2.4), in the plan's order: HGSS starter hunt, eggs, static, Wishmaker. One sleep removed per commit.
4. **Logging**, all of it together so the QA line matchers change once: the setup (2.7a), then `Console` to `ILogger` one folder per PR (2.7b).
5. **A8**, QA shared helpers (2.8), one PR per helper family, including the Discord read helper and the ApiHawk POST.
6. **Wave D**, comment reduction (2.9), one folder per PR, comments only, to at most half of the 5,731 backend and 1,634 test comment lines the Phase 1 test counted.

Plan task 3.3 (deleting the `...Ms` settings) stays in Phase 3.

## QA

Agreed with the plan session; the owner left when and what to the two sessions.

- **Wave A:** no per-task emulator run. Two exceptions: A4 runs the refusal specs that read an error body; B1's two whole-body catch removals are checked by making the hunt fail on purpose once and seeing it stop loudly.
- **Baseline run**, after wave A, before any timing PR: every wave C scenario once on the feature tip, result recorded per scenario below. A scenario that is red here is reported before any timing PR touches its hunt and is not counted against wave C. This run is also the QA for wave A.
- **Wave C:** every PR runs the scenarios mapped to the hunt it touches on its task branch before merge, with the run folder named in the PR. C1 (the primitive) runs one scenario per hunt family. Each run records one video with the milestone card, the admin UI and the emulator.
- **Logging PRs:** the specs whose line matchers the PR changed.
- **A8:** three specs per helper family (one HGSS wild, one static or egg, one RS).
- **Feature tip:** the wave C scenarios again, plus the refusal and plan scenarios. The full regression over every spec runs once at the end of the whole plan.
- `dashboard-alive` and `dashboard-themes` fail on `main` (#857) and are excluded until fixed.

Scenario mapping:

| Hunt | Scenarios |
|---|---|
| HGSS wild loop | `hgss-route33`, `hgss-route33-train`, `hgss-navigate-heal-return` |
| HGSS eggs | `hgss-togepi-egg-hatch`, `hgss-primo-egg-hatch`, `hgss-primo-egg-shiny` |
| HGSS static | `hgss-static-dialga`, `hgss-static-shiny` |
| HGSS starter hunt | `hgss-starter-fault` |
| RS wild loop | `rs-wild-shiny`, `rs-wild-run`, `rs-nav-heal-return` |
| Wishmaker | `rs-jirachi-shiny`, `rs-jirachi-saves` |
| RS starter hunt | `rs-starter` |
| DPPt starter hunt | `dppt-starter-shiny` (pt and dp), `dppt-starter-newsave` |

## Baseline QA results

Run on 2026-12-11 on the wave A tip (`7a4eed7`), one scenario at a time, local stores. Run folders are under `ShinyBotHunter.Qa/dashboard/qa-runs/` (not committed).

| Scenario | Variant | Result |
|---|---|---|
| `dppt-starter-refusals` | | pass |
| `hgss-plan-editor-tab` | | pass |
| `rs-milestone-seed` | | pass |
| `hgss-milestone-refusals` | | pass |
| `hgss-rates-repel` | run | pass |
| `hgss-rates-repel` | spin | pass |
| `hgss-milestone-complete` | | pass |
| `hgss-static-dialga` | | pass |
| `hgss-static-shiny` | | pass |
| `hgss-primo-egg-hatch` | | pass |
| `hgss-primo-egg-shiny` | | pass |
| `rs-wild-shiny` | | pass |
| `rs-wild-run` | | pass |
| `rs-nav-heal-return` | route101 | failed once, passed on rerun |
| `rs-starter` | | pass |
| `dppt-starter-shiny` | pt | pass |
| `dppt-starter-shiny` | dp | failed 3 of 4 runs on this tip; on `main` (`469c896`) passed 2 and failed 3 of 5, same assertion |
| `dppt-starter-newsave` | dp | pass |
| `dppt-starter-newsave` | pt | pass |
| `hgss-starter-fault` (#910) | | pass on its second run |

The three failures are in the tests, not the bot:

- `rs-nav-heal-return`: the spec's limit on the Navigator's script-state time (100 ms) read 157 ms once and 16 ms on the rerun. The heal trip itself completed both times.
- `dppt-starter-shiny` on Diamond: the spec rewrites the party record one byte at a time while the game runs. When the game reads it half written, it sets the Bad Egg bit and the spec's read-back differs by that one byte (offset 4). The writes go to ApiHawk directly, so the backend is not in the path. Issue #914.
- `hgss-starter-fault`, first run: the spec compared the encounters PID unsigned against a signed column. Fixed in PR 913 before the merge. Both failure paths behaved as the feature doc says on both runs: a killed emulator stops the whole hunt, and a find whose save is killed stays recorded.

Not run, because they launch the owner's game copies or their staged saves are missing: the `hgss-route33` family and heal variants (#909 restages them), `hgss-togepi-egg-hatch`, `rs-jirachi-*`, and six older specs (train-replace, evolve, evolve-learn, train-free, poison-walk, pickup-greyed).

## QA per merged task

Each run is on the PR's tip before the merge, one scenario at a time, local stores.

| PR | Task | Scenarios run | Result | Not run on the emulator |
|---|---|---|---|---|
| 920 | #909 part 1 | `hgss-route33` (restaged) | pass | |
| 921 | #915 | `hgss-static-dialga`, `rs-wild-run`, `hgss-rates-repel` (run), `rs-rates-repel`, `dppt-starter-newsave` (pt), `hgss-primo-egg-hatch` | all pass | Togepi egg, HGSS training and heal |
| 929 | #914 | `dppt-starter-shiny`: dp ×4 on the diagnostic commit, dp ×4 and pt ×1 on the fix | diagnostic 1 pass, 3 fail, each with only offset 4 differing (old 0, not written, read 4); fix 5 of 5 pass | |
| 928 | #909 part 2 | `hgss-route33-train` (restaged) | staged, trained to Lv 15, reached the Discord move question; no operator click, so it timed out and its cancel did not complete in 60 s | a full pass, which needs the operator's click |
| 934 (with 930) | #909 parts 3 and 4 | `hgss-navigate-heal-return`, `hgss-heal-variants` ×3 (restaged) | all pass | |
| 927 | #925 | `rs-wild-shiny`, `hgss-route33` | all pass | |
| 933 | #922 | `rs-wild-shiny`, `rs-wild-run`, `rs-nav-heal-return` (route101, house) | all pass | |
| 932 | #926 | `rs-wild-shiny`, `hgss-static-shiny` | all pass | a start with Discord unreachable; `dashboard-alive` (#857) |
| 931 | #924 part 1 | `hgss-static-dialga`, `hgss-static-shiny`, `hgss-primo-egg-hatch` | all pass | |
| 939 (with 936) | #917 parts 1 and 2 | `hgss-pickup-greyed`, `hgss-route33-train-free`, `hgss-route33-evolve`, `hgss-route33-evolve-learn-free`, `hgss-poison-walk` (restaged; the last four on saves built with PKHeX on 2026-12-11) | all pass | |
| 937 | #923 | `rs-starter`, `dppt-starter-newsave` (pt, dp), `dppt-starter-shiny` (dp) | all pass | the two `WhenAny` waits in `MultiStarterHuntEvent.cs`, left out of the PR |
| 938 | #924 part 2 | `hgss-primo-egg-shiny`, `hgss-primo-egg-hatch` | all pass | Togepi egg |
| 946 | #917 part 3 | `hgss-static-refusals`, `hgss-primo-egg-refusals` (restaged) | all pass | |
| 944 | #940 | `hgss-navigate-heal-return`, `hgss-heal-variants` �3, `hgss-route33`, `hgss-poison-walk` | all pass | Primo egg walks |
| 943 | #941 | `hgss-route33`, `hgss-route33-train-free`, `hgss-route33-evolve`, `hgss-plan-wait`, `hgss-plan-weekday` | all pass | a battle switch (`WaitForSwitchAsync`) |
| 945 | #942 | `dppt-starter-shiny` (dp �1, pt �4), `dppt-starter-newsave` (pt, dp) | dp and both newsave pass; pt 3 of 4: one run failed after the shiny was parked, when the scenario's battle playback read `NoEmulator` once | |
| 949 | #947 part A | `rs-starter` with the file assert | pass, 7.5 min on `cbaf526`; the file assert passed | |
| 950 | #947 part B | `rs-starter` | pass, 8.1 min; creating to created 279 s (303 s before #947) | `SaveAfterShinyAsync` by unit tests only (#948) |
| 954 | #952 part A | `rs-wild-catch-resume`, `rs-wild-catch-box` | pass, 2.2 and 2.3 min on `7ee0b95` (baseline 2.3) | |
| 956 | #955 | `hgss-wild-catch-resume` `hg` ×3, `ss` ×3 (new) | all pass, 2.8 to 3.3 min | |
| 958 | #952 part B | `hgss-wild-catch-resume` (hg, ss), `hgss-milestone-complete`, `hgss-static-shiny`, `hgss-primo-egg-shiny`, `rs-wild-catch-resume`, `rs-wild-catch-box` | all pass on `21694f0`; the gated save's waits are in the backend log on both versions | |
| 962 | #959 part 1 | `hgss-wild-catch-resume` (hg, ss), `rs-wild-catch-resume`, `rs-wild-catch-box`, `hgss-milestone-complete`; `rs-starter` on the earlier tip | all pass on `6d3ecb8`, no stopped-save warning on the normal path | the park on the emulator by the menu-open variants (PR 975) |
| 964 | #963 | `dppt-starter-shiny` `pt-cancel` on the spec-only commit `a36a509` and on the tip; `dppt-starter-shiny` (pt, dp), `dppt-starter-queue` on the tip | all pass (`pt-cancel` 1.7 min both times) | the second wait, `WaitForAResumeAsync`, has no scenario |
| 966 | #965 | `hgss-poison-walk`, `hgss-navigate-heal-return`, `hgss-heal-variants` (lead, slot2, pokerus) | all pass | `hgss-route33` passed later, 2.2 min on `e7b2cff` |
| 969 | #968 | `dppt-starter-shiny` (pt-male, pt, dp), `dppt-starter-newsave` (p), `dppt-starter-cycle` (pt) | all pass on `66754d4`; 31 resets through the gate | |
| 970 | #967 | `rs-starter` three times | all pass (9.5, 9.1, 8.2 min); four distinct PIDs each; trainer IDs 46272, 45213, 20034 | RS starter on Ruby has no scenario; the 35 s deadline rests on an assumed one-third speed |
| 975 | #959 part 1b | `hgss-wild-catch-resume` with `QA_START_MENU=open` hg x2, ss x2 and `rs-wild-catch-resume` with it x2 (new); the three base runs once | all pass on `e7b2cff` (hg 3.2 min, ss 3.0 and 3.1, RS 2.4 and 2.4; base hg 2.9, ss 3.0, RS 2.2); the park pressed nothing, recorded nothing and sent one Discord message, and the second Resume saved and recorded once | |
| 977 | #971 | `hgss-static-shiny`, `hgss-static-dialga`, `hgss-static-anchor-walk`, `hgss-primo-egg-hatch`, `hgss-primo-egg-shiny` | all pass on `da5c8c5` (4.5, 8.7, 5.1, 30.2, 15.5 min) | Togepi egg keeps its own post-save wait |
| 976 | #973 | `rs-wild-catch-resume`, `rs-wild-catch-box`, `rs-wild-catch-resume` with `QA_START_MENU=open` | all pass on `e270209` (2.1, 2.3, 2.4 min); the cursor went 0 to 4 with four Downs in each | |
| 978 | #974 | none (readings only, EmuHawk direct): `static-encounter-milestones.md` reading 7 | 13 cold boots and 26 resets for the HGSS title gate; 15 launches for the first answered read; 5 new-game saves; 20 relaunches | The relaunch exits were kills, not graceful closes |
| 980 | #979 part A | `hgss-static-shiny`, `hgss-static-dialga`, `hgss-static-anchor-walk`, `hgss-primo-egg-shiny`, `hgss-plan-primo`, `hgss-primo-egg-hatch` | all pass on `c17abbb` (4.5, 8.2, 4.7, 15.4, 14.5, 30.2 min) | |
| 981 | #979 part B | `hgss-poison-walk`, `rs-wild-catch-resume`, `dppt-starter-cycle` (pt), `dppt-starter-newsave` (p), `rs-starter`, `hgss-starter-fault` | all pass on `b35c781` (1.5, 2.0, 36.9, 15.0, 7.6, 12.2 min); `rs-wild-catch-resume` failed once first, in the harness's arming step after the first encounter, and passed on the rerun of the same commit | Launch + Continue on Diamond and Pearl has no run |
| 985 | #983 | `rs-wild-catch-resume` with `QA_START_MENU=open`, `hgss-wild-catch-resume` hg, `hgss-static-dialga`, `hgss-heal-variants` lead-fainted, `hgss-primo-egg-shiny` | all pass on `ec4bfc0` (2.3, 3.0, 8.3, 1.6, 15.4 min) | The headbutt scenarios, whose reader now drops a partial last line, were not run |
| 984 | #982 | `hgss-wild-catch-resume` hg, `hgss-static-shiny`, `hgss-poison-walk` on `fce1c50`; `rs-wild-catch-resume` and `hgss-wild-catch-resume` hg with `QA_START_MENU=open`, `rs-wild-catch-resume`, `hgss-starter-fault` on `0f635b99` | all pass (3.0, 4.5, 1.5; 2.2, 3.1, 2.0, 12.1 min); on `fce1c50` `rs-wild-catch-resume` open failed at the `warn:` header assertion, which `0f635b99` changed to read the entry's level and category | Production mode has no emulator run, only `LoggingTests` |
| 987, 988 | #986 P1 to P3 | `hgss-poison-walk`, `rs-wild-catch-resume`, `hgss-milestone-complete`, `hgss-route33-train-free`, `hgss-static-shiny`, `rs-starter` on `0cef64c`; `hgss-milestone-complete`, `hgss-poison-walk` on `612386d` | all pass (1.5, 2.0, 1.8, 1.5, 4.5, 7.7 min; 1.8, 1.5) | |
| 989 | #986 P4+P5 | none yet; judged with P8+P9 on the feature tip | | The DPPt starter and RS start-menu lines have no emulator run since conversion |
| 990 | #986 P6+P7 | `hgss-static-shiny`, `hgss-static-dialga`, `hgss-primo-egg-shiny`, `hgss-plan-primo`, `dppt-starter-shiny` pt, `hgss-static-anchor-walk` | all pass on `b632c98` (4.5, 8.5, 15.4, 14.5, 5.0, 4.8 min); the DPPt run also covers PR 989's lines | |
| 991, 992 | #986 P8 to P11 | `rs-wild-catch-resume`, `rs-wild-catch-box`, `hgss-route33-train-free`, `hgss-wild-catch-resume` hg, `hgss-route33-evolve`, `rs-starter`, `hgss-starter-fault`, `dppt-starter-cycle` pt | all pass on `4aad092` (2.0, 2.3, 1.9, 2.8, 1.7, 8.0, 12.5, 37.0 min) | Wishmaker (Dolphin) has no run |
| 993, 994, 995 | #986 P12 to P15 | `rs-nav-heal-return`, `rs-nav-trainer`, `rs-pickup-take`, `rs-wild-run`, `rs-rates-repel`, `hgss-navigate-heal-return`, `hgss-poison-walk`, `hgss-sign-walk`, `hgss-route33`, `hgss-rates-repel` run, `hgss-plan-primo`, `hgss-static-shiny` | all pass on `850db05` (1.9, 3.9, 0.8, 2.9, 1.2, 1.5, 1.5, 1.5, 2.2, 3.6, 14.7, 4.5 min) | `hgss-plan-weekday` and `hgss-plan-wait` not run (staging not confirmed to use QA copies only); Production log mode has no emulator run |
| 1026 (tip pass) | #996 P8, and the Phase 2 tip | `hgss-route33`, `hgss-milestone-complete` on `8575fbf1`; `rs-wild-catch-resume`, `hgss-starter-fault`, `hgss-static-shiny`, `hgss-wild-catch-resume` hg, `hgss-navigate-heal-return`, `rs-nav-heal-return`, `rs-starter`, `dppt-starter-shiny` pt, `hgss-plan-weekday` hg, `hgss-primo-egg-shiny` on `ac34ecec` | all pass (2.1, 1.8 min; 2.2, 13.5, 4.5, 3.0, 1.6, 1.6, 8.7, 5.0, 13.3, 15.6 min) | `ac34ecec` is PR 1026's branch with the feature tip merged in; its squash is `71ececa2`. The paths under "Gaps at the Phase 2 review" had no run |

`rs-rates-repel` also passed on the feature tip before PR 921 (its baseline). `hgss-route33` is runnable from PR 920 on, `hgss-navigate-heal-return` and `hgss-heal-variants` from PR 934 on. `hgss-route33-train` is restaged but asks Discord whether Bulbasaur learns Take Down, so it passes only with the operator at the Discord app.

PR 932's two startup paths other than the normal one, no token and "logged in but disconnected", stay on the diff read. The backend reads its settings from `appsettings.json` and user secrets only, so a run cannot blank the token without editing the owner's secrets, and a disconnected client would need a firewall or hosts change. Every scenario above started with the Discord client ready.

## Wave C ledger

The table of every R1 site by file, kind, hunt family and covering scenario is on [#915](https://github.com/ppicinic/ShinyBotHunter/issues/915#issuecomment-7621926458): 118 calls in 35 files; 39 poll pauses, 38 fixed sleeps, 13 launch or shutdown waits, 8 allowed sites, 16 of no kind. Task issues are cut from it. After #915 the count is 114 in 34 files; after PRs 927, 931, 932 and 933 it is 105 in 30; after PRs 937 and 938 it is 97 in 28; after PRs 943, 944 and 945 it is 85 in 24; after PR 949 it is 84 in 24; after #947 part B it is 83 in 24; after #952 it is 82 in 23; after #963 it is 80 in 23; after #965 it is 79 in 23; after #968 it is 78 in 22; after #967 it is 76 in 21; after #971 it is 71 in 20; after #973 it is 70 in 20; after #979 PR A it is 68 in 18; after #979 PR B it is 66 in 17. Cut so far: #922 (RS wild loop), #923 (RS and DPPt starter polls, the `WhenAny` waits), #924 (HGSS static and egg), #925 (catch-check reads), #926 (Discord and host signals). Decisions on it, agreed with the plan session on 2026-12-11:

- **The primitive.** The generic read overloads are `GameStateWait.TryUntilAsync<T>` and `TryPressUntilAsync<T>`; they return `(Matched, Last)` and do not throw. The snapshot overloads keep their names and throw.
- **Waits for cancellation (5).** The two inside a `WhenAny` in `MultiStarterHuntEvent` become `await work.WaitAsync(ct)`; they were left out of #923 because no unit test reaches a cancel there. #963 did this. A cancel between resets lands in the wave and reaches neither wait, and RS cannot park in QA, so the judge is `pt-starter-shiny-cancel`: a Cancel at the DPPt starter park, which ends cancelled with no crash, no relaunch and no save. The one observable change: a cancel at the park now ends as a cancel through the runner, without `Queue finished.` or the short-lived Complete. The parked emulator stays open, the pending shiny stays and the copy is not retired, as before. The three parks (`MultiShinyHunterEvent`, Wishmaker) call one `GameStateWait.UntilCancelledAsync(ct)`. As built, `UntilCancelledAsync` was never added: no commit put it in a `.cs` file (`git log -S` finds only this doc), and nothing replaced it. The three parks still wait with `Task.Delay(-1, cancellationToken)`, twice in `MultiShinyHunterEvent`, and `Task.Delay(Timeout.Infinite, ct)` in `WishmakerJirachiEvent`, in their held files and counted in R1.
- **Wishmaker's random play stretch and summary on view.** Kept by design ("hunts act as a human would"); allowed sites pinned at their count, noted as "design, not a wait for state".
- **Press lengths** (`DolphinGbaWindow`, `DolphinPad`) and the **transport retry backoff** (`BizHawkClientBase`): allowed sites.
- **Confirm gaps in `NavigatorEvent`.** The two 250 ms gaps (`ReadPartySnapshotAsync` and the poison check's confirm read) stay as they are (#965): they space two samples of the party that must agree, there is no byte to wait on, and a read-until-stable wait would take a varying number of reads.
- **`DiscordBotService` and `Startup`.** Rewritten onto the client's ready signal and the host's started signal; neither stays a delay.
- **`Bot.LaunchAsync`'s 5 s settle.** Launch code: gated on the first successful state read if that holds, else a launch wait.
- **Poll interval.** A loop that reads emulator memory moves to 33 ms with no parameter, named in its PR. A loop that polls something else (a file time, a window, the clock, "the emulator answers") may take an optional interval, added by the first PR that needs it.
- **Deadlines.** An optional deadline is added the same way. A deadline that passes names what it last saw.
- **Reference-type reads.** `EqualityComparer<T>.Default` on a `byte[]` never sees "unchanged", so the stale would not fire. The primitive gets a unit test for this, or the DPPt conversions read a value type.
- **Held files.** `ShinyStarterEvent.cs` and `MultiShinyHunterEvent.cs` are not touched until the fix for #916 has been carried forward. `LevelUpFlow`, `PickupTakeEvent` and the navigator wait for #909 and #917. #909 is done: `NavigatorEvent.cs`, `SpinEncounterEvent.cs` and `Pathfinding/PathfindingService.cs` have `hgss-navigate-heal-return` and the heal variants as judges, so the navigator's hold is lifted. `LevelUpFlow`'s hold is lifted for the free-slot path only, judged by `hgss-route33-train-free`, `hgss-route33-evolve` and `hgss-route33-evolve-learn-free` (PR 939); its move-question path stays held and unconverted, because every scenario that reaches it needs the operator's click. `PickupTakeEvent` waits for the rest of #917. `CreateSaveEvent.cs` keeps its 10 s after launch (one R1 site), held with the HGSS starter hunt (#979 PR B).
- **`PokemonStateReader.cs`.** Its two retry loops stay until Phase 4 task 4.4, because converting them before the folder move would add a line to the R19 baseline. Two R1 sites remain there through Phase 2.
- **`RsStartMenuService.cs` (#973).** The pause after each cursor press in `MoveCursorToAsync` is deleted: the next read of `sStartMenuCursorPos` comes after the press macro's 18 frames, against the 0 to 6 frames `rs-pickup.md` measured for it to move, so an unchanged cursor is a dropped press and the resend is the retry rule 16 allows. The menu-wait poll in `WaitForStartMenuAsync` stays an R1 site until Phase 4 (see "Deferred to Phase 4 by R19"). The menu-open gate reads values that persist between opens, not the input task's `data[0]` that says the menu takes keys; that is a follow-up task.
- **Left out of the poll conversions, each for a later task.** `NavigatorEvent.PressThroughScriptAsync` (it presses between the stale check and the pause, the press does not restart the stale clock, and it has seven callers outside the navigator; its pause stays after #965; own task). The navigator's poison check moved onto `TryUntilAsync` with a 1 s interval in #965 (a party read every 1 s because the read is expensive; the first call reads nothing, so the first read still comes one interval in). `DpptStarterHuntSteps.SoftResetAsync`'s reset poll moved onto `TryUntilAsync` in #968 (task 2.3), with `interval` `ResetPoll` (250 ms) and `ResetStale` as its `deadline`: the gate is two failed `[Anchor]` reads in a row at least 250 ms apart, so a 3-frame title restart cannot pass it (research doc, #807); the reads, their order and the stop sentence are unchanged. It was a poll, not a fixed sleep.
- **Interval.** `TryUntilAsync<T>` has an optional `interval` since PR 943; `PlanEvent`'s hourly clock read, the navigator's poison check (1 s, #965) and the DPPt soft reset (250 ms, #968) pass it.
- **`StarterReadPollIntervalMs`** has no reader after PR 937; removing the key is on task 3.3's list.
- **`dppt-starter-shiny`** is a judge for DPPt starter changes again: #914 is fixed (PR 929).
- **`rs-nav-heal-return`**: a failure on a timing PR gets three reruns with the numbers reported.

- **First fixed sleep: the Ruby and Sapphire save settle (#947).** Measured on the emulator on 2026-12-12, from the last A of the save presses to a block with 14 valid sections above the old counter: 4.9 to 5.0 s on an existing game (three saves, flush every 250 ms; 5.2 s polled every 1 s) and 4.9 to 5.0 s on a fresh game (five boots). Flushing during the write changes nothing. The field lock clears 1 to 2 s after the block with no press. The bot waits 21.6 s after that A today on the catch and shiny saves (`W.695` in `SaveGame`, then `SaveSettleMs`) and 18.5 s on the new save (`W.508`, then `SaveSettleMs`). #947 replaces `SaveSettleMs` with the file gate and removes `W.508`; `W.695` stays, shared with Wishmaker. Baselines on `6249e4d`: `rs-wild-catch-resume` 2.3 min, `rs-starter` 7.8 min. A forced-shiny `rs-starter` scenario (the RNG-freeze cheat on a staged save with known trainer IDs) is its own QA task; until it exists "RS starter find and save" is a gap.
- **#947 after part B.** The new save (PR 949) and the shiny save wait on the save file for a block with 14 valid sections above the counter read before the save; `SaveSettleMs` is deleted. `RsStarterHuntSteps.cs` keeps two R1 sites, `LaunchSettleMs` and `SoftResetSettleMs`. `W.695` remains in the RS `SaveGame` macro, shared with Wishmaker; when it goes, the next press needs the field lock `0x030006A4` at 0. The RS catch save waits on the save file through `RsStarterHuntSteps.SaveAsync` (#952), with the path built in `RsProfile` from the BizHawk directory that `Startup` hands to `RsProfile.Create`. Wishmaker joins `TryUntilSavedAsync` when it has a runnable scenario.

- **The RS starter's launch and soft reset (#967).** `RsStarterHuntSteps.AfterLaunchAsync` and `SoftResetAsync` wait for the intro to take keys: one read of `gMain.callback2` at `MainCB2_Intro`, `gPaletteFade.active` clear and `gIntroFrameCounter` at 2 or more, which turns true on exactly the frame from which an A is taken (`docs/research/rs-wild-encounter.md`, "When the intro takes keys"). The deadline is 35 s at both sites; it throws naming the last values read and presses nothing. It rests on full-speed readings (3.8 s from the reset, 3.7 s at the boot from the first answered read) and an assumed one-third speed, because the throttled run was not read. `LaunchSettleMs` and `SoftResetSettleMs` are deleted; `RsStarterHuntSteps.cs` has no R1 site left. Two facts the readings found about the old timing: the 4 s reset settle was almost exactly the gate (the continue was posted 11 to 13 frames after it at full speed), so the gate saves only about 0.2 s per reset, and an emulator a few percent slow already posted the continue before the game was ready, with only the macro's `W.R[200,260]` covering it; at the launch the gate is already true when the wait starts, so the 5 s settle is saved whole. The second unconditional 5 s, in `Bot.LaunchAsync`, is not touched: it stays on this ledger as a launch wait still to be ruled.

  PR 970 for #967 raised `RsPointerService.cs`'s comment count in `R17.txt` from 233 to 235: one provenance line above each of `IntroCallback2` and `IntroFrameCounter`. Owner ruling, relayed by the plan session on 2026-12-13, his words: "keep the lines and count at 235". It covers this file and these two lines only; the rule that baselines only shrink and `AGENTS.md` are unchanged, and whether an address member may keep one comment line in general is still an open question to the owner (it decides the pointer-service PR of task 2.9, #997).

- **The HGSS static and Primo saves and continues (#971).** The 10 s sleep after the flush is deleted at all three sites (`HgssStaticStart.RunAsync` and both `SaveShinyAsync`): `FlushSave` answers only after ApiHawk has written the SaveRAM, and nothing after it reads the file. The 4 s after the continue macro in `HgssStaticEncounterEvent.ResetAsync` and `HgssPrimoEggEvent.SoftResetAsync` is deleted with `postContinueDelayMs`: `Overworld.WaitForReadyAsync` right after it reads `Transitioning` until the field loads, as `Launch Bot + Continue` already relies on. The two `SoftResetDelayMs` sleeps (15 s, before the continue macro, one in each of those two methods) stay, waiting on an emulator reading: no byte for "the HGSS title takes the continue's first A" is known. The reading is listed under "Not established" in `docs/research/static-encounter-milestones.md`; a follow-up task takes it and converts both sites.

- **The HGSS static and Primo soft resets (#979 PR A).** The two `SoftResetDelayMs` sleeps (15 s, before the continue macro) in `HgssStaticEncounterEvent.ResetAsync` and `HgssPrimoEggEvent.SoftResetAsync` are converted: both wait for the HGSS intro to take keys, `HgssStaticStart.WaitForIntroAsync`. It is one chain read of reading 7a in `docs/research/static-encounter-milestones.md`, `[[0x0211186C]+0x04] == 0x021E6C09` (the main overlay manager runs `IntroMovie_Main`) and `[[[0x0211186C]+0x1C]+0x628] == 1` (`skipAllowed`). It first reads true 8.47 to 8.52 s after the reset post at full speed, and never with the field up, so it is also Primo's confirmation that the reset was taken. The deadline is 35 s, an assumed one-quarter speed at the slowest (the slowed run was not read); the stop names the last `exec` and `skipAllowed` read and presses nothing. `softResetDelayMs` is deleted from both configs and their classes; each hunt's guide page gains an entry for the intro stop. The launch paths (`BotService`'s 4 s, `CreateSaveEvent`) are #979 PR B.

- **The launch paths (#979 PR B).** `GameProfile.WaitForIntro`, in the shape of `SaveGame`, returns null when the intro takes keys, otherwise the stop: HGSS waits on `HgssStaticStart.WaitForIntroAsync` (PR A), RS on `RsStarterHuntSteps.WaitForIntroAsync`, the #967 launch gate made static and shared with `AfterLaunchAsync`, and DPPt has none. Launch Bot + Continue's 4 s sleep before `ContinueGame` is converted to that wait; a stop throws, so the dashboard shows it and the emulator is still registered. On DPPt `ContinueGame` opens with `W.564` (Pt) or `W.544` (DP), and any post up to frame 659 or 657 lands the first A in the cold window (`dppt-starter.md`), so no wait is needed after `Bot.LaunchAsync`. `CreateSaveEvent`'s 10 s before the flush is deleted: on a new game the write ends 3.99 s before the macro's own `W.1260` does (reading 7c), and `FlushSave` answers only after the SaveRAM is written. Its 10 s after launch is held with the HGSS starter hunt, the only caller: no reading covers the intro gate on a boot with no save, and moving the macro's start 7 s earlier shifts 213 s of blind waits with one HeartGold-only judge.

- **The HGSS catch save (#952 part B).** Both catch saves are gated and the shared `Task.Delay(1000)` in `CheckForCatchAsync` is deleted; the found branch is save, record the catch, flush. `HgssProfile`'s `SaveGame` runs the static hunts' gated save, `HgssStaticStart.SaveAsync` (its third caller, with the static hunts' `Stale` and `WriteStale`), in place of the blind `SaveGame` macro, which stays for the Togepi egg hunt. On a stop it returns the stop sentence's reads and the hunt parks (#959, below). The gate's values read the same on HeartGold and SoulSilver (`docs/research/static-encounter-milestones.md`, readings 3a and 3b, where the write's 16.2 to 17.5 s is recorded), and `hgss-wild-catch-resume` (#955) is its judge on both versions. Widening `WriteStale` for emulators running below full speed is a follow-up task for all three callers.

- **The HGSS write time and a B during it (2026-12-12, read on a HeartGold copy without the bot).** The first save after a boot wrote for 15.6 and 15.9 s, the four after it for 7.2 to 7.3 s, with the same 100 ms reads in both, so the 16.2 to 17.5 s seen in `hgss-wild-catch-resume` (one save per boot) is the game's longer write, not the bot's polling; why one SoulSilver first save took 7.2 s is not known. A B pressed 2 s and 6 s into the write does nothing: the counter and sector end as in a clean save, the save's text closes by itself, the start menu reads idle about 2 s after the sector flips, and one B then closes it. So the blind `SaveGame` macro cannot damage a save by pressing B early; if both its B presses fell inside the write it would leave the start menu open. Its wait is in emulated frames, so load alone does not move it against the write. The gated save's windows are wall-clock, so all three callers of `HgssStaticStart.SaveAsync` share a 120 s `WriteStale` (#957).

- **A catch save that stops parks (#959 part 1, PR 1a).** `profile.SaveGame` returns null when the save is confirmed, otherwise the stop sentence with its reads; nothing throws. `CheckForCatchAsync` logs the stop through `ILogger` (`LogWarning`), sends the same sentence to Discord through `ShinyAlertService.NotifyStopAsync` (a closed queue is logged and the park stands, as for the milestone message), and returns false, so the hunt stays Waiting with `TargetPokemon` kept and MC-3b's hold in place. Each Resume runs the gated save from its first wait; the catch is recorded once, after a save that is confirmed, also when the operator saved by hand in between. The RS save now waits for a free field (field lock `0x030006A4` at 0, through the flee reader) before `T.Start`, a wait and never a press, and returns the start menu's `InvalidOperationException` message from the one start-menu call. A save file it cannot read (held open or gone) or with no complete save is a stop too, before any press. A transport failure during either save (`HttpRequestException` or `IOException`, caught around the `SaveGame` call only) is logged with the exception and parks the same way; cancellation still ends the hunt. That also stops the RS starter's Resume pressed before the battle is played out: it presses nothing and the shiny stays parked. No press was added. Judges: the start-menu-open variants of `hgss-wild-catch-resume` (hg, ss) and `rs-wild-catch-resume` (PR 1b). Closing menus to the field before the save left #959 and the epic: it is backlog issue #961.

- **Togepi records after an unchecked save (#959's audit).** `HgssTogepiEggEvent` sends the blind `SaveGame` macro and then records the catch, with nothing reading that the save happened: the opposite fault of the catch save's. Not in #959; its own task in the gating wave.

- **Where wave C ends (agreed with the plan session, 2026-12-12).** Wave C ends when every R1 site in a file with a runnable judge is converted or ruled a kept site; judges that send the hotkey count as runnable and wait for the foreground. The rest stay as pinned per-file counts in the ratchet, each on the gap list with what would unblock it: the HGSS starter hunt (`MultiShinyHunterEvent.cs` 13, `ShinyStarterEvent.cs` 6) behind #916; Wishmaker (`WishmakerJirachiEvent.cs` 13) and the Dolphin files (9) behind the Jirachi saves, the Sapphire ROM and Dolphin having no QA; the Togepi egg hunt (8) behind a Togepi save and scenario. They become a named follow-up after the plan, not a Phase 2 blocker. Then logging (2.7), the QA helpers (2.8) and the comments, and the branch goes to the plan session for review. The owed runs under "Open" must pass before that review.

## Sleeps kept

- **`BizHawkApiHawkLauncher.cs` (4), ruled on #972.** Launch and exit code, an allowed place: the 100 ms pause of the poll for the EmuHawk window, the two exit timeouts inside a `WhenAny` (they run only if EmuHawk does not exit), and the 2 s after exit. Reading 7d relaunched 20 times at once after a kill with no failure, but a graceful close was not read, so the 2 s stays.
- **`MultiStarterHuntEvent.cs` `LaunchOrderDelayMs` (1), ruled on #972.** Design: each run claims its screen position before its first await, and the stagger only makes the windows appear in copy order (commit 2dfdf27). It stays in the event; the plan's line that the stagger moves into the launch code is not done.
- **`NavigatorEvent.cs` (3).** The two 250 ms confirm gaps and `PressThroughScriptAsync`'s pause (ledger, #965).
- **`Bot.LaunchAsync`'s 5 s (1), ruled on #979.** The first answered read already returns the ROM's code (reading 7b), but two callers press blind after the launch and neither file may be edited. Every caller, and what follows it without the 5 s:

  | Caller | What follows the launch | Without the 5 s |
  |---|---|---|
  | `BotService.StartLaunchBotAsync` (Launch Bot) | Nothing; the operator presses | Clears |
  | `BotService.StartLaunchBotAndContinueAsync` | The profile's intro gate (HGSS, RS), or for DPPt `W.564`/`W.544` counted from any post up to frame 657 | Clears |
  | `CreateSaveEvent.ExecuteAsync` | The held 10 s, then `CreateNewSave` | Clears once the 10 s is converted to the gate; held |
  | `StarterHuntEvent.LaunchAndWaitReadyAsync` (RS, DPPt starter) | An answered read, then the RS #967 gate or DPPt's `W.564`/`W.544`, proven from frames 2 to 5 | Clears |
  | `HgssShinyStarterEvent` (`ShinyStarterEvent.cs`, held) | `Task.Delay(10000)`, then `ContinueGame`'s bare `T.A` | Not shown to clear: the A comes at about answer + 10 s against the gate at answer + 7.83 s, which holds only down to 78 % speed (52 % today), and the speed of several copies at once was not read |
  | `WishmakerJirachiEvent` (held) | An answered read, then RS `ContinueGame`: `W.200`, then `H.A.9` | Breaks: the A comes at about answer + 3.35 s against the floor of 3.49 to 3.66 s, so it is dropped and every later press lands one screen early |

  It goes when Wishmaker and the HGSS starter hunt are unheld and gate their own continues, or when the gate moves into `LaunchAsync` (a separate task: it makes `RsStarterHuntSteps.AfterLaunchAsync` and `StarterHuntEvent`'s ready wait dead).

## Logging ledger

### 2.7a (#982)

- **The mode is a setting, not the hosting environment.** `ApplicationSettings:LogMode` is `Development` or `Production`; any other value stops startup. `launchSettings.json` makes every `dotnet run` Development, so the operator's documented start and every QA run would be Development and only the release exe Production; the owner decided the mode and the directory are settings (plan, 2026-12-10).
- **Deviation from the plan row, for the plan session's review.** Plan row 2.7a reads "production writes dated files". Production keeps the JSON console and adds the dated files (ruled on #982): files only would empty the window guide pages 01 and 07 describe, and QA and the bot share one `secrets.json`, so every spec reading `backend.log` would go blind.
- **Files.** `shinybothunter-<yyyy-MM-dd>.log` in `ApplicationSettings:LogDirectory` (ships `logs`, relative to the folder the bot starts in; the full path is logged at startup). `FileLoggerProvider` renders each entry through the registered JSON console formatter, so a file line has the console line's shape.
- **Characters as written.** The JSON formatter writes with `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`, so the window and the files show `'`, `<`, `>`, `&` and non-ASCII characters as logged, not as `\u0027` escapes; the guide quotes lines as the operator sees them, and the log is a local file, never HTML (PR 988 review).
- **Flush.** Each line is opened, appended and closed before `Log` returns, under one lock. A crash, `taskkill /F` or QA's `killTree` loses no logged line; only a power cut can lose the OS cache. The date is read per line, so the file rolls at midnight. The console provider writes from a queue and can lose its last lines on a crash.
- **A failed append does not throw into the caller** (orchestrator ruling on PR 984): a locked file or a deleted folder (`IOException`, `UnauthorizedAccessException`) is reported once per failure streak as a JSON error line through a console logger of the provider's own, and the hunt keeps running, so a hunt holding a caught or shiny Pokemon is never faulted by its log file.
- Logging is configured in `MainAsync` only, never in `CreateServices`, so `ServiceRegistrationTests` writes no file.
- The existing `ILogger` lines are JSON from this merge on. One QA matcher reads one of them, the catch-save stop sentence (`hgss-wild-catch-resume.spec.ts`, `rs-wild-catch-resume.spec.ts`); its text is read through the shared `backendLog` reader of #983 and its level and category through `backendEntries`, added with this task, which reads plain and JSON lines.

### 2.7b convention

- **`event`, `emulator` and `flavor` travel in a logging scope, not in message arguments.** `BotEventRunner.StartEvent` wraps `ev.ExecuteAsync(state, cts.Token)` in `using (logger.BeginScope("{event} on {emulator} ({flavor})", name, emulator, state.GameFlavor))`; `emulator` is a `string?` parameter of `StartEvent` that `BotService` fills with `entry.Bot?.GameFileName`, so the runner takes no new reference to `ILauncher` (R19). Scopes are `AsyncLocal`, so every line the event and its callees write carries them. `MultiStarterHuntEvent` and `MultiShinyHunterEvent` open an inner `BeginScope("{emulator}", gameFileName)` per emulator; a reader takes the last `emulator` in `Scopes`. Lines outside an event have no scope. `event` is the running event's display name; `Category` names the class that wrote the line. The scope lands in the Service/ folder PR, the first 2.7b PR.
- **The message renders byte-identical to today's line**, `[Tag]` prefix included. Each interpolation hole becomes a named placeholder with the expression as its argument; format specifiers are kept (`{Pid:X8}`); literal braces are doubled.
- **`{ex}` becomes the exception argument**: `LogError(ex, "<text that preceded it>")`. The exception goes in its own `Exception` field, so a matcher that expects the exception text on the tag's line changes with its folder.
- **Levels:** Information by default, Warning for park, stop and stale-timeout lines. An exception on a line that ends the event or fails the request is Error; an exception on a line after which the code carries on (a tolerated read, a retry, a park) is Warning. A log-and-rethrow line takes the level of what the rethrow does: Error if it ends the event or fails the request, Warning if a caller catches it and carries on (PR 988 review). A park because the hunt found what it was looking for (a shiny found and parked for the operator, a wave stopped because its shiny was found) is Information; a park or stop because something went wrong is Warning (PR 992 review).
- **Example**, `BotEvents/HeadbuttEncounterEvent.cs:93`. Before:
  `Console.WriteLine($"[Headbutt] start=script {started.Script} presses={presses} end={(battle ? "battle" : "nothing")} return={returned}");`
  After:
  `logger.LogInformation("[Headbutt] start=script {Script} presses={Presses} end={End} return={Return}", started.Script, presses, battle ? "battle" : "nothing", returned);`
  The line on the console and in the file (values illustrative; the shape is the one `LoggingTests` reads):
  `{"Timestamp":"2026-12-13T14:02:11.402-05:00","EventId":0,"LogLevel":"Information","Category":"ShinyBotHunter.BotEvents.HeadbuttEncounterEvent","Message":"[Headbutt] start=script 963 presses=4 end=battle return=True","State":{"Script":963,"Presses":4,"End":"battle","Return":true,"{OriginalFormat}":"[Headbutt] start=script {Script} presses={Presses} end={End} return={Return}"},"Scopes":[{"Message":"Headbutt: Route 32 on HeartGold 2 (HGSS)","event":"Headbutt: Route 32","emulator":"HeartGold 2","flavor":"HGSS","{OriginalFormat}":"{event} on {emulator} ({flavor})"}]}`

### 2.7b done (#986)

- **Counts.** RS0030 reported 373 R5 sites on the feature tip before the task (372 `Console.Write*` lines and `Startup.cs`'s `Console.ReadLine`). 306 converted to `ILogger` in PRs 987 to 994; no line was reworded, and a line that printed only an exception got its class's `[Tag]` (or the class name) as its message (ruling 8). 67 stay on `Console`, in 11 files:
  - the generators under `Scripts/`, 60 sites: `PokeApiParser.cs` 23, `Maps/RsMapProcessor.cs` 11, `Milestones/RsMilestoneProcessor.cs` 11, `Milestones/HgssMilestoneProcessor.cs` 8, `Maps/MatrixProcessor.cs` 3, `Maps/GraphProcessor.cs` 2, `Maps/MapProcessor.cs` 1, `Maps/GraphService.cs` 1. `SetupCommands` runs them before the host and logging exist, and their progress output is the result.
  - `Tools/SetupCommands.cs`, 4: usage lines on stderr for a command-line tool.
  - `Pathfinding/MapService.cs`, 2 ("Load maps", "Loaded N into memory"): it runs inside the generators, which have no logger to give it, and a constructor logger would change 17 constructions in 6 test files.
  - `Startup.cs`, 1: `Console.ReadLine`, the operator's `end`; input, not a log line.
- **The level rule, as settled** (plan; rulings 7 and 8; PRs 987, 988, 991 and 992). The first that matches decides:
  1. **Error:** the line carries an exception and the event ends or the request fails: a crash, a fault that ends the event, a log-and-rethrow whose rethrow ends the event or fails the request.
  2. **Warning:** the bot parks or stops because something went wrong; a stale-timeout; a resend or retry (`; dropped, sent again`, "retrying"); an exception after which the code carries on (a tolerated read, a retry, a park, a log-and-rethrow a caller catches). A park keeps its exception attached (`LogWarning(ex, ...)`).
  3. **Information:** everything else, including a park because the hunt found what it was looking for (a shiny found and parked for the operator, a wave stopped because its shiny was found).
- **"R5 is an error" means per-file keys.** The ratchet keys R5 per file (`backend R5 <file>`), as R1 and R2; the baseline names only the 11 kept files, so a `Console` use in any other file fails `ci-local`. RS0030 as `error` in `.editorconfig` waits for R2 in Phase 3 (see "How a rule becomes an error"). The `BannedSymbols.txt` message says what is true now: a `Console` line carries no level, event, emulator or flavor and does not reach the log files.
- **Deviations from the plan row, for the plan session's review.**
  - The plan's R5 allowed list reads `Generators/`, `Program.cs`; the kept files are the 11 above (ruling 5).
  - The PRs merged strictly in order, in pairs (ruling 3): P1; P2+P3; P4+P5; P6+P7; P8+P9; P10+P11; P12+P13; P14; P15.
  - `BotEventRunner.StartEvent` takes the emulator name as a `string?` parameter, so the runner takes no reference to `ILauncher` (R19; PR 987).
  - The JSON formatter writes with the relaxed encoder, so `'`, `<`, `>`, `&` and non-ASCII characters show as logged (PR 988 review; see 2.7a).
  - QA reads a converted line's level and exception through helpers: `backendEntries` (`driver.ts`, from 2.7a) yields JSON entries with `LogLevel` and `Exception`; `crashLine` (`static.ts`) finds a crash or an unhandled `GameStateTimeoutException`, not counting a Warning park's exception; `expectResumeStayed` (`rs-training.ts`) matches the n-th Resume park's `Exception` (PRs 993 and 994).

## QA shared helpers (2.8)

- **The backend log reader (#983).** `driver.ts` exports `backendLog` and `backendLines(pattern, from = 0)`; the copies in `static.ts`, `headbutt.ts` and 18 specs are deleted, and every spec and helper reads `backend.log` through them. A line that starts with `{"` is a JSON console line and yields its `Message`, then its `Exception`, split into lines; any other line is kept as written; the partial last line is dropped. Not readers, so unchanged: the capture in `startBackend` and in `dashboard-alive.spec.ts` (append), and `hgss-rates-clock.spec.ts`'s copy to `backend-1.log`.
- **`sleep` and `sha256` (#996 P1).** `driver.ts` exports `sleep(ms)` and `sha256(file)`; the 37 `sleep` copies and the 21 file-hash `sha256` copies are deleted and every user imports both from `driver`; `rs-jirachi-saves.spec.ts`, which hashed a `Buffer`, inlines its two hashes; `rs-jirachi-soak.spec.ts`'s 30 s poll pause is a `sleep`. R15 at 116.
- **`waitForLine`, `readParty` and `readTile` (#996 P2 to P4).** `driver.ts` exports `waitForLine(pattern, count, timeoutMs, { criterion, failOn, quote })`, which polls `backend.log` every 250 ms, calls `failOn` with each read and on a timeout quotes the last ten lines matching `quote` (any line when unset); the waits in `static.ts`, `rs-wild.ts`, `rs-training.ts` (`waitLine`), `rs-pickup.ts` (`waitPickup`) and `milestones.ts` (`seen`) keep their names and pass their own fail rule, and the two local loops in `hgss-primo-egg-password` and `hgss-togepi-egg-hatch` are deleted; `dppt-starter.ts`'s `waitHunt` stays. `driver.ts` also exports `readParty()` and `PartySlot` (the backend's `bot/getParty/0`), replacing 14 copies and two inline reads. The seven local HGSS tile copies use `static.ts`'s `readTile`, and `headbutt.ts`'s FR-11 text is `builtFromTile()`, built from it. The five game memory readers stay in their modules as kept sites: `readTile` in `static.ts`, `dppt-starter.ts` and `rs-wild.ts`, `readParty` in `dppt-starter.ts` and `rs-training.ts`. R15 at 78.
- **The backend client (#996 P5).** `driver.ts` holds the one backend base URL and exports `rest(method, route, body?)`, which returns `{ status, text, json }` and logs each call to `steps.log`, and `dashboardState()`, position 0's entry of `bot/getDashboardState`, not logged because it is polled. `rest` moves from `milestones.ts` and `dashboardState` from `rs-wild.ts`; every other raw `fetch` to the backend (49 calls in 33 files) uses one of them, with `.ok` read as status 200, which every route they call answers on success, and the local `API` constants are deleted. The local-store guard moves with `rest`: before its first request other than GET in a process, `rest` runs `localStoreHosts()`, which reads the backend's Mongo and Postgres hosts from its user secrets, then `appsettings.json`, the order the backend reads them, and throws unless every host is localhost or 127.0.0.1, so no write is sent before that check has passed. `startBackend` refuses to spawn while a backend it did not start answers on port 5000, and returns only once the process it spawned has logged `Now listening on` port 5000 and answers. R15 at 27.
- **Database, settings, Discord read and ApiHawk POST (#996 P6 and P7).** `driver.ts` exports `settings()` (the Postgres environment, the Discord token, the shiny channel and the Mongo URI, from the backend's user secrets, then `appsettings.json`), read once per process; its first read runs `localStoreHosts()` and throws before it returns anything unless both stores are local, so `psql(env, sql)` and `mongo(script)` are never handed a store that is not on this PC. `mongo` prints `EJSON.stringify` of its script through mongosh. `settings` and `psql` move from `static.ts` and `mongo` from `milestones.ts`, whose `config()` keeps its two folders and spreads `settings()`; the copies in `rs-wild.ts`, `headbutt.ts` (`pgEnv`) and seven specs are deleted, and `rs-wild.ts`'s `caughtCount(rom)` drops its URI. `discordGet(route)` is the one authorised Discord GET, with the token from `settings()`, never logged, and a throw naming the route on a non-2xx; it serves the eight existing read sites and sends nothing. `apiHawk(body)` is the one POST to ApiHawk's memory port, called by `readMemory`, `writeU8` and `hgss-plan-weekday`'s `chain()`. R15 at 18. After review, the check and the values come from one read and one parse (`local-stores.ts localStores`): every Mongo host and every Postgres `Host` or `Server` is judged, a failed secrets read throws, and the shell's `PG*` and `MONGO*` variables are removed from what `psql` and `mongosh` get. A second review pass made the Mongo check an allow-list: `MongoDbUrl` must be a single optional userinfo and a comma list of hosts with no `@`, `/`, `?` or `#` inside a part, `MongoDbDatabase` letters, digits, `_` or `-`, and the URI carries `?directConnection=true`.
- **Fixed waits, kept waits and R15 as an error (#996 P8).** `driver.ts` exports `shownSubscriptions(admin)`, which polls until the Admin window's Active Subscriptions list shows as many rows as this PC's `subscriptions.json` holds (0 when the file is absent; `SUBSCRIPTIONS` moves there from `milestones.ts`) and returns the row texts; it replaces the 12 identical 2 s waits in the HGSS Route 33 specs. It also exports `settle(ms, reason)`, a fixed wait that writes its reason to `steps.log`. Every kept fixed wait is a `settle` with its reason in the call: 20 former `sleep` settles and `hgss-rates-clock`'s 2-minute `waitForTimeout` (the negative checks, measurements, screenshot evidence, stability checks, the `dashboard-alive` settles, `hgss-milestone-complete`'s wait after the flee and the conversions deferred under Open). R15 is `error`: a `waitForTimeout`, a `sleep` outside a `while` or `do` poll loop, a raw `fetch`, or a local declaration named after a `driver.ts` helper fails `npm run lint`. The kept sites are named by file and name in `eslint.config.mjs`: the five game memory readers, the `waitForLine` wrappers in `static.ts` and `rs-wild.ts`, and `local-stores.ts`'s `mongo` host list. The backend-log reader no longer throws on a damaged line: a line that starts with `{"` and does not parse yields its longest JSON-object prefix as an entry and the rest as text, or the whole line as text. R15 at 0, its baseline line removed.


## Wave D ledger (2.9)

- **Running count, the sum of `R17.txt`.** 7,262 before wave D; 7,042 after #997 P2 (`Pokemon/`, `Macro/`, `Bot/`, `Context/`: 388 comment lines to 177, 11 R18 entries cleared); 6,871 after #997 P3 (`Milestones/`, `Pathfinding/`: 276 comment lines to 111, the 20 load-zone labels in `CustomLoadZoneMappings.cs` kept, 41 R18 entries cleared); 6,754 after #997 P1 (`Scripts/` with `Maps/` and `Milestones/`: 1,191 comment lines to 1,077, of which 1,026 are the kept dex labels on `PokemonNames.Names`; 26 R18 entries cleared); 6,667 after #997 P4 (`Controllers/`, `Persistence/`, the root files, `Util/`, `Tools/`: 123 comment lines to 44, 27 R18 entries cleared); 6,521 after #997 P5 (`Emulators/` with `Dolphin/`: 262 comment lines to 119, 116 of them in `R17.txt`, the 11 packet-offset labels in `DolphinPad.cs` kept, 14 R18 entries cleared); 6,411 after #997 P6 (`Games/` root files: 164 comment lines to 54, 3 R18 entries cleared); 6,258 after #997 P7 (`Games/Hgss`, `Games/Rs`, `Games/Dppt` without `DpptPointerService.cs`: 359 comment lines to 207, 32 R18 entries cleared); 6,023 after #997 P8 (`Service/` bot control and hosting: 345 comment lines to 114, 110 of them in `R17.txt`, 62 R18 entries cleared); 5,720 after #997 P9 (`Service/` data, saves and readers with `BattlePokemonParser/`: 474 comment lines to 171, 37 R18 entries cleared); 5,418 after #997 P12 (`BotEvents/` static, eggs, orchestration and plans, with `Factories/` and `Target/`: 485 comment lines to 185, 179 of them in `R17.txt`, 84 R18 entries cleared); 5,080 after #997 P10 (`BotEvents/` navigation, battle, encounters and Pickup: 623 comment lines to 289, 285 of them in `R17.txt`, 65 R18 entries cleared); 4,770 after #997 P11 (`BotEvents/` starter hunts and Wishmaker: 446 comment lines to 139, 136 of them in `R17.txt`, 61 R18 entries cleared); 4,515 after #997 P13 (tests, part a: battle, navigation, encounters, pathfinding: 516 comment lines to 261, the 10 data labels in `RsBattleEventTests.cs`, `SpinEncounterEventTests.cs` and `RsMapProcessorTests.cs` kept, 44 R18 entries cleared); 4,394 after #997 P14 (tests, part b: parsers, readers, save files, flavor steps, emulators, fakes: 610 comment lines to 490, 211 of them the data labels on test data rows and address constants, 17 R18 entries cleared); 4,109 after #997 P17 (`Service/Pointers/` and `Games/Dppt/DpptPointerService.cs`: 542 comment lines to 257, one line per pointer-service member under the owner's ruling, 6 R18 entries cleared); 3,973 after #997 P15 (tests, part c: hunts, plans, milestones: 359 comment lines to 225, 217 of them in `R17.txt`, the 4 data labels kept, 90 R18 entries cleared); 3,916 after #997 P16 (tests, part d: infrastructure, configs, rule tests: 157 comment lines to 102, 91 of them in `R17.txt`, the 10 data labels kept, 4 R18 entries cleared). `R18.txt` is now empty, so any banned comment pattern fails `ci-local`. The 135 species-name labels on `Gen3PokemonParser.HoennNationalDex` stay, by the owner's ruling in the next bullet.
- **Owner ruling on address comments and data labels (relayed by the plan session, 2026-12-13).** Asked whether pointer tables keep one comment line per address or only where the name does not explain itself, and whether the species and dex labels on the lookup tables (1,308 lines) are kept or deleted, his words: "keep both, one line per address and the labels". So each pointer-service member keeps one comment line and FR-9 of `game-profile.md` stands; the labels stay in `PokeApiParser.cs`, `Gen3PokemonParser.cs` and the tests, and data labels on lookup-table rows stay in every wave D PR. He was not asked about, and did not approve, a change to how R17 counts: those lines stay counted, and the planner's estimate with every label kept is about 2,903 against the limit of 3,682.
- **The final number.** The sum of `R17.txt` is 3,916 after the 17 PRs (1000, 1004, 1007 to 1012, 1014, 1016 to 1018, 1020 to 1023 and 1025). The plan's measure was at most half of 7,365, which is 3,682; 3,916 is 234 above it. The measure was missed and the owner accepted the count: asked on 2026-12-13 by the plan session, with a count of about 3,917 against 3,682 before the last two PRs merged, whether to accept it or meet 3,682, his words: "accept the count at 3,917". The reason for the miss is the lines his two rulings above kept, about 1,300 data-label lines and 257 pointer-member lines; a trimming pass over the lines the reviews listed as removable would have saved about 60 to 80 and still missed. No trimming pass, no change to how R17 counts, no table excluded: R17 stays a ratchet at 3,916 and only shrinks.

## Gaps at the Phase 2 review

Paths with no emulator run, or a run that cannot pass unattended, when the plan session reviews the feature branch. The wave C paths with no scenario are listed under "Open".

- **Headbutt.** The Headbutt event has had no emulator run in Phase 2 at all. None of its seven scenarios (`hgss-headbutt`, `-sideways`, `-cutin`, `-dead-tree`, `-shiny`, `-anchor`, `-greyed`) can be staged: each needs a ROM copy named `HG-Headbutt` (`-anchor` uses `HG-Headbutt2`, `-cutin` `HG-Headbutt-CutIn`, `-greyed` `HG-Headbutt-NoMove`) and a save standing at a headbutt tree, and no such staged save exists. No wave C wait conversion was made in `HeadbuttEncounterEvent.cs` itself; its commits on this branch are #869d (PR 890, a catch's log line), #986 (PRs 993 and 994, logging) and #997 P10 (PR 1016, comments). Underneath it the shared wait primitive was rebuilt (#915, #922, #941) and has run under every other HGSS hunt. Covered by unit tests only: the stalled return macro (`HeadbuttEncounterEventTests.ReturnMacroThatNeverFinishesIsClearedAndCountsAsAMiss`), a failed party read at a Headbutt Start (`HeadbuttAvailabilityTests`), and the Start refusal as an HTTP 400 (on the emulator asserted only by `hgss-headbutt-greyed`, which cannot run, and since #1002 by two tests through the real `ControllerExceptionFilter`).
- **Wishmaker (Dolphin).** No emulator run in Phase 2; held for staged saves and the Sapphire ROM.
- **Production log mode.** Covered by hermetic tests only, no emulator run: `LoggingTests`' four Production tests (`ProductionAddsTheDatedFileNextToTheConsole`, `AFileLineIsOnDiskWhenLogReturns`, `AnExceptionGoesInItsOwnField`, `ALockedFileDoesNotStopTheCallerAndTheNextLineLands`) and `AnUnknownLogModeStopsStartup`.
- **`hgss-route33-train` and the three specs that need the operator's Discord click.** They reach the move question, which waits for the owner; one run on 2026-12-13 failed there for that reason and posted one question to the owner's Discord channel.
- **`dashboard-alive`.** It fails at its sprite-file check on `main` too; filed as issue 1001 and left out of the Phase 2 exit.
- **The backend log reader.** `hgss-starter-fault` failed once on 2026-12-13 (PR 1015's batch) because an emulator's own `[Debug]` stdout landed inside a backend JSON line; fixed in PR 1026, and the scenario passed in the tip pass on `ac34ecec`. Not a gap any more; kept here as the record.

## Open

- `dashboard-alive` fails at its sprite-file check (no sprite files in Recent) on `main` (`469c896`), on the feature tip and on PR 984 alike, 2026-12-13. Not from this phase; the cause is not found. `PokemonDashboard/public/Animated/Default` is empty or absent in the main checkout, which may be it.
- The HGSS starter hunt's only scenario is `hgss-starter-fault`, which covers its failure paths, not a full hunt to a saved shiny. Task 2.4 extends it, or adds a second scenario, before that hunt's sleeps are touched.
- The five QA saves are built (PKHeX, 2026-12-11; hashes on #917). Four load and pass (PR 939). `qa-route33-evolve-learn` and the three specs that need the operator's Discord click (`evolve-learn`, `evolve-learn-replace`, `train-replace`) wait for a run with the owner present; `hgss-static-refusals` and `hgss-primo-egg-refusals` are restaged (PR 946), so no spec names `Pokemon HeartGold` for an unattended run any more.
- A cancel with the Discord move question open does not complete (`hgss-route33-train`, PR 928's run). The owner ruled it a non-case on 2026-12-11: the operator never cancels there. #935 is closed as not planned and nothing changes in the code; no scenario cancels while the question is open.
- `LevelUpFlow`'s move-question path has no unattended judge, and task 2.8 leaves it so (#996, ruling 3). The answer reaches the backend only as a Discord button click (`DiscordBotService` waits on `ButtonExecuted`), which a bot token cannot press, so a spec could answer only through a backend seam, which is product code. The decline branch runs unattended only with Discord logged out, and the backend reads its token from the owner's user secrets with no override; logging it out for a run would mean copying those secrets into a run folder, which is refused. `discordGet` reads the question and the edited answer in a run with the owner present: `hgss-route33-evolve-learn` (decline), `hgss-route33-evolve-learn-replace` and `hgss-route33-train-replace` (replace).
- `dppt-starter-shiny` (pt) failed once in four runs on PR 945: after the hunt parked the shiny, the scenario's battle playback read `NoEmulator` (`dppt-starter.ts`, "the parked emulator does not answer"). The backend log shows no error. Three more runs on the merged tip (`f4de58d`) all passed, so it stands at 6 of 7. Not traced; a second occurrence is traced before any fixed-sleep work on the DPPt step files, starting with what that read got from the backend and whether the park hands the emulator client over at that moment.
- Paths changed in wave C with no scenario, so the end-of-plan regression list shows them as gaps: the battle switch (`BattleOrchestratorEvent.WaitForSwitchAsync`, PR 943), the Togepi egg hunt (PRs 921, 938), the Primo egg walks through the navigator's converted loops (PR 944). Each was a pause-only change with its unit tests unchanged. Also "RS starter find and save" (`RsStarterHuntSteps.SaveAfterShinyAsync`, #947 part B), judged by its unit tests until #948's scenario exists. Also Togepi's save after the find, a blind `SaveGame` macro whose save nothing reads before the catch is recorded (#959's audit; see the ledger). Also the starter hunt's second wait for cancellation (`MultiStarterHuntEvent.WaitForAResumeAsync`, #963), reached only with every emulator slot holding a parked shiny and an entry left: no scenario and no unit test. Also "RS starter on Ruby": `rs-starter` stages Sapphire only, so the launch and reset gates on Ruby rest on the #967 readings.
- `PokemonStateReader.cs`'s two R1 sites are carried into the Phase 4 spec as a named item on task 4.4.
- `RsPointerService.cs` has 53 comment lines that still end `QA: none yet`: addresses with no emulator reading recorded.
- Issue 1024, reported on v0.1.10 (a wild encounter on the last step back to the anchor parks the hunt mid-battle): a fix will meet different wait code at `NavigatorEvent.WaitForSegmentEndAsync`'s callees and in `RunEncounterEvent.cs` on this branch, since #940, #965 and #915 rebuilt those loops.
- The Togepi egg hunt does not keep the save-park contract: `HgssTogepiEggEvent.SaveAndFinishAsync` runs the `SaveGame` macro blind, then `Task.Delay(1000)`, with no gated save and no park, so an unconfirmed save after a shiny hatch is not caught. It has no runnable scenario and needs its own task (found in #997 P12's review).
- For the owner: a parked hunt's reason shows only in the backend log (and, for a stopped catch save, on Discord); the dashboard card shows Waiting and Resume for every park. A park-reason field on the card would be a DTO member and a dashboard change for every park; no task is cut for it (#959).


- `hgss-wild-catch-resume` resent one touch in nine runs (the Poké Balls pocket, HeartGold): the whole read was unchanged 1 s after the touch, so the press was dropped, not doubled. The pocket's gate (bag input state 1) reads ready slightly before the pocket takes touches. QA code only; the gate is tightened if a resend shows again.

- A backend built in a new worktree path raises a Windows Firewall prompt that holds the foreground and blocks the hotkey scenarios; coders do not run the emulator from worktrees, and the orchestrator runs scenarios from the main checkout. No run is owed behind it: the start-menu-open variants (PR 975) and `hgss-route33` for PR 966 passed on `e7b2cff`.

- The six log-and-rethrow catches log the exception and rethrow it, so it shows again in the runner's crash line; rule 10 would delete the log line, a behaviour change left out of 2.7b: `BotEvents/BattleOrchestratorEvent.cs:422`, `Service/DiscordBotService.cs:192` and `:347`, `Service/ElectronHub.cs:33`, `Service/NotificationService.cs:37`, `Service/SmogonDamageService.cs:129`.
- `Service/DiscordBotService.cs:280`, the existing shutdown-drop line (`dropping message: {Message}`), names a placeholder `Message`, which the JSON formatter also writes as the entry's `Message` key.
- The starter hunt's Resume path (`BotService.ResumeAsync` pushing `Resume` into the running hunt) runs with no logging scope: its lines carry no `event`, `emulator` or `flavor`.
- A starter wave's losing emulators log their close lines outside the `emulator` scope: `MultiStarterHuntEvent.RunOneAsync` opens the scope inside its `try`, after `BuildGameContext`, which can throw there, so the `catch` and `finally` lines have only the event's scope.
- The headbutt scenarios have had no emulator run since the #983 reader change.
- `PathfindingService.GetNeighboringMapPoint`'s whirlpool step takes the one tile beyond the whirlpool, not the first water tile; a code comment, deleted in #997 P3, said it should search until water or confirm whether `0x22` is a surf tile (Tohjo Falls).
- `MapService`'s `mapLookup`, `botMapLookup`, `botMapGameIds` and `Maps` are mutable fields with no rule 9 comment; they are written only by the public `LoadMaps`, called from the constructor.
- `Emulators/` (#997 P5): mutable fields with no rule 9 comment in `BizHawkApiHawkLauncher.cs` (`_process`, `_processStarted`, `_hwId`), `BizHawkClientBase.cs` (`_http`, `_disposed`), `BizHawkReaderWriterLock.cs` (`_readerLock`, `_writerLock`, `slots`, never reassigned) and `Dolphin/DolphinLauncher.cs` (`_process`, `Memory`, `GbaSavePath`); window-message constants with no comment line in `BizHawkApiHawkLauncher.cs` (`WM_CLOSE`) and `Dolphin/DolphinGbaWindow.cs` (`WM_KEYDOWN`, `WM_KEYUP`, `WM_CONTEXTMENU`, `VK_RETURN`, `VK_DOWN`).
- `MapProcessor.GatherEventFiles`' copy loop under `if (true)` is redundant (the same warp-pair test still runs in `GraphProcessor`) and can be deleted later.
- `GraphProcessor.PruneEdges` drops both of two edges with the same capability mask and cost, so a duplicate edge vanishes; it matters only when `graph.bin` is regenerated.
- `BotService.ResumeAsync` (for the starter hunt) awaits the running hunt's `ExecuteWithResultAsync` while holding the registry gate (`EmulatorSlotRegistry.Gate`, taken by `ExecuteEvent`). The gate is a `SemaphoreSlim`, async-compatible, not a `lock`, so AGENTS.md rule 9's "never lock across an await" is not broken by the letter; but it is held across a long await on a running event, which is why readers must never take it (#997 P8 corrected the `Gate` comment to name this case).
- `Service/` bot control (#997 P8): mutable fields with no rule 9 comment in `DiscordBotService.cs` (`isReady`, set and tested in `OnReadyAsync` on each Ready; `messageQueue`, `guildId`, `newMoveChannelId`, `metadataService`, never reassigned, not `readonly`) and `BotService.cs` (`botFactory`, `provider`, `hubContext`, `settings`, `romInfoService`, `profiles`, never reassigned, not `readonly`).
- `Service/` data and readers (#997 P9): mutable fields with no rule 9 comment in `PokemonPersistenceService.cs` (`notifies`, a `List` added to by `SubscribeToNotifications` and read by both consumer loops; `_encounterDao`, `_caughtPokemonDao`, not `readonly`; and the dead `CaughtPokemon` bag, assigned and never read), `PokemonPersistenceService.cs`' `PokemonCounts` (`encounters`, `shinyEncounters`, `shiniesCaught`, changed through `Interlocked`), `PokemonMetadataService.cs` (`_metadata`, `_nameLookup`, `_moveMetadata`, filled in `InitAsync`, then read only), `SmogonDamageService.cs` (`engine`, one `V8ScriptEngine` every bot's battle calls), `RomInfoService.cs` (`snapshot`, `volatile`, replaced whole; its comment gives the why, not the protection) and `NotificationService.cs` (`phaseInfoService`, not `readonly`).
- `NavigatorEvent.FindPoisonEvent`'s "alive now at 0 HP" branch guards a field faint that HGSS cannot produce (`pointer-discovery.md`, "Poison": the poison step stops at 1 HP), against AGENTS.md rule 8. A code follow-up; #997 P10 removed the comments that assumed the faint.
- HGSS starter hunt (`MultiShinyHunterEvent`), recorded on #916: a run started by `CreateAndHuntTask` or `ResumeHuntTask` that throws is lost without a log line (a discarded `Task.Run`) and its slot is not refilled for the rest of the run; a new game id whose save creation failed stays `false` in `GameIds`, and the next start resumes it as if its save existed. And after the first shiny, `await Task.WhenAll(tasks)` rethrows a loser's non-cancellation fault and fails the event after the find is saved, while the cancel path's `await Task.WhenAll()` has no arguments and awaits nothing. #997 P11 deleted the code notes that were their only record.

- The soft-reset starter hunt writes its milestone document whole (`MultiStarterHuntEvent.RunOneAsync`, `ResumeOldestAsync`), so two concurrent writes can lose a `PendingShinies` entry or a just-recorded `CompletedStarters`/`CompletedFinds` entry: #1019.

- `RouteSearchTests.cs` (#997 P13) gives map sizes in two orders: "a 1 x 7 corridor" for `new Map(1, 7)` (height by width) and "map 1 (3 x 5)" for `new Map(5, 3)` (width by height).

- `Gen3PokemonParserTests.RoundTrips_UnderEverySubstructurePermutation` (#997 P14) says "every" in its name but covers 5 of the 24 substructure orders (`pid % 24` = 0, 1, 7, 9, 23); the pin test against `ReferenceSubstructOrder` is what guards the table.

- The test fakes differ from the real client in ways no comment states (#997 P14): `FakeMemoryClient`'s anchor-addressed party read returns zeroed blocks; its `ReadByteAsync`, `ReadUShortAsync` and `ReadUIntViaPointerAsync` return 0 whatever is placed; `ReadUShortViaPointerAsync` is not recorded in `PointerReads`; `FakeBot.Addresses` uses RS revision 1.
- `docs/research/pointer-discovery.md:606` cites `HgssDataReader.cs:15`, a file deleted in #125 P7 (`game-profile.md:152`); the row is stale (found in #997 P17's review).
- `docs/research/static-encounter-milestones.md:228` still says the save app's pointer chain was seen in one session (reading 3); reading 3a read it again on both versions (found in #997 P17's review).
- `docs/specs/game-profile.md:198` cites `RsPointerService.cs:58-64`, which no longer points at the lines it means (found in #997 P17's review).
- Fixed waits deferred from #996 P8, each a `settle` that names the state in its reason: the five `dashboard-themes` settles should poll `app.firstWindow()` and its load state, `app.windows()` for the `card=phase` window and its load state, the phase window showing `PHASE`, Recent showing `n` encounter rows, and the Window Layout tab's content visible; `hgss-rates-clock`'s 2-minute wait should poll the `DECIDE` line count reaching its value at the boundary + 3, with a 6-minute timeout. `hgss-milestone-complete`'s 3 s wait after the flee stays a kept site: the state it waits for is not known (#996, ruling 5).

## Carried to Phase 3

- `GameState.Bot`, `Target` and `Milestone` keep `= null!` (task 2.10, #866). The starter, Wishmaker, plan and Primo-walk states have no honest value for them, so a dummy would hide that. Plan task 3.5, the `GameState` split, removes them. `Profile` is `required` and `BotService` is nullable.

## Deferred to Phase 4 by R19

Placements the R19 baseline decided, because the right home would have added a legacy line. Each moves when its folder has a rank; the Phase 4 spec is checked against this list.

| What | Where it sits now | Home it should move to |
|---|---|---|
| The two retry loops, still on `Task.Delay` (two R1 sites) | `PokemonStateReader.cs` | Converted to the wait primitive on Phase 4 task 4.4, after the folder move |
| The start-menu wait in `WaitForStartMenuAsync`, still on `Task.Delay` (one R1 site, #973) | `Service/RsStartMenuService.cs` | Moved onto `GameStateWait.TryUntilAsync` once `Service/` has a rank |
| The Gen 3 save gate, `TryUntilSavedAsync` (#947) | `Games/Rs/RsStarterHuntSteps.cs`, a starter file | With the Gen 3 save file code (`Gen3SaveFile`), once that folder has a rank; the wild catch save uses it through `SaveAsync` (#952), Wishmaker will. The `GBA/SaveRAM/<name>.SaveRAM` rule is in three places: `StarterSaveFiles`, `WishmakerJirachiEvent.PathsFor`, `RsProfile` |
| The HGSS intro gate's four addresses (#979), uncommented `private const`s, because a pointer-service member needs a provenance comment and R17 counts may only fall | `BotEvents/HgssStaticStart.cs`, beside `WaitForIntroAsync` | `HgssPointerService`, with the provenance comment its members carry (reading 7a) |

## Out of scope

Moving files (Phase 4), the game session surface and R2 (Phase 3), deleting timing settings (task 3.3).

## Changelog

- 2026-12-11: first version.
- 2026-12-11: added "Carried to Phase 3": `GameState.Bot`, `Target` and `Milestone` wait for task 3.5 (#866, option B).
- 2026-12-11: CA1031 is `error`; the allowed files and the count of 16 named under "How a rule becomes an error"; the HGSS starter hunt's new failure path added under "Open".
- 2026-12-11: IDE0005 held at 0, named under "How a rule becomes an error" (#906).
- 2026-12-11: the HGSS starter hunt maps to `hgss-starter-fault` (#910).
- 2026-12-11: baseline QA results recorded; the HGSS starter hunt's failure path passed on the emulator (PR 913), so it leaves "Open"; #914 added there.
- 2026-12-11: "Wave C ledger" added: the R1 site table and the decisions on it.
- 2026-12-11: "QA per merged task" added (PR 920, PR 921); #914 seen on `main` too; wave C issues #922 to #926 named in the ledger.
- 2026-12-11: PRs 927 to 934 merged and their runs recorded; #914 fixed and its holds lifted; the navigator's hold lifted; `PokemonStateReader.cs` held for Phase 4; R1 at 105 in 30 files.
- 2026-12-11: the cancel hang traced to the Discord wait (#935); `LevelUpFlow` listed as unjudged.
- 2026-12-11: PRs 937, 938 and 939 merged and their runs recorded; R1 at 97 in 28 files; `LevelUpFlow`'s hold lifted for the free-slot path; the five saves built; the cancel with an open move question ruled a non-case (#935 closed).
- 2026-12-11: PRs 943, 944 and 945 merged and their runs recorded; R1 at 85 in 25 files; the loops left out of the poll conversions listed; one `NoEmulator` read in `dppt-starter-shiny` (pt) added to "Open".
- 2026-12-11: the wave C paths with no scenario listed under "Open".
- 2026-12-11: PR 946 merged; the refusal specs restaged.
- 2026-12-12: the RS save write timed on the emulator; #947 cut for the save settle.
- 2026-12-12: #947 plan ruled (catch save left out, two PRs); the placements R19 deferred to Phase 4 listed.
- 2026-12-12: PR 949 merged and its run recorded; #947 part B gates the RS shiny save and deletes `SaveSettleMs`; R1 at 83 in 24 files; "RS starter find and save" added to the gaps under "Open".
- 2026-12-12: PRs 949 and 950 merged (#947 closed); R1 at 83 in 24 files; `ci-local` passes on `f8f8301`.
- 2026-12-12: #951 fixed Resume with the copy's save file missing: Ruby and Sapphire now say the shiny is still on the paused emulator; removed from "Open".
- 2026-12-12: #952 PR A gates the RS catch save on the save file (`RsStarterHuntSteps.SaveAsync`, the BizHawk directory from `Startup`); the R19 row for it removed; R1 unchanged at 83, the HGSS half and the shared delay held.
- 2026-12-12: PR 954 merged and its runs recorded; the HGSS save gate's values read on SoulSilver; #952 part B held for a catch-save scenario on both versions.
- 2026-12-12: #955: `hgss-wild-catch-resume` passes on HeartGold and SoulSilver; the start menu values read the same on both; the hold on #952 part B updated.
- 2026-12-12: PR 956 merged (#955 closed): `hgss-wild-catch-resume` passes on HeartGold and SoulSilver; #952 part B's hold lifted.
- 2026-12-12: the HGSS write time and a B during the write read on the emulator; ledger line added.
- 2026-12-12: #952 PR B gates the HGSS catch save (`HgssStaticStart.SaveAsync` from `HgssProfile`) and deletes the shared `Task.Delay(1000)` in `CheckForCatchAsync`; R1 at 82 in 23 files; the R2 site in `HgssProfile.cs` gone.
- 2026-12-12: PR 958 merged (#952 closed) and its runs recorded; R1 at 82 in 23 files; `ci-local` passes on `e0d9995`.
- 2026-12-12: #957: `HgssStaticStart.WriteStale` 30 s to 120 s for all three callers; the write's length added to the research doc as open reading 3c; the guide's SoulSilver save notes corrected to readings 3a and 3b.
- 2026-12-12: #959 PR 1a: a catch save that stops parks the hunt in Waiting with the catch kept, logs the stop and sends it to Discord; the RS save waits for a free field before `T.Start`; Togepi's unchecked save added to the ledger and the gaps; the dashboard park-reason field added to "Open".
- 2026-12-12: PR 962 merged and its runs recorded; `ci-local` passes on `1abdb8f`; closing menus before the save filed as backlog #961.
- 2026-12-12: #963: the two waits for cancellation in `MultiStarterHuntEvent` end on the cancel (`WaitAsync`); a cancel at the park ends as a cancel, without `Queue finished.`; judged by `pt-starter-shiny-cancel`; the second wait added to the gaps; R1 at 80 in 23 files.
- 2026-12-12: PR 964 merged (#963 closed) and its runs recorded; R1 at 80 in 23 files.
- 2026-12-12: #965: the navigator's 1 s poison poll moved onto `TryUntilAsync` with `interval`, the party reads unchanged; the two confirm gaps and `PressThroughScriptAsync`'s pause stay; R1 at 79 in 23 files.
- 2026-12-12: PR 966 merged (#965 closed) and its runs recorded; R1 at 79 in 23 files; the runs owed behind the firewall prompt listed under "Open".
- 2026-12-12: where wave C ends agreed with the plan session; #967 cut for the RS starter's launch and soft-reset settles.
- 2026-12-12: #968 (task 2.3): the DPPt starter's soft-reset poll moved onto `TryUntilAsync` with `interval` and `deadline`; it was a poll, not a fixed sleep; R1 at 78 in 22 files.
- 2026-12-13: #967: the RS starter's launch and soft reset wait for the intro to take keys (35 s deadline); `LaunchSettleMs` and `SoftResetSettleMs` deleted; R1 at 76 in 21 files; the readings in `rs-wild-encounter.md`; `Bot.LaunchAsync`'s 5 s on the ledger as a launch wait still to be ruled; "RS starter on Ruby" added to the gaps.
- 2026-12-13: PRs 969 and 970 merged (#968, #967 closed) and their runs recorded; R1 at 76 in 21 files; `ci-local` passes on the merge commit of PR 970.
- 2026-12-13: #959 PR 1b (PR 975): the start-menu-open variants of `hgss-wild-catch-resume` (hg, ss) and `rs-wild-catch-resume` pass; the park is judged on the emulator; `hgss-route33` for PR 966 passed; the owed-runs item under "Open" replaced by the worktree firewall note.
- 2026-12-13: #971: the three sleeps after the HGSS static and Primo save flushes and the two after their continue macros deleted, with `postContinueDelayMs`; the two `SoftResetDelayMs` sleeps on the ledger as waiting on the HGSS reset reading; R1 at 71 in 20 files.
- 2026-12-13: #973: the pause after each RS start-menu cursor press deleted; the menu-wait poll kept and listed under "Deferred to Phase 4 by R19"; R1 at 70 in 20 files.

- 2026-12-13: PRs 977, 976 and 978 merged and their runs recorded; #972's rulings on the launcher and the launch stagger under "Sleeps kept"; #974's readings found the HGSS title gate, and #979 applies it (the two soft resets, Launch + Continue, the new save's flush wait); `Bot.LaunchAsync`'s 5 s is ruled kept on #979 because Wishmaker's first A would be dropped without it; R1 at 70 in 20 files.

- 2026-12-13: #979 PR A: the HGSS static and Primo soft resets wait for the intro to take keys (`HgssStaticStart.WaitForIntroAsync`, 35 s deadline); `softResetDelayMs` deleted from both hunts; R1 at 68 in 18 files; the gate's consts listed under "Deferred to Phase 4 by R19".

- 2026-12-13: #979 PR B: `GameProfile.WaitForIntro` (HGSS, RS); Launch Bot + Continue's 4 s converted to it; `CreateSaveEvent`'s 10 s before the flush deleted and its 10 s after launch held with the HGSS starter hunt; `Bot.LaunchAsync`'s 5 s under "Sleeps kept" with its callers; R1 at 66 in 17 files.

- 2026-12-13: #982 (task 2.7a): JSON console logging in both modes and dated files in Production (`LogMode`, `LogDirectory`); "Logging ledger" added with the flush, the 2.7b convention and its example; Production keeping the console recorded as a deviation from the plan row; a failed file append reports once and does not throw (PR 984 review).

- 2026-12-13: #983 (2.8): one `backendLog` reader in `driver.ts` for plain and JSON console lines; "QA shared helpers (2.8)" added.

- 2026-12-13: #986 (task 2.7b) done: 306 `Console` lines to `ILogger` in PRs 987 to 994, 67 kept in 11 files; R5 keyed per file in the ratchet; the level rule settled in one place; the deviations and five follow-ups added under "Open".

- 2026-12-13: #996 P1 (2.8): one `sleep` and one `sha256` in `driver.ts`, every copy deleted; R15 from 176 to 116.

- 2026-12-13: #996 P2 to P4 (2.8): one `waitForLine`, `readParty` and HGSS `readTile` for the QA scenarios, the copies deleted; R15 from 116 to 78.

- 2026-12-13: #996 P5 (2.8): one `rest` and one `dashboardState` in `driver.ts`, with the local-store guard on every write; every raw backend `fetch` in the QA scenarios goes through them; R15 from 78 to 27.

- 2026-12-13: #997 P2 (2.9): comments in `Pokemon/`, `Macro/`, `Bot/` and `Context/` cut to the keep-list, 388 lines to 177 (the 135 species labels wait on the owner); "Wave D ledger (2.9)" added; R17 sum from 7,262 to 7,042.

- 2026-12-13: #1002: a timed-out party read at a Start reaches `ReadPartyAsync` as a `TaskCanceledException`, already caught; no product change, two tests for the Headbutt and Pickup Starts.

- 2026-12-13: #997 P3 (2.9): comments in `Milestones/` and `Pathfinding/` cut to the keep-list, 276 lines to 111 (20 data labels kept); `RouteSearch`'s segment rule moved to `rs-navigation-and-training.md`; R17 sum from 7,042 to 6,871.

- 2026-12-13: #997 P1 (2.9): comments in `Scripts/` (with `Maps/` and `Milestones/`) cut to the keep-list, 165 lines besides the data labels to 51; the 1,026 dex labels stay (owner ruling); the RS warp decomp sources moved to `docs/research/rs-navigation-and-training.md`; R17 sum from 6,871 to 6,754.

- 2026-12-13: #997 P4 (2.9): comments in `Controllers/`, `Persistence/`, the root files, `Util/` and `Tools/` cut to the keep-list, 123 lines to 44; R17 sum from 6,754 to 6,667.

- 2026-12-13: #997 P5 (2.9): comments in `Emulators/` and `Emulators/Dolphin/` cut to the keep-list, 262 lines to 119 (11 data labels kept); R17 sum from 6,667 to 6,521.

- 2026-12-13: #997 P6 (2.9): comments in the root files of `Games/` cut to the keep-list, 164 lines to 54; R17 sum from 6,521 to 6,411.

- 2026-12-13: #997 P7 (2.9): comments in `Games/Hgss`, `Games/Rs` and `Games/Dppt` (not `DpptPointerService.cs`) cut to the keep-list, 359 lines to 207; the probed `gBattleCommunication[1]` values moved to `docs/research/rs-wild-encounter.md`; R17 sum from 6,411 to 6,258.

- 2026-12-13: #997 P8 (2.9): comments in `Service/` (bot control and hosting) cut to the keep-list, 345 lines to 114; R17 sum from 6,258 to 6,023; the registry gate's comment names `ResumeAsync` as the holder that awaits a running hunt.

- 2026-12-13: #997 P9 (2.9): comments in `Service/` (data, saves, readers) and `Service/BattlePokemonParser/` cut to the keep-list, 474 lines to 171; R17 sum from 6,023 to 5,720.

- 2026-12-13: #996 P6 and P7 (2.8): one `settings`, `psql` and `mongo` in `driver.ts`, with `settings()` checking that the stores are local on its first read; one `discordGet` and one `apiHawk`; the copies deleted; the `LevelUpFlow` Open item says why that path has no unattended judge; R15 from 27 to 18.

- 2026-12-13: #997 P12 (2.9): comments in `BotEvents/` (static, eggs, orchestration, plans) and `BotEvents/Factories/` and `BotEvents/Target/` cut to the keep-list, 485 lines to 185; R17 sum from 5,720 to 5,418; the Togepi save-park gap added under Open.

- 2026-12-13: #997 P10 (2.9): comments in `BotEvents/` (navigation, battle, encounters, Pickup) cut to the keep-list, 623 lines to 289; R17 sum from 5,418 to 5,080; the log-and-rethrow line in `BattleOrchestratorEvent.cs` is now line 422; the `FindPoisonEvent` follow-up added under Open.

- 2026-12-13: #997 P11 (2.9): comments in `BotEvents/` (starter hunts, Wishmaker) cut to the keep-list, 446 lines to 139, the held files comment-only; R17 sum from 5,080 to 4,770; the two `MultiShinyHunterEvent` defects (#916) and the starter hunt's whole-document writes (#1019) added under "Open".

- 2026-12-13: #997 P13 (2.9): comments in the battle, navigation, encounter and pathfinding tests cut to the keep-list, 516 lines to 261 (10 data labels kept); R17 sum from 4,770 to 4,515; the `RouteSearchTests` map-size note added under Open.

- 2026-12-13: #997 P14 (2.9): comments in the parser, reader, save file, flavor step, emulator and fake tests cut to the keep-list, 610 lines to 490 (211 data labels kept); R17 sum from 4,515 to 4,394; two test-fake notes added under Open.

- 2026-12-13: #997 P17 (2.9): comments in `Service/Pointers/` and `Games/Dppt/DpptPointerService.cs` cut to one line per member (owner ruling), 542 lines to 257; the RS symbol lines, decomp header sources and the shared-table measurement moved to `docs/research/rs-navigation-and-training.md`, two HGSS start menu runs to `sinjoh-static.md`; three stale doc references added under Open; R17 sum from 4,394 to 4,109.

- 2026-12-13: #996 P8 (2.8): `shownSubscriptions` replaces the 12 subscription waits; kept fixed waits go through `settle(ms, reason)`; R15 is an error, its kept sites named in the ESLint config; the backend-log reader no longer throws on a damaged line; the deferred waits added under Open; R15 from 18 to 0.

- 2026-12-13: #997 P15 (2.9): comments in the hunt, plan and milestone tests cut to the keep-list, 359 lines to 225; R17 sum from 4,109 to 3,973; 90 R18 entries cleared.

- 2026-12-13: #997 P16 (2.9): comments in the infrastructure, config and rule tests cut to the keep-list, 157 lines to 102; R17 sum from 3,973 to 3,916; 4 R18 entries cleared, leaving `R18.txt` empty; R17's failure message no longer tells anyone to raise the baseline (orchestrator ruling 8 on #997).

- 2026-12-13: Phase 2 as built, for the plan session's review: "Gaps at the Phase 2 review" added; the PR 886 party-read 400 recorded as deliberate; #1002's reasoned exception shape and issue 1006 recorded; the `UntilCancelledAsync` line says it was never built; the wave D ledger ends on the final number (3,916 against 3,682, the owner's decision open); the 53 RS `QA: none yet` pointer lines and issue 1024 added under "Open".

- 2026-12-13: the tip pass: ten scenarios pass on `ac34ecec`, PR 1026 merged as `71ececa2`, #996 closed; the log reader gap is closed.
- 2026-12-13: #1029: `BotService`'s two party-read catch filters ask `PokemonStateReader.IsPartyReadFailure`; `R19 legacy BotService -> PartyReadUnavailableException` removed, no line added; R19 at 669.
