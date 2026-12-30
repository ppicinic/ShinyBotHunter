# Research: wild shiny hunting in Platinum (spike)

Date: 2026-12-28. The Diamond and Pearl spike ([dp-wild-hunt.md](dp-wild-hunt.md)) repeated on Platinum at the owner's word: "there is a Pokemon Platinum save now. spike the same stuff. to the same extent with the same accepted limits." This doc gives what Platinum showed and where it differs; the method is the other doc's.

## The rig

- EmuHawk from the QA install (`C:\BizHawk-2.11`, sound off) with its own config copy, Save RAM folder and ports (20600, 20601). The NDS clock was fixed (2026-12-28 12:00). Normal speed, measured at 60 frames a second, except the Lua run.
- Two runs granted by the Emulator gate session, one EmuHawk each. Run 1 used ApiHawk and a Lua script that takes savestates on request; run 2 used `--lua` only, unthrottled. No backend and no dashboard.
- The ROM is a copy of the owner's Platinum: header `CPUE`, revision byte (`0x1E`) 1, sha1 `0862ec35b24de5c7e2dcb88c9eea0873110d755c`. It is the ROM the starter spike used.
- The save is a copy of the owner's `D:\BizHawk-2.11\NDS\SaveRAM\Pokemon Platinum.SaveRAM`, taken on 2026-12-28. Read from the file before the boot: trainer Phil, boy, text speed FAST, no badges, 37 minutes played, a level 6 Chimchar alone in the party, standing on Route 201 (map 342) at (149, 844), 15 Poké Balls and a Premier Ball. It had been saved once. The Running Shoes flag is set.
- The worktree is `D:\Code\ShinyBotHunter-dp-wild`, branch `spike/pt-wild-hunt`, cut from `origin/main` at `7805c3c6`.
- The decompilation read is `D:\Code\_spike_pokeplatinum` (`79f40c44`).

## What was run, and what was not

Run on Platinum, on Route 201's grass and in Sandgem Town:

- 19 wild battles over ApiHawk, every one a Starly or a Bidoof at level 2 or 3: 18 fled and 1 caught. 5 whole Spin cycles and 12 whole Run cycles, timed. 4 more battles in the Lua run.
- A walk of 3 and 4 tiles with and without B held, and a 3-frame tap of each direction.
- A planned walk from the grass to Sandgem Town, and the Pokémon Center's door both ways with the `M` map check.
- One soft reset and Continue.
- A catch, the ordinary save twice and the big save four times.
- Every warp the save can reach in Sandgem Town, both ways.
- The single-frame sweep of the Run touch on four battles, and one encounter replayed as a shiny.

Not run, as on Diamond: a shiny met by chance, a failed escape, a trainer's challenge, poison, very tall grass, caves, water, fishing, other text speeds and a second cold boot, and a player on the Bicycle (the save has none). B in the battle was run on 2026-12-29, in three runs ("B through the opening and after Run"). A Repel running out and a catch with a full party were run on 2026-12-29 ("The follow-up run").

## What was found

1. **Everything the Diamond and Pearl spec needs works on Platinum with Platinum's addresses.** Run with B held, Spin, the battle read, the one Run touch, the walk, the map check, both saves and the warp landings behave the same way.
2. **The differences are numbers, not behaviour**: every address, three struct offsets, the battle overlay id, the field task functions, the battle's length (12.3 s against 15.5 s) and the big save's length (26.7 s against 19.1 s).
3. **A cycle takes about 20 s at normal speed without B and about 16 s with it**, against 23.5 s on Diamond without B.
4. **The battle result byte, which the starter research left open on Platinum, is at work `+0x2420`.**
5. **The game data decodes with the layouts Diamond's use.** Platinum has its own encounter files, more maps and ten more tile behaviours.

## Memory

All addresses are for Platinum revision 1. `FS = [0x021C07DC]` is the field system and `B = [0x02101D2C]` the top application, as in `dppt-starter.md`. Offsets marked "source" were read from `pret/pokeplatinum` and then seen at that place in the running game.

