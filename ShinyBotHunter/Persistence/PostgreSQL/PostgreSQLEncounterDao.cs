using Microsoft.EntityFrameworkCore;
using Npgsql;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;
using System.Threading.Channels;

namespace ShinyBotHunter.Persistence.PostgreSQL
{
    public class PostgreSQLEncounterDao : IEncounterDao, IAsyncDisposable
    {
        private readonly IDbContextFactory<PokemonDbContext> _contextFactory;
        private readonly ILogger<PostgreSQLEncounterDao> _logger;
        private Channel<List<PersistPokemonData>> ProducerQueue { get; }
        // Set once by Init, read by DisposeAsync; Startup calls one after the other.
        private Task _writer = Task.CompletedTask;

        public PostgreSQLEncounterDao(IDbContextFactory<PokemonDbContext> contextFactory, ILogger<PostgreSQLEncounterDao> logger)
        {
            _contextFactory = contextFactory;
            _logger = logger;
            ProducerQueue = Channel.CreateUnbounded<List<PersistPokemonData>>();
        }

        public void Init()
        {
            _writer = Task.Run(() => BackgroundLoop.RunSupervisedAsync(ProcessAsync, _logger, nameof(PostgreSQLEncounterDao)));
            var checkStarted = false;
            _ = Task.Run(() => BackgroundLoop.RunSupervisedAsync(() =>
            {
                if (checkStarted) return Task.CompletedTask;
                checkStarted = true;
                return CheckCountsAsync();
            }, _logger, nameof(CheckCountsAsync)));
        }

