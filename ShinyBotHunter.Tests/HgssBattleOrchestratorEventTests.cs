using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using System.Threading.Channels;

namespace ShinyBotHunter.Tests
{
    // Every metadata here leaves IsDay and IsNight null, so the clock read inside WillEvolve
    // does not affect the result. In the collection because the trainer tests open maps.bin without read sharing.
    [Collection("macro-registry")]
    public class HgssBattleOrchestratorEventTests
    {
        private static readonly byte[] CorruptBlock = [0xFF];

        private sealed class CorruptFlagParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => new PokemonData { IsCorrupt = raw.Length > 0 && raw[0] == CorruptBlock[0] };
        }

        private sealed class BattleMenuReader : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(new GameSnapshot(GameScreen.BattleMenu, null, null, null, null));
        }

        private static FakeBot BattleBot(ChainBlockResult foe)
        {
            GameProfile hgss = FakeBot.DefaultProfile();
            GameProfile profile = new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, new CorruptFlagParser(), hgss.BattleParser,
                hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent, hgss.SaveGame,
                createNavigatorEvent: hgss.CreateNavigatorEvent, isPickupMember: hgss.IsPickupMember, rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage,
                createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);
            return new FakeBot(Task.CompletedTask, profile)
            {
                ChainBlocks = _ => [new ChainBlockResult(ChainBlockStatus.Ok, 4, [1]), foe],
                State = new BattleMenuReader(),
                PartyReadError = new PartyReadUnavailableException("No party passed validation."),
            };
        }

        private static readonly ChainBlockResult ParsedFoe = new(ChainBlockStatus.Ok, 4, [0]);

        private static GameState StartingBattle(FakeBot bot, ITarget target)
        {
            GameState state = new() { Bot = bot, Profile = bot.Profile, Target = target, Milestone = "Phase" };
            state.State.Push(EventState.PokemonDataPending);
            return state;
        }

        private static Task BattleStartAsync(GameState state, List<(string Call, PersistPokemonData Data)> calls, TimeSpan? foeWindow = null) =>
            HgssBattleOrchestratorEvent.BattleStartAsync(state, new HgssSession(state.Bot),
                p => { calls.Add(("add", p)); return Task.CompletedTask; },
                p => { calls.Add(("notify", p)); return Task.CompletedTask; },
                foeWindow ?? TimeSpan.FromSeconds(2), NullLogger.Instance, CancellationToken.None);

        [Fact]
        public async Task BattleStart_StateUnreadable_ShinyFoe_IsLoggedAlertedAndParks()
        {
            FakeBot bot = BattleBot(ParsedFoe);
            GameState state = StartingBattle(bot, new ShinyTarget());
            List<(string Call, PersistPokemonData Data)> calls = [];

            await BattleStartAsync(state, calls);

            Assert.Equal(["add", "notify"], calls.Select(c => c.Call));
            Assert.Same(calls[0].Data, calls[1].Data);
            Assert.Same(calls[0].Data, state.TargetPokemon);
            Assert.Equal([EventState.Waiting], state.State);
            Assert.Equal(0, bot.PartyReads);
        }

        [Fact]
        public async Task BattleStart_StateUnreadable_NotTarget_IsLoggedOnceThenFled()
        {
            FakeBot bot = BattleBot(ParsedFoe);
            GameState state = StartingBattle(bot, new NoTarget());
            List<(string Call, PersistPokemonData Data)> calls = [];

            await BattleStartAsync(state, calls);

            Assert.Equal(["add"], calls.Select(c => c.Call));
            Assert.Null(state.TargetPokemon);
            Assert.Equal([EventState.Flee], state.State);
            Assert.Equal(1, bot.PartyReads);
        }

        [Fact]
        public async Task BattleStart_StateReadThrows_NotTarget_IsLoggedFirst()
        {
            FakeBot bot = BattleBot(ParsedFoe);
            bot.PartyReadError = null;
            bot.PartyBlocks = [CorruptBlock];
            GameState state = StartingBattle(bot, new NoTarget());
            List<(string Call, PersistPokemonData Data)> calls = [];

            await Assert.ThrowsAsync<InvalidOperationException>(() => BattleStartAsync(state, calls));

            Assert.Equal(["add"], calls.Select(c => c.Call));
            Assert.Equal([EventState.PokemonDataPending], state.State);
        }

        [Fact]
        public async Task BattleStart_FoeNeverParses_ParksWithoutPressingOrAsking()
        {
            FakeBot bot = BattleBot(new ChainBlockResult(ChainBlockStatus.NullPointer, 2, []));
            GameState state = StartingBattle(bot, new ShinyTarget());
            List<(string Call, PersistPokemonData Data)> calls = [];

            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() => BattleStartAsync(state, calls, TimeSpan.FromMilliseconds(50)));

            Assert.Equal("the foe block to parse (NullPointer at hop 2)", ex.WaitingFor);
            Assert.Empty(calls);
            Assert.Empty(bot.Macros);
            Assert.Equal([EventState.PokemonDataPending], state.State);
            Assert.Equal(0, bot.PartyReads);
        }

        private const string TrainerSentence = "A trainer battle started on R30.";
        private static readonly GameSnapshot TrainerChallenge = new(GameScreen.FieldTask, null, 3739, null, 0x0203FF45);

        private sealed class FixedReader(GameSnapshot snapshot) : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(snapshot);
        }

        private static (FakeBot Bot, GameState State, List<string> Presses) AtBattleStart(GameSnapshot snapshot)
        {
            HgssPointerService table = HgssSession.Table;
            const uint anchorTarget = 0x02300000;
            FakeMemoryClient memory = new();
            memory.Place(table.Anchor, BitConverter.GetBytes(anchorTarget));
            memory.Place((uint)(anchorTarget + table.MapIdOffset), BitConverter.GetBytes((ushort)34));
            MapService maps = new(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"));
            List<string> presses = [];
            FakeBot bot = new(Task.CompletedTask, HgssProfile.Create(new PokemonMetadataService(null!), maps, new GraphService()))
            {
                State = new FixedReader(snapshot),
                Overworld = new HgssOverworldReader(memory, table),
                Pressed = presses.Add,
            };
            GameState state = new() { Bot = bot, Profile = bot.Profile };
            state.State.Push(EventState.BattleStart);
            return (bot, state, presses);
        }

        [Fact]
        public async Task TrainerChallenge_ParksTellsOnceAndPressesNothing()
        {
            (FakeBot bot, GameState state, List<string> presses) = AtBattleStart(TrainerChallenge);
            List<string> sent = [];

            bool stopped = await HgssBattleOrchestratorEvent.StopForTrainerAsync(state, new HgssSession(bot),
                s => { sent.Add(s); return Task.CompletedTask; }, NullLogger.Instance, CancellationToken.None);

            Assert.True(stopped);
            Assert.Equal([EventState.Waiting], state.State);
            Assert.True(state.StoppedForTrainer);
            Assert.Equal([TrainerSentence], sent);
            Assert.Empty(presses);
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public async Task TrainerChallenge_SendFails_StaysParked()
        {
            (FakeBot bot, GameState state, _) = AtBattleStart(TrainerChallenge);
            RecordingLogger<HgssBattleOrchestratorEvent> log = new();

            bool stopped = await HgssBattleOrchestratorEvent.StopForTrainerAsync(state, new HgssSession(bot),
                _ => throw new ChannelClosedException(), log, CancellationToken.None);

            Assert.True(stopped);
            Assert.Equal([EventState.Waiting], state.State);
            Assert.True(state.StoppedForTrainer);
            Assert.Single(log.Entries, e => e.Message == $"[Battle] The trainer stop's message was not sent: {TrainerSentence}" && e.Exception is ChannelClosedException);
        }

        [Theory]
        [InlineData(GameScreen.BattleStarting, null)]
        [InlineData(GameScreen.BattleMenu, null)]
        [InlineData(GameScreen.FieldTask, 0x020551B9u)]
        public async Task TrainerChallenge_OtherSnapshot_ReturnsFalse(GameScreen screen, uint? task)
        {
            (FakeBot bot, GameState state, List<string> presses) = AtBattleStart(new GameSnapshot(screen, null, null, null, task));
            List<string> sent = [];

            bool stopped = await HgssBattleOrchestratorEvent.StopForTrainerAsync(state, new HgssSession(bot),
                s => { sent.Add(s); return Task.CompletedTask; }, NullLogger.Instance, CancellationToken.None);

            Assert.False(stopped);
            Assert.Equal([EventState.BattleStart], state.State);
            Assert.False(state.StoppedForTrainer);
            Assert.Empty(sent);
            Assert.Empty(presses);
        }

        [Fact]
        public void WillEvolve_BeautyRequirementUnmet_ReturnsFalse()
        {
            var metadata = new EvolutionMetadata { MinLevel = 30, MinBeauty = 170, EvolveToId = 350 };
            var mon = new PokemonData { Level = 30, Beauty = 0 };

            bool result = LevelUpFlow.WillEvolve(mon, metadata, new PokemonBattleState());

            Assert.False(result);
        }

        [Fact]
        public void WillEvolve_BeautyMetAndLevelReached_ReturnsTrue()
        {
            var metadata = new EvolutionMetadata { MinLevel = 30, MinBeauty = 170, EvolveToId = 350 };
            var mon = new PokemonData { Level = 30, Beauty = 170 };

            bool result = LevelUpFlow.WillEvolve(mon, metadata, new PokemonBattleState());

            Assert.True(result);
        }

        [Fact]
        public void WillEvolve_HappinessMetWithNoMinLevel_ReturnsTrue()
        {
            var metadata = new EvolutionMetadata { MinHappiness = 220, EvolveToId = 169 };
            var mon = new PokemonData { Level = 30, Happiness = 255 };

            bool result = LevelUpFlow.WillEvolve(mon, metadata, new PokemonBattleState());

            Assert.True(result);
        }

        [Fact]
        public void GetLevelUp_NewPartyShorter_ReturnsNullWithoutThrowing()
        {
            var oldState = new PokemonBattleState { PartyPokemon = { new PokemonData { Level = 10 }, new PokemonData { Level = 10 } } };
            var newState = new PokemonBattleState { PartyPokemon = { new PokemonData { Level = 10 } } };

            PokemonData? result = LevelUpFlow.GetLevelUp(oldState, newState);

            Assert.Null(result);
        }

        [Fact]
        public void GetLevelUp_SecondMonLevelled_ReturnsIt()
        {
            var oldState = new PokemonBattleState { PartyPokemon = { new PokemonData { Level = 10 }, new PokemonData { Level = 10 } } };
            var levelled = new PokemonData { Level = 11 };
            var newState = new PokemonBattleState { PartyPokemon = { new PokemonData { Level = 10 }, levelled } };

            PokemonData? result = LevelUpFlow.GetLevelUp(oldState, newState);

            Assert.Same(levelled, result);
        }
    }
}
