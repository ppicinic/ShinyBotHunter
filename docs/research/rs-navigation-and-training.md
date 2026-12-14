# Research: map data, pathfinding and training in Ruby and Sapphire (1.2)

Date: 2026-11-15. Spike in two halves. The map half is offline, from a checkout of `pret/pokeruby` (commit `5784633`). The emulator half ran on a second EmuHawk from the QA install (sound off) on its own ports (20500/20501) with its own ROM copy and save (`SA-Path`, Sapphire 1.2, the `qa-route101` save), so the QA emulator the orchestrator uses was not touched; the copy and its save were deleted afterwards. Spec: [rs-navigation-and-training](../specs/rs-navigation-and-training.md). Builds on [rs-wild-encounter](rs-wild-encounter.md).

Checked on 2026-11-16 against `main` with the wild-encounter feature merged (`d29053c`): the addresses and macros here agree with `RsPointerService` and `Macro/Configs/RS` as built. The field-side function addresses in this doc are for 1.2 only; the profile also serves 1.1, where they were not read (spec FR-12).

## What was proved

1. **Hoenn's maps can be generated from the decomp in the HGSS scheme.** 370 of 394 maps (the 24 not built are Secret Base interiors), 249,712 tiles, one kind byte per tile as HGSS has, plus one elevation byte per tile. Both planes for every map are 504 KB raw and **53 KB gzipped** in the `maps.bin` layout HGSS uses.
2. **The data matches the game.** A search over it produced a route and one `M` macro per straight run, and the emulator walked it at the first try: Route 101 grass to the Oldale Pokémon Center counter (5 segments, across a map connection and through a door), back out over the exit mat, and later all of Route 102 into the Petalburg Pokémon Center.
3. **Healing works by rule.** Talk to the nurse, A at each text wait, A at Yes, A at the last line: HP 5 to 25 and 15 to 25, about 10.6 s, the field free at the end.
4. **Script flags and variables are in the data and in memory, and they are right.**
   - A trainer's line of sight was in the map and the search reported crossing it; the trainer stopped the player on exactly that tile. After the battle the trainer's flag (`0x500 + trainer id`, here 1598) read set in RAM, the same tiles were free, and the route got cheaper (224 to 128).
   - A script trigger tile on the route (Oldale, (9, 19)) is gated on a variable; the variable did not match and nothing fired, as predicted.
5. **A wild battle in the middle of a walk is survivable**: the segment ends, the battle is fled by the wild-encounter rules, and a new route is planned from where the player stands. Four times in these walks.
6. **Training's screens are all mapped and driven from memory**, on the first Pokémon from Lv 7 to Lv 16: fighting with a move, a level-up box (five of them), a new move with a free slot, the "Delete a move?" prompt with the forget-a-move screen, and evolution with its own move prompt.
7. **A trainer battle runs on the same press rules** (15 presses to win one), though the bot will not fight them: the owner's rule is Waiting, a Discord ping, and Resume. Its battle type (`0x0008`) is set only after the button press at the trainer's speech, from the frame after it, so the bot reads the trainer from the lock instead ("A trainer's intro speech").
8. **The in-battle switch works** and is confirmed by the battler's party index.

## The HGSS format, as read

For reference, since the Hoenn data follows it. `Scripts/Maps/MapProcessor.cs` writes and `Pathfinding/MapService.cs` reads `maps.bin`: gzip around an int count, then per map an int id, int height, int width and one byte per tile, row by row. The byte is a terrain kind, not a weight: 0 free, 1 and 2 portals, 3 grass, 4 surf, 5/6/7 right/left/down ledge, 8 rock climb, 9 whirlpool, 0x0A/0x0B/0x0C bridge, 0x0D waterfall, 0x0E ice, 0x0F cut tree, 0x10 smash rock, 0x11 a tile inside a moving NPC's range, 0x80 blocked. A standing NPC's tile is written blocked; objects whose flag starts `FLAG_HIDE` or `FLAG_MAPTEMP` are skipped; boulders go to `boulders.json`. The weights are in `PathfindingService.GetNeighboringMapPoint`: free 1, grass 3, NPC range 10 (30 while surfing), first surf tile 10, cut 10, smash 30, a turn doubles the step, and a tile the bot got stuck on carries a learned penalty. `graph.bin` holds nodes (warps and Pokémon Centers) and edges with a capability mask and a cost; A* runs inside a map and Dijkstra across the graph. The flag-gated tiles of the [HGSS pathfinder spec](../specs/pathfinder-maps-flags-hms.md) (kind 0x12, `flagged.json`, edges with required flags) are specified and not built.

## Hoenn's source data

Everything needed is in the checkout, no ROM unpacking:

- `data/maps/map_groups.json`: the order that gives each map its id, group × 256 + number, the same two bytes the game keeps at `gSaveBlock1.location`.
- `data/maps/<Name>/map.json`: the layout, `connections` (direction, offset, neighbour), `object_events` (tile, elevation, movement type and range, trainer type and sight, script, flag), `warp_events` (tile, destination map and warp number), `coord_events` (tile, variable, value, script), `bg_events`.
- `data/layouts/layouts.json` and each layout's `map.bin`: one 16-bit cell per tile, metatile id in bits 0 to 9, collision in bits 10 and 11, elevation in bits 12 to 15.
- `data/tilesets/*/metatile_attributes.bin`: per metatile, the behaviour in the low byte (`include/constants/metatile_behaviors.h`): tall grass, water kinds, ledges (`MB_JUMP_*`), doors, arrow warps, ice, currents, and so on.
- `include/constants/flags.h`, `vars.h`, `opponents.h`: the numbers behind the names. `data/maps/<Name>/scripts.inc` links a trainer object's script to its `TRAINER_*` id.

## The generated data

`rsmaps.py` (prototype, Python) builds per map a kind plane and an elevation plane. The prototype's count is what it wrote; the `Data/RS` count is the committed generator data as of #440 (a count over `maps.bin`, and the generator's printout for objects and triggers).

