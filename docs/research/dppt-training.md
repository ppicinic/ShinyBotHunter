# Research: training in Diamond, Pearl and Platinum (spike)

Date: 2026-12-30. Spike for what the owner asked: "i want to add training for DPPt. all 3 games. switch and standard. probably should add support for poison and caves as well."

Four emulator runs: Platinum, Diamond, Pearl, and Platinum again from a second boot. "Source" marks what was read from a decompilation and then seen at that place in the running game; everything else was seen only.

## The rig

- EmuHawk from the QA install (`C:\BizHawk-2.11`, sound off), started with `--open-ext-tool-dll=BotServer` and `--lua`, its own config copy, Save RAM folder and ports (20600, 20601). The NDS clock was fixed (2026-12-30 12:00). Normal speed.
- Each run was granted by the Emulator gate session, one EmuHawk each. No backend and no dashboard.
- The ROMs are the copies the wild-hunt spikes used: Platinum `CPUE` revision 1, sha1 `0862ec35b24de5c7e2dcb88c9eea0873110d755c`; Diamond `ADAE` revision 5, sha1 `a46233d8b79a69ea87aa295a0efad5237d02841e`; Pearl `APAE` revision 5, sha1 `99083bf15ec7c6b81b4ba241ee10abd9e80999ac`.
- The saves are copies of the wild-hunt spikes' saves, which are copies of the owner's. Platinum, run 1: `after-save-tests.SaveRAM`, trainer Phil, text speed FAST, no badges, a level 6 Chimchar (Scratch, Leer) and a level 2 Starly, on Route 201 (map 342) at (147, 844).
- The worktree is `D:\Code\ShinyBotHunter-dppt-training`, branch `spike/dppt-training`, cut from `origin/main` at `eb4a3ea1`.
- The decompilations read are `D:\Code\_spike_pokeplatinum` (`79f40c44`) and `D:\Code\_spike_pokediamond` (`b623abef`). Diamond's battle code is not decompiled there; its offsets come from the running game.
- **Memory edits.** The saves are an hour into the game, so several states were reached by writing to the party in memory: experience (to level up at the next win), the four moves, HP, and the poison status. Each is named where it was used. The edit tool first tripped the game's bad-checksum flag by writing slowly; the flag was cleared and the battle redone. Nothing edited was saved to a file the bot or QA uses.

## What was run, and what was not

| Run | Game and place | What |
|---|---|---|
| 1 | Platinum, Route 201 and Sandgem | 11 wild battles watched over ApiHawk (7 won by fighting, 1 with a switch, 1 fled at "Use next Pokémon?", 1 lost, 1 left by loading a state); level-up, move prompts, an evolution, the nurse, field poison, a blackout |
| 2 | Diamond, Oreburgh Gate 1F (a cave) and Oreburgh City | The same reads on Diamond, with every press swept frame by frame; a trainer's challenge; 8 whole cycles timed |
| 3 | Pearl, Oreburgh Gate 1F | The battle, prompt and switch sweeps again; field poison |
| 4 | Platinum, Oreburgh Gate 1F and Oreburgh City, a second boot | The sweeps on Platinum, the evolution on both paths, the nurse, field poison, the trainer, 8 whole cycles |

- Run 2 was started twice: the first start had a bad save edit and a Lua error of the rig's, and was closed after one read.
- **The cave saves are edited copies.** The owner's saves stand on Route 201 and cannot reach a cave. `mvsave.py` moved the player in a copy of each save file to Oreburgh Gate 1F (map 258) at (16, 23): the location record and the player's saved map object both carry the tile, and the block's CRC was fixed. The first try moved only the location record and the game loaded a void map 0.
- Both saves are on text speed FAST.
- Runs 2 and 3 used a Diamond save copy with a level 6 Piplup and a level 2 Starly (Pearl loaded the same file); run 4 used run 1's Platinum save.

Not run:

- A shiny met while training, PP running out (Struggle), a held item, other text speeds, the Bicycle, water, very tall grass.
- "Use next Pokémon" answered with the top button, and B at the evolution's animation.
- The nurse's wait functions on Pearl (its printing function and printer table were seen, at Diamond's addresses).
- Pickup. The owner did not ask for it.
- A heal trip planned by the bot's own pathfinder. The walks here used the spike's own planner over the ROM's tiles.

