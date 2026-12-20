# Spec: the missed count waits for the catch check

Status: Implemented 2026-12-06 (task #751, PR #752) on `feature/missed-count-waits`. Approved by the owner, 2026-12-06 ("Yes, write the spec", with the three defaults below as proposed).
Last updated: 2026-12-06
Owner: Phil
Related: [the phase count holds after a shiny](phase-count-holds-after-shiny.md) (the held count this builds on), [count queries](count-queries.md).

## Summary

The owner, 2026-12-06: "the missed count goes up too early. we should increase the missed count on the run resume the same as the phase count going to 0."

Today a row on the counts window reads "(1 missed)" from the moment a shiny appears until its catch is recorded. On a wild hunt the bot only checks for the catch when the operator presses Resume, so the card calls the shiny missed for the whole time the operator is catching it. After this change that shiny is waiting, not missed: the row's missed number leaves it out until the bot has checked for the catch, or until the next encounter. If it was caught, no miss is ever shown; if it was not, the miss appears then.

Example: a row with 3 shinies met and 2 caught reads "(1 missed)". A fourth shiny appears. Today: "(2 missed)" at once. After: "(1 missed)" while the bot is parked; the operator catches it and presses Resume; the row reads "(1 missed)" with 3 caught. Had they run from it and pressed Resume, the row would read "(2 missed)" after the check.

## What is there today (read on `main` at 51e3f63)

- "Missed" is not stored or sent. The card works it out per row: shinies met minus shinies caught, never below 0 (`PokemonDashboard/src/renderer/src/components/PhaseCard.tsx:53`). Both numbers are the row's totals for the card's scope: the game file, or the game when the card has no game file.
- A shiny is counted as met when its encounter is recorded (`PokemonCounts.Increment`, `Service/PokemonPersistenceService.cs`).
- A catch is counted when an event calls `AddCaughtPokemonAsync`. On a wild or chained hunt that happens in `OrchestratorEvent.CheckForCatchAsync`, which runs at the start of a Resume (`BotEvents/OrchestratorEvent.cs:80`). Hunts where the bot keeps the shiny itself (static encounters, eggs, starters, Jirachi) record the catch without a press.
- Since v0.1.6 `PhaseEncounterCache` marks its count held when the last encounter counted was a shiny, on the game file's node and on the milestone's all-files node. A Run or Resume press on the game file releases a held count (`ReleaseHeldPhasesAsync`).
- `PhaseEncounterResponse` carries `PhaseCount` and the per-row counts to the card.

## Requirements

| ID | Requirement | Verified by |
|---|---|---|
| MC-1 | When a shiny is counted on a milestone, that shiny is waiting on the game file's count and on the milestone's all-files count. | Unit test on the cache. |
| MC-2 | While a shiny is waiting, the card leaves it out of the missed number of the row it belongs to. No other number on the card changes: shinies met, caught, encounters and phase are as today. | Unit test on the card's rows; unit test that the response names the waiting shiny. |
| MC-3 | The wait ends when the first of these happens: (a) a catch is recorded on that game file and milestone; (b) the bot's catch check on Resume finishes, whether or not it found a catch; (c) the next encounter is counted on that count. The dashboard is told at once in each case. | Unit tests on the cache for (a) and (c); (b) by the test the plan names. |
| MC-4 | The wait does not end at the press itself. On a hunt that checks for the catch on Resume, a caught shiny never shows as missed, not even for a moment between the press and the check. | Unit test: release of a held count leaves the wait; review of the order in the event. |
| MC-5 | The all-files count's wait ends the same ways, from whichever game file's catch, check or encounter comes first on that milestone. | Unit test with two game files. |
| MC-6 | After a backend restart nothing is waiting. A shiny that was not caught shows as missed straight away, as today. | Unit test on `BuildGameCache`: a held row loads held and not waiting. |
| MC-7 | The guide's card page and `docs/specs/count-queries.md` say what "missed" means now. | Reviewer. |

## Design

### In memory

`PhaseEncounterCache` gains, beside the held mark and under the same lock, the waiting shiny: its form code and species, or nothing. `Increment` for an encounter sets it when the encounter counts as a shiny and clears it otherwise. `Increment` for a catch clears it. A new method ends the wait and reports whether there was one. `Release` (the press) does not touch it.

One waiting shiny per count is enough: the next encounter ends the wait, so two never wait at once on one count.

### To the card

`PhaseEncounterResponse` gains the keys of the waiting shiny, in the same two namespaces the rows are keyed by: its form code and `#<species id>`. Empty when nothing is waiting. The card subtracts one from a row's missed number when the row's key is among them, still never below 0.

The card reads this from the milestone it shows. A waiting shiny on another milestone of the same game file is not left out of this card's number; that case needs two milestones sharing a species on one file with a shiny parked on the other, and is accepted.

### The catch check

On Resume, after `CheckForCatchAsync` has finished and any catch it found has been recorded, the event ends the wait for its game file and milestone through `PokemonPersistenceService`, which notifies the dashboard as an encounter does. Ordering matters: a catch goes through the catch channel, so the end of the wait must not overtake it (MC-4). The plan says how: for example by sending the end of the wait through the same channel, behind the catch.

Hunts that record their own catch end the wait by (a). Hunts with no bot on their entry end it by (a) or (c).

### At load

Nothing. The held mark is loaded as today; the waiting shiny is not, so it starts empty (MC-6).

## Cases

| Situation | Missed today | Missed after |
|---|---|---|
| A shiny appears, the bot is parked | +1 at once | unchanged |
| The operator catches it and presses Resume | back down after the check | unchanged throughout |
| The operator does not catch it and presses Resume | stays +1 | +1 when the check finishes |
| A static encounter shiny, saved by the bot | +1, then back down when the save is recorded | unchanged throughout |
| A hunt that goes on with no press | +1 at once | +1 at the next encounter |
| A shiny appears, the backend is restarted before the press | +1 | +1 after the restart |
| Two game files on one milestone, file A's shiny is waiting, file B logs an encounter | all-files card +1 at once | all-files card +1 at B's encounter; file A's card unchanged until A's check |

## Suggested task

One task, one PR.

| File | Change |
|---|---|
| `ShinyBotHunter/Service/PokemonPersistenceService.cs` | the waiting shiny in `PhaseEncounterCache`, the keys on `PhaseEncounterResponse`, the method that ends the wait and notifies |
| `ShinyBotHunter/BotEvents/OrchestratorEvent.cs` | the end of the wait after the catch check on Resume |
| `ShinyBotHunter.Tests/PhaseEncounterCacheTests.cs`, `GameEncounterCacheBuilderTests.cs` | MC-1, MC-3 to MC-6 |
| `PokemonDashboard/src/renderer/src/components/PhaseCard.tsx`, `PhaseCard.test.ts`, `types/api.ts` | MC-2 |
| `docs/guide/03-dashboard.md`, `docs/specs/count-queries.md`, this doc | MC-7 |

Nothing added: no package, interface, config key, store or folder.

## Not in scope

- Any sign on the card that a shiny is waiting.
- Remembering a waiting shiny across a restart.
- Changing when a shiny is counted as met, or the ✨ number in the header.

## Defaults, accepted by the owner on 2026-12-06

1. A next encounter with no press also ends the wait (MC-3c).
2. After a backend restart nothing is waiting (MC-6).
3. The wait ends when the catch check finishes, not at the press, so a caught shiny never flashes as missed (MC-3b, MC-4).

## Open questions

None.

## As built

- `PhaseEncounterCache` keeps the waiting shiny as `waiting` (its form code and `#species` key) under `phaseLock`, read through `Waiting`. `PhaseEncounterResponse.WaitingKeys` (`waitingKeys` on the card) copies it in both the game and the game-file builds.
- The catch channel is a `Channel<Func<Task>>`: it carries catches and ends of waits, run in queue order by its one consumer. `EndWaitAsync`, called by `OrchestratorEvent` after `CheckForCatchAsync` returns true, queues the end of the wait behind any catch the check queued (MC-4). A check that could not read the party returns false and ends no wait.
- `GameEncounterCache.EndWait` looks the game file's node up with `TryGetValue`: a game file with no node (possible after a restart) has nothing waiting, and nothing ends.
- MC-5 as built: the all-files count's wait ends at any game file's encounter (c) and at any catch on the milestone (a), but at a catch check (b) only when that check ended a wait on its own game file's count, as a held count is released. A check on a game file with nothing waiting, such as a Resume after a wipe, does not end another file's shiny on the all-files card.
- Wishmaker Jirachi logged its encounter under the game file and recorded its catch under `<game file>-WISHMKR`. Its catch ends the all-files wait, but the game file's card keeps the shiny waiting, and reads one miss fewer, until the next Jirachi encounter on that file or a restart. Before this change that card read "(1 missed)" for good. Left as is then; since Phase 7 (#697, PR 1254) the catch is recorded under the game file, so its card's wait ends with the catch.
- One waiting shiny per count has one case where the all-files card is early: game file A's shiny is waiting, then game file B meets a shiny on the same milestone, so the all-files wait is now B's. A's catch check then ends the all-files wait before B's own check. It needs two bots parked on shinies of one milestone at once. The reviewer raised it; accepted.
- A dashboard load that runs in the instant a catch is being counted can read one miss too many until the catch's own push replaces it. Every count on the card can be off this way already; accepted, no reordering.

## Evidence

- `Scripts/ci-local.ps1`: pass, 8 of 8 steps, on the task tip `9b72031` (coder and reviewer, separately; 1894 backend tests, 182 dashboard tests) and on the feature tip.
- MC-4, the order behind the catch on Resume, has no test of its own: the persistence service's catch loop cannot run in a test without the Mongo DAO. The reviewer traced it through `OrchestratorEvent`'s Resume and the catch channel's one consumer.
- The check on an emulator is: park on a shiny, catch it, press Resume (the row never reads a new miss); park on a shiny, run from it, press Resume (the miss appears after the check).
- The QA scenario `rs-wild-missed-count` (#754) makes that check on `SA-Wild`, variants `catch` and `flee` (`QA_RS_VARIANT`); see [QA automation](qa-automation.md). It ran on 2026-12-06 on Sapphire, dev PC and local databases, on the scenario's tip `65dd6ff` (the feature's code plus the scenario); all four runs passed:
  - `catch`, `qa-runs/20261206-220523-hgss-route33-dashboard`: missed 10 before the shiny, at Waiting, after the catch, at the Resume press and in all 82 samples of the card until the catch was recorded 18 s later (caught 9 to 10). Phase 0 at the press.
  - `flee`, three runs in a row, `qa-runs/20261206-220103-`, `-220229-` and `-220357-hgss-route33-dashboard`: missed unchanged at Waiting and after the flee, then +1 (7 to 8, 8 to 9, 9 to 10) in the first sample after the Resume press, with `Found pokemon: False` logged. Phase 3 to 0 at the press.
  - Two earlier runs on the scenario before its review fixes (`65dd6ff` changed only its asserts) also passed and have a composed video each (`combined.mp4`: card, Admin, emulator): `qa-runs/20261206-214727-` (`catch`) and `-214940-hgss-route33-dashboard` (`flee`).
  - Not shown: the `flee` runs cannot tell the press from the catch check, which finishes about 0.2 s after it; the `catch` runs show the wait outlasting the press. MC-5 (two game files) and the Jirachi case were not run.

## Changelog

- 2026-12-06: written from the owner's request; the three defaults accepted the same day.
- 2026-12-06: implemented (#751); status and As built.
- 2026-12-06: PR number, two accepted cases in As built, and Evidence added at close-out.
- 2026-12-06: Evidence names the QA scenario `rs-wild-missed-count` (#754).
- 2026-12-06: the scenario's run folders and results.
