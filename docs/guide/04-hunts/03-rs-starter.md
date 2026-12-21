<!-- Derived from: ShinyBotHunter/BotEvents/StarterHunt/MultiStarterHuntEvent.cs, ShinyBotHunter/Games/Rs/RsStarterHuntSteps.cs (TakeStarterAsync), ShinyBotHunter/Games/Rs/RsStartMenuService.cs (OpenOnAsync), ShinyBotHunter/BotEvents/StarterHunt/StarterHuntEvent.cs, ShinyBotHunter/Configs/Events/RsStarterHunt.json, ShinyBotHunter/Games/StarterHuntConfig.cs, ShinyBotHunter/BotEvents/StarterHunt/StarterSaveFiles.cs, ShinyBotHunter/Games/StarterHuntEntry.cs, ShinyBotHunter/BotControl/EventRegistry.cs ("Shiny Starter Hunt"); read only: ShinyBotHunter/BotEvents/StarterHunt/MultiStarterHuntEvent.cs (StartShinyStarterHuntAsync), ShinyBotHunter/BotControl/BotService.cs (StartAsync, ResumeAsync), ShinyBotHunter/Emulators/GameContext.cs (GameName, SaveRamFile), ShinyBotHunter/BotEvents/StarterHunt/StarterHuntStateStore.cs (AllocateCopyIds, IsDone), ShinyBotHunter/GameIdentity/RomInfoService.cs (the Game list; TestedRevisions and its comment), ShinyBotHunter/Macro/Configs/RS/create_new_save.yaml (header), PokemonDashboard/src/renderer/src/components/admin/TopLevelActionForm.tsx, PokemonDashboard/src/renderer/src/components/admin/ActionParamFields.tsx, PokemonDashboard/src/renderer/src/components/admin/actionSchema.ts -->
# Ruby and Sapphire starter hunt

Part of the [ShinyBotHunter guide](../README.md)

## What does this hunt do?

It soft-resets Ruby or Sapphire until the starter you chose is shiny. The game only shows the starter once the first battle starts, so the bot picks the ball, plays into the battle and then reads the Pokémon. When it finds a shiny, it stops that emulator in the battle and hands it to you.

## What do the words on this page mean?

- **ROM copy**: each emulator plays its own copy of your ROM, so each copy has its own save. A copy is named after your ROM file plus a number: `<your ROM>1`, `<your ROM>2`, and so on. The bot makes the copies itself, in your ROM folder.
- **Wave**: the group of emulators hunting one starter at the same time. The first shiny ends the wave.
- **Save**: the bot makes each copy's save itself. It starts a new game and saves in front of Professor Birch's bag, and every reset goes back to that save. If a new save has the same trainer ID as another save, the bot wipes it and makes it again, at most 9 more times (10 tries in all), because two saves with one trainer ID find the same shinies.
- **Parked shiny**: an emulator left paused in the middle of the battle with a shiny, waiting for you.
- **Retired copy**: a copy whose save now holds a caught shiny. The bot never hunts on it again.
- **Resume**: the button that saves the oldest parked shiny.

## What do you need before you start?

- Your Ruby or Sapphire ROM in the ROM folder. The [Install](../01-install.md) and [Configure](../02-configure.md) pages set up the ROM folder and the BizHawk folder. You do not need a save: the bot makes one for each copy.
- A milestone for the game, made on the dashboard. See [The dashboard](../03-dashboard.md).
- Nothing else running on the dashboard. This hunt starts and closes its own emulators, so it has to be the only thing running.

The bot is tested on revision 2 (version 1.2) of Ruby and Sapphire, and its recorded button presses go with that revision; another revision needs its own recordings. The Game list shows every ROM whatever its revision, so pick a revision 2 ROM.

## Which game do you pick?

A starter box's Game list shows the Ruby and Sapphire ROMs in your ROM folder, because the action's Game is Ruby / Sapphire. Once the bot has made copies, they appear in the list too, the next time the bot scans the ROM folder (when it starts, or when the ROM list is refreshed). So do the Wishmaker Jirachi hunt's `-WISHMKR` files, if you have run that hunt.

