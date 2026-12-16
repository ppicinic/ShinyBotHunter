# Research: what each press changes, and when (2026-12-16)

The emulator readings for the press work (#1148; [feature doc](../specs/agent-readiness-3b-presses.md)). One EmuHawk at a time on QA copies, sampled every frame through ApiHawk's chain read, no memory written, no backend. Frames are counted from the last sample before the macro was posted, so a macro's own wait is inside the number. The probe scripts and logs are in `ShinyBotHunter.Qa/dashboard/qa-runs/20261216-phase3-readings/` on the QA PC, not committed.

## The last step of a walk (HGSS, #1024)

HeartGold, Route 32 grass, the anchor (474, 294), the segment macro as the navigator sends it. 92 walks of one tile down: 86 at walk pace, 6 with B held.

- The walk macro is answered one frame after the tile coordinate first reads the target. The step is not finished: going down, the fraction (low half of `0x021DA6FC`) reads `0x0000`, then `0x4000` at the reply, and `0x8000` one frame later. The screen reads a free field all along.
- The encounter check runs as the step finishes. On an encounter the field task becomes `0x020551B9` on the very frame the fraction reads `0x8000`, so a free field with a settled fraction is never seen. The battle overlay follows about 98 frames later.
- 11 encounters came on the last step. In all 11 a free field could be read between the reply and the encounter, which the navigator took as arrival. That is #1024's cause. 5 more came on the first tile and 76 walks arrived.
- **Arrival is a free field with both fractions (`0x021DA6F4` and `0x021DA6FC`, low halves) at `0x8000`, in one request, read after the macro's reply.** It held before none of the 11 encounters and for all 76 arrivals, 1 frame after the reply in 70 and 2 in 6.
- It must be read after the reply: the old tile is settled and free too, for 4 to 10 samples after the send. The first unsettled frame is 2 to 5 frames after it.
- By direction, 28 plain arrivals: up (10) and left (6) read `0xC000` at the target and are settled on the reply frame; down (6) and right (6) settle one frame after it. So the window exists only when the last step goes down or right.
- `PlayerAvatar + 0x14` agrees (3 on a step's last frame, then 0) and is not needed.
- The position stays (474, 294) through `BattleStarting` and reads (0, 0) at the battle menu. The park itself was not staged: whether the Run step parks depends on when it reads the position.
- Run pace rests on one last-step encounter, plus five arrivals.

## The battle menu's input (HGSS)

HeartGold, `hgss.qa-route33`, 13 battles, wild ones with the same lead. The Fight touch was sent `W.k` after the first `BattleMenu` snapshot.

- k = 0, 5, 10 and 15: dropped. `ctx.sel` still read 1 after 90 to 105 frames.
- k = 20 to 60 in steps of 5: taken, `sel` leaving 1 on the touch's frame or the next.
- One sweep with one battle per k, so this is no "ready at 20 frames" gate. The evidence of a dropped touch is `sel` still at 1.

## Windows, by press

| Press | What changes | Frames | Observed |
|---|---|---|---|
| Fight, `W.10;S.<move>` after a menu that takes input | `ctx.sel` leaves 1, the move list is up | 18 to 19 | 11 |
| The move, `W.10;S.<move>` | the screen leaves the move list | 15 | 20 |
| Level-up boxes, `W.5;T.A` | getter leaves 11; 13 | 5; 6 | 4 each |
| "Make it forget?" yes; no, `W.10;S…` | getter leaves 21 | 22; 21 | 1 each |
| "Stop learning?" yes | getter leaves 34 | 22 | 1 |
| Evolution, `T.A` at an arrow | the printer closes or the state leaves | 2 to 3 | 13 |
| Evolution 21 top; bottom, `W.5;S…` | `evo.state` leaves 21 | 19 | 1 each |
| Evolution 35, `W.5;T.A` | `evo.state` leaves 35 | 21 | 1 |
| Evolution 23, the row; Forget | `SummaryState` 9; leaves 9 | 7; 5 | 1 each |
| A or B at a text arrow in a field script | the printer leaves the arrow | 3 | 106 |
| B at a sign's wait | the native leaves `SignWait` | 1 | 6 |
| A or B at a script's wait for a button | the native leaves `WaitButton` | 1 | 15 |
| Yes or No at a script's menu, `W.5;T.A` or `W.5;T.B` | the native leaves `0x020477C1` | 21 | 15 |
| Talk to the nurse, `T.Up;W.5;T.A` | the field task is `RunScripts` | 8 | 5: settled, sent on the reply, from the side |
| Talk to Primo, `T.A` | script 5 | 1 | 11 |

A window that rests on one or two observations is not a tight one: each site keeps at least today's confirm time, and a resend also needs the byte to hold its old value.

## The forget-move pair in battle (getter 23)

The screen cannot be read. The pair (the slot's touch, 20 frames, Forget at (32, 172)) sent while the screen loads is lost: the getter still reads 23 after 1.5 s (2 of 2), and the same pair sent again is taken.

Checked on the party itself, the lead's moves 33, 45, 73, 22 and the offered 36:

| Case | Chosen slot index | `getter.slot` | Moves after |
|---|---|---|---|
| The slot's touch twice, then Forget | 2 | 2 | 33, 45, 36, 22 |
| The pair lost, then resent as the bot does | 1 | 1 | 33, 36, 73, 22 |

So the resend cannot pick another move: the slot's touch does nothing on the confirm page, and Forget's point hits nothing on the list page (the hitbox table in [pointer-discovery.md](pointer-discovery.md), "The forget-move screen").

## The RS starter's continue and starter macros

Sapphire, a save made by `CreateNewSave`, 13 cycles of soft reset, `ContinueGameWithRandom` and `SelectStarterMudkip`.

- At the end of the continue, 13 of 13: callback 2 `CB2_Overworld` (`0x080543C9` on Sapphire), the field lock `0x030006A4` at 0, the script context status `0x030005B0` at 2, map 0.16 at (7, 15).
- At the end of the starter macro, 13 of 13: `inBattle` set, callback 2 `BattleMainCB2`, party count 1, lock 1.
- Three continues were posted before the intro takes keys, to desync them. They landed in the same states, so a failed continue was never seen, and which value it would show is not known.
- Sapphire only. Ruby has its own `OverworldCallback2` in the pointer table and was not read.

## Not read

- The egg hatch's three presses: the save and the SoulSilver game they need are not in the QA folders.
- Headbutt: no save can be staged.
- `WaitButtonOrDelay` and `WaitButtonOrDpad`: known from the decomp only.
- B at a Yes/No menu after the Yes was given: the same native and byte as the menu above, not staged.
