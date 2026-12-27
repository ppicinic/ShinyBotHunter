# Spec: add Pickup items windows per game file

Status: Implemented on `feature/pickup-windows-port` (epic #331), QA passed on 2026-12-27; not yet on `main`. It was first built on 2026-11-11, but its PR (#344) merged into `feature/dashboard-animation-cost` 21 seconds after that branch had merged to `main`, so none of it is on `main`.
Last updated: 2026-12-27
Owner: Phil
Related: [Pickup items dashboard](pickup-items-dashboard.md) (the windows this changes), [Livelier dashboard](dashboard-alive.md) (the saved dashboard config this reuses), [the dashboard guide page](../guide/03-dashboard.md), [feature workflow](feature-workflow.md)

## Summary

Pickup items windows are added the way counts windows are: pick a game file in the Admin window and click Add. The window opens at once, is listed with a Remove, and is saved with the rest of the dashboard config, so it comes back after a restart of the dashboard or the bot. The `Pickup items windows` checkbox goes away. The window itself is pared down to the item pictures with their counts: no total line.

## Why

Today one checkbox turns the windows on. It is unticked at every dashboard start, and ticking it opens nothing until the bot has taken its first item on a game file, with no sign that it worked (owner, 2026-11-10: "this isn't intuitive to wait", "there needs to be a better way to add the pickup cards").

## Goals

- G1: the operator adds a Pickup items window for a game file and sees it straight away, before any item is taken.
- G2: the added windows survive a dashboard restart and a bot restart.
- G3: one way to do it. The checkbox and its code are deleted, not kept beside the new list.
- G4: the window shows only the item pictures and their counts (owner, 2026-11-10).

## Non-goals

- Any change to the tally: it still lives in the bot's memory, keeps adding across hunts and starts from zero when the bot restarts.
- Opening a window by itself when a Pickup hunt starts. A window exists because the operator added it.
- A change to the order of the items or to how many fit in a row.

## Requirements

| ID | Requirement | Priority | Acceptance |
|---|---|---|---|
| FR-1 | The saved dashboard config gains the list of game files that have a Pickup items window (`pickupGameFiles`, game file handles, no duplicates). It is saved in `subscriptions.json` on the bot's PC, beside the subscriptions and the Recent Encounters windows, and pushed in `ReceiveDashboardConfig` with the rest. A file, or an old shared Mongo document, without the field loads as an empty list. | Must | Unit test: add, add again (no duplicate), remove; a `subscriptions.json` and an old Mongo document saved before this change each load with an empty list. |
| FR-2 | Two endpoints beside the subscription ones: add a game file to the list, remove one. Each saves and pushes the config, as subscribing does. Adding a handle the bot does not know is a 400. | Must | Unit tests on the service and the 400. |
| FR-3 | Admin window, Dashboard Config tab: the `Pickup Items Windows` section becomes a list of the added game files, each with a Remove, and an add row with the game-file selector the subscription row already uses and an Add button. Game files already added are not offered again. | Must | QA: Add shows the entry and opens the window; Remove closes it and drops the entry. |
| FR-4 | The dashboard opens one Pickup items window per game file in the pushed list and closes a window whose game file left it. The list, not the tally, decides which windows exist. | Must | QA: a window opens for a game file with no items taken. |
| FR-5 | A window with no tally shows the game file in its header and `No items yet`, as it does today for a missing tally; the milestone appears in the header with the first item. The window still loads the current tally when it opens and updates on each push. | Must | QA: the empty window, then the same window after a take. |
| FR-6 | A window closed by hand behaves as a counts window closed by hand does (the planner confirms what that is and the guide states it). | Must | Reviewer check against the counts windows. |
| FR-7 | Delete the checkbox, the `set-pickup-windows` and `get-pickup-windows` IPC calls, the switch flag in the main process and anything only they used. | Must | Reviewer check: no dead code left (AGENTS.md rule 7). |
| FR-8 | The Appearance section lists a row for each added Pickup items window, from the list, whether or not the window is open. | Should | QA: the row is there and its theme applies. |
| FR-10 | The window drops the total line under the items. Each tile is the item's picture with its count; the item's name is not printed, but shows as the tile's tooltip, and is printed in place of the picture for an item whose picture file is missing, so no tile is ever blank. | Must | QA: no total line; five tiles, each a picture and a count. |
| FR-11 | The `total` in the tally's JSON and push is deleted if nothing else reads it once the window stops showing it (the planner checks the QA scenario and the tests). | Should | Reviewer check: no unread field left. |
| FR-9 | The guide's "Watch the Pickup items" is rewritten for Add and Remove and for what the window now shows; the Pickup items spec gets a dated section recording that its switch (its G2, G3 and FR-7) is replaced by this spec. | Must | Reviewer check (the guide rule; decisions are added, not edited). |

## Design

- The bot side follows the subscriptions exactly: the list lives in `AdminService` beside them, under the same lock and the same save gate, and goes out in the same push. `SubscriptionsFile` writes it. No new store, collection, interface, package or config key, and no new reference between folders.
- The dashboard side keeps `syncPickupWindows` but feeds it the pushed list, as `syncRecentWindows` is fed. The main process holds no tallies: each window loads its own with `GET /api/bot/getPickupItems` when it opens, then follows the `ReceivePickupItems` push.
- The bot does not announce a hunt's start. The empty window needs only the game file, which the list already carries.

### New things

| Thing | Reason |
|---|---|
| `pickupGameFiles` on the saved and pushed dashboard config | Which windows exist, kept across restarts. |
| Two admin endpoints (add, remove) | The Add and Remove buttons. |

### Deleted

The checkbox, its two IPC calls and the main-process switch flag; the window's total line and printed item names; the `total` field if FR-11 finds it unread.

## QA

Once, on the feature branch tip, and the emulator scenarios only on the owner's word.

- `dashboard-alive` (no emulator): the Pickup items window is opened with Add instead of by hand; the empty window shows `No items yet`; its Appearance row is present and themes it; it is back after a dashboard restart and after a bot restart; Remove closes it.
- `hgss-pickup-items-window` (emulator): Add replaces the checkbox steps; the five items are checked as five tiles, each a picture with a count of 1, with no total line; a later take pushed in is unchanged.
- `rs-pickup` (emulator): the same change to its window check, which uses the checkbox, the printed names and the total line today.
- The scenarios leave the PC's `subscriptions.json` as they found it, recorded with `recordStaged`.

## Tasks

They run in this order, one at a time: T2 and T3 share files, and any task that removes comments also lowers `Baselines/R17.txt` or `R17-ts.txt`. Each leaves `ci-local` green.

| Task | Scope | Files | Depends on | Size |
|---|---|---|---|---|
| T1 | FR-1, FR-2: the saved list, its two endpoints, the push; unit tests | `Persistence/DashboardConfig.cs`, `Persistence/SubscriptionsFile.cs`, `Persistence/MongoDb/MongoDashboardConfigDao.cs`, `Dashboard/AdminService.cs`, `Controllers/AdminController.cs`, `AdminServiceTests.cs`, `docs/architecture/system-overview.md` (7) | none | M |
| T2 | FR-5, FR-10: the window shows pictures and counts only and loads its own tally; the pushed list reaches the dashboard's types. `total` leaves the TypeScript here | `windows/PickupWindow.tsx`, `services/apiClient.ts`, `types/api.ts`, `types/global.d.ts`, `context/AppContext.tsx`, `shared/windowContracts.ts`, `preload/index.ts`, `main/index.ts`, `main/windowManager.ts`, `main/signalRClient.ts` (10) | T1 | M |
| T3 | FR-3, FR-4, FR-6, FR-7, FR-8, FR-9: Add and Remove, the list decides which windows exist, the checkbox and its code deleted, the Appearance rows, the guide | `admin/DashboardConfigTab.tsx`, `admin/AppearanceSection.tsx`, `services/apiClient.ts`, `types/global.d.ts`, `shared/windowContracts.ts`, `preload/index.ts`, `main/index.ts`, `main/windowManager.ts`, `main/signalRClient.ts`, `main/signalRClient.test.ts`, `docs/guide/03-dashboard.md`, `docs/architecture/system-overview.md` (12) | T2 | M |
| T4 | The three QA scenarios, the config `dashboard-themes` sends by hand, and FR-11: the backend's `total`, which nothing reads after T2 and this task | `dashboard-alive.spec.ts`, `hgss-pickup-items-window.spec.ts`, `rs-pickup.ts`, `rs-pickup.spec.ts`, `dashboard-themes.spec.ts`, `docs/specs/qa-automation.md`, `Dashboard/PickupTally.cs`, `Dashboard/IElectronClient.cs`, `PickupTallyTests.cs`, `HgssPickupTakeEventTests.cs` (10) | T3 | M |

- `ApiContractTests` fails on a TypeScript property the C# type lacks, so `total` leaves the TypeScript (T2) before the C# (T4).
- T3 is two files over the usual ten: the checkbox and its IPC calls are deleted in the same PR that replaces them.
- The code of #336, #337 and #342 is a reference, not a merge: its `Service/` paths are gone and its comments are over today's per-file limits.
- The notes in the [Pickup items](pickup-items-dashboard.md) and [Livelier dashboard](dashboard-alive.md) specs go in with this doc, before T1.

## What diverged

- T1 also fixes a fault on `main`: an old shared document without `RecentWindows` was copied into a `subscriptions.json` that the next start refused, which would have lost the Pickup list too. A file already written that way is not repaired.
- `dashboard-alive` also checks the name printed in place of a missing picture (FR-10), refuses to start on its own leftover subscription, and keeps its copy of `subscriptions.json` in the run folder instead of in memory only.
- After a bot restart an open window keeps its old counts until the bot's next take on that game file, as before this feature. The guide says so.
- Closing a window by hand (FR-6) was checked by reading only; no scenario or unit test covers it.

## Evidence

One run of each on `fb312fc4`, 2026-12-27, all passed. The run folders stay on the PC, uncommitted.

| Scenario | Minutes | What it showed |
|---|---|---|
| `dashboard-alive` | 2.6 | Add, the empty window, a name in place of a missing picture, the Appearance row and its theme, back after both restarts, Remove |
| `dashboard-themes` | 3.1 | the themes with the new field in the config |
| `dashboard-recent-windows` | 2.1 | the Recent Encounters windows on the same tab still work |
| `hgss-pickup-items-window` | 4.5 | five takes as five loaded pictures with a count of 1, then a sixth take pushed into the open window (Hyper Potion to 2) |
| `rs-pickup` | 11.9 | 30 wins and 11 takes; a window added after them loaded five pictures whose counts equal the takes |

No backend log held an error. This PC's `subscriptions.json` held the same subscriptions, count and windows after the runs as before, with an empty `pickupGameFiles` added; `appearance.json` was unchanged. Not run: the other scenarios `qa.ps1 select` names through shared files.

## Open questions

None open. Settled at the go-ahead, which changed none of the draft's choices: a window closed by hand behaves as a counts window does (FR-6); Add lives on Dashboard Config only; the item names come off the tiles (tooltip, and printed when a picture is missing, FR-10).

## Changelog

- 2026-12-27: T1 to T4 built and merged into the feature branch (#1391 to #1394); "What diverged" added. QA run once on the tip, all five scenarios passed; "Evidence" added.
- 2026-12-27: port to `main` after the refactor, split into T1 to T4 (owner: "split into tasks"). Saved in `subscriptions.json`, not Mongo; `rs-pickup` added to QA; the 2026-11-11 task table, divergences and evidence removed, since that code never reached `main`.
- 2026-11-11: implemented; "What diverged" and "Evidence" added.
- 2026-11-10: FR-10 and FR-11, the window shows only pictures and counts: "remove the bottom line that is total. i just want the item sprites with their counts as well".
- 2026-11-10: first draft, from the owner's choice of "add per game file" over a saved checkbox or fully automatic windows.
