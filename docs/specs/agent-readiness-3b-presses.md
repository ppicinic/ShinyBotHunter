# Agent Readiness, Phase 3b: Checked Presses

Status: Implemented. Every task is merged; the emulator QA on the tip (693876ec, 2026-12-18) passed, two scenarios after their specs were corrected, with the foreground-hotkey and Discord-click scenarios deferred by the owner to after all phases; the owner gave his word for `main` on 2026-12-18. The readings were taken on 2026-12-16 ([press-readings.md](../research/press-readings.md)), except the egg hatch
Last updated: 2026-12-18
Related: [Phase 3 feature doc](agent-readiness-3-modules.md) ("Raw presses", "Withdrawn 2026-12-15, reinstated the same day"), [Game session spec](game-session.md) (the operations, the two declared lists, the raw-press inventory), [Engineering principles](../engineering-principles.md) (2.19), [Agent readiness plan](../plans/2026-12-agent-readiness.md) (task 3.2)

## Summary

The press half of Phase 3, split off on 2026-12-16 so the read half can be checked and merged without it. Every macro gets a check after it or is on a declared list, a single press is sent again only on evidence, and `ICommandClient` leaves `IBot`. It also fixes #1024, which the owner wants "fixed either in the refactor phases or after".

Branch: its own, off `main` once Phase 3 is there. The spec is approved ([game-session.md](game-session.md)); its line numbers are from `f0f094da` and each plan restates them.

## Requirements

| ID | Requirement | Plan task | From |
|---|---|---|---|
| M3 | Reinstated by the owner on 2026-12-15 after he withdrew it the same day ("Withdrawn 2026-12-15, reinstated the same day" below); the shape is the plan session's ruling from his words. Macros are primary: a predetermined macro is never split to insert gates. The gate goes between macros: after a macro, on the byte that shows it landed, before the next input. Per-press gates stay only where the game waits on a menu or a message and frames do not matter, which is where they are today. Two declared lists are the exceptions: "repeat until" at exactly three sites (four since the owner's ruling of 2026-12-17 on Headbutt's B), and "stable macro", a whole predetermined macro with no check after it, listed by file and macro name with its evidence. Every other raw press gets its check in this phase. The press primitive presses again on evidence, not on the wall clock. `ICommandClient` comes off `IBot` for hunts; memory reads stay behind a build error outside `Games/` and `Emulators/` | 3.2 | R2 at 69 calls in 23 files; 2 files outside `Games/` and `Emulators/` |

## Tasks

