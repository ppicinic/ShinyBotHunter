<!-- Derived from: ShinyBotHunter/BotEvents/StarterHunt/MultiStarterHuntEvent.cs, ShinyBotHunter/BotEvents/StarterHunt/StarterHuntEvent.cs, ShinyBotHunter/BotEvents/StarterHunt/StarterSaveFiles.cs, ShinyBotHunter/Emulators/GameContext.cs (SaveRamDirectory, SaveRamFile), ShinyBotHunter/Games/StarterHuntEntry.cs, ShinyBotHunter/Games/StarterHuntConfig.cs, ShinyBotHunter/Configs/Events/DpStarterHunt.json, ShinyBotHunter/Configs/Events/PtStarterHunt.json, ShinyBotHunter/Games/Dppt/DpptStarterHuntSteps.cs, ShinyBotHunter/Games/Dppt/DpptNewGame.cs, ShinyBotHunter/Games/Dppt/DpptProfile.cs, ShinyBotHunter/BotControl/EventRegistry.cs ("Shiny Starter Hunt"); read only: ShinyBotHunter/BotEvents/StarterHunt/MultiStarterHuntEvent.cs (StartShinyStarterHuntAsync), ShinyBotHunter/BotControl/BotService.cs (StarterHuntMode, StartAsync, ResumeAsync), ShinyBotHunter/Controllers/BotController.cs (StartAction), ShinyBotHunter/Games/Dppt/DpptSaveFile.cs (Difference), ShinyBotHunter/BotEvents/StarterHunt/StarterHuntStateStore.cs (AllocateCopyIds, IsDone), ShinyBotHunter/GameIdentity/RomInfoService.cs (TestedRevisions), ShinyBotHunter/Data/DP/static-encounters.json, ShinyBotHunter/Data/Pt/static-encounters.json, ShinyBotHunter/Phases/DP/*.json, ShinyBotHunter/Phases/Pt/*.json, PokemonDashboard/src/renderer/src/components/admin/TopLevelActionForm.tsx (MODE_OPTIONS, boxFilled, boxGames, boxSchema), PokemonDashboard/src/renderer/src/components/admin/ActionParamFields.tsx, PokemonDashboard/src/renderer/src/components/admin/actionSchema.ts, docs/research/dppt-starter.md ("The save after a shiny", "Gates in place of the settles (#807)", "Making the save: title, fast text, walk, first save (T7c)") -->
# Diamond, Pearl and Platinum starter hunt

Part of the [ShinyBotHunter guide](../README.md)

## What does this hunt do?

It soft-resets Diamond, Pearl or Platinum until the starter you chose is shiny. It works like the [Ruby and Sapphire starter hunt](03-rs-starter.md): the bot takes the starter, lets the first battle open and reads the starter once it is out. When it finds a shiny, it leaves that emulator in the battle and hands it to you.

The bot also makes each copy's save itself, with the trainer name, gender and rival name you give it.

## What do the words on this page mean?

- **ROM copy**: each emulator plays its own copy of your ROM, so each copy has its own save. A copy is named after your ROM file plus a number: `<your ROM>1`, `<your ROM>2`, and so on. The bot makes the copies itself, in your ROM folder.
- **Wave**: the group of emulators hunting one starter at the same time. The first shiny ends the wave.
- **Save**: the bot makes each copy's save itself. It starts a new game and saves in front of the briefcase: at Lake Verity on Diamond and Pearl, on Route 201 on Platinum. Every reset goes back to that save.
- **Parked shiny**: an emulator left in the battle with a shiny, with nothing pressed, waiting for you.
- **Retired copy**: a copy whose save now holds a caught shiny. The bot never hunts on it again.
- **Resume**: the button that saves the oldest parked shiny.

## What do you need before you start?

- Your Diamond, Pearl or Platinum ROM in the ROM folder. The [Install](../01-install.md) and [Configure](../02-configure.md) pages set up the ROM folder and the BizHawk folder.
- The right revision. The bot runs Diamond and Pearl only at revision 5, and Platinum only at revision 1. The Game list shows a ROM whatever its revision; with another revision, every emulator of the wave stops before it opens (see [What if it stops during the hunt?](#what-if-it-stops-during-the-hunt)).
- No save of your own. The bot makes one for each copy.
- A milestone for each starter. The bot comes with six, one per starter: `Lake Verity - Turtwig`, `Lake Verity - Chimchar` and `Lake Verity - Piplup` for Diamond and Pearl, and `Route 201 - Turtwig`, `Route 201 - Chimchar` and `Route 201 - Piplup` for Platinum. You can also use a milestone you made with no location. See [The dashboard](../03-dashboard.md).
- Nothing else running on the dashboard. This hunt starts and closes its own emulators, so it has to be the only thing running.

## Which game do you pick?

A starter box's Game list shows only the ROMs of the game set you picked in the action's **Game**: Diamond and Pearl ROMs for **Diamond / Pearl**, Platinum ROMs for **Platinum**. One hunt can mix Diamond and Pearl ROMs.

Once the bot has made copies, they appear in the list too, the next time the bot scans the ROM folder (when it starts, or when the ROM list is refreshed). Always pick your own ROM. Do not pick a copy (your ROM's name with a number the bot added): copies are the bot's working files, and the bot would make copies of them.

## How do you start the hunt?

1. On the dashboard, find **Shiny Starter Hunt** in the list of actions.
2. Set **Game** to **Diamond / Pearl** or **Platinum**.
   You see the **Emulators** field, and below it a box named **Starter 1**. There is no Milestone field for the whole hunt: each box has its own.
3. In **Emulators**, type how many emulators hunt each starter at once: from 1 up to the DS limit in your settings (`MaxEmulators:DS`). Left empty, it is 1.
4. In **Starter 1**, set **Game** to your ROM.
5. In **Starter**, pick `Turtwig`, `Chimchar` or `Piplup`.
   The list shows only the starters of the game you picked.
6. Optional: in **RecordingName**, type the name the encounters are filed under. Left empty, they are filed under the ROM's name.
7. Optional: tick **RequireFemale** if only a female shiny will do.
8. Set **Milestone** to the milestone for this starter, such as `Route 201 - Piplup`.
   The list reads "Pick a game first" until the box has a Game, then lists that game's milestones.
9. In **TrainerName**, type your character's name.
10. Optional: set **TrainerGender** to `Boy` or `Girl`. Left empty, it is `Boy`.
11. In **RivalName**, type the rival's name.
12. Optional: press **+ Starter** to add another starter to the queue, and fill in its box the same way. The bot hunts them in order.
13. Press **Start**.
   Start stays greyed out until every box has its Game, Starter, Milestone, TrainerName and RivalName. The hunt appears on the dashboard as running, and the emulators open one at a time.

## What do the three new fields do?

- **TrainerName** and **RivalName** are what the bot types on the game's name screen. Each takes 1 to 7 letters or digits: `A` to `Z`, `a` to `z` and `0` to `9`, nothing else. Capital and small letters count: `Barry` and `barry` are two different names.
- **TrainerGender** is the boy or girl you pick at the start of the game.
- The rival's name is always typed. The game's own list of names for the rival is not used.
- The box's **Milestone** must be the place of that box's starter, or a milestone you made with no location. `Route 201 - Chimchar` in a Piplup box is refused.

## How does the bot make a save?

A copy with no save gets one before its first attempt:

1. The bot starts a new game. It plays the intro with your box's gender, trainer name and rival name.
2. It sets the text speed to fast in the options. That is the only option it changes.
3. It walks to the briefcase and saves there.
4. The emulator closes and opens again, and the hunt starts.

This takes about 4 minutes on Diamond and Pearl, and about 5.5 minutes on Platinum, for each copy. The emulators open one at a time, but once open, the copies of a wave make their saves at the same time.

After the save, the bot reads the save file. A save whose trainer name, gender, rival name or text speed is not what the box asks for is wiped and made again, up to `SaveTrainerIdRetries` saves in all. After the last, that emulator stops.

**The same box on several copies.** Each copy makes its own save with the same names, and the game picks each save's trainer ID. A save whose trainer ID another Diamond, Pearl or Platinum save in BizHawk's `NDS\SaveRAM` folder already has is wiped and made again, because two saves with one trainer ID find the same shinies. Each new try takes another 4 to 6 minutes, up to 10 saves in all; the last one is kept even if it still clashes. HeartGold and SoulSilver saves in that folder are left out of this check.

**Changing the names.** A copy whose save was made with other names or another gender, by an earlier hunt on the same ROM, is wiped and made again before it is hunted. The bot reuses copies from number 1 up, so boxes on one ROM with the same names keep their saves, and changing the names costs a new save on every copy. A retired copy, or one with a parked shiny, is never touched.

## What does the bot do on each emulator?

1. It waits for the emulator before it to answer before it opens the next one.
2. If the copy has no save yet, it makes one, as described above.
3. It continues the game and waits until your character can walk, on the tile in front of the briefcase. If it does not get there, it soft-resets and continues again; the third miss in a row stops that emulator.
4. It takes the starter, with recorded button presses up to the last press before the battle. On Diamond and Pearl the presses differ by gender, because the scene at the lake is one text box longer for a boy.
5. From the moment the battle opens to the battle menu, nothing is pressed.
6. It reads the starter and records it as an encounter.
7. Not shiny: it soft-resets and goes back to step 3.
8. Shiny, but **RequireFemale** is ticked and it is not female: it resets past it. The encounter is already recorded. If the shiny passes the legality check, the `!!!` line also goes to [Discord](../05-discord.md), with the role mention.
9. Shiny, but it fails the legality check (a Pokémon no real game could produce): it resets past it. The encounter is recorded, but not counted as a shiny.
10. Otherwise it parks: the emulator stays in the battle, at the battle menu, waiting for you. A shiny alert goes to [Discord](../05-discord.md), naming the starter and the copy.

An attempt, from the reset to reading the starter, takes about 65 to 68 seconds on Platinum and about 90 seconds on Diamond.

## What happens when a shiny is found?

- The other emulators in that wave close.
- The dashboard shows the hunt as Waiting, with a **Resume** button.
- The next starter in the queue gets a new wave, on new copies.
- A parked emulator keeps its place, so later waves get smaller. When every place is held by a parked shiny or a window left open (see below), the hunt waits until you press Resume. If only windows left open hold them, stop the hunt.

The log says: "Play the battle and the scene after it until the game can be saved, then press Resume."

## How do you save a parked shiny?

1. Click into the emulator and play the battle out by hand.
2. Play the scene after the battle until you can walk your character. On Diamond and Pearl that is at the lake; on Platinum it is in your house.
3. On the dashboard, press **Resume** once.
   The bot opens the start menu, saves, records the catch, retires the copy and closes that emulator.

Each press of Resume handles one shiny, oldest first. Press it again for the next one.

- Press Resume only once you can walk. Before then Resume is refused with "Finish the battle and the scene after it, then press Resume.", and the shiny stays parked.
- Once during the scene, for 2 frames, the game looks to the bot as if you can walk. A Resume pressed in those frames stops with the shiny still parked. Wait for the scene to end and press Resume again.
- If a Resume stops with the start menu open, close the menu with B before you press Resume again. Until you do, Resume is refused with the battle sentence above.
- A save you made by hand while the shiny was parked does no harm: Resume still saves once more.

The shiny now lives in that copy's save: the file named after the copy, ending in `.SaveRAM`, in the `NDS\SaveRAM` folder inside your BizHawk folder.

## What does it record?

- Every starter it reads is an encounter, filed under its box's milestone and recording name.
- A shiny that fails the legality check is stored with `IsShiny` false, so it is not counted as a shiny.
- A shiny you saved with Resume is also a caught Pokémon.
- The starter is marked as done for its box's milestone. If you start the hunt again with a box for that starter and that milestone, the bot skips it.

See [Your data](../06-your-data.md) for where these are stored.

## How do you stop the hunt?

- Press **Resume** for every parked shiny first. The bot forgets a shiny that is still parked when the hunt or the bot stops. The next Start with a box for that shiny's milestone reports it as discarded in the log.
- Then cancel the hunt on the dashboard. Every emulator still hunting closes.
- Never delete or reuse a retired copy's save: it holds your shiny.

## What if Start is refused?

| You see | It means | Do |
|---|---|---|
| "The shiny starter hunt manages its own emulators, so it has to be the only thing running." | Something else is running on the dashboard. | Stop it, then press Start again. |
| "At least one starter entry (game + starter) is required for the shiny starter hunt." | No starter box is filled in. | Fill in Starter 1. |
| "Every starter entry must pick a game." or "Every starter entry must pick a starter." | One of the starter boxes is half filled in. | Fill it in, or press Remove on it. |
| "No ROM named '...' was found." | The ROM you picked is no longer in the ROM folder. | Put it back, or pick another ROM. |
| "Shiny Starter Hunt needs HasSoftResetStarterHunt; '...' is ..., which has no game profile." | The ROM you picked is a game the bot has no hunt for. | Pick a Diamond, Pearl or Platinum ROM. |
| "One hunt takes its starters from one game: Ruby and Sapphire, Diamond and Pearl, or Platinum." | The starter boxes pick ROMs of more than one of those games. | Hunt Diamond and Pearl in one hunt and Platinum in another. |
| "Emulators must be between 1 and ... for DS." | The Emulators number is too high or too low. | Type a number in that range. |
| "Diamond has Turtwig, Chimchar and Piplup." (or Pearl, or Platinum) | The Starter picked is a Ruby and Sapphire starter. | Pick Turtwig, Chimchar or Piplup. |
| "Every Diamond, Pearl or Platinum starter needs a trainer name.", "... needs a rival name." or "... needs a milestone." | A box has no TrainerName, RivalName or Milestone. | Fill it in. |
| "TrainerName must be 1 to 7 letters or digits." or "RivalName must be 1 to 7 letters or digits." | The name is too long, or has a space or a sign in it. | Use 1 to 7 of `A` to `Z`, `a` to `z` and `0` to `9`. |
| "TrainerGender must be Boy or Girl." | The gender sent is neither. | Pick `Boy` or `Girl`, or leave it empty. |
| "That milestone is not at a Diamond, Pearl or Platinum starter's place." | The box's milestone has a location, and it is not a starter's place. | Pick that starter's milestone, or one with no location. |
| "That milestone is for Chimchar at Lake Verity." (or another starter and place) | The box's milestone is another starter's. | Pick the milestone of the box's starter. |
| "Starter hunt config not found at ..." | The game's settings file is missing. | Put `DpStarterHunt.json` or `PtStarterHunt.json` back in `ShinyBotHunter/Configs/Events`. |

## What if it stops during the hunt?

See also [When something goes wrong](../07-when-something-goes-wrong.md).

The log shows these messages in the `Exception` field of the "An emulator stopped with an error: " line, after the exception type and before the stack trace. The bot closes that one emulator without resetting it; the rest of the wave carries on. If every emulator of a wave stops, the hunt moves on to the next starter in the queue, and the starter that stopped is not marked as done.

A stop that comes once the bot has begun taking the starter, every row below from "the continue missed the anchor tile" on, may leave a Pokémon on screen. The soft reset is one of them only when it follows a continue that missed the anchor tile; after a starter that was not wanted it closes the emulator. For those the bot leaves that window open instead of closing it. The log shows the message after `--->` in the `Exception` field of the "An emulator stopped with its window left open: " line, and Discord gets "... stopped and its window is left open: the starter on screen may be a shiny. ...". That copy and its place stay out of the hunt until it ends; the other emulators keep hunting.

If the hunt itself stops with an error while shinies are parked, the log says "The queue stopped with an error; ... parked shiny battle(s) stay for Resume." The parked shinies stay: press **Resume** for each one, and the hunt then stops with that error.

| You see | It means | Do |
|---|---|---|
| "Emulator for ... was not responding ...ms after launch, so no macro was sent" | An emulator did not start in time. | If it keeps happening, hunt with fewer Emulators. |
| "DP revision ...: no address table. Hunts run on revision 5." or "Pt revision ...: no address table. Hunts run on revision 1." | Your ROM is another revision. No emulator opened. | Use a Diamond or Pearl ROM at revision 5, or a Platinum ROM at revision 1. |
| "...: the continue missed the anchor tile ... 3 times in a row; the game stayed ..." | Three continues in a row did not reach the tile in front of the briefcase. | Look at that window: if a shiny starter is on screen, play the battle and save by hand. Then close the window. If it keeps happening, report it. |
| "...: waited for free to move on the anchor tile ...; the game stayed ... with ... Pokémon in the party. Not resetting." | After a continue, the game did not reach the tile in front of the briefcase, and the party was not empty. | The same. |
| "...: waited for the battle to open after ...; the game stayed ... with ... Pokémon in the party. Not resetting." | The recorded presses did not reach the battle. | The same. |
| "...: the battle opened after ... as ... with ... Pokémon in the party. Not resetting." | The battle opened, but the party did not hold exactly one Pokémon. | The same. |
| "...: waited for the battle menu with ... out; the game stayed .... One Pokémon is in the party and has not been read. Not resetting." | The battle did not reach its menu. | The same. |
| "...: the party count read failed: ...; the game was .... Not resetting." | The bot could not read how many Pokémon are in the party. | The same. |
| "...: sent SoftReset; [Anchor] still read ... s later, so the reset was not taken. The game is ...." | The soft reset did not restart the game. After a starter that was not wanted, the bot closed that emulator. After a continue that missed the anchor tile, it left that emulator's window open. | Nothing, or close the window left open: the other emulators keep hunting. If it keeps happening, report it. |
| "Could not read the starter on ... Refusing to reset, because the pokemon on screen may be a shiny and resetting would lose it." | The bot could not read the starter. | Look at that window: if the starter is a shiny, play the battle and save by hand. Then close the window. |

**While the bot makes a save**, a stop names the step and what the game showed, for example "...: NewGameTitle ran; waited for Rowan's intro ...", "...; the intro read ...." (the gender, the names and their yes/no), "...: waited for free to move on the anchor tile ... after NewGameWalk; ... The walk was cleared." or "...: FirstSave ran but the game stayed ...". The next time the bot uses that copy, it wipes the save and makes it again. "...: the new save on ... still differs from the entry after ... attempts: ..." means the bot made `SaveTrainerIdRetries` saves and none held the box's names, gender and fast text; the message says what differed.

**When you press Resume**, the dashboard shows the answer. The shiny stays parked after each of these, and Resume can be pressed again.

| You see | It means | Do |
|---|---|---|
| "Finish the battle and the scene after it, then press Resume." | Your character cannot walk yet: the battle, the scene or a menu is still on screen. | Finish the battle and the scene, close any menu with B, then press Resume. |
| "...: the save file ... could not be read before saving; nothing was pressed. Press Resume again." | The bot could not read the copy's save file. | Press Resume again. |
| "...: waited for ...; the game stayed .... The shiny is still parked; nothing was saved." | A press did not do what it should, for example Resume was pressed in the moment the scene lets you walk. | Wait until you can walk, close the start menu with B if it is open, and press Resume again. |
| "...: the start menu shows no SAVE (4) in [...]. The shiny is still parked; nothing was saved." | The start menu has no SAVE entry. | Close the menu with B and press Resume again. |
| "...: SaveGame ran but the game stayed .... The shiny is still on the emulator; save it by hand before closing anything." | The save's presses ran, but the game did not come back to walking. | Save the game by hand in that emulator. Then press Resume again: it saves once more and records the catch. |
| "...: the save counters did not rise (before ..., after ...). The shiny is still on the emulator; save it by hand before closing anything." | The save file shows no new save. | The same. |
| "No save appeared at ... after saving. The shiny is still on the paused emulator; save manually before closing anything." | The copy's save file is missing. | The same. |

## Which settings can you change?

The hunt's settings are in `ShinyBotHunter/Configs/Events/DpStarterHunt.json` (Diamond and Pearl) and `ShinyBotHunter/Configs/Events/PtStarterHunt.json` (Platinum). Open the file in a text editor; the bot reads it when the hunt starts.

| Setting | What it does | Value as shipped |
|---|---|---|
| `ConcurrentLaunches` | How many emulators may be starting at the same time. Raise it to open a wave faster; starting many at once can slow the PC down so badly that emulators fail to open. | 1 |
| `LogLegalityForEveryEncounter` | Whether the legality check is logged for every starter, not only for shinies. Shinies are always checked. | true |
| `SaveTrainerIdRetries` | How many saves the bot makes in all for a copy, when a new save's trainer ID belongs to another save or the save is not what the box asks for. With 10, a save is remade at most 9 times. | 10 |

The other settings in the file name the recorded button presses and the waits for diagnosing problems. Leave them as they are.

What the hunt was built to do is in the [Diamond, Pearl and Platinum starter hunt spec](../../specs/dppt-starter-hunt.md). How the bot reads these games, and where the times on this page come from, is in the [research notes](../../research/dppt-starter.md).

Next: [Discord](../05-discord.md)
