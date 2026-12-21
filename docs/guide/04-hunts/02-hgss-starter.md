<!-- Derived from: ShinyBotHunter/Games/Hgss/MultiShinyHunterEvent.cs, ShinyBotHunter/Games/Hgss/ShinyStarterEvent.cs, ShinyBotHunter/BotControl/EventRegistry.cs ("Shiny Starter Hunt" HGSS mode, "HGSS Shiny Starter Hunt"), ShinyBotHunter/BotControl/BotService.cs (ExecuteNewBotOrSpecialEventUnderGate, StarterHuntMode, StartAsync, GetTopLevelOptions, GetAvailableActions, ResumeAsync), ShinyBotHunter/Games/Hgss/MultiShinyHunterEvent.cs (StartHgssStarterHuntAsync), ShinyBotHunter/Games/Hgss/HgssCreateSaveEvent.cs, ShinyBotHunter/Emulators/GameContext.cs (GameName, RomExtension), ShinyBotHunter/ApplicationSettings.cs (MaxEmulatorsFor), PokemonDashboard/src/renderer/src/components/admin/TopLevelActionForm.tsx (Game choice label, Start button), PokemonDashboard/src/renderer/src/components/admin/actionSchema.ts (Mode shown as Game), ShinyBotHunter/Phases/HGSS/Starters.json, ShinyBotHunter/Milestones/PhaseInfoService.cs (files under Phases loaded as fixed milestones), ShinyBotHunter/GameIdentity/GameFlavor.cs (HGSS is 0), docs/guide/06-your-data.md, ShinyBotHunter/Discord/ShinyAlertService.cs (NotifyTargetFoundAsync, NotifyStopAsync) -->
# HeartGold and SoulSilver starter hunt

Part of the [ShinyBotHunter guide](../README.md)

## What does this hunt do?

It starts new games of HeartGold and SoulSilver, goes to the choice of starter, and resets until a starter is shiny. It keeps going until it has a shiny of each of the three starters: Chikorita, Cyndaquil and Totodile.

It runs several emulators at once and opens and closes them itself.

## What do you need before you start?

1. **A HeartGold ROM and a SoulSilver ROM in your ROM folder.** The bot finds each one by what the file is, not by its name, so the file names do not matter. [Install](../01-install.md) explains the ROM folder.
2. **No save.** The bot makes its own copies of each ROM in the ROM folder and starts a new game in each copy. A copy is named after the ROM file with a number added: the first HeartGold copy is your HeartGold file's name followed by `1`, the second by `2`, and so on. These copies stay in your ROM folder.
3. **The number of emulators to run at once.** This is the maximum number of DS emulators, set in [Configure](../02-configure.md).
4. **Nothing else running on the dashboard.** This hunt has to be the only thing the bot is doing.

Nothing to make for the counts: a milestone named "1-1 Starters" ships with the bot (fixed, not editable). Pick it on the Dashboard Config tab to watch this hunt's counts.

## Start the hunt

1. Make sure no emulators are running on the dashboard.
2. In the dashboard's list of actions that start their own emulators, pick **Shiny Starter Hunt**.
   You see a **Game** choice.
3. Set **Game** to **HeartGold / SoulSilver**.
   No other fields appear. This hunt takes no settings.
4. Press **Start**.
   Emulator windows open one after another, about 5 seconds apart.

How the action form works in general is on [the dashboard page](../03-dashboard.md).

## What happens in each attempt?

