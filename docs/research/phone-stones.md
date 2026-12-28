# Spike: Leaf and Fire Stones from Gina's and Alan's phone calls (HeartGold)

Status: spike done, 2026-12-27. Nothing in this doc is implemented in the bot; it is the source for a spec. The owner's message named three features to spike and described one; this doc covers that one.
Related: [time mover](time-mover.md) (the two clocks), [pointer discovery](pointer-discovery.md) and the [HGSS state reader spec](../specs/hgss-state-reader.md) (the field, script and text-printer chains this reuses), [milestone builder](milestone-builder.md) (the trainer stop on a navigator walk), [pickup](pickup.md) (the start-menu touch this follows).

## The rig

- Worktree `D:\Code\ShinyBotHunter-stones`, branch `spike/phone-stones`, cut from `main` at `d5da273e`.
- EmuHawk from `C:\BizHawk-2.11` with `--open-ext-tool-dll=BotServer`, its own config copy, ApiHawk on 20600 and 20601, sound off. No backend, no dashboard, no database.
- ROM: a copy of HeartGold (USA), header `POKEMON HG`, game code `IPKE`, revision 0, SHA-1 `16e03c7a9fa9977b60535ebb7303232a0af85a85`.
- Save: a copy of the owner's `Pokemon HeartGold.SaveRAM` (SHA-1 `575e4ef7…`). Never saved in-game: the pristine copy and the played copy had the same hash after every close but the last, when the played copy was saved in-game on purpose. The owner's file matched them after the third close; before the fourth launch it had a new hash (`80c783f6…`, written 15:45 by an EmuHawk the spike did not start) and the same registered contacts.
- Clock: `UseRealTime: false`, `InitialTime` 2026-12-27 12:00, so the game keeps time by emulated frames. Two launches unthrottled (the clock ran about 2.9 times real time, 160 to 300 fps), one at 60 fps for the timings. A fourth and a fifth launch, for Gina, at 60 fps with `InitialTime` 2027-03-14 09:17; it ran beside another session's QA run, on the owner's word.
- The decompilation is `pret/pokeheartgold` in `D:\Code\_spike_pokeheartgold`.

## Answer

The hunt works, with nothing but memory reads and presses the bot already knows how to gate. One whole cycle was run on the game twice for Alan: the call rang, was answered, the call set his gift, the player walked to him, talked, and the bag gained a Fire Stone; the walk back ended on the anchor with the field free. Gina's cycle was run once the same way from a Goldenrod anchor and the bag gained a Leaf Stone, with her number written into RAM, because the owner's save does not have it.

Three results change the plan as the owner described it:

1. **It is very slow, and the clock sets the pace, not steps.** The game tries for a call once per 10 minutes of its clock on the field. A try gives Gina's or Alan's stone 1.1 % of the time. That is one stone per 14.9 hours of game clock on average with one of them registered. Standing still is enough; walking adds nothing.
2. **The waiting stone is a save value.** The bot does not need the call's text: after the gift call, the caller's entry in the save reads "has gift" with the item id. The bot can read it at any time, also at start, so a stone already waiting is collected first.
3. **This save has Alan and Lyra but not Gina.** Registered contacts read from the save: Mother, Prof. Elm, Prof. Oak, Lyra, Day-Care Man, Day-Care Lady, Alan. The player stands on Route 36 nine tiles from Alan.

## The rule, from the decompilation

Read in `src/field/overlay_2_gear_phone.c`, `src/unk_02092BE8.c`, `src/unk_02055418.c`, `src/save_misc.c`, `src/save_pokegear.c`, `src/application/pokegear/phone/` and `files/tel/pmtel_book.json`. Each line marked **seen** was also observed on the running game.

