# Research: training in Diamond, Pearl and Platinum (spike)

Date: 2026-12-30. Spike for what the owner asked: "i want to add training for DPPt. all 3 games. switch and standard. probably should add support for poison and caves as well."

Four emulator runs in the spike: Platinum, Diamond, Pearl, and Platinum again from a second boot. Four more the same day are in [Round 2](#round-2-2026-12-30); where they overturn a statement below, it is corrected in place and says so. "Source" marks what was read from a decompilation and then seen at that place in the running game; everything else was seen only.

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

- A shiny met while training, PP running out (Struggle), a held item other than the Exp. Share, text speed NORMAL, the Bicycle, water, very tall grass. (Round 2 ran text speed SLOW and the Exp. Share.)
- "Use next Pokémon" answered with the top button, and B at the evolution's animation.
- An evolution's presses on Pearl, swept. (Round 2 swept Diamond's by the printer and read Pearl's nurse.)
- Pickup. The owner did not ask for it.
- A heal trip planned by the bot's own pathfinder. The walks here used the spike's own planner over the ROM's tiles.

## What was found

1. **Platinum's battle is HGSS's battle with other numbers.** The menu byte, the command, the script, the experience task and its prompt states, the evolution scene and its states are the same structures. The command numbers are one lower than HGSS's from 21 on (script running is 21, not 22).
2. **Every press has a byte, except two touches.** The slot touch on the in-battle party screen has none: the screen's page byte exists but no pointer chain reaches it (see "Switch"). The forget-a-move list in battle is the same screen and has the same gap, as on HGSS.
3. **The evolution's forget-a-move list is not HGSS's.** It is the summary screen on the top screen, moved with the d-pad and taken with A. Its cursor is readable.
4. **Field poison never faints.** At 1 HP the game cures the Pokémon and runs script 2003, which waits for one press. This is HGSS's behaviour.
5. **B must not be pressed blindly after a faint.** A, B, X, Y or a touch pass the stat boxes (source), and in the source B answers Keep at "forget a move?".
6. **Diamond and Pearl are Platinum with five other numbers** (six with round 2's menu number), and Pearl is Diamond but for one task function ("The nurse", round 2).
7. **Every wait before a press is readable or short.** The longest, 4.2 s at the evolution's "Congratulations", ends when the scene's text printer reaches its arrow. The two move prompts, 30 and 57 frames at text speed FAST, were called unreadable here; round 2 found the value that shows their buttons ("The bottom screen's menu number").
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
| Where the search for the learner starts (source; round 2) | u32 `GET + 0x48`. Not the learner itself: see "Who is learning" | 0, 1 |
| Who shares the experience, one bit a party slot (source: `sideGetExpMask[0]`; round 2) | u32 `ctx + 0xA4` | 1, 2, 4, 5, 0 |
| The script's cursor (source: `scriptCursor`; round 2) | u32 `ctx + 0xB4` | in file 231: 16 the two buttons, 20 the party screen |
| The bottom screen's menu number (source: `activeMenuConfigIndex`; round 2) | s8 `[BS + 0x19C] + 0x68B` | see "The bottom screen's menu number" |
| The battle's own copy of the party (source: `parties[0]`; round 2) | `[BS + 0x68]`: count u32 `+0x04`, slots from `+0x08`, 0xEC each | the live level, HP, PP and moves |
| The order on the party screen (source: `partyOrder[0]`; round 2) | 6 bytes at `ctx + 0x312C` | 0 1 2 3 4 5; 1 0 2 3 4 5 after a switch to slot 2 |
| The battlers (source: `battleMons`) | `ctx + 0x2D40 + 0xC0 * n`, the player 0, the wild Pokémon 1 | species u16 `+0x00`, moves 4 x u16 `+0x0C`, PP 4 x u8 `+0x2C`, level u8 `+0x34`, HP i32 `+0x4C`, max HP u32 `+0x50`, experience u32 `+0x64`, personality u32 `+0x68`, status u32 `+0x6C` (8 poison) |
| Which party slot is out (source: `selectedPartySlot`) | u8 `ctx + 0x219C` | 0, then 1 after the switch |
| Evolution scene (source) | `EVO = [[APP + 0x18] + 0x198]`, while the app state is 14; state u8 `EVO + 0x64`; species from and to u16 `EVO + 0x60`, `+0x62` | 390 to 391; states in "Evolution" |
| The evolving Pokémon (source; round 2) | `[EVO + 0x28]`, a slot of the party at `[[APP + 0x18] + 0x04]` | slot 1, and slot 3 when the third Pokémon evolved |
| The scene's offered move (source; round 2) | u16 `EVO + 0x6C` | 0 at states 3 and 12, 183 from 15 on |
| The scene's printer slot (source: `printerID`) | u8 `EVO + 0x65` | 0 |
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
| Task `0x02246C9D` on top of the script task | The healing machine (Platinum; Diamond's and Pearl's differ, see round 2) |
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
- **Round 2:** the pair's 20 frames between the touches were kept at text speed SLOW, and the pair was taken from the same frame. The pair works on every cell, see "The forget list's four cells".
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

- **Round 2:** an evolved Pokémon with an open slot learns without a question; only 3, 12 and 37 wait, and `EVO + 0x6C` stays 0 (seen on Platinum and Diamond).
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
- **Corrected by round 2:** the 30 frames to the first touch (32 on Diamond and Pearl, in "Sweeps") were measured with two Pokémon in the party and count from the menu byte. With six the slot's touch is taken later, and a drop there matters: see "The switch macro" for the wait and the macro to use.
- The slot rectangles (source, `battle_party.c`): slot 2 x 128 to 255, y 8 to 55; slot 3 x 0 to 127, y 48 to 95; slot 4 x 128 to 255, y 56 to 103; slot 5 x 0 to 127, y 96 to 143; slot 6 x 128 to 255, y 104 to 151. SHIFT is x 8 to 247, y 8 to 143. So one point lies in a slot's cell and in SHIFT: the same touch twice is "slot, then SHIFT", and a third does nothing harmful once the menu byte has left 10.
- Both Pokémon are paid: in the trainer battle on Diamond (see "Caves") the experience task ran twice after a switch, once for each.

**Our Pokémon faints.** The switched-in Starly fainted: battler 0's HP reads 0, script 231 runs and stops at "Use next Pokémon?" with two buttons. Flee at (128, 120) ran script 3 and the field was free 5.2 s later. "Use next Pokémon" was not tried. A Flee that fails, and the values that name each screen, are in round 2 ("'Use next Pokémon?' and Flee").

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

**The structures are Platinum's; five numbers differ**, and a sixth in round 2.

| What | Diamond and Pearl | Platinum |
|---|---|---|
| Menu byte with the move list up | 3 (2 on the way) | 4 (3 on the way) |
| Menu byte with the party screen up | 9 | 10 |
| Menu byte once a choice is made | 13 | 14 |
| Evolution's forget list, cursor | u8 `[SUM + 0x1C] + 0x68D` | `+0x6A5` |
| Text printers | 8 task pointers at `0x021C5714`; state u8 `P + 0x24` | `0x021C04E0`; `P + 0x28` |
| The bottom screen's menu number (round 2) | s8 `[BS + 0x19C] + 0x69F` | `+ 0x68B` |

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
- **Corrected by round 2:** the empty cells are filled there. Platinum and Pearl also read 30 at 21 and 57 at 34, all at text speed FAST. At SLOW both are far longer, so a fixed wait is not enough.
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

- **The wait is readable.** On Platinum the scene's printer (slot 0) read state 0 while each message printed and 2 at its arrow, and at every one of the eight states an A was taken from the first frame the state and printer state 2 read together (delays 0 to 12, all taken). Not swept this way on Diamond in the spike; round 2 did it, with the same result.
- After a taken A the state byte left 58 to 60 frames later (80 at state 12, 1 at state 37). A confirm window has to be longer than that.
- The summary state reads 9 from 19 frames (Platinum) or 45 frames (Diamond) after the evolution state first reads 23. A second Down was taken 1 frame after the first.
- Platinum: state 3 to the animation 214 frames, the animation (state 8 to 12) 685 frames.

### The field

| Press | Frame 0 is | Diamond | Platinum |
|---|---|---|---|
| A at the nurse | the free field, facing her | 0 | 0 |
| A at each of her four arrows | printer state 2 | 0 | 0 |
| A at Yes/No | the Yes/No wait function | 2 | 2 |
| A at her last wait | 90 frames after the last movement. Round 2 swept it from the first frame of the wait function on all three games: 0 | 0 to 1 | 0 |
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
- **A trainer stands in the way.** The Camper at (24, 21) challenged the player on the tile below him on the way back in, on Diamond and on Platinum, and not on the way out. The field script's id read 3850 on Diamond and 3928 on Platinum (3850 on Pearl in round 2; it is 3000 plus the game's number of trainers, source), with the printer at its arrow; the battle's setup flags read 1. His messages need A at the start and the end, and Diamond's second Pokémon brought "Will you switch?" as script 231 with two buttons.
- **A failed escape**: a level 2 Starly could not run from a level 5 Zubat on Platinum. Script 7 ran and the menu came back; it took three touches of RUN. Round 2 saw the escape's own script: file 8, and then the wild Pokémon's move, which is where the 7 came from.

## Round 2 (2026-12-30)

Four more runs, one for each game and a short second one on Platinum, for the questions the build plan and the reviews of the task plans left open.

### The rig of round 2

- The spike's rig, ROM copies (same hashes), config, fixed clock and ports, copied to a run folder of its own in the worktree `D:\Code\ShinyBotHunter-dppt-feature`. One EmuHawk a run, each granted by the Emulator gate and closed by its main window.
- **Where the states came from.** The battle parts start from the spike's savestate of the first menu of a battle, loaded in a new start of the emulator. What each part needed was written into memory on that same frame: party count and Pokémon, experience, moves, a held item, HP, Speed, the wild Pokémon's moves, the text speed. The levelling, learning, paying, evolving, fleeing and healing are the game's own.
- **Pearl's save** is a copy moved to the tile below the door of Oreburgh's Pokémon Center, (303, 757) on map 45. The nurse and the trainer were reached by walking.
- **Frame counts.** A sweep loads its state itself, so its frames are exact. A length between two events of one trace is exact. On Platinum a trace's distance from its saved state is not: it read 12 frames short where a sweep checked it. Those are corrected by the 12 and marked "about".
- A press in a sweep is held 3 frames, so "taken from 0" says that one of frames 0 to 2 took it.
- "Seen" and "source" are used as above. Everything in this section is seen unless it says source. The source is Platinum's decompilation.

### What was run in round 2

| Run | Game | Length | What |
|---|---|---|---|
| 5 | Platinum | 13 min | The learner in four cases, an evolution in the third slot, the faint and Flee, Run, the switch macro, SLOW and FAST at every battle prompt, the ends of a battle, an evolution into an open slot |
| 6 | Diamond | 14 min | The same, and the scene's printer gate, the nurse's last wait, the healing machine, the poison step |
| 7 | Pearl | 18.5 min | As run 5 without the open slot, and the whole nurse, the healing machine, the trainer's script id |
| 8 | Platinum | 1.5 min | The nurse's last wait, the forget pair on all four cells, how long the messages after a Forget take |

Each case ran once on each game named, except the sweeps (one try at each delay) and the switch macro: once for each of slots 2 to 6 on each game, with `W.80` on all three; Diamond did it a second time with `W.85`.

Not run in round 2:

- The evolution's printer gate on Pearl, and an open slot there.
- Text speed NORMAL.
- A second Pokémon of one battle that replaces a move (its prompt was answered Keep, Give up).
- The forget pair on the first three cells on Diamond and Pearl.
- "Use next Pokémon" answered at the question itself.
- The trainer on Pearl more than once.

### Who is learning

`GET + 0x48` was read from the source as the learner's party slot. **It is only where the game's search starts.** The learner is the first party slot from there on that has its bit set in `ctx + 0xA4`, or that holds an item with the Exp. Share's effect (item 216). The rule is from the source; its four cases were seen at state 21, with the same start, bits and learner on all three games:

| Case | `GET + 0x48` | `ctx + 0xA4` | The learner's index in `[BS + 0x68]` | `GET + 0x40` |
|---|---|---|---|---|
| The lead learns first, the Battler at index 2 is out | 0 | 5 | 0 | 145 (Diamond, Pearl), 52 (Platinum) |
| The same battle, then the Battler | 1 | 4 | 2 | 98 |
| The Battler at index 1 | 1 | 2 | 1 | 98 |
| A holder of item 216 at index 3 that did not fight | 1 | 0 | 3 | 98 |

- The chains: `GET = [ctx + 0x178]`, `ctx = [BS + 0x30]`, `BS = [APP + 0x1C]`, `APP = [[FS] + 4]`.
- The party at `[BS + 0x68]` held the learner's raised level and its four old moves at the prompt. The reads were the same at state 34.
- The save's party and the one at `[[APP + 0x18] + 0x04]` are not the live one during a battle. The game copies `[BS + 0x68]` back when the battle ends (source).

### An evolution outside the first slot

The third Pokémon was switched in, won and evolved, on all three games.

- `[EVO + 0x28]` was `[[APP + 0x18] + 0x04] + 8 + 0xEC * 2`, the third slot. `EVO = [[APP + 0x18] + 0x198]`, while the app state is 14.
- It read the old species at state 3 and the new one from 12 on (393 to 394 on Diamond and Pearl, 390 to 391 on Platinum), with the four old moves at 15, 17, 21, 35 and 36.
- `EVO + 0x6C` read 0 at states 3 and 12, and the offered move at 15, 17, 21, 35 and 36: 232 on Diamond and Pearl, 183 on Platinum. The source writes it only when all four slots are full.
- After the scene the save held the new species in the third slot.

### The bottom screen's menu number

`[FS]`, `+0x00`, `+0x04`, `+0x1C`, `+0x19C`, then s8 `+0x68B` on Platinum and `+0x69F` on Diamond and Pearl (source: `BattleSubscreen.activeMenuConfigIndex`). It says which set of buttons the bottom screen shows, and it does not depend on the text speed.

| Value | Buttons |
|---|---|
| 1, 3 | The battle menu, first and later turns |
| 11 | The move list |
| 14 | "Make it forget another move?" (state 21) |
| 15 | "Should this Pokémon give up?" (state 34) |
| 16 | "Use next Pokémon?" (script 231) |
| 0 | Nothing |

**Read it only together with the task's state or the script.** On the party screen and the forget list (state 23) the game frees this block, and the byte is other data.

**The fixed waits of 35 and 62 frames are not enough.** They hold at FAST and fail at SLOW:

| Buttons | Speed | Diamond | Pearl | Platinum |
|---|---|---|---|---|
| State 21 to 14 | FAST | 30 | 30 | 31 |
| | SLOW | 234 | 234 | about 235 |
| State 34 to 15 | FAST | 56 | 56 | 57 |
| | SLOW | 442 | 442 | about 446 |

- At SLOW no touch was taken at 21 up to frame 70, nor at 34 up to 110, on any game.
- **From the gate on:** at 14 both buttons were taken from the first frame it reads, at every delay to 12, at both speeds, on all three games. At 15 the top button was taken from the first frame on Platinum, and on Diamond and Pearl **from the second**: the first frame drops it.
- **The battle menu is no such gate.** The byte three further on (`+0x68E`, `+0x6A2`; source: `isPanelSliding`) is 1 while the panel slides in, but it still reads 0 for three frames before the slide begins. On the first turn "menu 1 and not sliding" held at frames 8 to 10 and then from 19 (Diamond, Pearl) or 20 (Platinum).

What the text speed does not change:

| Press | Diamond | Pearl | Platinum |
|---|---|---|---|
| FIGHT, first turn, SLOW | 18 | 19 | 20 |
| FIGHT, a later turn, SLOW and FAST | 3 | 4 | 5 |
| The forget pair at state 23, SLOW and FAST | 34 | 34 | 32 |

The later turn's numbers are lower than the spike's 7 and 8, which were taken on the turn after a switch.

### The forget list's four cells

Platinum, FAST, once each: 60 frames after state 23 first reads, the cell, 20 frames, (32, 172). The slot the game took is u32 `GET + 0x44` (source: `tmpData[GET_EXP_MOVE_SLOT]`).

| Move | Touch | `GET + 0x44` |
|---|---|---|
| 1 | 64, 72 | 0 |
| 2 | 192, 72 | 1 |
| 3 | 64, 120 | 2 |
| 4 | 192, 120 | 3 |

State 23 was left 34 or 35 frames after the second touch.

### How long the messages after a Forget take

Platinum, the second move forgotten, once at each speed, nothing pressed. **No message needs a press:** each arrow went on by itself after 101 frames. Through all of it the script stays 276 with its cursor at 3, and only the task's state and the printer change.

| | SLOW | FAST |
|---|---|---|
| From state 23 being left to the end of the messages (state 36 being left) | 1286 frames | 658 frames |
| From state 23 being left to the next stat box (state 11), another level following | 1954 frames (33 s) | 1151 frames (19 s) |
| The longest one task state, `GET + 0x28`, stayed unchanged | 381 frames (state 25) | 213 frames (state 25) |
| The longest that neither the state nor the printer changed | 262 frames | 197 frames |

The second row includes the experience bar and the level-up message, so it depends on the experience gained and on the names.

### The switch macro

`W.25;S.216.170.3;W.80;S.x.y.3;W.20;S.128.80.3`, from the first frame of the menu. Seen over ApiHawk on all three games, for every slot, checked on `ctx + 0x219C`; once on each game at SLOW, for slot 4 (Diamond's with `W.85`).

| Slot | x, y |
|---|---|
| 2 | 192, 32 |
| 3 | 64, 72 |
| 4 | 192, 80 |
| 5 | 64, 120 |
| 6 | 192, 128 |

| Wait, with six Pokémon in the party | Diamond | Pearl | Platinum |
|---|---|---|---|
| The end of POKéMON's touch to the first taken touch of the slot | 66 | 66 | 62 |
| The end of the slot's touch to the first taken touch of SHIFT | 7 | 7 | 7 |

- Both are the same for all five slots.
- **The first wait depends on the party's size.** On Platinum 60 frames were enough with three and with four Pokémon and not with six. The menu byte reads the party screen 12 to 15 frames after the touch, so the spike's 30 and 32 from the byte, with two Pokémon, are about 45 on this scale.
- **A dropped slot touch is not harmless.** SHIFT's point (128, 80) lies on the list in slot 4's cell, so it then opens slot 4's page, and the menu byte stays at the party screen's value (source, from the rectangles; not seen).
- A cell is a place in the display order at `ctx + 0x312C`, not a party slot. The two agree until the first switch of a battle.

### "Use next Pokémon?" and Flee

Battler 0's HP was set to 1 and the wild Pokémon given Tackle only.

- **The two buttons are up** when the script file is 231, the cursor `ctx + 0xB4` reads 16 and the menu number reads 16. The cursor turns 2 frames before the menu number.
- **Flee at (128, 120) was taken from the first frame the menu number reads 16**, and at every later delay to 40 from the cursor, on all three games.
- **A Flee can fail** (source: `Battler_CanEscape`): only when the Speed of battler 0, the Pokémon that just fainted, is lower (round 2 wrote that battler's Speed), with a chance of (ours x 128 / theirs + 30 x earlier tries) in 256. Run Away and a held item with the flee effect always escape. Both outcomes were forced by the two Speeds.

| Nothing pressed after the touch | What runs | Diamond | Pearl | Platinum |
|---|---|---|---|---|
| Flee works | Script 3, then the free field | 314 frames | 314 | 278 |
| Flee fails | Script 8 ("Can't escape!"), then file 231 again with the cursor at **20** | the cursor turns 20 after 187 | 187 | 164 |

- **After the touch, file 231 is left** 12 frames after the touch ends on Platinum and 17 on Diamond and Pearl, for script 3 or 8 alike. The menu number leaves 16 before that, after 6 and 7 frames, and the cursor leaves 16 after 10 and 13.
- **File 231 alone does not prove a failed Flee.** On Platinum it shows again for 3 frames after a Flee that worked, once script 3 has ended: one frame with the cursor at 0 and two at 34, 204 to 206 frames after the touch, and then the app state leaves 9. On Diamond and Pearl script 3 stays until the app state leaves 9, and 231 does not come back. After a failed Flee the cursor passes 0, 30 and (Diamond, Pearl) 19 for 2 to 4 frames before it stands at 20. So wait for 231 **with the cursor at 20**.
- **A failed Flee leaves "Choose a Pokémon"**, with no way back to Flee. File 231 with the cursor at 20 names it. It stayed for the 700 frames watched, and B did nothing. A Pokémon and SHIFT brought the battle menu back.
- The first 35 words of script 231 are the same in all three ROMs (read from the files).
- The owner's rule of 2026-12-30 is that Battle Style is always SHIFT. On SET the source skips this question; it was not run.

### Run at the menu with nothing pressed

Frames from the end of the touch, seen on each game:

| | Diamond | Pearl | Platinum |
|---|---|---|---|
| A successful Run, to the free field (script 3) | 324 | 324 | 290 |
| A failed escape, to the menu again (script 8, then the wild Pokémon's move) | 489 | 491 | 371 |

No press is needed after either: each message ends by itself (source: `WaitButtonABTime 30`).

### Between the battle and the field

The command that ends a battle differs by game: 42 was read on Diamond where Platinum read 43 and 44 (the spike's `followup.log`, noted while the state reader was built, #1549). The reader names none of them: they read as a turn for about 0.1 s, then the app state says the battle is over.

| | Diamond | Pearl | Platinum |
|---|---|---|---|
| App state 13 with no evolution, then 15 | 2 frames | 2 | 2 to 3 |
| From 13 to the free field | 67 frames | 67 | 70 |
| App state 13 with an evolution, then 14 | 11 frames | | 13 |

- As an evolution closes, app state 13 comes back for 2 frames with the pointer at `+0x198` still set and the scene's state reading 40. Read `EVO` only at app state 14.
- **Both Pokémon faint** (Explosion, and Take Down's recoil, with another Pokémon alive): the experience script 276 runs and stops at nothing, then script 4, then the free field with the lead at 0 HP. Script 231 did not come. Seen on all three games.

### The evolution's printer gate on Diamond

At each of the states 3, 12, 15, 17, 26, 28, 30, 36 and 37, an A was taken from the first frame the state and the scene's printer state 2 read together, at every delay to 12. That is Platinum's result. The arrow came 252 frames after state 12 first read, 33 after 15, 30 after 17, 99 after 26, 19 after 28, 80 after 37 and 31 after 36.

At SLOW the gate held at state 15 on Diamond and Platinum, at every delay to 6.

### The nurse

Oreburgh's Pokémon Center on Pearl, map 48, from (8, 6). `W` is the script task's work; the innermost context is context 1 at `[W + 0x3C]`, its function u32 `+0x04` while its mode u8 `+0x01` is 2.

| Function | Pearl | Diamond |
|---|---|---|
| A message printing or at its arrow | `0x0203A2F1` | the same |
| The Yes/No box | `0x0203AB01` | the same |
| A movement running | `0x0203B159` | the same |
| Waiting for a button to end | `0x0203A4E1` | the same |
| Context 0 meanwhile | `0x02039CC9` | the same |
| The healing machine's task, on top of the script task | `0x0224C301` | `0x0224C2F5` |

- **The healing machine's task is the one value found that differs between Diamond and Pearl.**
- Every press on Pearl was taken from frame 0, and from frame 2 at the Yes/No box, as on Diamond.
- **Her last wait, from the first frame the function reads `0x0203A4E1` (`0x02040205` on Platinum):** A was taken at every delay from 0 to 10 on all three games, and the field was free 7 frames after the press ended. With no press she still waited after 200 frames.
- **The healing machine takes longer with more Pokémon.** Diamond: its task ran 248 frames with two and 384 with six. From the end of A at Yes to the next arrow: 387 and 525 frames on Diamond, 387 and 524 on Pearl.

### The step that ends the poison

Diamond, a Pokémon at 3 HP, walked with the key held and in single steps. On the step that starts script 2003 both position words reach `8000` in their low halves and `[FS + 0x10]` is set **on the same frame: 0 frames between them**, both times. The message's arrow came 56 frames later.

### The trainer on Pearl

Entering Oreburgh Gate 1F from the city and walking to (24, 22), the Camper saw the player: u16 `W + 0x0A` read **3850**. The three games read 3850, 3850 and 3928: 3000 plus the number of trainers (source: 850 in Diamond's data, 928 in Platinum's).

### Two things met on the way

- **The journal.** Pearl's save opened on the journal after Continue (app overlay 67, state 1). A only turned its pages for 90 s; B closed it. The bot's launch already handles this page, with START ([the journal at the launch](../specs/pt-wild-hunt.md#the-journal-at-the-launch)).
- **Oreburgh's guide.** On Pearl, the first walk west through the city was stopped at (266, 751) by field script 3, a scene that led the player to (279, 759). After it the same walk went through. The spike's log has the same script at the same places on Diamond and Platinum. It has arrows to pass, and it ends in the wait for a button (`0x0203A4E1` on Diamond) with no arrow up. That it comes once only was not tested. The nurse's script read id 1 in Oreburgh on Diamond and on Pearl, as in Sandgem.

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

### Round 2's run folder

`D:\Code\ShinyBotHunter-dppt-feature\ShinyBotHunter.Qa\dashboard\qa-runs\20261230-dppt-training-round2/`, not committed. It holds copies of the spike's probe, and:

| File | What it did |
|---|---|
| `launch.ps1`, `close.ps1` | Start one game with its save copy, and close it |
| `server3.lua` | `server2.lua` with a sweep over any number in an input, a trace of every frame, and memory edits that lose no frame |
| `r2.py` | Every part of the four runs, one function each, and each game's list |
| `w80.py`, `cam.py` | Diamond's switch macro with `W.80`; the presses through Oreburgh's guide |
| `ramstate.py`, `luahost.py`, `offl.py` | Main RAM read out of a savestate file with no emulator, and the Lua reads run over it |
| `dry.py` | The dry check of `r2.py` with no emulator |
| `blocks.py`, `blocks/` | The raw battle party and the task's values at the four learner cases of each game, for tests |
| `round2.log`, `sweep.log`, `trace.log` | Every result, every sweep, every traced frame that changed |
| `run_*.out` | The output of each run |
| `states/`, `shots/` | The savestates (`<game>-r-*` are round 2's) and screenshots |
