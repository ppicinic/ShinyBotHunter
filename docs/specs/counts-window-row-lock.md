# Spec: a counts window shrinks to its rows and no further

Status: Implemented (epic #1544), approved for build by the owner on 2026-12-30 after a spike on the running dashboard.
Last updated: 2026-12-31
Owner: Phil
Related: [the dashboard guide page](../guide/03-dashboard.md) (the counts windows this changes), [Livelier dashboard](dashboard-alive.md) (the sprites in the rows), [feature workflow](feature-workflow.md)

## Summary

A counts window's smallest height follows its row count. It can be dragged down until every row is as short as a row can be while still showing a name with its rate under it and a count with its misses under it, and no shorter, so no row is ever cut off. A one-row window gets much shorter than it can today; a long one can no longer be shrunk into hiding its last rows. The bottom row stops being clipped by a few pixels.

## Why

The stream layout stacks three counts windows in one column of the screen. Two of them cost more height than they need (owner, 2026-12-30: "if I add another petalburg woods hunt replacing pickup its gonna be very tight"; "slugma is taking up a lot of space cause its hit a minimum height").

- Every counts window has the same fixed minimum height, 280 px, whatever its row count. A one-row milestone (Primo's Slugma egg) needs 142 px.
- The rows already share the window's height and the sprites already shrink with them, so a long table can be made short by dragging. Nothing stops the drag where the rows stop fitting: below that, the last rows are cut off with no sign.
- The space the rows share is over-counted by the 8 px of padding around the table, so the bottom row is clipped by that much at every size. It shows only when the rows are short.

## Goals

- G1: a counts window can be made as short as its rows allow, and that is decided by the row count, not by one number for all windows.
- G2: a counts window cannot be made so short that a row, or part of one, is not drawn.
- G3: the floor assumes the tallest ordinary row, a rate under the name and a missed line under the count, whether or not the rows have them now (owner: "I think it should assume encounter rates").
- G4: the bottom row is drawn whole at every height.

## Non-goals

- Merging two hunts on one place into one table. Ruled out by the owner: it would break the phase counts.
- Dropping or folding a column, or folding rows nobody is watching into one line. The owner looked at width and it saves little.
- A new look for the rows: the fonts, the columns and what a row shows are unchanged. Only how short a row may get is.
- The Recent Encounters, Pickup items and Admin windows. Their minimums stay as they are.
- Any change on the bot side. This is dashboard only.

## Requirements

| ID | Requirement | Priority | Acceptance |
|---|---|---|---|
| FR-1 | The space the rows share is the table body's height less its own padding and less the column titles. With that, rows times row height never exceeds the space. | Must | Unit test on the function that computes the row height; QA: the bottom row's lower edge is inside the window at the floor. |
| FR-2 | One number is the least height of a row: 42 px, the value the owner approved on screen. It fits a 20 px line with a 16 px line under it and leaves a few pixels of slack. The old 28 px row minimum is deleted, not kept beside it. | Must | Reviewer check: one constant; a comment gives what it is measured for. |
| FR-3 | A counts window reports its floor to the main process: everything in the window that is not a row (header, column titles, footer, padding) plus the drawn row count times FR-2's number. It reports again whenever the drawn row count changes. | Must | Unit test on the floor for 1, 3 and 8 rows. |
| FR-4 | The main process sets the reporting window's minimum height to the reported floor and keeps its minimum width. A window shorter than the floor is grown to it, keeping its top edge and width. | Must | QA: an 8-row window set shorter than its floor in the Window Layout tab ends at the floor; a 1-row window can be set to its floor and stays there. |
| FR-5 | The fixed minimum height for counts windows drops from 280 to 140, so a saved one-row window is not forced taller at open before it has reported. The reported floor governs from then on. | Must | Reviewer check. |
| FR-6 | A window that grows under FR-4 saves its new size as a drag does, so it opens at that size next time. | Must | QA: after FR-4 grows a window, restart the dashboard; the window opens at the grown height. |
| FR-7 | The report is refused unless it is a finite number, and it acts only on the window that sent it. No window can set another's minimum. | Must | Reviewer check on the handler. |
| FR-8 | The guide's "Arrange the windows" says a counts window cannot be made shorter than its rows need, and that it grows by itself when its milestone gains rows. | Must | Reviewer check (the guide rule). |

## Design

All of it is in `PokemonDashboard/`. The spike that the owner approved did it this way; the coder writes it fresh from this spec.

- **The row height** (`components/PhaseCard.tsx`). The layout effect that measures the body already divides the space by the row count and observes resizes. It subtracts the body's computed top and bottom padding (FR-1), and floors the result at FR-2's number. The sprite size keeps following the row height between its own two limits; at the floor a sprite is 38 px.
- **The floor** (`components/PhaseCard.tsx`). In the same effect, once per row-count change: the window's inner height less the space the rows share is everything that is not a row; add the row count times FR-2's number; send it. A counts window has no frame, so the page's inner height is the window's height.
- **The report** (`shared/windowContracts.ts`, `preload/index.ts`, `types/global.d.ts`, `main/index.ts`). One new one-way IPC call, `setMinHeight(height)`. The main process finds the window from the sender, sets its minimum size and, if it is shorter, its bounds. The existing resize handler saves the new bounds (FR-6); the planner confirms it fires for a size set from code.
- **The fixed minimum** (`main/windowManager.ts`): 280 becomes 140 for the `phase` kind only.
- The Window Layout tab sets bounds through the existing clamp, which knows only the fixed minimum. The planner checks what the window does with a height between 140 and its floor and makes it end at the floor (FR-4's acceptance); the tab's own number must then show what the window really is.

### What the owner saw in the spike

On 2026-12-30, on a dev dashboard against a throwaway backend, with counts, rates and misses faked in the card:

| Window | Rows | Floor (about) | Today's minimum |
|---|---|---|---|
| Primo's Slugma egg | 1 | 155 px (measured at 142 in T1's plan) | 280 px |
| Route 103 | 3 | 240 px | 280 px |
| Petalburg Woods | 8 | 450 px | 280 px, rows cut off |

Three stream windows of 3, 8 and 8 rows come to about 1,140 px at their floors. At 38 px a row the owner found the missed line and the bottom row clipped; with the padding subtracted and 42 px a row: "ok this looks good".

### New things

| Thing | Reason |
|---|---|
| One IPC call, `setMinHeight` | Only the window knows its row count and what its header and footer measure; only the main process can set a window's minimum size. |

No package, project, interface, config key, folder, endpoint or setting.

### Deleted

The 28 px row minimum (FR-2).

## QA

Once, on the feature branch tip. No emulator is needed: every check is on the dashboard's own windows, in a scenario that already opens a counts window with no emulator (the planner names it; `dashboard-alive` is the likely one). Only what this can regress:

- A counts window with a known row count: set its height below its floor in the Window Layout tab; it ends at the floor, and the last row's lower edge is inside the window (FR-1, FR-4).
- Restart the dashboard: the window opens at that height (FR-6).
- The scenarios that read a counts window's rows on code this changes still pass; `qa.ps1 select` names them from the changed files.

The scenario leaves the PC's saved window layout as it found it.

### Results

Run on 2026-12-31 on `8d2d0eaa`, against `main` at `0614446f`.

- `dashboard-alive` passed. The 8-row window grew by itself from 150 to 436; filled with 100 in Window Layout, the windows ended at 142 (1 row) and 436 (8 rows); both heights held after the dashboard restart and after the backend restart.
- `dashboard-themes` failed on its comparison with `main`, on two pictures. `milestone`: only the rows moved, which is FR-1's intended change, so it compares equal again once this is on `main`. `admin`: only the X and Y in Window Layout, because the window of `main`'s build had been moved during the run; this build's stayed where it opened. Its other checks passed.
- An earlier run on 2026-12-30 failed both on window positions; the owner had dragged the windows.
- Not run: `dashboard-recent-windows`, which `select` also names. It needs two emulators and checks nothing on a counts window.

Known limits:

- A row with a "(2 missed)" line needs 53 px in a window narrower than about 470 px, so it can be clipped at the floor.
- A header that wraps after the floor was reported leaves the floor 16 to 20 px too low per line, until the row count changes or the window is reopened.
- Nothing caps a floor taller than the screen, and display scaling other than 100% was not measured.

## Tasks

One after the other; each leaves `ci-local` green.

| Task | Scope | Files | Depends on | Size |
|---|---|---|---|---|
| T1 | FR-1 to FR-8: the row height, the floor, the IPC call, the fixed minimum, the unit tests, the guide | `components/PhaseCard.tsx`, `components/PhaseCard.test.ts`, `shared/windowContracts.ts`, `preload/index.ts`, `types/global.d.ts`, `main/index.ts`, `main/windowManager.ts`, `docs/guide/03-dashboard.md` (8) | none | S |
| T2 | The QA checks above in the scenario the planner names, and its line in the QA doc | the scenario's spec file, `docs/specs/qa-automation.md` (2 or 3) | T1 | S |

- The row height and the floor are worth one small pure function each so they can be tested without a window; no new file is needed for them.
- `ApiContractTests` is not touched: the new call carries a number, not a record.

## Open questions

Each has a default this spec builds on. The owner changes one by saying so before T1's plan is approved.

1. **A window grows by itself when its milestone gains rows.** A card that follows the hunt changes milestone, and timed rows come and go with the time of day, so the drawn row count changes while the window is open. Default: the window grows to the new floor and saves that size (FR-4, FR-6); it never shrinks by itself. On a packed stream layout a grown window overlaps the one under it until it is moved. The other choice is a floor from every row the milestone has, which never moves but costs 42 px for each row not drawn now.
2. **42 px is a budget, not a measurement.** It was set by eye for the two tallest ordinary cells. A row taller than that for another reason would be clipped again. Default: keep the one number; measure the cell only if a clipped row turns up.

## Changelog

- 2026-12-30: first draft, from the owner's spike session: the stream layout screenshots, the floor per row count ("there should be a lock that stops me from hiding rows"), 38 px found too tight and 42 px approved.
- 2026-12-30: FR-5's fixed minimum is 140, not 150 (owner: "Use 140"). A one-row window's floor measured 142 px at 640 wide, so at 150 it reopened taller than its floor and the Window Layout tab could not set it there.
- 2026-12-31: implemented; QA results and known limits added.