- A counter in the ring manager goes up by one for each minute the save's clock advances on the field (**seen**: 0 to 9, one per minute, player standing still). A try happens on a frame where the player is idle, the map takes incoming calls, no call is ringing and the counter is 10 or more (**seen**: at the tenth minute the counter went to 0 with no ring).
- The try: 51 in 100 that anyone calls (**seen**: 10 rings in 30 tries on Route 35, where groups 0 and 2 had a caller, expected 10.7; 2 in 16 on Route 36, where only group 0 had one, expected 4.1). Then a group: 0 at 50 %, 1 at 30 %, 2 at 20 %. Callers are the registered contacts of that group that are trainers, Buena, Ethan or Lyra, gym leaders or Irwin. A contact never calls while the player is on that contact's own map (**seen**: 0 Alan calls in 16 tries on Route 36; 3 in 30 on Route 35). If nobody is left, or the 51 fails, the counter goes to 0 and the next try is 10 minutes away.
- Gina and Alan are both in group 2. On this save nobody else in group 2 can call. Lyra is in group 0.
- Each group remembers its last callers that were answered (group 2 remembers two) and skips them; when the memory holds every caller of the group it is cleared. With Gina and Alan both registered they come in pairs, each pair holding both (**seen**: ten answered calls in the order A G A G A G A G G A). With one of them alone, every group 2 call is that one (**seen** for Alan).
- A ring lasts 30 seconds of clock, then stops and sets the counter to 0 (**seen**: 30.9 s at 60 fps). An unanswered call is not remembered.
- On answering, the call picks its script. Before the Radio Tower is cleared: Alan gives the Fire Stone call (script 266) 11 in 100; Gina gives the Leaf Stone call (script 257) 11 in 100, and while her stone is waiting every call from her is the reminder (script 258) (**seen**: five of five). Neither gives a second stone while one is waiting. A stone comes only from a call the game makes; calling them yourself never gives one.
- After the Radio Tower is cleared (decompilation only): both also ask for rematches at 31 in 100, and no stone call comes while a rematch is asked for and not fought. Gina's rematch roll comes before her stone roll, so her stone rate drops to about 7.6 in 100.
- The gift call writes the item into the caller's entry. Talking to the trainer reads and clears it, then gives the item if the bag has room; with a full pocket the stone is lost (decompilation only; stones go to the Items pocket).

Seen: Alan gave the stone call on 2 of his 10 answered calls (the 2nd of the unthrottled loop and the 2nd at 60 fps). Gina gave it on her 1st, and her next 5 were the reminder.

## Addresses

All from the static `sFieldSysPtr` at `0x021D4158` (`FS` below), which the bot already uses. The heap addresses were the same on the first three launches (same save, same fixed clock). The fourth launch, on a different clock, resolved every chain with the same offsets (`FS` `0x022A0290`, ring manager `0x022A1E74`, save data `0x0227C2A8`); every read below goes through its chain, not a fixed heap address.