| What | Platinum | Diamond and Pearl, for comparison | Values seen on Platinum |
|---|---|---|---|
| Free to move | `[[FS] + 8] == 0`, `[FS + 0x68] == 1`, `[FS + 0x10] == 0` | `FS + 0x64` | Held through every cycle |
| Location (source) | `[FS + 0x1C]`: i32 map, warp, x, z, facing | The same | `(342, -1, 149, 844, 2)` |
| The same location off the top application | `B + 0xE274` | `B + 0xE44C` | `(342, -1, 149, 844)` |
| Position as 16.16, for `M` | `0x021C5CE4` (x), `0x021C5CEC` (z) | `0x021CEF70`, `0x021CEF78` | `0x00958000`, `0x034C8000` |
| Player avatar (source) | `AV = [FS + 0x3C]` | `FS + 0x38` | |
| Avatar state | i32 `AV + 0x1C` | `AV + 0x18` | 0 on foot |
| Running Shoes | `PD = [AV + 0x38]`, u16 `PD + 2` | `[AV + 0x34]` | 1. `PD` was `[FS + 0x0C] + 0x1320` |
| Player's map object | `MO = [AV + 0x30]` | `[AV + 0x2C]` | |
| Facing, tile, movement command | `MO + 0x28`; `MO + 0x64`, `MO + 0x6C`; `MO + 0xA4` | The same | Facing 0 up, 1 down, 2 left, 3 right; commands 12 to 15 walking, 40 to 43 a turn, 88 to 91 running |
| Launched application | `APP = [[FS] + 4]`; overlay `+0x0C`, state `+0x14`, arguments `+0x18`, work `+0x1C` | The same | Overlay 16 is the battle (11 on Diamond) |
| Battle context | `[[APP + 0x1C] + 0x30]`; command `+8`, menu u8 `+0` | The same | Command 21, then 5 with menu 2 for a moment, then menu 1 |
| Battle result | u8 `[APP + 0x1C] + 0x2420` | `+0x241C` | 0 during the battle, 5 after Run worked, for about 0.15 s before the battle closes. Seen once |
| Battle setup and wild party (source) | `[APP + 0x18]`, flags at `+0`; party `[+8]`, count at `+4`, first Pokémon at `+8` | The same | Flags 0, count 1 on every battle |
| Trainer ID, secret ID | `B + 0xD06C`, `B + 0xD06E` | `B + 0xD288` | 55981, 18734 |
| Party count; box 1 slot 1 | `B + 0xD090`; `B + 0x19F24` | `B + 0xD2A8`; `B + 0x19318` | 2 after the catch; the Starly's personality value after the deposit |
| Start menu task; script task | `0x0203AC45`; `0x0203E951` | `0x020352E5`; `0x02038D49` | |

The heap moved by `0x14` across the soft reset (field system `0x0229F98C` to `0x0229F9A0`); every chain held.

Field task functions seen:

| Function | When |
|---|---|
| `0x0205578D` | The first read after a turn starts a wild encounter |
| `0x02055809` | The screen fading out before the battle |
| `0x02050A75` | From the battle's start until it closes |
| `0x02050EE1`, `0x02055851`, `0x02055899` | After the battle, in that order, until the field is free |

## Walking, Spin and Run

The same as Diamond in every reading: 16 frames a tile walking, 8 with `H.B.1` joined to the first move, a 3-frame tap turns on the spot all four ways, and the macro ends on entering the tile with arrival at both fractions `0x8000`.

Spin took 15, 4, 11, 7 and 7 turns over five cycles.

## The battle

| Time | What the reads showed |
|---|---|
| 0 s | Field task `0x0205578D` |
| 1.4 s | Field task `0x02055809` |
| 1.6 s | Field task `0x02050A75`; the wild Pokémon readable in the setup block |
| 1.8 s | Battle application up (overlay 16, state 0) |
| 2.5 s | State 9, command 21 |
| 12.1 s | Command 5, menu 2 |
| 12.3 s | Command 5, menu 1: the menu |

- No press was sent between the encounter and the menu. That shows only that none is needed: on Diamond, B down 2 frames in 4 brought the menu 138 to 140 frames sooner, and on Platinum 126 to 128 ("B through the opening and after Run").
- The wait was 12.0 to 12.3 s on every timed cycle.
- The wild Pokémon is readable 1.6 s in. The owner's ruling for Diamond and Pearl, read at the menu, is taken to apply.
- **Menu 2 comes before menu 1.** The check has to be menu 1, as the starter research already says for Platinum.

## Run

- `S.128.170.3` on RUN. The menu byte leaves 1 (16, then 14) within 0.3 s, the command goes to 21, the result byte reads 5 about 3.6 s after the touch, the battle closes, and the field is free 5.0 to 5.1 s after the touch. No press is needed after it; on Diamond, B after the taken touch freed the field 138 frames sooner, and on Platinum 128.
- From the bot's side, in steps of about 9 frames: a touch sent on the read that first showed the menu was dropped 4 times of 4; 10 or 20 frames later it was taken 8 times of 8.

## The single-frame sweep and a shiny opening

`touch_sweep.lua`, the Diamond script with Platinum's addresses: spin on (147, 844) until a battle, step to the first frame on which the command reads 5 and the menu byte 1 (frame 0), save a state, and for every delay from 0 to 40 load it, wait, touch RUN at (128, 170) and watch 90 frames for the menu byte to leave 1.

| Battle | Encounter to frame 0 | Touch held 3 frames |
|---|---|---|
| 1 (33 turns) | 730 frames | Dropped at 0 to 18, taken at every delay from 19 to 40 |
| 2 (7 turns) | 730 | The same |
| 3 (9 turns) | 735 | The same |
| 4 (10 turns) | 730 | The same |

