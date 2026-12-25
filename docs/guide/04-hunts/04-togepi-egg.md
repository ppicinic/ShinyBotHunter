<!-- Derived from: ShinyBotHunter/Games/Hgss/HgssTogepiEggEvent.cs, ShinyBotHunter/Games/Hgss/HgssEggHatch.cs, ShinyBotHunter/Configs/Events/TogepiEgg.json, ShinyBotHunter/Games/Hgss/EggHuntConfig.cs, ShinyBotHunter/BotControl/EventRegistry.cs ("HGSS Togepi Egg"), ShinyBotHunter/BotControl/BotService.cs (StartAsync), ShinyBotHunter/Games/Hgss/HgssTogepiEggEvent.cs (StartTogepiEggAsync), ShinyBotHunter/Games/Hgss/HgssPrimoEggEvent.cs (EnsurePartyHasRoomForEggAsync), PokemonDashboard/src/renderer/src/components/admin/actionSchema.ts (Milestone label), PokemonDashboard/src/renderer/src/components/admin/EmulatorCard.tsx (Run button), ShinyBotHunter/Data/HGSS/mapreverselookup.json (key 157), ShinyBotHunter/BotControl/BotEventRunner.cs (the crashed message, the Resume line), ShinyBotHunter/Games/Hgss/HgssStaticStart.cs (RunAsync, TurnAsync, SaveAsync, WaitForIntroAsync), ShinyBotHunter/Games/Hgss/HgssSession.cs (SoftResetAsync, ContinueAsync), ShinyBotHunter/Games/Hgss/HgssPrimoEggEvent.cs (SaveShinyAsync, NavigateAsync, WrongPlaceAsync), ShinyBotHunter/Games/Hgss/HgssStaticEncounterEvent.cs (TellParkedAsync), ShinyBotHunter/Games/Hgss/HgssTogepiEggEvent.cs (ExecuteWithResultAsync, EnsureStartPositionAsync, ReceiveEggAsync, SoftResetAsync), docs/research/press-readings.md (the Togepi egg's receive macro), docs/guide/07-when-something-goes-wrong.md, the owner's answers of 2026-10-27 -->
# Togepi egg hunt

Part of the [ShinyBotHunter guide](../README.md)

## What does this hunt do?

It takes the Togepi egg, walks until the egg hatches, and checks whether the Togepi is shiny. If it is not, it soft resets to before the egg was handed over and tries again. It stops when a shiny Togepi hatches.

The reset point is before the hand-over because what is in an egg is fixed the moment you receive it.

It works in HeartGold and SoulSilver.

## What does your save need?

1. **An emulator that is already running with your save loaded.** This action does not start an emulator. Start one first with **Launch Bot + Continue**, as [the dashboard page](../03-dashboard.md) describes.
2. **Saved before receiving the egg, in the area where it is given.** The bot walks to the exact tile it starts every attempt from, turns to face the right way, and saves there once, so that every soft reset comes back to that spot. Each press of that save is checked before the next one. If you are already standing there facing the right way, it does not save. If the save is in a different area, the bot stops at once (see [If it stops early](#if-it-stops-early)).
3. **A free party slot.** With six Pokémon in your party, the egg cannot be handed over, so the bot refuses to start.

The egg is handed over in the Pokémon Mart in Violet City, after you have the first gym badge. Your save should be in Violet City with that badge, before the egg has been received.

The walk is outside in Violet City: the bot paces back and forth on the street outside the Mart, so nothing should block that line.

## Start the hunt

1. On the dashboard, find the card for the emulator you started.
2. Pick **HGSS Togepi Egg**.
   You see one field, **Milestone**.
3. Choose the milestone to file the hatched Pokémon under.
4. Press **Run**.
   The card shows the hunt as running. If you are not on the starting tile, the bot walks there and saves first.

How the action form works in general is on [the dashboard page](../03-dashboard.md).

## What do the settings mean?

| What it means | Field on the dashboard |
|---|---|
| The milestone the hatched Pokémon are filed under. The hunt does not check the milestone's list: any shiny Togepi ends it. | Milestone |

The start tile, the walking path and the 60-second wait for the egg are in a file that comes with the bot. They are not settings for you to change.

## What happens in each attempt?

1. The bot takes the egg. Once its input ends, it waits up to 60 seconds for your character to be free to walk with a new egg in your party, one that was not there before.
2. It walks back and forth on the street until the game itself starts the hatch. Every 30 seconds it writes the egg step count to the backend's window.
3. It presses A at "Oh?", answers No when asked whether to nickname the Pokémon, and waits until you can walk again.
4. It reads the hatched Pokémon and writes it to the encounter log.
5. If the Pokémon is shiny, the bot sends a shiny alert to [Discord](../05-discord.md) and saves the game with the same checked save as at the start. Only once the save has gone through does it record the Pokémon as caught and finish. If the save does not go through, it waits for you; see [When the shiny's save fails](#when-the-shinys-save-fails).
6. If not, it soft resets, waits for the game's opening movie to take buttons, and continues the game. The waits while continuing are slightly random, so each attempt plays out differently. It then checks that your character is back on the start tile, facing the right way.

## What does it log?

- Every hatched Pokémon goes into the encounter log with the game, the milestone, the Pokémon, the time and the game file.
- The shiny one is added to your caught Pokémon.

[Your data](../06-your-data.md) explains where these are kept.

## How does it stop?

- **It finishes** when a shiny Togepi hatches. It saves first.
- **You cancel it** from the dashboard, as [the dashboard page](../03-dashboard.md) describes. Once the shiny's save has begun, Cancel does not cut it short.
- **It waits for you** when the shiny's save does not go through, as below.
- **It gives up with a message**, as listed below.

These messages show in the backend's window, as `[BotService] Event '<name>' crashed`, with the message in that line's `Exception` field; on the dashboard the emulator just goes idle. See [Where do the bot's messages appear?](../07-when-something-goes-wrong.md#where-do-the-bots-messages-appear). The full-party refusal is the exception: it shows on the dashboard when you press **Run**.

### When the shiny's save fails

If a press of the shiny's save is not taken, the bot stops pressing and waits for you. The backend's window shows `[PrimoEgg] parked: ` (the egg hunts share this save) followed by a "Waited for" message from the list below, and the card offers **Resume**. Nothing is reset: the shiny is in your party but not yet in the save, and it is not recorded as caught yet. The alert and the encounter log have already gone out. The bot also posts `<file>: the hunt stopped before the shiny was saved. <message> The shiny is in the party and still on the emulator; it is not recorded yet. The hunt is waiting: press Resume once the game stands in the field, or save by hand and then press Resume.` to [Discord](../05-discord.md).

1. Look at the emulator. Close any menu or message so your character stands free in the field. Do not reset the game.
2. Press **Resume**.
   The bot does only the save again, from where your character stands. Then it records the shiny as caught and finishes.

If the save stops again, Resume waits again with the new message. If you cancel instead of pressing **Resume**, save the game in the emulator by hand first: the shiny is then never saved by the bot nor recorded as caught.

## If it stops early

**You see** Run refused with "Party is full (6/6). The egg needs a free party slot or the NPC will not hand it over. Deposit or release a pokemon before starting this hunt."
**It means** your party has no room for the egg.
**Do** put one Pokémon in the PC, save, and start the hunt again.

**You see** "Bot is on map ... but the hunt starts on map 157. Load a save in the right area before starting this hunt." (with the map the bot is on in place of the dots).
**It means** your save is not in the area where the egg is given.
**Do** load a save made in that area, before receiving the egg, and start the hunt again.

**You see** "Waited for the overworld ready; the game state stayed" and what the game showed.
**It means** your character could not walk for 10 seconds: when you pressed **Run**, before taking the egg, or after a soft reset.
**Do** close any menu or message, then start the hunt again.

**You see** "The walk to Togepi egg's anchor ended on map ..., tile (..., ...), the navigator in ...; the anchor is map 157, tile (6, 9)." (with where your character ended and the navigator's state in place of the dots).
**It means** the walk to the starting tile did not end there: no way was found, or a step of the walk stalled.
**Do** walk closer to where the egg is given, and start the hunt again.

**You see** "The turn to face up moved the player to (..., ...).", "The turn to face up left the player on map ..., tile (..., ...), facing ...." or "The turn to face up was not taken after 3 presses: map ..., tile (..., ...), facing ...."
**It means** the bot pressed Up on the starting tile to face the right way, and your character stepped off the tile, turned another way, or did not turn after three presses that the game showed it had dropped.
**Do** look at the emulator, close anything on screen, and start the hunt again.

**You see** "Waited for a free field to turn in; the game state stayed" and what the game showed.
**It means** the bot stood on the starting tile but your character could not walk for 10 seconds, so it could not turn.
**Do** look at the emulator, close anything on screen, and start the hunt again.

**You see** "Waited for" followed by a step of the save, then "; the game state stayed" with what the game showed and `save counter`, `last good sector` and `save app` readings. The steps are "a free field to save from", "the start menu to open the save after the Save touch", "the save app to ask "Would you like to save the game?"", "the save app to take the first A", "the overwrite question or the save counter to rise", "the save counter to rise to ... after the second A", "the write to end (the last good sector to leave ...)", "the start menu to be idle after the write" and "the field free after B from the start menu".
**It means** one press of the save was not taken: the game showed the same thing for 10 seconds (120 seconds while it writes). A reading such as `NullPointer at hop 1` means the bot could not find that value in the game's memory.
**Do** look at the emulator, close the save menu by hand if it is still open, and start the hunt again. If it was the shiny's save, the bot waits for you instead: see [When the shiny's save fails](#when-the-shinys-save-fails).

**You see** "No new species 175 egg with a free field 60000ms after the 'ReceiveTogepiEgg' macro ended: the screen stayed ..., and the party held ... before the macro and ... after it. The macro is most likely out of step with the save file." (with what the game showed, your party count and the species in your party in place of the dots).
**It means** the bot did not get a new egg, with your character free to walk, within 60 seconds of its input ending. The save is out of step with what the bot expects, or it was not made before the hand-over. Nothing is reset, and the emulator stays as it is.
**Do** look at the emulator, then load a save made before receiving the egg, in the area where it is given, and start again.

**You see** "Waited for script 2021 while pacing; the day care step counter stayed ... for 30 s" (with the step count in place of the dots).
**It means** the step count did not change for 30 seconds, so the bot was not taking steps. Something is in the way on its walking path.
**Do** look at the path in the emulator for anything in the way, then start again.

**You see** "Waited for" followed by a hatch step, such as "the hatch app (overlay 95) to close", and what the bot saw (overlay and cursor).
**It means** a step of the hatch waited 30 seconds with nothing changing on screen, or a button press did not take after three tries.
**Do** look at the emulator to see where the hatch stopped, then see [When something goes wrong](../07-when-something-goes-wrong.md).

**You see** "No party slot holds pid ... after the hatch script ended" or "Party slot ... (pid ...) is still an egg after the hatch script ended".
**It means** the hatch finished but the bot could not find the hatched Pokémon in your party by the egg's PID, or the egg had not hatched.
**Do** check your party in the emulator, then see [When something goes wrong](../07-when-something-goes-wrong.md).

**You see** "After the soft reset the player is on map ..., tile (..., ...), facing ..., not on the Togepi egg's start, map 157, tile (6, 9), facing up."
**It means** after the soft reset your character was not back on the starting tile, so the save the game loaded is not the one the hunt made.
**Do** look at where your character is, then start the hunt again: the bot walks to the starting tile and saves again.

**You see** "...: the intro did not start taking keys within 35 s; last seen ... Nothing was pressed." (with the game's file name and the values it last read in place of the dots).
**It means** after the soft reset the game's opening movie did not reach the point where it takes buttons within 35 seconds, so the bot did not continue the game. If your character is still in the field, the reset was not taken. Otherwise the emulator may be running far below full speed.
**Do** look at the emulator to see where the game is, load the last save, and start the hunt again.

**You see** "[EggHatch] the day care step counter read failed", followed by where the read stopped.
**It means** the bot could not read a value it needs from the game's memory.
**Do** see [When something goes wrong](../07-when-something-goes-wrong.md).

For anything else, see [When something goes wrong](../07-when-something-goes-wrong.md).

Next: [Wishmaker Jirachi hunt](05-wishmaker-jirachi.md)
