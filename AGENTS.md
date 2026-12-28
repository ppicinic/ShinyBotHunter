# ShinyBotHunter: instructions for agents

Read this before changing anything. The long form, with the reasoning, is in [docs/engineering-principles.md](docs/engineering-principles.md). When this file and that one disagree, that one wins and this file has a bug.

## What this is

A single-operator tool that drives emulators (BizHawk, and Dolphin for the Wishmaker Jirachi) to shiny-hunt Pokemon (HGSS, RS and DPPt today), records every encounter, and shows counts on a local Electron dashboard and in Discord. One developer, one Windows machine, local databases. Not a product, not multi-tenant, not deployed. Design for that.

Architecture: [docs/architecture/system-overview.md](docs/architecture/system-overview.md). Current plan: [docs/plans/](docs/plans/). Decisions: [docs/decisions/](docs/decisions/).

## Repo map

- `ShinyBotHunter/`: ASP.NET Core backend (net10). Its folders, and the one direction they depend in, are in the architecture doc. `BotEvents/` holds hunts that run on more than one flavor; a hunt for one flavor lives in `Games/<flavor>/`.
- `ShinyBotHunter.Tests/`: xUnit, hermetic (no ROM, emulator, DB or network). `ShinyBotHunter.Qa/`: the emulator QA scenarios and their cheats.
- `PokemonDashboard/`: Electron + React + TypeScript operator UI. `docs/`: planning docs and the user guide. Edit these in planning mode; never let them drift from the code.
- `ApiHawk/`: net48 BizHawk external tool, built only against DLLs from the custom BizHawk fork in `ApiHawk/lib/` (gitignored, see `lib/.gitkeep`); not in the solution. The fork is `ppicinic/BizHawk`, branch `fix/4535-sticky-analog`, built as 2.11.2. Do not add features to it or to `ApiHawk/` unless the task says so.
- `ShinyBotHunter/Generators/`, `ShinyBotHunter/Games/`, `ShinyBotHunter/BotEvents/`, `PokemonDashboard/`, `ShinyBotHunter.Qa/` and `docs/` have their own `AGENTS.md`: read it before you change a file there.

## Checks

- `powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\ci-local.ps1` is the definition of "CI passes": run it on the branch tip before any merge and say so in the PR. It builds and tests the backend and the dashboard, typechecks and lints the dashboard and the QA specs, and fails when an analyzer or ESLint warning count differs from `Scripts/warning-baseline.json`. Nothing runs on push or PR. ApiHawk cannot build on a clean machine; do not try to make it.
- Baselines (`Scripts/warning-baseline.json`, `ShinyBotHunter.Tests/Baselines/*`) only shrink: never add a line or raise a count to pass. After removing warnings, run the script with `-UpdateBaseline` and commit that file. `Baselines/R7.txt` is the package allowlist: a package the owner approved gets its line there and in `docs/decisions/global.md`.
- Comments: keep only a game memory fact, a measured value, how a shared field is protected, or a non-obvious why, in one or two lines. `CommentRulesTests` holds each file's comment count and fails on IDs, banners and history words.

## Rules applied on every change

