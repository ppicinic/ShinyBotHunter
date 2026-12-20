<!-- Derived from: docs/specs/sinjoh-static.md (Summary, Non-goals, FR-1 to FR-15), docs/specs/static-encounter-milestones.md (FR-1 to FR-4, FR-13 to FR-21, FR-25), ShinyBotHunter/Games/Hgss/HgssStaticEncounterEvent.cs (StaticEncounterRefusalAsync, StaticWalks, StartStaticEncounterAsync, HuntAsync, WalkToAnchorAsync, ResetAsync, FinishAsync, SaveShinyAsync, TellParkedAsync, Stop), ShinyBotHunter/Games/Hgss/HgssStaticStart.cs (RunAsync, TurnAsync, SaveAsync, WaitForIntroAsync), ShinyBotHunter/Games/Hgss/StaticEncounterConfig.cs, ShinyBotHunter/Configs/Events/StaticEncounter.json, ShinyBotHunter/Data/HGSS/static-encounters.json, ShinyBotHunter/BotControl/BotService.cs (StartAsync, GetBotActionsAsync), ShinyBotHunter/Milestones/Milestone.cs (StaticLocationFor, StaticChoiceRefusal), ShinyBotHunter/BotControl/EventRegistry.cs ("Static Encounter"), ShinyBotHunter/Games/Hgss/HgssPointerService.cs (the save's members, "SoulSilver unread"), PokemonDashboard/src/renderer/src/components/admin/ActionParamFields.tsx (the choices dropdown, offeredMilestones, launchFill), PokemonDashboard/src/renderer/src/components/admin/EmulatorCard.tsx (the line under the drop-down), PokemonDashboard/src/renderer/src/components/admin/actionSchema.ts (field labels), docs/guide/04-hunts/06-primo-egg.md -->
# Static encounter hunt

Part of the [ShinyBotHunter guide](../README.md)

## What does this hunt do?

It walks onto the circle you pick on the Mystri Stage, answers Yes, waits through the cutscene, says No when asked whether to nickname the Pokémon, and presses through the dialogue after it. Then it opens the new Pokémon's summary and checks it there. If the Pokémon is not shiny, the bot soft resets and tries again. It stops at the first shiny.

The Pokémon is decided when it is handed over after the cutscene, so the reset point is a save on the stage, before you step onto the circle. The bot makes that save itself on tile (16, 14), in front of the circles.

It is three of the four choices of the **Static Encounter** action: `Dialga (Sinjoh Ruins)`, `Palkia (Sinjoh Ruins)` and `Giratina (Sinjoh Ruins)`. The fourth, `Slugma (Primo's egg)`, is the [Primo egg hunt](06-primo-egg.md).

The circle, the cutscene and the summary were tested on HeartGold (English) before the hunt became a Static Encounter choice. The walk to (16, 14), the turn and the bot's own saves (at the start and on a shiny) are new and have not yet run on an emulator. SoulSilver is untested and may stop at the summary.

**On SoulSilver the save's values read the same as on HeartGold.** The start menu's, the save app's, the save counter's and the last good sector's values the bot reads during its save were read on SoulSilver through real saves (the save's presses replayed, and the game's own save after a catch), and are HeartGold's; the same save has run on SoulSilver after a wild catch, and this hunt's has not yet. The bot presses the Save touch before it reads any of them, so if a value still read differently, the save would stop partway with a "Waited for" message (see [If it stops early](#if-it-stops-early)), and closing the save screen is then yours to do by hand:

- a different start-menu value stops at "the start menu to open the save after the Save touch", with the save screen open;
- a different save-app value stops at "the save app to ask ...", with the question up and no A pressed;
- a different save counter or sector value stops after the second A, at "the save counter to rise ..." or "the write to end ...", and by then the game may already have written the save.

None of this has been tried; it is what the code does, until this hunt runs on SoulSilver.

Each kind of Arceus gives one of Dialga, Palkia or Giratina, so one save gets one shiny and the hunt ends there.

These three cannot be a step of a plan: the Mystri Stage cannot be walked to from the rest of the game, and the party must be one Arceus.

## What does your save need?

1. **An emulator that is already running with your save loaded.** This action does not start an emulator. Start one first with **Launch Bot + Continue**, as [the dashboard page](../03-dashboard.md) describes.
2. **On the Mystri Stage in the Sinjoh Ruins, after Cynthia has spoken, standing anywhere on the stage with every menu and message closed.** The bot walks to tile (16, 14) in front of the circles, faces up, and walks from there to the circle you pick. The exact tile you stand on does not matter as long as there is a path from it.
3. **The Arceus alone in your party.** The game itself refuses a second Pokémon, with "It seems that only a single ARCEUS can stand here...".
4. **The event Arceus (a fateful encounter), or an Arceus met at the Hall of Origin in Diamond, Pearl or Platinum.** That is what the bot checks at **Run**. A Hall of Origin Arceus that was traded passes that check, but the circle does not respond to it, and the hunt then stops with "The circle did not respond. This save has already received this Pokémon, or this Arceus has been used."
5. **That Arceus not already used for this Pokémon on this save.**

**The bot saves once when the hunt starts**, after its checks, on tile (16, 14) facing up, so every soft reset comes back to the same place. Your save file changes. It is the save you would make yourself; keep a copy first if you want the file as it was. So do not press **Run** in a game where the Pokémon was already taken from the circle and then put away without saving: the bot does not check for that, and its save would keep that game.

## Start the hunt

1. On the dashboard, find the card for the emulator you started.
2. Pick **Static Encounter**.
   You see two fields, **Milestone** and **Static Encounter**.
3. In **Milestone**, choose the milestone to file the Pokémon under. It lists the milestones at one of the four static places and the milestones with no location. Picking one made at a Sinjoh Ruins place, such as `Sinjoh Ruins - Dialga`, sets **Static Encounter** to its Pokémon for you.
4. In **Static Encounter**, pick the Pokémon: `Dialga (Sinjoh Ruins)`, `Palkia (Sinjoh Ruins)` or `Giratina (Sinjoh Ruins)`. The list comes from the game data that comes with the bot.
   The line under it reads `Anchor: map 522 (16, 14), facing up, from the game data. The bot walks there and saves before the first attempt.`
5. Press **Run**.
   The card shows the hunt as running.

To make a milestone for this hunt, use **New from game data** in the Milestone Editor and pick the place under **Static**, as [the dashboard page](../03-dashboard.md#from-the-games-data) describes. A milestone with no location works too.

How the action form works in general is on [the dashboard page](../03-dashboard.md).

## What do the settings mean?

| What it means | Field on the dashboard |
|---|---|
| The milestone the Pokémon are filed under. The hunt does not check the milestone's list: any shiny of the chosen Pokémon ends it. A milestone made at another place, static or wild, is refused. | Milestone |
| Which circle the bot walks onto, and so which Pokémon it hunts. | Static Encounter |

The tile in front of the circles comes from the game data that comes with the bot. Where the circles are and the macros are in a file that comes with the bot. They are not settings for you to change.

## What happens in each attempt?

Once per run, before the first attempt:

1. At **Run** the bot checks your save as listed above, and works out two walks: from where you stand to tile (16, 14), and from there, facing up, to the circle. Standing on (16, 14) already, only the second is worked out.
2. It walks to (16, 14), unless you are on it already, and checks the tile.
3. It turns to face up, if it is not facing up already.
4. It saves the game. Each press of the save is checked against the game's memory before the next. The game takes 8 to 17 seconds to write the save. The backend's window shows `[Static] saved at the anchor map 522 (16, 14), save <number>`.

Then each attempt:

1. The bot walks from (16, 14) onto the circle.
2. It answers Yes.
3. It waits through the cutscene. For about two minutes there is nothing to press; this is not a stall.
4. It answers No when asked whether to nickname the Pokémon.
5. It presses through the dialogue until you can walk again. On a first visit Cynthia speaks, then you are warped to the Ruins of Alph and the researcher speaks.
6. It opens the menu, then POKéMON, slot 2, and SUMMARY.
7. It reads the Pokémon and writes it to the encounter log.
8. If the Pokémon is shiny, the bot sends a shiny alert to [Discord](../05-discord.md), closes the summary, the party list and the menu, saves the game with the same checked presses as at the start, records it as caught, and finishes.
9. If not, it soft resets and continues the game, then checks your save as at **Run**, and that you are back on (16, 14) facing up.

An attempt takes about four minutes with its soft reset, most of it the cutscene and the dialogue after it.

## What does it log?

- Every Pokémon received goes into the encounter log with the game, the milestone, the Pokémon, the time and the game file.
- The shiny one is added to your caught Pokémon, once the game has been saved with it.
- Giratina is recorded in its Origin Forme (`giratina-origin`), as the game gives it.

The backend's window names the place, such as `Sinjoh Ruins - Dialga`, in its `[Static]` lines.

[Your data](../06-your-data.md) explains where these are kept.

## How does it stop?

- **It finishes** at the first shiny. It saves first.
- **You cancel it** from the dashboard, as [the dashboard page](../03-dashboard.md) describes. Once the shiny's save has begun, Cancel does not cut it short.
- **It waits for you** when the shiny's save does not go through, as below.
- **It stops with a sentence**, as listed below.

A stop is not a crash. The bot lets go of its buttons, writes `[Static] stopped: ` followed by the sentence in the backend's window, and the emulator goes idle with **Run** offered again (not **Resume**). Fix what the sentence says and press **Run** again: the bot walks to (16, 14) if it is not there, and saves again. Only an unexpected error shows as `[BotService] Event '<name>' crashed`; see [Where do the bot's messages appear?](../07-when-something-goes-wrong.md#where-do-the-bots-messages-appear). The refusals at **Run** show on the dashboard when you press **Run**.

### When the shiny's save fails

If a press of the shiny's save is not taken, the bot stops pressing and waits for you. The backend's window shows `[Static] parked: ` followed by a "Waited for" message from the list below, and the card offers **Resume**. The game is left as it is: nothing is reset, and the shiny is in your party but not yet in the save. It is not recorded as caught yet; the alert and the encounter log have already gone out. The bot also posts `<file>: the hunt stopped before the shiny was saved. <message> The shiny is in the party and still on the emulator; it is not recorded yet. The hunt is waiting: press Resume once the game stands in the field, or save by hand and then press Resume.` to [Discord](../05-discord.md), mentioning the shiny-alert role.

1. Look at the emulator. Close any menu or message so your character stands free in the field. Do not reset the game.
2. Press **Resume**.
   The bot does only the save again, from where your character stands. Then it records the shiny as caught and finishes.

If the save stops again, Resume parks again with the new message.

If you cancel instead of pressing **Resume**, save the game in the emulator by hand first: Cancel drops the waiting hunt, and the shiny is then never saved by the bot nor recorded as caught.

### When closing the shiny's summary stops

Before the save, the bot closes the summary, the party list and the menu with B, one at a time. If one of those does not close, the bot stops pressing and waits for you, as when the save fails. The backend's window shows `[Static] parked: ` followed by "Waited for the party list after B from the summary", "Waited for the start menu after B from the party list" or "Waited for the field free after B from the start menu", then "; the game state stayed" and what the game showed (with no `save counter` reading), and the card offers **Resume**. Nothing is reset, the shiny is in your party, the alert was already sent, and it is not recorded as caught. The same Discord message as for a failed save goes out.

**Do** close the menus in the emulator so your character stands free in the field, and press **Resume**. The bot does only the save, from where your character stands, then records the shiny as caught and finishes. Do not reset first.

## If it stops early

**You see** "Stand on the Mystri Stage in the Sinjoh Ruins.", "Close any menu or text first: the player must be free to walk on the stage.", "The party could not be read; try again once the game is in the field.", "The party must be one Arceus and nothing else." or "This Arceus is not the event Arceus or the Hall of Origin one."
**It means** at **Run**, your save is not ready as listed in [What does your save need?](#what-does-your-save-need). The bot checks the same things again after every soft reset; there, one of these sentences means the save the game loaded is not the one the hunt saved.
**Do** fix what the sentence says, or load the save the hunt made, and press **Run** again.

**You see** Run refused with "No path from here to the circle. Stand on the stage in front of the circles."
**It means** the bot could not find a way from where you stand to (16, 14), or from (16, 14) to the circle you picked.
**Do** stand on the stage in front of the circles and press **Run** again.

**You see** Run refused with "NAME is at PLACE, not CHOICE." with your milestone, its place and the Pokémon you picked, such as "Dialga hunt is at Sinjoh Ruins - Dialga, not Palkia (Sinjoh Ruins)."
**It means** the milestone was made at another place, static or wild, than the Pokémon picked in **Static Encounter**.
**Do** pick the Pokémon that matches the milestone, or a milestone made at that Pokémon's place, or one with no location.

**You see** Run refused with a message starting with the file path `./Configs/Events/StaticEncounter.json:` and naming `cutsceneStaleMs`.

**It means** the bot is reading an older copy of that file. The setting is gone; its 200 seconds are fixed in the bot now.

**Do** take the file that comes with this version, or delete the `cutsceneStaleMs` line from your copy.

**You see** Run refused with a message starting with the file path `./Configs/Events/StaticEncounter.json:`, "Static encounter config not found at ...", "Configs/Events/StaticEncounter.json has no encounter for species ...", or a message ending "is not a static encounter. Choose one of: ..." (with the choices in place of the dots).
**It means** the file that comes with the bot is broken or missing, or the value sent as **Static Encounter** is not one of the choices.
**Do** pick a Pokémon from the list. For the file, see [When something goes wrong](../07-when-something-goes-wrong.md).

**You see** "The walk to Sinjoh Ruins - Dialga's anchor ended on map ..., tile (..., ...), the walk ...; the anchor is map 522, tile (16, 14)." (with the place you picked, where your character ended and the walk's presses in place of the dots).
**It means** the walk to (16, 14) did not end there.
**Do** look at the emulator for anything in the way, then press **Run** again.

**You see** "The turn to face up moved the player to (..., ...).", "The turn to face up left the player on map ..., tile (..., ...), facing ...." or "The turn to face up was not taken after 3 presses: map ..., tile (..., ...), facing ...."
**It means** the bot pressed Up on (16, 14) to face the circles, and your character stepped off the tile, turned another way, or did not turn after three presses that the game showed it had dropped.
**Do** look at the emulator, close anything on screen, and press **Run** again.

**You see** "Waited for a free field to turn in; the game state stayed" and what the game showed.
**It means** the bot stood on (16, 14) but your character could not walk for 10 seconds, so it could not turn.
**Do** look at the emulator, close anything on screen, and press **Run** again.

**You see** "Waited for" followed by a step of the save, then "; the game state stayed" with what the game showed and `save counter`, `last good sector` and `save app` readings. The steps are "a free field to save from", "the start menu to open the save after the Save touch", "the save app to ask "Would you like to save the game?"", "the save app to take the first A", "the overwrite question or the save counter to rise", "the save counter to rise to ... after the second A", "the write to end (the last good sector to leave ...)", "the start menu to be idle after the write" and "the field free after B from the start menu".
**It means** one press of the save was not taken: the game showed the same thing for 10 seconds (120 seconds while it writes). A reading such as `NullPointer at hop 1`, or `save app function 0x...` with another number than the save app's, means the bot could not find that value in the game's memory; on SoulSilver see [the note at the top](#what-does-this-hunt-do).
**Do** look at the emulator, close the save menu by hand if it is still open, and press **Run** again. If it was the shiny's save, the bot waits for you instead: see [When the shiny's save fails](#when-the-shinys-save-fails).

**You see** "The circle did not respond. This save has already received this Pokémon, or this Arceus has been used."
**It means** the circle's script ended without asking Yes or No, or the walk finished on the circle with nothing starting. This happens when the save already has this Pokémon, when the Arceus has been used, and with a traded Hall of Origin Arceus.
**Do** use a save from before that Pokémon was received, with an Arceus that can still be used.

**You see** "The walk to Sinjoh Ruins - Dialga ended on map ..., tile (..., ...), facing ...; the circle is at (..., ...)." (with the place you picked, the map, the tiles and the direction in place of the dots).
**It means** the walk from (16, 14) did not end on the circle.
**Do** look at the emulator for anything in the way, then load the save and press **Run** again.

**You see** "At the nickname question the party holds ..., not 2." (with the party count in place of the dots).
**It means** after the cutscene your party does not hold the Arceus and the new Pokémon.
**Do** check your party in the emulator, then load the save and press **Run** again.

**You see** "Party slot 2 is species ..., not Sinjoh Ruins - Dialga's species ...." (with the species numbers and the place you picked in place of the dots).
**It means** the summary the bot opened is not of the Pokémon you picked.
**Do** check your party in the emulator, then load the save and press **Run** again.

**You see** "After the soft reset the player is at tile (..., ...) facing ..., not (16, 14) facing up, where the walk was made from."
**It means** after the soft reset your character was not where the hunt saved, so the save the game loaded is not the one the hunt made.
**Do** load the save the hunt made and press **Run** again.

**You see** "...: the intro did not start taking keys within 35 s; last seen ... Nothing was pressed." (with the game's file name and the values it last read in place of the dots).
**It means** after the soft reset the game's opening movie did not reach the point where it takes buttons within 35 seconds, so the bot did not continue the game. The emulator may be running far below full speed, or the game is not an English HeartGold or SoulSilver.
**Do** look at the emulator to see where the game is, then load the save the hunt made and press **Run** again.

**You see** "3 times in a row a script started after the field was free, instead of the start menu after X (...)." (with "the scripts after the hand-over" in place of the dots).
**It means** each time the bot tried to open the menu, the dialogue kept going instead.
**Do** look at the emulator to see what is still talking, then load the save and press **Run** again.

**You see** "Waited for" followed by a step, then "; the game state stayed" and what the game showed, with no `save counter` reading. The steps are "the overworld ready" (after each soft reset), "the circle script", "the circle menu to take the Yes", "the cutscene to reach the nickname question", "the nickname menu to take the No", "the scripts after the hand-over", "the start menu after X", "the party list after POKéMON", "slot 2's context menu", "slot 2's summary after SUMMARY", "the soft reset to leave the summary" (after the result of a Pokémon that is not shiny), and, on a shiny, the three of [When closing the shiny's summary stops](#when-closing-the-shinys-summary-stops).
**It means** that step did not happen: the game showed the same thing for too long. The cutscene may show nothing new for 200 seconds; the other steps for 10 to 20 seconds.
**Do** look at the emulator to see where it stopped, then load the save and press **Run** again.
The three steps of closing the shiny's summary are the exception: the bot waits for you with **Resume**, as [When closing the shiny's summary stops](#when-closing-the-shinys-summary-stops) says.

**You see** "[Static] the party count read failed: ..." (with where the read stopped in place of the dots).
**It means** the bot could not read the party count from the game's memory.
**Do** see [When something goes wrong](../07-when-something-goes-wrong.md).

For anything else, see [When something goes wrong](../07-when-something-goes-wrong.md).

Next: [Ruby and Sapphire wild encounters](08-rs-wild-encounter.md)
