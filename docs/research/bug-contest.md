# Spike: the Bug-Catching Contest as a hunt (HGSS)

Status: spike done, 2026-12-31. Nothing in this doc is implemented in the bot, and there is no spec yet.
Related: [hunt plans](../specs/hunt-plans-and-milestone-builder.md) (a plan picks a step by the in-game weekday), [the time mover](time-mover.md) (the clock), [fishing](hgss-fishing.md) and [phone stones](phone-stones.md) (the same rig and chains).

## The rig

- Worktree `D:\Code\ShinyBotHunter-bugcontest`, branch `spike/bug-contest`, cut from `main` at `0614446f`.
- EmuHawk from `C:\BizHawk-2.11` with `--open-ext-tool-dll=BotServer`, its own config copy, ApiHawk on 20620 and 20621, sound off, 60 fps, `UseRealTime: false`. No backend, no dashboard, no database. Six launches, each on a grant from the Emulator gate.
- ROM copy: HeartGold (header `POKEMON HG`, `IPKE`, revision 0, SHA-1 `16e03c7a9fa9977b60535ebb7303232a0af85a85`). SoulSilver was not run.
- Decompilation: `pret/pokeheartgold` at `8946577` in `D:\Code\_spike_pokeheartgold`.

| Launch | Save | Clock at start | What it was for |
|---|---|---|---|
| 1 | a copy of the owner's `Pokemon HeartGold.SaveRAM` (SHA-1 `80c783f6…`), player on Route 32 | Thursday 2026-12-31 10:00 | the walk to the park; it did not get there |
| 2 | a copy of the phone stones spike's `hg-gina-alan-goldenrod.SaveRAM` (SHA-1 `2706a7c4…`), the owner's save of 2026-12-27 saved in Goldenrod | Thursday 2026-12-31 10:00 | two contests, the catch, the parked battle, judging, the refusal, the soft reset, Retire |
| 3 | `hg-bug-gate35-thu.SaveRAM`, launch 2's save made in the gatehouse | Tuesday 2026-12-29 23:44 | a Tuesday contest held across midnight, and the gatehouse on a Wednesday |
| 4 | `hg-bug-gate35-fs.SaveRAM` (SHA-1 `cf66b047…`): launch 3's save with the lead's moves set to False Swipe, Spore, Quick Attack, Flame Wheel by `mksave.py`, a rig cheat, since no save had a catching move | Thursday 2026-12-31 10:00 | the battle reads for auto-catch: a move chosen, sleep, False Swipe, a catch; the last ball caught and the last ball failed |
| 5 | the same `hg-bug-gate35-fs.SaveRAM` | Thursday 2026-12-31 10:00 | ordinary wild battles on Route 35 for the broad auto-catch: the bag throw, what follows a catch, paralysis, a miss, the lead fainting; then the lead fainting in the contest |
| 6 | `hg-bug-gate35-balls9.SaveRAM` (SHA-1 `bd781009…`): launch 4's save with Net, Dive, Nest and Dusk Balls written into the ball pocket by `mksave2.py`, a rig cheat, so the pocket has nine kinds | Thursday 2026-12-31 10:00 | the ball pocket's second page and the party list's six slots |

The owner's file was only read; it has the same hash afterwards.

**Launch 1 did not reach the park.** The owner's current save has two badges (`johtoBadges` `0x03`), and the odd tree stands on Route 36 at (415, 246): live object with sprite 381, script 1 and event flag 450, flag clear. That tile is the only way west. The spike set flag 450 in RAM once to pass, the owner gave the real route (Route 32, Azalea, Ilex Forest with Cut, Goldenrod, Route 35), the flag was cleared again and the launch closed with nothing saved. Launch 2 used the Goldenrod save instead of walking that route, so **the route from the owner's current save to the park was not walked**. Neither save has the National Dex.

## Answer

The contest can be hunted with memory reads and presses the bot already gates: the guard's script, an ordinary wild battle, the start menu. Three rules of the game decide the shape of the hunt, all seen on the game:

1. **One contest per in-game day.** Judging sets a daily flag and the guard then refuses.
2. **A contest lasts 20 minutes of the in-game clock**, counted only on the field. Fleeing every encounter, that is about 56 encounters.
3. **The game cannot be saved inside a contest.** The start menu there has no Save and no Bag.