- **The menu takes a touch from 19 frames after the menu byte first reads 1**, on all four battles. Diamond's is 18. The 20 frames the Diamond and Pearl spec waits clears Platinum by one frame; a Platinum hunt should wait longer.
- Held 2 frames the touch behaved as held 3. Held 1 frame it was taken only on every other frame from 20.
- From a taken touch to the free field: 316 frames (5.3 s) on all four, without B.

**The shiny, without B.** Battle 1's personality value was `0D9512DE`. The state before it was loaded, the secret ID in memory (`B + 0xD06E`) changed from 18734 to 50662 so that this value is shiny for trainer ID 55981, and the same 33 turns replayed to the same personality value. The opening took **837 frames against 730: 107 frames (1.8 s) longer**. No press was needed, the menu read the same way, and Run worked. Nothing was saved with the changed ID.

## Cycles

Without B.

| Hunt | Cycles | Seek | Encounter to menu | Touch to free | Whole cycle |
|---|---|---|---|---|---|
| Spin | 5 | 1.0 to 3.8 s | 12.0 to 12.3 s | 5.0 to 5.1 s | 18.9 to 21.9 s, mean 20.2 s |
| Run, range 3 on row 844 | 12 | 0.7 to 5.6 s | 12.2 to 12.3 s | 5.0 to 5.1 s | Mean 19.6 to 20.3 s over the three sets of 4 |

At 8 emulators that is about 1,400 encounters an hour, without B.

## B through the opening and after Run

Run on 2026-12-29, as on Diamond: from Lua (`speed_pt.lua`), with no ApiHawk, unthrottled. For each of three plain encounters on Route 201 and one forced shiny, a state was saved when the battle started and one 5 frames after a touch on RUN, and each was replayed with every pattern below.

| B | Encounter to menu, 3 battles | The forced shiny | From 5 frames after the touch on RUN to the free field, all 4 |
|---|---|---|---|
| Not pressed | 730, 730, 735 frames | 841 | 312 |
| 1 frame in 6 | 730, 730, 607 | 715 | 312 |
| **2 frames in 4** | 604, 604, 607 | 715 | 184 |
| Held | 730, 730, 735 | 841 | 312 |

- **B for 2 frames in 4 passed the text every time**: 126 to 128 frames sooner at the menu, 128 sooner in the field. Diamond gains 138 to 140 and 138. A 1-frame press passed it on 2 battles of 4 before the menu and on none after Run. B held does nothing.
- **The shiny** (personality value `88371BB1`, shiny value 5, from the six forced-shiny halfwords written each frame): 841 frames without B, 715 with it. The menu read the same way and the Pokémon was the same.
- **B at the menu did nothing** for 90 frames with every pattern, on all 4: the command stayed 5 and the menu byte 1.
- **The touch on RUN** was taken from frame 19 after every pattern, on all 4, as without B: dropped at 0 to 18, taken at every delay from 19 to 40. The 25-frame wait stands.
- **Moving earlier gains nothing.** With Left and B held from the touch on, the first movement came on the same frame as with both held from the first free frame (4, 10, 10 and 4 frames after it). Held 4 frames later, it came 4 frames later.
- 254 to 256 frames is 4.2 s of a cycle.

**Through ApiHawk**, in a separate run with the connector loaded (unthrottled, so no times): the macro `H.B.3;W.1` repeated from the encounter until the menu, cleared, the touch 25 frames later, and the macro again until the free field.

- A forced shiny (Starly, `DDCE4E4D`, shiny value 0): the menu was reached, and 2 s later, with nothing pressed, it was still there.
- 6 Spin and 8 Run cycles: every battle was fled on the first touch and ended on the free field, battle flags 0, one wild Pokémon.

**Whole cycles at normal speed**, a third run through ApiHawk (58 frames a second measured), the same macros, the touch 25 frames after the menu:

| Hunt | B | Cycles | Seek | Encounter to menu | Touch to free | Whole cycle |
|---|---|---|---|---|---|---|
| Spin | No | 5 | 1.4 to 3.2 s | 12.1 to 12.3 s | 5.0 s | 19.4 to 21.3 s, mean 20.0 s |
| Spin | Yes | 8 | 1.2 to 5.8 s | 10.0 to 10.2 s | 2.9 s | 15.1 to 19.6 s, mean 17.0 s |
| Run, row 844, x 141 to 147 | No | 5 | 0.8 to 3.5 s | 12.2 to 12.3 s | 5.0 s | 19.0 to 21.6 s, mean 19.9 s |
| Run, the same | Yes | 12 | 0.2 to 5.4 s | 10.1 to 10.2 s | 2.9 s | 14.2 to 19.3 s, mean 15.9 s |