| What | Chain | Values seen |
|---|---|---|
| Ring manager | `[FS + 0x114]` | found by its constants: threshold 10 at `+0x0C`, ring length 30 at `+0x10`, chance 50 at `+0x12`, `FS` at `+0x3C` |
| Ringing | ring manager `+0x00`, bit 0 active, bit 3 ringing | 0 idle; both set while it rings |
| Caller | ring manager `+0x02` (u8) | 255 none; 4 Lyra, 49 Gina, 50 Alan |
| Minute counter | ring manager `+0x08` (s32) | 0 to 10 |
| Pokégear save block | ring manager `+0x30`; equals save data `+0xBAF0`, save data being `[FS + 0x0C]` | file offset `0xBAE0` in the save's general block |
| Registered contacts | Pokégear block `+0x60C`, 75 bytes, `0xFF` empty | `00 01 02 04 06 07 32` |
| A contact's gift | Pokégear block `+0x4B8 + 4 × id`: u16 flags (bit 1 has gift), u16 item | Alan (id 50): `04 00 00 00` none, `06 00 52 00` Fire Stone (82) waiting; Gina (id 49): `06 00 55 00` Leaf Stone (85) waiting |
| Stones in the bag | the Items pocket: save data `+0x654`, 165 slots of u16 item, u16 count, filled from the front, 0 empty (`Bag.items`; the Key Items pocket follows at `+0x8E8`) | this save has 9 items, so the first stone took slot 9 (`+0x678`): `82, 1` after Alan's talk on one launch, `85, 1` after Gina's on another. The count is the sum over the pocket for the item |
| Trainer beaten | bit `0x550 + trainer id` of the flag array at save data `+0x10D4` (the array the draft pathfinder spec names; the bot does not read it today) | Gina (65) and Alan (24) set on this save; Bird Keeper Bryan (72, Route 35) clear |
| The live clock | `0x021D1058` (time-mover doc) | — |
| Pokégear app | `[[FS] + 4]` with `[app + 0]` = `0x021E642D`; its data `[app + 0x1C]` | — |
| Phone app state | `[[data + 0x70] + 0x14]` (the phone's own overlay manager; its id at `+0x0C` is 101) | 6 in a call, 1 the contact list, 11 closing |
| Call context | `[[data + 0x64] + 0xC4]` | — |
| Call state | context `+0x88` main (s32), `+0xA0` caller, `+0xA1` incoming, `+0xA6` script id (u16) | main 1 playing, 2 waiting for a button before the hang-up, 3 hang-up tone, 0 over |
| Call text printer | context `+0x35` slot; slot 0 every time, so the bot's existing printer read applies | state 2 at the arrow, `currentChar` changing on every landed A |

## The presses, each with the value that proves it

Answering a call (map 39, Route 35, (378, 261)):

| Press | Sent when | Landed when | 60 fps |
|---|---|---|---|
| X | field free, ringing, caller is Gina or Alan | the start-menu task appears (`[FS + 0x10]` not 0) | 0.06 s |
| Touch POKéGEAR, `S.40.160` | the menu task is up | the Pokégear app appears; the ring manager reads idle, caller 255, counter 0 | 0.30 s |
| (none) | — | call state main 1 and the printer at its first arrow | 1.15 s |
| A, once per box | the printer at the arrow | `currentChar` changed or the printer gone | 0.03 to 0.07 s |
| A | main 2 | main 3 | 0.15 s |
| (none) | — | phone app state 1, the contact list | 0.9 s |
| Touch the close icon, `S.232.180` | phone app state 1 | phone app state leaves 1 | 0.10 s |
| (none) | — | no app, map ready (`[FS + 0x6C]` = 1), the start menu back | 1.52 s |
| (none) | — | the start menu closes itself: its state reads 10, then 11, then no task: field free | with the row above, 1.75 s |

A plain call took 4 or 6 A presses; the stone call 4. The whole answer took 7.6 and 8.8 s at 60 fps. Every press was sent at the first read of its gate with no settle time, and none had to be sent again: 2 calls at 60 fps, 13 unthrottled (those with 0.15 to 0.2 s pauses before the three menu presses).

The stone call is known as soon as the call plays: script id 266 or 257 at the first read, and the gift entry is written before the first box. The spec should decide by the gift entry after the call, which is the value the collect step depends on.

The spike sent a B once the start menu was back and took "no task" for its proof. The build sends one only if the menu reads idle (state 3), and over 11 answered calls on both games it never did: after a close by touch the menu goes through states 10 and 11 to the free field by itself (QA, 2026-12-28).

B on the contact list does not close the Pokégear: the first B only moves the cursor to the bottom bar, the second closes. The close icon does it in one press.

Collecting (Alan at Route 36 (401, 248), player on (400, 248) facing right):

| Press | Landed when | 60 fps |
|---|---|---|
| A | `Task_RunScripts` (`0x0203FF45`) under `[FS + 0x10]`; Alan's gift entry reads `04 00 00 00` | 1.1 s |
| A at the first box's arrow | the printer leaves the arrow | then the item fanfare, about 2.8 s with no printer |
| A at "put the Fire Stone in the ITEMS Pocket" | field free; the bag slot reads `82, 1` | this box waits with no printer at an arrow (a wait-button native), which the bot's script press loop already handles |

Three presses, 8.5 s. The gift entry clears at the start of the talk and the bag gains the stone a few seconds later, so the collect is confirmed by the bag count, not by the entry.

## The walk

Anchor Route 35 (378, 261), the north end, one map from Alan. To Alan: up to (378, 251), right to (383, 251), up to (383, 249), right to (387, 249), up to (387, 248), right to (400, 248). 38 tiles, 6.1 s each way running, no grass on it. The whole trip, anchor to anchor with the talk, took 21.7 s.

Row 247 beside it is grass: three wild battles met there when the spike walked it by mistake, each fled with one touch and the walk resumed. Trainers near the walk, from the map's events: Psychic Mark at Route 36 (380, 244) facing right with sight 3, and Bug Catcher Arnie at Route 35 (378, 266) with sight 3, five tiles south of the anchor. Neither challenged the player on these walks; whether they are beaten on this save was not read.

## How long it takes

One try per 10 clock minutes. With one giver registered and no stone waiting: 0.51 × 0.20 × 0.11 = 1.12 % per try, 89 tries, 14.9 hours of clock per stone on average. With both registered the calls are shared, so each gives a stone every 29.7 hours and together one every 14.9. An unanswered Lyra ring adds 30 s to about a quarter of the tries (about 1 %). The trip is 22 s.

`sim.py` plays these rules. Mean hours of clock, 4 000 runs each:

| Wanted | Both registered from the start | All Leaf with Gina alone, then both | Leaf minus Fire with Gina alone, then both |
|---|---|---|---|
| 1 Leaf | 29 | 15 | 15 |
| 3 Leaf | 88 | 45 | 45 |
| 3 Leaf, 1 Fire | 91 | 74 | 74 |
| 3 Leaf, 3 Fire | 116 | 134 | 116 |
| 6 Leaf, 2 Fire | 180 | 149 | 140 |
| 2 Leaf, 5 Fire | 151 | 178 | 151 |

So the answer to "Gina first or both": get the Leaf Stones that exceed the Fire Stones with Gina alone, then register Alan. Roughly `(leaf + fire) × 15` hours that way, against `max(leaf, fire) × 30` with both from the start. Another trainer of group 2 on the phone (Wade is the early one) makes every figure worse; with one such contact "3 Leaf, 1 Fire" goes from 74 to 122 hours.

The hours are the game's clock, which follows emulated frames. The owner states that `UseRealTime: true`, his config, only seeds the clock from the PC at boot and that it then runs on frames as it does with `false`; the spike measured `false` only (unthrottled, about 2.9 times real time). The hunt runs at normal speed, so an hour of game clock is about an hour of real time and a stone takes about 15 hours with one giver. The hunt times nothing itself: it reads the ring, so a clock that drifts from the PC's does not matter to it.

## Gina's trip

Run on the fourth launch. Gina's number was written into Alan's slot of the registered list in RAM (49 over 50), which makes the save "Gina and Lyra, no Alan"; nothing else was written but the minute counter.

- **Calls ring in Goldenrod.** At the anchor (358, 382), map 76, 9 forced tries gave 4 rings: Gina, Gina, Lyra, Gina. The third Gina call was the stone call (script 257) and her entry became `06 00 55 00`. The four answers took 8.0 to 9.4 s.
- **The walk.** Anchor to (367, 429) on Route 34 (map 38), the tile right of Gina, 90 tiles: down to (358, 411), right to (363, 411), down to 413, right to 366, down to 420, right to 376, down to 424, right to 379, down to 431, left to 378, down to 434, left to 372, up to 431, left to 367, up to 429. The return took 17.3 s. Gina's clearing is ringed by grass; this path crosses 3 grass tiles on row 434 and nothing shorter exists in the bot's map data. One wild battle met there on the way in, fled with one touch.
- **The talk.** Facing left at (367, 429), A, then A through her text: the Leaf Stone went into the first free Items slot (`85, 1`), her entry went back to `04 00 00 00`, and the field was free 5.6 s after the first A. It is the same `std_trainer` gift branch as Alan's.
- **Route 35 anchor to Goldenrod**, the way to Gina when Alan is registered: (378, 261) to the Cut tree at (380, 265) (the party has Cut; A, Yes, field free in 6.2 s), then 84 tiles to (359, 315) crossing 11 grass tiles on rows 265 to 268 (14.9 s, no battle), down through the gatehouse (map 101, in at (5, 2), out at (5, 12)), into Goldenrod at (358, 326) and 56 tiles down to (358, 382) in 8.0 s. About 230 tiles from the Route 35 anchor to Gina. The bot's navigator has no Cut today, so it cannot take this walk; without the tree the two sides join only through National Park, which was not walked.
- **Her number from the game**, on a fifth launch (same config as the fourth). Gina is beaten on this save but was never registered; talking to her gives "Want to give me your number?" with Yes preselected. A through it: the registered list went from `00 01 02 04 06 07 32` to `00 01 02 04 06 07 32 31`, field free in 6.7 s. Back at the Goldenrod anchor, 18 forced tries gave 6 rings: Lyra four times, Alan once, Gina once (script 252). The copy was then saved in-game there with the bot's save touch (save counter 48 to 49): `saves/hg-gina-alan-goldenrod.SaveRAM`, both numbers registered by the game, player at Goldenrod (358, 382).
- Every trainer on Routes 34 and 35 is beaten on this save but Bird Keeper Bryan at Route 35 (367, 313), who stands behind a wall from this path.

## The Cut tree, read from memory

Sixth launch, for the [Cut spec](../specs/navigator-cut.md). The live map objects are `MapObjectManager` at `[FS + 0x3C]`: capacity at `+0x04` (64), the array's pointer at `+0x124`, entries of `0x12C` bytes (`LocalMapObject`: flags at `+0x00` with bit 0 active, event flag at `+0x1C`, script at `+0x20`, tile at `+0x64` and `+0x6C`). Layout from the decompilation, values **seen**:

- Standing at Route 35 (380, 264): 15 active objects, one of them on (380, 265) with script 10000 (`std_field_cut`), sprite 86 and event flag 16 (a per-map temporary flag).
- After the cut (A, Yes, A; field free 7.3 s after the first A): 14 active objects, none on (380, 265).
- After walking to Route 36 (392, 248) and back, 30 tiles each way with no gate or door: the tree is back on (380, 265). So a cut tree returns as soon as its map's objects are loaded again, not only after a warp. A wild battle and an answered call (the Pokégear over the field) do not bring it back (QA, 2026-12-28, once each).
- The Radio Tower flag (`FLAG_BEAT_RADIO_TOWER_ROCKETS`, 0xC6, in the flag array at save data `+0x10D4`) reads 0 on this save.

## SoulSilver

Seventh launch: SoulSilver (USA), header `POKEMON SS`, game code `IPGE`, revision 0, SHA-1 `4a89193e…`, on a copy of `hg-gina-alan-goldenrod.SaveRAM`. The HeartGold save loads on it as it is. Every read gave the same addresses and values as on HeartGold: `FS` `0x022A0290`, the ring manager at `[FS + 0x114]`, the Pokégear block at save data `+0xBAF0` with both numbers, both gift entries, the Items pocket, the Radio Tower flag, the badge byte and the map object table. Four forced tries at the Goldenrod anchor gave three rings (Lyra, Alan, Lyra); all three were answered and closed on the same gates in 8.1 to 9.5 s, so the Pokégear app, the phone state and the call state read the same too. The game was then saved on SoulSilver (save counter 49 to 50): `saves/ss-gina-alan-goldenrod.SaveRAM`. Not run on SoulSilver: a stone call, a handover, the Cut tree.

## Leaving Alan's rings alone

Eighth launch, HeartGold (the same ROM), a copy of `hg-gina-alan-goldenrod.SaveRAM`, both registered, at the Goldenrod anchor, unthrottled, tries forced by the minute counter. One run, `ignored.py`:

| Step | Seen |
|---|---|
| Gina rang and was answered (script 252) | on the 4th try |
| Every Alan ring after that left to end by itself | 189 tries: Alan rang 14 times, Gina 0, Lyra 64 |
| Alan answered once (script 262) | the next try |
| Gina rang again | 7 tries later |

So an ignored ring does not count: after an answered call the caller stays silent until the other one has been answered too. If both were free to ring, 14 Alan rings in a row would come up once in 16 000.

From the decompilation (`ov02_02251FDC` in `src/field/overlay_2_gear_phone.c`, `sub_0202AB18` in `src/save_misc.c`): the memory is written when a call is answered, a remembered caller is skipped, and the group's memory is cleared only when it holds as many callers as the group has registered. The count includes a caller who cannot ring on this map. Not seen: a third caller of the group (Wade), and Walt at the Route 35 anchor.

## A story call goes first

Ninth launch, the same ROM, save and anchor, unthrottled, tries forced. One run, `story.py`. The pending story calls are bits of a u16 at `+0x14E` of the block the ring manager's `+0x34` points to; bit 0 is Elm's call about the hatched egg. The script set that bit in RAM.

| Step | Seen |
|---|---|
| Nothing pending, 40 tries, every ring left alone | Lyra 16, Gina 3, no ring 21 |
| Elm's call pending, 15 tries, every ring left alone | Elm 15 of 15; the bit stays set |
| Elm answered with the same presses as Gina's calls (script 13) | the bit clears, field free in 3 s |
| Nothing pending, 40 tries, every ring left alone | Lyra 7, Gina 3, Alan 1, no ring 29 |

So a story call rings at every try, with no roll, until it is answered, and nobody else calls meanwhile. In the ring manager `+0x03` reads 3 for such a ring and 0 for a random one.

From the decompilation (`ov02_022521C0` and its table in `src/field/overlay_2_gear_phone.c`): the story callers are Elm (hatched egg, Pokérus), Oak (Pokédex progress), Mother (bought something), the Day-Care Man (an egg), the Bike Shop, Bill (full PC) and Baoba. The last three pick themselves up by a script. None but Elm's first was seen.

## Anchors

A giver calls on any map that takes calls except their own. Route 34, 35 and 36, Goldenrod, Azalea, National Park and Ilex Forest all take calls (decompilation); Route 35 and Goldenrod **seen**.

- Alan registered (with or without Gina): Route 35 (378, 261). Alan is 38 tiles away, Gina about 230 with the Cut tree on the way, or further through National Park without it.
- Gina without Alan: Goldenrod (358, 382), 90 tiles from her.
- The friend's number (Lyra, or Ethan for a female player: the same entry but for the name) does not change Gina's or Alan's rate. The group is rolled first, and a roll on the friend's group never falls through to Gina's. The Day-Care couple, Mother, Elm and Oak are not of a type that places these calls. Decompilation, and in line with the rings counted above.

## Not run

- Gina's stone call and handover with her number registered by the game. Both were seen with the number written into RAM; with the game's own registration one ordinary call from her was seen.
- Any other revision or language. SoulSilver: see its section; its stone call and handover are left to QA.
- A stone call at each text speed and with a longer player name. The presses are gated on the printer, which the bot already drives at every text speed.
- A trainer's challenge on these walks (owner: the navigator's stop covers it).
- A second stone of one kind (the count going from 1 to 2 in its slot; the hunt reads the pocket, so this needs no separate proof), a full Items pocket, the Bug-Catching Contest days, and anything after the Radio Tower.
- A natural stone: every ring after the first try was forced by writing 10 into the minute counter, which skips the wait and nothing else. One try was seen with no write.
- The clock reaching a new day while waiting.

