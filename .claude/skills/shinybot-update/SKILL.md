---
name: shinybot-update
description: Update an installed ShinyBotHunter (the bot, its database tables, its connector and the dashboard) on this Windows PC to the latest version, including the database migrations. Use when the user asks to update or upgrade ShinyBotHunter on a PC, or to run its database migrations. Takes one optional parameter, version (a tag such as v0.1.10).
argument-hint: [version=<tag>]
---

# Update ShinyBotHunter on this PC

Arguments given: `$ARGUMENTS`

You are updating a ShinyBotHunter that already runs on the Windows PC you are on. For a first install, or a PC set up from a backup, use `shinybot-setup` instead. For making a new version, use `version-bump`.

The steps are written out in the project's guide, `docs\guide\08-updating.md`. This skill gives the order, what to find out first, and what must not happen. Where this skill and the guide disagree on a command, the guide is right. Read the guide **of the version you are updating to**, not the one already on the PC: `git fetch origin --tags` and `git show origin/main:docs/guide/08-updating.md` in a clone, or the file at the new tag on <https://github.com/ppicinic/ShinyBotHunter>.

## Rules

- **One go-ahead.** Parts 1 and 2 change nothing. At the end of part 2 the user sees what will happen and says yes once; then you carry on to the end without asking again, unless something is not as this skill says.
- **Migrate only on the PC that holds the database.** On any other PC this skill never runs `migrate.exe` or `dotnet ef database update`, whatever is pending. There it only reads the list of migrations, and stops if one is missing.
- **The database is someone's real data.** The go-ahead names its host and database. If the project's `AGENTS.md` calls that host production, say so there: a general "update it" is not a yes to migrating it.
- **No migration without a backup made in this run and checked** (part 4), and none while any bot on any PC still uses the database.
- **Never go down.** If the PC is already on the target version or past it, say so and change no files. Part 5 can still be needed.
- **Never repair a database by hand.** No `CREATE`, `ALTER`, `DROP`, `DELETE`, no edit of `__EFMigrationsHistory`, no restore. The migration command is the only thing here that changes the tables.
- **Secrets stay out of the conversation.** Never print a password, the Discord token or a full connection string.
- **Do not close windows you did not open.** The user stops the bot and closes the emulators.
- **Stop at the first step whose expected result does not appear**, and say exactly how far it got.
- PowerShell 5.1 is the usual shell: no `&&` between commands.

## 1. What is on this PC?

Find these out yourself; ask only for what you cannot find.

A database PC that runs no bot has nothing to find here. If a remote PC sent the user to it for a migration, it needs the target release's zip, unzipped, and a `secrets.json` whose connection string names `localhost`; ask before making either. Then do parts 2 to 5, with nothing to update but the database, and skip parts 6 and 7.

| What | How |
|---|---|
| Installed how | A git clone: `build`. A folder with `backend\ShinyBotHunter.exe` and `backend\migrate.exe`: `release`. |
| Version now | `build`: `git describe --tags`. `release`: the last row of the table in the unzipped folder's `docs\guide\09-versions.md`. |
| Settings | `%APPDATA%\Microsoft\UserSecrets\90bed6b9-0481-4f35-8c92-163ea1cba3cf\secrets.json`, over `appsettings.json`. Take the BizHawk folder, and the host, port and database name in `ConnectionStrings:DefaultConnection` and `ApplicationSettings:MongoDbUrl` and `MongoDbDatabase`. |
| Whose database | The hosts are `localhost` or this PC: its own. Anything else: it is on another PC, the **database PC**, and this one is a **remote PC**. Either way, ask which other PCs run a bot on it. |
| Dashboard folder | `release`: the installed folder that holds `Pokemon Dashboard.exe` and `resources\config.json`. |
| Dolphin | Only if `DolphinBaseDirectory` is set and that folder exists. |

For `build`, stop if `git status --short` shows changed tracked files, or if the clone is on a branch other than `main` or on a commit that is not part of `origin/main` (`git merge-base --is-ancestor HEAD origin/main`). A clone that sits on a version's tag is fine. Show what you found; do not stash or reset.

## 2. What does the update bring? Then ask

