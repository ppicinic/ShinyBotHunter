# Agent Readiness, Phase 1: Checks On, With Baselines

Status: Implemented; merged to `main` in PR 860 (2026-12-11)
Last updated: 2026-12-10
Related: [Agent readiness plan](../plans/2026-12-agent-readiness.md) (Phase 1, "Rules and their messages", "Source layout"), [Feature workflow](feature-workflow.md), [Engineering principles](../engineering-principles.md)

## Summary

Phase 1 of the agent readiness plan. The plan is the design; this doc only says what this phase delivers and how its baselines work. Where the two disagree, fix the plan.

Outcome: every rule R1 to R19 in the plan's "Rules and their messages" table runs under `Scripts/ci-local.ps1` and reports with its message. No existing violation is fixed and no rule is an error. A new violation fails `ci-local`, because each rule has a baseline of today's violations that can only shrink.

## Requirements

The requirement IDs are the plan's rule IDs. The message of each rule is the draft message in the plan's table.

| ID | Mechanism in this phase | Baseline | Task |
|---|---|---|---|
| R1 `Task.Delay`, `Thread.Sleep` | Banned API (RS0030) | per file | T3, T8 |
| R2 raw presses | Banned API (RS0030) | per file | T3, T8 |
| R3 general or empty catch | CA1031 | total | T2, T8 |
| R5 `Console.Write` | Banned API (RS0030) | total | T3, T8 |
| R6 blocking on async | Banned API (RS0030) | total | T3, T8 |
| IDE0130 namespace matches folder | SDK analyzer | total | T2, T8 |
| R4 no QA reference in deployable projects | Repo-rules test | none (no violations today) | T5 |
| R7 package allowlist | Repo-rules test | the allowlist file | T5 |
| R13 flavor-named files under `Games/<flavor>/` | Repo-rules test | per file | T5 |
| R14 commands in instruction files exist | Repo-rules test | none (T1 makes it pass) | T1, T5 |
| R16 no warning or lint suppressions | Repo-rules test | none (no violations today) | T5 |
| R17 comment-line count per file may not rise | Repo-rules test | per file, generated | T6 |
| R18 comment pattern bans | Repo-rules test | per file count | T6 |
| R9, R10, R11, R12, R19 dependency rules | Dependency test over compiled symbols | per reference | T4 |
| R8 dashboard calls the backend through one client | ESLint | total | T7, T8 |
| R15 QA specs use shared helpers and polls | ESLint | total | T7, T8 |

## Baseline mechanics

**Test baselines (T4, T5, T6).** One committed text file per rule under `ShinyBotHunter.Tests/Baselines/`, one line per known violation. Running the tests with `UPDATE_BASELINES=1` removes lines that are no longer violations and lowers counts that fell. A new line or a raised count is refused: it is named with its message (both numbers for a count), nothing is written to that rule's file, and the test fails. A real addition is a hand edit of the file, in a PR whose plan names it; that includes a package added to the R7 allowlist and a backward reference that a Phase 4 move turns from `R19 legacy X -> Y` into `R19 X -> Y`. The test fails in both directions: on a violation that is not in the file, and on a line in the file that is no longer a violation. So a baseline shrinks in the PR that fixes the violation and never grows silently.

**Dependency baseline identity.** A line is `RuleId SourceType -> TargetType`, each type named by its containing types and its name, with no namespace and no file path (`R19 Bot -> BotService`, `R19 Outer.Inner -> GameState`). Phase 4 changes the namespace of every type it moves, so a namespace in the line would rewrite the baseline on every move; two types that share a name collapse into one line. Folders are how a reference is judged; the type pair is how a known crossing is recognised. A file move in Phase 4 therefore does not rewrite the baseline, and a line that disappears means the crossing was closed. An R19 crossing into or out of a legacy folder is written `R19 legacy SourceType -> TargetType`, in the same `R19.txt`; a backward reference between two ranked folders is `R19 SourceType -> TargetType`. When a move turns a legacy crossing into a ranked backward reference, the line changes, so the new backward reference fails the test until it is added on purpose.

**What R19 judges before Phase 4.** The order table is the plan's ("The design: one direction"), held as data in the test. A source file's folder is its path under `ShinyBotHunter/`; `Games/Hgss`, `Games/Rs` and `Games/Dppt` rank separately from `Games`. Folders in the table that exist today are ranked. The legacy folders `Service/`, `Bot/`, `Context/`, `Util/`, `Scripts/` and `Tools/` have no rank: for a reference into or out of one of them the rule is "no new cross-folder reference outside the baseline". As files move into ranked folders the real rule takes over. `Startup.cs` and `Program.cs` are exempt.

**Analyzer and lint ratchet (T8).** `ci-local` builds the backend non-incrementally, counts warnings by rule, prints the table and compares it with `Scripts/warning-baseline.json`. R1 and R2 are counted per file; the other analyzer rules are totals, and ESLint is counted per rule ID in each project (R8 and R15 are the `no-restricted-syntax` counts). A count above the baseline fails; a count below it fails too, with a message saying to lower the baseline in this PR. `-UpdateBaseline` only lowers: if any count is above its baseline, or a key the file lacks is above 0, it names each with both numbers, writes nothing and fails; a real raise is a hand edit of the file in a PR whose plan names it. RS0030 is one diagnostic ID for four rules; the count separates them by the banned symbol in the message. If a per-path `.editorconfig` exemption cannot separate R1's allowed files from R5's, nothing is exempted by path and the per-file baseline carries the allowed sites, named in the baseline's header.

