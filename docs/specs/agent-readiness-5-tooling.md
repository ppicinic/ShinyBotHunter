# Agent Readiness, Phase 5: Verification Tooling and Instruction Files

Status: Implemented. Every task is merged, #1207 included; the emulator pass on e45f5a39 passed and the plan session's review said yes, the known failures the phase found were then fixed or closed in it by the owner's ruling of 2026-12-19 (changelog), and the owner gave his word for `main` on 2026-12-19. Order and conditions ruled by the plan session on 2026-12-16
Last updated: 2026-12-19
Related: [Agent readiness plan](../plans/2026-12-agent-readiness.md) (Phase 5, "Instruction files"), [Phase 3 feature doc](agent-readiness-3-modules.md), [Checked presses](agent-readiness-3b-presses.md), [QA automation](qa-automation.md), [Feature workflow](feature-workflow.md)

## Summary

An agent can check its own work further than the unit tests, and the prose in the instruction files shrinks to what no check covers. The plan's Phase 5 table is the design; this doc orders the tasks and adds the conditions on them.

Branch: `feature/agent-readiness-5-tooling`, cut from Phase 3's frozen tip `cf0b7735`. Phase 3 and its press work are now on `main` and merged into this branch, so it reaches `main` next.

## Requirements

| ID | Requirement | Plan task |
|---|---|---|
| V1 | Every ID in `BannedSymbols.txt` resolves to a symbol in the backend's compilation, so a renamed member cannot silently lift a ban | carried from Phase 2 |
| V2 | Renaming a property of a C# response record fails a test that names the TypeScript type in `types/api.ts` | 5.2 |
| V3 | One command lists the QA scenarios, selects them by changed area and runs one or the selected set | 5.1 |
| V4 | A smoke run starts the backend against its own local Docker databases with no emulator, calls the read endpoints and removes everything. It refuses any other database address before opening a connection | 5.3 |
| V5 | `qa-run` and the feature workflow load as skills | 5.5 |
| V6 | The root instruction file is about 40 lines; nested files hold what is local to a folder | 5.4 |
| V7 | The reviewer checklist holds only judgement items. No stop hook, by the owner's ruling of 2026-12-19 ("no hook") | 5.6 |

## Tasks

One at a time, in this order.