1. In each window, the bot goes to the choice of starter.
2. It reads all three starters and writes all three to the encounter log.
3. If none of them is shiny, it soft resets and tries again.
4. If one is shiny, it moves to that one (left for Chikorita, right for Cyndaquil, and it stays on the middle one for Totodile), saves the game with it, and records it as caught. Then it closes that window and posts a shiny alert to Discord. If the pick or the save does not go through, or the emulator stops answering, the window stays open and the hunt waits for you to press **Resume**; see [If it stops early](#if-it-stops-early).

## The two stages

The hunt runs in two stages.

1. **HeartGold first.** The bot makes the HeartGold copies, one per window, and starts a new game in each. Then all the windows hunt until any one of them finds a shiny starter. When that happens, the other HeartGold windows are stopped.
2. **Then SoulSilver.** The bot makes SoulSilver copies and hunts in them until it has a shiny of all three starters, counting the one from HeartGold. When a SoulSilver window finds a shiny, that copy is done, and the window moves on to another copy that is not done yet, or to a new copy.

The first shiny always comes from HeartGold and the rest from SoulSilver. Every shiny is kept, including a second one of a starter already found. That one does not end the hunt, which ends only when all three starters are among the shinies.

## What does it log?

- Every attempt writes three encounters, one for each starter, under the milestone "1-1 Starters", with the name of the copy it was found in.
- Every shiny starter it picks and saves is added to your caught Pokémon. If the pick or the save of a shiny does not go through, or its emulator stops answering, the shiny is not saved and not in your caught Pokémon: its window stays open and waits for **Resume**, which saves it and then adds it. When the choice of starter does not come up as expected, that emulator stops and leaves its window open with whatever is on screen; save any shiny there by hand.
- When an emulator stops with an error, the bot's log names its copy and the error. In the HeartGold stage that window stops and the others hunt on. The hunt stops with the error only when a window was left open on the choice of starter, once the other windows have closed and any shiny waiting for Resume has been resumed, or when every HeartGold window has stopped with an error. In the SoulSilver stage that copy is not hunted again, its place stays empty until you start the hunt again, and the other windows hunt on.
- How far the hunt has got (which stage, which shinies it has, which copies are done) is kept in the database. If you start the hunt again after cancelling it, it carries on from there.

[Your data](../06-your-data.md) explains where these are kept.

This hunt posts to Discord's shiny-alert channel:

- a shiny alert for every shiny it saves, titled `✨ Shiny <name> found and saved on <copy>! ✨`, where `<copy>` is the copy's name: the ROM file's name followed by the copy's number;
- a message when an emulator stops and leaves its window open: `<copy> stopped and its window is left open:` followed by the reason. If a shiny is in that game, the message adds `A shiny <name> (PID <pid>) is in that game, not saved: take and save it by hand, then close the window.`, and a shiny alert titled `✨ Shiny <name> found on <copy>, not saved: its window is left open! ✨` follows;
- a shiny alert titled `✨ Shiny <name> found on <copy>, not saved: waiting for Resume! ✨` when a shiny's pick or save does not go through, then `<copy> stopped before the shiny <name> (PID <pid>) was saved:` followed by the reason and `Its window is left open and it is not recorded as caught. If it is not in your party, take it by hand; then stand in the field and press Resume.`;
- `<copy>: Resume did not save the shiny <name>:` followed by the reason and `It still waits for Resume.` when a Resume does not save it;
- `<copy>: the hunt was cancelled with the shiny <name> (PID <pid>) not saved. Its window is left open and it is not recorded as caught: take and save it by hand, then close the window.` when you cancel the hunt while a shiny waits for Resume; the message starts `<copy>: the hunt stopped` instead when the hunt stops with an error then.

## How does it stop?

- **It finishes** when it has a shiny Chikorita, Cyndaquil and Totodile.
- **You cancel it** from the dashboard, as [the dashboard page](../03-dashboard.md) describes. The hunt stops when every emulator window has closed. Its progress is kept.
- **A shiny waits for Resume** when its pick or save did not go through. The hunt's entry under **Active Emulators** then offers only **Resume**. In the HeartGold stage the other windows close and the hunt waits; in the SoulSilver stage the other windows keep hunting. The hunt does not end while a shiny waits, even once it has all three starters.

Once the hunt has finished, its saved progress says finished, so starting it again ends straight away.

To hunt the three starters again, delete the hunt's saved progress, then start it.

> **Warning:** the new run starts a new game in the existing copies 1, 2 and so on, and saves over them. Before you delete anything, copy the saves of the copies that hold your shinies somewhere safe.

1. Open `mongosh` as in [Your data](../06-your-data.md#look-at-caught-pokémon-milestones-and-hunt-progress), paste this and press Enter:

   ```
   db.PhaseStates.deleteOne({ Name: "1-1 Starters", Game: 0 })
   ```

   **Expected result:** `deletedCount: 1`.

2. Start the hunt as in [Start the hunt](#start-the-hunt).

## If it stops early

**You see** the hunt stop, and the bot's log shows "No ROM in the ROM folder identifies as Pokemon HeartGold. The starter hunt needs one."
**It means** the bot found no HeartGold ROM in your ROM folder.
**Do** put your HeartGold ROM in the ROM folder, as [Install](../01-install.md) describes, and start the hunt again.

**You see** the hunt stop, and the bot's log shows "No ROM in the ROM folder identifies as Pokemon SoulSilver. The starter hunt needs one."
**It means** the bot found no SoulSilver ROM in your ROM folder when the SoulSilver stage began.
**Do** put your SoulSilver ROM in the ROM folder, as [Install](../01-install.md) describes, and start the hunt again. It carries on with the SoulSilver stage.

**You see** a Discord message `<copy> stopped and its window is left open:` followed by the reason.
**It means** that emulator stopped with its game still on screen, perhaps with a starter on it.
**Do** look in that window. If the message names a shiny, take it and save the game by hand. Then close the window before you start the hunt again: a new window in its place would use its connection. The bot does not count a shiny you take by hand, so it still hunts that starter.

**You see** a Discord message `<copy> stopped before the shiny <name> (PID <pid>) was saved:` followed by the reason.
**It means** the shiny is in that game, but the game is not saved and the bot has not recorded it as caught.
**Do** look in that window. If the shiny is not in your party, take it by hand. Stand your character in the field, then click **Run** beside **Resume**, as [the dashboard page](../03-dashboard.md#resume-a-hunt-that-is-waiting) describes. The bot saves the game, records the shiny and closes the window. If the Resume does not save it, Discord says why: put it right and press **Resume** again.

**You see** a Discord message `<copy>: the hunt was cancelled with the shiny <name> (PID <pid>) not saved.` or `<copy>: the hunt stopped with the shiny <name> (PID <pid>) not saved.`
**It means** the hunt ended while that shiny still waited for Resume. It is not saved and not recorded as caught.
**Do** take the shiny and save the game by hand in that window, then close the window before you start the hunt again. The bot does not count it, so it still hunts that starter.

**You see** the hunt stop, and the bot's log shows "Every HeartGold emulator stopped with an error; the log names each."
**It means** every HeartGold window stopped with an error before any found a shiny, so none is left hunting.
**Do** read the error the log shows for each copy above that line, close any window still open, and start the hunt again.

**You see** the hunt stop, and the bot's log shows "Every SoulSilver emulator stopped with an error; the log names each."
**It means** every SoulSilver window stopped with an error, so none is left hunting.
**Do** read the error the log shows for each copy above that line, close any window still open, and start the hunt again.

**You see** Start refused with "Multi shiny hunting in HGSS can be the only active bot[s]."
**It means** something else is running on the dashboard.
**Do** cancel or close everything else first, then start the hunt again.

For anything else, see [When something goes wrong](../07-when-something-goes-wrong.md).

Next: [Ruby and Sapphire starter hunt](03-rs-starter.md)
