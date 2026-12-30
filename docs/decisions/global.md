# Decisions: Global

Status: Living document
Last updated: 2026-12-23

Project-wide decisions that are not tied to one feature. Feature-specific decisions live in their own file in this folder (for example `persistence.md`, `bot-engine.md`, `dashboard.md`), created when the first decision for that area is made. A decision is never deleted; when it changes, mark the old section **Superseded** and link to the new one.

Each decision: context, options considered, what was chosen and why, consequences.

---

## CI runs locally before merge, not on GitHub Actions

Status: Accepted
Date: 2026-10-17

### Context
`.github/workflows/build-and-test.yml` runs a `windows-latest` job on every push to every branch and again on every pull request. Windows runners bill at twice the Linux rate on private repos, there is no NuGet cache and no cancel-in-progress, so a typical branch with an open PR costs roughly 12 to 20 billed minutes per push. The owner does not want to spend on hosted runners until self-hosted local runners exist.

The test suite itself is cheap and hermetic: about 109 xUnit tests, none needing a ROM, BizHawk, a database or the network. The dashboard has no tests, no lint and no typecheck script at all.

### Options
- **A. Keep the workflow as is.** Nothing to do; PRs show a green check. Ongoing spend on every push; doubled runs on PR branches.
- **B. Delete the workflow, run checks by hand.** Zero spend. No record of what was run; easy to forget.
- **C. Manual-only workflow plus a local script that runs the same steps.** Zero spend (a `workflow_dispatch`-only workflow never runs on its own); the workflow stays as a reference and is ready for a self-hosted runner; the script is the single definition of "what CI means". Green checks on PRs disappear until a runner exists.

### Decision
Option C.

- Change the workflow triggers to `workflow_dispatch` only. Do not add `push` or `pull_request` back until a self-hosted runner is registered.
- Add `Scripts/ci-local.ps1` that runs, in order: `dotnet restore`, `dotnet build -c Release`, `dotnet test -c Release` on `ShinyBotHunter.Tests`, then `npm ci`, a TypeScript typecheck and `npm run build` in `PokemonDashboard`. It exits non-zero on the first failure. The workflow calls the same script so the two cannot drift.
- Add `typecheck` (and later `lint`) scripts to `PokemonDashboard/package.json`.
- Rule for merging into `main`: run `Scripts/ci-local.ps1` on the branch tip first and say so in the PR description.

### Consequences
- No GitHub Actions spend.
- When a local runner exists, re-enabling CI is a one-line trigger change plus `runs-on: self-hosted`.
- ApiHawk stays outside CI because it builds against uncommitted BizHawk assemblies; `Scripts/deploy-apihawk.ps1` remains the manual path for it.
- Follow-up work is in the [improvement plan](../plans/2026-10-cleanup-and-hardening.md).

---

## Storage: Postgres for encounters, MongoDB for schema-fluid data

Status: Accepted
Date: 2026-10-17

### Context
The app runs two databases. PostgreSQL with TimescaleDB holds the encounter log (1 to 2 million rows and growing). MongoDB holds caught shinies, species and move metadata scraped from PokeAPI, phase definitions, and starter-hunt state. The October 2026 review asked whether to consolidate onto Postgres to remove a database and let one grouped query return every count.

### Options
- **A. Consolidate onto Postgres.** One engine, one query for all counts. Costs a migration for four collections and fixes the shape of data that still changes as hunts are added.
- **B. Keep both, with a stated rule for what goes where.** No migration; the slow-load fix becomes one Postgres grouped query plus one Mongo aggregation.

### Decision
Option B. Postgres is for append-only, fixed-shape, high-volume data. MongoDB is for data whose shape is still evolving and whose volume is small: caught Pokemon, metadata, phases, hunt state. New data goes to whichever matches; nothing moves between them without a decision here.

### Consequences
- Principle 2.4 restated to match.
- Plan phase 3 drops the Mongo-to-Postgres tasks and adds a single caught-shinies aggregation.
- The persistence service keeps two DAOs; the counts cache builder consumes both result sets.

### 2026-11-18: a per-PC settings file is configuration, not a store
The dashboard appearance (themes, day and night times, animation levels) moves out of MongoDB into `%LOCALAPPDATA%\ShinyBotHunter\appearance.json` on the bot's PC ([appearance-per-pc](../specs/appearance-per-pc.md)), so two PCs on one database can each keep their own. The file is a few hundred bytes, read once at start and written on a click: configuration, not a third store. The two-stores rule stands for data; subscriptions and the recent count stay in MongoDB.

**2026-12-01:** the subscriptions and the recent count joined it, in `subscriptions.json` beside `appearance.json` ([subscriptions-per-pc](../specs/subscriptions-per-pc.md)); the `DashboardConfig` document is only read, for the one-time copy.

