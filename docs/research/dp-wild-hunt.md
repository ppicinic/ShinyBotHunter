# Research: wild shiny hunting in Diamond and Pearl (spike)

Date: 2026-12-28. Spike for three things the owner asked for on Diamond and Pearl: the milestone creator, basic pathfinding to a milestone's anchor, and the Run and Spin hunts. Platinum is not covered; it gets its own spike when there is a Platinum save.

## The rig

- EmuHawk from the QA install (`C:\BizHawk-2.11`, sound off), started with `--open-ext-tool-dll=BotServer` and its own config copy, Save RAM folder and ports (20600, 20601). The NDS clock was fixed (`UseRealTime` off, 2026-12-28 12:00). Normal speed throughout.
- One run, granted by the Emulator gate session, one EmuHawk. No backend and no dashboard.
- The ROM is a copy of the owner's Diamond: header `ADAE`, revision byte (`0x1E`) 5, sha1 `a46233d8b79a69ea87aa295a0efad5237d02841e`. It is the ROM the starter spike used.
- The save is a copy of the owner's `D:\BizHawk-2.11\NDS\SaveRAM\Pokemon Diamond.SaveRAM`, taken on 2026-12-28. Read from the file before the boot: trainer Phil, boy, text speed FAST, no badges, 42 minutes played, a level 6 Piplup alone in the party, standing on Route 201 (map 342) at (149, 844). The Running Shoes flag is set.
- The worktree is `D:\Code\ShinyBotHunter-dp-wild`, branch `spike/dp-wild-hunt`, cut from local `main` at `93f155a7`. Local `main` was 49 commits behind `origin/main` that day; none of those commits touch the DP files.
- The decompilations read are `D:\Code\_spike_pokediamond` (`b623abef`) and, for tile behaviour names only, `D:\Code\_spike_pokeplatinum`.

## What was run, and what was not

Run on Diamond, on Route 201's grass and in Sandgem Town:

- 38 wild battles that were logged, every one a Starly or a Bidoof at level 2 or 3, every one fled. 7 of them were whole Spin cycles and 26 whole Run cycles, timed. Two spoiled sweeps (see "Files") fought more battles that are not counted.
- A walk of 3 tiles with and without B held, and a 3-frame tap of each direction.
- A planned walk of 33 tiles from the grass to Sandgem Town, into the Pokémon Center and out again.
- One soft reset and Continue, then the walk and two more Spin cycles, to see the heap move.

Not run:

- **A shiny met by chance.** None came up. One encounter was replayed as a shiny by a memory write (see "The single-frame sweep").
- **A failed escape.** The Piplup outlevels everything on Route 201, so every Run worked.
- **A trainer's challenge, a Repel running out, poison, a level-up, a full party's Pickup.** Route 201 and this save give none of them.
- **Very tall grass, caves, water, fishing.** The save cannot reach them.
- **Other text speeds.** The save is on FAST. The waits end on state and not on time, so another text speed changes how long they take. (Corrected 2026-12-29: this said that no press in the cycle advances text. That was not measured, and it is wrong: B does, see "B through the opening and after Run".)
- **A second cold boot.** The gate granted one run; a soft reset stood in for the second boot.

## Pearl

Run on 2026-12-28 at the owner's word ("yes. make sure the memory address align."), in a second granted run. The ROM is a copy of the owner's Pearl: header `APAE`, revision byte 5, sha1 `99083bf15ec7c6b81b4ba241ee10abd9e80999ac`. It loaded the copy of the Diamond save; there is no Pearl save.

**Every address in "Memory" is the same on Pearl.** After the cold boot the values themselves matched Diamond's cold boot: field system `0x0228FD0C`, top application `0x02260340`, avatar `0x02296794`, map object `0x02291D74`.

| Check on Pearl | Result |
|---|---|
| Location through `FS + 0x1C` and through `B + 0xE44C`, the two position statics, facing, Running Shoes | Read (342, 149, 844), `0x00958000` and `0x034C8000`, facing 2, shoes 1 |
| Spin, 2 cycles | 4 and 11 turns; menu 15.0 and 15.3 s after the encounter; one touch each; free 5.6 s after it; 22.7 and 24.2 s |
| Run with B held, 2 cycles | Menu 15.2 and 15.6 s; one touch each; free 5.6 s; 24.3 and 23.6 s |
| The wild Pokémon | Four read from the setup block: Bidoof and Starly, levels 2 and 3, flags 0, result 5 after Run |
| The walk to Sandgem | 31 tiles in 5.2 s; the map id became 418 on crossing x = 160 |
| The door with the map check both ways | `M.Up` with the check for 420 stopped the macro on the warp and left the player on the mat at (8, 12), free after 3.4 s; `M.Down` with the check for 418 put the player at (177, 843), free after 4.0 s |

Not run on Pearl: the soft reset, the touch sweep, and anything a Pearl-only encounter table would show.

## What was found

1. **Run and Spin both work on Diamond with the macros HGSS and RS already use.** Run needs B held (`H.B.1` joined to the first move, as RS does it). Spin is a 3-frame tap of a direction. Neither needed a change to ApiHawk.
2. **The whole cycle needs one press: the Run touch.** The battle opens to the menu with no input, and after Run the game returns to the field with no input. HGSS's B mash before the menu has no counterpart here. (Corrected 2026-12-29: no press is needed, but B makes both parts shorter, see "B through the opening and after Run".)
3. **A cycle takes about 23.5 s at normal speed**, of which 15.5 s is the battle's opening and 5.6 s the escape. The seek is 1 to 4 s on Route 201.
4. **Every read the hunt needs hangs off the field system static the starter hunt already uses.** The wild Pokémon is in the battle's setup block, which is new. See "Memory".
5. **The ROM holds everything the milestone builder and the pathfinder need**: 559 map headers, 245 matrices, 578 land chunks, 512 event files and the two versions' encounter tables (both in each ROM). What was decoded matched the running game on Route 201 and in Sandgem Town. See "Game data".
6. **The `M` action's map check works on Diamond as it is**, with the top application static as the anchor and a wrapped offset. See "Walking between maps".

