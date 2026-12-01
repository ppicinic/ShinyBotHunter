<!-- Derived from: ShinyBotHunter/Persistence/PostgreSQL/PersistPokemonDataDao.cs, ShinyBotHunter/Persistence/MongoDb/MongoCaughtPokemonDao.cs, docs/architecture/system-overview.md, ShinyBotHunter/Persistence/PostgreSQL/PokemonDbContext.cs, ShinyBotHunter/Migrations/* (InitialCreate, V2Schema, the model snapshot), ShinyBotHunter/Persistence/MongoDb/MongoDbMetadataDao.cs, ShinyBotHunter/Persistence/MongoDb/MongoDbConnection.cs, ShinyBotHunter/Persistence/MongoDb/BaseGameState.cs, ShinyBotHunter/Service/PhaseInfoService.cs, ShinyBotHunter/Persistence/MongoDb/MongoGameFileDao.cs, ShinyBotHunter/Milestones/Goal.cs, ShinyBotHunter/Persistence/MongoDb/MongoHuntPlanDao.cs, ShinyBotHunter/Milestones/HuntPlan.cs, ShinyBotHunter/Service/StarterHuntStateStore.cs, ShinyBotHunter/Service/PokemonMetadataService.cs (GetGender), ShinyBotHunter/BotEvents/StarterHuntGameState.cs, ShinyBotHunter/BotEvents/MultiShinyHunterEvent.cs, ShinyBotHunter/BotEvents/BattleOrchestratorEvent.cs (encounter time is UTC), ShinyBotHunter/Macro/GameFlavor.cs, ShinyBotHunter/Pokemon/PokemonData.cs, ShinyBotHunter/Pokemon/Gen3PokemonParser.cs, ShinyBotHunter/Tools/RsSpeciesRepair.cs, ShinyBotHunter/Tools/SetupCommands.cs, ShinyBotHunter/Pokemon/HgssPokemonParser.cs, ShinyBotHunter/appsettings.json (placeholders), PokemonDashboard/README.md (form codes), https://www.postgresql.org/docs/current/app-pgdump.html, https://www.postgresql.org/docs/current/app-pgrestore.html, https://www.tigerdata.com/docs/self-hosted/latest/backup-and-restore/logical-backup (restore sequence; no -j), https://www.mongodb.com/docs/database-tools/mongodump/, https://www.mongodb.com/docs/database-tools/mongorestore/ (--drop), ppicinic/BizHawk@2.11.2-savepaths.2:src/BizHawk.Client.EmuHawk/MainForm.cs (save written in CloseGame through FlushSaveRAM) -->
# Your data

Part of the [ShinyBotHunter guide](README.md)

The bot keeps everything it records in two databases on your PC: PostgreSQL and MongoDB. This page says what is kept where, how to look at it, and how to back it up. Looking is safe; apart from one clean-up you may skip ([The old HuntPlans collection](#the-old-huntplans-collection)) and one repair for Ruby and Sapphire hunts from before a fix ([Repair Ruby and Sapphire species logged before the fix](#repair-ruby-and-sapphire-species-logged-before-the-fix)), this page never asks you to change anything in the databases.

## What does the bot keep, and where?

| What | Where |
|---|---|
| Every encounter, one row each | PostgreSQL, table `encounters` |
| Shinies the bot actually caught | MongoDB, collection `CaughtPokemon` |
| Your milestones, each with its location, its ticked game files, whether it is archived, the anchor you set on it (see [The anchor](03-dashboard.md#the-anchor)) and the headbutt tree picked for each game file | MongoDB, collection `PhaseInfos` |
| Your saved plans (see [Make a plan](03-dashboard.md#make-a-plan)) | MongoDB, collection `Plans`, one document per game and plan name |
| How far each starter hunt has got | MongoDB, collection `PhaseStates` |
| Pokémon species and move reference data, filled in when you set the bot up (see [Install](01-install.md)) | MongoDB, collections `PokemonMetadata` and `PokemonMoveMetadata` |
| Whether the Ruby and Sapphire species repair has been applied, when, and with which cut-off (see [Repair Ruby and Sapphire species logged before the fix](#repair-ruby-and-sapphire-species-logged-before-the-fix)) | MongoDB, collection `Repairs`, one document with `_id` `712-rs-species` |
| Your game files and their saves, including the copies the hunts make | Your game folder (see [Install](01-install.md)) |

The database names, addresses and user are the ones in your settings; see [Configure](02-configure.md). The commands on this page use the example values from the bot's settings file. Use your own values wherever they differ.

## What is in an encounter row?

Each row of the `encounters` table is one Pokémon the bot met. The column names are written exactly as you type them in a query.

| Column | What it means |
|---|---|
| `Id` | A random unique id for the row. |
| `Timestamp` | When the encounter happened, in UTC. |
| `PID` | The Pokémon's personality value, the hidden number the game uses to decide its nature, gender and whether it is shiny. Stored as a signed number, so large values show as negative. |
| `Species` | The Pokémon's national Pokédex number, for example 152 for Chikorita. |
| `Gender` | 1 is male, 2 is female, 0 is genderless. |
| `FormCode` | The name of the Pokémon's sprite, for example `chikorita`. A female form ends in `;f`. |
| `Name` | The species name. |
| `TID` | The trainer id of the game that met it. Stored as a signed number, so large values show as negative. |
| `SID` | The secret id of that trainer. Stored as a signed number, so large values show as negative. |
| `Ability` | In Ruby and Sapphire: which of the species' two abilities it has, 0 for the first and 1 for the second. In HeartGold and SoulSilver: the ability's own number in the game. |
| `IVs` | All six IVs packed into one number, 5 bits each, from the lowest bits up: HP, Attack, Defense, Speed, Sp. Atk, Sp. Def. The two highest bits are not IVs. The Recent Encounters window shows them unpacked. |
| `Nature` | The nature as a number from 0 to 24. |
| `Level` | The Pokémon's level. |
| `ShinyValue` | The shiny value. Below 8 means shiny. Stored as a signed number, so large values show as negative. |
| `IsShiny` | `true` if the Pokémon is shiny and counts as one. A Gen 3 shiny that failed the PKHeX legality check is stored with `false`; its `ShinyValue` still shows it was shiny. |
| `Game` | 0 is HeartGold or SoulSilver, 1 is Ruby or Sapphire. |
| `Milestone` | The milestone the encounter was filed under. |
| `GameFileName` | The game file that met it, or the recording name a starter hunt entry was given. |

## Look at your encounters

1. Open a terminal (PowerShell or Command Prompt).
2. Type the following, with your own user and database name from your connection string, and press Enter:

   ```
   psql -h localhost -U postgres -d your_db
   ```

3. Type your PostgreSQL password when asked. You see a prompt ending in `=#` or `=>`.
4. Paste one of the queries below and press Enter. Column names go in double quotes, because they contain capital letters.

   The newest 20 encounters:

   ```
   SELECT "Timestamp", "Name", "Level", "IsShiny", "Milestone", "GameFileName" FROM encounters ORDER BY "Timestamp" DESC LIMIT 20;
   ```

   How many encounters each milestone has:

   ```
   SELECT "Milestone", COUNT(*) FROM encounters GROUP BY "Milestone" ORDER BY COUNT(*) DESC;
   ```

   Every shiny the bot has met:

   ```
   SELECT "Timestamp", "Name", "ShinyValue", "Milestone", "GameFileName" FROM encounters WHERE "ShinyValue" BETWEEN 0 AND 7 ORDER BY "Timestamp" DESC;
   ```

   Shinies that failed the legality check:

   ```
   SELECT "Timestamp", "Name", "PID", "Milestone", "GameFileName" FROM encounters WHERE "ShinyValue" BETWEEN 0 AND 7 AND NOT "IsShiny";
   ```

5. When a long result stops with `:` at the bottom, press `q` to get the prompt back.
6. Type `\q` and press Enter to leave.

## Look at caught Pokémon, milestones and hunt progress

1. Open a terminal.
2. Type the following, with your own MongoDB address and database name, and press Enter:

   ```
   mongosh "mongodb://localhost:27017/ShinyBotHunter"
   ```

   You see a prompt with the database name, such as `ShinyBotHunter>`.
3. Paste one of the commands below and press Enter.

   **Caught shinies.** Each record holds the full Pokémon (under `Pokemon`), the game as 0 or 1 (`Game`), the milestone (`Phase`) and the game file (`GameFileName`).

   ```
   db.CaughtPokemon.find()
   ```

   Only the ones filed under one milestone (put your milestone's name between the quotes):

   ```
   db.CaughtPokemon.find({ Phase: "YOUR MILESTONE" })
   ```

   **Milestones.** Each record holds the game (`GameName`, `HGSS` or `RS`), the milestone's name (`Name`), its list of Pokémon with the amount wanted (`Pokemon`), whether it came with the bot (`IsStatic`), the id of its location such as `34-land`, or null for none (`Location`), the game files it is ticked for, empty for every file (`GameFiles`), whether it is archived (`Archived`), the anchor set on it, absent when none (`Anchor`: the tile, the ranges and the facing), and at a headbutt place the tree picked per game file, absent when none (`Trees`: each game file with its tree's number in the place's list, counted from 0).

   ```
   db.PhaseInfos.find()
   ```

   Only the Ruby and Sapphire milestones:

   ```
   db.PhaseInfos.find({ GameName: "RS" })
   ```

   **Starter hunt progress.** Each record is one hunt, with a name (`Name`) and the game as 0 or 1 (`Game`). A Ruby and Sapphire hunt is named after its milestone.
   - A Ruby and Sapphire hunt keeps the starters already caught, which copy of the game each caught shiny's save is on, the starter it is working on, the game copies it has made a save for, the copies it will never use again because their save holds a shiny, any shinies found but not yet saved, and when the hunt started and was last updated (in UTC).
   - The HeartGold and SoulSilver hunt keeps which stage of the hunt it has reached, the starters it has found, and which of its game copies are finished.

   ```
   db.PhaseStates.find()
   ```

   Only the Ruby and Sapphire hunts:

   ```
   db.PhaseStates.find({ Game: 1 })
   ```

4. Type `exit` and press Enter to leave.

Make and change milestones in the dashboard, never here; see [The dashboard](03-dashboard.md).

A `GameFiles` collection from an older version can still be in the database, with that time's goal, preset, hidden rows, archived milestones, order labels, assignments, links and the anchors set per game file. The bot no longer reads or writes it, and its anchors are not carried over: set them again on the milestone.

### The old HuntPlans collection

Plans are kept in `Plans`. The collection `HuntPlans`, where plans were kept before, is no longer read, and a plan saved there is not carried over: make it again in the [Plan Editor](03-dashboard.md#make-a-plan). If you want it gone, drop it by hand in `mongosh`, as above:

```
db.HuntPlans.drop()
```

Nothing reads it, so this changes nothing the bot does. Leaving it there does no harm either.

## Back up your data

There are three things to copy: the PostgreSQL database, the MongoDB database, and your game folder with its saves. The commands below come with PostgreSQL and the MongoDB database tools themselves; they are not part of the bot.

1. Open a terminal in the folder where you want the backup to go.
2. Back up PostgreSQL. Type the following, with your own user and database name, and press Enter:

   ```
   pg_dump -h localhost -U postgres -d your_db -F c -f shinybothunter-postgres.dump
   ```

   Type your PostgreSQL password when asked. You get a file `shinybothunter-postgres.dump`.
3. Back up MongoDB. Type the following, with your own address and database name, and press Enter:

   ```
   mongodump --uri "mongodb://localhost:27017/ShinyBotHunter" --out shinybothunter-mongo
   ```

   You get a folder `shinybothunter-mongo` with one folder inside it named after the database.
4. Copy your game folder, with its saves, next to the two backups. Where the game folder is: see [Install](01-install.md). Close every BizHawk first: BizHawk writes a save to disk only when it closes the game.

## Restore a backup

Run these in a terminal in the folder that holds your backup.

1. Make an empty PostgreSQL database with TimescaleDB on. Open `psql` as in [Look at your encounters](#look-at-your-encounters). If your database does not exist yet, open it with `-d postgres` instead, and first run `CREATE DATABASE your_db;` with your own database name. Then run these one at a time:

   ```
   \c your_db
   CREATE EXTENSION IF NOT EXISTS timescaledb;
   SELECT timescaledb_pre_restore();
   ```

   **Expected result:** no line starting with `ERROR`.

2. Leave `psql` with `\q`, then type the following and press Enter:

   ```
   pg_restore -h localhost -U postgres -Fc -d your_db shinybothunter-postgres.dump
   ```

   Type your PostgreSQL password when asked. Do not add `-j`: TimescaleDB's documents say it does not restore TimescaleDB's own tables correctly.

3. Open `psql` on `your_db` again, as in [Look at your encounters](#look-at-your-encounters), and run:

   ```
   SELECT timescaledb_post_restore();
   ```

   **Expected result:** no line starting with `ERROR`. The steps come from TimescaleDB's page <https://www.tigerdata.com/docs/self-hosted/latest/backup-and-restore/logical-backup>.

4. Restore MongoDB. Type the following and press Enter:

   ```
   mongorestore --uri "mongodb://localhost:27017" --drop shinybothunter-mongo
   ```

   `--drop` first deletes each collection that is in the backup, so the restored data replaces what is there; collections that are not in the backup are left alone.

5. Close every BizHawk, then copy your saves back into the game folder.

## Repair Ruby and Sapphire species logged before the fix

Before the fix for issue #712, the bot logged 97 of the 135 Hoenn species in Ruby and Sapphire as the wrong Pokémon: a Wingull was logged as Masquerain, a Taillow as Pelipper, a Ralts as Gorebyss. If you hunted in Ruby or Sapphire with a version before the fix, your encounters and caught Pokémon from then carry the wrong species, and with it the wrong name, gender and sprite. HeartGold and SoulSilver are not affected, and neither are the 38 Hoenn species that were right (Treecko to Shiftry, Swablu, Altaria, Bagon to Metagross, the three Regis, Jirachi, Deoxys and Chimecho).

The repair rewrites four things on each wrong row: in `encounters` the `Species`, `Gender`, `FormCode` and `Name` columns, and in `CaughtPokemon` the same four fields under `Pokemon`. Gender is among them because it is worked out from the species. Nothing else in a row depends on the species. Messages already sent to Discord stay as they were.

1. Stop the bot: type `end` in its window and press Enter. Close the dashboard.
2. Back up both databases, as in [Back up your data](#back-up-your-data). Do not skip this: the repair changes rows in place, and the backup is the only way back.
3. Work out the cut-off: the date and time the fixed version was first started against your databases. Rows logged before it are repaired; rows logged at or after it are already right and are left alone. If you started the fixed version more than once, from more than one folder or PC, use the earliest start. Write it as `yyyy-MM-dd HH:mm` in your PC's local time.
4. Look first. Open a terminal in the `backend` folder and run, with your own cut-off:

   ```
   ShinyBotHunter.exe --repairrsspecies "2026-12-02 18:30"
   ```

   This changes nothing. It prints the cut-off it read, in local time and UTC, the fields it would rewrite, then one line per wrong species and one per caught Pokémon, for example:

   ```
   Cut-off: 2026-12-02 18:30:00 local, 2026-12-02 23:30:00 UTC
   Fields it would rewrite: encounters Species, Gender, FormCode, Name; CaughtPokemon Pokemon.Species, Pokemon.Gender, Pokemon.FormCode, Pokemon.Name
   Encounters (to change):
     Pelipper (#279) -> Taillow (#276): 812 rows
     Masquerain (#284) -> Wingull (#278): 1234 rows
     Total: 2046 rows
   RS rows at or after the cut-off, left as they are: 310
   Caught Pokemon (to change):
     Masquerain (#284) -> Wingull (#278), ruby-1, PID 1A2B3C4D: encountered 2026-11-20 14:02:11 UTC
     Total: 1 to change, 0 not changed
   ```

   **Check:** the cut-off reads back as you meant it; every name is a Hoenn Pokémon; the pairs make sense for where you hunted (on Route 103, `Masquerain -> Wingull`); and the count of rows at or after the cut-off matches what the bot met in Ruby and Sapphire since you updated. A caught Pokémon marked `no encounter row, not changed` has no matching encounter to date it by; the repair leaves it, and you can correct it by hand in `mongosh` from the names printed.
5. Apply it, with the same cut-off:

   ```
   ShinyBotHunter.exe --repairrsspecies "2026-12-02 18:30" --apply
   ```

   It prints a reminder to back up, then the same lines, marked `changed`.
6. Start the bot. The counts and milestone cards are worked out again from the repaired rows when it starts.

**`Already applied on ... with cut-off ...; nothing done.`** The repair has been applied once, and it refuses to run again: a second run would move the species a second time and make them wrong again. The date and cut-off it was applied with are printed.

**Apply stops with an error.** Some rows may have changed and others not, and the repair now counts as applied. Restore the backup from step 2 ([Restore a backup](#restore-a-backup)). The backup was made before the mark existed, so restoring leaves the mark in place: delete it in `mongosh`, as in [Look at caught Pokémon, milestones and hunt progress](#look-at-caught-pokémon-milestones-and-hunt-progress):

```
db.Repairs.deleteOne({ _id: "712-rs-species" })
```

Then find the cause of the error and run steps 4 and 5 again.

Next: [When something goes wrong](07-when-something-goes-wrong.md)
