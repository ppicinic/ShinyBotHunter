# Agent Readiness, Phase 3b: Checked Presses

Status: Readings taken on 2026-12-16 on the owner's word ([press-readings.md](../research/press-readings.md)), except the egg hatch; the task plans are next, no code is written
Last updated: 2026-12-16
Related: [Phase 3 feature doc](agent-readiness-3-modules.md) ("Raw presses", "Withdrawn 2026-12-15, reinstated the same day"), [Game session spec](game-session.md) (the operations, the two declared lists, the raw-press inventory), [Engineering principles](../engineering-principles.md) (2.19), [Agent readiness plan](../plans/2026-12-agent-readiness.md) (task 3.2)

## Summary

The press half of Phase 3, split off on 2026-12-16 so the read half can be checked and merged without it. Every macro gets a check after it or is on a declared list, a single press is sent again only on evidence, and `ICommandClient` leaves `IBot`. It also fixes #1024, which the owner wants "fixed either in the refactor phases or after".

Branch: its own, off `main` once Phase 3 is there. The spec is approved ([game-session.md](game-session.md)); its line numbers are from `f0f094da` and each plan restates them.

## Requirements

| ID | Requirement | Plan task | From |
|---|---|---|---|
| M3 | Reinstated by the owner on 2026-12-15 after he withdrew it the same day ("Withdrawn 2026-12-15, reinstated the same day" below); the shape is the plan session's ruling from his words. Macros are primary: a predetermined macro is never split to insert gates. The gate goes between macros: after a macro, on the byte that shows it landed, before the next input. Per-press gates stay only where the game waits on a menu or a message and frames do not matter, which is where they are today. Two declared lists are the exceptions: "repeat until" at exactly three sites, and "stable macro", a whole predetermined macro with no check after it, listed by file and macro name with its evidence. Every other raw press gets its check in this phase. The press primitive presses again on evidence, not on the wall clock. `ICommandClient` comes off `IBot` for hunts; memory reads stay behind a build error outside `Games/` and `Emulators/` | 3.2 | R2 at 69 calls in 23 files; 2 files outside `Games/` and `Emulators/` |

## Tasks

| # | Task | Requirement | Depends on | Notes |
|---|---|---|---|---|
| T11 | The press primitive presses again on evidence | M3 | T10 | The 19 call sites of `TryPressUntilAsync` and `PressUntilAsync` keep their gates; the resend rule changes. The plan comment carries a row per site: the evidence that says "dropped" (the byte and the value it still holds), attempts and confirm before and after, and the emulator reading it rests on. A site with no evidence byte stays on the old rule as a counted, named exception and goes to the plan session; it is not given an invented one |
| T12 | The four `RsBattleEvent` presses gated; `PressAsync` private | M3 | T11 | The bytes are in the macro files' own notes; each is read on the emulator before the plan is approved (rule 16) |
| T13 | A check after every macro that has none | M3 | T11 | Split at planning, after the spec: per event group, each macro followed by a wait on the byte that shows it landed. No macro is split. `BotService.cs:102`, `RunEncounterEvent`'s Repel presses, the walk and config macros without a check. The sites that are already macro-then-check become the named operations. The Togepi egg, the older HGSS starter hunt and Wishmaker are not touched. Its plan lists every macro site in three columns: already macro-then-check (named, no change), gets a check now (the byte and its reading, and what a failed check does: stop, or soft reset and try again), on a declared list (which, with evidence). It adds `RepeatUntilAsync` and `RunStableMacroAsync` R2-banned, with per-file counts as their allowed sites; if that raises an R2 key, the plan shows the sum does not rise as the old calls go, otherwise it goes to the plan session. A macro swapped inside a listed file keeps its file's count, so that is the reviewer's check |
| T13b | The encounter on the last step back to the anchor (#1024) | none of M0 to M10; owner, 2026-12-15: "I want it fixed either in the refactor phases or after" | T11, beside T13 | The one intended fix of a hunt's behaviour in this phase. Reading first, with the T11 to T13 readings on the owner's word: on a QA copy, a wild encounter on the last step onto the anchor, and the byte that says the step has finished or its encounter check has run, named in the research doc. The issue's cause is read from code, not reproduced; the owner sees the halt "Only at the anchor afaict". Then arrival is decided on that byte, a battle there is fought or fled as usual and the hunt goes on with no Resume; the Run step waits for the free field before its position read, as Spin does; the Spin path is checked for the same race. Hermetic tests for the last-step encounter, Run and Spin; the plan says whether a QA scenario can stage it, else it is a listed gap. If the reading cannot reproduce it, it goes to the plan session, not a guess; if it stalls it moves to after the refactor and holds nothing up |
| T14b | `ICommandClient` off `IBot` for hunts; R2 an error or a ratchet at its low | M2, M3 | T11, T12, T13 | The press half, after T11 to T13. `RunRepeatMacro` and `RunMacros` join the other four; the allowed sites are the two declared lists' per-file counts, banned since T13; if a site cannot be closed for a stated reason R2 stays a ratchet and the plan names the sites |

## Emulator readings

Issue #1148 has the list, the rulings on it and the gaps; the results are in [press-readings.md](../research/press-readings.md). Runs E, B, A and D are done, with two short ones added: arrivals by direction, and the forget pair checked on the party's moves. C, the egg hatch, waits for a new QA save, which is the owner's to allow. Only QA copies were used.

Named exceptions so far: the forget-move pair, `WaitButtonOrDelay` and `WaitButtonOrDpad`, and Headbutt's A. Headbutt's B, up to 20 times, is "repeat until" in shape and goes to the owner with the Headbutt list when T13 is planned.

## QA

One pass on the feature tip, as for every feature. Gaps: Headbutt has no save that can be staged; Wishmaker, the Togepi egg and the older HGSS starter hunt have no scenario and are on the stable-macro list.

## Open questions

None. The owner's answers on the two lists and rule 16 are in the spec.

## Changelog

- 2026-12-16: split out of the Phase 3 feature doc by the plan session's ruling; the rows are moved unchanged.
- 2026-12-16: the readings taken, all but the egg hatch; #1024's cause observed.
