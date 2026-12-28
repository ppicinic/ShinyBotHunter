# Spec: Cut on navigator walks (HGSS)

Status: Implemented, 2026-12-28 (epic #1408), on `feature/phone-stones`; not on `main` until the owner says so.
Last updated: 2026-12-28
Owner: Phil
Related: [research: pathfinder maps, flags and HMs](../research/pathfinder-maps-flags-hms.md) (the Cut readings on the emulator, the badge bytes, the press loop), [pathfinder maps, flags and HMs spec](pathfinder-maps-flags-hms.md) (the draft this is cut out of; its map rebuild, flag routes and the other six moves stay there, unbuilt), [phone stones spec](phone-stones.md) (the hunt that needs this first), [research: phone stones](../research/phone-stones.md) (Cut used on Route 35 on the owner's save), [headbutt encounter spec](headbutt-encounter.md) (the same A-at-an-object step), [HGSS state reader spec](hgss-state-reader.md)

## Summary

The HGSS navigator plans every walk as if the party had no field move, so a route through a small tree is never found. This gives it Cut and nothing else: a walk may cross a Cut tree when a party Pokémon knows Cut and the player has the Hive Badge, and at the tree the bot faces it, presses A, answers Yes and waits for the field, each step confirmed in memory.

The map data already marks Cut trees and the route graph already carries the edges that need Cut (350 of them); only the navigator's answer to "can I cut?" and the step at the tree are missing. The hand-timed Cut presses in the macro writer, which nothing reaches today, are deleted.

Both earlier spikes used Cut on the emulator: Route 32 (462, 320) in the pathfinder spike (field free 7.6 s after the first A) and Route 35 (380, 265) in the phone stones spike (6.2 and 7.4 s).

## Goals

- G1: a navigator walk finds and takes a route through a Cut tree when the party can cut, and does not try when it cannot.
- G2: the use at the tree is gated on memory at every press; no timed press remains for Cut.
- G3: walks that cross no tree behave exactly as today.

## Non-goals

- Rock Smash, Surf, Strength, Waterfall, Whirlpool, Rock Climb. Their timed presses in the macro writer stay unreachable as they are; the draft spec covers them.
- The map data rebuild and flag-gated routes of the draft spec.
- RS, and DPPt. HGSS only.
- Teaching Cut or choosing who uses it. The game picks the party member.
- The static encounter's anchor walk, which is one precomputed macro on one map and stays without Cut.

## Requirements

| ID | Requirement | Priority | Acceptance |
|---|---|---|---|
| FR-1 | `HgssNavigatorEvent` builds its `Capability` once per navigation instead of `new Capability()` at its three sites: `CanCut` is true when a party member that is not an egg knows move 15 (from the party read the hunts already make) and bit 1 of the Johto badge byte is set (save data `+0x8E`, a new `HgssPointerService.JohtoBadgesOffset`, read directly). Every other capability stays false. One log line per navigation names the result. | Must | Unit tests over a fake party and badge byte: move and badge, move only, badge only. |
| FR-2 | `MacroWriter` stops writing presses for `MoveAction.Cut`. A walk segment ends on the tile before the tree. The Cut string `"W.5;T.A;W.100;T.A;W.65;T.A;W.5"` is deleted. | Must | Unit test: a path through a tree yields a segment that stops one tile short and names the tree's tile and direction. |
| FR-3 | At the tree, the navigator runs one Cut step, `HgssFieldMove.CutAsync`: (a) if the tree is already gone (FR-4), skip to (e); (b) turn with `H.<dir>.4` until the facing byte (`FieldSystem + 0x1DC4`, already on the pointer service) is the tree's direction; (c) `H.A.4`, landed when the running script is 10000 (`std_field_cut`), sent again only while the field is still free; (d) press through the script with the existing `HgssFieldScript.PressThroughScriptAsync` (Yes at the menu, then its own B at the text after it, as at the headbutt tree) until the field is free; (e) the walk continues from the live position, through the tree's tile. Each wait is a stale-timeout naming what it saw (15 s for the field after the Yes). | Must | Unit tests over scripted snapshots for the step order, a dropped first A, and a stale stop. QA: `hgss-nav-cut`. |
| FR-4 | The pathfinder always treats a Cut tile as a tree. Whether it stands is read at the tile, not remembered: it stands when an active map object with script 10000 is on its tile (`MapObjectManager` at `[FS + 0x3C]`, array pointer `+0x124`, capacity `+0x04`, entries `0x12C`: flags bit 0, script `+0x20`, tile `+0x64` and `+0x6C`; seen on Route 35, [research](../research/phone-stones.md#the-cut-tree-read-from-memory)). A tree is gone only until its map's objects load again (seen: back after 30 tiles onto Route 36 and back), so a Resume just after a cut is the case that meets none. | Must | Unit test: no object on the tile means no A is pressed and the walk goes on. QA: the return leg of `hgss-nav-cut`. |
| FR-5 | A script other than 10000 after the A, or the game refusing the cut, stops the walk with one sentence naming Cut and what was read. The step is not retried. | Must | Unit test. |
| FR-6 | A wild battle or a trainer on the way to or from the tree is handled as on any walk today. The cut itself starts no battle, but the turn to face the tree can when the player stands in grass: that battle is the walk's battle too, and the walk plans to the tree again after it. | Must | Reviewer check; existing navigator tests unchanged. |
| FR-7 | The guide's Wild encounters page: the sentence that the bot walks only where no field move is needed becomes "it uses Cut when a party Pokémon knows it and you have the Hive Badge; no other field move". | Must | Reviewer check. |
| NFR-1 | Reading the badge byte adds under 50 ms to a navigation. A Cut step under 10 s (spikes: 6.2 to 7.6 s). | Should | QA timings. |

## Design

### Where it lives

- `Games/Hgss/HgssFieldMove.cs`: the Cut step (FR-3 to FR-5), one static method called by the navigator. Named for the draft spec's driver so the other moves can join it later; it holds Cut only.
- `HgssNavigatorEvent`: the capability (FR-1) and the call at a segment that ends at a tree.
- `Pathfinding/MacroWriter.cs`: the segment end and the deletion (FR-2).
- `HgssPointerService`: `JohtoBadgesOffset`, the Cut script id, and the map object members of FR-4, read directly outside the snapshot.

### Why these choices

- **Only the capability and the step.** `TileSearch` already lets a walk through a tree when `CanCut` is set and `GraphSearch` already keeps the Cut edges; they were written for this and need no change.
- **The existing script press loop.** The Cut script is a Yes/No menu and one text box, the natives the headbutt step already drives. The draft spec's "press when the state has stood for 1 s" rule is only needed by Strength.
- **The tree is always in the plan, and read at the tile** (owner, 2026-12-27). The route's cost does not depend on whether a tree happens to be cut. Remembering cut trees would be wrong as well as fragile: the tree returned after a short walk onto the next route and back. Pressing A at an empty tile has no value that proves the press landed, so the object on the tile is read first.
- **Held A.** A one-frame A did not start a field-move script in the pathfinder spike; `H.A.4` did every time.

## QA scenario

| Scenario | Save | Steps | Pass when |
|---|---|---|---|
| `hgss-nav-cut` | `hgss/qa-cut.SaveRAM`, the owner's save as the phone stones spike copied it (HeartGold, Cut in the party, Hive Badge, player on Route 36) | a walk to Route 35 (366, 268), across the tree at (380, 265), and one back to (378, 261); then the same walk with the Hive Badge bit cleared in RAM on the staged copy | the log names Cut as available; the tree is cut on its gates and the walk ends on the tile; a walk started again from beside the cut tree presses no A at it; without the badge the log names Cut as not available, the planned route goes round through National Park and no A is pressed at the tree |

Without Cut the committed graph does join the two sides of the tree, through the Route 36 gatehouse, National Park and the Route 35 gatehouse (cost 349 against a direct walk on the one map), so a party that cannot cut is not left without a route here.

## Evidence

QA on 2026-12-28 on `ed15af17`. `hgss-nav-cut` passed on its first run: the tree cut, walked through while gone (twice, once after a wild battle) with no A, and without the badge a route through National Park with no Cut step. With the Phone Stones scenarios the tree was cut 4 times, on HeartGold and SoulSilver, in 6.7 to 6.8 s (NFR-1: 10 s), each with one A to start and one B at "used Cut!". The party and badge reads took 33 to 50 ms together.

Reruns: `hgss-nav-heal-return`, `hgss-nav-anchor-repel-walk`, `hgss-nav-sign` and `dashboard-alive` passed; no party there knows Cut. `hgss-route33` failed twice at its cheat hotkey, before the forced shiny: Windows kept the focus from EmuHawk (a foreground lock timeout some running program had set to its maximum, with nobody at the PC). Its three encounters came through both times; its shiny, Resume and cancel were not run.

Not seen on the emulator: a battle or a trainer at the tree, a refused cut, Cut outside Route 35.

## What a stop at a tree does

On a wild hunt it parks with its sentence in the log and sends no Discord message, as any stalled walk does. After one on the walk back from a heal or to an anchor, Resume does not finish that walk.

## Open questions

None.

## Decided by the owner

- 2026-12-27: Cut only for now; the other moves, the map rebuild and flag routes stay in the older draft.
- 2026-12-27: every HGSS navigator walk gets Cut, not only Phone Stones.
- 2026-12-27: the pathfinder always treats the tree as there; the bot reads at the tile whether it stands. A route that now goes through a tree is accepted.

## Changelog

- 2026-12-28: implemented; the evidence. Also fixed on the way: a stalled walk drops its route (#1420).
- 2026-12-27: FR-3 (d) names the B the existing script loop presses after the Yes, where it said A; the game takes either there. The B on this text is still to be seen, by `hgss-nav-cut`.
- 2026-12-27: approved. The QA row corrected against the map data: without Cut a route exists, through National Park; the save is `qa-cut`.
- 2026-12-27: first draft, Cut only, cut out of the pathfinder spec on the owner's ruling for Phone Stones.