So on a contest day a hunt gets one 20-minute contest, unless it soft resets to a save made in the gatehouse before entering, which clears the day's flag: 50 s from the reset to standing in a new contest. Which of the two the hunt does is the owner's decision (see [Decisions](#decisions)).

**A shiny found is not lost to the clock.** A battle is never interrupted: one sat at a prompt until 22 minutes after the contest began, the Pokémon caught in it was kept, and the contest ended on the first field frame after it.

## What the game's code says

Read in `src/overlay_bug_contest.c`, `src/unk_02055418.c`, `src/unk_0206D494.c`, `src/encounter.c`, `src/field/field_control.c`, `src/start_menu.c`, `src/battle/battle_controller_player.c` and the scripts `scr_seq_0151.s` (the contest's own), `scr_seq_0242_R35R0201.s` and `scr_seq_0245_R36R0201.s` (the two gatehouses). Each line marked **seen** was also observed on the running game.

- Contest days are weekday 2, 4 and 6 (Tuesday, Thursday, Saturday) of the in-game clock, read by the guard's script when he is talked to (**seen** for Tuesday and Thursday, and for Wednesday as a day with none; Saturday not run).
- The guard asks to enter (Yes/No), then, with more than one Pokémon in the party, whether to go with the lead alone (Yes/No). The other Pokémon are held and come back at judging (**seen**: `FLAG_BUG_CONTEST_OTHER_POKES_HELD` set on the fourth message after the second Yes, cleared at judging).
- Entering builds a `BugContest` on the heap: 20 Sport Balls, the weekday, the National Dex flag, five opponents and a table of ten species (**seen**).
- The table: without the National Dex it is the same on all three days. With it, the day picks one of three others. Only the first was **seen**; the other three are from `files/data/mushi/mushi_encount.csv`.

| Table | Used | Species, from most to least common (share in 100) | Levels |
|---|---|---|---|
| 0 (**seen**, Thursday, no National Dex) | any contest day, no National Dex | Caterpie 20, Weedle 20, Metapod 10, Kakuna 10, Butterfree 10, Beedrill 10, Venonat 5, Paras 5, Scyther 5, Pinsir 5 | 7 to 18 |
| 1 | Tuesday, National Dex | the same ten species | 24 to 36 |
| 2 | Thursday, National Dex | Wurmple 20, Silcoon 20, Nincada 10, Volbeat 10, Kricketot 10, Kricketune 10, Dustox 5, Combee 5, Scyther 5, Pinsir 5 | 24 to 36 |
| 3 | Saturday, National Dex | Wurmple 20, Cascoon 20, Nincada 10, Illumise 10, Kricketot 10, Kricketune 10, Beautifly 5, Combee 5, Scyther 5, Pinsir 5 | 24 to 36 |

  The shares come from the roll in `BugContest_GetEncounterSlot`: a number 0 to 99 against each row's threshold (80, 60, 50, 40, 30, 20, 15, 10, 5, 0), first row it reaches. The table in RAM was table 0 on Thursday and on Tuesday. Of the Pokémon met, only a Metapod and a Beedrill were read off the screen.
- The timer: `elapsed_time` goes up by the whole minutes the save's clock advanced, on the field only, and the contest ends when it is 20 or more (**seen**: 0 at entry, 1 after the first battle, 6 after 7 minutes; frozen at 6 through a 15 minute battle, 22 on the first field frame after it).
- A contest ends four ways: the clock (`std_bug_contest_time_up`, 10400, **seen**), the last ball (`std_bug_contest_balls_up`, 10401, not run), Retire on the start menu (`std_bug_contest_retire`, 10404, **seen**), or the guard when the player walks back into a gatehouse (`std_bug_contest_guard_ask_end`, 10406, not run). All four warp to the National Park at (46, 50), where judging (`std_bug_contest_judging`, 10407) runs by itself.
- Blacking out in a contest battle also goes to judging (`sub_0205298C`, not run).
- Judging gives the prize, returns the held Pokémon, asks for a nickname when something was caught (**seen**), puts the caught Pokémon in the party or, with six, in the PC (the box was not read), sets `FLAG_DAILY_DID_BUG_CONTEST` and frees the contest (**seen**).
- The daily flag is cleared when the save's day changes (`ClearDailyFlags`, not run: launch 3's flag was set after midnight and the day after was not reached).
- In the contest's start menu Bag and Save are disabled (**seen**: the menu shows Retire, the trainer card, Pokédex, Options, Pokémon, the ball count and Pokégear).
- In a contest battle the Bag button reads BALL and throws a Sport Ball at once, with no bag screen (**seen**).
- A second catch in one contest opens the same screen with a choice of which Pokémon to keep (not run: the hunt catches only the shiny).

## What was run

| Run | Times | Result |
|---|---|---|
| Enter a contest through the Route 35 gatehouse guard, every press gated | 3 | 17, 18 and 18 presses, 29.2, 30.1 and 30.1 s, none dropped |
| Flee cycle in the grass | 12 timed on launch 2, 45 on launch 3 | 21.4 s and 22.0 s each |
| Sport Ball thrown with BALL | 14 throws in one battle | caught on the 14th |
| A battle held past the 20 minutes | 1 | the battle went on, the catch was kept, the contest ended after it |
| Time-up message and judging with a catch, gated | 1 | 19 presses, 46.3 s |
| Talk to the guard again the same day | 1 | refused, 3 presses |
| Soft reset to the gatehouse save and enter again | 1 | 49.7 s from the reset to the contest |
| Retire on the start menu and judging with nothing caught, gated | 1 | 18 presses, 44.3 s |
| A Tuesday contest entered at 23:44 and hunted until 00:01 on Wednesday | 1 | 45 encounters; the contest kept weekday 2 and went on |
| Retire and judging after midnight | 1 | 18 presses; the daily flag set on Wednesday |
| Soft reset on Wednesday and talk to the guard | 1 | a message and no Yes/No, 4 presses |
| Choose a move (FIGHT, then the move), launch 4 | 3 | 6 touches, none dropped, each taken in 0.65 s |
| Spore, False Swipe, Spore, then BALL at 1 HP and asleep | 1 | caught on the first ball |
| The last ball caught (count set to 1 in RAM, full-HP Paras) | 1 | the out-of-balls script started by itself on the field |
| The last ball failed (count set to 1 in RAM, full-HP Kakuna) | 1 | the battle ended at once and judging began |
| A ball thrown through the battle bag on Route 35, launch 5 | 4 throws, 3 battles | 3 caught (Poké Ball, Ultra Ball twice), 1 broke free (Great Ball); 24 bag touches, none dropped |
| The screens after a catch outside the contest | 3 | new species twice (Pokédex page, then the nickname question), already caught once (the nickname question only) |
| Thunder Wave | 1 | status `0x40` |
| Hypnosis on fresh wild Pokémon | 4 | asleep 3 times, missed once |
| Hypnosis on a paralysed Pokémon | 3 | failed each time: PP down by one, status unchanged |
| The lead fainting in an ordinary wild battle (HP set to 1 in RAM) | 1 | "Use next Pokémon?", the party list, SHIFT, the next Pokémon out |
| The lead fainting in the contest (HP set to 1 in RAM) | 1 | no question: the battle ended and judging began |
| The bag read after a soft reset | 1 | the same chain, the addresses 8 bytes higher |
| The ball pocket's page arrows, launch 6 | 6 touches | each turned the page; both arrows wrap |
| A ball from the second page thrown (Dusk Ball), and the last-used button on it | 1 and 1 | caught; the button opened that ball's page with its page and slot set |
| The party list opened from the menu, each of its six slots touched and backed out of | 6 | the chosen slot read 0 to 5 |

Not run: SoulSilver; the Route 36 gatehouse; Saturday; the daily flag clearing at a day change; any National Dex table; the 20th ball thrown without the RAM write; ending at a gatehouse guard; a second catch and its swap choice; a blackout outside the contest; a catch with a free party slot (all four catches went to the PC); the bag's other pockets; the walk to the Goldenrod Pokémon Center and the heal; a full party of one (the guard then skips his second question); a full PC with a full party (the guard refuses); a prize with a full bag; an in-game save after judging; a shiny.

## The reads

`FS` is `[0x021D4158]`, the field system the bot already reads; "save data" is `[FS + 0x0C]`. Heap addresses moved between launches: `FS` was `0x022A0248` on launches 1 and 2 and `0x022A0244` on launch 3, the contest `0x0239CF40` and `0x0239CF3C`. Everything below goes through its chain.

| What | Where | Seen |
|---|---|---|
| The contest | `[FS + 0x118]`, a `BugContest` (`include/bug_contest_internal.h`); 0 when there is none | set during a contest, 0 before entry and after judging |
| Weekday it was entered on | contest `+0x16` (u8) | 4 on Thursday, 2 on Tuesday; still 2 after midnight |
| Caught, National Dex | contest `+0x17`, bit 0 and bit 1 | caught 0, then 1 after the catch's battle ended; National Dex 0 |
| Sport Balls | contest `+0x18` (u16) | 20; written only when a battle ends (20 through 14 throws, then 6) |
| Minutes elapsed | contest `+0x1C` (u32) | as above |
| The table | contest `+0x20`, ten rows of 8 bytes: species (u16), lowest level, highest level, threshold, score | table 0 |
| Contest running | flag `0x996` in the flag array at save data `+0x10D4` (`Save_VarsFlags_CheckBugContestFlag`) | 0, 1 from the last entry message to the warp to judging |
| Done today | flag `0xAA7` (`FLAG_DAILY_DID_BUG_CONTEST`) | 0, 1 from the end of judging; 0 again after the soft reset |
| Others held | flag `0x15F` | as above |
| Contest stage | var `0x4118`, a u16 at save data `+0xDF4 + 2 * 0x118` | 0, 1 in the contest, 0 from the arrival at judging |
| Contest guard present | flags `0x1C3` and `0x1C4`, set by the gatehouse's map script on entry | Tuesday and Thursday: `0x1C3` 1, `0x1C4` 0, the guard (sprite 394, script 2) at (24, 3) of map 102. Wednesday, after leaving and coming back in: `0x1C3` 0, `0x1C4` 1, the guard at (21, 4) |
| The clock | `0x021D1058`, as the bot reads it | weekday 4, 2, then 3 from 00:00:00 |
| Battle type | `[BattleSystem + 0x2C]`, bit 12 is the contest | `0x1000` |

The script reads are the bot's own (`HgssPointerService`): the task function at `[[FS + 0x10] + 0x04]`, `Task_RunScripts` `0x0203FF45`, its environment at `+0x0C`, the script id at environment `+0x0A`, the contexts at `+0x38`.

**One read the bot does not make today.** The guard's script calls the contest's script with `CallStd`, which runs it in a second script context: the count of contexts at environment `+0x09` reads 2, context 0 waits in `ScrNative_WaitStd` (`0x02040BCD`), and the natives the bot presses at are in context `count - 1`. `HgssFieldScript.PressThroughScriptAsync` reads context 0 and by its own rule does not press in `WaitStd`, so as built it would stand at the guard's first message. The spike's probe stood there for 120 s before it read the second context. In the time-up, Retire and judging scripts the count is 1 (2 for one message in judging, the prize's `std_give_item_verbose`).

**Corrected 2027-01-02:** the bot does make this read. `HgssFieldSystemStateReader.FieldScript` has taken the native from the innermost live context since October 2026 (#153); this spike read `HgssFieldScript` only. What stops the loop at the guard is that it says Yes once and answers every later menu with B.

## The presses, each with the value that proves it

Every press was sent as `H.<button>.4` or `S.<x>.<y>.5` and confirmed by the value in its row before the next one. Times are from the press to the read that confirmed it and include the probe's wait for the macro to end (about 0.5 s of each); they are not a sweep.

### Entering (map 102, the Route 35 gatehouse)

The player stands at (25, 3) facing Left, the guard is the object with script 2 at (24, 3).

| Press | Sent when | Landed when (seen) |
|---|---|---|
| `H.A.4` | field free | task `0x0203FF45`, script 2, two contexts, 0.55 s |
| `H.A.4` at each message (15 or 16) | context 1 at `0x021EF349` (`ScrCmd_NPCMsg`), the printer's state 2 or 3 | the printer's `currentChar` changes, or the native does |
| `H.A.4` (enter: Yes) | context 1 at `0x020477C1` (`ScrCmd_GetMenuChoice`) | the native changes, 1.04 s |
| `H.A.4` (go with the lead: Yes) | the same native, the second time | the native changes, 1.04 s |
| (none) | | flag `0x996` 1, var `0x4118` 1, `[FS + 0x118]` set; the player walks to the door; map 487 at (40, 86), field free 3.7 s after the last press |

Between the natives the context passes through `0x020476E9` (before each Yes/No), `0x02043459` and `0x02041CA9` (movement and the warp); nothing is pressed there. The Yes/No took a button, as the nurse's does.

### The battle

A contest battle reads as an ordinary wild battle on every value the bot uses: battle app `0x0203E3A9` state 9, menu `ctx.sel` 1 with command 5 at the menu.

| Press | Sent when | Landed when (seen) |
|---|---|---|
| `S.128.175.3` (RUN) | `ctx.sel` 1, command 5 | `ctx.sel` 14, command 22, script file 3; outcome 5 at 4.0 s; field free 5.5 s after the touch |
| `S.40.175.5` (BALL) | `ctx.sel` 1, command 5 | `ctx.sel` 14, command 22, script file 11 (the ball throw), the getter's state 1 within 1.5 s |
| `H.A.4` at the Pokédex page | the getter's state 13, as for any catch | the getter's state 23; the battle app's state 13 at 1.2 s |

- The RUN touch sent at the first read of the menu was dropped in 4 of the 12 timed battles, and the repeat 0.22 s later landed. This is the bot's existing "Run repeats every 13 frames" site, not a new one.
- A failed throw: the getter runs 1, 2, 3, 4, then 30 or 31 and 32 (broke free), the foe moves, and the menu is back 21 s after the touch. 13 throws failed, each the same way.
- The catch: 1, 2, 3, 4, 6, 5, 8, 9, 10, 11, 12, then 13 (the Pokédex page; Beedrill was new to this save). There was no nickname question in the battle.

### The battle reads for auto-catch (launch 4)

Both battlers are read where the bot reads them today: the lead's battle struct at `[0x021D4158] + 0x25E2C`, the wild Pokémon's at `+ 0x25EEC` (seen at `0x022C6074` and `0x022C6134`, and 12 bytes lower after a soft reset, moving with the pointer). In each struct, by the game's `BattleMon` and seen with the values expected:

| Field | Offset | Seen |
|---|---|---|
| species | `+0x00` (u16) | 157 for the lead; 10, 46 and 14 for Caterpie, Paras and Kakuna |
| moves | `+0x0C` (4 × u16) | the lead's 206, 147, 98, 172; Caterpie's 33, 81, 450, 0; Paras's 10, 78, 77, 141 |
| PP | `+0x2C` (4 × u8) | 40, 15, 30, 25; the chosen move's PP one lower at the first read after the choice |
| level | `+0x34` (u8) | 41; 15 |
| HP, max HP | `+0x4C` (s32), `+0x50` (u32) | Caterpie 39 of 39, then 1 of 39 after False Swipe |
| personality | `+0x68` (u32) | |
| status | `+0x6C` (u32) | 0 awake; bits 0 to 2 are the sleep counter |

| Press | Sent when | Landed when (seen) |
|---|---|---|
| `S.70.60.3` or `S.170.60.3` (FIGHT; the bot's move touch, which lies on the FIGHT button) | `ctx.sel` 1, command 5 | `ctx.sel` 4 (the move list), 0.65 s, 3 of 3 |
| the same touch again (the move) | `ctx.sel` 4 | `ctx.sel` 14, 0.65 s, 3 of 3; that move's PP one lower at 1.6 s |

These are the two presses the bot's training hunts already send and gate. What is new for auto-catch is which slot is chosen and the wild Pokémon's status read.

One battle, a level 15 Caterpie, times from the move touch:

| Turn | Seen |
|---|---|
| Spore | status 0 to 2 at 7.7 s; 2 to 1 at 9.3 s on the wild Pokémon's own turn; menu at 13.0 s |
| False Swipe | HP 39 to 1 at 5.7 s; status 1 to 0 at 6.0 s (it woke) and it attacked in the same turn (the lead 144 to 139); menu at 11.4 s |
| Spore | status 0 to 4 at 7.7 s; 4 to 3 at 9.3 s; menu at 13.4 s |
| BALL at 1 HP, status 3 | the getter 1, 2, 3, 4, 6, 7, 8, 9, 10, 22; command 45 with outcome 4 at 18.5 s; no Pokédex page |

- The sleep counter is set to a different number each time (2, then 4) and goes down by one on each of the wild Pokémon's turns, the turn it fell asleep included. At 0 it wakes and moves in that same turn. A counter of 2 gave no turn in which to throw at a sleeping Pokémon. So the status is read at every menu, never assumed from the last turn.
- Paralysis (bit 6 of the same field, the game's code), a move that misses and the lead fainting were not run.

### The last ball (launch 4)

The ball count was set to 1 in RAM on the field (`contest + 0x18`), as a rig cheat; 20 real throws were not made.

- **The last ball caught** (Paras at full HP): the catch ran as any other to the Pokédex page. After the "Caught!" screen the field showed balls 0, caught 1, and script 10401 (out of balls) started by itself 1.5 s later.
- **The last ball failed** (Kakuna at full HP): the getter ran 1, 2, 3, 4, 5, 6, 30, 31, 32 (broke free), a message printed and went by with no press, and the battle ended 16.0 s after the touch. The wild Pokémon took no turn and the menu did not come back. The player was on map 96 with script 10407 (judging) running and the contest-running flag clear.

So a shiny that breaks out of the last ball is gone the moment it breaks out: there is no menu to act from. The bot reads that as the battle over with nothing caught, and soft resets (decision 13).

### The battle bag, the catch and the faint (launch 5)

Ordinary wild battles in the Route 35 grass at (378, 292), for the broad auto-catch feature. Rig cheats, in RAM only: at the menu the lead's battle struct had two moves overwritten with Thunder Wave (86) and Hypnosis (95), and its HP was set to 1 twice to make it faint. The bag held Poké Ball 52, Premier Ball 6, Fast Ball 1, Great Ball 130, Ultra Ball 97 and no Master Ball.

**The way to the bag screen.** The battle bag and the battle's party list are overlay 8 tasks on the game's main task queue, and nothing in the battle system points at them. The chain: the static `0x021D1124` (`gSystem.mainTaskQueue`) holds the queue; its tasks are a linked list from the head sentinel at queue `+0x04`, the next task at task `+0x08`, the function at `+0x14`, the data at `+0x10`. The bag's task is the one whose function is `0x02222671` (`ov08_02222670`), the party list's `0x0221BE99` (`ov08_0221BE98`). Seen: the queue at `0x023BC818` and the bag's data at `0x022D4B24`; after a soft reset `0x023BC820` and `0x022D4B2C`. When the screen is closed the task is not on the list.

A trap: `[BattleSystem + 0x19C]` (`battleInput`) read the bag's data address while the bag was open, four times. That is the heap giving the bag the block the input screen had just freed, not a pointer to the bag; with the party list open the same address held a party. It is not a chain.

| Bag data | Where | Seen |
|---|---|---|
| Screen state | `+0x114A` (u8) | 1 the four pockets, 2 a pocket's list, 3 an item's page |
| Page | `+0x114C` (u8) | 0, 1, 2 for the same three |
| Pocket | `+0x114D` (u8) | 2 for POKé BALLS; it keeps the last pocket on the way back |
| Kinds in each pocket | `+0x114F`, four bytes | 3, 6, 5, 2; the 5 is the five kinds of ball |
| A pocket's items | `+0x3C + 0x90 * pocket`, pairs of item (u16) and count (u16), in the list's order | pocket 2: 4 × 52, 12 × 6, 492 × 1, 3 × 130, 2 × 97; pocket 1 the six status healers |
| The arguments | `[data + 0x00]` | first word is the battle system |
| Chosen slot in a pocket | arguments `+0x27 + pocket` (u8) | 0 Poké Ball, 3 Great Ball, 4 Ultra Ball |
| Last used pocket and item | arguments `+0x1F` (u8) and `+0x20` (u16) | 2 and 4 after the Poké Ball, 2 and 2 after the Ultra Ball |

| Touch | Sent when | Landed when (seen) |
|---|---|---|
| `S.40.175.5` (BAG) | `ctx.sel` 1, command 5 | `ctx.sel` 8 and the bag's state 1, page 0; 0.65 to 0.85 s; 7 of 7 |
| `S.190.57.5` (POKé BALLS) | state 1 | state 2, page 1, pocket 2 at 0.4 s; 3 of 3 |
| a ball in the list: `S.65.35.5` slot 0, `S.190.82.5` slot 3, `S.65.130.5` slot 4 (two columns, three rows) | state 2 | state 3, page 2, the chosen slot at arguments `+0x29`; 0.4 s; 3 of 3 |
| `S.100.170.5` (USE) | state 3 | the bag's task gone and `ctx.sel` 14 at 0.8 s, the getter's state 1 by 1.5 s; 4 of 4 |
| `S.105.172.5` (the last used item, on the pockets page) | state 1 | state 3, page 2 at once, with the pocket and slot of that item; 2 of 2 |
| `S.238.172.5` (back) | any state | one page back; from the pockets page the task is gone, then `ctx.sel` 2, then 1 at 1.25 s; 5 of 5 |

- For about 0.4 s after USE or the last back, `ctx.sel` still reads 8 while the bag is already gone. The bag is open only while its task is on the list.
- Which ball a slot holds is read, not assumed: the pocket's item table gives the item at the chosen slot, and the count.
- A pocket with more than six kinds has pages (launch 6, nine kinds, "1/2" and "2/2"). The page is the pocket's scroll at arguments `+0x2C + pocket` (u8): 0, then 1. `S.58.172.5` is the next arrow and `S.20.172.5` the previous; each changed the scroll within 0.95 s of the touch (the probe's read rate) with the state still 2, and set the chosen slot back to 0. Both wrap: next on the last page gave 0, previous on the first gave 1. 6 of 6 touches.
- The item a touch chose is the pocket table's entry `6 * scroll + slot`: on page 2, `S.190.35.5` gave slot 1, scroll 1, the Nest Ball (entry 7), and `S.65.82.5` slot 2, the Dusk Ball (entry 8), which was thrown and caught.
- After that throw the last-used button opened the Dusk Ball's page directly with pocket 2, scroll 1, slot 2. Backing out of an item's page returns to the list on the same page.
- Data `+0x114E` is not the page: it read 1 after a next and `0xFF` after a previous.

**The throw and what follows**, by the getter's state (`Task_GetPokemon`, the names are the game's code):

| Case | States seen | Presses |
|---|---|---|
| Broke free (Great Ball, a paralysed Nidoran♀ at full HP) | 1, 2, 3, 4, 6, 31, 32; the wild Pokémon moved; the menu 18.4 s after USE | none |
| Caught, species new (Nidoran♂, Nidoran♀) | 1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12, 13 (the Pokédex page, about 22 s after USE) | `H.A.4` at 13, then 14, 17, 19 |
| Caught, species already in the Pokédex (Nidoran♂ again) | …, 16, 17, 19; no Pokédex page | none before 19 |
| The nickname question ("Give a nickname to the caught …?", Yes and No on the bottom screen) | 19 | `S.128.142.5` (No), then 22, 25, 33, and the field about 4.6 s after the touch |

The party was full, so all three went to the PC; state 25 is that case and it asked for no press. A catch with a free party slot was not run. The contest's catch has neither the nickname question nor these states (17 to 25): it goes 10, 22 or 13, 23.

**Status moves.**

- Thunder Wave: the wild Pokémon's status went 0 to `0x40`, the menu 13.05 s after the move touch.
- Hypnosis that hit (3 of 4): the sleep counter read 1, 1 and 4 at the next menu (the 4 was set as 5 and fell on the wild Pokémon's turn).
- Hypnosis that missed: PP 20 to 19, status 0 throughout, script file 7 and then the wild Pokémon's turn, the menu at 12.0 s. Nothing but the status read at the next menu tells a miss from a hit that was slept off.
- Hypnosis on the paralysed Pokémon: "failed" three times, the same read as a miss (PP down, status still `0x40`). A Pokémon holds one status: once paralysed it cannot be put to sleep, so the order in decision 8 (sleep before paralysis) is also the only order that works.

**The lead fainting in an ordinary wild battle.** The lead's HP read 0 6.65 s after the move touch. The game then asks "Use next Pokémon?" with two buttons, "Use next Pokémon" and "Flee". At the question the reads are `ctx.sel` 14, command 22, script file 231, and none of them changes when it is answered.

| Touch | Sent when | Landed when (seen) |
|---|---|---|
| `S.128.75.5` (Use next Pokémon) | lead HP 0, script file 231 | the party list's task on the queue, its state 1 (party data `+0x2078`) |
| `S.190.25.5` (the second Pokémon) | state 1 | state 2, the slot 1 at `+0x207A`: that Pokémon's page with SHIFT, SUMMARY and CHECK MOVES |
| `S.128.105.5` (SHIFT) | state 2 | the task gone; the lead's battle struct holds the new Pokémon (species, personality value, HP) 4.0 s later; the menu at 8.1 s |

One touch each, once.

**The party list's slots (launch 6).** Opened from the menu with `S.215.175.5` (POKéMON): `ctx.sel` 10 and the party list's task with state 1. The chosen slot is at arguments `+0x11` (u8, `[data + 0x00]` is the arguments), not at data `+0x207A`, which reads 1 on every Pokémon's page. Two columns, three rows, party order left to right and top to bottom:

| Slot | Touch | Seen |
|---|---|---|
| 0 | `S.64.22.5` | state 2, arguments `+0x11` 0 |
| 1 | `S.190.30.5` | state 2, 1 |
| 2 | `S.64.70.5` | state 2, 2 |
| 3 | `S.190.78.5` | state 2, 3 (Slowbro's page, the fourth in the party) |
| 4 | `S.64.118.5` | state 2, 4 |
| 5 | `S.190.126.5` | state 2, 5 |

Each landed in 0.65 s, and `S.238.172.5` (back) returned to state 1 in 0.65 s, 6 of 6; back from the list removed the task and `ctx.sel` read 1 again. The launch 5 touch at (190, 25) was slot 1.

The bot does nothing at the faint question today: `HgssBattleOrchestratorEvent` moves an "our Pokémon fainted" state to waiting.

**The lead fainting in the contest.** There is no question. The lead's HP read 0 9.6 s after the move touch, the faint messages went by with no press, the battle ended with outcome 2 at 27.3 s, and the player was on map 96 with script 10407 (judging) running 30 s after the touch, nothing caught. No blackout and no Pokémon Center. So in the contest a fainted lead ends the contest the same way the last ball failing does, and a shiny in that battle is gone.

### After a catch

The battle hands over to the field task `0x0206DBC1` (`Task_BugContest_PromptSwapPokemon`) and the sub-app whose init is `0x021E5901` (overlay 111, not decompiled): "Caught BEEDRILL!" on a full screen.

| Press | Sent when | Landed when (seen) |
|---|---|---|
| `H.A.4` | the app's work (`[app + 0x1C]`) `+0x30` reads 2 and no printer is left | work `+0x30` 3 at 0.1 s; the app's state 1; field at 1.9 s, contest `caught` 1 |

The value 2 at work `+0x30` was stable for 5 minutes at the message; what its other values mean was not read (no source). One run.

### Ending by Retire

| Press | Sent when | Landed when (seen) |
|---|---|---|
| `H.X.4` | field free | task `0x0203BEF1` (the start menu), 0.05 s |
| `S.43.40.5` (RETIRE, top left) | the menu task up (1 s after; not swept) | task `0x0203FF45`, script 10404, 1.7 s |
| `H.A.4` (Yes) | native `0x020477C1` | the native changes, 1.07 s; map 96 at (46, 50) 2.7 s later |

### Judging (map 96, starts by itself)

Script 10407. 16 or 17 messages at `0x021EF349`, each taken by one `H.A.4`; three fanfares at `0x02049331` (1.6, 3.2 and 3.7 s, nothing pressed); with a catch, the nickname Yes/No at `0x020477C1`, answered `H.B.4` (No), and the message that the Pokémon went to the PC. It ends with flag `0xAA7` 1, flag `0x996` 0 (from the warp), `[FS + 0x118]` 0 and the field free at (46, 50).

| Run | Presses | From the first read to the field free |
|---|---|---|
| Time up, with a catch | 19 | 46.3 s |
| Retire, nothing caught | 18 (from the RETIRE touch) | 44.3 s |

### The refusal

Talking to the guard with flag `0xAA7` set: one message, then `ScrCmd_WaitButton` (`0x02041075`), field free. 3 presses, 3.4 s, no Yes/No.

## Checks before the auto-catch build (2027-01-01)

Made for task [#1585](https://github.com/ppicinic/ShinyBotHunter/issues/1585) on five more launches, each on a grant from the Emulator gate. Reads and the touches of the tables above, no bot code. Rig: this spike's scripts, copied to `qa-runs/20270101-auto-catch-probe/` in the worktree `D:\Code\ShinyBotHunter-auto-catch`.

| Launch | ROM | Save |
|---|---|---|
| 7 | HeartGold, as above | launch 4's save with the lead holding Leftovers and Rain Dance and Sunny Day as its third and fourth move (rig cheat) |
| 8 | SoulSilver (`POKEMON SS`, `IPGE`, revision 0, SHA-1 `4a89193e…`) | a copy of `hgss/qa-ss-route30-catch.SaveRAM`, five in the party |
| 9 | HeartGold | a copy of `hgss/qa-fishing-old.SaveRAM`, clock 21:00, the Old Rod written into the registered slot (rig cheat) |
| 10, 11 | HeartGold | launch 6's `hg-bug-gate35-balls9.SaveRAM` |

**SoulSilver uses the same addresses**: the task queue, the bag and party list functions, the bag's and the party list's fields, both battlers and every read in the next table. The touches on BAG, POKé BALLS, back and POKéMON landed the same way.

| Read | Where | Seen |
|---|---|---|
| Task queue limit and count | queue `+0x00`, `+0x02` (u16) | 160; 17 to 30 tasks |
| The tasks' array | pointer at queue `+0x24`, `0x1C` bytes each | the queue's address + `0x2B4`; every task of the linked list is an entry of it, and the entries with a function other than 0 are the same set, at the menu, with the bag open and with the party list open |
| Terrain | `BattleSystem + 0x2400` | 2 in grass, both games; 7 in a rod battle |
| The battle's time | `BattleSystem + 0x2410` | 1 at 10:00, both games; 3 at 21:00 |
| Fishing | `BattleSystem + 0x2478`, bit 3 | 0 in a grass battle, 1 in a rod battle |
| Weather | `BattleContext + 0x180` | 0; `0x1` after Rain Dance; `0x10` after Sunny Day |
| The battle's Pokédex | `[BattleSystem + 0x60]`: magic `0xBEEFCAFE`, caught bits from `+0x04`, bit species - 1 | the same bits as the save's Pokédex, both games |
| Types, ability, held item | battle struct `+0x24` and `+0x25`, `+0x27`, `+0x78` (u16) | Typhlosion 10, 10, 66 and 234; Pidgey 0, 2, 77; Drowzee 14, 14, 108 |
| Live stats | battle struct `+0x02` to `+0x0A` (u16): Attack, Defense, Speed, Sp. Atk, Sp. Def | 93, 68, 114, 104, 69 for the Typhlosion and, on SoulSilver, 19, 18, 14, 14, 14 for a Sentret, as their saves have them |
| Stat stages | battle struct `+0x18`, eight bytes | 6 each; no change of a stage was met |

- **Transform.** A wild Ditto's battle struct reads the copied species (157), types and ability after its Transform, and keeps its own HP (30 of 30). The foe's own Pokémon data still says Ditto.
- **A move the game refuses.** The touch on a move with no PP, or on one the wild Drowzee had Disabled, gives `ctx.sel` 15 and a message, and 2.0 s later `ctx.sel` 4, the move list, with no press. `S.128.175.5` on the move list goes back to the menu (`ctx.sel` 1) in 0.3 s, once.
- **The faint question's party list** holds the chosen slot at the same place, arguments `+0x11`: 0 when it opens, 3 after the touch on slot 3, while data `+0x207A` read 1. SHIFT then sent that Pokémon out.
- **A catch with a free party slot** (SoulSilver, Pidgey, already in the Pokédex): the getter ran to 16, 17, 19; after the No, 22, 33 and the field 1.3 s after the touch. State 25 did not come, and the party went from five to six. Script file 11 stayed through every state.
- **Switching from the menu.** POKéMON, a place in the list, SHIFT (`S.128.105.5`): the list is gone 1.2 to 1.9 s after SHIFT, the new Pokémon is in the battle struct at 5.2 to 5.9 s and the menu back at 12 to 15 s; 4 switches, the last three in one battle (on launch 10 the wild Abra used Teleport in the same turn).
- **The list's order.** Six bytes at the party list's arguments `+0x2C` give the party slot at each place: 0 1 2 3 4 5, then 3 1 2 0 4 5 after the first switch (place 3), 1 3 2 0 4 5 after the second (place 1), 0 3 2 1 4 5 after the third (place 3). The chosen slot at `+0x11` is the place touched, not the party slot. The battle party itself never changed order.
- **Ball slot 5** is `S.190.130.5` (slot 5 at arguments `+0x29`, the Net Ball), once. That throw caught a species not in the Pokédex: the getter's states to 13 all came with script file 11.
- **An A at the Pokédex page can be lost.** On launch 11 `H.A.4` sent 0.6 s after the getter read 13 was not taken: it still read 13 twenty seconds later, when the run ended. Launch 5's, 0.5 s after, were taken. So the press is sent again while the state is 13; the first moment the page takes input was not swept.
- "Use next Pokémon" at the faint question opened the list (its state 1) 1.2 s after the touch. That touch was sent 1.5 s and more after script file 231 appeared; when the question first takes input was not swept. Script 231 runs on for about 4 s after the new Pokémon is in the battle struct.
- Not seen: the terrain and the time value in a cave, the time value after midnight.

## Checks before the contest build (2027-01-02)

Made for epic [#1621](https://github.com/ppicinic/ShinyBotHunter/issues/1621), on a grant from the Emulator gate. Rig: this spike's scripts in `qa-runs/20270102-bug-contest-probe/` of the worktree `D:\Code\ShinyBotHunter-bug-contest`. Launch 12: HeartGold, `hg-bug-gate35-fs.SaveRAM`, the clock at Saturday 2027-01-02 10:00. The save stands at (25, 4); one step Up and a turn Left reach the guard's tile.

| Run | Times | Result |
|---|---|---|
| Enter on a Saturday, every press gated | 3 | 18 presses each, 30.1, 31.7 and 30.1 s; the contest's weekday 6, table 0, 20 balls |
| The walk from (40, 86) to (50, 60) | 1 | 7.1 s, by way of (48, 76) |
| A soft reset inside the contest, on the field | 1 | the field after 16.7 s at (25, 4), no contest, flags `0x996` and `0xAA7` 0; the guard took the next entry |
| Time up (the minutes set to 19 in RAM, a rig cheat) | 1 | script 10400 with one context at `0x021EF349` 25 s later; its first message stood unchanged for 8 s with nothing pressed |
| A soft reset at that message | 1 | as the first reset; the guard took the next entry |

Launch 13: SoulSilver (`IPGE`, as launch 8), a copy of `hgss/qa-ss-phone-stones.SaveRAM` standing in Goldenrod at (358, 382), the clock at Tuesday 2027-01-05 10:00.

| Run | Times | Result |
|---|---|---|
| Goldenrod to the guard's tile, by way of Route 35 | 1 | 52 s, no wild battle |
| The in-game save at the guard | 1 | the save counter (`HgssPointerService.SaveCounterOffset`) 50 to 51; the reset came back to (25, 3) |
| Enter | 2 | 18 presses each, 30.1 s both; weekday 2, table 0, 20 balls |
| One battle fled, then a soft reset on the field | 1 | menu 13.7 s, field 5.7 s after the first touch; the reset 17.1 s |
| A catch (the wild Pokémon's HP set to 1 and asleep in RAM, a rig cheat) | 1 | the first ball; the Pokédex page; "Caught!" |

Launches 14 and 15: HeartGold, `hg-bug-gate35-fs.SaveRAM`, flag `0xAA7` (done today) set in RAM at the guard (a rig cheat; judging sets it in play) and then saved in-game.

| Run | Times | Result |
|---|---|---|
| The flag over midnight, standing on the field from Tuesday 23:58 | 1 | 1 until the clock read Wednesday 00:00:00, then 0 in the same read |
| The save with the flag set, made on Tuesday, loaded on Thursday 10:00 | 1 | 0 at the first read on the field; the guard took the entry, weekday 4 |

Launch 16: HeartGold, `hg-bug-gate35-fs.SaveRAM`, the clock at Tuesday 2027-01-12 10:00. Rig cheats, in RAM: the contest's own generator call patched to the shiny one (`0x02247F1E` `2301` to `682B`, `0x02247F22` `FD7A` to `FCF6`, read as those originals on the field inside the contest), and the balls, the minutes and the first row of the contest's table written right after the entry.

| Run | Times | Result |
|---|---|---|
| The patch and the row decide the Pokémon | 2 | a shiny Beldum Lv 15, a shiny Kakuna Lv 10, as written |
| The last ball failing on a shiny (1 ball, Beldum at full HP) | 1 | script 10407 (judging) 17.4 s after the ball; a soft reset there: the field after 16.7 s, the daily flag 0 |
| A shiny caught (Kakuna at 1 HP and asleep, a rig cheat) | 1 | the Pokédex page, "Caught!", the field, caught bit 1 |
| `H.X.4` on that field, then RETIRE as soon as the start menu is idle (state 3) | 1 | idle 0.1 s after the X; script 10404 0.3 s after the touch |
| Retire and judging with a shiny, B at the nickname | 1 | 18 presses, 46.9 s; flag `0xAA7` 1, the field free at (46, 50) of map 96 |
| The in-game save where judging ends, (46, 50) | 1 | taken; the field free again |
| The walk to the gatehouse: to (40, 85), then Down through the south door | 1 | 20 s, no battle; the gatehouse at (25, 3) |
| The in-game save in the gatehouse | 1 | taken |
| The gatehouse's south door (from (25, 10), Down) to the Route 35 anchor (373, 269) | 1 | no trainer; one wild battle |

- **The patch does not outlive a soft reset**: both sites read the originals again, since the overlay is loaded anew. A BizHawk cheat writes them every frame.

- **SoulSilver uses the same addresses** for the contest, its flags, the script reads, the battle and the "Caught!" screen (init `0x021E5901`, work value 2, unchanged for 3 s; 3 at 0.2 s after the A; the field at 1.5 s).
- **The contest's caught bit is set only once the "Caught!" screen is left**: 0 on the screen, 1 on the field after it.
- **The save's National Dex byte** is at save data `+0x15FF` (`Pokedex.nationalDex`, the game's code): 0 on both games' saves here, neither of which has it. A save with it was not read in RAM.
- **The map id changes before the warp ends.** The reads give map 487 with the gatehouse's tile (25, 2), then (0, -1), for about 3 s, with the contest and flag `0x996` already set. Being inside is the free field on map 487, not the contest existing.

## The parked battle

The owner's question: is a parked shiny lost when the contest's time runs out?

The contest began at 10:05 on the in-game clock. At 10:12, `elapsed_time` 6, a battle started. 14 Sport Balls were thrown; the 14th caught at about 10:17 and the battle stood at the Pokédex page with no press until 10:27:34, 22 minutes after the start.

| Seen | Value |
|---|---|
| The battle while the clock passed 10:25 | unchanged: app state 9, the getter's state 13, no task or script started |
| `elapsed_time` in the battle | 6 throughout |
| After the A at 10:27:34 | the catch was stored: "Caught BEEDRILL!", `caught` 1 |
| First field frame | `elapsed_time` 22, field free for 0.7 s |
| Then | script 10400 ("time's up") started by itself, one message, the warp, judging |
| At judging | the nickname question came, so the game counted a catch; one more message followed the No (with six in the party the code sends the catch to the PC; the text was not read) |

So a battle the bot parks in is safe for as long as it stays in the battle, before or after the ball. What cannot be done after it is anything on the field: the contest ends at once. The Pokémon is the player's only when judging has run, and it is on the save only after an in-game save outside the contest. The in-game save after judging was not run.

A shiny parked before the catch was not run as such; the battle that was held had its catch stored after the 20 minutes had passed.

## One cycle, timed

Pacing two tiles up and down in the grass at (50, 58) to (50, 60), B held, lead Typhlosion level 41 with a follower, text speed as saved.

| Part | Seen, 12 cycles |
|---|---|
| Steps to the battle | 1.7 s (1.0 to 3.7) |
| Battle start to the menu | 14.1 s (13.7 to 14.9) |
| RUN to the field free | 5.5 to 5.6 s |
| Whole cycle | 21.4 s: 12 encounters in 256.7 s |

| A contest day | Time | Encounters |
|---|---|---|
| Enter | 29 to 30 s | |
| 20 minutes of flee cycles | 20 min | about 56 |
| Judging | 44 to 46 s | |
| Or: soft reset and enter again | 49.7 s (17.6 s to the field, 30.1 s the guard) | |

With the reset, a contest day gives about 56 encounters in every 21 minutes, 160 an hour, for as long as the day lasts. Without it, 56 encounters on each of three days a week.

The walk from the entrance at (40, 86) to the grass at (50, 61) was 6.7 s. The park is bot map 420 (header 487) in `maps.bin`, with 815 grass tiles; the milestone generator leaves it out (`HgssMilestoneProcessor.cs`, a non-goal of the plans spec).

## The soft reset

Run once: after a judged contest (flag `0xAA7` 1), `H.Start.8:H.Select.8:H.L.8:H.R.8` (the bot's `SoftResetHeld`), A through the title and Continue on a timer, the field at (25, 4) of map 102 after 17.6 s with flag `0xAA7` 0. The guard took the entry again. The Beedrill of the contest before was gone with the reset, as anything not saved is.

The save the reset returns to was made in the gatehouse with the start menu's Save, before the first entry. A reset inside a contest was not run; the code has nothing that would make it differ (the contest is on the heap, never on the save).

## Midnight

Launch 3 entered a contest on Tuesday at 23:44:49 and fled 45 encounters until 00:01:46 (22 s each, the same pace as launch 2).

| Seen | Value |
|---|---|
| The live clock at encounter 41, 00:00:17 | weekday 3 (Wednesday) |
| The contest | went on: weekday 2, the same table, `elapsed_time` 14, then 15, flag `0x996` 1 |
| Retire at 00:01:46 and judging | 18 presses; flag `0xAA7` 1 at 00:02:32, on Wednesday |
| After a soft reset to the gatehouse save, 00:03 on Wednesday | flag `0xAA7` 0 (the save's); the Thursday save's guard still at (24, 3) |
| Talking to him | two messages and `WaitButton`, 4 presses, 5.2 s, no Yes/No |
| After walking into the park and back | flags `0x1C3` 0 and `0x1C4` 1, the guard at (21, 4) |

So a contest entered before midnight runs its full 20 minutes into the next day, on the day's table it was entered with. The gatehouse only moves its guard when the map is loaded; the weekday check itself is in his script and is made when he is talked to.

The save's clock here ran backwards (saved Thursday 2026-12-31, loaded on Tuesday 2026-12-29). The game then takes the earlier date as the save's (`sub_02055450`, read); nothing else was seen to change, and no clock penalty was looked for.

## For the spec

- **A plan step.** A plan rule already has weekdays; its steps are Wild Encounter, Static Encounter and Wait (`HuntPlan.StepActions`). The contest needs a step of its own, or a Wild Encounter that knows how to get in and out.
- **The plan is asked at each decision.** Inside a contest the hunt cannot walk away: leaving is Retire and judging, 45 s, and it uses up the day unless the hunt resets.
- **Midnight.** The contest keeps the weekday it was entered on and is not ended by the day changing (seen). A plan that asks the clock at each decision would pick another step at 00:00 while up to 20 minutes of the contest are left.
- **The script reader** must read the running context (above) before any of this can be pressed.
- **The table a hunt shows** depends on the National Dex flag and the weekday; the contest's own table in RAM is the truth once inside.
- **The other gatehouse** (Route 36, map 104) has the same script with its own walk; it was not run.
- **Getting there.** From the owner's current save the park is a story walk away (Cut in Ilex Forest, a Pokémon that knows it is in his PC).

## Decisions

Decided by the owner on 2026-12-31:

1. The hunt soft resets to a save made outside the contest and enters again, for the whole contest day.
2. Once a catch is made on a contest day, the plan goes back to its base rule for the rest of that day.
3. A second catch and its swap choice are not handled.
4. On a shiny the bot catches it by itself, because the 20 Sport Balls are all there is. His lead will know a sleep move or False Swipe and the bot uses it before throwing. The bot has no catching code today: a shiny parks and he catches by hand.
5. After the catch the bot stops on the field and sends nothing more. The owner does Retire, judging and the save in the gatehouse by hand. The contest's start menu has no Save (seen), so the caught Pokémon is in RAM only until he has saved.

6. Auto-catch picks its move with the bot's Smogon damage service: any attack that cannot faint the wild Pokémon even with a critical hit may be used, False Swipe first. After that a sleep or paralysis move. A sleep move that can miss, such as Hypnosis, is to be supported: the turn is judged by the wild Pokémon's status read, not by the move having been chosen.

7. The heal check comes before entering the contest, not inside the catch: after a caught shiny the owner's save carries the PP the catch spent, and the next contest day starts from it. The check belongs to the hunt that enters, so that auto-catch can later be added to other wild hunts without carrying a heal of its own. The nearest Pokémon Center is Goldenrod's; the walk from Goldenrod to the Route 35 gatehouse was made on launch 2, the walk back and the heal were not run.

8. Auto-catch may switch Pokémon, in this order of roles: a safe damage dealer, then the False Swipe user, then the status user, sleep before paralysis. The bot has a gated switch today (the switch macros, confirmed by the active battler's personality value). In the contest there is nothing to switch to: the guard holds every Pokémon but the lead (the game's code; the flag for it read 1 inside the contest), so there the lead does every role it has a move for.

9. Auto-catch skips False Swipe on a wild Pokémon that is immune to it (Ghost types) and goes on to the next role. No contest table holds a Ghost type, so this matters only when auto-catch reaches other hunts.

10. Auto-catch does no damage to a wild Pokémon that knows a recoil move, Explosion or Self-Destruct, since at low HP it would faint itself; it goes straight to the status role and the ball. The wild Pokémon's four moves are in its battle struct (`moves` at `+0x0C`, the game's code; read on launch 4). Which contest species know such a move at their levels was not checked.

11. Two features, two specs, in this order: auto-catch first (decisions 4, 6, 8, 9 and 10), then the Bug-Catching Contest, which uses it. Auto-catch is built as a broad feature for wild hunts, not shaped by the contest: its rules (immunity, recoil, Explosion, switching) stand whether or not a contest species ever triggers them. Decision 10 is about the wild Pokémon's moves. The contest hunt never tries to switch: it runs auto-catch with the lead alone, and a role the lead has no move for is skipped.

12. The throw differs by caller. In the contest the one BALL button throws a Sport Ball (the touch and its states were seen, see The battle). Elsewhere auto-catch throws the best ball in the bag that is not a Master Ball. "Best" is computed: the real catch rate of each ball the bag holds, for this wild Pokémon in this battle (its HP and status, the turn, the time of day and place, whether the species is already caught), and the highest is thrown. The battle's bag screen, its ball pocket and the press that uses a ball were not run by this spike and need their own research for the auto-catch spec.

13. Running out of Sport Balls on a shiny is a missed shiny: the bot soft resets and the contest day goes on. The encounter stays recorded as a shiny that was not caught.

14. The hunt uses the Route 35 gatehouse, the one every launch of this spike ran.

Launch 4 found the reads decision 4 needs (see The battle reads for auto-catch). Launch 5 found the rest for decision 12 and for decisions 6 and 8: the battle's bag screen, a paralysis move, a move that misses, and what the battle does when the lead faints (see The battle bag, the catch and the faint).

Decided by the owner on 2027-01-01, on what launch 5 found:

15. The heal check before entering the contest (decision 7) covers the lead's HP as well as its PP, since a fainted lead ends the contest and loses the shiny.
16. **Replaced by decision 22.** Outside the contest, when the lead faints and the game asks "Use next Pokémon?", auto-catch does not answer: the hunt parks for the owner.
17. The nickname question after a catch is always answered No.

Decided by the owner on 2027-01-01, on the two draft specs:

18. Auto-catch is switched on by a tick box on Wild Encounter.
19. After an auto-catch in a wild hunt the hunt goes on: record, save, carry on.
20. After a shiny is lost in a wild hunt the hunt goes on.
21. A status move is tried for as long as the wild Pokémon has no status, with no count, unless it is immune.
22. When the active Pokémon is in danger, throwing only is fine. When it faints, the bot switches to the tankiest Pokémon left. This replaces decision 16.
23. A wild Pokémon that knows Teleport, Roar, Whirlwind, Memento, Healing Wish or Perish Song parks the hunt.
24. The ball pocket's second page is to be spiked, not left out.
25. The National Dex tables are not needed for now.
26. The contest hunt walks to the gatehouse.
27. The contest's milestones come from the game's data, not made by hand, one for each contest day.
28. The heal check has a threshold for HP and one for PP, both higher than training's.
29. The bot makes the gatehouse save itself.
30. The tankiest Pokémon is the one that loses the smallest share of its current HP to the wild Pokémon's strongest move.
31. The heal thresholds: the lead below half its HP, or False Swipe or the status move below half its PP.

Both earlier questions are answered by decisions 25 and 26.

## Files in the run folder

`ShinyBotHunter.Qa/dashboard/qa-runs/20261231-bug-contest-spike/` (gitignored):

| File | What it did |
|---|---|
| `launch.ps1`, `close.ps1`, `mkconfig.py`, `config.ini`, `config-tue.ini` | the rig: launch on 20620/20621, close by the window, the config copies and their clocks |
| `hg.py`, `st.py`, `nav.py`, `walk.py`, `maps.py`, `boot.py`, `shot.ps1` | the earlier spikes' probe, walker and screenshot, on this rig's ports |
| `bc.py` | the contest probe: the contest block, flags and vars, the script contexts, the battle, the watchers |
| `scr.py` | the gated script driver: A at an arrow, the answer at the menu native, A at WaitButton, each confirmed |
| `loop.py` | the flee cycle and its timing |
| `topark.py` | Goldenrod to the gatehouse |
| `enter1.log`, `loop1.log`, `catch1.log`, `catch2.log`, `park1.log`, `park2.log`, `judge1.log`, `retire1.log` | launch 2's runs, state by state |
| `run3.py`, `run3.log`, `wed.log` | launch 3: the contest across midnight, and Wednesday at the guard |
| `party.py`, `mksave.py` | decode a save's party offline; write launch 4's save with the lead's moves changed, both save blocks' checksums redone |
| `b4.py`, `r4a.py` to `r4f.py`, `r4a.log`, `fight1.log`, `ballsout.log` | launch 4: both battlers' reads, the gated move choice and throw, the Caterpie battle, the two last-ball passes |
| `b5.py`, `after.py`, `miss.log`, `faint-contest.log` | launch 5: the task-list walk to the bag and the party list, the gated bag touches, the presses after a catch, the Hypnosis battles, the faint in the contest |
| `mksave2.py`, `r6.py`, `page2.log`, `saves/hg-bug-gate35-balls9.SaveRAM` | launch 6: the save with nine kinds of ball, the page arrows, the party list's slots |
| `saves/hg-bug-gate35-fs.SaveRAM` | the save of launches 4 and 5 (SHA-1 `cf66b047…`) |
| `saves/hg-owner.SaveRAM`, `saves/hg-gina-alan-goldenrod.SaveRAM`, `saves/hg-bug-gate35-thu.SaveRAM` | the owner's save, the Goldenrod save, and the save made at (25, 4) of the gatehouse on Thursday 10:02 (SHA-1 `70228e83…`) |
| `shots/` | screenshots: the battle menu, the catch screen, the contest's start menu |
