# Research: the shiny starter hunt in Diamond, Pearl and Platinum (spike)

Date: 2026-12-07. Spike on the QA install's EmuHawk (`C:\BizHawk-2.11`, sound off) with its own config copy, its own Save RAM folder and its own ports (20600 to 20603), on copies of the owner's ROMs:

| Game | Header | Revision byte (`0x1E`) | sha1 |
|---|---|---|---|
| Diamond | `ADAE` | 5 | `a46233d8…` |
| Pearl | `APAE` | 5 | `99083bf1…` |
| Platinum | `CPUE` | 1 | `0862ec35…` |

No backend and no dashboard were started. Nothing here is built into the bot. The orchestrator session was asked first and reported no conflict.

What was run: Diamond from a new game to the battle menu twice, a Diamond save, and three timed reset cycles; Platinum from a new game to the battle menu once, a Platinum save, and three timed reset cycles; on Pearl, only the intro and the name screen, as a replay test of a generated macro.

## What was found

1. **A trainer name chosen at run time works.** On all three games the name screen is a 13 by 6 grid moved with the D-pad. A driver typed `Spike` on Diamond (twice) and Platinum (twice) with every press confirmed in memory, and the game accepted it ("Your name is Spike?"). A macro generated from the name alone, with no memory reads, typed `Pearl7` on Pearl in one string from boot. See "The name screen".
2. **Diamond and Pearl need one set of macros, Platinum another.** Up to Route 201 the three games are the same: same text boxes, same name screen, same maps and tiles. After that they differ in where the starter is given, where the last save can be made, and which battle follows. Every address differs between Diamond and Platinum. See "Where the games differ".
3. **A Diamond reset takes about 100 s, a Platinum reset about 64 s**, from the soft reset to the starter standing in its first battle, at normal speed with text speed set to fast in the save. The starter is in memory earlier (26 s on Platinum), but the owner decided the hunt reads it only once it is on screen in the battle. See "Reset cycles" and "Decided by the owner".
4. **Every reset gave a different personality value**: 5 of 5 on Diamond, 4 of 4 on Platinum. Each new save got a different trainer ID.
5. **A macro that advances text with A is not safe.** Twice a counted run of A presses arrived while the info menu was up, picked CONTROL INFO and went into the tutorial. Advancing text with B fixed it: B does nothing on the menus in the intro. See "The intro".
6. **Addresses on the heap move between boots.** The name screen, the briefcase cursor and the battle state moved by `0x18` between two boots of Diamond, and again after a boot that continued a save. Static pointers were found for the name screen and the save data. The briefcase cursor and the battle menu have none yet. See "Memory".

## Where the games differ

| | Diamond (Pearl not run past the name) | Platinum |
|---|---|---|
| Rival's visit to the bedroom | Before the player has control | When the player first moves |
| Twinleaf Town, the rival's house, Route 201 | Same maps (411 to 415, 342) and the same tiles in both | |
| What starts the starter scene | Walking onto Verity Lakefront (334) tile (81, 844) | Walking onto Route 201 (342) tile (113, 857) |
| Where the starter is chosen | Lake Verity (311), after Rowan's scene; the game walks the player to the briefcase | Route 201, after Rowan's scene; the player is given control beside the briefcase and opens it with A |
| Last tile where the game can be saved | (334, 81, 845), before the scene | (342, 113, 854), after the scene, facing the briefcase |
| Replayed on every reset | The whole lake scene, 46 s | Nothing before the briefcase |
| Text boxes in the briefcase before the choice | About six | One |
| The choice | Left Turtwig, middle Chimchar, right Piplup; cursor starts left; then YES (the default) | Same |
| Starter in the party | Within 1 s of YES | 0.6 s after YES |
| First battle | Wild Starly, at once | The rival, after about 25 s of dialogue |
| First battle's menu | FIGHT only | FIGHT only |

Battle Scene was left ON. Whether a shiny shows its sparkle was not seen, since no shiny came up.

## The intro

The same on Diamond and Platinum, box for box:

1. Title: A, Start, A. With no Save RAM file the game goes straight to Rowan.
2. Six text boxes, then a menu: CONTROL INFO, ADVENTURE INFO, NO INFO NEEDED. The cursor starts on CONTROL INFO.
3. Down, Down, A.
4. Four boxes, then "Touch the button on the middle of the Poké Ball". Only a touch works (128, 98 on the lower screen). A answers "No, no! Not that button!".
5. About twelve boxes, then boy or girl. A takes boy.
6. "All right, so you're a boy?", A, YES.
7. "Tell me, what is your name?", then the name screen.
8. After the name: "Your name is …?", YES, about four boxes, "What might his name be?", a list (New name!, Barry, Damion, Tyson, Markus). Down, A takes Barry.
9. About 150 presses of text and the TV programme, then the bedroom.

A leftover Save RAM file changes step 1, even an empty one that EmuHawk writes when it closes. The bot's `WipeSaveSlot` already covers that.

Counting A presses failed twice at step 2 (Diamond run 2, Platinum run 2): the menu came up one press early and the next A picked CONTROL INFO. Text printing ignores a press that arrives while a box is still printing, so the count depends on the frame the first press lands on. The version that worked presses B for text and A only where something is picked. It ran clean from boot on Platinum (to Route 201, 155 s unthrottled) and twice on Pearl (to the name screen).

## The name screen

- A 13 by 6 grid. Row 0 is the buttons (UPPER, lower, Others, BACK, OK). Rows 1 to 3 are A to J, K to T, U to Z. Row 4 is empty. Row 5 is 0 to 9. The cursor starts on A, at (0, 1).
- The D-pad wraps in both directions. Wrapping through row 0 changes the column, because the button row has its own columns.
- Select changes the page: UPPER, lower, Others. Start moves the cursor to OK. B deletes a letter.
- The screen draws on the upper display. It takes no touch input.

Memory, relative to one static pointer (`P`):

| What | Where | Notes |
|---|---|---|
| `P` | Diamond and Pearl `0x021C5C54`, Platinum `0x021C0A30` | Held on two boots of Diamond, two of Platinum, two of Pearl |
| Cursor column, row | `P + 0x1C`, `P + 0x20` (u32 each) | |
| The page's keys | `P + 0x54`, 5 rows of 13 u16 | The character code under each key; changes with the page |
| The typed name | `P + 0xD8`, u16 each | A is `0x012B`, a is `0x0145`, 0 is `0x0121` |
| The name's length | `P + 0x158` (u16) | |

Two ways to type a name were tried:

- **Confirmed in memory** (`name.py`). For each letter: read the keys, press Select until the letter is on the page, move one step at a time until the cursor bytes say so, press A until the length goes up by one and the buffer holds the letter. `Spike` took 31 presses and 4.4 s unthrottled. A press sent in the first frames after an A or a Select was dropped five times across four runs; the bytes showed it and the press was sent again.
- **Generated macro** (`gen.py`). From the fixed layout, with no memory read. The first try on Pearl typed `PEBSM` for `Pearl7`: the Select was dropped, one Left after an A was dropped, and a wrap through row 0 moved the column. With 30 frames after an A, 45 after a Select held 6 frames, and no wrap through row 0, the second try typed `Pearl7` exactly.

## Diamond: the walk and the save

All moves used the existing `M` macro action on Diamond's 16.16 position (see Memory).

1. Bedroom (415): from (4, 6) down to row 8, right to column 8, up to row 4, right onto the stairs.
2. Downstairs (414): Mom talks. Down to row 9, left to column 6, down to the door. Mom talks again at (6, 10). Down and out.
3. Twinleaf Town (411), from (116, 886): down to row 888, left to column 113, up to row 877, left to column 105, up. The rival runs out of his door and bumps into the player.
4. Rival's house (412): from the door (6, 10) up to row 7, left to 3, up to 5, left to 1, up to 4, right to 2, up to 3, right onto the stairs. His room (413): he talks and leaves. Back the same way.
5. From (105, 876): down to 877, right to 113, up. Route 201 (342) starts at row 866. At (113, 857) the rival talks.
6. Up to row 855, left to column 82 (Verity Lakefront, 334), up to 846, left to 81, up to 845. Stop.
7. X opens the menu: BAG, the trainer's name, SAVE, OPTIONS, EXIT. OPTIONS, Right on TEXT SPEED (FAST), Up to CONFIRM, A. SAVE, YES. The first save takes about 15 s.

One more step up starts the scene: "To the lake!", the game walks into Lake Verity, Rowan's scene, and the game walks the player to the briefcase at (311, 48, 44).

## Platinum: the walk and the save

Steps 1 to 5 are Diamond's, with two changes: the rival comes into the bedroom when the player first moves, and a man stops the player at the north exit until the rival's house has been visited.

6. On Route 201, OPTIONS as above. The bottom entry is CLOSE, and it asks "Switch to the selected settings?".
7. Up to row 857. The rival talks, the game walks both to the grass, and Rowan's scene runs. With fast text and A pressed throughout it took 30 s unthrottled.
8. The scene ends with the briefcase on the ground and the player free at (114, 854). One step left to (113, 854) faces it.
9. X, SAVE, YES. The first save takes over 15 s; the spike pressed A too early and opened the briefcase, after the save had finished.

## Reset cycles

Normal speed, three cycles each, driven from memory. Soft reset is L + R + Start + Select held 12 frames.

**Diamond** (Chimchar each time):

| Part | Time |
|---|---|
| Soft reset to standing on the save tile (A pressed every 24 frames) | 14.4 s (7.0 s from a cold boot) |
| One step up to the briefcase tile (the lake scene) | 46.0, 47.4, 46.0 s |
| Briefcase to the starter in the party | 26.8 to 29.8 s; about 20 s of that is the spike finding the cursor by reading 256 KB twice per try |
| Starter in the party to the battle menu | 12.0 s each |
| Whole cycle as measured | 94.8 (cold boot), 100.6, 102.1 s |

Personality values: `78764ECC`, `4575F6E1`, `99301055`; earlier runs gave `EF1F7D74` and `53D73389`. With a real cursor address the briefcase part should be about 8 s, so about 80 s a cycle.

**Platinum** (Turtwig each time, no cursor move):

| Part | Time |
|---|---|
| Soft reset to standing beside the briefcase | 14.9 s (10.4 s from a cold boot) |
| A on the briefcase to the starter in the party | 11.0 s each (16 presses 34 frames apart, after a 1 s pause) |
| Starter in the party to "Go! TURTWIG!" | about 35 s (from screenshots 4 s apart); the menu about 4 s later |
| Whole cycle | about 64 s to the battle menu; 26 s to the read |

Personality values: `43B939E4`, `2686C121`, `FC862F21`; the first run gave `F682D8F8`.

At 8 DS emulators (the `MaxEmulators.DS` setting) that is about 290 resets an hour on Diamond as measured, and about 450 on Platinum to the battle. Reading the starter when it is given would make Platinum about 1,100 an hour; that was turned down (see "Decided by the owner").

## Frame sweep of the reset cycle

Done on 2026-12-07 after the cycles above, to find how early each press can be. A Lua script in BizHawk's Lua console steps the game a frame at a time from the soft reset. On every frame it saves a state, runs 20 frames with the press and 20 without, and counts the 4 KB blocks of main RAM that differ. A press the game takes changes 8 to 51 blocks; one it ignores changes 0 to 2. The earliest taken press is kept and the walk goes on from there. The clock was fixed (`UseRealTime` off) so the two runs can be compared. Frame 0 is the first frame of the 12-frame reset hold; A is held 4 frames. 60 frames is one second.

**Platinum, Turtwig:**

| Frame | Press | What it does |
|---|---|---|
| 571 | A | Skips the copyright screen |
| 657 | A | Title screen |
| 818 | A | CONTINUE |
| 961 | | Standing beside the briefcase (read from memory) |
| 974 | A | Opens the briefcase |
| 1284 | A | Ends "Look! These are Poké Balls!" |
| 1332 | A | Picks the ball (Right goes here for the other two) |
| 1351 | A | Confirms |
| 1465 | | Starter in the party |
| 1538 to 2922 | 18 A presses | The rival's talk; the "are you up for a battle" question is one of them |
| 3237, 3335 | A, A | "You are challenged by", "sent out" |
| 3708 or earlier | | Battle menu up, starter out |

The floor is 3,708 frames, about 62 s. The mash measured about 64 s, so there are about 2 s to gain on Platinum. The rest is the game: 9.5 s of boot before the first press is taken, 5 s for the briefcase to open, about 37 s from the starter to the battle menu.

**Diamond, Turtwig:** 37 presses. Standing on the save tile at frame 951, Up at 953, 26 A presses through the lake scene to frame 3949, the briefcase presses at 4226, 4272 and 4291, starter in the party at 4381, battle menu at 5142. The floor is about 86 s against about 100 s measured; most of the gain is the cursor search the spike's script did.

**What the replays showed** (the chain run again from a savestate with changes):

- On Platinum each of the seven presses up to the starter fails if it comes one frame earlier, so the chain is the floor.
- With no margin the Platinum chain failed from 5 of 7 starting states: the reset lands one frame off depending on when it is pressed.
- One frame added to every wait was enough on both states tried; 2 and 4 frames worked on all seven states tried, and 8 and 12 on the ones they were run on. Each added frame costs one frame per press.
- On Diamond the chain up to the starter (34 presses) reached the starter in all 20 runs: margins of 0, 1, 2, 4 and 8 frames from four starting states. Eight frames a wait costs 4.5 s there, because the lake scene has so many presses.
- A trainer name of 1, 5 or 7 letters gave the same frames up to the starter on Platinum. No text before the starter prints the name. The text after it was not compared.
- The other starters on Platinum: Right at 1332, A at 1336 and 1355 for the middle ball (starter at 1469); Right at 1332 and 1338, A at 1342 and 1361 for the right ball (starter at 1476). The species were not read back in this run.
- A press during the boot (frame 56) changes memory but is not needed.
- B cannot be used after the starter on Platinum: at the rival's question B answers no and the talk loops.

**The personality value follows the timing.** With the clock fixed, the same press frames gave the same personality value every time, and changing the waits changed it. On Platinum the three balls gave the same value at three different pick times, so it is set by what happens before the pick. This is why the hunt needs the random wait in `ContinueGameWithRandom`, and why it belongs before the press that loads the save.

**What this means for the macros:**

1. From the reset to the starter the waits can be fixed: the frames above plus a margin. No text there depends on a name. The owner set the margin at 5 frames a wait on both flavors (see "Decided by the owner").
2. From the starter to the battle the text does depend on names (the trainer, the rival, the Pokémon). That part should stay a press repeated until the battle state says the starter is out, not a list of fixed waits. Repeating costs about a second against the floor and does not care how long a line is.
3. On Platinum that repeated press has to be A. The later pointer work showed the press can stop as soon as the battle app appears, because the battle's opening needs no input; see "The pointer chain".

Not done in the sweep: Pearl, and the margin replays for the other starters. The soak at normal speed is under "Macros". Scripts and logs: `sweep.lua`, `replay.lua`, `sweep_pt.log`, `replay_pt.log`, `replay_pt2.log`, `replay_pt3.log`, `sweep_d.log`, `replay_d.log` in the spike folder.

## Memory

Diamond and Pearl are the US revision 5 ROMs, Platinum US revision 1. Pearl was checked only for the name screen's pointer.

| What | Diamond | Platinum | Kind |
|---|---|---|---|
| Save data base (`B`) | `[0x02106FAC]` | `[0x02101D2C]` | Static pointer; the value moved between boots |
| Trainer name (u16 each) | `B + 0xD278` | `B + 0xD05C` | |
| Trainer ID, secret ID (u16, u16) | `B + 0xD288` | `B + 0xD06C` | |
| Party size | `B + 0xD2A8` | `B + 0xD090` | |
| Party slot 1 (236 bytes, personality value first) | `B + 0xD2AC` | `B + 0xD094` | |
| Map, x, y (u32, skip 4, i32, i32) | `B + 0xE44C` | `B + 0xE274` | Tile coordinates |
| Position x, y as 16.16, for `M` | `0x021CEF70`, `0x021CEF78` | `0x021C5CE4`, `0x021C5CEC` | Static |
| Name screen pointer | `0x021C5C54` | `0x021C0A30` | Static |
| Briefcase cursor, battle menu | See "The pointer chain" | See "The pointer chain" | The heap addresses the first pass used are replaced by the chain |

The party block is the same 236-byte format HGSS uses. It was not run through `HgssPokemonParser`.

## The pointer chain

Added 2026-12-07. Both decompilations were read (`pret/pokeplatinum`, `pret/pokediamond`, cloned beside the HeartGold one) and every line marked "seen" below was read from the running game. The shape is the HeartGold chain in `pointer-discovery.md`; the statics and a few offsets differ.

| | Diamond and Pearl | Platinum |
|---|---|---|
| Top application (`A`) | `[0x02106FAC]` | `[0x02101D2C]` |
| Field system (`FS`) | `[0x021C5A08]` | `[0x021C07DC]` |
| Text printer slots (8 pointers) | `0x021C5714` | `0x021C04E0` |
| Printer state byte: does not mark a waiting message (see "The text printer byte") | printer `+0x24` | printer `+0x28` |
| Name screen work | `[0x021C5C54]` | `[0x021C0A30]` |
| Save data (`SD`) | `[FS + 0x0C]`, also `[0x021C59C8]` | `[FS + 0x0C]`, also `[0x021C0794]` |
| Trainer name in `SD` | `SD + 0x278` | `SD + 0x7C` |
| Field map running | `[FS + 0x64]` | `[FS + 0x68]` |
| Start menu item under the cursor | `[FS + 0x8C]` | `[FS + 0x90]` |
| Battle overlay id | 11 | 16 |
| Starter choice overlay id | 64 | 78 |
| Start menu task function | `0x020352E5` | `0x0203AC45` |
| Script task function | `0x02038D49` | `0x0203E951` |

The "save base" of the first pass (`[0x02106FAC]`, `[0x02101D2C]`) is the top application, not the save data. Its offsets in the Memory table still hold, because the save data sits at a fixed distance from it, but new code should go through `FS + 0x0C`.

Pearl uses Diamond's addresses: the top application, the name screen, the field system and the save data statics were all read on Pearl and are the same.

The same on all three games:

```
slots    = [FS + 0x00]        +0 field map app, +4 launched app, +8 paused
task     = [FS + 0x10]        0 when no task; +4 function, +8 state, +0x0C its work
app      = [slots + 4]        +0x0C overlay id, +0x10 run state, +0x14 state, +0x18 args, +0x1C work

free to move:   paused == 0, field map running == 1, task == 0          (seen on both)

starter choice (app overlay 64 or 78), work = [app + 0x1C]:
  +0x00 step      3 choosing, 4 confirming, 5 done
  +0x04 sub-step  in step 3: 4 and 6 are text waiting for A, 8 takes input; in step 4: 3 is the yes/no
  +0x08 input lock (0 when the cursor can move)
  +0x54 cursor    0 Turtwig, 1 Chimchar, 2 Piplup                        (seen on both)

battle (app overlay 11 or 16), valid while app state is 8 or 9:
  ctx = [[app + 0x1C] + 0x30]
  [ctx + 0x08] command   21 while the opening script runs, 5 waiting for the player
  [ctx + 0x0C] next command
  u8 [ctx]     menu      1 is the FIGHT / BAG / POKéMON / RUN menu; the move list is 3 on Diamond, 4 on Platinum
  u8 [[app + 0x1C] + 0x241C] result                                      (0 during the battle, 1 seen after a win on Diamond)

start menu, work = [task + 0x0C] while the task function is the start menu's:
  u16 +0x28 cursor, u16 +0x2A state (1 taking input), u8[] +0x30 the items shown, 4 is SAVE   (seen on both)

field script, work = [task + 0x0C] while the task function is the script's:
  [work] == 0x3643F, u8 +0x08 message box open, [+0x24] the yes/no menu, [+0x38] context 0
  context: u8 +1 mode (2 waiting), [+4] the function it waits in

new game intro, work = [A + 0x1C]:
  [+0x0C] state    67 boy or girl, 73 its yes/no, 76 and 77 the name keyboard, 80 the name's yes/no,
                   90 the rival list, 92 and 93 the rival keyboard, 96 its yes/no, 109 leaving
  [+0x84] gender   0 boy, 1 girl; Left and Right change it                (seen on Pearl and Platinum)
  [+0x2C] 1 while a yes/no or list waits
  [[+0x40] + 0x2E] u16 list cursor; the rival list is "New name" then four names   (seen on Pearl and Platinum; the Platinum source's +0x2A is wrong)
```

