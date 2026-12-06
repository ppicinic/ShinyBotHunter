---
name: shinybot-setup
description: Set up ShinyBotHunter (the bot, its BizHawk, its databases and the dashboard) on a Windows PC. Use when the user asks to set up, install or restore ShinyBotHunter on a PC. Takes three parameters: backup (true or false), role (db or remote) and source (release or build).
argument-hint: backup=<true|false> role=<db|remote> source=<release|build>
---

# Set up ShinyBotHunter on this PC

Arguments given: `$ARGUMENTS`

You are setting up ShinyBotHunter on the Windows PC you are running on. ShinyBotHunter is a single-operator tool: a .NET backend ("the bot") drives BizHawk emulators to shiny-hunt Pokémon, records every encounter in PostgreSQL, keeps milestones and caught Pokémon in MongoDB, and shows counts on an Electron dashboard. The person you are working with owns the PC and the data.

The steps themselves are written out in the project's guide. This skill tells you which of them to do for this PC, in what order, and what must not happen. Read the guide pages named below before you run their steps; the guide is the source for every command, and where this skill and the guide disagree on a command, the guide is right.

## The three parameters

| Parameter | Values | Meaning |
|---|---|---|
| `backup` | `true`, `false` | `true`: the PC is set up from a backup the user has (database dumps, saves, settings). `false`: a fresh, empty setup. |
| `role` | `db`, `remote` | `db`: PostgreSQL and MongoDB run on this PC. `remote`: a stream PC that runs the bot, emulators and dashboard but connects to databases on another PC. |
| `source` | `release`, `build` | `release`: the ready-built zip and dashboard installer from the Releases page. `build`: clone the repository and build locally. |

Accept them in any order, as `name=value`, or as bare words when the meaning is clear (`remote release` with no backup word still leaves `backup` unknown). If one is missing or unclear, ask for it before doing anything else. Do not guess a default: the wrong `role` or `backup` can write to a database that holds the user's only copy of their data.

Then say back, in one or two sentences, what you understood and what that means for this PC, and ask for the values in "What to ask up front".

## Rules that hold for every combination

- **The outside database is someone's real data.** With `role=remote`, the databases on the other PC are shared and live. During setup you never write to them: no `migrate.exe`, no `dotnet ef database update`, no `--parsepokeapi`, no `pg_restore`, no `mongorestore`, no `CREATE` or `DROP`. Read-only checks (`SELECT`, `find`) are fine. The first real write is the bot's first start, and that needs the user's go-ahead with the database address said back to them.
- **Check where the settings point before any command that reads them.** `migrate.exe`, `dotnet ef`, `--parsepokeapi` and the bot itself all read `appsettings.json` and then the secrets file. Before each, read the host in `ConnectionStrings:DefaultConnection` and `ApplicationSettings:MongoDbUrl` and confirm it is the one this step is meant for.
- **Never restore over data without asking.** `mongorestore --drop` deletes collections and `pg_restore` into a database with rows mixes two histories. If the target database is not empty, stop and show the user what is there.
- **Secrets stay out of the conversation.** Do not print passwords, the Discord token or a full connection string; mask them when you show a setting. Ask the user to type secret values into `secrets.json` themselves, or to paste them once and never repeat them back.
- **Ask before installing programs, changing a service or firewall, or opening a database to the network.** Say what and why, then wait.
- **Do not close windows you did not open.** If an EmuHawk, Dolphin, bot or dashboard is already running, tell the user and let them close it.
- **Never tell the user where to get game files.** They supply their own ROMs, BIOS and disc image.
- **Stop at the first step whose expected result does not appear.** The guide gives an "Expected result" for each step and a "Something went wrong?" list; use them, and report what you saw instead of pressing on.
- PowerShell 5.1 is the usual shell: no `&&` between commands.

## Where the guide is

