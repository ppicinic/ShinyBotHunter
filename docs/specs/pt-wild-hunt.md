# Spec: wild shiny hunting in Platinum

Status: Approved by the owner on 2026-12-30 ("Build it"). Implemented on 2026-12-30 (epic #1517). See "Evidence", "What diverged" and "Not verified".
Last updated: 2026-12-31
Owner: Phil
Related: [research: the Platinum spike](../research/pt-wild-hunt.md) (the source for every Platinum value here), the [Diamond and Pearl spec](dp-wild-hunt.md) and [research](../research/dp-wild-hunt.md) on `main` (merged with PR #1512, `202149f8`), [research: the starter hunt](../research/dppt-starter.md). Follow-up epic: #28 (pathfinder gaps).

## Summary

Platinum bots get what the Diamond and Pearl feature gives `GameFlavor.DP`: the Wild Encounter action with Spin and Run, live encounter rates, the walk to a milestone's anchor on a generated graph, and generated milestones with modes. The owner asked for Platinum to the same extent and with the same accepted limits (2026-12-28), and for what that feature gained while it was built (2026-12-29).

The spike found no difference in behaviour, only in numbers. So this spec is the Diamond and Pearl spec with `GameFlavor.Pt` in place of `GameFlavor.DP`, and the differences below. Every requirement, non-goal and stop of that spec applies unless this one says otherwise, FR-7a (one Discord message when a hunt parks outside a battle) included.

**The owner catches by hand** (2026-12-29: "i catch all the pokemon by hand. so it should just expect to resume at the overworld"). The hunt parks at the battle menu and presses nothing; Resume expects the free field, records the catch and saves. The bag and catch touches in the research doc are for the QA scenarios only.

## What differs from Diamond and Pearl

| Requirement there | On Platinum |
|---|---|
| FR-2, the overworld reader | The same chains with Platinum's offsets: free to move reads `FS + 0x68`; the avatar is `[FS + 0x3C]`, its map object `[AV + 0x30]`. The location block and the map object's own fields are at the same offsets. |
| FR-4, Run | The watched statics are Platinum's (`0x021C5CE4`, `0x021C5CEC`), already in the table. |
| FR-5, the battle event | The battle application is overlay 16. The menu byte reads 2 for a moment before 1; the check is 1, as on Diamond. B is pressed until the menu reads, as on Diamond (`MashB`), and the presses' end awaited before the Pokémon is read; ruled by the owner for Platinum on 2026-12-29: "you may press b where diamond pearl did for speed up in platinum". The opening takes 730 to 735 frames without B and 604 to 607 with it; a shiny's takes 841 and 715. B at the menu does nothing. The wild Pokémon is at the same place in the setup block. |
| FR-6, the Run touch | The menu takes a touch from frame 19 on (18 on Diamond). The touch is sent **25 frames** after the menu was first read, not 20. Once the touch is confirmed, and not before, B is pressed in the same way until the field is free or the menu is back (the same ruling). Both sites go on the "repeat until" list in `docs/specs/game-session.md` for Platinum. The field is free 316 frames after the touch without B and 188 with it. The touch is still taken from frame 19 after B, so the 25 stands. |
| FR-7, the stops | As corrected on Diamond: the B after Run also passes the messages of an escape that failed, and the menu that comes back still stops the hunt. If the lead faints, B answers "Use next POKéMON?" with no, and the battle can end in the free field; if the whole party faints, B passes the blackout, and the hunt finds the player off its tile or line and stops, or a walk plans again from there. The Pokémon in front is logged and not a target, so nothing is lost. None of these was met on either game; the follow-up is #1514. |
| FR-8a, the saves | Platinum's shipped `SaveGame` macro. The ordinary save takes about 11.4 s and "Saving a lot of data" about 27 s, holding one state for nearly all of it. The wait for the free field gets a stale time of **45 seconds** on Platinum. After a big save the newer general block and the newer box block are in different copies of the file; the proof reads the general block's counters, as today, and anything that reads boxes from the file picks that block's copy by its own footer. Both saves were run after a catch, the big one after a catch with a full party. |
| FR-9, the map generator | `--generatemapdatapt <pokeplatinumDir> <outputDir>`. The rules (areas, tile kinds, people, landings, the graph) are the Diamond and Pearl generator's, used as they are; only the reading of the input differs, and each game gets its own reader (corrected 2026-12-30). Platinum's decompilation keeps each map's header, events and encounters as JSON under `res/field/maps/`, with flag names, and the map grids in `res/field/maps/groups.json`; `generated/map_headers.txt` gives the ids. The land tiles are binary, `res/field/mapmodels/data/map_data_NNN.bin`, in the layout Diamond's have. Diamond's committed data does not change by a byte. |
| FR-10, map ids | The same rule: the overworld split into continuous maps, worked out by the generator. Platinum has 593 maps (ids 0 to 592); Diamond's 559 keep their ids. |
| FR-11, tile kinds | Ten more behaviour values occur. The four two-tile jumps (`0x5A` to `0x5D`) and snow with shadows (`0xA9`) are blocked in this version; the puddle (`0x1D`) and the reflective floor (`0x2C`) are open ground. The other three stay open ground too: `0x2D` is one tile each in Eterna and Veilstone that only the Explorer Kit reads, and `0x3C` and `0x3D` lie in an unused Distortion World room (from the source, 2026-12-30). None was stood on. |
| FR-12, the graph | The same landings, each seen on Platinum: door, mat, stairs in a house and in a cave, both escalator kinds, the side and north exits, a warp panel. Every landing, facing and way of entering is Diamond's. Left out as there: `0x60`, warps to plain ground, warps to the player's own map. |
| FR-13, people | The same rule, with the warp's own tile kept. Platinum's events name their hide flags, which the story-flag epic (#28) can use later. |
| FR-14, the walk | The map check's anchor is `0x02101D2C` with offset 2^32 − `0xE274`. It stopped the macro on every warp kind (13 of 13 that need the direction held). |
| FR-17, the milestone generator | `--generatemilestonespt`, from Platinum's own encounter data: 154 maps, with Route 201 as Starly, Bidoof and Kricketot. One version, so no second table. The Trophy Garden is in and the Great Marsh out, as on Diamond; their map ids are the same. |
| FR-18, anchors | The places left out by hand are worked out again for Platinum. 125 of the 154 encounter maps have Diamond's tiles and warps, so Diamond's list carries over for those (Solaceon Ruins, three Victory Road floors, the Old Chateau's hall, Wayward Cave's mouth); the other 29, Victory Road 1F among them, are checked by the task (list in the research doc). By the plan's dry run 45 of the 90 land places have an anchor, 40 have no route to a Pokémon Center and back, and Diamond's five are left out by hand. |
| FR-20, the modes | LivingDex (male sprites) and LivingDex (female sprites), with the rule for an evolution only one gender reaches. No Version Exclusive: Platinum has no other version, and the preset already refuses it. Female Forms, which the editor offers on Platinum today, goes, as on Diamond and Pearl (told to the owner on 2026-12-30 before the go-ahead). |
| FR-22 | Does not apply. |
| FR-23, live encounter rates | `Gen4Rates.Compute` as it is: Platinum's rules gave the same shares over all of Platinum's tables (1,969,920 cases, 0 different; from the source). The hour is the i32 at `0x021BF5E8` (weekday `0x021BF5E4`); the Repel steps are the u8 at `[0x02101D2C] + 0x15067`. Spin takes no step, so the Repel trick works as on Diamond; a tap towards the way the player faces is a step. The Repel's message is not handled, as there. |
| QA | The same scenarios on Platinum. The forced shiny is six halfwords in overlay 6 at `0x02241F0A`, `0C`, `1A`, `1C`, `1E` and `22`, with Diamond's original and patched values; the `.cht` is named "Pokemon - Platinum Version (USA) (Rev 1)" (loaded by that name and toggled with F24 through the key pipe, without focus). The catch touches, the full party and the Master Ball by memory writes are in the research doc. The Pokédex page's A is sent 90 frames after its state first reads and again if the state has not moved. The save is a copy of the spike's `saves/after-save-tests.SaveRAM`: Route 201's grass at (147, 844), a level 6 Chimchar and a level 2 Starly, 12 Poké Balls (changed 2026-12-30 from `owner-platinum.SaveRAM`, which stands beside the grass and from which the big save would leave both blocks in one copy). |

## What is added

New `DpptPointerService.Pt` members (the overworld reader's offsets, the wild Pokémon, the hour, the Repel steps); Platinum macros under `Macro/Configs/Pt/` (`SpinUp`, `SpinLeft`, `SpinDown`, `SpinRight`, `RunHold`, `MashB` as `H.B.3;W.1`, the Run touch); `Data/Pt/` maps, graph, events, lookup, names and milestones; the two generator switches; a Platinum cheat file for QA. The readers, battle event and navigator are the Diamond and Pearl ones, taking their offsets and ids from the address table. No package, project, config key or interface.

## The journal at the launch

Found by the QA run of 2026-12-30 (#1536), and the same on Diamond and Pearl in `main`: a save with the journal whose newest entry is two or more days old opens the journal on Continue, and "Launch Bot + Continue" gives up there after 10 s ([research](../research/dp-wild-hunt.md#the-journal-on-continue)).

- After `ContinueGame` on Diamond, Pearl and Platinum the launch waits for the free field or an app in state 1. On the app it sends START, confirmed by the state leaving 1, and then waits for the free field. With no journal it sends nothing.
- START may be sent again only while the state still reads 1, which proves the press was dropped.
- HeartGold, SoulSilver, Ruby and Sapphire are unchanged.
- Seen on Platinum in the QA run of the same day: the journal opened at seven launches, and one START closed it each time. With the clock set back to the save's own day it did not open.

## Accepted limits

The Diamond and Pearl spec's non-goals and stops, unchanged: no fighting or training; the operator catches; no surfing or fishing hunts; no swarms, Poké Radar or GBA slot; no HMs or story flags in routes; places behind HMs get no anchor and the hunt starts where the player stands (#28); the bot stops on a trainer's challenge, a Repel running out, poison, a failed escape or a double battle. The follow-up saves are the same list, once for each game (`D:\Code\_spike_notes\dp-wild-followup-saves.md`). **Corrected 2026-12-31 (epic #1548, [DPPt training](dppt-training.md)):** the bot fights and trains, passes the poison message, and stops at a trainer's challenge with a message of its own; a Repel running out, a failed escape and a double battle still stop it.

Not seen on either game: a failed escape, a trainer's challenge, a double battle, poison, caves, surfing, very tall grass, Keen Eye or Intimidate at work, a player on the Bicycle (the Platinum save has none; in Platinum's source B on the Bicycle changes gear, so a B pressed after the battle might). **Corrected 2026-12-31 (epic #1548, [DPPt training](dppt-training.md)):** the training research saw the game's side of a failed escape, a trainer's challenge, poison and battles in a cave.

Specific to Platinum:

- The Distortion World's maps (`fielddata/tornworld`) are not routed through.
- Hearthome City's east exit to Route 209 could not be stepped onto in the spike: two people stand on its two tiles, (505, 726) and (505, 727), until Fantina is beaten (`FLAG_HIDE_HEARTHOME_CITY_ROUTE_209_BLOCKADE`, from the source, 2026-12-30). The map leaves flagged people out, so before that badge a walk through there stops with "Stuck walking to ...". Diamond has two flagged people on the same tiles. A gap for #28.
- A story scene took the player on a walk through Hearthome City. A walk that is taken parks through FR-15, as on Diamond.

## Phases and tasks

Three phases, as on Diamond and Pearl, each merged to the feature branch and usable alone: the hunt; maps, the graph and the walk; milestones, modes and rates. The tasks and their file lists are on the epic.

Emulator QA runs once, on the feature tip.

## Decided

- **When** (owner, 2026-12-30): now, "Build it".
- **One generator or two** (2026-12-30, a planning choice): one set of rules with a reader for each game, since the rules are the same and only the input differs.
- **The QA save** (Q3; owner, 2026-12-30: "Yes"): the spike's `after-save-tests.SaveRAM` is in `shinybothunterqasaves\dppt` as `pt-route201.SaveRAM`.

## Evidence

Emulator QA on 2026-12-30, one run of `qa.ps1` for each grant of the Emulator gate.

| Scenario | Commit | Result | What it showed |
|---|---|---|---|
| `dp-wild-spin:pt`, `dp-wild-run:pt` | `f9992216` | Passed | 20 battles fled, each with one Run touch |
| `dp-wild-shiny:pt` | `f9992216` | Passed | A forced shiny parks the hunt with one Discord message and nothing pressed; fled, the hunt goes on without a save |
| `dp-save-ordinary:pt` | `f9992216` | Passed | Caught into the party, recorded, saved, in the file |
| `dp-save-big:pt` | `f9992216` | Passed | Caught with six in the party, found in box 1, saved, in the newer copy of the box block |
| `dp-walk:pt` | `f9992216` | Passed | The grass to the Pokémon Center's second floor and back, with and without a battle on the way; a walk blocked by a person stops with one Discord message |
| `dp-wild-milestone:pt` | `f9992216` | Passed | A milestone made with + ♀, the walk to its anchor, the hunt, a shiny, and Complete with its Discord message |
| `dp-wild-rates:pt`, `:pt-repel` | `f9992216` | Passed | Starly 50 % and Bidoof 50 % by day; 40, 50 and 10 % with Kricketot after 20:00; the Repel trick |
| `dp-wild-run`, `dp-wild-spin:p`, `dp-save-big`, `dp-walk`, `dp-wild-milestone` | `f9992216` | Passed | Diamond and Pearl on the shared code. All five failed on `0deeabb8` at the journal (#1536) |
| `dp-wild-rates`, `dppt-starter-cycle`, `:dp` | `0deeabb8` | Passed | Before the journal fix, and not run again after it |

Speed: 15.5 s an encounter with Run (10 battles) and 15.6 to 15.8 s with Spin (10 and 22), about 230 an hour. No hour-long run was made.

## What diverged

- The launch closes the journal (#1536). It was not in the plan, and it corrects Diamond and Pearl as well.
- `dp-walk` has no `gate` on Platinum: a story scene takes the player in Hearthome.

## Not verified

- What "Accepted limits" lists as not seen on either game.
- The change of the shares at 04:00 and at 10:00. The one at 20:00 was seen.
- A milestone completed by a catch: the scenario completes it by lowering the amounts.
- A walk stopped by anything but a person in the way.
- The routes of the 45 anchors beyond Route 201's, and any side exit.
- That the shares match the real encounters: the tests check what the bot shows.
