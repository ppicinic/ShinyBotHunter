# Count Queries Spec

Status: Implemented 2026-10-21 (plan phase 3, epic #67) with the divergences in the Implementation section
Last updated: 2026-12-25
Related: [Code review 2026-10, section 1](../reviews/2026-10-code-review.md#1-query-performance-slow-first-load-of-counts), [Improvement plan, phase 3](../plans/2026-10-cleanup-and-hardening.md), [Decisions](../decisions/global.md)

## Summary

A cold dashboard load of one phase takes 10 to 30 seconds against 1 to 2 million encounter rows. The cause is the shape of the load, not the row count: the counts cache is filled one leaf at a time, each leaf is its own round trip (about 130 for a phase of ten Pokemon), every count is a full scan because the table has no secondary index, and all of it is serialised behind one static semaphore.

This spec replaces the per-leaf loads with **three round trips per game**: one read of the game's rows of `encounter_counts`, a table of totals the bot updates after each insert is committed; one phase-progress query, which finds its times through two indexes instead of a full pass; and one Mongo find for caught shinies. The cache tree is built in memory from those result sets. The owner's call (2026-10-21): the indexes alone are not enough, the query shape changes; and there is no cache invalidation, because the cache is keyed by the values stored in the rows, not by phase definitions.

Target: cold load of any phase under one second; warm loads cache-only, as today.

## Goals

- G1: first load of a game's counts is a fixed, small number of queries regardless of how many phases, Pokemon or game files it has.
- G2: no change to what the dashboard receives (`GameEncounterResponse` and friends keep their shape) and no change to the write path.
- G3: the in-memory increments on new encounters and catches keep working unchanged.
- G4: `IEncounterDao` shrinks from about 25 count methods to three.

## Non-goals

- Changing the storage split. Postgres keeps encounters; Mongo keeps caught Pokemon (decided 2026-10-17).
- Continuous aggregates or any Timescale feature beyond the hypertable that exists. Reconsider only if the measured result misses the target.
- Cache invalidation. Phase definitions decide what the dashboard asks for, not what the data holds; a key with no rows reads as zero.

## Requirements

| ID | Requirement | Priority | Acceptance |
|---|---|---|---|
| FR-1 | Loading a game's counts issues at most 4 database round trips (3 Postgres, 1 Mongo) plus the caught-shinies list. | Must | Counted in the backend log, or in the QA scenario. |
| FR-2 | Every number the dashboard shows today is identical after the change. | Must | A test builds the tree from a fixed row set and checks every level; the QA `counts-cold-load` scenario compares against the old implementation's numbers on the same seeded data. |
| FR-3 | Cold load of a phase on a 1M-row table is under 1 second. | Must | Measured by the `counts-cold-load` QA scenario. |
| FR-4 | Increments on new encounters and catches behave as today. | Must | Existing behaviour, covered by the Route 33 QA scenario. |
| NFR-1 | No new packages, no new stores, no new config keys. | Must | |

## Current shape (for reference)

`PokemonPersistenceService` holds, per game, a tree:

```
GameEncounterCache
  AllPokemonCounts                        totals for the game
  PokemonEncounterCache[key]              per Pokemon key (form code, or "#<species>")
  PhaseEncounterCache[phase]
    AllPokemonCounts                      totals for the phase
    PokemonEncounterCache[key]            per Pokemon key within the phase
    PhaseCount                            encounters in the phase since the last shiny; after a shiny, that phase's length, the shiny included, until Run/Resume on the game file or the next encounter
  LatestEncounters                        last 20
  CaughtPokemon                           caught list
  GameLevelCache[gameFileName]            the same tree again, per ROM copy (no LatestEncounters)
```

Each `PokemonCounts` is `Encounters`, `ShinyEncounters`, `ShiniesCaught`. Today every node is filled by its own pair of `LongCountAsync` calls (`PostgreSQLEncounterDao.cs:46-115`), each `PhaseCount` by two more (`:116-141`), and each `ShiniesCaught` by a Mongo `CountDocuments`.

## Design

### Postgres: one grouped count query per game

```sql
SELECT "Milestone", "GameFileName", "FormCode", "Species",
       COUNT(*)                                AS encounters,
       COUNT(*) FILTER (WHERE "IsShiny")       AS shiny_encounters
FROM encounters
WHERE "Game" = @game
GROUP BY 1, 2, 3, 4;
```

One row per distinct (phase, ROM copy, form, species). That is hundreds to a few thousand rows for a game, not millions. Every count in the tree is a sum over a subset of these rows:

| Tree node | Rows summed |
|---|---|
| game `AllPokemonCounts` | all |
| game `PokemonEncounterCache[form]` | `FormCode = form` |
| game `PokemonEncounterCache["#id"]` | `Species = id` |
| phase `AllPokemonCounts` | `Milestone = phase` |
| phase `PokemonEncounterCache[form / #id]` | `Milestone = phase` and the key match |
| `GameLevelCache[file]` and everything under it | the same, with `GameFileName = file` added |
| `PokemonEncounterCache["#id;m"]` / `["#id;f"]`, at each of these levels | the `#id` rows with `Gender = 1` / `Gender = 2` |

The builder is a pure function `rows -> GameEncounterCache`, which is what the unit test covers.

### Postgres: one phase-progress query per game

`PhaseCount` is "encounters in this phase since its last shiny", for the phase across all ROM copies and for each ROM copy; since 2026-12-05, after a shiny it is that phase's length, the shiny included, until Run/Resume on the game file or the next encounter, and a group whose last row is a shiny loads that way ([phase-count-holds-after-shiny.md](phase-count-holds-after-shiny.md)). One query gives both (the 2026-10 design as written then):

```sql
WITH last_shiny AS (
    SELECT "Milestone", "GameFileName",
           MAX("Timestamp") FILTER (WHERE "IsShiny") AS last_shiny_at
    FROM encounters
    WHERE "Game" = @game
    GROUP BY 1, 2
)
SELECT e."Milestone", e."GameFileName", COUNT(*) AS since_last_shiny
FROM encounters e
JOIN last_shiny l ON l."Milestone" = e."Milestone" AND l."GameFileName" = e."GameFileName"
WHERE e."Game" = @game
  AND (l.last_shiny_at IS NULL OR e."Timestamp" > l.last_shiny_at)
GROUP BY 1, 2;
```

That is the per-ROM-copy value. The phase-level value today (`GetCurrentPhaseCount(game, phase)`) counts since the last shiny across all copies, which is not the sum of the per-copy values. It needs the same query grouped by `"Milestone"` alone; the two can be one query with `GROUPING SETS (("Milestone", "GameFileName"), ("Milestone"))`, or two cheap queries. Either is fine; the builder reads both results.

### Postgres: latest encounters

`GetLatestEncounters(game)` stays as it is: one `ORDER BY "Timestamp" DESC LIMIT 20`. With the index below it is an index scan.

### Postgres: encounter rate

`GetEncountersPerHour` (two variants) is not part of the cold load, but it runs a raw bins query and then a second LINQ query for the first and last timestamps. Merge them into one query that returns the bins plus `MIN`/`MAX` over the same window, and make `GameFileName` an optional filter so the two methods become one.

### Indexes

One migration:

```sql
CREATE INDEX encounters_game_milestone_file_time
    ON encounters ("Game", "Milestone", "GameFileName", "Timestamp" DESC)
    INCLUDE ("IsShiny", "FormCode", "Species");
```

A second migration adds `encounters_shiny_game_milestone_file_time` on (`Game`, `Milestone`, `GameFileName`, `Timestamp` DESC), holding only shiny rows. The phase-progress query walks each game's (milestone, file) pairs and finds each file's last, last-shiny and previous-shiny times through the two indexes, then counts only the rows after each since point. The counts do not read `encounters`: `GetCountsAsync` reads `encounter_counts`, one row per game, milestone, game file, form, species and gender (164 on the 2026-12-19 nightly dump, before gender was in the key), filtered on `Game`, the primary key's leading column. On a Timescale hypertable each index is created per chunk, so the progress query still visits every chunk; both queries are issued once per game and cached rather than per request.

### Mongo: one aggregation per game for caught shinies

Replace the eleven `GetAllCaught*CountAsync` methods with one `$group`:

```
[{ $match: { Game: <game>, "Pokemon.IsShiny": true } },
 { $group: { _id: { phase: "$Phase", file: "$GameFileName", form: "$Pokemon.FormCode", species: "$Pokemon.Species" }, n: { $sum: 1 } } }]
```

`ShiniesCaught` at every tree node is a sum over these rows with the same subset rules as above. `GetAllCaughtShiniesAsync(game)` (the list the dashboard shows) stays; the builder no longer filters it in memory per ROM copy, it groups it once.

### Cache loading

`GetOrLoadCacheAsync` becomes: if the game is not loaded, take the per-game lock, run the four queries, build the tree, store it. The per-form, per-phase and per-ROM-copy lazy loaders and their semaphore blocks (`PokemonPersistenceService.cs:189-340`) are deleted. A key the dashboard asks for that has no rows is created on demand with zero counts, exactly as `TryAdd` with a fresh `PokemonCounts` does today, so increments for a brand-new form or phase still have a node to land on.

The static semaphore becomes one `SemaphoreSlim` per game (or one global, held only for the load), so two games loading do not serialise.

### What does not change

- The write path: channel consumer, `Increment` on the tree, DAO queue, notifications.
- The DTOs the controllers return and the dashboard reads.
- `Increment` logic on `PokemonCounts`, `PhaseEncounterCache` and `GameEncounterCache`.

### `IEncounterDao` after

```
Task<List<CountRow>>      GetCountsAsync(GameFlavor game);          // grouped counts
Task<List<ProgressRow>>   GetPhaseProgressAsync(GameFlavor game);   // phase count (held after a shiny), per phase and per phase+file
Task<List<PokemonData>>   GetLatestEncounters(GameFlavor game);     // unchanged
Task<double>              GetEncountersPerHour(GameFlavor game, string phase, string? gameFileName);
void Init(); Task WriteToQueueAsync(...)                            // unchanged
```

`MongoCaughtPokemonDao` loses the eleven count methods; the catches are counted from `GetAllCaughtShiniesAsync(game)` in the builder (see Implementation), so no `GetCaughtCountsAsync` was added.

## Test cases

| Case | Setup | Expected |
|---|---|---|
| Tree builder, game level | 6 rows across 2 phases, 2 files, 3 forms, one shiny | every node's three counts match hand-computed sums |
| Tree builder, missing key | dashboard asks for a form with no rows | node exists with zeros; an increment on it works |
| Phase progress | rows with shinies at known timestamps | since-last-shiny per phase and per phase+file match; phase with no shiny counts all rows |
| Species key | two forms of one species | `#species` sums both forms; each form counts only itself |
| Encounter rate | 24 hourly bins with gaps | same result as the current two-query implementation |
| Cold load (QA) | 1M seeded rows, cheat-free | under 1 s; numbers equal to the old implementation on the same data |

## Rollout

1. Migration with the index (ships alone; already a win).
2. New DAO methods alongside the old ones; the tree builder with its tests.
3. Switch `GetOrLoadCacheAsync` to the builder; run the QA cold-load comparison.
4. Delete the old DAO methods and the lazy loaders.

## Open questions
None. The dashboard's phase card (`PhaseCard.tsx:24-32`) reads the per-ROM-copy phase count when a copy is selected and the game-level count otherwise, so both values stay and the phase-progress query returns both groupings.

## Implementation (2026-10-21)
Shipped as plan rows 3.2 to 3.5 under epic #67 (PRs #94, #101, #104). Divergences from the design above:
- No Mongo aggregation. The builder counts catches from the caught list the load already fetches, so a cold load is 3 Postgres queries plus that list (FR-1 is met with one fewer round trip) and no `CaughtCountRow` exists.
- No `"Pokemon.IsShiny": true` filter. `IsShiny` is a computed getter the documents may not store, and the old loaders counted every caught document; FR-2 (identical numbers) wins.
- Caught documents without a `GameFileName` (written before May 2026) count at the game, phase and form levels and create no per-ROM-copy node, as the old loaders did.
- Phase progress is one statement with `UNION ALL` for the two groupings, because `GROUPING SETS` would apply one "since last shiny" filter to both.
- Measurement on the local QA database (2M synthetic rows, 366 chunks): the grouped query ran in 850 ms before and after the index (planner kept seq scans; 353 ms index-only with `enable_seqscan = off`); a cold phase load went from 18.6 s to 5.2 s and a warm load is about 40 ms. FR-3 is measured by the owner on the real database.
- 2026-12-05: `ProgressRow.Held`; a group whose last row is a shiny loads held with the length of the phase that shiny ended ([phase-count-holds-after-shiny.md](phase-count-holds-after-shiny.md)).
- 2026-12-06: `PhaseEncounterResponse.WaitingKeys`, the shiny on a milestone's count whose catch is not yet checked; the card leaves it out of the row's missed number ([missed-count-waits.md](missed-count-waits.md)).
- 2026-12-19: the cold-load log line carries each step's milliseconds: `CountsMs` (count query), `ProgressMs` (progress query), `CaughtMs` (Mongo caught list), `BuildMs` (building the tree); they add up to `ElapsedMs` (#1211).
- 2026-12-20: monthly chunks (#1212). Migration `MonthlyChunks` copies `encounters` into a new hypertable with a one-month interval, which TimescaleDB stores as 30 days aligned to the epoch, builds the indexes after the copy and gives the new table the old names; `merge_chunks` was not usable, since it refuses chunks with a gap between them. On a local copy of the 2026-12-19 nightly dump (TimescaleDB 2.26.3, 2,536,687 rows), 228 one-day chunks became 9 chunks of 30 days (2026-04-07 to 2027-01-02); the row count, shiny count, a per-row hash and the count grouping were unchanged, and `dotnet ef database update` took about 9 s. A chunk created afterwards is 30 days long and does not follow calendar months.
- 2026-12-20: shiny-only index and the progress query without a full pass (#1213). Migration `EncountersShinyIndex` adds `encounters_shiny_game_milestone_file_time` on (`Game`, `Milestone`, `GameFileName`, `Timestamp` descending) where `IsShiny`. `GetPhaseProgressAsync` walks the game's (milestone, file) pairs through the index one row comparison at a time, finds each file's last, last-shiny and previous-shiny times by `ORDER BY ... LIMIT 1` lookups, and counts only the rows after each file's and phase's since point; the plan has no sequential scan. `Scripts/check-query-equality.ps1` restores a dump into a throwaway container and compares the query at a given commit with the working tree's, game by game. On a local copy of the 2026-12-19 nightly dump (TimescaleDB 2.26.3, after `MonthlyChunks`) every game's rows were equal, `Held` included, and the query went from 1,134 / 435 / 116 ms to 68 / 61 / 23 ms for the three games (first run each). The migration ran in about 2 s, which is `dotnet ef`'s own start-up.
- 2026-12-20: the counts table (#1214). Migration `EncounterCounts` creates `encounter_counts`, keyed on (`Game`, `Milestone`, `GameFileName`, `FormCode`, `Species`) with `Encounters` and `ShinyEncounters`, and fills it from `encounters` in one `INSERT ... SELECT ... GROUP BY` under a SHARE lock, so inserts wait for the fill. `ProcessAsync` writes each batch in one transaction: the rows through `SaveChangesAsync`, then one `ON CONFLICT ... DO UPDATE` upsert per row, then the commit, so a failed upsert rolls the batch's rows back with it; a run of the real DAO on a throwaway container showed that. `GetCountsAsync` reads the game's rows of the table with no grouping. On a local copy of the 2026-12-19 nightly dump (TimescaleDB 2.26.3, 2,536,687 rows) every game's rows were equal to the grouped query's, and the query went from 482 / 123 / 50 ms to 5 / 5 / 5 ms for the three games (first run each). The update to `EncounterCounts` took about 3 s, most of it `dotnet ef`'s own start-up. A one-row insert transaction took 2.3 and 2.1 ms on average without the upsert and 2.4 and 2.4 ms with it (pgbench, 2,000 transactions, two runs each).
- 2026-12-20: the counts check and the rebuild (#1215). `Init()` starts the check once in the background under `BackgroundLoop.RunSupervisedAsync`, so start and the writer do not wait for it. It is one statement, a `FULL JOIN` of the grouped `encounters` count with `encounter_counts` on the five key columns that counts the keys where either total `IS DISTINCT FROM` the other, so it reads both tables in one snapshot and a batch's rows and upserts are both in it or both out. On any difference it logs an error naming `--rebuildcounts`, otherwise an information line; it never writes. The setup command `--rebuildcounts` runs `RebuildCountsAsync` in one transaction: `LOCK TABLE encounters IN SHARE MODE`, which a writing batch already in flight commits before and a later one waits on at its insert, then `CREATE TABLE encounter_counts_new AS` the grouped count, its primary key and `NOT NULL` counts, `DROP` of the old table, the renames of the table and its key, and `ANALYZE`. The writer takes `encounters` before `encounter_counts`, as the rebuild does, so they cannot deadlock. The command reads its settings and sets up logging as the bot does, through `Startup.ReadConfiguration` and `Startup.ConfigureLogging`, which `Startup` passes to `SetupCommands.TryRunAsync` because `Generators/` may not name `Startup` (R19); `--rebuildcounts --smoke <postgresPort> <mongoPort>` takes the smoke run's loopback stores. On a local copy of the 2026-12-19 nightly dump (TimescaleDB 2.26.3, 2,536,687 rows, 164 keys), the check took 966 and 925 ms and found four hand-made differences (one `Encounters` raised, one key deleted, one invented, one `ShinyEncounters` raised); the rebuild took 958 ms, left the table's columns, nullability and key name as the migration made them, and the check then matched. An insert held open across the start of a rebuild, and an insert queued behind a rebuild that waited at `DROP` for an open reader, were each counted once.
- 2026-12-20: the counts warmed at start (#1216). `PokemonPersistenceService.Init()` starts one background task that loads every game's counts in turn (HGSS, RS, DP, Pt) through `LoadCacheAsync`, each under its own run-once `BackgroundLoop.RunSupervisedAsync`, so nothing waits for it and one game's failure does not skip the rest. A dashboard read or encounter that arrives during the warm-up waits on that game's load lock and takes the same tree: one load per game. A failed warm-up logs `Background loop WarmCounts <game> failed; restarting` with the exception and is not retried; that game loads on its first request, as before. In a `ci-local -Smoke` run each game's `Loaded {Game} counts` line printed once, before the read endpoints, and the `phaseinfo/HGSS` read loaded nothing again: `Loaded HGSS counts from 2 Postgres queries and 1 Mongo find: 0 count rows in 261 ms, 0 progress rows in 62 ms, 0 caught in 10 ms, tree built in 0 ms, in 333 ms`, `Loaded RS counts from 2 Postgres queries and 1 Mongo find: 0 count rows in 2 ms, 0 progress rows in 3 ms, 0 caught in 1 ms, tree built in 0 ms, in 6 ms`, `Loaded DP counts from 2 Postgres queries and 1 Mongo find: 0 count rows in 1 ms, 0 progress rows in 2 ms, 0 caught in 1 ms, tree built in 0 ms, in 4 ms`, `Loaded Pt counts from 2 Postgres queries and 1 Mongo find: 0 count rows in 1 ms, 0 progress rows in 2 ms, 0 caught in 1 ms, tree built in 0 ms, in 4 ms`.
- 2026-12-23: the rows before the counts (#1324, [decision](../decisions/global.md#encounter-rows-are-committed-before-their-counts)). `ProcessAsync` no longer opens a transaction: `SaveChangesAsync` commits the batch's rows together, then each upsert commits by itself. A failed upsert leaves the loop, `BackgroundLoop` logs it with its exception and the next batch is read; the failed batch's rows stay, and its remaining rows are not counted. Three things in the two bullets above for #1214 and #1215 no longer hold: a failed upsert does not roll the batch's rows back; the check's snapshot can hold a batch's rows without all its upserts; and the writer does not hold `encounters` while it takes `encounter_counts`, so there is no lock order to keep. An insert that waits for a rebuild is still counted once, but an encounter committed before the rebuild locks `encounters`, whose upsert arrives once the rebuild waits at `DROP`, is counted twice; so an insert held open across the start of a rebuild is no longer sure to be counted once. Runs on a throwaway container (TimescaleDB 2.26.3) showed it. With the real DAO, of a batch of three whose second upsert was refused, all three rows were stored and the first was counted, and the next batch was stored and counted; the next start's check reported 2 keys, `--rebuildcounts` ran and the check then matched. With the DAO's rebuild held at `DROP` by a reader, and one encounter row and its upsert sent as SQL in the writer's order, that encounter was counted twice and the check reported 1 key.
- 2026-12-25: gender in the key (#1337, [feature](milestone-evolution-coverage.md#part-3-a-gender-requirement-on-any-row)). Migration `EncounterCountsGender` locks `encounters` in SHARE mode, drops `encounter_counts`, creates it with `Gender` after `Species` in its columns and primary key, and fills it from `encounters`; `Down` does the same with the five-column key. The check, the rebuild, the upsert and `GetCountsAsync` carry `Gender`. A Pokemon counts under `CacheLoadRequest.Keys`: its form code, `#id`, and, unless it is genderless, `GenderKey`: `#id;m` for a male, `#id;f` for a female. The gender keys are always built, because `EnsureKeys` gives a requested key with no node a zero; no row asks for one yet, so no response carries their counts. A form code and `#id` still sum every row, so their numbers do not change. Proof on a throwaway container (TimescaleDB 2.26.3, 2.5 million generated rows): 360 rows became 420, their totals summed over gender equal the old table's in both directions, the check matched, and `dotnet ef database update` took 5.4 s, tool start included. A bot from before the migration on the new table reads the right numbers and stores encounters, but its upsert fails (`42P10`) and its check reports a difference; this bot on the old table cannot load the counts (`42703`) and records no encounter or catch.

## Changelog
- 2026-10-21: first draft from the review findings and the owner's direction (query shape over indexes alone; no cache invalidation).
- 2026-10-21: implemented; divergences recorded in the Implementation section.
- 2026-12-05: the phase count holds after a shiny (#743); the PhaseCount definition, the progress query's comment and an Implementation bullet updated.
- 2026-12-06: the missed count waits for the catch check (#751); an Implementation bullet for `WaitingKeys`.
- 2026-12-19: per-step timings on the cold-load log line (#1211); an Implementation bullet.
- 2026-12-20: the encounter table rewritten into 30-day chunks (#1212); an Implementation bullet.
- 2026-12-20: shiny-only index and the progress query by index lookups (#1213); an Implementation bullet.
- 2026-12-20: the counts table, upserted in the insert's transaction and read by `GetCountsAsync` (#1214); an Implementation bullet.
- 2026-12-20: the startup counts check and the `--rebuildcounts` setup command (#1215); an Implementation bullet.
- 2026-12-20: each game's counts loaded in the background at start (#1216); an Implementation bullet.
- 2026-12-23: the encounter rows are committed before their counts (#1324); the Summary and an Implementation bullet.
- 2026-12-25: `encounter_counts` keyed by gender too, and the gender keys in the tree (#1337); the tree table, the index section and an Implementation bullet.