## Decided by the owner

- 2026-12-27: the Gina-only anchor is Goldenrod, not Azalea.
- 2026-12-27: the target count of a stone is the amount in the bag, read from the Items pocket, not the number collected by this run.
- 2026-12-27: the numbers are registered by the player before the hunt starts; the hunt registers nobody. Only the giver of a wanted stone has to be registered (Gina for Leaf, Alan for Fire).
- 2026-12-27: every ring is answered but Lyra's (Ethan's on a female player's save): Alan's when only Leaf Stones are wanted, since Gina does not ring again without it, and the story calls, since nobody else rings while one is pending.
- 2026-12-27: the hunt saves only when a Leaf or Fire Stone has gone into the bag.
- 2026-12-27: no speed-up for this hunt; hunts act as a human would. About 15 hours per stone is accepted, and no launch setting changes.
- 2026-12-27: Cut is built into the navigator first, Cut only, for every HGSS walk; the pathfinder always treats the tree as a tree and the bot reads at the tile whether it stands.
- 2026-12-27: the hunt is refused on a save past the Radio Tower.
- 2026-12-27: the SoulSilver QA save is the HeartGold save run on a SoulSilver ROM.
- 2026-12-27: no SoulSilver spike, and no spike of the trainer stop or the wild flee on these walks.

