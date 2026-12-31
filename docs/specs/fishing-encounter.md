# Fishing encounter (HGSS)

Status: Implemented on `feature/hgss-fishing`, 2026-12-29; not yet in `main`. Final since 2026-12-28, written with the owner and backed by the emulator readings of that day. What diverged is under "As built", what was run is under "Evidence".
Findings, addresses and timings: [hgss-fishing](../research/hgss-fishing.md).
Related: [headbutt spec](headbutt-encounter.md) (the same shape of hunt), [feature workflow](feature-workflow.md).

## What the operator gets

- Three more Encounter Types on HeartGold and SoulSilver Wild Encounter, on a Chained Encounter leg and on a plan step: **Fishing (Old Rod)**, **Fishing (Good Rod)**, **Fishing (Super Rod)**. There is no separate Rod choice (owner, 2026-12-28, below).
- A rod that is not in the bag has its type greyed out with the reason, as Headbutt is.
- Picking a fishing milestone (`… - Old Rod`) fills its fishing type. The fishing milestones, their shares and their counts are unchanged; "no hunt yet" goes for them on HGSS.
- With a milestone, the bot walks to its anchor first, from any map it can path from. With no milestone, the operator stands facing water and starts.

## Requirements

| ID | Requirement | Acceptance |
|---|---|---|
| FR-1 | Three encounter types, one for each rod (`FishOldRod`, `FishGoodRod`, `FishSuperRod`), on Wild Encounter, a chain leg and a plan step, HGSS only | Ruby and Sapphire show the three greyed out with a reason |
| FR-2 | A rod milestone is huntable on a game with fishing. `Milestone.Huntable` is by modality today, so the rods become huntable only through the profile's fishing capability | An HGSS rod milestone starts; an RS rod milestone still says "no hunt yet"; Surf and Rock Smash are unchanged |
| FR-3 | The type and the milestone must agree: a fishing type only on a rod milestone and only the one for the milestone's own rod; Run, Spin and Headbutt never on a rod milestone | Each mismatch is refused at Start with the milestone's name |
| FR-4 | The type's rod is in Key Items, read from RAM at Start and for the greyed-out types | A type whose rod is not in the bag is greyed out and refused |
| FR-5 | With a milestone, the Start is refused when it has no anchor, when the anchor is not on one of the milestone's maps, when the tile it faces is not water in the bot's map, and when there is no path to it | Each refusal has its own message; standing on the anchor needs no path |
| FR-6 | The walk to the anchor is the navigator's, as for other wild hunts | Start from another map ends on the anchor |
| FR-7 | Before every cast the event reads the tile and the facing. On the start tile with another facing it turns with a held direction and confirms by the facing read. Off the start tile it parks with the position. The navigator's return does not restore a facing, so this is what makes a heal trip work | After a heal trip the next cast runs; a cast is never sent facing away |
| FR-8 | At the start of the event and of each fishing leg: read the registered pair; if the rod is in it, press nothing; otherwise register it through the bag, turning pages to it; if both slots are taken, deselect the first slot's item first, and log which item | Rod already registered: no press. Free slot: registered. Both taken: one replaced |
| FR-9 | Cast with Y when the rod is in slot 1, the touch button when in slot 2, confirmed by the fishing task carrying the rod's item id. The field still free at the first read after the macro means the press dropped and it is sent again, a set number of times, then the event parks | Both buttons cast |
| FR-10 | The refusal task after the cast means the game refused the rod (not facing water is the usual cause): close it with B, twice (the printer's arrow, then the close; [research](../research/hgss-fishing.md#the-refused-cast-and-the-turn)), and park with that message. Any other task that does not become the fishing task parks with its function named and sends nothing | Facing away parks with the message |
| FR-11 | Wait on the fishing state. A at state 5 and nowhere earlier; sent again only while the state still reads 5 at the first read after the macro (seen on the Super Rod: a dropped press, then the hook, 11 of 11). At state 8, A once no printer is left. At state 14, B once the counter is 16 and no printer is left, then cast again | Bites are hooked on all three rods; no nibble casts again |
| FR-12 | After the A at state 8 the event hands to the existing battle path, unchanged: the encounter is logged, the target checked, a shiny alerted on Discord by the battle event as for every wild hunt | An encounter row per battle; a forced shiny alerts |
| FR-13 | Every wait goes through `GameStateWait` and ends in its state, cancellation or a stale-timeout naming what it saw. No `Task.Delay` outside a poll | `ci-local` passes with no new banned-symbol count |
| FR-14 | Generated anchors with a facing for every rod milestone (below) | The generator's summary line gives the counts; Route 32 is (467, 392) facing Up |

## How the reads and presses are made

- **The fishing read lives in the event**, not in the shared snapshot: the event reads the snapshot (screen, task function) together with the rod's state through its chain, as headbutt reads the snapshot with the tile. `GameSnapshot` does not grow for one hunt.
- **Macros are sent as the research doc lists them**: `H.<button>.4` for buttons and `S.<x>.<y>.5` for touches, the forms the readings ran. The bot's `T.` also landed on the field presses (15 rounds), so either form works; the event uses one form throughout.
- **Nothing is timed.** Each press is sent at the first read of its gate. The readings ([research](../research/hgss-fishing.md#readings-with-no-pause)) ran every press that way, with no pause anywhere, and each one landed.
- **A dropped press** is the press's own "taken" value still unchanged at the first read after the macro ends. In the readings that value had always changed by then, and a press held for no frame left it unchanged. Only then is the press sent again.
- **After the bag closes** the start menu's task shows for about 0.2 s (state 11) and then the field is free by itself. The event waits for the field free and sends no B.

## Order of work

1. **Emulator readings**: done 2026-12-28, in the research doc.
2. **Anchors**: the generator, the facing in the milestone file, the regenerated data, its tests.
3. **The event**: addresses, the fishing event, the profile's capability and factory.
4. **Start and dashboard**: refusals, the three types, greyed-out choices, the milestone fill, the set-anchor action for a rod milestone, the guide page.

## Code

| Where | What |
|---|---|
| `BotEvents/EncounterParams.cs` | the three fishing values of `EncounterType`, and the rod each one means |
| `Games/Hgss/HgssFishingEncounterEvent.cs` | new: face, register, cast, hook, close |
| `Games/Hgss/HgssPointerService.cs` | the task, bag app and registered-pair addresses |
| `Games/GameProfile.cs`, `GameCapabilities.cs`, `HgssProfile.cs` | the capability and the factory, as headbutt has |
| `Milestones/Milestone.cs` | `Huntable` for rods by the capability; the facing on a generated anchor |
| `Milestones/Goal.cs` | `MilestoneAnchor.For` takes the generated facing |
| `BotEvents/WildEncounter/WildStart.cs`, `OrchestratorEvent.cs` | refusals, milestone fill, the set-anchor action, dispatch |
| `Generators/Milestones/HgssAnchorFinder.cs`, `HgssMilestoneProcessor.cs` | the rod stands |
| `Data/HGSS/milestones.json.gz` | regenerated |
| `BotControl/EventRegistry.cs`, `BotService.cs` | the three fishing types and their greyed-out reasons |
| dashboard `ActionParamFields.tsx`, `types/api.ts` and their tests | the fill from a fishing milestone |
| `docs/guide/04-hunts/01-wild-encounter.md` | how to fish |
| `docs/decisions/hunt-plans-and-milestones.md` | a new section: rods are hunted on HGSS and have generated spots, which changes "the rods are unchanged" of 2026-11-29 |

New names to list in the PR: the three encounter types, the fishing capability and its profile factory. No new package or config key.

## Generated anchors

Every Old, Good and Super Rod milestone gets an anchor and a facing from `--generatemilestoneshgss`, as Land and Surf ones get their anchors. An anchor set by the operator still wins.

- A stand is a floor or grass tile of the milestone's map, outside trainer sight and sign tiles, with water beside it; the facing is toward that water.
- Floor before grass. The cheapest walk from a Pokémon Center and back wins, with no HM first and every HM second (the rule Land anchors use).
- A milestone with water to stand beside but no stand that passes the walk check gets one without it: the first floor stand in reading order, else the first grass one.
- Each milestone is placed on its own; a location's three rods usually share a spot but nothing requires it.
- The milestone file gains the facing beside the anchor. Without it the bot would keep whatever facing it had at Start.

From the dry run ([research](../research/hgss-fishing.md#generated-anchors)), per rod, HeartGold: 38 locations reachable without HMs, 12 only with HMs, 7 given without the walk check, 1 or 2 with none. The anchors do not depend on the version.

- **12 need HMs.** The navigator uses no HM but Cut (#1541), so from elsewhere those that need another refuse with "no path". Standing on the anchor already, they hunt.
- **7 are given without the walk check** (Route 45, Dragon's Den, Seafoam Islands B4F, Slowpoke Well B1F, Cliff Edge Gate, the two Mount Moon Squares). The Start still refuses when there is no path from where you are. On Route 45 a walk from Blackthorn works, but a heal trip cannot return and stops the hunt.
- **Route 4 and Mount Silver's upper mountainside get none:** no floor beside water.
- The gaps themselves are on [#28](https://github.com/ppicinic/ShinyBotHunter/issues/28) and are not part of this feature.

## Out of scope

Ruby, Sapphire and the DPPt games. Fishing while surfing. Walks that need an HM. Changing ApiHawk.

## QA

Once, on the feature tip:

- Old Rod on the owner's save copy, HeartGold and SoulSilver.
- Good and Super Rod, a full Key Items pocket (the rod on a later page) and both slots taken: on a save with them written in (`hg-fishing-rods.SaveRAM` from the spike, staged for QA).
- A train mode with a heal trip, back to the anchor and fishing again.
- A forced shiny, to the Discord alert.
- The walk to an anchor from another map, and each refusal.

## As built

Built on `feature/hgss-fishing` in eleven tasks (epic #1458), 2026-12-28 and 29. Emulator QA: see Evidence.

What diverged from the text above when it was first final:

- **Three encounter types, no Rod choice** (owner, during the build; above). `EncounterType` has `FishOldRod`, `FishGoodRod`, `FishSuperRod`; `EncounterParams.RodOf` gives a type's rod. There is no `Rod` parameter and no "Fish with no rod" refusal.
- **A refused cast takes two B presses**, each on its own value, read on both games after the plan review found none in the research doc ([research](../research/hgss-fishing.md#the-refused-cast-and-the-turn)). The park message says to stop the hunt, face the water and Start again: Resume would turn back to the facing captured at Start.
- **The Start's path check counts Cut as the walk does** (#1541; owner, 2026-12-30: "cut is supported. not sure why this is a limit"): with the move on a hatched party member and the Hive Badge, by the one rule in `HgssFieldMove.ReadCapabilityAsync`. A walk that needs any other HM is refused at Start.
- **A Start from a map with no path nodes** is refused with the "no path" sentence (`GraphService.HasNodes`); the navigator's own failure from such maps is on #28.
- **"With no milestone"** means a milestone with no location and no anchor: Start has always needed a milestone name. Such a Start takes any type and keeps the facing it has.
- **A greyed type behaves as Headbutt does**: its label carries the reason after a dash (`Fishing (Good Rod) - The Good Rod is not in your Key Items.`, #1541) and a greyed selection clears, so after a rod milestone fills a type whose rod is not in the bag, the reason shows only when the list is opened.
- **`HgssPointerService.cs` rose from 172 to 187 comment lines** in `Baselines/R17.txt`, one line for each new address (owner, 2026-12-28: "yes you may add").
- **The generator prints its rod summary through the existing "Headbutt stands" print**, to keep its console-warning count at the baseline.
- The anchors, the registration, the cast loop, the capability, the refusals and the dashboard are otherwise as the Code table says; `Milestone.Huntable` became `HuntableWith(fishing)`.

Not part of this feature, found on the way:

- When the emulator stops answering, or the A at "landed a Pokémon" drops three times, the hunt stops with a Pokémon hooked and no Discord notice, and a battle then played by hand is not recorded. Headbutt has the same gap before its battle starts.
- The heal walk on Route 32 passes (468, 399), where an NPC stands on three weekdays once the player has the Plain Badge; the pathfinder does not know him (#28).

## Evidence

Emulator QA on the feature tip `fa41f7b7`, 2026-12-29, and after the rebase on `5e6eefd0` and `6eaf9c12`, 2026-12-30, through `Scripts\qa.ps1 run`, three runs, one and one. Run folders (UTC names) are in the feature worktree's `qa-runs/` and are not committed.

Fishing, all passed:

| Scenario | Seen |
|---|---|
| `hgss-fishing` (HeartGold), `hgss-fishing:ss` (SoulSilver) | A Start refused away from water, the anchor line on the card, the walk to the anchor, five Old Rod battles logged on each game |
| `hgss-fishing-rods` | Super Rod 10 casts as a Wild Encounter, Good Rod 5 as a Chained Encounter, Old Rod 3 from a plan, one of them "nothing bites" closed with B; 17 encounters logged; with both registered slots taken, the Old Rod replaced one when its hunt needed it |
| `hgss-fishing-heal` | Lead at 1 HP, the heal trip, back on the anchor, the turn to the water, a battle |
| `hgss-fishing-walk` | The walk to a Union Cave anchor, two battles |
| `hgss-fishing-refusals` | Each refusal a 400 with its sentence, no event |
| `hgss-fishing-shiny` | The cheat armed by hotkey, a fished Tentacool shiny, the hunt waiting, Discord alert title ":sparkles: Shiny Tentacool found on HG-FishShiny! :sparkles:" |
| `rs-wild-refusals` | The three fishing types and a rod milestone refused on Ruby and Sapphire |

Every logged cast sent its rod press once and one A at each gate. The save file equalled its backup after every fishing run.

Regression, held to what the change can break (owner, 2026-12-29: "only doing what can regress is crucial"). Passed: `hgss-route33`, `hgss-wild-catch-resume` and `:ss`, `hgss-milestone-complete` and `:plan`, `hgss-milestone-line`, `hgss-milestone-anchor`, `hgss-milestone-editor`, `hgss-milestone-existing`, `hgss-milestone-refusals`, `hgss-plan-refusals`, `rs-wild-run`, `rs-wild-shiny:found`, `rs-milestone-anchor`, `rs-milestone-seed`, `dashboard-alive`.

Failed on keyboard focus, not on the code: `hgss-wild-catch-resume:menu-open` and `rs-milestone-gender` (the cheat hotkey was not sent: Discord, then a RemoteRipple window, was in front) and `rs-wild-shiny` (armed and found its shiny; the disarming hotkey did not land). All three passed in the run below.

**After the rebase.** The branch was rebased onto `main` over the Diamond, Pearl and Platinum hunts (#1512, #1538), which changed the same Wild Encounter start and `BuildEncounter`. One short run on `5e6eefd0`, 2026-12-30, all five passed:

| Scenario | Seen |
|---|---|
| `hgss-fishing` | A cast refused away from water and closed with its two B presses, the walk to the anchor, five Old Rod battles logged, the save equal to its backup |
| `hgss-wild-catch-resume:menu-open` | A normal hunt on HeartGold: the shiny caught, Resume, the save |
| `rs-wild-shiny` | The shiny found on Sapphire, one Discord alert |
| `rs-milestone-gender` | The shiny male run from with its row full, then stopped at once the row was raised |
| `dp-wild-spin` | Ten battles by Spin on Diamond, each fled |

The three cheat scenarios sent the cheat key through EmuHawk's key pipe ([decision](../decisions/global.md#three-hgss-and-rs-scenarios-send-the-cheat-key-through-the-pipe-too)). The other fishing scenarios and the fishing on SoulSilver were not run again after the rebase.

**After the Cut check and the greyed labels (#1541).** One run on `6eaf9c12`, 2026-12-30, all three passed: `hgss-fishing` (the Start read "Cut is available" from the save's party and badge, then five battles), `hgss-fishing-refusals` (the new labels and the new "no path" sentence at Route 47) and `hgss-nav-cut` (the tree cut, walked through while gone, and a way round planned without the badge). `hgss-headbutt-greyed`, `rs-wild-refusals`, `rs-wild-sapphire` and `rs-wild-ruby` check the same labels and were not run again.

**One hour with the Old Rod.** 2026-12-30, on `9241011f`, HeartGold, Route 32, a new milestone, a throwaway spec: 148 encounters in 60 minutes, 195 casts, 47 of them without a bite, each closed with one B; no press sent again, no shiny, no heal trip, the save equal to its backup. An encounter whose first cast bit took 22.4 s, and each cast without a bite added 6.0 s. The lead followed, which raises the bite rate: 76% here. At the 25% of a lead that adds nothing, those times come to about 89 an hour (calculated, not run). The Super Rod made 14 encounters in 5 minutes, about 165 an hour, before it was stopped for this run.

Not run: the other scenarios `qa.ps1 select` names for this change (battles, catching, speed, trainers, walks, static hunts, phone stones, rates, Jirachi), whose code the feature did not change.

Not covered by any scenario: a cast refused later in a hunt, after one that worked (the refusal itself is seen in `hgss-fishing`), a lead that follows with full friendship, and a fishing hunt that starts behind a Cut tree: no QA save stands in Kanto with a rod, so that Start is proven by a unit test on the real map data (Route 8 to Vermilion City).

## Decided by the owner

2026-12-28, listed in the [research doc](../research/hgss-fishing.md#decided-by-the-owner).

- 2026-12-28, during the build, on the Rod choice: "actually the encounter types should be Fishing (Old Rod), Fishing (Good Rod), Fishing (Super Rod). this removes another dropdown." This replaces the one Fish type with a Rod choice beside it that this spec first had; FR-1, FR-3 and FR-4 are reworded for it.