| # | Task | Requirement | Conditions |
|---|---|---|---|
| S1 | Banned IDs resolve; the `api.ts` contract test | V1, V2 | Tests only. A mismatch found on the way is a finding, reported before it is fixed |
| S2 | The QA entry point | V3 | Listing and selecting start nothing. Running opens an emulator only when the owner has said so in that session. Only a scenario that runs several emulators waits for a League match to end, by his word of 2026-12-16 ("League check is really only if the test is multiple emulators") |
| S2b | QA specs stop only what they started, by id, and record what they stage | V3 | After S2, before the next emulator pass. Part 1, the stops by id, is on the Phase 3 branch (PR 1168), so that branch's emulator pass runs with it, and merged here. Part 2, the manifest, is done (#1166) |
| S3 | The smoke run | V4 | A hermetic test proves the refusal, production's address included. 192.168.1.4 is never reachable from it |
| S4 | The skills | V5 | After S2 |
| S5 | The instruction files, without `Games/` | V6 | One PR with the old and new text side by side, root and nested files together. The owner reads it before it merges and is asked once. The files for `Games/` and `BotEvents/` follow the press work (S5b, #1200) |
| S6 | The reviewer checklist, no stop hook | V7 | Last, after the press work. No stop hook: the owner ruled "no hook" on 2026-12-19, so the checklist alone meets V7 |

## QA

S2 and S3 change how checks are run, not the bot. No emulator is needed to build any task here. S3 runs Docker on the owner's PC when it is tried, so not while he is in a match.

## Open questions

None.

## Changelog

- 2026-12-16: first version, from the plan's table and the plan session's rulings.
- 2026-12-16: S1 (#1162). `BannedSymbols_AllResolve` covers V1 and `ApiContractTests` covers V2 for `api.ts` and `shared/windowContracts.ts`. The three `PokemonData` members the backend never sent (`ivs`, `abilitySlot`, `maxHp`) are deleted from `api.ts`.
- 2026-12-16: S2b added (#1166), found while S2 was planned.
- 2026-12-16: S2 (#1164). `Scripts/qa.ps1` with `list`, `select`, `run` and `clean`; the README in `ShinyBotHunter.Qa/dashboard/`; `ci-local` runs `qa.ps1 list` as its thirteenth step. `qa-automation.md` points at the script instead of its console section, area map and run block.
- 2026-12-16: S3 (#1165). `ci-local.ps1 -Smoke` and the backend's `--smoke <postgresPort> <mongoPort>`, which reads no user secrets and refuses any other store, a Discord token and a malformed `--smoke` form; `SmokeConfigurationTests` covers the refusal. Unknown arguments still start the backend as before, because `dotnet ef` appends `--applicationName ShinyBotHunter` to every backend start it makes.
- 2026-12-16: S3's first real runs, on the owner's PC with his word for the two images: the first failed because a backend does not start on an empty Pokedex (`PhaseInfoService.InitAsync` looks up every goal's species); the script now seeds stand-ins, and the run passes in about 20 s with the images present. A labelled container left by an earlier run is removed.
- 2026-12-16: the backend refuses every argument it does not know, so a mistyped `--smoke` cannot start it on the real stores. Only no arguments, the setup commands, `--smoke <postgresPort> <mongoPort>` and the `--applicationName` that `dotnet ef` appends are taken.
- 2026-12-16: S2b part 2, PR 1 (#1166). `milestones.ts`, `dppt-starter.ts` and `rs-wild.ts` write each file, aside and store entry they stage to `qa-runs/qa-staged.txt` before writing it and drop the line after their undo; `qa.ps1 clean` deletes a staged file only while it has its staged bytes, puts a moved-aside file back, and only names store entries. The eight specs follow in PR 2.
- 2026-12-16: S2b part 2, PR 2 (#1166). The eight specs that stage on their own record their cheat files as `file` lines and the store rows, `subscriptions.json` entries and `window-layout.json` they change as `named` lines, and drop each after its undo. S2b is done.
- 2026-12-16: S4 (#1173). The `qa-run` and `feature-workflow` skills under `.claude/skills/`. `feature-workflow.md` keeps the reasons, roles, configuration and decisions; its procedure, checklist and templates moved to the skill, and its copies of the prompts were deleted in favour of `.claude/agents/`.
- 2026-12-16: S5 (#1177), read and approved by the owner on 2026-12-17. The root `AGENTS.md` rewritten with rules 1 to 17 kept (9 and 10 name their checks); nested `AGENTS.md` files, each with a one-line `CLAUDE.md`, in `ShinyBotHunter/Generators/`, `PokemonDashboard/`, `ShinyBotHunter.Qa/` and `docs/`; principles 2.5, 2.9, 2.10 and 4.1 updated; R14 reads every `AGENTS.md`.
- 2026-12-18: S5b (#1200), merged on review plus ci-local on 2026-12-19 (PR 1201), by the owner's ruling that task PRs merge on review plus ci-local. Nested `AGENTS.md` files, each with a one-line `CLAUDE.md`, in `ShinyBotHunter/Games/` and `ShinyBotHunter/BotEvents/`, and the root file names both. The press rules (which operation, the gate byte, frame waits, the two declared lists) are in `Games/AGENTS.md`, not in the `BotEvents/` row as the plan's table has them, because every press operation and R2 site is under `Games/`; `BotEvents/AGENTS.md` points to it.
- 2026-12-19: S6 (#1202). No stop hook, by the owner's ruling ("no hook"). The pr-reviewer checklist drops the items a check holds: new packages (R7), general catches (CA1031) and Console (R5).
- 2026-12-19: #1204. When the console input encoding has a byte-order mark, ci-local -Smoke starts the backend with it set to UTF-8 without a mark and restores it after, because Windows PowerShell's stdin writer wrote the mark of a UTF-8 console into the pipe and the backend read "\uFEFFend", never "end". The backend is unchanged.
- 2026-12-19: the emulator pass on e45f5a39: eight scenarios through `Scripts/qa.ps1` (the staging recorders that need no hotkey, and the `milestones.ts`, `rs-wild.ts` and `dppt-starter.ts` helpers) and `qa.ps1 clean` passed, and `-Smoke` passes. The hotkey recorders are deferred with the Discord-click scenarios, by the owner's ruling of 2026-12-18.
- 2026-12-19: known failures are fixed within the phase, not carried (owner's ruling). #1206 (record-window.ps1's input encoding) closed without a change: the recorder runs in its own process and only switches between two encodings of code page 65001, so nothing outlives it. #1207 (PR 1208): `dashboard-alive` and `dashboard-themes` sent the encounter and config shapes from before #762, and `dashboard-themes` had no Recent window since RW-8; both pass again, closing #857 and #1001. `qa.ps1 clean` after a deliberately stopped run (`hgss-milestone-anchor`, its process tree stopped mid-run, which left the manifest): `clean` deleted the staged ROM copy and clock config, moved the saves to the run folder, removed the staged QA ROMs and the manifest, and named the Mongo milestone and the `subscriptions.json` entry, which were removed by hand; a second `clean` found nothing.