## What was found

1. **Platinum's battle is HGSS's battle with other numbers.** The menu byte, the command, the script, the experience task and its prompt states, the evolution scene and its states are the same structures. The command numbers are one lower than HGSS's from 21 on (script running is 21, not 22).
2. **Every press has a byte, except two touches.** The slot touch on the in-battle party screen has none: the screen's page byte exists but no pointer chain reaches it (see "Switch"). The forget-a-move list in battle is the same screen and has the same gap, as on HGSS.
3. **The evolution's forget-a-move list is not HGSS's.** It is the summary screen on the top screen, moved with the d-pad and taken with A. Its cursor is readable.
4. **Field poison never faints.** At 1 HP the game cures the Pokémon and runs script 2003, which waits for one press. This is HGSS's behaviour.
5. **B must not be pressed blindly after a faint.** A, B, X, Y or a touch pass the stat boxes (source), and in the source B answers Keep at "forget a move?".
6. **Diamond and Pearl are Platinum with five other numbers**, and Pearl is Diamond.
7. **Every wait before a press is readable or short.** The longest, 4.2 s at the evolution's "Congratulations", ends when the scene's text printer reaches its arrow. The two that are not readable are 30 and 57 frames, at the two move prompts.
8. **A cave needs nothing of its own in the battle.** What it adds is around it: a walk there can meet a battle, and a trainer can stand on the way to the Pokémon Center.

## Memory (Platinum revision 1)

`FS = [0x021C07DC]`, `APP = [[FS] + 4]`, `BS = [APP + 0x1C]` (the battle system, while the app state is 9), `ctx = [BS + 0x30]`. "Source" means read from `pret/pokeplatinum` and then seen at that place in the running game.

| What | Where | Values seen |
|---|---|---|
| Battle app state | u32 `APP + 0x14` | 9 the battle, 13 the evolution check, 14 an evolution running, 15 closing, 0 gone |
| Menu byte (source: `curCommandState[0]`) | u8 `ctx + 0x00` | 1 the menu, 3 then 4 the move list, 10 the party screen, 14 a choice made, 0 between turns |
| Command (source) | u32 `ctx + 0x08` | 5 waiting for the player, 21 a script running; 22 to 44 seen during a turn |
| Script (source: `scriptNarc`, `scriptFile`) | u32 `ctx + 0xAC`, `ctx + 0xB0` | file 6 a faint, 276 experience, 9 a switch, 231 "Use next Pokémon?", 5 the battle lost, 4 won, 3 fled |
| Experience task (source: `taskData`) | `GET = [ctx + 0x178]`, 0 when none; state u32 `GET + 0x28` | See "Level-up" |
| The move being learned (source) | u32 `GET + 0x40` | 269 (Taunt) at state 21 |
| The battlers (source: `battleMons`) | `ctx + 0x2D40 + 0xC0 * n`, the player 0, the wild Pokémon 1 | species u16 `+0x00`, moves 4 x u16 `+0x0C`, PP 4 x u8 `+0x2C`, level u8 `+0x34`, HP i32 `+0x4C`, max HP u32 `+0x50`, experience u32 `+0x64`, personality u32 `+0x68`, status u32 `+0x6C` (8 poison) |
| Which party slot is out (source: `selectedPartySlot`) | u8 `ctx + 0x219C` | 0, then 1 after the switch |
| Evolution scene (source) | `EVO = [[APP + 0x18] + 0x198]`, while the app state is 14; state u8 `EVO + 0x64`; species from and to u16 `EVO + 0x60`, `+0x62` | 390 to 391; states in "Evolution" |
| Evolution's summary app | `SUM = [EVO + 0x38]`, state u32 `SUM + 0x14`; cursor u8 `[SUM + 0x1C] + 0x6A5` | State 9 with the list up; cursor 0, 1, 2 with Down |
| Field script manager | the work of the script task `0x0203E951`: magic `0x3643F` at `+0x00`, script id u16 `+0x0A`, context 0 `[+0x38]`, context 1 `[+0x3C]`; a context's mode u8 `+1` (2 waiting), its wait function `[+4]` | Script ids 1 (the nurse's map script), 2003 (poison), 2021 (after a blackout) |
| Text printers (source: `sTextPrinterTasks`) | 8 task pointers at `0x021C04E0`; printer `P = [task + 0x10]`; state u8 `P + 0x28`; the text cursor `[P + 0x00]` | State 0 printing, 2 and 3 at the arrow |
| Party status, HP | in the party Pokémon's battle block, `B + 0xD094 + 236 * slot + 0x88`, XORed with the personality value's keystream | status 8 poisoned |

