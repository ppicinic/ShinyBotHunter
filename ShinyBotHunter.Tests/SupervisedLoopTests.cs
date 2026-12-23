using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.PostgreSQL;
using ShinyBotHunter.Pokemon;
using System.Data.Common;
using System.Threading.Channels;

namespace ShinyBotHunter.Tests
{
    public class SupervisedLoopTests
    {
        [Fact]
        public async Task RestartsAfterThrowAndLogsTheException()
        {
            var logger = new RecordingLogger();
            var failure = new InvalidOperationException("boom");
            var calls = 0;

            await BackgroundLoop.RunSupervisedAsync(() =>
            {
                calls++;
                return calls == 1 ? Task.FromException(failure) : Task.CompletedTask;
            }, logger, "test");

            Assert.Equal(2, calls);
            var entry = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Error, entry.Level);
            Assert.Same(failure, entry.Exception);
        }

        [Fact]
        public async Task ReturnsWhenTheLoopReturns()
        {
            var logger = new RecordingLogger();
            var calls = 0;

            await BackgroundLoop.RunSupervisedAsync(() =>
            {
                calls++;
                return Task.CompletedTask;
            }, logger, "test");

            Assert.Equal(1, calls);
            Assert.Empty(logger.Entries);
        }

        [Fact]
        public async Task DrainsTheChannelAfterAFaultAndStopsOnComplete()
        {
            var logger = new RecordingLogger();
            var channel = Channel.CreateUnbounded<int>();
            var processed = new List<int>();

            async Task Drain()
            {
                await foreach (var item in channel.Reader.ReadAllAsync())
                {
                    if (item == 1)
                    {
                        throw new InvalidOperationException("bad item");
                    }
                    processed.Add(item);
                }
            }

            var supervisor = BackgroundLoop.RunSupervisedAsync(Drain, logger, "test");
            await channel.Writer.WriteAsync(1);
            await channel.Writer.WriteAsync(2);
            await channel.Writer.WriteAsync(3);
            channel.Writer.TryComplete();

            await supervisor.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(new[] { 2, 3 }, processed);
            Assert.Single(logger.Entries);
        }

        [Fact]
        public async Task EncounterDao_DisposeAsync_WaitsForTheItemBeingWritten()
        {
            var logger = new RecordingLogger<PostgreSQLEncounterDao>();
            var contexts = new HeldContextFactory();
            var dao = new PostgreSQLEncounterDao(contexts, logger);
            dao.Init();
            await dao.WriteToQueueAsync([]);
            // The writer and the counts check each ask for one context.
            Assert.True(await contexts.Asked.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.True(await contexts.Asked.WaitAsync(TimeSpan.FromSeconds(5)));

            var stop = dao.DisposeAsync().AsTask();

            Assert.False(stop.IsCompleted);
            contexts.Released.SetResult();
            await stop.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Contains(logger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(nameof(PostgreSQLEncounterDao)));
        }

        [Fact]
        public async Task EncounterDao_AFailedCount_KeepsTheRowsAndGoesOnToTheNextBatch()
        {
            var logger = new RecordingLogger<PostgreSQLEncounterDao>();
            var writes = new RecordedWrites();
            var options = new DbContextOptionsBuilder<PokemonDbContext>()
                .UseNpgsql("Host=database.invalid")
                .AddInterceptors(writes)
                .Options;
            var dao = new PostgreSQLEncounterDao(new PooledDbContextFactory<PokemonDbContext>(options), logger);
            await dao.WriteToQueueAsync([Encounter("a1"), Encounter("a2")]);
            await dao.WriteToQueueAsync([Encounter("b1"), Encounter("b2")]);
            await dao.DisposeAsync();

            await BackgroundLoop.RunSupervisedAsync(dao.ProcessAsync, logger, "test").WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(["rows a1,a2", "count a1", "rows b1,b2", "count b1", "count b2"], writes.Writes);
            var entry = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Error, entry.Level);
            Assert.Same(writes.Failure, entry.Exception);

            static PersistPokemonData Encounter(string gameFileName) =>
                new() { PokemonData = new PokemonData(), Game = GameFlavor.RS, Phase = "x", GameFileName = gameFileName };
        }

        [Fact]
        public async Task PersistenceService_DisposeAsync_WaitsForTheEncounterBeingProcessed()
        {
            var encounterDao = new HeldEncounterDao();
            var service = new PokemonPersistenceService(encounterDao, null!, NullLogger<PokemonPersistenceService>.Instance);
            service.Init();
            await service.AddEncounterAsync(new PersistPokemonData { PokemonData = new PokemonData(), Game = GameFlavor.RS, Phase = "x", GameFileName = "fake.gba" });
            await encounterDao.AskedForRs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var stop = service.DisposeAsync().AsTask();

            Assert.False(stop.IsCompleted);
            encounterDao.Released.SetResult();
            await stop.WaitAsync(TimeSpan.FromSeconds(5));
        }

        private class HeldContextFactory : IDbContextFactory<PokemonDbContext>
        {
            public SemaphoreSlim Asked { get; } = new(0);
            public TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public PokemonDbContext CreateDbContext() => throw new NotSupportedException();

            public async Task<PokemonDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            {
                Asked.Release();
                await Released.Task;
                throw new InvalidOperationException("no database");
            }
        }

        private class RecordedWrites : ISaveChangesInterceptor, IDbConnectionInterceptor, IDbCommandInterceptor
        {
            public List<string> Writes { get; } = [];
            public InvalidOperationException Failure { get; } = new("count refused");

            public ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult(InterceptionResult.Suppress());

            public ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                var files = eventData.Context!.ChangeTracker.Entries<PersistPokemonDataDao>().Select(e => e.Entity.GameFileName).ToList();
                Writes.Add($"rows {string.Join(',', files)}");
                return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(files.Count));
            }

            public ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                Writes.Add($"count {command.Parameters[2].Value}");
                return Writes.Count == 2 ? throw Failure : ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
            }
        }

        private class HeldEncounterDao : IEncounterDao
        {
            public TaskCompletionSource AskedForRs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public async Task<List<CountRow>> GetCountsAsync(GameFlavor game)
            {
                // The warm-up is held on HGSS, the first game, so this RS call is the encounter loop's.
                if (game == GameFlavor.RS)
                {
                    AskedForRs.TrySetResult();
                }
                await Released.Task;
                throw new InvalidOperationException("no database");
            }

            public Task<List<ProgressRow>> GetPhaseProgressAsync(GameFlavor game) => throw new NotSupportedException();

            public Task<double> GetEncountersPerHour(GameFlavor game, string phase, string? gameFileName) => throw new NotSupportedException();

            public void Init() => throw new NotSupportedException();

            public Task WriteToQueueAsync(List<PersistPokemonData> encounters) => throw new NotSupportedException();

            public ValueTask DisposeAsync() => throw new NotSupportedException();
        }

        private class RecordingLogger : ILogger
        {
            public List<(LogLevel Level, Exception? Exception)> Entries { get; } = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                Entries.Add((logLevel, exception));
            }
        }
    }
}