- All 30 battles were fled on the first touch and ended on the free field. After every Spin battle with B the player was still on (147, 844), and after every Run battle on row 844 inside the range.
- B takes 2.1 s off the opening and 2.1 s off the ending, 4.2 s a cycle, as the replays gave. The Spin cycles with B had longer seeks by chance, which is why their mean gained only 3.0 s.
- At about 16 s a cycle, 8 emulators make about 1,800 encounters an hour, against about 1,400 without B.

**The cheat file and its hotkey.** With `Cheats` pointed at a folder holding "Pokemon - Platinum Version (USA) (Rev 1).cht" (the six halfwords, `Equal`, off at load), EmuHawk loaded it for this ROM by that name. F24, bound to Toggle All Cheats and sent through EmuHawk's own key pipe with no window focus, turned the six sites to their patched values on the free field; the next encounter was the shiny above. F24 again during that battle, and the sites read their originals on the next free field.

**The Bicycle.** The save has none (key items 433 and 459 only), so B on the Bicycle was not tried. In Platinum's source (`player_move.c`) B on the Bicycle changes gear.

## Walking between maps

- The planned walk from (144, 844) to (177, 843) took 5.1 s; the map id became 418 on crossing x = 160.
- `M.Up` with the map check for 420 (anchor `0x02101D2C`, offset 2^32 − `0xE274`) stopped the macro on the warp with the player on the mat at (8, 12), free after 3.4 s. `M.Down` with the check for 418 put the player at (177, 843), free after 4.1 s.

## The two saves

The bot's save order, with Platinum's shipped macro (`W.5;H.A.4;W.48;H.A.4;W.63;H.A.4`). The mid-game start menu has the same seven entries as Diamond's, SAVE fifth.

| Save | When | Runs | Macro sent to free field | Footers (save counter, block counter) |
|---|---|---|---|---|
| Ordinary | After the Starly was caught into the party | 2 | 11.3 and 11.4 s (about 678 frames) | General block only, to the other copy: (1, 1) → (1, 2). The box block is not written |
| A lot of data | After the Starly was put in box 1 | 4 (1, then 3 from a savestate) | 26.7 to 26.8 s (1596 to 1602 frames) | General (1, 2) → (2, 3); boxes (1, 1) → (2, 3). The save counter rises |

- The same three A presses work for both. Six of six reached the free field with the footers risen.
- **Platinum's big save is 7.6 s longer than Diamond's.** It is about 924 frames longer than the ordinary save, whose "Saving..." text holds 348 frames (starter research), so the text holds about 1270 frames, 21.2 s. The spike's snapshot did not change for 26.1 s. Today's 10 s stale time would fail it; the 30 s the Diamond and Pearl spec gives has about 4 s to spare over the spike's snapshot.
- **The two blocks go to different copies.** After the big save the newer general block was at `0x40000` and the newer box block at `0`. A reader has to pick each block's copy by that block's own footer.
- The screen read "Saving a lot of data... Don't turn off the power." (`shots/save-big1.png`).

**The catch** used the same touches as on Diamond. The Starly broke out twice and was caught on the third ball; each time the menu came back as command 5, menu 1 after the wild Pokémon's turn. After the catch the script pressed B, with an A every 6 s for the Pokédex page, until the field was free.

## Warp landings

`warptest.py` over Sandgem Town, the same buildings as on Diamond. Every landing was the one Diamond gave.

| Destination tile | Seen | Lands | Facing |
|---|---|---|---|
| Door (`0x69`), from a mat inside | 5 of 5 | One tile south of the door | Down |
| Mat (`0x65`), from a door outside | 5 of 5 | On the mat | Up |
| Escalator (`0x6A`) | 2 of 2: Pokémon Center 1F to 2F and back | One tile east of it | Right |
| Stairs (`0x5E`, `0x5F`) | 2 of 2: the counterpart's house | On the stair tile | Away from the way the stairs are entered |

- The stairs warped with a 24-frame hold from the next tile, both ways. On Diamond the same hold failed going up and a 60-frame hold worked; the difference was not explained.
- The Pokémon Center's right-hand escalator was blocked by the person at (13, 10), event flag 575, as on Diamond (flag 605 there).

## Game data

Decoded from the ROM copy. The header table was read out of the ROM's arm9 (it is not compressed) at file offset `0xE601C`, 24 bytes a map, and named from the decompilation's `generated/map_headers.txt`. Diamond's table is at `0xEEDBC` in its arm9.

| Data | File in the ROM | Platinum | Diamond |
|---|---|---|---|
| Map headers | arm9 | 593 | 559 |
| Matrices | `fielddata/mapmatrix/map_matrix.narc` | 289 | 245 |
| Land chunks | `fielddata/land_data/land_data.narc` | 666 | 578 |
| Event files | `fielddata/eventdata/zone_event.narc` | 534 | 512 |
| Encounter files | `fielddata/encountdata/pl_enc_data.narc` | 183 of 424 bytes; none equals Diamond's file of the same number | 183 |

