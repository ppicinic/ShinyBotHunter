<!-- Derived from: ShinyBotHunter/Games/Dppt/DpptProfile.cs (capabilities, rates, rateInputs, CloseJournalAsync), PokemonDashboard/src/renderer/src/components/admin/*, ShinyBotHunter/BotControl/EventRegistry.cs, ShinyBotHunter/BotControl/BotDtos.cs, ShinyBotHunter/Dashboard/ViewRecords.cs, PokemonDashboard/README.md, PokemonDashboard/src/renderer/src/components/AdminCard.tsx, PokemonDashboard/src/renderer/src/components/PhaseCard.tsx, PokemonDashboard/src/renderer/src/components/RecentPokemonCard.tsx, PokemonDashboard/src/renderer/src/components/admin/WindowLayoutTab.tsx, PokemonDashboard/src/renderer/src/windows/PickupWindow.tsx, PokemonDashboard/src/renderer/src/components/admin/AppearanceSection.tsx, PokemonDashboard/src/renderer/src/utils/theme.ts, PokemonDashboard/src/renderer/src/components/PokemonSprite.tsx, ShinyBotHunter/BotControl/BotService.cs (with CenterWarningAsync), ShinyBotHunter/BotControl/BotEventRunner.cs, ShinyBotHunter/Controllers/BotController.cs, ShinyBotHunter/Controllers/AdminController.cs, ShinyBotHunter/Emulators/BizHawkApiHawkLauncher.cs, ShinyBotHunter/Milestones/PhaseInfoService.cs, ShinyBotHunter/Milestones/MilestonePicker.cs, ShinyBotHunter/Controllers/PhaseMetadataController.cs (phaseinfo/{game}/{phase}/{gameFileName?}, RowNames, updatePhaseInfo, milestones/{game}/locations, milestones/{game}/locations/{locationId}/seed, milestones/{game}/defaults, milestones/{game}/{name}/location/{locationId} PUT, milestones/{game}/{name}/location DELETE, plans/steps, plans/{game}, PUT plans/{game}/{name}, plans/{game}/{name}/rename), ShinyBotHunter/Milestones/PhaseInfoService.cs (Seed, HiddenNow), ShinyBotHunter/Pokedex/PokemonMetadataService.cs (RowName), ShinyBotHunter/Milestones/GoalPresets.cs, ShinyBotHunter/Milestones/MilestoneRows.cs (Counted, Shares, TimeOfDay), ShinyBotHunter/Milestones/MilestoneCount.cs, ShinyBotHunter/Milestones/Backfill.cs (Suggestion), ShinyBotHunter/BotEvents/Plans/HuntPlan.cs (Plan.StepActions), ShinyBotHunter/Games/Hgss/HgssPlanEvent.cs (StepName, FollowHuntAsync), ShinyBotHunter/Games/Hgss/HgssPlanEvent.cs (StartPlanAsync), ShinyBotHunter/BotControl/BotService.cs (PlanInUseRefusal, SavePlanAsync, RenamePlanAsync, DeletePlanAsync, GetBotDashboardState), ShinyBotHunter/Milestones/PhaseInfoService.cs (OffFileRefusal), PokemonDashboard/src/renderer/src/context/AppContext.tsx, PokemonDashboard/src/shared/windowContracts.ts (recentWindowTitle, recentWindowsToOpen), PokemonDashboard/src/main/index.ts (setMinHeight), PokemonDashboard/src/main/windowManager.ts (syncPhaseWindows, syncRecentWindows, syncPickupWindows), ShinyBotHunter/Dashboard/AdminService.cs (SetRecentWindowsAsync, AddPickupGameFileAsync, RemovePickupGameFileAsync), docs/guide/01-install.md (Get the BizHawk fork, step 4), ShinyBotHunter/Data/HGSS/static-encounters.json, PokemonDashboard/src/renderer/src/components/admin/PlanEditorTab.tsx (stepSchemas, editorMilestones, the Static Encounter hint), PokemonDashboard/src/renderer/src/components/admin/MilestoneAnchorSection.tsx (staticAnchorLine, staticEncounterLine, the static Anchor section and hint), PokemonDashboard/src/renderer/src/components/admin/milestoneSaveRules.ts (saveRefusal), ShinyBotHunter/BotEvents/WildEncounter/WildStart.cs (DisabledByCapabilities, CenterWarningAsync, AnchoredLeg, AnchorRefusal's static and no-walk sentences), docs/specs/static-encounter-milestones.md (FR-8 to FR-13, FR-24, FR-25), ShinyBotHunter/Persistence/PokemonPersistenceService.cs (PhaseEncounterCache), ShinyBotHunter/Milestones/CaughtResync.cs (Draft, CommitAsync), ShinyBotHunter/BotEvents/WildEncounter/OrchestratorEvent.cs (CheckForCatchAsync), ShinyBotHunter/BotControl/BotService.cs (ResyncRefusal, ResyncAsync, ReadPartyAndBoxesAsync), docs/specs/caught-resync.md, ShinyBotHunter/Games/Hgss/HgssBattleOrchestratorEvent.cs (StopForTrainerAsync), ShinyBotHunter/BotEvents/WildEncounter/RunEncounterEvent.cs (ExecuteWithResultAsync), ShinyBotHunter/BotEvents/WildEncounter/SpinEncounterEvent.cs (ExecuteWithResultAsync), ShinyBotHunter/Games/Hgss/HgssPhoneStonesEvent.cs (StopAsync), ShinyBotHunter/BotControl/BotService.cs (FollowedMilestone), ShinyBotHunter/Milestones/Milestone.cs (HuntableWith, NoHuntYet), ShinyBotHunter/BotEvents/WildEncounter/WildStart.cs (DisabledByCapabilities, RodRefusal, LocationValues), ShinyBotHunter/Games/Hgss/HgssBattleOrchestratorEvent.cs (HandOverAsync) -->
# The dashboard

Part of the [ShinyBotHunter guide](README.md)

The dashboard is where you start and stop everything the bot does. This page walks through each screen. How to start the dashboard itself is on the [Install](01-install.md) page.

## What do you see when the dashboard opens?

The dashboard is a set of separate windows:

- **Admin**: the control panel. Everything on this page except the counts happens here.
- **Recent Encounters**: the latest Pokémon the bot has met, in one window for every game set, or one window per named Recent Encounters window (see [One Recent Encounters window per stream](#one-recent-encounters-window-per-stream)).
- **One counts window per subscription**: the counts for one milestone, or for whatever milestone a game file is hunting (see [Watch the counts](#watch-the-counts)).
- **One Pickup items window per game file you add**: the items a Pickup hunt has taken (see [Watch the Pickup items](#watch-the-pickup-items)).

Each is its own window. Move and resize them like any other window; the dashboard remembers where they were and puts them back the next time you open it.

The Admin window has six tabs, in this order:

1. **Dashboard Config**: the look of the windows (themes), which counts windows are open, how many recent encounters to show, the Recent Encounters windows, and the Pickup items windows.
2. **Bot Control**: launch emulators, and start, resume and cancel hunts.
3. **Milestone Editor**: make and change milestones (see [Make a milestone](#make-a-milestone)).
4. **Plan Editor**: make and change plans, which switch a HeartGold or SoulSilver hunt by the in-game clock (see [Make a plan](#make-a-plan)).
5. **Resync**: update caught Pokémon that have evolved since (see [Resync after an evolution](#resync-after-an-evolution)).
6. **Window Layout**: set window positions and sizes by number.

A seventh tab, **Dev Mode**, appears only when macro recording is switched on in the bot's settings. It is for changing the bot, not for running hunts, and this guide does not cover it.

## Launch an emulator

1. In the Admin window, click the **Bot Control** tab.
2. Under **Start Action**, find the **Launch Bot** box.
3. In **Game**, pick the game file you want to play.
4. Optional: tick **Sound On** to hear the game (see [Turn the sound on](#turn-the-sound-on)).
5. Click **Start**.

You see a green message `Started "Launch Bot"` beside the box, and a new entry under **Active Emulators**: a number such as `#1`, then its name (once a hunt is started, the hunt's milestone, such as `Route 30 - Grass`, or its plan, such as `Plan Johto`, which reads `Plan Johto: Route 30 - Grass` once the plan has picked a step, or `Plan Johto: Wait`). When nothing is running, **Active Emulators** reads "No active emulators."

**Launch Bot + Continue** works the same way. After the emulator opens, it presses Continue on the game's menu for you, so the game loads your save. On Diamond, Pearl and Platinum it also closes the journal if the game opens it. On Ruby, Sapphire, HeartGold and SoulSilver it first waits until the game's opening takes buttons; if that does not happen within 35 s, nothing is pressed and you see a red message ending "Nothing was pressed." Its entry under **Active Emulators** only appears once the game has loaded and you are standing in the field, so nothing reads the game before then.

**Start** stays greyed out until every field the box needs is filled in.

## Turn the sound on

**Sound On** is a checkbox on **Launch Bot** and **Launch Bot + Continue** only.

- Ticked: the emulator starts with the settings file `config_sound_on.ini` from your BizHawk folder.
- Not ticked: the emulator starts with its usual settings.

Setting up the BizHawk folder is on the [Install](01-install.md) page.

How to make `config_sound_on.ini` is in [Install](01-install.md#get-the-bizhawk-fork), step 4. It is a copy of `config.ini` made while the sound was on.

## Start a hunt that launches its own emulators

Two more boxes under **Start Action** start a hunt that opens its own emulators.

**Shiny Starter Hunt**

This hunt has to be the only thing running, so close any emulators first.

1. In **Game**, pick the game family: **HeartGold / SoulSilver**, **Ruby / Sapphire**, **Diamond / Pearl** or **Platinum**.
2. HeartGold / SoulSilver needs nothing else. Click **Start**.
3. The other three show more fields:
   - **Milestone** (Ruby / Sapphire only): where the encounters are filed.
   - **Emulators**: how many emulators to run at once.
   - One or more **Starter** entries, each with **Game** (only the game files of the chosen family), **Starter** (the starters of the chosen game), and the optional **RecordingName** and **RequireFemale**. Click **+ Starter** to add an entry; **Remove** takes one away.
   - On Diamond / Pearl and Platinum each entry also has **Milestone** (the milestones of that entry's game file), **TrainerName**, **TrainerGender** (Boy or Girl) and **RivalName**. **Start** stays greyed until Milestone, TrainerName and RivalName are filled in every entry.
4. Click **Start**.

**Wishmaker Jirachi Hunt**

1. In **Game**, pick the game file. Only the Ruby and Sapphire game files the bot is tested on are offered.
2. In **Milestone**, pick where the encounters are filed.
3. Click **Start**.

**Milestone** stays greyed out and reads "Pick a game first" until you choose a game. It then lists only that game's milestones.

What each choice means is on the hunt's own page:

- [HeartGold and SoulSilver starter hunt](04-hunts/02-hgss-starter.md)
- [Ruby and Sapphire starter hunt](04-hunts/03-rs-starter.md)
- [Diamond, Pearl and Platinum starter hunt](04-hunts/09-dppt-starter.md)
- [Wishmaker Jirachi hunt](04-hunts/05-wishmaker-jirachi.md)

## Start an action on a running emulator

Every entry under **Active Emulators** shows the actions that emulator can take right now.

1. If there is more than one action, click its name in the row of buttons to show its form.
2. Fill in the form.
3. Click **Run**.

You see a green message such as `Started "Wild Encounter" on bot #1`, or a red message saying why it did not start.

### The Milestone field

On an emulator's form, **Milestone** lists the milestones saved in the [Milestone Editor](#make-a-milestone) that are offered on that emulator's game file: the ones with that file ticked under **Game files**, or with no file ticked, and not archived. They are in name order, and numbers in a name count as numbers, so `1-4` comes before `1-10`. The wild places in the game's data are not listed here by themselves: make a milestone from one first.

- **Wild Encounter** and each leg of **Chained Encounter** list all of them except the milestones at a static place (see [From the game's data](#from-the-games-data)), which only **Static Encounter** hunts.
- **Static Encounter** lists the milestones at a static place and the milestones with no location.
- **HGSS Togepi Egg** lists only the milestones with no location.

Under the list, **Incomplete only** hides the milestones that are complete on this game file.

A milestone the bot cannot hunt yet reads `(no hunt yet)` after its name: one whose location is met by surfing or rock smash, and by a rod too on every game but HeartGold and SoulSilver. You can pick it, but Run is refused with the reason. On HeartGold and SoulSilver most surf places now have a generated anchor, which the anchor line shows and the form fills from, but Run is still refused at them.

On **Wild Encounter**, a line under the settings shows the picked milestone's anchor, the tile its hunt starts from, or `No anchor: hunted where the bot stands`. At a rod milestone on HeartGold and SoulSilver with no fishing spot it reads `No fishing spot: Run is refused until one is set in the Milestone Editor.` instead. It ends `set on this milestone` for an anchor set in the [Milestone Editor](#the-anchor) or `generated` for the place's own. The anchor is set and cleared in the Milestone Editor, not here; [Where the hunt starts: the anchor](04-hunts/01-wild-encounter.md#where-the-hunt-starts-the-anchor) explains it.

On a Diamond, Pearl or Platinum **Wild Encounter** with a train mode, an amber line under **Train Type** warns when the bot knows no way on foot from the hunting spot to a Pokémon Center and back; it does not stop you from pressing **Run** ([what to do](04-hunts/11-dp-wild-encounter.md#start-the-hunt)).

On **Static Encounter**, picking a milestone at a static place sets **Static Encounter** to that place's encounter, such as `Slugma (Primo's egg)` for `Violet City - Primo's Slugma Egg`; a milestone with no location sets nothing. A line under **Static Encounter** shows where the chosen encounter's hunt starts, from the game's data: `Anchor: map 158 (12, 12), facing up, from the game data. The bot walks there and saves before the first attempt.`, or `Pick an encounter to see where the hunt starts.` while none is chosen. A milestone at a static place picked with another encounter is refused at **Run**: `<milestone> is at <place>, not <encounter>.`

On **Wild Encounter**, picking a milestone fills **Encounter Type**, **X Range** and **Y Range**: **Headbutt** with both ranges 0 at a headbutt place, with or without an anchor; on HeartGold and SoulSilver, the rod's own type, such as **Fishing (Old Rod)**, with both ranges 0 at a rod place, with or without an anchor; else, from its anchor (the one set on the milestone, else the place's generated one), **Spin** when the anchor has no range, else **Run** with its range. The fields stay editable, and what they show when you press **Run** is what is hunted. Any other milestone with no anchor fills nothing. A **Chained Encounter** leg fills from a rod milestone only.

An emulator offers only the actions its game supports, and only while it is not busy. While an action is running, the entry shows no actions; you can only cancel it.

While a Ruby or Sapphire wild hunt runs, its entry can show small grey lines under its name, each naming something in your save that slows the hunt. These are the [speed lines](04-hunts/08-rs-wild-encounter.md#the-speed-lines).

## What each action asks for

The actions, in the order the dashboard lists them. "Start Action" is the list on the Bot Control tab; "Emulator" means under an entry in **Active Emulators**.

| Action | Where | Fields | More |
|---|---|---|---|
| Launch Bot | Start Action | **Game**; optional **Sound On** | [Launch an emulator](#launch-an-emulator) |
| Launch Bot + Continue | Start Action | **Game**; optional **Sound On** | [Launch an emulator](#launch-an-emulator) |
| Shiny Starter Hunt | Start Action | **Game** (HeartGold / SoulSilver, Ruby / Sapphire, Diamond / Pearl or Platinum). For all but HeartGold / SoulSilver: **Emulators** and one or more **Starter** entries, each with **Game**, **Starter** (the starters of the chosen game), optional **RecordingName** and optional **RequireFemale**. Ruby / Sapphire also takes **Milestone** for the hunt; on Diamond / Pearl and Platinum each entry takes **Milestone**, **TrainerName**, optional **TrainerGender** (Boy or Girl) and **RivalName** instead | [HGSS starter](04-hunts/02-hgss-starter.md), [RS starter](04-hunts/03-rs-starter.md), [DPPt starter](04-hunts/09-dppt-starter.md) |
| Wishmaker Jirachi Hunt | Start Action | **Game**, **Milestone** | [Wishmaker Jirachi](04-hunts/05-wishmaker-jirachi.md) |
| Wild Encounter | Emulator | **Milestone** (see [The Milestone field](#the-milestone-field)); **Target Type** (PhaseTarget, ShinyTarget or NoTarget); **Encounter Type** (Spin, Run, Headbutt, Fishing (Old Rod), Fishing (Good Rod) or Fishing (Super Rod); one your save cannot use is greyed out with the reason after it); optional **Train Type** (None, Standard or Switch; starts at None); on HeartGold and SoulSilver, optional **Catch shinies automatically** (a checkbox, unticked at first; see [Catch shinies automatically](04-hunts/01-wild-encounter.md#catch-shinies-automatically)). Only when Encounter Type is Run: **X Range** and **Y Range** (start at 0). Only when Train Type is not None: **Target Level (101 = no end)** and **Pickup** (a checkbox, greyed out with the reason when no Pokémon in your party has the Pickup ability). Only when Train Type is Switch: **Battler**, a list of the Pokémon in the game's party right now (slot 1 is never offered; starts at slot 2), with a reload button beside it. For Ruby and Sapphire, and for Diamond, Pearl and Platinum, Headbutt and the three fishing types are greyed out. For Diamond, Pearl and Platinum, Pickup is always greyed out, with `Diamond and Pearl have no Pickup yet.` or `Platinum has no Pickup yet.` | [Wild and chained encounters](04-hunts/01-wild-encounter.md), [RS wild encounters](04-hunts/08-rs-wild-encounter.md), [DPPt wild encounters](04-hunts/11-dp-wild-encounter.md) |
| Chained Encounter | Emulator | The same fields as Wild Encounter, once per leg. **+ Leg** adds a leg, **Remove** drops one. Every leg must be filled in before **Run** works. HeartGold and SoulSilver only | [Wild and chained encounters](04-hunts/01-wild-encounter.md) |
| HGSS Togepi Egg | Emulator | **Milestone** (only the milestones with no location) | [Togepi egg hunt](04-hunts/04-togepi-egg.md) |
| Static Encounter | Emulator | **Milestone** (the milestones at a static place and those with no location), **Static Encounter** (a list from the game's data: Dialga (Sinjoh Ruins), Palkia (Sinjoh Ruins), Giratina (Sinjoh Ruins), Slugma (Primo's egg)). HeartGold and SoulSilver only | [Static encounter hunt](04-hunts/07-static-encounter.md) (the first three), [Primo egg hunt](04-hunts/06-primo-egg.md) (Slugma) |
| Phone Stones | Emulator | **Leaf Stones** and **Fire Stones**, a box each, at least one ticked; beside a ticked one, how many should be in the bag (1 to 99, starts at 1). No milestone. HeartGold and SoulSilver only | [Phone Stones](04-hunts/10-phone-stones.md) |
| Plan | Emulator | **Plan** (a list of the game's saved plans). HeartGold and SoulSilver only | [Make a plan](#make-a-plan), [Plans](04-hunts/01-wild-encounter.md#plans-change-hunts-by-the-in-game-clock) |
| Resume | Emulator | None | [Resume a hunt that is waiting](#resume-a-hunt-that-is-waiting) |

## Make a milestone

A milestone is a list of the Pokémon you want, and how many of each. When you start a hunt you pick a milestone, the hunt's encounters are filed under it, and the counts windows show them per milestone. Shinies are counted per game file: one caught on a file counts for that Pokémon in every milestone hunted on that file.

Every milestone is one you save here. There are two ways to start one, and both begin the same way:

1. In the Admin window, click the **Milestone Editor** tab.
2. In the first list, pick the game: **HGSS**, **RS**, **DP** or **Pt**.

### From the game's data

1. Click **New from game data**. It is greyed out until the game's places have loaded.
2. In **Location**, pick the place. The list holds every wild place of the game, grouped by how Pokémon are met there (**Land**, **Surf**, **Old Rod**, **Good Rod**, **Super Rod**, **Rock Smash**, **Headbutt**), each named like `Route 30 - Grass`, then on HeartGold and SoulSilver three more sections: **Static**, then **Hoenn Sound** and **Sinnoh Sound**. **Static** holds the four places hunted with **Static Encounter**, in this order: `Sinjoh Ruins - Dialga`, `Sinjoh Ruins - Palkia`, `Sinjoh Ruins - Giratina` and `Violet City - Primo's Slugma Egg`. They are written by hand into the game's data that comes with the bot, each with its one Pokémon and the tile its hunt starts from. A sound entry is a grass or cave place with that sound playing on the radio, such as `Route 30 - Grass - Hoenn Sound`: its rows are the place's Pokémon with the sound on, including the ones only that sound calls (Whismur and Linoone on Route 30). The plain entry of a place does not list them. The bot does not tune the radio or check that a sound is playing, so tune it in the game before you start a hunt on a sound entry. On Diamond, Pearl and Platinum the list holds **Land**, **Surf**, **Old Rod**, **Good Rod** and **Super Rod**, then **Static**. **Static** there holds the three starter places of the game, such as `Lake Verity - Turtwig` and `Route 201 - Turtwig`; the bot ships a milestone for each (see [Diamond, Pearl and Platinum starter hunt](04-hunts/09-dppt-starter.md)). The list starts at the first one.
3. In **Load species of**, pick **Both versions** or one version: **HeartGold only** and **SoulSilver only**, **Ruby only** and **Sapphire only**, **Diamond only** and **Pearl only**, or **Platinum only**. It starts at **Both versions**.
4. In **Preset**, pick how the amounts and the **Hide** ticks are filled. It starts at **Living dex**. On Diamond, Pearl and Platinum the list has two living dex presets: **LivingDex (male sprites)**, which is **Living dex** under another name and is where it starts, and **LivingDex (female sprites)**. What this page says of **Living dex** holds for both, except the amounts of the male and female rows. The rows are the same under every preset, except Unown's and the evolutions **Living dex** adds: one row for each Pokémon of the place that accepts any form, and on HeartGold and SoulSilver, Diamond and Pearl, and Platinum, for a Pokémon with a female form, a male row and a female row after it (**Require form** ticked, the female row's form code ending `;f`). Ruby and Sapphire have only the any-form rows. Unown is 28 letter rows under **Living dex**, and one any-form row under every other preset. A static place has one any-form row, its Pokémon, at 1 under **Living dex** and 0 under every other preset: the game gives that Pokémon once per save. You can change the amount.
   - **None (all 0)**: every amount is 0, nothing hidden.
   - **Living dex**: each any-form row counts the Pokémon itself plus each one it can still evolve into in that game: Weedle 3, Kakuna 2, Beedrill 1. Nincada is 2, because one Nincada gives both Ninjask and Shedinja. A male row counts only those of them that have a female form and can be male, and a female row is at 0. For Zubat: 3 any form, 2 male (Zubat and Golbat; Crobat has no female form), 0 female. For Golbat: 2, 1, 0. The male row of a Pokémon that is never male, such as Nidoran♀, is at 0. Unown is one row per letter, 28 in all, at 1 each. At a wild place it also adds, last, a row at 0 with **Hide** ticked for each later evolution that cannot be met there in either version, such as Beedrill on Route 30, but none for Shedinja. Such a row asks for nothing; untick **Hide** to see that Pokémon's own catches on the counts window. The preset also ticks [Later evolutions cover earlier ones](#later-evolutions-cover-earlier-ones).
   - **LivingDex (female sprites)** (only on Diamond, Pearl and Platinum): as **Living dex**, with the female row in place of the male one. The female row counts the Pokémon itself and each one it can still evolve into, only those that have a female form and can be female, and the male row is at 0. For Zubat: 3 any form, 0 male, 2 female. A Pokémon that is never male has its amount here too: Chansey is 2, 0, 2. Combee is 2, 0, 2, because only a female becomes Vespiquen. A Pokémon with no female form has only its any-form row, such as Geodude at 3.
   - **Female forms** (only on HeartGold and SoulSilver): a female row counts the Pokémon itself and each one it can still evolve into, only those with a female form (Zubat 2, Golbat 1); the male row at 0, and that Pokémon's any-form row at 0 and hidden. A Pokémon with no female form keeps its any-form row at 0, shown.
   - **Version exclusives**: an any-form row at 1 for each Pokémon that one version has in the wild and the other has nowhere in the game (with one version picked, only that version's), and 0 for the rest; every male and female row at 0 and hidden. Not on Platinum, which has no second version.
5. The name box is filled with the place's name. Change it if you like.
6. Change the rows: type another **Amount**, tick or untick **Hide**, click the cross at the end of a row to remove it, or click **+ Add** for a row of your own. A row from the game's data keeps its Pokémon and form; only its amount, its **Hide** tick and what covers it can change.
7. Click **Save Milestone**. Nothing is stored before that, as the line under the button says.

Picking another version or preset fills the amounts and the **Hide** ticks again, but keeps every amount you typed, every **Hide** tick you changed, every **Covered by** choice you made, **Later evolutions cover earlier ones** as you left it if you clicked it, every row you removed and every row you added; the hint beside **Preset** reads "Fills the amounts and the Hide ticks. One you changed yourself is kept." Picking another location starts over, with that place's name in the name box; the version and preset stay.

The rows have the columns **Pokémon**, **When**, **Version**, **Amount** and **Hide**, and **Covered by** while [Later evolutions cover earlier ones](#later-evolutions-cover-earlier-ones) is ticked:

- **When**: `morning`, `day` or `night` for when the Pokémon can be met there, or `all day`. It is shown only when some Pokémon of the place can be met at some times of day only, so never on Ruby and Sapphire, which have no clock. An evolution added by **Living dex** shows nothing here.
- **Version**: the version that has the Pokémon there, when only one does, or `both`, which an evolution added by **Living dex** also shows.
- **Hide**: ticked, the row is not drawn on the counts windows. It still counts in **Encounters** and **Phase**, and a hidden row with an amount above 0 is still wanted: the hunt still stops for it and the milestone is not complete without it. A hidden row's name and form code are greyed. Every row has it, of a new milestone and of a saved one, unticked unless the preset ticks it; on a milestone loaded from disk it is greyed out.
- **Covered by**: the Pokémon it evolves into next, and the most of its amount each may fill, such as `Kakuna, up to 2` for Weedle 3. It reads `Nothing` when no evolution may fill any. Click it to [change what covers the row](#change-what-covers-one-row). A grey line names the Pokémon before it, when a spare one can fill this row: `+ spare Weedle` on Kakuna, or `Spare Kakuna` alone on Beedrill, which evolves no further. It says so when only one gender can, such as `Spare male Kirlia` on Gallade. There is no such line on Silcoon and Cascoon, or when the row before it does not let this Pokémon cover it. The cell is empty for a Pokémon that has neither, and, until you click **Save Milestone**, for a row you added with **+ Add** or typed another name on. A row at 0 keeps its place in the line, so its cell shows the same: Pidgeotto at 0 reads `Pidgeot, up to 1`, and a Pidgeot still counts for Pidgey through it. The row's own number is only how many of that Pokémon you caught.

A milestone with no location shows **When** and **Version** empty.

At a static place the line under the rows reads "One row, at 1: the game gives this Pokémon once per save. Amount 0: shown and counted, not required." in place of the usual hint, and the **Anchor** section shows straight away, before the first **Save Milestone** (see [The anchor](#the-anchor)). The counts window of a milestone at a static place shows no shares.

On a game file of one version, a row only the other version has at that place is not a target and does not hold the milestone back.

The milestone remembers its place: that gives its hunt an anchor to start from, and its counts window the shares (see [Watch the counts](#watch-the-counts)).

### From nothing

1. Click **New empty**.
2. Type a name in the **New milestone name** box.
3. Fill in the Pokémon row:
   - The first box: the Pokémon, for example Rattata.
   - **Amount**: how many you want.
   - The form code box (optional): one particular form of the Pokémon.
   - **Require form**: tick it to count only that form.
4. Click **+ Add** for another row. The cross at the end of a row removes it.
5. Click **Save Milestone**.

A milestone made this way has no location: it is hunted where your character stands until you set an anchor on it (see [The anchor](#the-anchor)), and its counts window shows no shares. You can [attach it to a location](#game-files-archived-and-the-location) once it is saved.

### Later evolutions cover earlier ones

Above the rows, **Later evolutions cover earlier ones** makes an evolution line count together. Unticked, every row counts only its own Pokémon. Ticked, with Weedle 3, Kakuna 2 and Beedrill 1:

- A Kakuna you catch counts for Kakuna and for Weedle, up to 2 of Weedle's 3. An evolution counts even when the milestone has no row for it, or has it at 0: a Beedrill counts for Weedle and Kakuna on a milestone that lists only those two.
- The first Weedle counts for Weedle only. A second one also counts for Kakuna, and a third for Beedrill, so three Weedle finish the line. Evolving them is up to you.
- At Wurmple's **Living dex** amount of 5, only the first Wurmple counts on its row: five Wurmple are 1 of 5, and the bot does not stop for a second one. The game never shows whether a Wurmple becomes Silcoon or Cascoon, so a spare one is never counted as either. Catch those yourself; they count for Wurmple too. In the same way only the first male Combee counts, because males never evolve.
- A row at a lower amount follows the same rule, so a row at 1 is finished by one of its evolutions caught on that game file. At a static place, one shiny Magcargo on the file finishes a `Violet City - Primo's Slugma Egg` milestone at 1, and a plan skips its step.

**Living dex** ticks it, and so do both **LivingDex** presets of Diamond, Pearl and Platinum; the other presets untick it, unless you clicked it yourself. A **New empty** milestone, and one you saved before the bot had this switch, has it unticked until you tick it and click **Save Milestone**.

### Change what covers one row

With **Later evolutions cover earlier ones** ticked, click the row's **Covered by** cell and pick:

- **Evolution line**: the default.
- **Nothing: count this row by itself**: the row and its next evolution no longer count for each other. On Kakuna this also cuts Beedrill off from Weedle, because a Beedrill reaches Weedle only through Kakuna. The row before it is not changed: Weedle and Kakuna still count for each other.
- **My own limits**: each Pokémon it evolves into next, with the most it may cover. 0 is none.

A choice on a row at 0 counts too, hidden or not. For example, you have a Gallade but still want every Ralts of a milestone where Kirlia is at 0: on Kirlia, pick **My own limits** and set Gallade to 0. A Gallade then no longer counts for Ralts, and a Gardevoir still does.

A choice does not change the row's **Amount**, so check it:

- By itself, Kakuna at 2 needs two Kakuna or spare Weedle; a Beedrill no longer counts. Type 1 if you want one.
- With your own limits, set the most and the amount together. With Kakuna lowered from 2 to 1 and Weedle still at 3, the row needs two Weedle instead of one. To need one Weedle and one more of the line, set the amount to 2.

**Reset row to default** puts the row back on the evolution line and its amount back to the default. On a new milestone that is what the preset fills in. On a saved one, or on a row you added, it is the Pokémon itself plus each one it can still evolve into (Weedle 3), or 1 at a static place, and a row at 0 stays at 0.

### A female or a male row

To ask for a female or a male, click **+ ♀** or **+ ♂** on the Pokémon's first row, the one that accepts any form. It adds a row at the end of the list, at 1, that counts only that gender. The first row still counts both. Set a row to 0 to count without requiring it.

A button is there only for a gender the Pokémon can have and that has no row yet. A Pokémon with a female form gets its row with **Require form** ticked, except on Ruby and Sapphire. A Pokémon you typed yourself has the buttons after **Save Milestone**. No preset adds these rows, except the male and female form rows described above.

To keep just a female row, set the first row to 0, or add the female row before you remove the first.

### After Save

You see `Saved "NAME" successfully`, with your milestone's name, and the name is now in the second list.

- A name another milestone of the game already has is refused before anything is saved: `A milestone named "NAME" already exists; choose another name.`
- A Pokémon row left without a name is refused before anything is saved: `Row N has no Pokémon: type its name or remove the row.`
- A Pokémon name the bot does not know is refused before anything is saved: `"NAME" is not a Pokémon name.`
- **Amount 0** means the Pokémon is counted but never required: it stops the bot only when it also counts for another row that is still short (see [Later evolutions cover earlier ones](#later-evolutions-cover-earlier-ones)). To leave a Pokémon out, set it to 0 or remove its row. **Hide** keeps a row off the counts windows only. The line under the rows says both: "Amount 0: shown and counted, not required. Hide: not drawn on the counts card."
- A milestone with no Pokémon at all is allowed. It is the place to file training encounters, so they stay out of your real milestones' counts.
- To change a milestone, pick it in the second list, edit the rows, and click **Save Milestone**. Its name cannot be changed: make a new one instead.
- A milestone that shows "This milestone is loaded from disk: its Pokémon cannot be edited." came with the bot. **Later evolutions cover earlier ones** is greyed out too. Its game files, **Archived** and location can still be changed.

Milestones are stored in the bot's database; see [Your data](06-your-data.md). Always make and change them here.

### Game files, Archived and the location

Under the rows:

- **Game files**: one checkbox for each detected game file of the game. A milestone is offered in a game file's **Milestone** list when that file is ticked. "None ticked: offered on every game file."
- **Archived: hide from the launch form**: ticked, the milestone leaves every **Milestone** list. Its counts and encounters stay, and a counts window can still show it.

Both are saved with **Save Milestone**. A **Wild Encounter** Start, or a plan's Wild Encounter step, with a milestone that is archived or not ticked for the file, picked on a form before the change, is refused when the bot knows the game file's version from its ROM; see [When something goes wrong](07-when-something-goes-wrong.md#the-milestone-is-archived-or-not-ticked-for-this-file). The other actions do not check this.

Above the rows, a saved milestone shows its location:

- `Location: Route 30 - Grass`, with **Detach**, which takes the location away.
- `Location: none. No anchor, no shares, no markers.`, with a list of the game's places and **Attach to a location**. For some milestones made before the bot had the game's data, such as `1-4 Route 30`, the bot suggests a place: it is picked already and reads `(suggested)`. Otherwise pick one; the list starts on "Pick a location...".

**Attach to a location** and **Detach** are saved at once. They change no row and no amount, and they keep any changes to the rows you have not saved yet.

### The anchor

A saved milestone has an **Anchor** section below the rows and their hint line, above **Game files**. A new milestone gets it after its first **Save Milestone**. The anchor is the tile the milestone's hunt starts from, and how it is hunted there. One set here is kept on the milestone and used on every game file that hunts it, before the place's generated anchor.

The first line says what is used:

- `Anchor: map 34 (556, 376), facing Down, run left-right ±3, set on this milestone`, an anchor set here. When the place also has a generated anchor, a second line names it: `Generated: map 34 (556, 376), run left-right ±4 (not used while one is set)`.
- `Anchor: map 34 (556, 376), run left-right ±4, generated`, the place's own.
- `No anchor: hunted where the bot stands`.

A rod milestone on HeartGold and SoulSilver reads differently; see **At a rod place** below.

To set one:

1. In the emulator, stand your character on the tile you want, facing the way you want, with every menu and message closed.
2. In **Bot**, pick the bot (`Select an active bot...` lists every running bot of the milestone's game, a hunting one too).
3. Pick **Run left-right**, **Run up-down** or **Spin**, and for a run the **Range**, the tiles to walk each way (it starts at 3).
4. Click **Set anchor here**. It reads where the bot stands and how it faces, presses nothing, and saves on the milestone at once, not with **Save Milestone**. It reads `Saved. Read from bot #0; nothing was pressed.` with the bot's number.

**Clear** shows while one is set; it removes it at once and reads `Cleared. The generated spot is used again.` or `Cleared. Hunted where the bot stands.`. The hint under the buttons reads "Reads where the selected bot stands and how it faces. Nothing is pressed. Saved on the milestone at once, for every game file that hunts it." **Set anchor here** and **Clear** are greyed out while **Save Milestone** is saving, and **Save Milestone** while either runs.

A set anchor is read when a hunt starts: one set or cleared during a hunt or a plan applies from the next **Run**. The tile is not checked when you set it; **Run** checks it. The refusals are listed in [When something goes wrong](07-when-something-goes-wrong.md#the-anchor-in-the-milestone-editor).

On Diamond, Pearl and Platinum many places have no generated anchor, and the bot cannot walk everywhere: see [Hunt from an anchor](04-hunts/11-dp-wild-encounter.md#hunt-from-an-anchor).

**At a rod place** on HeartGold and SoulSilver there is no **Run left-right**, **Run up-down**, **Spin** or **Range**: the anchor is a tile beside the water and the way to face, and it is fished with the milestone's own rod.

- **The line.** `Anchor: map 36 (467, 392), facing Up, fish with the Old Rod, generated` is the place's own spot. With one set here it reads `Anchor: map 36 (470, 390), facing Left, fish with the Old Rod, set on this milestone`, and a second line names the place's own: `Generated: map 36 (467, 392), facing Up, fish with the Old Rod (not used while one is set)`. With neither it reads `No fishing spot: Run is refused until one is set.`
- **To set one,** stand your character on the tile, facing the water, with every menu and message closed. Pick the bot in **Bot** and click **Set anchor here**.
- **Clear** at a place with no spot of its own reads `Cleared. No fishing spot: Run is refused until one is set.`
- **The hint** starts with "Stand the bot facing the water."

**At a static place** the section shows one line, the anchor from the game's data, such as `Anchor: map 158 (12, 12), facing up, from the game data`, and the hint "No bot, Run, Spin, range, Set or Clear here: the tile is fixed by the encounter. The bot walks to it, turns, and saves once before the first attempt." There is nothing to set: **Static Encounter** always starts from the data's tile, and one set on the milestone is not used. **Set anchor here** sent for a milestone at a static place is refused with `<milestone> is at a static location; its anchor is the game data's.` A milestone saved before these places existed, such as a hand-typed `Dialga` milestone, can be attached to one with **Attach to a location**; its name and counts stay.

On Diamond, Pearl and Platinum the hint's last sentence reads "The starter hunt makes each copy's save on it and starts every attempt from it." **Static Encounter** is not offered on these games. The starter hunt's new save walks to that tile and saves there, and every attempt continues from that save.

**At a headbutt place** there is no **Run**, **Spin**, **Range** or **Set anchor here**: the anchor is a tree's stand, picked per game file.

- **The line.** It names the trees picked for every game file, `Trees chosen: HG-Main tree 3; SS-Main tree 1`, or reads "No tree chosen: on each game file, Start headbutts the tree the bot is facing."
- **The list.** Picking a bot in **Bot** reads that bot's game file's trees, with its trainer ID; nothing is pressed. They are shown in a table with the columns **Tree** (its number), **Kind** (**Common**, **Rare**, **Secret**, or **no Pokémon**), **Pokémon** (what that kind gives there) and **Stand** (`(497, 278) facing Down`, the tile the bot stands on). A tree whose kind gives none of the Pokémon the milestone still needs on that file is dimmed, listed last, and its kind reads, for example, `Common, not useful`.
- **Pick and Clear.** **Pick** on a row saves that tree for the bot's game file at once: `Saved. Tree 3 for HG-Main.`. The picked row reads `chosen for HG-Main` with **Clear**, which removes it: `Cleared. HG-Main headbutts the tree its bot is facing at Start.`
- **Other game files.** Every picked tree not shown as the chosen row of the list on screen has its own **Clear HG-Main** button beside the line, so a game file's tree can be cleared with no bot running.
- **A stale pick.** When the listed file's tree has no tile to stand on any more, an amber note reads `HG-Main tree 3: no stand any more; choose a tree again.`
- **The hint** reads "Lists the selected bot's trees from its trainer ID. Nothing is pressed. A pick is saved on the milestone at once, for that bot's game file only."

A picked tree is used even once its Pokémon are no longer needed. With none picked for a game file, **Run** headbutts the tree the bot is facing where it stands, and is refused if it faces none; a plan's step there needs a picked tree. The bot never picks one itself. Changing the milestone's location drops every picked tree. **Pick** and **Clear** are greyed out while **Save Milestone** saves, and the reverse.

## Make a plan

HeartGold and SoulSilver only. A plan is a list of hunts with time rules: the **Plan** action in Bot Control runs it, and it switches between its hunts by the in-game clock. How a running plan behaves is on [Plans: change hunts by the in-game clock](04-hunts/01-wild-encounter.md#plans-change-hunts-by-the-in-game-clock).

1. In the Admin window, click the **Plan Editor** tab.
2. In **Game**, pick **HGSS**.
3. In **Plan**, pick a saved plan to change it, or **New plan...** for a new one, and type its name in the **Plan name** box. A new name another plan has reads `already a plan`, and **Save plan** stays greyed out.
4. Click **+ Add a rule** for each rule. A rule has:
   - **When**: the chips **Morning**, **Day** and **Night**. With none on, it reads "none on: any time".
   - **Days**: the chips **Su** to **Sa**. With none on, it reads "none on: any day".
   - **Do**: **Wild Encounter**, **Static Encounter** or **Wait**, and under it that step's fields. A Wild Encounter step has the same fields as Bot Control's Wild Encounter form (see [What each action asks for](#what-each-action-asks-for)). A Static Encounter step has **Milestone** and **Static Encounter**; in **Static Encounter** the three Sinjoh Ruins choices are greyed and read, for example, `Dialga (Sinjoh Ruins) - cannot be walked to`, so only `Slugma (Primo's egg)` can be picked. A Wait step reads "(this step has no options)".
   - **Up** and **Down** move the rule; **Remove** drops it.
5. Fill in **Default: when no rule matches** the same way.
6. In **Plan ends**, pick **Never (runs until cancelled)** or **When every shiny-hunt step is complete**.
7. Click **Save plan**.

Rules are checked from the top, and the first whose time and day both match the game's clock is run; the default runs when none matches. The times are the in-game clock: morning 4:00 to 10:00, day 10:00 to 20:00, night 20:00 to 4:00.

- A step's **Milestone** lists every milestone of the game that is not archived, whatever its game files, in name order, with no **Incomplete only** box. Start checks the milestone against the game file. An archived milestone stays listed while a step uses it. A milestone at a Sinjoh Ruins place is never listed. As in Bot Control, a Wild Encounter step does not list the milestones at a static place, and a Static Encounter step lists only those and the ones with no location; picking one at `Violet City - Primo's Slugma Egg` sets **Static Encounter** to `Slugma (Primo's egg)`.
- While any step is Static Encounter, a line under **Plan ends** reads "A Static Encounter step walks to Primo, saves on the anchor and hatches eggs. It can leave only after a cycle's reset, so a rule can run up to one cycle (about 14 minutes) late." How such a step runs is on [A Static Encounter step](04-hunts/01-wild-encounter.md#a-static-encounter-step).
- No emulator is asked, so **Battler** is a number box, and **Pickup**, **Headbutt** and the three fishing types are not greyed out. Start reads your party and your Key Items instead.
- In a **Wild Encounter** step, picking a milestone with a location fills **Encounter Type**, **X Range** and **Y Range** as Bot Control does, from the anchor set on the milestone, else the place's generated anchor: **Headbutt** at a headbutt place, the rod's fishing type at a rod place, else **Run** or **Spin** from the anchor. The fields stay editable. A step whose three fields still equal that fill is saved without them, and is hunted with the milestone's values when it starts: its anchor at that time, or at a headbutt place the tree chosen for that game file (a headbutt step with no tree chosen is refused when the plan starts). A step where you changed any of the three is saved with all three, and they win. Opening a saved step shows the fill again for one saved without them. A step saved before the fill existed, whose fields equal the fill, is saved without them the next time you click **Save plan**.
- Nothing is written until **Save plan**, **Rename** or **Delete**. **Save plan** saves under the plan's saved name. To give a saved plan another name, type it in the box and click **Rename**, which shows while the box differs from the saved name. **Delete** asks "Delete?"; click **Yes**, or **No** to back out.
- A refused write shows the bot's reason in red, word for word, for example `The default: Wild Encounter needs PhaseName.` (no milestone picked), `Rule 1: Dialga (Sinjoh Ruins) cannot be a plan step: the Mystri Stage cannot be walked to.` or `A plan named Johto already exists.`. **RS** is in the **Game** list too, but its plans are refused: `RS has no in-game clock, so it has no plans.`
- While a hunt uses the plan, running or waiting for you, **Save plan**, **Rename** and **Delete** are all refused: `Johto is in use by the hunt on bot #2; cancel that hunt first.`

A plan is saved per game and shared by every HeartGold and SoulSilver game file. Plans are stored in the bot's database; see [Your data](06-your-data.md).

## Resync after an evolution

A caught Pokémon is recorded as the species it was when it was caught. After you evolve it, Resync brings its record up to date.

1. Save in the game.
2. In the Admin window, click the **Resync** tab. You see a list of the running bots, each with its game file, such as `Bot 1: 1-Ruby-Main`.
3. Pick the bot.
4. Click **Resync**. The bot reads the game's party and boxes, and you see a draft: each change, such as `Kirlia → Gardevoir`, with its milestone and PID, then how many already match and how many were not found. Nothing is stored yet. With nothing to change it reads "No changes." and there is no **Commit**.
5. Check the draft.
6. Click **Commit**, which names the number of changes, such as **Commit 4 changes**. You see a green message such as `Stored 4 changes.`, and the counts windows update. To store nothing, click **Cancel** instead.

- **Save first.** The bot reads the running game. If you commit and then reset without saving, the record is wrong, and Resync never turns one back.
- **Resume first.** If the hunt waits on a Pokémon you just caught, press **Resume** before you evolve it: the bot looks for the species it met.
- **Commit reads the game again.** If the changes are no longer the ones you checked, it stores nothing and shows the new draft. If a commit stops halfway, click **Resync** again: what was stored now matches, and the draft shows what is left.
- **What Commit changes**: the species, name, form and gender. The level, IVs, nickname and milestone stay as they were at the catch, the record keeps the Pokémon as it was caught, and the encounter and shiny totals do not move.
- **What is left alone**: a Pokémon in neither the party nor a box, and one caught on another game file. A starter caught by a starter hunt with a **RecordingName** is filed under that name, so Resync finds it only when the game file has the same name.
- **Shedinja**: the Nincada's record becomes Ninjask, and the Shedinja gets a record of its own, marked **New** in the draft. It fills a Shedinja row, but is not one more shiny caught.
- **How a milestone's rows count it**: with **Later evolutions cover earlier ones** ticked, as what it is now; unticked, as what it was caught as. A Shedinja always counts as a Shedinja.
- The draft is thrown away when you click **Cancel** or **Resync**, pick another bot, click ↻, or leave the tab, when a hunt starts on the bot or the bot closes, and when the bot shows a red reason instead of a draft.
- A hunt that opens its own emulators is not in the list.

## Watch the counts

1. In the Admin window, click the **Dashboard Config** tab.
2. Under **Add Subscription**, pick the game in the first list.
3. Pick the milestone in the second list.
4. Optional: pick a game file in the third list to count only that file. Leave it on **No game file** to count all of them.
5. Optional: tick **Follows the hunt (and a running plan's steps)** to make a window that follows that game file's hunt (see below). It is greyed out until you pick a game file.
6. Click **Add**.

A counts window opens for that milestone, and it is listed under **Active Subscriptions**. The window shows one row per row of the milestone, except a row ticked **Hide** in the Milestone Editor, which is never drawn, with the columns **Name**, **Milestone Encounters**, **Game Encounters** and **Progress**. A row at amount 0 reads `tracked` beside its catches. Its counts are read again at each encounter. A row for one Unown letter is named with its letter, such as `Unown (A)`; every other row shows the Pokémon's name, and a female or male row adds ♀ or ♂ after the name. The Milestone Editor shows and saves the plain name. If the bot knows no milestone by that name, the window says `Milestone "NAME" was not found.`

**Progress** is the row's count over its amount, such as `2/3`. It is green with a ✓ when the amount is reached. With **Later evolutions cover earlier ones** ticked on the milestone, the count includes evolutions. Only a number that includes one has a dotted underline; resting the mouse on it shows the split, such as `0 caught · 2 from later evolutions`. `from earlier evolutions` are spare catches you still have to evolve. After you save the milestone, an open window shows the new counts within a minute.

The window's header shows the game file (or the game), the milestone, **Encounters** (every encounter filed under the milestone) and, once there is one, the number of shinies met under it (✨). Its footer shows **Phase** and **Rate** (encounters an hour), with `—` until there is a number.

**Phase** is the encounters since the milestone's last shiny, on that game file or, with **No game file**, across all of them. A shiny counts as the last encounter of its phase, so after a shiny the window keeps that phase's length, for example 1,234. It goes back to 0 when you press **Run** (any action) or **Resume** on that game file's bot, or becomes 1 at the next encounter on the milestone, whichever comes first. A window with **No game file** goes back to 0 at the press on the bot of a game file that found a shiny on the milestone, or becomes 1 at the next encounter on the milestone from any game file. A Run after a cancel keeps the count. After a backend restart a phase that ended in a shiny shows its length again until the next encounter.

A row with a shiny met and not caught reads `(N missed)` under its count. A shiny just met is not counted there until the bot has checked for the catch at **Resume**, a catch is recorded, the bot lost it while catching it itself and the hunt went on, or the next encounter is counted on the milestone, whichever comes first. A caught shiny is never shown as missed. After a backend restart a shiny not caught shows as missed straight away.

A window with a game file, on a milestone with a location, shows more:

- **The share**, in small text under each Pokémon's name: the part of the encounters there it is expected to make right now, such as `53.85 %` (two decimals, so a small share and a male and female split stay readable), for the in-game time of day, the Repel and the lead or, at a headbutt place, the tree. A male or a female row shows that part times the species' share of males or females, such as about half for Rattata and an eighth female for Venusaur; the lead's Cute Charm is not counted. A row for one Unown letter shows the share of all Unown, not of its letter.
- **Only the Pokémon you can meet right now have a row.** One that is out at another time of day has no row until its time comes. One blocked by the Repel has no row. If a Repel blocks every Pokémon there, the window shows the column headings and no rows.
- A Pokémon only the other version has at that place has no row. The Milestone Editor still lists it.

**Encounters**, **Phase** and **Rate** still count every Pokémon of the milestone, the hidden rows' too. The shares are read again at each encounter and on the counts windows' polling interval (a minute by default), so during a hunt they change at the first encounter after 4:00, 10:00 or 20:00 in-game, within one polling interval, with no move. They are live from a hunt's first encounter. On HeartGold, SoulSilver, Diamond, Pearl and Platinum they follow the clock, the Repel and the lead. Ruby and Sapphire have no clock, so theirs change with the Repel and the lead only.

With no hunt running on the game file, the shares and the rows shown are those for the time of day the file was last seen in, with no Repel and no lead; nothing on the window says the hunt has stopped. On a file the bot has not seen since it started, a place whose Pokémon depend on the time of day shows every Pokémon and no shares.

- A headbutt place shows the shares for the kind of tree hunted there on that game file, worked out from your trainer ID when the hunt starts (a Keen Eye or Intimidate lead counts, a Repel does not), and a Pokémon that tree cannot give has no row. This starts once a headbutt hunt at that place has run on the file since the bot started. Before that, after a restart, after a hunt anywhere else on the file (a grass hunt included), or for a tree that gives nothing, the place shows every Pokémon and no shares; the next headbutt hunt at the place brings them back.
- A window with no game file shows every Pokémon, with no shares.
- A milestone with no location, or a game file whose version the bot does not know, shows only the rows, with no shares.

There are two kinds of counts window:

- **Fixed**: shows the one milestone you picked, always. A game file can have any number of these. Its title is the game, the milestone and the game file, for example `HGSS — Route 32 (HG-TimeMove)`.
- **Follows the hunt**: shows whatever milestone the bot on that game file is hunting. When a hunt starts on the file at another milestone, a Chained Encounter moves to its next leg, or a running plan starts a step at another milestone, the same window shows the new milestone's rows: it keeps its title, place and size, and it draws the new rows even while another window covers it. A Phone Stones hunt has no milestone and leaves the window as it is. With no hunt running it shows the last milestone hunted, and after a restart it shows that one again. The milestone you pick when you add it is the one it shows until a hunt starts. Its title is the game and the game file, for example `HGSS — HG-TimeMove`, and it is listed with `· follows the hunt` after it.

A game file has at most one window that follows the hunt, beside any fixed ones. When the game file you picked already has one, the checkbox is greyed out and reads **Follows the hunt (this file has one)**. Subscriptions made before this checkbox existed are fixed.

To close a counts window for good, click **Remove** beside its entry under **Active Subscriptions**.

The bot remembers your subscriptions, the recent count, the named Recent Encounters windows and the Pickup items windows on this PC, in `%LOCALAPPDATA%\ShinyBotHunter\subscriptions.json`: after a restart, the counts windows and the Pickup items windows open again by themselves. A bot on another PC, even one on the same database, keeps its own list, and what you add or remove here does not change it. The first start after the update shows the list the two PCs shared before; remove the other PC's windows once, and from then on each PC's list is its own. Deleting the file, with the bot stopped, brings back that shared list from before the update once.

Changes on this tab reach every dashboard connected to the bot.

## See the latest encounters

The **Recent Encounters** window lists the newest encounters first. Each shows the Pokémon, its gender, level and nature, its shiny value (**SV**; below 8 means shiny) and its six IVs. Shinies are highlighted. The list is this PC's own: it holds what this bot has met since it started, so after the bot restarts it reads "No encounters yet..." until the next encounter.

Each Pokémon moves: a moving picture where one exists, otherwise its still picture with a small hop or sway. Each drops in when it appears, and a shiny twinkles.

To change how many it shows:

1. In the Admin window, click the **Dashboard Config** tab.
2. Under **Recent Encounter Count**, type a number from 1 to 100.
3. Click **Update**.

The count is this PC's own.

Every encounter ever recorded is kept in the database; see [Your data](06-your-data.md).

When the dashboard starts, the Recent Encounters windows open once it is connected to the bot. If the bot stops later, they stay open and show "No encounters yet..." until the bot is back.

### One Recent Encounters window per stream

With nothing set up, one Recent Encounters window shows the encounters of every game set, newest first across them. To give each stream its own window:

1. In the Admin window, click the **Dashboard Config** tab.
2. Under **Recent Encounters Windows**, click **Add window**.
3. Type the window's name, and tick the game sets it shows.
4. Click **Save**.

A red message is the bot's reason for refusing the list, word for word: a name is missing or used twice, or a window has no game set. Nothing changes until the list is taken.

- While any named window is set up, the window for every game set does not open. Removing the last named window brings it back.
- A game set may be in two windows.
- Each window shows its game sets' encounters, newest first, cut to the recent count. Every window's header reads **Recent Encounters**.
- A window you close yourself stays closed until the dashboard restarts, or its entry is removed or renamed.

**Point OBS at a window**: add a Window Capture source and pick the window by its title, `Pokemon Dashboard — Recent Encounters: NAME`, or `Pokemon Dashboard — Recent Encounters` for the window of every game set. The title comes from the name only, so the source keeps matching across restarts.

**After a rename**: re-pick the window in OBS. The renamed window starts at the default position and theme, and the old name's theme shows greyed with **Remove**.

## Watch the Pickup items

A Pickup items window shows what a Pickup hunt has taken on one game file: each item as a small tile with its picture and count, several to a row as the window's width fits. Rest the mouse on a tile to see the item's name. The window's top line shows the game file in small grey text, then the milestone of the hunt that last took an item on it. Until the bot takes its first item on that game file since it started, the top line has no milestone and the window reads **No items yet**.

The pictures come from the `Items` folder in the sprite folder (see [Fill in the Pokemon data](01-install.md#fill-in-the-pokemon-data-once-per-pc)). An item without a picture there shows its name in the picture's place, with its count.

It counts only the items the bot itself took during a Pickup hunt since you last [started the bot](01-install.md#start-the-bot-for-the-first-time) (`ShinyBotHunter.exe`). Starting another hunt does not reset the counts; it adds to them. When you restart the bot, the counts start again from zero; a window left open keeps showing the old counts until the bot takes its next item on that game file. Items you take by hand in the emulator are not counted.

To add a window:

1. In the Admin window, click the **Dashboard Config** tab.
2. Under **Pickup Items Windows**, pick the game file in the **Choose a game file** list.
3. Click **Add**.

The window opens at once, before any item is taken, and the game file is listed under **Pickup Items Windows**. A game file already listed is not offered again. The window updates after every item the bot takes, and it comes back after a restart of the dashboard or the bot.

To close a window for good, click **Remove** beside its game file. A window you close yourself stays closed until you click **Remove** and add it again, or restart the dashboard.

## Resume a hunt that is waiting

Some hunts stop and wait for you, for example after finding a shiny, or when a trainer challenges your character in Ruby or Sapphire, or on a HeartGold or SoulSilver walk or Run or Spin hunt. A Phone Stones hunt, and a Diamond, Pearl or Platinum wild hunt, also wait after anything else that stops them. The entry under **Active Emulators** then offers only **Resume**.

1. Click **Run** beside **Resume**.

The hunt carries on. When and why a hunt waits is on its page: [Ruby and Sapphire starter hunt](04-hunts/03-rs-starter.md), [Diamond, Pearl and Platinum starter hunt](04-hunts/09-dppt-starter.md), [Wild and chained encounters](04-hunts/01-wild-encounter.md), [Ruby and Sapphire wild encounters](04-hunts/08-rs-wild-encounter.md), [Phone Stones](04-hunts/10-phone-stones.md), [Diamond, Pearl and Platinum wild encounters](04-hunts/11-dp-wild-encounter.md).

## Stop an action or close an emulator

1. Click **Cancel** on the entry under **Active Emulators**.
2. At **Confirm?**, click **Yes**. Click **No** to back out.

You see a green message such as `Cancelled position 1`. What happens depends on what the entry was doing:

- **Running an action on an emulator**: the action stops. The emulator stays open and its entry stays, ready for a new action. If the action holds a Pokémon that is in the game but not recorded yet (a wild target the bot is catching, or a caught one being checked or saved, or a shiny from a static hunt, Primo's egg or the Togepi egg), it waits for you instead, with only **Resume**: Resume records the Pokémon once the game stands in the field. Cancel it again to drop it.
- **Waiting for you on an emulator**: the waiting action is dropped. The emulator stays open.
- **Doing nothing**: the emulator closes and its entry goes away.
- **A hunt started from the Start Action list**: the hunt stops and its entry goes away, even while it is waiting for you.

## Choose a theme

A theme sets the colours and background of the windows. There are thirteen:

- **Midnight**: the dark blue the dashboard has always had. It is the default.
- **HGSS Gold and Silver** and **HGSS Dusk**.
- **Ruby and Sapphire**, **Ruby** and **Sapphire**.
- **Diamond and Pearl**, **Diamond**, **Pearl**, **Platinum** and **Distortion World**.
- **Christmas Pine** and **Christmas Night**.

The game themes have a slowly moving background. The two Christmas themes have snow falling in every window. Christmas is never picked by date; you pick it.

To choose a theme:

1. In the Admin window, click the **Dashboard Config** tab.
2. **Appearance** is at the top. In the **Default** row, pick a **Theme**. Every window takes it.
3. To give one window its own theme, pick a **Theme** in that window's row. There is a row for Admin, each open Recent Encounters window, each counts window and each Pickup items window you added, open or not. A row's first choice, **Default**, follows the Default row; any other choice is for that window only.

To switch at night:

1. In a row, tick **Switch at night**.
2. Pick a **Night theme**. HGSS Dusk, Distortion World and Christmas Night are listed first, but any theme can be picked. Nothing changes until you pick one.
3. **Day starts** and **Night starts** appear while any row switches at night. Set the two times.

Each window switches by itself at those times, by this PC's clock, without reloading. **Switch at night** is greyed out on a row set to **Default**: pick a theme for that row first.

A theme set for a Recent Encounters window that is closed, or for a counts or Pickup items window you removed, shows greyed with **Remove**. It applies again when the window comes back.

To change how much the windows move:

1. In **Appearance**, find **Animations** at the top. It has three settings: **Gradients** (the moving backgrounds, glows and Christmas lights), **Snow** and **Stars** (the twinkling stars on a shiny Pokemon).
2. Pick **Off**, **Low**, **Medium** or **High** for each. **High** is the smooth movement, and what a new dashboard starts on. **Medium** moves in small jumps, about ten a second. **Low** moves in bigger jumps, a few a second, and costs the PC much less. **Off** keeps the gradients still, and hides the snow or the stars completely.

Each setting changes every window at once. The Pokemon pictures keep moving whatever you pick. If Windows is set to reduce motion (Settings, Accessibility, Visual effects, Animation effects off), the dashboard shows no snow and no stars and keeps the gradients still, whatever the settings say.

If the emulators slow down while the dashboard is open, set all three to **Low** first. If they are still slow, set them to **Off**.

The bot keeps all of this per PC: every dashboard on this PC looks the same, and it is still there after you restart the dashboard or the bot. Each PC running a bot has its own themes and animation levels, saved in `%LOCALAPPDATA%\ShinyBotHunter\appearance.json`. Deleting that file, with the bot stopped, resets them to the defaults, except right after an update, when the bot may copy the themes saved before back once. The first start after updating takes the themes saved before, once.

## Arrange the windows

Move and resize the windows with the mouse; positions and sizes are saved as you go. The **Window Layout** tab lets you set them by number instead.

A counts window cannot be made shorter than its rows need. It grows by itself when its milestone gains rows, and does not shrink by itself when it loses them.

## If something on this screen goes wrong

- **You see** Start or Run greyed out. **It means** a field the action needs is empty. **Do** fill in every field.
- **You see** a red message "NAME: no hunt yet." after Run. **It means** the milestone is met by surfing or rock smash, or by fishing on any game but HeartGold and SoulSilver, which the bot cannot do yet, even where the card shows a generated anchor for a surf place. **Do** pick a grass or cave milestone, or on HeartGold and SoulSilver a headbutt or rod one.
- **You see** "Pick a game first" in **Milestone**. **It means** no game is chosen yet. **Do** pick the game first.
- **You see** a red box under **Start Action**. **It means** the dashboard could not reach the bot. **Do** see [When something goes wrong](07-when-something-goes-wrong.md).
- **You see** a red message after Start or Run. **It means** the bot refused, and the message is its reason, word for word. For example, a message of the form "ACTION needs CAPABILITY, which GAME does not have." means that action does not exist for that game. **Do** what the message asks, then try again.
- **You see** **Resync** greyed out. **It means** a hunt is running on that bot. **Do** wait until it waits for **Resume**, or stop it.
- **You see** `<game file>: the party and boxes could not be read.` and a reason. **It means** the game is not in the field yet, for example at the title screen, a box slot could not be read, or the emulator was closed or does not answer. **Do** load the save, and click **Resync** again once you stand in the field. If the emulator is closed or frozen, click **Cancel** on its entry in **Bot Control** and launch it again.
- **You see** `Nothing was stored: the changes are no longer the same. This is the new draft.` **It means** the party, the boxes or the caught records changed after you clicked **Resync**. **Do** check the new draft, then click **Commit** if there is one.
- **You see** `The commit stopped before it was done. Press Resync to see what is left.` **It means** the bot or its database failed while it stored the changes, and some may be stored. **Do** click **Resync**, check the draft, then click **Commit** if there is one.
- **You see** "Waiting for the backend" under **Appearance**. **It means** the dashboard is not connected to the bot. **Do** start the bot.

For anything else, see [When something goes wrong](07-when-something-goes-wrong.md).

Next: [Wild and chained encounters](04-hunts/01-wild-encounter.md)
