# Spec: Recent Encounters windows per stream

Status: Approved by the owner on 2026-12-07 ("Can we merge the recent encounters spec"). Both sides are built: the bot in #761, the dashboard in #762. QA passed on the feature tip on 2026-12-07 (see Evidence). The owner answered both open questions on 2026-12-07: this spec's reading stands.
Last updated: 2026-12-07
Owner: Phil
Related: [subscriptions per PC](subscriptions-per-pc.md) (where the new setting is saved), [Pickup items windows](pickup-items-dashboard.md) (the model for one window per name), [the dashboard guide page](../guide/03-dashboard.md)

## Summary

The owner streams more than one hunt at a time, for example an HGSS stream and a Ruby and Sapphire stream. Each stream needs its own Recent Encounters window, and OBS must find each one by a title that never changes.

Today there is one Recent Encounters window. Its title is fixed, and it shows whichever game set pushed last, so two game sets hunting at once overwrite each other's list.

This spec keeps that one window as the default and makes it show every game set together. It adds named Recent Encounters windows, set up in Dashboard Config, each showing the game sets the owner picks.

The owner's words, 2026-12-07:

- "Theyd need unique but consistent titles for obs to always correctly match."
- "id want the recent encounters to be per a set of games. Hgss stream vs the ruby sapphire stream"
- "The title should be the title that obs sees. The visual one humans sees stays the same for both."
- "im wondering long term if its better to have it be configurable to be by game type. As dppt might be one stream but possibly two flavors."
- "Default is one recent encounters with everything"

## Words

- **Game set**: what the code calls a `GameFlavor`. Today `HGSS` and `RS`.
- **Window title**: the operating system's title of the window. OBS matches on it. Viewers do not see it, because the window has no frame.
- **Card header**: the text drawn at the top of the card. Viewers see it.

## How it behaves today (read from the code, 2026-12-07)

- The bot keeps the last 20 encounters per game set (`GameEncounterCache.LatestEncounters`). An entry does not say when it was recorded or which save file it came from.
- Every encounter push to the dashboard carries the whole list of one game set, and names that set.
- The dashboard keeps one list. Each push replaces it (`AppContext.tsx`, `setRecentEncounters`). With two game sets hunting, the list flips between them.
- The dashboard only receives pushes for game sets that have a counts window subscribed.
- There is one window, named `recent`, opened at start when `cards.recentPokemonCard.enabled` is true. Its title, `Pokemon Dashboard — Recent Encounters`, is set in `windowManager.ts` and again in `RecentWindow.tsx`.
- The window's position, size and theme are saved under the name `recent`.

## Goals

- G1: with nothing set up, one Recent Encounters window shows the encounters of every game set, newest first.
- G2: the owner can add named windows, each showing one or more game sets.
- G3: each window's title is fixed by its name, so an OBS source keeps matching across restarts and hunts.
- G4: every window's card header reads the same.

## Non-goals

- A window per save file. The owner asked for game sets.
- A different recent count per window. One count applies to all.
- Encounters of a game set that has no counts window subscribed. That limit is kept as it is.
- Keeping the list across a bot restart. It starts empty, as today.
- Any change to what a row shows.

## Requirements

| ID | Requirement | Verified by |
|---|---|---|
| RW-1 | With no named window set up, one Recent Encounters window opens, as today: name `recent`, title `Pokemon Dashboard — Recent Encounters`, and its saved position, size and theme still apply. | Dashboard test on the window list; QA: the existing OBS source still matches. |
| RW-2 | That window shows the encounters of every game set the dashboard receives, in the order the bot recorded them, newest first, cut to the recent count. A push from one game set does not remove another set's rows. | Dashboard unit test on the merge with two game sets. |
| RW-3 | Dashboard Config has a list of named Recent Encounters windows. Each entry is a name and one or more game sets. The owner can add, change and remove entries. | Dashboard test; QA by hand. |
| RW-4 | A name is not empty after trimming and is unique among the entries, ignoring case. The game sets are ones the bot knows. The bot refuses anything else with a 400 that says which rule broke. | Bot unit tests. |
| RW-5 | Each named window has the title `Pokemon Dashboard — Recent Encounters: <name>`. The title depends on the name only. | Dashboard unit test on the title function; QA: OBS matches after a restart. |
| RW-6 | A named window shows only the encounters of its game sets, merged and cut as in RW-2. | Dashboard unit test. |
| RW-7 | The card header of every Recent Encounters window reads `Recent Encounters`. | Dashboard test. |
| RW-8 | When at least one named window is set up, the default window of RW-1 does not open. When the last one is removed, it opens again. See Open question 1. | Dashboard test on the window list. |
| RW-9 | A named window's position, size and theme are saved under its name and come back at the next start. Each open Recent Encounters window has a row in the theme list. | Dashboard test; QA by hand. |
| RW-10 | The list of named windows is saved in `subscriptions.json` on the bot's PC and pushed in the dashboard config. A file written before this change loads as "no named windows". | Bot unit test: round trip, and an old file. |
| RW-11 | Each entry in a pushed recent list carries a running number, given by the bot when it records the encounter, rising across all game sets. The number is not saved to a database. | Bot unit test: two game sets recorded in turn give rising numbers. |
| RW-12 | The guide page says how to set up the windows and how to point OBS at them. | Review. |