Script wait functions seen (ARM9, revision 1):

| Function | When |
|---|---|
| `0x02040015` | A message printing, or at its arrow (source: `ScriptContext_WaitForFinishedPrinting`) |
| `0x02040825` | The Yes/No box (source: `ScriptContext_WaitForYesNoResult`) |
| `0x02040F0D` | A movement running |
| `0x02040205` | Waiting for a button to end (source: `WaitButton`) |
| `0x0203F9ED` | Context 0 while the nurse's common script runs in context 1 |
| `0x02042971` | The fade in after a blackout |
| Task `0x02246C9D` on top of the script task | The healing machine |
| Task `0x020529C5` | The black screen after a blackout, waiting for A or B |

## The battle, Standard

Seen on every fought battle. Times are from reads about 0.13 s apart, at normal speed, with no B.

| Step | Press | The byte that shows it landed |
|---|---|---|
| The menu is up | | command 5, menu byte 1 |
| FIGHT | touch (128, 84) | menu byte 1 to 3, then 4 within 0.25 s |
| A move | touch (64, 50), (192, 50), (64, 110) or (192, 110) | menu byte 4 to 14 |
| The turn | none | command leaves 5; back at command 5, menu byte 1 after 6.9 to 8.3 s |
| The wild Pokémon faints | none | script 6 for 4.3 s, then script 276 |
| Experience, no level | none | script 276 for 3.5 to 4.1 s, then script 4, the app closes, the field is free about 2.6 s later |

- The touch rectangles are in the source (`battle_subscreen.c`): FIGHT x 0 to 255, y 24 to 144; the moves in a 2 by 2 grid, x split at 128, y 24 to 80 and 88 to 144.
- A whole battle of three turns took 39 s from the turn that met it: 12.3 s to the menu, three turns, 8.6 s from the last hit to the field.
- **With B pressed 2 frames in 4** from the move touch on, the faint, the experience and the close took 5.5 s against about 8.6 s. Measured once, and not again (see "Cycles").

## Level-up

The experience task's state, `GET + 0x28`. The states that wait for a press are the ones HGSS's `LevelUpFlow` names.

| State | Screen | Press | Then |
|---|---|---|---|
| 11 | The stat box with the gains | A | 13 |
| 13 | The stat box with the totals | A | 15: the next level, a move, or the end |
| 36 | "learned" into an open slot | none | Ember was in the party's third slot when the field was free |
| 21 | "Make it forget another move?", two buttons | touch (128, 68) Forget, or (128, 140) Keep | 22 then 23, or 32 then 34 |
| 34 | "Should this Pokémon give up?" | touch (128, 68) Give up | 35, then the end |
| 23 | The forget-a-move list on the bottom screen | touch the move, then FORGET | 25 to 29 the messages, 36, the end |

- Two levels in one battle gave 11, 13, then 11, 13 again, 8.8 s apart.
- **The forget-a-move list has no byte for its two pages**, as on HGSS. The pair that worked: the move's cell, then (32, 172). FORGET's rectangle is x 0 to 207, y 152 to 191 on the confirm page (source), and (32, 172) hits nothing on the list page, so the pair can be sent again whole. Seen once: fourth move at (192, 120), then (32, 172), state 23 to 25 in 0.85 s, Taunt in the fourth slot afterwards.
- The buttons at 21 and 34: top x 8 to 248, y 40 to 96; bottom y 112 to 168 (source).
- In the source B at 21 answers Keep, and A, B, X, Y or a touch pass 11 and 13. A hunt that presses B through a turn must stop before script 276.