---

## Lua BizHawk integration is removed

Status: Accepted
Date: 2026-10-17

### Context
Before ApiHawk, the backend drove BizHawk through Lua scripts over raw TCP. ApiHawk replaced it, but the Lua path is still compiled in: `BizHawkLuaLoader` writes `Loader.lua` on every start, `BotFactory` selects the Lua launcher whenever `BizHawkMode` is not `ApiHawk` (and the code default is `LuaNet`), and that branch is already broken because it pairs the Lua launcher with the HTTP clients.

### Decision
Delete it: `Lua Scripts/`, `BizHawkLuaLoader`, the Lua `BizHawkLauncher`, the legacy TCP `BizHawkClient`, the `BotFactory` branch, and the `BizHawkMode` and `LuaBaseDirectory` settings. `BizHawkApiHawkLauncher` is the only launcher.

### Consequences
- One launcher, one client pair, one grid formula.
- A missing config key can no longer silently select a dead mode.
- Macro recording and the validated party read, which already required ApiHawk, lose their mode checks.

---

## Setup scripts stay in the repo as provisioning tools

Status: Accepted
Date: 2026-10-17

### Context
`--parsepokeapi` (PokeAPI scraper into Mongo metadata) and `--generatemapdatahgss` (HGSS map and graph data under `Data/HGSS/`) run from CLI flags in `Startup`. They looked like one-off scripts, but they are how a new PC is provisioned.

