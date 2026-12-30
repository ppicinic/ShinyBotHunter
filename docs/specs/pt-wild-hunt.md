# Spec: wild shiny hunting in Platinum

Status: Draft, waiting for the owner's approval. No code until he gives a go-ahead.
Last updated: 2026-12-29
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
| FR-9, the map generator | `--generatemapdatapt <pokeplatinumDir> <outputDir>`. Platinum's decompilation keeps each map's header, events and encounters as JSON under `res/field/maps/`, with flag names, so the generator reads those and not extracted binary files. Whether one generator serves both inputs or Platinum gets its own is for the task plan; the output format is the same. |
| FR-10, map ids | The same rule: the overworld split into continuous maps, worked out by the generator. Platinum has 593 maps (ids 0 to 592); Diamond's 559 keep their ids. |
| FR-11, tile kinds | Ten more behaviour values occur. The four two-tile jumps (`0x5A` to `0x5D`) and snow with shadows (`0xA9`) are blocked in this version; the puddle (`0x1D`) and the reflective floor (`0x2C`) are open ground. None was stood on. |
| FR-12, the graph | The same landings, each seen on Platinum: door, mat, stairs in a house and in a cave, both escalator kinds, the side and north exits, a warp panel. Every landing, facing and way of entering is Diamond's. Left out as there: `0x60`, warps to plain ground, warps to the player's own map. |
| FR-13, people | The same rule, with the warp's own tile kept. Platinum's events name their hide flags, which the story-flag epic (#28) can use later. |
| FR-14, the walk | The map check's anchor is `0x02101D2C` with offset 2^32 − `0xE274`. It stopped the macro on every warp kind (13 of 13 that need the direction held). |
| FR-17, the milestone generator | `--generatemilestonespt`, from Platinum's own encounter data: 154 maps, with Route 201 as Starly, Bidoof and Kricketot. One version, so no second table. The Trophy Garden is in and the Great Marsh out, as on Diamond; their map ids are the same. |
| FR-18, anchors | The places left out by hand are worked out again for Platinum. 125 of the 154 encounter maps have Diamond's tiles and warps, so Diamond's list carries over for those (Solaceon Ruins, three Victory Road floors, the Old Chateau's hall, Wayward Cave's mouth); the other 29, Victory Road 1F among them, are checked by the task (list in the research doc). |
| FR-20, the modes | LivingDex (male sprites) and LivingDex (female sprites), with the rule for an evolution only one gender reaches. No Version Exclusive: Platinum has no other version, and the preset already refuses it. |
| FR-22 | Does not apply. |
| FR-23, live encounter rates | `Gen4Rates.Compute` as it is: Platinum's rules gave the same shares over all of Platinum's tables (1,969,920 cases, 0 different; from the source). The hour is the i32 at `0x021BF5E8` (weekday `0x021BF5E4`); the Repel steps are the u8 at `[0x02101D2C] + 0x15067`. Spin takes no step, so the Repel trick works as on Diamond; a tap towards the way the player faces is a step. The Repel's message is not handled, as there. |
| QA | The same scenarios on Platinum. The forced shiny is six halfwords in overlay 6 at `0x02241F0A`, `0C`, `1A`, `1C`, `1E` and `22`, with Diamond's original and patched values; the `.cht` is named "Pokemon - Platinum Version (USA) (Rev 1)" (loaded by that name and toggled with F24 through the key pipe, without focus). The catch touches, the full party and the Master Ball by memory writes are in the research doc. The Pokédex page's A is sent 90 frames after its state first reads and again if the state has not moved. The saves are copies of the spike's (`saves/owner-platinum.SaveRAM`: Route 201, a level 6 Chimchar, 15 Poké Balls). |

## What is added

New `DpptPointerService.Pt` members (the overworld reader's offsets, the wild Pokémon, the hour, the Repel steps); Platinum macros under `Macro/Configs/Pt/` (`SpinUp`, `SpinLeft`, `SpinDown`, `SpinRight`, `RunHold`, `MashB` as `H.B.3;W.1`, the Run touch); `Data/Pt/` maps, graph, events, lookup, names and milestones; the two generator switches; a Platinum cheat file for QA. The readers, battle event and navigator are the Diamond and Pearl ones, taking their offsets and ids from the address table. No package, project, config key or interface.

## Accepted limits

The Diamond and Pearl spec's non-goals and stops, unchanged: no fighting or training; the operator catches; no surfing or fishing hunts; no swarms, Poké Radar or GBA slot; no HMs or story flags in routes; places behind HMs get no anchor and the hunt starts where the player stands (#28); the bot stops on a trainer's challenge, a Repel running out, poison, a failed escape or a double battle. The follow-up saves are the same list, once for each game (`D:\Code\_spike_notes\dp-wild-followup-saves.md`).

Not seen on either game: a failed escape, a trainer's challenge, a double battle, poison, caves, surfing, very tall grass, Keen Eye or Intimidate at work, a player on the Bicycle (the Platinum save has none; in Platinum's source B on the Bicycle changes gear, so a B pressed after the battle might).

Specific to Platinum:

- The Distortion World's maps (`fielddata/tornworld`) are not routed through.
- Hearthome City's east exit to Route 209 could not be stepped onto in the spike; why was not found.
- A story scene took the player on a walk through Hearthome City. A walk that is taken parks through FR-15, as on Diamond.

## Open questions

**Q1. When.** The Diamond and Pearl feature is merged and closed (PR #1512), so Platinum is a feature of its own, started from this spec. When to build it is yours to say.

**Q2. One generator or two.** Diamond's data is binary files and Platinum's is JSON with names. Converting Diamond's input to the JSON shape first would give one generator and named flags for both, at the cost of a conversion step. This is the task plan's call unless you have a preference.

**Q3. The QA saves.** The QA scenarios need the spike's save in `shinybothunterqasaves\dppt`; that is their need, not something you asked for. It is a copy of your own Platinum save, so I have not put it there. Say so and I copy `owner-platinum.SaveRAM` in as `pt-route201.SaveRAM`.
