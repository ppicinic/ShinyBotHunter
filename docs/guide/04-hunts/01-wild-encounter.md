<!-- Derived from: ShinyBotHunter/BotEvents/WildEncounter/OrchestratorEvent.cs, ShinyBotHunter/Games/Hgss/HgssBattleOrchestratorEvent.cs, docs/specs/hgss-state-reader.md, ShinyBotHunter/BotEvents/WildEncounter/ChainedOrchestratorEvent.cs, ShinyBotHunter/Games/Hgss/LevelUpFlow.cs, ShinyBotHunter/BotControl/EventRegistry.cs ("Wild Encounter", "Chained Encounter", "Resume"), ShinyBotHunter/BotControl/BotService.cs (StartAsync, ResumeAsync, GetAvailableActions), ShinyBotHunter/BotEvents/WildEncounter/WildStart.cs (ValidateAndBuildLeg, StartWildEncounter, StartChainedEncounter), ShinyBotHunter/Dashboard/ViewRecords.cs (TargetType), ShinyBotHunter/Games/GameState.cs (TrainType), ShinyBotHunter/BotEvents/EncounterParams.cs, ShinyBotHunter/BotEvents/Target/PhaseTarget.cs, ShinyBotHunter/BotEvents/Target/ShinyTarget.cs, ShinyBotHunter/BotEvents/Target/NoTarget.cs, ShinyBotHunter/BotEvents/WildEncounter/RunEncounterEvent.cs, ShinyBotHunter/BotEvents/WildEncounter/SpinEncounterEvent.cs, ShinyBotHunter/Games/Hgss/HgssHeadbuttEncounterEvent.cs, ShinyBotHunter/Games/Hgss/HgssNavigatorEvent.cs, ShinyBotHunter/Games/Hgss/HgssFieldMove.cs (CutAsync, ReadCapabilityAsync), ShinyBotHunter/Games/Hgss/HgssFieldScript.cs, ShinyBotHunter/BotEvents/BattleReadiness.cs, PokemonDashboard/src/renderer/src/components/admin/actionSchema.ts (field labels), PokemonDashboard/src/renderer/src/components/admin/actionSchema.ts (encounter type choices), docs/specs/headbutt-encounter.md (FR-3 to FR-9), docs/specs/pickup-mode.md (FR-2 to FR-7), docs/research/pickup.md, PokemonDashboard/src/renderer/src/components/admin/EmulatorCard.tsx (Run and + Leg buttons), ApiHawk/CommandServer.cs (the M action), ShinyBotHunter/Pathfinding/Capability.cs (capabilities), ShinyBotHunter/Pathfinding/PathfindingService.cs (closest Pokemon Center node), ShinyBotHunter/Data/HGSS/graph.bin and mapreverselookup.json, OrchestratorEvent.cs (CheckForCatchAsync), ShinyBotHunter/Milestones/MilestonePicker.cs, ShinyBotHunter/Milestones/Milestone.cs (NoHuntYet), PokemonDashboard/src/renderer/src/components/admin/ActionParamFields.tsx (the milestone picker, milestoneFill, launchFill), ShinyBotHunter/Milestones/Goal.cs (GameFile.AnchorFor, MilestoneAnchor), ShinyBotHunter/Milestones/HeadbuttTrees.cs, OrchestratorEvent.cs (UseAnchor, AnchorWalkGoesOn), ShinyBotHunter/BotEvents/WildEncounter/WildStart.cs (EncounterTypeRefusal, AnchoredLeg, SetAnchorAsync), ShinyBotHunter/BotControl/BotService.cs (SetAnchorAsync, ClearAnchorAsync), ShinyBotHunter/Milestones/MilestoneFile.cs (AnchorTileStop), ShinyBotHunter/Controllers/BotController.cs (bot/anchor), ShinyBotHunter/Milestones/MilestonePicker.cs (Anchor, AnchorSet), PokemonDashboard/src/renderer/src/components/admin/EmulatorCard.tsx (the anchor line), PokemonDashboard/src/renderer/src/components/admin/MilestoneAnchorSection.tsx (Set anchor here, Clear), ShinyBotHunter/Games/Hgss/HgssPlanEvent.cs, ShinyBotHunter/BotEvents/Plans/HuntPlan.cs (Plan.Pick, Plan.StepActions), ShinyBotHunter/Milestones/MilestoneRows.cs (Counted, Wanted, TimeOfDay), ShinyBotHunter/Games/Hgss/HgssPlanEvent.cs (StartPlanAsync, RefusedAsStepAsync), ShinyBotHunter/BotControl/BotService.cs (SavePlanAsync, DeletePlanAsync, RenamePlanAsync), ShinyBotHunter/BotEvents/WildEncounter/WildStart.cs (BuildWildLegAsync), ShinyBotHunter/Milestones/PhaseInfoService.cs (OffFileRefusal), ShinyBotHunter/BotEvents/WildEncounter/OrchestratorEvent.cs (DecideOverworldAction, endsHere), ShinyBotHunter/Controllers/PhaseMetadataController.cs (plans), ShinyBotHunter/BotControl/EventRegistry.cs (PlanError), PokemonDashboard/src/renderer/src/components/admin/PlanEditorTab.tsx, ShinyBotHunter/Games/Hgss/HgssTogepiEggEvent.cs (EnsureStartPositionAsync), ShinyBotHunter/Games/Hgss/HgssPrimoEggEvent.cs (SoftResetAsync), ShinyBotHunter/Games/Hgss/HgssStaticEncounterEvent.cs (StaticEncounterRefusalAsync), RunEncounterEvent.cs (CloseRepelMessageAsync), ShinyBotHunter/Games/Gen4Rates.cs (Repel applies to land and surf only), ShinyBotHunter/Games/Hgss/HgssPlanEvent.cs (WalkThen, EndsAt), ShinyBotHunter/Games/Hgss/HgssPlanEvent.cs (StaticStepAsync), ShinyBotHunter/Games/Hgss/HgssPrimoEggEvent.cs (ReceivedEggRefusal), ShinyBotHunter/BotEvents/WildEncounter/WildStart.cs (EncounterTypeRefusal), ShinyBotHunter/Games/Hgss/HgssPrimoEggEvent.cs (StartAsync, ParkOnFullParty, PlanLeavesAsync), ShinyBotHunter/BotControl/EventRegistry.cs (StepError), docs/specs/static-encounter-milestones.md (FR-24 to FR-33), ShinyBotHunter/Games/Hgss/HgssProfile.cs (saveGame), ShinyBotHunter/Games/Hgss/HgssStaticStart.cs (SaveAsync), docs/research/static-encounter-milestones.md (readings 3a and 3b), ShinyBotHunter/BotEvents/WildEncounter/WildStart.cs (RodRefusal, ReadRodsAsync, RefuseMissingRodAsync), ShinyBotHunter/BotControl/BotService.cs (GetBotActionsAsync), ShinyBotHunter/Games/Hgss/HgssSession.cs (ReadRodsInBagAsync), ShinyBotHunter/Games/Hgss/HgssFishingEncounterEvent.cs, docs/specs/fishing-encounter.md (FR-1, FR-4, FR-7 to FR-11, Generated anchors), docs/research/hgss-fishing.md (Registering the rod), ShinyBotHunter/BotEvents/WildEncounter/WildStart.cs (RodMilestoneRefusal, FishingSpotRefusalAsync, LocationValues), ShinyBotHunter/Milestones/Milestone.cs (HuntableWith), ShinyBotHunter/Games/Hgss/HgssBattleOrchestratorEvent.cs (HandOverAsync), ShinyBotHunter/Games/Hgss/HgssAutoCatch.cs, ShinyBotHunter/Games/Hgss/HgssCatchTurn.cs, ShinyBotHunter/Pokedex/MoveEffects.cs, ShinyBotHunter/Pokedex/CatchValue.cs (Best), ShinyBotHunter/BotEvents/WildEncounter/OrchestratorEvent.cs (ResumeAfterBotCatchAsync), ShinyBotHunter/BotControl/BotEventRunner.cs (RunEventAsync), PokemonDashboard/src/renderer/src/components/admin/ActionParamFields.tsx (the Catch shinies automatically box), docs/specs/auto-catch.md (Rulings during the build) -->
# Wild and chained encounters