**Dependency check is a test, not an analyzer.** NsDepCop was ruled out from its documentation (3.3.0): no per-rule message, no baseline of specific references, no file-name rules (R12), and it judges namespaces where the rules are written in folders. A backward reference therefore fails `dotnet test` under `ci-local`, not the compiler.

## Measures

The dependency test's symbol walk also prints the first three rows of the plan's "How we will know it worked" table: top-level folders in a dependency cycle, folder pairs that use each other, and references that point backward in the order. T4 writes today's numbers into the plan's "Today" column.

## Added

| Added | Kind | Reason |
|---|---|---|
| `Microsoft.CodeAnalysis.BannedApiAnalyzers` | dev-only analyzer package, backend | Per-symbol bans with our messages |
| `Microsoft.CodeAnalysis.CSharp` | package, test project only | The dependency test compiles the backend sources to read symbols |
| `.editorconfig`, `Directory.Build.props`, `BannedSymbols.txt` | config files | Hold the rules. The props file must not apply to `ApiHawk/` |
| `ShinyBotHunter.Tests/Baselines/` | folder | The test baselines |
| `Scripts/warning-baseline.json` | data file | The analyzer and lint ratchet |
| `.gitattributes` | config file | Keeps the baselines LF, so a regenerate with no change leaves `git status` clean under `core.autocrlf` |
| tsconfig, ESLint config and `lint`/`typecheck` scripts in `ShinyBotHunter.Qa/dashboard` | config | QA specs had no lint or type check |

## Tasks

Chains: T1 → T5 → T6; T2 → T3; T4; T7; then T8.

| Task | Plan task | What |
|---|---|---|
| T1 | 1.7 | Correct the instruction files |
| T2 | 1.1 | `.editorconfig` and analyzer settings |
| T3 | 1.2 | Banned-API list |
| T4 | 1.3 | Dependency test and measures |
| T5 | 1.4 | Repo-rules test |
| T6 | 1.6 | Comment ratchet |
| T7 | 1.5 | ESLint and type settings for dashboard and QA |
| T8 | new | `ci-local` wiring and the warning ratchet |

Each rule's PR records a planted-violation proof: plant one, see the message, remove it. T4 also keeps permanent test cases that run the checker on a small in-memory compilation.

## QA

No emulator QA: the phase changes no runtime code. On the feature tip:

1. `ci-local` passes with the new steps.
2. `git diff main -- ShinyBotHunter` shows no `.cs` change; dashboard `src` changes are type annotations only, read line by line.
3. ApiHawk still builds on the dev PC.
4. One non-emulator Playwright spec (`dashboard-alive`) runs.
5. The build half of `Scripts/build-release.ps1` runs once; nothing is published.

If a task turns out to need a backend source change, the scenario for that code is agreed with the plan session before the task merges.

## Results on the feature tip (449c423, 2026-12-10)

- `ci-local`: PASS, 12 of 12 steps, 4:21 (8 steps and 4:13 before). Every warning count equals `Scripts/warning-baseline.json`; the numbers are in the plan under Phase 1.
- Test baselines: R7 44 allowed packages, R11 10, R12 27, R13 23, R19 680 (655 legacy, 25 ranked backward), R17 223 files, R18 123 files; R4, R9, R10, R14 and R16 have no violations.
- `git diff main` shows no backend `.cs` change and no change under `PokemonDashboard/src`.
- `Scripts/build-release.ps1` into a scratch folder: exit 0, both files built; this includes the ApiHawk build. Nothing published.
- Playwright: the spec listing is unchanged (103 tests in 103 files). `dashboard-alive` and `dashboard-themes` were run and both fail; `dashboard-alive` fails the same way on `main` (#857), so neither is a passing check and neither is caused by this branch.
- Not covered by any rule: comment counts in TypeScript (QA specs about 3,170 lines, dashboard `src` about 570); files with no namespace (IDE0130 reports only a wrong one).
- After the plan session's target review, T9 (#858) was merged and `ci-local` passed again on 2123d09: 12 of 12 steps, 4:20, same counts.
- `dashboard-themes` was then run on `main` and fails the same way there, so both failing specs predate the branch (#857).
- No emulator QA was run, as agreed for this phase.

## Out of scope

Fixing any reported violation, switching any rule to error, and moving any file: phases 2 to 4.

## Changelog

- 2026-12-10: first version.
- 2026-12-10: T4 review: dependency baseline lines name types without namespaces; legacy R19 crossings get their own `R19 legacy` line form; the measures go in the plan's "Today" column.
- 2026-12-10: T5 plan review: R4 and R16 have no violations today, so they are plain asserts with no baseline file.
- 2026-12-10: T8: ESLint warnings are ratcheted per rule ID in each project, not only R8 and R15.
- 2026-12-10: all eight tasks merged to the feature branch; results recorded.
- 2026-12-10: T9: `-UpdateBaseline` refuses to raise a count; R2 is also banned on `Bot` and `BizHawkCommandClient`; `.gitattributes` keeps the baselines LF.
- 2026-12-11: #868: `UPDATE_BASELINES=1` only removes lines and lowers counts; a new line or a raised count is refused and is a hand edit.
