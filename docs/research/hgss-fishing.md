# Spike: fishing as a wild encounter mode (HGSS)

Status: spike done, 2026-12-28. Nothing in this doc is implemented in the bot; the design that implements it is the [fishing encounter spec](../specs/fishing-encounter.md).
Related: [headbutt](headbutt.md) (the same shape of hunt), [pointer discovery](pointer-discovery.md), [phone stones](phone-stones.md) (the start menu and app chains).

## The rig

- Worktree `D:\Code\ShinyBotHunter-fishing`, branch `spike/hgss-fishing`, cut from `main` at `93f155a7`.
- EmuHawk from `C:\BizHawk-2.11` with `--open-ext-tool-dll=BotServer`, its own config copy, ApiHawk on 20610 and 20611, sound off, 60 fps, `UseRealTime: false`, `InitialTime` 2026-12-28 12:00. No backend, no dashboard, no database. Launches on the Emulator gate's grants: HeartGold and SoulSilver for the first findings, HeartGold for the full pocket, then HeartGold and SoulSilver again for the readings with no pause.
- ROM copies: HeartGold (header `POKEMON HG`, `IPKE`, revision 0, SHA-1 `16e03c7a9fa9977b60535ebb7303232a0af85a85`) and SoulSilver (`POKEMON SS`, `IPGE`, revision 0, SHA-1 `4a89193ede5e33b8b48c1f4aa7f485f737a803a8`).
- Save: a copy of the owner's `Pokemon HeartGold.SaveRAM` (SHA-1 `80c783f69a5d5c7694eb37ca031d63bf866856ec`), used for both ROMs. Never saved in game; the owner's file and both copies have that hash afterwards.
- The player starts on Route 32 at (468, 419) and was walked to (467, 392) facing Up, water at (467, 391). Lead Typhlosion, following.
- Key items on the save, in pocket order: 468, 465, 445 (Old Rod). Nothing registered.
- Decompilation: `pret/pokeheartgold` in `D:\Code\_spike_pokeheartgold`.

## Answer

The hunt works on both games with memory reads and presses. The rod is registered through the bag once; after that one button press casts, the game's own task says when the fish bites, and a press inside the window starts an ordinary wild battle. After a fled battle the player stood on the same tile and cast again, every time.

The bot can do this at its normal 33 ms poll. The owner said on 2026-12-28 that fishing may move into ApiHawk if reads are too slow; 14 of 14 Super Rod bites (the shortest window) were hooked polling at 33 ms from outside ApiHawk, so it is not needed.

## What was run

| Run | HeartGold | SoulSilver |
|---|---|---|
| Register the Old Rod through the bag | yes (into slot 1, into slot 2, both full) | yes (slot 1) |
| Casts with the hook press, then flee | over 30, every bite hooked | 8 with the Old Rod, 4 with the Super Rod id: every bite hooked |
| Bite window traced with no press | Old, Good and Super Rod ids, 4 to 6 each | not run |
| Late, early and wrong-way presses | yes | not run |
| A full Key Items pocket, paging, real Good and Super Rods, replacing a registered item, turning to the water, an in-game save | yes | not run |
| Every press with no pause, dropped presses, real rods from a full pocket | 20 bag cycles, 14 casts | 5 bag cycles, 8 casts |

## The presses, each with the value that proves it

`FS` is `[0x021D4158]`, the field system the bot already reads. "Task" is `[FS + 0x10]`, a `TaskManager` (function at `+0x04`, work at `+0x0C`). "Save data" is `[FS + 0x0C]`. Heap addresses differed between launches (`FS` was `0x022A0204` on the first and `0x022A0288` on the later ones); every read below goes through its chain.

### Registering the rod

