<!-- Derived from: ShinyBotHunter/Persistence/PostgreSQL/PersistPokemonDataDao.cs, ShinyBotHunter/Persistence/MongoDb/MongoCaughtPokemonDao.cs, docs/architecture/system-overview.md, ShinyBotHunter/Persistence/PostgreSQL/PokemonDbContext.cs, ShinyBotHunter/Migrations/* (InitialCreate, V2Schema, EncounterCounts, EncounterCountsGender, the model snapshot), ShinyBotHunter/Persistence/PostgreSQL/PostgreSQLEncounterDao.cs (ProcessAsync, CheckCountsAsync, RebuildCountsAsync), ShinyBotHunter/Generators/SetupCommands.cs (--rebuildcounts), ShinyBotHunter/Pokedex/MongoDbMetadataDao.cs, ShinyBotHunter/Persistence/MongoDb/MongoDbConnection.cs, ShinyBotHunter/Persistence/MongoDb/BaseGameState.cs, ShinyBotHunter/Persistence/MongoDb/ShinyStarterGameState.cs, ShinyBotHunter/Milestones/PhaseInfoService.cs, ShinyBotHunter/Milestones/Goal.cs, ShinyBotHunter/BotEvents/Plans/MongoHuntPlanDao.cs, ShinyBotHunter/BotEvents/Plans/HuntPlan.cs, ShinyBotHunter/BotEvents/StarterHunt/StarterHuntStateStore.cs, ShinyBotHunter/Pokedex/PokemonMetadataService.cs (GetGender), ShinyBotHunter/BotEvents/StarterHunt/StarterHuntGameState.cs, ShinyBotHunter/Games/Hgss/MultiShinyHunterEvent.cs, ShinyBotHunter/Games/Hgss/HgssBattleOrchestratorEvent.cs (encounter time is UTC), ShinyBotHunter/GameIdentity/GameFlavor.cs, ShinyBotHunter/Pokemon/PokemonData.cs, ShinyBotHunter/Games/Rs/Gen3PokemonParser.cs, ShinyBotHunter/Games/Gen4PokemonParser.cs, ShinyBotHunter/appsettings.json (placeholders), PokemonDashboard/README.md (form codes), https://www.postgresql.org/docs/current/app-pgdump.html, https://www.postgresql.org/docs/current/app-pgrestore.html, https://www.tigerdata.com/docs/self-hosted/latest/backup-and-restore/logical-backup (restore sequence; no -j), https://www.mongodb.com/docs/database-tools/mongodump/, https://www.mongodb.com/docs/database-tools/mongorestore/ (--drop), ppicinic/BizHawk@2.11.2-savepaths.2:src/BizHawk.Client.EmuHawk/MainForm.cs (save written in CloseGame through FlushSaveRAM) -->
# Your data

Part of the [ShinyBotHunter guide](README.md)

The bot keeps everything it records in two databases on your PC: PostgreSQL and MongoDB. This page says what is kept where, how to look at it, and how to back it up. Looking is safe; apart from one clean-up you may skip ([The old HuntPlans collection](#the-old-huntplans-collection)) and rebuilding the totals when the bot says they are wrong ([Rebuild the totals](#rebuild-the-totals)), this page never asks you to change anything in the databases.

## What does the bot keep, and where?

| What | Where |
|---|---|
| Every encounter, one row each | PostgreSQL, table `encounters` |
| The number of encounters and shinies for each game, milestone, game file and Pokémon, males and females counted apart, which the bot adds to as it records each encounter; never edit it by hand, and if the bot says it is wrong, rebuild it ([Rebuild the totals](#rebuild-the-totals)) | PostgreSQL, table `encounter_counts` |
| Shinies the bot actually caught | MongoDB, collection `CaughtPokemon` |
| Your milestones, each with its location, its ticked game files, whether it is archived, the anchor you set on it (see [The anchor](03-dashboard.md#the-anchor)) and the headbutt tree picked for each game file | MongoDB, collection `PhaseInfos` |
| Your saved plans (see [Make a plan](03-dashboard.md#make-a-plan)) | MongoDB, collection `Plans`, one document per game and plan name |
| How far each starter hunt has got | MongoDB, collection `PhaseStates` |
| Pokémon species and move reference data, filled in when you set the bot up (see [Install](01-install.md)) | MongoDB, collections `PokemonMetadata` and `PokemonMoveMetadata` |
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
| `Game` | 0 is HeartGold or SoulSilver, 1 is Ruby or Sapphire, 2 is Diamond or Pearl, 3 is Platinum. |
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

   **Caught shinies.** Each record holds the full Pokémon (under `Pokemon`), the game as 0 or 1 (`Game`), the milestone (`Phase`) and the game file (`GameFileName`). One changed by a [resync](03-dashboard.md#resync-after-an-evolution) also holds the Pokémon as it was caught (`Original`).

   ```
   db.CaughtPokemon.find()
   ```

   Only the ones filed under one milestone (put your milestone's name between the quotes):

   ```
   db.CaughtPokemon.find({ Phase: "YOUR MILESTONE" })
   ```

   **Milestones.** Each record holds the game (`GameName`, `HGSS`, `RS`, `DP` or `Pt`), the milestone's name (`Name`), its list of Pokémon with the amount wanted (`Pokemon`), whether it came with the bot (`IsStatic`), the id of its location such as `34-land`, or null for none (`Location`), the game files it is ticked for, empty for every file (`GameFiles`), whether it is archived (`Archived`), the anchor set on it, absent when none (`Anchor`: the tile, the ranges and the facing), and at a headbutt place the tree picked per game file, absent when none (`Trees`: each game file with its tree's number in the place's list, counted from 0).

   ```
   db.PhaseInfos.find()
   ```

   Only the Ruby and Sapphire milestones:

   ```
   db.PhaseInfos.find({ GameName: "RS" })
   ```

   **Starter hunt progress.** Each record has a name (`Name`) and the game as 0 to 3 (`Game`: 0 HeartGold and SoulSilver, 1 Ruby and Sapphire, 2 Diamond and Pearl, 3 Platinum).
   - The Ruby, Sapphire, Diamond, Pearl and Platinum hunts keep one record per game and milestone, named after the milestone: a Ruby and Sapphire hunt's milestone, or each milestone a Diamond, Pearl or Platinum hunt's starter boxes picked. It holds the starters already caught, which copy of the game each caught shiny's save is on, any shinies found but not yet saved, and when the record was made and last updated (in UTC).
   - The same hunts keep one more record per game, named `Created Saves`: the game copies the bot has made a save for, and the copies it will never use again because their save holds a shiny.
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

## Rebuild the totals

Each time the bot starts, it compares `encounter_counts` with `encounters` in the background. When they differ, the backend's window shows an error naming `--rebuildcounts`; [The encounter totals are out of step](07-when-something-goes-wrong.md#the-encounter-totals-are-out-of-step) says what it means. The rebuild counts every encounter again and replaces the totals with the result. It changes no encounter.

1. Stop the bot: type `end` in its window and press Enter.

   The dashboard reads the totals when the bot starts. If the bot is left running, an encounter it is recording just as the rebuild starts can be counted twice, and the next start then says that the totals differ. The dashboard also shows the old totals until the bot is started again.

2. In a terminal in the repository folder, run:

   ```
   dotnet run --project ShinyBotHunter -c Release -- --rebuildcounts
   ```

   From a release install, open a terminal in the `backend` folder and run `ShinyBotHunter.exe --rebuildcounts` instead. It reads your connection string the same way the bot does.

   **Expected result:** a line with `Rebuilt encounter_counts: <rows> rows in <ms> ms`, and the command ends by itself without an error.

3. Start the bot as usual.

   **Expected result:** shortly after it starts, its window shows `encounter_counts matches encounters (<ms> ms)`.

If something else appears, see [The encounter totals are out of step](07-when-something-goes-wrong.md#the-encounter-totals-are-out-of-step).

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

Next: [When something goes wrong](07-when-something-goes-wrong.md)
