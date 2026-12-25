# Static encounters in the milestone and anchor system (HGSS)

Status: spike done, 2026-11-30. First from the code on `main` (eb1da2f), the two hunts' research docs and the `pokeheartgold` decomp; then, with the owner's word the same day ("you can open and spike with the emulator to resolve the not proved"), on the QA emulator: English HeartGold, throwaway ROM copies with copies of `qa-route32` and `qa-sinjoh`, the backend from this branch on the local databases. See "Readings on the emulator".
Spec built on it: [static encounter milestones](../specs/static-encounter-milestones.md).
Related: [Sinjoh static research](sinjoh-static.md), [Primo egg research](primo-slugma-egg.md), [milestone builder research](milestone-builder.md), issue #614.

## The question

The owner, 2026-11-30: "spike wrapping in the static encounters. to consolidate the dppt legendary trio and slugma primo as one static encounter type with a drop down and to have game data and anchors for milestone creation for all 4. each legendary gets its own milestone data." And on 2026-11-29: save at the anchor at the start, because these hunts soft reset; Togepi stays out.

## What is there today

| Thing | Trio (Dialga, Palkia, Giratina) | Primo's Slugma egg |
|---|---|---|
| Registry entry (`Games/EventRegistry.cs`) | `HGSS Static Encounter`, parameters `PhaseName`, `StaticEncounter` | `HGSS Primo Egg`, parameter `PhaseName` |
| Start (`Service/BotService.cs`) | `StartStaticEncounterAsync` (:723) | `StartPrimoEggAsync` (:653) |
| Event | `HgssStaticEncounterEvent` | `HgssPrimoEggEvent` |
| Config | `Configs/Events/StaticEncounter.json`: three entries with name, species, map, circle, touch points | `Configs/Events/PrimoEgg.json`: egg, start tile and facing, the line, macros |
| Where it starts | Anywhere on the Mystri Stage (map 522) with a path to the circle; the walk macro is made from that tile | Exactly map 158, (12, 12), facing up; anything else is a 400 |
| Save at Run | Yes: `SaveGame` macro, flush, once, after the checks (:144) | No: the operator's save must already be on the tile |
| Save on a shiny | `SaveGame` macro (:394) | `SaveGame` macro |
| Drop-down | `EventArgumentOptions.Choices["StaticEncounter"]`, filled from the config when the actions are listed (`BotService.cs:1234`); rendered by the generic select in `ActionParamFields.tsx` | none |

The milestone system knows neither. A milestone's location is a generated entry of `Data/HGSS/milestones.json.gz` with a `Modality` of Land, Surf, a rod, RockSmash or Headbutt. The launch form says so in a comment (`ActionParamFields.tsx`): "Togepi, Primo and Static Encounter list milestones with no location only." So today the four are hunted under hand-typed milestones with no location, no anchor and no data.

## Facts the design rests on

### The four encounters