## Memory

All addresses are for Diamond revision 5. `FS = [0x021C5A08]` is the field system, as in `dppt-starter.md`. Offsets marked "source" were read from `pret/pokediamond` and then seen at that place in the running game; nothing here is taken from the source alone.

| What | Where | Values seen |
|---|---|---|
| Free to move | `[[FS] + 8] == 0`, `[FS + 0x64] == 1`, `[FS + 0x10] == 0` | As in the starter research; held through every cycle |
| Location (source: `FieldSystem.location`) | `L = [FS + 0x1C]`: i32 map, i32 warp, i32 x, i32 z, i32 facing | `(342, -1, 149, 844, 2)` on Route 201; `(420, 0, 8, 12)` just inside the Pokémon Center |
| The same location off the top application | `B = [0x02106FAC]`, `B + 0xE44C` | Read `(420, 0, 8, 6)` when `L` did |
| Position as 16.16, for `M` | `0x021CEF70` (x), `0x021CEF78` (z), static | `0x00958000` is tile 149; the low half is `0x8000` at rest |
| Player avatar (source: `FieldSystem.playerAvatar`) | `AV = [FS + 0x38]` | |
| Avatar state | i32 `AV + 0x18` | 0 on foot throughout |
| Running Shoes | `PSD = [AV + 0x34]`, u16 `PSD + 2` | 1. `PSD` was `[FS + 0x0C] + 0x14D8` |
| Player's map object | `MO = [AV + 0x2C]` | |
| Facing | i32 `MO + 0x28` | 0 up, 1 down, 2 left, 3 right, the same as HGSS |
| Tile | i32 `MO + 0x64` (x), `MO + 0x6C` (z) | Agreed with `L` at rest |
| Movement command | i32 `MO + 0xA4` | 0 to 3 standing, by facing; 12 to 15 a walking step; 40 to 43 a turn on the spot; 88 to 91 a running step |
| Field task function | `[[FS + 0x10] + 4]` | See the table below |
| Launched application | `APP = [[FS] + 4]`; overlay id `APP + 0x0C`, state `APP + 0x14`, arguments `APP + 0x18`, work `APP + 0x1C` | Overlay 11 is the battle |
| Battle context | `CTX = [[APP + 0x1C] + 0x30]`, valid while the state is 8 or 9; command `[CTX + 8]`, menu u8 `[CTX]` | Command 21 through the opening, 4 for a moment, then 5 with menu 1 |
| Battle result | u8 `[APP + 0x1C] + 0x241C` | 0 during the battle, 5 after Run worked |
| Battle setup (source: `BattleSetup`) | `SETUP = [APP + 0x18]`; u32 flags at `SETUP + 0` | Flags 0 on every logged wild battle |
| Wild party | `P = [SETUP + 8]`; u32 count at `P + 4`; the first Pokémon at `P + 8`, 236 bytes | Count 1; the block decoded with the party format to the species, level and moves on screen |

The heap moved between the boot and the soft reset: `FS` went from `0x0228FD0C` to `0x0228FC40`, the top application from `0x02260340` to `0x02260274`, the avatar and its map object by the same `0xCC`. Every chain above held after it.

Field task functions seen (code addresses, so they do not move):

| Function | When |
|---|---|
| `0x0204AEA9` | The first read after a step starts a wild encounter |
| `0x0204AF25` | The screen fading out, before a battle and before a warp |
| `0x0204653D` | From the battle's start until it closes |
| `0x02046A89`, `0x0204AF6D`, `0x0204AFB5` | After the battle, in that order, until the field is free |
| `0x0204C4A5`, `0x020490F1`, `0x0204C381`, `0x0204C1F5`, `0x0204C6D5` | A door warp: going in, the map change, coming out |

No function was matched to a name in the source.

## Walking

- A plain `M.<Dir>.<tile>.<address>` walks: 16 frames a tile, movement command 12 to 15.
- With B held it runs: 8 frames a tile, movement command 88 to 91. Measured over 3 tiles both ways.
- B has to be the sticky hold `H.B.1` joined with `:` to the first move, and nothing may release it in the same macro string. ApiHawk applies `H` and `R` when it parses the string, so `H.B.1:M…;R.B` releases B before the first frame and the player walks. The spike made that mistake once and saw it in the movement command (14, not 90).
- The macro ends when the tile is entered. Arrival is a free field with both low halves at `0x8000`, 1 to 3 reads later. This is the HGSS rule unchanged.
- A move against the current facing turns first (command 40 to 43 for a few frames) and then steps, inside the one `M`.

## Spin

