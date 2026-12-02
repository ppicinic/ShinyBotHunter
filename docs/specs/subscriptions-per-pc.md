# Spec: dashboard subscriptions and the recent count per PC

Status: Approved by the owner on 2026-12-01 ("Approve, go ahead"). Both tasks built on `feature/subscriptions-per-pc` (#736, PR #738; #737, PR #739); the end-of-feature QA passed on 2026-12-02 (see Evidence). The two-PC check by hand is still owed. Not merged to main. Read "As built" first.
Last updated: 2026-12-02
Owner: Phil
Related: issue #729, [appearance per PC](appearance-per-pc.md) (the same move for `appearance`, epic #478; its Open question 2 is this spec), [the dashboard guide page](../guide/03-dashboard.md), [storage decision](../decisions/global.md)

## Summary

The owner, 2026-12-01: "the active subscriptions has a bug. its not massive, but on start its got the subscriptions, not the PCs subscriptions."

Two bots on two PCs can point at the same MongoDB. The dashboard's subscriptions (which counts windows are open) and the recent-encounter count are one shared MongoDB document, loaded once at start and saved whole on every change. So a PC starts with whatever set was saved last, by either PC, and each PC's subscribe or unsubscribe writes its whole set over the other's.

This spec moves the subscriptions and the recent count out of MongoDB into a JSON file on the bot's own PC, next to `appearance.json`, with a one-time copy of the shared set so no PC loses its windows on the update.

## How it behaves today (read from the code, 2026-12-01)

- `MongoDashboardConfigDao` saves `GamePhases` and `RecentEncounterCount` as one document, `_id` `dashboard`, in `DashboardConfig`. Nothing in the key names the PC.
- `AdminService.InitAsync` loads it once at start; the bot never reads it again.
- `SubscribeGamePhaseAsync`, `UnsubscribeGamePhaseAsync`, `FollowHuntAsync` and `UpdateRecentEncounterCount` each save the bot's whole in-memory set over the document.
- `appearance` already lives in `%LOCALAPPDATA%\ShinyBotHunter\appearance.json` (`AppearanceFile`), since #478.

## Goals

- G1: each PC keeps and loads its own subscriptions and recent count, whatever database its bot points at.
- G2: the bot still owns them and pushes them to its dashboards. The dashboard does not change.
- G3: the bot no longer writes the `DashboardConfig` document.

## Non-goals

- Live sync of anything between bots.
- Any change to the dashboard, the SignalR push, the subscribe and unsubscribe endpoints, or what Active Subscriptions shows.
- A setting for where the file goes.
- Removing the old document from MongoDB (see SP-6).

## Requirements

| ID | Requirement | Verified by |
|---|---|---|
| SP-1 | The subscriptions and the recent count are saved to and loaded from one JSON file on the bot's PC: `%LOCALAPPDATA%\ShinyBotHunter\subscriptions.json`. It holds exactly what the document holds today: each subscription's game, milestone, game file and follows-the-hunt mark, and the count. | Unit test: round trip through the file's text, with a fixed subscription, one with no game file and one that follows the hunt. |
| SP-2 | Subscribe, unsubscribe, a follows-the-hunt window changing its milestone, and a change of the recent count write that file and nothing else. A change to `appearance` writes `appearance.json` and nothing else, as today. | Unit test with the saves as seams. |
| SP-3 | No file at start, and a `DashboardConfig` document in MongoDB: its subscriptions and count are used and written to the file once. From then on the document is not read for them. | Unit test: no file plus a document gives that set and one file save; with a file, the document's set is not used. |
| SP-4 | No file and no document: no subscriptions and the default count, as a new install is today. | Unit test. |
| SP-5 | A file that cannot be read (hand-edited, cut short, a null where a value belongs): a warning is logged with the path and the error, the bot starts with no subscriptions and the default count, and the file is left as it is until the next change overwrites it. It is not refilled from the MongoDB document. | Unit test. |
| SP-6 | The bot never writes the `DashboardConfig` document again; `MongoDashboardConfigDao.SaveAsync` is deleted. The document stays in MongoDB as it was at the update, so a PC that updates later still gets the copy (SP-3). | Review; unit test that no mutator calls a MongoDB save. |
| SP-7 | The pushed `DashboardConfig` is unchanged: subscriptions, recent count and `appearance` in one object. | The dashboard builds and its tests pass untouched; QA `dashboard-alive`. |
| SP-8 | The older document's `appearance` copy (appearance-per-pc FR-8) keeps working as it does today. | The existing tests pass. |

## Design

`AdminService` already takes its storage as functions. Today it has a shared pair (MongoDB) and an appearance pair (the file). After this change:

- the **shared save** is replaced by the subscriptions file's save; the mutators that call it today call the file instead, through the same `saveGate`, after the push;
- the **shared load** stays, used only at start for the two one-time copies (SP-3, SP-8);
- a small class in `Persistence/` reads and writes `subscriptions.json` with the same JSON options as `AppearanceFile`. Whether it is a second class or `AppearanceFile` made to hold both files is the planner's call under the "three call sites" rule; two files of two shapes is not yet three.

Concurrency: no new shared field. The set stays under `gamePhasesLock`; the file is touched only inside `saveGate` and once at start before the host runs.

### A window that follows the hunt

A follows-the-hunt subscription names a game file, and the bot moves it to whatever milestone that file hunts. Each bot only does that for the game files it runs, and after this change only in its own PC's file, so one PC's hunt no longer changes or removes the other PC's window. Two PCs with a ROM copy of the same name each keep their own window for it.

### Themes per window

`appearance.json` keeps a theme per window, keyed by the subscription. That is unchanged: a theme for a window this PC is not subscribed to shows greyed with Remove, as today.

### The two-stores rule

As for `appearance.json`: one PC's settings, a few hundred bytes, read once and written on a click. Configuration, not a store. The dated section in [decisions/global.md](../decisions/global.md) from #478 gets a line that the subscriptions and the count joined it.

### New things

- One file on disk, `%LOCALAPPDATA%\ShinyBotHunter\subscriptions.json`, in the folder the bot already creates.
- At most one small class for it. No package, interface, project or config key.

### Deleted

- `MongoDashboardConfigDao.SaveAsync` and `ToDocument`, and their tests.

## What you will see on the update

- **First start on each PC:** the same windows as before the update (the shared set, copied once). Remove the ones that belong to the other PC; from then on each PC's list is its own.
- **The other PC is not affected by what you remove or add.**
- **Deleting `subscriptions.json`:** the PC takes the copy from the old MongoDB document again, which is the set as it was at the update.

## Docs to update in the PR

- [The dashboard guide](../guide/03-dashboard.md), "Watch the counts": subscriptions are per PC; where the file is; what deleting it does.
- [system-overview](../architecture/system-overview.md): the SignalR paragraph and the MongoDB row.
- [appearance-per-pc](appearance-per-pc.md): a changelog line that its Open question 2 is answered here.
- [decisions/global.md](../decisions/global.md): the line above.
- [Updating](../guide/08-updating.md) and [Versions](../guide/09-versions.md) when a version carries this.

## QA

| Scenario | What it shows |
|---|---|
| `dashboard-alive` (existing) | Subscriptions still open their windows, survive a backend restart and are removed by its reset. This scenario failed once on 2026-12-01 (a counts window still open after its reset step) and was not looked into; the build starts by finding out why, since it is this feature's only scenario. |
| By hand, once, on the two PCs | Different subscriptions on each; restart both bots; each PC still has its own. |

QA runs on the dev PC, so it reads and writes the dev PC's `subscriptions.json`, as it reads and writes the dev database's document today. The scenarios' teardowns remove the subscriptions they add; a run that is killed can leave one behind in the owner's own list, as it can today.

## Suggested task split

One task, size S to M: `AdminService.cs`, `MongoDashboardConfigDao.cs`, the file class, `Startup.cs`, `AdminServiceTests.cs` and the DAO's tests, and the docs above. No dashboard file.

## Defaults chosen here, for the owner to correct

1. **A file, not a MongoDB document per PC.** It follows `appearance.json` and the owner's 2026-11-18 "on the bot side but preferably not on the mongodb database".
2. **The one-time copy** (SP-3), so no PC starts the update with every window gone.
3. **The recent count moves too.** It is in the same document and has the same overwrite.
4. **The old document is left in MongoDB**, unwritten, so the PC that updates second still gets the copy. Nothing deletes it.

## As built, 2026-12-01

- **The backend (#736, PR #738).** `SubscriptionsFile` (`ShinyBotHunter/Persistence/SubscriptionsFile.cs`) loads and saves `%LOCALAPPDATA%\ShinyBotHunter\subscriptions.json` with `AppearanceFile`'s JSON options, copied: web naming, indented, nullable annotations respected, enums as names. It writes only the subscriptions and the count:

  ```json
  {
    "gamePhases": [
      { "game": "HGSS", "phase": "Johto Starters", "gameFileName": null, "followsHunt": false },
      { "game": "RS", "phase": "Route 101", "gameFileName": "Ruby", "followsHunt": true }
    ],
    "recentEncounterCount": 25
  }
  ```

  No file loads as null. A file that cannot be read (a JSON error, a top-level `null`, no `gamePhases`, a null element, a subscription with no or a null `phase`) logs a warning with the path and loads as no subscriptions and count 10; the file is left as it is.
- `AdminService` takes the subscriptions file's load and save in place of the MongoDB save; subscribe, unsubscribe, a follows-the-hunt move and the count save to it through `saveGate`, after the push. `InitAsync` reads the `DashboardConfig` document, then `appearance.json`, then `subscriptions.json`; each file that is missing takes the document's copy, the set and the count are applied under `gamePhasesLock`, and then the appearance copy and the subscriptions copy are each written once. The two copies are independent of each other.
- `MongoDashboardConfigDao.SaveAsync` and `ToDocument` are deleted; `LoadAsync` and `FromDocument` stay for the copies. `Startup` registers `SubscriptionsFile`.
- **QA (#737).** The frame's teardown (`milestones.ts`) removes the run's subscriptions from `subscriptions.json`, after the backend's tree is killed, with the same match as before (fixed cards by game, milestone and game file; follows-the-hunt cards by game file, on this run's copies only), and writes the rest of the file back as it was. It no longer runs `mongosh` for subscriptions. `dashboard-alive` copies `subscriptions.json` aside before the backend starts and, once the backend has stopped, puts it back byte for byte, or removes it when there was none.
- New: one class, one file on disk. No package, interface, project, config key or folder. No file under `PokemonDashboard/` changed.

## What diverged

1. **Two tasks, not one.** The plan for one task came to 14 files, over the tripwire, so the orchestrator split it: #736 the backend and its tests, #737 the QA code and every doc edit.
2. **Files the spec did not list.** `HeadbuttAvailabilityTests.cs`, `HuntPlanRunTests.cs` and `StaticEncounterRunTests.cs` each got one inserted constructor argument for the new load seam (#736). `ShinyBotHunter.Qa/dashboard/milestones.ts` and `dashboard-alive.spec.ts` changed (#737), because the teardown pulled subscriptions from the document and would have left every run's subscriptions in the PC's file.
3. **A member missing from a hand-edited file is not "cannot be read"** (#736, Q4). A missing `game` loads as HGSS, a missing `recentEncounterCount` as 0, a missing `followsHunt` as false and a missing `gameFileName` as null. The bot always writes every member, so only a hand-edit that deletes one gets here. SP-5's nulls are caught.
4. **The 2026-12-01 `dashboard-alive` failure**, read from the code and confirmed by the passing run of 2026-12-02: its reset unsubscribed each pushed subscription without `followsHunt`, so the dev PC's follows-the-hunt card was matched as a fixed card, stayed, and kept its counts window open. The reset now passes `followsHunt`.
5. **`dashboard-alive` now keeps the PC's subscriptions.** Before, its reset removed every subscription on the dev PC and its `finally` removed only its own two, so each run lost the owner's windows. It now puts `subscriptions.json` back after the run, which also keeps the recent count; its two unsubscribe calls in `finally` are gone.
6. **SP-4 has no test of its own**: the existing `DefaultsBeforeAnyChange` already asserts that no file and no document give no subscriptions, count 10 and no save.
7. **`[BsonIgnoreIfDefault]` on `GamePhase.followsHunt` stays**, though nothing writes a `GamePhase` to MongoDB now: it still describes how an old document's card reads.

## Evidence

End-of-feature QA on the feature tip `c161579`, 2026-12-02, on the dev PC against the dev database. Run folders are under `ShinyBotHunter.Qa/dashboard/qa-runs/` and are not committed.

| Scenario | Result | Run folder | What it showed |
|---|---|---|---|
| `dashboard-alive` | Pass, 2.5 min | `20261202-184700-dashboard-alive` | The reset step that failed on 2026-12-01 passes; subscriptions open their windows and are back after the restarts; `subscriptions.json` was put back as found (327 bytes). |
| `hgss-plan-ending` (`end`) | Pass, 0.8 min | `20261202-184932-hgss-route33-dashboard` | The frame's teardown removed the run's follows-the-hunt subscription (`QA Done` on `HG-Ending`) from `subscriptions.json`. |

Not shown by a run: the one-time copy from the MongoDB document on a PC with no file (covered by the backend tests only), and the two-PC check, which is by hand on the owner's machines and has not been done.

A first `dashboard-alive` run on 2026-12-01 was stopped partway on the owner's word, before its restore step; it left the dev PC's `subscriptions.json` holding its two test windows, which the passing run then kept as the state it found.

## Open questions

None beyond the four defaults.

## Changelog

- 2026-12-01: drafted from issue #729 on the owner's "Start 729".
- 2026-12-01: approved by the owner with the go-ahead to build.
- 2026-12-01: built on the feature branch (#736, PR #738; #737); As built and What diverged added. End-of-feature QA not run yet.
- 2026-12-02: end-of-feature QA passed (`dashboard-alive`, `hgss-plan-ending` end); Evidence added.
