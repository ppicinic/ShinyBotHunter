using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    // Every metadata here leaves IsDay and IsNight null, so the clock read inside WillEvolve
    // does not affect the result.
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
                createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId);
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