## Design

### The order across game sets (bot)

Two lists with no time on their entries cannot be merged in order. So the bot gives each recorded encounter a running number, one counter for all game sets, and sends it with each entry of the recent list.

The counter is a field on the persistence service. Only the persistence consumer loop writes it, the same loop that fills `LatestEncounters` today, so it needs no lock. It starts at zero when the bot starts, which is fine because the lists start empty then too.

Where the number rides (a field on the entry, or a small pair of entry and number) is the planner's call. It must not add a column or a field to anything saved in Postgres or MongoDB.

### The setting (bot)

`DashboardConfig` gains a list of named windows: name and game sets. It is saved and loaded by `SubscriptionsFile` with the subscriptions and the recent count, and pushed with them. One new endpoint on `AdminController` takes the whole list and replaces it, like the recent count's endpoint does for the count. The checks of RW-4 are made there.

Concurrency: the list joins the fields that `AdminService`'s existing lock guards. No new lock.

### The lists (dashboard)

The dashboard keeps the latest list per game set, instead of one list. A push replaces only its own set's list. A window's rows are the lists of its game sets merged by the running number, newest first, cut to the recent count. The default window merges every set.

### The windows (dashboard)

`windowManager.ts` already opens and closes the Pickup windows from a list of names. The Recent Encounters windows follow the same pattern, from the pushed list:

- the default window keeps the name `recent`;
- a named window's name is `recent:<name>`, with the name encoded as the other window names are;
- a window the owner closed by hand stays closed until the dashboard restarts or the entry changes, as the counts windows do.

`RecentWindow.tsx` sets the document title, which is what the window title ends up as. It reads the name from the window's query and sets the title of RW-5.

### Renaming

A rename is a new window to the dashboard and to OBS: the old title is gone, and the saved position and theme stay under the old name. The theme list already shows a theme for a window that is no longer open, greyed with Remove. The guide says to re-pick the window in OBS after a rename.

## What is added and deleted

- Added: one field on `DashboardConfig` and in `subscriptions.json`; one endpoint; one field on the pushed recent entries; a section in the Dashboard Config tab.
- No new package, project, interface, config key in `appsettings.json` or `config.json`, or folder.
- Deleted: the single recent list in `AppContext.tsx`.

## Size

About five bot files and ten dashboard files, plus the guide page. That is past the ten-file tripwire for one task, so it is a small feature: one bot task (RW-4, RW-10, RW-11) and one dashboard task (the rest), with disjoint file lists.

## As built (bot side)

Built in #761. What the dashboard task (#762) builds on:

- **Route.** `POST /api/updateRecentEncounterWindows` on `AdminController`. The body is the whole list as a bare JSON array, and it replaces the list; `[]` removes every named window.

  ```json
  [ { "name": "HGSS stream", "games": ["HGSS"] },
    { "name": "RS stream",   "games": ["RS"] } ]
  ```

  200 with no body when the list is taken: the bot pushes `ReceiveDashboardConfig` once, then saves `subscriptions.json`. Names are saved and pushed trimmed. A game set may be in two windows.
- **400.** A plain-text message, and nothing changes, is pushed or is saved. The first check that fails gives the message:
  1. `A Recent Encounters window needs a name.` (null or blank after trimming)
  2. `Two Recent Encounters windows are named '<name>'; names must differ, ignoring case.`
  3. `The Recent Encounters window '<name>' needs at least one game set.` (`games` missing or empty)
  4. `The Recent Encounters window '<name>' has a game set the bot does not know: <value>.` (a number that is not a `GameFlavor`)

  A game set name the bot does not have (`"DPPT"`) fails JSON binding before the action runs, and `[ApiController]`'s automatic 400 answers: a ProblemDetails whose error names the path, such as `$[0].games[0]`. There is no second request type for it; the dashboard sends only names the bot gave it.
- **`recentWindows`.** Always present in the pushed config, `[]` when none is set up: `"recentWindows": [ { "name": "HGSS stream", "games": ["HGSS"] } ]`, game sets as `GameFlavor` names. `subscriptions.json` holds the same member with the same shape; a file without it loads as `[]`.
- **Recent entries.** On `RecieveEncounters` and on the REST initial fill alike, the response names its game set, `"game": "HGSS"`, and each element of `latestEncounters` is a pair, newest first, at most 20 per game set: `{ "number": 42, "pokemon": { ...the PokemonData fields... } }`. `number` is an integer that rises across all game sets, from 1 for the first encounter recorded after the bot starts. It is not saved.

