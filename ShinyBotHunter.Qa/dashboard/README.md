# QA scenarios

Playwright specs that drive the real backend, dashboard and emulators. What each scenario checks is in [docs/specs/qa-automation.md](../../docs/specs/qa-automation.md). `Scripts/qa.ps1` lists, selects and runs them.

## Before the first run

Once per machine:

- `npm ci` in this folder, then `npx playwright install ffmpeg` (Playwright's own ffmpeg, for its videos).
- ffmpeg 8.1 or later on the PATH, for the emulator's video: `record-window.ps1` uses its `gfxcapture` filter. With an older one a scenario still runs and takes its screenshots, but it has no `emulator.mp4`: `emulator.mp4.log` names the missing filter and `steps.log` shows the recorder's non-zero exit.
- The backend's user secrets: local Mongo and Postgres (a spec refuses any other address before its first write), `ROMBaseDirectory` and `BizHawkBaseDirectory`. `qa.ps1 run` and the specs read the two folders from the secrets, then `ShinyBotHunter/appsettings.json`.
- The QA games in a `qa` folder inside the ROM folder. `run` copies them into the ROM folder before a set and removes them after it, each only while it is still the same file; a file that is already there is left alone.
- The pristine saves in `../shinybothunterqasaves/`, beside the main checkout. A scenario's note in `qa.ps1 list` names a save it needs beyond the usual ones.

## The four verbs

From the repo root:

```
powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\qa.ps1 list
powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\qa.ps1 select [-Base main]
powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\qa.ps1 run <name>[,<name>...]
powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\qa.ps1 run -Changed [-Base main]
powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\qa.ps1 clean
```

- `list` prints every scenario with its areas and note. A scenario is a spec on its defaults (`hgss-headbutt`) or a variant (`rs-train-learn:slot1`), which sets the spec's `QA_*` variables. It fails on a spec with no area, a variant naming a missing spec, or an area path that matches no tracked file. `ci-local` runs it.
- `select` prints the scenarios whose areas hold a file changed against `-Base` (`main` by default), committed or not. A change outside every area, such as docs or scripts, selects nothing.
- `run` runs the named scenarios, or the selected ones with `-Changed`, one at a time with `npx playwright test <spec>.spec.ts`. A failed scenario does not stop the set. Each one appends a line to `qa-runs/qa.log`: time, name, exit code, minutes, its run folder and any leftovers.
- `clean` undoes a stopped run from `qa-runs/qa-manifest.json` (see below).

`list` and `select` start nothing but `git` and read no secret. The video of a run is still a separate step: `compose-run-video.ps1`, as the spec doc says.

## Where the windows open

A dashboard window never opens on the primary monitor while the PC has another one, and never takes the keyboard focus. It goes to the emulators' monitor, the one that holds the backend's `WidthOffset:DS`, or to any other when the emulators are on the primary one; a window already saved on another monitor stays there. Every spec launches through `driver.ts` `launchQuietly`, which loads `quiet-windows.js` into the dashboard before its own code; `steps.log` names each window's display. A spec that makes a window itself makes it with `show: false` and then calls `show()`. The dashboard runs on a user-data folder in the run folder, with a copy of the owner's `window-layout.json`, so his own layout is never changed.

## Safety rules

- **Several emulators wait for a match to end.** Before a scenario that runs more than one emulator (`$SeveralEmulators` in the script), `run` waits while League of Legends runs, checking every 60 s. The others do not check.
- **One scenario at a time.** Before every scenario `run` refuses while an EmuHawk, Dolphin or ShinyBotHunter process runs, naming their ids, and while `qa-runs/qa-manifest.json` exists.
- **The emulator only on the owner's word.** `run` opens emulators and the backend. An agent runs it only when the owner has said so in that session. He says when to stop, and then everything stops at once: stop the run, then `clean`.
- **`clean` after a stop.** `run` writes the manifest before each scenario: the scenario, its variables, the process id it started and the files in the ROM folder and the BizHawk `SaveRAM` folders. It deletes the manifest when the scenario ends with nothing left over; a leftover process or ROM-folder file keeps it and stops the set. `clean` then stops the recorded process tree by its id only, never by name, and names any EmuHawk, Dolphin or ShinyBotHunter still running without stopping it. It deletes a new ROM-folder file only when it is byte for byte a file that was there before the run, printing both, and moves that copy's new `SaveRAM` and `.bak` into the run folder. It prints every other new file and touches none of them. The manifest goes only when nothing is left to decide. Then it works through `qa-runs/qa-staged.txt`, where `run` and the specs write each thing they stage outside their run folder before they write it, and drop the line once their own teardown has undone it. A file the run created goes only while it has the bytes it was staged with. A file it moved aside comes back only while the aside has its old bytes and the run's file is gone or unchanged. A Mongo document, Postgres row or `subscriptions.json` entry is printed as `left, remove by hand` and never touched: `clean` connects to no store. A line that is left keeps the list, and `clean` exits 1, until the owner deletes the line by hand.

A spec closes only the emulators its own backend started, by process id. Any other one is named in `steps.log`, left open, and fails the scenario.