| Press | Sent when | Landed when (seen) | Time |
|---|---|---|---|
| `H.X.4` | field free | task function `0x0203BEF1` (the start menu) | 0.16 s |
| `S.40.115.5` (BAG) | menu task up, after 0.3 s (not swept) | bag app up, its state 1 | 1.69 s |
| `S.240.16.5` (Key Items tab) | bag state 1, pocket not 7 | pocket 7 | 0.53 s |
| `S.64.96.5` (third item) | pocket 7 | state 4 (context menu), item 445 | 0.89 s |
| `S.144.144.5` (REGISTER) | state 4 | registered pair holds 445 | 0.38 s |
| (none) | | state 1 | 0.32 s |
| `S.224.180.5` (CANCEL) | state 1 | no app, `[FS + 0x6C]` is 1, task 0 | 1.67 s |

- Registered pair: two u16 at save data `+0xDEC` (the `Bag` is at `+0x654`, Key Items at `+0x8E8`). The first is the Y button, the second a touch button on the field.
- Bag app: `[[FS] + 4]` is its overlay manager (init `0x021F9381` on both games, state u32 at `+0x14`, data at `+0x1C`). Data `+0x234` is the bag view, `+0x238` the save's bag; view `+0x64` pocket (u8), `+0x66` item (u16). States seen: 1 list, 4 context menu, 25 refusal message.
- The bag reopened on the pocket it was left on.
- Item ids: Old Rod 445, Good Rod 446, Super Rod 447.
- With both slots taken, REGISTER gives state 25, "You can only register up to two items to buttons!". A was taken only once no text printer was left (`0x021D1F74`, 8 slots, all 0).
- Item positions come from the pocket's order: six to a page, two columns (x 64, 192), three rows (y 52, 96, 136). Page arrows `S.20.180.5` (back) and `S.60.180.5` (forward), 0.75 s. The page is read from the view `+0x5E` (u16, the pocket's scroll: 0, 6, 12, 18), and the bag reopens on the page it was left on.
- Deselect is the same context button as Register (`S.144.144.5`); the pair then reads without the item, the second moving up into the first slot.

### Casting

| Press | Sent when | Landed when (seen) |
|---|---|---|
| `H.Y.4` (rod in slot 1) | field free | task function `0x021FC699`, work `+0x04` = the rod's item id, 0.17 to 0.19 s |
| `S.224.64.5` (rod in slot 2) | field free | the same task, 0.20 to 0.25 s, 5 of 5 |