- The file names differ from Diamond's (`land_data_release`, `zone_event_release`, `d_enc_data`). The layouts inside are the same.
- **The Platinum decompilation keeps this data as source, not as extracted files**: a `header.json`, `events.json` and `encounters.json` in each map's folder under `res/field/maps/`, with flag names in the events. A Platinum generator would read those; Diamond's reads binary files.
- Checked against the game: Route 201's grass and ledge around (150, 844); Sandgem Town's five doors and where they lead; Route 201's encounter file (140), which is Starly, Bidoof and Kricketot, and the battles gave Starly and Bidoof.
- **Tile behaviours:** 94 values. Every Diamond value occurs, plus ten: `0x1D` (puddle), `0x2C` (reflective floor), `0x2D`, `0x3C`, `0x3D`, `0x5A` to `0x5D` (jump two tiles north, south, west, east) and `0xA9` (snow with shadows). Names are from the decompilation; none of the ten was stood on.
- **Encounters:** 154 maps have a file, in 64 named areas (corrected 2026-12-29: the header table has 593 rows, and three rows past its end had been counted). Of the 183 files, 171 have land slots, 54 surfing and 54 rods. 152 species can be met by land, time of day and water; 78 more only in swarms, on the Poké Radar or with a GBA cartridge.

## Follow-up, 2026-12-29: what Diamond and Pearl gained since

The Diamond and Pearl feature grew while it was built: live encounter rates, the other warp kinds, a forced shiny and a catch by touches for QA, and map rules. The owner asked for the same on Platinum, through the orchestrator ("the missing encounter rate tables and repel, keen eyes. and anything else we missed for the platinum spike"). The parts below marked "from the source" or "from the two ROMs" were not run on the game.

## Encounter rates against the bot's calculation

From the source, not run. Platinum's rules (`src/overlay006/wild_encounters.c`, `src/rtc.c`) were written out as exact probabilities in a throwaway program and compared with `Gen4Rates.Compute` at commit `71da4838` (on `main` since PR #1512; the feature branch it was read from is gone), as the planner did for Diamond.

**Result: 1,969,920 cases, 0 different.** Platinum needs no calculation of its own.

- **Tables:** the 158 `encounters.json` files of the decompilation: 146 land tables with a rate (each as morning, day and night), 54 surf, 54 for each rod. That is 282,528 cases. The rest are the same land tables with a swarm, a GBA slot, the Great Marsh's daily Pokémon and the Trophy Garden's.
- **Each table:** 9 lead abilities (none, Keen Eye, Intimidate, Hustle, Vital Spirit, Pressure, Magnet Pull, Static, Illuminate), an egg lead or not, 6 lead levels, no Repel or a Repel at 3 levels.
- **The comparison can fail:** a made-up surf table with a Steel Pokémon in it differs in 18 of 432 cases (below).

| Rule | Platinum function | Same as the bot |
|---|---|---|
| Land weights 20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1 | `GetGroundEncounterSlot` | Yes |
| Surf 60, 30, 5, 4, 1 | `GetWaterEncounterSlot` | Yes |
| Old Rod 60, 30, 5, 4, 1; Good and Super Rod 40, 40, 15, 4, 1 | `GetRodEncounterSlot` | Yes |
| Time of day: morning 4 to 9 is the file's table; day 10 to 16 and twilight 17 to 19 replace land slots 2 and 3 (counted from 0) with the day pair; night 20 to 3 with the night pair | `WildEncounters_ReplaceTimedEncounters`, `TimeOfDayForHour` | Yes: the hours are Diamond's 4, 10 and 20 |
| Repel: cancelled when the level of the first member neither fainted nor an egg is above the wild level; on land and water, not rods | `RepelPreventsEncounter` | Yes |
| Keen Eye, Intimidate: half cancelled at or under the lead's level minus 5, with a lead above level 5 | `FirstMonAbilityPreventsEncounter` | Yes |
| Hustle, Vital Spirit, Pressure: on land half the time the species' highest slot; on water and rods half the time the top of the range | `TryFindHigherLevelSlot`, `GetWildMonLevel` | Yes |
| Magnet Pull, Static on land: half the time a pick among the Steel or Electric slots, unless none or all are | `TryGetSlotForTypeMatchAbility` | Yes |
| An egg as lead: no ability counts | `InitEncounterFieldParams` | Yes |
| A cancelled encounter is not rolled again | `TryGenerateWildMon` | Yes |

**The one difference in the code changes no number,** and it is Diamond's: on water and rods the Static check overwrites Magnet Pull's pick (the source marks it a bug), while the bot applies Magnet Pull everywhere. No Platinum water or rod table has a Steel slot.