- `source=build`: `docs\guide\` in the repository folder.
- `source=release`: `docs\guide\` inside the unzipped release folder.

| Page | Used for |
|---|---|
| `01-install.md` | Programs needed, the BizHawk fork, ApiHawk, Dolphin, game and sprite folders, build, first start. Its section "Install from a release instead of building" is the whole `release` path. |
| `02-configure.md` | Every setting, the secrets file, the dashboard's config. |
| `06-your-data.md` | "Back up your data" and "Restore a backup". |
| `08-updating.md` | "How are the tables created and brought up to date?" and "Is your database behind?". |
| `09-versions.md` | Which versions need a migration. |

## What to ask up front

Ask once, in one message, only for what this combination needs:

- The folders to use: ROMs, BizHawk, sprites (and Dolphin, the GBA BIOS and the Bonus Disc only if they want the Wishmaker Jirachi hunt). Suggest one parent folder such as `C:\ShinyBot\`.
- `source=release`: where to unzip. `source=build`: where to clone.
- `role=db`: the PostgreSQL database name and user they want, and whether other PCs will connect to this one.
- `role=remote`: the other PC's address, the PostgreSQL port, database name and user, the MongoDB port and database name. Also ask whether that PC's bot is the same version as the one being installed here.
- `backup=true`: the folder that holds the backup, and which PC it was taken from.
- Whether they use Discord. If not, the token is set to an empty value as `02-configure.md` shows.

## The order of work

Do the parts in this order. Each part says which values of the parameters it applies to.

### 1. Programs (all)

Check what is installed with the checks in `01-install.md` "What you need", then install only what is missing, with the user's go-ahead.

| Program | `db` + `build` | `db` + `release` | `remote` + `build` | `remote` + `release` |
|---|---|---|---|---|
| .NET 10 | SDK | ASP.NET Core Runtime | SDK | ASP.NET Core Runtime |
| Node.js 18+ | yes | no | yes | no |
| Python 3 | yes | yes | yes | yes |
| Visual C++ redistributable (x64) | yes | yes | yes | yes |
| PostgreSQL with TimescaleDB | yes | yes | no | no |
| MongoDB on `localhost:27017` | yes | yes | no | no |
| `psql` and `mongosh` clients | come with the servers | come with the servers | only if the user wants the read-only checks below | same |
| MongoDB database tools (`mongodump`, `mongorestore`) | only with `backup=true` | only with `backup=true` | no | no |
| Dolphin 2609a | Jirachi hunt only | Jirachi hunt only | Jirachi hunt only | Jirachi hunt only |

On `role=db`, turn TimescaleDB on in PostgreSQL as `01-install.md` "Turn on TimescaleDB" says, and restart the PostgreSQL service.

### 2. The bot's files (all)

- `source=release`: steps 1 and 2 of "Install from a release instead of building". Take the newest release unless the user names one; on `role=remote` take the same version the database PC runs.
- `source=build`: clone `https://github.com/ppicinic/ShinyBotHunter` and stay on `main`. On `role=remote`, check out the tag the database PC runs if the user gave one.

### 3. BizHawk and the connector (all)

"Get the BizHawk fork" in `01-install.md`: download, unzip, open and close `EmuHawk.exe` once, and the optional sound-on settings file if they want sound.

- `source=build`: "Copy four files from the fork into ApiHawk", then `Scripts\deploy-apihawk.ps1 -BizHawkDir`.
- `source=release`: `Scripts\deploy-apihawk.ps1` with `-BizHawkDir` and `-BotServerDll` (step 4 of the release section).

Always pass `-BizHawkDir`; its default is a folder on the developer's PC.

### 4. Folders and game files (all)

Create the ROM folder and the sprite folder with its four empty folders (`Default`, `Shiny`, `Female_Default`, `Female_Shiny`), as "Where do the game files go?" says. Ask the user to put their ROMs in the ROM folder.

On a PC that shares a database with another PC, each ROM file name must be different from the names on the other PC: counts are kept per game file name, so two files with one name on two PCs are counted as one. Tell the user this and let them choose the names.

`backup=true`: with every EmuHawk closed, copy the ROMs and the saves from the backup into place. Saves go in the BizHawk folder under `NDS\SaveRAM` and `GBA\SaveRAM`, named `<ROM file name>.SaveRAM`. Only copy saves that belong on this PC; ask if the backup holds another PC's.

### 5. Settings (all)

The secrets file is `%APPDATA%\Microsoft\UserSecrets\90bed6b9-0481-4f35-8c92-163ea1cba3cf\secrets.json`, in the flat shape `02-configure.md` shows.

- `backup=true` and the backup holds a `secrets.json`: copy it, then go through it with the user, because folders and database addresses from another PC are probably wrong here.
- Otherwise `source=build`: `dotnet user-secrets set ... --project ShinyBotHunter`. `source=release`: create the folder and file by hand.

Set at least `ROMBaseDirectory`, `BizHawkBaseDirectory`, `SpriteBaseDirectory` (each ending in `/`), `ConnectionStrings:DefaultConnection`, `MongoDbUrl`, and the Discord entries or an empty `DiscordToken`. Never edit `appsettings.json` for the user's values.

- `role=db`: the connection string's host is `localhost` and `MongoDbUrl` is `localhost:27017`.
- `role=remote`: both point at the other PC. `MongoDbUrl` is host and port only, without `mongodb://`.

The dashboard's sprite folder:
- `source=build`: put `spritesRootPath` in `PokemonDashboard\override-config.json`.
- `source=release`: after the installer has run (part 9), in `resources\config.json` inside the installed folder.

The dashboard's `backendUrl` and `apiUrl` stay on `localhost`: on both roles the bot runs on this PC.

### 6. The databases

**`role=db`, `backup=false`**
1. Create an empty PostgreSQL database with the name in the connection string.
2. `CREATE EXTENSION IF NOT EXISTS timescaledb;` in it.
3. Create the tables: `migrate.exe` from the `backend` folder (`release`), or install `dotnet-ef` and run `dotnet ef database update --project ShinyBotHunter` (`build`). Both are in `08-updating.md`.
4. Fill in the Pokémon data, which also downloads the sprites: `ShinyBotHunter.exe --parsepokeapi` from `backend` (`release`), or `dotnet run --project ShinyBotHunter -c Release -- --parsepokeapi` (`build`). It needs MongoDB running and an internet connection.