**The starter is out.** The check the hunt needs is: the launched app is the battle, its state is 9, command is 5 and the menu byte is 1. On both games the command stays 21 through the opening (about 10 s) and the first 5 comes with the starter on screen and the menu up. Diamond showed command 3 for half a second before it; Platinum showed menu byte 2 for half a second before 1.

**No press is needed inside the battle.** On both games the opening ran to the menu with no input. So the hunt presses A until the battle app appears, then only waits. That removes the risk of A picking FIGHT, and it settles that the repeated press is A on both games.

**Seen on a full cycle:** Platinum, Turtwig, from the briefcase to the battle menu (`trace_pt.log`); Diamond, Chimchar picked by reading the cursor, from the save tile to the battle menu (`trace_d.log`, `trace_d2.log`). The species was read back as 390.

**Script waits seen** (the function a waiting script context points at). Diamond: `0x0203A2F1` while a message waits for A, `0x0203BC05` while the starter choice is open. Platinum: `0x02040015` message, `0x02041D61` starter choice, `0x02040825` the yes/no at the rival's question. These were matched to what was on screen, not to the source's function names.

**A new game made from the game's own state.** `create.py` ran a new game on Pearl and on Platinum as a girl, with a typed trainer name and a typed rival name, pressing only on what the intro's state showed, and reached "free to move" in the bedroom. Read back from the save data: `Pearl7`, girl, rival `Rvl`; `Plat7`, girl, rival `Rvl`. Neither game was saved.

**After the first battle.** A script fought the battle with the first move and then pressed B until "free to move". Diamond: the result byte read 1, and 39 s after the battle the player stood on the save tile again with POKéMON added to the start menu (SAVE third from the top became fourth). Platinum: 37 s after the battle the player stood in their own house. So on both games the scene after the battle is only text. The owner has decided to play the battle and that scene by hand; this is noted in case that changes.