1. The target:
   - `release`: the newest release (`https://github.com/ppicinic/ShinyBotHunter/releases/latest`), or the one named.
   - `build`: `git fetch origin --tags`, then the tip of `origin/main`, as the guide does. Note its commit: that commit is the target, whatever is merged later. If the tip is past the newest tag, say by how many changes: that part has no release yet. If the user named a version, it is that tag.
2. Read **every** row of `09-versions.md` after the version on this PC, up to the target, not only the last one. Collect what each asks the operator to do. For a `main` past its newest tag there is no row yet: read `git log --oneline <newest tag>..origin/main`, and look for changes under `ShinyBotHunter/Migrations`, `ShinyBotHunter/appsettings.json`, `Scripts`, `Dolphin/Config` and `ShinyBotHunter/Persistence/MongoDb`.
3. Compare "Which versions does the bot use?" in the old and new `08-updating.md`. A raised version of a program (BizHawk, Dolphin, .NET) is part of the update.
4. **Which migrations are missing?** Run the query of "Is your database behind?" (it only reads) and compare it with the migrations the target ships: `git ls-tree --name-only <target> ShinyBotHunter/Migrations/`, or the table "Which migrations ship with the bot?". Decide by this list, not by the version numbers: another PC may already have migrated a shared database.
   - Names the target has and the database does not: **pending**. Read in the guide's table what each changes and what it needs. On a remote PC, stop here and change nothing: this skill has to run on the database PC first, with every bot stopped, and here after that.
   - Names the database has and the target does not: the database is ahead of the target. Stop.
   - No `__EFMigrationsHistory` table: the wrong database, or an empty one. Stop.
5. With a migration pending, read the database's size (`SELECT pg_size_pretty(pg_database_size(current_database()));`) and the free disk on this PC. A migration that rewrites a table needs about the database's size free, and the backup needs room too.

Put each query in a file and run it with `psql -f`: PowerShell 5.1 drops the double quotes from `psql -c`, and the query then fails with a table that "does not exist".

`psql` and `pg_dump` need the password. If the user agrees, read it from the settings into `$env:PGPASSWORD` inside the one command that needs it, without printing it; otherwise give them the command to run in their own terminal. `pg_dump` must be the server's major version or newer. They are often not on the PATH: look in `C:\Program Files\PostgreSQL\<version>\bin`. `mongodump` is a separate download, the MongoDB Database Tools, that PostgreSQL and MongoDB do not bring; if a backup is needed and it is missing, installing it goes into the go-ahead. If a remote PC has no `psql`, ask the user to run the query on the database PC, or have them say that the database PC is already on the target version.

Then show the user, briefly, and wait for a yes:

- the version now and the target, and what the operator will notice;
- the migrations that will run, in plain words, and on which database; or that none is needed;
- where the backup goes and about how big it is;
- what will be downloaded or installed (file, source, size), and anything else the rows ask for;
- which PCs' bots must be stopped, and that every one of them needs this update before its bot starts again;
- that the bot, if this PC runs one, is started at the end, which writes to the named databases.

## 3. Stop everything

Ask the user to end any hunt, type `end` in the bot's window, and close the dashboard and every BizHawk and Dolphin window. With a migration pending, the same on **every PC** that uses the database: a bot from before the update can go on recording into tables it does not understand.

Check here: no `ShinyBotHunter`, `Pokemon Dashboard`, `electron`, `EmuHawk` or `Dolphin` process. Check the database, which sees the other PCs too:

```
SELECT client_addr, application_name, state, backend_start FROM pg_stat_activity WHERE datname = current_database() AND backend_type = 'client backend' AND pid <> pg_backend_pid();
```

**Expected result:** no rows. A row is a program still connected: name its address and wait until it is gone. Never end the connection yourself. No rows is not proof either, since an idle bot can be disconnected, so also have the user confirm the other PCs.

## 4. Back up

**Always**, into a new dated folder outside the repository, the release folder and the BizHawk folder:

- `secrets.json`;
- `release`: `backend\appsettings.json`, and the dashboard's `resources\config.json` and, if it is there, `resources\override-config.json`. The update replaces these files, and the user's sprite folder is set in one of the last two;
- if BizHawk itself is updated: its `NDS\SaveRAM` and `GBA\SaveRAM` folders (those that exist), `config.ini` and, if it is there, `config_sound_on.ini`. The user's game saves are in there.

