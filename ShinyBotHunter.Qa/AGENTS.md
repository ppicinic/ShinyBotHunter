# ShinyBotHunter.Qa: instructions for agents

`dashboard/` holds the Playwright scenarios that drive the real backend, dashboard and emulators. `Cheats/` holds the BizHawk cheat files that force a shiny inside the emulator, so production code sees a real one. How to run them, and their safety rules, are in `dashboard/README.md`; what each checks is in `docs/specs/qa-automation.md`.

- Run scenarios only through `Scripts\qa.ps1`. `list` and `select` start nothing; `run` opens emulators, and only when the owner has said so in that session.
- Shared helpers and polls come from `dashboard/driver.ts`. ESLint's R15 refuses a copy and a fixed wait; a wait that must stay is `settle(ms, reason)`.
- A spec stops only what it started, by process id. Any other emulator it finds is named in `steps.log`, left open, and fails the scenario.
- Before a spec writes a file, moves one aside or adds a store entry outside its run folder, it records it with `recordStaged`, and drops the line with `dropStaged` once its own teardown has undone it.
- The stores are local: the store helpers in `driver.ts` call `localStores()`, which refuses any host that is not this PC before the first write. Reach a store only through them.
- A new spec needs an area in `$Areas` in `Scripts/qa.ps1` (`qa.ps1 list`, which `ci-local` runs, fails without one) and its row in `docs/specs/qa-automation.md`.
