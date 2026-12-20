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

## The HGSS starter hunt (#1230, 2026-12-20)

The readings #1230's plan asked for (R-a to R-d). Copies `research-HG-starter.nds` (from `HG-Route32.nds`, `POKEMON HG` / `IPKE`) and `research-SS-starter.nds` (from the SoulSilver ROM, `POKEMON SS` / `IPGE`), each with a save made by `CreateNewSave` posted on the intro gate (static-encounter-milestones.md, reading 8): Elm's lab, map 61, (8, 5), facing up, no Pokémon. Every cycle: the intro gate after the launch or a `SoftReset`, then `SelectStarterFull` sent whole, read every frame through ApiHawk's chain read until 5 s after its reply. Counts are `gSystem.vblankCounter` from the post. Cycles that opened the screen: 10 on HeartGold, 5 on SoulSilver; 2 staged misses on each. EmuHawk on a `--config` copy, no backend, no memory written. Struct offsets from `pokeheartgold` (`choose_starter_app.c`, `choose_starter.c`); every value below was read on both versions unless a row says otherwise.

**R-a, the starter screen.** It is the field's sub-app: the overlay manager `[[[0x021D4158] + 0x00] + 0x04]` (the chain `FoeBlocks` uses for the battle), with `exec` at + 0x04, overlay id at + 0x0C, `proc_state` at + 0x14, data at + 0x1C.

| | HeartGold (`IPKE`) | SoulSilver (`IPGE`) |
|---|---|---|
| `exec` (`ChooseStarter_Main`) | `0x021E5A39` | `0x021E5A39` |
| Overlay id | 61 | 61 |
| `proc_state` while drawing | 0, 1, 2, 4 | the same |
| `proc_state` taking input (`HANDLE_INPUT`) | 5 | 5 |
| `proc_state` while the turntable turns | 6 | 6 |
| App first read after the post | +473 counts, 10.6 s, every cycle | +474 counts, 10.6 s |
| `proc_state` 5 first | +557, 12.3 s | +558, 12.3 s |
| At the macro's reply | 6, the second Left still turning, cursor 1 | the same |
| 5 with the cursor on Totodile (R-c) | 357 to 360 ms after the reply, 8 of 8 | 356 to 375 ms, 4 of 4 |