- A 3-frame tap (`H.<Dir>.3;W.5`, the bot's `T.<Dir>;W.5`) turned the player on the spot all four ways without a step. The facing value changed by the first read after the macro, and the position did not move.
- Turning starts encounters: 7 Spin cycles took 3, 3, 17, 9, 6 and 11 turns (one count was not kept).
- Across those cycles no tap was read as not taken.
- After the escape the player stood on the same tile with the facing the last tap gave.

## The battle

From the step or turn that starts it, on one traced cycle:

| Time | What the reads showed |
|---|---|
| 0 s | Field task `0x0204AEA9`, field no longer free |
| 1.5 s | Field task `0x0204AF25` |
| 1.7 s | Field task `0x0204653D`; the wild Pokémon readable in the setup block |
| 1.9 s | Battle application up (overlay 11, state 0) |
| 2.6 s | State 9 |
| 2.8 s | Command 21 |
| 15.2 s | Command 4 |
| 15.5 s | Command 5, menu 1: the FIGHT, BAG, POKéMON, RUN menu |

- No press was sent between the encounter and the menu on any battle.
- The wait from the encounter to the menu was 15.0 to 15.7 s on every timed cycle.
- **The wild Pokémon can be read 1.7 s in, 13.8 s before the menu.** The species, level and personality value read there were the ones read at the menu. Whether the hunt reads early is the owner's call; for the starters he ruled it reads only once the Pokémon is on screen.

## Run

- The touch is `S.128.170.3`: the RUN button, bottom centre of the lower screen.
- When it lands the menu byte leaves 1 (12, then 13) within 0.4 s and the command goes back to 21. That byte is the check for the press.
- 3.7 s later the result byte reads 5; the battle application closes; three field tasks run; the field is free 5.5 to 5.6 s after the touch. No press is needed for "Got away safely!".
- The player is on the tile where the encounter started.

**The touch can be dropped.** Sent a set number of frames after the read that first showed the menu, 4 cycles each:

| Frames after the menu was first read | First touch taken |
|---|---|
| 0 | 3 of 4 |
| 3 | 3 of 4 |
| 6 | 3 of 4 |
| 10 | 4 of 4 |
| 15 | 4 of 4 |
| 20 | 4 of 4 |

The read that first shows the menu can itself be up to about 9 frames late; the single-frame sweep below puts the edge at 18 frames. A dropped touch left the menu byte at 1 and changed nothing, and the same touch a second later was taken, every time. An earlier, spoiled attempt at this sweep is noted under "Files".

## The single-frame sweep and a shiny opening

Run on 2026-12-28 at the owner's word ("if one touch checked then do a single frame sweep"), in a third granted run: Diamond, EmuHawk started with `--lua`, no ApiHawk, unthrottled, the clock fixed. `touch_sweep.lua` spun on (147, 844) until a battle, stepped to the first frame on which the command read 5 and the menu byte 1 (frame 0), saved a state there, and for every delay from 0 to 40 loaded it, waited that many frames, touched RUN at (128, 170) and watched 90 frames for the menu byte to leave 1.

| Battle | Encounter to frame 0 | Touch held 3 frames |
|---|---|---|
| 1 (9 turns) | 911 frames | Dropped at 0 to 17, taken at every delay from 18 to 40 |
| 2 (12 turns) | 935 | The same |
| 3 (15 turns) | 936 | The same |
| 4 (8 turns) | 911 | The same |

- **The menu takes a touch from 18 frames after the menu byte first reads 1**, on all four battles, and never earlier.
- At frame 0 the screen still shows "Go! PIPLUP!" (`shots/shiny_menu.png`): the byte turns before the menu is drawn.
- **Held 2 frames** the touch behaved as held 3. **Held 1 frame** it was taken only on every other frame from 19 (19, 21, 23 and so on), so a 1-frame touch is not safe.
- From a taken touch to the free field: 348 frames (5.8 s) on all four.
- The bot's first read of the menu can only be on or after frame 0, so a touch 18 frames or more after that read is always inside the window.

**The shiny.** Before battle 1 a state was saved; the battle gave personality value `65989001`. The state was loaded again, the secret ID in memory (`B + 0xD28A`) was changed from 16269 to 20493 so that this value is shiny for trainer ID 42388, and the same frames were replayed. The same 9 turns gave the same personality value. The opening took **1027 frames against 911: 116 frames (1.9 s) longer**, which is taken to be the sparkle. No press was needed, the menu read the same way, and Run worked. The Bidoof in the picture is a lighter gold than the brown one in `shots/03-stuck.png`. The trainer card, the save and the PC were not looked at with the changed ID, and nothing was saved.

## B through the opening and after Run

Run on 2026-12-29 on Diamond, from Lua, with no ApiHawk, unthrottled. The owner had asked for a faster cycle: "if i spam b until the menu i speed up the interaction until menu". For each of three encounters on Route 201 a state was saved when the battle started and one after a taken touch on RUN, and each was replayed with every pattern below.

| B | Encounter to menu, 3 battles | From 5 frames after the touch on RUN to the free field |
|---|---|---|
| Not pressed | 913, 936, 913 frames | 343, 343, 343 |
| 1 frame in 6 | 781, 936, 781 | 343, 343, 343 |
| **2 frames in 4** | 775, 796, 775 | 205, 205, 205 |
| Held | 913, 936, 913 | 343, 343, 343 |

- **B for 2 frames in 4 passed the text every time**: 138 to 140 frames sooner at the menu, 138 sooner in the field. A 1-frame press can be missed, as the 1-frame touch was, and B held does nothing.
- **B at the menu did nothing** for 90 frames with every pattern: the menu byte stayed 1.
- **The touch on RUN** was taken from frame 18 after every pattern, as without B.
- **Moving earlier gains nothing.** With the direction and B held from the touch on, the first step came on the same frame as with both held from the first free frame (10, 10 and 4 frames after it). Held 4 frames later, it came 4 frames later.
- 276 to 278 frames is 4.6 s of a cycle. That is from these replays, not from a hunt.

**The macro** is `H.B.3;W.1`, repeated. ApiHawk counts a hold down before it presses, so `H.B.3` is B down for 2 frames, and the frame that ends it and `W.1` are the 2 frames up. Read in `ApiHawk/CommandServer.cs`; the replays pressed from Lua.

Not measured: a shiny's opening, a failed escape, a fainted Pokémon, Pearl, and a player on the Bicycle.

## Cycles

| Hunt | Cycles | Seek | Encounter to menu | Touch to free | Whole cycle |
|---|---|---|---|---|---|
| Spin | 7 | 0.8 to 4.3 s | 15.0 to 15.7 s | 5.5 to 5.6 s | 22.9 to 26.9 s, mean about 24 s |
| Run, range 3 on row 844 (x 141 to 147) | 24 | 1.0 to 3.7 s | 15.2 to 15.7 s | 5.5 to 5.6 s | Mean 23.4 to 24.8 s over the six sets of 4 |

A cycle with a dropped first touch is 1 s longer, which is the spike's own wait before it looked again. At 8 emulators that is about 1,200 encounters an hour.

Every logged personality value was different. The shiny value was worked out against the trainer's IDs (42388, 16269); none was under 8.

## Walking between maps

- The spike planned a route with A* over the ROM's land data (blocked tiles and the event file's people as walls, grass dear) and walked it with one `M` for each straight run, B held: 33 tiles from (144, 844) to (177, 843) in 5.4 s once no battle interrupted.
- **Crossing from Route 201 into Sandgem Town changes the map id and nothing else.** The id at `L` went from 342 to 418 as the player crossed x = 160; the position kept counting in the same space. The whole overworld is one matrix.
- **A wild battle on the way** shows as the field task `0x0204AEA9`. The spike fled and planned again from where it stood, twice.
- **The door.** Walking up from (177, 843) onto the door tile (177, 842): field task `0x0204C4A5`, then the map id became 420 with the tile (8, 12) and warp index 0, the position statics read `0` and `0xFFFFF000` for half a second and then the indoor tile, and the field was free 3.3 s after the step. Indoors the coordinates start again from the building's own matrix (116).
- **Leaving.** Walking down onto the mat at (8, 12) warped back: map 418, tile (177, 842), and the game itself walked the player one tile down to (177, 843). Free 4.75 s after the first step.
- **The `M` map check.** `M.Down.20.<z>.<0x02106FAC>.<4294908852>.418` stopped the macro when the map id became 418. ApiHawk reads a u16 at `[anchor] - offset`; the map id sits above the anchor here, at `B + 0xE44C`, so the offset is sent as 2^32 − `0xE44C` and the subtraction wraps. It worked as built.
- Without the map check, the `M` that walked into the door kept holding Up indoors and walked the player 6 tiles to the counter.