Always pick your own ROM. Do not pick a copy (your ROM's name with a number the bot added) or a `-WISHMKR` file: those are the bot's working files, and the bot would make copies of them.

## How do you start the hunt?

1. On the dashboard, find **Shiny Starter Hunt** in the list of actions.
2. Set **Game** to **Ruby / Sapphire**.
   You see the **Milestone** and **Emulators** fields, and below them a box named **Starter 1**.
3. In **Emulators**, type how many emulators hunt each starter at once: from 1 up to the GBA limit in your settings. Left empty, it is 1.
4. In **Starter 1**, set **Game** to your ROM.
5. In **Starter**, pick `Treecko`, `Torchic` or `Mudkip`.
   The list holds only these three.
6. Optional: in **RecordingName**, type the name the encounters are filed under. Left empty, they are filed under the ROM's name.
7. Optional: tick **RequireFemale** if only a female shiny will do.
8. Optional: press **+ Starter** to add another starter to the queue, and fill in its box the same way. The bot hunts them in order.
9. Set **Milestone**, above the boxes, to your milestone.
   The list is empty until a game is picked in a starter box.
10. Press **Start**.
   The hunt appears on the dashboard as running, and the emulators open one at a time.

## What does the bot do on each emulator?

1. It waits for the emulator before it to answer before it opens the next one.
2. If the copy has no save yet, it makes one, as described above.
3. It continues the game and checks that the field is up with your character at Professor Birch's bag. Then it takes the ball and checks that the battle started, and holds B until the starter is out and the battle menu is up.
   If a check fails, the bot reads how many Pokémon are in the party. Only when it reads 0 (no ball taken yet, so nothing can be lost) does it soft-reset and start step 3 again, at most 3 times. After the continue, any other count, or a count it cannot read, stops that emulator. After the ball, any other count, or none, goes on to the battle and the read as usual, because the starter may already be a shiny.
4. It reads the starter and records it as an encounter.
5. Not shiny: it soft-resets and goes back to step 3.
6. Shiny, but **RequireFemale** is ticked and it is not female: it resets past it. The encounter is already recorded. If the shiny passes the legality check, the `!!!` line also goes to [Discord](../05-discord.md), with the role mention.
7. Shiny, but it fails the legality check (a Pokémon no real game could produce): it resets past it. The encounter is recorded, but not counted as a shiny.
8. Otherwise it parks: the emulator stays paused in the battle, waiting for you. A shiny alert goes to [Discord](../05-discord.md), naming the starter and the copy.

## What happens when a shiny is found?

- The other emulators in that wave close.
- The dashboard shows the hunt as Waiting, with a **Resume** button.
- The next starter in the queue gets a new wave, on new copies.
- A parked emulator keeps its place, so later waves get smaller. When every place is held by a parked shiny or a window left open (see below), the hunt waits until you press Resume. If only windows left open hold them, stop the hunt.

## How do you save a parked shiny?

1. Click into the paused emulator and play the battle out by hand, until your character can walk.
2. On the dashboard, press **Resume** once.
   The bot waits for your character to be free to walk, then saves through the start menu, records the catch, retires the copy and closes that emulator. If you press **Resume** before the battle is over, the bot presses nothing and the shiny stays parked; see `Waited for a free field to save from` below.

Each press of Resume handles one shiny, oldest first. Press it again for the next one.

The shiny now lives in that copy's save: the file named after the copy, ending in `.SaveRAM`, in the `GBA\SaveRAM` folder inside your BizHawk folder.

## What does it record?

- Every starter it reads is an encounter, filed under the milestone and the recording name.
- A shiny that fails the legality check is stored with `IsShiny` false, so it is not counted as a shiny.
- A shiny you saved with Resume is also a caught Pokémon.
- The starter is marked as done for that milestone. If you start the hunt again with the same milestone, the bot skips that starter.

See [Your data](../06-your-data.md) for where these are stored.

## How do you stop the hunt?

- Press **Resume** for every parked shiny first. The bot forgets a shiny that is still parked when the hunt or the bot stops, and the next start reports it as discarded.
- Then cancel the hunt on the dashboard. Every emulator still hunting closes.
- Never delete or reuse a retired copy's save: it holds your shiny.

## What if Start is refused?

| You see | It means | Do |
|---|---|---|
| "The shiny starter hunt manages its own emulators, so it has to be the only thing running." | Something else is running on the dashboard. | Stop it, then press Start again. |
| "A milestone must be chosen for the shiny starter hunt." | No milestone is set. | Pick a Milestone. |
| "At least one starter entry (game + starter) is required for the shiny starter hunt." | No starter box is filled in. | Fill in Game and Starter in Starter 1. |
| "Every starter entry must pick a game." or "Every starter entry must pick a starter." | One of the starter boxes is half filled in. | Fill it in, or press Remove on it. |
| "No ROM named '...' was found." | The ROM you picked is no longer in the ROM folder. | Put it back, or pick another ROM. |
| "Shiny Starter Hunt needs HasSoftResetStarterHunt, which HGSS does not have." or "Shiny Starter Hunt needs HasSoftResetStarterHunt; '...' is ..., which has no game profile." | The ROM you picked is HeartGold or SoulSilver, or a game the bot has no hunt for. | Pick a Ruby or Sapphire ROM. |
| "One hunt takes its starters from one game: Ruby and Sapphire, Diamond and Pearl, or Platinum." | The starter boxes pick ROMs of more than one of those games. | Pick Ruby or Sapphire ROMs in every box. |
| "Emulators must be between 1 and ... for GBA." | The Emulators number is too high or too low. | Type a number in that range. |
| "Ruby has Treecko, Torchic and Mudkip." or "Sapphire has Treecko, Torchic and Mudkip." | The Starter picked is not a Ruby or Sapphire starter. | Pick Treecko, Torchic or Mudkip. |
| "Milestone per starter, trainer name, gender and rival name are for Diamond, Pearl and Platinum." | A Ruby or Sapphire starter box was sent a Diamond, Pearl or Platinum field. | Leave those fields empty in Ruby / Sapphire mode. |

## What if it stops during the hunt?

See also [When something goes wrong](../07-when-something-goes-wrong.md).

The log shows the first seven messages in the `Exception` field of the "An emulator stopped with an error: " line, after the exception type and before the stack trace. For those seven, only that one emulator stops; the rest of the wave carries on.

Three of them, "...: sent ContinueGameWithRandom...", "...: sent SelectStarter..." and "Could not read the starter...", come once the bot has begun taking the starter, so a Pokémon may be on screen. So does "...: sent SoftReset..." when that reset follows a continue that did not reach the bag or a battle that did not start; after a starter that was not wanted it closes the emulator. For those the bot leaves that window open instead of closing it. The log shows the message after `--->` in the `Exception` field of the "An emulator stopped with its window left open: " line, and Discord gets "... stopped and its window is left open: the starter on screen may be a shiny. ...". That copy and its place stay out of the hunt until it ends; the other emulators keep hunting.

If the hunt itself stops with an error while shinies are parked, the log says "The queue stopped with an error; ... parked shiny battle(s) stay for Resume." The parked shinies stay: press **Resume** for each one, and the hunt then stops with that error.

| You see | It means | Do |
|---|---|---|
| "Emulator for ... was not responding ... after launch, so no macro was sent" | An emulator did not start in time. The bot closed it. | If it keeps happening, hunt with fewer Emulators. |
| "...: launched, but the intro did not start taking keys within 35 s; last seen callback2 ..., fade ..., intro counter .... Nothing was pressed." | A new emulator answered, but its game did not reach the intro, the screen the recorded presses start on, within 35 seconds. The bot closed that emulator without pressing anything. | If it keeps happening, hunt with fewer Emulators, and report it with the message. |
| "...: sent SoftReset; the intro did not start taking keys within 35 s, so the reset was not taken; last seen callback2 ..., fade ..., intro counter .... Nothing else was pressed." | The bot sent the soft reset, but the game did not come back to the intro within 35 seconds. After a starter that was not wanted (already recorded), the bot closed that emulator without pressing anything else. After a continue that did not reach the bag, or a battle that did not start, it left that emulator's window open. | Nothing, or close the window left open: the other emulators keep hunting. If it keeps happening, report it with the message. |
| "...: sent ContinueGameWithRandom after ... soft resets; the field at the bag did not come within 10 s unchanged; last seen callback2 ..., lock ..., map ... at (..., ...), party count .... ... The check knows Sapphire (AXPE) and Ruby (AXVE); this ROM's game code is ...." | After the continue, the field did not come up at the bag. Either the party was not empty, or its count could not be read (`Nothing was reset.`), or it was empty after 3 soft resets already (`No starter was taken.`). The check knows only Sapphire (AXPE) and Ruby (AXVE): on a ROM with another game code it never passes, so every start ends here after 3 resets. The bot left that emulator's window open. | Check the game code in the message, then close that window. If it is AXPE or AXVE and this keeps happening, report it with the message. |
| "...: sent SelectStarter... after 3 soft resets; the battle did not come within 10 s unchanged; last seen ..., party count 0. No starter was taken. ..." | After taking the ball, the battle did not start, and the party was still empty, for the fourth time in a row. No starter existed, so nothing was lost, but the bot left that emulator's window open. | Close that window: the other emulators keep hunting. If it keeps happening, report it with the message. |
| "Could not read the starter on ... Refusing to reset, because the pokemon on screen may be a shiny and resetting would lose it." | The bot could not read the starter, so it left that emulator's window open without resetting it. | Look at that window: if the starter is a shiny, play the battle and save by hand. Then close the window. The other emulators keep hunting. |
| "...: the new save did not reach ...: no block with 14 valid sections above counter 0 within 40 s; last seen ..." | The bot made a new save for a copy, but no complete save reached the copy's save file within 40 seconds. The end of the message shows the save counters the bot last read, or why the file could not be read. | Nothing: that emulator is closed and its save is not marked as made, so the next start makes it again. If it keeps happening, report it with the message. |
| "No save appeared at ... after saving. The shiny is still on the paused emulator; save manually before closing anything." | Resume did not produce a save. | Save the game by hand in that emulator before you close anything. |
| "...: No save file at ..., so nothing was pressed. The game is still on the emulator unsaved; save it by hand before closing anything." | Resume found no save file for that emulator before pressing anything. | Save the game by hand in that emulator before you close anything. |
| "...: Could not read ..., so nothing was pressed: .... The game is still on the emulator unsaved; save it by hand before closing anything." | Resume could not read that emulator's save file (another program held it open, or it had gone), so the bot pressed nothing. The shiny stays parked. | Close what holds the file, then press **Resume** again, or save the game by hand in that emulator before you close anything. |
| "...: No complete save in ..., so nothing was pressed. The game is still on the emulator unsaved; save it by hand before closing anything." | That emulator's save file holds no save the bot can read, so it pressed nothing. The shiny stays parked. | Save the game by hand in that emulator before you close anything. |
| "...: Waited for a free field to save from; the game state stayed .... The game is still on the emulator unsaved; save it by hand before closing anything." | You pressed Resume while the battle, a message or a menu was still on screen, so the bot pressed nothing. The shiny stays parked. | Play the battle out until your character can walk, then press **Resume** again. |
| "...: SaveGame ran but no block with 14 valid sections above counter ... reached ... within 40 s; last seen .... The game is still on the emulator unsaved; save it by hand before closing anything." | During Resume the bot pressed SAVE, but no newer complete save reached the save file within 40 seconds. The shiny stays parked. | Save the game by hand in that emulator before you close anything. |
| "...: Waited for the start menu taking keys after START; the game state stayed .... The game is still on the emulator unsaved; save it by hand before closing anything.", or the same with "Waited for start cursor ... after Down on the start menu ..." (or Up), or "Start menu has no entry with action id ..." | During Resume the start menu did not open, its cursor did not reach SAVE, or the menu had no SAVE, so the bot did not press A. | Save the game by hand in that emulator before you close anything. |

## Which settings can you change?

The hunt's settings are in `ShinyBotHunter/Configs/Events/RsStarterHunt.json`. Open it in a text editor; the bot reads it when the hunt starts.

| Setting | What it does | Value as shipped |
|---|---|---|
| `ConcurrentLaunches` | How many emulators may be starting at the same time. Raise it to open a wave faster; starting many at once can slow the PC down so badly that emulators fail to open. | 1 |
| `LogLegalityForEveryEncounter` | Whether the legality check is logged for every starter, not only for shinies. Shinies are always checked. | true |
| `SaveTrainerIdRetries` | How many saves the bot makes in all for a copy whose new save's trainer ID belongs to another save. With 10, a save is remade at most 9 times; the last one is kept even if it still clashes. | 10 |

The other settings in the file name the recorded button presses and the timings for diagnosing problems. Leave them as they are.

Next: [Togepi egg hunt](04-togepi-egg.md)