**`role=db`, `backup=true`**
1. Confirm the target PostgreSQL database and the MongoDB database are empty or absent. If not, stop and ask.
2. Follow "Restore a backup" in `06-your-data.md` exactly: the empty database, the TimescaleDB extension, `timescaledb_pre_restore()`, `pg_restore` without `-j`, `timescaledb_post_restore()`, then `mongorestore`. The user types the PostgreSQL password when asked.
3. Run the check in "Is your database behind?" (`08-updating.md`). If the restored database is missing a migration this version ships, apply it as in step 3 of the fresh setup.
4. Sprites: if the backup holds the sprite folder, copy it into place and run the item pictures step only (`--parseitemsprites`, which does not touch MongoDB). If it does not, run `--parsepokeapi`; tell the user first that it writes the Pokémon reference data to MongoDB again as well as downloading the pictures.

**`role=db`, other PCs will connect**
Only if the user said so. PostgreSQL has to listen on the network and allow the other PC (`listen_addresses` in `postgresql.conf`, a line in `pg_hba.conf`), MongoDB has to bind to more than `127.0.0.1` (`bindIp` in `mongod.cfg`), and Windows Firewall has to allow the two ports from that PC. This is not in the guide. Show the user each change before making it, limit it to the other PC's address, not the whole network, and restart the two services after.

**`role=remote`** (both `backup` values)
Nothing is created, migrated, filled or restored. Do only this:
1. Check the other PC answers on both ports: `Test-NetConnection <host> -Port <port>` for each.
2. If the user wants it and the clients are installed, one read-only check each: the migration list from "Is your database behind?", and a `countDocuments` on `PokemonMetadata`. If the database is missing a migration this version ships, stop: the migration is run on the database PC, by the user's decision, not from here.
3. Sprites must be on this PC, and the only command that downloads them also writes to MongoDB. So copy the sprite folder from the database PC or from the backup, then run `--parseitemsprites` here for anything missing in `Items`. If there is no sprite folder to copy, stop and tell the user; do not run `--parsepokeapi` against the outside database unless they explicitly say to.
4. `backup=true` on a remote PC covers only this PC's own things: ROMs and saves (part 4), `secrets.json` (part 5), the sprite folder, and the two per-PC files in part 8. The database dumps in the backup are not used. Say so.

### 7. Dolphin (Jirachi hunt only, all)

Skip unless the user wants the Wishmaker Jirachi hunt. Set `DolphinBaseDirectory`, `GbaBiosPath` and `ColosseumBonusDiscPath`, then run `Scripts\deploy-dolphin.ps1`; on `source=release` add `-AppSettings` and `-SecretsId` as step 6 of the release section shows.

### 8. Per-PC dashboard files (`backup=true` only)

The bot keeps this PC's themes and open counts windows in `%LOCALAPPDATA%\ShinyBotHunter\appearance.json` and `subscriptions.json`. If the backup holds them and they came from this same PC, copy them back with the bot stopped. If they came from another PC, ask: copying them gives this PC that PC's windows and themes. Without the files the bot starts with defaults.

### 9. Build, first start and check (all)

Before the first start, say back to the user which PostgreSQL host and database and which MongoDB host and database the bot will write to, and wait for their go-ahead. On `role=remote` this is the moment the shared database starts receiving this PC's encounters.

- `source=build`: `dotnet build ShinyBotHunter\ShinyBotHunter.csproj -c Release`; `npm ci` in `PokemonDashboard`; start the bot with `dotnet run --project ShinyBotHunter -c Release` from the repository folder; then `npm run build` and `npm run start` in `PokemonDashboard`.
- `source=release`: start `ShinyBotHunter.exe` from the `backend` folder (it reads its data from that folder); run the dashboard installer and start **Pokemon Dashboard** from the Start menu.

Start the bot in a terminal the user can see and type into: it is stopped by typing `end` in its window.

It worked when:
- the bot's window shows `Scanned N ROM(s) in <ROM folder>.` with the right N, and no line about a database it cannot reach;
- the dashboard opens the **Admin** and **Recent Encounters** windows;
- on **Bot Control**, the game list of a hunt shows the user's ROMs;
- `backup=true` on `role=db`, or any `role=remote`: the milestones and counts the user expects are there.

Do not start a hunt. That is the user's.

## Finish

Report, briefly: what was installed and where; where the settings file is; which databases this PC uses; what was restored and from where; anything skipped, and why; anything that did not give its expected result. If `role=db` and other PCs will connect, remind the user that each remote PC needs its own setup with `role=remote`. Mention `08-updating.md` for later updates: the connector is reinstalled after every update.