Not compared, since the bot models none of them: Poké Radar patches, Sweet Scent, a partner's double battles, roaming Pokémon, Feebas tiles, honey trees, and everything that only changes how often a battle comes (Illuminate, Arena Trap, Stench, flutes, the Cleanse Tag).

The game's own arithmetic is slightly off the nominal weights (`rand / 656`): the 1 % slot is really 0.90 %. That is the same on every Gen 4 game and is not modelled.

## The follow-up run

Run on 2026-12-29, granted by the Emulator gate: one EmuHawk, Platinum, ports 20600 and 20601, the same ROM copy and a fresh copy of the owner's save, 14 minutes, one launch. ApiHawk beside a Lua script (`server.lua`) that takes savestates and writes the patch below. **The emulator ran unthrottled, at 200 to 300 frames a second** (the config copy has `ClockThrottle` off), so this run's results are in frames; a time in seconds is frames over 60.

## The clock and the Repel counter

| What | Where | Seen |
|---|---|---|
| The clock | static `0x021BF5C8`; the date at `+0x10` as four i32: year from 2000, month, day, weekday (0 Sunday); the time at `+0x20` as three i32: hour, minute, second | (26, 12, 28, 1) and (12, 1, 4), the second counting up. So weekday `0x021BF5E4`, hour `0x021BF5E8`. A second copy 0x1C further on, as on Diamond |
| Repel steps left | u8 `B + 0x15067`, with `B = [0x02101D2C]` | Using a Repel from the bag changed this byte from 0 to 100 |

- The Repel was put in the bag by a memory write (item 79 in the first slot of the items pocket, `B + 0xD624`) and used through the bag's own menu. The ball pocket is at `B + 0xDCE0`.
- **Spin takes no step.** About 380 turns on a grass tile (147, 844) under the Repel, 3,039 frames: the byte stayed 100, the tile did not change, no battle. The same Spin without the Repel gave a battle after 168 frames.
- **Running takes one a tile**: 3 tiles took it from 100 to 97. About 80 tiles of Run under it gave no battle.
- **A tap towards the way the player already faces is a step**: (149, 844) to (150, 844), and the count went down one.
- **When it ran out during a Run**, the field was no longer free and the screen read "Repel's effect wore off..." (`shots/f05-repel-out.png`), with the script task `0x0203E951` running. The Run macro repeating with B held did not close it in 2 s; one A did.
- The lead was the level 6 Chimchar against levels 2 and 3, so the whole table was blocked.

Not run: a second boot for the clock's address (it is a static), a lead whose level lets part of the table through, Keen Eye or Intimidate.

## The other warp kinds

By Diamond's method: the Sandgem Pokémon Center's door was pointed at another warp in the game's own event list (`[FS + 0x14]`, as on Diamond), the player walked in, and each set began with a soft reset to the real save. 35 warps and one tap, `warps2.log`.

| Destination tile | Taken from | Seen | Lands | Facing |
|---|---|---|---|---|
| `0x6C` | `0x6D`, `0x63` | 3 | On the tile | The way he was going |
| `0x6D` | `0x6C`, `0x62` | 3 | On the tile | The same |
| `0x62` | `0x6D` | 1 | On the tile | The same |
| `0x63` | `0x6C` | 1 | On the tile | The same |
| `0x6F` | `0x6E` | 3 | On the tile | Up |
| `0x6E` | `0x6F`, and a mat (`0x65`) | 4 | One tile south of it; the game walks him there, also after a 12-frame tap of Down | Down |
| `0x5E`, `0x5F` in a cave | Each other | 2 | On the stair tile | The way he was going |
| `0x6B`, the department store's escalators | `0x6B` | 5 | One tile past it, on the side he was moving to | The way he was going |
| `0x67`, a warp panel | `0x67` | 1 | On the panel | Down |