**Save file** (read from the spike's two save files). The first save is written to the copy at `0x40000` only; the copy at `0` is empty until the second save, so a reader has to pick the copy by its footer. Each block ends in a 20-byte footer: save counter, block counter, size, the magic `0x20060623`, block index, CRC16. The newer copy is the one with the higher pair (save counter, then block counter): an ordinary save raises only the block counter (see "The save after a shiny").

| In the general block | Diamond and Pearl | Platinum |
|---|---|---|
| Block size | `0xC100` | `0xCF2C` |
| Options (text speed in the low 4 bits; 1 is the default) | `0x60` | `0x64` |
| Trainer name | `0x64` | `0x68` |
| Trainer ID, secret ID | `0x74`, `0x76` | `0x78`, `0x7A` |
| Gender (one byte) | `0x7C` | `0x80` |
| Rival name | `0x25A8` | `0x27E8` |

The same offsets hold in memory from the save data's body: `SD + 0x214` on Diamond and Pearl, `SD + 0x14` on Platinum. The trainer name, gender and rival name were read there on Pearl and Platinum.

Three more findings from the two spike saves, read by `DpptSaveFile`:

- **FAST is 2.** Both saves were saved with TEXT SPEED on FAST, and both options bytes read `0x02`, so FAST is 2 in the low 4 bits.
- **The empty first copy is all `0xFF`, not zero.** Its footer's counters read `0xFFFFFFFF`, higher than any real save, so a reader checks the magic before comparing counters.
- **The footer's CRC16 is CRC16-CCITT** (init `0xFFFF`, polynomial `0x1021`) over the block without its 20-byte footer. It matched on both saves (Diamond `0x3758`, Platinum `0xB75C`). The reader does not check it.

### The PC boxes

Added 2026-12-25 for Resync (#1368): worked out from `pret/pokeplatinum`, `pret/pokediamond` and the two QA saves as files. **Read on the running games on 2026-12-26, on Diamond, Pearl and Platinum:** every address below held.

The runs used `dppt.d-boxes` (Diamond and Pearl, which loads Diamond's save) and `dppt.pt-boxes`: a Luxio in the party, a Kakuna in box 1 slot 1, a Staravia in box 18 slot 30. The pictures and logs are in `qa-runs/20261226-dppt-boxes/` (gitignored).

| Reading | Diamond | Platinum | Pearl |
|---|---|---|---|
| After Continue: only those two slots of 540 are filled, with the right PIDs, species and checksums; the names read "BOX 1" and "BOX 18" | yes | yes | yes |
| The PC's own screen shows the same two Pokémon in the same two slots | yes | yes | yes |
| Kakuna withdrawn, not saved: box 1 slot 1 is empty and the Kakuna is second in the party | yes | yes | not done |
| Soft reset, Continue: as after the first Continue, with the anchor at another value | yes | yes | not done |

| Fact | Diamond and Pearl | Platinum | Source |
|---|---|---|---|
| 18 boxes of 30, 136 bytes each, no padding between boxes | yes | yes | both decomps (`PCStorage`, `PCBoxes`) |
| A u32 current box, then the Pokémon, then the names (40 bytes each) | yes | yes | both decomps; both save files |
| The box block follows the general block | at `0xC100` | at `0xCF2C` | both decomps; both save files |
| Size of the box block, footer included | `0x121E0` | `0x121E4` | both save files: block index 1, the CRC16 matches |
| Party slot 1 in the general block | `0x98` | `0xA0` | PKHeX (`SAV4DP`, `SAV4Pt`) |
| Party slot 1 from the anchor | `B + 0xD2AC` | `B + 0xD094` | read on all three |
| Current box | `B + 0x19314` | `B + 0x19F20` | read on all three, at box 1 |
| **Box 1 slot 1** | **`B + 0x19318`** | **`B + 0x19F24`** | read on all three; first worked out: party slot 1 from the anchor, less its place in the general block, plus the block's size, plus 4 |
| Box 18 slot 30 | `B + 0x2B170` | `B + 0x2BD7C` | read on all three: 539 slots on |
| Name of box 1, of box 18 | `B + 0x2B1F8`, `B + 0x2B4A0` | `B + 0x2BE04`, `B + 0x2C0AC` | read on all three: after slot 540 |

- **Why the distance holds in memory.** Both decomps keep the file's blocks in one buffer at the same offsets. The map and tile agree with that: they are at `0x1238` and `0x1280` in the general block and were read at `B + 0xE44C` and `B + 0xE274`, the same distance as party slot 1. On HGSS the party and the boxes are also `0xF668` apart in both the file and memory.
- **An empty slot** has a PID of 0 and 0 in the two bytes after it. All 540 slots of both QA saves are so.

### Pointers still to find

1. The battle result byte on Platinum after a battle ends; the script's reads were too far apart to catch it before the battle closed.
2. The name screen's page field. `+0x460` read 1 after typing lower-case letters on Pearl and Platinum, which fits, but it was not watched through a page change.
3. The trainer ID offsets in the save file were taken from the sources and not compared with the value in memory.

## Recommendations

### Flavors: add two, `DP` and `Pt`

Decided by the owner on 2026-12-07: two flavors.

In this code a flavor is one set of macros, one profile, one phase folder, and the game set that encounters are filed under. Ruby and Sapphire share one, HeartGold and SoulSilver share one, and each pair runs the same macros. Diamond and Pearl fit that (Pearl to be confirmed past the name screen). Platinum does not: its save tile, its reset path and its battle differ, so its macros differ.

The other choice is one `DPPt` flavor with macros picked by ROM version. That adds a second thing macros are looked up by, which the flavor axis exists to avoid.

What the two flavors should share, as code and not as a flavor: the Gen 4 party parser, the name typing, the briefcase choice, and the starter hunt event. The Recent Encounters windows spec already lets one window show both.

`RomInfoService` needs the codes `ADA`, `APA` and `CPU`, and `RomVersion` needs Diamond, Pearl and Platinum.

### The hunt: one event for all three flavors

`StarterHuntEvent` names `GameFlavor.RS` five times and uses `RsPointerService`, `RsStartMenuService` and `Gen3SaveFile` directly. To mimic it rather than copy it, the event takes its flavor from the ROM and gets four things from the flavor's profile: the check that the starter is out in battle, the party read, the save after the battle, and the trainer ID read from a save file. Settings go in a file per flavor, as `RsStarterHunt.json` is today.

The Diamond and Platinum cycles then look the same to the event: continue, run the "to the briefcase" macro, choose, advance until the starter is out, read, reset.

### The trainer name

One optional `TrainerName` on each starter entry of the hunt (the owner's decision, see "Decided by the owner"), so every copy made for that entry gets that name. Checked at Start: 1 to 7 characters, A to Z, a to z, 0 to 9 (the Others page was not mapped). Empty keeps a default name.

Type it the confirmed way, not as a generated macro. The generated macro worked once after tuning, but its first try typed the wrong name with nothing to notice it, and the confirmed way needs only the one static pointer per game. It also follows rule 16. The save macro splits where the name is typed, as the RS one already does at `SetOTName`.

After the save is made, read the name back from the save data and remake the save if it differs, next to the existing trainer ID check.

Ruby and Sapphire could get the same field later; their name screen was not looked at.

### Macros

Not delivered as finished macro files. What exists in the spike folder:

- `gen.py`: the intro up to the name screen with B for text, and the generated name macro. Ran from boot twice on Pearl and, as the same press list in `mkpt.py`, once on Platinum.
- `mkpt.py`: Platinum from boot to the save tile. Its walk is `M` moves with the tiles above; they are the same on Diamond.
- `cyc.py`, `cycpt.py`: the reset cycles.

**Two continue macros per flavor (the owner's decision, 2026-12-07)**, the same pair RS and HGSS have:

- `ContinueGame`: fixed waits, title screen to standing on the save tile. This is what Launch Bot + Continue runs.
- `ContinueGameWithRandom`: the same presses with `W.R[min,max]` waits, used by the hunt after every soft reset (`ContinueMacro` in the hunt's settings file). The wide random wait goes before the last press that loads the save, and not on the title screen, where a long wait lets the opening demo take over.

The spike's continue was neither: it pressed A every 24 frames until the save's tile read back. Every reset still gave a different personality value, so how wide the random wait needs to be on these games is not measured.

**Generated macros, Platinum (2026-12-07).** Built from the swept frames plus 5, run through ApiHawk at normal speed with the real clock, as one macro per cycle: 30 of 30 cycles gave the wanted starter (10 each, species read back), 30 different personality values, 26 to 28 s from the reset to the starter. A random wait of 0 to 120 frames sat before the CONTINUE press.

```
SoftReset                H.L.12:H.R.12:H.Start.12:H.Select.12
ContinueGame             W.564;H.A.4;W.87;H.A.4;W.162;H.A.4;W.157
ContinueGameWithRandom   W.564;H.A.4;W.87;H.A.4;W.162;W.R[0,120];H.A.4;W.157
SelectStarterTurtwig     H.A.4;W.311;H.A.4;W.49;H.A.4;W.20;H.A.4
SelectStarterChimchar    H.A.4;W.311;H.A.4;W.49;H.Right.4;W.5;H.A.4;W.20;H.A.4
SelectStarterPiplup      H.A.4;W.311;H.A.4;W.49;H.Right.4;W.7;H.Right.4;W.5;H.A.4;W.20;H.A.4
```

**Diamond.** `ContinueGame` is `W.544;H.A.4;W.84;H.A.4;W.181;H.A.4;W.140` (swept frames plus 5, used to load the save in the traces, not soaked). From the save tile on, a pointer-gated driver (`drive_d.py`) did the cycle with no fixed waits: Up, A until the starter choice opens, the pick by the cursor, A until the battle app, then wait. The lake scene is 50 s of text that names the trainer and the rival. The spike's advice was to drive the pick that way; the owner decided on macros instead (see "Decided by the owner", 2026-12-08), swept with 7-letter names.

For the owner's recording: advance text with B, press A only to pick; keep Options (fast text) before the save; on Diamond stop at (81, 845); on Platinum save at (113, 854) facing the briefcase.

### Static encounter game data for the starters

Asked for by the owner on 2026-12-07: each starter is an entry of the static encounter game data, for both flavors. The shape is the one `ShinyBotHunter/Data/HGSS/static-encounters.json` already has (`StaticLocation` in `Milestones/Milestone.cs`), so nothing new is needed to hold them. The anchor is the save tile the spike used, the tile every soft reset comes back to.

`Data/DP/static-encounters.json` (Diamond and Pearl; the tile was read on Diamond):

```json
[
  { "Name": "Lake Verity - Turtwig",  "Choice": "Turtwig (Lake Verity)",  "Kind": "Gift", "Species": 387, "Anchor": { "Map": 334, "X": 81, "Y": 845 }, "Facing": "Up", "Walkable": false },
  { "Name": "Lake Verity - Chimchar", "Choice": "Chimchar (Lake Verity)", "Kind": "Gift", "Species": 390, "Anchor": { "Map": 334, "X": 81, "Y": 845 }, "Facing": "Up", "Walkable": false },
  { "Name": "Lake Verity - Piplup",   "Choice": "Piplup (Lake Verity)",   "Kind": "Gift", "Species": 393, "Anchor": { "Map": 334, "X": 81, "Y": 845 }, "Facing": "Up", "Walkable": false }
]
```

`Data/Pt/static-encounters.json`:

```json
[
  { "Name": "Route 201 - Turtwig",  "Choice": "Turtwig (Route 201)",  "Kind": "Gift", "Species": 387, "Anchor": { "Map": 342, "X": 113, "Y": 854 }, "Facing": "Left", "Walkable": false },
  { "Name": "Route 201 - Chimchar", "Choice": "Chimchar (Route 201)", "Kind": "Gift", "Species": 390, "Anchor": { "Map": 342, "X": 113, "Y": 854 }, "Facing": "Left", "Walkable": false },
  { "Name": "Route 201 - Piplup",   "Choice": "Piplup (Route 201)",   "Kind": "Gift", "Species": 393, "Anchor": { "Map": 342, "X": 113, "Y": 854 }, "Facing": "Left", "Walkable": false }
]
```

Notes for the feature doc:

- **The anchor map on Diamond and Pearl is Verity Lakefront (334), not Lake Verity (311).** The save has to be before the scene, and the scene starts one step up from the anchor. The name says Lake Verity because that is where the starter is given.
- **`Walkable` is false.** The hunt makes its own save from a new game; no plan step walks there.
- **The loader needs a change.** `MilestoneFile.Load` reads `milestones.json.gz` and `map-names.json` before it adds the static entries, and neither exists for these flavors. Either the loader accepts a folder with only `static-encounters.json`, or the wild tables are generated for the two flavors first. The first is the small one.
- **The starter entry of the hunt can pick from this list.** Game, starter and anchor then come from the data, and a milestone for the hunt can be made with **New from game data**.

### The game file name

Asked for by the owner on 2026-12-07: each starter entry sets its own game file name, the name its encounters are filed under. The RS starter hunt already has this as the entry's optional `RecordingName`, which falls back to the ROM's name (`StarterHuntEntry` in `BotEvents/StarterHuntEvent.cs`). The same field carries over.

### Things the feature will need that the spike did not do

1. **A Gen 4 state reader for these games.** The chain is now mapped and seen on all three games (see "The pointer chain"); the reader itself is still to be written, as the HGSS one with a table per flavor.
2. **A Gen 4 save file reader** for the trainer ID, so two copies with one trainer ID can be remade as on RS.
3. **Resume after a shiny.** After the first battle both games run a long scene before the player can save. The start menu also gains a POKéMON entry, so SAVE moves; read the live menu as RS does.
4. **Legality** for a gift starter met at Lake Verity or Route 201.
5. **Phase files, milestones and the dashboard's Mode list** for the two flavors, and Turtwig, Chimchar, Piplup as the starter names.
6. **Pearl** from the name screen on, and any other revision or language.

## Decided by the owner

**The starter is read only after it is seen (2026-12-07).** The starter is in the party before the battle, and reading it then would make Platinum 2.4 times faster (26 s against 64 s) and Diamond about 12 s faster. The owner turned that down: the starter has to be visible on screen before its memory is read, as on Ruby and Sapphire. Neither game shows the starter itself before the battle, so the first moment is the send-out ("Go! TURTWIG!"), and the read is gated on the starter being out in battle. The cycle times that count are therefore about 100 s on Diamond (about 80 s with a real cursor address) and about 64 s on Platinum.

This makes the "battle is up and the starter is out" check a requirement of the hunt, and neither game has a usable address for it yet (see "Memory" and item 1 of the list above).

**Two flavors, `DP` and `Pt` (2026-12-07).** Diamond and Pearl share `DP`; Platinum is `Pt`. One `DPPt` flavor with macros picked by ROM version was turned down. See "Flavors" under the recommendations.

**Five frames of margin on every fixed wait, both flavors (2026-12-07).** The fixed waits from the reset to the starter are the swept frames plus 5. If QA fails on timing, the orchestrator may raise it. Not replayed at exactly 5: the sweep ran 4 and 8, and both reached the starter. The cost is about 35 frames a cycle on Platinum and about 170 on Diamond (2.8 s).

**On a shiny the bot stops and the owner plays on (2026-12-07).** The owner plays the battle and the scene after it by hand. When the game can be saved, the owner presses Resume and the bot saves and logs the shiny.

**Gender and rival name are settable, like the trainer name (2026-12-07).** Each starter entry carries the trainer name, the trainer's gender and the rival's name, and save creation sets all three.

**A required gender for the starter (2026-12-07).** The spec has to offer, per starter entry, forcing a female starter, for breeding. A shiny of the other gender does not stop the hunt: it resets like any other miss and is counted as a miss.

**Static encounter game data for each starter, both flavors, and a game file name per starter entry (2026-12-07).** See "Static encounter game data for the starters" and "The game file name" under the recommendations.

**Battle Scene stays on; fast text is the only setting changed (2026-12-07).** The owner expected Options to be reachable before NEW GAME. It is not: with no save, Pearl goes from the title screen straight into Rowan's speech with no menu (seen in screenshots). Platinum reached the speech with the same presses but was not screenshotted at that point. Fast text is set from the in-game menu before the save, as the spike did.

**Pearl is covered by a QA run after the hunt is built (2026-12-07).** It is expected to match Diamond. No full Pearl pass in the spike.

**The spike has to find every pointer the hunt needs, on all three games (2026-12-07).** The hunt's implementation should not have to search memory. Done for the hunt's own path; what is left is listed under "Pointers still to find".

**Macros (2026-12-07).** The reset-to-starter macros are generated from the swept frames, by this session or the orchestrator, not recorded.

**Macros wherever possible, state only where really needed (2026-12-08).** The pick and the text up to the battle are macros on all three games, Diamond and Pearl included. The waits at text that prints a name are swept with 7-letter names for the trainer and the rival; the sweep showed that waiting up to 8 frames too long at each press still reaches the starter. Not yet swept: Diamond's chain with 7-letter names, the presses from the starter given to the battle on both games, and the save's presses. State stays for the check after each macro, the read of the starter, the names typed when the save is made, and finding SAVE on Resume.

**One milestone per starter entry, and six shipped milestones (2026-12-08).** Each starter entry picks its own milestone. The bot ships one milestone per starter per flavor, six in all.

**The trainer name and the rival name are required (2026-12-08).** No default for either; a starter entry without one is refused. The rival's name is typed, never taken from the game's list.

**Ruby and Sapphire are left alone (2026-12-08).** One milestone per hunt and no new fields there.

**One trainer name per starter entry (2026-12-07).** The name is set on each starter entry of the hunt, not once for the whole hunt. The spike had assumed one per hunt.

## Sweeps and replays for the macros (T5)

Date: 2026-12-08, task #777. The same rig as the spike: `C:\BizHawk-2.11`, sound off, one config copy per instance made from its `config.ini` (not changed), the NDS clock fixed at `2026-12-10T12:00:00`. Its own run folder `ShinyBotHunter.Qa/dashboard/qa-runs/20261208-dppt-t5-sweeps/` (not committed) holds copies of the spike's ROMs and scripts. The spike's Platinum soak ran there first and gave 3 of 3.

### The saves

Each was made from a new game by the spike's `create.py` (every intro press gated on the intro's state) and a walk gated on free to move and the tile. TEXT SPEED is FAST, and each was saved at the anchor tile. Every save was read back from its Save RAM file, by the newer copy's footer.

| Save | Game | Trainer | Rival | Gender |
|---|---|---|---|---|
| `D-W7` | Diamond | `Wwwwwww` | `Mmmmmmm` | girl |
| `D-A1` | Diamond | `A` | `B` | boy |
| `D-B7` | Diamond | `Wwwwwww` | `Mmmmmmm` | boy |
| `D-Gx` | Diamond | `A` | `B` | girl |
| `Pt-W7` | Platinum | `Wwwwwww` | `Mmmmmmm` | girl |
| `Pt-A1` | Platinum | `A` | `B` | boy |

### Method

The sweep is the spike's, with one change: every press also logs named bytes, before it and 20 frames after it, read only through the pointer chain.

- From a savestate at each frame, run 20 frames with the press and 20 without. A press counts as taken when at least 3 of the 4 KB blocks of main RAM differ.
- The run starts with a soft reset, then `ContinueGame`'s own waits.
- Each sweep starts on the first frame on which the `DpptStateReader` rule reads free to move on the anchor tile with an empty party: no launched app, map running, no task, not paused. The bot's `SelectStarter…` macro starts there too.
- Each sweep ends at the first frame the launched app is the battle overlay.
- Frame 0 is the first frame of the reset hold. A gap is counted from the end of the previous hold (A held 4 frames, Up 12, Right 4). Every wait in a macro is a gap + 5.

### Where each sweep starts, and the title presses

| | First free to move on the anchor | First press taken there |
|---|---|---|
| Diamond (all four saves) | 974 | Up at 974 |
| Platinum (both saves) | 989 | A at 989 |

So every `SelectStarter…` macro begins with `W.5`. The spike's "standing beside the briefcase at 961" was a tile read, not this rule.

`ContinueGame`'s three title presses have no other byte. The top application's state, `[Anchor] + 0x14`, reads 1, 3 and 5 before them, and 0 once the save has loaded. Its overlay id at `+0x0C` reads `0xFFFFFFFF` throughout.

### Platinum

The pick, on `Pt-W7`:

| Frame | Key | Gap | Byte before → 20 frames after | What it does |
|---|---|---|---|---|
| 989 | A | 0 | task 0 → the script task, waiting function `0x02042971` | Opens the briefcase |
| 1299 | A | 306 | Starter choice (overlay 78) sub-step 4 → 6 | Ends "Look! These are Poké Balls!" |
| 1347 | A (Turtwig) | 44 | step 3 → 4 | Picks the left ball |
| 1347, 1351 | Right, A (Chimchar) | 44, 0 | cursor `+0x54` 0 → 1, then step 3 → 4 | Middle ball |
| 1347, 1353, 1357 | Right, Right, A (Piplup) | 44, 2, 0 | cursor 0 → 1 → 2, then step 3 → 4 | Right ball |
| 1366 / 1370 / 1376 | A | 15 | step 4 → 5 | YES |

The starter is in the party at 1480 (Turtwig), 1484 (Chimchar) and 1490 (Piplup).

**From the starter to the battle.** These are the 18 A presses of the rival's talk, and they are A only: B answers no at his question. Gaps, in order:

| Save / starter | Gaps | Battle app opens |
|---|---|---|
| `Pt-W7` Turtwig | 185, 68, 16, 68, 34, 62, 64, 28, 226, 42, 206, 34, 298, 54, 4, 40, 24, 34 | 3049 |
| `Pt-W7` Chimchar | 183, 68, 16, 68, 34, 62, 64, 28, 226, 42, 206, 34, 298, 54, 4, 40, 24, 34 | 3051 |
| `Pt-W7` Piplup | 185, 66, 16, 68, 34, 62, 64, 28, 226, 42, 206, 34, 298, 54, 4, 40, 24, 34 | 3057 |
| `Pt-A1` Turtwig | 179, 68, 16, 68, 34, 62, 64, 28, 232, 58, 200, 34, 292, 54, 4, 34, 24, 28 | 3041 |

- Both name lengths need the same 18 presses. One list fits all four rows: the latest gap of each press + 5.
- The 15th press is the YES at the rival's yes/no; the script's waiting function before it is `0x02040825`.
- After the 18th press no press is needed: the battle opens by itself (FR-14).

The resulting macros:

```
SelectStarterTurtwig   W.5;A;W.311;A;W.49;A;W.20;A; + tail
SelectStarterChimchar  W.5;A;W.311;A;W.49;Right;W.5;A;W.20;A; + tail
SelectStarterPiplup    W.5;A;W.311;A;W.49;Right;W.7;Right;W.5;A;W.20;A; + tail
tail                   W.190;A;W.73;A;W.21;A;W.73;A;W.39;A;W.67;A;W.69;A;W.33;A;W.237;A;W.63;A;W.211;A;W.39;A;W.303;A;W.59;A;W.9;A;W.45;A;W.29;A;W.39;A
```

Here A is `H.A.4` and Right is `H.Right.4`. The pick part is the spike's soaked one with `W.5` in front.

### Diamond: no single list fits (stopped)

Diamond's chain from the anchor tile to YES differs in length by the player's gender. It does not depend on the length of the names.

| Save | Gender, names | Presses to YES | Starter in party | Battle app opens |
|---|---|---|---|---|
| `D-W7` | girl, 7 letters | 29 | 4342 | 4444 |
| `D-Gx` | girl, 1 letter | 29 | 4318 | 4420 |
| `D-A1` | boy, 1 letter | 30 | 4376 | 4478 |
| `D-B7` | boy, 7 letters | 30 (+1, see below) | 4400 | 4502 |

- **A boy has one more box.** For a boy the assistant is Dawn. Her line "Professor, there isn't anything out of the ordinary on the other side, either" takes two boxes (A at 1606 and 1620 on `D-A1`). A girl hears it from Lucas, worded "there's nothing out of the ordinary…", which fits in one (1620 on `D-W7`). The screenshots are `shots/D_A1_chain_1606_A.png`, `D_A1_chain_1620_A.png` and `D_chain_1620_A.png`.
- **Within one gender the names do not change the count.**
  - Girl, 7 letters against 1 letter: the same 29 presses, gaps equal or up to 6 frames apart (presses 2, 16 and 17).
  - Boy, 1 letter against 7 letters: the same 30 boxes, gaps equal or up to 6 frames apart.
- **`D-B7`'s 31st "taken" press is not a box.** It is at 3968, 22 frames after the last lake A. It is on a black screen while the starter choice app loads (app state 0), changed exactly 3 blocks, and no named byte. The next press, at 4245, is the same 299 frames after the lake's last A as on `D-A1`, so that press moved nothing.
- No press is needed after YES on Diamond: the wild battle opens by itself.

`D-W7` (girl, 7 letters) against `D-A1` (boy, 1 letter), the pair the task first compared. Frame and gap per press; the boy's extra box is row 5.

| # | `D-W7` | `D-A1` | | # | `D-W7` | `D-A1` |
|---|---|---|---|---|---|---|
| 1 | 974 Up, 0 | 974 Up, 0 | | 16 | 2958, 242 | 2758, 236 |
| 2 | 1078, 92 | 1072, 86 | | 17 | 3148, 186 | 2998, 236 |
| 3 | 1341, 259 | 1329, 253 | | 18 | 3214, 62 | 3182, 180 |
| 4 | 1620, 275 | 1606, 273 | | 19 | 3258, 40 | 3248, 62 |
| 5 | 1670, 46 | **1620, 10** | | 20 | 3282, 20 | 3292, 40 |
| 6 | 1732, 58 | 1668, 44 | | 21 | 3348, 62 | 3316, 20 |
| 7 | 1778, 42 | 1730, 58 | | 22 | 3588, 236 | 3382, 62 |
| 8 | 1828, 46 | 1776, 42 | | 23 | 3652, 60 | 3622, 236 |
| 9 | 1964, 132 | 1824, 44 | | 24 | 3726, 70 | 3686, 60 |
| 10 | 2006, 38 | 1966, 138 | | 25 | 3836, 106 | 3760, 70 |
| 11 | 2058, 48 | 2026, 56 | | 26 | 3884, 44 | 3870, 106 |
| 12 | 2106, 44 | 2078, 48 | | 27 | 4187, 299 (briefcase text, sub-step 4 → 6) | 3918, 44 |
| 13 | 2170, 60 | 2126, 44 | | 28 | 4233, 42 (pick, step 3 → 4) | 4221, 299 (briefcase text) |
| 14 | 2498, 324 | 2190, 60 | | 29 | 4252, 15 (YES, step 4 → 5) | 4267, 42 (pick) |
| 15 | 2712, 210 | 2518, 324 | | 30 | | 4286, 15 (YES) |

The Up at 974 moves the tile y from 845 to 844, and the 16.16 y at `RunWatchY` from `0x034D8000` to `0x034C8000`. Each lake A that ends a message moves the script pointer `[ctx + 8]`, and often the waiting function `[ctx + 4]` (from `0x0203A2F1`, waiting for A). The pick, on the starter choice app (overlay 64), changes the same bytes as on Platinum.

No Diamond `SelectStarter…` macro is written. That is the owner's decision; one list per gender would fit, as the rows above show.

### Diamond and Pearl: one list per gender (T5c)

Date: 2026-12-08, task #777, after the owner's decision of the same day: Diamond and Pearl reach the starter by one macro list per gender, still fixed waits of the swept frames + 5, each list fitting a 1-letter and a 7-letter name. The rig of T5: `C:\BizHawk-2.11`, sound off, a fresh config copy per instance (its `config.ini` not changed), the NDS clock fixed at `2026-12-10T12:00:00`. The run folder `ShinyBotHunter.Qa/dashboard/qa-runs/20261208-dp-gender-macros/` (not committed) holds copies of T5's four Diamond ROMs, their saves, T5's four chain logs and scripts, and two copies of the spike's Pearl ROM.

**Rig check.** `D-W7`'s swept chain replayed with its own gaps and no margin (unthrottled Lua, the 240-frame settle, the random wait 0): free to move on the anchor 240 frames after the sweep's 974, as expected, and the battle app open 188 frames after YES with Turtwig, 1 of 1.

**The chain to the briefcase, read from T5's four logs.** Gaps in frames from the end of the previous hold, as in "Method". `D-B7`'s non-box press at 3968 is left out, and the briefcase-text press is counted from the last lake A (299, as on the other three). The boy's extra box is row 5; a girl has no such press.

| # | Press | `D-A1` | `D-B7` | Boy wait | `D-W7` | `D-Gx` | Girl wait |
|---|---|---|---|---|---|---|---|
| 1 | Up (step up) | 0 | 0 | W.5 | 0 | 0 | W.5 |
| 2 | A, lake | 86 | 92 | W.97 | 92 | 86 | W.97 |
| 3 | A, lake | 253 | 259 | W.264 | 259 | 253 | W.264 |
| 4 | A, lake | 273 | 273 | W.278 | 275 | 275 | W.280 |
| 5 | A, lake (Dawn's second box) | 10 | 10 | W.15 | – | – | – |
| 6 | A, lake | 44 | 44 | W.49 | 46 | 46 | W.51 |
| 7 | A, lake | 58 | 58 | W.63 | 58 | 58 | W.63 |
| 8 | A, lake | 42 | 42 | W.47 | 42 | 42 | W.47 |
| 9 | A, lake | 44 | 44 | W.49 | 46 | 46 | W.51 |
| 10 | A, lake | 138 | 138 | W.143 | 132 | 132 | W.137 |
| 11 | A, lake | 56 | 56 | W.61 | 38 | 38 | W.43 |
| 12 | A, lake | 48 | 48 | W.53 | 48 | 48 | W.53 |
| 13 | A, lake | 44 | 44 | W.49 | 44 | 44 | W.49 |
| 14 | A, lake | 60 | 60 | W.65 | 60 | 60 | W.65 |
| 15 | A, lake | 324 | 324 | W.329 | 324 | 324 | W.329 |
| 16 | A, lake | 236 | 236 | W.241 | 210 | 210 | W.215 |
| 17 | A, lake | 236 | 242 | W.247 | 242 | 236 | W.247 |
| 18 | A, lake | 180 | 186 | W.191 | 186 | 180 | W.191 |
| 19 | A, lake | 62 | 62 | W.67 | 62 | 62 | W.67 |
| 20 | A, lake | 40 | 40 | W.45 | 40 | 40 | W.45 |
| 21 | A, lake | 20 | 20 | W.25 | 20 | 20 | W.25 |
| 22 | A, lake | 62 | 62 | W.67 | 62 | 62 | W.67 |
| 23 | A, lake | 236 | 236 | W.241 | 236 | 236 | W.241 |
| 24 | A, lake | 60 | 60 | W.65 | 60 | 60 | W.65 |
| 25 | A, lake | 70 | 70 | W.75 | 70 | 70 | W.75 |
| 26 | A, lake | 106 | 106 | W.111 | 106 | 106 | W.111 |
| 27 | A, lake | 44 | 44 | W.49 | 44 | 44 | W.49 |
| 28 | A, briefcase text | 299 | 299 | W.304 | 299 | 299 | W.304 |
| 29 | A, pick | 42 | 42 | W.47 | 42 | 42 | W.47 |
| 30 | A, YES | 15 | 15 | W.20 | 15 | 15 | W.20 |

- **Within one gender the two name lengths differ at four presses, by 6 frames each:** rows 2, 3, 17 and 18 (the girl's presses 2, 3, 16 and 17; the section above names three of them). Every other gap is equal. The 7-letter save is the later one each time, so each gender's list is its 7-letter save's gaps + 5.
- **Across genders the lists differ beyond the extra box** (rows 4, 6, 9, 10, 11, 16), so neither gender's list is the other's with a box added.

**The picks, swept.** From the save's own swept chain replayed up to and including the briefcase-text A, the pick keys swept, then A until the battle app opens, on `D-W7` (girl) and `D-A1` (boy). The starter choice app is overlay 64; `choice` below is its work's `+0`, `+4`, `+8` and `+0x54` (the cursor).

| Starter | Presses after the briefcase text, gap | `D-W7` | `D-A1` | Bytes |
|---|---|---|---|---|
| Turtwig (T5's chain sweeps, all four saves) | A 42, A 15 | battle 4444 | battle 4478 | step 3 → 4 at the pick, 4 → 5 at YES |
| Chimchar | Right 42, A 0, A 15 | battle 4448 | battle 4482 | cursor 0 → 1; step 3 → 4; 4 → 5 |
| Piplup | Right 42, Right 2, A 0, A 15 | battle 4454 | battle 4488 | cursor 0 → 1 → 2; step 3 → 4; 4 → 5 |

- The gaps are the same on both genders, and the same as T5's `D-W7` Chimchar sweep.
- **From YES to the battle no press is taken**, on every one of the six pick sweeps and T5's four chain sweeps: the sweep tests A on every frame after YES and none changes 3 blocks. The battle app opens 192 frames after YES's first held frame on every save and starter.

The resulting macros, A being `H.A.4` and Right `H.Right.4`. The gender's scene runs to the last lake A; the starter's macro starts with the wait to the briefcase-text A, which is 299 + 5 on both genders, so the pick is the same macro for both and keeps Platinum's names. The steps send the two joined as one press list (ApiHawk replaces a running macro with a newly sent one, so two sends would cut the scene short).

```
SceneToStarterPickGirl  W.5;H.Up.12;W.97;A;W.264;A;W.280;A;W.51;A;W.63;A;W.47;A;W.51;A;W.137;A;W.43;A;W.53;A;W.49;A;W.65;A;
                        W.329;A;W.215;A;W.247;A;W.191;A;W.67;A;W.45;A;W.25;A;W.67;A;W.241;A;W.65;A;W.75;A;W.111;A;W.49;A
SceneToStarterPickBoy   W.5;H.Up.12;W.97;A;W.264;A;W.278;A;W.15;A;W.49;A;W.63;A;W.47;A;W.49;A;W.143;A;W.61;A;W.53;A;W.49;A;
                        W.65;A;W.329;A;W.241;A;W.247;A;W.191;A;W.67;A;W.45;A;W.25;A;W.67;A;W.241;A;W.65;A;W.75;A;W.111;A;W.49;A
SelectStarterTurtwig    W.304;A;W.47;A;W.20;A
SelectStarterChimchar   W.304;A;W.47;Right;W.5;A;W.20;A
SelectStarterPiplup     W.304;A;W.47;Right;W.7;Right;W.5;A;W.20;A
```

Joined, a girl's list has 29 presses to YES (the step up and 28 A), a boy's 30 (29 A), plus one Right for Chimchar and two for Piplup. Nothing follows YES.

**Frame replays.** Unthrottled Lua as for Platinum: start 0, 1, 37 or 263 frames into the field before the reset; the random wait 0, 120, 61 and 7; 240 idle frames after the reset hold (`SoftResetSettleMs`); 0, 8 or 15 frames between the first free to move and the macros. Each gender's scene joined with each starter's macro, the strings compiled by the repo's own `MacroRegistry` (a throwaway console built against `ShinyBotHunter.csproj`). End state: the battle app (overlay 11) with one Pokémon, the battle menu with no press, slot 1's species the macro's starter.

| Save | Gender, names | Replays | Passed |
|---|---|---|---|
| `D-W7` | girl, 7 letters | 12 per starter | 36 of 36 |
| `D-Gx` | girl, 1 letter | 12 per starter | 36 of 36 |
| `D-A1` | boy, 1 letter | 12 per starter | 36 of 36 |
| `D-B7` | boy, 7 letters | 12 per starter | 36 of 36 |
| `P-W7` | Pearl, girl, `Wwwwwww` / `Mmmmmmm` | 4 per starter (offsets 0 and 37, random 0 and 120, 0 and 15 idle frames) | 12 of 12 |
| `P-A1` | Pearl, boy, `A` / `B` | the same | 12 of 12 |

- The battle app opened 185 or 186 frames after the last press, in all 168.
- Free to move on the anchor came at the same frame on Pearl as on Diamond: 974 + the 240-frame settle with the random wait 0 (1214), and 121 frames later with 120 (1335). Pearl's title and continue time like Diamond's.
- `D-B7`'s non-box frame (3968) was never hit: the boy's wait after the last lake A is 304.
- The replays were first run with six whole-chain macros (one per starter and gender) before the layout was split into a scene and a pick; the joined strings are byte for byte those six, and the replays were run again on the split form with the same results.

**The Pearl saves.** `P-W7` and `P-A1` were made from new games on copies of the spike's Pearl ROM, unthrottled over ApiHawk with no Save RAM file: `create.py` (with no save, Pearl's title is passed by A presses gated on the top application leaving the title's overlay `0xFFFFFFFF`; the spike's timed title presses left it on the title screen), `walk.py` with every leg checked by the tile, TEXT SPEED FAST, SAVE at the anchor facing up. `chksave.py` read back the name, gender, rival and text speed from each Save RAM file. The intro, the walk, the anchor tile (334, 81, 845) and every address used are Diamond's.

### Replays (Platinum)

Every replay used the repo's own macro strings, compiled from the YAML.

| Replay | What it is | `Pt-W7` | `Pt-A1` |
|---|---|---|---|
| Frame replay, unthrottled Lua | Starts 0, 1, 37 or 263 frames into the field before the reset; the random wait set to 0, 120, 61 and 7; 240 idle frames after the reset hold (`SoftResetSettleMs`); 0, 8 or 15 frames between the first free to move and the starter macro. Per starter: 12 attempts | 36 of 36 | 36 of 36 |
| Normal speed over ApiHawk, in the bot's order | SoftReset; 4 s; ContinueGameWithRandom; free to move on the anchor, polled every 250 ms; `SelectStarter…`; battle app with one Pokémon; battle menu with no press; species read. 4 Turtwig, 3 Chimchar, 3 Piplup | 10 of 10 | 10 of 10 |
| Launch Bot + Continue (FR-22) | Launch; main window; 5 s; a read that answers; 4 s; `ContinueGame`; free to move on the anchor within 10 s | – | 3 of 3 |

Results of the normal-speed run:

- Every cycle had the wanted species and a different personality value.
- Each cycle took 69 to 71 s.
- The battle app opened about 2.2 s after the macro ended.
- The battle menu came up about 11 s later, with no press.

Results of the frame replay:

- The battle app opened 119 to 120 frames after the macro's last press.
- The field system pointer went invalid 55 frames after the reset hold began. That is `SoftReset`'s end state; no other byte marks a reset.
- `ContinueGame`'s title presses: the top application's state goes 1 → 0 at the first, 3 → 4 at the second, and at the third the top application is replaced as the save loads.

Earlier runs:

- An unthrottled copy of the ApiHawk run also gave 10 of 10 on each save. It is not counted: the config copy had been saved unthrottled by a Lua run.
- Diamond: Launch Bot + Continue gave 3 of 3 on `D-A1`. SoftReset, 4 s, then `ContinueGameWithRandom` reached free to move on the anchor 5 of 5 times on `D-W7`, and also on `Pt-W7`.

### Party block fixtures (FR-3)

The 236 bytes at `[Anchor] + PartySlots` were read with Turtwig out in the first battle and the battle menu up. Each is decoded with the spike's own unshuffle, which is independent of `HgssPokemonParser`.

| Game | Save | Starter | Species | PID | File |
|---|---|---|---|---|---|
| Diamond | `D-W7` | Turtwig, picked by replaying the swept chain in Lua | 387 | `B9D06DB8` | `ShinyBotHunter.Tests/Fixtures/dp-party-slot1.bin` |
| Platinum | `Pt-W7` | Turtwig, normal-speed cycle 1 | 387 | `1E87716C` | `ShinyBotHunter.Tests/Fixtures/pt-party-slot1.bin` |

The emulator's own frame at the Diamond capture shows "Go! TURTWIG!".

### The text printer byte (finding for `DpptStateReader`)

- **Slot 0 is the field message's slot.** At every field message, slot 0 of the eight text printer slots is the only one filled, and it is empty while no message is up.
- **The state byte does not mark a waiting message.** The byte at `PrinterStateOffset` never reads 2 while a message waits for A: Diamond's `+0x24` reads 16, Platinum's `+0x28` reads 0.
- **Slot 0 does not look like a printer.** On Platinum, slot 0's first `0x48` bytes are the same before and 20 frames after every A.
- **An A that ends a message moves the script, not the printer.** It moves the script context's pointer `[ctx + 8]`, and often its waiting function `[ctx + 4]`.
- **A page-turn A changes no chain byte.** An A that turns a page inside one message changes none of the bytes above. What it does change, found by comparing all of main RAM with and without the press on Platinum, is a heap struct near `0x021CD040`. Its u32 at `+0x00` moves on by `0x78` per page, and the bytes at `+0x14` and `+0x18` count the pages. **This boot only; no chain to it is known.**
- **It does not block the macros.** These stretches are fixed-wait macros checked by the state after them, so the macros do not depend on this byte.

## The save after a shiny

Date: 2026-12-08, task #781 (T9a). The rig of T5: `C:\BizHawk-2.11`, sound off, a fresh config copy per instance (its `config.ini` not changed), the NDS clock fixed at `2026-12-10T12:00:00`. The run folder `ShinyBotHunter.Qa/dashboard/qa-runs/20261208-dppt-t9-save/` (not committed) holds copies of T5's ROMs and the saves `D-W7`, `D-A1`, `Pt-W7` and `Pt-A1` (7-letter and 1-letter names, each with one save made at the anchor). Pearl was not run.

The snapshot below is the `DpptStateReader` rule, mirrored in Lua (every frame) and in Python over ApiHawk (the bot's one chain request).

### Reaching "after the first battle and the scene" (E0)

From each save: the continue, then the starter (Platinum: the shipped `SelectStarterTurtwig`; Diamond: T5's swept chain replayed in Lua, 29 presses for the girl, 30 for the boy). In the battle, A at the FIGHT menu and the move list, B otherwise. After it, B every 24 frames while the snapshot is not free to move, and no press while it is. Done once the snapshot read free to move for 900 frames.

| Save | Battle app gone at | Free to move for good | The player stands at |
|---|---|---|---|
| `D-W7` | 7167 | 2303 frames later (38 s) | the anchor, (334, 81, 845) |
| `D-A1` | 7429 | 2231 frames later | the anchor |
| `Pt-W7` | 8958 | 2141 frames later (36 s) | the house, (414, 6, 8) |
| `Pt-A1` | 8958 | 2093 frames later | the house |

**The snapshot reads free to move once inside the scene, for 2 frames, on all four.** Diamond: 1991 (`D-W7`) and 1943 (`D-A1`) frames after the battle, on (334, 81, 842), between a field task and the next script. Platinum: 509 frames after the battle on both saves, on (414, 2, 6), as the player enters the house, between the warp's script and the house's own. Nothing else in the scene reads free to move. A Resume that reads its snapshot in those 2 frames passes the refusal; its X then lands as the next script starts. That is not silent: the X is not confirmed by the start menu and the stop names the snapshot, with the shiny still parked. The guide should say to press Resume once the player can walk.

### The start menu (E1)

| | Entries (`+0x30`, 7 bytes) | Cursor `+0x28` | State `+0x2A` |
|---|---|---|---|
| Before the battle, both games | `2,3,4,5,6,0,0`: five shown, SAVE third | 0 | 1 from 5 or 6 frames after X's first held frame |
| After it, both games, all four saves | `1,2,3,4,5,6,0`: six shown (POKéMON first), SAVE (4) fourth | as left | 1 from 5 or 6 frames after X's first held frame |

- 0 fills the tail. No byte in `+0x2C..+0x2F` or `+0x37..+0x3F` holds the count: `+0x2C` reads `00000000` or `FFFFFFFF`, and `+0x38` on are pointers.
- The snapshot changes on X's last held frame: the start menu task appears with state 0, then state 1 one or two frames later.
- The cursor is kept: closed with B on entry k, the menu reopens on k (k = 0 to 5, both games). The states `C0` to `C5` are S2 with the cursor left on each entry.

### Cursor moves (E2)

- Down and Up held 4 frames move the cursor one row and change the snapshot on their last held frame (cursor byte +4 frames from the first held frame), every press on both games. One change in the 60 frames after: no key repeat.
- The state stays 1 through every move.
- Down on the last row (5) goes to 0, Up on row 0 goes to 5. The code never crosses the wrap.
- A press is taken only after the key has been released: Down held again straight after a Down is one long hold, and the second move does not happen. With 1 or 2 released frames the next Down is taken. The first Down after the menu takes input, and A on SAVE after the last Down, are taken with no idle frame.

**E2's answer: no accepted press leaves the snapshot unchanged for longer than the 1 s drop window.** X, Down and Up change it on their last held frame, 0 frames after the macro ends; the window is 60 frames. The 1 s `DropWindow` stands. Over ApiHawk at normal speed no press was dropped (0 resends in 14 runs below).

### The save's presses (E3)

Swept as in T5 (20 frames with and without the press, at least 3 differing 4 KB blocks), with frame 0 the first frame the start menu takes input with the cursor on SAVE, the frame the bot's macro can start at the earliest. Ten start states a game: `C0`, `C1` + 37 frames, `C2` + 263, `C3` (cursor already on SAVE when the menu opens) and `C5`, on the 7-letter and the 1-letter save.

| Press | What it does | Gap, Diamond 7 / 1 letters | Gap, Platinum 7 / 1 letters |
|---|---|---|---|
| A | SAVE: the info window and "Would you like to save the game?" | 0 / 0 | 0 / 0 |
| A | YES | 42 / 41 | 43 / 42 |
| A | YES at "There is already a saved file. Is it OK to overwrite it?" | 58 / 58 | 58 / 58 |

- The gap of each press was the same in all ten start states of a save. The press list is the same on both name lengths and both games; the name moves the YES by one frame.
- **The overwrite question comes up on every save over a file that holds a save**, the first save of a session and the second (a hand save while parked) alike. A first save on an empty file does not ask it (spike), so #779's first save is one A shorter.
- **The write needs no press.** After the third A: "Saving… Don't turn off the power." for 323 frames on Diamond and 348 on Platinum with the snapshot unchanged, then "… saved the game." for 60 frames, then the start menu's state 15 for 2 frames, and free to move. The menu closes by itself; no B and no A follows.
- Free to move comes 499 (`D-A1`), 505 (`D-W7`), 524 (`Pt-A1`) and 530 (`Pt-W7`) frames after the third A ends, the same in every start state. So the longest unchanged snapshot of the save is 5.8 s, under the 10 s `SaveStale`.

The macros, the latest gap + 5:

```
DP  SaveGame   W.5;H.A.4;W.47;H.A.4;W.63;H.A.4
Pt  SaveGame   W.5;H.A.4;W.48;H.A.4;W.63;H.A.4
```

Frame replay of these strings with no extra margin (unthrottled Lua, the cursor walked first): 16 of 16 reached free to move, 4 start states on each of the four saves, two of them states that had already saved once in the session.

### Replays over ApiHawk at normal speed (E5)

`resume.py` runs `SaveAfterShinyAsync`'s order: the snapshot free to move, flush, the file read, X confirmed by the start menu taking input, each cursor press confirmed by the next row (sent again only when the snapshot did not change within 1 s), `SaveGame` compiled from the YAML, free to move within the 10 s stale time, flush, the file read. Each run is a new EmuHawk with ApiHawk, a fresh throttled config, a fresh copy of the anchor save, started with `--load-state` from a cursor state.

| Game | Runs | Start cursor | Free to move after `SaveGame` was sent | Footers before → after |
|---|---|---|---|---|
| Diamond | 7: `D-W7` C0, C2, C3, C5; `D-A1` C1, C4, and C1 after a save in the session | 0 to 5 | 10.5 to 10.6 s | (1, 1) at `0x40000` → (1, 2) at `0`; after a save in the session (1, 2) at `0` → (1, 3) at `0x40000` |
| Platinum | 7, the same states | 0 to 5 | 10.9 to 11.0 s | the same |

- 14 of 14 reached free to move, and in every run the newer copy's footer counters rose. No press was dropped.
- The SaveRAM file reads while EmuHawk runs, with no lock, and holds the save by the time ApiHawk's `flush` answers.
- **The first u32 of the footer does not rise on these saves.** The footer is (save counter, block counter, size, magic, block index, CRC16). In all 14 runs the save counter stayed 1 and the block counter rose: (1, 1) at `0x40000` → (1, 2) at `0` on the first save of the session (12 runs), (1, 2) at `0` → (1, 3) at `0x40000` on the second (2 runs). The newer copy is the one with the higher pair, save counter first. Until this task `DpptSaveFile` compared only the first u32 and kept copy `0` on a tie, so `SaveAfterShinyAsync`'s proof failed on every one of these saves, and a file saved three times read as its older copy at `0`. It now compares the pair (`Counters`), and the proof does too.
- Rerun with the fixed reader: see "The proof with the counter pair" below.

### The proof with the counter pair

The same normal-speed run, with the proof read by the repo's own `DpptSaveFile` after the fix (a throwaway console built against `ShinyBotHunter.csproj`, run before and after the save), 4 runs a game: cursor states `C2` and `C4`, and two that had already saved once in the session (`C1` and `C0` after a save), so the save is the third in the file.

| Game | First save of the session | Third save in the file |
|---|---|---|
| Diamond | 2 of 2: `Counters` (1, 1) → (1, 2), the copy at `0` | 2 of 2: (1, 2) → (1, 3), the copy at `0x40000` |
| Platinum | 2 of 2: the same | 2 of 2: the same |

In the four third-save runs the first-u32 rule still picked the copy at `0` with (1, 2); the fixed reader picked `0x40000` with (1, 3). Free to move came 10.4 to 11.0 s after `SaveGame` was sent, and no press was dropped.

## The attempt on the emulator (T8, Platinum)

Date: 2026-12-08, task #780. The rig of T5 and T9a: `C:\BizHawk-2.11`, sound off, a fresh config copy per instance (its `config.ini` not changed; both copies still read `ClockThrottle` true and `Unthrottled` false after the runs), the NDS clock fixed at `2026-12-10T12:00:00`. The run folder `ShinyBotHunter.Qa/dashboard/qa-runs/20261208-dppt-t8-attempt/` (not committed) holds copies of T5's Platinum ROMs and the saves `Pt-W7` (girl, 7 letters) and `Pt-A1` (boy, 1 letter). Diamond and Pearl were not run: they have no `SelectStarter…` macro yet (#777).

A throwaway console built against `ShinyBotHunter.csproj` drove the repo's own code at normal speed over ApiHawk: a real `Bot` with `BizHawkCommandClient` and `BizHawkMemoryClient`, `DpptProfile.CreatePt`, `DpptPointerService.Pt` and `PtStarterHunt.json` as shipped. Each attempt ran `StarterHuntEvent`'s order: after the launch, a read that answers and `LaunchSettleMs`; after that, `SoftReset` and `SoftResetSettleMs`; then `DpptStarterHuntSteps.TakeStarterAsync`; then the shared read (`PokemonStateReader.GetPartyState`, the species check) and `LegalityService`. A second memory client polled the `DpptStateReader` snapshot and the party count every 100 ms, and every command sent to ApiHawk was logged.

### The gates the attempt relies on

Each is the byte the code waits on, and what it read on the emulator in every attempt.

| Gate | Byte | Seen |
|---|---|---|
| The continue missed (empty party) | `Transitioning`: the field system `[0x021C07DC]` or its app slots invalid | On the title screen and through the boot. A continue cut short left the game there; the reader gave `Transitioning` until the stale ran out, all 4 times. |
| Party count, wherever it is read | `[Anchor] + 0xD090`, one byte through the anchor `0x02101D2C` | During the reset the chain reads `OutOfRange` then `NullPointer` (about 0.1 s each); on the title screen, before the save loads, it reads 0. The code reads it only off `Transitioning`, so neither status reaches it. |
| Wait A: free to move on the anchor | `DpptStateReader`'s `FieldFree` (no launched app, map running `FS + 0x68` = 1, no field task, not paused) with the tile at `B + 0xE274` = (342, 113, 854) | Met within one poll of `ContinueGameWithRandom` ending, 22 of 22; the count read 0 there every time. |
| The starter given | The count above goes 0 → 1 | On a `FieldTask` snapshot after the starter choice app closes, about 28 s before the battle opens. |
| Wait B: the macro's check | Launched app overlay 16 (`BattleOverlayId`), so `BattleStarting`, then the count = 1 | The battle app opened 1.96 to 2.01 s after the starter macro ended, with the count 1, 22 of 22. Between the macro's end and the battle, the longest unchanged snapshot was a `FieldTask` of about 1.8 s. |
| Wait C: the starter out | `BattleMenu`: app state 9, battle command 5, menu byte 1 | `BattleStarting` app state 9 stayed unchanged for 10.1 to 10.7 s, then `BattleMenu`, with no press, 22 of 22. That is the longest unchanged snapshot of the attempt; the 90 s `BattleWaitTimeoutMs` covers it. |
| The read | Party slot 1 at `[Anchor] + 0xD094` | Read and decoded on the first try after the 1 s `StarterOnFieldSettleMs`, the chosen species every time. |

### Attempts

| Save | Attempts | Turtwig, Chimchar, Piplup | Wanted species | Legality | Retries |
|---|---|---|---|---|---|
| `Pt-W7` | 11 (the first after the launch) | 4, 4, 3 | 11 of 11 | OK 11 of 11 | 0 |
| `Pt-A1` | 11 (the first after the launch) | 4, 4, 3 | 11 of 11 | OK 11 of 11 | 0 |

- The times line, after the continue: anchor 16.4 to 18.4 s, given 53.1 to 55.4 s, out 64.4 to 66.3 s. A cycle from the reset to the read took 69.5 to 71.3 s.
- The first attempt after a cold launch reached the anchor with no retry on both saves.
- All 22 personality values differ. PKHeX passed every gift starter.
- The command log shows only `SoftReset`, `ContinueGameWithRandom` and the entry's `SelectStarter…` in every attempt. No press was sent after the starter macro.

### FR-15 on the emulator

- **A missed continue, then the retry.** `ContinueGameWithRandom` was cut short with `macro_clear` 1 s after it was sent, as a press during the continue would. The game stayed on the title screen (`Transitioning`). After 10 s the steps logged `the continue missed the anchor tile … Soft reset 1 of 2.`, sent `SoftReset`, waited `SoftResetSettleMs` and sent the continue again. That attempt went on to the wanted Chimchar (`Pt-W7`).
- **Three in a row.** With every continue cut short, the steps soft-reset after the first and second miss and threw `the continue missed the anchor tile (342, 113, 854) 3 times in a row; the game stayed … Transitioning …` after the third, with no third reset (`Pt-A1`).
- **A wait that ran out with the starter unread (wait C).** With `BattleWaitTimeoutMs` set to 3000, the battle-menu wait ran out on `BattleStarting` app state 9: `waited for the battle menu with Piplup out; the game stayed … BattleStarting … AppState = 9 … One Pokémon is in the party and has not been read. Not resetting.` Nothing was pressed after it (`Pt-A1`).
- **The anchor wait with a Pokémon in the party.** `TakeStarterAsync` was run with no reset on a game parked at the battle menu. The continue's presses went into the battle, and once the snapshot stood still for 10 s the steps threw `waited for free to move on the anchor tile (342, 113, 854); the game stayed … BattleMenu … with 1 Pokémon in the party. Not resetting.` Nothing was pressed after it (`Pt-W7`).

### The settles

- **`SoftResetSettleMs` stays 4000.** 4000 ms reached the anchor on every continue sent after a reset that was not cut short: 22 (20 in the cycles, the retry above and the wait C run), none missed. The continue's first press then lands about 240 frames later than the sweep's floor; the copyright screen takes A until it gives way by itself at about frame 1273, so a press up to then costs time and nothing else (corrected by #807: neither it nor the title waits for A for good; see "Gates in place of the settles (#807)"). 500 ms also reached the anchor (2 of 2), but that puts the first A about 23 frames past the copyright floor (frame 571), a margin too thin to adopt from two runs. Note, 2026-12-13: `SoftResetSettleMs` no longer exists. #807 (PR 811) took it out of the DPPt reset on 2026-12-08, and #967 (PR 970) deleted the setting with the RS reset on 2026-12-13; the DPPt reset is gated on two failed `[Anchor]` reads at least 250 ms apart (see "Gates in place of the settles (#807)").
- **`StarterOnFieldSettleMs` stays 1000.** With it the read succeeded on its first try in all 25 reads. Lower values were not tried.
- **Diamond's values were not changed.** Nothing here was run on Diamond, so `DpStarterHunt.json` keeps its own.

## The attempt on the emulator (Diamond and Pearl)

Date: 2026-12-08, tasks #777 and #780 (the Diamond check folded into #777). The rig and run folder of "Diamond and Pearl: one list per gender (T5c)"; every config copy still read `ClockThrottle` true and `Unthrottled` false after its run. T8's throwaway console, on `DpptProfile.CreateDp`, `DpptPointerService.Dp` and `DpStarterHunt.json` as shipped, drove the repo's own `TakeStarterAsync` at normal speed over ApiHawk in `StarterHuntEvent`'s order, each entry with the save's trainer name, gender and rival. A second memory client logged every change of the `DpptStateReader` snapshot and the party count, and every command sent was logged.

### Attempts

| Save | Attempts | Turtwig, Chimchar, Piplup | Wanted species | Legality | Retries |
|---|---|---|---|---|---|
| `D-W7` (girl, 7 letters) | 11 (the first after the launch) | 4, 4, 3 | 11 of 11 | OK 11 of 11 | 0 |
| `D-Gx` (girl, 1 letter) | 11 | 4, 4, 3 | 11 of 11 | OK 11 of 11 | 0 |
| `D-A1` (boy, 1 letter) | 11 | 4, 4, 3 | 11 of 11 | OK 11 of 11 | 0 |
| `D-B7` (boy, 7 letters) | 11 | 4, 4, 3 | 11 of 11 | OK 11 of 11 | 0 |
| `P-W7` (Pearl, girl) | 3 | 1, 1, 1 | 3 of 3 | OK 3 of 3 | 0 |
| `P-A1` (Pearl, boy) | 3 | 1, 1, 1 | 3 of 3 | OK 3 of 3 | 0 |

- The times line, after the continue: anchor 16.2 to 18.0 s, given (the battle open with one Pokémon) 76.7 to 79.6 s, out 87.6 to 90.7 s. A cycle from the reset to the read took 92.6 to 96.4 s.
- The battle app opened 3.07 to 3.20 s after the starter's press list ended, with the count 1. Between the end of the list and the battle the longest unchanged snapshot was 1.6 s.
- `BattleStarting` stayed unchanged for 10.4 to 11.3 s before `BattleMenu`, with no press. That is the longest unchanged snapshot of the attempt; the 60 s `BattleWaitTimeoutMs` covers it.
- All 50 personality values differ; the read succeeded on its first try in all 50. The command log shows only `SoftReset`, `ContinueGameWithRandom` and one press list (the gender's scene and the starter's pick) per attempt; nothing was sent after it.
- Before the layout was split, 22 more attempts with six whole-chain macros on `D-W7` and `D-A1` gave the same: 22 of 22, legal, no retry.

### FR-15 on the emulator (Diamond)

- **A missed continue, then the retry** (`D-W7`, Chimchar). `ContinueGameWithRandom` cut short with `macro_clear` 1 s after it was sent left the game on the title screen (`Transitioning`). After 10 s the steps logged `the continue missed the anchor tile (334, 81, 845) … Soft reset 1 of 2.`, sent `SoftReset`, waited `SoftResetSettleMs` and sent the continue again; that attempt went on to the wanted Chimchar.
- **Three in a row** (`D-A1`, Piplup). With every continue cut short, the steps soft-reset after the first and second miss and threw `the continue missed the anchor tile (334, 81, 845) 3 times in a row; the game stayed … Transitioning …` after the third, with no third reset and nothing pressed after it.

### The settles (`DpStarterHunt.json`)

- **`SoftResetSettleMs` stays 4000.** Every continue sent 4000 ms after a reset that was not cut short reached the anchor: 45 (40 on Diamond, 4 on Pearl, the retry above), none missed; so did the 6 continues sent `LaunchSettleMs` after a launch. Note, 2026-12-13: `SoftResetSettleMs` no longer exists. #807 (PR 811) took it out of the DPPt reset on 2026-12-08, and #967 (PR 970) deleted the setting with the RS reset on 2026-12-13; the DPPt reset is gated on two failed `[Anchor]` reads at least 250 ms apart (see "Gates in place of the settles (#807)").
- **`StarterOnFieldSettleMs` stays 1000.** The read succeeded on its first try in all 51 reads.
- **`BattleWaitTimeoutMs` stays 60000.** The longest unchanged snapshot after the press list is 11.3 s.

## Gates in place of the settles (#807)

Date: 2026-12-08, task #807, M1 of its plan. The rig of T5: `C:\BizHawk-2.11`, sound off, a fresh config copy per instance (its `config.ini` not changed), the NDS clock fixed at `2026-12-10T12:00:00`, unthrottled Lua. The run folder `ShinyBotHunter.Qa/dashboard/qa-runs/20261208-dppt-settle-gates/` (not committed) holds copies of T5's ROMs and the anchor saves `Pt-W7`, `Pt-A1`, `D-W7` and `D-A1`.

**Method.** `m1.lua` logs every frame from 60 frames before the 12-frame `SoftReset` hold to the copyright screen's first taken A: the `DpptStateReader` screen (mirrored in Lua), the status of the `[Anchor]` read (as ApiHawk's chain read gives it: 0 is NullPointer, outside main RAM OutOfRange), the top application's state `[Anchor] + 0x14` and its overlay id `+0x0C`. No other address is read. Frame 0 is the first frame of the hold. The copyright A is found from a savestate: 20 frames with A held 4 and 20 without, taken when the two leave a different top application state; every hit also changed 50 or 51 of the 4 KB blocks of main RAM (T5's rule is 3). Start states: S1 the battle menu with Turtwig out (the shipped press list), S2 free to move on the anchor with an empty party (and S2b, 37 frames later), S3 the title screen left by a continue cut short: S3a 30 frames after the copyright A floor, S3b on the title (state 3), S3c on the continue menu (state 5).

**The reset, frame by frame.** The same on every start state of all four saves (`Pt-A1` as `Pt-W7`, `D-A1` as `D-W7`, frame for frame):

| | Platinum | Diamond |
|---|---|---|
| Before the hold (60 frames) | S1 `BattleMenu`, S2 `FieldFree`, S3 `Transitioning`; `[Anchor]` reads, state 0 on S1 and S2, 1, 3 and 5 on S3a, S3b, S3c | the same |
| First `Transitioning` (S2, S2b / S1) | 45, 44 / 54 | 46, 45 / 54 |
| `Transitioning` from then to the copyright A | every frame, every run | every frame, every run |
| `[Anchor]` not read | 44 or 45 to 204 or 205 (OutOfRange for 8 frames, then NullPointer), 161 frames | 45 or 46 to 184 or 185, 140 frames |
| Then | state 1 (the copyright screen) | state 1 |
| Copyright A, first taken | 571 or 572 | 550 or 551 |

- **The top application's state cannot be the gate from the title.** After the reset it reads only 1, which S3a already reads before it.
- **`Transitioning` would do from S1 and S2 only.** It is never seen in the 60 frames before the hold there and holds from its first frame to the copyright A, but on the title it is there before the reset.
- **The `[Anchor]` read failing does from every start state.** It fails on no frame of the 60 before the hold in all six start states, and from frame 44 to 46 on for 140 (Diamond) or 161 (Platinum) frames after it, from the battle menu, the field and the title alike. That is the gate, one for all start states (owner, 2026-12-08).
- **It is two failed reads in a row.** The title screen restarting by itself (below) also fails the read, for 3 frames each time, on every restart seen (18 of them, on the four saves). The steps read `[Anchor]` (one byte at `[Anchor] + PartySize`, the block the party count already reads) every 250 ms after the reset macro ends and pass on the second failed read in a row. ApiHawk answers a read at a frame; two reads 250 ms apart are at least 3 frames apart while the emulator runs at 12 frames a second or more (15 at full speed), and frames n and n + 3 cannot both fall in a 3-frame stretch. A reset's 140 frames hold at least 9 polls at full speed. No failed pair within 5 s of the macro's end (`ResetStale`) means the reset was not taken, and the steps stop.
- A gate met at about frame 60 to 75 sends `ContinueGame`'s first A at about 606 to 640 (acceptance, below): past the floor + 5 (576 on Platinum, 556 on Diamond) and inside the copyright window (below).

**The cold boot.** From power-on, the first taken A is at frame 522 on Platinum and 500 on Diamond (`emu.framecount()`). Both are under `ContinueGame`'s first wait minus 5 (559 and 539), so a continue sent at the first read that answers lands its first A after the copyright screen is up. With no press, the copyright screen (state 1) runs from frame 156 to 1223 on Platinum and 135 to 1201 on Diamond, then gives way to the opening by itself (`coldend.lua`): the cold window is 522 to 1223 and 500 to 1201.

**The copyright screen does not wait for A for good (M1c).** The window in which `ContinueGame`'s first A is taken on the copyright screen runs from the floor (571 on Platinum, 550 on Diamond, from the hold) to the frame the screen gives way by itself. With no press after the reset, the copyright screen (state 1) gives way to the opening (state 2) by itself: at frame 1273 on `Pt-W7` (from S1; state 1 from 205), and 672 frames after S3a on both games, so at about 1253 on `D-W7`. An A at frame 1812 (`Pt-W7`, from S1) lands in the opening, not on the copyright screen: it is taken (state 2 → 0, `[Anchor]` NullPointer for 3 frames, 0, 2, then the title, state 3, at 1839). So a late first A costs only time up to about 700 frames (11.7 s) after the floor; T8's `SoftResetSettleMs` put it at about 816. Whether `ContinueGame` still reaches the anchor from the opening was not run. The test's state comparison 20 frames after the press read this A as not taken (both runs back at state 2); the frame-by-frame log shows it was.

**The untouched title (2 minutes from each S3 state).** The top application's state cycles with no press, on both games:

| From | Changes, frame: state |
|---|---|
| S3a (copyright) | 672: 2, about 4170: 3, about 4500 to 5050: 4, 0, NullPointer (3 frames), 0, 1, then 2, 3 again |
| S3b (title) | 1830: 5, 1950: 6, 1964: 0, 1966: NullPointer (3 frames), 1969: 0, 1970: 1, about 3037: 2, about 6527: 3, ... |
| S3c (continue menu) | 90: 6, 104: 0, 106: NullPointer (3 frames), 109: 0, 110: 1, about 1177: 2, ... |

With no press the title (state 3) gave way after about 1830 frames, and state 5 to 6 after 120 frames from its start; each time the game started the copyright screen again. Each restart reads `[Anchor]` as NullPointer for 3 frames.

**What the owner decided (2026-12-08).** M1 first stopped on two of the plan's stop rules: the late A of M1c is not taken on the copyright screen, and the title does not sit still (the state cycles, and `[Anchor]` fails for 3 frames at each restart). The owner's answers: the gate is the `[Anchor]` read failing twice in a row, for every start state, and the top application's state is not carried in the snapshot; the late A needs no more work, because the gated continue's first A lands inside the copyright window, which the acceptance runs log; and the launch needs no wait (`AfterLaunchAsync` does nothing on these games), since the cold-boot floor is under the continue's first wait.

### Acceptance at normal speed

T8's throwaway console, on the repo's own `DpptStarterHuntSteps` with `DpStarterHunt.json` and `PtStarterHunt.json` as shipped (no settle keys left), over ApiHawk at normal speed, in `StarterHuntEvent`'s order: the launch, the read that answers, `AfterLaunchAsync`, then per attempt `SoftResetAsync` (not before the first), `TakeStarterAsync`, and the shared read with its species check. Every launch is a cold one on a fresh copy of the anchor save and a fresh throttled config copy (each still read `ClockThrottle` true afterwards). Diamond ran on the two-macro form (the gender's scene, then the pick). `obs.lua`, in the same EmuHawk, logged every change of the `[Anchor]` read and the top application's state with its frame, and the frame count for the console's log.

| Save | Cold launches | Attempts | Turtwig, Chimchar, Piplup | Read on the first try | Legal |
|---|---|---|---|---|---|
| `Pt-W7` (girl) | 3 | 12 | 5, 4, 3 | 12 | 12 |
| `Pt-A1` (boy) | 2 | 10 | 4, 3, 3 | 10 | 10 |
| `D-W7` (girl) | 2 | 10 | 4, 3, 3 | 10 | 10 |
| `D-A1` (boy) | 3 | 12 | 4, 4, 4 | 12 | 12 |

- **The launch.** The read that answers came at frame 2 to 5 after power-on, and the copyright screen was left by the continue's first A at frame 566 to 568 on Platinum and 546 to 550 on Diamond: inside the cold window (522 to 1223, 500 to 1201), 10 launches of 10.
- **The reset.** 36 resets: 34 after an attempt, 2 from the title after a missed continue; the gate passed on every one, 0.80 to 1.09 s after the `SoftReset` macro ended on the 34 the console timed. The copyright screen was then left by the continue's first A 626 to 640 frames after the hold on Platinum and 606 to 620 on Diamond: inside the window (571 to 1273, 550 to about 1253) on all 32 resets with frames. Of the other four, two are the continues cut short on purpose, and on two `obs.lua` had stopped (it lost a write race on its frame file during one `D-A1` launch).
- **The missed continue** (`Pt-W7`, `D-A1`). `ContinueGameWithRandom` cut short 1 s after it was sent left the game on the copyright screen; after 10 s the steps logged `the continue missed the anchor tile … Soft reset 1 of 2.`, reset from the title (the `[Anchor]` gate, from S3), and the next continue's first A landed 640 (Platinum) and 620 (Diamond) frames after the hold; both attempts went on to the wanted starter.
- **The party read.** Slot 1 read the chosen species on the first try in all 44 attempts, at the first `BattleMenu` snapshot with no wait.
- **Times after the continue.** The anchor at 16.5 to 18.4 s on Platinum (T8: 16.4 to 18.4) and 16.1 to 18.1 s on Diamond; the starter out at 64.4 to 66.7 s and 87.4 to 91.7 s. A cycle from the reset to the read took 64.9 to 68.0 s on Platinum and 88.0 to 90.0 s on Diamond (78.7 and 103.9 s with the missed continue).
- All 44 personality values differ.

## Making the save (T7a)

Date: 2026-12-08, task #779 (T7a: Platinum, from Rowan's first box to free to move in the bedroom). The rig of T5: `C:\BizHawk-2.11`, sound off, a fresh config copy per instance (its `config.ini` not changed), the NDS clock fixed at `2026-12-10T12:00:00`. The run folder `ShinyBotHunter.Qa/dashboard/qa-runs/20261208-dppt-t7a-intro/` (not committed) holds a copy of the spike's Platinum ROM; every new game started from power-on with no Save RAM file. `pret/pokeplatinum` was read for the intro (`rowan_intro_app.c`), the text printer (`render_text.c`) and the keyboard (`naming_screen.c`); every value below was then seen on the emulator.

### The intro's bytes

The intro work `W = [[Anchor] + 0x1C]` is RowanIntro's: `+0x0C` its state (the source's `RI_STATE_` values, which match every state seen), `+0x2C` the choice box's state (1 while a yes/no or the rival list waits), `+0x40` the list menu, `+0x84` the gender.

| State | What | Seen |
|---|---|---|
| 2 | Rowan's first box ("Hello there!") | **I0.** The top application's overlay id `[Anchor] + 0x0C` is 49 from the intro's first frame (it is `0xFFFFFFFF` on the title); its state `+0x14` is 1. A B is taken on state 2's first frame. With no save, power-on to state 2 took 941 frames with A every 60 frames on the title (T7c sweeps the title). |
| 7 | ADVENTURE/CONTROL INFO menu | `+0x2C` 1, list cursor 0, 1, 2 under Down, Down |
| 47 | "Touch the button" | the touch at (128, 98) moves it to 48 |
| 67 | Boy or girl | Right: gender 0 → 1 |
| 72 | "All right, so you're a boy/girl?" | the page waits for a press before the yes/no |
| 73 | its yes/no | `+0x2C` 1, list cursor 0 = YES |
| 75, 76, 77 | "Tell me, what is your name?", the keyboard app, the trainer's keyboard | |
| 79, 80 | "Your name is …?", its yes/no | as 72, 73 |
| 90 | The rival list | `+0x2C` 1, list cursor 0 = "New name" |
| 93 | The rival's keyboard | |
| 95, 96 | "His name is …?", its yes/no | as 72, 73 |
| 109 | Leaving | then the news screen and the bedroom |

**How the intro's text runs** (`render_text.c`, seen): every page prints at the default speed, 4 frames a character. A new A or B while it prints sets the printer's speed-up; then, while A or B is held, it prints a character a frame. A page that ends waits for a new press. Each message ends by itself after its last page (`RowanIntro_DisplayMessage` with `endEarly`), so the intro's state is the only thing that tells messages apart; pages have no byte of their own outside the printer. T5's test (any press that changes 3 blocks counts as taken) takes every press during printing, so a sweep with it gives a B every 4 frames whose count follows the name's length. **The sweeps here hold B instead:** a taken B is held until the printer reports the page waiting (or gone), then released; the next press is tested from the next frame. Each page then costs one press whatever the name's length, and the macro's hold is the swept hold + 5. The printer is read by the sweep only (task → `+0x10` → printer, `+0x28` state: 1, 2, 3 waiting); no code gates on it (#804).

**The coarse search** (orchestrator, 2026-12-08): the girl 1-letter and boy 7-letter sweeps probed every 8 frames (X = 8) from each gap's start, went back to the last probe not taken, tested frame by frame to the first taken frame, and checked that frame and the next 8 were taken. No gap fell back to a frame-by-frame sweep. Stretch 1, the questions and the girl 7-letter and boy 1-letter sweeps were frame by frame (they ran before the note); the second sweep of stretch 11 (below) used X = 8 on all four entries, again with no fallback. All sweeps had finished before the owner's later notes (step 15, then 15/5/1 with a 15-frame verify); none was redone, and no sweep ran after them.

### The state presses (G1 to G4)

Each press was made at its earliest taken frame; "after" is from the press's first held frame.

| | Press | Its byte | Seen |
|---|---|---|---|
| G1 | Right at 67 (girl) | gender 0 → 1 | after 4 frames |
| G1 | A at 67 | state leaves 67 (70 girl, 68 boy) | after 4 frames |
| G2 | The question (72, 79, 95) | — | **Needs a press.** Its page waits for a new press after printing; the yes/no comes only after it. B there before the yes/no is up answers No: a B at state 73 with `+0x2C` still 0 took the game to 74 (`RI_STATE_GENDR_REPEAT`) and back to the gender text. So the question is a macro, `NewGameQuestion`: one B, after the page has printed, never during it. |
| G2 | The yes/no comes up | `+0x2C` 0 → 1 at 73, 80, 96 | 11 frames after the question's B; the list cursor reads 0 (YES, the default: A there goes on to 75, 81, 97) |
| G3 | A on YES | state leaves 73 (→ 75), 80 (→ 81), 96 (→ 97) | after 4 frames, taken on the first frame `+0x2C` is 1 |
| G4 | A on "New name" (90) | state → 93 (through 91, 92) | after 4 frames; `[NameScreen]` is the same static for the rival's keyboard |
| R6 | B on the rival list | — | changes no block (0); the list waits |

The question's page, frames from the intro leaving the state before (the gate) to the frame its B is first taken:

| Question | Girl, 7 letters | Boy, 1 letter | Girl, 1 letter | Boy, 7 letters |
|---|---|---|---|---|
| 72 (gender) | 154 | 150 | 154 | 150 |
| 79 (name) | 100 | 76 | 76 | 100 |
| 95 (rival) | 183 | 159 | 159 | 183 |

One macro serves the three: `W.188;H.B.4`, the latest (183) + 5. A late B is safe there (the page waits); an early one cannot happen.

### The keyboard (N1 to N3)

The name screen's work (`naming_screen.c`'s `NamingScreen`, matching the research's offsets): `+0x1C`/`+0x20` cursor, `+0x3A` the keys with row 0 (the buttons) first, so row 1 at `+0x54`, `+0xD8` the name, `+0x158` its length.

- **N1, the bytes and the drop windows.** Every press's byte changes on its last held frame (4 frames after its first): the cursor, the length, the page's keys (Select), the cursor on OK (Start). The keyboard takes no press until 44 frames after it is first seen empty (the trainer's) and 54 frames (the rival's); after a Select, none for 24 frames while the keys slide in; the same key again only after 2 frames released; after an A, after a different direction, or after Start, at once. **The first press on a new keyboard only shows the cursor** (`buttonInputIsTransition`), except Start, which moves the cursor to OK as well; so the code's first press is Start. The code puts these waits + 5 in front of the press (`W.59;`, `W.29;`, `W.7;`). A frame replay of the code's order with no lateness and no same-key wait had 68 presses dropped (each shown by the unchanged cursor and sent once more, none doubled); with the waits, 0.
- **The rival's work reads all zero for its first 16 frames**, cursor (0, 0) and length 0 included. The code waits for the keyboard set up: length 0, cursor (0, 1), and row 1 starting with A (`0x012B`).
- **N2, empty cells.** Rows 1 to 5 have none: the cells without a letter hold a space key, and the cursor stops on them like any other. Only row 0 has skip cells (columns 6 and 7), where the cursor jumps on; the code never moves through row 0 except by Start.
- **N3, OK.** Start puts the cursor on (12, 0) after 4 frames. With the seventh letter in, the game puts it there by itself 16 frames after the length reads 7. A on OK: the state leaves 77 (→ 78) or 93 (→ 94) 80 frames after the press, as the screen fades: the slowest byte of any press here, so the code's drop window is 2 s.

### The sweeps

From I0 (stretch 1) and from each gate (the intro leaving 73, 80, 96), for a girl and a boy, each with 1-letter (`q`, `K`) and 7-letter (`Wilma7X`, `Bo4Gary`) names; the names make the keyboard switch pages (lower case, a digit on the lower page, back to UPPER). Gap is from the previous release (the first from the gate), hold is the frames B was held.

| Stretch | Presses (gap / hold) | Differs |
|---|---|---|
| 1, I0 → 67 | 24 B pages, Down, Down, A, the touch; 1622 frames | no name printed |
| 4, 73 left → keyboard | 0/28, 1/4 | nothing |
| 7, 80 left → rival list | 75/21 or 75/27, 1/23, 1/51, 1/4, 80/26, 2/4 | the first hold: 21 with 1 letter, 27 with 7 |
| 11, 96 left → bedroom | 137/34 or 137/40, 2/59, 1/62, 2/73, 1/33, 1/45, 1/4, 1117/4, 124/62, 2/50, 2/4, 2/44 | the first hold: 34 or 40 |

Stretch 1, press by press (`sw1h.log`, swept frame by frame). The gap is from the end of the previous press; the first is from state 2's first frame, the macro's gate, where B was taken at once (the sweep started 103 frames earlier, at state 0). B's hold is the swept one; Down, A and the touch keep fixed holds of 4, 4 and 8 frames. The YAML is each gap + 5 and each B hold + 5.

| # | Press | Gap | Hold | YAML |
|---|---|---|---|---|
| 1 | B | 0 | 45 | `W.5;H.B.50` |
| 2 | B | 1 | 35 | `W.6;H.B.40` |
| 3 | B | 1 | 4 | `W.6;H.B.9` |
| 4 | B | 135 | 20 | `W.140;H.B.25` |
| 5 | B | 2 | 56 | `W.7;H.B.61` |
| 6 | B | 2 | 56 | `W.7;H.B.61` |
| 7 | B | 2 | 57 | `W.7;H.B.62` |
| 8 | B | 1 | 4 | `W.6;H.B.9` |
| 9 | Down | 33 | 4 (fixed) | `W.38;H.Down.4` |
| 10 | Down | 1 | 4 (fixed) | `W.6;H.Down.4` |
| 11 | A | 0 | 4 (fixed) | `W.5;H.A.4` |
| 12 | B | 24 | 63 | `W.29;H.B.68` |
| 13 | B | 1 | 4 | `W.6;H.B.9` |
| 14 | B | 32 | 28 | `W.37;H.B.33` |
| 15 | B | 2 | 68 | `W.7;H.B.73` |
| 16 | Touch | 2 | 8 (fixed) | `W.7;S.128.98.8` |
| 17 | B | 202 | 46 | `W.207;H.B.51` |
| 18 | B | 2 | 50 | `W.7;H.B.55` |
| 19 | B | 2 | 22 | `W.7;H.B.27` |
| 20 | B | 2 | 53 | `W.7;H.B.58` |
| 21 | B | 1 | 31 | `W.6;H.B.36` |
| 22 | B | 1 | 16 | `W.6;H.B.21` |
| 23 | B | 2 | 61 | `W.7;H.B.66` |
| 24 | B | 1 | 4 | `W.6;H.B.9` |
| 25 | B | 102 | 57 | `W.107;H.B.62` |
| 26 | B | 1 | 4 | `W.6;H.B.9` |
| 27 | B | 118 | 35 | `W.123;H.B.40` |
| 28 | B | 1 | 4 | `W.6;H.B.9` |

- **No stretch differs by gender, and within each the 1- and 7-letter sweeps have the same press count.** One list per stretch: the latest gap + 5 and the longest hold + 5.
- Stretch 11's last B is on the news screen after the intro ("That was the comment left by Prof. Rowan…", `shots/x11_77.png`), 1117 frames after the last page. Without it the game stayed off the field for 6000 frames; with it, free to move at 1698.
- **Free to move in the bedroom is not the end at first.** The player appears on (415, 4, 6) and the `DpptStateReader` snapshot reads `FieldFree` for 2 frames; then a field script starts the TV ("That concludes our special program…", four pages, waiting function `0x02040015`). The first sweeps stopped at those 2 frames, and so did 9 of 12 first normal-speed runs, whose read happened to fall in them; the other 3 stopped on the TV's message after the 10 s stale (`FieldTask`, the script task, `Native = 0x02040015`). Stretch 11 was swept again to free to move that holds for 600 frames: four more pages (the last four rows of the list), the same on all four entries. No yes/no is in the TV's text (`shots/w_g7_s11_9.png` to `_12.png`).
- Every sweep ended free to move for good on (415, 4, 6), and the save data in memory (`[FS + 0x0C] + 0x14`) read the entry's trainer name, gender and rival.

```
NewGameIntroToGender  W.5;H.B.50;W.6;H.B.40;W.6;H.B.9;W.140;H.B.25;W.7;H.B.61;W.7;H.B.61;W.7;H.B.62;W.6;H.B.9;W.38;H.Down.4;
                      W.6;H.Down.4;W.5;H.A.4;W.29;H.B.68;W.6;H.B.9;W.37;H.B.33;W.7;H.B.73;W.7;S.128.98.8;W.207;H.B.51;W.7;H.B.55;
                      W.7;H.B.27;W.7;H.B.58;W.6;H.B.36;W.6;H.B.21;W.7;H.B.66;W.6;H.B.9;W.107;H.B.62;W.6;H.B.9;W.123;H.B.40;W.6;H.B.9
NewGameQuestion       W.188;H.B.4
NewGameGenderToName   W.5;H.B.33;W.6;H.B.9
NewGameNameToRival    W.80;H.B.32;W.6;H.B.28;W.6;H.B.56;W.6;H.B.9;W.85;H.B.31;W.7;H.B.9
NewGameRivalToBedroom W.142;H.B.45;W.7;H.B.64;W.6;H.B.67;W.7;H.B.78;W.6;H.B.38;W.6;H.B.50;W.6;H.B.9;W.1122;H.B.9;
                      W.129;H.B.67;W.7;H.B.55;W.7;H.B.9;W.7;H.B.49
```

A late press is safe in all of them: a held B that starts after its page has printed advances it instead, and the run only gets ahead of the sweep, never behind it, so at worst a last B lands on the stretch's end screen, where B does nothing (the boy or girl choice, the empty keyboard, the rival list, the field). The yes/no answers are never inside a macro.

### Frame replays

`rp.lua` plays the code's order in Lua, unthrottled, from the I0 savestate: the YAML's strings, every state press gated on its byte as `DpptNewGame` gates it, the keyboard's waits, and L idle frames between each gate being met and the next send. End: the first free to move on map 415, which must then hold for 600 frames, and the names read back. Frames below are from I0 to that first free to move.

| L | Girl, `Wilma7X` / `Bo4Gary` | Boy, `q` / `K` | Girl, `q` / `K` | Boy, `Wilma7X` / `Bo4Gary` |
|---|---|---|---|---|
| 0 | 6541 | 5621 | 5625 | 6537 |
| 8 | 7589 | 5965 | 5977 | 7577 |
| 15 | 8505 | 6261 | 6281 | 8485 |
| 30 | 10471 | 6911 | 6945 | 10437 |

16 of 16: every replay read back its own names and gender; no press was dropped or sent twice. An earlier replay of the code's order without the same-key wait (L = 0) had 68 presses dropped and sent once more, each proven by the unchanged cursor; that is why `W.7;` is there.

### Acceptance at normal speed

A throwaway console built against `ShinyBotHunter.csproj` ran the repo's own `DpptNewGame.PlayToBedroomAsync` over ApiHawk at normal speed (a real `Bot` with `BizHawkCommandClient` and `BizHawkMemoryClient`, `DpptProfile.CreatePt`, `DpptPointerService.Pt`), each run a new EmuHawk started from the I0 savestate with a fresh throttled config copy (every copy still read `ClockThrottle` true afterwards). After it returned, the snapshot was polled for 10 s more and had to read `FieldFree` every time, and the save data in memory had to read the entry's trainer name, gender and rival.

| Entry | Names (trainer / rival) | Runs | Passed | Time, Rowan's first box to free to move |
|---|---|---|---|---|
| Girl, 7 letters | `Wilma7X` / `Bo4Gary` (2), `pQ3rStu` / `Lin8Ray` (1) | 3 | 3 | 111.5 to 112.8 s |
| Boy, 7 letters | the same | 3 | 3 | 111.5 to 112.8 s |
| Girl, 1 letter | `q` / `K` (2), `z` / `7` (1) | 3 | 3 | 94.4 to 94.8 s |
| Boy, 1 letter | the same | 3 | 3 | 94.3 to 94.7 s |

- 12 of 12; every name, gender and rival read back equal to the entry's. No press was dropped or sent again (the command log: 41 to 131 sends a run), and no letter was doubled or lost.
- The names switch pages: lower case after UPPER and back (`Wilma7X`, `pQ3rStu`), a digit on the lower page, a rival that is one digit (`7`).
- The first set of 12 runs, with the stretch-11 macro that ended at the 2-frame `FieldFree`, is what found the TV (above): 9 returned on those 2 frames and 3 stopped on the TV's message after 10 s, naming the script and its waiting function.
- For NFR-2 (T7c's sum): the intro takes 94 to 113 s at normal speed.

## Making the save on Diamond and Pearl (T7b)

Date: 2026-12-09, task #809: T7a's method on Diamond, then the same YAML on Pearl. The rig is T7a's:
- `C:\BizHawk-2.11`, sound off, a fresh config copy per instance; its `config.ini` was not changed (md5 the same before and after).
- The NDS clock fixed at `2026-12-10T12:00:00`.
- The run folder `ShinyBotHunter.Qa/dashboard/qa-runs/20261209-dp-t7b-intro/` (not committed) holds copies of the spike's Diamond and Pearl ROMs.
- Every new game started from power-on with no Save RAM file.

### What is the same as Platinum

Seen on Diamond, every value in `DpptNewGame` holds:
- **The intro work and its states.** `W = [[Anchor] + 0x1C]`: `+0x0C` state, `+0x2C` waiting, list cursor `[W + 0x40] + 0x2E`, `+0x84` gender. The states match Platinum's from power-on: 0, 1, 2, … 7, 41 … 47, 52 … 67; after A at 67, 70 (girl) or 68 (boy); then 72, 73, 75, 77, 78, 79, 80, 81, 84, 88, 90, 93, 94, 95, 96, 97, 101, 109. State 2 (Rowan's first box, I0) comes at frame 891 after power-on on both Diamond and Pearl.
- **G1 to G4.**
  - Right at 67 moves the gender 0 → 1 after 4 frames.
  - A at 67, 73, 80, 96 and on "New name" moves the state after 4 frames.
  - Each question needs one B after its page has printed; the yes/no comes up 11 frames after it, with the cursor on YES.
  - B on the rival list changes nothing.
- **The keyboard.**
  - `[NameScreen]` at `0x021C5C54` has the same layout for the trainer's keyboard and the rival's.
  - With the seventh letter in, the cursor reaches OK by itself after 16 frames.
  - A on OK leaves 77 or 93 after 80 frames.
  - Select takes 24 frames, and the same key again 2 frames.
  - The first press is taken 44 frames after the trainer's keyboard is first seen empty and 48 after the rival's (Platinum 44 and 54; `W.59;` covers both).
- **The bedroom.** Free to move on (415, 4, 6) reads `FieldFree` for 2 frames, then the TV's script starts; the last four B of `NewGameRivalToBedroom` are its four pages. Diamond's rival visit to the bedroom ("Where the games differ", "before the player has control") is not in this stretch: the presses after the news screen are the TV's four pages, as on Platinum, and free to move then held 600 frames. Where his visit comes is for T7c's walk (W1).
- **Pearl.** The intro states came at the same frames as Diamond's from power-on (`explore_p.log`, state 67 at frame 4366 on both), and the frame replays below ended on the same frames.

### What differs from Platinum

- **The top application's overlay id** during the intro is 59 (`0x3B`), against Platinum's 49. `DpptNewGame` does not read it.
- **B at state 47** ("Touch the button") goes to state 49, a "not that button" page, and back to 47. The macro presses no B there; the touch is pressed at 47.
- **After an A, the keyboard drops a press of another key for 16 frames**: Select, Down, Right, Up and Start after an A were each first taken 16 frames after the A's release, on all four sweeps. Platinum takes them at once.
  - A frame replay of the code's order without a wait there dropped 2 (1-letter names) or 12 (7-letter names) presses per run at L = 0 and 8, and 0 to 5 at L = 15. Each was shown by the unchanged cursor or keys and sent once more; none was doubled.
  - **Change (the only code change):** `DpptPointerService.NameScreenIgnoresAfterA`, 16 on Diamond and Pearl and 0 on Platinum. `DpptNewGame` puts `W.21;` (16 + 5) in front of a key other than A that follows an A, and nothing on Platinum, so Platinum's presses are unchanged.
- **Stretch 1** differs at five presses (below): 14, 15, 16, 17 and 27.
- **Stretch 11** differs at the TV's first page: gap 121 and hold 67 (Platinum 124 and 62), and the next gap is 1 (Platinum 2).

### Method: 15/5/1

Every gap of every macro was found by the owner's three passes:
1. From the savestate after the previous press, probe every 15 frames until one is taken.
2. From the last 15-step probe not taken, probe every 5 frames until one is taken.
3. From the last 5-step probe not taken, go frame by frame to the first taken frame.

The found frame and the next 15 must all be taken.
- **Where the verify failed** (coordinator's rule, 2026-12-09): forward frame by frame from the first frame not taken, to the first run of 16 taken frames; its first frame is the gap's value. Frames before the found frame are not swept.
- **Taken**: T5's test (3 or more 4 KB blocks of main RAM differ 20 frames on, with and without the press), as in T7a. A question's B counts as taken only once the page waits (the text printer, read by the sweep only).
- **B is held** while a page prints and released when it waits, as in T7a, so each page is one press whatever the name's length.
- **Where the verify failed** (both in stretch 1, the only gaps that did):

| Press | Found (gap) | Not taken | Stable from (gap, the value used) |
|---|---|---|---|
| 14, B | 697 (36) | 698 | 699 (38) |
| 27, B | 1609 (118) | 1620 | 1623 (132) |

  An earlier sweep of stretch 1 under the first fallback rule (the whole gap swept frame by frame, `sw1_d_firstfallback.log`) gave gaps 32 and 118 there: the taken frames before the stable run come and go.
- **The other fallbacks were stretch ends.** The stretch ended between two probes, and its last gap was swept frame by frame to the end to show that no press is taken before it. This happened at the end of every stretch and question.

### The sweeps

From I0 (stretch 1, `sw1_d.log`) and from each gate (`chain_g7.log`, `chain_b1.log`, `chain_g1.log`, `chain_b7.log`):
- a girl and a boy, each with 7-letter (`Wilma7X` / `Bo4Gary`) and 1-letter (`q` / `K`) names;
- the 7-letter names switch pages (lower case, a digit on the lower page, back to UPPER).

Gap is from the previous release (the first from the gate); hold is the frames B was held.

| Stretch | Presses (gap / hold) | Differs |
|---|---|---|
| 1, I0 → 67 | 28 presses, below | no name printed |
| Questions 72, 79, 95 | one B at 154 / 150, 100 / 76, 183 / 159 from the gate | girl / boy at 72; 7 / 1 letters at 79 and 95; as on Platinum |
| 4, 73 left → keyboard | 0/28, 1/4 | nothing |
| 7, 80 left → rival list | 75/27 or 75/21, 1/23, 1/51, 1/4, 80/26, 2/4 | the first hold: 27 with 7 letters, 21 with 1 |
| 11, 96 left → bedroom | 137/40 or 137/34, 2/59, 1/62, 2/73, 1/33, 1/45, 1/4, 1117/4, 121/67, 1/50, 2/4, 2/44 | the first hold: 40 or 34 |

- **No stretch differs by gender**, and within each the 1- and 7-letter sweeps have the same press count. One list per stretch: the latest gap + 5 and the longest hold + 5.
- Free to move for good (600 frames, then read back) came at frame 3305 (boy, 1 letter), 3313 (girl, 1), 4113 (boy, 7) and 4121 (girl, 7) from the gender choice.
- All four read back their own trainer name, gender and rival from the save data in memory (`[FS + 0x0C] + 0x214`: name `+0x64`, gender `+0x7C`, rival `+0x25A8`).

Stretch 1, press by press. The gap is from the end of the previous press; the first is from state 2's first frame, where B is taken at once. Down, A and the touch keep fixed holds of 4, 4 and 8 frames. "Pt" gives Platinum's gap/hold where it differs.

| # | Press | Gap | Hold | YAML | Pt |
|---|---|---|---|---|---|
| 1 | B | 0 | 45 | `W.5;H.B.50` | |
| 2 | B | 1 | 35 | `W.6;H.B.40` | |
| 3 | B | 1 | 4 | `W.6;H.B.9` | |
| 4 | B | 135 | 20 | `W.140;H.B.25` | |
| 5 | B | 2 | 56 | `W.7;H.B.61` | |
| 6 | B | 2 | 56 | `W.7;H.B.61` | |
| 7 | B | 2 | 57 | `W.7;H.B.62` | |
| 8 | B | 1 | 4 | `W.6;H.B.9` | |
| 9 | Down | 33 | 4 | `W.38;H.Down.4` | |
| 10 | Down | 1 | 4 | `W.6;H.Down.4` | |
| 11 | A | 0 | 4 | `W.5;H.A.4` | |
| 12 | B | 24 | 63 | `W.29;H.B.68` | |
| 13 | B | 1 | 4 | `W.6;H.B.9` | |
| 14 | B | 38 (verify failed, above) | 26 | `W.43;H.B.31` | 32/28 |
| 15 | B | 2 | 67 | `W.7;H.B.72` | 2/68 |
| 16 | Touch | 3 | 8 | `W.8;S.128.98.8` | 2 |
| 17 | B | 228 | 46 | `W.233;H.B.51` | 202/46 |
| 18 | B | 2 | 50 | `W.7;H.B.55` | |
| 19 | B | 2 | 22 | `W.7;H.B.27` | |
| 20 | B | 2 | 53 | `W.7;H.B.58` | |
| 21 | B | 1 | 31 | `W.6;H.B.36` | |
| 22 | B | 1 | 16 | `W.6;H.B.21` | |
| 23 | B | 2 | 61 | `W.7;H.B.66` | |
| 24 | B | 1 | 4 | `W.6;H.B.9` | |
| 25 | B | 102 | 57 | `W.107;H.B.62` | |
| 26 | B | 1 | 4 | `W.6;H.B.9` | |
| 27 | B | 132 (verify failed, above) | 31 | `W.137;H.B.36` | 118/35 |
| 28 | B | 1 | 4 | `W.6;H.B.9` | |

The macros (`Macro/Configs/DP/`); `NewGameQuestion`, `NewGameGenderToName` and `NewGameNameToRival` are Platinum's strings:

```
NewGameIntroToGender  W.5;H.B.50;W.6;H.B.40;W.6;H.B.9;W.140;H.B.25;W.7;H.B.61;W.7;H.B.61;W.7;H.B.62;W.6;H.B.9;W.38;H.Down.4;
                      W.6;H.Down.4;W.5;H.A.4;W.29;H.B.68;W.6;H.B.9;W.43;H.B.31;W.7;H.B.72;W.8;S.128.98.8;W.233;H.B.51;W.7;H.B.55;
                      W.7;H.B.27;W.7;H.B.58;W.6;H.B.36;W.6;H.B.21;W.7;H.B.66;W.6;H.B.9;W.107;H.B.62;W.6;H.B.9;W.137;H.B.36;W.6;H.B.9
NewGameQuestion       W.188;H.B.4
NewGameGenderToName   W.5;H.B.33;W.6;H.B.9
NewGameNameToRival    W.80;H.B.32;W.6;H.B.28;W.6;H.B.56;W.6;H.B.9;W.85;H.B.31;W.7;H.B.9
NewGameRivalToBedroom W.142;H.B.45;W.7;H.B.64;W.6;H.B.67;W.7;H.B.78;W.6;H.B.38;W.6;H.B.50;W.6;H.B.9;W.1122;H.B.9;
                      W.126;H.B.72;W.6;H.B.55;W.7;H.B.9;W.7;H.B.49
```

### Frame replays

`rp.lua`, as in T7a: the code's order in Lua, unthrottled, from the I0 savestate. It plays the YAML's strings, gates every state press on its byte, plays the keyboard's waits (with `W.21;` after an A), and leaves L idle frames between each gate being met and the next send. The end is the first free to move on map 415; it must then hold for 600 frames, and the names are read back. Frames are from I0 to that first free to move.

| L | Girl, `Wilma7X` / `Bo4Gary` | Boy, `q` / `K` | Girl, `q` / `K` | Boy, `Wilma7X` / `Bo4Gary` |
|---|---|---|---|---|
| 0 | 7436 | 6306 | 6310 | 7432 |
| 8 | 8484 | 6650 | 6662 | 8472 |
| 15 | 9400 | 6948 | 6968 | 9380 |
| 30 | 11366 | 7596 | 7630 | 11332 |

- **Diamond:** 16 of 16 read back their own names and gender; no press was dropped or sent twice.
- **Pearl** (from its own I0 savestate, `rp_p.log`): L = 0 and 15 on the four entries, 8 of 8. Each ended on the same frame as Diamond's.
- The first replay, without the wait after an A, is under "What differs from Platinum" (`rp_d_a.log`, `rp_d_b.log`). Its 16 runs also all reached the bedroom with the right names, at the cost of the resends.

### Acceptance at normal speed

T7a's throwaway console, switched to `DpptProfile.CreateDp` and `DpptPointerService.Dp`, ran the repo's own `DpptNewGame.PlayToBedroomAsync` over ApiHawk at normal speed.
- Each run was a new EmuHawk, started from its game's I0 savestate with a fresh throttled config copy. Every copy still read `ClockThrottle` true afterwards.
- After the method returned, the snapshot was polled for 10 s and had to read `FieldFree` every time.
- The save data in memory then had to read the entry's trainer name, gender and rival.

| Game | Entry | Names (trainer / rival) | Runs | Passed | Time, Rowan's first box to free to move |
|---|---|---|---|---|---|
| Diamond | Girl, 7 letters | `Wilma7X` / `Bo4Gary` (2), `pQ3rStu` / `Lin8Ray` (1) | 3 | 3 | 116.4 to 117.8 s |
| Diamond | Boy, 7 letters | the same | 3 | 3 | 116.4 to 117.7 s |
| Diamond | Girl, 1 letter | `q` / `K` (2), `z` / `7` (1) | 3 | 3 | 95.8 to 96.2 s |
| Diamond | Boy, 1 letter | the same | 3 | 3 | 95.6 to 96.2 s |
| Pearl | Girl, 7 letters | `Wilma7X` / `Bo4Gary` | 1 | 1 | 116.5 s |
| Pearl | Boy, 7 letters | `Wilma7X` / `Bo4Gary` | 1 | 1 | 116.5 s |
| Pearl | Girl, 1 letter | `q` / `K` | 1 | 1 | 96.2 s |
| Pearl | Boy, 1 letter | `q` / `K` | 1 | 1 | 96.1 s |

- 16 of 16. Every name, gender and rival read back equal to the entry's.
- No press was dropped or sent again: the command log shows 41 to 131 sends a run and no resend line. No letter was doubled or lost.
- Pearl ran with Diamond's YAML and table unchanged.
- For NFR-2 (T7c's sum): Diamond and Pearl's intro takes 96 to 118 s at normal speed. That is about 1.5 s more than Platinum's with 1-letter names and 5 s more with 7-letter names, most of it the `W.21;` after each letter's A.

## Making the save: title, fast text, walk, first save (T7c)

Date: 2026-12-09, task #810. The rig of T7a and T7b:
- `C:\BizHawk-2.11`, sound off, a fresh config copy per instance; its `config.ini` was not changed (md5 the same before and after).
- The NDS clock fixed at `2026-12-10T12:00:00`.
- The run folder `ShinyBotHunter.Qa/dashboard/qa-runs/20261209-dppt-t7c-save/` (not committed) holds copies of the Platinum, Diamond and Pearl ROMs and of T7a's and T7b's savestates at the intro's stretch 11.
- Every power-on ran with an empty Save RAM folder of the run folder's own.

**Method: 15/5/1**, as in T7b, for every gap and every hold into a warp:
1. From the savestate after the previous press, probe every 15 frames (or a hold 15 frames longer) until a probe is taken.
2. From the last 15-step probe not taken, every 5 until one is taken.
3. From the last 5-step probe not taken, every frame to the first taken one.

The found value and the next 15 must all be taken; where one was not, the value used is the first of 16 taken in a row from the first not taken (named below where it happened). A stretch that ended between two probes was swept frame by frame to its end, to show no press is taken before it.

### The title with no save (T1)

From power-on (`emu.framecount()` 1, as the read that answers after a launch counts it), with no Save RAM file. **Taken** here is not T5's block test: a press during the boot changes RAM but nothing on screen (spike, frame 56). A press counts as taken when the top application's key 20 frames on differs with and without it: the `[Anchor]` read, the overlay id at `[Anchor] + 0x0C`, the state at `+ 0x14`, and the intro's state once the intro is on top.

| | Platinum | Diamond | Pearl |
|---|---|---|---|
| `[Anchor]` reads, state 1 (copyright) | 133, 135 | 105, 107 | 105, 107 |
| A on the copyright screen, first taken (state 1 → 0) | 499 | 470 | 470 |
| The title (state 3) after that A | 527 | 495 | 495 |
| A on the title, first taken (state 3 → 4), gap from the first A's release | 82 | 79 | 79 |
| Rowan's intro on top (overlay `0x49` = 73 / `0x3B` = 59) | 763 | 742 | 742 |
| Intro state 2 (I0) | 867 | 845 | 845 |

- **The boot with no save is earlier than with one.** #807 saw the copyright screen from 156 (Platinum) and 135 (Diamond), and its first A at 522 and 500, on games with a save; with none, everything is 23 (Platinum) and 30 (Diamond) frames earlier.
- **No press is taken between the title's A and the intro**, swept frame by frame to the intro's first frame on all three games. The intro then reaches state 2 by itself, 104 and 103 frames later, which `DpptNewGame` already waits for.
- **The verify passed** for both presses on all three games: every frame from the found one to 15 later was taken.
- **The demo cannot catch the last press.** Left alone after the copyright A, the title stays at state 3 until 2387 (Platinum) and 2355 (Diamond, Pearl), then the opening demo restarts the copyright screen. The title A lands about 1700 frames before that.
- **The overlay id on Platinum is 73 (`0x49`).** T7a's "49" for Platinum is that id in hex; Diamond and Pearl's 59 is decimal (`0x3B`).
- **The macro starts at the read that answers**, and that read can come at frame 0. #807 saw it at frame 2 to 5, and the first lists here (`W.473`, `W.502`) counted from frame 2. The acceptance runs' observer, which logs the top application's state each frame, put the copyright A of two Diamond and Pearl runs at frame 472 (the `[Anchor]` read failing 4 frames after the A, as in the sweep): the macro had started at frame 0, 2 frames above the floor instead of 5. The first wait is therefore the first A's frame from power-on + 5; the second is the gap + 5. Diamond and Pearl share the list (the same frames):

```
DP  NewGameTitle  W.475;H.A.4;W.84;H.A.4
Pt  NewGameTitle  W.504;H.A.4;W.87;H.A.4
```

- Across the acceptance runs the macro started at frame 0 to 12: the copyright A came at 472 to 480 on Diamond and Pearl (480 with the final list) and at 503 to 513 on Platinum, all inside the copyright window (470 to 1172 and 499 to 1201: with no press the copyright screen gives way to the opening by itself at 1172 and 1201).

The code then waits for the intro on top (`DpptPointerService.IntroOverlayId`); a stale names the top application's overlay id and state. On the title the work under `[Anchor] + 0x1C` reads 0 or a pointer at `+0x0C`, never 2, but the overlay is the byte that tells the intro from the title.

### Fast text (O1)

From free to move in the bedroom, every press made at its earliest frame and every byte that changed logged frame by frame. `pret/pokeplatinum`'s `options_menu.c` gave Platinum's layout; Diamond's matched it byte for byte where it was read.

| | Diamond and Pearl | Platinum |
|---|---|---|
| Start menu before the first battle | `2,3,4,5,6`: OPTIONS (5) is the fourth row | the same |
| A on OPTIONS | the options app (overlay 60) is the launched app 12 frames later | overlay 74, 12 frames later |
| The options' work | `W = [[[FS] + 4] + 0x1C]`, the launched app's work | the same |
| `W + 0x04`, its state | 1, then 2 (taking input) 55 frames after the A | 2 after 56 frames |
| Right on TEXT SPEED | `W + 0x5E` 1 → 2 after 4 frames; the save data's options byte is unchanged until the app closes | `W + 0x5E` 1 → 2 after 4 frames, and the save data's options byte too |
| The close | Up: the cursor, bits 2 to 4 of `W + 0x10`, 0 → 6 (CONFIRM) after 4 frames; A: the state 2 → 3 after 4 frames, then the app closes | B: the state 2 → 3 → 4 ("Switch to the selected settings?"), 5 after 38 frames (the yes/no takes input, YES first); A: 5 → 7 after 4 frames, then the app closes |
| After the close | the start menu, cursor 3, taking input again 85 frames after the A | the same after 88 or 89 frames |
| The proof | the save data's options byte `[FS + 0x0C] + 0x274` reads 2 | `[FS + 0x0C] + 0x78` reads 2 |
| B on the start menu | free to move at the end of the hold | the same |

- **Every options press has a byte**, and every byte changes on the press's last held frame, so the drop window is the steps' 1 s. Each press was taken on the first frame its gate allowed (Right on the frame the state reads 2).
- The options' offsets are the same on both games, so they are constants in `DpptStarterHuntSteps`. The options byte in the save data differs, so it is `DpptPointerService.OptionsOffset` (the general block's body, `0x214` and `0x14`, plus the options' `0x60` and `0x64` of "Save file").
- Down presses on the start menu need a frame released between them (E2): in the first Lua pass a Down held straight after a confirmed Down was one long hold. The bot's presses are separate macros, which release the key between them.
- Gated this way on all eight bedroom states (two games, girl and boy, 1- and 7-letter names): the options byte read 2 after every close, and free to move came at the end of the B.

### The walk (W1)

From free to move in the bedroom with fast text set, to the anchor tile. `walkx.lua` first walked the spike's route with every script's text pressed through, to find where each script starts; then `wsweep.lua` swept it for a girl and a boy, each with 7-letter (`Wilma7X` / `Bo4Gary`) and 1-letter (`q` / `K`) names, the four bedroom states T7a and T7b's intros end in.

- **M moves** are ApiHawk's `M.<key>.<tile>.<RunWatchX or RunWatchY as a decimal>`: the key is held until the 16.16 position's whole part reads the tile, checked before each frame. Moving up or left, that is the frame the step starts; moving down or right, the frame it ends. The coordinates run on across map borders (Twinleaf to Route 201 to Verity Lakefront), so one M crosses them.
- **Warps** (stairs, doors) cannot be reached by an M, since the tile is on the other map. Each is a hold of the key from the M's arrival, swept by 15/5/1 over the hold's length: taken when the map 240 frames after the hold began differs.
- **Text** is pressed as in T7a: a taken B is held until the text printer reports the page waiting (or gone), and the next press is tested from the frame after the release, so each page is one press whatever the names' length. Taken is T5's test. Rowan's two questions on Platinum (below) take A.
- **Each text stretch ends where free to move then holds 120 frames.** The macro waits those frames + 5 after the stretch's last press, so the M or hold after it starts where the sweep started it. Without that wait the M after the rival's room on Diamond was already met (the player stands on its tile while the rival's script still runs), the hold into the stairs fell inside the script, and the walk went astray (the first frame replay, `rp_save_d_first.log`).
- **A first free to move is not the end.** Every script below is preceded by a frame or two that reads `FieldFree`, as T9a saw after the battle; nothing in the code gates on a single one.

**Diamond and Pearl** (`ws_d_<entry>.log`): one list fits all four entries, the same presses in each stretch for both genders and both lengths. Where the names are printed the 7-letter gap is 6 frames later.

| Where | Presses: gap / hold, girl 7, boy 1, girl 1, boy 7 | Free to move after the last | YAML |
|---|---|---|---|
| Bedroom (415): M Down 8, M Right 8, M Up 4; the stairs | Right held 8 (all four) | | `H.Right.13` |
| Downstairs (414) on arrival: Mom | B 402/396/396/402 hold 50/44/44/50; B 2 hold 66; B 2 hold 4 | 172 | `W.407;H.B.55;W.7;H.B.71;W.7;H.B.9;W.177` |
| M Down 9, M Left 6, M Down 10: Mom at the door | B 90/84/84/90 hold 62; B 2 hold 66; B 4 hold 4 | 2 | `W.95;H.B.67;W.7;H.B.71;W.9;H.B.9;W.7` |
| The door | Down held 8 | | `H.Down.13` |
| Twinleaf (411): M Down 888, M Left 113, M Up 877, M Left 105, M Up 876: the rival bumps into the player | B 54 hold 5; B 181/175/175/181 hold 21/15/15/21; B 1 hold 67; B 1 hold 57/51/51/57; B 1 hold 4; B 244/238/238/244 hold 4 | 113 | `W.59;H.B.10;W.186;H.B.26;W.6;H.B.72;W.6;H.B.62;W.6;H.B.9;W.249;H.B.9;W.118` |
| His door | Up held 18 | | `H.Up.23` |
| His house (412): M Up 7, M Left 3, M Up 5, M Left 1, M Up 4, M Right 2, M Up 3; the stairs | Right held 8 | | `H.Right.13` |
| His room (413) on arrival: the rival | B 210/204/204/210 hold 4; B 124/118/118/124 hold 55; B 1 hold 47; B 1 hold 4 | 150 | `W.215;H.B.9;W.129;H.B.60;W.6;H.B.52;W.6;H.B.9;W.155` |
| M Up 4; the stairs | Left held 8 | | `H.Left.13` |
| M Left 1, M Down 5, M Right 3, M Down 7, M Right 6, M Down 10; the door | Down held 8 | | `H.Down.13` |
| M Down 877, M Right 113, M Up 857 (Route 201): the rival | B 216/210/210/216 hold 69; B 1 hold 43; B 1 hold 33; B 1 hold 61; B 1 hold 69; B 3 hold 4 | 2 | `W.221;H.B.74;W.6;H.B.48;W.6;H.B.38;W.6;H.B.66;W.6;H.B.74;W.8;H.B.9;W.7` |
| M Up 855, M Left 82, M Up 846, M Left 81, M Up 845; X first taken 4 frames after the last M (S1) | | | `W.9` |

- Every warp's hold verified from the found length to 15 more; no gap's verify failed. The six stretch ends were swept frame by frame to the end (the stretch ended between probes), on all four entries.
- **There is no rival in the bedroom on Diamond.** The spike's "before the player has control" was the TV and Rowan's words; T7b found no visit, and this walk found no script in the bedroom.

**Platinum** (`ws_pt_<entry>.log`): the same route and the same warps, with two more stretches; one list again fits all four entries.

| Where | Presses | Differs | Free to move after the last |
|---|---|---|---|
| Bedroom: M Down 7, the rival comes in | 10 B | gaps 6 later with 7 letters at 3 presses, a hold 6 longer at 1 | 157 |
| Downstairs: Mom | 3 B | the first gap 405 / 399, hold 24 / 18 | 172 |
| Mom at the door | 4 B | the first gap 90 / 84 | 2 |
| The rival's bump | 5 B (Diamond 6) | gaps and a hold 6 apart | 113 |
| His room | 3 B (Diamond 4) | gaps 6 apart | 151 |
| Route 201: the rival, then Rowan's scene to the briefcase | 67 B and 2 A, ending on (342, 114, 854) | 7- against 1-letter gaps up to 12 frames apart; at 5 presses near the end the girl and the boy differ by 1 to 4 frames, and one hold by 22 (53 / 75) | 73 |
| M Left 113: facing the briefcase on the anchor; X first taken 4 frames after (S1) | | | `W.9` |

Platinum, step by step (from `ws_pt_g7.log`, `ws_pt_b1.log`, `ws_pt_g1.log`, `ws_pt_b7.log`, the four sweeps above; gaps and holds in frames, girl 7 / boy 1 / girl 1 / boy 7 letters). Every step of `Pt/new_game_walk.yaml` is one row, in order; a text press is the latest gap + 5 and the longest hold + 5 (A held 4), a warp the longest hold + 5, a stretch's end the latest frames to free to move + 5. Presses 1 to 10 are the rival in the bedroom, 11 to 13 Mom downstairs, 14 to 17 Mom at the door, 18 to 22 the rival's bump, 23 to 25 his room, 26 to 94 the rival on Route 201 and Rowan's scene (55 and 62 are the A on YES).

| # | Step | Gap | Hold | YAML |
|---|---|---|---|---|
| | M Down 7 | | | `M.Down.7.35413228` |
| 1 | B | 154/148/148/154 | 4/4/4/4 | `W.159;H.B.9` |
| 2 | B | 112/106/106/112 | 69/69/69/69 | `W.117;H.B.74` |
| 3 | B | 1/1/1/1 | 51/51/51/51 | `W.6;H.B.56` |
| 4 | B | 1/1/1/1 | 53/53/53/53 | `W.6;H.B.58` |
| 5 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 6 | B | 182/182/182/182 | 4/4/4/4 | `W.187;H.B.9` |
| 7 | B | 52/46/46/52 | 4/4/4/4 | `W.57;H.B.9` |
| 8 | B | 112/112/112/112 | 28/28/28/28 | `W.117;H.B.33` |
| 9 | B | 2/2/2/2 | 58/52/52/58 | `W.7;H.B.63` |
| 10 | B | 2/2/2/2 | 4/4/4/4 | `W.7;H.B.9` |
| | Free to move after the last press | 157/157/157/157 | | `W.162` |
| | M Down 8 | | | `M.Down.8.35413228` |
| | M Right 8 | | | `M.Right.8.35413220` |
| | M Up 4 | | | `M.Up.4.35413228` |
| | Warp, Right held | | 8/8/8/8 | `H.Right.13` |
| 11 | B | 405/399/399/405 | 24/18/18/24 | `W.410;H.B.29` |
| 12 | B | 2/2/2/2 | 61/61/61/61 | `W.7;H.B.66` |
| 13 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| | Free to move after the last press | 172/172/172/172 | | `W.177` |
| | M Down 9 | | | `M.Down.9.35413228` |
| | M Left 6 | | | `M.Left.6.35413220` |
| | M Down 10 | | | `M.Down.10.35413228` |
| 14 | B | 90/84/84/90 | 63/63/63/63 | `W.95;H.B.68` |
| 15 | B | 1/1/1/1 | 67/67/67/67 | `W.6;H.B.72` |
| 16 | B | 1/1/1/1 | 29/29/29/29 | `W.6;H.B.34` |
| 17 | B | 3/3/3/3 | 4/4/4/4 | `W.8;H.B.9` |
| | Free to move after the last press | 2/2/2/2 | | `W.7` |
| | Warp, Down held | | 8/8/8/8 | `H.Down.13` |
| | M Down 888 | | | `M.Down.888.35413228` |
| | M Left 113 | | | `M.Left.113.35413220` |
| | M Up 877 | | | `M.Up.877.35413228` |
| | M Left 105 | | | `M.Left.105.35413220` |
| | M Up 876 | | | `M.Up.876.35413228` |
| 18 | B | 54/54/54/54 | 5/5/5/5 | `W.59;H.B.10` |
| 19 | B | 181/175/175/181 | 21/15/15/21 | `W.186;H.B.26` |
| 20 | B | 1/1/1/1 | 71/71/71/71 | `W.6;H.B.76` |
| 21 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 22 | B | 244/238/238/244 | 4/4/4/4 | `W.249;H.B.9` |
| | Free to move after the last press | 113/113/113/113 | | `W.118` |
| | Warp, Up held | | 18/18/18/18 | `H.Up.23` |
| | M Up 7 | | | `M.Up.7.35413228` |
| | M Left 3 | | | `M.Left.3.35413220` |
| | M Up 5 | | | `M.Up.5.35413228` |
| | M Left 1 | | | `M.Left.1.35413220` |
| | M Up 4 | | | `M.Up.4.35413228` |
| | M Right 2 | | | `M.Right.2.35413220` |
| | M Up 3 | | | `M.Up.3.35413228` |
| | Warp, Right held | | 8/8/8/8 | `H.Right.13` |
| 23 | B | 213/207/207/213 | 4/4/4/4 | `W.218;H.B.9` |
| 24 | B | 124/118/118/124 | 70/70/70/70 | `W.129;H.B.75` |
| 25 | B | 2/2/2/2 | 4/4/4/4 | `W.7;H.B.9` |
| | Free to move after the last press | 151/151/151/151 | | `W.156` |
| | M Up 4 | | | `M.Up.4.35413228` |
| | Warp, Left held | | 8/8/8/8 | `H.Left.13` |
| | M Left 1 | | | `M.Left.1.35413220` |
| | M Down 5 | | | `M.Down.5.35413228` |
| | M Right 3 | | | `M.Right.3.35413220` |
| | M Down 7 | | | `M.Down.7.35413228` |
| | M Right 6 | | | `M.Right.6.35413220` |
| | M Down 10 | | | `M.Down.10.35413228` |
| | Warp, Down held | | 8/8/8/8 | `H.Down.13` |
| | M Down 877 | | | `M.Down.877.35413228` |
| | M Right 113 | | | `M.Right.113.35413220` |
| | M Up 857 | | | `M.Up.857.35413228` |
| 26 | B | 110/110/110/110 | 4/4/4/4 | `W.115;H.B.9` |
| 27 | B | 98/92/92/98 | 4/4/4/4 | `W.103;H.B.9` |
| 28 | B | 120/114/114/120 | 39/39/39/39 | `W.125;H.B.44` |
| 29 | B | 1/1/1/1 | 31/31/31/31 | `W.6;H.B.36` |
| 30 | B | 1/1/1/1 | 51/51/51/51 | `W.6;H.B.56` |
| 31 | B | 1/1/1/1 | 41/41/41/41 | `W.6;H.B.46` |
| 32 | B | 1/1/1/1 | 77/77/77/77 | `W.6;H.B.82` |
| 33 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 34 | B | 112/112/112/112 | 33/33/33/33 | `W.117;H.B.38` |
| 35 | B | 1/1/1/1 | 75/75/75/75 | `W.6;H.B.80` |
| 36 | B | 1/1/1/1 | 21/21/21/21 | `W.6;H.B.26` |
| 37 | B | 1/1/1/1 | 21/21/21/21 | `W.6;H.B.26` |
| 38 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 39 | B | 86/86/86/86 | 21/21/21/21 | `W.91;H.B.26` |
| 40 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 41 | B | 74/74/74/74 | 5/5/5/5 | `W.79;H.B.10` |
| 42 | B | 333/333/333/333 | 59/59/59/59 | `W.338;H.B.64` |
| 43 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 44 | B | 16/10/10/16 | 4/4/4/4 | `W.21;H.B.9` |
| 45 | B | 18/18/18/18 | 9/9/9/9 | `W.23;H.B.14` |
| 46 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 47 | B | 62/50/50/62 | 55/55/55/55 | `W.67;H.B.60` |
| 48 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 49 | B | 72/72/72/72 | 69/69/69/69 | `W.77;H.B.74` |
| 50 | B | 1/1/1/1 | 23/23/23/23 | `W.6;H.B.28` |
| 51 | B | 1/1/1/1 | 65/65/65/65 | `W.6;H.B.70` |
| 52 | B | 1/1/1/1 | 49/49/49/49 | `W.6;H.B.54` |
| 53 | B | 1/1/1/1 | 9/9/9/9 | `W.6;H.B.14` |
| 54 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 55 | A | 140/140/140/140 | 4/4/4/4 | `W.145;H.A.4` |
| 56 | B | 60/54/54/60 | 4/4/4/4 | `W.65;H.B.9` |
| 57 | B | 38/38/38/38 | 43/43/43/43 | `W.43;H.B.48` |
| 58 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 59 | B | 60/54/54/60 | 37/37/37/37 | `W.65;H.B.42` |
| 60 | B | 1/1/1/1 | 53/53/53/53 | `W.6;H.B.58` |
| 61 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 62 | A | 44/38/38/44 | 4/4/4/4 | `W.49;H.A.4` |
| 63 | B | 72/72/72/72 | 41/41/41/41 | `W.77;H.B.46` |
| 64 | B | 1/1/1/1 | 61/61/61/61 | `W.6;H.B.66` |
| 65 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 66 | B | 56/50/50/56 | 9/9/9/9 | `W.61;H.B.14` |
| 67 | B | 1/1/1/1 | 67/67/67/67 | `W.6;H.B.72` |
| 68 | B | 1/1/1/1 | 67/67/67/67 | `W.6;H.B.72` |
| 69 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 70 | B | 12/12/12/12 | 21/21/21/21 | `W.17;H.B.26` |
| 71 | B | 1/1/1/1 | 55/55/55/55 | `W.6;H.B.60` |
| 72 | B | 1/1/1/1 | 53/53/53/53 | `W.6;H.B.58` |
| 73 | B | 1/1/1/1 | 11/11/11/11 | `W.6;H.B.16` |
| 74 | B | 1/1/1/1 | 79/79/79/79 | `W.6;H.B.84` |
| 75 | B | 1/1/1/1 | 15/15/15/15 | `W.6;H.B.20` |
| 76 | B | 1/1/1/1 | 21/21/21/21 | `W.6;H.B.26` |
| 77 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 78 | B | 277/275/277/275 | 45/41/45/41 | `W.282;H.B.50` |
| 79 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 80 | B | 80/84/80/84 | 5/4/5/4 | `W.89;H.B.10` |
| 81 | B | 41/40/41/40 | 75/73/75/73 | `W.46;H.B.80` |
| 82 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 83 | B | 40/38/40/38 | 53/75/53/75 | `W.45;H.B.80` |
| 84 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 85 | B | 10/10/10/10 | 39/39/39/39 | `W.15;H.B.44` |
| 86 | B | 1/1/1/1 | 53/53/53/53 | `W.6;H.B.58` |
| 87 | B | 1/1/1/1 | 53/53/53/53 | `W.6;H.B.58` |
| 88 | B | 1/1/1/1 | 55/55/55/55 | `W.6;H.B.60` |
| 89 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 90 | B | 102/102/102/102 | 5/5/5/5 | `W.107;H.B.10` |
| 91 | B | 47/41/41/47 | 73/73/73/73 | `W.52;H.B.78` |
| 92 | B | 1/1/1/1 | 4/4/4/4 | `W.6;H.B.9` |
| 93 | B | 58/52/52/58 | 67/67/67/67 | `W.63;H.B.72` |
| 94 | B | 3/3/3/3 | 4/4/4/4 | `W.8;H.B.9` |
| | Free to move after the last press | 73/73/73/73 | | `W.78` |
| | M Left 113 | | | `M.Left.113.35413220` |
| | X first taken after the last M (S1) | 4/4/4/4 | | `W.9` |

- **Rowan asks two questions on Route 201**, "You truly love Pokémon, do you?" and "Right, <trainer>?", each a yes/no with YES first. A B there answers NO, and Rowan asks again: the first sweep (`ws_pt_g7_bloop.log`) pressed B on them and looped. The script waits in `0x02040825` before the menu takes input (with no waiting function while it does), so the sweep presses A once it has seen that function; the two A are the 30th and the 37th press of the scene. No other text in the walk is a question.
- **The genders' lines differ but fit one list.** Near the end of the scene the assistant's lines (Lucas for a girl, Dawn for a boy) shift five gaps by 1 to 4 frames and one hold by 22; the count is the same, so the list takes the later of each.
- The macro is 231 steps and plays in 10910 frames (182 s); Diamond's 89 steps play in 6012 (100 s).
- Every warp's hold and every gap verified; the stretch ends were swept frame by frame, as on Diamond.

### The first save (S1) and the trainer ID (F1)

From the anchor tile at the walk's end (`s1.lua`, the four entries per game): X at its earliest frame (the walk's tail wait), the cursor gated to SAVE (4, the third row; the menu opens on OPTIONS, where fast text left it), then the presses swept by 15/5/1 from the first frame the menu takes input on SAVE, then no press.

| | Diamond (all four entries) | Platinum (all four entries) |
|---|---|---|
| X after the walk's last M | first taken at 4 frames | the same |
| A on SAVE | gap 0 | gap 0 |
| A on YES at "Would you like to save the game?" | gap 42 | gap 42 (7-letter) / 41 (1-letter) |
| A question about overwriting | none: the file holds no save | none |
| Free to move after YES's release | 998 (1-letter) to 1004 (7-letter) frames, with no press | 1460 to 1466 frames, with no press |
| Longest unchanged snapshot | 808 frames (13.5 s), the script while "Saving…" | 1270 frames (21.2 s), the same |
| The file after the flush | the copy at `0x40000`, counters (1, 1), the entry's names, FAST | the same |

- **The write needs no press**, as in T9a: after YES the script runs the save and the menu closes by itself (the start menu's state 15 for 2 frames, then free to move).
- The macros are the gaps + 5: `FirstSave` is `SaveGame` without its third A (the overwrite question a first save does not ask).

```
DP  FirstSave  W.5;H.A.4;W.47;H.A.4
Pt  FirstSave  W.5;H.A.4;W.47;H.A.4
```

- **F1, the trainer ID.** The file's trainer ID at the general block's `0x74` (Diamond and Pearl) and `0x78` (Platinum), read by `DpptSaveFile`, equalled the one in memory (`[FS + 0x0C]` + the body + the same offset) after every acceptance run below, so "Pointers still to find" 3 is closed.
- The first save's stale is 30 s against the 21.2 s seen on Platinum. The walk's is 15 s against its longest unchanged snapshot in the frame replays below: 381 frames (6.4 s) on Diamond and 355 on Platinum, each a page printing with B held.

### Frame replays

In Lua, unthrottled, with the repo's YAML; L idle frames between each gate being met and the next send (at least 2, as ApiHawk releases a key between two macros).

| Replay | What | Diamond | Pearl | Platinum |
|---|---|---|---|---|
| `rp_title.lua` | From power-on with no Save RAM, `NewGameTitle` started at frame 1 + L, L = 0, 2, 4, 8, 15, 30; pass at intro state 2, each press taken (the top application's state changed) | 6 of 6 | 6 of 6 | 6 of 6 |
| `rp_save.lua` | From the four bedroom states: fast text gated as the code gates it, `NewGameWalk`, X and the cursor to SAVE, `FirstSave`, L = 0, 8, 15, 30; pass at free to move on the anchor after the walk and after the save, and the flushed file's newer block holding the entry's names with FAST | 16 of 16 | (Diamond's YAML; the walk was not replayed on Pearl in Lua) | 16 of 16 |

- The walk played in 6012 frames on Diamond and 10910 on Platinum on every replay: the macro has no gate inside, and every entry and L gave the same frames. The save's free to move came 997 to 1003 and 1460 to 1466 frames after `FirstSave` ended.
- In Lua the macro's first wait idles all its frames; ApiHawk's first wait idles one fewer. Every later step is the same in both.
- The first title lists (`W.473`, `W.502`, started at frame 2 + L for L = 0, 1, 3, 8, 15, 30) also passed 6 of 6 on each game.

### Acceptance at normal speed

A throwaway console built against `ShinyBotHunter.csproj` (T7b's, extended) ran the repo's own `DpptStarterHuntSteps.MakeSaveAsync` over ApiHawk at normal speed:
- Each run was a new EmuHawk from power-on with no Save RAM file (the run folder's own, wiped), a fresh throttled config copy (every copy still read `ClockThrottle` true afterwards), and `obs.lua` beside it logging the top application's state each frame.
- The console waited for the read that answers as `StarterHuntEvent` does (`ReadUShortAsync(Anchor)` every `BattlePollIntervalMs`), ran `AfterLaunchAsync`, then `MakeSaveAsync`.
- The proof: the flushed file read by `DpptSaveFile` (`SaveDifference` null: the entry's trainer name, gender and rival, and FAST), its counters, its trainer ID against memory's (F1); then `SoftResetAsync`, `ContinueGame` and free to move on the anchor tile, and the trainer name, gender and rival read back from the save data in memory.
- One run per flavor instead ran `TakeStarterAsync` (Turtwig) after the reset, to the battle menu with the starter out.

| Game | Entry | Names (trainer / rival) | Runs | Passed | Time, the read that answers to saved |
|---|---|---|---|---|---|
| Diamond | Girl, 7 letters | `Wilma7X` / `Bo4Gary`; `Hanna22` / `Ottoo9b` | 2 | 2 | 245.7 to 252.9 s |
| Diamond | Boy, 7 letters | `Annabel` / `Kellyy7`; `Wilma7X` / `Bo4Gary` | 2 | 2 | 244.0 to 252.9 s |
| Diamond | Girl, 1 letter | `z` / `7`; `q` / `K` | 2 | 2 | 231.7 to 232.0 s |
| Diamond | Boy, 1 letter | `q` / `K`; `K` / `q` | 2 | 2 | 231.9 s |
| Diamond | Girl, `TakeStarterAsync` | `Anna` / `Barry` | 1 | 1 | 239.4 s, then the battle menu with Turtwig out |
| Pearl | Girl, 7 letters | `Annabel` / `Bo4Gary` | 1 | 1 | 248.1 s |
| Pearl | Boy, 7 letters | `Wilma7X` / `Kellyy7` | 1 | 1 | 249.1 s |
| Pearl | Girl, 1 letter | `q` / `K` | 1 | 1 | 231.9 s |
| Pearl | Boy, 1 letter | `z` / `7` | 1 | 1 | 231.4 s |
| Platinum | Girl, 7 letters | `Wilma7X` / `Bo4Gary`; `Hanna22` / `Ottoo9b` | 2 | 2 | 331.4 to 338.1 s |
| Platinum | Boy, 7 letters | `Annabel` / `Kellyy7`; `Wilma7X` / `Bo4Gary` | 2 | 2 | 329.7 to 338.0 s |
| Platinum | Girl, 1 letter | `z` / `7`; `q` / `K` | 2 | 2 | 320.9 to 321.4 s |
| Platinum | Boy, 1 letter | `q` / `K`; `K` / `q` | 2 | 2 | 321.1 to 321.2 s |
| Platinum | Girl, `TakeStarterAsync` | `Anna` / `Barry` | 1 | 1 | 326.6 s, then the battle menu with Turtwig out |
| Diamond | Girl, 7 letters, the final title list | `Wilma7X` / `Bo4Gary` | 1 | 1 | 252.9 s |
| Diamond | Boy, 1 letter, the final title list | `q` / `K` | 1 | 1 | 232.0 s |
| Pearl | Boy, 7 letters, the final title list | `Annabel` / `Kellyy7` | 1 | 1 | 244.1 s |

- **Every run passed**: the file held the entry's names, gender and FAST in its copy at `0x40000` with counters (1, 1); its trainer ID equalled memory's; after the reset the game continued on the anchor tile with the entry's names and gender in memory.
- **No press was resent** in any of these runs (the command log's "dropped, sent again" lines: none).
- **NFR-2**: Diamond and Pearl make a save in 3.9 to 4.2 minutes, Platinum in 5.3 to 5.6 (its walk alone is 182 s, Rowan's scene included), all under 6. Platinum's margin is about 22 s with 7-letter names.
- **The title list changed during the runs** (T1 above): the Diamond and Pearl runs in the table and two Platinum runs (`pt-g7-1`, `pt-g7-2`) ran the first lists (`W.473`, `W.502`); the other Platinum runs and the reruns in the last row ran the final ones (`W.475`, `W.504`).
- **Two findings, fixed in this task:**
  - The first run passed a drop window of 1 s into the intro: A on OK leaves the keyboard 80 frames after the press, so the A counted as dropped and was sent again, a doubled press. `MakeSaveAsync` now runs the intro with its own windows (`new DpptNewGame(bot, addresses)`, 2 s).
  - **A doubled letter on Diamond and Pearl.** An A straight after an A was dropped: `Annabel` / `Kellyy7` and `Hanna22` / `Ottoo9b` had 3 and 4 A presses dropped and sent again (each proven by the unchanged length). Swept from the release of an A that typed a letter (`aa.lua`, 15/5/1, taken = the name's length 20 frames on), the second A is first taken 15 frames later, verified to 15 more; other keys wait 16 (T7b). `DpptNewGame` now puts the after-A wait (`W.21;`) in front of an A after an A too, as it does for other keys; Platinum's keyboard is unchanged (`W.7;`, the same-key wait). The runs above are after the change, with no resend; Platinum's doubled letters (`Annabel` / `Kellyy7`, `Hanna22` / `Ottoo9b`) had no press resent either.
- **The trainer IDs can repeat with the fixed clock.** `d-b1-1` and `d-b1-2` (both boy, 1-letter names) made trainer ID 59751 both times: with the NDS clock fixed and the same press timings the game drew the same ID. The other runs' IDs all differ. Whether the real clock makes them differ was not run here.

## Files

In the spike worktree `D:\Code\ShinyBotHunter-dppt`, under `ShinyBotHunter.Qa/dashboard/qa-runs/20261207-dppt-starter-spike/` (not committed): `dp.py` (the probe), `nav.py` (gated walking, both games), `name.py` (the confirmed name typing), `gen.py` (the generated macros), `mkpt.py` and `mkpt.log`, `cyc.py` and `cyc_d.log`, `cycpt.py` and `cyc_pt.log`, `pearl_replay.log` and `pearl_replay2.log`, `srch.py` (RAM search), the launch, close and screenshot scripts, `shots/` (every screen named above), and `saves/d-lakefront.SaveRAM` and `saves/pt-briefcase.SaveRAM` (trainer `Spike`, fast text). The three ROM copies and the working Save RAM files are in the same folder; nothing was written to the QA install or to `D:\ROMs`.
