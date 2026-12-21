# Spec: the phase count holds after a shiny

Status: Approved by the owner, 2026-12-05. Implemented 2026-12-05 (task #743, PR #744) on `feature/phase-count-holds-after-shiny`.
Last updated: 2026-12-05
Owner: Phil
Related: [count queries](count-queries.md) (where `PhaseCount` is defined and loaded).

## Summary

The owner, 2026-12-05: "the phase count drops to 0 when I see a shiny. I dont really get to see how long that phase lasted. I'd like it to increase 1 from the shiny and return to 0 when I press run/resume."

Today the card's "Phase:" number is the encounters since the last shiny, so the shiny itself sets it to 0 and the length of the phase it ended is never shown. After this change the shiny counts as the phase's last encounter, the number stays on the card while the bot is parked, and it returns to 0 when the operator presses Run or Resume on that game file.

Example: 1,233 encounters, then a shiny. Today the card reads 0. After: it reads 1,234 until Run or Resume, then 0, then 1, 2, 3.

## What is there today (read on `main` at 00c17af)

- The number is `PhaseEncounterCache.PhaseCount` (`Service/PokemonPersistenceService.cs:428`). `Increment` sets it to 0 on a shiny and adds one otherwise (`:436`). One consumer loop writes it (`ProcessEncounterAsync`, `:73`).
- There are two of them per milestone: one per game file (`GameLevelCache[file]`) and one across all game files. A card fixed to a game file shows the first; a card with no game file shows the second (`PhaseCard.tsx:89`).
- At backend start it is loaded by `PostgreSQLEncounterDao.GetPhaseProgressAsync` (`:58`): rows after the last shiny, per milestone and file, and per milestone. A group whose last row is a shiny loads as 0.
- Every Run and Resume press on a bot goes through `BotService.ExecuteEventUnderGate` (`Service/BotService.cs:276`), which already knows the bot's game flavor and game file after the action starts (`:292`). The multi-emulator starter hunts have no bot on their entry.
- Nothing else reads the number: not Discord, not completion, not targets. A shiny that fails the legality check is not a shiny here (`CountsAsShiny`) and counts as an ordinary encounter, before and after.

## Requirements

| ID | Requirement | Verified by |
|---|---|---|
| PC-1 | A shiny adds one to the phase count, as any encounter does, and marks the count held. Both counts (the game file's and the milestone's) do this. | Unit test on `PhaseEncounterCache.Increment`. |
| PC-2 | A Run or Resume press on a bot sets every held count of that bot's game file to 0 and clears the mark, whatever the milestone, and the dashboard is told at once. A count that is not held is left alone, so a hunt that was cancelled and run again keeps its count. | Unit test: held goes to 0; not held is unchanged. |
| PC-3 | An encounter that arrives on a held count starts the new phase: the count becomes 1, and if that encounter is itself a shiny it is held again at 1. This covers every hunt that goes on without a press, and a backend restart. | Unit test. |
| PC-4 | The milestone's count across all game files is held the same way. It is released by PC-2 on the game file that found the shiny, or by PC-3 when any game file logs the next encounter on that milestone, whichever comes first. | Unit test with two game files. |
| PC-5 | After a backend restart a group whose last logged row is a shiny loads held, with the length of the phase that shiny ended (the rows after the shiny before it, the shiny included). Every other group loads as today. | Unit test on `BuildGameCache` with a held row; the query was run read-only on the local log (below). |
| PC-6 | The card does not change. The number is simply still there while the bot is parked. | Review: no dashboard file in the diff. |
| PC-7 | `docs/specs/count-queries.md` and the guide's card page say what the number means now. | Reviewer. |

## Design

### In memory

`PhaseEncounterCache` gains one boolean beside `phaseCount`, "the last encounter counted here was a shiny". `Increment`: if the mark is set, the count restarts at 0 first; then add one; then set the mark to whether this encounter is a shiny. A new `Release()` sets a held count to 0 and clears the mark, and reports whether it did anything.

The count now has two writers, the consumer loop (`Increment`) and the request that pressed Run or Resume (`Release`), so the count and the mark are guarded by one `lock` inside `PhaseEncounterCache`; both paths are synchronous, nothing awaits inside it. The comment on the fields says so (AGENTS rule 9). The `Interlocked` calls on the count go away with it.

### The press

`PokemonPersistenceService` gains `ReleaseHeldPhasesAsync(game, gameFileName)`: for each milestone of that game file whose count is held, release it, release the milestone's all-files count if it is held, and notify the dashboard for that milestone as an encounter does. `ExecuteEventUnderGate` calls it after `entry.Create` when the entry has a bot, next to the follow-the-hunt line.

It goes by game file, not by milestone, because a Resume inside a plan can begin on a different milestone from the one the shiny was found on.

### At load

`GetPhaseProgressAsync` finds, per group, the last row's time and the last two shiny times. If the last row is the last shiny the group is held and counts from the shiny before it; otherwise it counts from the last shiny as today. `ProgressRow` gains `Held`, and `BuildGameCache` sets the mark from it.

Run read-only on the local encounter log, 2026-12-05, against today's query: 60 groups whose last row is not a shiny, all 60 the same number as today; 5 groups whose last row is a shiny, all 0 today, 1 to 16 with the new query.

## Cases

| Situation | Card today | Card after |
|---|---|---|
| 1,233 encounters, then a shiny | 0 | 1,234 |
| then Resume pressed | 0 | 0 |
| then the first encounter | 1 | 1 |
| hunt cancelled at 500, Run pressed again | 500 | 500 |
| a shiny, backend restarted, nothing pressed | 0 | the phase's length |
| a shiny, Resume pressed, backend restarted before the next encounter | 0 | the phase's length again, until the next encounter makes it 1 |
| two game files on one milestone, file A finds a shiny, file B keeps hunting | milestone card 0, then B's encounters | milestone card holds until B's next encounter, then 1 |
| a starter hunt on several emulators finds a shiny | 0 | holds until the next encounter on that file and milestone (PC-3); its Resume does not go through a bot |

## Suggested task

One task, one PR, about 80 changed lines with tests:

| File | Change |
|---|---|
| `Service/PokemonPersistenceService.cs` | the mark, the lock, `Release`, `ReleaseHeldPhasesAsync`, the mark set in `BuildGameCache` |
| `Service/BotService.cs` | one call in `ExecuteEventUnderGate` |
| `Persistence/PostgreSQL/PostgreSQLEncounterDao.cs`, `Persistence/CountRows.cs` | the query and `ProgressRow.Held` |
| `ShinyBotHunter.Tests/GameEncounterCacheBuilderTests.cs` and a new test file for the cache's increments | PC-1 to PC-5 |
| `docs/specs/count-queries.md`, the guide's card page | PC-7 |

Nothing added: no package, interface, config key, store or folder. No emulator is needed to check it; a unit test drives the cache, and the query was checked against the log.

## Not in scope

- A history of past phases on the dashboard. The lengths are in the log and one query lists them; this change only keeps the last one on screen until the next press.
- Any sign on the card that the number is a finished phase.

## Defaults chosen here, for the owner to correct

1. The count resets only if it is held. A Run after a cancel keeps the count (PC-2).
2. Any Run or Resume on the game file releases its held counts, on whatever milestone the press starts (PC-2).
3. The all-files card for a milestone is released by the next encounter from any file as well as by the finder's press (PC-4).
4. The one restart case in the table where the finished phase's length comes back after it was dismissed is accepted; remembering the press across a restart would need a write to a store.
5. Starter hunts on several emulators release on their next encounter, not on Resume.

## Open questions

None.

## As built

As designed, with two details:

- The dashboard push after a release is not caught (#1237): the cache is loaded and a SignalR send logs a broken client instead of throwing. A throw would fail the press and skip that press's remaining pushes and `AdminService.FollowHuntAsync`; the counts are already released in memory, and the next encounter pushes them.
- `HeadbuttAvailabilityTests`' stub provider registers a `PokemonPersistenceService`, because a start in that test now reaches the release.
- PC-4 says the milestone's count across all game files is released by the press "on the game file that found the shiny". As built, and as the Design section says, it is released by any press that releases a held count of that milestone on its game file; the count does not remember which game file found its shiny. The two differ in one sequence: file A finds a shiny and waits, file B finds a shiny on the same milestone (the all-files count is now held at 1 for B's phase), and A's press sets the all-files count to 0. The reviewer raised it; it is left as built for the owner to correct.

## Evidence

- `Scripts/ci-local.ps1`: pass, 8 of 8 steps, 1885 tests, on the task tip `7d43e13` (coder and reviewer, separately) and on the feature tip.
- The load query as merged, run read-only on the local encounter log (localhost) on 2026-12-05 beside the query on `main`, both games and both groupings: 86 groups whose last row is not a shiny, all 86 the same number as before; 7 groups whose last row is a shiny, none of which returned a row before, now 1 to 16 and held. The spike's figures above were 60 and 5; the difference in the group totals was not looked into.
- No emulator run, by the spec. The release on a press (`ReleaseHeldPhasesAsync` and the line in `BotService`) is covered by review and by the cache tests under it, not by a test of its own.
- 2026-12-06, after the release: the QA scenario `rs-wild-missed-count` (see [the missed count spec](missed-count-waits.md), Evidence) shows it on Sapphire. The Phase number held with the shiny counted (595 to 598 over three encounters, the third the shiny), went to 0 at the Resume press, and after a backend restart a count whose last row was a shiny loaded with its length (3) and restarted from 0 at Run.

## Changelog

- 2026-12-05: drafted from the spike; approved by the owner the same day.
- 2026-12-05: implemented (#743); As built added.
- 2026-12-05: PR number, the PC-4 note in As built, and Evidence added at close-out.
- 2026-12-06: Evidence gains the emulator run of `rs-wild-missed-count`.
