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

The save app's addresses and states are the same on both versions, and so are the save block's two offsets. Not read in this pass: the start menu task's function and its states (`StartMenuTask`, `StartMenuSaving`, `StartMenuIdle`), which the gate reads through the state reader; `hgss-plan-weekday`'s `ss` variant runs that reader on SoulSilver but opens no save. They are read on SoulSilver by the catch-save scenario that comes before #952 part B. Script and logs: session scratchpad `hgss-save-reads.mjs`, `hgss-reads-hg.log`, `hgss-reads-ss.log`.

### 4. Back on the saved tile after a reset

After save 22, the held reset (`H.Start.8:H.Select.8:H.L.8:H.R.8`) and three A presses to continue: map 158, (12, 12), facing up, field free, counter 22; A started Primo's script.

### 5. The walk across the stage to (16, 14): works, and needs the turn

From (14, 13) facing left the navigator found `map=455(14,13) -> map=455(16,14)` and walked `M.Right.16;M.Down.14`. On the replay, from (13, 12): map 522, (16, 14), **facing 1 (down)**. The navigator leaves the player facing the way the last step went; nothing turns it to the anchor's facing.

The turn: `H.Up.3` from there read facing 0 after 0.20 s with the tile still (16, 14), and nothing else changed in the next second. (An 8-frame hold toward a new direction also only turned; toward the facing it stepped.)

### 6. The live clock across a soft reset: it carries on

The 28 bytes at `0x021D1058` (year, month, day, weekday, hour, minute, second; the plan reads weekday and hour at + 0x0C) were read on Route 32 before a held reset, every 3 s on the title screen, and in the field after Continue, with the install's own real-time clock. They followed the PC's clock to the second throughout: 23:46:32 before, 23:46:33 to 23:46:48 on the title, 23:47:06 in the field. The reset does not set the clock back, and it reads on the title screen. So a plan's time rules read the same after an egg hunt's reset as before it (#614 R5-3a). Not read: the same under a fixed-clock config, which only QA scenarios use.

## Not established

1. The save's first A has a gate only through the save app's block, whose pointer chain was seen in one session (reading 3).
2. SoulSilver. Everything here is English HeartGold; the start menu task's and the save app task's function addresses are revision-dependent.
3. A file with no save yet (no overwrite question) was not run. From the decomp's state list the first A then goes straight to the write.
4. The clock across a reset under a fixed-clock BizHawk config (QA's way of setting a time of day); reading 6 used the real-time clock.
5. Primo's egg was not taken after this walk. Only the conversation's first A was read; the hunt itself was not run from a walked-in start.