| # | Task | Requirement | Depends on | Notes |
|---|---|---|---|---|
| T11 | The press primitive presses again on evidence | M3 | T10 | The 19 call sites of `TryPressUntilAsync` and `PressUntilAsync` keep their gates; the resend rule changes. The plan comment carries a row per site: the evidence that says "dropped" (the byte and the value it still holds), attempts and confirm before and after, and the emulator reading it rests on. A site with no evidence byte stays on the old rule as a counted, named exception and goes to the plan session; it is not given an invented one |
| T12 | The four `RsBattleEvent` presses gated; `PressAsync` private | M3 | T11 | The bytes are in the macro files' own notes; each is read on the emulator before the plan is approved (rule 16) |
| T13 | A check after every macro that has none | M3 | T11 | Split at planning, after the spec: per event group, each macro followed by a wait on the byte that shows it landed. No macro is split. `BotService.cs:102`, `RunEncounterEvent`'s Repel presses, the walk and config macros without a check. The sites that are already macro-then-check become the named operations. The Togepi egg, the older HGSS starter hunt and Wishmaker are not touched. Its plan lists every macro site in three columns: already macro-then-check (named, no change), gets a check now (the byte and its reading, and what a failed check does: stop, or soft reset and try again), on a declared list (which, with evidence). `RepeatUntilAsync` and `RunStableMacroAsync` come in T14b, with `RunRepeatMacro`'s ban; until then the four files' R2 counts hold the stable list and the spec holds the repeat list. A macro swapped inside a listed file keeps its file's count, so that is the reviewer's check |
| T13b | The encounter on the last step back to the anchor (#1024) | none of M0 to M10; owner, 2026-12-15: "I want it fixed either in the refactor phases or after" | T11, beside T13 | The one intended fix of a hunt's behaviour in this phase. Reading first, with the T11 to T13 readings on the owner's word: on a QA copy, a wild encounter on the last step onto the anchor, and the byte that says the step has finished or its encounter check has run, named in the research doc. The issue's cause is read from code, not reproduced; the owner sees the halt "Only at the anchor afaict". Then arrival is decided on that byte, a battle there is fought or fled as usual and the hunt goes on with no Resume; the Run step waits for the free field before its position read, as Spin does; the Spin path is checked for the same race. Hermetic tests for the last-step encounter, Run and Spin; the plan says whether a QA scenario can stage it, else it is a listed gap. If the reading cannot reproduce it, it goes to the plan session, not a guess; if it stalls it moves to after the refactor and holds nothing up |
| T14b | `ICommandClient` off `IBot` for hunts; R2 an error or a ratchet at its low | M2, M3 | T11, T12, T13 | The press half, after T11 to T13. `RunRepeatMacro` and `RunMacros` join the other four; the allowed sites are the two declared lists' per-file counts, banned since T13; if a site cannot be closed for a stated reason R2 stays a ratchet and the plan names the sites |

## Emulator readings

Issue #1148 has the list, the rulings on it and the gaps; the results are in [press-readings.md](../research/press-readings.md). Runs E, B, A and D are done, with two short ones added: arrivals by direction, and the forget pair checked on the party's moves. C, the egg hatch, waits for a new QA save, which is the owner's to allow. Only QA copies were used.

Named exceptions so far: the forget-move pair, `WaitButtonOrDelay` and `WaitButtonOrDpad`, and Headbutt's A. Headbutt's B, up to 20 times, is the fourth "repeat until" site, by the owner's ruling of 2026-12-17: "Leave headbutt as is and record it". Its code does not change.

## Rulings after the readings (plan session, 2026-12-16)

1. **T11, windows.** Each site keeps at least today's confirm time, and a press is sent again only while its byte still holds the old value. A window is shortened only on ten or more observations. Fight keeps its 10-frame wait and is sent again while `ctx.sel` still reads 1. Flee stays on the "repeat until" list.
2. **T11, the forget-move pair** stays a named exception with today's resend: 1.5 s, up to 8 attempts, the same slot each time. The reason is the hitbox table, checked on the party's moves.
3. **T11, Headbutt's A** may use Primo's and the nurse's readings: the same talk A starts a field script. It keeps today's confirm time and is sent again only while the field is free on the same tile. Listed as "evidence from A1 and A2, not staged". Headbutt's B stays as it is until the owner has seen the Headbutt list at T13.
4. **T13, RS starter, after the continue.** The check is the state read: the game's own `OverworldCallback2`, the field lock 0, the tile at the bag. On a miss the party count is read first. Zero: soft reset and continue again, at most three times, then stop naming what was seen. Anything else, or no read: stop, never reset.
5. **T13, RS starter, after the starter macro.** A miss never soft resets by itself: once the ball is chosen the Pokémon exists and could be the shiny. Party count 1: go on as today, advance, read the party, then decide. Count 0: the ball was not taken, so a reset loses nothing. A count that cannot be read: go on as for 1, since a stop closes the emulator with a possible shiny in it. Only a count that reads 0 resets.
6. **T13 tests** cover each branch of 4 and 5 without an emulator, above all "the starter check missed, party count 1: nothing is reset before the read".
7. **T13b** decides arrival only after the macro's reply, with one check for all directions and a bounded wait that keeps today's other endings. The Run step gets a second guard, and Spin is covered too.
8. The egg hatch's three presses stay as they are until they are read.

Plans may be written now. No coder starts until Phase 3 is on `main` and this branch stands on it.

## QA

One pass on the feature tip, as for every feature. `rs-starter` also runs on a Ruby copy if one can be staged, since the readings are from Sapphire. The Togepi egg and Wishmaker have scenarios (`hgss-togepi-egg-hatch`, `rs-jirachi-*`), and the owner allowed staging QA copies of their saves for the tip pass, copies only (2026-12-17, #1190 Q9). Gaps: Headbutt has no save that can be staged; the older HGSS starter hunt and `HgssCreateSaveEvent`, both on the stable-macro list, have no scenario.

## Open questions

None. The owner's answers on the two lists and rule 16 are in the spec.

## Changelog

- 2026-12-16: split out of the Phase 3 feature doc by the plan session's ruling; the rows are moved unchanged.
- 2026-12-16: the readings taken, all but the egg hatch; #1024's cause observed; the plan session's rulings on them added.
- 2026-12-17: T11 (#1175): the press primitive presses again only on a `dropped` read at Fight, the nurse, Primo, Headbutt's A and three evolution presses; the other sites are binary or named exceptions.
- 2026-12-17: T13b (#1024): a segment ends on the free field with both position fractions at `0x8000`, read after the macro's reply; Run and Spin hand a battle already up to `BattleStart` with nothing pressed.
- 2026-12-17: T13 planned (#1183). Ruling 5 corrected: an unreadable count after the starter macro goes on to the read. The two list operations move to T14b.
- 2026-12-17: T12 (#1182): `BattleAdvance`, `BattleCursorToRun` and `BattleConfirm` on RUN are sent once and checked by their byte, none resent; a cursor short of RUN gets `Right` or `Down`, each checked, never the whole macro again; `PressAsync` is private.
- 2026-12-17: Headbutt's B is the fourth "repeat until" site, as it is today (owner: "Leave headbutt as is and record it"); T13's PR C is dropped.
- 2026-12-17: T13 (#1183) done: the RS continue is checked by callback 2, the lock and the tile, the starter macro by the battle's callback 2, and only a party count of 0 soft resets (at most three); the script presser's wait-button branch presses once and again only while the native holds, at most three. `game-session.md`'s inventory rows say so.
- 2026-12-17: T14b (#1190) done, in eight PRs (#1191 to #1197 and the docs): hunts press through `GameStateWait` statics that take the bot (owner, Q1), `PressThenAsync` among them for a macro and its existing check; each moved send keeps its token, so a Stop never cancels a save; the older HGSS starter hunt's taps are `T.Left` and `T.Right` macros and its soft reset is waited out (owner, Q7); `ICommandClient` is off `IBot`, and `Tap`, `Hold`, `HoldFrames`, `Release`, `RunMacros` and `MacroStruct` are deleted; R2 is a ratchet at 33 calls in 9 files, each named, `W.60` the one site off the two lists. The QA line above corrected: the Togepi egg and Wishmaker have scenarios (Q9).
- 2026-12-18: the tip pass on 693876ec: the full regression, then the saves remade and the reruns passed, two scenarios' specs corrected (`hgss-plan-night`, `hgss-headbutt-dead-tree`); the plan session's review said yes as code. Not proven on an emulator: the Resume wait after a shiny (T13b; `hgss-` and `rs-wild-catch-resume` are deferred with the foreground-hotkey and Discord-click scenarios to after all phases), #1024's race (closed on the hermetic tests and no park seen; no scenario stages an encounter on the last step), the RS starter on Ruby (`OverworldCallback2` unread there), a SoulSilver navigator walk, and the "gave no Pokémon" park, which no scenario reaches now that a Start facing a tree outside the location's is refused. The egg hatch reading is still open.
- 2026-12-25 (owner): `BattleAdvance` holds A for 4 frames and, when the snapshot has not changed after 1 s, is sent once more (`PressConfirmedAsync`), at a battle message and at an evolution text. The A on RUN is resent too: it is its own macro, `BattleRun`, with the same hold and the same rule. Of T12's three, only `BattleCursorToRun` is still sent once. The reading is in [rs-wild-encounter.md](rs-wild-encounter.md).