- **Every landing, facing and way of entering is Diamond's.** `0x6E`, `0x67` and `0x6B` warp on entering the tile; `0x6C`, `0x6D`, `0x6F`, `0x62`, `0x63` and the stairs need their direction held from the tile, and one `M` aimed one tile past with the map check and B held did it every time (13 of 13).
- A warp from the door lands on the destination tile, facing up, whatever its kind (13 of 13).
- Places: Oreburgh City, Oreburgh Gate both floors, Route 203, Oreburgh Mine, Hearthome City with the gates to Routes 208 and 212 and the Foreign Building, Ravaged Path and Route 204, the Veilstone store from the basement to the third floor (the basement is Platinum's own), the Galactic headquarters.
- **Not taken:** Hearthome's east exit (505, 726). From (504, 726) the player did not step onto it; nothing was read to say why. The gate to Route 209 and Amity Square were not visited.
- **A scene took the player in Hearthome City** on the walk from the south gate to the Foreign Building's door: the script task ran for a minute and the chain was dropped. The door was then reached from inside instead.

## The forced shiny, the catch and both saves, for the QA scenarios

**The owner catches by hand** (2026-12-29: "i catch all the pokemon by hand. so it should just expect to resume at the overworld"). So nothing here is for the hunt: these are the steps a QA scenario needs to catch without him.

**The shiny.** Platinum's overlay 6 (loaded at `0x0223E140`, `0xB800` bytes) has the same instructions as Diamond's at the end of `TryGenerateWildMon`, where it calls `CreateWildMon` (`0x02241CC0`). The patch sends that call to `CreateWildMonShinyWithGenderOrNature` (`0x02241BAC`).

| Address | Original | Patched |
|---|---|---|
| `0x02241F0A` | `9600` | `9500` |
| `0x02241F0C` | `9001` | `9601` |
| `0x02241F1A` | `1C2B` | `682B` |
| `0x02241F1C` | `0400` | `9E0C` |
| `0x02241F1E` | `0C00` | `9602` |
| `0x02241F22` | `FECE` | `FE44` |

- Found in the ROM, then run: on the free field the six read their originals. Written each frame, each only where its original is read, as a BizHawk cheat with `Equal` does.
- **7 encounters with it on, 7 shinies** for trainer 55981 / 18734 (shiny values 2, 6, 4, 1, 5, 4 and 5), Starly or Bidoof at level 2 or 3, setup flags 0, one wild Pokémon, the menu reached with no press (so without B), by Spin and by the bot's Run macro (movement commands 90 and 91). One was checked for its checksum: good.
- In a battle the six addresses hold other code (`5862 4382 0000 B510 1C0C 2101`). With the writing stopped during a battle they read their originals on the next free field, and the next encounter was plain (shiny value 39352).
- The `.cht` file for BizHawk has to carry its database name for this ROM, "Pokemon - Platinum Version (USA) (Rev 1)" (from the orchestrator; loaded and toggled by hotkey later that day, see "B through the opening and after Run").

**A full party by RAM writes.** Slot 1's 236 bytes into slots 3 to 6 (`B + 0xD094 + 236 × n`), then the count at `B + 0xD090` to 6. All six read good. With six in the party, 19 of 40 reads of slot 3 on the free field failed their checksum, as on Diamond: read again, never write back from a failed read.

**The Master Ball.** Item 4 to 1 at `B + 0xDCE0`, on the field; the battle's bag then showed "Master Ball x15".

**The bag**, with `BS = [APP + 0x1C]` and `BAG = [BS + 0x19C]`: u8 `BAG + 0x114A` is the state, u8 `BAG + 0x114C` the page. The offsets are Diamond's.

| Touch | Confirmed by | Sent |
|---|---|---|
| BAG `S.40.170.3` | menu byte 1 → 8 (7 on Diamond), state 1, page 0 | 25 frames after the menu read, as the Run touch |
| POKé BALLS `S.192.50.3` | state 2, page 1 | at once after page 0 read |
| The ball `S.64.30.3` | state 3, page 2 | at once |
| USE `S.100.180.3` | the catch's state 1 | 20 frames after page 2 |

Each was taken on the two catches run (2 of 2); only the wait before the Run touch was swept on Platinum, the others are Diamond's values tried.

**The catch**, with `T = [CTX + 0x178]` and the state i32 `T + 0x28`, the offsets Diamond has:

| State | What | The press |
|---|---|---|
| 1 to 12 | the ball, about 1,390 frames | none |
| 13 | the Pokédex page, only for a species not yet owned | A. From a savestate taken just after the state first read: not taken at 0 to 45 frames, taken from 50 to 120. Sent 60 frames after the first read on the second catch, it was **dropped**; the state stayed 13 and a second A was taken |
| 19 | "Give a nickname to the caught …?" | one touch on No, `S.128.155.3`: taken at 0, 10, 20, 30, 40 and 60 frames after the state read |
| 24 | the message that it went to the PC, with a full party | none |
| 32 | done; then the result byte reads 4 (`work + 0x2420`), and the field is free about 230 frames after the No touch | none |

- A dropped press left the state as it was, so sending it again is safe. For the Pokédex page, 90 frames after the state first reads has room on both games.
- With room, the Pokémon was in party slot 2, shiny. With six it was in box 1, slot 1 (`B + 0x19F24`).

**The saves**, by the bot's order (X, the cursor to SAVE, the shipped macro):

| After | Text | Macro sent to free field | Counters in the file |
|---|---|---|---|
| A catch into the party | ordinary | 687 frames (11.5 s) | general (1, 1) → (1, 2), boxes not written |
| A catch with a full party | "Saving a lot of data..." | 1,617 frames (27 s) | general (1, 2) → (2, 3) in the second copy, boxes (1, 1) → (2, 3) in the first copy, with the shiny at the start of the written box |

One state is held for nearly the whole of the big save, as in the first run.

Not run: the `.cht` file with the hotkey, a second Pokémon in the box.

## Platinum's maps against Diamond's

From the two ROMs. Each map's tiles (its land chunks) and its warp list were compared by map id; the ids of Diamond's 559 maps are the same on Platinum, which adds 34.

- Of all 593 Platinum maps, 437 have the same tiles and warps as Diamond's.
- Of the 154 with wild encounters, 125 are the same and 29 differ: Eterna City, Pastoria City, Sunyshore City, the Pokémon League, Oreburgh Mine B1F, Eterna Forest, Mt. Coronet 2F, 6F and 1F North Room 2, Victory Road 1F, Stark Mountain Outside and Room 1, Iron Island B3F, Lake Verity (both), Acuity Lakefront, Route 212 South, Routes 227, 228, 229 and 230, Twinleaf Town, the Resort Area and the six Great Marsh maps.
- So the places Diamond's data drops or blocks by hand carry over where the map is the same: Solaceon Ruins, three of the four Victory Road floors, the Old Chateau's hall and Wayward Cave's mouth on Route 206. **Victory Road 1F differs** and has to be looked at again. The 29 need the generator's own check for routes over a bridge or a lift, which the flat map cannot tell from the ground.

## What the bot has and lacks for Platinum

- `GameFlavor.Pt` exists with boxes and the starter hunt. `DpptPointerService.Pt` has the top application, party, boxes, field system, map and tile, and the two position statics.
- Everything the Diamond and Pearl spec adds for `GameFlavor.DP` is missing for Platinum in the same way: the overworld reader's offsets, the wild Pokémon's address, the battle event's overlay id, the macros, the maps, the graph and the milestones.
- The goal presets take Platinum for Living Dex and Female Forms and refuse Version Exclusives.

## Decided by the owner

2026-12-28: "spike the same stuff. to the same extent with the same accepted limits." The limits are the Diamond and Pearl spec's non-goals and its follow-up save list.

2026-12-29, through the orchestrator: "the missing encounter rate tables and repel, keen eyes. and anything else we missed for the platinum spike."

2026-12-29: "i catch all the pokemon by hand. so it should just expect to resume at the overworld". The hunt sends nothing in the bag or the catch; Resume expects the free field.

2026-12-29: "you may press b where diamond pearl did for speed up in platinum". B is pressed until the battle menu reads, and after the taken Run touch until the field is free or the menu is back.

## Files

In `ShinyBotHunter.Qa/dashboard/qa-runs/20261228-pt-wild-spike/` (not committed):

| File | What it did |
|---|---|
| `Pt-Wild.nds`, `saves/owner-platinum.SaveRAM`, `saveram/` | The ROM copy, the copy of the owner's save, and the Save RAM the runs used |
| `saves/after-save-tests.SaveRAM` | The save copy after the catch, the deposit and the saves |
| `mkconfig.py`, `config.ini`, `launch-both.ps1`, `launch-lua.ps1`, `close.ps1`, `shot.ps1`, `shot.sh` | The config copy, the launchers, close by the window, screenshot |
| `stateserver.lua`, `state.py`, `states/` | Savestates on request beside ApiHawk |
| `dp.py`, `st.py`, `bt.py`, `mv.py` | The ApiHawk probe and the field and battle reads with Platinum's offsets |
| `sav.py`, `sv.py`, `save.py`, `saves.log` | The save file reader, the start menu and footer reads, the bot's save order and its log |
| `cycle.py`, `sweep.py`, `cycles.log` | Whole Spin and Run cycles and their log |
| `nav.py`, `walkto.py`, `warptest.py`, `warps.log` | The A* walk, the walk that flees and plans again, the warp landings and their log |
| `rom.py`, `arm9.py`, `land.py`, `hdr.py`, `enc.py` | The ROM's file system, the header table in arm9, land data, events, encounter files |
| `touch_sweep.lua`, `touch_sweep.log` | The single-frame sweep and the shiny opening |
| `speed_pt.lua`, `speed.log` | B through the opening and after Run, replayed from states |
| `cycle2.py`, `cycles2.log` | Whole cycles with and without B |
| `mkconfig2.py`, `pipe.py`, `cheats/` | The config copy with F24 on Toggle All Cheats, the key pipe (copied from the Diamond spike), the Platinum cheat file |
| `server.lua`, `q.py`, `sites.txt`, `followup.log` | The follow-up run: savestates and the shiny patch on request, its tools, the six sites, its log |
| `warps2.py`, `tap.py`, `warps2.log` | The other warp kinds and their log |
| `save2.py`, `saves/after-followup.SaveRAM` | The save order timed in frames; the save copy after both catches and saves |
| `ovl.py`, `dumpmaps.py`, `maps-pt.json`, `maps-d.json` | Overlay 6 from the ROM; the map comparison with Diamond |
| `rates/` | The rate comparison program and its output (`out.txt`) |
| `shots/` | Screenshots |