**The databases**, on the database PC only, with a migration pending, or when a row or a code change from part 2 says stored milestones or caught Pokémon change. Otherwise skip them and say so.

1. Follow "Back up your data" in `06-your-data.md`: `pg_dump -F c` and `mongodump`, with this PC's host and database names, into the same folder. Run them with no time limit, in the background if your shell has one.
2. Check them. `pg_dump` ended with exit code 0, and `pg_restore --list <file>` lists `TABLE DATA` for `public encounters` and for `_timescaledb_internal` chunks, where the encounters really are. A warning about circular foreign keys in a TimescaleDB table such as `continuous_agg` is normal. `mongodump` printed a `done dumping` line for `PhaseInfos`, and for `CaughtPokemon` unless nothing was ever caught.

If a copy or a backup cannot be made, stop. Do not migrate without it.

## 5. The bot's files, then the migration

1. New files:
   - `build`: `git checkout main` and `git merge --ff-only <the target commit>`, not `git pull`, which could bring a migration the user has not seen; or `git checkout <tag>` for a named version; then `dotnet build ShinyBotHunter\ShinyBotHunter.csproj -c Release`.
   - `release`: download the zip and the installer from the release, check their sizes against the release page, and unzip over the old folder.
2. Read the host and database in the settings once more. They must be the ones the user agreed to.
3. Only if migrations are pending, and only on the database PC, run them, once:
   - `build`: `dotnet ef database update --project ShinyBotHunter` from the repository folder. Install or update the `dotnet-ef` tool first if it is missing or older than .NET 10.
   - `release`: `migrate.exe` from the new `backend` folder.

   Run it with no time limit, in the background if your shell has one, and never stop it halfway. Each statement in it may take 30 seconds. On a much larger database than the guide's times are for, it can fail with a timeout; it then undoes the migration it was in, and nothing is lost.
4. Run the query from part 2 again. **Expected result:** every migration the target ships is listed.

**If the migration fails:** stop, start no bot, and run nothing a second time. Each migration is recorded only when it has finished, so the list shows which ones are in. Report the error, that list and where the backup is. Restoring is the user's decision.

## 6. The rest of this PC

1. BizHawk, only if part 2 found a newer one: unzip it over the same folder, after the copies in part 4. Never delete or replace the folder: the saves and settings are inside it. Check that the `SaveRAM` folders still hold their files. For `build`, copy the fork's four files into `ApiHawk\lib` again, as the install page shows.
2. Connector, always: `Scripts\deploy-apihawk.ps1 -BizHawkDir "C:\ShinyBot\BizHawk"`, with this PC's folder written with backslashes and **no slash at the end**. The setting has forward slashes and one at the end; passed like that, the script reports success but BizHawk does not trust the connector and stops on a yes/no question. For `release` add `-BotServerDll "<unzipped folder>\apihawk\BotServer.dll"`.
3. Dashboard: `build`: `npm ci`, then `npm run build`, in `PokemonDashboard`. `release`: run the installer into the same folder, then put the user's own values from the copy in part 4 back into the new `resources\config.json`, and the override file back if there was one. Do not copy the old `config.json` over the new one.
4. Dolphin, if this PC has it and `Dolphin\Config` changed or a row says so: `Scripts\deploy-dolphin.ps1`, with the two extra parameters from the install page for `release`.
5. Anything else the rows from part 2 ask for.

## 7. Start and check

Start the bot in a terminal the user can see and type into, then the dashboard, as in the last step of "How do I update the bot?".

It worked when:

- the bot's window shows `Scanned N ROM(s)` with the right N, and no error about a database or a missing column;
- it shows `encounter_counts matches encounters` shortly after (from the first version with the `encounter_counts` table). If it names `--rebuildcounts` instead, tell the user; the guide's "Rebuild the totals" is their call;
- the dashboard connects, and the user's milestones, counts and pictures are there.

Do not start a hunt. That is the user's.

## Finish

Report: the old and new version; which migrations ran, on which database, or that none was needed; where the backup is, and that it can go once a few hunts have run well; what was skipped and why. If other PCs use the database, name each one that still has to run this skill **before** its bot starts. If the run stopped early, say what is done and what is not.