## Evolution

After the battle's last script the app state goes 13, then 14, and `EVO + 0x64` runs. The states that waited, each passed with A:

| State | Screen |
|---|---|
| 3 | "What?" |
| 8 | The animation, 6.6 s. A does nothing. B cancels here (source); not tried |
| 12 | "Congratulations!" |
| 15 | "wants to learn" |
| 17 | "can't learn more than four" |
| 21 | Yes/No "Should a move be deleted?": A is Yes, B is No |
| 23 | The summary screen's move list, on the top screen: Down and Up move the cursor, A takes it. No confirm page |
| 26, 28, 30 | "1, 2 and... Poof!", "forgot", "And..." |
| 37 | "learned" |
| 35 | After No: Yes/No "stop trying to teach?", A is Yes |
| 36 | "did not learn" |

- **An A sent as the state byte first reads 12, or 37, was dropped**: the state turns before the game takes the press, as on HGSS. The press is taken once the scene's printer is at its arrow (see "Sweeps").
- Accepting replaced the move under the cursor (cursor 1, Leer, became Mach Punch). Declining kept the four moves.
- After state 40 the app closes and the field is free 1.5 to 3.3 s later.
- The party in the save data shows the old species and level until the app has closed.

## Switch

| Step | Press | The byte |
|---|---|---|
| POKéMON | touch (216, 170) | menu byte 1 to 10 within 0.25 s |
| The slot | touch (192, 30) for slot 2 | none reachable |
| SHIFT | touch (128, 80) | menu byte 10 to 14 after 0.5 s |
| The switch | none | script 9 for 5.5 s, the wild Pokémon's move, the menu 9.9 s after SHIFT with battler 0's personality value the battler's and `ctx + 0x219C` reading 1 |

- **The party screen's page byte** is at `+0x2078` of the screen's task data: 1 on the list, 2 on the SHIFT page (seen, by comparing two states). Its only pointer is the task's own entry in the task pool, so it is not reachable by a chain from `FS`. The source search found none either.
- The slot rectangles (source, `battle_party.c`): slot 2 x 128 to 255, y 8 to 55; slot 3 x 0 to 127, y 48 to 95; slot 4 x 128 to 255, y 56 to 103; slot 5 x 0 to 127, y 96 to 143; slot 6 x 128 to 255, y 104 to 151. SHIFT is x 8 to 247, y 8 to 143. So one point lies in a slot's cell and in SHIFT: the same touch twice is "slot, then SHIFT", and a third does nothing harmful once the menu byte has left 10.
- Both Pokémon are paid: in the trainer battle on Diamond (see "Caves") the experience task ran twice after a switch, once for each.

**Our Pokémon faints.** The switched-in Starly fainted: battler 0's HP reads 0, script 231 runs and stops at "Use next Pokémon?" with two buttons. Flee at (128, 120) ran script 3 and the field was free 5.2 s later. "Use next Pokémon" was not tried.

## Heal at the nurse

Sandgem's Pokémon Center (map 420). The door's mat is (8, 12) inside; the tile below the counter is (8, 6), and the 17 standard centers share the nurse's place (source). Facing up at (8, 6):

| Press | Before it | After it |
|---|---|---|
| A | The free field | The script task, script id 1, context 1 in `0x02040015` |
| A | Printer state 2 | Printer 0, then 2 again 0.95 s later |
| A | Printer state 2 | Context 1 in `0x02040825`: the Yes/No box, cursor on Yes |
| A | `0x02040825` | Movements, the healing machine's task for 4.3 s, a message, printer state 2 |
| A | Printer state 2 | Printer 0, then 2 |
| A | Printer state 2 | Movements, then context 1 in `0x02040205` |
| A | `0x02040205` | The free field. The party read 23/23 and 13/13 |

Seven A presses, 27 s with the pauses of the probe.

## Poison in the field

The Chimchar was set to poisoned with 3 HP by a memory write, in Sandgem Town.