        private async Task CheckCountsAsync()
        {
            var watch = Stopwatch.StartNew();
            try
            {
                using var context = await _contextFactory.CreateDbContextAsync();
                var keys = await context.Database
                    .SqlQuery<int>($@"
            SELECT COUNT(*)::int AS ""Value""
            FROM (SELECT ""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species"",
                         COUNT(*) AS ""Encounters"", COUNT(*) FILTER (WHERE ""IsShiny"") AS ""ShinyEncounters""
                  FROM ""encounters""
                  GROUP BY 1, 2, 3, 4, 5) e
            FULL JOIN ""encounter_counts"" c USING (""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species"")
            WHERE e.""Encounters"" IS DISTINCT FROM c.""Encounters"" OR e.""ShinyEncounters"" IS DISTINCT FROM c.""ShinyEncounters""")
                    .SingleAsync();
                if (keys > 0)
                {
                    _logger.LogError("encounter_counts differs from encounters on {Keys} keys ({ElapsedMs} ms); stop the bot and run it once with --rebuildcounts", keys, watch.ElapsedMilliseconds);
                }
                else
                {
                    _logger.LogInformation("encounter_counts matches encounters ({ElapsedMs} ms)", watch.ElapsedMilliseconds);
                }
            }
            catch (NpgsqlException e)
            {
                _logger.LogError(e, "The counts check could not run");
            }
        }

        public async Task RebuildCountsAsync()
        {
            var watch = Stopwatch.StartNew();
            using var context = await _contextFactory.CreateDbContextAsync();
            await using var transaction = await context.Database.BeginTransactionAsync();
            await context.Database.ExecuteSqlRawAsync(@"
            LOCK TABLE encounters IN SHARE MODE;
            CREATE TABLE encounter_counts_new AS
                SELECT ""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species"",
                       COUNT(*) AS ""Encounters"", COUNT(*) FILTER (WHERE ""IsShiny"") AS ""ShinyEncounters""
                FROM encounters
                GROUP BY 1, 2, 3, 4, 5;
            ALTER TABLE encounter_counts_new
                ADD CONSTRAINT ""PK_encounter_counts_new"" PRIMARY KEY (""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species""),
                ALTER COLUMN ""Encounters"" SET NOT NULL,
                ALTER COLUMN ""ShinyEncounters"" SET NOT NULL;
            DROP TABLE encounter_counts;
            ALTER TABLE encounter_counts_new RENAME TO encounter_counts;
            ALTER TABLE encounter_counts RENAME CONSTRAINT ""PK_encounter_counts_new"" TO ""PK_encounter_counts"";
            ANALYZE encounter_counts;");
            var rows = await context.Database.SqlQuery<int>($@"SELECT COUNT(*)::int AS ""Value"" FROM ""encounter_counts""").SingleAsync();
            await transaction.CommitAsync();
            _logger.LogInformation("Rebuilt encounter_counts: {Rows} rows in {ElapsedMs} ms", rows, watch.ElapsedMilliseconds);
        }

        public async Task ProcessAsync()
        {
            await foreach (var item in ProducerQueue.Reader.ReadAllAsync())
            {
                using var context = await _contextFactory.CreateDbContextAsync();
                await using var transaction = await context.Database.BeginTransactionAsync();
                var rows = item.Select(pokemonData => new PersistPokemonDataDao(pokemonData)).ToList();
                await context.AddRangeAsync(rows);
                await context.SaveChangesAsync();
                foreach (var row in rows)
                {
                    await context.Database.ExecuteSqlAsync($@"
            INSERT INTO ""encounter_counts"" (""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species"", ""Encounters"", ""ShinyEncounters"")
            VALUES ({(int)row.Game}, {row.Milestone}, {row.GameFileName}, {row.FormCode}, {row.Species}, 1, {(row.IsShiny ? 1 : 0)})
            ON CONFLICT (""Game"", ""Milestone"", ""GameFileName"", ""FormCode"", ""Species"") DO UPDATE
            SET ""Encounters"" = ""encounter_counts"".""Encounters"" + EXCLUDED.""Encounters"",
                ""ShinyEncounters"" = ""encounter_counts"".""ShinyEncounters"" + EXCLUDED.""ShinyEncounters""");
                }
                await transaction.CommitAsync();
            }
        }

        public async Task<List<CountRow>> GetCountsAsync(GameFlavor game)
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            return await context.Database
                .SqlQuery<CountRow>($@"
            SELECT ""Milestone"" AS ""Milestone"",
                   ""GameFileName"" AS ""GameFileName"",
                   ""FormCode"" AS ""FormCode"",
                   ""Species""::int AS ""Species"",
                   ""Encounters"" AS ""Encounters"",
                   ""ShinyEncounters"" AS ""ShinyEncounters""
            FROM ""encounter_counts""
            WHERE ""Game"" = {(int)game}")
                .ToListAsync();
        }

        // Not GROUPING SETS: the since filter differs per grouping. Every last, last-shiny and previous-shiny time is an index lookup.
        public async Task<List<ProgressRow>> GetPhaseProgressAsync(GameFlavor game)
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            return await context.Database
                .SqlQuery<ProgressRow>($@"
            WITH RECURSIVE files AS (
                (SELECT ""Milestone"", ""GameFileName"" FROM ""encounters""
                 WHERE ""Game"" = {(int)game}
                 ORDER BY ""Milestone"", ""GameFileName"" LIMIT 1)
                UNION ALL
                SELECT n.""Milestone"", n.""GameFileName""
                FROM files f
                CROSS JOIN LATERAL (
                    SELECT e.""Milestone"", e.""GameFileName"" FROM ""encounters"" e
                    WHERE e.""Game"" = {(int)game} AND (e.""Milestone"", e.""GameFileName"") > (f.""Milestone"", f.""GameFileName"")
                    ORDER BY e.""Milestone"", e.""GameFileName"" LIMIT 1) n
            ), per_file AS MATERIALIZED (
                SELECT f.""Milestone"", f.""GameFileName"", l.last_at, s.last_shiny_at, p.prev_shiny_at
                FROM files f
                CROSS JOIN LATERAL (
                    SELECT e.""Timestamp"" AS last_at FROM ""encounters"" e
                    WHERE e.""Game"" = {(int)game} AND e.""Milestone"" = f.""Milestone"" AND e.""GameFileName"" = f.""GameFileName""
                    ORDER BY e.""Timestamp"" DESC LIMIT 1) l
                LEFT JOIN LATERAL (
                    SELECT e.""Timestamp"" AS last_shiny_at FROM ""encounters"" e
                    WHERE e.""Game"" = {(int)game} AND e.""Milestone"" = f.""Milestone"" AND e.""GameFileName"" = f.""GameFileName"" AND e.""IsShiny""
                    ORDER BY e.""Timestamp"" DESC LIMIT 1) s ON true
                LEFT JOIN LATERAL (
                    SELECT e.""Timestamp"" AS prev_shiny_at FROM ""encounters"" e
                    WHERE e.""Game"" = {(int)game} AND e.""Milestone"" = f.""Milestone"" AND e.""GameFileName"" = f.""GameFileName"" AND e.""IsShiny""
                      AND e.""Timestamp"" < s.last_shiny_at
                    ORDER BY e.""Timestamp"" DESC LIMIT 1) p ON true
            ), file_from AS (
                SELECT ""Milestone"", ""GameFileName"", COALESCE(last_shiny_at = last_at, false) AS held,
                       CASE WHEN last_shiny_at = last_at THEN prev_shiny_at ELSE last_shiny_at END AS since
                FROM per_file
            ), per_phase AS (
                SELECT ""Milestone"", MAX(last_at) AS last_at, MAX(last_shiny_at) AS last_shiny_at
                FROM per_file
                GROUP BY 1
            ), phase_from AS (
                SELECT p.""Milestone"", COALESCE(p.last_shiny_at = p.last_at, false) AS held,
                       CASE WHEN p.last_shiny_at = p.last_at
                            THEN (SELECT MAX(CASE WHEN f.last_shiny_at < p.last_shiny_at THEN f.last_shiny_at ELSE f.prev_shiny_at END)
                                  FROM per_file f WHERE f.""Milestone"" = p.""Milestone"")
                            ELSE p.last_shiny_at END AS since
                FROM per_phase p
            )
            SELECT f.""Milestone"" AS ""Milestone"", f.""GameFileName"" AS ""GameFileName"", c.n::int AS ""SinceLastShiny"", f.held AS ""Held""
            FROM file_from f
            CROSS JOIN LATERAL (
                SELECT COUNT(*) AS n FROM ""encounters"" e
                WHERE e.""Game"" = {(int)game} AND e.""Milestone"" = f.""Milestone"" AND e.""GameFileName"" = f.""GameFileName""
                  AND e.""Timestamp"" > COALESCE(f.since, '-infinity')) c
            UNION ALL
            SELECT p.""Milestone"", NULL, SUM(c.n)::int, p.held
            FROM phase_from p
            JOIN per_file f ON f.""Milestone"" = p.""Milestone""
            CROSS JOIN LATERAL (
                SELECT COUNT(*) AS n FROM ""encounters"" e
                WHERE e.""Game"" = {(int)game} AND e.""Milestone"" = f.""Milestone"" AND e.""GameFileName"" = f.""GameFileName""
                  AND e.""Timestamp"" > COALESCE(p.since, '-infinity')) c
            GROUP BY p.""Milestone"", p.held")
                .ToListAsync();
        }

        public async Task<double> GetEncountersPerHour(GameFlavor game, string phase, string? gameFileName)
        {
            using var _context = await _contextFactory.CreateDbContextAsync();
            var cutoff = DateTime.UtcNow.AddHours(-24);

            var hourlyData = await _context.Database
                .SqlQuery<EncounterBin>($@"
            SELECT 
                DATE_BIN(INTERVAL '1 hour', ""Timestamp"", TIMESTAMP '1970-01-01') AS Time, 
                COUNT(*)::int AS HourlyCount, 
                MIN(""Timestamp"") AS FirstTime, 
                MAX(""Timestamp"") AS LastTime 
            FROM ""encounters"" 
            WHERE ""Timestamp"" >= {cutoff} 
              AND ""Game"" = {(int)game} 
              AND ""Milestone"" = {phase} 
              AND ({gameFileName}::text IS NULL OR ""GameFileName"" = {gameFileName}) 
            GROUP BY 1 
            ORDER BY 1")
                .ToListAsync();

            if (hourlyData.Count == 0 || hourlyData[0].FirstTime == hourlyData[^1].LastTime) return 0.0;

            return CalculateEncounters(hourlyData, hourlyData[0].FirstTime, hourlyData[^1].LastTime);
        }

        public record EncounterBin(DateTime Time, int HourlyCount, DateTime FirstTime, DateTime LastTime);

        internal static double CalculateEncounters(List<EncounterBin> bins, DateTime firstTime, DateTime lastTime)
        {
            const double OneHourMs = 3600000.0;

            if (bins.Count == 1)
            {
                var diff = (lastTime - firstTime).TotalMilliseconds;
                return (OneHourMs / diff) * bins[0].HourlyCount;
            }

            double sum = 0.0;

            var firstBin = bins[0];
            var firstBinEnd = firstBin.Time.AddHours(1);
            var firstDiff = (firstBinEnd - firstTime).TotalMilliseconds;
            sum += (OneHourMs / firstDiff) * firstBin.HourlyCount;

            var lastBin = bins[^1];
            var lastDiff = (lastTime - lastBin.Time).TotalMilliseconds;
            sum += (OneHourMs / lastDiff) * lastBin.HourlyCount;

            for (int i = 1; i < bins.Count - 1; i++)
            {
                sum += bins[i].HourlyCount;
            }

            return sum / bins.Count;
        }

        public async Task WriteToQueueAsync(List<PersistPokemonData> pokemonData) => await ProducerQueue.Writer.WriteAsync(pokemonData);

        public async ValueTask DisposeAsync()
        {
            ProducerQueue.Writer.TryComplete();
            await _writer;
        }
    }
}