- The macro's fourth A (`SelectStarter`'s first) starts field script 13 on the lab tile; the field task `0x0209602D` (by its timing the decomp's `CreateStarter`) writes the three previews, and the app opens one count later. Its fifth A, sent at `proc_state` 5, sets the app's select state (data + 0x3A8) from 0 to 1, then each Left turns the table.
- **Drawn and taking input** is `exec` `0x021E5A39` with `proc_state` 5. **Still drawing** is the same `exec` with 0 to 4 (or 6 while it turns): a Left sent at `proc_state` 0 was dropped, the cursor still 0 at state 5 (HeartGold 2, SoulSilver 1).
- **The screen never opened** (`SelectStarterFull` posted on the intro app's first read, before the gate: HeartGold 2, SoulSilver 2): the sub-app chain does not resolve (status 1, a null pointer at the manager hop), the field is free on map 61, (8, 5) facing up, and the party count is 0. The preview bytes do not tell it: on HeartGold they read all zero, on SoulSilver bytes that fail the Pokémon checksum (`00000000`, `00020202`, `F7F5F4F3` as PIDs).
- For about 1 s after a `SoftReset` post the old screen still reads (`exec` `0x021E5A39`, state 5, the last cycle's previews) until `[0x021D4158]` reads 0, as reading 7a found for the field. A check made only after the intro gate and the next `SelectStarterFull` cannot see it.

**R-b, this cycle's previews.** `[0x021D4158] + 0x1BC00`, 3 × 0xEC, decoded and checked by the Gen 4 checksum.

- From the reset until the field loads the chain does not resolve. Once the field system is up, and before `CreateStarter` runs, HeartGold reads all three blocks as zero (10 resets) and SoulSilver reads the same three non-Pokémon blocks that fail the checksum (5 resets). Neither is the last cycle's.
- `CreateStarter` then writes them in order, 0, 1, 2. While it writes, the counter stands still, and the reads in between catch each block half written: its PID already new and its checksum failing (on every cycle). All three are valid one count before the app is first read.
- Once more, at the app's `proc_state` 0, block 2 failed its checksum for one read and was valid on the next (every cycle): the app reads the Pokémon while it builds its sprites, which decrypts it in place for a moment. At `proc_state` 5 all three were valid on every read, every cycle.
- Every cycle's three PIDs differed from the cycle before (HeartGold 10 cycles, SoulSilver 5): no stale preview survived a reset into the next screen. With the post on the gate every cycle ran to the same counts, and the PIDs share bytes from cycle to cycle (HeartGold `xx33xxCB`, `xxA0xxF1`, `xxDFxx1D` in 10 of 10).
- After the take the region is reused and block 2 fails its checksum; the previews mean something only while the app is up.

**R-c, the starter cursor.** `curSelection`, u32 at data + 0x394: `[[[[0x021D4158] + 0x00] + 0x04] + 0x1C] + 0x394`.

| | HeartGold (`IPKE`) | SoulSilver (`IPGE`) |
|---|---|---|
| Value per ball | 0, 1, 2 = preview index 0, 1, 2 = Chikorita 152, Cyndaquil 155, Totodile 158 | the same |
| When the app opens | 0 | 0 |
| At the end of `SelectStarterFull` (after the turn) | 2, 8 of 8 | 2, 4 of 4 |
| `T.Left` | + 1 (2 → 0 → 1 → 2) | the same |
| `T.Right` | − 1 (2 → 1 → 0 → 2) | the same |
| Press to the cursor's change | 24 to 25 counts, 384 to 401 ms (8 presses) | 24 to 25 counts, 387 to 401 ms (7) |

- The cursor changes at the end of the turn (`proc_state` 6 to 5 on the next read), not on the press. So the bot's `T.Left` for 152 and `T.Right` for 155, from 2, land on 0 and 1, and 158 needs none.
- **A dropped press leaves it unchanged.** A `T.Right` sent while a Left was turning (`proc_state` 6) did nothing: the cursor went 2 → 0 for the Left and stayed 0 (HeartGold 1, SoulSilver 1). A `T.Left` sent while drawing (`proc_state` 0) left it at 0 (HeartGold 2, SoulSilver 1).
- The mapping value → ball is from the decomp (`choices[i] = &args->starters[i]`) and was confirmed by R-d: the Pokémon taken from cursor *n* had preview *n*'s PID, 4 of 4.

**R-d, the take.** `TakeStarter` = `save_starter.yaml`'s first 26 steps, sent whole, after the bot's own cursor press. Party count `[0x021D4158] − 0x23F44` (low byte), slot 1 `[0x021D4158] − 0x23F40`.

| Ball | Game | Press before | Party 0 → 1 | Free field, party 1, slot 1 PID = the preview's | End tile |
|---|---|---|---|---|---|
| Chikorita (cursor 0) | HeartGold | `T.Left` | 4.2 s after the post (the app closes) | from 230 ms before the reply | map 61, (4, 7), facing 2 (left) |
| Cyndaquil (1) | HeartGold | `T.Right` | 4.2 s | 230 ms before | the same |
| Totodile (2) | HeartGold | none | 2.6 s | 230 ms before | the same |
| Cyndaquil (1) | SoulSilver | `T.Right` | 4.2 s | 230 ms before | the same |

- The macro's reply came 31.3 to 31.4 s after the post. Between the app closing and the end, script 13 runs with its text and moves the player to (4, 7); it ends on the macro's last A, step 25, 230 ms before the reply. **The take ends on a free field at step 26**, 4 of 4, and nothing changed in the 10 s after.
- `HgssStaticStart.SaveAsync`, replayed with its gates from that tile once on each version: the free field with the save readable, the start menu at 7, the save app at 4, its first A taken (5), the overwrite question (7), the counter 1 → 2, the sector 1 → 0 after a 15.74 s write, the menu at 3, and the field free after B. The lab tile is a free field the touch reaches, on both.

## The Togepi egg's receive macro (HeartGold, #1232, 2026-12-20)

The readings #1232's plan asked for (R1, R2 with its three entry points). `SS-Togepi.nds` is a HeartGold ROM (header `POKEMON HG` / `IPKE`; runtime game code `IPKE`), so every value here is HeartGold's. Copy `research-togepi.nds` with a copy of `hgss.qa-togepi`: Violet Mart, map 157, (6, 9), facing up, party of 5, no egg. Each of 6 launches: the intro gate, `ContinueGame`, the first free field, then `ReceiveTogepiEgg` sent whole (entry iii); a `SoftReset`, the gate, `ContinueGameWithRandom`, the first free field, the macro (entry ii); a `SoftReset`, the gate, `ContinueGameWithRandom`, `HgssStaticStart.SaveAsync` replayed with its gates from (6, 9), the flush, the first free field, the macro (entry i). The sixth launch did entry iii, then the staged miss in place of ii. Every frame from the post until 10 s after the reply read the snapshot (screen, task, script, native), the party count `[0x021D4158] − 0x23F44`, all six slots (decoded and checked by the Gen 4 checksum; not through `ReadValidatedPartyAsync`), the map, the tile and the facing. Counts are `gSystem.vblankCounter` from the post. EmuHawk on a `--config` copy, no backend, no memory written.

**R2, the macro's first A without the 1 s settle.** `ReceiveTogepiEgg` begins `W.15;H.A.11`.

| Entry | Runs | The screen leaves the free field | Script | Taken |
|---|---|---|---|---|
| iii: the launch's continue, "Already at the start position", nothing pressed since | 6 | +16 counts, 284 to 286 ms | 3 (native `0x02041D99`) | 6 of 6 |
| ii: after `ContinueGameWithRandom`, where `ContinueAsync`'s free-field wait passes | 5 | +16 counts, 284 to 285 ms | 3 | 5 of 5 |
| i: after `SaveAsync`'s closing `W.5;H.B.6` and the flush | 5 | +15 counts, 267 to 270 ms | 3 | 5 of 5 |

The A is taken on the first frame it is held, in every entry: the free field was read on every sample from the post to that frame (14 to 15 samples) and script 3, the aide's, starts on it. No run dropped it, so the free field is a fit gate for this macro's first A from these three entry points.

**R1, the end of the macro.** 16 runs (iii 6, ii 5, i 5).

| | HeartGold (`IPKE`), 16 of 16 |
|---|---|
| Party before the post | 5, no species 175 egg |
| The new egg (slot 6, species 175, egg flag set, checksum valid) first read | +304 or +305 counts, 5.4 s after the post, 44.4 s before the reply |
| Party count | 5 → 6 at the same read |
| The warp to map 73 | 27.2 s after the post |
| The last script before the reply | script 5 on map 73, ending 1.10 to 1.12 s before the reply, inside the closing `W.300` |
| Macro reply after the post | 49,804 to 49,930 ms |
| At the reply | free field, the new egg in slot 6, map 73, (469, 258), facing 1 (down) |
| 10 s after the reply | unchanged |

- (a) The egg is in the party long before the reply. (b) The field is free at the reply, and has been for about 1.05 s; no script runs then. (c) The end tile is map 73, y 258, x 469: inside the pacing line the plan expects (x 458 to 500).
- The egg and a free field also hold together 25 s before the reply, back in the Mart after the aide's script and before the walk out. A check made after the macro's reply, as `PressThenAsync` makes it, is not affected.
- On the free field one party slot (slot 2 in this save) fails its checksum on every other frame: the game reads that Pokémon each frame, decrypting it in place for a moment. A raw read of the party sees it; the validated party read, which re-reads until every slot checks, is what keeps a check from failing on it.
- **The staged miss** (launch 6): from (6, 9), turned left by `T.Left;W.5` (facing 2, the tile unchanged), the macro's first A started script 9700 instead of 3. The run ended on a free field back on map 157, (6, 9), facing left, the party still 5 and no egg, script 9700 having ended 5.0 s before the reply. So a check on a new species 175 egg and a free field does not pass when the trace is out of step; without the new-egg rule, the free field alone would.

## Not read

- The Togepi receive macro on SoulSilver: no SoulSilver ROM with this save is in the QA folders. The plan's navigator walk on map 157 (every run started on the tile).
- The starter hunt: an A dropped inside `TakeStarter` (no run dropped one, so what a dropped A leaves on screen is not known); SoulSilver takes of Chikorita and Totodile; a `SoftReset` posted while the turntable turns.
- The egg hatch's three presses: the save and the SoulSilver game they need are not in the QA folders.
- Headbutt: no save can be staged.
- `WaitButtonOrDelay` and `WaitButtonOrDpad`: known from the decomp only.
- B at a Yes/No menu after the Yes was given: the same native and byte as the menu above, not staged.