## The two saves

Run on 2026-12-28 at the owner's word ("There is the regular save and the saving a lot of data save. Both need to work."), in a fourth granted run on Diamond, with ApiHawk and a Lua script that takes savestates on request. The save copy holds 15 Poké Balls, so a Starly was caught and then put in the PC.

`save.py` runs the order of the bot's existing save step (`DpptStarterHuntSteps.SaveAfterShinyAsync`): X, the cursor moved to SAVE one checked press at a time, the shipped `SaveGame` macro (`W.5;H.A.4;W.47;H.A.4;W.63;H.A.4`), then the wait for the free field, then the file's footers.

**The start menu in mid-game** has seven entries (`0,1,2,3,4,5,6`: POKéDEX first), SAVE (4) fifth. The cursor starts on 0 and is kept: after one save it opens on SAVE.

| Save | When | Runs | Macro sent to free field | The text | Footers (save counter, block counter) |
|---|---|---|---|---|---|
| Ordinary | The game as loaded; again after the Starly was caught into the party | 3 at normal speed | 10.5, 10.5 and 10.8 s (about 648 frames) | "Saving... Don't turn off the power." | General block only, to the other copy, block counter +1: (1, 7) → (1, 8) → (1, 9). The box block is not written |
| A lot of data | After the Starly was put in box 1 | 4 (1, then 3 from a savestate) | 18.8, 19.1, 19.1 and 19.1 s (about 1140 frames) | "Saving a lot of data... Don't turn off the power." | Both blocks, to the other copy, and the **save counter rises**: general (1, 9) → (2, 10), boxes (1, 1) → (2, 4) |

- **The same three A presses, at the same waits, work for both saves.** Seven of seven reached the free field with the footers risen.
- **Catching into the party gives the ordinary save.** The Pokédex grew by one and the save stayed ordinary.
- **Changing a box gives the big save**, which is what a catch with a full party does.
- **The big save holds one state for about 13.6 s.** It is about 492 frames longer than the ordinary save, whose "Saving..." text holds 323 frames (starter research); so the text holds about 815 frames. The spike's own snapshot (field task, start menu) did not change for 18.4 s. The existing save step waits with a stale time of 10 s (`SaveStale`), so **it would call the big save a failure** ("ran but the game stayed …; save it by hand") about 4 s before the game finishes it. The exact unchanged stretch of the bot's own snapshot was not measured.
- The proof the step uses, the (save, block) pair of the general block rising, holds for both: (1, 9) → (2, 10) compares higher.
- The owner's file before the spike shows the same pattern from his own play: the box block was written once, at the first save, and never again.
- Three earlier ordinary saves in this run were made while the emulator ran at about 147 frames a second (seen on a screenshot; the cause was not found, and it read 60 after a restart). They saved correctly and their times are not used.

**The catch**, as pressed: at the menu, touch BAG (40, 170); POKé BALLS (192, 50); the Poké Ball (64, 30); USE (100, 180). The Starly stayed in on the first throw. The Pokédex page needs A; the rest took B, which also answers no to the nickname. The party count went to 2 when the battle closed. None of these presses was gated or swept; the operator makes the catch.

## Warp landings

Run in the same granted run at the owner's word ("This should be spiked"). `warptest.py` took every warp this save can reach in Sandgem Town and read where the player stood once the field was free, against the destination warp's tile in the event data.

| Destination tile | Seen | Lands | Facing |
|---|---|---|---|
| Door (`0x69`), from a mat inside | 5 of 5: Mart, Pokémon Center, lab, two houses | One tile south of the door; the game walks the player there | Down |
| Mat (`0x65`), from a door outside | 5 of 5 | On the mat | Up |
| Escalator (`0x6A`), from the escalator on the other floor | 2 of 2: Pokémon Center 1F to 2F and back, both at (2, 10) | One tile east of it, at (3, 10) | Right |
| Stairs (`0x5E`, `0x5F`), from the stairs on the other floor | 2 of 2: the assistant's house, 1F (9, 3) and 2F (6, 3) | On the stair tile | Away from the way the stairs are entered |

How each is entered:

- **A door:** walk up into it. The warp starts on entering the tile.
- **A mat:** stand on it and press Down. Walking onto it does nothing.
- **An escalator or stairs:** walk onto the tile from the side it faces and keep the direction held. A 24-frame hold from the next tile did not warp on the stairs; a 60-frame hold did. An `M` that ends on the stair tile would stop there, so these need the map check and a destination past the tile, or a second press on the tile. Standing on the stair tile, 12 frames of the direction warped.
- With the map check, the macro ends on the warp and the game finishes the landing by itself.

**A person the data marks with a flag was really there.** The Pokémon Center's right-hand escalator (14, 10) could not be reached: the person at (13, 10), event flag 605, stands in front of it (`shots/30-pc-b1f.png`). So a flag on a person does not mean the person is absent. The other way round was also seen: Sandgem's event file has a person on the lab's door tile (168, 842), event flag 437, and the door was walked through, so that person was absent.

**Walking ranges are in the event data.** A person's record carries an x and a y range (the eleventh and twelfth u16): Sandgem has (171, 854) with range 2 by 0 and (187, 855) with 1 by 1; standing people have 0 by 0. The ranges were read from the file and not checked against where the people walk.

Not seen in this run: the east-side escalator's landing, cave mouths and other outdoor warps that are not doors (`0x62` to `0x64`, `0x6C` to `0x6F`), gatehouses, warp panels (`0x67`), lifts. Most were seen later: "The other warp kinds", below.

## The other warp kinds

Run on 2026-12-28 after the owner ruled that the kinds not seen above go into the graph (#1443), in a run granted by the Emulator gate: Diamond, one EmuHawk beside another session's, ports 20620 and 20621, the same ROM and a copy of the same save, about 20 minutes.

**How the places were reached.** The player walked from Route 201 to the Sandgem Pokémon Center's door, and that door's entry in the game's own event list (`[FS + 0x14]`, a copy of the map's event file from `+0x20`) was pointed at another warp before he went in. The game then made the warp itself. Each set began with a soft reset to the real save. A first try with the position edited in the save gave a black Route 201 with every person there twice; nothing from it is used here.

| Destination tile | Taken from | Seen | Lands | Facing |
|---|---|---|---|---|
| `0x6C` | `0x6D`, `0x63` | 3 | On the tile | The way he was going |
| `0x6D` | `0x6C`, `0x62` | 3 | On the tile | The same |
| `0x62` | `0x6D` | 1 | On the tile | The same |
| `0x63` | `0x6C` | 1 | On the tile | The same |
| `0x6F` | `0x6E` | 3 | On the tile | Up |
| `0x6E` | `0x6F`, and a mat (`0x65`) | 5 | **One tile south of it**: the game walks him there. Also with Down released after 12 frames, so it is the game's own step (2 of the 5) | Down |
| `0x5E`, `0x5F` in a cave | Each other | 2 | On the stair tile, as in the house | The way he was going |
| `0x6B`, the department store's escalators | `0x6B` | 4 | One tile past it, on the side he was moving to: west of it going left, east of it going right | The way he was going |
| `0x67`, a warp panel | `0x67` | 1 | On the panel | Down |

Places: Oreburgh City and Oreburgh Gate, Route 203, Oreburgh Mine, Hearthome City with the gatehouses to Routes 208 and 212 and the Foreign Building, Ravaged Path and Route 204, the Veilstone department store, the Galactic headquarters. The gatehouse to Route 209 and Amity Square were not visited.

How each is entered, with B held:

- **`0x6E`, `0x67` and `0x6B`:** walk onto the tile. The warp starts by itself (`0x6E` going up, 3 of 3).
- **`0x6C`, `0x6D`, `0x6F`, `0x62`, `0x63` and the stairs `0x5E`, `0x5F`:** walking onto the tile does nothing. From the tile, its direction held warps: right for `0x6C`, `0x62` and `0x5E`; left for `0x6D`, `0x63` and `0x5F`; down for `0x6F`. One `M` aimed one tile past, with the map check and B held, did it every time (13 of 13). From a standstill on `0x6F`, 12 frames of Down did it too.
- The map check cannot be used on a warp to the map the player is already on: it fires at once. The warp panel (map 305 to itself) was taken without it.
- From the step to the free field: 1.8 to 3.6 s.

**A scene can take the player.** In Oreburgh City a man starts a scene near (266, 748) and walks the player to the Gym (`shots/09.png`). While it ran, a soft reset did nothing.

Not seen: `0x60` (Pal Park) and warps to plain ground (`0x00`): the League's rooms, unused houses, upper floors of houses, Pal Park. None leads to a map with land encounters. Lifts have no destination in the data.

With the kinds seen now, 132 of the 154 maps with wild encounters can be entered from the overworld, against 54 before. This counts warps alone; HMs, blocked ground and story roads are ignored.

## A forced shiny, the catch and both saves, for the QA scenarios

Run on 2026-12-28 for #1456, in a run granted by the Emulator gate: Diamond, one EmuHawk, ports 20620 and 20621, a copy of the ROM and of `dppt/d-route201.SaveRAM`, about 16 minutes. Savestates were taken and loaded by a Lua script; loading one gives the frames before it back, so every sweep below started from the same frame.

**The save boots** at (342, 147, 844) in the grass, with a level 6 Piplup, a level 2 Starly and 14 Poké Balls.

**The bot's Run macro holds B.** With the exact string (`M.Right.148.…:H.B.1;M.Left.146.…`, repeated) the movement command was 90 or 91 on every read, never 12 to 15.

**The shiny.** Six halfwords in overlay 6 send an ordinary grass encounter to the game's own shiny generator:

| Address | Original | Patched |
|---|---|---|
| `0x0223CBB2` | `9600` | `9500` |
| `0x0223CBB4` | `9001` | `9601` |
| `0x0223CBC2` | `1C2B` | `682B` |
| `0x0223CBC4` | `0400` | `9E0C` |
| `0x0223CBC6` | `0C00` | `9602` |
| `0x0223CBCA` | `FECE` | `FE44` |

