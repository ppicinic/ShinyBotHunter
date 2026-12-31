# Spec: wild shiny hunting in Diamond and Pearl

Status: Approved by the owner on 2026-12-28 ("Go ahead: the spec is approved"). Implemented on 2026-12-29 (epic #1443) and merged to `main` the same day with PR #1512. See "Evidence", "What diverged" and "Not verified".
Last updated: 2026-12-31
Owner: Phil
Related: [research: the spike](../research/dp-wild-hunt.md) (the source for every address, timing and count here), [research: the starter hunt](../research/dppt-starter.md), [RS wild encounter spec](rs-wild-encounter.md) (the model for opening the shared hunt to another game), [milestone evolution coverage](milestone-evolution-coverage.md) (gender rows), [game profile spec](game-profile.md), [game session spec](game-session.md) (the "repeat until" list), the decision [Hunts act as a human would](../decisions/global.md), AGENTS rule 16. Follow-up epics: #28 (pathfinder gaps; the Diamond and Pearl ones this spec leaves open are listed in its comment of 2026-12-28) and, on hold, #1440 (resync saved milestones with regenerated data).

## Summary

Diamond and Pearl bots get the existing **Wild Encounter** action with Spin and Run, the same targets as HGSS (a milestone, or any shiny), and a walk to the milestone's anchor. Three pieces, in the owner's words:

1. **The milestone creator** for Diamond and Pearl, with the modes LivingDex (male sprites), LivingDex (female sprites) and Version Exclusive.
2. **Pathfinding**, basic: enough to walk to a milestone's anchor.
3. **Run and Spin**, with B held for Run.

The spike ran both hunts on the owner's Diamond save and on Pearl: 37 whole cycles, about 23.5 s each at normal speed, one press per battle (the Run touch), no missed encounter. **Corrected 2026-12-29 by the owner ("Yes, both", #1513):** the bot also presses B through the battle's opening and after Run, which saves about 4.6 s a cycle in the replays (FR-5, FR-6). Every address is the same on both games. It decoded the map, warp and encounter data and walked a planned route through a town and a door.

It is built by reuse, as the Ruby and Sapphire hunt was: the same orchestrator, Spin and Run events, targets, log, Discord alert and Resume. Diamond and Pearl supply addresses, macros, a battle event, a navigator and generated data; the walk runs on the HGSS graph and tile search. Platinum shares the DPPt profile code and stays as it is: every new capability is declared for `GameFlavor.DP` only.

## Goals

- G1: Wild Encounter on Diamond and Pearl from the dashboard, with Milestone, Target Type and Encounter Type (Spin, Run).
- G2: every press is confirmed by the byte it changes, and every wait ends in a state, a cancel or a named timeout (rule 16). No new "repeat until" site. **Corrected 2026-12-29 by the owner ("Yes, both", #1513):** two new sites, B until the battle menu and B after Run until the free field, both on the declared list in the [game session spec](game-session.md).
- G3: milestones for every Diamond and Pearl location with land, surf or rod encounters, generated from the game's own tables, with an anchor for each land location.
- G4: the bot walks from where it stands to the anchor, across the overworld and through doors.
- G5: no change to ApiHawk, and no change to what HGSS, RS and Platinum do.

## Non-goals

- Platinum. It gets its own spike when there is a Platinum save.
- Fighting, training, Pickup, healing, the walk to a Pokémon Center, chained encounters. **Corrected 2026-12-31 (epic #1548, [DPPt training](dppt-training.md)):** fighting, training, healing and that walk are built; Pickup and chained encounters are not.
- Catching: the operator catches the target, as on HGSS.
- Hunting by surfing or fishing. Their slots are in the milestones; no hunt uses them yet.
- Swarms, the Poké Radar, the GBA slot, honey trees, the Great Marsh, the Trophy Garden's daily species. None is in the generated data (see "Decided"). The Trophy Garden's own grass is.
- HMs and story flags in routes: no Cut, Surf, Rock Smash, Strength or Rock Climb, and no knowledge of which roads the story has opened.
- Routes that depend on story flags (epic #28), and avoiding a trainer's line of sight. The operator clears a route's trainers first.
- Handling a trainer's challenge, a Repel running out, poison, a failed escape or a double battle. The bot stops on each (FR-7); they wait for the saves in the follow-up list. **Corrected 2026-12-31 (epic #1548, [DPPt training](dppt-training.md)):** the bot passes the poison message, and stops at a trainer's challenge with a message of its own. The other three still stop it as here.
- Resyncing a saved milestone when the data is regenerated (#1440).

## Requirements

### Phase 1: the hunt

Usable alone: started on a grass or cave tile, target Any Shiny, hunting where the bot stands.

| ID | Requirement | Verified by |
|---|---|---|
| FR-1 | The DP profile declares `HasWildEncounters`; the Pt profile does not. The parts the profile's constructor requires: the existing `DpptStateReader`; a DP overworld reader (FR-2); a DP battle event (FR-5); `saveGame` as FR-8a; `rateInputs` returning no weekday, hour or Repel count; `closeRepelMessage` returning "not shown, no stop". `IsRepelMessage`, `IsTrainerChallenge` and `SeekLockHandOff` stay unset. Added 2026-12-28, found while planning #1447: `isPickupMember` answers nobody (the card's action list needs an answer), and training is refused. **Corrected 2026-12-31 (epic #1548, [DPPt training](dppt-training.md)):** training is on, `isPickupMember` is unset, which greys Pickup, `IsTrainerChallenge` is set, and `IsRepelMessage` and `closeRepelMessage` serve the poison message. | Profile test: DP lists Wild Encounter, Pt does not; HGSS and RS lists unchanged. |
| FR-2 | Overworld reader: map and tile from the location block (`[0x02106FAC] + 0xE44C`: i32 map, warp, x, z; the same location as `[FS + 0x1C]`, read through the member the state reader already uses), facing from the player's map object (`[[FS + 0x38] + 0x2C] + 0x28`: 0 up, 1 down, 2 left, 3 right). New members on `DpptPointerService` in the table's comment format. | Unit tests on `FakeMemoryClient` with the research doc's bytes. |
| FR-3 | Spin: the shared event with four DP registry macros, `SpinUp`, `SpinLeft`, `SpinDown`, `SpinRight`, each HGSS's text (a 3-frame tap, then 5 frames). After a battle the tile must be the start tile, or the bot stops. | Unit test: the four cached macros. QA: turns in order, tile unchanged. |
| FR-4 | Run: the shared event with a DP `RunHold` macro (`H.B.1`), joined to the first move with `:` and never released inside the macro string (ApiHawk applies a release when it parses the string). The watched addresses are the two position statics the starter hunt uses. | Unit test: the Run macro string. QA: the player runs (8 frames a tile). |
| FR-5 | The battle event, from the field leaving free to `BattleComplete` or Waiting. It sends nothing until the battle menu reads (battle application, state 9, command 5, menu 1): the opening needs no press, also when the Pokémon is shiny (116 frames longer). **Corrected 2026-12-29 by the owner ("Yes, both", #1513):** it presses B, 2 frames in 4 (`MashB`), until the menu reads, which brings the menu 138 to 140 frames sooner. The presses are cleared and their end awaited before the Pokémon is read. At the menu it reads the wild Pokémon from the battle's setup block (`[[APP + 0x18] + 8] + 8`, 236 bytes) with the Gen 4 parser, read again until its checksum passes or 2 s pass, then logs it and asks the target through the method HGSS and RS call. Read at the menu, not earlier (owner, 2026-12-28). | Unit tests with scripted snapshots. QA: one encounter row per battle. |
| FR-6 | Fleeing: one touch on RUN (`S.128.170.3`), 20 frames after the menu was first read. The menu takes a touch from frame 18 on and a 1-frame touch is unreliable (single-frame sweep, 4 battles of 4). The touch is confirmed by the menu byte leaving 1. If it still reads 1 after 1 s the touch was dropped and is sent once more; a second failure stops the bot. The battle is over when the field is free (348 frames after the touch). **Corrected 2026-12-29 by the owner ("Yes, both", #1513):** once the touch is taken, and not before, B is pressed in the same way until the field is free or the battle menu is back; the field is free 138 frames sooner. | Unit tests: taken, dropped then taken, dropped twice. QA log names the byte each touch answered. |
| FR-7 | Anything else stops the bot with what it read, and presses nothing more: a battle whose setup flags are not 0 or whose wild party is not one Pokémon; a menu that comes back after the Run touch was taken (a failed escape); a field that is locked with no battle. The last is the shared loop's existing stop ("Something other than a wild battle started.", after 15 s). **Corrected 2026-12-29 by the owner ("Yes, both", #1513):** the B after Run also passes the messages of an escape that failed. The menu that comes back still stops the hunt. If the lead faints, B answers "Use next POKéMON?" with no, and the battle can end in the free field; if the whole party faints, B passes the blackout, and the hunt finds the player off its tile or line and stops, or a walk plans again from there. The Pokémon in front is logged and not a target, so nothing is lost. None of these was met on the emulator; the follow-up is #1514. **Corrected 2026-12-31 (epic #1548, [DPPt training](dppt-training.md)):** a trainer's challenge parks before any press with a message naming the place, and the poison message on a Run hunt or a walk is closed and the hunt goes on. The B after Run is pressed in a hunt without training only. | Unit tests per stop. |
| FR-7a | On Diamond and Pearl a hunt that parks outside a battle sends one Discord message that names the copy, what was seen and what to do (owner, 2026-12-28: "Send a message"). That is the four stops of the seek (moved while turning, off the run line, the field not ready, something other than a wild battle) and, in phase 2, the navigator's own. HGSS and RS send what they send today. | Unit tests: one message per stop; HGSS and RS unchanged. |
| FR-8 | A target parks at the battle menu with the Discord alert and no input, as on HGSS. Resume records the catch (party and boxes) and saves through `saveGame`; a save that is not confirmed stays parked and can be resumed again. | Unit test on the seam. QA `dp-wild-shiny` with a cheat-made shiny: found, alerted, parked with nothing pressed; `dp-save-ordinary` and `dp-save-big`: caught by hand, Resume, recorded, saved. |
| FR-8a | `saveGame` is the starter hunt's save step: X, the cursor to SAVE one checked press at a time (SAVE is found in the menu's item list; fifth of seven in mid-game), the shipped `SaveGame` macro, the free field, then the general block's (save, block) counters risen in the file. **Both saves must pass**: the ordinary one (about 10.8 s) and "Saving a lot of data" (about 19.1 s, after any box change, so after a catch with a full party). The wait for the free field after the macro gets a stale time of 30 s, since the big save holds one state for about 13.6 s and today's 10 s would fail it while the game is still writing. The starter hunt's own waits do not change. | Unit tests with scripted snapshots for both lengths. QA `dp-save-ordinary` (after a catch into the party) and `dp-save-big` (after a catch with a full party, or a PC deposit), each proving the counters in the file. |

### Phase 2: maps, the graph and the walk

Built on the HGSS pathfinding, with a generated graph and its weights (owner, 2026-12-28: "Pathfinding should cover the autogen weights of warps like in HGSS").

| ID | Requirement | Verified by |
|---|---|---|
| FR-9 | `--generatemapdatadp <pokediamondDir> <outputDir>` writes `Data/DP/` in the HGSS format: `maps.bin`, `graph.bin`, the game-id lookup, `map-names.json`. Its input is the decompilation alone, which holds the matrices, land chunks and event files as extracted files and the header table as source. | Generator tests on a small fixture: Route 201's rows around (150, 844), Sandgem Town's five doors, the Pokémon Center's exit. |
| FR-10 | Map ids. Maps that share a matrix with a header for each chunk (the overworld is the largest) are one grid in the game's own coordinates, under one bot map id; every other map is its own grid. The lookup gives the bot map for each game id. No hand-made zone list. **Changed 2026-12-29 by the owner:** the overworld is split into continuous maps, as he split HGSS's: game maps a player can walk between without a warp are one, and a warp between them makes them different ones. The generator works them out, with every HM counted as passable (#1491). | Generator test; unit test on the lookup. |
| FR-11 | Tile kinds from the behaviour byte and the blocked bit, using the HGSS kinds: open, blocked, grass (`0x02`, `0x03`), water, the three ledges, warps. Cave floor (`0x08`) is open ground with its own kind for anchors (FR-17). Snow, mud, ice, bike bridges and Rock Climb tiles are blocked in this version. | Generator test with one tile of each. |
| FR-12 | The graph, as HGSS builds it: a node for each end of a warp pair, an edge across the pair at the HGSS warp cost, and an edge between every two nodes of a map weighted by the tile search's cost between them. A node's tile is where the player stands after the warp, by the landings the spike saw: one tile south of a door (`0x69`), on a mat (`0x65`), on a stair tile (`0x5E`, `0x5F`), one tile beside an escalator (`0x6A`), on a side entrance or exit (`0x62`, `0x63`, `0x6C`, `0x6D`, `0x6F`), one tile south of a north exit (`0x6E`), on a warp panel (`0x67`), one tile past a department store escalator (`0x6B`) on the side the player was moving to. A warp whose destination tile is any other kind is left out of the graph, and the generator lists what it left out. Pokémon Centers are marked from their header names. | Generator tests: door (177, 842) and mat (8, 12); the Pokémon Center's escalator pair; the house's stair pair; an unknown kind is listed and left out. |
| FR-13 | People, as the HGSS maps treat them (owner, 2026-12-28). A person with no event flag: the tile is blocked, unless it is a warp's own tile, which stays a warp (a trainer on the bridge above Wayward Cave's mouth stands on it in the data). A person who walks (an x or y range in the event): the tiles in that range are the walking-person kind, which the tile search prices high. A person with an event flag is left out of the map, as HGSS leaves out its `FLAG_HIDE…` people: the game shows such a person only while the flag is clear, and the map cannot know. Routes that depend on story flags are the open epic #28, not this feature. | Generator tests: a standing person, a walking person's range (Sandgem's (171, 854), range 2 by 0), a flagged person. |
| FR-14 | The DP profile declares `HasOverworldNavigation` with the maps, the graph, the pathfinding service and a DP navigator event. The navigator plans with the existing graph and tile search (no HM capability), and walks with the existing macro writer: one `M` per straight run, with `RunHold` joined, and the map check on every run that ends in a warp (anchor `0x02106FAC`, offset 2^32 − `0xE44C`, seen stopping the macro on Diamond and Pearl). A run into stairs, an escalator (`0x6A`) or a side exit (`0x62`, `0x63`, `0x6C`, `0x6D`, `0x6F`) aims one tile past the warp tile so the direction stays held; a north exit (`0x6E`), a panel (`0x67`) and a department store escalator (`0x6B`) warp on entering the tile; a mat is left by pressing Down on it. The macro writer gains the hold as an optional argument; HGSS passes none and its strings do not change. | Unit tests: the macro strings for a door, a mat, stairs; HGSS strings unchanged. QA `dp-walk`: Route 201 grass to the Sandgem Pokémon Center's second floor and back. |
| FR-15 | A step ends on a free field with both position fractions at `0x8000`; a warp ends on the map id, the free field and the landing tile. A wild battle during a walk is handed to FR-5 and FR-6 and the walk is planned again. A walk that makes no progress for 20 s parks with "Stuck walking to …" (corrected 2026-12-28: it read "a segment not finished in 20 s", but one segment can run from door to door for over a minute). No route parks with the reason. | Unit tests with scripted reads; QA walk through grass. |
| FR-16 | Planning time is a unit test on the generated data, written once pathfinding works (owner, 2026-12-28): a plan between the two farthest land anchors. If it is slow the task reports with the numbers; nothing is split up in advance. | The test. |

### Phase 3: milestones and modes

| ID | Requirement | Verified by |
|---|---|---|
| FR-17 | `--generatemilestonesdp <pokediamondDir> <outputDir>` writes `Data/DP/milestones.json.gz` for Diamond and for Pearl from the two sets of encounter files: land slots (12, with the two day and two night replacements as `Day` and `Night` conditions), surf, Old Rod, Good Rod and Super Rod. Swarm, Poké Radar and GBA-slot species are not written. Location names are the header's area name plus the floor or part, as on HGSS ("Mt. Coronet South 1F"); the area name alone would name 13 maps alike. | Generator tests: Route 201 is Starly and Bidoof at levels 2 to 3; the files read per kind match the research doc (142 land, 53 surf, 53 rods), and all but the Great Marsh's are written. |
| FR-18 | Each land location the walk can reach gets an anchor (corrected 2026-12-29: 45 of 86; at the others the hunt starts where the player stands, as the gaps on #28 are accepted. Solaceon Ruins and four Victory Road floors are left out by hand, since the walk cannot really reach them, and a run holds no tile with an object on it) by the HGSS rules: a left-right run before an up-down one, the longest stretch, nearest a Pokémon Center, Spin when no run fits, and a route there and back by the graph. Trainer sight is not excluded (non-goal). `LandTileKind` gives grass or cave floor for the location. | Generator test on Route 201 and one cave. |
| FR-19 | The DP profile loads these milestones and the three starters' static file, so the Milestone target and the walk to the anchor work on DP. | QA `dp-wild-milestone`: start away from the anchor, walk, hunt. |
| FR-20 | Modes on a Diamond or Pearl milestone, and only there: **LivingDex (male sprites)** is the existing Living Dex preset under that name. **LivingDex (female sprites)** is a new preset, Living Dex with Female in place of Male: every species' any-form row at its Living Dex amount, and for a species with two looks its Female row at the amount the same rule gives a female (Combee 2, for herself and Vespiquen), Male at 0. In both modes an evolution only one gender reaches is required, also when that is not the mode's gender: the any-form row counts a catch only where its gender can go, so two male Combee are 1 of 2 and three female Kirlia 2 of 3. **Version Exclusive** is the existing preset. Female Forms is not offered on DP. HGSS and RS keep their lists. | Unit tests per mode on Diamond and on Pearl; dashboard test on the list per game. |
| FR-21 | No mode adds a gender row to a one-look species (ruling of 2026-12-24, kept 2026-12-28). The `+ ♀` and `+ ♂` buttons work on a DP milestone: the row saves, counts a caught Pokémon of that gender, and shows its encounter counts. | Unit test on the count with a DP milestone; QA in the editor. |
| FR-22 | Version Exclusive on DP comes out of the generated slots: 9 species for Diamond and 10 for Pearl by land, time of day and water. | Unit test on the two lists. |
| FR-23 | Live encounter rates, as HGSS has them: a milestone's shares follow the time of day, a Repel with the level of the first party member that can battle (the Repel trick), and the lead's ability (Keen Eye, Intimidate and the others Diamond applies), read from the game before each encounter. Added by the owner on 2026-12-28: "make sure encounter rates are implemented and dynamic. they can be affected by time of day, repel trick, or keen eyes ability." It replaces `rateInputs` returning nothing in FR-1. The Repel's message is still not handled (FR-7): the owner uses the trick with Spin, and Spin takes no step, so the Repel does not run out (measured 2026-12-29; "you probably wont need to exit the text"). | Unit tests per rule against Diamond's own code; the clock and the Repel byte read on the emulator; QA in the counts window. |

## Phases and tasks

Three phases, each merged to the feature branch and usable alone. The file lists are on the issues.

1. **The hunt** (FR-1 to FR-8a).
2. **Maps, the graph and the walk** (FR-9 to FR-16).
3. **Milestones and modes** (FR-17 to FR-22).

| Task | What | Requirements | Needs |
|---|---|---|---|
| A1 #1444 | Addresses, overworld reader, macros | FR-2, macros of FR-3, FR-4, FR-6 | |
| A2 #1445 | The battle event | FR-5, FR-6, FR-7, FR-8 (parking) | A1 |
| A3 #1446 | Both saves | FR-8a, FR-8 (save) | |
| A4 #1447 | The hunt switched on | FR-1, FR-3, FR-4, FR-8 | A1, A2, A3, A6 |
| A5 #1468 | The card greys what Diamond and Pearl cannot do | FR-1 | A4 |
| A6 #1469 | Discord on the seek's stops | FR-7a | |
| A7 #1513 | B through the opening and after Run (added 2026-12-29) | FR-6 | A2 |
| B1 #1448 | The hold in the macro writer | FR-14 (shared) | |
| B2 #1449 | The map generator | FR-9, FR-10, FR-11, FR-13 | |
| B3 #1450 | The graph and its weights | FR-12 | B2 |
| B4 #1451 | The navigator | FR-14, FR-15, FR-7a | A2, B1 |
| B5 #1452 | The walk switched on, planning time | FR-14 (profile), FR-16 | A4, B3, B4 |
| B6 #1484 | Place names, one door, one cave's names | FR-7a, FR-14, FR-17 | B4 |
| B7 #1491 | The overworld split into continuous maps | FR-10, FR-16 | B6 |
| C1 #1453 | The milestone generator | FR-17 | B2 |
| C2 #1454 | Anchors, milestones switched on | FR-18, FR-19, FR-22 | B5, B6, C1 |
| C3 #1455 | The modes and the gender rows | FR-20, FR-21 | |
| C4 #1487 | Live encounter rates | FR-23 | C2 |
| Q1 #1456 | QA scenarios: the hunt and the saves | | A5 |
| Q2 #1457 | QA scenarios: the walk, the milestone, the rates | | Q1, C2, C3, C4 |
| Q4 #1507 | The Diamond cheat file under the name BizHawk looks for (added 2026-12-29) | FR-8 (QA) | Q1 |
| Q5 #1509 | The cheat hotkey without keyboard focus (added 2026-12-29) | FR-8 (QA) | Q4 |

Emulator QA runs once, on the feature tip: `dp-wild-spin`, `dp-wild-run`, `dp-wild-shiny`, `dp-save-ordinary`, `dp-save-big`, `dp-walk`, `dp-wild-milestone`, `dp-wild-rates`, on Diamond, and `dp-wild-spin` and the clock and Repel reads on Pearl. The QA save is a copy of the one the spike left: Route 201's grass, a level 6 Piplup and a level 2 Starly in the party, 14 Poké Balls (`../shinybothunterqasaves/dppt/d-route201.SaveRAM`). The guide gets a Wild Encounter page for Diamond and Pearl, as Ruby and Sapphire have, and the milestone editor page is brought up to date, in the same PRs.

## What is added, and why

- **Generators:** a DP map processor and a DP milestone processor with their two switches, because each game's files have their own layout (the HGSS and RS processors are the model).
- **Data:** `Data/DP/maps.bin`, `graph.bin`, `events.json.gz` (the warp tile and the direction to hold for each graph node, in the RS format), the game-id lookup, `map-names.json`, `milestones.json.gz`, and an empty `boulders.json`, which the map loader reads.
- **Macros:** `Macro/Configs/DP/` `SpinUp`, `SpinLeft`, `SpinDown`, `SpinRight`, `RunHold`, the Run touch, and `MashB` (2026-12-29, #1513).
- **Code under `Games/Dppt/`:** an overworld reader, a battle event, a navigator event; new `DpptPointerService` members.
- **Shared code touched:** the macro writer's optional hold; the save step's stale time as an argument; the greyed choices of the Wild Encounter card, which show the same on HGSS and RS; the seek's stops, which go to Discord on Diamond and Pearl only; an optional direction for the last step of a walk, which HGSS does not pass.
- **A goal preset:** LivingDex (female sprites).
- No package, project, config key, interface or new folder. No `SlotCondition` value.

## Decided

Owner, 2026-12-28, in his words where quoted:

- The modes are as FR-20 reads ("yes").
- "ruling stays. we still add +female button but it needs to be supported." (FR-21)
- "for now we can match like HGSS. have land, cave, surf, the rods prebaked." (FR-17)
- The wild Pokémon is read "at the menu". (FR-5)
- "if one touch checked then do a single frame sweep". Done; FR-6 is one checked touch.
- Pearl: "yes. make sure the memory address align." Done; they are the same.
- Unseen cases: "wait for a later save. make a list of saves you need to test as followups." The list is outside the repo at `D:\Code\_spike_notes\dp-wild-followup-saves.md`; the bot stops on each case until then (FR-7).
- "Saves should be tested deeper. There is the regular save and the saving a lot of data save. Both need to work." Tested; FR-8a.
- The warp landing rule: "This should be spiked". Spiked; FR-12.
- Planning time "can be tested after pathfinding is done in unit tests. Pathfinding should cover the autogen weights of warps like in HGSS". FR-12, FR-16.
- People: "a NPC spot is blocked. A story flag have a epic to improve this and have pathfinding with different storyflags. A walking NPC has the possible tiles it can walk on as a high cost." FR-13.
- An evolution only one gender reaches, asked with Combee and Vespiquen as the example: "if there are female one or male only evolutions opposite the gender sprite yes. it should be a requirement to have." The evolution count already requires it (`milestone-evolution-coverage.md`), so no preset gains a gender row on a one-look species. FR-20.
- The Trophy Garden and the Great Marsh, whose fixed species (Pichu and Pikachu; Marill, Azurill and Carvanha) are in no other land, surf or rod slot: "add trophy garden since that sounds earlier. great marsh needs a safari zone feature which we havent built in any game yet." So map 287 gets its milestone from its fixed slots, and maps 504 to 509 are left out.
- Milestone resync is a follow-up epic, on hold (#1440).

Asked on 2026-12-28 about the three choices below, the owner changed one: the **unseen warp kinds** go into the graph. The other two stay as written.

- They were spiked the same evening (research, "The other warp kinds"), so FR-12's rule stays: a landing is one that was seen. Still not seen, and left out: `0x60` (Pal Park) and warps to plain ground (League rooms, unused houses). None leads to a map with land encounters.
- Warps to the player's own map (22 Galactic panels, 8 in Mt. Coronet and Turnback Cave) are left out too, since the map check fires at once on them. On the places the walk cannot reach without HMs (73 of the 154 encounter maps have a way to a Pokémon Center and back, few of them from Sandgem) the owner said on 2026-12-28: "maybe thats fine. we'll add more later. and at some point ill probably invest heavily into fixing all pathfinding gaps for all 4 game flavors." The gaps are listed on epic #28.
- Wayward Cave's mouth, Route 206 (299, 611), is left out as well: it lies under the Cycling Road bridge, and on a map with no levels its node joined the bridge to the ground. It costs no route today; when the ground around it is opened (#28) it has to come back, since it leads to an encounter map.
- In the Old Chateau's hall (map 295) the tile (9, 4) is blocked by hand: the gallery above the door (9, 5) is 48 higher, and the flat map walked straight off it (#1484). Other places where the flat map crosses a lift or a bridge are gaps, listed on #28.
- Why it matters, counted from the decompilation's event files on 2026-12-28, ignoring HMs and blocked ground: of the 154 maps with wild encounters, 54 can be entered through the kinds seen so far, and 132 with every kind.

The three choices as they were put to him:

- **Swarms are left out of the data**, as HGSS leaves them out. They unlock only after the Hall of Fame and the National Dex (read from the Platinum source's script for the house in Sandgem Town; not seen on Diamond). An earlier draft wrote them into the file under a new condition that nothing used; that is code for a case the bot cannot reach yet. When swarms are wanted the generator is run again and they arrive as locations of their own, which needs no resync.
- **A flagged person is left out of the map** (FR-13), which is the HGSS rule. The spike saw both sides of it in Sandgem: the person on the lab's door tile (flag 437) was gone, so blocking flagged people would cut the lab off; the person in front of the Pokémon Center's right-hand escalator (flag 605) was there, so a route through that tile stops with "Stuck walking to …". Epic #28 is where that is solved.
- **Changed, see above.** A warp kind the spike did not see is left out of the graph (FR-12) and listed by the generator, so the walk never guesses a landing. Cave mouths, gatehouses, panels and lifts come in when a save reaches them (follow-up save 12).

## Risks

- **The overworld is one map with every outdoor door as a node.** The generator runs the tile search between each pair, and a plan runs it from the start tile to the nodes of its map. HGSS avoids this with 22 hand-made zones. Measured on 2026-12-29: 640 ms from Route 201 to Sandgem against 6 ms on HGSS, because 200 of the 226 doors cannot be reached and each is searched for in full. #1491 split the overworld into 16 continuous maps, as the owner did for HGSS: 17 ms for that plan, 13 ms for a middling one, 109 ms for the slowest of 1,500.
- **The big save's wait**: measured on 2026-12-28 at about 16 s unchanged (research, "A forced shiny, the catch and both saves"). FR-8a's 30 s has room; an emulator at half speed would come close to it.
- **Catching with a full party** was run on 2026-12-28: the Pokémon goes to box 1 and the big save follows.
- **Tile behaviour names** are from the Platinum decompilation; only grass, open ground, a door and a ledge were stood on or beside.

## Evidence

Emulator QA on 2026-12-29, one run of `qa.ps1` for each grant of the Emulator gate. The bot's code is the same in `4ad86638` and `71da4838`: only QA files and docs changed between them. The B presses (#1513) came after both.

| Scenario | Commit | Result | What it showed |
|---|---|---|---|
| `dp-wild-spin`, `:p` (Pearl), `dp-wild-run` | `4ad86638` | Passed | 30 battles fled, each with one Run touch; about 23 s an encounter |
| `dp-wild-rates` | both | Passed | 50 % and 50 % by day, 40 % and 60 % after 20:00, in the endpoint and the counts window |
| `dp-wild-rates:repel`, `:ability`, `:p` | `4ad86638` | Passed | The Repel trick, Keen Eye's shares, and the clock and Repel byte on Pearl |
| `dp-walk`, `:gate` | `4ad86638` | Passed | The grass to the Pokémon Center's second floor and back; Hearthome's gatehouse both ways |
| `dp-wild-shiny` | `71da4838` | Passed | A forced shiny parks the hunt with one Discord message and nothing pressed; fled, the hunt goes on without a save |
| `dp-save-ordinary` | `71da4838` | Passed | Caught into the party, recorded, saved in 10.9 s, in the file |
| `dp-save-big` | `71da4838` | Passed | Caught with six in the party, found in box 1, saved in 19.3 s, in the file |
| `dp-wild-milestone` | `71da4838` | Passed | A milestone made with + ♀, the walk to its anchor, the hunt, a shiny, and Complete with its Discord message |

With the B presses, on `98ef3aad`: `dp-wild-spin`, `:p`, `dp-wild-run`, `dp-wild-shiny`, `dp-save-ordinary` and `dp-walk` passed again, and on `5795ed9d` (docs only since) `dp-save-big`, its save in 19.2 s, and `dp-wild-milestone`. `dp-wild-rates` and `dp-walk:gate` were not run again.

One hour of Run on Route 201 with Battle Scene on, on the same commit: 191 encounters in 60.3 minutes, 190 an hour. Before the presses it was 154 (39 encounters in 14.8 minutes). A battle took 15.4 s on average and 18.3 s at most, and every one ended on its first Run touch. HGSS Run made 193 an hour.

Ten HGSS, Ruby and Sapphire and starter scenarios on the shared code passed on `4ad86638`: `hgss-nav-heal-return`, `hgss-milestone-anchor`, `hgss-rates-repel:spin`, `hgss-rates-clock`, `hgss-milestone-editor`, `rs-wild-run`, `rs-nav-heal-return`, `rs-rates-repel`, `dppt-starter-shiny` on Platinum and on Diamond.

`dp-save-ordinary` met a shiny by chance on its first try that day, before any cheat was on (Starly, PID `C332592C`): the hunt parked and pressed nothing. The scenario did not expect it and timed out.

## What diverged

- The overworld is split into 16 continuous maps, not one (FR-10, the owner, 2026-12-29).
- Live encounter rates came in (FR-23, the owner, 2026-12-28).
- The unseen warp kinds were spiked and went into the graph (the owner, 2026-12-28).
- 45 of the 86 land locations have an anchor, not all (FR-18). The gaps are on #28.
- A stuck walk is 20 s without progress, not a segment over 20 s (FR-15).
- B is pressed from the start of a battle to the menu, and after Run until the player can walk (#1513, the owner, 2026-12-29). Both are on the "repeat until" list.
- The shiny scenarios needed two fixes in the QA code: the cheat file's name (#1507) and the hotkey's need for keyboard focus (#1509). A third task was dropped before it was built (#1505).

## Not verified

- A failed escape, a trainer's challenge, a double battle and poison: never met. The hunt is built to stop on each (FR-7). Trying a failed escape again is #1514. **Corrected 2026-12-31 (epic #1548, [DPPt training](dppt-training.md)):** the training research saw the game's side of a failed escape, a trainer's challenge and poison; the poison message no longer stops the hunt.
- Caves, very tall grass and water: no scenario hunts there.
- The Bicycle: a B press that lands after the battle could change its gear.
- Pearl: Spin, the clock and the Repel byte only.
- Keen Eye's halving is Diamond's code as read, not counted over real encounters. Nor were the shares: the tests check what the bot shows.
- The routes of the 45 anchors, beyond Route 201's.
- Ruin Maniac Cave's three stages and the lakes' story flag, which are from Platinum's source.
- The HGSS and Ruby and Sapphire scenarios that arm a cheat with the old hotkey were not run on this branch (#1436).