### Decision
Keep them. Move the CLI dispatch out of `Startup.MainAsync` into a small `SetupCommands` entry that runs without starting Discord or the bot service, turn the hard-coded `D:\` input paths into arguments, and delete the parts that are unreachable (`MapHeaderProcessor`, the duplicate move-API flag). The Influx migration scripts are not provisioning and go with the Influx removal.

### Consequences
- A fresh machine can be set up with two commands and a Mongo instance.
- `Startup` shrinks to host composition.

---

## Extension axes: game flavor and event type, through two seams

Status: Accepted
Date: 2026-10-17

### Context
More games across generations and consoles, and more event types, are expected. Today a new game means editing five files that carry HGSS addresses plus the keyed registrations; a new event type means a new branch in two `BotService` methods and a static map. Principle 2.2 originally said "build for the flavors we have", which would have blocked fixing this.

### Options
- **A. Keep adding branches and copies.** Cheapest per game until the third one.
- **B. Two seams, nothing more.** A game profile per flavor as the sole home of game knowledge, and an event registry that `BotService` dispatches through.
- **C. Plugin architecture.** Assemblies or config discovered at runtime. Over-engineering for one operator.

### Decision
Option B. Flavors may support different capabilities, and that is declared on the profile rather than discovered through `NotSupportedException`. Parsers are registered per generation and reused across flavors. No third axis (emulator, platform, runtime discovery) is generalised.

### Consequences
- Principle 2.2 reworded; architecture section 11 added; plan tasks 5.3 to 5.3d.
- `IDataReader` is kept, but a flavor that cannot read something says so through a capability flag, and the action is refused before an event starts.

---

## QA captures from outside the emulator; nothing from a run is committed

Status: Accepted
Date: 2026-10-17

### Context
The QA harness needs screenshots and, optionally, recordings of emulator runs as evidence. BizHawk has screenshot and movie APIs that the fork or ApiHawk could expose.

### Decision
Do not add capture features to ApiHawk or the BizHawk fork. Capture the EmuHawk windows from outside with Win32 window capture and `ffmpeg gdigrab`, and the dashboard with Playwright. Run output lives in a gitignored `qa-runs/` folder and is never committed. The fork stays limited to what the bot needs to function.

### Consequences
- The fork's diff from upstream stays small and rebase-able.
- ffmpeg becomes a dev-machine prerequisite for `--record` only.
- Evidence is shared by copying a run folder, not through git.

---

## QA uses a separate database on the same local servers

Status: Accepted
Date: 2026-10-17

### Decision
`appsettings.Qa.json` points at a separate Postgres database and a separate Mongo database on the same local servers as development. No container orchestration. The dev PC is not the streaming PC, so a QA run cannot disturb a live hunt.

---

## Memory addresses are keyed by ROM revision

Status: Accepted
Date: 2026-10-17

### Context
The pointer services hold one address set per game. The ROMs hunted today are RS revision 1.1 or 1.2 and HGSS revision 1.0 (header revision 0). Gen 3 RAM layouts differ between revisions, and a future hunt (Jirachi, for example) may need a different one. `RomInfoService` already reports the revision at launch.

### Decision
The game profile (plan 5.3) keys address tables by `(flavor, revision)` where a revision differs. Only the revision in use today is mapped; adding another is a separate decision when a hunt needs it. A profile with no table for the launched revision refuses the launch with a clear message rather than running with the wrong addresses.

---

## Memory addresses are keyed by game code as well as revision

Status: Accepted
Date: 2026-11-17 (orchestrator, #427)

### Context
Extends "Memory addresses are keyed by ROM revision". RS navigation and training compare the field script's native against `WaitForAorBPress`, a ROM function whose address differs between Ruby and Sapphire (pret/pokeruby symbols branch, commit 78b1990). Everything else the bot reads is the same in both games, and the same at revisions 1 and 2.

### Decision
`GameProfile.Addresses` takes the ROM's game code and its revision. The revision still decides whether there is a table at all; RS picks its per-game part by the full four-character code (`RsPointerService.For`: `AXPE` Sapphire, `AXVE` Ruby). Any other code, or none, gets the shared table with the per-game part null.

### Consequences
- A non-English RS ROM gets no per-game part; whatever needs it decides what to do there.
- The box check at profile construction passes a null code: the RAM-only table.
- 2026-11-17, as the feature ended (epic #424): the per-game part has four members, not one. `WaitForAorBPress` and `PartyMenuMainCallback2` are ROM functions four bytes lower on Ruby; `DeleteMoveYesNo` and `StopLearningYesNo` are positions in the battle script data, 0x70 higher on Ruby, so "everything else is the same in both games" in the context above was too strong. The rule stands: an address that differs by game goes in the per-game part and is null for any other code. A train mode is refused at Run when that part is null (`GameProfile.TrainingRefusal`); the flee-only hunt reads none of it.
- 2026-11-17 (#475): five members. `UseNextPokemonYesNo`, the battle script's yes/no at "Use next POKéMON?", is battle script data like the two move-prompt yes/nos, 0x70 higher on Ruby. The rule stands.

---

## Default branch is `main`; first tag is `v0.1.0`

Status: Accepted
Date: 2026-10-19

### Context
Work had been merged into `sprint1`, a long-lived branch named after a sprint, with `sprint1.init` as the GitHub default. The agent workflow needs one stable base branch that feature branches start from and the owner merges into.

### Decision
`main` is the default branch, created from the tip of `sprint1` (`123b4c4`) and tagged `v0.1.0`. Feature branches start from `main` and the owner merges them back into it. `sprint1` and the `sprint1.*` branches stay on GitHub as history and receive no new work.

### Consequences
- Every doc that named `sprint1` as the base now names `main`.
- Versions are tagged on `main` as `vMAJOR.MINOR.PATCH` when the owner decides a release point.

---

## QA forces shinies with BizHawk cheat files armed by hotkey

Status: Accepted; **Superseded** in part by [The Diamond scenarios send the cheat hotkey without keyboard focus](#the-diamond-scenarios-send-the-cheat-hotkey-without-keyboard-focus) (how the key is sent, for the Diamond scenarios; HGSS and RS still need focus until #1436)
Date: 2026-10-20

### Context
QA scenarios need a shiny on demand, after some normal encounters. The October spec proposed an RNG seed write through ApiHawk and a battle-struct patch through a new ApiHawk write-range opcode. The owner does not want cheat or injection features in the built tooling. A spike found that HeartGold already has a shiny wild-generation branch, and that BizHawk's own cheat system can apply a guarded code patch and be toggled from a hotkey.

### Options
- **A. ApiHawk endpoints for cheats or memory injection.** Precise and scriptable; puts QA features into tooling that ships with the hunting setup.
- **B. Cheat files plus BizHawk's Toggle All Cheats hotkey.** No code in any repo project; depends on window focus for the keypress; cheats cannot be cleanly turned off once applied.

### Decision
Option B. The QA harness writes the cheat file for the ROM under test, loaded disabled, and arms it with the hotkey. Wild shinies use a two-halfword code patch that redirects grass generation to the game's shiny branch; starters use an RNG freeze. Every code-patch line is guarded with an `Equal` compare. The QA install turns off cheat auto-save.

### Consequences
- `ShinyBotHunter/`, ApiHawk and the fork contain nothing for QA; plan task 4b.2 (write-range opcode) is dropped.
- Arming needs the EmuHawk window focused, so QA runs need the dev PC's desktop and do not run in the background.
- Cheat addresses are per game and ROM revision and live in the QA project, keyed like the game profile.

---

## QA recording uses PrintWindow, not ffmpeg gdigrab

Status: Accepted; refines "QA captures from outside the emulator"; **Superseded** in part by [QA video uses ffmpeg's gfxcapture; PrintWindow only for screenshots](#qa-video-uses-ffmpegs-gfxcapture-printwindow-only-for-screenshots) (the video)
Date: 2026-10-20

### Context
`ffmpeg -f gdigrab` on the EmuHawk window recorded blank white frames, because BizHawk draws the game with OpenGL. Win32 `PrintWindow` with the full-content flag captures it correctly, including when the window is partly covered.

### Decision
Screenshots and recordings both use `PrintWindow`; the recorder pipes 15 fps raw frames into ffmpeg for encoding. Capture stays outside the emulator, and run output stays uncommitted, as decided on 2026-10-17.

---

## QA cheats live in the QA project; QA saves live beside the repo

Status: Accepted
Date: 2026-10-20

### Context
Each game, generation and ROM revision needs its own cheat, so cheats are versioned assets that should be reviewed like code. Saves are personal game data tied to one owner's playthrough.

### Decision
- Cheats are stored per game and revision under `ShinyBotHunter.Qa/Cheats/<game>-<region>-<revision>/`. No deployable project (`ShinyBotHunter/`, `ApiHawk/`, `PokemonDashboard/`, the fork) contains QA code or cheats, and none references the QA project.
- Saves live outside the repo in a sibling folder, `../shinybothunterqasaves/` relative to the repo root, with a README describing each one. `Scripts/qa-load-save.ps1` copies one into the configured BizHawk install's Save RAM folder; an allow rule in `.claude/settings.json` lets the QA agent run that script unprompted. Nothing writes back to the source.

### Consequences
- Adding a game or revision to QA means adding a cheat folder and a save; no deployable code changes.
- A fresh machine needs the saves folder copied over by hand; the repo alone is not enough to run QA.

---

## Hunts act as a human would: the result is seen before it is logged

Status: Accepted
Date: 2026-10-25 (owner), recorded 2026-10-26

### Context
The Wishmaker Jirachi hunt first logged each Jirachi by parsing the save file Dolphin returned and never showed it. A pipeline can log a Pokémon no one has seen, which is not how the owner hunts.

### Decision
A hunt does what a human would do, visibly. Before the bot reads a Pokémon from memory and logs it, the Pokémon is on the emulator screen (its summary, or the encounter itself in a battle hunt) where an operator watching could see it and whether it is shiny. The read that is logged comes from the emulator's memory at that moment, not from a file. Decisions made from files (a save's prediction, a copy to keep) may still gate and check the cycle, but never replace the on-screen step.

### Consequences
- The Wishmaker Jirachi hunt opens the result in EmuHawk and shows the summary every cycle (its spec's G6, NFR-4, FR-17); about 40 s per cycle.
- A new hunt's spec states where in its cycle the Pokémon is on screen and which memory read follows; a plan that logs from a file alone is rejected at plan review.
- The same holds for a decision, not only a log line (owner, 2026-11-09, on the Pickup mode QA video): something a player could only know by looking (whether a Pokémon picked up an item) is decided with the screen that shows it open, and the memory read is taken there. The first Pickup build (#273) counted held items from the post-battle party read and opened the menu only when it already knew; a plan that decides from a memory read with nothing on screen is rejected at plan review.
- QA evidence includes a screen recording of at least one cycle when the presses change.

---

## Every emulator press is gated on the byte it writes; a doubled press is a bug

Status: Accepted
Date: 2026-11-02 (owner)

### Context
The Primo egg epic (#240) entered the easy-chat password on memory gates. QA found (#260) that `HgssEasyChatInput.ConfirmAsync` gated the Confirm A on the screen handler leaving the slots value, which the "Is this your answer?" question never does, so every Confirm timed out and was pressed again, and the retry landed on Yes. The hunt worked, the log said "pressing again", and the second A was in truth an unconfirmed press the game acted on. Earlier hunts had hand-timed macros for the same reason.

### Options
- **A. Accept retries as a safety net.** A gate that is wrong or loose still gets through; the cost is a press the game acts on without the bot knowing which one.
- **B. One gate per press, on the byte that press writes.** The byte is found on the emulator; a retry only when that byte proves the press was dropped.

### Decision
Option B, as engineering principle 2.19 and AGENTS.md rule 16. Every press names the byte that proves it landed; a wait ends in the awaited state, cancellation or a stale-timeout naming what it saw; a press that "works through the retry" is a bug to fix, not a log line to live with. #260 is required before the Primo branch reaches `main`.

### Consequences
- A plan lists, per press, the byte and where it was observed; the planner holds a plan that cannot.
- Research docs record the gate with the press; a QA run that logs "pressing again" on every cycle is a failed gate, not a pass.
- `MaxPresses`-style retry limits stay as the last resort for a dropped press; they do not excuse a wrong gate.

---

## Professor Elm's Pokégear call is not an obstacle

Status: Accepted
Date: 2026-11-02 (owner)

### Context
A QA runner's report on the first `hgss-primo-egg-hatch` failure blamed Elm's Pokégear call ringing during the walk. The call is cosmetic: unanswered, it runs no script, moves nothing and changes no byte the bot reads, so walking, routing and pacing continue through it. The emulator showed the real cause, the Violet City signpost at (488, 263) read by a held Up.

### Decision
No code, plan, scenario or report treats the call as a blocking state or dismisses it. A failure attributed to it, or to any other event that changes nothing in memory, is re-diagnosed on the emulator before it is written down (principle 2.20).

### Consequences
- The Primo and Togepi walks have no call handling and never will.
- A subagent's root cause is verified on the emulator before the orchestrator repeats it.
- 2026-12-27 (owner, "answer the rest of these as well. just to be safe"): the Phone Stones hunt answers Elm's calls, because a story call left ringing keeps Gina and Alan from calling ([spec](../specs/phone-stones.md), FR-4). It is that hunt's work, not an obstacle on a walk: everything above still holds for walks, routes and pacing, in that hunt too.

---

## Every Gen 3 shiny is checked with PKHeX

Status: Accepted
Date: 2026-11-15 (owner)

### Context
GBA emulators are unreliable: the Gen 3 RNG and clock as an emulator runs them can produce a Pokémon no cartridge could. A shiny like that counted as a find corrupts the data the hunts exist to collect. The RS starter hunt already checked its shinies with PKHeX through `LegalityService`; the RS wild hunt (#408) did not.

### Decision
Every shiny a Gen 3 hunt finds is checked with PKHeX (`LegalityService.Analyze`) before it counts as found. A shiny that fails is not a target: no alert, no stop, and the hunt carries on as for a Pokémon that is not shiny. The one exception is the Wishmaker Jirachi: it is unique and does not need the check (owner).

### Consequences
- A new Gen 3 hunt's spec names where its shiny is analysed.
- Pokémon that are not shiny are not analysed unless a hunt's config asks for it (the starter hunt's `LogLegalityForEveryEncounter`), so the check costs nothing between shinies.
- Today: the RS starter hunt (`StarterHuntEvent`, also run by `MultiStarterHuntEvent`) and the RS wild hunt (`RsBattleEvent`) analyse every shiny; `WishmakerJirachiEvent` is the exception. Both write an illegal shiny's encounter row marked so that it does not count as a shiny; the starter hunt analyses a shiny starter before writing its row (#421, owner: "yes make the starter hunt match").
- 2026-11-16 (owner, #414: "lets log it. the data will be useful in the future."): the RS wild hunt writes an illegal shiny to the encounter log with `IsShiny` false. `IsShiny` means "counts as a shiny", and a row with a shiny value of 0 to 7 and `IsShiny` false is one that failed the check. The dashboard's and Discord's shiny counts do not include it. The RS starter hunt does the same since #421, and still resets past the shiny.

---

## QA runs once, at the end of a feature

Status: Accepted
Date: 2026-11-24 (owner)

### Context
During the hunt plans and milestone builder feature (epic #508), each task's plan carried its own emulator, window and database checks, so the emulator was busy with QA between almost every merge. The owner: "why so much QA while working through this. can we QA at the end please". Until now this was recorded only in that feature's changelog ([spec](../specs/hunt-plans-and-milestone-builder.md), 2026-11-24).

### Decision
A task PR merges on its review and the local checks (`Scripts/ci-local.ps1`). Emulator, window and database QA runs once, on the feature branch tip, when every task has merged. Each task lists the checks it would have run on the feature's QA issue (as on #525), and the feature's scenarios are written and run from that list.

### Consequences
- No coder runs scenarios on a task branch; a task PR says what it did not verify on the emulator.
- The close-out names every check the feature's QA run did not make as not verified.

## Debug builds and the smoke run listen on this PC only

Status: Accepted
Date: 2026-12-19 (owner)

### Context
The bot listens on every network address so a dashboard on another PC can reach it (v0.1.7). Windows Firewall asks once per program path for a program that does, and every worktree, QA run and smoke run builds `ShinyBotHunter.exe` in a new folder: 21 paths had asked by 2026-12-19. The owner: "the constant allow request on shinyhunterbot app needs to stop".

### Decision
A Debug build and the smoke run (`--smoke`) listen on `localhost` only; a Release build without `--smoke` listens on every address as before. The operator's documented starts, the release `ShinyBotHunter.exe` and `dotnet run -c Release`, are Release builds. Keyed on the build configuration, not the environment, because `dotnet run -c Release` runs as Development through `launchSettings.json`.

### Consequences
- A Debug build cannot be reached from another PC.
- Firewall rules made for earlier build folders stay until the owner removes them; nothing here changes the firewall.

## Every hunt that finds a shiny alerts on Discord

Status: Accepted
Date: 2026-12-09 (owner)

### Context
The DPPt starter hunt shipped in v0.1.9 with no Discord alert on a shiny: its spec said a shiny parks "as today", and the RS starter hunt it copied never called the shiny alert. Asked whether it pings Discord, the owner: "they should all alert. but guess that was a big miss." The shared starter hunt gained its alert on the park in #834; until now the rule was written only in that issue and in [the DPPt starter spec](../specs/dppt-starter-hunt.md) (As built, item 24).

### Decision
Every hunt that finds a shiny sends the Discord shiny alert, and a hunt that parks on a shiny says so on Discord, so a shiny never waits silently for someone to look at the dashboard.

### Consequences
- A spec or plan that says a hunt handles a shiny "as today" or "like hunt X" is checked against what X really sends.
- The shiny QA scenario of a hunt asserts its Discord message.

## Broad catches kept by design

Status: Accepted
Date: 2026-12-20 (owner, "Include it")

### Context
Rule 10 and [principle 2.10](../engineering-principles.md#210-errors-are-loud-and-typed) allow a catch only to add context, map to an HTTP status, or keep a loop alive with the exception logged. Phase 2 made a general catch (CA1031) a build error and set 16 of them, in 10 files, back to `warning`, held at 16 by `ci-local` (R3 in [the agent readiness plan](../plans/2026-12-agent-readiness.md)). Item 8 of [Phase 7](../specs/agent-readiness-7-old-hunts.md) asked that each one that can name its exceptions does, and that the rest stay as a named list (#1237).

### Decision
These 9 general catches stay, each logging the exception object, for one of three reasons. A new general catch, or a new reason, needs the owner.

It keeps a dispose going:
- `Games/Bot.cs`, `DisposeAsync`, around the final save flush: the launcher below must still close EmuHawk when the save's retries run out.
- `Discord/DiscordBotService.cs`, `StopAsync`, around the logout and stop: Discord.Net's failures are no closed set, and `Startup` goes on to dispose the encounter flush and the stores.

It keeps a loop or a supervisor going:
- `BotControl/BotEventRunner.cs`, `RunEventAsync`, around the event task: teardown runs whatever a hunt throws.
- `BotControl/BotEventRunner.cs`, `RunEventAsync`, around the closing dashboard refresh: nothing awaits a finished event, so a throw there would be unobserved and never logged.
- `BotEvents/StarterHunt/MultiStarterHuntEvent.cs`, `HuntOneStarterAsync`, around one run of the wave: a second shiny in the same wave still parks.
- `Persistence/BackgroundLoop.cs`, `RunSupervisedAsync`: restarts the encounter writer, the catch writer, the count warm-up and the Discord send loop.
- `Discord/DiscordBotService.cs`, `OnReadyAsync`, around the command registration: the send loop starts after it, and Discord.Net reports a handler's throw only through its log without the exception.

A throw would close or reject a Pokémon that is found and not yet recorded:
- `BotEvents/StarterHunt/MultiStarterHuntEvent.cs`, `RunOneAsync`, around the pending shiny's Mongo write: naming the driver's exceptions there is refused by R12, and a throw would hand a live shiny's emulator to the cleanup that closes it.
- `Pokemon/LegalityService.cs`, `Analyze`, around PKHeX: a third-party parser on raw bytes has no closed set of failures, and the catch can only treat a shiny as legal, never reject one.

### Consequences
- CA1031 is held at 9 in `Scripts/warning-baseline.json`, and `.editorconfig` sets it back to `warning` only for the six files above.
- Narrowed or deleted: `Bot.DisposeAsync` catches only `InvalidOperationException` from the launcher and no longer wraps the two client disposes; the launcher's kill catches `Win32Exception` and `AggregateException`; `BizHawkClientBase.DisposeAsync` no longer wraps `Disconnect`, which is deleted; `AdminService.FollowHuntAsync` catches only `IOException` and `UnauthorizedAccessException` from the subscriptions file; the push in `PokemonPersistenceService.ReleaseHeldPhasesAsync` is not caught.
- Phase 2's reason "a dashboard push never fails a hunt" is withdrawn: a throw other than a file error in `FollowHuntAsync` now fails the Run or Resume request, or faults the hunt at a step change, with no Pokémon in play.

## One shiny alert title; nothing on Discord for a shiny reset past

Status: Accepted
Date: 2026-12-21 (owner)

### Context
The shiny alert's title differed by hunt: `encountered!`, `hatched!` and `received!`, and the starter hunts added what came next: `found on <copy>, waiting for its battle and Resume!` on the Diamond, Pearl, Platinum, Ruby and Sapphire starter hunt, and `found and saved on <copy>`, `not saved: waiting for Resume` or `not saved: its window is left open` on the HeartGold and SoulSilver one. A starter hunt with RequireFemale also posted its `!!!` line to Discord when it reset past a legal shiny that was not female (#834). The owner: "Dont ping for a skipped shiny. And keep the shiny ping consistent. Idk why it says waiting for its battle and resume". Asked what every shiny alert's title should be, he chose "`Shiny X found on <copy>!`"; asked what Discord should get when the starter hunt resets past a shiny under RequireFemale, "Nothing".

### Decision
Every shiny alert is titled `:sparkles: Shiny <name> found on <copy>! :sparkles:`, where `<copy>` is the game file the find is recorded under, and for a starter hunt the emulator's save copy (#1299). A shiny reset past under RequireFemale sends nothing to Discord; its `!!!` line stays in the backend's log. That shiny is not kept, so [Every hunt that finds a shiny alerts on Discord](#every-hunt-that-finds-a-shiny-alerts-on-discord) does not reach it, and that decision is unchanged.

### Consequences
- The title never says what to do next. The HeartGold and SoulSilver starter hunt's stop messages for a shiny that waits for Resume or is left on screen are unchanged.
- On the Diamond, Pearl, Platinum, Ruby and Sapphire starter hunt the shiny alert is the only Discord message at a park; no stop sentence is sent there. The alert is how that hunt says on Discord that it parks on a shiny. The instruction (play out the battle, then press Resume) is in the backend's log, and the card shows Waiting with Resume.
- A QA scenario that checks a shiny alert waits for that exact title.

## QA video uses ffmpeg's gfxcapture; PrintWindow only for screenshots

Status: Accepted; supersedes in part [QA recording uses PrintWindow, not ffmpeg gdigrab](#qa-recording-uses-printwindow-not-ffmpeg-gdigrab)
Date: 2026-12-21

### Context
The owner: "If you were recording the emulator you slowed it down. The way you record causes fps drops." `PrintWindow` makes the window's own thread draw, and BizHawk emulates on that thread, so a video taken with it 15 times a second takes time from the game. ffmpeg's `gfxcapture` filter (Windows Graphics Capture) takes the composed picture without asking the window to draw. Measured on 2026-12-21, 1800 frames a run in one Platinum emulator (#1304):

| Recorder | Frames a second |
|---|---|
| none | 59.77 and 59.82 |
| `PrintWindow` | 53.34 and 51.96 |
| `gfxcapture` | 59.81 and 59.80 |

`gfxcapture` showed the game in its right colours on Platinum, HeartGold and Sapphire, and on a covered, moved and restored window.

### Options considered
- **`gfxcapture` for the video, `PrintWindow` for a requested screenshot.** Chosen.
- **`PrintWindow` at a lower rate.** The loss gets smaller but stays, and the video is choppier.
- **Screenshots from ffmpeg too.** It needs a second output, and a scenario needs a picture taken after it asked, of a screen shown for well under a second.

### Decision
`record-window.ps1` records with `gfxcapture` and calls `PrintWindow` only when a scenario asks for a screenshot. `gdigrab` stays out.

### Consequences
- Emulator recordings need ffmpeg 8.1 or later. There is no fallback in the script: with an older one a run has screenshots and no emulator video.
- In a whole scenario the same day, `dppt-starter-newsave:pt`'s new save took 335.9 s with no recorder and 336.0 s with this one, against 360.8 to 381.9 s with the `PrintWindow` video.
- A screenshot asked for after the emulator has closed is not written, where it used to be the last picture.

## Encounter rows are committed before their counts

Status: Accepted; supersedes in part the 2026-12-10 row "Query speed: totals come from a counts table" of the [Agent readiness plan's Decisions](../plans/2026-12-agent-readiness.md#decisions)
Date: 2026-12-23 (owner, relayed by the plan session)

### Context
Since Phase 6 (#1214) `PostgreSQLEncounterDao.ProcessAsync` wrote each batch's `encounters` rows and its `encounter_counts` upserts in one transaction. When an upsert failed, the rows rolled back with it, the supervised loop logged the fault and went on, and that batch of encounters was lost. The owner: "im not sure i like it in one transaction. the encounter rows are the source of truth so i think we should run that first. i wouldn't want to lose source of truth over a count that can drift and rebuilt later."

### Options considered
- **One transaction (Phase 6).** The totals can never differ from the rows, and a failed total loses the encounters it counts.
- **The rows first, the counts after.** Chosen.
- **A catch or a retry around the upserts as well.** Not needed: the supervised loop already logs the exception and goes on to the next batch, and the start check and `--rebuildcounts` already find and repair a difference.

### Decision
A batch's encounter rows are committed first, on their own. Its upserts run after, each committed by itself. This replaces "updated in the same transaction as the encounter insert". The rest of that row stands: the totals are a Postgres table, and the encounter table is the source of truth.

### Consequences
- A failed upsert, or a backend killed between the rows and their upserts, leaves the totals behind the rows. The upserts still to come in that batch are skipped too, so its later rows are stored and not counted.
- The running dashboard still shows the right counts, because its cache was raised before the write. After a restart it reads the low totals.
- The check at start reports the difference and `--rebuildcounts` repairs it. Nothing repairs it by itself.
- "Exact by construction", in the plan's row on continuous aggregates, no longer holds as written. That row's choice, no continuous aggregate, stands.
- The check is one statement and reads one snapshot. A snapshot between a batch's rows and its last upsert reports a difference that is gone a moment later. The check runs once, right at start, so this is possible and not expected; a rebuild then does no harm.
- A rebuild beside a running bot can count an encounter twice: its row is committed before the rebuild locks `encounters`, and its upsert reaches `encounter_counts` after the rebuild has asked to drop the old table. The upsert waits and then adds to the new table, which already counts the row. The next start's check finds it. The guide says to stop the bot first.
- A failed insert still drops its batch, as before.

## The Diamond scenarios send the cheat hotkey without keyboard focus

Status: Accepted; supersedes only how the key is sent in [QA forces shinies with BizHawk cheat files armed by hotkey](#qa-forces-shinies-with-bizhawk-cheat-files-armed-by-hotkey)
Date: 2026-12-29 (the owner's suggestion; the mechanism is the orchestrator's, #1509)

### Context
The hotkey was a real key press, so EmuHawk had to be in front. In one run of the four Diamond cheat scenarios two failed because another window was in front, and one because the game paused while EmuHawk was. The owner, on 2026-12-29: "If a hotkey is needed for cheats you may use hotkey", and later that day: "find a way to hotkey where me using the PC doesn't block it would be my suggestion."

### Decision
The cheat files and Toggle All Cheats stay, as the owner allowed. How the key gets there is the orchestrator's way of doing what the owner suggested, not the owner's ruling:
- The harness writes the key into BizHawk's own key pipe, `bizhawk-pid-<pid>-IPCKeyInput`, of the one EmuHawk the run started: Shift, Ctrl and Alt released, then F24 down and up.
- BizHawk drops such a key with no window in front unless background input is on for keys too (`AcceptBackgroundInputControllerOnly` false), and that lets the PC's own keys and clicks in. So the run launches with Sound On from a config copy, `config_sound_on.ini`, in which Toggle All Cheats is on F24 and every other hotkey and every NDS controller binding is empty. The install's `config.ini` is only read, and its sound stays off.

It was proven on the emulator on 2026-12-29 with EmuHawk never in front: the cheat went on and off, 17 other keys sent through the pipe did nothing, and the bot's button and touch macros worked with the bindings empty. Real typing and clicks at the PC were not tried.

### Consequences
- The Diamond scenarios do not need EmuHawk in front. They still need the desktop unlocked for the recording. The Platinum scenarios (2026-12-30, #1525) send the key the same way.
- The HGSS and RS scenarios still focus EmuHawk and press Ctrl+Shift+F12, so what the older section says about focus stays true for them until #1436 moves them over.
- Nothing is added to `ShinyBotHunter/`, ApiHawk or the fork.
- A killed run can leave the config copy behind. The next start refuses it, naming the file.

## Three HGSS and RS scenarios send the cheat key through the pipe too

Status: Accepted; widens [The Diamond scenarios send the cheat hotkey without keyboard focus](#the-diamond-scenarios-send-the-cheat-hotkey-without-keyboard-focus)
Date: 2026-12-30 (#1436)

### Context
The section above left the HGSS and RS scenarios on the focused hotkey until #1436. In the fishing hunt's QA three of them failed because another window had the keyboard. The owner, on 2026-12-29: "shinybot orchestrator figured out how to the hotkey runs so you should do those".

### Decision
`hgss-wild-catch-resume`, `rs-milestone-gender` and `rs-wild-shiny` send F24 through the key pipe, from the same kind of config copy. In that copy the GBA controller's bindings are empty as well as the NDS ones.

### Consequences
- These three no longer need EmuHawk in front.
- The other HGSS and RS cheat scenarios, `hgss-fishing-shiny` among them, still focus EmuHawk and press Ctrl+Shift+F12. #1436 stays open for them.