- HP fell by 1 on the fourth step and again four steps later.
- On the tick that took it to 1 its status read 0 and script 2003 started (on Pearl too, from 2 HP on the first tick): "CHIMCHAR survived the poisoning. The poison faded away!" with the printer at state 2.
- **The walk's macro stayed pending**: the `M` action kept waiting for a tile the player could no longer reach. It was cleared by hand.
- One A: the printer left 2 and the field was free 0.3 s later.

In a battle the poisoned Monferno fought as usual; the turn's end returned to the menu. A turn that ends on poison damage was not watched closely.

## Blackout

Seen by mistake: with the Chimchar flagged as a bad Pokémon by the probe's slow write, the game sent out the Starly, it fainted, and the battle was lost.

- Script 6, then script 5 for 11 s, the app closed, and the field task `0x020529C5` waited on a black screen ("Phil scurried to a Pokémon Center...").
- A: the map changed, script 2021 ran by itself through the healing machine, then three arrows (printer state 2, 3, 2) and the wait for a button. Four more A presses.
- The player stood at (8, 6) in Sandgem's center, the party healed.

## Diamond and Pearl

Run 2 (Diamond) and run 3 (Pearl). `FS = [0x021C5A08]`; the chain to `APP`, `BS` and `ctx` is Platinum's.

**The structures are Platinum's; five numbers differ.**

| What | Diamond and Pearl | Platinum |
|---|---|---|
| Menu byte with the move list up | 3 (2 on the way) | 4 (3 on the way) |
| Menu byte with the party screen up | 9 | 10 |
| Menu byte once a choice is made | 13 | 14 |
| Evolution's forget list, cursor | u8 `[SUM + 0x1C] + 0x68D` | `+0x6A5` |
| Text printers | 8 task pointers at `0x021C5714`; state u8 `P + 0x24` | `0x021C04E0`; `P + 0x28` |

The same on Diamond as on Platinum, each seen: menu byte 1 and command 5 at the menu; command 21 for a script; script files 6, 276, 9, 231, 4; the experience task at `[ctx + 0x178]` with its state at `+0x28` and the states 11, 13, 21, 23, 34, 36; the battlers at `ctx + 0x2D40 + 0xC0 * n` with the same fields; the evolution scene at `[[APP + 0x18] + 0x198]` with its state at `+0x64` and the same waiting states; the summary app at `[EVO + 0x38]` with state 9 for the list; the script manager's layout, magic and script ids 2003 and 1.

Script wait functions seen on Diamond (ARM9, revision 5):

| Function | When |
|---|---|
| `0x0203A2F1` | A message printing or at its arrow. Seen on Pearl too |
| `0x0203AB01` | The Yes/No box |
| `0x0203B159` | A movement running |
| `0x0203A4E1` | Waiting for a button to end |
| `0x02039CC9` | Context 0 while a common script runs in context 1 |

**Pearl read the same as Diamond at every address tried**: the field system at `0x0228FC90` after the boot, the battle context, the experience task, the party screen's menu byte, the printer table and the printing function. Every sweep on Pearl gave Diamond's numbers.

**Platinum's second boot** (run 4) had the field system at `0x0229F900`, as in run 1. Every chain and static held, and the nurse's wait functions were the same. The heap did not move between these two boots; the wild-hunt spike saw it move across a soft reset.

## Sweeps

Each press was swept with a Lua script: step to the first frame the named byte reads its value (frame 0), save a state, and for every delay load it, wait, press for 3 frames and watch for the confirming byte. "From" is the first delay at which the press was taken; it was taken at every later delay tried. ApiHawk was in its recording mode during the sweeps, since it otherwise writes the joypad every frame over Lua's.

### The battle