## Files in the run folder

`ShinyBotHunter.Qa/dashboard/qa-runs/20261227-phone-stones-spike/` (gitignored):

| File | What it did |
|---|---|
| `mkconfig.py`, `launch.ps1`, `close.ps1`, `shot.ps1`, `shot.sh` | the config copy, the launch on 20600/20601, the close by window, screenshots |
| `hg.py`, `st.py` | the ApiHawk probe; position, clock, ring manager and phone save reads |
| `watch.py` | logged the counter's climb to its one natural try |
| `sample.py`, `ringfor.py` | forced tries by writing the counter, and logged who rang |
| `ctx.py`, `call.py`, `drive.py`, `trace.py` | found the call context and its chain; pressed through a call on its gates |
| `cycle.py`, `cycle_fns.py`, `alt.py` | ring, answer and close in a loop until the stone call; the order of callers with both registered |
| `timed.py` | the 60 fps answer with each press at the first read of its gate |
| `nav.py`, `flee.py`, `talk.py` | the walks, fleeing a wild battle, the talk with Alan and the bag read |
| `maps.py`, `walk.py`, `thru.py`, `gcycle.py`, `launch-beside.ps1` | the fourth launch: the bot's map tiles printed, a grass-last walk over them, A through a field script, calls at the Goldenrod anchor until the stone call, a launch beside another EmuHawk |
| `sim.py` | the simulation behind the table |
| `togina.py` | the fifth launch: from the save's start to Gina in one run |
| `ignored.py` (run folder `20261227-gina-ignored-spike/` in the feature worktree) | the eighth launch: Gina answered once, every Alan ring left alone, then Alan answered |
| `story.py` (same folder as `ignored.py`) | the ninth launch: a pending Elm call left ringing, then answered |
| `objs.py` | the sixth launch: the live map objects, before and after the cut |
| `saves/hg-owner-postgym2.SaveRAM` | the pristine copy of the owner's save |
| `SS-Stones.nds`, `saves/ss-gina-alan-goldenrod.SaveRAM` | the SoulSilver ROM copy and the same save, saved once on SoulSilver (SHA-1 `fe4bf35f…`) |
| `saves/hg-gina-alan-goldenrod.SaveRAM` | that copy with Gina registered by the game, saved at the Goldenrod anchor (SHA-1 `2706a7c4…`) |
| `shots/` | screenshots: the ringing start menu (`ring2`), the call (`call1`, `call2`), the contact list (`call3`), Alan (`a2`), the stone (`a3`) |