| Kind | Byte | From | Prototype count | `Data/RS` count (#440) |
|---|---|---|---|---|
| Free | 0x00 | no collision, plain behaviour | 59,013 | 64,176; 55,263 since #518 |
| Portal | 0x01 | a warp event's tile | 1,108 | 988 |
| Grass | 0x03 | every land-encounter behaviour (corrected 2026-11-24, below) | 5,972 | 6,066; 14,979 since #518 |
| Surf | 0x04 | every water behaviour, currents included | 55,450 | 52,464 |
| Ledges right, left, down | 0x05, 0x06, 0x07 | `MB_JUMP_EAST`, `_WEST`, `_SOUTH` | 132, 171, 647 | 132, 171, 647 |
| Waterfall | 0x0D | `MB_WATERFALL` | 196 | 196 |
| Ice and other sliding or special floor | 0x0E | ice, slides, cracked floor, rails, slopes | 946 | 947 |
| Cut tree, smash rock | 0x0F, 0x10 | objects by their graphic | 36, 40 | 36, 40 |
| NPC range | 0x11 | the box a wandering or walking NPC moves in | 2,136 | 2,366 |
| Flagged NPC | 0x12 | an object with an event flag | 512 tiles, 545 objects, every flag resolved to its number | 811 tiles, 845 objects, every flag resolved |
| Trainer sight | 0x13 | the tiles in front of a trainer, as far as its sight, in each direction its movement type faces | 1,040 tiles; 901 of 1,045 entries resolved to a trainer flag | none: not in the data (owner, 2026-11-15) |
| Script trigger | 0x14 | a `coord_event` | 192 tiles; 162 of 194 resolved to a variable id | 192 tiles; 162 of 194 resolved |
| Blocked | 0x80 | collision, standing NPCs without a flag | 122,121 | 123,614 |

Kinds 0x00 to 0x11 and 0x80 mean what they mean on HGSS; 0x12 is the HGSS spec's flag-gated NPC; 0x13 (the prototype's only) and 0x14 are new. Beside the planes, per map: the flagged objects with their flag ids, the sight tiles with their trainer flags (the prototype's only), the triggers with variable id and value, the warps with destination and whether they are arrow warps, and the connections.

Corrected 2026-11-17 (#425): Surf is not every water behaviour but the game's surfable bit (`sTileBitAttributes` in `src/metatile_behavior.c`); `MB_PUDDLE` and `MB_SHALLOW_WATER` are walked on, and the generator writes them free (0x00).

Corrected 2026-11-24 (#518): Grass (0x03) is the eight behaviours `MetatileBehavior_IsLandWildEncounter` (`src/metatile_behavior.c`) passes, the wild-encounter bit without the surfable bit: 0x02 tall grass, 0x03 long grass, 0x05 `MB_UNUSED_05`, 0x06 `MB_UNUSED_DEEP_SAND`, 0x08 `MB_UNUSED_CAVE`, 0x0B indoor encounter, 0x24 ash grass and 0x25 `MB_FOOTPRINTS`. Before, it was 0x02, 0x03, 0x09, 0x0B and 0x24: cave floor (0x08) and Route 111's desert (0x06) were Free, and 0x09 `MB_LONG_GRASS_SOUTH_EDGE`, which gives no encounter, was Grass. 55 maps changed: on Route 111 and 54 cave and indoor maps 9,188 tiles went from Free to Grass, and on Routes 119 and 120 275 went from Grass to Free (the layouts hold 9,352 and 282 such tiles; the rest are under an object, a trigger or a warp). Elevation and the side files did not change. `Data/RS` now has Free 55,263 and Grass 14,979. The search's step cost on Grass (3 against 1) now applies to cave floor and the desert too.

2026-11-17 (#440): a warp is written only where the tile's behaviour in the layout fires one (118 warp events on other tiles are not), and its landing is the tile after the game's arrival step (one tile Down off a door or stairs, 471 warps; Up off 0x6E, 2; East off an escalator or the Lavaridge B1F warp, 36).

2026-11-17 (#434, from the N1 and N1b PRs and their reviews, #437 and #441; the map count, the 24 Secret Base maps, the 15 Pokémon Centers and the warp's landing tile checked on the committed files): `Data/RS` holds all 394 maps, the 24 Secret Base interiors included, though nothing routes into them (the prototype's 370 above left them out). The side file is `events.json.gz`. A warp carries the tile it lands on (`ToX`, `ToY`), not the destination's warp index. 50 warp events are dropped: 41 lead to an unknown map, 7 sit off their own map, 2 land off their destination. Two arrival steps, at Route 121's Safari Zone entrance, land on a blocked tile, so the search does not take them. The nurse is not in the side file (she has no flag): she stands at (7, 2) in all 15 Pokémon Centers, and the bot uses the counter tile (7, 4) as a constant. Rusturf Tunnel's two rocks use permanent hide flags, so they stay 0x10 in the data after the story removes them: the route through them is simply not taken. An event's elevation is not in the side file: 1 trigger and 14 warps sit at an elevation other than their tile's, all at 0 or 1.

The gap this leaves: 42 of those 118 the game does fire, after a script rewrites the tile (`setmetatile`), which the generator does not model. They are PetalburgCity_Gym's 24 room entrances (Down mats once `VAR_PETALBURG_GYM_STATE` is 6 or more), the Trick House puzzle exits (Route110_TrickHousePuzzle1 to 8 (13, 1), stairs once the puzzle opens), the Elite Four and Champion room doors (EverGrandeCity_SidneysRoom, PhoebesRoom, GlaciasRoom, DrakesRoom, ChampionsRoom (6, 2), once the member is beaten), AbandonedShip_HiddenFloorCorridors' four (two doors and two Down mats, once unlocked), and LilycoveCity (71, 5) (a water door once opened). Before this change all 42 were written, 16 of them (the doors and stairs) as the warp they become once open. None is on a route to a Pokémon Center. For a route, such a warp is not taken, and its tile is plain ground in the data.

Where `RsMapProcessor.WarpArrow` and `ArrivalStep` come from (pokeruby at 5784633). A warp fires (`src/field_control_avatar.c`) on a step onto the tile for the behaviours `TryStartWarpEventScript` and `IsWarpMetatileBehavior` take, and for an animated door also on a press Up into it from the tile below (`map_warp_consider_2_to_inside`); on an arrow warp it fires on a press of the arrow's direction while standing on the tile (`mapheader_run_first_tag2_script_list_match_conditionally`, `IsArrowWarpMetatileBehavior`). Where the player stands when control returns depends on the behaviour of the tile the warp fired on and of the tile it lands on. Escalators walk East (`sub_8086A2C`, `sub_8086ED4`) and the Lavaridge B1F warp jumps East (`mapldr_080851BC`, `sub_8087548`); the Lavaridge 1F warp and the Mt. Pyre hole fall in place (`sub_8086748`) and the Aqua Hideout warp appears in place (`sub_8080B78`). Every other warp goes through `mapldr_default` (`src/field_fadetransition.c`, `sub_8080AE4`): off a door one tile Down (`sub_8080B9C`), off a non-animated door one tile in the facing direction (`task_map_chg_seq_0807E20C`), which `GetAdjustedInitialDirection` (`src/overworld.c`) makes North for 0x6E and South for the others.

Route 101 as the prototype built it, the planes the generator's tests pin (`RsMapProcessorTests`), one hex byte per tile for the kinds and one hex digit per tile for the elevation, row 0 at the top:

```
kinds                                     elevation
8080808080808080000000008080808080808080  00000000333300000000
8080808080808080000000008080808080808080  00000000333300000000
8080030303000000000000000003030380808080  00333333333333330000
8080030303030000000000000303030380808080  03333333333333330000
0303030303030000000000000303030303038080  33333333333333333300
0303030303000000000000000303030303038080  33333333333333333300
8080030300008007070707808003030303000000  00333300000003333333
8080070707078000000000808080800000000000  00000003333000033333
8080000000000000000000808080800080000000  00333333333000033333
8080808000800000000000808003030000000000  00003033333003333333
8080808000000000000000030303030300000000  00003333333333333333
8080808000120000000000030303030303000000  00003333333333333333
8080808000000000000000030303030303000000  00003333333333333333
8080121100000014071212070303030303000000  00333333000033333333
0311111103000012000000008080030300008080  33333333333300333300
0303030303031400000000008080030300008080  33333333333300333300
8080030303031400000000008080808080808080  00333333333300000000
8080030303001400000000008080808080808080  00333333333300000000
8080808080808080808014148080808080808080  00000000003300000000
8080808080808080808014148080808080808080  00000000003300000000
```

Three things differ from HGSS and shape the design:

- **Maps are separate, joined by connections.** HGSS stitches its outdoor world into a few big maps with one coordinate space. Hoenn's routes and towns each keep their own coordinates, and the game changes `gSaveBlock1.location` and `pos` when the player steps over the edge. So a connection is an edge between maps, as a warp is. Walking Up off Route 101 at y 0 lands on Oldale's bottom row at y 19.
- **Elevation.** A tile's elevation of 0 or 15 never blocks; otherwise the player's elevation must match (the game's `IsElevationMismatchAt`), and the player takes on the tile's elevation unless it is 15. That is how bridges and cave levels work, and it is why the second plane exists. The search state carries the elevation.
- **Two kinds of warp.** A door is entered by walking onto its tile. An arrow warp (`MB_*_ARROW_WARP`, the mat inside a building) fires when the player stands on it and presses its direction. The search needs both.

## HMs in the data and the search

The owner asked for every HM to be modelled now, with the reads that say what the party can use left for later. Checked offline with the prototype, each route with and without its capability:

| HM | In the data | Route without | Route with |
|---|---|---|---|
| Cut | 36 trees, by the object's graphic | Petalburg Woods south door to (22, 10): none | found, through the trees at (19, 10) and (19, 11) |
| Rock Smash | 40 rocks, by the object's graphic | Rusturf Tunnel (20, 4) to (28, 4): none | found, through the rock at (24, 4) |
| Surf | 55,450 water tiles, by behaviour | Route 103 west bank (10, 10) to east bank (50, 12): none | found, 46 steps |
| Waterfall | 196 tiles on five maps (Ever Grande, Routes 114 and 119, Meteor Falls, Victory Road) | not routed in the spike | |
| Strength | 60 boulders on nine maps (Fiery Path, Seafloor Cavern, Victory Road, Shoal Cave, a Trick House room) | listed; the push rule is HGSS's and was not simulated | |
| Dive | the surface and underwater maps are joined by `dive` and `emerge` connections in `map.json` (eight maps have one); 3,531 deep-water tiles | not routed in the spike. The owner's call: Dive is a warp between maps, so it is an edge in the cross-map search with a capability, not a tile kind | |

Water needed one rule the land does not: water tiles sit at elevation 1 beside land at 3, and the game lets a surfer on and off regardless, so the elevation check is skipped when either tile is water.

None was used on the emulator: the save has no HMs or badges.

## Search and macros

The prototype searches tile by tile across maps (Dijkstra over map, x, y, elevation), with HGSS's costs: free 1, grass 3, NPC range 10, a turn doubles; a live trainer sight tile 40, a live trigger 200, a door or arrow warp 20. Flags make a flagged NPC's tile free when the flag is set (the game hides the object) and a sight tile free when the trainer's flag is set; a trigger is live only when its variable holds its value. The routes here (20 to 110 steps over up to four maps) were found at once.

Segments: one `M` macro per straight run, `M.<dir>.<coordinate>.<address>:H.B.1`, with the addresses of the wild-encounter research (`0x02025732` for x, `0x02025734` for y) and B held. Observed on the emulator:

- A run can cross a connection or go through a door inside one macro, because the coordinate it waits for is the destination map's. `M.Up.17` from Route 101 row 0 ends on Oldale row 17; `M.Up.4` from outside the Pokémon Center door ends at the counter, held through the fade.
- An arrow warp is `M.Down.<y outside>`: the player presses Down on the mat and the coordinate is only reached after the warp.
- B is held only while a macro carries the hold: the next macro replaces the last one's held B, so every segment carries its own `:H.B.1` ("The navigator: the walk and the nurse, read frame by frame").
- After each segment the bot waits for the macro to end, the field free, and the map and tile it expected. A segment that does not get there in 20 s is "stuck", and a battle bit during a segment ends it.

The five macros of the walk from Route 101 (14, 4) to the Oldale Pokémon Center counter (7, 4), route cost 45, from the spike's `rsmaps.py` on pokeruby 5784633 and from `RouteSearch` on the committed `Data/RS` (#426, the unit test `Route101ToOldaleCenter_GivesTheFiveMacros`), with the map and tile each ends on:

| Macro | Ends on |
|---|---|
| `M.Left.8.33707826:H.B.1` | Route 101 (8, 4) |
| `M.Up.0.33707828:H.B.1` | Route 101 (8, 0) |
| `M.Up.17.33707828:H.B.1` | Oldale Town (8, 17) |
| `M.Left.6.33707826:H.B.1` | Oldale Town (6, 17) |
| `M.Up.4.33707828:H.B.1` | Oldale Pokémon Center 1F (7, 4) |

| Walk | Segments | Result |
|---|---|---|
| Route 101 (14, 4) to Oldale Pokémon Center (7, 4) | 5 | arrived; 33, 41, 26, 48, 181 frames |
| Back to Route 101 (14, 4) | 6, then 1 | a wild battle on the last run; fled; re-planned; arrived |
| Route 101 to Petalburg Pokémon Center | 15 | stopped on Route 102 (33, 16) by the trainer the route said it crossed |
| Route 102 (33, 16) to Petalburg Pokémon Center, the trainer beaten | 9, re-planned three times | arrived in 59 s through three wild battles, no trainer |

2026-11-17 (Q1e, PR #463): the return row is the spike's prototype. On the committed `Data/RS`, `RouteSearch` from the counter (7, 4) to Route 101 (14, 4) gives five segments: `M.Down.8` to (7, 8) on the mat, `M.Down.19` to Oldale Town (6, 19), the arrow warp and the run on south past the landing (6, 17) in one macro, then `M.Right.10` to (10, 19), `M.Down.4` to Route 101 (10, 4) and `M.Right.14` to (14, 4). W2 and R3a below walked the exit as `M.Down.17`, as the search gave it then; `M.Down.19` is not read in this doc.

## Flags, variables and trainers in memory

| What | Address | Seen |
|---|---|---|
| Event flags | `gSaveBlock1 + 0x1220` = `0x02026954`, 0x120 bytes, bit `id & 7` of byte `id >> 3` | 171 set on the save; 172 after the trainer |
| Trainer flag | flag `0x500 + trainer id` | Calvin (318): 1598, clear before the battle, set after |
| Variables | `gSaveBlock1 + 0x1340` = `0x02026A74`, 16 bits each, index `id − 0x4000` | `VAR_OLDALE_STATE` did not hold the trigger's value |
| Battle type | `gBattleTypeFlags` `0x020239F8` | `0x000C` in the trainer battle (wild `0x0004` plus trainer `0x0008`); `0x0008` only from the frame after the last button press at the speech, and stale before it ("A trainer's intro speech") |

The one live sight tile the bot crossed could not be avoided: the trainer's three tiles span the only corridor. The owner's rules (2026-11-15): a trainer battle puts the bot into Waiting with a Discord ping, and Resume carries on once the operator has won; and lines of sight stay out of the map and the route altogether. The prototype's sight kind (0x13) and its cost are therefore not carried into the spec. A trainer matters to a route only as an NPC: one that walks a path, or a beaten one still standing on its tile.

## A trainer's intro speech, read before the battle

Added 2026-11-17 (N5, #428), from a second spike on the QA emulator (sound off): `SA-Wild` (Sapphire 1.2) and `RU-Wild` (Ruby 1.2), one at a time, each on the `qa-route101` save. Every row below is one cmd 0x05 request, so all its values are from one frame; frames are `gMain.vblankCounter1`. The bot pressed nothing; the A presses here were the spike's, to see what follows. Values marked observed were read on the emulator; values marked not read are from the decomp (`pret/pokeruby`) only. The owner's decision from it (2026-11-17): "Detect the speech", that is, read the trainer before any press.

### What the game does (decomp, not read)

- A trainer who sees the player: `TrainerWantsBattle` (`src/battle_setup.c`) calls `BattleSetup_ConfigureTrainerBattle`, which zeroes and then fills `sTrainerBattleMode`, `gTrainerBattleOpponent` and the speech pointers, starts `EventScript_StartTrainerBattle` and locks the field, all in one call. The script waits for the walk-up (`special EndTrainerApproach`, `waitstate`) and goes to `EventScript_DoTrainerBattle`.
- A trainer the player talks to: the object's script runs `trainerbattle`, the same `BattleSetup_ConfigureTrainerBattle`, then `EventScript_TryDoNormalTrainerBattle`: the after-battle script if the trainer's flag is set, otherwise `EventScript_DoTrainerBattle`.
- `EventScript_DoTrainerBattle` (`data/scripts/trainer_battle.inc`): `special ShowTrainerIntroSpeech`, `waitmessage`, `waitbuttonpress`, `trainerbattlebegin`. So the battle type cannot be read before someone presses a button. The rematch scripts have their own copy of the same three commands.
- Nothing clears `gTrainerBattleOpponent` afterwards; only the next `trainerbattle` writes it. The flag `0x500 + id` is set in `CB2_EndTrainerBattle` when the player did not lose.

### Addresses

All RAM, the same on both games.

| What | Symbol | Address | Read as | Status |
|---|---|---|---|---|
| The trainer being fought | `gTrainerBattleOpponent` | `0x0202FF5E` | u16 | observed on Sapphire 1.2 and Ruby 1.2: 0 on the save, 318 from the frame Calvin locked the field, 615 when Rick was talked to (`TrainerBattleOpponent`) |
| Its neighbours | `sTrainerBattleMode` `0x0202FF5C`, `sTrainerObjectEventLocalId` `0x0202FF60`, `sTrainerIntroSpeech` `0x0202FF64` | | u16, u16, u32 | observed: mode 0, local id 0, the intro pointer a ROM text address that differs per game |
| Script status | `sGlobalScriptContextStatus` | `0x030005B0` | u8 | observed: 0 a script is running, 1 stopped in a `waitstate`, 2 no script (`ScriptContextStatus`) |
| Script context mode | `sGlobalScriptContext.mode` | `0x030005B9` | u8 | observed: 2 while a native function is polled, 1 bytecode, 0 no script |
| Script native | `sGlobalScriptContext.nativePtr` | `0x030005BC` | u32 | observed; stale after the script ends: it still read `WaitForAorBPress` in the free field and through a whole battle |
| Script pointer | `sGlobalScriptContext.scriptPtr` | `0x030005C0` | u32 | observed; 0 when no script |
| Field message window state | `gFieldMessageBoxWindow + 0x16` | `0x0202E892` | u16 | observed: 0 idle, 1 and 3 printing, 2 and 6 for a frame between lines, 9 waiting at a `\l`; 5 and 8 not read in the field here, though the nurse readings later saw 8 at each of her page breaks ("The navigator: the walk and the nurse, read frame by frame") |
| Message box mode | `sMessageBoxMode` | `0x030005A8` | u8 | observed: 2 while the window prints or waits, 0 once the text has finished, though it is still on screen |
| Trainer flag | flag `0x500 + id` in `0x02026954` | Calvin 1598: `0x02026A1B` bit 6; Rick 1895: `0x02026A40` bit 7 | bit | observed |

The ROM values differ by game: `WaitForAorBPress` is `0x080670E5` on Sapphire 1.2 and `0x080670E1` on Ruby 1.2 (observed); `EventScript_DoTrainerBattle` is `0x0819F8A2` and `0x0819F912` (observed as the script pointer).

### Readings

Calvin (trainer 318, Route 102 (33, 14), faces down, sight 3). Sapphire crossed his sight on row 17 (he walks two tiles); Ruby on row 15 (he is adjacent and does not walk). Every value in this table is observed.

| State | Game | Lock | In battle | Opponent | Flag 1598 | Script status / mode | Native | Script pointer | Field window | Battle type | Map, tile |
|---|---|---|---|---|---|---|---|---|---|---|---|
| (a) save as loaded | SA | 0 | 0 | 0 | 0 | 2 / 0 | 0 | 0 | 0 | `0x0000` | (0, 16) (14, 4) |
| (a) | RU | 0 | 0 | 0 | 0 | 2 / 0 | 0 | 0 | 0 | `0x0000` | (0, 16) (14, 4) |
| a sign read before any trainer, at its button wait | RU | 1 | 0 | 0 | 0 | 0 / 2 | `WaitForAorBPress` | `0x0819F811` | 0 | `0x0000` | (0, 17) (40, 10) |
| (b) first locked frame | SA | 1 | 0 | **318** | 0 | 0 / - | `0x08064DD9` | `0x0819F7BC` | 0 | `0x0000` | (0, 17) (33, 17) |
| (b) | RU | 1 | 0 | **318** | 0 | 0 / 2 | `0x08064DD5` | `0x0819F82C` | 0 | `0x0000` | (0, 17) (33, 15) |
| (b) the walk-up | both | 1 | 0 | 318 | 0 | 1 / 1 | the same | `…7C3` / `…833` | 0 | `0x0000` | |
| the speech printing | both | 1 | 0 | 318 | 0 | 0 / 2 | `IsFieldMessageBoxHidden` | `DoTrainerBattle + 4` | 1, 3, 6, 2, 3 | `0x0000` | |
| (c) the speech waits at its `\l` | SA | 1 | 0 | 318 | 0 | 0 / - | `0x08064CA9` | `0x0819F8A6` | **9** | `0x0000` | (0, 17) (33, 17) |
| (c) | RU | 1 | 0 | 318 | 0 | 0 / 2 | `0x08064CA5` | `0x0819F916` | **9** | `0x0000` | (0, 17) (33, 15) |
| (c2) after one A: the last line is up, the script waits for a button | SA | 1 | 0 | 318 | 0 | 0 / - | **`0x080670E5`** | `0x0819F8A7` | **0** | `0x0000` | |
| (c2) | RU | 1 | 0 | 318 | 0 | 0 / 2 | **`0x080670E1`** | `0x0819F917` | **0** | `0x0000` | |
| the frame after the second A | both | 1 | 0 | 318 | 0 | 1 / 1 | stale | `+ 6` | 0 | **`0x0008`** | |
| (d) in the battle, "… would like to battle!" waiting | both | 1 | 1 | 318 | 0 | 1 / 1 | stale | `+ 6` | 0 | `0x000C` | |
| the return from the battle (won) | both | 1 | 0 | 318 | **1** | 1 / 1 | stale | `+ 6` | 0 | `0x000C` | |
| (e) free field after winning | both | 0 | 0 | **318** | 1 | 2 / 0 | stale | 0 | 0 | `0x000C` | |
| (f) talking to the beaten Calvin, at the button wait | SA | 1 | 0 | 318 | 1 | 0 / 2 | `WaitForAorBPress` | `0x0819F8EE` | 0 | `0x000C` | (0, 17) (33, 17) |
| (f) a sign, at the button wait | SA, RU | 1 | 0 | 318 | 1 | 0 / 2 | `WaitForAorBPress` | `0x0819F7A1` / `0x0819F811` | 0 | `0x000C` | (0, 17) (40, 10) |
| (f) a wild battle starting, in it, and the free field after fleeing | RU | 1, 1, 0 | 0, 1, 0 | 318 | 1 | 2 / 0 | stale | 0 | 0 | `0x0000`, `0x0004`, `0x0004` | (0, 17) (31, 14) |
| Rick (615), unbeaten, talked to from outside his sight, at the button wait | RU | 1 | 0 | **615** | 1598: 1, 1895: **0** | 0 / 2 | `WaitForAorBPress` | `0x0819F917` | 0 | `0x0004` | (0, 17) (26, 15) |

"-" is a value not in the snapshot on that run (the mode byte was added after the Sapphire speech). "stale" is the last native the script set, still in memory.

What the table says:

- The id is there from the first locked frame, in the same read as the lock, before the "!" and the walk-up.
- The id is never cleared: it read 318 in the free field after the win, at a sign, at the beaten trainer and through a wild battle. `gBattleTypeFlags` is stale the same way (`0x000C` in the field after the trainer, until the wild battle wrote `0x0004`).
- The trainer's flag is the only thing that tells a stale id from a live one. It is set on the return from the battle, about 35 frames before the lock clears.
- The battle type is `0x0008` only from the frame after the last A at the speech. Unpressed, it stays at whatever the last battle left.
- The field window's state is not enough to see a speech waiting: the last line of Calvin's speech, and the whole of Rick's one-page speech, wait with the window at 0. The wait there is the script's `waitbuttonpress` (mode 2, native `WaitForAorBPress`); a sign's message ends the same way. The native alone is not enough either, because it stays in memory after the script ends.
- Talking to a beaten trainer runs `trainerbattle` again (the id is written again) and shows the after-battle message; the flag is what keeps that from looking like a challenge.

### Timings

All observed.

| | Sapphire, two tiles of walk-up | Ruby, adjacent |
|---|---|---|
| Lock to the speech starting to print | 108 frames | 75 frames |
| Lock to the first wait (window 9) | 180 frames (3.0 s) | 148 frames (2.5 s) |
| A at the `\l` to the script's button wait | 34 frames | 33 frames |
| A at the button wait to the battle bit | 157 frames | 156 frames |
| The trainer's flag set to the field free | 35 frames | 34 frames |

A walk-up tile costs about 16 frames. Talked to (Rick): 3 frames from the A to the text, 67 to the button wait. Unpressed, the speech sat for 59 s on Sapphire at the `\l` and 15 s on Ruby at the button wait; nothing moved.

### The rule the bot uses

In one read, on one frame: the field lock is not 0, the battle bit is clear, the script status is not 2, `gTrainerBattleOpponent` is not 0, and flag `0x500 +` that id is clear. It needs no per-game address and no window read. The bot reads it once, when a seek's field has stayed locked for 4 s (`SeekLockHandOff`). That is above both wild transitions from the lock to the battle bit: the short one, about 1.4 s ([rs-wild-encounter](rs-wild-encounter.md) "What memory shows through one cycle"; 1.6 to 2.1 s in the QA logs), and the long one a lead at or below the wild level gets, 152 frames, about 2.7 to 3.2 s with polling (the same doc, "Reaching 304 an hour"). The speech waits unpressed from 148 to 180 frames on, so the later read costs nothing. If a transition ever crossed the hand-off, it would cost one one-frame read, false because the script status is 2 during a wild battle's start, and the battle would then go on as normal.

| Row of the readings | The rule |
|---|---|
| (a) save as loaded | false (lock 0) |
| a sign before any trainer | false (id 0) |
| (b) first locked frame, both games | **true** |
| (b) the walk-up (status 1) | **true** |
| the speech printing | **true** |
| (c) at the line break | **true** |
| (c2) the last button wait | **true** |
| the frame after the last A, and the ~157 frames up to the battle bit (status 1, flag clear) | **true** |
| (d) in battle | false (battle bit) |
| the return from a won battle | false (flag set) |
| (e) free field after winning | false (lock 0, flag set) |
| (f) the beaten trainer talked to | false (flag set) |
| (f) a sign after winning | false (flag set) |
| (f) a wild battle starting | false (status 2) |
| (f) in it | false (battle bit) |
| (f) after fleeing | false (lock 0) |
| Rick (615) talked to, flag 1895 clear | **true** |

The rule stays true from the first locked frame until the battle bit sets, not only until the last A. The spike's fuller rule, which also asks for a field message waiting (window state 5, 8 or 9, or mode 2 with the native `WaitForAorBPress`), is true only at the speech's waits; it needs the per-game `WaitForAorBPress` and is not used.

**Known limit (decomp only, not read on the emulator).** After a trainer battle the player **lost**, the id stays and the flag stays clear, so the rule holds for every later script until another `trainerbattle` runs: the next script the seek meets reads as that trainer. A wild roll is not affected (status 2). The script pointer would fix it: it read `EventScript_DoTrainerBattle + 4` while the speech printed and waited at a `\l`, and `+ 5` at the button wait, for both trainers (Sapphire `0x0819F8A6` / `0x0819F8A7`, Ruby `0x0819F916` / `0x0819F917`, observed). That costs two ROM constants per game, and the rematch scripts have their own (not read).

### Ruby against Sapphire

Nothing differs in RAM: the same addresses, the same values, the same order of states (observed). Only the ROM values differ: `WaitForAorBPress`, the script addresses, the text pointers and callback 2.

### Not read

- A lost trainer battle (the limit above), a rematch, a double battle, the "not enough Pokémon" speech, a no-intro battle (`trainerbattle_no_intro`: no speech, straight to the battle bit with type `0x0008`; the backstop's case), a gym leader or other `CONTINUE_SCRIPT` mode (the mode word was 0 in every read here).
- A trainer that walks more than two tiles, or one whose speech uses `\p` (window states 5 and 8 were not seen in the field here, only 9).
- On Sapphire: the talk-started speech, the sign before any trainer, the wild battle after the trainer (Ruby only). On Ruby: talking to the beaten trainer (Sapphire only).
- Versions 1.0 and 1.1.

### Evidence

Not committed, kept in the orchestrator's session scratch folder: `t.py` (the one-frame snapshot), `walk.py`, `talk.py`, `fight.py`, `log.txt` (every change of the snapshot through both runs, 529 lines), `shots/` (the speech on both games, Rick's speech). Both SaveRAM files and their backups were restored from the pristine copy afterwards; the flash (first 131,072 bytes) of each was unchanged before the restore.

## The navigator: the walk and the nurse, read frame by frame

Added 2026-11-17 (N4a, #429), from a third spike on the QA emulator (sound off): `SA-Wild` (Sapphire 1.2) then `RU-Wild` (Ruby 1.2), one at a time, each on the `qa-route101` save. These are the readings W1 to W9, N1 to N6, R3a and R3b of the navigator plan (#429). Every reading is one request of 16 blocks, so all its values are from one frame; the snapshot was logged on every change with its frame (`gMain.vblankCounter1`), and reads came on about four frames in five. Values marked observed were read on the emulator; values marked not read are from the decomp (`pret/pokeruby`) or from the data only. HP was lowered by writing the party record's HP in the free field; nothing else was written.

### What the readings change

1. **B does not stay held across segments** (observed). `RunHold` (`H.B.1`) on the first segment keeps B down after that macro ends, but the next `macro_string` replaces it: on the frame the second segment starts `heldKeys` reads the direction only, and the player walks (16 frames a tile) for the rest of the route. With `:H.B.1` on every segment, B is down on every read (`heldKeys` bit 1), `newKeys` shows B only on the first frame of the first segment, and the player runs at 8 frames a tile, also straight after a door's fade with no new B press. FR-8 joins `RunHold` to every segment for this.
2. **The tile transition reads 0 during a turn in place** (observed). During `SpinUp`'s turn `tileTransitionState` (`gPlayerAvatar + 3`, `0x0202E85B`) reads 0 the whole time while `runningState` is 1 for 8 frames. An A sent on the turn's second frame was taken, because the facing byte already reads up from the turn's first frame. An A sent mid-step (tile transition 1) was dropped. So a talk gated on the free field, tile transition 0 and the facing up is safe, though tile transition 0 does not mean the turn has ended.

### The walk

The segments, each its own macro, none cleared between: `M.Left.8.33707826:H.B.1`, `M.Up.0.33707828`, `M.Up.17.33707828`, `M.Left.6.33707826`, `M.Up.4.33707828` (Sapphire, the macros as `RouteSearch` gave them before FR-8 changed), and the same with `:H.B.1` on each (Ruby). Every value in this table is observed.

| Reading | What was seen | Against the plan |
|---|---|---|
| W1, the door into the Center (`M.Up.4`, Sapphire) | Up pressed f 4632; the lock sets f 4646 with the player still on (6, 17) (the door opens); the tile reads the door (6, 16) from f 4667; the fade f 4703 to 4724; map (2, 2) tile (7, 8) from f 4737; **callback 1 reads 0 with the lock 0 on f 4738 to 4742** (the next read, f 4745, is locked again with callback 1 back); fade in to f 4766; the lock clears f 4769 with the player already on (7, 7), walking on; (7, 4) at f 4817. Longest locked run with the map and tile unchanged: **69 frames** (on the door tile). Ruby: 67 | as expected: far under 240 |
| W2 and R3a, the exit mat (`M.Down.8.33707828:H.B.1`, `M.Down.17.33707828`) | y 5, 6, 7, 8 at 16 frames a tile (no running indoors, B held); the first macro ends on the mat, y 8, free. The second: the lock and the fade from about f 14165 with y still 8; map (0, 10) tile (6, 16) first read f 14242 with callback 1 0 and the lock 0 (to f 14246); locked again f 14249 through the fade in; **the game's exit step is locked**: tile (6, 17) from f 14272; the macro ends there (first read after: f 14274, locked, tile transition 1); the step ends f 14289; the lock clears f 14310. The macro stopped only at 17; the player ended on Oldale (6, 17). Longest locked run unchanged: 65 frames (on the mat) | as expected |
| W3, the connection (`M.Up.0`, `M.Up.17`) | the lock, callback 1 and the fade do not change at all. The location changes on one read to map (0, 10) with **y 20** (f 4564), and y is 19 on the next (f 4565). Ruby the same (f 1130: y 20; then 19) | different in one detail: one read with a y one past the new map's last row |
| W4, a macro that ends on a door tile's own coordinate (the Oldale Mart, `M.Up.6.33707828` from (14, 7)) | the lock sets on the first frame (f 17013), before the step; tile (14, 6) from f 17033; the macro ends there (f 17034, Up let go) **locked**, on the old map, mid-step; the step ends, the fade, map (2, 4) tile (3, 7) at f 17105 (callback 1 0), free f 17135 on the mat, nothing pressed since f 17034. Longest locked run unchanged: 70 frames | different: the tile is the door on the old map as expected, but the field is locked, not free, on that frame. The rest as expected: the step finishes and the warp fires with nothing held |
| W5, B across the fade | the macros without the hold on each: B gone from the second segment on (above). With `:H.B.1` on every segment: `heldKeys` has B on every read through the door, the fade, the mat and the arrival step; the next outdoor segment runs at 8 frames a tile with no new B | different: B is held only with the hold on every segment |
| W6, a wild battle mid-run with B held | the lock f 1186 (tile (13, 4)), the battle bit f 1279: 93 frames locked with no battle bit and the tile unchanged. `newKeys` never has B from the lock on (`heldKeys` 0x22 throughout). The battle window reaches 8 at f 1488 and was still 8 at f 1639, 2.5 s later; the macro was never cleared | as expected |
| W7, Calvin seen mid-run, B and Left held, never cleared | the lock f 19855 on (33, 16) with the opponent 318 on that read; the speech prints f 19946; the window reads 9 at f 20020 and still 9 at f 20321 (5 s), `heldKeys` 0x22 on every read, `newKeys` never A or B, the tile unchanged. Locked run unchanged: 466 frames and still going | as expected |
| W8, `SpinUp` at the counter facing left | sent after f 10072; f 10073: facing byte 0x22, `runningState` 1, tile transition 0, Up in `newKeys`; f 10081: `runningState` 0, tile transition 2; f 10082: both 0. The tile unchanged | as expected, and see point 2 above |
| W9, the end of a step | on `M.Up.4` the tile reads (7, 4) from f 4817 and the macro ends there, with tile transition 1 until f 4833 (2) and f 4834 (**0**): 17 frames after y read 4. An A sent on the frame after y read 4 (tile transition 1) was **dropped**: no lock. An A sent at 0 was taken every time (4 times) | as expected: `0x0202E85B` is 1 through a step, 2 for a frame, 0 at rest; but also 0 on the first frame of a step from rest, with the new coordinate and `runningState` (`0x0202E85A`) 2 (`toHouse` f 18071, the decomp computes the transition before `player_step` starts the step; found on review of PR #469) |

Other things the walk showed (observed):

- A segment's coordinate is reached 16 frames (walking) or 8 (running) before the step ends, so the macro's end is not the player standing still. The next segment's macro, sent mid-step, takes over cleanly (no stop, no extra step).
  - 2026-11-17, the first QA run of `rs-train-heal` (#467): after the last segment, `M.Right.14…` to Route 101 (14, 4) in 24 frames, the walk declared its arrival on the tile and the Spin's first turn (Up held until the facing reads up) was sent while that step was still ending; the player walked up to (14, 3). The same walk passed when its last segment took 26 frames. So the walk's arrival waits for the running state and the tile transition to read 0 on one frame.
- After every warp the game reads callback 1 as 0 with the lock 0 for 4 to 7 frames. That is not the free field: the free-field test needs callback 1 not 0, as the wild hunt's has.
- Crossing a connection, one read shows the coordinate one row past the new map's edge (W3).
- Locked runs with the map and tile unchanged, all warps: 69, 67 and 70 (doors), 65 (mats), 59 (a house door), 43 and 36 (arrival steps). A wild battle's is 93 before its bit. A trainer's never ends. So a clock of 240 frames (4 s, `SeekLockHandOff`) that counts only a lock with the map and tile unchanged separates them.
- A trainer or a wild battle met mid-run with B and the d-pad held got no A or B (W6, W7).
- Indoors B does nothing: 16 frames a tile with it held.

### R3: the search's cut segments

The rule `RouteSearch.Segments` applies, taken from the code and the decomp, not read on the emulator: one `M` macro per straight run, `M.<dir>.<coordinate>.<RunWatchX or RunWatchY>`, each with `RunHold` joined to it (`RunEncounterEvent.RunMacro`). The next macro replaces the last one's held B, so B is held through each macro by its own hold; the walker does not clear between segments, and B is let go when it clears at the end. A run ends where the direction changes. A step that crosses (a connection, or a warp, also one to the same map) starts a run, which waits for its last tile's coordinate on the destination map. ApiHawk's `M` stops on equality from its first frame (`CommandServer.cs`, `data == btn.Destination`), so a crossing run that would wait for a coordinate the player already shows before the landing (the tile it starts on, and a door's tile) is cut at the landing tile, which waits on the axis whose coordinate is new; the rest is a run of its own. When neither axis is new, the cut run waits for the door tile's own coordinate on the run axis: the step onto a step-on warp always finishes, the warp fires at its end whatever is pressed, and any arrival step is the game's own (pokeruby `TryStartStepBasedScript`, `sub_8080AE4`). Only a step-on warp gets there: an arrow warp never lands on its mat's coordinates, and a connection always changes the run axis.

Every value in this table is observed.

| Case | Macro | What was seen |
|---|---|---|
| R3a, an arrow warp (the Center's mat) | `M.Down.8…:H.B.1`, `M.Down.17…` | above (W2): the macro ends only on 17, after the game's own exit step |
| The same from a mat whose outside row equals the mat's (the Mart: mat y 7, door (14, 6), outside (14, 7)) | `M.Down.6.33707828:H.B.1` | Down pressed f 17221, locked f 17222; map (0, 10) tile (14, 6) at f 17288; the macro ends there (y 6, the landing); the exit step to (14, 7) is the game's, locked; free f 17356 on (14, 7) |
| R3b, a door whose landing row is one already shown, so the run waits on the other axis (Oldale House 1: door (5, 7) from (5, 8), landing (3, 8)) | `M.Up.3.33707826:H.B.1` (x is watched) | Up held through the door and the fade; x reads 3 on the first read of the new map (f 18305); the macro ends there; the player stays on the mat (3, 8); free f 18337. Out by `M.Down.7.33707828:H.B.1`: ends at (5, 7), the game steps to (5, 8), free f 18511 |
| The same on the Center's escalator (Ruby: (1, 6) entered from (2, 6), landing 2F (1, 5)) | `M.Left.5.33707828:H.B.1` (y is watched) | the step onto (1, 6) f 7646, locked f 7662, the fade, map (2, 3) tile (1, 5) at f 7695, the macro ends; the game's arrival step to (2, 5) is locked; free f 7748 on (2, 5) |
| A run that stops on the warp tile's own coordinate (neither axis new) | by hand at the Mart door, W4 above | the step finishes and the warp fires with nothing held |

No crossing near Oldale or Petalburg makes the search emit the "own coordinate" form by itself. Offline (not read), 162 of the 686 step-on warps in the prototype data have a landing that shares the door's coordinates; the only ones reachable on this save are the Pokémon Center escalators, and those would need the escalator entered from the tile above it. On the emulator that step is refused (observed): `M.Down.6.33707828` from (1, 5) held Down for 9 s with the player still on (1, 5) (Ruby). The prototype's tile plane shows (1, 5) to (1, 6) as open; the committed `Data/RS` does not (checked offline, not read): on `OldaleTown_PokemonCenter_1F` (514), (1, 5) is at elevation 3 and the escalator (1, 6) at 4, so `RouteSearch` refuses the step under FR-6 as the game's `IsZCoordMismatchAt` does, and takes the escalator from (2, 6) at 0, as the emulator did (the unit test `CenterEscalator_RefusedFromAbove_TakenFromTheSide`).

### The nurse

At (7, 4) facing up, each press `H.A.2`, sent once on its gate. Sapphire run 1, with the lead at 5 of 25 HP. Every value in this table is observed.

| # | Press | The read it was sent on | Confirmed | Against the plan |
|---|---|---|---|---|
| 1 | talk | f 8290: free, tile transition 0, facing 2; native 0 (no script had run yet; on later runs the stale `WaitForAorBPress`) | locked on f 8293, 3 frames later (3 to 5 over four runs): status 0, mode 2, native `0x08064DD9` (Ruby `0x08064DD5`) | N1 as expected |
| 2 | first page break | f 8339: window **8** (states before it: 1, 3, 6, 2, 3) | window 2 on f 8340 | N2 as expected; no 5 or 9 |
| 3 | second page break | f 8388: window 8 | f 8389 | as expected |
| 4 | Yes | `Task_HandleYesNoInput` (`0x080B5505`) active in **slot 4**, `data[2]` read 1, 2, 3, (4), **5** on f 8428 to 8432; status 1, mode 1, window 0, message box mode 0, `gSpecialVar_Result` 0xFF. A sent on the read with 5 (f 8432) | f 8435: the task gone, the result 1, status 0. On Ruby run 2: sent after f 2840, gone on f 2841 | N3 as expected. `data[2]` 0 was never read: the first read with the task active shows 1 |
| 5 | "Thank you for waiting." | f 8719: window 8 | f 8722 | N4 as expected |
| 6 | "We hope to see you again!" | f 8855: window 0, status 0, mode 2, native `0x080670E5`, script pointer `0x08152ED3` | f 8857 mode 1; **f 8858 the lock 0, status 2, mode 0**, the native still `0x080670E5` (stale) | N5 as expected |

What else the nurse showed (observed):

- **Six presses, 569 frames (9.5 s)** from the first A to the lock clearing; HP 5 to 25. Run 3, from an already open dialog: 5 presses, 522 frames.
- N4, the heal itself: the read does not change for **161 frames** (f 8525 to 8686, 2.7 s) while `Task_PokecenterHeal` (`0x08085DE5`) is in the task list; the native through it is `0x08067B6D`, never `WaitForAorBPress`. After "Thank you for waiting." there is a 55-frame movement wait (the bow, native `0x08066B2D`), and the last message prints and closes by itself (window 1, 3, then 0) before the button wait.
- **The early A at the Yes is dropped** (run on both games): an A sent on the first read with the task active (`data[2]` 1) showed in `newKeys` on the frame `data[2]` read 2, and the task was still active with `data[2]` 5 and the result 0xFF 61 frames later. A second A then was taken on the next frame. So the gate is the task with `data[2]` (task + 0x0C) at 5.
- N6, Ruby: the same six presses on the same gates, 569 frames; the Yes/No task in slot 4 with `data[2]` 1, 2, 3, 4, 5 on consecutive frames; the final wait's native `0x080670E1`; the lock 0 and status 2 two frames after the last A (f 2618 to 2620). HP 6 to 25, and 9 to 25 on the run with the early A.
- The Yes/No task's function is `0x080B5505` on both games; `WaitForAorBPress` and the other natives differ by 4 between the games, as before.

### Not read

- An A or B press at the script's final button wait while B is held from a run (the walk clears its macro before the nurse).
- A trainer's last line (the script's own button wait) with B and the d-pad held: W7 held them through the `\l` wait only.
- The stairs entered from below, and the way back down the escalator.
- A Pokémon Center other than Oldale's: its counter is assumed at (7, 4) with the nurse at (7, 2), from the data.
- A party of more than one Pokémon at the nurse: the heal's unchanged stretch will be longer than the 161 frames read with one. The Switch QA scenarios, with two Pokémon, are its first run.
- The Pokérus message at the nurse.
- W1, W2 and R3a on Ruby beyond the walk in (the door, 67 frames); the Mart and house doors on Ruby.
- Versions 1.0 and 1.1.
- Added 2026-11-17 (#434, from the N4c review, PR #469), a known limit: one frame of the log (Ruby, the walk-off step after arriving by stairs) reads the field free with the running state and the tile transition both 0 while that scripted step is still running. The arrival gate is not fooled on the routes walked: input is ignored during the scripted step, and no start tile or counter tile is such a walk-off tile. A route that ends on a stair landing's walk-off tile could declare its arrival one step early.

### Evidence

Not committed, kept in the orchestrator's session scratch folder: `t3.py` (the request, the segment runner), `run3.py`, `nurse.py`, `w6.py`, `log3.txt` (2,232 lines: every change of the snapshot through both games), `shots3/`. Both SaveRAM files and their backups were restored from the pristine copy afterwards; the flash of each was unchanged before the restore.

## Healing

At (7, 4), facing the nurse at (7, 2) over the counter, with nothing held: A, then by rule until the field is free. Corrected 2026-11-17 (N4b, #447) to the readings of "The navigator: the walk and the nurse, read frame by frame", on Sapphire 1.2 and Ruby 1.2; every gate below is observed.

| Wait | Read | Press |
|---|---|---|
| The talk | the field free, the tile transition (`gPlayerAvatar + 3`, `0x0202E85B`) 0 and the facing up; an A mid-step (transition 1) was dropped, and one on a turn's second frame was taken | A, confirmed by the lock, 3 to 5 frames later |
| A field message waits | the field message window's state, `0x0202E87C + 0x16`, is 8 (5 and 9 were not seen at the nurse) | A, confirmed by the state leaving 8 on the next frame |
| The Yes/No menu | `Task_HandleYesNoInput` active with its `data[2]` (task + 0x0C) at 5; it counts 1 to 5 on consecutive frames | A (Yes is under the cursor), confirmed by the task gone within 3 frames |
| "We hope to see you again!" | status 0, mode 2 (`0x030005B9`) and the native at `0x030005BC` `WaitForAorBPress`, only after the Yes: the native alone is stale after any script ends | A, confirmed by the lock 0 and status 2 within 3 frames |

Six presses, each sent once, 569 frames (9.5 s) from the talk to the lock clearing. The first spike's A at the Yes/No was dropped and sent again because it was gated on the status byte, which turns 1 a moment before the menu takes input; an A sent while `data[2]` counts (read at 1) was dropped the same way on both games, and one at 5 was taken at once.

**Field script functions differ by game**, unlike the battle ones: `WaitForAorBPress` is `0x080670E5` on Sapphire 1.2 and `0x080670E1` on Ruby 1.2 (and `0x080670C1` on Ruby 1.0). They sit above `0x0803FBDC`, where the ROMs diverge. Anything gated on a field-script or menu function needs one value per game.

## Training

`battle2.py`: at the action menu A on FIGHT (confirmed by the controller function becoming `HandleInputChooseMove`), A on the move, A at every battle text wait, and the rules below.

| Screen | Read | Press |
|---|---|---|
| Level-up box, first page (the gains) | `gBattleStruct->atk6C_statetracker`, `0x0201609C`, is 1 | A, confirmed by 2 |
| Level-up box, second page (the totals) | the same byte is 2 | A, confirmed by 3 |
| A new move with a free slot | nothing new: one more text wait | A |
| "Delete a move to make room for …?" in battle | `atk5A_StateTracker`, `0x0201601A`, is 1; the cursor is `gBattleCommunication[1]` (`0x02024D1F`): 0 Yes, 1 No | A for Yes (confirmed by the tracker leaving 1) or B for No |
| The forget-a-move screen | callback 2 is no longer the battle's (`0x0800F809`) with the tracker at 3; the cursor is `0x02018079` (0 to 3, 4 is the new move) | Down to the slot (confirmed by the cursor), A (confirmed by callback 2 being the battle's again) |
| "1, 2 and… Poof!" and the rest | text waits | A |
| Evolution | callback 2 is the evolution scene's and `Task_EvolutionScene` is in the task list; its `data[0]` is the scene's state | nothing while it animates (B would cancel it); A at its text waits |
| Evolution's move prompt | the task's `data[0]` is 21 and `data[8]` is 4; `data[9]` is 5 for "Delete a move?" and 10 for "Stop learning?" | B for No then A for Yes ran here; the Yes path opens the same forget-a-move screen |

What ran: Lv 7 to 8 and 8 to 9 (one box each); 9 to 10 learning Water Gun into the free fourth slot; 10 to 15 in one battle (five boxes), then Bide over Mud-Slap through the forget-a-move screen; 15 to 16, evolution to Marshtomp (three text presses), Mud Shot refused. Experience was set just under each level by rewriting the experience field in party RAM, which is how QA can reach these screens in one battle.

The battle-side trackers and cursors are in `gSharedMem` and the same in every ROM. `Task_EvolutionScene` (`0x0811242D` on Sapphire 1.2) and the evolution and summary callbacks are above the divergence and need a value per game.

## The switch

From the action menu: Down to POKéMON (cursor 2), A; the party screen opens (callback 2 `CB2_PartyMenuMain`). Down moves the party cursor, which is `data[0]` of the sprite named by the party task's `data[3] >> 8` (here `0x02020142`, sprite 4). A on the slot opens SHIFT / SUMMARY / CANCEL, A on SHIFT returns to the battle in under a second; 8.7 s later the action menu is back with `gBattlerPartyIndexes[0]` (`0x02024A6A`) reading 1 and the battler's species the Zigzagoon's. The submenu's readiness was not gated in the spike (a fixed wait); the party task's function changes when it opens.

Amended 2026-11-17 (T2, #431) from the readings in the next section (observed): the party list takes keys only once callback 2 is `CB2_PartyMenuMain` and the palette fade is off, 50 to 53 frames after the read before the A on POKéMON; SHIFT takes A on the first read that shows the popup with the fade off; nothing waits for a button between SHIFT and the next action menu; and that menu came 13.3 s after the popup read (792 to 801 frames), not 8.7 s.

## The in-battle switch, read frame by frame

Added 2026-11-17 (T2, #431), from a fourth spike on the QA emulator (sound off): `SA-Wild` (Sapphire 1.2) then `RU-Wild` (Ruby 1.2), one at a time, each on the `qa-route101` save in the Route 101 grass. These are the readings S0 to S11 of the switch plan (#431). Every reading is one request of 16 blocks, so all its values are from one frame, plus the party cursor read (a second request, a frame later) while a party task is up. The snapshot was logged on every change, and on every poll from the A on POKéMON to the return to the battle; reads came on about four frames in five. Values marked observed were read on the emulator; values marked not read are from the decomp (`pret/pokeruby`) or from pret's symbol tables only.

**The second party member** was built in party RAM, not caught: the lead's 100 bytes copied to slot 2 and the party count written 2 in the free field, then that record raised to Lv 20 (experience 5,460, the level byte, HP 60 of 60 and the five stats 40 written). It was sent out, took hits, used Tackle and Growl, knocked out wild Pokémon, gained experience, levelled up and (unplanned, at Lv 21) evolved into Marshtomp. Both records have the same personality value.

### What the readings change

1. **The party task is up with the palette fade off before the fade-in starts** (observed). In all four openings (three on Sapphire, one on Ruby) the task `HandleBattlePartyMenu` first reads with callback 2 `CB2_InitPartyMenu` and the fade **off**; callback 2 stays `CB2_InitPartyMenu` for at least two reads; then callback 2 is `CB2_PartyMenuMain` with the fade **on**; the fade goes off about 22 frames later. A Down sent on the first read with the task and the fade off was dropped all three times it was tried. Every read with callback 2 `CB2_PartyMenuMain` before the list took keys had the fade on, so "the task, callback 2 `CB2_PartyMenuMain`, the fade off" was true only once the list took keys. Not every frame was sampled, so that gate is a rule from four openings, not a proof (see "Not read").
2. **The party records are swapped in memory for about 22 frames after SHIFT** (observed). While the task is `Task_809527C` and `Task_80952B4`, slot 0 of `gPlayerParty` holds the battler and slot 1 the trainee (HP read 60, 25 where it was 25, 60); they are back when the task is gone. A record read by slot in that window is the other Pokémon's.
3. **`CB2_ReshowBattleScreenAfterMenu` is per game** (observed): `0x0807ADCD` on Sapphire, `0x0807ADC9` on Ruby. The bot does not read it.
4. **`0x0202E8F4` is written only when the party menu closes** (observed: 1 after SHIFT, 0 after B) and is stale in between: it read 1 through the whole next battle's party screen, including at the refusal. The bot does not read it.

### Addresses

From pret/pokeruby's `symbols` branch, commit 78b1990, as in "Addresses from pret's symbol tables" below. `CB2_PartyMenuMain` (line 4647): Sapphire `0806af00`, Ruby `0806aefc`, revision 1 equal to revision 2. `RsPointerService.PartyMenuMainCallback2` stores them + 1 (`0x0806AF01`, `0x0806AEFD`), as RAM holds them: observed on Sapphire 1.2 and Ruby 1.2, the 1.1 values not read. `CB2_InitPartyMenu` (line 4655): Sapphire `0806b484`, Ruby `0806b480`, observed + 1 on 1.2; not a member. Revision 0 has other values for both (`0806aee0` / `0806aedc` and `0806b464` / `0806b460`; not read; the profile refuses revision 0).

### Readings

Sapphire unless noted. Every value in this table is observed unless the row says not read.

| Reading | What was seen | Against the plan |
|---|---|---|
| S0, Down on the very first read of the action menu | taken: the cursor 0 to 2 on the next read (Sapphire f 1889, Ruby f 1761) | taken, both games; the dropped Right, Down of the training round did not repeat |
| S1, the controller after A on POKéMON | `PlayerBufferRunCommand` one read after A, `OpenPartyMenuToChooseMon` with the fade on from the next, for about 21 frames with callback 2 still the battle's; then `WaitForMonSelection` with the task | as expected |
| S1 (a), the task against the fade | see point 1: the task first read 24 to 26 frames after the read before A, the fade on 4 or 5 frames after that, the fade off 50 to 53 frames after the read before A | **different** |
| S1 (b), the cursor and the sprite index | the cursor reads 0 from the first read with the task. `data[3]` reads **0 on the first read** and 0x0400 from the next (sprite 4), so the sprite index is not stable from the first read | different in that detail |
| S1 (c), the gap | every read between A and the task: callback 2 the battle's, the battle window 0, the controller as above. With the stale tracker 3 (after a move learned over a slot): tracker 3 and the script pointer the stale `0x081D8D78` on every read; callback 2 is never anything but the battle's and the party menu's, and the pointer is never `DeleteMoveYesNo` | as expected: nothing there reads as the forget screen |
| S1 (d), Down with the task and the fade on | dropped (three times, both games): the cursor still 0 when the fade ended | as expected |
| S1 (e), Down with the fade off after the fade-in | taken: the cursor 1 two or three frames after the read it was sent on (three times, both games) | as expected |
| S2, the cursor round the list (two Pokémon) | 1, 7, 0, 1, each 3 frames after the read before the press, about 5 frames apart; the task stays `HandleBattlePartyMenu`, the fade off. On a second opening (the next battle) the cursor starts at 0 | as expected |
| S3, A on the slot | the task function is `Task_HandlePopupMenuInput` 5 to 13 frames after the read before A (8, 13, 5 on Sapphire; 8 on Ruby); `data[3]` unchanged (0x0400), `gMenu.cursorPos` 0, the fade off, the party cursor still 1. A sent on the first read that shows the popup was **taken** (four times, both games) | as expected, except that the function does not change on A's own frame as far as the reads show |
| S4, A on SHIFT | `Task_809527C` on the read 2 frames later, `Task_80952B4` with the fade on 2 frames after that; `0x0202E8F4` 1 and `0x0202E8F5` 1 from the first of them; `gBattlePartyCurrentOrder` 0x01 to 0x10. The task gone 23 frames later; callback 2 `CB2_SetUpReshowBattleScreenAfterMenu` (one read, seen once), `ReshowBattleScreenAfterMenu`, `CB2_ReshowBattleScreenAfterMenu`, then `BattleMainCB2` 61 to 63 frames after the popup read | as expected |
| S4, the battle window while the party menu owns it | **0 on every read** from the A on POKéMON until callback 2 is the battle's again, in five passes through the party screen (three switches, one refusal and cancel, Ruby) | as expected: never 5, 8 or 9 |
| S5, `0x02024A6A` through the switch | 0 to 1 at 166 or 167 frames after the popup read (Sapphire twice, Ruby once), with the script pointer `0x081D8E33` (Sapphire, `BattleScript_DoSwitchOut + 0x11`; Ruby `0x081D8EA3`), the fade on (the ball), before "Go!"; it holds to the menu. The next action menu 792 to 801 frames (13.3 s) after the popup read, the action cursor 0 | as expected; the spike's 8.7 s is 13.3 s here |
| S5, the messages on the way | "… come back!", "Go! …" and the wild Pokémon's move all print and clear by themselves: the window reads 3, 6, 2, 3, 0 and **never 8**. No press between SHIFT and the menu | none is a button wait |
| S6, the party order | by decrypted record (species, experience) at the menu before, on the list, after callback 2 is the battle's again, at the next menu and after the battle: slot 0 the trainee, slot 1 the battler, every time. `gBattlePartyCurrentOrder` 0x01, 0x23, 0x45 before; 0x10, 0x23, 0x45 from SHIFT, through the battle and in the field after; 0x01 again at the next battle's intro | as expected, **except** the swap of point 2 |
| S7, a refused SHIFT (slot 0, already in battle) | the popup, then on A the task function `Task_80954C0` (`0x080954E1`) 3 frames later, `0x0202E8F6` 1, the battle window 0, callback 2 `CB2_PartyMenuMain`, the fade off; it sat so for 3 s. One A: back to `HandleBattlePartyMenu` with `0x0202E8F6` 0 about 28 frames later, the cursor 0. One B: `Task_809527C`, `Task_80952B4`, `0x0202E8F4` 0, callback 2 back to the battle's, and the action menu with the cursor on POKéMON (2) and `0x02024A6A` 0, about 100 frames after the B | as expected |
| S8, experience with a real switch | the trainee one short of Lv 8, the battler one short of Lv 21, the trainee switched out on turn one, the battler's Tackle knocked the wild Pokémon out. Texts (each a wait at 8): "fainted", the trainee's experience, "grew to Lv. 8"; box 1, 2, 3 with **getter 0**; the battler's experience, "grew to Lv. 21"; box 1, 2, 3 with **getter 1**. Levels after: 8 and 21 | as expected: 0 then 1, one 1, 2, 3 each |
| S8, the trainee alone one short | not read | time; the two-box case covers the order |
| S9, the next battle | at the intro and the first menu `0x02024A6A` reads 0 and the order 0x01 again; in the free field between they are stale (1 and 0x10) | as expected |
| S10, Ruby | S0, S1, S3, S4, S5 as on Sapphire: the same task functions and RAM values, the same frame counts within 2; only callback 2 differs (`CB2_InitPartyMenu` `0x0806B481`, `CB2_PartyMenuMain` `0x0806AEFD`, `ReshowBattleScreenAfterMenu` `0x0807AD79`, `CB2_ReshowBattleScreenAfterMenu` `0x0807ADC9`) and the script pointer | as expected, with point 3 |
| S11, "Use next POKéMON?" | the battler (battle HP written to 1) fainted on the wild Pokémon's second turn. "… fainted!" waits at 8 (one A). Then the prompt, unchanged for as long as it was left: callback 2 the battle's, the controller `PlayerBufferRunCommand`, the battle window **0**, the script pointer `0x081D8C56` (14 bytes before `BattleScript_FaintedMonTryChooseAnother`), `0x02024A6A` still 1, the party record's HP 0 for slot 1, no task. B (No): "Got away safely!" at 8, one A, the field free, outcome 4 | for the owner: the window is 0 there, so the text rule presses nothing |

### The rule the bot uses

- The party screen's cursor (the sprite `data[0]`) and the fade are read only while callback 2 is `CB2_PartyMenuMain`; before that the snapshot carries the task function alone. A Down is sent only with the list's task, that callback and the fade off, and is confirmed by the cursor leaving its value.
- A on the slot is confirmed by `Task_HandlePopupMenuInput` with the fade off; A on SHIFT is sent on that snapshot and confirmed by the function leaving the popup.
- From SHIFT to the next screen the battle event acts on, nothing is pressed and no party record is read (point 2). `0x02024A6A` at that action menu confirms the switch.
- Neither `0x0202E8F4` nor `CB2_ReshowBattleScreenAfterMenu` is read.
- A refused SHIFT (S7) reads as the battle's own turn, unchanged, and ends in the stale stop that names the switch.

### Other things seen

- The battler evolved after the S8 battle (Lv 21 Mudkip): the evolution scene ran for slot 1 and waited at "Congratulations" (window 8, one A). A battler that can evolve will, after a switch battle, as the trainee would (observed).
- The first read with the party task has `data[3]` 0, so a cursor read on that read is of sprite 0, not the cursor sprite. It happened to read 0 (observed).
- After a refused or cancelled party menu the action cursor is still on POKéMON (2) (observed).
- After the faint and the flee, the benched slot keeps HP 0 in the record, and `0x02024A6A` and the order stay stale (1, 0x10) in the field until the next battle starts (observed).

### Not read

- A real caught Pokémon as the battler (the battler is a copy of the lead; it fought and gained experience as any other).
- A party of more than two (the cursor's path past slot 1, the sprite index with more sprites).
- S8 with only the trainee one short; Yes at "Use next POKéMON?"; the refusal for a fainted Pokémon ("no energy left").
- S2, S6 to S9 and S11 on Ruby.
- Whether any single frame shows callback 2 `CB2_PartyMenuMain` with the fade off before the fade-in: none of the reads did, but reads landed on about four frames in five.
- Versions 1.0 and 1.1.

### Evidence

Not committed, kept in the orchestrator's session scratch folder: `t4.py` (the request, the cursor read, the party builder), `swA.py` (a switch battle), `swB.py` (the refusal), `log4.txt` (2,123 lines), `shots4/` (the prompt, the refusal). Both SaveRAM files and their backups were restored from the pristine copy afterwards; the flash of each was unchanged before the restore.

## Training: the readings behind the move prompt, the forget screen and the evolution scene

Added 2026-11-17 (T1r, #442), from a third spike on the QA emulator (sound off): `SA-Wild` (Sapphire 1.2), then `RU-Wild` (Ruby 1.2), one at a time, each on the `qa-route101` save in the Route 101 grass. These are the readings R1 to R8 that the T1 plan (#430) asked for. Every reading is one cmd 0x05 request of 16 blocks, so all its values are from one frame; frames are `gMain.vblankCounter1`. Values marked observed were read on the emulator; values marked not read are from the decomp (`pret/pokeruby`) only. Every value in this section is observed unless it says otherwise.

How the states were reached, all by RAM writes in the free field:

- the lead's experience set one short of a level, and its level byte (`gPlayerParty[0] + 84`) set to the level below, so the level-up offers that level's move again;
- a fourth move written into the record on Ruby;
- a second party member, made by copying the lead's 100 bytes to slot 2 and writing the party count 2, then rewritten to Mudkip, Lv 15, one short of Lv 16, holding an Exp. Share (item 182).

Wild battles by Spin, fought with the first move.

### Addresses

Checked against pret/pokeruby's symbols branch, commit 78b1990 (`pokesapphire_rev2.sym`, `pokeruby_rev2.sym`, `pokesapphire_rev1.sym`, `pokeruby_rev1.sym`). Each symbol is on the same line in all four tables, and revision 1 equals revision 2. Functions are listed as the table has them; `RsPointerService` stores them + 1, the Thumb bit, as RAM holds them. The two battle scripts are ROM data, stored as `gBattlescriptCurrInstr` holds them, with no Thumb bit.

| What | Symbol | Line | Address | Member | Status |
|---|---|---|---|---|---|
| The battle script pointer | `gBattlescriptCurrInstr` | 57 | `0x02024C10` (u32) | `BattlescriptCurrInstr` | observed (R1) |
| The move offered | `gMoveToLearn` | 101 | `0x02024E82` (u16) | `MoveToLearn` | observed (R2) |
| "Delete a move?" waiting | `BattleScript_AskToLearnMove` + 0x11 | 24455 | Sapphire `0x081D8ED2` (`081d8ec1` + 0x11), Ruby `0x081D8F42` (`081d8f31` + 0x11) | `DeleteMoveYesNo` (per game) | observed on Sapphire 1.2 and Ruby 1.2 (R1); 1.1 not read |
| "Stop learning?" waiting | `BattleScript_AskToLearnMove` + 0x20 | 24455 | Sapphire `0x081D8EE1`, Ruby `0x081D8F51` | `StopLearningYesNo` (per game) | observed on Sapphire 1.2 and Ruby 1.2 (R1); 1.1 not read |
| The forget screen's input task | `sub_809E260` | 6648 | `0809e280` + 1 = `0x0809E281`, both games | `SummaryMoveInputTask` | observed on both (R4, R7) |
| The forget screen after A | `SummaryScreen_DestroyTask` | 6646 | `0809e15c` + 1 = `0x0809E15D`, both games | `SummaryDestroyTask` | observed on both (R4) |
| The palette fade | `gPaletteFade` + 7, bit 7 (`active`, `struct PaletteFadeControl`, `include/palette.h:37`) | 177 | `0x0202F38F` | `PaletteFadeActive` | observed (R4) |
| The evolution scene's task | `Task_EvolutionScene` | 11039 | `0811242c` + 1 = `0x0811242D`, both games | `TaskEvolutionScene` (already in the table) | observed on both (R5) |

`gBattlerPartyIndexes` (`0x02024A6A`, line 31) to the end of `gBattlescriptCurrInstr` is 0x1AA bytes, one block. The callback 2 values below (the summary screen's `0x0809DE65` and `0x0809D865`, the scene's `0x08112291`, `ReshowBattleScreenAfterMenu`'s `0x0807AD7D` and `0x0807ADCD`) were observed and are not members.

### The request

`gMain` (callback 1, callback 2, the frame counter), the field lock, the battle bit, the player's controller function, the battle window state `0x03004226`, the action and move cursors, `gBattleOutcome`, `gBattlescriptCurrInstr`, `0x02016018` for 0x85 bytes (byte 0 `expGetterMonId`, byte 2 the move-prompt tracker `0x0201601A`, byte 0x84 the level-up box counter `0x0201609C`), `gBattleCommunication` (byte 1 the yes/no cursor `0x02024D1F`), the forget cursor `0x02018079`, `gMoveToLearn`, the task list `0x03004B20` (0x280), `gPaletteFade` `0x0202F388` (12), `gBattlerPartyIndexes`, and the lead battler's PP and HP (`0x02024AA4`, 6).

### R1: the script pointer at the move prompt

| State | Game | Pointer | Tracker | Yes/no cursor | Battle window | Callback 2 | Callback 1 | Forget cursor |
|---|---|---|---|---|---|---|---|---|
| (a) "Delete a move?" waiting | SA | `0x081D8ED2` | 1 | 0 | 0 | `0x0800F809` | `0x08010825` | 0 |
| (b) after B, "Stop learning?" waiting | SA | `0x081D8EE1` | 1 | 0 | 0 | battle | `0x08010825` | 0 |
| (c) after A, "did not learn" waiting | SA | `0x081D8EE9` | 1 | 0 | 8 | battle | | 0 |
| (d) next battle, "Wild … appeared!" and the first action menu | SA | `0x081D8D78` (stale) | 1 (stale) | 0 to 6 (the byte is reused), 1 at the menu | 8, then 0 | battle | | 0 |
| (a) again, the next level-up to 15 | SA | `0x081D8ED2` | 1 | 0 | 0 | battle | | 0 |
| (e) on the forget screen | SA | `0x081D8ED2` | 3 | 0 | 0 | `0x0809D865` | `0x08010825` | 0, then 1 after Down |
| (f) back in battle, "1, 2 and… Poof!" | SA | `0x081D8EF1` | 3 | 0 | 4, then 8 | battle | | 1 |
| (g) next battle's intro and menu | SA | `0x081D8D78` (stale) | 3 (stale) | | 8, then 0 | battle | | 1 (stale) |
| (a) | RU | `0x081D8F42` | 1 | 0 | 0 | battle | `0x08010825` | 0 |
| (b) | RU | `0x081D8F51` | 1 | 0 | 0 | battle | | 0 |
| (c) | RU | `0x081D8F59` | 1 | 0 | 8 | battle | | 0 |

An empty cell was not in the snapshot's log line for that state. Every row matched the plan's expectation.

- **All four constants are right.** The pointer stays on the instruction for as long as the prompt waits and leaves on the frame the answer is taken. For one frame before each yes/no the pointer is already on it with the tracker at 0 (Sapphire f 9183 and f 9966, Ruby f 2887 and f 3183).
- **The battle window is 0 at both yes/nos**, on both games, so the text-wait rule does not press there.
- The pointer also stays on `DeleteMoveYesNo` the whole time the forget screen is up (tracker 2 while the battle fades out, 3 from the frame callback 2 changes), and until 17 frames after callback 2 is the battle's again. So the pointer alone is both the prompt and the forget screen; the tracker (1 or 3) and callback 2 tell them apart.
- While a text is on screen the pointer is on the instruction **after** its `printstring`: `Ask + 4` at "… is trying to learn …", `Ask + 7` at "… can't learn more than four moves" (both wait at window 8), `Ask + 10` while "Delete a move?" prints.
- After B at "Delete a move?" the tracker reads 4 for about 55 frames (window 4 for 31 of them, then "Stop learning?" prints), then 0 for a frame, then 1 with the pointer on `StopLearningYesNo`.
- Seen once on Ruby: A with the forget cursor on the new move (4) goes back to the battle and to "Stop learning?" (`0x081D8F51`, tracker 4 then 1). B there (No) prints the two texts again and returns to "Delete a move?" (`0x081D8F42`, tracker 1).

### R2: the move offered

`gMoveToLearn` read 117 (Bide) at (a) on both games, in the same request, as expected. It turns 117 on the frame the script reaches `Ask + 4` and stays (stale) afterwards. In the evolution scene it turned 341 (Mud Shot) on the frame the task's `data[0]` became 21, and read 341 at the scene's yes/no. A move learned into a free slot also writes it (55, Water Gun). So it is meaningful only while a prompt is up.

### R3: who gets the experience

Lead Marshtomp Lv 16, one short of 17; slot 2 Mudkip Lv 15, one short of 16, with the Exp. Share. One battle, two boxes:

| Box | `expGetterMonId` (`0x02016018`) | Counter (`0x0201609C`) |
|---|---|---|
| the lead's | 0 | 0 for a frame, 1, 2 after A, 3 after A |
| slot 2's | 1 | 1, 2, 3 (straight from the stale 3 to 1 at the poll rate) |

As expected: one 1, 2, 3 per box, the getter the slot of the Pokémon whose box it is, lead first. After the last box the getter counts on to 6 within 12 frames and stays 6 (stale) until the next battle's experience script sets it 0. So the getter is meaningful only while a box or a prompt is up.

### The level-up box counter

One level (7 to 8): 0, 1 (the gains), 2 after A (the totals), 3 after A. Two levels in one battle (8 to 10): 1, 2, 3, then 0 for a frame, 1, 2, 3. **A stale 3 is left**: it read 3 through the free field and through the whole next battle, until that battle's own box set it 0 then 1. A battle with no level-up never touches it.

### R4: the forget-a-move screen

Sapphire, frames from the A at "Delete a move?" (sent after the read at f 15105; the first read with the tracker at 2 is f 15133):

| Frame | What |
|---|---|
| 15133 to 15151 | tracker 2, the battle fading out, callback 2 still the battle's |
| 15152 | tracker 3, callback 2 `0x0809DE65`; **the forget cursor is written 0 here** (seen as a change on the second and third opens, where a 1 and a 4 had been left) |
| about 15153 | Down sent before the input task exists: the cursor stayed 0. Dropped, as expected |
| 15157 | callback 2 `0x0809D865`, the palette fade starts |
| 15166 | the input task `0x0809E281` is active (not in the read at 15160), still fading |
| 15177 | the fade ends |
| 15250 | Down sent; cursor 1 at f 15251, the task function still `0x0809E281`. As expected |
| after 15262 | A sent; at f 15264 the task function is `0x0809E15D` and the fade is on. As expected (Ruby: the read before the A at f 7863, `0x0809E15D` at f 7864) |
| 15285 | callback 2 `0x0807AD7D`, then `0x0807ADCD` (`ReshowBattleScreenAfterMenu`) |
| 15321 | callback 2 the battle's; the pointer leaves `DeleteMoveYesNo` at 15338 |

- **Different from the plan: the cursor never read 4 while the screen opened.** It is set to 0 on the frame callback 2 first becomes the summary's (the frame the tracker turns 3), 14 frames before the input task and 25 before the fade ends. It reads 4 only when Down has moved it onto the new move. So the cursor says nothing about whether the screen takes input; the input task being active with the fade off does.
- A Down sent with the input task active but the fade still on (Ruby: held over about f 7057 to 7058, the fade ended at 7059) was dropped too: the cursor stayed 0. One reading, two frames from the edge.
- Down moves the cursor one row per press, 0 to 4, about 8 frames apart, each press confirmed (Ruby).
- Ruby gave the same order and the same intervals: callback 2 `0x0809DE65` to the input task 14 frames, to the fade ending 27.

### R5: the evolution scene's text waits

`Task_EvolutionScene` is `0x0811242D` on both games; callback 2 is `0x08112291`, callback 1 stays the battle's `0x08010825` and the battle bit stays set. The battle window states seen per `data[0]` (two scenes):

| `data[0]` | Window states | Waits? |
|---|---|---|
| 1, 3 to 13, 15 | 0 only | no |
| 2 ("What? … is evolving!") | 1, 2, 3, 6 | **no**: it prints and the scene goes on by itself |
| 14 ("Congratulations! …", and "… did not learn …" on the No path) | 1, 2, 3, 6, 10, **8** | yes |
| 21 with `data[8]` 1 ("… is trying to learn …") | 1, 2, 3, **8** | yes |
| 21 with `data[8]` 2 ("… can't learn more than four moves") | 2, 3, **8** | yes |
| 21 with `data[8]` 3 ("Delete a move?" printing, and "Stop learning?") | 1, 2, 3, 4, 6 | no |
| 21 with `data[8]` 4 (the yes/no) | **0** | no: the yes/no |
| 21 with `data[8]` 5, 6 (the forget screen) | 0 | no |
| 21 with `data[8]` 7 ("1, 2 and… Poof!") | 4, 1, 2, 3, **8** | yes |
| 21 with `data[8]` 8 ("… forgot …" / "And…") | 1, 2, 3, **8** | yes |
| 19 ("… learned …!") | 3, **8** | yes |
| 20 | 1, 2, 3, 10, **8** | yes |

Corrected 2026-11-17 (#434, from the Q1b review, PR #461, by pokeruby's `src/evolution_scene.c`, not read): the labels of 19 and 20 above are wrong. Case 19 prints "… learned …!" and moves on in the same frame, so that text waits at **20** (hence the fanfare's state 10 there). The only text that waits at 19 is "And…", which case 21 with `data[8]` 8 prints before it sets 19, on the Yes path only. A move learned into a free slot at the scene goes from 14 to 19 with no text, and its "learned" waits at 20.

As expected, with one difference: **`data[0]` 2 never waits**. The wait value is 8 every time (5 and 9 not seen), never during `data[0]` 3 to 13. On the No path the A presses landed at 14, 21/1 and 21/2, then B and A at the yes/nos, then one A at 14 ("did not learn"): four text presses. On the Yes path: 14, 21/1, 21/2, A at the yes/no, the forget screen, then 21/7, 21/8, 19 and 20.

### R6: which Pokémon evolves

`data[12]` was 0 when the lead evolved and **1 when slot 2 evolved** (the Exp. Share holder; the lead did not evolve in that battle). As expected.

### R7: the scene's own prompt and forget screen

- **The yes/no:** `data[0]` 21, `data[8]` 4, `data[9]` 5 for "Delete a move?" and 10 for "Stop learning?"; the battle window 0; the cursor is `gBattleCommunication[1]` (0, Yes). `gBattlescriptCurrInstr` is stale there (`0x081D8D78`) and so is the in-battle tracker (3), so the battle's prompt rule must not be applied in the scene.
- **The Yes path:** after A, `data[8]` 5 while the scene fades out (19 frames), then 6 with callback 2 `0x0809DE65`, then `0x0809D865`. The evolution task **stays in the task list** beside the summary tasks; callback 1 is `0x08010825`; the forget cursor is written 0 on the frame callback 2 changes (a 1 had been left); the input task `0x0809E281` appears 15 frames later, and the fade is off 12 after that. Down: cursor 1. A: `0x0809E15D`, then callback 2 `0x08111CB1` (the scene reloading), `0x08112291`, and `data[8]` 7. Then the texts as in R5. As expected.
- **The No path:** `data[8]` 4 (`data[9]` 5); after B, 3 with `data[9]` 10 (window 4 for 30 frames, then "Stop learning?" prints), then 4 with `data[9]` 10; after A, `data[0]` 14 with `data[8]` 10 and "did not learn" waiting at 8. As expected, except that `data[8]` 9 (after B) and `data[0]` 21 with `data[8]` 10 (after A) each last less than a poll and were not caught (not read).

### R8: PP and HP in the party record

After one Tackle, at the next action menu, in the party record (decrypted) and in `gBattleMons[0]`: PP 35 to 34 in both (Sapphire battle 1; again 33 to 32 in battle 2; 35 to 34 on Ruby). As expected. HP follows as well: the record read 28 then 25 at the next menu after the wild Pokémon's hit, the same as the battle copy.

### Other things seen

- "1, 2 and… Poof!" holds the window at state 4 (the text's own pauses) for about 110 frames before it reaches 8. State 4 is not a button wait.
- The window read 10 for 40 to 180 frames inside several texts (the fanfare ones: "grew to Lv.", "Congratulations", "learned"), then 8. State 10 is not a button wait either.
- One press was dropped in the whole round: Right, Down at the action menu, sent on the very read the controller function first showed `HandleInputChooseAction` (f 11865), was not taken; sent again 1.5 s later it was. The A on FIGHT, sent one read later each time, was never dropped (11 times).
- After the refused move the level byte and experience are as the game left them (Lv 15); the same level-up can be offered again by writing the level byte back, which is how the Yes path was run from the same emulator session.

### Not read

- R1 (d) to (g) on Ruby: (a), (b), (c) and the forget screen were read; the next battle's intro after them was not. Corrected 2026-11-17 (#434, from the T1r review, PR #445): on Ruby only (d) and (g), the next battle's intro, were not read; (c) and (f) were ((f): the pointer `0x081D8F61`, Ask + 0x30, with the tracker 3, back in battle after the forget screen).
- R3 with a real switch: the second Pokémon here is a copy of the lead holding an Exp. Share, never sent out. (Read since with a real switch: "The in-battle switch, read frame by frame", S8.)
- Window states 5 and 9 in the scene; a cancelled evolution; an HM chosen on the forget screen; the scene's prompt for a Pokémon with a free slot (`data[0]` 19 directly).
- `data[8]` 9 and 10 in the scene (each shorter than a poll).
- "Use next Pokémon?".
- Versions 1.0 and 1.1: the 1.1 values of the two script constants are from the symbol tables only.

### Evidence

Not committed, kept in the orchestrator's session: the request and its drivers (Python, over ApiHawk's chain read), the change log (2,571 lines: every change of the request through both games, and every poll through the forget screens) and screenshots. Both SaveRAM files and their backups were restored from the pristine copy afterwards; the flash of each was unchanged before the restore.

## A battler faints: the readings

Added 2026-11-17 (#475), from a fifth spike on the QA emulator: the active Pokémon faints in a wild battle with another alive. These are the readings the owner's rule for a fainted battler is built on (the spec's FR-18 and its open question 2, answered on 2026-11-17). The QA install's path is left out, as in the rest of this doc.

Date: 2026-11-17. Emulator: the QA install (sound off), `SA-Wild` (Sapphire 1.2, six battles) then `RU-Wild` (Ruby 1.2, two battles), one at a time, each on the `qa-route101` save in the Route 101 grass, ports 20000/20001. Every reading is one cmd 0x05 request of 16 blocks (one frame), plus the party cursor read while a party task is up; the snapshot was logged on every change. Everything below is observed unless it says otherwise. No rule is proposed here.

**The party** was built in party RAM in the free field: the lead's 100 bytes copied to slots 1, 2 and 3, the count written 4, the Speed stat (record + 0x5E) written 2, 3 and 50 for slots 1 to 3 (the lead's is 12), and slot 3's HP written 0 so that the fastest member is fainted. **Faints were forced** by writing the active Pokémon's battle HP (`gBattleMons[0].hp`, `0x02024AA8`) to 1 at the action menu and using Growl until the wild Pokémon hit it. **A failed escape was forced** by writing the wild Pokémon's battle Speed (`gBattleMons[1].speed`, `0x02024ADE`) to 999 at the first action menu; written back to 1 to let a Run succeed. Party HP was written back to full between battles.

### The request

`gMain` (callbacks, the frame counter, held and new keys), the battle bit, the field lock, the player's controller function `0x03004330`, the battle window state `0x03004226`, the action cursor `0x02024E60`, `gBattleCommunication` with `gBattleOutcome` (`0x02024D1E`, 9), `gBattlerPartyIndexes` to `gBattlescriptCurrInstr` (`0x02024A6A`, 0x1AA), `gTasks`, `gPaletteFade`, `0x0202E8F4` (3), `gBattlePartyCurrentOrder` and the party menu's case byte (`0x02038470`, 4), `gMenu`, the party count and four records (`0x03004350`, 0x1A0), `gBattleMons[0..1]` (`0x02024A80`, 0xB0), `runTries` (`0x02016078`, 1).

### F1: the state at "Use next POKéMON?"

| What | Address | At the prompt | Seen |
|---|---|---|---|
| Script pointer | `0x02024C10` | Sapphire **`0x081D8C56`**, Ruby **`0x081D8CC6`** (+ 0x70) | Sapphire 6 times, Ruby 2 |
| Yes/no cursor | `gBattleCommunication[1]` `0x02024D1F` | 0 (Yes) | 8 of 8 |
| `gBattleCommunication[0]` | `0x02024D1E` | 1 | 8 of 8 |
| Battle window | `0x03004226` | 0 | 8 of 8 |
| Controller | `0x03004330` | `PlayerBufferRunCommand` `0x0802C015` | 8 of 8 |
| Callback 2 | `0x03001774` | the battle's `0x0800F809` | 8 of 8 |
| The active Pokémon's battle HP | `0x02024AA8` | 0; the party record's HP is 0 too | 8 of 8 |
| Outcome, `runTries` | `0x02024D26`, `0x02016078` | 0; the tries so far in this battle | |

Before it, "… fainted!" waits at window 8 and takes one A. The prompt then sits unchanged for as long as it is left (watched for 1.5 to 60 s).

What sets it apart from the two yes/nos the training rule answers: the script pointer. Those are `0x081D8ED2` / `0x081D8EE1` (Ruby `0x081D8F42` / `0x081D8F51`). The move-prompt tracker is not reliable here: it read a stale 3 at this prompt in the switch round. The window state is 0 at all three.

### F2: answering No

| Way | Press | Byte before → after | Frames | Seen |
|---|---|---|---|---|
| B alone | B | cursor `0x02024D1F` 0 → 1 **and** the script pointer leaves `0x081D8C56` (Ruby `0x081D8CC6`) | on the frame B is new (pointer `…C57` with B in `newKeys`), at most 6 frames after the read before the press | 6 (Sapphire 4, Ruby 2) |
| Down, then A | Down | cursor 0 → 1, the pointer unchanged | 5 to 7 frames after the read before | 2 |
| | A | the pointer leaves `0x081D8C56` | within 1 to 3 reads | 2 |

B alone is the same as No (the outcome was the same every time: the escape roll). It is one press, confirmed by the pointer leaving the prompt's value, with the cursor byte reading 1 as a second witness. Down then A is two presses with a byte each.

### F3: the flee succeeds

| Frame from the answer | What |
|---|---|
| 1 to 2 | the pointer `0x081D8C62`, then `gBattleOutcome` 0 → **4** and `runTries` + 1 |
| about 5 | "Got away safely!" prints (pointer `0x081D8DD4`, Ruby `0x081D8E44`) |
| about 22 | the window at **8**: one A |
| about 130 | the battle bit clears |
| about 165 | the field free, the outcome still 4 |

One press. Seen 3 times at the prompt (Sapphire 2, Ruby 1). The fainted Pokémon stays at 0 HP in its slot; in the field the script pointer, the cursor byte, the order bytes and `0x02024A6A` are all stale.

### F4: the flee fails

Forced with the wild Pokémon's Speed at 999 (the roll is `speed × 128 / foe speed + 30 × tries` against a random byte, `src/battle_main.c`).

| Step | What was read | Seen |
|---|---|---|
| The answer | pointer `0x081D8C62`, then `0x081D8C67` with `runTries` + 1, the outcome stays 0 | 5 (Sapphire 4, Ruby 1) |
| "Can't escape!" | prints at pointer `0x081D8C6A` (`BattleScript_FaintedMonTryChooseAnother`; Ruby `0x081D8CDA`) and **waits at window 8: one A** | 5 |
| The party menu opens | controller `OpenPartyMenuToChooseMon` with the fade on; pointer `0x081D8C70` (Ruby `0x081D8CE0`) and it stays there while the menu is up | 5 |
| The menu | the same task and callbacks as the voluntary switch: task `HandleBattlePartyMenu` `0x08095139`, callback 2 `CB2_InitPartyMenu` (fade off) then `CB2_PartyMenuMain` (fade on, then off about 21 frames later), controller `WaitForMonSelection`. It takes keys about 50 frames after the A at "Can't escape!" | 5 |
| What marks it as forced | **`0x02038473` reads 1** (0 in the voluntary menu), from the first read with the task | 5, against 0 in the one voluntary menu of this round |
| The cursor | the party cursor read (sprite `data[0]`) starts at **0**, the fainted Pokémon's row | 5 |
| B on the list | refused: B seen in `newKeys`, nothing in the snapshot changes in the next 60 reads | 2 (Sapphire 1, Ruby 1) |

### F5: sending out a member

| Press | Gate read | Byte before → after | Frames | Seen |
|---|---|---|---|---|
| Down (once per row) | task `HandleBattlePartyMenu`, callback 2 `CB2_PartyMenuMain`, fade off | the party cursor + 1 | 2 to 4 after the read before | 9 presses |
| A on the member | the same, the cursor on the row | the task function → `Task_HandlePopupMenuInput` `0x08095429`; `gMenu.cursorPos` 0 | 4 to 6 | 5 forced, 1 voluntary |
| A on the first item (it reads **SEND OUT**; SUMMARY and CANCEL below) | the popup function | the function → `Task_809527C` / `Task_80952B4`; `0x0202E8F4` 1; **`0x0202E8F5` = the party slot chosen**; the order bytes rewritten | not timed (a screenshot was taken between the read and the press) | 5 forced |
| (nothing) | | `0x02024A6A` → the new slot, 102 to 106 frames after the popup read, pointer `0x081D8D12` (Ruby `0x081D8D82`) | | 5 |
| (nothing) | | the action menu: controller `HandleInputChooseAction` `0x0802C099`, the action cursor 0, 292 to 295 frames (4.9 s) after the popup read | | 5 |

- "Go! …" prints and clears by itself: no press between SEND OUT and the action menu.
- **The wild Pokémon gets no free attack**: the new Pokémon's battle HP was full at the menu all five times, and the menu comes 4.9 s after SEND OUT against 9 to 13 s after a voluntary switch.
- **If the sent-out member faints, the same question comes again** with the same bytes (pointer `0x081D8C56`, cursor 0), `0x02024A6A` naming the new fainted slot, `runTries` carried over (1). B again, "Can't escape!" again, the forced menu again with the cursor at 0. Seen once.
- A fainted row was never chosen, so the refusal message in the forced menu was not read here.

### F6: Run from the action menu after the send-out

The gate is the flee hunt's: the controller `HandleInputChooseAction`; Right, Down confirmed by the action cursor `0x02024E60` reading 3; A confirmed by the controller leaving `HandleInputChooseAction`, 1 to 3 frames after the read before the press (10 of 10).

| | Failed | Succeeded |
|---|---|---|
| `runTries` `0x02016078` | + 1, 4 to 6 frames after the A | + 1 |
| `gBattleOutcome` `0x02024D26` | stays 0 | **4**, 6 or 7 frames after the A |
| Text | "Can't escape!" at pointer `0x081D8DE8` (`BattleScript_PrintFailedToRunString + 5`; Ruby `0x081D8E58`), **waits at 8: one A** | "Got away safely!" at `0x081D8DD4` (Ruby `0x081D8E44`), waits at 8: one A |
| Then | the wild Pokémon's turn (its texts go by themselves), and the action menu again with the cursor **still 3**, 232 or 536 frames after the A (the length of the wild Pokémon's move) | the field free 168 frames after the A |
| Seen | 6 (Sapphire 4, Ruby 2) | 4 (Sapphire 3, Ruby 1) |

So a Run that was not registered leaves the controller on `HandleInputChooseAction` with `runTries` unchanged; a Run that failed moves `runTries` up by one, shows "Can't escape!" and comes back to the menu with the outcome 0; a Run that worked sets the outcome 4. With the wild Pokémon's Speed at 999 the third and the second try still got away in two battles: 30 is added per try.

### F7: where "fastest alive" is read, and the menu's order

- HP is the u16 at record + 0x56 and Speed the u16 at record + 0x5E of each 100-byte record from `gPlayerParty` `0x03004360`. `Gen3PokemonParser` already reads both (`HpOffset` 0x56, `SpeedOffset` 0x5E): yes. The values written there were the ones the battle used (battle Speed 3 for slot 2, 2 for slot 1, 12 for the lead).
- **The menu's rows are not `gPlayerParty` order after a switch or a send-out.** Row p shows party slot `gBattlePartyCurrentOrder[p]`, packed a nibble per row from `0x02038470`: 0x01, 0x23 is the identity; after slot 2 came in for slot 0 it read 0x21, 0x03 (rows: slot 2, slot 1, slot 0, slot 3). The active Pokémon is always row 0.
- Proved: after a voluntary switch to slot 2 and its faint, the cursor on **row 2** with the order 0x21, 0x03 sent out **party slot 0** (`0x0202E8F5` 0, then `0x02024A6A` 0), and the order went back to 0x01, 0x23. With the identity order, row 2 sent out slot 2 (3 times) and after 0x21, 0x03 row 1 sent out slot 1 (once).
- The order bytes are valid from the first read with the party task; in the field after the battle they are stale and they are reset at the next battle's start.

### F8: the last alive faints

Sapphire, once, slots 1 to 3 at 0 HP: "… fainted!" at window 8 (one A); the outcome `0x02024D26` 0 → **2**; "… is out of usable POKéMON!" at window 8 (pointer `0x081D8DA0`, one A); "… whited out!" at window **5** (pointer `0x081D8DA6`, one A); the fade; the battle bit clears with callback 2 `CB2_WhiteOut` `0x0805448D` for about 120 frames; then the field, free, on Oldale Town (6, 17), outside the Pokémon Center door, with every party member at full HP (the fainted ones too), no script running, the field message window idle. Money 3,300 → 1,650. About 400 frames (6.7 s) from the faint text to the free field. Window state 5 was not seen anywhere else in these rounds.

### F9: with and without a switch earlier

The same question with the same bytes in both: lead faints with no switch earlier (Sapphire 4 battles, Ruby 2), a Pokémon sent out by a voluntary switch faints (once here, once in the switch round), a Pokémon sent out by the forced menu faints (once). The only difference is `0x02024A6A` (the fainted slot) and the order bytes.

### Not read

- Yes at the prompt (it goes to `BattleScript_FaintedMonTryChooseAnother` by the script; not pressed).
- A fainted row chosen in the forced menu; CANCEL in the popup; the SEND OUT press timed to the frame.
- A trainer battle (the script skips the question there), a double battle, a wild Pokémon that traps.
- F8 on Ruby, and from a save whose last heal was somewhere else.
- More than four in the party; a real caught Pokémon (the members are copies of the lead).
- Versions 1.0 and 1.1.

### Evidence

Not committed. In the session scratch folder `rsnav/`: `t5.py` (the request and the drivers; it builds on `t4.py`), `log5.txt` (2,549 lines), `shots5/` (the prompt, the cursor on No, the forced menu, the SEND OUT popup, the whiteout's end). Both SaveRAM files and their `.bak` were restored from the pristine copy afterwards; the flash of each was unchanged before the restore.

### Round six: the dropped B and the wrong "fastest alive"

Added 2026-11-17 (#475, the fix cycle of PR #476): the causes of the two failures the first QA runs of the rule showed, read on the emulator. The QA install's path is left out, as above.

Date: 2026-11-17. Emulator: the QA install (sound off), `SA-Wild` (Sapphire 1.2, 17 battles) then `RU-Wild` (Ruby 1.2, one battle), each on the `qa-route101` save, ports 20000/20001. The set-up is the QA scenario's (`rs-train-switch-battler-spent`): a party of two, slot 1 a copy of the lead written to Lv 20, max HP 1, HP 1, Attack 1; the wild Pokémon's battle Speed written to 999 at the first action menu; a voluntary switch to slot 1 on turn one; the wild Pokémon's hit faints it. Every reading is one request of 16 blocks on one frame, logged on every poll from the faint on. Everything below is observed unless it says otherwise.

#### What the QA runs' logs show

- `steps.log` of all four runs: the helper writes slot 1 (the copy at `0x030043C4`) to level 20, experience 5,460, **max HP 1, HP 1**, Attack 1, Sp. Atk 1; the party count 2; the wild Pokémon's battle Speed 999. It never writes the trainee's HP and never leaves the battler's party HP above 0 after the faint. **The scenario's writes are not the fault.**
- The bot (`RsBattleEvent.cs` on `origin/task/475-fainted-battler`) reads the count byte and 600 bytes at `0x03004360` when it first sees the party task, and takes the highest Speed among records with HP above 0 by their index in that read.

#### A. The B at "Use next POKéMON?"

`atk67_yesnobox` (pokeruby `src/battle_script_commands.c`) has two states in `gBattleCommunication[0]` (`0x02024D1E`): 0 draws the box, sets the byte 1 and the cursor 0, and reads no key; 1 reads the keys. On the emulator, frames from the one the pointer first reads the prompt value (f):

| Frame | Pointer `0x02024C10` | `0x02024D1E` | `0x02024D1F` | Battle window | Controller | B new on this frame |
|---|---|---|---|---|---|---|
| f − 19 to f − 1 | `0x081D8C50` (the question prints) | 4 (stale) | 4 (stale) | 3, then 0 for the last 2 or 3 frames | `PlayerBufferRunCommand` | dropped (every pulse, 12 battles) |
| f | **`0x081D8C56`** | **0** | 4 (stale) | 0 | the same | dropped (2 of 2: P7, P9) |
| f + 1 | `0x081D8C56` | **1** (first frame) | 0 | 0 | the same | **dropped** (3 of 3 with f read: P1, P5, P10; and P11, P12 where f itself was not read) |
| f + 2 and later | `0x081D8C56` | 1 | 0 | 0 | the same | **taken**: the pointer `0x081D8C57` and the cursor 1 on that frame (14 of 14: Q2 to Q5, P1, P2, P4 to P9, P11, P12; RQ1 on Ruby) |

- The window state and the controller do not change at all across f − 1 to f + 2; the only bytes that move are `0x02024D1E` (4 → 0 → 1) and `0x02024D1F` (4 → 0).
- **The byte that means "the box takes B" is `0x02024D1E` reading 1 with the pointer on the prompt value.** It first reads 1 one frame after the pointer arrives, and on that first frame a B is still dropped (the game is running state 0 on it; the read shows the value state 0 left). A B that is new on any frame **after a read that showed 1** is taken: a B sent on such a read was taken 5 of 5 times (Q2 to Q5 on Sapphire, RQ1 on Ruby), on the next frame or the one after.
- That is the bot's 4 of 6: it presses on the read at f (the pointer there, the byte 0); a press that lands on f + 1 is dropped and one that lands on f + 2 is taken. An early B from here (sent on the read at f) was taken once (Q1: it landed on f + 2 or f + 3).
- How the drops were shown: `H.B.2;W.1` repeated (B new every third frame) from the moment the question starts to print until the pointer left, 12 battles; which frame each pulse was new on is in `newKeys` in the log.
- Ruby: the prompt value is `0x081D8CC6`; the same two bytes, the same order (one battle).

#### B. gPlayerParty while the party menu is up

**The game swaps the records in `gPlayerParty` to the menu's row order for as long as the party menu is up.** With the order byte at 0x10 (after the voluntary switch to slot 1), from the first frame the party task exists until the menu closes, `gPlayerParty[0]` is the battler and `gPlayerParty[1]` is the trainee. Before and after, they are in party order.

Records identified by level (7 the trainee, 20 the battler), max HP and Attack; both have the same personality value, being copies, so that does not tell them apart.

| Moment | `gPlayerParty[0]` | `gPlayerParty[1]` | `0x02024A6A` | Order `0x02038470` | Seen |
|---|---|---|---|---|---|
| First action menu | trainee, Lv 7, HP 25/25, Speed 12, status 0 | battler, Lv 20, HP 1/1, Speed 12, status 0 | 0 | 0x01 | 18 |
| Voluntary list, taking keys (order still 0x01) | trainee 25/25 | battler 1/1 | 0 | 0x01 | 18 |
| After SHIFT, while the task is `Task_809527C` / `Task_80952B4` (about 22 frames) | **battler 1/1** | **trainee 25/25** | 0 | 0x10 | 18 |
| Back in battle; the battler faints | trainee 25/25 | battler **0/1** | 1 | 0x10 | 18 |
| The question ("Use next POKéMON?") | trainee 25/25 | battler 0/1 | 1 | 0x10 | 18 |
| "Can't escape!" waiting | trainee 25/25 | battler 0/1 | 1 | 0x10 | 18 |
| The frames after its A, the party menu opening (controller `OpenPartyMenuToChooseMon`, callback 2 still the battle's, about 22 frames) | trainee 25/25 | battler 0/1 | 1 | 0x10 | 5 tight |
| **The forced menu's first frame** (task `0x08095139` there, callback 2 `CB2_InitPartyMenu`) | **battler 0/1** | **trainee 25/25** | 1 | 0x10 | 18 |
| The list takes keys (callback 2 `CB2_PartyMenuMain`, fade off) | battler 0/1 | trainee 25/25 | 1 | 0x10 | 18 |
| After SEND OUT, back in battle and in the field | trainee 25/25 | battler 0/1 | 0 | 0x01 | 18 |

- The swap lands on the frame the task first exists: the last read in party order and the first read swapped are consecutive frames in one run (Q2: f 8054, f 8055) and two frames apart in the other four tight runs (the frame between was not read). Nothing else in the two records changes during `CB2_InitPartyMenu`: HP, max HP, Speed, level and the status word of each record are the same before and after, only their places.
- HP in the record is true at every one of these moments: 0 for the fainted one, above 0 for the other. What is not constant is which index holds which.
- So the three wrong-slot runs are explained: the bot read at the forced menu's first snapshot, found index 0 at HP 0 and index 1 alive with Speed 12 (the trainee), called it "slot 1", and then looked slot 1 up in the order (row 0), which is the fainted battler's row.
- **The crash run is not explained by anything read here.** In 18 forced openings, 5 of them read with one small request per frame (about 4 frames in 5 covered), no read showed both records at HP 0, a count other than 2, or a half-copied record. With the records swapped the read still has one alive. The crash run's log does not print the party it read.

**Which read gives a true "alive" per party slot:**

- Outside the party menu (the question, "Can't escape!", any battle frame with no party task): `gPlayerParty[i]` is party slot i. This is the read to take; "Can't escape!" waiting is the last such moment before the forced menu, and nothing changes HP between it and the menu.
- While a party task is up (`HandleBattlePartyMenu`, the popup, `Task_809527C`, `Task_80952B4`): `gPlayerParty[r]` is the Pokémon on **row r**, which is party slot `order[r]` (the nibbles from `0x02038470`). A read there is still true if it is taken as rows, not slots.
- `0x02024A6A` is always a party slot, never a row: it read 1 (the fainted battler's slot) through the question, the failed flee and the whole forced menu, while the battler's record sat at index 0. Row 0 is always the Pokémon `0x02024A6A` names.
- With the identity order (no switch or send-out earlier in the battle) rows and slots are the same and the swap changes nothing, which is why round five's first battles did not show it. Round five's B5 log does show it (`php` 25, 25, 0, 0 at the question and 0, 25, 25, 0 at the forced menu's first read); it was not called out then.

#### Ruby

One battle, the same set-up: the same swap on the frame the task appears, the same values at each moment; the gate B taken one frame after a read with `0x02024D1E` 1.

#### Not read

- The read that made the crash run find nobody alive.
- The swap with three or more members and an order that is not a single exchange (round five's B4 and B5 logs have four members; the HP tuples there follow the order nibbles, but the records were not identified one by one).
- The frame between "last in party order" and "first swapped" in four of the five tight runs.
- Versions 1.0 and 1.1.

#### Evidence

Not committed. In the session scratch folder `rsnav/`: `t6.py` (the scenario driver; it builds on `t5.py` and `t4.py`), `log6.txt` (8,458 lines). Both SaveRAM files and their `.bak` were restored from the pristine copy afterwards; the flash of each was unchanged before the restore.

## Not proved

- Any HM on the emulator, and the field script each one runs: the save has no HMs or badges. Waterfall, Strength and Dive routes even offline. Ledges, ice and the other special floors on the emulator. Currents are written as plain surf.
- The elevation rule on a real bridge or a multi-level cave.
- Long routes and the search's speed across the whole region; whether the bot wants HGSS's graph (warps and connections as nodes) or the tile-level search the prototype used.
- The 24 Secret Base layouts.
- 144 trainer sight entries and 32 triggers whose flag or variable the prototype did not resolve (scripts that reach the battle through a `call`, special variables).
- NPCs that walk a fixed path (only wander and walk ranges are marked), and objects a script moves.
- The lead fainting in training, running out of PP. EXP for a switched-out lead has since been read with a real switch ("The in-battle switch, read frame by frame", S8). The "No" answer to the in-battle move prompt and a Pokémon that evolves while it is not the lead were read since ("Training: the readings behind the move prompt, the forget screen and the evolution scene", R1, R6 and R7), and that section lists what it did not read.
- Ruby, for the first spike: the maps, the walks, healing, the switch and the first training run ran on Sapphire 1.2 only; the battle-side addresses are shared, the field-side functions are not. The trainer speech and the training readings were read on Ruby 1.2 as well (their sections say what was not).

## What this means for the bot

- The map generator belongs in `Scripts/Maps` beside the HGSS one, reading the pokeruby checkout, writing `Data/RS` in the same container. The search and macro code can be HGSS's with three additions: connections, the elevation plane, and the two warp kinds.
- Flags and scripts can be in from the first version: the data resolves them and one 288-byte and one 512-byte read per navigation give their state. This is the same design the HGSS flag spec describes, so it is worth building once for both.
- Training is the wild-encounter battle event grown by five rules, each a byte.
- The heal trip is the walk, the nurse rule, and the walk back; a battle on the way ends a segment and the route is planned again.
- A second address table dimension is needed: field-side function addresses per game (Ruby, Sapphire), where everything so far has been one table.

## Addresses from pret's symbol tables

Added 2026-11-17 (N3a, #427), from pret/pokeruby's `symbols` branch at commit 78b1990: `pokesapphire_rev2.sym`, `pokeruby_rev2.sym`, `pokesapphire_rev1.sym` and `pokeruby_rev1.sym`. Every symbol below is on the same line in all four tables, so one line is given. Functions are listed as the table has them; `RsPointerService` stores them + 1, the Thumb bit, as RAM holds them. Values the spike did not read are decomp only.

| Symbol | Line | Sapphire 1.2 / 1.1 | Ruby 1.2 / 1.1 | Member |
|---|---|---|---|---|
| `WaitForAorBPress` | 4437 | `080670e4` | `080670e0` | `WaitForAorBPress` (per game) |
| `CB2_PartyMenuMain` | 4647 | `0806af00` | `0806aefc` | `PartyMenuMainCallback2` (per game; observed on Sapphire 1.2 and Ruby 1.2, 2026-11-17) |
| `gSaveBlock1` | 106 | `02025734` | same | `EventFlags` (+ 0x1220), `Vars` (+ 0x1340) |
| `gTrainerBattleOpponent` | 210 | `0202ff5e` | same | `TrainerBattleOpponent` (observed on Sapphire 1.2 and Ruby 1.2, 2026-11-17; QA: rs-nav-trainer) |
| `gFieldMessageBoxWindow` | 131 | `0202e87c` | same | `FieldMessageWindowState` (+ 0x16) |
| `sGlobalScriptContext` | 468 | `030005b8` | same | `ScriptNative` (+ 4) |
| `Task_HandleYesNoInput` | 7581 | `080b5504` | same | `TaskHandleYesNoInput` |
| `gTasks` | 642 | `03004b20` | same | `Tasks` |
| `gMain` | 526 | `03001770` | same | `Callback2` (+ 4) |
| `BattleMainCB2` | 1378 | `0800f808` | same | `BattleMainCallback2` |
| `gMoveSelectionCursor` | 95 | `02024e64` | same | `MoveSelectionCursor` |
| `gSharedMem` | 1 | `02000000` | same | `ExpGetterMonId` (+ 0x16018), `MoveLearnPromptState` (+ 0x1601A), `LevelUpBoxState` (+ 0x1609C), `ForgetMoveCursor` (+ 0x18079) |
| `Task_EvolutionScene` | 11039 | `0811242c` | same | `TaskEvolutionScene` |
| `gBattlerPartyIndexes` | 31 | `02024a6a` | same | `ActiveBattlerPartyIndex` |
| `HandleBattlePartyMenu` | 6372 | `08095138` | same | `BattlePartyMenuTask` |
| `Task_HandlePopupMenuInput` | 6379 | `08095428` | same | `BattlePartyPopupTask` |
| `gSprites` | 5 | `02020004` | same | `Sprites` |

So the "one value per game" in the Healing and Training sections holds only for `WaitForAorBPress` and `CB2_PartyMenuMain`: `Task_EvolutionScene`, the Yes/No task and the battle party menu's tasks are the same in both games, and revision 1 equals revision 2 for every value.

Further sources for `RsPointerService` (source: the code comments in `RsPointerService.cs`, not re-read on the emulator):

- One table for both games: all 403 EWRAM and 324 IWRAM symbols in these tables sit at the same addresses in Ruby and Sapphire and in revisions 0 to 2. Only ROM addresses (functions and scripts the bot compares against a RAM pointer) differ by game; their 1.1 values are decomp only.
- Symbol lines not in the table above: `BattleScript_FaintedMonTryChooseAnother` 24425 (`UseNextPokemonYesNo` is the symbol - 0x14), `sub_80712B4` 4846 (`StartMenuInputTask`; Sapphire `080712d8`, Ruby `080712d4`), `CB2_Overworld` 2949 (`OverworldCallback2`; `080543c8`, `080543c4`), `gBattleCommunication` 80, `gBattleOutcome` 82, `gPlayerAvatar` 130, `gBattlePartyCurrentOrder` 231, `HandleDefaultPartyMenu` 6009, `sub_8089D94` 6010, `sub_808A060` 6019, `gPartyMenuMessage_IsPrinting` 159, `gMenuWindow` 165, `sPokeMenuCursorPos` 222, `sPokeMenuOptionsNo` 223, `sPokeMenuOptionsOrder` 224.
- Struct offsets from the decomp headers: `gMain.callback2` at + 4 (`include/main.h:13`); `sGlobalScriptContext` stackDepth + 0, mode + 1, nativePtr + 4, stack[0] + 0xC (`include/script.h`); `gPlayerAvatar` runningState + 2, tileTransitionState + 3 (`include/global.fieldmap.h`); `gBattleStruct->expGetterMonId` at `gSharedMem` + 0x16018 (`include/battle.h:338`, `include/ewram.h:25`) and `runTries` at + 0x16078 (`include/battle.h:362`); `pssData.selectedMoveIndex` at `gSharedMem` + 0x18000 + 0x79 (`include/ewram.h:130`, `include/pokemon_summary_screen.h:51`); a sprite's `data[0]` at + 0x2E (`include/sprite.h:207`); a text window's state at + 0x16 (`include/text.h:54`); `Task_HandlePopupMenuInput` in `battle_party_menu.c`; `FLAGS_COUNT` and `VARS_COUNT` at `include/constants/global.h:46` and `:47`.

## Evidence

On the dev PC, in `ShinyBotHunter.Qa/dashboard/qa-runs/20261115-rs-nav-training-spike/` of the spike worktree (not committed): `survey.py` and `rsmaps.py` (the generator and search) with the generated `maps.bin`, `walk.py` (routes on the emulator), `heal.py`, `heal2.py`, `fieldtalk.py` (the nurse), `battle2.py` (fighting and the level-up, move and field rules), `setexp.py`, `evo2.py`, `catch1.py`, and `shots/` (the nurse's prompts, the level-up box, the move prompt, the forget-a-move screen, the evolution, the party screen). The pokeruby checkout used is a local one at commit `5784633`.

2026-11-17 (#434): the machine paths of the QA install and the checkout are removed from this doc's first paragraph and this section; AGENTS.md keeps machine paths out of the repo.
