<!-- Derived from: the repository's git tags (v0.1.0 at 123b4c4, tagged 2026-10-19), ShinyBotHunter/Migrations/* (which migration each version carries, from `git ls-tree v0.1.0 ShinyBotHunter/Migrations/` against main), docs/guide/08-updating.md, the owner's answer of 2026-10-27 (v0.1.1 is tagged on the merge of the guide to main, 2026-10-27), the owner's request of 2026-11-17 (v0.1.2 is tagged after the merge of Ruby and Sapphire navigation and training, #474; `git diff --name-status v0.1.1 main -- ShinyBotHunter/Migrations` is empty), the owner's request of 2026-11-19 (v0.1.2 is tagged on the merge of appearance per PC, #483, in place of the tag of 2026-11-18), the owner's request of 2026-11-21 (v0.1.3 is tagged after the merge of the navigator's sign fix, #503; `git diff --name-status v0.1.2 main -- ShinyBotHunter/Migrations` is empty), the owner's request of 2026-11-30 (v0.1.4 is tagged after the merges of hunt plans and the milestone builder, #611, and of Ruby and Sapphire Pickup, #506; `git diff --name-status v0.1.3 main -- ShinyBotHunter/Migrations` is empty), the owner's request of 2026-12-01 (v0.1.5 is tagged after the merge of the Ruby and Sapphire species table, #713; `git diff --name-status v0.1.4 main -- ShinyBotHunter/Migrations` is empty), the owner's request of 2026-12-06 (v0.1.6 is tagged after the merges of static encounters, #727, headbutt shares, #735, subscriptions per PC, #740, and the phase count that holds after a shiny, #745; `git diff --name-status v0.1.5 main -- ShinyBotHunter/Migrations` is empty and `dotnet ef migrations has-pending-model-changes` reports no change; v0.1.7, asked for by the owner on 2026-12-06, is tagged after the merges of the missed count that waits for the catch check, #753, the release build fixes, #756, and the phase progress query that timed out, #757; `git diff --name-status v0.1.6 main -- ShinyBotHunter/Migrations` is empty and nothing under `ShinyBotHunter/Persistence/PostgreSQL` changed; v0.1.8, asked for by the owner on 2026-12-07, is tagged after the merge of the Recent Encounters windows per stream, #767; `git diff --name-status v0.1.7 main -- ShinyBotHunter/Migrations` is empty and nothing under `ShinyBotHunter/Persistence/PostgreSQL` changed), docs/guide/01-install.md (Install from a release) -->
# Versions

Part of the [ShinyBotHunter guide](README.md)

This page lists the bot's versions and says, for each one, whether your encounter database needs a migration. How to run a migration is on [Updating and versions](08-updating.md#is-a-database-migration-needed).

## Which version are you on?

1. Open a terminal in the repository folder and run:

   ```
   git describe --tags
   ```

**Expected result:** the version, for example `v0.1.0`. If it prints something like `v0.1.0-12-gabc1234`, you are 12 changes past `v0.1.0` and on the way to the next version.

**Installed from a release?** There is no repository folder. Your version is in the name of the zip you unzipped, `ShinyBotHunter-<version>-win-x64.zip`, and of the installer you ran; see [Install from a release](01-install.md#install-from-a-release-instead-of-building).

## Which versions are there?

| Version | Released | Database migration needed? | What to do |
|---|---|---|---|
| v0.1.0 | 2026-10-19 | Yes. It carries the two migrations that create the `encounters` table and set its column sizes. | On a new PC, after [Install](01-install.md), run the migration before starting the bot for the first time. |
| v0.1.1 | 2026-10-27 | Yes. It adds the migration that puts an index on the `encounters` table. | After [updating](08-updating.md#how-do-i-update-the-bot) to it, run the migration before starting the bot. |
| v0.1.2 | 2026-11-19 | No. It brings no new migration. | [Update](08-updating.md#how-do-i-update-the-bot) and start the bot. From this version the dashboard's themes are saved on each bot's own PC; on its first start the bot copies the themes you had. |
| v0.1.3 | 2026-11-21 | No. It brings no new migration. | [Update](08-updating.md#how-do-i-update-the-bot) and start the bot. It fixes a HeartGold and SoulSilver hunt stopping when the walk back from a Pokémon Center opens a town sign (seen on Route 32). |
| v0.1.4 | 2026-11-30 | No. It brings no new migration. | [Update](08-updating.md#how-do-i-update-the-bot) and start the bot. It adds milestones made from the game's own data, hunt plans, and Pickup hunts in Ruby and Sapphire. |
| v0.1.5 | 2026-12-01 | No. It brings no new migration. | [Update](08-updating.md#how-do-i-update-the-bot) and start the bot. It fixes Ruby and Sapphire encounters being recorded as the wrong Pokémon for most Hoenn species (a Wingull recorded as Masquerain). Encounters recorded before the update are not corrected. |
| v0.1.6 | 2026-12-06 | No. It brings no new migration. | [Update](08-updating.md#how-do-i-update-the-bot) and start the bot. It adds one **Static Encounter** action for HeartGold and SoulSilver, encounter shares on a headbutt milestone's counts window, and a **Phase** number that keeps the finished phase's length after a shiny until you press Run or Resume. From this version the counts windows you have open are saved on each bot's own PC; on its first start the bot copies the ones you had, so on a second PC close the windows that belong to the other one. |
| v0.1.7 | 2026-12-06 | No. It brings no new migration. | [Update](08-updating.md#how-do-i-update-the-bot) and start the bot. It fixes the phase counts not loading on a large encounter database, where v0.1.6's count query timed out. It fixes an install from the release files: the bot now listens on ports 5000 and 5001 by itself, so the dashboard connects, and `deploy-apihawk.ps1` installs the connector from the zip without building. If you start the bot with an `ASPNETCORE_URLS` variable to work around this, remove it. The bot listens on every network address of the PC, so Windows Firewall may ask once whether to allow it. On a counts window, a shiny no longer shows as missed while it is still waiting to be caught; it counts as missed only once the bot has checked for the catch on Resume. |
| v0.1.8 | 2026-12-07 | No. It brings no new migration. | [Update](08-updating.md#how-do-i-update-the-bot) the bot and the dashboard together, and start the bot. The Recent Encounters window now shows every game set together, newest first, instead of whichever set pushed last. In **Dashboard Config** you can add named Recent Encounters windows, each for the game sets you pick and each with its own fixed window title for OBS; see [the dashboard page](03-dashboard.md). The Recent Encounters window now opens once the dashboard is connected to the bot, not at dashboard start. A v0.1.7 dashboard does not show the recent list of a v0.1.8 bot, so update both. |

A version needs a migration when it brings a new file under the bot's `ShinyBotHunter\Migrations` folder. [Is your database behind?](08-updating.md#is-your-database-behind) shows how to check which migrations your database has already had.

Next: [Back to the guide](README.md)