| Press | Frame 0 is | Confirmed by | Diamond | Pearl | Platinum |
|---|---|---|---|---|---|
| FIGHT, first turn | command 5, menu byte 1 | menu byte leaves 1 | from 18 and 19 (two battles) | 19 | 20 |
| POKéMON, first turn | the same | menu byte 9 or 10 | 19 | 19 | 20 |
| RUN, first turn | the same | menu byte leaves 1 | | 19 | 20 |
| FIGHT or RUN, a later turn | the same | the same | 7 | 7 | 8 |
| A move | menu byte 3 or 4 | menu byte leaves it | 1 | 1 | 1 |
| A at the first stat box | task state 11 | state leaves 11 | 0 | 0 | 0 |
| A at the second stat box | task state 13 | state leaves 13 | 0 | 0 | 0 |
| A button at "forget a move?" | task state 21 | state leaves 21 | 30 | | |
| The top button at "give up?" | task state 34 | state leaves 34 | 57 | | |
| The forget list: the move's cell, 20 frames, (32, 172) | task state 23 | state leaves 23, 34 to 36 frames after the second touch | 34 | 34 | 32 |
| The party screen: (192, 30), 20 frames, (192, 30) | menu byte 9 or 10 | menu byte leaves it, 27 to 32 frames after the second touch | 32 | 32 | 30 |

- **Between the forget list's two touches**: 15 frames worked and 10 or 12 did not, on all three games.
- **Between the party screen's two touches**: 6 frames worked and 3 did not on Diamond and Pearl; 9 worked and 6 did not on Platinum.
- The first-turn menu on Platinum read 19 in the wild-hunt spike and 20 here; the wild hunt waits 25.
- The stat boxes and the forget prompt on Pearl and Platinum, and the first stat box on every game, were saved a few frames after their frame 0, so their 0 says only "at once". The 30 and 57 are Diamond's and frame exact.
- B at "forget a move?" was not taken at any delay to 40 on Diamond. The source says B answers Keep; it was not seen.
- A at "give up?" was not taken to 40.

### The evolution

Frames after the state byte first reads the state, to the first frame an A is taken.

| State | Diamond | Platinum |
|---|---|---|
| 3, "What?" | at once | 0 |
| 12, "Congratulations" | 252 | 249 |
| 15, "wants to learn" | 0 | 0 to 3 |
| 17, "can't learn more than four" | 30 | 30 and 33 |
| 21, Yes/No | A 0, B 0 | A 0, B 0 |
| 23, the list: Down, from the summary state first reading 9 | 0 | 0 |
| 23, the list: A | 0 | 0 |
| 26, "Poof" | 81 | 99 |
| 28, "forgot" | 18 | 18 |
| 30, "And..." | 0 | 0 |
| 37, "learned" | 78 | 75 |
| 35, Yes/No "stop trying?" | A 0, B 0 | A 0 |
| 36, "did not learn" | 27 | 27 |

- **The wait is readable.** On Platinum the scene's printer (slot 0) read state 0 while each message printed and 2 at its arrow, and at every one of the eight states an A was taken from the first frame the state and printer state 2 read together (delays 0 to 12, all taken). Not swept this way on Diamond, whose printer table was found later in the run.
- After a taken A the state byte left 58 to 60 frames later (80 at state 12, 1 at state 37). A confirm window has to be longer than that.
- The summary state reads 9 from 19 frames (Platinum) or 45 frames (Diamond) after the evolution state first reads 23. A second Down was taken 1 frame after the first.
- Platinum: state 3 to the animation 214 frames, the animation (state 8 to 12) 685 frames.

### The field

| Press | Frame 0 is | Diamond | Platinum |
|---|---|---|---|
| A at the nurse | the free field, facing her | 0 | 0 |
| A at each of her four arrows | printer state 2 | 0 | 0 |
| A at Yes/No | the Yes/No wait function | 2 | 2 |
| A at her last wait | 90 frames after the last movement | 0 to 1 | 0 |
| A at "survived the poisoning" | printer state 2 | 0 (Pearl too) | 0 |

From Yes to the next arrow, with the healing machine: 387 frames on Diamond, 388 on Platinum.

## Cycles

Standard training over ApiHawk at normal speed, in Oreburgh Gate 1F: Spin, `W.25` and FIGHT, `W.5` and the first move, until the field is free. No level-up fell in these cycles.

| Game | Lead | Cycles | Spin | Encounter to menu | The turns to the free field | Whole cycle |
|---|---|---|---|---|---|---|
| Diamond | Prinplup level 16, one hit each | 4 | 0.3 to 9.0 s | 14.2 to 15.3 s | 19.5 to 22.2 s | 35.2 to 45.4 s, mean 40.4 s |
| Platinum | Monferno level 14, one or two hits | 4 | 0.1 to 4.5 s | 9.6 to 13.3 s | 18.1 to 31.4 s | 27.8 to 46.8 s, mean 37.2 s |