1. **Smallest change that solves the stated problem.** If a bigger refactor seems warranted, describe it in one paragraph and stop. Do not do it unasked.
2. **No new abstraction without three existing call sites or two real implementations.** No interface with one implementation, no factory that builds one thing, no base class for one subclass. The one exception is a test seam for a boundary that cannot run in a test (emulator, database), named in the commit.
3. **Generalise only along the two known axes:** game flavor and event type, through the game profile and the event registry described in the architecture doc. Nothing else gets a plugin point, reflection discovery, or config-driven behaviour.
4. **No new tiers.** No backend-for-frontend, gateway, message bus, CQRS, or layered architecture. The dashboard calls the controllers directly.
5. **Two stores.** Postgres for the encounter log, Mongo for schema-fluid data. No third store, cache server, or queue product.
6. **No new packages, projects, interfaces, config keys or folders without listing each one in your summary with the reason.** Specifically not wanted: MediatR, AutoMapper, FluentValidation, Polly, Hangfire/Quartz, Refit, a second DI container; on the dashboard, a state, form, CSS or component library.
7. **Delete, don't deprecate.** Dead code goes in the same PR that makes it dead. No `*Deprecated` files, no commented-out blocks.
8. **Do not defend against the impossible.** No null checks, validation or retries for inputs and states this app cannot produce. Guard the real boundaries: dashboard requests, the emulator, the databases.
9. **Concurrency is explicit.** Every shared mutable field says in a comment how it is protected. Never `lock` across an `await` (the compiler refuses it); never block on async (R6 in `ShinyBotHunter/BannedSymbols.txt` refuses it in the backend).
10. **Errors are loud.** Catch only to add context, map to an HTTP status, or keep a loop alive with the full exception logged. A general catch is a build error (CA1031) outside the files `.editorconfig` sets back to `warning`, and `ci-local` holds their count.
11. **Size tripwire.** A bug fix over about 200 changed lines, or a task over about 10 files, stops and reports instead of continuing.
12. **Smell words need a sentence.** `Manager`, `Helper`, `Base`, `Abstract`, `Provider`, `Strategy`, `Engine`, `Core`, `Common`, `Utils`: say why a plainer name does not fit, or rename.
13. **Tests are plain.** Arrange, act, assert. No test base classes, fixture frameworks, builders, or a mock per interface. `FakeMemoryClient` is the model.
14. **Do not touch adjacent code.** No renames, reformatting, comment rewrites, or doc generation for code the task did not change.
15. **Prefer deleting.** A PR that fixes the issue with net negative lines is the default good outcome.
16. **Macros are primary; every input is checked on the byte it changes; nothing is doubled.** A press or a whole macro is confirmed after it ends, before the next input, by the memory value it changes, found on the real emulator and named in the research doc, never by time; a macro is never split to insert gates. Only a single press is sent again, and only when its byte proves it was dropped (a press whose drop no read can prove is a named exception in the spec, never given an invented byte); a whole macro is sent once. A gate on the wrong byte that "works through the retry" is a doubled press and a bug (#260). The only inputs with no check after them are the sites on the declared "repeat until" list in `docs/specs/game-session.md`; a new site needs the owner's ruling. Every wait ends in the awaited state, cancellation or a stale-timeout naming what it saw.
17. **Elm's Pokégear call is not an obstacle.** Unanswered it runs no script and blocks no walk, route or pacing; nothing dismisses it, and no failure is blamed on it without the emulator showing the cause. The one hunt that answers it is Phone Stones, which waits for calls (`docs/specs/phone-stones.md`, FR-4).

## Workflow

- **Features follow the `feature-workflow` skill and [docs/specs/feature-workflow.md](docs/specs/feature-workflow.md):** feature doc and epic first, task issues with disjoint file lists, planner → coder (worktree, PR to the feature branch) → reviewer, orchestrator reviews plans and merges, owner merges the feature to `main`.
- **Non-trivial work starts as a doc.** Anything beyond a few lines gets a plan or spec under `docs/` first, written interactively with the owner, and code waits for an explicit go-ahead ("go ahead", "implement", "start phase 1"). "Looks good" approves the doc, not the coding.
- **One concern per branch and PR.** A task branch comes off its feature branch; anything else comes off `main`. Run the local checks on the branch tip before asking for a merge.
- **The PR description lists** what was added (packages, interfaces, projects, config keys, folders) and why, what was deleted, which docs were updated, and what was manually checked against a real emulator if anything.
- **Keep the docs true.** If a change makes an architecture or plan doc wrong, fix the doc in the same PR. If a decision changes, add a section to the relevant `docs/decisions/<area>.md`; never edit history. A change to a registry entry, a settings key, a script under `Scripts/`, or a dashboard action updates the matching page under `docs/guide/` in the same PR, and the reviewer checks it.
- **QA.** Emulator, window and database QA runs once, on the feature branch tip ([QA runs once, at the end of a feature](docs/decisions/global.md)), through `Scripts\qa.ps1`, and `run` only when the owner has said so in that session. Link the run folder in the feature PR. Nothing from `qa-runs/` is committed.
- **Production.** The stores at 192.168.1.4 are production. Never write to them; starting a backend against them is a write.
- **Secrets and machine paths** (`D:/ROMs`, `D:/BizHawk`, tokens, connection strings) are never committed beyond the placeholders already in `appsettings.json`.
- **When unsure,** ask, in one short question, before building. A wrong assumption that costs an hour is worse than a question that costs a minute.