## As built (dashboard side)

Built in #762, on the bot side above.

- **Names and titles.** `windowContracts.ts` has `recentWindowName(name)` (`recent` for the default, `''`; `recent:<encoded name>` for a named window), `recentWindowTitle(name)` (RW-1, RW-5) and `recentWindowsToOpen(windows)` (`['']` with no named window, else the names, RW-8). Main and the renderer both use them, so the `BrowserWindow` title, `document.title` and the Window Layout tab agree.
- **Windows.** `windowManager.syncRecentWindows` runs on every `ReceiveDashboardConfig`, beside `syncPhaseWindows`, while `cards.recentPokemonCard.enabled`. It closes the Recent Encounters windows no longer wanted and opens the rest. A window closed by hand stays closed (`closedRecentByUser`) until its name leaves the list (removed or renamed) or the dashboard restarts; a change of game sets alone does not reopen it. `bootstrapWindows` no longer opens `recent` at start, so **no Recent Encounters window is open until the dashboard is connected to the bot**.
- **Lists.** `AppContext` keeps `recentByGame`, the latest list per game set, keyed by the response's `game`, on the push and on the REST fill. `mergeRecent(byGame, games, count)` gives a window's rows: its game sets' lists merged by `number`, newest first, cut to the recent count; `null` is every game set (the default window). The lists are cleared when the connection leaves `connected`, because the bot's running number starts again at 1 after a restart. The count of the counts windows still comes from the phase match in `signalRClient.ts`, unchanged.
- **Card.** `RecentPokemonCard` takes the rows as a prop and keys them by `number`. Its header is the literal `Recent Encounters` on every window (RW-7). `encounterKeys`, the PID de-duplication, is gone.
- **Dashboard Config.** A **Recent Encounters Windows** section: per entry a name, a checkbox per game set from `GET /api/metadata`, and **Remove**; **Add window**; **Save** posts the whole list with `apiClient.updateRecentEncounterWindows`. A refusal shows the response body as the bot words it. The dashboard checks nothing itself (RW-4 is the bot's).
- **Themes.** `windowNameFromSearch` gives a named window its own name, so its theme is saved under it (RW-9). The Appearance rows list the Recent Encounters windows that are open, from main's window list; `windowLabel` labels one `Recent Encounters: <name>`.

## Evidence

QA scenario `recent-windows` (#764, `ShinyBotHunter.Qa/dashboard/recent-windows.spec.ts`), run on this PC on 2026-12-07 against the real dashboard, the bot and two emulators (an RS bot on Route 101 and an HGSS bot on Route 29 hunting at once), local databases. Run folder `qa-runs/20261207-173357-hgss-route33-dashboard`, 1 passed in 2.2 minutes.

- **Default window, both sets in order (RW-1, RW-2).** With no named window, the one window listed running numbers 7 to 1, HGSS and RS rows interleaved as the bot recorded them, equal to both sets' `phaseinfo` lists merged by number.
- **Named windows (RW-3, RW-6, RW-7, RW-8).** After Dashboard Config saved `QA RW HGSS` and `QA RW RS`, the default window closed; the first showed numbers 7, 4, 2 (HGSS only), the second 6, 5, 3, 1 (RS only). Removing both entries brought the default window back.
- **The title OBS sees (RW-5).** Read from Windows with EnumWindows on the dashboard's main process, not from the page: exactly `Pokemon Dashboard — Recent Encounters: QA RW HGSS` and `Pokemon Dashboard — Recent Encounters: QA RW RS`. The `BrowserWindow` title and the page title were the same string, so the question of which of the two places wins does not change what OBS sees. OBS itself was not started.
- **Across a dashboard restart (RW-5, RW-9).** With both bots still hunting, the dashboard was closed and started again: the same two OS titles, the default window not back, the moved `QA RW RS` window at its saved bounds, and the rows filled again.
- **Refusal (RW-4).** A third entry `qa rw hgss` was refused with the bot's sentence and changed neither `subscriptions.json` nor the titles.
- Not covered by the run: a theme per named window (RW-9's theme part, unit tests only), and a game set in two named windows.

## Open questions (answered)

1. **RW-8, the default window when named windows exist.** This spec hides it, on the reading that a second stream's operator does not want a third window reopening at every start. The other choice is to keep it open always, and let the owner close it. Which? **Answered 2026-12-07: "the open questions, the assumptions were correct."** The default window stays hidden while a named window exists.
2. **A game set in two windows.** Nothing stops `HGSS` being in two named windows. This spec allows it. Say so if it should be refused. **Answered 2026-12-07: "the open questions, the assumptions were correct."** A game set may be in two named windows.
