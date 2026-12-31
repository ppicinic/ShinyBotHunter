<!-- Derived from: ShinyBotHunter/Games/Dppt/DpptProfile.cs (capabilities, saveGame, isRepelMessage, closeRepelMessage, isTrainerChallenge, rates, rateInputs, TellsSeekStops), ShinyBotHunter/Games/Gen4Rates.cs, ShinyBotHunter/Milestones/RateInputs.cs (Of), ShinyBotHunter/Milestones/MilestoneRows.cs (Shares), ShinyBotHunter/Games/Dppt/DpptBattleEvent.cs, ShinyBotHunter/Games/Dppt/DpptNavigatorEvent.cs, ShinyBotHunter/Games/Dppt/DpptFieldScript.cs, ShinyBotHunter/Games/Dppt/DpptLevelUp.cs, ShinyBotHunter/Games/GameStateWait.cs, ShinyBotHunter/BotEvents/BattleReadiness.cs, ShinyBotHunter/Games/Overworld.cs (WaitForReadyAsync), ShinyBotHunter/Games/Dppt/DpptStarterHuntSteps.cs (CatchSaveStale, SaveAfterCatchAsync, SaveAsync, StartMenuToAsync), ShinyBotHunter/BotEvents/WildEncounter/SpinEncounterEvent.cs, ShinyBotHunter/BotEvents/WildEncounter/RunEncounterEvent.cs, ShinyBotHunter/BotEvents/WildEncounter/OrchestratorEvent.cs (BuildEncounter, UseAnchor, DecideOverworldAction, CanFightNextEncounter, HealTripLine, ResumeAsync, CheckForCatchAsync, ReadStateForCatchCheckAsync, IsCompleteAsync, TellIfCompleteAsync, FinishAsync, LogEncounterAndAskTargetAsync), ShinyBotHunter/BotEvents/WildEncounter/WildStart.cs (BuildWildLegAsync, ValidateAndBuildLeg, DisabledByCapabilities, PickupRefusal, RefuseNoHuntYet, AnchoredLeg, LocationValues, SetAnchorAsync, AnchorRefusal, CenterWarningAsync), ShinyBotHunter/BotControl/BotService.cs (CenterWarningAsync), ShinyBotHunter/Discord/DiscordBotService.cs (SendNewMoveDecisionAndWaitAsync), ShinyBotHunter/Milestones/MilestoneFile.cs (AnchorTileStop, Word), ShinyBotHunter/Milestones/Milestone.cs (NoHuntYet), ShinyBotHunter/Data/DP/milestones.json.gz, ShinyBotHunter/Data/Pt/milestones.json.gz, ShinyBotHunter/BotEvents/Target/PhaseTarget.cs, ShinyBotHunter/BotEvents/Target/ShinyTarget.cs, ShinyBotHunter/BotEvents/Target/NoTarget.cs, ShinyBotHunter/Discord/ShinyAlertService.cs, ShinyBotHunter/BotControl/EventRegistry.cs ("Wild Encounter", "Chained Encounter" and "Plan" with their capabilities), ShinyBotHunter/Macro/Configs/DP/ and ShinyBotHunter/Macro/Configs/Pt/ (spin_*.yaml, run_hold.yaml, battle_run.yaml, mash_b.yaml, switch_to_party_slot_*.yaml), PokemonDashboard/src/renderer/src/components/admin/ActionParamFields.tsx, PokemonDashboard/src/renderer/src/components/admin/EmulatorCard.tsx (CenterWarningLine), PokemonDashboard/src/renderer/src/components/admin/actionSchema.ts (PARAM_DISPLAY_NAMES, defaultParamValue, pickupChoice, choiceOptions, encounterTypeChoices), PokemonDashboard/src/renderer/src/components/admin/botPositions.ts (actionsLoaded), docs/research/dp-wild-hunt.md ("What was run, and what was not", "Cycles", "The two saves", "The single-frame sweep and a shiny opening", "B through the opening and after Run", "The clock and the Repel counter"), docs/research/pt-wild-hunt.md ("The two saves", "B through the opening and after Run"), docs/research/dppt-training.md ("What was run, and what was not", "The battle, Standard", "Poison in the field", "Blackout", "Cycles", "Caves", "'Use next Pokémon?' and Flee", "Two things met on the way"), ShinyBotHunter/Data/DP/ and ShinyBotHunter/Data/Pt/ (the graph: Snowpoint City's Pokémon Center has no node at its door) -->
# Diamond, Pearl and Platinum wild encounters

Part of the [ShinyBotHunter guide](../README.md)

## What does this hunt do?

The bot turns on the spot, or runs back and forth along a short line, until a wild battle starts. It presses B to pass the battle's messages. At the FIGHT menu it stops pressing, reads the wild Pokémon, and writes it to the encounter log. Then it runs away, and presses B again until your character can walk. That is **Train Type** None. With **Standard** or **Switch** the bot fights instead, to train a Pokémon, and presses B only until the FIGHT menu: see [Training](#training). In Diamond, one encounter without training takes about 19 s, or 190 an hour (measured with Run on Route 201, Battle Scene on). When it finds a Pokémon you are hunting for, it stops with the battle on screen, tells you on [Discord](../05-discord.md), and you catch it.

It works in Diamond, Pearl and Platinum, and only on revision 5 of the Diamond or Pearl ROM and revision 1 of the Platinum ROM.

It was worked out and timed on Route 201's grass. In a cave, Oreburgh Gate 1F, wild battles were found and fought in tests driven by hand on all three games; a whole hunt by the bot in a cave has not been seen yet. Very tall grass and water have not been tried.

## What do you need before you start?

1. **An emulator started with Launch Bot + Continue**, as [the dashboard page](../03-dashboard.md) describes.
2. **Your character standing on a grass tile,** unless the milestone has [an anchor](#hunt-from-an-anchor). The bot hunts where your character stands and does not check the tile: off the grass, it turns or runs for ever and finds nothing.
3. **For Run: a clear, straight line of grass** on both sides of your character. The bot holds B, so with the Running Shoes your character runs.
4. **No trainer who can still challenge you near the spot.** Beat them first. The bot does not fight trainers.
5. **No Repel on a Run hunt.** The bot does not close the message that comes up when one runs out. The message that a poisoned Pokémon survived is different: the bot closes that one itself. With Spin a Repel can help: see [The Repel trick](#the-repel-trick).
6. **Every menu and message closed.**
7. **A first Pokémon that can run away,** so healthy and faster than what lives there. One failed escape stops the hunt. This holds for training too: the bot runs from every battle on a walk.
8. **Poké Balls**, for you to catch with.
9. **A milestone**, made as below.

For training you also need:

1. **Damaging moves** on the Pokémon that fights, with at least 3 PP left between them, and more than a quarter of its HP. With less, the hunt starts with a walk to a Pokémon Center.
2. **Battle Style on SHIFT** in the game's options. SET has not been tried.
3. **Discord set up**, if you want to choose about new moves yourself. Without it the bot answers every [new-move question](../05-discord.md#how-do-i-answer-a-new-move-question) with Do Not Learn.

## On Platinum

- One encounter without training takes about 16 s, or about 230 an hour (measured over 42 encounters with Spin and Run on Route 201, not over a whole hour).
- The save after a catch takes about 11 s, or about 27 s when the Pokémon went to a box. The bot stops only when nothing in the game has changed for 45 s after it pressed save, not 30 s.

## Make the milestone

The hunt needs a milestone, and the three `Lake Verity` ones that come with the bot (`Route 201` on Platinum) are for the starter hunt, so they are not offered here.

1. In the Admin window, click the **Milestone Editor** tab.
2. In the first list, pick **DP** for Diamond and Pearl, or **Pt** for Platinum.
3. Click **New from game data**.
4. In **Location**, pick a place under **Land**, for example `Route 201 - Grass`. The bot cannot hunt the places under **Surf** and the three rods yet.
5. In **Preset**, pick what you want to catch there. [From the game's data](../03-dashboard.md#from-the-games-data) explains each one.
6. Click **Save Milestone**.

At least one Pokémon must have an **Amount** of 1 or more that you have not caught as a shiny on this game file yet.

The Great Marsh is not in the list. Swarms, the Poké Radar, honey trees and the Trophy Garden's daily Pokémon are in no place's rows.

Without training, the hunt runs until this milestone is complete, whether you pick ShinyTarget or PhaseTarget. If it is already complete when you press **Run**, or has no Pokémon, the hunt ends without hunting and Discord says nothing. With an anchor, the bot walks there first. If a menu or a message is open, it waits 10 s and stops instead, with the first message under [The walk stopped](#the-walk-stopped).

With training, a complete milestone alone does not end the hunt: see [When does it end?](#when-does-it-end) A NoTarget hunt does not look at what the milestone wants, but you still pick one, and its encounters are filed under it.

## Hunt from an anchor

An anchor is a tile the hunt starts from. With one, **Run** first walks your character there, from wherever it stands, and then hunts.

A milestone made from the game's data has its place's own anchor when the bot knows a way on foot from there to a Pokémon Center and back. The card reads `Anchor: map 342 (143, 844), run left-right ±5, generated` for Route 201, and picking the milestone fills in **Encounter Type** and the ranges.

**41 of the 86 grass and cave places of Diamond and Pearl have no anchor, and 45 of the 90 of Platinum,** such as Lake Valor, Iron Island, Stark Mountain, Solaceon Ruins and every floor of Victory Road but 1F. The card then reads `No anchor: hunted where the bot stands`, and picking the milestone fills in nothing. Walk your character to the place yourself, pick **Spin**, or **Run** with a range, and press **Run**. In Solaceon Ruins, which Unown letters appear depends on the room, so walk to a room that has the ones you want.

To hunt from another tile, or to give a place without an anchor one:

1. In the emulator, stand your character on the grass or cave floor you want, with every menu and message closed.
2. In the Milestone Editor, click **Set anchor here** on your saved milestone, as [The anchor](../03-dashboard.md#the-anchor) describes.
3. Pick that milestone on **Wild Encounter**. **Encounter Type** and the ranges are filled in from the anchor.

**Run** checks that the anchor is on the place's grass, or on its cave floor. It does not check the anchor of a milestone with no place.

On the walk the bot holds B and goes through doors, stairs and gatehouses. It runs from every wild battle. Every Pokémon it meets is logged, and one you are hunting for still stops the bot.

**Many places cannot be reached yet.** The bot uses no HM (no Cut, Surf, Rock Smash, Strength or Rock Climb), does not cross snow, and does not know which roads your story has opened. A trainer or a person in the way stops it.

At three places the walk depends on the map or on your story. This comes from the games' data; none of it has been tried on the emulator.

- **Victory Road.** `Victory Road 1F - Cave` has an anchor; the other floors have none. The bot's map of 1F is flat, and its way through to the other floors goes under a bridge and carries on along the top of it, which your character cannot do. If you set an anchor on another floor, walk to it yourself before you press **Run**: a walk through 1F stops with `Stuck walking to`.
- **Ruin Maniac Cave.** The door on Route 214 leads to one stage only, the one your save has reached: Stage 1 until you have seen 10 forms of Unown, Stage 2 from 10 to 25, and Stage 3 (Maniac Tunnel) from 26. Use the milestone of that stage. A walk to one of the other two stops with `Stuck walking to`.
- **Lake Verity in Diamond and Pearl, late in the story.** From one point in the story on, after you beat Saturn in Valor Cavern, the way to the lake leads to a second map of it, and the anchor that comes with the bot is on the first. The walk then stops with `Stuck walking to`. Stand your character in the lake's grass and click **Set anchor here** once.
- **Lake Verity in Platinum.** The list has the lake twice, each with its own anchor: `Lake Verity (before Saturn at Lake Valor) - Grass` until you beat Saturn in Valor Cavern, and `Lake Verity (after Saturn at Lake Valor) - Grass` from then on. Use the milestone of the one your save has reached. A walk to the other stops with `Stuck walking to`.

## Start the hunt

1. On the dashboard, find the entry for your emulator under **Active Emulators**.
2. Pick **Wild Encounter**.
3. In **Milestone**, pick the one you made.
4. In **Target Type**, pick **ShinyTarget** to stop at every shiny. **PhaseTarget** stops only at a shiny the milestone still needs, and runs from every other shiny, or fights it when training. **NoTarget** stops at no shiny at all, and needs **Standard** or **Switch** in step 7.
5. In **Encounter Type**, pick **Spin** to turn on the spot, or **Run** to run along a line. One is as fast as the other.
6. For **Run**, fill in one range and leave the other at 0: **X Range** is how many tiles to run left and right of where you stand, **Y Range** how many up and down.
7. In **Train Type**, pick what the bot does in a battle:
   - **None**: it runs away.
   - **Standard**: your first Pokémon fights every battle.
   - **Switch**: your first Pokémon is sent out, then the bot switches in another one, the Battler, which fights. Both get experience.
8. With Standard or Switch, fill in **Target Level (101 = no end)**: the level your first Pokémon is to reach.
9. With Switch, pick the **Battler**, the Pokémon in slot 2 to 6 that fights. It starts at slot 2. Pick a slot that holds a Pokémon: with an empty one the bot repeats the walk to the Pokémon Center and never fights.
10. Press **Run**.

**Pickup** shows with a train mode, but is greyed out with `Diamond and Pearl have no Pickup yet.`, or `Platinum has no Pickup yet.`

With a milestone picked and a train mode on, an amber line can appear under **Train Type**:

**You see** `No way on foot to a Pokémon Center and back from <place> (<x>, <y>). When a heal is due, the hunt stops and waits for you.`
**It means** the bot knows no way to heal from the milestone's anchor, or from where your character stands when the milestone has none. It does not stop you from pressing **Run**.
**Do** hunt somewhere else, or press **Run** and heal by hand when the hunt stops.

The entry shows the hunt as running.

## The Repel trick

A Repel keeps away every wild Pokémon of a lower level than your first Pokémon that has not fainted and is not an egg. With the right Pokémon there, you meet only the higher levels of a place, and [the counts window](../03-dashboard.md#watch-the-counts) shows the new share of each Pokémon. Use it with **Spin** only: turning takes no steps, so the Repel does not run out.

1. Put first in your party a Pokémon at the lowest level you want to meet. It must still be able to run away.
2. Walk your character to the place you want to hunt. If the milestone has an anchor, the bot walks the last part, and each tile takes one step off the Repel. A Repel lasts 100 steps, so from the same patch of grass plenty is left. If it runs out on the way and the walk stops, close the message, use another Repel, and press **Resume**.
3. Use a Repel from the bag, and close every menu and message.
4. [Start the hunt](#start-the-hunt) with **Encounter Type** on **Spin**.

For example, Route 201 in Diamond and Pearl at night is 40 % Starly and 60 % Bidoof, at levels 2 and 3. With a Repel and a level 3 Pokémon first, it is 30 % Starly and 70 % Bidoof, all at level 3. In Platinum the same place at night is 40 % Starly, 50 % Bidoof and 10 % Kricketot, and with that Repel 30 %, 50 % and 20 %.

If that Pokémon's level is above every level of the place, no battle starts, the bot turns for ever, and the counts window has no rows.

On a **Run** hunt every tile uses up a step. When the Repel runs out, the game shows a message, and the bot does not close it. What Run does then has not been seen. If the hunt stops, Discord tells you, with the first message under [The hunt stopped while looking for a battle](#the-hunt-stopped-while-looking-for-a-battle): close the game's message and press **Resume**.

## Training

With **Train Type** on Standard or Switch the bot fights the wild Pokémon it is not hunting for. In tests driven by hand in Oreburgh Gate 1F, four encounters on Diamond took 35 to 45 s each, and four on Platinum 28 to 47 s, none with a level-up.

**The fight.** The bot uses the move the damage calculator picks. It runs away instead when the Pokémon that fights is at a quarter of its HP or less, or has no PP left on a damaging move. With Switch, a switch that does not go through is tried three times at most; then the bot runs from that battle and the hunt goes on. That sends no message. The backend's window shows `[DpptBattle] running: 3 switches to slot <n> did not land`.

**Level-ups and new moves.** The bot closes the level-up boxes and lets a Pokémon evolve. A Pokémon with a free move slot learns a new move by itself. One that knows four moves makes the bot ask you on Discord: see [How do I answer a new-move question?](../05-discord.md#how-do-i-answer-a-new-move-question)

**While a question is open, do not play on by hand.** The answer goes to the move question that is on the screen when it arrives, even if that is another one by then.

**The walk to heal.** Before each encounter the bot looks at the Pokémon that fights. At a quarter of its HP or less, or with fewer than 3 PP left on damaging moves, it walks to the nearest Pokémon Center, talks to the nurse and walks back. With Switch it also goes when your first Pokémon has fainted. The backend's window shows a line starting `[Orchestrator] heal trip:`. On the way the bot runs from every wild battle and logs it, and a Pokémon you are hunting for still stops it.

**When your Pokémon faints.** The bot touches Flee once at "Use next Pokémon?". If that works, it walks to the Pokémon Center and goes on after it. If it fails, or a second Pokémon faints on that walk, the hunt [stops and waits](#the-hunt-stopped-in-a-battle).

**After the Target Level is reached,** a hunt whose milestone is not complete goes on, but only runs from battles. It no longer walks to a Pokémon Center, so a Pokémon that faints then stays fainted until you heal it.

**Poison.** A poisoned Pokémon loses HP as your character walks, and is cured at its last HP with a message that it survived the poisoning. The bot closes that message on a Run hunt and on every walk, with training or without. A Spin hunt takes no steps, so the message does not come up there. In a battle a poisoned Pokémon fights as usual.

**Two places where the walk to heal is different:**

- **Oreburgh City.** The first time your character walks through the city, a guide leads it off. The bot's walk then stops with [`Stuck walking to`](#the-walk-stopped). Press through his messages, and press **Resume**.
- **Snowpoint City.** The bot's map has no way into its Pokémon Center, so the bot looks for another one. When there is none on foot, the hunt stops and says so.

**What has not been seen yet.** The game's side of these was worked out on the emulator by hand, but a hunt by the bot has not been watched doing them:

- the whole walk to a Pokémon Center and back, from grass and from a cave;
- closing the poison message, on a walk and on a Run hunt;
- the stop at a trainer;
- a faint, with the Flee that works and the one that fails;
- a switch, a level-up and an evolution;
- a battle lost in a training hunt.

These have not been tried at all:

- a shiny you are not hunting for, fought while training;
- a move the game refuses to use;
- Oreburgh City's guide ending the bot's walk;
- a walk to heal through a cave with more than one floor;
- the repeated walk to the Pokémon Center with an empty Battler slot;
- a nurse that does not heal;
- text speed NORMAL, and your character on the Bicycle;
- places other than Route 201, Sandgem Town, Oreburgh City and Oreburgh Gate 1F.

## What does not work yet?

- Hunting by surfing or fishing.
- Pickup.
- Trying again after a failed escape.
- Headbutt, chained hunts and plans.

## When it finds a shiny

**You see** on Discord, the role mention and a gold card titled `✨ Shiny <Pokémon> found on <game file>! ✨`, with its nature, shiny value and IVs. On the dashboard, the entry offers only **Resume**.

**It means** the battle is waiting at the FIGHT menu, and the bot presses nothing more. There is no time limit.

**Do**

1. Catch it yourself in the emulator.
2. Close every message until your character can walk.
3. On the dashboard, press **Run** beside **Resume**.

The bot looks for the Pokémon in your party and boxes, saves the game, and records the catch. The save takes about 11 s, or about 19 s when the Pokémon went to a box (about 27 s [on Platinum](#on-platinum)). Then the hunt goes on, or ends if the milestone is complete.

If you did not catch it (it fainted, or you ran), press **Resume** all the same: nothing is recorded as caught, and the hunt goes on.

A shiny you are not hunting for does not stop the bot. Without training it runs from it. With training it fights it, except on a walk and once the Target Level is reached, where it runs. So with **PhaseTarget** a shiny the milestone does not need is knocked out, and with **NoTarget** every shiny is.

If the entry offers **Resume** again about 10 s later and Discord says nothing, the battle or one of its screens (the Pokédex page, the nickname question) was still open, or the bot could not read your party and boxes. Close everything until your character can walk, and press **Resume** again.

## When it stops and waits

The bot presses nothing more, the entry on the dashboard offers only **Resume**, and Discord gets one message, with the role mention, that starts with the game file's name. Find your message below. A word in angle brackets, like `<n>`, stands for what the bot fills in. Without Discord, the same sentence is in the backend's window.

### The hunt stopped while looking for a battle

These start with `<game file>: the hunt stopped.` There is no wild Pokémon to lose.

**You see** `The player cannot move, and no wild battle has started. The bot cannot tell why: most likely a trainer, a Repel that ran out, poison or a sign. Finish it by hand, walk back to the hunting spot if the player has left it, then press Resume.`
**It means** something stopped your character for 15 s, and it was not a wild battle. The message still names a trainer and poison, but the bot handles those two itself now, so a Repel that ran out or a sign is likelier.
**Do** finish what the game shows, usually by closing a message. Walk back to the spot if your character has left it, and press **Resume**.

**You see** `The player cannot walk yet: a menu or a message is probably open. Close it, walk back to the hunting spot if the player has left it, then press Resume.`
**It means** the bot was about to turn or run, and for 10 s your character could not walk. Usually a menu or a message is open. On a Run hunt it can also be the poison message, when the bot's press did not close it.
**Do** close it until your character can walk, and press **Resume**.

**You see** `The player is not on the tile the hunt turns on. That tile is <n> tiles left and <n> tiles up from where the player stands: walk back to it, then press Resume.`
**It means** a Spin hunt turns on the tile where it started, and your character is on another one.
**Do** walk the tiles the message counts, and press **Resume**.

**You see** `The player is off the line the hunt runs on. The middle of the line is <n> tiles right from where the player stands: walk back to it, then press Resume.`
**It means** a Run hunt runs on the line where it started, and your character is beside it or past one of its ends.
**Do** walk the tiles the message counts, and press **Resume**.

**You see** `The player is on another map than the hunting spot, perhaps after a blackout: walk back to the hunting spot, then press Resume.`
**It means** your character is on another map. After a lost battle the game takes it to a Pokémon Center.
**Do** walk back to the spot, and press **Resume**.

To hunt from a new spot instead, **Cancel** the hunt, stand there, and start it again. If the milestone has an anchor, set it again there first, or the bot walks back to the old one.

### The walk stopped

These start with `<game file>: the walk stopped.` They come on the walk to the anchor, on the walk to a Pokémon Center and back when training, and on the walk back when the hunt ends. `<place>` is the name of a place and the tile on it, for example `Sandgem Town, indoors (8, 11)`; an outdoor tile the bot was heading for can read `the overworld (<x>, <y>)`. Where the bot can read no tile, the message has `the game shows <state>, with no tile to read` instead of where the player stands.

**Resume** plans the walk again from where your character stands.

**You see** `The player cannot walk yet: the player stands on <place>, unable to move. A menu or a message is probably open: close it, then press Resume.`
**It means** the bot was about to walk, and for 10 s your character could not. It can also be the poison message, when the bot's press did not close it.
**Do** close the menu or message until your character can walk, and press **Resume**.

**You see** `Stuck walking to <place>: the player stands on <place>, unable to move, and has not got any further for 20 s. Walk the player on by hand, then press Resume.`, or the same with `free to move`.
**It means** something is in the way: a person or a message.
**Do** finish what the game shows, walk your character past it, and press **Resume**.

**You see** `Stuck walking to <place>: the player stands on <place>, free to move, and <place> was expected. Walk the player on by hand, then press Resume.`, or the same with `unable to move`.
**It means** a door or stairs led somewhere else than the bot expected.
**Do** walk your character on towards the spot by hand, and press **Resume**.

**You see** `No way on foot from <place> to <place> is known. Walk the player to the hunting spot by hand, then press Resume.`
**It means** the bot knows no way there without an HM.
**Do** walk to the spot yourself, with HMs if you need them, and press **Resume**: the bot carries on from there. Or **Cancel**, and set the anchor somewhere else.

**You see** `A trainer challenged the player on <place> (<x>, <y>). Finish the battle by hand, then press Resume.`
**It means** a trainer saw your character on the walk. The bot pressed nothing.
**Do** win the battle and close every message until your character can walk, and press **Resume**. The bot goes on with the same walk.

**You see** `No way on foot from <place> to a Pokémon Center is known. Heal by hand and walk back to the hunting spot, or walk into any Pokémon Center, then press Resume.`
**It means** your Pokémon needs to heal, and the bot knows no way to a Pokémon Center without an HM.
**Do** what the message says, and press **Resume**. The bot looks at your party again: healed, it hunts on; not healed, it plans the walk again from where your character stands.

**You see** `The nurse did not heal the party: the player stands on <place>, unable to move. Close what is open, then press Resume.`, or the same with `free to move`.
**It means** the bot stood at the counter, and the talk with the nurse did not start or did not go on.
**Do** close every message until your character can walk, and press **Resume**. The bot walks to the counter again.

### The hunt stopped in a battle

These start with the game file's name and end with `The hunt is waiting: finish the battle by hand, then press Resume.`, unless the entry says otherwise. After you press **Resume** the bot waits up to 10 s for your character to be able to walk. If it still cannot, the bot goes back to waiting without a second message: finish the battle, and press **Resume** again.

**You see** `a trainer challenged the player on <place> (<x>, <y>).`
**It means** a trainer saw your character on a Spin or Run hunt. The bot pressed nothing.
**Do** win the battle and close every message. Walk back to the spot if your character has left it, and press **Resume**.

**You see** `the wild Pokémon could not be read in 2 s: <what failed>. The wild Pokémon was not logged, and it may be shiny. Resume will neither record nor save a catch: if you catch it, save by hand before you press Resume.`
**It means** the battle is at the FIGHT menu, but the bot does not know which Pokémon it is.
**Do** look at the Pokémon before you run: it may be shiny. If you catch it, save the game yourself. Then walk back to the spot if you left it, and press **Resume**.

**You see** `Waited for the battle menu; the game state stayed <state>.`, then the same warning that the Pokémon was not logged and may be shiny.
**It means** a battle started, but its menu did not come up, and nothing changed for 30 s.
**Do** the same: look at the Pokémon first, and save by hand if you catch it.

**You see** `this is not a battle with one wild Pokémon: the setup flags read <value> and the wild party count reads <n>.`, then the same warning.
**It means** it is usually a trainer battle, or a battle with two wild Pokémon.
**Do** finish the battle. If a wild Pokémon in it is shiny and you catch it, save by hand. Walk back to the spot if you left it, and press **Resume**.

**You see** `the touch on RUN was not taken: the battle menu byte still reads 1 (touches sent: <n>).`, or the same with `did not read (<why>)` in place of `still reads 1`.
**It means** with `still reads 1`, the game did not take the touch on RUN; the bot touches it twice at most. With `did not read`, the bot could not see whether the touch was taken. The Pokémon is logged, and is not one you are hunting for.
**Do** run from the battle yourself, and press **Resume**.

**You see** `the escape failed: the battle menu came back after the touch on RUN was taken (<values>).`
**It means** the game took the touch on RUN, but the battle menu came back, so your Pokémon did not get away. The bot does not try a second time, with training or without. The menu coming back was seen on the three games; the bot's stop was not. The Pokémon is logged, and is not one you are hunting for.
**Do** finish the battle yourself, and press **Resume**. If it happens often, put a faster Pokémon first.

If your first Pokémon faints in a hunt without training, the bot's B answers no when the game asks whether to use the next one, and the hunt can go on with a fainted Pokémon in front. If your whole party faints, the game takes your character to a Pokémon Center, and the hunt stops with a message from [The hunt stopped while looking for a battle](#the-hunt-stopped-while-looking-for-a-battle). On the walk to an anchor, the bot plans the walk again from there instead. The faint and the lost battle were seen in the game by hand, but not with the bot's B pressed through them. With training, see [When your Pokémon faints](#training) and the next three entries.

**You see** `our Pokémon fainted and the one Flee failed: the game shows "Choose a Pokémon".`, ending `The hunt is waiting: send out a Pokémon and finish the battle by hand, then press Resume.`
**It means** your Pokémon fainted while training, and the game did not let the bot flee.
**Do** send out another Pokémon, finish the battle or run from it, and press **Resume**. While the Target Level is not reached, the bot then walks to a Pokémon Center.

**You see** `a second Pokémon fainted before the heal, and the game asks "Use next Pokémon?".`
**It means** on the walk to a Pokémon Center, with one Pokémon already fainted, another one fainted in a wild battle.
**Do** finish the battle or flee from it, and press **Resume**. The bot goes on with the walk.

**You see** `the battle was lost: the game goes to a black screen and then to the last Pokémon Center.`, ending `The hunt is waiting: press A through the black screen and the nurse, and walk back to the hunting spot, then press Resume.`
**It means** no Pokémon in your party could fight any more in a training hunt.
**Do** what the message says, and press **Resume**.

**You see** `Waited for the free field after Run; the game state stayed <state>.`
**It means** this comes without training only. The bot ran away, but your character could not walk again, and nothing changed for 30 s. The Pokémon is logged, and is not one you are hunting for.
**Do** finish what the game shows until your character can walk, and press **Resume**.

**You see** `Waited for <what> after <the last touch>; the game state stayed <state>.`, for example `Waited for the next prompt or the end of the level-up after the switch to slot <n>; the game state stayed <state>.`
**It means** this comes with training only. After the bot's last touch, or in a level-up or an evolution, nothing in the game changed for 60 s. After `the switch to slot <n>`, the party screen is probably still open. It can also be a move the game refuses to use, which has not been seen yet. The Pokémon is logged, and is not one you are hunting for.
**Do** finish the battle yourself until your character can walk, and press **Resume**.

### The save after a catch stopped

**You see** `<game file>: the save after the catch stopped. <what stopped it> The Pokémon is caught and still on the emulator; the catch is not recorded yet. The hunt is waiting: press Resume again once the game stands in the field, or save by hand and then press Resume.`

**It means** the Pokémon is caught in the game, but the bot did not see the game save. What stopped it is one of:

- `Waited for a free field to save from; the game state stayed <state>.`: a menu, a message or the battle was still open. Nothing was pressed.
- `<game file>: the save file <path> could not be read before saving; nothing was pressed. Press Resume again.`
- `<game file>: waited for <what>; the game stayed <state>. Nothing was saved.`, or `<game file>: the start menu shows no SAVE (4) in [<entries>]. Nothing was saved.`: the start menu did not open, or the bot did not reach SAVE in it.
- `<game file>: SaveGame ran but the game stayed <state>.`: nothing changed for 30 s (45 s on Platinum) after the bot pressed save.
- `<game file>: the save counters did not rise (before <counters>, after <counters>).`: the save file holds no newer save.
- `The emulator did not answer during the save (<error>).`

**Do** leave the emulator open. Close every menu and message until your character can walk, and press **Resume** again, as many times as it takes. The bot saves and records the catch once.

## When does it end?

Without training, when the milestone is complete. With training, when the milestone is complete and your first Pokémon has reached the Target Level, whichever comes last; with NoTarget, when it has reached the Target Level.

When the milestone becomes complete, Discord gets `<milestone> is complete on <game file>.` At the end the bot walks back to the tile the hunt started on, or to the anchor, and the hunt ends. After Spin your character is already there. If [the walk back stops](#the-walk-stopped), the milestone is complete all the same: press **Resume** to finish the walk, or **Cancel**. You can also press **Cancel** on the dashboard at any time.

## If Run is refused

The dashboard shows the reason in red, and nothing was pressed in the game.

| You see | It means | Do |
|---|---|---|
| `The emulator did not answer within 10 s. Check its window, then start again.` | The emulator is frozen, paused or closed. | Get it running again, then press **Run**. |
| `A train mode must be supplied when TargetType is NoTarget, otherwise the event has no stopping condition.` | Target Type is NoTarget and Train Type is None, so the hunt would never end. | Pick **Standard** or **Switch**, or another Target Type. |
| `TargetLevel must be a positive value when a train mode is enabled.` | Train Type is Standard or Switch, and **Target Level** is empty or 0. | Fill in a level above 0. |
| `Diamond and Pearl have no Pickup yet.`, or `Platinum has no Pickup yet.` | Pickup is on. It is greyed out for these games. | Untick **Pickup**. |
| `A x or y range must be supplied for Run Encounter Event` | Both ranges are 0. | Fill in **X Range** or **Y Range** with a number above 0. |
| `Only x or y range must be supplied, not both.` | Both ranges are filled in. | Set one of them to 0. |
| `X and Y range must be non-negative values` | A range is below 0. | Use a number above 0. |
| `<place>: the anchor (<x>, <y>) is not Grass.`, or `is not Cave.` | The anchor set on the milestone is not on the place's grass or cave floor. | Stand on the grass or cave floor and click **Set anchor here** again, or click **Clear** in the Milestone Editor. |
| `<place>: no hunt yet.` | The milestone's place is met by surfing or with a rod. | Pick one of a place under **Land**. |
| `<milestone> is archived.` or `<milestone> is not ticked for <game file>.` | The milestone is not offered on this game file. | Change it in the [Milestone Editor](../03-dashboard.md#game-files-archived-and-the-location), or pick another. |
| `<place> is hunted with Static Encounter.` | The milestone is attached to a starter's place, such as `Lake Verity - Turtwig`, or `Route 201 - Turtwig` on Platinum. | Pick one with no location. |
| `DP:<milestone> does not exist`, or `Pt:<milestone> does not exist` | The bot no longer has that milestone. | Pick another. |
| `Diamond and Pearl have no Headbutt trees.`, or `Platinum has no Headbutt trees.` | Encounter Type is Headbutt, which is greyed out with this sentence after it. | Pick **Spin** or **Run**. |
| `This game has no fishing hunt yet.` | Encounter Type is Fishing (Old Rod), Fishing (Good Rod) or Fishing (Super Rod). All three are greyed out with this sentence after it. | Pick **Spin** or **Run**. |

For anything else, see [When something goes wrong](../07-when-something-goes-wrong.md).

Next: [Discord](../05-discord.md)