Not facing water, Y starts task function `0x0206518D` ("Oak's words echoed..."), closed with B twice ([the refused cast](#the-refused-cast-and-the-turn)).

### The fishing task

The work block `+0x14` is a `SysTask`; its data pointer at `+0x10` is the rod's state (`FS` at `+0x20` identifies it):

| Offset | Field |
|---|---|
| `+0x00` | 1 when the cast has an encounter |
| `+0x0C` | state |
| `+0x10` | counter |
| `+0x14` | frames until the bite |
| `+0x18` | frames left to hook |
| `+0x1C` | rod, 0 to 2 |
| `+0x28` | text printer slot (u8) |

The task runs at 30 ticks a second (seen: the counters fall at 29.9 a second).

| State | Meaning | Seen | The bot does |
|---|---|---|---|
| 2 | casting | 0.42 s after the press | nothing |
| 4 | waiting; frames at `+0x14` are 30, 60, 90 or 120 | from 1.35 s | nothing: A here reels in early (seen: straight to 14) |
| 5 | bite, "!" | 1, 2, 3 or 4 s later | `H.A.4` at once |
| 7 | hooked | 0.04 s after the A | nothing |
| 8 | "landed a Pokémon" | 0.8 s after the A | `H.A.4` once no printer is left |
| 13 | no encounter, waiting | from 1.35 s | nothing |
| 14 | a closing message (no nibble, too early, got away) | 5.3 s for no nibble | `H.B.4` once the counter is 16 and no printer is left |
| 11 | passing state before 14 after a missed window | | nothing |

After the A at state 8 the task function becomes `0x020551B9`, the encounter start the bot already sees from headbutt. After the B at state 14 the task is 0.

Times from the cast press: battle start at 3.8, 4.7, 5.9 or 6.8 s by the wait; a cast with no nibble ends at 6.0 s. The message closes in 0.2 s.

### The bite window

| Rod | Code (decompilation) | Seen open | Hooked |
|---|---|---|---|
| Old | 45 ticks plus a follower mood bonus | 1.64 to 1.88 s | a press sent 1.3 s after the bite landed; 1.6 s and later missed |
| Good | 30 plus bonus | 1.17 s | not tried |
| Super | 15 plus bonus | 0.47 to 0.70 s | 14 of 14 at 33 ms polling |

The Good and Super Rod windows were traced by writing 446 or 447 into the registered slot, which the game casts without the rod being in the bag.

## A full pocket and real rods

The second session's run filled Key Items with 23 items by RAM write (Good Rod at position 9, Old Rod at 15, Super Rod at 21) and registered them through the bag.

| What | Seen |
|---|---|
| Old Rod from page 3, open to closed | 11.6 s |
| Both slots full, a third REGISTER | state 25, the pair unchanged, also after the dismissal |
| Deselect the first item, register another, open to closed | 12.6 s (two page turns) |
| Real Good and Super Rod cast and hooked | 4 of 4 each |
| Press to task, Y button against the second button | 0.17 to 0.19 s against 0.20 to 0.21 s |
| Arrive facing Left beside the water, `H.Up.3` | turned in place and the cast ran, 4 of 4 |

The pocket was then saved in game: `saves/hg-fishing-rods.SaveRAM` (SHA-1 `cf6689f622afefb8c1cdfe7afbf669d432225d54`), player at (467, 392), Super Rod on Y, Good Rod on the second button. It loaded again with the same pair and 23 items. One Emulator gate grant covered two launches here by mistake: the second was that load check, and the gate was told.

## How the probe's presses reach the game

The probe sent raw macro strings to ApiHawk. The bot does not: its `CommandPreprocessor` turns `T.<button>` into `H.<button>.3` first. Read from `ApiHawk/CommandServer.cs` (`ServiceFrame` steps the stack before it applies the joypad): a button entry of n frames is held for n - 1 frames, so a raw `T.X` is held for none.

| Raw macro | Frames held (source) | Start menu opened, of 20 (seen) |
|---|---|---|
| `T.X` | 0 | 0 |
| `H.X.2` | 1 | 6 |
| `H.X.4` | 3 | 20 |

So the failed `T.` presses of this spike were the probe's, not the game's. The bot's `T.` holds for 2 frames; it was run later and landed (below). Every press in this doc was run as `H.<button>.4` (3 frames held) or `S.<x>.<y>.5` (4 frames held).

## Readings with no pause

The first runs paused between presses (0.3 s before the BAG touch and after a page turn, 1 to 1.5 s around the bag's close, 0.5 s between casts, 1.5 s after a fled battle). Two more launches the same day, HeartGold then SoulSilver on `hg-fishing-rods.SaveRAM`, ran every press with no pause: sent at the first read of its gate, the reads 3 ms apart and then 33 ms apart. "Field free" is the bot's own rule (no app, map ready, no task, not paused).

Each bag cycle: X, BAG, pages to the first slot's item, deselect it, pages to a rod that is not registered, register it, CANCEL, then a cast from each button. 20 cycles on HeartGold, 5 on SoulSilver. Then casts with the hook, the battle fled and the next cast at the first field free: 14 on HeartGold, 8 on SoulSilver.

| Press | Sent at the first read of | Taken when | Then | HG | SS |
|---|---|---|---|---|---|
| `H.X.4` | field free | the start menu task | its state 3 (idle, the bot's `StartMenuIdle`), 0.25 s | 20 | 5 |
| `S.40.115.5` BAG | menu state 3 | menu state not 3 | bag state 1, 1.54 to 1.57 s | 20 | 5 |
| `S.240.16.5` tab | bag state 1, pocket not 7 | bag state not 1 | state 1, pocket 7, 0.44 s | 1 | 1 |
| `S.20.180.5`, `S.60.180.5` page | bag state 1 | bag state not 1 | state 1, new scroll, 0.44 to 0.47 s | 55 | 15 |
| item touch | bag state 1 on the item's page | bag state not 1 | state 4 with the item, 0.59 to 0.66 s | 40 | 10 |
| `S.144.144.5` deselect or register | bag state 4 | bag state not 4 | the pair changed and state 1, 0.34 to 0.42 s | 40 | 10 |
| `S.224.180.5` CANCEL | bag state 1 | bag state not 1 | field free, 1.84 to 1.94 s | 20 | 5 |
| `H.Y.4` cast | field free | a task | the fishing task with the rod's id, 0.34 s | 27 | 9 |
| `S.224.64.5` cast | field free | a task | the same, 0.34 s | 27 | 9 |
| `H.A.4` hook | rod state 5 | rod state not 5 (7) | | 13 | 6 |
| `H.A.4` | rod state 8, no printer | rod state not 8 | the fishing task gone, 0.30 to 0.34 s | 13 | 6 |
| `H.B.4` | rod state 14, counter 16, no printer | rod state not 14 | field free, 0.29 to 0.33 s | 41 | 12 |

- **Every press landed**, and its "taken" value had already changed at the first read after the macro ended, every time. A button macro took 75 to 96 ms from send to done, a touch 93 to 101 ms.
- **So a dropped press** reads as the "taken" value unchanged at that first read. Seen with a raw `T.` press, which is held for no frame: after `T.Y` on the free field, a second of reads were all field free (HeartGold 3, SoulSilver 2); after `T.A` at a bite the state still read 5 (HeartGold 7, SoulSilver 4).
- **The hook after a dropped press** still landed, on the Super Rod each time (11 of 11), with 10 to 17 ticks left at the first read of the bite and the dropped press costing 0.27 s.
- **After CANCEL** the screen goes app, transition, the start menu task in state 11 for 0.2 s, then field free. No B is needed, and a cast at the first field free landed (25 of 25).
- **After a fled battle** the cast at the first field free landed (HeartGold 12, SoulSilver 5).
- The bot's own tap (`T.` sent as `H.<button>.3`, held 2 frames) was run on HeartGold for X, B at the menu, the cast, A and B in the fishing task: 15 rounds, none dropped.

Not frame by frame: the earliest a press was sent is the first read at a 3 ms poll, which is earlier than the bot's 33 ms poll can be.

## The refused cast and the turn

Read on 2026-12-28 for FR-10, after the plan review of #1460 found no value for the B that closes the refusal. Two launches on the Emulator gate's grants, HeartGold then SoulSilver, both on copies of `hg-fishing-rods.SaveRAM` (Super Rod on Y, Good Rod on the second button), ApiHawk on 20610 and 20611, no backend. The player stood on (467, 392), turned Left away from the water, cast, closed the message and turned back Up. Reads 3 ms apart, every press sent at the first read of its gate, no pause.

The refusal is `Task_PrintRegisteredKeyItemUseMessage` (decompilation, `src/field_use_item.c`), task function `0x0206518D` on both games. Its work block (`RegisteredKeyItemUseMessagePrintTaskData`) has the printer slot (u16) at `+0x14` and its state (u16) at `+0x16`. The printer is read as the bot reads every printer: `[0x021D1F74 + 4 * slot]` is its task, the task's `+0x10` its data, the data's `+0x28` its state.

| Press | Sent at the first read of | Taken when (at the first read after the macro) | Then | HG | SS |
|---|---|---|---|---|---|
| `H.Left.3`, `H.Up.3` turn | field free, facing not the one wanted | the facing byte (`FS + 0x1DC4`) is the new one, the tile unchanged | | 36 | 26 |
| `H.Y.4` or `S.224.64.5` cast, facing away | field free | task `0x0206518D`, its state 1, printer slot 0 drawing (state 0) | the printer at its arrow (state 3), 0.72 s | 18 | 13 |
| `H.B.4` | the task's state 1 and its printer's state 3 | the printer's state not 3 (0) | the printer slot empty, 0.67 s | 18 | 13 |
| `H.B.4` | the task's state 1 and its printer slot empty | no task: field free | | 18 | 13 |

- **Two B presses close it**, never one: the message has a second page. The first B is taken by the printer at its arrow, the second by the task once its printer is gone (decompilation: state 1 takes A, B or a direction only when the print has finished).
- **Every press was taken at the first read after its macro**, 3 ms and 33 ms polls not compared here; the macros took 76 to 79 ms (B), 76 to 78 ms (Y), 94 to 95 ms (touch), 60 to 62 ms (turn).
- **No other task was seen** between the cast and the message: the first read after the cast macro already had `0x0206518D`, 31 of 31. The fishing task was never seen facing away.
- **The turn** changed the facing at the first read after `H.<dir>.3`, 62 of 62, with the tile unchanged. The earlier note that a two-frame hold does not turn the player ([pathfinder research](pathfinder-maps-flags-hms.md)) was not seen here.
- The casts from the touch button were 3 on HeartGold and 1 on SoulSilver; the rest were from Y.
- After the refusals a cast facing the water started the fishing task with item 447 (HeartGold, 1 of 1).
- Not saved in game: all four Save RAM files in the run folder still have the save's SHA-1.

Not run: a dropped B (a press held for no frame), other text speeds, the "can't use that now" refusals other than Oak's words (a cycling or surfing player).

Run folder: `ShinyBotHunter.Qa/dashboard/qa-runs/20261228-hgss-fishing-refusal-spike/` in the feature worktree (gitignored): `refusal.py` (the reads and the rounds), `explore-*.log`, `gated-*.log`, `touch-hg.log`, `shots/`.

From the first spike's probe, not from the decompilation: the Key Items pocket has 50 slots.

## Not explained

With the pair written by hand to (468, 465) and REGISTER refused, dismissing the message left (468, 0). With both items registered through the bag the pair stayed unchanged, so it was an effect of the written values.

## Not run

- A follower with no mood bonus, no follower, a surfing or cycling player, any water but Route 32's, the Safari Zone.
- Other text speeds, other revisions or languages.
- A press that is taken late: none was seen, so the readings give no longer window than "the first read after the macro".
- A pocket the game itself filled.
- A shiny, and the bot's own battle path after a fishing battle (the probe fled by touch). The alert itself is the HGSS battle event's, read in `HgssBattleOrchestratorEvent.cs`.
- A heal trip. Read in the code: the navigator's return ends on the start tile without restoring the facing.
- Fishing milestones in the running bot. The data has an Old Rod milestone for map 36.

## Generated anchors

Dry run, 2026-12-28, no emulator: a throwaway program (`anchors/` in the run folder) over the bot's `maps.bin`, its `PathfindingService` and the decompilation's zone events, HeartGold's rod milestones only. Stand rule: floor or grass, on the milestone's own map, outside trainer sight and sign tiles, water beside it; floor first, then the cheapest walk to a Pokémon Center and back.

| Per rod | Old | Good | Super |
|---|---|---|---|
| Locations | 58 | 59 | 59 |
| Anchor, no HM | 38 | 38 | 38 |
| Anchor, only with HMs | 12 | 12 | 12 |
| None | 8 | 9 | 9 |

- For map 36 it picked (467, 392) facing Up, the tile the spike fished from.
- The 8 or 9 with none, probed the same day with the pathfinder, its graph and a flood over every tile that is not a wall:

| Location | Cause |
|---|---|
| Route 4 (12) | Its water has no dry tile beside it on Route 4: it is walled on the land side and runs on into the next map. It can only be fished while surfing (the owner: it is reached by surfing from another route) |
| Mount Silver upper mountainside (459) | No water tile on the map, though the game gives it Good and Super Rod tables |
| Route 45 (47) | Not HMs. It is one way: 2 of 49 Centers (both map 231) walk down to it with no HM, but the Center closest to it cannot walk back, which is what the dry run asked for |
| Dragon's Den (253) | With every HM it walks out to 43 Centers, and none walks in. Its water is connected to the entrance on the map, so walls are not the cause. Looks like a pathfinder gap |
| Seafoam Islands B4F (456) | As Dragon's Den: out to 2 Centers with every HM, none in. 7 of 17 stands connect to its one entrance |
| Slowpoke Well B1F (177), Cliff Edge Gate (279) | No stand connects to either entrance on the map, even crossing water. HMs do not change it |
| Mount Moon Square (449, 513) | The pathfinder's graph has no entrance for the map at all |

- The navigator plans every walk with no HMs (`HgssNavigatorEvent.cs`), so an anchor that needs one cannot be walked to today.
- Without the walk check (the owner's ruling below), the seven that have a stand get the first floor stand in reading order: Route 45 (660, 325) Down, Slowpoke Well B1F (21, 20) Down, Dragon's Den (27, 16) Left, Cliff Edge Gate (39, 25) Left, both Mount Moon Squares (7, 6) Down, Seafoam Islands B4F (30, 7) Down.
- The stands come from the map and the zone events, which the two versions share. Not run: any anchor but map 36's on the emulator, NPCs standing on a tile.

## Decided by the owner

- 2026-12-28: fishing anchors are generated, not set one by one.
- 2026-12-28: a spot that fails the walk check still gets its anchor; the pathfinder gaps go to #28, uninvestigated, and fishing does not wait for them.
- 2026-12-28: with both slots taken the bot replaces, or clears them; whichever gives more encounters per hour. The slot makes 0.02 s a cast (above).
- 2026-12-28: testing Good and Super Rod with them written into the save is fine.
- 2026-12-28: paging is tested with added items.
- 2026-12-28: from another map the bot paths to the milestone's anchor; no path, or an anchor on the wrong map, refuses the Start; so does a rod that does not match.
- 2026-12-28: fishing may move into ApiHawk if reads are too slow. They are not.
- 2026-12-28: phone calls do not matter to this hunt and are not tested.
- 2026-12-28: a Key Items pocket filled by RAM write is fine as the test of paging; one the game filled is not needed.
- 2026-12-28: the bot's 33 ms poll is accepted for fishing, on the readings above (the same timings at 3 ms and 33 ms). The spec is final.

## Files in the run folder

`ShinyBotHunter.Qa/dashboard/qa-runs/20261228-hgss-fishing-spike/` (gitignored):

| File | What it did |
|---|---|
| `mkconfig.py`, `launch.ps1`, `close.ps1`, `shot.ps1` | config copy, launch on 20610/20611 without taking focus, close by window, screenshot |
| `hg.py`, `st.py`, `boot.py` | ApiHawk probe, state reads, title to field |
| `maps.py`, `walk.py`, `nav.py` | walk to the water, flee |
| `press.py`, `bag.py`, `bagapp.py`, `p1.py` to `p4.py` | the bag reads and the registration, press by press |
| `slots.py`, `slots2.py` to `slots5.py`, `slot2t.py` | second slot, both full, deselect |
| `fish.py`, `cycle.py`, `loop.py`, `super.py` | the fishing task reader and the cast loop |
| `window.py`, `rods.py` | the bite windows |
| `extra.py`, `extra2.py`, `taps.py` | early press, facing away, dropped presses |
| `ss.py` | SoulSilver registration |
| `items.py`, `bag2.py`, `t1.py` to `t5.py`, `save.py` | the full pocket, paging, replace, real rods, turning, the in-game save |
| `rd.py`, `sweep_bag.py`, `sweep_fish.py`, `sweep_tap.py`, `sweep_*.log`, `ss_sweep_*.log` | the readings with no pause |
| `anchors/`, `why/`, `anchors-result.txt`, `why*.log` | the anchor dry run and the probe of the spots it gave none |
| `loop1.log`, `sweep.log`, `sweep2.log`, `rods.log`, `super.log`, `ss.log`, `ss-super.log` | the results |
| `HG-Fish.nds`, `SS-Fish.nds`, `saves/`, `saveram/`, `shots/` | copies and screenshots |
