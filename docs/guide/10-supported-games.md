<!-- Derived from: ShinyBotHunter/GameIdentity/RomInfoService.cs (GameCodes, TestedRevisions), ShinyBotHunter/Games/Hgss/HgssProfile.cs, ShinyBotHunter/Games/Rs/RsProfile.cs and ShinyBotHunter/Games/Dppt/DpptProfile.cs (capabilities, revisions, rates), ShinyBotHunter/Games/GameCapabilities.cs, ShinyBotHunter/BotControl/EventRegistry.cs (All: each action and the capability it needs), ShinyBotHunter/Games/Rs/WishmakerJirachiEvent.cs (Roms), ShinyBotHunter/Milestones/Milestone.cs (NoHuntYet), docs/guide/01-install.md (Where do the game files go?), docs/guide/03-dashboard.md (What each action asks for, From the game's data, Watch the counts, Choose a theme), PokemonDashboard/src/renderer/src/utils/theme.ts (THEMES), docs/specs/dppt-training.md (End QA: the cave runs), docs/guide/05-discord.md (What does the bot post in Discord?, How do I answer a new-move question?), docs/guide/04-hunts/01-wild-encounter.md, 07-static-encounter.md (tested on HeartGold), 08-rs-wild-encounter.md (What does your save need?, What is still off, the anchor, Spin and Run, When it heals, When a trainer is on the way), 11-dp-wild-encounter.md (What do you need before you start?, Training, What does not work yet?, Hunt from an anchor, The hunt stopped while looking for a battle), 01-wild-encounter.md (What does your save need?, Where the hunt starts: the anchor, Which actions can be steps, What happens in each encounter?, Fish with a rod), docs/specs/fishing-encounter.md (Evidence: which rods ran on which game), docs/guide/07-when-something-goes-wrong.md (the Navigator stops), ShinyBotHunter/Games/Hgss/HgssNavigatorEvent.cs (the Cut read, the poison, Repel and sign outcomes of a segment), ShinyBotHunter/Games/Hgss/HgssPoisonWatch.cs (ClearPoisonScriptAsync), ShinyBotHunter/Games/Rs/RsNavigatorEvent.cs (the route search with flags, CloseRepelMessageAsync), ShinyBotHunter/Games/Dppt/DpptProfile.cs (isRepelMessage, closeRepelMessage), ShinyBotHunter/Games/Dppt/DpptNavigatorEvent.cs (the heal, the poison message), ShinyBotHunter/Games/Dppt/DpptBattleEvent.cs (TrainAsync), ShinyBotHunter/Games/Dppt/DpptLevelUp.cs (AskMoveAsync), ShinyBotHunter/Pathfinding/Capability.cs -->
# Supported games and features

Part of the [ShinyBotHunter guide](README.md)

This page shows on one screen which games the bot runs, which version of each, and what it can do in each one.

- ✅ the bot does it in this game.
- ❌ the bot does not do it in this game yet.
- N/A the game itself does not have it.

## Which versions of each game work?

The bot reads the game and its revision from the ROM file, not from the file's name. "Version 1.0" is revision 0, "version 1.2" is revision 2, and so on.

| Game | Runs on | Tested on | Emulator |
|---|---|---|---|
| HeartGold, SoulSilver | Revision 0 | Revision 0 | BizHawk |
| Ruby, Sapphire | Revisions 1 and 2 | Revision 2 | BizHawk, and Dolphin for the Wishmaker Jirachi hunt |
| Diamond, Pearl | Revision 5 | Revision 5 | BizHawk |
| Platinum | Revision 1 | Revision 1 | BizHawk |
| Emerald, FireRed, LeafGreen | ❌ Named on the dashboard only; no hunt | | |

With any other revision the emulator does not open; see [Where do the game files go?](01-install.md#where-do-the-game-files-go).

## Which hunts work in which game?

| Hunt | HeartGold, SoulSilver | Ruby, Sapphire | Diamond, Pearl | Platinum | Notes |
|---|:-:|:-:|:-:|:-:|---|
| [Shiny Starter Hunt](03-dashboard.md#start-a-hunt-that-launches-its-own-emulators) | ✅ | ✅ | ✅ | ✅ | One page per game: [HeartGold and SoulSilver](04-hunts/02-hgss-starter.md), [Ruby and Sapphire](04-hunts/03-rs-starter.md), [Diamond, Pearl and Platinum](04-hunts/09-dppt-starter.md). |
| Wild Encounter, in grass and caves | ✅ | ✅ | ✅ | ✅ | [HeartGold and SoulSilver](04-hunts/01-wild-encounter.md), [Ruby and Sapphire](04-hunts/08-rs-wild-encounter.md), [Diamond, Pearl and Platinum](04-hunts/11-dp-wild-encounter.md). Caves are untested on Ruby and Sapphire. On Diamond, Pearl and Platinum the bot's hunt was run in one cave, Oreburgh Gate, with training. |
| [Wild Encounter, by fishing](04-hunts/01-wild-encounter.md#fish-with-a-rod) | ✅ | ❌ | ❌ | ❌ | With the Old, Good or Super Rod. The Good and Super Rods are tested on HeartGold; on SoulSilver only the Old Rod is. In the other games a milestone at a rod place reads `(no hunt yet)`. |
| Wild Encounter, by surfing or Rock Smash | ❌ | ❌ | ❌ | ❌ | A milestone at such a place reads `(no hunt yet)`. |
| Wild Encounter, by Headbutt | ✅ | N/A | N/A | N/A | |
| Chained Encounter | ✅ | ❌ | ❌ | ❌ | Several wild hunts one after another. |
| Plan | ✅ | ❌ | ❌ | ❌ | Changes hunts by the in-game clock. |
| [Togepi egg](04-hunts/04-togepi-egg.md) | ✅ | N/A | N/A | N/A | |
| [Primo's Slugma egg](04-hunts/06-primo-egg.md) | ✅ | N/A | N/A | N/A | |
| [Dialga, Palkia or Giratina at the Sinjoh Ruins](04-hunts/07-static-encounter.md) | ✅ | N/A | N/A | N/A | Tested on HeartGold; SoulSilver is untested. |
| [Phone Stones](04-hunts/10-phone-stones.md) | ✅ | N/A | N/A | N/A | Collects Leaf Stones and Fire Stones, not Pokémon. |
| [Wishmaker Jirachi](04-hunts/05-wishmaker-jirachi.md) | N/A | ✅ | N/A | N/A | Revision 2 only. Needs Dolphin. |

## What can a wild hunt do in each game?

| Feature | HeartGold, SoulSilver | Ruby, Sapphire | Diamond, Pearl | Platinum | Notes |
|---|:-:|:-:|:-:|:-:|---|
| Turn on the spot (Spin) | ✅ | ✅ | ✅ | ✅ | |
| Walk back and forth (Run) | ✅ | ✅ | ✅ | ✅ | |
| Walk to the milestone's anchor first | ✅ | ✅ | ✅ | ✅ | An anchor comes with 24 of the 46 grass and cave places of Ruby and Sapphire, 45 of the 86 of Diamond and Pearl, and 45 of the 90 of Platinum. You can set your own on any. |
| Stop at a shiny for you to catch, then save and record the catch | ✅ | ✅ | ✅ | ✅ | |
| [Catch the shiny by itself](04-hunts/01-wild-encounter.md#catch-shinies-automatically) | ✅ | ❌ | ❌ | ❌ | Only with **Catch shinies automatically** ticked. |
| Train a Pokémon (Train Type Standard or Switch) | ✅ | ✅ | ✅ | ✅ | On Ruby and Sapphire, a US ROM only. |
| Walk to a Pokémon Center to heal | ✅ | ✅ | ✅ | ✅ | Only when training. |
| Take Pickup items | ✅ | ✅ | ❌ | ❌ | Only when training. |

## Where can the bot walk by itself?

The bot walks to a milestone's anchor, and when training to a Pokémon Center and back. A place it cannot walk to can still be hunted: walk there yourself and start the hunt where you stand.

| Feature | HeartGold, SoulSilver | Ruby, Sapphire | Diamond, Pearl | Platinum | Notes |
|---|:-:|:-:|:-:|:-:|---|
| Walk between maps, through doors and stairs | ✅ | ✅ | ✅ | ✅ | |
| Run from wild battles on the way, and log them | ✅ | ✅ | ✅ | ✅ | A Pokémon you are hunting for still stops the bot, or is caught by it with **Catch shinies automatically** ticked. |
| Know which people your story has moved out of the way | ❌ | ✅ | ❌ | ❌ | On Ruby and Sapphire the bot reads your save's story progress and plans round a person who still blocks a path. |
| Cross deep snow | N/A | N/A | ❌ | ❌ | |
| Beat a trainer on the way | ❌ | ❌ | ❌ | ❌ | The bot stops and waits for you to win and press **Resume**. |

## Which HMs does the bot use on a walk?

| Feature | HeartGold, SoulSilver | Ruby, Sapphire | Diamond, Pearl | Platinum | Notes |
|---|:-:|:-:|:-:|:-:|---|
| Cut | ✅ | ❌ | ❌ | ❌ | Needs a Pokémon in the party that knows Cut, and the Hive Badge. |
| Surf | ❌ | ❌ | ❌ | ❌ | |
| Strength | ❌ | ❌ | ❌ | ❌ | |
| Rock Smash | ❌ | ❌ | ❌ | ❌ | |
| Waterfall | ❌ | ❌ | ❌ | ❌ | |
| Whirlpool | ❌ | N/A | N/A | N/A | |
| Rock Climb | ❌ | N/A | ❌ | ❌ | |
| Dive | N/A | ❌ | N/A | N/A | |

A place behind water, a rock or, outside HeartGold and SoulSilver, a small tree is out of the bot's reach.

## What does the bot close by itself?

A message in the field stops your character. Where the bot does not close it, the hunt stops and waits for you.

| Feature | HeartGold, SoulSilver | Ruby, Sapphire | Diamond, Pearl | Platinum | Notes |
|---|:-:|:-:|:-:|:-:|---|
| The Repel message, on a Run hunt | ✅ | ✅ | ❌ | ❌ | On Ruby and Sapphire, a US ROM only. On Diamond, Pearl and Platinum use a Repel with Spin only. |
| The Repel message, on a walk | ✅ | ❌ | ❌ | ❌ | |
| The poison message, on a walk | ✅ | ❌ | ✅ | ✅ | The message that a poisoned Pokémon survived. On Diamond, Pearl and Platinum the bot closes it on a Run hunt too. |
| A town or route sign, on a walk | ✅ | ❌ | ❌ | ❌ | |

## What do the dashboard and Discord show for each game?

| Feature | HeartGold, SoulSilver | Ruby, Sapphire | Diamond, Pearl | Platinum | Notes |
|---|:-:|:-:|:-:|:-:|---|
| [Milestones made from the game's data](03-dashboard.md#from-the-games-data) | ✅ | ✅ | ✅ | ✅ | |
| Male and female rows in a milestone | ✅ | N/A | ✅ | ✅ | |
| Milestones for the Hoenn Sound and Sinnoh Sound | ✅ | N/A | N/A | N/A | |
| [Each Pokémon's share of the encounters, on the counts window](03-dashboard.md#watch-the-counts) | ✅ | ✅ | ✅ | ✅ | |
| [Dashboard themes in the game's colours](03-dashboard.md#choose-a-theme) | ✅ | ✅ | ✅ | ✅ | Any theme can be used with any game. |
| [Discord shiny alert](05-discord.md#how-do-i-read-a-shiny-alert) | ✅ | ✅ | ✅ | ✅ | |
| [Discord new-move question](05-discord.md#how-do-i-answer-a-new-move-question) | ✅ | ✅ | ✅ | ✅ | Asked while training, and on HeartGold and SoulSilver also when a shiny the bot was catching itself faints and your Pokémon gains a level from it. |

Next: [Back to the guide](README.md)