| | Species | Level met | Map (game id) | Where the hunt acts | Source |
|---|---|---|---|---|---|
| Dialga | 483 | 1 | 522, Mystri Stage | circle (12, 15) | `474_D51R0201.json` coord events; `StaticEncounter.json` |
| Palkia | 484 | 1 | 522 | circle (20, 15) | same |
| Giratina | 487, Origin Forme (form 1) | 1 | 522 | circle (16, 8) | same; logged as `giratina-origin` (#376) |
| Slugma | 218, from Primo's egg | 1 (hatched) | 158, Violet City Pokémon Center 1F | Primo at (12, 11), talked to from (12, 12) facing up | `153_T22PC0101.json`; `PrimoEgg.json` |

### The anchors are known

- **Trio: map 522, (16, 14), facing up.** It is where the owner's save stands and where every measured walk started ([Sinjoh research](sinjoh-static.md), item 1 and "The walk"). From it the pathfinder's macros are `M.Left.12…;M.Down.15…` (Dialga), `M.Right.20…;M.Down.15…` (Palkia) and `M.Up.8…` (Giratina), each walked on the emulator before that build. The stage is bot map 455 in `maps.bin`, walkable from x 14 to 18 at y 4 down to x 9 to 23 at y 16.
- **Primo: map 158, (12, 12), facing up.** The tile and facing `HgssPrimoEggEvent.WrongPlaceAsync` already demands after every reset.

### The Mystri Stage cannot be walked to

From the decomp's zone events: the stage's one warp (16, 30) leads to the Sinjoh Ruins exterior (`473_D51R0101.json`), whose two warps lead to the cabin and back to the stage. The area has no walking connection to Johto; the player arrives by the Ruins of Alph event and is warped back out by the researcher after the gift. The party must also be one Arceus and nothing else. So for the trio "walk to the anchor" can only ever mean a walk across the stage, and a trio hunt cannot follow or precede a wild hunt in a plan (#614's C4 said the same).

### Primo can be walked to

Map 158 is an ordinary Pokémon Center: the navigator enters Centers on every heal trip, and `HgssPrimoEggEvent.WalkToLineAsync` already walks out of this one through the door with `NavigatorEvent` and `ReturnToStart` to a tile given as (map, x, y). The same call with (158, 12, 12) is the walk in. The navigator does not turn the player at the end; `HeadbuttEncounterEvent.BuildReturn` does it with `H.<facing>.3`, confirmed by the facing read (`FacingOffset`, FS + 0x1DC4) with the tile unchanged (`AtStart`).

### Location ids would collide

`Milestone.Id` is `<first map>-<modality>` (plus the sound). Three entries on map 522 with one modality would all be `522-static`. A static entry's id needs its species: `522-static-483`.

### Presets would give Slugma 2

The living dex preset gives a species the size of its evolution line; Slugma's is 2. Primo gives the Slugma egg once per save (`FLAG_GOT_SLUGMA_EGG_FROM_PRIMO`, 0x15B), and each kind of Arceus gives one gift. A static milestone at 2 could never complete on one file.

### Where a new modality is switched on

Every place that branches on `Modality` and would meet a static entry: `MilestoneFile.Word` (throws on an unknown value), `HgssRates.Applicable` (the share), `MilestoneRows` (:38, already skips Headbutt), `Milestone.Huntable`, `BotService.EncounterTypeRefusal` (:1070), `BotService.LocationValues` (:1085), `MilestoneAnchor.For` (`Goal.cs:27`), `MilestonePicker` (:36), the editor's group headings (`PhaseEditorTab.tsx:241`), the launch form's milestone filter (`ActionParamFields.tsx`), `GoalPresets.VersionExclusives` (reads every slot of both versions; a static entry present in both changes nothing).

### The save

Both hunts already save with the `SaveGame` macro, a fixed sequence of timed presses (`Macro/Configs/HGSS/save_game.yaml`: `S.Save.3`, three A, a 1260-frame wait, two B). It is not gated on bytes. The bytes that would gate it are named from the decomp in #614 (`TouchSaveAppData.state`, `SaveData.saveCounter`, `lastGoodSector`) and were read on the emulator in reading 3 below.

## Readings on the emulator (2026-11-30)

Method: `Launch Bot + Continue` through the backend's API, sound off. Where the navigator was wanted, a Wild Encounter was started at a throwaway milestone with no location and an anchor written on it, which is the walk a hunt makes to any anchor; its log gives the route and the macros. Cancelling a hunt closes the emulator, so memory was then read on a fresh launch with the bot idle, replaying the logged macros through ApiHawk. No bot code was changed. Evidence: `ShinyBotHunter.Qa/dashboard/qa-runs/20261130-static-spike/` (the backend log and the two probe scripts; not committed).

### 1. The walk into the Center to (12, 12): works

From Route 32 (map 36, (474, 294)) the navigator found `map=3(474,294) -> map=3(497,271) -> map=113(8,19) -> map=113(12,12)` and walked it in about 25 s: one outdoor segment to the Center's door at (497, 271), the warp to map 158 at (8, 19), then `M.Up.13;M.Right.12;M.Up.12` to (12, 12). It logged "arrived back at start". Read back on the replay: map 158, (12, 12), facing 0 (up), field free.

This route ends with a step up, so it arrives facing Primo with no turn. That is the route's doing, not the navigator's: see reading 4.

### 2. Primo stays on his tile

On (12, 12) facing up, an A from a free field started a script (FS + 0x10 non-zero) on arrival, about a minute later, after 120 s with no input, and again after a soft reset and Continue. He was in front of the tile every time. His object's x range of 1 does not show as movement in these readings; the owner's memory of him is the same.

### 3. The save, press by press

On (12, 12), saves 20, 21 and 22 of this file, each polled every 20 ms. Addresses: the save data is `[FS + 0x0C]`; `saveCounter` at save data + 0x23010 (u32); `lastGoodSector` at save data + 0x2330A (u16); the start menu task is `[FS + 0x10]` with function 0x0203BEF1 and its state at `[[FS + 0x10] + 0x0C] + 0x26` (the member the Sinjoh hunt already reads); the save app's block is `TouchSaveAppData`, state at + 0x0C.

| Press | What it wrote | When |
|---|---|---|
| Touch Save (`S.125.75.3`) from a free field | FS + 0x10 becomes the start menu task; its state 6, then 7; the save app's state reaches 4 ("Would you like to save the game?" with Yes/No up) | state 7 at 0.2 to 0.4 s |
| A (`H.A.6`) at state 4 | app state 5, 2, then 7 ("There is already a saved file. Is it OK to overwrite it?" with Yes/No up) | leaves 4 at 0.4 s; 7 at 1.4 s |
| A (`H.A.6`) at state 7 | app state 10, 2, 11, 12; `saveCounter` + 1 | counter at 1.2 to 1.4 s |
| nothing: the write | `lastGoodSector` flips (1 to 0, 0 to 1, 1 to 0); then app state 2, 14, 15 and the block is freed; the start menu's state returns to 3 | flip at 17.1 s on the first save after loading, 8.4 to 8.6 s on the next two; menu state 3 about 2 s after the flip |
| B (`H.B.6`) at menu state 3 | menu state 0x10, then FS + 0x10 is 0: the field is free | 0.2 s |

So a save on a file that already has one is **two A presses and one B**, and nothing is pressed while the game writes. The `SaveGame` macro sends three A and two B on timers; its third A lands during the write and its second B on the free field. B at the first prompt answers No: the app closes and the counter does not move.

The save app's block has one pointer to it in RAM, in its own task. In this session that task was `[[0x021D1124] + 0x08]` (function 0x0225D701 at task + 0x14, the block at task + 0x10), and the block sat at the same heap address for all four openings. One session on one ROM: the chain is an observation, and a build that reads the app's state confirms it first. Without it the first A has no byte to gate on; the touch, the second A, the end of the write and the B all have one that the bot already reads or reads from a fixed offset.

The flush after a confirmed save is synchronous: ApiHawk answers `/flush` only after the frame thread has run `SaveRam()`, so nothing needs to wait after a confirmed, flushed save (#971).

### 3a. The same reads on SoulSilver (2026-12-12)

Reading 3 was English HeartGold only. On 2026-12-12 the save's presses (`S.125.75.3`, `W.5;H.A.6` at each question, nothing during the write, `W.5;H.B.6`) were replayed through ApiHawk on a staged HeartGold copy (`HG-Route32.nds`, `qa-route32`) and a staged SoulSilver copy (`Pokemon SoulSilver.nds`, `qa-ss-route30`), five saves in a row on each, reading the four values `HgssStaticStart.ReadSaveAsync` reads every 100 ms.

| Value | HeartGold | SoulSilver |
|---|---|---|
| Save app task function (`[[0x021D1124] + 0x08] + 0x14`) while the save app is up | `0x0225D701` | `0x0225D701` |
| `TouchSaveAppData.state` at "Would you like to save the game?" | 4 | 4 |
| State at the overwrite question | 7 | 7 |
| Save counter (`[[0x021D4158] + 0x0C] + 0x23010`) | +1 after the second A, each save (19 to 24) | +1 after the second A, each save (33 to 38) |
| Last good sector (`+ 0x2330A`) | flips between 0 and 1 at the end of each write | the same |
| Touch to the first question | 1.42 to 1.49 s | 1.45 to 1.52 s |
| Second A to the sector flip (the write) | 15.9 s on the first save after the boot, then 7.1 to 7.2 s | 7.2 to 7.4 s |

The save app's addresses and states are the same on both versions, and so are the save block's two offsets. The start menu task's function and its states (`StartMenuTask`, `StartMenuSaving`, `StartMenuIdle`) were not read in this pass. `hgss-wild-catch-resume` read them on 2026-12-12 through the blind `SaveGame` macro after a catch, three runs on each version, one read every few hundred ms from the Resume click: the function `0x0203BEF1` and the states 6, 7, 3 on both, the same values as HeartGold's constants (`StartMenuSaving` 7, `StartMenuIdle` 3); the counter rose by 1 and the sector flipped on every run; counter rise to sector flip 16.2 to 17.0 s on HeartGold and 16.7 to 17.5 s on SoulSilver (each the first save after the boot); the menu's state 3 was seen 22.5 to 23.9 s after the click, before the macro's B closed it, and once on SoulSilver its closing state 16 too. The macro's first B comes 1260 frames (21 s) after its third A; on every run the menu was back at 3, the write done, before the field was free. Script and logs: session scratchpad `hgss-save-reads.mjs`, `hgss-reads-hg.log`, `hgss-reads-ss.log`.

### 3b. A catch on the touch screen (2026-12-12)

No QA code had thrown a ball in HeartGold or SoulSilver. On 2026-12-12 a staged HeartGold copy (`HG-Route32.nds`, `qa-route32-catch`) and a staged SoulSilver copy (`Pokemon SoulSilver.nds`, `qa-ss-route30-catch`) each met a wild shiny under the wild-shiny cheat and caught it with a Master Ball, every value read in one ApiHawk chain read every 100 ms. `BS` is the battle system `[[[0x021D4158] + 0] + 4] + 0x1C`, `ctx` is `[BS + 0x30]`.

| Press | Touch | Taken when | Confirmed by |
|---|---|---|---|
| Bag on the battle menu | `W.10;S.40.172.3` | `ctx.command` 5, `ctx.sel` 1, no printer | `ctx.sel` 7, then 8 |
| Poké Balls pocket | `S.190.55.3` | the bag's page 0 and its input state 1 | page 1 |
| Master Ball, first in the pocket | `S.62.35.3` | page 1, input state 2 | page 2 |
| USE | `S.104.172.3` | page 2, input state 3 | `ctx.sel` 13, then 14; `ctx.command` 22 with script 11 ("throw ball") |
| A on the Pokédex page (a new species only) | `H.A.3` | getter state 13 and the page's ready word 1 | getter state 14 |
| No at "Give a nickname to the caught X?" | `W.10;S.128.140.3` | getter state 19, no printer | getter state 22, then 33 |

- The bag's page and input state are bytes `[BS + 0x19C] + 0x114C` (0 pockets, 1 the pocket's list, 2 the item) and `+ 0x114A` (1, 2, 3 while each waits for a touch; 5 and 0x0B between). The block `[BS + 0x19C]` is zeroed when the bag opens and reused for other data once it closes, so the two bytes mean something only while `ctx.sel` is 8. Read on both versions, the same.
- "Gotcha! X was caught!" and the Pokédex line need no press; the game moves on by itself.
- The getter is `[ctx + 0x178]` (the work `Task_GetPokemon` runs, `battle_command.c:6643`), state at + 0x28: 13 is the Pokédex page (`STATE_GET_POKEMON_DISMISS_POKEDEX_ENTRY`), 19 the nickname Yes/No (`STATE_GET_POKEMON_WAIT_FOR_YESNO`), 33 done. For a species already caught it goes from 10 to 16 and on to 19 with no page.
- The page takes A only once `ov18_021F89C8` returns 1: the word at `[getter + 0x50] + 0x254`. On SoulSilver an A sent at state 13 before that word was 1 was dropped. The nickname's No touch sent while its question was still printing (printer 0) was dropped too, so it waits for the printer to go.
- The patch sites of `Cheats/hgss-usa-rev0/wild-shiny.cht` read `2300` and `FE3F` on SoulSilver as on HeartGold; armed, the next SoulSilver encounter was a Weedle with a shiny PID (`F65D2A89` for TID 37726, SID 20362). The HeartGold cheat serves both versions.
- Party slot 6 held the catch after the free field on both versions.
- The battle outcome (`BS + 0x2420`) reads 4 only as the battle ends, after getter state 33; read at 33 it was still 0.
- The `encounters` table's `PID` column is a signed int, so a PID above 0x7FFFFFFF reads negative there.

### 3c. How long the write takes (open)

The first save after a boot wrote for 15.6 to 17.5 s: 15.6 and 15.9 s on HeartGold, and 16.2 to 17.5 s in every `hgss-wild-catch-resume` run on both versions (reading 3a). Later saves in the same session wrote for 7.1 to 7.4 s, and one SoulSilver first save (pristine `qa-ss-route30`, reading 3a) for 7.2 s. That the game writes box data only when it has changed is suspected and not tested. The gate does not depend on it: `HgssStaticStart.WriteStale` (120 s) only bounds a write that never ends.

### 4. Back on the saved tile after a reset

After save 22, the held reset (`H.Start.8:H.Select.8:H.L.8:H.R.8`) and three A presses to continue: map 158, (12, 12), facing up, field free, counter 22; A started Primo's script.

### 5. The walk across the stage to (16, 14): works, and needs the turn

From (14, 13) facing left the navigator found `map=455(14,13) -> map=455(16,14)` and walked `M.Right.16;M.Down.14`. On the replay, from (13, 12): map 522, (16, 14), **facing 1 (down)**. The navigator leaves the player facing the way the last step went; nothing turns it to the anchor's facing.

The turn: `H.Up.3` from there read facing 0 after 0.20 s with the tile still (16, 14), and nothing else changed in the next second. (An 8-frame hold toward a new direction also only turned; toward the facing it stepped.)

### 6. The live clock across a soft reset: it carries on

The 28 bytes at `0x021D1058` (year, month, day, weekday, hour, minute, second; the plan reads weekday and hour at + 0x0C) were read on Route 32 before a held reset, every 3 s on the title screen, and in the field after Continue, with the install's own real-time clock. They followed the PC's clock to the second throughout: 23:46:32 before, 23:46:33 to 23:46:48 on the title, 23:47:06 in the field. The reset does not set the clock back, and it reads on the title screen. So a plan's time rules read the same after an egg hunt's reset as before it (#614 R5-3a). Not read: the same under a fixed-clock config, which only QA scenarios use.

### 7. The title takes the continue, a launch's first read, a new game's first save, a relaunch (2026-12-13)

The readings #971 and #972 asked for (#974). Method: EmuHawk at `C:\BizHawk-2.11` started as the backend starts it (`EmuHawk.exe <rom> --open-ext-tool-dll=BotServer`, the ports by env var), the owner's `config.ini` unchanged, no backend, one EmuHawk at a time, killed by pid with `taskkill /F`. Staged copies only: `R974-HG` (`HG-Route32.nds` with `qa-route32-catch`), `R974-SS` (the SoulSilver ROM with `qa-ss-route30-catch`), `R974-Pt` (`Pt-Starter.nds`, no save), `R974-SA` (`SA-Wild.gba`, no save). Every sample is one ApiHawk cmd 0x05 read (all blocks on one frame), one per frame. Taps go as the backend sends them (`T.A` as `H.A.3`). No Lua, except the frame logger in 7b. Frames are `gSystem.vblankCounter` (`0x021D1138`, `gSystem` at `0x021D110C` + 0x2C, pret/pokeheartgold `system.h`). The game zeroes it at every power-on and soft reset. On the intro the game loop runs once every two vblanks, so the game reads keys only on odd counts (221, 223, 225 and so on). A count below is the first read at that value. Sessions: 10 on HeartGold and 9 on SoulSilver for 7a, 15 launches for 7b, 5 boots for 7c, 20 launches for 7d. Scripts and raw logs: session scratchpad `r974\`. Not committed.

#### 7a. The continue's first A, and the read that gates it

The screens, from pret/pokeheartgold (`main.c`, `intro_movie.c`, `title_screen.c`) and read on both versions with the same values. The main overlay manager is `[0x0211186C]` (`_02111868.overlayManager`), with `exec` at + 0x04, `proc_state` at + 0x14 and `data` at + 0x1C. The intro movie runs first, then the title screen, then the main menu. A soft reset (`DoSoftReset(0)`) goes back through the intro, like a power-on.

| App | `exec` | Takes A when |
|---|---|---|
| Intro movie (overlay 60) | `0x021E6C09` (`IntroMovie_Main`) | `IntroMovieOverlayData.skipAllowed` (u8, `data + 0x628`) is 1. The A sets `introSkipped` (`data + 0x08`) and the title follows. |
| Title screen | `0x021E59C9` (`TitleScreen_Main`) | `proc_state` 2 and `initialDelay` (`data + 0x2E4`) 0 |
| Main menu | `0x022289D5` | `proc_state` 5. CONTINUE is the first entry. |

**The gate:** `[[0x0211186C] + 0x04] == 0x021E6C09` and `[[[0x0211186C] + 0x1C] + 0x628] == 1`. These are two hops of one chain read. `skipAllowed` is set by the intro's first scene 20 frames after the copyright fades out. The gate first reads true at count **223** in every session: 13 cold boots and 26 resets on both versions, from the field and from the summary alike. It stays true until the intro ends by itself, at count 3966 to 3972. In 172,891 samples it never read true before 223, and never with the field up (`[0x021D4158]` non-zero).

**The floor.** An A that the game first reads at count 223, the gate's own frame, is dropped: the intro checks the key before its scene sets the flag. The next key read, at 225, takes it. The bot posts only after it has read the gate true, so its A is always held from a later frame.

| First A read by the game at count | 221 | 223 | 225 | 226 | 227 |
|---|---|---|---|---|---|
| HeartGold, cold boot | dropped (2) | dropped (2) | taken (2) | | |
| HeartGold, `SoftReset` from the field | dropped (1) | dropped (2) | taken (2) | taken (1) | |
| HeartGold, `SoftResetHeld` from the summary | dropped (2) | dropped (1) | taken (3) | | |
| SoulSilver, cold boot | dropped (2) | dropped (2) | taken (3) | | |
| SoulSilver, `SoftReset` from the field | dropped (1) | dropped (2) | taken (2) | | taken (1) |
| SoulSilver, `SoftResetHeld` from the summary | dropped (1) | dropped (2) | taken (2) | | taken (1) |

The summary was reached as the static hunt reaches it (`H.X.6`, then POKéMON, slot 2, SUMMARY by touch), and confirmed by the app's init `0x02088299` with state 2.

- **A taken A** (`ContinueGame`, its waits at their minimum: A, `W.120`, A, `W.240`, A) ends on the saved tile every time: HeartGold (474, 294), SoulSilver (556, 374). From a first A at 225, the title takes keys from 290 and the second A comes at 324. The main menu reaches state 5 at 493 and the third A comes at 553. The counter runs behind real frames while a screen loads.
- **A dropped first A** ends on the main menu (state 5) every time, never in the field. The second A skips the intro, and the third takes the title.
- **Today's 15 s** puts the first A at count 613 to 615, on the intro's second scene: taken, the saved tile, in 5 of 5 runs (`today-field`: 2 HeartGold, 1 SoulSilver; `today-summary`: 1 each).
- **Wall clock at 100 % speed.** Cold boot: the gate is first read 7,825 to 7,827 ms after the first answered read (13 boots), which is 10.26 to 10.52 s after the process start. After a reset, it is 8,470 to 8,521 ms after the reset post (26 resets).
- **The ceiling.** The intro ends by itself at about count 3966, and the title starts at 3972. A first A sent later still ended on the saved tile on every try: on the intro at 3938, 3962 and 3964; between the two apps at 3972; on the title while it loads at 3974 and 3977; on the ready title at 4101. That is 5 tries on HeartGold and 3 on SoulSilver. Once the intro has ended, the title absorbs one A either way: a dropped A while it loads, or a second A during its flash. When the title gives up and restarts the intro (`TITLE_SCREEN_DURATION`, 2340 of its loops) was not read.
- **Continue's last A to the free field** (the snapshot's `FieldFree`): 2,861 to 2,944 ms, 47 to 48 counts, in every run that took the first A. That is well inside `Overworld.WaitForReadyAsync`'s 10 s.

**The reset itself.** The combo shows in `gSystem.heldKeys` (`0x30C`) on the first read after the post, 14 to 52 ms later. The counter then stands still while the game's reset loop runs. **`[0x021D4158]` reads 0 only 1,002 to 1,040 ms after the post**, from the field and from the summary alike (26 resets). Until then the field, or the summary's app, still reads as before: a free field from the field, and the summary app from the summary. So the static hunt's "the soft reset to leave the summary" passes about 1.0 s after the post, and a field reset taken or not cannot be told apart by the anchor in its first second. The intro app is first read 4,558 to 4,604 ms after the post.

#### 7b. R-A: a launch's first answered read

From the spawn, one 4-byte cmd 0x01 read every 20 ms at `RomInfoService.RuntimeGameCodeAddress` (what `Bot.VerifyLoadedGameAsync` reads). `emu.framecount()` came from a Lua logger (`--lua=`) that writes it to a file every frame. Five launches each:

| | HeartGold (melonDS) | Platinum (melonDS) | Sapphire (mGBA) |
|---|---|---|---|
| Requests refused before the first answer | 76 to 78 | 75 to 76 | 48 to 49 |
| First answer after the spawn | 2,451 to 2,500 ms | 2,404 to 2,439 ms | 1,556 to 1,601 ms |
| First answer's bytes | `IPKE`, 5 of 5 | `CPUE`, 5 of 5 | `AXPE`, 5 of 5 |
| Any other value seen | none | none | none |
| Lua's first frame count, and when | 1 or 2, 244 to 259 ms after the first answer | 1 or 2, the same | 2, the same |

So the first answered read already returns the launched ROM's code, before the Lua logger's first frame. On HGSS the game's own counter stays 0 until the intro app starts, about 4 s after that answer (7a). On HeartGold the gate comes 7.83 s after the first answer. Today `Bot.LaunchAsync`'s 5 s and `BotService`'s 4 s, counted from the window, put HGSS's bare first A about 9 s after it, which is about 1.2 s past the gate. `CreateSaveEvent`'s 5 + 10 s are about 7 s past it. Without `Bot.LaunchAsync`'s 5 s, `BotService`'s 4 s would land the first A 3.8 s before the gate. That A is dropped, and the continue ends on the main menu (7a). The window's own time was not logged in this pass. These figures take it to be the first answer's, as #967 found it within 50 ms on RS.

#### 7c. R-C: a new game's first save

Five fresh HeartGold boots with no SaveRAM. The product macro `CreateNewSave` was posted 15 s after the first answered read (`Bot.LaunchAsync`'s 5 s and `CreateSaveEvent`'s 10 s), and every frame read the save counter and the last good sector (readings 3a and 3b) and the start menu's state. The five boots agree to within 30 ms:

| From the save's Yes (the `T.A` before the final `W.1260`) | |
|---|---|
| Save counter 0 → 1 | 1.36 s |
| Last good sector 0 → 1 (the write's end) | **17.12 s** |
| Start menu back at idle (3) | 19.07 s |
| The macro's final `T.B` (the end of `W.1260`) | 21.11 s |
| The B closes the menu (state 16, then the field) | at once |

On a new game the first write ends **3.99 s before** the macro's own wait does, and the menu is idle 2.04 s before the B. During the write the game's counter moved only 74 counts in 17 s (the game blocks on the card), but `W.1260` counts emulator frames. The whole macro took 213.6 s.

#### 7d. Relaunch after exit

The same `R974-HG` copy on the same ports, 20 launches in a row. Each launch did the first answered read, a `/ping` on the command port, the continue to the free field, and a save counter read there, which only matches if the SaveRAM loaded. Then `/flush` (as `Bot.DisposeAsync` does), `taskkill /F`, and the next spawn at once. That was 306 to 690 ms after the kill returned, most of it the owner's mandatory `tasklist` check before each spawn. 7 times the old process was still listed, which cost one 50 ms retry each.

All 20 launches answered on both ports (first answer 2,427 to 2,520 ms), reached the free field and read save counter 19, the staged save's. Every flush answered `flushed`, and the SaveRAM stayed 524,288 bytes. The exit was a kill, not the launcher's `CloseMainWindow`: a graceful close rewrites `config.ini` (its recent-ROM list), which these readings may not touch. So EmuHawk's own exit-time SaveRAM write is not covered.

### 8. A new save posted on the intro gate (#1229, 2026-12-20)

The readings #1229's plan asked for. Method as reading 7: EmuHawk started directly with ApiHawk, no backend, one EmuHawk at a time, every sample one cmd 0x05 chain read (one per frame), no memory written. Copies `research-HG-new.nds` (from `HG-Route32.nds`, header `POKEMON HG` / `IPKE`) and `research-SS-new.nds` (from the SoulSilver ROM, `POKEMON SS` / `IPGE`), each booted with no SaveRAM file; the runtime game code read back `IPKE` and `IPGE`. EmuHawk ran on a copy of `config.ini` passed with `--config` (only its NDS SaveRAM path made absolute); the owner's file was not touched. "LaunchAsync returns" is timed as the code times it: the main window found as `BizHawkApiHawkLauncher` finds it, then 5 s. Counts are `gSystem.vblankCounter`, as in reading 7. Boots: 5 on HeartGold and 3 on SoulSilver posted on the gate, 1 HeartGold control posted before it. Scripts and logs: session scratchpad `p7r\`, not committed.

#### 8a. N1: the intro gate on a boot with no save

| | HeartGold (`IPKE`), 5 boots | SoulSilver (`IPGE`), 3 boots |
|---|---|---|
| The gate (reading 7a's two hops) first reads true at count | 223, 5 of 5 | 223, 3 of 3 |
| ... after LaunchAsync returns | 1,986 to 2,052 ms | 1,986 to 2,053 ms |
| Samples before it, none of them true | 119 to 123 | 119 to 123 |
| `exec` on every sample before it | `0x021E6C09` (the intro), `skipAllowed` 0 | the same |
| `[0x021D4158]` (the field) before it | 0 on every sample | the same |
| The macro's first A taken (`introSkipped`, `data + 0x08`, set) at count | 225 (4), 227 (1) | 225 (2), 227 (1) |

So on a boot with no save the gate is the same as on a boot with one (reading 7a): it reads true about 2.0 s after LaunchAsync returns, far inside `IntroDeadline` (35 s), never earlier and never under another `exec`, and an A posted after the first true read is taken.

#### 8b. N2: `CreateNewSave` posted on the gate's first true read

`CreateNewSave` (231 steps, from the YAML files as `MacroRegistry` joins them) was posted right after the polled chain read that first returned the gate true, as `WaitForIntroAsync` then `PressThenAsync` will. Every frame from the post until 10 s after the macro's reply read the snapshot's screen (the reader's classification, ported), the save counter `[[0x021D4158] + 0x0C] + 0x23010`, the last good sector `+ 0x2330A`, the map and the tile.

| | HeartGold (`IPKE`), 5 boots | SoulSilver (`IPGE`), 3 boots |
|---|---|---|
| Macro reply after the post | 213,595 to 213,701 ms | 213,595 to 213,921 ms |
| Save counter 0 → 1 | 19.80 to 19.82 s before the reply | 19.80 to 19.99 s before |
| Last good sector 0 → 1 (the write's end) | 4.04 to 4.06 s before the reply | 4.04 to 4.06 s before |
| Free field, counter 1, sector 1 all hold from | 10 to 30 ms before the reply (the macro's final B closes the menu) | 13 to 29 ms before |
| At the reply and 10 s later | free field, counter 1, sector 1, 5 of 5 | the same, 3 of 3 |
| End map, tile, facing | map 61, (8, 5), facing 0 (up), 5 of 5 | the same, 3 of 3 |
| State changes in the 10 s after the reply | none | none |

- **A post on the gate saves.** The macro's later waits, tuned with the first A on the intro's second scene (reading 7c), still land when the first A skips the first scene: 8 of 8 boots ended on a saved new game, on the same tile. The write took 15.76 s from the counter's rise (15.95 s once on SoulSilver), as in reading 7c.
- **When all three hold.** They already hold when the reply comes, every boot. A check after the reply passes on its first read; nothing in the 10 s after it changed.
- **The control** (HeartGold, 1 boot): posted the moment LaunchAsync returned, at count 107, before the gate. The first A was dropped (`introSkipped` set only at count 231, by the macro's second A). From 14.6 s after the post to the end the state never changed: the main overlay manager's `exec` `0x021E5995` (one of the new game's intro screens: in the good boots the order is the main menu `0x022289D5`, then `0x021E5919`, then `0x021E5995`, then the field), `[0x021D4158]` 0, so the snapshot reads `Transitioning` and the save chain stops at its first hop (status 1, a null pointer) for both the counter and the sector. Nothing was saved. So the check cannot pass on this drift, and the unchanged snapshot lets a stale bound end the wait.
- The new save's tile, map 61 (8, 5) facing up, is where #1230's starter readings start (`press-readings.md`, "The HGSS starter hunt").

## Not established

1. The save's first A has a gate only through the save app's block, whose pointer chain was seen in one session (reading 3).
2. SoulSilver. Everything here is English HeartGold; the start menu task's and the save app task's function addresses are revision-dependent.
3. A file with no save yet (no overwrite question) was not run. From the decomp's state list the first A then goes straight to the write.
4. The clock across a reset under a fixed-clock BizHawk config (QA's way of setting a time of day); reading 6 used the real-time clock.
5. Primo's egg was not taken after this walk. Only the conversation's first A was read; the hunt itself was not run from a walked-in start.
