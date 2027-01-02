using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Tests
{
    // Tests the static seams only: the orchestrator resolves services that need a database, so it is not built here.
    public class OrchestratorEventTests
    {
        private const uint TargetPid = 0x12345678;
        private const ushort TargetSpecies = 25;

        // A party block is the PID then the species, little-endian.
        private sealed class PidSpeciesParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => new PokemonData
            {
                PID = BitConverter.ToUInt32(raw, 0),
                Species = BitConverter.ToUInt16(raw, 4),
            };
        }

        private static byte[] Block(uint pid, ushort species) => [.. BitConverter.GetBytes(pid), .. BitConverter.GetBytes(species)];

        // The nth save returns the nth stop.
        private static GameProfile NoNavigationProfile(List<string> calls, params string?[] stops) => new(
            GameFlavor.RS,
            new GameCapabilities(
                HasOverworldNavigation: false,
                HasWildEncounters: true,
                HasTraining: false,
                HasEggs: false,
                CanReadBoxes: true,
                HasSoftResetStarterHunt: false,
                HasShinyStarterHunt: false,
                HasWishmakerJirachi: false),
            [1],
            (_, _) => new RsPointerService(),
            new PidSpeciesParser(),
            battleParser: null,
            createOverworldReader: (memory, t) => new RsOverworldReader(memory, (RsPointerService)t),
            createStateReader: (memory, t) => new RsStateReader(memory, (RsPointerService)t),
            createBattleEvent: _ => throw new NotImplementedException(),
            saveGame: (_, _) => Task.FromResult(SaveReturns(calls, stops)),
            rateInputs: (_, _) => throw new NotImplementedException(), closeRepelMessage: (_, _, _, _, _, _) => throw new NotImplementedException());

        [Theory]
        [InlineData(EncounterType.FishOldRod, Modality.OldRod)]
        [InlineData(EncounterType.FishGoodRod, Modality.GoodRod)]
        [InlineData(EncounterType.FishSuperRod, Modality.SuperRod)]
        public void BuildEncounter_FishingType_IsTheFishingEvent(EncounterType type, Modality rod)
        {
            GameProfile hgss = FakeBot.DefaultProfile();
            List<Modality> rods = [];
            GameProfile profile = new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, hgss.Parser, hgss.BattleParser,
                hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent, hgss.SaveGame,
                createNavigatorEvent: hgss.CreateNavigatorEvent, rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage,
                createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                createFishingEncounter: (bot, r, loggers) => { rods.Add(r); return hgss.CreateFishingEncounter!(bot, r, loggers); }, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);

            IBotEvent encounter = OrchestratorEvent.BuildEncounter(new FakeBot(Task.CompletedTask, profile), new EncounterParams(type), NullLoggerFactory.Instance, _ => Task.CompletedTask);

            Assert.IsType<HgssFishingEncounterEvent>(encounter);
            Assert.Equal([rod], rods);
        }

        private static string? SaveReturns(List<string> calls, string?[] stops)
        {
            calls.Add("save");
            int n = calls.Count(c => c == "save");
            return n <= stops.Length ? stops[n - 1] : null;
        }

        private static GameState StateFor(FakeBot bot, ITarget target, params EventState[] stack)
        {
            GameState state = new() { Bot = bot, Profile = bot.Profile, Target = target, Milestone = "Phase" };
            foreach (EventState s in stack)
            {
                state.State.Push(s);
            }
            return state;
        }

        private static PersistPokemonData Caught() => new()
        {
            PokemonData = new PokemonData { PID = TargetPid, Species = TargetSpecies },
            Phase = "Phase",
            GameFileName = "fake.nds",
        };

        [Fact]
        public async Task LogEncounterAndAskTarget_TargetIsLoggedAlertedAndWaits()
        {
            FakeBot bot = new(Task.CompletedTask);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.PokemonDataPending);
            // PID, TID and SID all zero: shiny.
            PokemonData pokemon = new();
            List<(string Call, PersistPokemonData Data)> calls = [];

            bool target = await OrchestratorEvent.LogEncounterAndAskTargetAsync(state, pokemon,
                p => { calls.Add(("add", p)); return Task.CompletedTask; },
                p => { calls.Add(("notify", p)); return Task.CompletedTask; }, NullLogger.Instance);

            Assert.True(target);
            Assert.Equal(["add", "notify"], calls.Select(c => c.Call));
            PersistPokemonData persisted = calls[0].Data;
            Assert.Same(persisted, calls[1].Data);
            Assert.Same(persisted, state.TargetPokemon);
            Assert.Equal(GameFlavor.HGSS, persisted.Game);
            Assert.Equal("Phase", persisted.Phase);
            Assert.Equal("fake.nds", persisted.GameFileName);
            Assert.Same(pokemon, persisted.PokemonData);
            Assert.Equal([EventState.Waiting], state.State);
        }

        [Fact]
        public async Task LogEncounterAndAskTarget_NotTargetIsOnlyLogged()
        {
            FakeBot bot = new(Task.CompletedTask);
            GameState state = StateFor(bot, new NoTarget(), EventState.PokemonDataPending);
            List<string> calls = [];

            bool target = await OrchestratorEvent.LogEncounterAndAskTargetAsync(state, new PokemonData(),
                _ => { calls.Add("add"); return Task.CompletedTask; },
                _ => { calls.Add("notify"); return Task.CompletedTask; }, NullLogger.Instance);

            Assert.False(target);
            Assert.Equal(["add"], calls);
            Assert.Null(state.TargetPokemon);
            Assert.Equal([EventState.PokemonDataPending], state.State);
        }

        [Fact]
        public async Task LogEncounterAndAskTarget_IllegalIsLoggedMarkedAndNotAsked()
        {
            FakeBot bot = new(Task.CompletedTask);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.PokemonDataPending);
            List<(string Call, PersistPokemonData Data)> calls = [];

            // PID, TID and SID all zero: shiny.
            bool target = await OrchestratorEvent.LogEncounterAndAskTargetAsync(state, new PokemonData(),
                p => { calls.Add(("add", p)); return Task.CompletedTask; },
                p => { calls.Add(("notify", p)); return Task.CompletedTask; }, NullLogger.Instance,
                legal: false);

            Assert.False(target);
            Assert.Equal(["add"], calls.Select(c => c.Call));
            Assert.True(calls[0].Data.LegalityFailed);
            Assert.Null(state.TargetPokemon);
            Assert.Equal([EventState.PokemonDataPending], state.State);
        }

        [Fact]
        public async Task CatchCheck_Rs_FindsTheTargetInThePartyAndSaves()
        {
            List<string> calls = [];
            FakeBot bot = new(Task.CompletedTask, NoNavigationProfile(calls))
            {
                PartyBlocks = [Block(1, 1), Block(TargetPid, TargetSpecies)],
                Flushed = () => { calls.Add("flush"); return Task.CompletedTask; },
            };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();

            bool checkedCatch = await OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; },
                _ => { calls.Add("milestone"); return Task.CompletedTask; }, _ => Task.CompletedTask, NullLogger.Instance, CancellationToken.None);

            Assert.True(checkedCatch);
            Assert.Equal(["save", "caught", "flush", "milestone"], calls);
            Assert.Equal(1, bot.PartyReads);
            Assert.Null(state.TargetPokemon);
        }

        [Fact]
        public async Task CatchCheck_FlushFailsAfterTheRecord_ClearsTheTarget()
        {
            List<string> calls = [];
            FakeBot bot = new(Task.CompletedTask, NoNavigationProfile(calls))
            {
                PartyBlocks = [Block(TargetPid, TargetSpecies)],
                Flushed = () => throw new HttpRequestException("connection refused"),
            };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();

            await Assert.ThrowsAsync<HttpRequestException>(() => OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(),
                new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; },
                _ => { calls.Add("milestone"); return Task.CompletedTask; }, _ => Task.CompletedTask, NullLogger.Instance, CancellationToken.None));

            Assert.Equal(["save", "caught"], calls);
            Assert.Null(state.TargetPokemon);
        }

        [Fact]
        public async Task CatchCheck_Rs_TargetMissing_DoesNotSave()
        {
            List<string> calls = [];
            FakeBot bot = new(Task.CompletedTask, NoNavigationProfile(calls)) { PartyBlocks = [Block(1, 1), Block(TargetPid, TargetSpecies + 1)] };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();

            bool checkedCatch = await OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; },
                _ => { calls.Add("milestone"); return Task.CompletedTask; }, _ => Task.CompletedTask, NullLogger.Instance, CancellationToken.None);

            Assert.True(checkedCatch);
            Assert.Equal(["milestone"], calls);
            Assert.Null(state.TargetPokemon);
        }

        [Fact]
        public async Task CatchCheck_BoxProfile_StillReadsTheBoxes()
        {
            List<string> calls = [];
            GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService());
            // FakeBot reads zeros, so every box slot is empty.
            GameProfile profile = new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, new PidSpeciesParser(), hgss.BattleParser,
                hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent,
                (_, _) => { calls.Add("save"); return Task.FromResult<string?>(null); }, createNavigatorEvent: hgss.CreateNavigatorEvent,
                rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage, createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);
            FakeBot bot = new(Task.CompletedTask, profile) { PartyBlocks = [Block(TargetPid, TargetSpecies)] };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();

            bool checkedCatch = await OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; },
                _ => { calls.Add("milestone"); return Task.CompletedTask; }, _ => Task.CompletedTask, NullLogger.Instance, CancellationToken.None);

            Assert.True(checkedCatch);
            Assert.Equal(["save", "caught", "milestone"], calls);
        }

        private static GameProfile HgssShaped(List<string> calls, params string?[] stops)
        {
            GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService());
            return new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, new PidSpeciesParser(), hgss.BattleParser,
                hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent,
                (_, _) => Task.FromResult(SaveReturns(calls, stops)), createNavigatorEvent: hgss.CreateNavigatorEvent,
                rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage, createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);
        }

        private const string Stop = "Waited for a free field to save from; the game state stayed FieldTask.";

        [Fact]
        public async Task CatchCheck_SaveStops_ReturnsFalseLogsAndKeepsTheTarget()
        {
            List<string> calls = [];
            List<string> sent = [];
            RecordingLogger logger = new();
            FakeBot bot = new(Task.CompletedTask, HgssShaped(calls, Stop))
            {
                PartyBlocks = [Block(TargetPid, TargetSpecies)],
                Flushed = () => { calls.Add("flush"); return Task.CompletedTask; },
            };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();

            bool checkedCatch = await OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; },
                _ => { calls.Add("milestone"); return Task.CompletedTask; },
                s => { sent.Add(s); return Task.CompletedTask; }, logger, CancellationToken.None);

            Assert.False(checkedCatch);
            Assert.Equal(["save"], calls);
            Assert.NotNull(state.TargetPokemon);
            (LogLevel level, string message, _) = Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
            Assert.Equal(LogLevel.Warning, level);
            Assert.Contains("fake.nds: the save after the catch stopped. " + Stop, message);
            Assert.Contains("press Resume again once the game stands in the field", message);
            Assert.Equal([message], sent);
        }

        [Theory]
        [InlineData("http")]
        [InlineData("io")]
        [InlineData("timeout")]
        public async Task CatchCheck_SaveTransportFails_ParksLogsAndSendsOnce(string kind)
        {
            List<string> calls = [];
            List<string> sent = [];
            RecordingLogger logger = new();
            Exception failure = kind switch
            {
                "http" => new HttpRequestException("connection refused"),
                "io" => new IOException("pipe broken"),
                _ => FakeBot.HttpClientTimeoutAfterRetries(),
            };
            GameProfile hgss = HgssShaped(calls);
            GameProfile profile = new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, hgss.Parser, hgss.BattleParser,
                hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent,
                (_, _) => throw failure, createNavigatorEvent: hgss.CreateNavigatorEvent,
                rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage, createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);
            FakeBot bot = new(Task.CompletedTask, profile) { PartyBlocks = [Block(TargetPid, TargetSpecies)] };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();

            bool checkedCatch = await OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; },
                _ => { calls.Add("milestone"); return Task.CompletedTask; },
                s => { sent.Add(s); return Task.CompletedTask; }, logger, CancellationToken.None);

            Assert.False(checkedCatch);
            Assert.Empty(calls);
            Assert.NotNull(state.TargetPokemon);
            (LogLevel level, string message, Exception? logged) = Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
            Assert.Equal(LogLevel.Warning, level);
            Assert.Same(failure, logged);
            Assert.Contains($"fake.nds: the save after the catch stopped. The emulator did not answer during the save ({failure.GetType().Name}: {failure.Message}).", message);
            Assert.Equal([message], sent);
        }

        [Fact]
        public async Task CatchCheck_SaveTimesOutThenSaves_RecordsOnce()
        {
            List<string> calls = [];
            GameProfile hgss = HgssShaped(calls);
            GameProfile profile = new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, hgss.Parser, hgss.BattleParser,
                hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent,
                (_, _) =>
                {
                    calls.Add("save");
                    return calls.Count(c => c == "save") == 1 ? throw FakeBot.HttpClientTimeoutAfterRetries() : Task.FromResult<string?>(null);
                }, createNavigatorEvent: hgss.CreateNavigatorEvent,
                rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage, createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);
            FakeBot bot = new(Task.CompletedTask, profile)
            {
                PartyBlocks = [Block(TargetPid, TargetSpecies)],
                Flushed = () => { calls.Add("flush"); return Task.CompletedTask; },
            };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();
            Task<bool> Check() => OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; }, _ => Task.CompletedTask, _ => Task.CompletedTask,
                NullLogger.Instance, CancellationToken.None);

            Assert.False(await Check());
            Assert.NotNull(state.TargetPokemon);

            Assert.True(await Check());
            Assert.Equal(["save", "save", "caught", "flush"], calls);
            Assert.Null(state.TargetPokemon);
        }

        [Fact]
        public async Task CatchCheck_SaveCancelled_Throws()
        {
            GameProfile hgss = HgssShaped([]);
            GameProfile profile = new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, hgss.Parser, hgss.BattleParser,
                hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent,
                (_, _) => throw new OperationCanceledException(), createNavigatorEvent: hgss.CreateNavigatorEvent,
                rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage, createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);
            FakeBot bot = new(Task.CompletedTask, profile) { PartyBlocks = [Block(TargetPid, TargetSpecies)] };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(),
                new ServiceCollection().BuildServiceProvider(), _ => Task.CompletedTask, _ => Task.CompletedTask, _ => Task.CompletedTask,
                NullLogger.Instance, CancellationToken.None));
        }

        [Fact]
        public async Task CatchCheck_SaveStops_DiscordClosed_StillParks()
        {
            List<string> calls = [];
            FakeBot bot = new(Task.CompletedTask, HgssShaped(calls, Stop)) { PartyBlocks = [Block(TargetPid, TargetSpecies)] };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();

            bool checkedCatch = await OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; },
                _ => { calls.Add("milestone"); return Task.CompletedTask; },
                _ => throw new System.Threading.Channels.ChannelClosedException(), NullLogger.Instance, CancellationToken.None);

            Assert.False(checkedCatch);
            Assert.Equal(["save"], calls);
            Assert.NotNull(state.TargetPokemon);
        }

        [Theory]
        [InlineData(GameFlavor.HGSS)]
        [InlineData(GameFlavor.RS)]
        public async Task Resume_SaveStopsThenSaves_ParksThenRecordsOnce(GameFlavor flavor)
        {
            List<string> calls = [];
            List<string> sent = [];
            RecordingLogger logger = new();
            GameProfile profile = flavor == GameFlavor.HGSS ? HgssShaped(calls, Stop) : NoNavigationProfile(calls, Stop);
            FakeBot bot = new(Task.CompletedTask, profile) { PartyBlocks = [Block(1, 1), Block(TargetPid, TargetSpecies)], State = new ScriptedReader(FieldFree) };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();
            Task Resume() => OrchestratorEvent.ResumeAsync(state,
                () => OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                    _ => { calls.Add("caught"); return Task.CompletedTask; },
                    _ => { calls.Add("milestone"); return Task.CompletedTask; },
                    s => { sent.Add(s); return Task.CompletedTask; }, logger, CancellationToken.None),
                TimeSpan.FromMilliseconds(50), logger, CancellationToken.None);

            await Resume();

            Assert.Equal([EventState.Waiting], state.State);
            Assert.Equal(["save"], calls);
            Assert.NotNull(state.TargetPokemon);
            Assert.Single(sent);

            state.SwapState(EventState.Resume);
            await Resume();

            Assert.Equal(["save", "save", "caught", "milestone"], calls);
            Assert.Null(state.TargetPokemon);
            Assert.Equal([EventState.DecideOverworldAction], state.State);
            Assert.Single(sent);
            Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);

            state.State.Push(EventState.Resume);
            await Resume();

            Assert.Single(calls, c => c == "caught");
        }

        private sealed class RecordingLogger : ILogger
        {
            public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                Entries.Add((logLevel, formatter(state, exception), exception));
            }
        }

        [Fact]
        public async Task CatchCheck_PartyUnreadable_RetriesUntilCancelled()
        {
            List<string> calls = [];
            FakeBot bot = new(Task.CompletedTask, NoNavigationProfile(calls)) { PartyReadError = new PartyReadUnavailableException("No party passed validation.") };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(200));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(),
                new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; },
                _ => { calls.Add("milestone"); return Task.CompletedTask; }, _ => Task.CompletedTask, NullLogger.Instance, cts.Token));

            Assert.True(bot.PartyReads > 1);
            Assert.Empty(calls);
            Assert.NotNull(state.TargetPokemon);
        }

        [Fact]
        public async Task CatchCheck_PartyReadTimesOut_RetriesQuietlyUntilCancelled()
        {
            List<string> calls = [];
            RecordingLogger logger = new();
            FakeBot bot = new(Task.CompletedTask, NoNavigationProfile(calls)) { PartyReadError = FakeBot.HttpClientTimeoutAfterRetries() };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(200));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(),
                new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; },
                _ => { calls.Add("milestone"); return Task.CompletedTask; }, _ => Task.CompletedTask, logger, cts.Token));

            Assert.True(bot.PartyReads > 1);
            Assert.DoesNotContain(logger.Entries, e => e.Level >= LogLevel.Warning);
            Assert.Empty(calls);
            Assert.NotNull(state.TargetPokemon);
        }

        private static readonly GameSnapshot FieldFree = new(GameScreen.FieldFree, null, null, null, null);
        private static readonly GameSnapshot Speech = new(GameScreen.FieldTask, null, null, null, null);
        private static readonly GameSnapshot TrainerBattle = new(GameScreen.BattleMessage, null, null, null, null, TextPrinter: 8);

        private sealed class ScriptedReader(params GameSnapshot[] snapshots) : IGameStateReader
        {
            private readonly Queue<GameSnapshot> queue = new(snapshots);

            public int Reads { get; private set; }

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                Reads++;
                return Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
            }
        }

        private sealed class TimingOutReader : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromException<GameSnapshot>(FakeBot.HttpClientTimeoutAfterRetries());
        }

        private static Task ResumeAsync(GameState state, List<string> calls, ILogger logger) => OrchestratorEvent.ResumeAsync(state,
            () => OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                _ => { calls.Add("caught"); return Task.CompletedTask; },
                _ => { calls.Add("milestone"); return Task.CompletedTask; }, _ => Task.CompletedTask, NullLogger.Instance, CancellationToken.None),
            TimeSpan.FromMilliseconds(50), logger, CancellationToken.None);

        private static FakeBot RsBot(List<string> calls, IGameStateReader game) =>
            new(Task.CompletedTask, NoNavigationProfile(calls)) { State = game, Pressed = m => calls.Add("press " + m) };

        // Resume runs before any encounter is built, so this holds for Spin and Run alike.
        [Theory]
        [InlineData(new EventState[0], EventState.DecideOverworldAction)]
        [InlineData(new[] { EventState.GoToPokemonCenter }, EventState.GoToPokemonCenter)]
        public async Task Resume_AfterATrainerStop_FieldFree_SkipsTheCatchAndCarriesOn(EventState[] under, EventState next)
        {
            List<string> calls = [];
            FakeBot bot = RsBot(calls, new ScriptedReader(FieldFree));
            GameState state = StateFor(bot, new ShinyTarget(), [.. under, EventState.Resume]);
            state.StoppedForTrainer = true;

            await ResumeAsync(state, calls, NullLogger.Instance);

            Assert.Equal(0, bot.PartyReads);
            Assert.Equal(["milestone"], calls);
            Assert.Empty(bot.Macros);
            Assert.False(state.StoppedForTrainer);
            Assert.Equal([next], state.State);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Resume_AfterATrainerStop_FieldNotFree_ParksAgainAndStartsNothing(bool inBattle)
        {
            List<string> calls = [];
            GameSnapshot seen = inBattle ? TrainerBattle : Speech;
            FakeBot bot = RsBot(calls, new ScriptedReader(seen));
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.StoppedForTrainer = true;
            RecordingLogger<OrchestratorEvent> log = new();

            await ResumeAsync(state, calls, log);

            Assert.Equal([EventState.Waiting], state.State);
            Assert.True(state.StoppedForTrainer);
            Assert.Empty(calls);
            Assert.Empty(bot.Macros);
            Assert.Equal(0, bot.PartyReads);
            (LogLevel level, string message, Exception? logged) = Assert.Single(log.Entries);
            Assert.Equal(LogLevel.Warning, level);
            Assert.Equal("[Orchestrator] Resume: ", message);
            Assert.Equal($"Waited for the free field after the trainer stop; the game state stayed {seen}", Assert.IsType<GameStateTimeoutException>(logged).Message);
        }

        [Fact]
        public async Task Resume_TrainerStopWaitTimesOut_ParksAtWaiting()
        {
            List<string> calls = [];
            FakeBot bot = RsBot(calls, new TimingOutReader());
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.StoppedForTrainer = true;
            RecordingLogger<OrchestratorEvent> log = new();

            await ResumeAsync(state, calls, log);

            Assert.Equal([EventState.Waiting], state.State);
            Assert.True(state.StoppedForTrainer);
            Assert.Empty(calls);
            Assert.Equal(0, bot.PartyReads);
            (LogLevel level, _, Exception? logged) = Assert.Single(log.Entries);
            Assert.Equal(LogLevel.Warning, level);
            Assert.IsType<TaskCanceledException>(logged);
        }

        [Fact]
        public async Task Resume_TrainerStopWaitCancelled_Throws()
        {
            List<string> calls = [];
            FakeBot bot = RsBot(calls, new ScriptedReader(Speech));
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.StoppedForTrainer = true;

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OrchestratorEvent.ResumeAsync(state, () => Task.FromResult(true),
                TimeSpan.FromSeconds(10), NullLogger.Instance, new CancellationToken(canceled: true)));

            Assert.Equal([EventState.Resume], state.State);
        }

        // The operator fights on after Resume: each change restarts the stale clock, and the free field carries on.
        [Fact]
        public async Task Resume_AfterATrainerStop_BattleThenFreeField_CarriesOn()
        {
            List<string> calls = [];
            FakeBot bot = RsBot(calls, new ScriptedReader(TrainerBattle, TrainerBattle with { TextPrinter = null }, Speech, FieldFree));
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.StoppedForTrainer = true;

            await ResumeAsync(state, calls, NullLogger.Instance);

            Assert.Equal(["milestone"], calls);
            Assert.Equal([EventState.DecideOverworldAction], state.State);
        }

        // A trainer stop on the anchor walk parks under Waiting; the walk goes on after Resume. Other Waitings end it.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnchorWalkGoesOn_TrainerStop_KeepsTheWalk(bool stoppedForTrainer)
        {
            GameState state = new() { Profile = FakeBot.DefaultProfile(), StoppedForTrainer = stoppedForTrainer };
            state.State.Push(EventState.ReturnToStart);
            state.State.Push(EventState.Waiting);

            bool goesOn = OrchestratorEvent.AnchorWalkGoesOn(state, new Anchor(34, 547, 304, 0, 6), "Route 30 - Grass", NullLogger.Instance);

            Assert.Equal(stoppedForTrainer, goesOn);
            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], state.State);
        }

        [Theory]
        [InlineData(GameFlavor.HGSS, GameScreen.BattleMenu)]
        [InlineData(GameFlavor.HGSS, GameScreen.OtherApp)]
        [InlineData(GameFlavor.HGSS, GameScreen.Transitioning)]
        [InlineData(GameFlavor.RS, GameScreen.BattleMenu)]
        [InlineData(GameFlavor.RS, GameScreen.OtherApp)]
        [InlineData(GameFlavor.RS, GameScreen.Transitioning)]
        public async Task Resume_TargetOffTheField_ParksKeepingItThenRecordsOnTheField(GameFlavor flavor, GameScreen screen)
        {
            List<string> calls = [];
            List<string> sent = [];
            (FakeBot bot, GameState state, Func<Task> resume) = TargetResume(flavor, new GameSnapshot(screen, null, null, null, null), calls, sent,
                out RecordingLogger<OrchestratorEvent> log);

            await resume();

            Assert.Equal([EventState.Waiting], state.State);
            Assert.NotNull(state.TargetPokemon);
            Assert.Empty(calls);
            Assert.Empty(sent);
            Assert.Empty(bot.Macros);
            Assert.Equal(0, bot.PartyReads);
            (LogLevel level, string message, Exception? logged) = Assert.Single(log.Entries);
            Assert.Equal(LogLevel.Warning, level);
            Assert.Equal("[Orchestrator] Resume: ", message);
            Assert.StartsWith("Waited for the field before the catch check", Assert.IsType<GameStateTimeoutException>(logged).Message);

            bot.State = new ScriptedReader(FieldFree);
            state.SwapState(EventState.Resume);
            await resume();

            Assert.Equal(["save", "caught", "milestone"], calls);
            Assert.Null(state.TargetPokemon);
            Assert.Equal([EventState.DecideOverworldAction], state.State);
        }

        [Theory]
        [InlineData(GameFlavor.HGSS, GameScreen.FieldTask)]
        [InlineData(GameFlavor.HGSS, GameScreen.FieldFree)]
        [InlineData(GameFlavor.RS, GameScreen.FieldTask)]
        [InlineData(GameFlavor.RS, GameScreen.FieldFree)]
        public async Task Resume_TargetOnTheField_StartMenuIncluded_ChecksTheCatch(GameFlavor flavor, GameScreen screen)
        {
            List<string> calls = [];
            (FakeBot bot, GameState state, Func<Task> resume) = TargetResume(flavor, new GameSnapshot(screen, null, null, null, null), calls, [], out _);

            await resume();

            Assert.Equal(["save", "caught", "milestone"], calls);
            Assert.Null(state.TargetPokemon);
            Assert.Empty(bot.Macros);
            Assert.Equal([EventState.DecideOverworldAction], state.State);
        }

        private static (FakeBot, GameState, Func<Task>) TargetResume(GameFlavor flavor, GameSnapshot seen, List<string> calls, List<string> sent,
            out RecordingLogger<OrchestratorEvent> log)
        {
            FakeBot bot = new(Task.CompletedTask, flavor == GameFlavor.HGSS ? HgssShaped(calls) : NoNavigationProfile(calls))
            {
                PartyBlocks = [Block(1, 1), Block(TargetPid, TargetSpecies)],
                State = new ScriptedReader(seen),
                Pressed = m => calls.Add("press " + m),
            };
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();
            RecordingLogger<OrchestratorEvent> logger = new();
            log = logger;
            Task Resume() => OrchestratorEvent.ResumeAsync(state,
                () => OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                    _ => { calls.Add("caught"); return Task.CompletedTask; },
                    _ => { calls.Add("milestone"); return Task.CompletedTask; },
                    s => { sent.Add(s); return Task.CompletedTask; }, NullLogger.Instance, CancellationToken.None),
                TimeSpan.FromMilliseconds(50), logger, CancellationToken.None);
            return (bot, state, Resume);
        }

        private static (GameState State, Func<Task> Resume) BotCatch(FakeBot bot, List<string> calls, List<string> sent, Func<Task<bool>>? check = null)
        {
            bot.State = new ScriptedReader(FieldFree);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);
            state.TargetPokemon = Caught();
            state.TargetPokemon.PokemonData.Name = "Pikachu";
            return (state, () => OrchestratorEvent.ResumeAfterBotCatchAsync(state,
                tell => check?.Invoke() ?? OrchestratorEvent.CheckForCatchAsync(state, new PokemonStateReader(), new ServiceCollection().BuildServiceProvider(),
                    _ => { calls.Add("caught"); return Task.CompletedTask; },
                    _ => { calls.Add("milestone"); return Task.CompletedTask; }, tell, NullLogger.Instance, CancellationToken.None, caughtByBot: true),
                s => { sent.Add(s); return Task.CompletedTask; }, TimeSpan.FromMilliseconds(50), NullLogger.Instance, CancellationToken.None));
        }

        private const string NotFoundMessage = "fake.nds: auto-catch caught the shiny Pikachu, but it was not found in the party or the boxes, or they could not be read. It is not saved and not recorded. The hunt is waiting: look for it in the game, then press Resume to check once more. If it is still not found then, the hunt goes on without recording it.";

        [Fact]
        public async Task BotCatch_Found_SavesRecordsAndCarriesOn()
        {
            List<string> calls = [];
            List<string> sent = [];
            var (state, resume) = BotCatch(new(Task.CompletedTask, HgssShaped(calls)) { PartyBlocks = [Block(TargetPid, TargetSpecies)] }, calls, sent);

            await resume();

            Assert.Equal(["save", "caught", "milestone"], calls);
            Assert.Null(state.TargetPokemon);
            Assert.Equal([EventState.DecideOverworldAction], state.State);
            Assert.Empty(sent);
        }

        [Fact]
        public async Task BotCatch_SaveStops_ParksWithOneMessage_ResumeRecords()
        {
            List<string> calls = [];
            List<string> sent = [];
            FakeBot bot = new(Task.CompletedTask, HgssShaped(calls, Stop)) { PartyBlocks = [Block(TargetPid, TargetSpecies)] };
            var (state, resume) = BotCatch(bot, calls, sent);

            await resume();

            Assert.Equal([EventState.Waiting], state.State);
            Assert.NotNull(state.TargetPokemon);
            Assert.Contains(Stop, Assert.Single(sent));

            state.SwapState(EventState.Resume);
            await ResumeAsync(state, calls, NullLogger.Instance);

            Assert.Equal(["save", "save", "caught", "milestone"], calls);
            Assert.Equal([EventState.DecideOverworldAction], state.State);
        }

        [Fact]
        public async Task BotCatch_NotFound_ParksWithOneMessage()
        {
            List<string> calls = [];
            List<string> sent = [];
            var (state, resume) = BotCatch(new(Task.CompletedTask, HgssShaped(calls)) { PartyBlocks = [Block(1, 1)] }, calls, sent);

            await resume();

            Assert.Empty(calls);
            Assert.NotNull(state.TargetPokemon);
            Assert.Equal([EventState.Waiting], state.State);
            Assert.Equal([NotFoundMessage], sent);
        }

        [Fact]
        public async Task BotCatch_PartyUnreadable_ParksWithOneMessage()
        {
            List<string> sent = [];
            var (state, resume) = BotCatch(new(Task.CompletedTask), [], sent, check: () => Task.FromResult(false));

            await resume();

            Assert.NotNull(state.TargetPokemon);
            Assert.Equal([EventState.Waiting], state.State);
            Assert.Equal([NotFoundMessage], sent);
        }

        [Fact]
        public async Task Resume_NotAfterATrainerStop_ReadsNoGameState()
        {
            List<string> calls = [];
            ScriptedReader game = new(Speech);
            FakeBot bot = RsBot(calls, game);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.Resume);

            await ResumeAsync(state, calls, NullLogger.Instance);

            Assert.Equal(0, game.Reads);
            Assert.Equal(["milestone"], calls);
            Assert.Equal([EventState.DecideOverworldAction], state.State);
        }

        [Fact]
        public async Task Finish_WithoutOverworldNavigation_CompletesInPlace()
        {
            FakeBot bot = new(Task.CompletedTask, NoNavigationProfile([]));
            GameState state = StateFor(bot, new ShinyTarget(), EventState.DecideOverworldAction);
            state.BattleMode = BattleMode.Battle;

            await OrchestratorEvent.FinishAsync(state);

            Assert.Equal([EventState.Complete], state.State);
            Assert.False(state.CompleteAfterReturn);
            Assert.Equal(BattleMode.Flee, state.BattleMode);
        }

        [Fact]
        public async Task Finish_WithOverworldNavigation_WalksHome()
        {
            FakeBot bot = new(Task.CompletedTask);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.DecideOverworldAction);
            state.BattleMode = BattleMode.Battle;

            await OrchestratorEvent.FinishAsync(state);

            Assert.Equal([EventState.ReturnToStart], state.State);
            Assert.True(state.CompleteAfterReturn);
            Assert.Equal(BattleMode.Flee, state.BattleMode);
        }

        private const string SlowTransition = "A first Pokémon at or below the wild level gets the long battle transition.";

        private static Task LogWildAsync(GameState state, byte level) => OrchestratorEvent.LogEncounterAndAskTargetAsync(state,
            new PokemonData { Level = level, PID = 0x12345678 }, _ => Task.CompletedTask, _ => Task.CompletedTask, NullLogger.Instance);

        [Fact]
        public async Task LevelLine_AddedOnceWhenAWildIsAtOrAboveTheLead()
        {
            FakeBot bot = new(Task.CompletedTask, NoNavigationProfile([]));
            GameState state = StateFor(bot, new ShinyTarget(), EventState.PokemonDataPending);
            state.SpeedLines = [];
            state.LeadLevel = 7;

            await LogWildAsync(state, 3);
            Assert.Empty(state.SpeedLines);
            await LogWildAsync(state, 7);
            Assert.Equal([SlowTransition], state.SpeedLines);
            await LogWildAsync(state, 8);
            Assert.Equal([SlowTransition], state.SpeedLines);
        }

        [Fact]
        public async Task LevelLine_NotAddedWithoutSpeedLines()
        {
            FakeBot bot = new(Task.CompletedTask);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.PokemonDataPending);

            await LogWildAsync(state, 50);

            Assert.Null(state.SpeedLines);
        }

        private const ushort Tackle = 33, Ember = 52, Growl = 45;

        private static PokemonMetadataService Moves()
        {
            PokemonMetadataService metadata = new(null!);
            metadata.SeedMove(new PokemonMoveMetadata { Id = Tackle, Name = "Tackle", DamageClass = "physical" });
            metadata.SeedMove(new PokemonMoveMetadata { Id = Ember, Name = "Ember", DamageClass = "special" });
            metadata.SeedMove(new PokemonMoveMetadata { Id = Growl, Name = "Growl", DamageClass = "status" });
            return metadata;
        }

        private static PokemonData HgssMon(ushort hp, byte tacklePp = 35, byte emberPp = 0, byte growlPp = 0) => new()
        {
            HP = hp, MaxHP = 40, Move1 = Tackle, Move1PP = tacklePp, Move2 = Ember, Move2PP = emberPp, Move3 = Growl, Move3PP = growlPp,
        };

        private static bool CanFight(TrainType trainType, int? switchSlot, params PokemonData[] party)
        {
            GameState state = new() { Profile = FakeBot.DefaultProfile(), TrainType = trainType, SwitchSlot = switchSlot };
            PokemonState pokeState = new() { PartySize = party.Length };
            party.CopyTo(pokeState.PartyPokemon, 0);
            return OrchestratorEvent.CanFightNextEncounter(state, pokeState, party[0], Moves().GetPokemonMoveMetadata);
        }

        // Standard hunt: HP above a quarter and at least three damaging PP.
        [Theory]
        [InlineData((ushort)40, (byte)35, (byte)0, (byte)0, true)]
        [InlineData((ushort)11, (byte)35, (byte)0, (byte)0, true)]
        [InlineData((ushort)10, (byte)35, (byte)0, (byte)0, false)]
        [InlineData((ushort)0, (byte)35, (byte)0, (byte)0, false)]
        [InlineData((ushort)40, (byte)2, (byte)0, (byte)40, false)]
        [InlineData((ushort)40, (byte)2, (byte)1, (byte)0, true)]
        [InlineData((ushort)40, (byte)0, (byte)0, (byte)40, false)]
        public void CanFight_HgssStandard_IsTodays(ushort hp, byte tacklePp, byte emberPp, byte growlPp, bool expected)
        {
            Assert.Equal(expected, CanFight(TrainType.Standard, null, HgssMon(hp, tacklePp, emberPp, growlPp)));
        }

        // Switch hunt: the lead only needs HP; the battler in the 1-based slot needs HP and PP, and must be there.
        [Theory]
        [InlineData((ushort)5, (ushort)40, (byte)35, 2, 2, true)]
        [InlineData((ushort)0, (ushort)40, (byte)35, 2, 2, false)]
        [InlineData((ushort)40, (ushort)10, (byte)35, 2, 2, false)]
        [InlineData((ushort)40, (ushort)40, (byte)2, 2, 2, false)]
        [InlineData((ushort)40, (ushort)40, (byte)35, 2, 3, false)]
        [InlineData((ushort)40, (ushort)40, (byte)35, 3, 3, true)]
        public void CanFight_HgssSwitch_IsTodays(ushort leadHp, ushort battlerHp, byte battlerTacklePp, int partySize, int switchSlot, bool expected)
        {
            PokemonData[] party = [HgssMon(leadHp, tacklePp: 0), .. Enumerable.Repeat(HgssMon(battlerHp, battlerTacklePp), partySize - 1)];

            Assert.Equal(expected, CanFight(TrainType.Switch, switchSlot, party));
        }

        // A Gen 3 party record of a Mudkip (internal 283), MaxHP 40, Tackle, Ember and Growl, as the game stores it:
        // pid % 24 == 0 keeps the substructures in order, and otId 0 makes the key the pid.
        private static byte[] Gen3Mon(ushort hp, byte tacklePp = 35, byte emberPp = 0, byte growlPp = 0, byte level = 10)
        {
            const uint pid = 0x60;
            byte[] plain = new byte[48];
            BitConverter.GetBytes((ushort)283).CopyTo(plain, 0);
            BitConverter.GetBytes(Tackle).CopyTo(plain, 12);
            BitConverter.GetBytes(Ember).CopyTo(plain, 14);
            BitConverter.GetBytes(Growl).CopyTo(plain, 16);
            (plain[20], plain[21], plain[22]) = (tacklePp, emberPp, growlPp);
            ushort checksum = 0;
            for (int i = 0; i < 48; i += 2)
            {
                checksum += BitConverter.ToUInt16(plain, i);
            }
            byte[] block = new byte[Gen3PokemonParser.PartyBlockSize];
            BitConverter.GetBytes(pid).CopyTo(block, 0x00);
            BitConverter.GetBytes(checksum).CopyTo(block, 0x1C);
            for (int i = 0; i < 48; i += 4)
            {
                BitConverter.GetBytes(BitConverter.ToUInt32(plain, i) ^ pid).CopyTo(block, 0x20 + i);
            }
            block[0x54] = level;
            BitConverter.GetBytes(hp).CopyTo(block, 0x56);
            BitConverter.GetBytes((ushort)40).CopyTo(block, 0x58);
            return block;
        }

        private static ChainBlockResult[] ZeroBlocks(IReadOnlyList<ChainBlockRequest> blocks) =>
            blocks.Select(b => new ChainBlockResult(ChainBlockStatus.Ok, 0, new byte[b.Length])).ToArray();

        private static FakeBot RsBot(params byte[][] party) => RsBot(ZeroBlocks, null, party);

        private static FakeBot RsBot(Func<IReadOnlyList<ChainBlockRequest>, ChainBlockResult[]> chainBlocks, params byte[][] party) =>
            RsBot(chainBlocks, null, party);

        private static FakeBot RsBot(Func<IServiceProvider, IBot, IBotEvent<bool>> createPickupVisit, params byte[][] party) =>
            RsBot(ZeroBlocks, createPickupVisit, party);

        private static FakeBot RsBot(Func<IReadOnlyList<ChainBlockRequest>, ChainBlockResult[]> chainBlocks,
            Func<IServiceProvider, IBot, IBotEvent<bool>>? createPickupVisit, params byte[][] party)
        {
            PokemonMetadataService metadata = Moves();
            metadata.Seed(new PokemonMetadata { Id = 258, PokemonName = "Mudkip", PokeApiName = "mudkip" });
            GameProfile rs = RsProfile.Create(metadata, new MapService(new Dictionary<int, Map>()));
            return new FakeBot(Task.CompletedTask, new GameProfile(rs.Flavor, rs.Capabilities, [0], (_, _) => new RsPointerService(), rs.Parser,
                rs.BattleParser, rs.CreateOverworldReader, rs.Maps, rs.Graph, rs.Pathfinding, rs.CreateStateReader, rs.CreateBattleEvent, rs.SaveGame,
                createNavigatorEvent: rs.CreateNavigatorEvent, isPickupMember: rs.IsPickupMember, createPickupVisit: createPickupVisit, createStarterHuntSteps: rs.CreateStarterHuntSteps,
                rateInputs: rs.RateInputs, closeRepelMessage: rs.CloseRepelMessage))
            {
                PartyBlocks = party,
                ChainBlocks = chainBlocks,
            };
        }

        private static GameState Training(FakeBot bot, TrainType trainType, int? switchSlot = null, int targetLevel = 50)
        {
            GameState state = StateFor(bot, new ShinyTarget(), EventState.DecideOverworldAction);
            (state.TrainType, state.SwitchSlot, state.TargetLevel) = (trainType, switchSlot, targetLevel);
            (state.OriginalBattleMode, state.BattleMode) = (BattleMode.Battle, BattleMode.Flee);
            return state;
        }

        // No PickupTally: a Pickup visit would throw.
        private static Task DecideAsync(GameState state, Func<GameState, bool>? endsHere = null) =>
            OrchestratorEvent.DecideOverworldAction(state, new PokemonStateReader(), Moves().GetPokemonMoveMetadata, null!, NullLogger.Instance, CancellationToken.None, endsHere);

        [Fact]
        public async Task Decide_RsStandard_Ready_FightsTheNextEncounter()
        {
            GameState state = Training(RsBot(Gen3Mon(40)), TrainType.Standard);

            await DecideAsync(state);

            Assert.Equal([EventState.Encountering], state.State);
            Assert.Equal(BattleMode.Battle, state.BattleMode);
        }

        // Too hurt, two damaging PP (Growl's do not count), or fainted: the Pokémon Center trip, fleeing.
        [Theory]
        [InlineData((ushort)10, (byte)35, (byte)0)]
        [InlineData((ushort)40, (byte)2, (byte)40)]
        [InlineData((ushort)0, (byte)35, (byte)0)]
        public async Task Decide_RsStandard_HurtSpentOrFainted_GoesToThePokemonCenterFleeing(ushort hp, byte tacklePp, byte growlPp)
        {
            GameState state = Training(RsBot(Gen3Mon(hp, tacklePp, growlPp: growlPp)), TrainType.Standard);

            await DecideAsync(state);

            Assert.Equal([EventState.GoToPokemonCenter], state.State);
            Assert.Equal(BattleMode.Flee, state.BattleMode);
        }

        // Slot 2 at 10 HP of 40 takes the heal trip; slot 3 is ready and fights, though the lead has no PP.
        [Theory]
        [InlineData(2, EventState.GoToPokemonCenter)]
        [InlineData(3, EventState.Encountering)]
        public async Task Decide_RsSwitch_ReadsTheBattlerInItsSlot(int switchSlot, EventState next)
        {
            GameState state = Training(RsBot(Gen3Mon(40, tacklePp: 0), Gen3Mon(10), Gen3Mon(40)), TrainType.Switch, switchSlot);

            await DecideAsync(state);

            Assert.Equal([next], state.State);
        }

        [Theory]
        [InlineData((byte)11, false, EventState.Encountering)]
        [InlineData((byte)12, true, EventState.ReturnToStart)]
        public async Task Decide_RsTargetLevel_EndsTrainingAndWalksHome(byte level, bool complete, EventState next)
        {
            GameState state = Training(RsBot(Gen3Mon(40, level: level)), TrainType.Standard, targetLevel: 12);
            state.Target = new NoTarget();

            await DecideAsync(state);

            Assert.Equal(complete, state.TrainingComplete);
            Assert.Equal(complete, state.CompleteAfterReturn);
            Assert.Equal([next], state.State);
        }

        [Theory]
        [InlineData(TrainType.Standard, null, (ushort)40, "heal trip: Mudkip HP 40/40, damaging PP 0")]
        [InlineData(TrainType.Switch, 2, (ushort)40, "heal trip: Mudkip HP 10/40, damaging PP 35")]
        [InlineData(TrainType.Switch, 2, (ushort)0, "heal trip: Mudkip HP 0/40, damaging PP 0")]
        [InlineData(TrainType.Switch, 3, (ushort)40, "heal trip: switch slot 3 is empty")]
        public async Task HealTripLine_NamesWhyTheTripWasTaken(TrainType trainType, int? switchSlot, ushort leadHp, string line)
        {
            FakeBot bot = RsBot(Gen3Mon(leadHp, tacklePp: 0), Gen3Mon(10));
            GameState state = Training(bot, trainType, switchSlot);
            PokemonState party = await new PokemonStateReader().GetPartyState(bot);

            Assert.False(OrchestratorEvent.CanFightNextEncounter(state, party, party.PartyPokemon[0]!, Moves().GetPokemonMoveMetadata));
            Assert.Equal(line, OrchestratorEvent.HealTripLine(state, party, party.PartyPokemon[0]!, Moves().GetPokemonMoveMetadata));
        }

        // A Pickup visit with a fixed result; one that stops parks the stack in Waiting, as HgssPickupTakeEvent does.
        private sealed class FixedVisit(bool done) : IBotEvent<bool>
        {
            // Written and read by the test's one async flow; no lock.
            public int Runs { get; private set; }

            public Task ExecuteAsync(GameState state, CancellationToken cancellationToken) => ExecuteWithResultAsync(state, cancellationToken);

            public Task<bool> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
            {
                Runs++;
                if (!done)
                {
                    state.State.Pop();
                    state.State.Push(EventState.Waiting);
                }
                return Task.FromResult(done);
            }
        }

        private static readonly Func<IServiceProvider, IBot, IBotEvent<bool>> NoVisit = (_, _) => throw new InvalidOperationException("the visit was made");

        private static FakeBot PickupBot(GameFlavor flavor, Func<IServiceProvider, IBot, IBotEvent<bool>> createPickupVisit)
        {
            GameProfile p = flavor == GameFlavor.HGSS
                ? HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService())
                : RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()));
            // FakeBot reads revision 0, which only HGSS has a table for.
            Func<string?, int, IPointerService> addresses = flavor == GameFlavor.HGSS ? p.Addresses : (_, _) => new RsPointerService();
            return new FakeBot(Task.CompletedTask, new GameProfile(p.Flavor, p.Capabilities, [0], addresses, new PidSpeciesParser(), p.BattleParser,
                p.CreateOverworldReader, p.Maps, p.Graph, p.Pathfinding, p.CreateStateReader, p.CreateBattleEvent, p.SaveGame,
                createNavigatorEvent: p.CreateNavigatorEvent, isPickupMember: p.IsPickupMember, createPickupVisit: createPickupVisit, createStarterHuntSteps: p.CreateStarterHuntSteps,
                rateInputs: p.RateInputs, closeRepelMessage: p.CloseRepelMessage,
                createHeadbuttEncounter: p.CreateHeadbuttEncounter, readTrainerId: p.ReadTrainerId,
                createFishingEncounter: p.CreateFishingEncounter, readRodsInBag: p.ReadRodsInBag, readWalkCapability: p.ReadWalkCapability))
            {
                PartyBlocks = [Block(TargetPid, TargetSpecies)],
                ChainBlocks = ZeroBlocks,
                // Rate inputs: HGSS reads the clock through the state reader, RS the Repel counter in a chain block.
                State = flavor == GameFlavor.HGSS ? new HgssFieldSystemStateReader(new FakeMemoryClient(), new HgssPointerService()) : null!,
            };
        }

        private static GameState FleeHunt(FakeBot bot, bool pickup)
        {
            GameState state = StateFor(bot, new ShinyTarget(), EventState.DecideOverworldAction);
            // BattleMode differs from the hunt's, so a decision that goes on to encounter shows it set.
            (state.Pickup, state.OriginalBattleMode, state.BattleMode) = (pickup, BattleMode.Flee, BattleMode.Battle);
            return state;
        }

        // The party holds nothing: the visit runs on every decision that goes on to an encounter,
        // decided by no read before the list.
        [Theory]
        [InlineData(GameFlavor.HGSS)]
        [InlineData(GameFlavor.RS)]
        public async Task Decide_PickupOn_RunsTheProfilesVisitThenEncounters(GameFlavor flavor)
        {
            FixedVisit visit = new(true);
            List<IBot> madeFor = [];
            FakeBot bot = PickupBot(flavor, (_, b) => { madeFor.Add(b); return visit; });
            GameState state = FleeHunt(bot, pickup: true);

            await DecideAsync(state);

            Assert.Equal([bot], madeFor);
            Assert.Equal(1, visit.Runs);
            Assert.Equal([EventState.Encountering], state.State);
        }

        [Fact]
        public async Task Decide_PickupOnAndTheVisitStops_DoesNotEncounter()
        {
            FakeBot bot = PickupBot(GameFlavor.RS, (_, _) => new FixedVisit(false));
            GameState state = FleeHunt(bot, pickup: true);

            await DecideAsync(state);

            Assert.Equal([EventState.Waiting], state.State);
            Assert.Equal(BattleMode.Battle, state.BattleMode);
        }

        [Theory]
        [InlineData(GameFlavor.HGSS)]
        [InlineData(GameFlavor.RS)]
        public async Task Decide_PickupOff_NeverMakesTheVisit(GameFlavor flavor)
        {
            GameState state = FleeHunt(PickupBot(flavor, NoVisit), pickup: false);

            await DecideAsync(state);

            Assert.Equal([EventState.Encountering], state.State);
        }

        [Fact]
        public async Task Decide_PickupOnAndAHealTrip_NoVisit()
        {
            GameState state = Training(RsBot(NoVisit, Gen3Mon(10)), TrainType.Standard);
            state.Pickup = true;

            await DecideAsync(state);

            Assert.Equal([EventState.GoToPokemonCenter], state.State);
        }

        // A fake party block for RateInputs: level, HP, ability, and 1 for an egg.
        private sealed class RateFieldsParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => new PokemonData { Level = raw[0], HP = raw[1], Ability = raw[2], IVs = raw[3] == 1 ? 1u << 30 : 0 };
        }

        private static PokemonState Party(params byte[][] members)
        {
            PokemonState party = new() { PartySize = members.Length };
            for (int i = 0; i < members.Length; i++) party.PartyPokemon[i] = new RateFieldsParser().Parse(members[i]);
            return party;
        }

        [Fact]
        public void RateInputsOf_RepelOn_SkipsFaintedAndEggs()
        {
            RateInputs inputs = RateInputs.Of(5, 20, 50, Party([1, 10, 0, 1], [30, 0, 0, 0], [12, 20, 0, 0]));

            Assert.Equal(new RateInputs(5, 20, 50, 12, 0, 1, true), inputs);
        }

        // No Repel, or the save's section table not read yet: no Repel level.
        [Theory]
        [InlineData(0)]
        [InlineData(null)]
        public void RateInputsOf_NoRepel_NoRepelLevel(int? repelSteps)
        {
            RateInputs inputs = RateInputs.Of(0, 4, repelSteps, Party([12, 20, 51, 0]));

            Assert.Equal(new RateInputs(0, 4, repelSteps, null, 51, 12, false), inputs);
        }

        private static (FakeBot Bot, FakeMemoryClient Memory) HgssDecisionBot(params byte[][] party)
        {
            HgssPointerService table = new();
            FakeMemoryClient memory = new();
            memory.Place(table.LiveClock + 0x0C, BitConverter.GetBytes(3u));
            memory.Place(table.LiveClock + 0x10, BitConverter.GetBytes(21u));
            GameProfile hgss = new(GameFlavor.HGSS,
                new GameCapabilities(HasOverworldNavigation: false, HasWildEncounters: false, HasTraining: false, HasEggs: false,
                    CanReadBoxes: true, HasSoftResetStarterHunt: false, HasShinyStarterHunt: false, HasWishmakerJirachi: false),
                [0], (_, _) => table, new RateFieldsParser(), battleParser: null, rateInputs: FakeBot.DefaultProfile().RateInputs);
            FakeBot bot = new(Task.CompletedTask, hgss) { PartyBlocks = party, State = new HgssFieldSystemStateReader(memory, table) };
            return (bot, memory);
        }

        [Fact]
        public async Task Decide_Hgss_KeepsTheRateInputsFromOneRequest()
        {
            (FakeBot bot, FakeMemoryClient memory) = HgssDecisionBot([12, 20, 51, 0]);
            HgssPointerService table = new();
            const uint fs = 0x02100000, saveData = 0x02200000, roamerOffset = 0x68A4;
            memory.Place(table.Anchor, BitConverter.GetBytes(fs));
            memory.Place(fs + (uint)table.SaveDataOffset, BitConverter.GetBytes(saveData));
            memory.Place(saveData + (uint)table.SaveSectionTableOffset, BitConverter.GetBytes(21u));
            memory.Place(saveData + (uint)table.SaveSectionTableOffset + 0x08, BitConverter.GetBytes(roamerOffset));
            memory.Place(saveData + 0x10 + roamerOffset + 0x65, [150]);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.DecideOverworldAction);

            await DecideAsync(state);
            await DecideAsync(state);

            Assert.Equal(new RateInputs(3, 21, 150, 12, 51, 12, false), state.RatesSeen);
            Assert.Equal(3, memory.ChainReads.Count);
            Assert.Equal(2, memory.ChainReads[2].Blocks.Count);
            Assert.Equal(2, bot.PartyReads);
            Assert.Equal([EventState.Encountering], state.State);
        }

        // One chain read beside the party read and no overworld read: the bot has no reader, so one would throw.
        [Fact]
        public async Task Decide_NoPlan_IsTodaysDecision()
        {
            (FakeBot bot, FakeMemoryClient memory) = HgssDecisionBot([12, 20, 51, 0]);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.DecideOverworldAction);

            await DecideAsync(state);

            Assert.Single(memory.ChainReads);
            Assert.Equal(1, bot.PartyReads);
            Assert.Equal(new RateInputs(3, 21, null, null, 51, 12, false), state.RatesSeen);
            Assert.Equal([EventState.Encountering], state.State);
        }

        [Fact]
        public async Task Decide_StepEndsHere_CompletesWithNoPressOrPickupVisit()
        {
            (FakeBot bot, FakeMemoryClient memory) = HgssDecisionBot([12, 20, 51, 0]);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.DecideOverworldAction);
            state.Pickup = true;
            RateInputs? seen = null;

            await DecideAsync(state, s => { seen = s.RatesSeen; return true; });

            Assert.Equal([EventState.Complete], state.State);
            Assert.Empty(bot.Macros);
            Assert.Single(memory.ChainReads);
            Assert.Equal(new RateInputs(3, 21, null, null, 51, 12, false), seen);
        }

        [Fact]
        public async Task Decide_StepEndsHere_False_IsTodaysEncounter()
        {
            (FakeBot bot, _) = HgssDecisionBot([12, 20, 51, 0]);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.DecideOverworldAction);

            await DecideAsync(state, _ => false);

            Assert.Equal([EventState.Encountering], state.State);
        }

        // A lead with no damaging PP would take a heal trip; a step that ends here leaves before it.
        [Fact]
        public async Task Decide_StepEndsHere_HurtLead_EndsBeforeTheHealTrip()
        {
            (FakeBot bot, _) = HgssDecisionBot([12, 20, 51, 0]);
            GameState state = Training(bot, TrainType.Standard);

            await DecideAsync(state, _ => true);

            Assert.Equal([EventState.Complete], state.State);
        }

        [Fact]
        public async Task Decide_StepComplete_FinishWinsOverTheSwitch()
        {
            (FakeBot bot, _) = HgssDecisionBot([12, 20, 51, 0]);
            GameState state = StateFor(bot, new ShinyTarget(), EventState.DecideOverworldAction);
            state.MilestoneComplete = true;
            int asked = 0;

            await DecideAsync(state, _ => { asked++; return true; });

            Assert.Equal(0, asked);
            Assert.Equal([EventState.Complete], state.State);
        }

        // 0x02026AB6 is RS's Repel step counter, read as one 2-byte block; RS reads no clock.
        [Fact]
        public async Task Decide_Rs_KeepsTheRepelCounterFromOneBlock()
        {
            List<IReadOnlyList<ChainBlockRequest>> requests = [];
            FakeBot bot = RsBot(blocks =>
            {
                requests.Add(blocks);
                return [new ChainBlockResult(ChainBlockStatus.Ok, 0, BitConverter.GetBytes((ushort)3))];
            }, Gen3Mon(40));
            GameState state = Training(bot, TrainType.Standard);

            await DecideAsync(state);

            Assert.Equal(new RateInputs(null, null, 3, 10, 0, 10, false), state.RatesSeen);
            ChainBlockRequest block = Assert.Single(Assert.Single(requests));
            Assert.Equal((0x02026AB6u, 0, 2), (block.Anchor, block.Hops.Length, block.Length));
        }

        // Told when the milestone becomes complete after Init's read, never at Start, never twice.
        [Theory]
        [InlineData(null, true, true, 0)]
        [InlineData(null, false, false, 0)]
        [InlineData(false, false, false, 0)]
        [InlineData(false, true, true, 1)]
        [InlineData(true, true, true, 0)]
        public async Task TellIfComplete_NoPlan(bool? told, bool complete, bool toldAfter, int sentences)
        {
            List<string> sent = [];

            bool result = await OrchestratorEvent.TellIfCompleteAsync(told, complete, () => "Route 30 - Grass is complete on fake.nds.",
                s => { sent.Add(s); return Task.CompletedTask; });

            Assert.Equal(toldAfter, result);
            Assert.Equal(sentences, sent.Count);
        }

        // Each step's orchestrator starts its told flag at null, so two steps on one milestone tell it once:
        // A sees it complete mid-hunt, B sees it complete at its Init.
        [Fact]
        public async Task TellIfComplete_TwoStepsOneMilestone_TellsOnce()
        {
            List<string> sent = [];
            Func<string, Task> tell = s => { sent.Add(s); return Task.CompletedTask; };
            Func<string> sentence = () => "Route 30 - Grass is complete on fake.nds.";

            bool? stepA = await OrchestratorEvent.TellIfCompleteAsync(null, false, sentence, tell);
            stepA = await OrchestratorEvent.TellIfCompleteAsync(stepA, true, sentence, tell);
            await OrchestratorEvent.TellIfCompleteAsync(null, true, sentence, tell);

            Assert.True(stepA);
            Assert.Single(sent);
        }

        [Fact]
        public async Task Tell_SendThrows_TheHuntGoesOn()
        {
            await OrchestratorEvent.TellAsync(_ => throw new System.Threading.Channels.ChannelClosedException(), "Route 30 - Grass is complete on fake.nds.", NullLogger.Instance);
        }
    }
}