- They were written each frame, each only where its original was read, as a BizHawk cheat with `Equal` does. The `.cht` file and the hotkey were not used in this run; on 2026-12-29 they gave a shiny in four QA scenarios of four (#1509).
- Six encounters with it on: six shinies for trainer 42388 / 16269 (shiny values 5, 2, 2, 7, 7 and 5; two of them were the same encounter from the same savestate), Starly or Bidoof at level 2 or 3, setup flags 0, one wild Pokémon, the menu reached with no press. One was checked for its checksum: good.
- In a battle the six addresses hold the battle's code (`F854 6128 1C38 1C31 F000 60A8`), the same with it on as with it off. Turned off during the battle, they read their originals on the next free field.
- Encounter to menu: 17.4 to 17.8 s for the shinies, 15.8 s for a plain one.

**A full party by RAM writes.** Slot 1's 236 bytes into slots 3 to 6, then the count at `B + 0xD2A8` to 6. All six slots read good.
- **With six in the party the game unpacks one slot in place, over and over, on a free field:** half of 40 reads of slot 3 failed their checksum, and the slot was whole again on the next. Read again until the checksum passes, as the bot does; never write a slot back from a failed read. The spike did that once and broke the slot for good.
- Write the slots first and the count last.

**The Master Ball.** Item 4 to 1 at `B + 0xDEF4`, on the field: the battle's bag then shows "Master Ball x14" first. Written after the battle had begun it changed nothing, and an ordinary Poké Ball was thrown (the Bidoof broke free).

**The bag**, with `BS = [APP + 0x1C]` and `BAG = [BS + 0x19C]`: u8 `BAG + 0x114A` is the state, u8 `BAG + 0x114C` the page. `BAG` is a pointer to other data before the bag opens, so the menu byte leaving 1 is read with them.

| Touch | Confirmed by | Taken from |
|---|---|---|
| BAG `S.40.170.3` | menu byte 1 → 7, state 1, page 0 | the first menu read of this sweep was late; the 20 frames of the Run touch hold |
| POKé BALLS `S.192.50.3` | state 2, page 1 | frame 0 after page 0 read, at every delay tried (0, 4, 8, 12, 16, 20, 30) |
| The ball `S.64.30.3` | state 3, page 2 | the same |
| USE `S.100.180.3` | the catch's state 1 | 20 frames after page 2, taken 4 times of 4 |

**The catch**, with `T = [CTX + 0x178]` and the state i32 `T + 0x28`:

| State | What | The press |
|---|---|---|
| 1 to 12 | the ball, about 17 s | none |
| 13 | the Pokédex page, only for a species not yet owned | A: not taken at 0 to 45 frames after the state first reads, taken at 60 and 90 |
| 19 | "Give a nickname to the caught …?", Yes and No on the lower screen | one touch on No, `S.128.155.3`: not taken at 20 frames, taken from 30 on |
| 24 | the message that it went to the PC, with a full party | none |
| 32 | done; then the result byte reads 4, and the field is free about 2.5 s later | none |

- One B did not answer the nickname question; two did. The touch needs one.
- A press that was dropped left the state as it was, so sending it again is safe.
- With room, the Pokémon was in party slot 3, shiny and whole. With six it was in box 1, slot 1.

**The saves**, by the bot's order:

| After | Text | Macro sent to free field | Longest unchanged reading | Counters |
|---|---|---|---|---|
| A catch into the party | ordinary | 10.7 s | 10.2 s | general (1, 9) → (1, 10), boxes not written |
| A catch with a full party | "Saving a lot of data..." | 19.0 s | 18.5 s | general (1, 9) → (2, 10), boxes (1, 1) → (2, 2), the shiny in the written box |

The unchanged reading counts from the macro's start, about 2.3 s before the wait begins. So the bot's own wait sees about 16 s of the big save unchanged: over the 10 s of the starter hunt, well under the 30 s.

Not run: Pearl on this save, a second Pokémon in the box.

## The clock and the Repel counter

Run on 2026-12-29 for the live encounter rates (#1487), in a run granted by the Emulator gate: Diamond, one EmuHawk, the clock fixed at 2026-12-28 12:00, the same save, about 5 minutes.

| What | Where | Seen |
|---|---|---|
| The clock (`sGFRTCWork`, `gf_rtc.c`) | static `0x021C4808`; the date at `+0x10` as four i32: year from 2000, month, day, weekday (0 Sunday); the time at `+0x20` as three i32: hour, minute, second | (26, 12, 28, 1) and (12, 0, 24), the second counting up. 2026-12-28 is a Monday. So weekday `0x021C4824`, hour `0x021C4828`. A second copy 0x1C further on is the game's own buffer |
| Repel steps left | u8 `B + 0x145F4` (the general block's file offset `0x73E0`; save section `0x19`, `+0x110`) | Using a Repel from the bag changed this byte from 0 to 100, and nothing else in the general block but the play time's seconds |

- **A Repel counts steps, not turns.** 25 s of the bot's Spin, about 190 turns on (147, 844), left it at 200. Standing still left it too. Running took it down one a tile.
- **A tap towards the way the player already faces is a step.** A Spin that began with it stepped to and fro and used the Repel up. The bot's rotation begins with the direction after the one faced, so it does not.
- **The Repel blocks:** with a level 6 Piplup leading and wild Pokémon of level 2 and 3, 25 s of Spin gave no battle; the same Spin without it gave one after 1.7 s. 11 s of running under it gave none either.
- When it ran out during the run, the field was no longer free. The message was not looked at: the owner uses the Repel trick with Spin, where it does not run out ("you probably wont need to exit the text", 2026-12-29).

Not run: these two reads on Pearl, a second boot, a lead whose level lets part of the wild Pokémon through, Keen Eye or Intimidate.

## The journal on Continue

Run on 2026-12-30, after five QA scenarios stopped at "Launch Bot + Continue". One EmuHawk at a time at normal speed, clock fixed, QA's `d-route201` save (last journal entry 2026-12-28) on copies of Diamond and Pearl.

| Game | Clock | After `ContinueGame` |
|---|---|---|
| Diamond | 2026-12-28 23:30 | No journal, the free field within 0.1 s of the macro's end |
| Diamond | 2026-12-29 23:00 | The same |
| Diamond | 2026-12-30 12:00 | The journal, three runs of three with a START after it, held 1 or 4 frames |
| Pearl | 2026-12-30 12:00 | The journal, one run |

- With the journal open, the app at `[slots + 4]` had overlay 67 (`+0x0C`) and state 1 (`+0x14`). It read so when the macro ended and stayed so for 15 s with nothing pressed: the launch never gets past it by itself. A screenshot shows the page "Dec. 28 Monday".
- One START closed it, on all four presses: state 1 to 4 on the first read after the press (0.1 to 0.2 s), the app gone after 0.3 to 0.4 s, the free field after 1.8 to 1.9 s, on the save's own tile. No press was dropped.
- Read from the Platinum decompilation, not Diamond's: `Journal_CheckOpenOnContinue` opens it when the player has the journal and its newest entry is two or more days from the clock's date, or from another year. State 1 takes input; START closes from any page, A turns the page, B turns back and closes only from the first.
- **Platinum was not seen in this spike.** It was the same day, in the bot's QA run: the journal opened at seven launches of a save from two days before, and one START closed it each time. In the spike, QA's `pt-boxes` save has no journal and reached the free field. With the journal's flag set in RAM the game reset itself, with and without a dated entry written beside it; the cause was not found, and that is not a state a real save has.

The rig is `ShinyBotHunter.Qa/dashboard/qa-runs/20261230-journal-spike/` (not committed): `probe.py` sends the macro, logs each change of the app and presses START once; `ptflag.py` is the Platinum attempt.

## Game data

All of this was decoded from the ROM copy by the spike's scripts. The header table itself was taken from the decompilation's `map_header.c`, since it lives in the game's code and not in a file.

| Data | File in the ROM | Decoded |
|---|---|---|
| Map headers | (code; `arm9/src/map_header.c` in the decompilation) | 559 maps; each names its matrix, event file, and one encounter file for Diamond and one for Pearl |
| Matrices | `fielddata/mapmatrix/map_matrix.narc` | 245. Matrix 0 is the overworld, 30 by 30 chunks, with a map id for each chunk |
| Land | `fielddata/land_data/land_data_release.narc` | 578 chunks of 32 by 32 tiles, u16 each: the low byte is the behaviour, bit 15 is blocked |
| Events | `fielddata/eventdata/zone_event_release.narc` | 512 files: background events, people (32 bytes each), warps (x, z, destination map, destination warp), coordinate events |
| Encounters | `fielddata/encountdata/d_enc_data.narc`, `p_enc_data.narc` | 183 files of 424 bytes in each; both are in the Diamond ROM |

Checked against the running game:

- Route 201's land around (150, 844): grass on columns 140 to 148, open ground from 149, the ledge on row 848, trees where the screen shows trees.
- Route 201's people: the sign at (151, 843) and the man at (153, 847) are in its event file.
- Sandgem Town's warps: the Pokémon Center door at (177, 842) leads to map 420, as walked.
- Route 201's encounter file (140): Starly and Bidoof at levels 2 and 3 in all 12 land slots, which is all the battles gave.

**Tile behaviours.** 84 values occur. The names below are from the Platinum decompilation's list; only grass (`0x02`), open ground (`0x00`), the door (`0x69`) and the south ledge (`0x3B`, seen blocked) were stood on or beside.

- Encounters: `0x02` tall grass, `0x03` very tall grass, `0x08` cave floor, `0x0B` Old Chateau floor, `0x10` river, `0x15` sea, `0x72` bridge over a cave, `0x7B` bike bridge, `0xA6` and `0xA7` mud with grass.
- Ledges `0x38`, `0x39`, `0x3B`; warps `0x5E` to `0x6F`; water `0x10`, `0x13`, `0x15`; ice `0x20`; Rock Climb `0x4B`, `0x4C`; snow `0xA1` to `0xA3`, `0xA8`; mud `0xA4`, `0xA5`.
- The values the HGSS map generator treats as grass, ledges, water and door warps are the same numbers here. Snow, mud, the bike bridges and the Old Chateau floor have no HGSS counterpart.

**Encounter files.** One file holds, in order: the land rate; 12 land slots (level, species); 2 swarm species; 2 day and 2 night species; 4 Poké Radar species; 6 values not worked out (non-zero in 86 files); 2 species each for a Ruby, Sapphire, Emerald, FireRed and LeafGreen cartridge in the GBA slot; then rate and 5 slots (highest level, lowest level, species) for surfing, an unused set, Old Rod, Good Rod and Super Rod. The file's length came out exact with that layout.

- 154 maps have an encounter file: 142 with land slots, 53 with surfing, 53 with rods. They fall in 63 named areas.
- Diamond and Pearl differ in 24 files.
- Species counts in Diamond: 87 in the land slots, 43 in day and night, 45 in water, 60 in swarms, 76 on the Poké Radar, 81 in the GBA slots.
- **129 species in Diamond and 130 in Pearl can be met by land, time of day and water alone.** 95 more are only in swarms, on the Poké Radar or behind a GBA cartridge.
- By land, time and water, Diamond has 9 species Pearl lacks (national numbers 86, 87, 122, 123, 198, 266, 434, 435, 439) and Pearl 10 that Diamond lacks (127, 185, 200, 268, 269, 363, 364, 431, 432, 438). Counting the Poké Radar adds 246, 262, 304 and 352 to Diamond and 79, 229, 234 and 371 to Pearl.

Not decoded: honey trees, the Great Marsh's daily species, the Trophy Garden's daily species, and the feebas tiles, which are not in these files.

## What the bot has and lacks for Diamond and Pearl

Read from the code on `93f155a7`; a survey agent's findings, the profile and the presets checked by hand.

- `GameFlavor.DP` exists. Its profile (`Games/Dppt/DpptProfile.cs`) turns on boxes and the starter hunt only.
- `DpptPointerService` has the party, boxes, field system, map and tile, and the two position statics. Its battle and wild Pokémon addresses throw "not mapped".
- `DpptStateReader` already reads the free field, the field task, the battle starting and the battle menu.
- `GoalPresets` already takes Diamond and Pearl for `LivingDex`, `FemaleForms` and `VersionExclusives`. `VersionExclusives` compares the two versions' milestone slots, and today both versions load only the three starters, so it would be empty.
- `Data/DP/` holds only `static-encounters.json`. There are no DP maps, map names, graph or wild milestones, and no DP map or milestone generator.
- `SlotCondition` has morning, day and night. It has no swarm, Poké Radar or GBA-slot value.
- `RunEncounterEvent` looks up a `RunHold` macro by flavor, so a DP `run_hold.yaml` gives the Run hunt its B. The HGSS navigator's `MacroWriter` has no hold; the RS route search joins `RunHold` to every segment.
- Flee on HGSS is one of the four declared "repeat until" sites. The DP touch has a byte that proves a drop, so it does not need to be a fifth. (2026-12-29: two B sites in the Diamond and Pearl battle joined the list, the fifth and sixth, by the owner's ruling. The touch is still not on it.)

## Decided by the owner

2026-12-28, on the first three questions of `docs/specs/dp-wild-hunt.md`:

- **When the wild Pokémon is read.** "at the menu".
- **The Run touch.** One checked touch, with a single-frame sweep, which is above.
- **Saves.** "Saves should be tested deeper. There is the regular save and the saving a lot of data save. Both need to work." Tested above.
- **Warp landings.** "This should be spiked". Spiked above.
- **Pathfinding.** Planning time "can be tested after pathfinding is done in unit tests. Pathfinding should cover the autogen weights of warps like in HGSS".
- **What this save cannot show.** "wait for a later save. make a list of saves you need to test as followups." The list is outside the repo, at `D:\Code\_spike_notes\dp-wild-followup-saves.md`, at his word.
- **The modes.** LivingDex (male sprites) is today's Living Dex; LivingDex (female sprites) is a full living dex again with the female look where there is one; Version Exclusive is today's. "yes".
- **Gender rows.** "ruling stays. we still add +female button but it needs to be supported." No preset adds a gender requirement; the `+ ♀` button has to work on Diamond and Pearl.
- **Which encounters.** "for now we can match like HGSS. have land, cave, surf, the rods prebaked." Swarms, the Poké Radar and the GBA slot he takes to be post-game. Swarm is undecided: "swarm maybe we need now. and its dynamically allocated later. im not sure."

**What gates the special slots** (read from the Platinum decompilation's `wild_encounters.c`, not from Diamond's and not seen on the game): a swarm replaces land slots 0 and 1, only while a "swarm enabled" flag is set and only on the one map that is the day's swarm; the GBA slot replaces slots 8 and 9 only with the National Dex; the Trophy Garden replaces slots 6 and 7. The Poké Radar has its own four species. That the swarm flag and the Radar come with the National Dex is recalled, not read.

## Files

"B through the opening and after Run" is from `speed.lua` and `speed.log` in `ShinyBotHunter.Qa/dashboard/qa-runs/20261229-dp-speed-spike/` (not committed). The rest is in `ShinyBotHunter.Qa/dashboard/qa-runs/20261228-dp-wild-spike/` (not committed):

| File | What it did |
|---|---|
| `D-Wild.nds`, `saves/owner-diamond.SaveRAM`, `saveram/` | The ROM copy, the copy of the owner's save, and the Save RAM the run used |
| `mkconfig.py`, `config.ini` | The config copy: Save RAM here, fixed clock |
| `launch-beside.ps1`, `close.ps1`, `shot.ps1`, `shot.sh` | Start on ports 20600 and 20601, close by the window, screenshot |
| `dp.py` | The ApiHawk probe (read, macro, clear) |
| `sav.py` | Reads a D/P save file and decodes a 236-byte Pokémon |
| `st.py`, `bt.py` | The field and battle reads in "Memory" |
| `mv.py` | Sends one macro and samples the avatar while it runs (walk, run, taps) |
| `hunt.py`, `flee.py` | The first battle and the first escape, traced |
| `cycle.py`, `sweep.py`, `sweep-touch.log` | Whole Spin and Run cycles; the touch sweep and its log |
| `rom.py`, `land.py`, `hdr.py`, `enc.py` | The ROM's file system, land data, headers and events, encounter files |
| `nav.py`, `walkto.py` | The A* walk, and the walk that flees and plans again |
| `touch_sweep.lua`, `touch_sweep.log`, `launch-lua.ps1` | The single-frame sweep, its log, and its launcher |
| `stateserver.lua`, `state.py`, `launch-both.ps1`, `states/` | Savestates on request beside ApiHawk |
| `sv.py`, `save.py` | The start menu and footer reads; the bot's save order with its log |
| `warptest.py`, `warps.log` | The warp landings and their log |
| `saves/after-save-tests.SaveRAM` | The save copy after the catch and the ordinary saves: (147, 844) on Route 201's grass, Piplup and the Starly in the party, 14 Poké Balls, general block (1, 9), no big save. The deposit and the big saves were made from savestates and are not in it (read from the file on 2026-12-28; the row said otherwise before) |
| `P-Wild.nds`, `pearl.log` | The Pearl ROM copy and the log of its run |
| `shots/` | Five screenshots |

The first two attempts at the touch sweep are not in the results. In the first, the script waited on a macro that a battle had stopped and never sent a touch. In the second, the first attempt's shell was still alive and both drove the emulator at once. Both were stopped, their log was deleted, and the sweep in this doc is the third, run alone.