- An ordinary turn took 457 to 864 frames on Platinum from the move touch to the next menu. The turn of a switch took 805 frames on Diamond, 674 on Pearl and 772 on Platinum.
- Each level-up added about 300 to 540 frames from one stat box to the next.
- **B was not measured.** The cycles "with B" used a probe that pressed it badly and show nothing (38.3 s mean on Diamond, 49.6 s on Platinum with more turns). The wild-hunt research has the opening's gain.
- Oreburgh's center door to the hunting tile in the cave, 52 tiles and two warps: 14.9 s on Platinum with B held.

## Caves

Oreburgh Gate 1F, map 258 on all three games, cave floor (`0x08`).

- **Spin meets battles in a cave as in grass.** Every Spin here ended in a battle, after 0.1 to 20 s. Geodude, Zubat and Psyduck at levels 5 to 8.
- The battle reads the same: setup flags 0, one wild Pokémon, the same menu byte. The opening took 14.2 to 16.0 s on Diamond without B.
- Run fled from a level 5 Geodude with a level 6 Piplup in 5.4 s.
- **A walk in a cave can meet a battle.** One five-tile walk of the probe was cut by an encounter (field task `0x0205578D` on Platinum). A heal trip that starts on cave floor walks through tiles that roll for a battle.
- **A trainer stands in the way.** The Camper at (24, 21) challenged the player on the tile below him on the way back in, on Diamond and on Platinum, and not on the way out. The field script's id read 3850 on Diamond and 3928 on Platinum, with the printer at its arrow; the battle's setup flags read 1. His messages need A at the start and the end, and Diamond's second Pokémon brought "Will you switch?" as script 231 with two buttons.
- **A failed escape**: a level 2 Starly could not run from a level 5 Zubat on Platinum. Script 7 ran and the menu came back; it took three touches of RUN.

## What the owner decided

2026-12-30:

- Our Pokémon faints: "one attempt at flee; if fail or another faint on navigating after park with resume." One Flee at "Use next Pokémon?", then the heal walk; a failed Flee or a second faint on the walk parks the hunt for Resume.
- Poison in the Spin and Run hunts without training: "yes do it in this feature."
- The switch and the in-battle forget list: "same as HGSS for both." The switch is one macro checked on the active personality value; the forget list is HGSS's pair checked on the experience task's state. The party screen's page value is `currentScreen` in the party task's own data (Platinum source, `battle_party.h`), with no fixed path, and is not needed.
- B during a fight: "yes until the menu is detected. same as HGSS/ wild encounters." None after the opening.
- Pickup: "pickup wll be a followup."
- No route to a Pokémon Center, park and warn: "yes thats good. as long as resume button exists."
- A trainer on the heal walk: "yes park."

## Files in the run folder

`ShinyBotHunter.Qa/dashboard/qa-runs/20261230-dppt-training-spike/`, not committed.

| File | What it did |
|---|---|
| `launch.ps1`, `close.ps1`, `mkconfig.py` | Start and close the EmuHawk, make the config copy. With `--lua` the close request has to be sent twice |
| `dp.py`, `st.py`, `bt.py`, `q.py`, `nav.py` | The wild-hunt spikes' probe over ApiHawk, made to take the game from `SPIKE_GAME` (`g.py`) |
| `w.py` | The watcher: one line for every change of the battle, evolution and field script reads |
| `f.py` | One fought turn |
| `pk.py` | The party edits in memory |
| `mvsave.py` | Moves the player in a save file copy and fixes the block's CRC |
| `server.lua`, `server2.lua` | Savestates on request; `server2.lua` also steps to a condition and sweeps a press |
| `sw.py`, `auto.py` | The sweeps: one site, the nurse, the evolution, and a game's whole sequence |
| `cyc.py` | Whole cycles over ApiHawk |
| `sweep.log` | Every sweep's line of taken and dropped delays |
| `followup.log` | Every watched line of the four runs |
| `states/`, `shots/` | The savestates and screenshots named in this doc |
