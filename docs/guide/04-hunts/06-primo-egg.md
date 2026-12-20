<!-- Derived from: docs/specs/primo-egg-hunt.md (Summary, Non-goals, FR-1, FR-2, FR-16), docs/specs/static-encounter-milestones.md (FR-1 to FR-4, FR-13, FR-15, FR-17 to FR-21, FR-24 to FR-33), ShinyBotHunter/Games/Hgss/HgssPrimoEggEvent.cs (ExecuteWithResultAsync, StartAsync, StartPrimoEggAsync, ReceivedEggRefusal, EnsurePartyHasRoomForEggAsync, AlreadyReceived, SoftResetAsync, SaveShinyAsync, ParkOnFullParty, PartyFull, PlanLeavesAsync), ShinyBotHunter/Games/Hgss/HgssStaticStart.cs (RunAsync, TurnAsync, SaveAsync, WaitForIntroAsync), ShinyBotHunter/Games/Hgss/HgssEggHatch.cs, ShinyBotHunter/Configs/Events/PrimoEgg.json, ShinyBotHunter/Games/Hgss/PrimoEggConfig.cs, ShinyBotHunter/Data/HGSS/static-encounters.json, ShinyBotHunter/BotControl/EventRegistry.cs ("Static Encounter"), ShinyBotHunter/BotControl/BotService.cs (StartAsync), ShinyBotHunter/Games/Hgss/HgssStaticEncounterEvent.cs (StartStaticEncounterAsync, TellParkedAsync), ShinyBotHunter/Milestones/Milestone.cs (StaticLocationFor, StaticChoiceRefusal), ShinyBotHunter/Games/GameStateWait.cs (GameStateTimeoutException), ShinyBotHunter/Games/Hgss/HgssPointerService.cs (the save's members, "SoulSilver unread"), PokemonDashboard/src/renderer/src/components/admin/ActionParamFields.tsx (offeredMilestones, launchFill), PokemonDashboard/src/renderer/src/components/admin/EmulatorCard.tsx (the line under the drop-down), PokemonDashboard/src/renderer/src/components/admin/actionSchema.ts (field labels), docs/guide/04-hunts/04-togepi-egg.md, docs/guide/07-when-something-goes-wrong.md -->
# Primo egg hunt

Part of the [ShinyBotHunter guide](../README.md)

## What does this hunt do?

It gets the Slugma egg from Primo, walks until the egg hatches, and checks whether the Slugma is shiny. If it is not, it soft resets to the save in front of Primo and tries again. It stops when a shiny Slugma hatches.

The reset point is before Primo hands the egg over because what is in an egg is fixed the moment you receive it.

It is one of the four choices of the **Static Encounter** action, `Slugma (Primo's egg)`. The other three are the Sinjoh Ruins hunt, on [its own page](07-static-encounter.md).

It runs in HeartGold and SoulSilver. The password, the egg, the walk to the street and the hatch were tested before the hunt became a Static Encounter choice. The walk in to Primo, the turn and the bot's own saves (at the start and on a shiny) are new and have not yet run on an emulator.

**On SoulSilver the save's values read the same as on HeartGold.** The start menu's, the save app's, the save counter's and the last good sector's values the bot reads during its save were read on SoulSilver through real saves (the save's presses replayed, and the game's own save after a catch), and are HeartGold's; the same save has run on SoulSilver after a wild catch, and this hunt's has not yet. The bot presses the Save touch before it reads any of them, so if a value still read differently, the save would stop partway with a "Waited for" message (see [If it stops early](#if-it-stops-early)), and closing the save screen is then yours to do by hand:

- a different start-menu value stops at "the start menu to open the save after the Save touch", with the save screen open;
- a different save-app value stops at "the save app to ask ...", with the question up and no A pressed;
- a different save counter or sector value stops after the second A, at "the save counter to rise ..." or "the write to end ...", and by then the game may already have written the save.

None of this has been tried; it is what the code does, until this hunt runs on SoulSilver.

## What does your save need?

1. **An emulator that is already running with your save loaded.** This action does not start an emulator. Start one first with **Launch Bot + Continue**, as [the dashboard page](../03-dashboard.md) describes.
2. **Your character standing free in the field, somewhere the bot can walk to Primo from.** Primo stands in the Violet City Pokémon Center; his tile is map 158, tile (12, 12), facing up. You do not need to stand there or save there: the bot walks in, faces Primo and saves for you. Start from inside Violet City if you can. A wild battle on the way in stops the hunt (see [If it stops early](#if-it-stops-early)).
3. **A free party slot.** With six Pokémon in your party, Primo cannot hand the egg over, so the bot refuses to start.
4. **The Slugma egg not yet received on that save.** Primo gives it only once. While a Slugma or a Slugma egg is in your party, the bot refuses to start, because it takes that as a game that has already had the egg. That includes a Slugma of your own: put it in the PC first.

You do not need to know the password. The bot works it out from your trainer ID.

**The bot saves once when the hunt starts**, on Primo's tile, so every soft reset comes back there. Your save file changes. It is the save you would make yourself; keep a copy first if you want the file as it was.

The walk is outside in Violet City: the bot paces back and forth on the street outside the Mart, the same line as the Togepi egg hunt, so nothing should block that line.

## Start the hunt

1. On the dashboard, find the card for the emulator you started.
2. Pick **Static Encounter**.
   You see two fields, **Milestone** and **Static Encounter**.
3. In **Milestone**, choose the milestone to file the hatched Pokémon under. It lists the milestones at one of the four static places and the milestones with no location. Picking one made at `Violet City - Primo's Slugma Egg` sets **Static Encounter** to `Slugma (Primo's egg)` for you.
4. In **Static Encounter**, pick `Slugma (Primo's egg)` if it is not picked already.
   The line under it reads `Anchor: map 158 (12, 12), facing up, from the game data. The bot walks there and saves before the first attempt.`
5. Press **Run**.
   The card shows the hunt as running.

To make a milestone for this hunt, use **New from game data** in the Milestone Editor and pick `Violet City - Primo's Slugma Egg` under **Static**, as [the dashboard page](../03-dashboard.md#from-the-games-data) describes. A milestone with no location works too.

How the action form works in general is on [the dashboard page](../03-dashboard.md).

## What do the settings mean?

| What it means | Field on the dashboard |
|---|---|
| The milestone the hatched Pokémon are filed under. The hunt does not check the milestone's list: any shiny Slugma ends it. A milestone made at one of the other static places is refused. | Milestone |
| Which of the four static encounters to hunt: `Slugma (Primo's egg)` for this one. | Static Encounter |

Primo's tile comes from the game data that comes with the bot. Where the walk ends and the pacing line are in a file that comes with the bot. They are not settings for you to change.

## What happens in each attempt?

Once per run, before the first attempt:

1. The bot waits until your character can walk.
2. It walks into the Pokémon Center to Primo's tile through the navigator, the same walker that takes it to and from the street. The backend's window shows `[PrimoEgg] walking to the anchor at map 158, tile (12, 12) through the navigator`. If you are already on the tile, it walks nowhere.
3. It checks that your character is on Primo's tile, and turns to face him if it is not facing up.
4. It saves the game. Each press of the save is checked against the game's memory before the next. The game takes 8 to 17 seconds to write the save. The backend's window shows `[Static] saved at the anchor map 158 (12, 12), save <number>`.
5. It reads your trainer ID and works out the Slugma password from it. It writes the password to the backend's window as four word numbers.

The first attempt starts straight from there, with no soft reset first. Then each attempt:

1. It talks to Primo and enters the password's two words at each of his two prompts. After each prompt it checks that the game took the words it entered.
2. It takes the egg and finds it in your party.
3. It finds its own way out of the Pokémon Center to the street outside the Mart, going around anything in its way. If Professor Elm's Pokégear call rings on the way, the bot ignores it; the call changes nothing and there is nothing to do.
4. It walks back and forth on the street until the game itself starts the hatch. Every 30 seconds it writes the egg step count to the backend's window.
5. It presses A at "Oh?", answers No when asked whether to nickname the Pokémon, and waits until you can walk again.
6. It reads the hatched Pokémon and writes it to the encounter log.
7. If the Pokémon is shiny, the bot sends a shiny alert to [Discord](../05-discord.md), saves the game where the egg hatched, with the same checked presses as at the start, then records it as caught and finishes. See [When the shiny's save fails](#when-the-shinys-save-fails).
8. If not, it soft resets and continues the game, then checks you are back in front of Primo. The waits while continuing are slightly random, so each attempt plays out differently.

An attempt takes about 14 minutes, most of it walking.

**Tip:** a Pokémon with the Flame Body ability in your party, such as Magby or Magmar, halves the steps the egg needs, so each attempt is much shorter. The egg itself does not count. The bot does not need one.

## As a step of a plan

A Static Encounter with `Slugma (Primo's egg)` can be a step of a [plan](01-wild-encounter.md#plans-change-hunts-by-the-in-game-clock), for example Route 32 by day and Primo's egg at night. The other three choices cannot. How the step walks in, saves and hands back to the plan is on that page, under [A Static Encounter step](01-wild-encounter.md#a-static-encounter-step).

## What does it log?

- Every hatched Pokémon goes into the encounter log with the game, the milestone, the Pokémon, the time and the game file.
- The shiny one is added to your caught Pokémon, once the game has been saved with it.

[Your data](../06-your-data.md) explains where these are kept.

## How does it stop?

- **It finishes** when a shiny Slugma hatches. It saves first.
- **You cancel it** from the dashboard, as [the dashboard page](../03-dashboard.md) describes. Once the shiny's save has begun, Cancel does not cut it short. Cancel stops the hunt but leaves the emulator open with the game as it was; see the warning under [If it stops early](#if-it-stops-early).
- **It waits for you** when the shiny's save does not go through, as below.
- **It gives up with a message**, as listed below.

These messages show in the backend's window, as `[BotService] Event '<name>' crashed`, with the message in that line's `Exception` field; on the dashboard the emulator goes idle with **Run** offered again. See [Where do the bot's messages appear?](../07-when-something-goes-wrong.md#where-do-the-bots-messages-appear). The refusals at **Run** are the exception: they show on the dashboard when you press **Run**.

### When the shiny's save fails

If a press of the shiny's save is not taken, the bot stops pressing and waits for you. The backend's window shows `[PrimoEgg] parked: ` followed by a "Waited for" message from the list below, and the card offers **Resume**. The game is left as it is: nothing is reset, and the shiny is in your party but not yet in the save. It is not recorded as caught yet; the alert and the encounter log have already gone out. The bot also posts `<file>: the hunt stopped before the shiny was saved. <message> The shiny is in the party and still on the emulator; it is not recorded yet. The hunt is waiting: press Resume once the game stands in the field, or save by hand and then press Resume.` to [Discord](../05-discord.md), mentioning the shiny-alert role.

1. Look at the emulator. Close any menu or message so your character stands free in the field. Do not reset the game.
2. Press **Resume**.
   The bot does only the save again, from where your character stands. Then it records the shiny as caught and finishes.

If the save stops again, Resume parks again with the new message.

If you cancel instead of pressing **Resume**, save the game in the emulator by hand first: Cancel drops the waiting hunt, and the shiny is then never saved by the bot nor recorded as caught.

## If it stops early

When the bot stops, or you cancel it, partway through an attempt, the egg may already be in your party, and the game's own flag that Primo has given it is set. The emulator stays open with that game. If the bot saved that game, Primo would refuse on that save for good. So the bot reads your party before its first save: with a Slugma or a Slugma egg in it, **Run** is refused, a plan is refused at **Run** with the step's name in front, and a plan's step that reaches Primo waits for you. Nothing is saved.

**One case the bot cannot see yet:** an egg or a Slugma taken since the game was last saved and then put in the PC (or released). Your party then shows nothing, and **Run** would save that game. Do not do that before **Run**. The bot can only see this once it reads the game's own flag, which has not yet been read on an emulator (E13 in the feature's [Emulator work owed](../../specs/static-encounter-milestones.md#emulator-work-owed)).

The safe way back: with the bot idle, click **Cancel** on its entry once more. That closes the emulator (see [Stop an action or close an emulator](../03-dashboard.md#stop-an-action-or-close-an-emulator)). Start it again with **Launch Bot + Continue**, which loads the last save in the game, the one the hunt made in front of Primo, then press **Run**. From there the bot walks nowhere and saves again.

**You see** Run refused with "Party is full (6/6). The egg needs a free party slot or the NPC will not hand it over. Deposit or release a pokemon before starting this hunt."
**It means** your party has no room for the egg.
**Do** put one Pokémon in the PC and press **Run** again.

**You see** "The party holds a Slugma or a Slugma egg, so this game has already had Primo's egg and the bot will not save it. Close the emulator (Cancel on its entry until it closes), start it again with Launch Bot + Continue to load the last save, and press Run. A Slugma that is not Primo's goes in the PC first." It shows on the dashboard when you press **Run**; in the backend's window after `[BotService] Event '<name>' crashed` when the party read at **Run** had failed and the hunt read it again; and in a plan as `[PrimoEgg] parked: ` followed by the sentence, with the step waiting for you.
**It means** a Slugma or a Slugma egg is in your party, so the bot takes the game in the emulator as one that has already had Primo's egg, and saves nothing.
**Do** what the sentence says: close the emulator and start it again, as in the warning above, then press **Run**. For a plan's step that waits, the first **Cancel** on its entry drops the plan and the second closes the emulator; start it again with **Launch Bot + Continue** and press **Run** on the plan, which checks your party again. If the Slugma is your own and not Primo's, put it in the PC first.

**You see** Run refused with "NAME is at PLACE, not Slugma (Primo's egg)." with your milestone and a static place, such as `Sinjoh Ruins - Dialga`, or a wild one.
**It means** the milestone was made at another place, so its hunt is not this one.
**Do** pick a milestone made at `Violet City - Primo's Slugma Egg`, or one with no location.

**You see** Run refused with a message naming `./Configs/Events/PrimoEgg.json`, or "Primo egg config not found at ...".
**It means** the file that comes with the bot is broken or missing.
**Do** see [When something goes wrong](../07-when-something-goes-wrong.md).

**You see** "Waited for the overworld ready; the game state stayed" and what the game showed.
**It means** your character could not walk for 10 seconds: when you pressed **Run**, or after a soft reset.
**Do** close any menu or message. If it was after a soft reset, see the warning above first. Then press **Run** again.

**You see** "The walk to Violet City - Primo's Slugma Egg's anchor ended on map ..., tile (..., ...), the navigator in ...; the anchor is map 158, tile (12, 12)." (with where your character ended and the navigator's state in place of the dots).
**It means** the walk in did not end on Primo's tile. The navigator's state says why: `BattleStart` is a wild battle that started on the way; `Complete` with no step taken is no way found from where you stood; `Waiting` is a trainer's challenge on the way, or a step of the walk that stalled.
**Do** finish or run from any battle, then press **Run** again from inside Violet City. A Repel keeps wild Pokémon away on the walk in.

**You see** "The turn to face up moved the player to (..., ...).", "The turn to face up left the player on map ..., tile (..., ...), facing ...." or "The turn to face up was not taken after 3 presses: map ..., tile (..., ...), facing ...."
**It means** the bot pressed Up on Primo's tile to face him, and your character stepped off the tile, turned another way, or did not turn after three presses that the game showed it had dropped.
**Do** look at the emulator, close anything on screen, and press **Run** again.

**You see** "Waited for a free field to turn in; the game state stayed" and what the game showed.
**It means** the bot stood on Primo's tile but your character could not walk for 10 seconds, so it could not turn.
**Do** look at the emulator, close anything on screen, and press **Run** again.

**You see** "Waited for" followed by a step of the save, then "; the game state stayed" with what the game showed and `save counter`, `last good sector` and `save app` readings. The steps are "a free field to save from", "the start menu to open the save after the Save touch", "the save app to ask "Would you like to save the game?"", "the save app to take the first A", "the overwrite question or the save counter to rise", "the save counter to rise to ... after the second A", "the write to end (the last good sector to leave ...)", "the start menu to be idle after the write" and "the field free after B from the start menu".
**It means** one press of the save was not taken: the game showed the same thing for 10 seconds (120 seconds while it writes). A reading such as `NullPointer at hop 1`, or `save app function 0x...` with another number than the save app's, means the bot could not find that value in the game's memory; on SoulSilver see [the note at the top](#what-does-this-hunt-do).
**Do** look at the emulator, close the save menu by hand if it is still open, and press **Run** again. If it was the shiny's save, the bot waits for you instead: see [When the shiny's save fails](#when-the-shinys-save-fails).

**You see** "Primo gave no egg: this save already received the egg (FLAG_GOT_SLUGMA_EGG_FROM_PRIMO is set)."
**It means** this save has already had the Slugma egg from Primo.
**Do** load a save made before receiving the egg.

**You see** "Primo gave no egg: Primo refused the password.", "Primo gave no egg: the party is full." or "Primo gave no egg: Primo's script ended with result ..." (with a number in place of the dots).
**It means** Primo did not hand the egg over.
**Do** look at the emulator to see what Primo said, then see [When something goes wrong](../07-when-something-goes-wrong.md).

**You see** "after prompt ..., 0x8000 and 0x8001 read ...; entered ..." (with the prompt and the word numbers in place of the dots).
**It means** the words the game took at that prompt are not the ones the bot entered.
**Do** look at the emulator to see where the conversation stopped, then reset to the save in front of Primo and press **Run** again.

**You see** "Waited for Primo's script" followed by where it was ("to start", "after prompt 1", "after prompt 2", "after the egg", or nothing, before the first prompt) and what the game showed.
**It means** the conversation with Primo did not start, or stopped moving for 20 seconds.
**Do** look at the emulator to see where the conversation stopped, then reset to the save in front of Primo and press **Run** again.

**You see** "Waited for the easy-chat app (overlay ...) to open; the sub-app stayed ... for 10 s".
**It means** the word-entry screen did not open after Primo asked for the password.
**Do** look at the emulator, then reset to the save in front of Primo and press **Run** again.

**You see** "No species 218 egg in the party after Primo's script; the party holds species ..." (with the species numbers in your party in place of the dots).
**It means** the conversation finished but the bot could not find the Slugma egg in your party.
**Do** check your party in the emulator, then see [When something goes wrong](../07-when-something-goes-wrong.md).

**You see** "The walk to the line stopped at map ..., tile (..., ...), the navigator in ..." (with the map, the tile and the navigator's state in place of the dots).
**It means** the bot could not find or finish its way to the street.
**Do** look at the emulator for anything in the way, then reset to the save in front of Primo and press **Run** again.

**You see** "Waited for script 2021 while pacing; the day care step counter stayed ... for 30 s" (with the step count in place of the dots).
**It means** the step count did not change for 30 seconds, so the bot was not taking steps. Something is in the way on its walking path.
**Do** look at the path in the emulator for anything in the way, then reset to the save in front of Primo and press **Run** again.

**You see** "Waited for" followed by a hatch step, such as "the hatch app (overlay 95) to close", and what the bot saw (overlay and cursor).
**It means** a step of the hatch waited 30 seconds with nothing changing on screen, or a button press did not take after three tries.
**Do** look at the emulator to see where the hatch stopped, then see [When something goes wrong](../07-when-something-goes-wrong.md).

**You see** "No party slot holds pid ... after the hatch script ended" or "Party slot ... (pid ...) is still an egg after the hatch script ended".
**It means** the hatch finished but the bot could not find the hatched Pokémon in your party by the egg's PID, or the egg had not hatched.
**Do** check your party in the emulator, then see [When something goes wrong](../07-when-something-goes-wrong.md).

**You see** "After the soft reset the player is on map ..., tile (..., ...), facing ..., not facing Primo on map 158, tile (12, 12)."
**It means** after the soft reset your character was not back in front of Primo, so the save the game loaded is not the one the hunt made.
**Do** look at where your character is. If no egg was taken since the reset, press **Run**: the bot walks in and saves again.

**You see** "...: the intro did not start taking keys within 35 s; last seen ... Nothing was pressed." (with the game's file name and the values it last read in place of the dots).
**It means** after the soft reset the game's opening movie did not reach the point where it takes buttons within 35 seconds, so the bot did not continue the game. If your character is still in the field, the reset was not taken. Otherwise the emulator may be running far below full speed, or the game is not an English HeartGold or SoulSilver.
**Do** look at the emulator to see where the game is. If no egg was taken since the last save, load it and press **Run** again; otherwise see the warning above first.

**You see** "[PrimoEgg] the trainer ID's pointer chain did not read; the save data may be absent".
**It means** the bot could not read your trainer ID from the game's memory, which happens when no save is loaded.
**Do** see [When something goes wrong](../07-when-something-goes-wrong.md).

**You see** "[PrimoEgg] the script's special variables read failed" or "[EggHatch] the day care step counter read failed", followed by where the read stopped.
**It means** the bot could not read a value it needs from the game's memory.
**Do** see [When something goes wrong](../07-when-something-goes-wrong.md).

For anything else, see [When something goes wrong](../07-when-something-goes-wrong.md).

Next: [Static encounter hunt](07-static-encounter.md)