Part of the [ShinyBotHunter guide](../README.md)

## What does this hunt do?

The bot walks back and forth, turns on the spot, headbutts a tree, or fishes, until a wild battle starts. It reads the wild Pokémon, writes it to the encounter log, and then either runs away or fights. It stops when it finds a Pokémon you are hunting for, or when it has reached the goal you set. It can also catch that Pokémon itself and go on; see [Catch shinies automatically](#catch-shinies-automatically).

This page is for HeartGold and SoulSilver. Ruby and Sapphire have their own page: [Ruby and Sapphire wild encounters](08-rs-wild-encounter.md).

There are two actions for it on the dashboard:

- **Wild Encounter** runs one hunt.
- **Chained Encounter** runs several hunts one after another, each with its own settings, with no need for you between them. Each hunt in the chain is called a leg.

## What does your save need?

1. **An emulator that is already running with your save loaded.** These actions do not start an emulator. Start one first with **Launch Bot + Continue**, as [the dashboard page](../03-dashboard.md) describes.
2. **Your character standing on the tile you want to hunt from,** unless the milestone has an anchor: then the bot walks to the anchor first, from wherever your character stands (see [Where the hunt starts: the anchor](#where-the-hunt-starts-the-anchor)). The bot remembers that tile as home when the hunt starts. It walks back there after every trip to heal, and again before the hunt finishes.
3. **For walking back and forth (Encounter Type Run):** room to walk in a straight line from that tile, the same number of tiles each way. The bot paces left and right, or up and down, centred on where you stand.
4. **For turning on the spot (Encounter Type Spin):** nothing extra. The bot turns through the four directions without leaving the tile.
5. **For headbutting a tree (Encounter Type Headbutt):** stand on foot facing a headbutt tree, not on a bike or surfing, and have a Pokémon in your party that knows Headbutt. At a milestone whose location is a headbutt place, such as one made from `Azalea Town - Headbutt`, either pick a tree for this game file in the Milestone Editor, and the bot walks to it and faces it (see [Where the hunt starts: the anchor](#where-the-hunt-starts-the-anchor)), or stand facing one of that place's trees, and the bot headbutts it where you stand. With neither, **Run** is refused. At a milestone with no location, stand facing a tree as before. Every headbutt checks that there is a tree in front of you.
   If no Pokémon in your party knows Headbutt, the Headbutt choice is greyed out with "No Pokémon in your party knows Headbutt." after it. If it shows "The party could not be read; try again once the game is in the field." instead, get the game into the field, then start and cancel any hunt, or press the reload button beside Battler (shown when Train Type is Switch). Either makes the dashboard read your party again.
6. **For fishing (Encounter Type Fishing (Old Rod), Fishing (Good Rod) or Fishing (Super Rod)):** stand facing water, not surfing, and have that rod in your Key Items. The bot registers the rod itself. At a rod milestone the bot walks to the fishing spot first; see [Fish with a rod](#fish-with-a-rod).
   A type whose rod you do not have is greyed out with the reason after it, for example "The Good Rod is not in your Key Items." The three types can also show one of these:
   - "The Key Items could not be read; try again once the game is in the field.": get the game into the field, then start and cancel any hunt. The dashboard then reads your Key Items again.
   - "The party could not be read; try again once the game is in the field.": the bot could not read your party, so it did not look for the rods. Do the same as for Headbutt above.
7. **If the bot will fight (any Train Type other than None):** the Pokémon that does the fighting needs damaging moves with at least 3 PP between them, and more than a quarter of its HP. That is the Pokémon in your first party slot, or in Switch training the Pokémon in the Battler slot.

Before each walk the bot checks that your character is on the line, inside its two ends. Before each round of turning it checks that you are on the tile you started on. Otherwise it stops. It holds the direction until your character reaches the end of the range, then turns back, and keeps doing that until a battle starts. While your character is free to walk there is no time limit, so stand where walking starts wild battles, on a line nothing blocks. If something blocks it, your character stays pressed against it and the bot waits for a battle that does not come. If the field stops being free (a message, a script) and no battle starts within 15 s, the bot stops.

The bot looks up the nearest Pokémon Center on its own map of HeartGold and SoulSilver, which covers the whole game. It uses Cut when a party Pokémon knows it and you have the Hive Badge; no other field move: no Surf, Rock Smash, Waterfall, Whirlpool, Strength or Rock Climb.

If the bot cannot find a way from where it is to a Pokémon Center, it finishes the hunt where it stands instead of healing.

## Start a wild encounter hunt

1. On the dashboard, find the card for the emulator you started.
   You see the actions that emulator can run.
2. Pick **Wild Encounter**.
   You see its settings.
3. Fill in the settings, as the next section explains.
4. Press **Run**.
   The card shows the hunt as running.

How the action form works in general is on [the dashboard page](../03-dashboard.md).

### Fish with a rod

1. In the game, have the rod in your Key Items, and stand in the field with every menu and message closed.
2. On the emulator's card, pick **Wild Encounter**.
   You see its settings.
3. In **Milestone**, pick a milestone at a rod place, such as one made from `Route 32 - Old Rod`.
   **Encounter Type** changes to that rod's type, here **Fishing (Old Rod)**. If it goes back to `Select encounter type...`, that type is greyed out: open the list to read the reason.
4. Pick a **Target Type**, and a **Train Type** if you want the bot to fight.
5. Press **Run**.
   The bot walks to the milestone's fishing spot, turns to the water and casts.

Most rod places have a generated fishing spot: a tile beside the water and the way to face. To fish with a milestone that has no location and no anchor, stand facing the water yourself, pick the fishing type yourself, and press **Run**: the bot fishes where your character stands.

A rod milestone is hunted only with its own rod's type, and that type is refused at a grass, cave or headbutt milestone.

What the bot does with the rod:

- **It registers the rod** if it is not registered yet, through the bag. When both registered places are taken, it deselects the item on the Y button to make room, and the backend's window shows `[Fishing] Both registered slots were taken; deselected item <number> from slot 1 for rod <number>`.
- **It casts and waits for a bite.** On a bite it presses A once to hook the Pokémon, and the battle starts. When nothing bites or the Pokémon gets away, it closes the message and casts again.
- **It checks the tile and the facing before every cast.** After a heal trip it turns back to the water by itself.

In a chain, picking a rod milestone fills the leg's **Encounter Type** too, but the bot does not walk to the spot: it fishes where it stands, so stand facing the water before you press **Run**. A plan's step walks to its spot.

## What do the settings mean?

| What it means | Field on the dashboard |
|---|---|
| The milestone the encounters are filed under. With Target Type PhaseTarget or ShinyTarget, it is also the list of shiny Pokémon the hunt is trying to complete. It is a milestone you saved in the [Milestone Editor](../03-dashboard.md#make-a-milestone). One made from the game's data, such as from `Route 30 - Grass`, has a location: its Pokémon came from the game's own tables, but its amounts are its own. A milestone at a surf or rock smash place reads `(no hunt yet)` and Run is refused at it. A grass or cave milestone is hunted with Run or Spin, a headbutt milestone with Headbutt, a rod milestone with the fishing type of its rod. A milestone with an anchor is hunted from it; see [Where the hunt starts: the anchor](#where-the-hunt-starts-the-anchor). Run is refused with `<milestone> is archived.` or `<milestone> is not ticked for <game file>.` when the milestone was archived, or its game files changed, after you picked it. The list is on [the dashboard page](../03-dashboard.md#the-milestone-field). | Milestone |
| What counts as found. **PhaseTarget**: a shiny Pokémon the milestone still needs, counting only the ones caught in this game file. **ShinyTarget**: any shiny Pokémon. **NoTarget**: nothing is ever found, so the hunt is only for training and needs a Train Type other than None. With PhaseTarget and ShinyTarget, the hunt also ends once the milestone is complete. | Target Type |
| How to meet wild Pokémon. **Run**: walk back and forth in a straight line. **Spin**: turn on the spot. **Headbutt**: headbutt the tree you are facing. **Fishing (Old Rod)**, **Fishing (Good Rod)**, **Fishing (Super Rod)**: fish with that rod in the water you are facing. A choice your save cannot use is greyed out with the reason after it; see [What does your save need?](#what-does-your-save-need) | Encounter Type |
| How many tiles to walk each way from home, left and right (X Range) or up and down (Y Range). Shown only for Run. Fill in exactly one of the two, with a number above 0, and leave the other at 0. At a milestone with an anchor, picking the milestone fills Encounter Type and both ranges from the anchor (a rod milestone fills its fishing type, which has no range); what the fields show when you press **Run** is what is hunted. | X Range, Y Range |
| Whether to fight. **None**: run from every battle. **Standard**: the Pokémon in your first party slot fights every battle. **Switch**: the Pokémon in your first slot is sent out, then the bot switches to the Battler, which does the fighting. The Pokémon in the first slot still earns experience. | Train Type |
| The level to train to. Shown when Train Type is not None. A whole number above 0. Training is done when the Pokémon in your first party slot reaches it. 101 is never reached, so the bot keeps fighting until you cancel it; use that to farm items with Pickup. | Target Level (101 = no end) |
| The party slot of the Pokémon that fights in Switch training, from 2 to 6. Shown only for Switch. It starts at 2. | Battler |
| Whether to take the items your Pickup Pokémon find. Shown when Train Type is not None. Greyed out when no Pokémon in your party has the Pickup ability. See [Farming items with Pickup](#farming-items-with-pickup). | Pickup |
| Whether the bot catches the Pokémon you are hunting for itself, instead of waiting for you. Unticked at first. See [Catch shinies automatically](#catch-shinies-automatically). | Catch shinies automatically |

A shiny Pokémon that the hunt is not looking for is treated like any other wild Pokémon: the bot runs from it, or fights it when training.

## Where the hunt starts: the anchor

A milestone can have an anchor: a tile where its hunt starts, and how it is hunted there (Run along a line, Spin, or fishing). One you set in the Milestone Editor ([The anchor](../03-dashboard.md#the-anchor)) is kept on the milestone and used on every game file. Without one, a milestone with a location has its location's generated anchor, and most grass and cave places have one: a straight line of grass or cave floor, left and right whenever the place has such a line, and among those the one with a tile closest to a Pokémon Center. Most rod places have one too: a tile beside the water, and the way to face. A milestone with no location has none until you set one.

A milestone at a headbutt place uses the tree picked for this game file in the Milestone Editor: the bot walks to its stand and faces it. Which Pokémon a tree gives depends on your trainer ID, so the editor's list shows each tree's kind for your file and marks the ones that give nothing the milestone still needs. With no tree picked, the bot does not choose one: it headbutts the tree your character is facing, where it stands, and **Run** is refused when that is not one of the place's trees. A plan's step at a headbutt place needs a picked tree, since the plan walks between its steps. **Run** reads your trainer ID once, to know the kind of the tree it hunts, so the counts card can show each Pokémon's share there.

- **With an anchor,** pressing **Run** first walks your character to the anchor, the way the bot walks back from a Pokémon Center: with no field move but Cut, running from every wild battle on the way. Those Pokémon are still written to the encounter log, and a Pokémon you are hunting for still stops the bot. The anchor is then the hunt's home: heal trips come back to it, and the bot walks back to it before the hunt finishes.
- **Picking the milestone fills the form from the anchor:** Encounter Type Headbutt at a headbutt place; the rod's fishing type at a rod place, with or without an anchor; else Spin when the anchor has no range, else Run with its X Range and Y Range. You can change them, and **your edit wins**: the hunt walks to the anchor's tile and faces its way, then hunts with the Encounter Type and range the form shows when you press **Run**. Run with both ranges at 0 is refused, and so is any type but its own at a rod milestone. A plan's step that was saved without Encounter Type and ranges is hunted with the anchor's (see [Make a plan](../03-dashboard.md#make-a-plan)).
- **With no anchor,** the hunt starts where your character stands. A rod milestone is the exception: with no anchor, **Run** is refused.

Under the Wild Encounter settings, the card shows the picked milestone's anchor:

| The card shows | It means |
|---|---|
| `Anchor: map 34 (556, 376), run left-right ±4, generated` | The milestone's own anchor: game map 34, tile (556, 376), walking left and right 4 tiles each way. `run up-down ±<n>` and `spin` are the other two ways; a headbutt milestone's anchor reads `headbutt`. |
| The same ending `set on this milestone` | An anchor set on the milestone in the Milestone Editor. It replaces the generated one on every game file. |
| `Anchor: map 36 (467, 392), fish with the Old Rod, generated` | A rod milestone on HeartGold and SoulSilver: the tile beside the water, and the milestone's own rod. The way to face is shown in the Milestone Editor. |
| `No anchor: hunted where the bot stands` | The hunt starts where your character stands. |
| `No fishing spot: Run is refused until one is set in the Milestone Editor.` | A rod milestone on HeartGold and SoulSilver whose place has no generated fishing spot, with no anchor set. **Run** is refused until you set one. |
| `Anchor: map 36 (497, 278), headbutt, tree 2, chosen for this file` | A headbutt milestone with a tree picked for this game file: its stand and the tree's number. |
| `No tree chosen: headbutts the tree the bot is facing` | A headbutt milestone with no tree picked for this game file. |
| `Tree 3 chosen for this file has no stand; choose a tree again in the Milestone Editor.` | The tree picked for this file has no tile to stand on any more; **Run** is refused until you pick another or clear it. |

A milestone at a surf place on HeartGold and SoulSilver can show a generated anchor too (most surf places have one) and fills the form from it, but Run is still refused with `<place>: no hunt yet.`, naming the place, such as `Route 32 - Surf: no hunt yet.`: the bot does not surf to it yet.


### Set or clear an anchor

The anchor is set and cleared in the Admin window's **Milestone Editor**, on the saved milestone's **Anchor** section, not on the card: [The anchor](../03-dashboard.md#the-anchor) has the steps. In short: stand your character on the tile, pick the bot, pick **Run left-right**, **Run up-down** or **Spin** and the **Range**, and click **Set anchor here**. It is saved on the milestone at once and used on every game file that hunts it; **Clear** goes back to the generated anchor, or to none. At a rod milestone on HeartGold and SoulSilver there is no Run, Spin or **Range** to pick: stand your character facing the water, pick the bot, and click **Set anchor here**. Nothing is pressed in the game. The tile is not checked when you set it; **Run** checks it (see [If it stops early](#if-it-stops-early)). An anchor set or cleared during a hunt applies from the next **Run**.

At a headbutt place you pick a tree per game file there instead, from the list of that place's trees for the chosen bot's file, and **Clear** it there; [The anchor](../03-dashboard.md#the-anchor) describes the list.

A chained hunt does not use anchors: each leg starts where the bot stands.

## Plans: change hunts by the in-game clock

HeartGold and SoulSilver only. A plan runs one of several hunts by the game's own clock: for example Route 30 in the morning, Pickup training at Route 32 the rest of the day, and nothing at night. Ruby and Sapphire have no clock, so they have no **Plan** action.

You make a plan in the Admin window's **Plan Editor** tab; [Make a plan](../03-dashboard.md#make-a-plan) explains the form. Each step of a plan, a rule's or the default's, is one of three things:

- **Wild Encounter**: a whole Wild Encounter hunt, with every setting of the form above: its milestone, Target Type, Encounter Type, training, Pickup and **Catch shinies automatically**.
- **Static Encounter**: Primo's Slugma egg hunt, `Slugma (Primo's egg)`, with its milestone. See [A Static Encounter step](#a-static-encounter-step).
- **Wait**: the bot presses nothing until another step is picked.

### Run a plan

1. On an idle HeartGold or SoulSilver card, pick **Plan**.
2. In **Plan**, pick the saved plan.
3. Press **Run**.
   The card names the hunt `Plan Johto`, then `Plan Johto: Route 30 - Grass` once it has picked a step (the step's milestone), or `Plan Johto: Wait`.

If this game file has a **Follows the hunt** window (see [Watch the counts](../03-dashboard.md#watch-the-counts)), it moves to each step's milestone as the step starts.

### Which step runs

The plan reads the game's clock and picks the first rule, from the top, whose **When** and **Days** both match, or the default when none does. The game's time of day is morning 4:00 to 10:00, day 10:00 to 20:00, night 20:00 to 4:00. The backend's window shows each pick as `[Plan] Johto: Friday 21h picks Route 30 - Grass`, or `... picks Wait`.

- **A switch happens only between encounters.** The plan asks again at each decision of the step's hunt: after a battle, at the hunt's start (after any walk to its anchor), and after a heal trip comes back, before the next heal trip or Pickup visit. When the clock now picks another step, the hunt ends there and the next step starts. A Static Encounter step is asked once per egg instead; see [A Static Encounter step](#a-static-encounter-step). A battle, a heal trip or a walk in progress is never cut short, and a hunt waiting for you (a shiny the bot does not catch itself, a fainted Pokémon, a trainer) stays on its step until you press **Resume**.
- **Pickup items are not taken at a switch.** The Pickup visit comes after that decision, so the items found in the last battle before a switch stay held until the next Pickup step's visit.
- **The next step walks to its own anchor,** as a hunt's start does (see [Where the hunt starts: the anchor](#where-the-hunt-starts-the-anchor)). A step whose milestone has no anchor is hunted where your character stands when it starts, which after a switch is where the step before it stopped.
- **A step that finishes is skipped until the next Run.** When a step's hunt finishes on its own, as [How does it stop?](#how-does-it-stop) describes, the plan does not pick it again in this run: the next matching rule is taken, or the default. Running the plan again starts with every step open.
- **A step switched away from and picked again starts a new hunt.** A training step trains towards its own **Target Level (101 = no end)** again.

**Wait** presses nothing. It reads the game's clock every 60 s and starts the step the clock picks once it is not Wait. When nothing is left to pick (every matching step and the default are done), the plan waits the same way. If the clock stays on the same weekday and hour for 65 minutes, for example because the game is paused, the plan stops and waits for you; the backend's window shows `[Plan] Johto: the in-game clock stayed at Friday 21h for 65 minutes; waiting for Resume.` Press **Resume** once the game runs: the plan reads the clock again and picks a step.

### When the plan ends

**Plan ends** in the Plan Editor decides it:

- **Never (runs until cancelled)**: the plan keeps going until you cancel it. Once every step is done, it presses nothing, as in Wait.
- **When every shiny-hunt step is complete**: the plan ends once every step with Target Type PhaseTarget or ShinyTarget, and every Static Encounter step, has finished in this run or was complete when you pressed **Run**. A plan with no such step never ends on its own.

### When Run is refused

Each step is checked when you press **Run**, as its own Wild Encounter or Static Encounter would be, with what the game shows at that moment. A refusal names the step: every Wild Encounter refusal on this page, and every Static Encounter refusal on [the Primo egg page](06-primo-egg.md#if-it-stops-early) that comes at **Run**, comes with `Rule <n>: ` or `The default: ` in front, for example `Rule 2: Route 30 - Headbutt is not hunted with Run.` or `The default: Route 32 - Grass is not ticked for <game file>.` Wait steps are not checked.

| You see | It means |
|---|---|
| "No hunt plan named Johto." | The plan was deleted or renamed since you picked it. Pick it again. |
| A sentence starting `Rule <n>: ` or `The default: ` | That step would be refused as a Wild Encounter or a Static Encounter. Fix what the rest of the sentence says, in the game, the Milestone Editor or the Plan Editor. |
| `Rule <n>: <place> is hunted with Static Encounter.` | A Wild Encounter step's milestone is at one of the four static places, such as `Violet City - Primo's Slugma Egg`. Make the step a Static Encounter step in the Plan Editor. |

Whether the bot can walk to each anchor is not checked at Run, except for a step at a rod milestone: its fishing spot, and a way to it from where your character stands when you press **Run**, are checked then. A step whose anchor the bot cannot reach with no field move but Cut stops at the start of its walk with `[Orchestrator] <milestone>: no path to the anchor (<x>, <y>).` and waits; see [If it stops early](#if-it-stops-early).

### A Static Encounter step

Only `Slugma (Primo's egg)` can be a step. The three Sinjoh Ruins choices cannot: the Mystri Stage cannot be walked to from the rest of the game, and its hunt needs a party of one Arceus. The Plan Editor lists them greyed, and a saved plan with one is refused with `<step>: Dialga (Sinjoh Ruins) cannot be a plan step: the Mystri Stage cannot be walked to.` (or Palkia or Giratina).

When the plan picks the step:

1. The card names the step's milestone, and a **Follows the hunt** window moves to it, as for any step.
2. The bot walks to Primo's tile in the Violet City Pokémon Center, map 158 (12, 12), as a wild step walks to its anchor. A wild battle on the way is run from and written to the encounter log under the step's milestone. Any shiny met on the way stops the plan and waits for you, as in [When it finds a target](#when-it-finds-a-target-catch-it-and-press-resume); a trainer's challenge waits too. In both, **Resume** carries on the walk.
   With no way there, the backend's window shows `[Orchestrator] <milestone>: no path to the anchor (12, 12).` and the plan waits too, but **Resume** does not carry on that walk: it hands straight to the egg hunt's own walk to Primo, and if that walk meets a wild battle or finds no way either, the whole plan ends (see below). Before **Resume**, walk your character into the Violet City Pokémon Center yourself.
3. On Primo's tile it reads your party. With a Slugma or a Slugma egg in it, the step waits for you with `[PrimoEgg] parked: The party holds a Slugma or a Slugma egg, ...` in the backend's window, and nothing is saved; see [that message](06-primo-egg.md#if-it-stops-early) on the Primo egg page. With six Pokémon, the step waits for you with `[PrimoEgg] parked: Party is full (6/6). ...` in the backend's window, and nothing is saved. Put one Pokémon in the PC and press **Resume**.
4. It turns to face Primo and saves the game there. This save is what keeps what the steps before it did, their levels and Pickup items: without it, the egg hunt's first soft reset would undo them.
5. It hunts as [the Primo egg page](06-primo-egg.md#what-happens-in-each-attempt) describes.

Only a Slugma or a Slugma egg in the party, a full party and a failed save of a shiny make the step wait for you. Any other stop of the egg hunt, the ones listed on [the Primo egg page](06-primo-egg.md#if-it-stops-early) after **Run**, ends the whole plan: the backend's window shows `[BotService] Event 'Plan <name>' crashed` and the message, and the bot goes idle. The plan's **Run** refuses while a Slugma or a Slugma egg is in your party, with the step's name in front, as the warning on that page describes; that warning's case the bot cannot see yet applies to the plan too.

**The plan is asked once per egg, after the soft reset.** It is never asked while an egg is in the party: leaving then would carry the hatched Slugma and the spent egg into the next save. So every egg, the first included, runs in full once begun, and a rule can start up to one egg (about 14 minutes) late. The backend's window then shows `[PrimoEgg] after the reset the clock reads <weekday> <hour>h; the plan picks another step`, and the next step walks out from Primo's tile with no egg in the party.

- **A step left this way is not done.** When the plan picks it again, the bot walks in, saves and hunts again.
- **A step whose shiny hatched is done**: the game was saved with it, and the plan goes on with what the clock picks.
- **A step whose milestone is already complete on the game file at Run is never begun**: Primo gives the egg once per save, so walking in would end at "already received". The backend's window shows `[Plan] <plan>: <step>, <milestone>, is complete on <game file>; it is never begun`. A step whose milestone is not a saved milestone is treated the same way. Such a step is not checked for a free party slot or for a Slugma in the party.

At **Run**, a Static Encounter step is checked as its own Start would be: the choice, the milestone's place, and, unless its milestone is complete, no Slugma or Slugma egg in the party and a free party slot. For those two the bot reads your party; if it cannot, the step is refused with `Rule <n>: The party could not be read; try again once the game is in the field.` See [When Run is refused](#when-run-is-refused).

### Which actions can be steps

Wild Encounter, Static Encounter (Primo's egg only) and Wait. A saved plan with another action is refused with `<step>: <action> cannot be a plan step yet; a step is Wild Encounter or Static Encounter or Wait.`, and the Plan Editor offers only those three.

- **Chained Encounter** is not a step on the first cut of plans.
- **HGSS Togepi Egg** receives its egg with a fixed list of presses that works only from one tile, which the hunt walks to and saves on.

When "Repel's effect wore off..." comes up during a walk to a Pokémon Center or to an anchor, a plan step's included, the bot closes it with A and walks on from where your character stands. If the message does not close, the hunt waits; see [When something goes wrong](../07-when-something-goes-wrong.md).

## Start a chained hunt

1. On the emulator's card, pick **Chained Encounter**.
2. Press **+ Leg** once for each leg you want.
   You see one set of the settings above for each leg, labelled Leg 1, Leg 2 and so on.
3. Fill in each leg's settings.
4. Press **Run**.
   The card shows the chain as running.

The bot checks every leg's settings before it starts any of them, so a mistake in the last leg is refused straight away. Each leg ends by walking back home, so the next leg starts from the same tile.

For example, a chain can switch-train a Pokémon to level 20 in its first leg, then train it normally to level 30 in its second.

## What happens in each encounter?

1. The bot walks or turns until a wild battle starts. With a fishing type it casts until one does, as [Fish with a rod](#fish-with-a-rod) describes. With Headbutt, it presses A at the tree, answers Yes, and presses through the text until the battle starts. After every battle or heal it walks back to the tile you started on and turns to face the tree before the next headbutt.
   On a Run hunt, when "Repel's effect wore off..." comes up, the bot closes it itself: it waits for the message to wait for A, presses A once (and again only if the game shows the press was dropped), waits until your character is free to walk, and walks on along the line. The backend's window shows `[Repel] Repel's effect wore off: closed with <n> A, confirmed by <state>`. Spin takes no steps, so the message does not come up while turning.
2. It reads the wild Pokémon and writes it to the encounter log.
3. If it is a Pokémon you are hunting for, the bot stops and waits for you, and sends a shiny alert to [Discord](../05-discord.md). See [When it finds a target](#when-it-finds-a-target-catch-it-and-press-resume). With **Catch shinies automatically** ticked, it sends the alert and catches the Pokémon itself.
4. Otherwise, with Train Type None, it runs away.
5. When training, it fights with the move the bot's damage calculator picks. In Switch training it switches to the Battler first. If the switch does not work three times in a row, it runs from that battle instead.
6. It runs from a battle when the Pokémon fighting is down to a quarter of its HP or less, or has no PP left on damaging moves.
7. After a win, the bot handles level-ups, new moves and evolutions:
   - A new move goes into a free move slot without asking.
   - When the Pokémon already knows four moves, the bot asks you on Discord what to do. [The Discord page](../05-discord.md) explains the question and how to answer it.
   - Evolutions are allowed to happen. For evolutions that depend on the time of day, the bot goes by your PC's clock, and counts 8 pm to 4 am as night.

If the Pokémon that knows Headbutt is the one following you, it does the headbutt and swaps places with you, so you end up on the tile it stood on, behind you or beside you. The bot steps back and faces the tree each time. If a Pokémon that is not following you knows Headbutt, there is no swap.

## How does it heal?

Only when training. Before each encounter, the bot checks the Pokémon that will fight. If it is down to a quarter of its HP or less, or has fewer than 3 PP left across its damaging moves, the bot walks to the nearest Pokémon Center, heals, and walks back home. The backend's window shows why, as `[Orchestrator] heal trip: <name> HP <hp>/<max>, damaging PP <pp>`, or `[Orchestrator] heal trip: switch slot <n> is empty`, with the Battler slot as the dashboard numbers it.

It runs from any wild battle on the way there and back. Those Pokémon are still written to the encounter log, and a Pokémon you are hunting for still stops the bot, or is caught by it with **Catch shinies automatically** ticked.

With Train Type None the bot never heals. It does not fight then, except to catch a shiny with **Catch shinies automatically** ticked.

## Farming items with Pickup

Pokémon with the Pickup ability sometimes find an item after a battle. With **Pickup** ticked, the bot fights as Train Type says, and takes the items into your bag so the Pokémon can find more.

What your party needs:

- **A lead that wins.** The Pokémon in your first party slot (or the Battler, in Switch training) must knock the wild Pokémon out. Nothing is found after a battle the bot ran from.
- **Pokémon with the Pickup ability,** in any party slot. They do not have to fight.

How finding works:

- After each won battle, each Pickup Pokémon that holds nothing has a 1 in 10 chance to find an item.
- A Pokémon that already holds an item finds nothing. That is why the bot takes the items.
- What it finds depends on its level. At low levels it is mostly Potions, Antidotes, Super Potions, Great Balls, Repels and Escape Ropes. Higher levels give better items: Rare Candy starts to appear from level 21 and is more common from level 41. Leftovers appear, rarely, from level 81.

To farm:

1. Pick a Train Type other than None.
   You see the **Pickup** box.
2. Tick **Pickup**.
3. Set **Target Level (101 = no end)** to 101, so the hunt does not end on its own.
4. Press **Run**.

The box is greyed out with "No Pokémon in your party has the Pickup ability." after it when no Pokémon in your party has the ability. If it shows "The party could not be read; try again once the game is in the field." instead, get the game into the field, then start and cancel any hunt, or press the reload button beside Battler (shown when Train Type is Switch). Either makes the dashboard read your party again.

What a trip looks like: after every won battle, and once when the hunt starts, the bot opens the Pokémon menu and looks at the party list as you would (a Pokémon holding an item has an item icon on its card). It takes each held item into the bag, closes the menu, and goes back to the grass. That costs about 3 s per battle when nothing was found, and about 11 s when five items are taken. The items stay in your bag.

## What does it log?

Every wild Pokémon goes into the encounter log with the game, the milestone, the Pokémon, the time and the game file. A Pokémon you are hunting for is added to your caught Pokémon once you have caught it and pressed **Resume**, or once the bot has caught it and saved the game. [Your data](../06-your-data.md) explains where these are kept.

## When it finds a target: catch it and press Resume

With **Catch shinies automatically** ticked, the bot does this for you; see [Catch shinies automatically](#catch-shinies-automatically).

1. The card shows the bot waiting, and the shiny alert arrives on Discord.
   The battle is still on screen in the emulator.
2. In the emulator, catch the Pokémon yourself.
3. On the dashboard, press **Resume** on the card.
   The bot looks for the Pokémon in your party and your PC boxes. If it finds it, it saves the game with the same checked save the static hunts use: it touches Save, answers the two questions with A, presses nothing while the game writes, and closes the menu with B once the save is done. Only then does it record the Pokémon as caught. Then it carries on hunting, or finishes if that was the last one the milestone needed. Your character must be free to walk when you press **Resume**, with no menu open.

The save was checked on both HeartGold and SoulSilver: the values it reads are the same on both versions.

If the bot could not read your party and boxes, it stays waiting. Press **Resume** again.

If the save does not finish, the bot stays waiting with the Pokémon caught but not yet recorded, and says so in the backend's window and on Discord; see [the save after a catch stopped](#if-it-stops-early).

In a chained hunt, Resume carries on with the same leg, then the rest of the chain.

Catch it first. On **Resume** the bot looks in your party and boxes. If the Pokémon is not there (you ran from it, or it fainted), nothing is recorded as caught, and the hunt carries on as if it had not been found.

## Catch shinies automatically

HeartGold and SoulSilver only. Tick **Catch shinies automatically** and the bot catches the Pokémon you are hunting for itself, instead of waiting for you. The box is unticked at first. Each leg of a chain, and each Wild Encounter step of a plan, has its own box.

### Before you tick it

1. Put balls in your bag. The bot never throws a Master Ball, so bring others.
2. If you can, put a Pokémon that knows False Swipe and one that knows a sleep move in your party. The bot switches to them when it needs them. Neither is required.
3. Leave these out of your party:
   - A Pokémon with the ability Rough Skin, Poison Point, Flame Body or Effect Spore, or one holding a Jaboca Berry or a Rowap Berry. They can hurt the wild Pokémon when it attacks, and it can faint from that.
   - A traded Pokémon whose level is too high for your badges. It may not obey, and can use another move than the one the bot chose.
4. Tick **Catch shinies automatically**, fill in the other settings, and press **Run**.

The bot does not heal your party after such a battle, unless you are training (see [How does it heal?](#how-does-it-heal)). It does not buy balls either. Look at your party and your balls from time to time.

### Which Pokémon it catches

It catches what the hunt would otherwise stop for, including one it meets while it walks to a Pokémon Center, to the anchor or back. With PhaseTarget, a shiny the milestone does not need is passed, as without the box. Pick ShinyTarget to catch any shiny.

### What it does in the battle

The shiny alert arrives on Discord first, as always. Then, turn by turn:

1. **It weakens the wild Pokémon without making it faint.** It uses an attack only when even a critical hit would leave the wild Pokémon with HP.
2. **It puts it to sleep, or paralyzes it** when it has no sleep move that works. If the move misses, or the wild Pokémon wakes up, it tries again.
3. **It throws the ball with the best chance** of those in your bag, and throws again until the Pokémon is caught or the battle ends.

It switches Pokémon when another one in your party has the move it needs. When the wild Pokémon could make yours faint in one hit, the bot only throws balls. If yours faints, the bot sends out the one that can take a hit best.

Which attacks it uses:

- It attacks only with False Swipe and with plain attacks, ones that do damage and at most make the target flinch or change a stat, and never with one that can do anything else, such as burn, poison, trap or hit several times.
- It uses only False Swipe when the wild Pokémon knows a move that could change how much damage an attack does, such as Transform or Belly Drum.

Which wild Pokémon it treats differently:

- It does not attack a wild Pokémon that could faint by itself: one that knows Explosion, Self-Destruct, a move that hurts its user such as Take Down, Jump Kick or High Jump Kick, Thrash, Petal Dance or Outrage, a Ghost type that knows Curse, one with no PP left, or one that is losing HP to poison, a burn, a sandstorm or hail.
- It still uses a sleep or paralysis move on those when they have no status yet, and throws balls.
- It stops at once and waits for you when the wild Pokémon knows Teleport, Roar, Whirlwind, Memento, Healing Wish or Perish Song, because that move can end the battle.

### After the battle

- **Caught:** the bot gives no nickname. It looks for the Pokémon in your party and boxes, saves the game and records the catch, as **Resume** does after a catch by hand. Then the hunt goes on, or finishes if that was the last one the milestone needed.
- **Not caught:** you get one Discord message. The Pokémon stays in the encounter log as a shiny that was not caught, and the hunt goes on.
- **No Pokémon left:** when your last Pokémon faints, the hunt does not go on but waits for you.

If you cancel the hunt during the battle, the bot stops pressing and waits for you. Finish the battle by hand, then press **Resume**.

### What the messages mean

Each of these arrives on [Discord](../05-discord.md), once. `<game file>` and `<name>` stand for your game file and the Pokémon.

**You see** `<game file>: the shiny <name> was not caught: the wild Pokémon fainted. It stays on record as not caught. The hunt goes on.`, or the same with `the battle ended without a catch`.
**It means** the shiny is lost. With the second one, the battle ended another way, for example because the wild Pokémon fled.
**Do** nothing. The bot is hunting again.

**You see** `<game file>: the shiny <name> was not caught: no Pokémon was left to fight. It stays on record as not caught. The hunt is waiting: take the game back to the hunting place, then press Resume.`
**It means** all your Pokémon fainted, and the shiny is lost. The game sends your character to a Pokémon Center.
**Do** press through what the game shows, and heal your party if it needs it. Walk back to the tile the hunt started on, then press **Resume**.

**You see** `<game file>: the shiny <name> is waiting for you, auto-catch stopped: <reason>. Finish the battle by hand, then press Resume once the game stands in the field.`
**It means** the bot stopped and presses nothing more. The shiny is not lost: the battle is most likely still on screen. The reason is one of these:

| Reason | It means |
|---|---|
| `the wild Pokémon knows <move>` | The wild Pokémon knows one of the moves that can end the battle, such as Teleport. |
| `no ball is left to throw` | Your bag has no balls, or only Master Balls. |
| `the bag showed <item>, not the chosen <ball>` | The bag did not show the ball the bot had picked. It threw nothing and closed the bag. |
| `Waited for <what>` | The game did not show the screen the bot waited for. |

**Do** catch the Pokémon yourself in the emulator. If it is already caught, close the screens that are left. Once your character can walk, press **Resume**. The bot looks for the Pokémon, saves and records it, and the hunt goes on. If you lost it, press **Resume** all the same: nothing is recorded as caught.

**You see** `<game file>: auto-catch caught the shiny <name>, but it was not found in the party or the boxes, or they could not be read. It is not saved and not recorded. The hunt is waiting: look for it in the game, then press Resume to check once more. If it is still not found then, the hunt goes on without recording it.`
**It means** the bot saw the catch, but could not find the Pokémon afterwards. The game is not saved yet.
**Do** look for the Pokémon in your party and your boxes, and close every menu. Then press **Resume**. If you see the Pokémon in the game, save by hand before you press **Resume**, so that it is kept even if the bot does not find it.

**You see** `<game file>: the save after the catch stopped. ...`
**It means** the Pokémon is caught, but the save after it did not finish.
**Do** what [the save after a catch stopped](#if-it-stops-early) says.

## How does it stop?

- **It finishes.** Every row of the milestone has its amount in this game file, and any Target Level is reached. The bot walks home and the hunt completes. With NoTarget, reaching the Target Level is enough. A plan's step that finishes is skipped until the next Run; when the whole plan ends is its **Plan ends** setting, see [When the plan ends](#when-the-plan-ends).
- **It finishes where it stands.** It could not find a way home, or a way to a Pokémon Center.
- **It waits for you.** It found a Pokémon you are hunting for (see above), or it was catching one itself and [had to stop](#what-the-messages-mean). Or a trainer challenged your character. Or the Pokémon fighting fainted: take over in the emulator, then press **Resume**. Or the game stopped changing for too long while the bot waited for it. Or your character is off the run line, or off the tile it turns on. Or the field stayed locked for 15 s with no battle. Or it found no way to the milestone's anchor. Or a small tree on its way was not cut. Or, with Headbutt, the tree gave no Pokémon, there was no headbutt tree in front of you, or the bot could not get you back to the tile you started on. Or, with a fishing type, the game refused the rod, your character was not on the start tile, or a step of the fishing took too long. Or, with Pickup, a Pokémon still held an item after a trip, or a step of the trip took too long (see [If it stops early](#if-it-stops-early)).
- **You cancel it** from the dashboard, as [the dashboard page](../03-dashboard.md) describes.

## If it stops early

**You see** Run refused with "A x or y range must be supplied for Run Encounter Event".
**It means** Encounter Type is Run but both X Range and Y Range are 0.
**Do** put a number above 0 in one of them.

**You see** Run refused with "Only x or y range must be supplied, not both."
**It means** both X Range and Y Range have a number above 0.
**Do** set one of them back to 0.

**You see** Run refused with "X and Y range must be non-negative values".
**It means** one of the ranges is below 0.
**Do** use 0 or a number above it.

**You see** Run refused with "Route 30 - Grass: the anchor (550, 304) is not Grass." with the milestone's name, the anchor's tile, and `Grass` or `Cave`.
**It means** the milestone's anchor is not a tile of the milestone's grass, or of its cave floor, on the game's own map, so the milestone's Pokémon would not appear there. It is checked when you press Run, before any walk. Usually it is an anchor you set while standing on a path. Milestones with no location are not checked.
**Do** stand your character in the milestone's grass and click **Set anchor here** in the Milestone Editor again, or click **Clear** there to go back to the generated anchor.

**You see** Run refused with "Route 30 - Grass is not hunted with Headbutt.", "Route 30 - Headbutt is not hunted with Run." or the same with Spin.
**It means** Headbutt was picked at a grass or cave milestone, or Run or Spin at a headbutt milestone.
**Do** pick Run or Spin at a grass or cave milestone, and Headbutt at a headbutt one.

**You see** Run refused with "Route 32 - Old Rod is not hunted with Fishing (Good Rod).", the same with Run, Spin or Headbutt, or "Route 30 - Grass is not hunted with Fishing (Old Rod).".
**It means** the Encounter Type and the milestone do not agree. A rod milestone is hunted only with its own rod's type, and a fishing type only at a rod milestone. A milestone with no location takes any type.
**Do** at a rod milestone, pick that rod's own type in **Encounter Type**, for example **Fishing (Old Rod)** at an Old Rod milestone. For any other type, pick a milestone that fits it.

**You see** Run refused with "Route 4 - Old Rod: no fishing spot; stand facing its water and set the anchor in the Milestone Editor.", with the place's name.
**It means** the place has no generated fishing spot, and the milestone has no anchor set.
**Do** stand your character facing the place's water and click **Set anchor here** in the Milestone Editor, then press **Run** again.

**You see** Run refused with "Route 32 - Old Rod: the anchor (12, 8) is on map 34, which is not part of this location.", with the place, the anchor's tile and its map.
**It means** the anchor set on the milestone is somewhere else, so the milestone's Pokémon would not bite there.
**Do** stand facing the place's own water and click **Set anchor here** in the Milestone Editor again, or click **Clear** there to go back to the generated spot.

**You see** Run refused with "Route 32 - Old Rod: the anchor (467, 392) facing Down does not face water.", with the place, the anchor's tile and the way it faces.
**It means** the tile in front of the anchor is not water on the game's own map. Usually it is an anchor you set while facing away from the water.
**Do** face the water and click **Set anchor here** in the Milestone Editor again, or click **Clear** there to go back to the generated spot.

**You see** Run refused with "Route 32 - Old Rod: no path from where the bot stands to the anchor (467, 392). The only HM the bot uses is Cut, with the move in the party and the Hive Badge. Standing on the anchor, the hunt can start.", with the place and the anchor's tile.
**It means** the bot found no way from your character to the fishing spot. It uses Cut only when a party Pokémon knows it and you have the Hive Badge, and no other field move. Some fishing spots can only be reached with one.
**Do** walk your character to that tile yourself, or to a place with a clear way to it, and press **Run** again.

**You see** Run refused with "Violet City - Primo's Slugma Egg is hunted with Static Encounter.", or the same with a Sinjoh Ruins place.
**It means** the milestone was made at one of the four static places, which only the **Static Encounter** action hunts. The Wild Encounter form and the Plan Editor's Wild Encounter step do not list these milestones; you see this for one picked before it was attached to the place.
**Do** start a **Static Encounter** with it instead; see [Primo egg hunt](06-primo-egg.md) or [Static encounter hunt](07-static-encounter.md).

**You see** Run refused with "Sprout Tower - Cave: no hunting spot; choose Run or Spin.", with the place's name, for a plan's step after `Rule <n>: ` or `The default: `.
**It means** the step was saved with no Encounter Type, at a grass or cave milestone whose place has no generated anchor and that has none set, so there is nothing to take the Encounter Type and range from.
**Do** pick Run with a range, or Spin, for that step in the Plan Editor and click **Save plan**, or set an anchor on the milestone in the Milestone Editor.

**You see** Run refused with "Azalea Town - Headbutt: tree 3 chosen for HG-Main has no stand; choose another in the Milestone Editor.", with the place, the tree and the game file.
**It means** the tree picked for this game file has no tile to stand on any more, after the game's data changed. The bot does not pick another one for you.
**Do** pick another tree for this game file in the Milestone Editor, or clear the choice and stand facing a tree.

**You see** Run refused with "Azalea Town - Headbutt: no tree is chosen for HG-Main and the bot is not facing one of its trees; choose a tree in the Milestone Editor or stand facing one.", with the place and the game file.
**It means** no tree is picked for this game file, and the tile in front of your character is not one of that place's trees (or your character is on another map). Nothing was pressed.
**Do** pick a tree for the file in the Milestone Editor, or stand facing one of the place's trees and press **Run** again.

**You see** Run of a plan refused with "Rule 1: Azalea Town - Headbutt: no tree is chosen for HG-Main, and a plan walks between its steps; choose a tree in the Milestone Editor."
**It means** a plan's step is at a headbutt place with no tree picked for this game file. A plan walks between its steps, so it cannot rely on the tree you face.
**Do** pick a tree for the file in the Milestone Editor.

**You see** the Milestone Editor's **Set anchor here** refused with "Close any menu or message and stand in the field.", a range sentence such as "A x or y range must be supplied for Run Encounter Event", or one of the others in [When something goes wrong](../07-when-something-goes-wrong.md#the-anchor-in-the-milestone-editor).
**It means** the game was not in the free field when you clicked it, or the range is one Run would refuse. Nothing was stored.
**Do** close the menu or message, or fix the range, and click **Set anchor here** again.

**You see** the bot waiting, and the backend's window shows `[Orchestrator] Route 30 - Grass: no path to the anchor (556, 376).` with the milestone's name and the anchor's tile, after a `[Navigator] No path back to start from map=<map> (<x>,<y>) -- completing in place` line that says where your character stood.
**It means** at the start of the hunt, or of a plan's step, the bot found no way from where your character stood to the anchor with no field move but Cut. The hunt does not finish there: it waits, and nothing was hunted. Run checks this beforehand only at a rod milestone.
**Do** cancel the hunt, walk your character nearer the anchor (onto its map, or anywhere the bot can walk from with no field move but Cut), and press **Run** again. Or stand where you want to hunt and click **Set anchor here** in the Milestone Editor.

**You see** the bot waiting, and the backend's window shows `[Navigator] stopped:` with a sentence that names Cut, such as `Cut was refused: its script ended and the tree at (380, 265) still stands.`
**It means** the bot came to a small tree on its way and the tree was not cut.
**Do** close what the game shows. If the bot was on its way to a Pokémon Center, or walking home to finish the hunt, press **Resume** where you stand: it plans the walk again. If it was walking back after a heal, or to the milestone's anchor, walk to the start tile (the anchor) first, then press **Resume**.

**You see** Run refused with "TargetLevel must be a positive value when a train mode is enabled."
**It means** Train Type is Standard or Switch and Target Level is empty or 0.
**Do** fill in the level to train to.

**You see** Run refused with "A train mode must be supplied when TargetType is NoTarget, otherwise the event has no stopping condition."
**It means** NoTarget with Train Type None would never end.
**Do** pick Standard or Switch and a Target Level, or pick another Target Type.

**You see** Run refused with "SwitchSlot must be between 2 and 6 for Switch train mode."
**It means** the Battler is not a slot from 2 to 6.
**Do** pick a Battler from slot 2 to 6.

**You see** the bot run from a battle in Switch training, and its log says the switch "failed 3 times; fleeing".
**It means** the switch to the Battler did not take three times in a row.
**Do** check that the Battler slot holds the Pokémon you meant, then see [When something goes wrong](../07-when-something-goes-wrong.md).

**You see** Run refused with "No Pokémon in your party knows Headbutt."
**It means** the bot read your party when you pressed Run and no Pokémon in it knows the move. The greyed-out choice can be out of date if you changed your party in the game.
**Do** teach Headbutt to a Pokémon in your party, or pick Spin or Run.

**You see** Run refused with "The Old Rod is not in your Key Items.", or the same with the Good Rod or the Super Rod.
**It means** the bot read your Key Items when you pressed Run and the rod of the Encounter Type you picked is not there. In a chain, one of the legs needs that rod.
**Do** get the rod in the game, or pick the Encounter Type of a rod you have.

**You see** Run refused with "The Key Items could not be read; try again once the game is in the field."
**It means** you picked a fishing Encounter Type, and when you pressed Run the bot could not read your Key Items, for example because the game was still on the title screen.
**Do** wait until your character is standing in the game, then press **Run** again.

**You see** the Milestone Editor's tree list, or Run at a headbutt place, refused with "The trainer ID could not be read; list the trees once the game is in the field."
**It means** the list and Run read your trainer ID to know each tree's kind, and when you picked the bot or pressed Run it read your party but then could not read the ID, for example because the game changed screens in between.
**Do** wait until your character is standing still in the field, then pick the bot again.

**You see** the Milestone Editor's tree list, or Run at a headbutt place, refused with "The trainer ID read as 2318286077, but a party Pokémon with the visible ID 15613 has the full ID 81149; no headbutt tree can be chosen until the read is fixed." with your numbers.
**It means** the bot's read of your trainer ID disagrees with a Pokémon in your party that you caught yourself, so the kinds it would show could be wrong. The second half of the ID is read from an address taken from the game's source and not yet checked on the emulator; this sentence means it is wrong.
**Do** report it with the numbers. Until the read is fixed no headbutt hunt starts on this game file, with a tree picked or not; meanwhile hunt a place that is not a headbutt place, or another game file.

**You see** Run refused with "The party could not be read; try again once the game is in the field."
**It means** you picked Headbutt, and when you pressed Run the bot could not read your party, for example because the game was still on the title screen or in the middle of a screen change.
**Do** wait until your character is standing in the game, then press **Run** again.

**You see** the bot waiting, and the backend's window shows "Nothing in front of you starts a script; stand facing a headbutt tree."
**It means** a headbutt found nothing in front of you.
**Do** cancel the hunt, stand facing a headbutt tree, and start it again.

**You see** the bot waiting, and the backend's window shows "The thing in front of you is not a headbutt tree (script N)." with a number for N.
**It means** what you are facing starts something other than a headbutt.
**Do** cancel the hunt, stand facing a headbutt tree, and start it again.

**You see** the bot waiting, and the backend's window shows `[Headbutt] The tree in front of you gave no Pokémon. It may give none for your trainer ID, or a Repel is active.`
**It means** the headbutt ran to the end and no battle started. Some trees give nothing for some trainer IDs. A Repel does not stop headbutt battles: on HeartGold and SoulSilver a Repel applies to grass, caves and surfing only. The log line's "or a Repel is active" is wrong, and the Repel is not the cause.
**Do** cancel the hunt, stand facing another tree, and start it again. **Resume** would walk you back to the same tree.

**You see** the bot waiting with a message naming a tile and a facing.
**It means** after a battle the bot could not get you back to the tile you started on, facing the tree, even after a second try, or you ended up more than one step from the start tile, which a diagonal tile is too.
**Do** cancel the hunt, put your character back on the start tile facing the tree, and start it again.

**You see** the bot waiting, and the backend's window shows `[Fishing] The game refused the rod; the usual cause is not facing water. Stop the hunt, face the water and Start it again.`
**It means** the bot cast and the game said the rod cannot be used there. The bot closed the message.
**Do** cancel the hunt, stand facing the water, and press **Run** again. **Resume** would cast from the same tile, facing the same way.

**You see** the bot waiting, and the backend's window shows `[Fishing] The player is at (<x>, <y>), not on the start tile (<x>, <y>).`
**It means** before a cast, your character was not on the tile the bot fishes from.
**Do** walk your character to the start tile, the second one in the message, and press **Resume**. The bot turns to the water itself.

**You see** the bot waiting, and the backend's window shows `[Fishing] Waited for <what>, with <what it read>; the game state stayed <state>`, sometimes ending `If the bag or the start menu is open, close it before Resume.`
**It means** a step of turning, registering the rod, casting or hooking did not happen in time. The message names the step.
**Do** close any menu, bag or message in the emulator until your character stands in the field on the start tile, and press **Resume**. If a battle has started, finish it first.

**You see** Run refused with "Pickup needs a train mode: the Pokémon must be knocked out, not fled from."
**It means** Pickup is ticked but Train Type is None, so every battle would be run from and nothing would be found.
**Do** pick Standard or Switch, or untick Pickup.

**You see** Run refused with "No Pokémon in your party has the Pickup ability."
**It means** the bot read your party when you pressed Run and no Pokémon in it has the ability. The greyed-out box can be out of date if you changed your party in the game.
**Do** put a Pokémon with Pickup in your party, or untick Pickup.

**You see** the bot waiting, and the backend's window shows "Pickup: P still holds item N after the take; check the Pokémon menu." with a Pokémon for P and the item's number for N.
**It means** the bot went through the Pokémon menu, but that Pokémon still has its item.
**Do** take the item yourself in the emulator's Pokémon menu, close the menu, and press **Resume**. The bot reads your party again and carries on.

**You see** the bot waiting, and the backend's window shows a `[Pickup]` message naming a step of the trip and what the game showed.
**It means** the game did not reach the next screen of the trip in time, for example a message stayed on screen.
**Do** close any menu or message in the emulator until your character stands in the field, and press **Resume**. The bot reads your party again and carries on.

**You see** the bot waiting, and the backend's window shows `[Run] The player is off the run line. At (<x>, <y>); the line is <x or y> +-<range> from (<x>, <y>).`
**It means** before a walk, your character was not on the line, or was past one of its ends. A word in angle brackets stands for the value the bot fills in.
**Do** put your character back on the line, and press **Resume**.

**You see** the bot waiting, and the backend's window shows `[Spin] The player moved while turning. At (<x>, <y>), started on (<x>, <y>).`
**It means** before a round of turning, your character was not on the tile the hunt started on.
**Do** put your character back on the start tile, and press **Resume**.

**You see** the bot waiting, and the backend's window shows `[Battle] stopped: A trainer battle started on <map>.` followed by what the game showed. The same sentence goes to [Discord](../05-discord.md), once.
**It means** a trainer challenged your character on a Run or Spin hunt on HeartGold or SoulSilver. The bot pressed nothing and does not fight trainers. `<map>` is the game's name for the map, for example `R30`.
**Do** press through the speech and win the battle yourself. Once your character stands in the field, press **Resume**: the hunt carries on.

**You see** the bot waiting, and the backend's window shows `[Spin] Something other than a wild battle started. `, with `Waited for a battle within 15 s of the field leaving free; the game state stayed <state>` in that line's `Exception` field, after the exception type, or the same starting with `[Run]`.
**It means** something stopped your character walking, such as a message or a script, and no battle started within 15 s. On Ruby and Sapphire a locked field (a message, a script, a trainer) is handed to the battle after 4 s instead, and a lock that is not a trainer stops with `[RsBattle] stopped: Something other than a wild battle started.` about 15 s after it began; see [Ruby and Sapphire wild encounters](08-rs-wild-encounter.md#the-bot-stops-and-waits).
**Do** look at that emulator, finish what the game shows yourself (end or run from the battle, close the message) until your character can walk, put your character back on the start tile or the line, and press **Resume**.

**You see** the bot waiting, and the backend's window shows a warning from `ShinyBotHunter.BotEvents.WildEncounter.OrchestratorEvent` with `<file>: the save after the catch stopped. Waited for <what>; the game state stayed <state>, save counter <n>, last good sector <n>, save app <...>. The Pokémon is caught and still on the emulator; the catch is not recorded yet. The hunt is waiting: press Resume again once the game stands in the field, or save by hand and then press Resume.` Before it, the backend's window shows the save's own `[Static] <what>: ...` lines. If the emulator stopped answering during the save, the reads are replaced by `The emulator did not answer during the save (<error type>: <message>).` and the error follows the sentence. The same sentence goes to [Discord](../05-discord.md).
**It means** after Resume, or the bot after its own catch, found the Pokémon, a step of the save did not happen: the message names the step it waited for and what it read. The Pokémon is caught in the game but not recorded yet. The hunt is still waiting with the catch kept. If you pressed Resume with a menu open, the save stops at its first step, `a free field to save from`, with nothing pressed.
**Do** close any menu or save screen left open in the emulator until your character can walk, then press **Resume** again, as many times as it takes. Or save by hand and then press **Resume**. The bot records the catch once, after a save it saw finish.

For anything else, including the bot waiting because the game stopped changing, see [When something goes wrong](../07-when-something-goes-wrong.md).

## Why does it work this way?

How the bot reads what is on screen, and how long it waits before giving up, is in the [game-state reader spec](../../specs/hgss-state-reader.md).

Next: [HeartGold and SoulSilver starter hunt](02-hgss-starter.md)
