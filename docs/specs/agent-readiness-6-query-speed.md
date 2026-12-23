# Agent Readiness, Phase 6: Query Speed

Status: Implemented (P1 to P6, and the #1224 follow-up), on `main` since 2026-12-20. The owner's answer on production reads is pending (Open questions)
Last updated: 2026-12-23
Related: [Agent readiness plan](../plans/2026-12-agent-readiness.md) (Phase 6, "Query speed spike", the query-speed rows of "Decisions"), [Count queries spec](count-queries.md), [Feature workflow](feature-workflow.md), [System overview](../architecture/system-overview.md)

## Summary

The first counts load of a game takes milliseconds and stays flat as the encounter table grows. Totals come from a counts table updated after each encounter insert is committed; the encounter table is read only for the since-last-shiny counts, the per-hour rate and analytics. The plan's Phase 6 table and its decisions of 2026-12-10 are the design; this doc orders the tasks and adds the conditions on them.

Branch: `feature/agent-readiness-6-query-speed`, cut from `main` at `f0179313` (Phase 5 merged).

## Requirements

| ID | Requirement | Plan task |
|---|---|---|
| Q1 | The cold load logs its four steps separately: the counts query, the progress query, the Mongo caught list and building the tree | 6.1 |
| Q2 | The encounter hypertable's chunks are 30 days long, existing rows included; every row is unchanged by the migration | 6.2 |
| Q3 | A partial index on (`Game`, `Milestone`, `GameFileName`, `Timestamp` descending) where `IsShiny` exists | 6.3 |
| Q4 | `GetPhaseProgressAsync` finds each file's and phase's last encounter and last shiny by index lookup and counts only the rows after the last shiny. It returns the same rows as today's query, `Held` included | 6.4 |
| Q5 | Table `encounter_counts`, key (`Game`, `Milestone`, `GameFileName`, `FormCode`, `Species`), columns `Encounters` and `ShinyEncounters`. Its migration fills it from the encounter table. `ProcessAsync` adds each batch to it with an upsert after the insert is committed. `GetCountsAsync` reads it and returns the rows today's query returns. `BuildGameCache` and everything above it are unchanged | 6.5 |
| Q6 | A setup command rebuilds the counts beside the old ones and swaps them in one transaction. At startup a background check compares the table with the raw rows and, on any mismatch, logs an error naming the rebuild command. It never rebuilds by itself (decision of 2026-12-10) | 6.6 |
| Q7 | The backend loads each game's counts when it starts, so the first card does not wait | 6.8 |
| Q8 | The count queries spec, the persistence section of the system overview, and the guide's data, updating and versions pages describe the counts table and the migrations | 6.7 |

## Tasks

One at a time, in this order. Each task's docs go in its own PR (Q8 is met across them, not by a last docs task).

| # | Task | Requirement | Conditions |
|---|---|---|---|
| P1 | The cold load's step timings | Q1 | A log change only. Same message shape as today plus one elapsed figure per step |
| P2 | Monthly chunks | Q2 | One migration that rewrites the table in one transaction: copy every row into a new hypertable with a one-month interval (TimescaleDB stores it as 30 days, epoch-aligned), build the indexes after the copy, drop the old table and give the new one the old names, so EF's names are unchanged. The entity's `ChunkTimeInterval` becomes `"1 month"`. Writes wait for the transaction; the guide's updating page says it runs with the bot stopped and needs free disk about equal to the database's size |
| P3 | Shiny-only index and the progress query | Q3, Q4 | The index in its own migration. The equality check (below) must show every row equal before the PR merges |
| P4 | The counts table | Q5 | One migration that creates and fills the table. The insert and the upsert share one transaction; a run on the throwaway container, driving the real DAO with an upsert made to fail after the insert was sent, proves a failed upsert leaves no encounter row, and the PR carries its source and output. Changed 2026-12-23 (#1324): the insert is committed first, so a failed upsert keeps the encounter rows and leaves the totals behind. The equality check must show `GetCountsAsync` equal to today's query |
| P5 | Rebuild and check | Q6 | The rebuild is a `SetupCommands` argument. A hand-made mismatch on the Docker database is logged, and the rebuild clears it |
| P6 | Warm the counts at startup | Q7 | A few lines. After P4, so the warm-up is fast |

### The equality check

The unit tests stay hermetic. P2 to P4 check on a throwaway TimescaleDB container (PostgreSQL 18, TimescaleDB 2.26.3, production's version) restored from a local copy of the newest nightly dump from the owner's backup share; the share itself is only read. The September backup, `D:\Backup-09-13-26\backup`, is TimescaleDB 2.28.1 and restores only into that version. P3 and P4 compare the new query with today's after the migrations of P2 to P4 run on it. Every game's rows must match exactly. Nothing connects to production; the check is a script under `Scripts/` or a step of `ci-local -Smoke`, decided in P3's plan, and the dump's path is never committed.

## QA

No emulator. The changes are in the persistence layer; the checks are the equality check, the hermetic tests and `ci-local -Smoke`. A release with these migrations is the owner's call, as is running them on production.

## Open questions

1. Task 6.1 also reads production, without changing it: the chunk count, `Heap Fetches` in `EXPLAIN (ANALYZE, BUFFERS)` and `max_parallel_workers_per_gather`, and its "done when" is the 39xx ms split by step on a real cold start. This session never runs anything against production. Proposed: P1's log ships with the phase, so the split comes from the owner's first start of the release; the three reads are a read-only SQL file the owner runs and pastes back, or are skipped, since the design was settled on the backup. Owner's answer pending.

## Changelog

- 2026-12-19: first version, from the plan's Phase 6 table and decisions.
- 2026-12-20: P2 rewrites the table instead of merging chunks (owner). `merge_chunks` refuses chunks with a gap between them, and `'1 month'` is stored as 30 days, epoch-aligned. A spike on the 2026-12-19 nightly dump (2,536,687 rows, 228 daily chunks, TimescaleDB 2.26.3) rewrote it into 9 chunks in 8.4 s with every row and count equal; a write during it waited about 6 s and then landed. The equality check moves to that dump and version.
- 2026-12-20: P4's failed-upsert proof is a run on the throwaway container, not an xUnit test: the unit tests stay hermetic, and no hermetic test can show Postgres rolling back (plan review on #1214).
- 2026-12-23: the encounter rows are committed before their counts (#1324, [decision](../decisions/global.md#encounter-rows-are-committed-before-their-counts)); the Summary, Q5 and P4 say so.
