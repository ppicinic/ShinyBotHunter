using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    [Collection("macro-registry")]
    public class DpptBattleReaderTests
    {
        // Read from the running games at the battle menu after a switch: Pearl for Dp, Platinum for Pt.
        private const string DpParty = "BgAAAAIAAAAIRBfeAABDJ1Btkp+NvjJFEMre5jct65nwQgHWpaqD/JSdPS8Brv2GEI9CJ0lIbjhba3kC+tZx9KoJmbItGpbmHMxO+3VUWI/gDQ9KfKg08m+i0lZ/uBUh7mtWgvSgg9cwR3Mp9rDfhxGO98+LGxK0csVPKM+9Q/3zJ2B1B3SIYoP/sjWgb5+s0kwGHcqmMITrJWPe/H4LgD6Iaj1QwpN3OO/nVHw2RDQa1V+p49g7Elq5Y6ywiAdZoRFUrBeJhDZ/VdM3gWqnaajixAQYiZEQXxyuwu4XRn5e6jtNQ4o12e1NRMSye5CSVhb/3RkMHgcAAPDaj4lS2C/awN7PzQolimXeN3LnRkJxFcwbEph4iCIFzH+caA4j5h371hxW1MlY0R/Ju870nhpuL7Lh3ABuJ0DS1WOiM7GfLltn3+Imlo3qAyvXqprNVtt/MsCSdJNCjHSH+I8llbmv713Tr5k7s8ELCP3LuBNn2E5KPxBMif4oUrTR4+qBxdNLGYZCmQVyNd0n32JrcFgcxbqKwuIlivI/YYhwhqZ7Sz55Fy4BAwvFTq/JjppIzvRh4U7DNs/Xe73LPA1KCPSeKDarRzeFUdmsuXCigcUAvfQXJzaL/S4ReSK0Agv8";
        private const string DpBattler0 = "jAEHAAYABwAGAAUAIQAtAAAAAABPO5gIBgYGBgYGBgYUAAAAAAIAMwAAAAAjKAAAAAAAAAJGPQE+ASsBPAE2AUMB//8AAAAAAAD//w0AAAANAAAAOgFMAU0BUAH//wAAAAD//wkAAAAZDB4H";
        private const string DpBattler1 = "SgATABYACAAKAAsAIQBvACwBjQEg0qUGBgYGBgYGBgbIAAAABQQABQAAAAAiKA8UAAAAAAhGMQEvATkBLgE/AS4BLwH//wAAAAD//xgAAAAYAAAAAAAAAAAAAAAAAAAAAAD//zoBAABRBgyy";
        private const string DpWild = "AQAAAFEGDLIAAJcdkELlImj/Z2yozrvP50MBJGa8ni+VCWytvTw8NBzgIUwOjT3s7VCjk2TeFX3CO1YiquWngasd30u6np2NQYyqbWBO8duZ7613ZX+sDIjoRelgps5ikx3yfb33ejvpGTiIGYns+5mrVkEzDKm7YOlpXeEKB3htorFvVPAnuk4Tp2Cx7HuNKp+db8+wU1fEad7HQqXB8ajQZapo9ETNCEti+IFDIzOfrR4CaIiZc6jIQR5Vmh/4IL5flQPp9AVoW0XjOhstpQXIXNHs0SjZ4pt1GO5+iFBO7TRMvQX3I2QURj/o+qlf";
        private const string PtParty = "BgAAAAIAAABBnPonAADBxeExq8c+8g6lj7CdK9u71dpNdU8S4LNyHeG5s4ILRblqWTdu+ATZpTlYaXe0FW5/uAlXVBGIeRbMrdy/SO6EvoCQSzMraAN9qnb0RfhMVAB05lpy0U+FDbNCPst/HUHkU9mb8cTvX8xPZR95RyqswcG/tRt46MRKOf+mUiTTdKEBlrxpNBZtRkTVgIvLxmxzUIEZyB80/v1XJGwAPC/I6t0YY4Y29L6B89gFdjcw+ttMseZms7Fhgda6u4XX/pBVNer6u/sRuwlMLlqQsijypDizyiDOnC7AFoWKj+4Jwb69QqnYpCOwpHEAACedw6L2SP7YtTkoXVFLiTt/JobGecJASiCv+ZsOZIjeSMpCnoDR0sQig73v/0r/7ljU4do2ek9Pyo97xTZ+CAbBkz4dD4oKV4i2kKB0SB92KfYjyeys1JWOoGt6e6ed90gEK+jnQxmvDNnXH+6mwsdusGCtkb1UFLaWwQ5y1rIA6vTcriWUUB7eGwDb7JpR9bzeFXfWKTVaS9uSs7kQtfE66/JuC8fESyeftrtrkOfBErvaCLhqQeY/q2jQpr6DQBTkDgnLawZ5wi+arPp8VObqG8rV9MCMf56CoD9PfCKgOmxRhXoN";
        private const string PtBattler0 = "jAEHAAYABwAFAAYAIQAtAAAAAADlp3AeBgYGBgYGBgYUAAAAAAIAMwAAAAAiJwAAAAAAAAJGPQE+ASsBPAE2AUMB//8AAAAAAAD//w0AAAANAAAAOgFMAU0BUAH//wAAAAD//wkAAAAjsKRx";
        private const string PtBattler1 = "KQAKAAgACQAIAAkAjQAwAAAAAADCDqIQBgYGBgYGBgZLAAAAAwIAJwAAAAAPEwAAAAAAAAVGRAE/ASwBKwE+Af//AAAAAAAAAAD//xMAAAATAAAAAAAAAAAAAAAAAAAAAAD//30AAADNkQCn";
        private const string PtWild = "AQAAAM2RAKcAABOYYaA+53xZsP5jzmNwQ/nOk7KkaYZp+S8LMq76uBXuow7MAaj6G+ZmtCy3Hgik5mHeQw6YDlgHwEVKT5VBBrzBzYun+m90FM8vQpdZd6gWzlQKPeCJKJe47/nSGdSuM2gtO7rGjCJVnoymDEdaU1XDOecIW2MoQ5RneD7M+3nD5bo4GSleBoLOkUBjGcd2cOAO/+R52WOFDxEi7A1i0mBFX4HEyAiufXgr9kz1CoAfw14HuQre2G/5tCfdTJvBR63RCXn7d74LVlv+Ca4FebQ8CuyYWCGBXpYAGf2SAwTyjqSzkMy2";

        private const uint Fs = 0x02100000;
        private const uint Slots = 0x02110000;
        private const uint App = 0x02120000;
        private const uint BattleSystem = 0x02130000;
        private const uint BattleContext = 0x02140000;
        private const uint BattleParty = 0x02150000;
        private const uint Setup = 0x02160000;
        private const uint WildParty = 0x02170000;
        private const uint Scene = 0x02180000;
        private const uint EvolvingPokemon = 0x02190000;
        private const uint Battler0 = BattleContext + 0x2D40;
        private const uint Battler1 = Battler0 + 0xC0;
        private const uint PartySlot0 = BattleParty + 0x08;
        private const int SlotSize = 0xEC;

        private const ushort Starly = 396;

        private static readonly TimeSpan Window = TimeSpan.FromSeconds(5);

        public DpptBattleReaderTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private static DpptPointerService TableOf(string game) => game == "Dp" ? DpptPointerService.Dp : DpptPointerService.Pt;

        private static uint FieldSystemOf(string game) => game == "Dp" ? 0x021C5A08u : 0x021C07DCu;

        private static ushort LeadOf(string game) => (ushort)(game == "Dp" ? 393 : 390);

        private static FakeMemoryClient OpenApp(string game)
        {
            FakeMemoryClient memory = new();
            memory.Place(FieldSystemOf(game), BitConverter.GetBytes(Fs));
            memory.Place(Fs, BitConverter.GetBytes(Slots));
            memory.Place(Slots + 0x04, BitConverter.GetBytes(App));
            return memory;
        }

        private static FakeMemoryClient Battle(string game)
        {
            bool dp = game == "Dp";
            FakeMemoryClient memory = OpenApp(game);
            memory.Place(App + 0x1C, BitConverter.GetBytes(BattleSystem));
            memory.Place(BattleSystem + 0x30, BitConverter.GetBytes(BattleContext));
            memory.Place(BattleSystem + 0x68, BitConverter.GetBytes(BattleParty));
            memory.Place(App + 0x18, BitConverter.GetBytes(Setup));
            memory.Place(Setup + 0x08, BitConverter.GetBytes(WildParty));
            memory.Place(Battler0, Convert.FromBase64String(dp ? DpBattler0 : PtBattler0));
            memory.Place(Battler1, Convert.FromBase64String(dp ? DpBattler1 : PtBattler1));
            memory.Place(BattleParty, Convert.FromBase64String(dp ? DpParty : PtParty));
            memory.Place(WildParty + 0x04, Convert.FromBase64String(dp ? DpWild : PtWild));
            return memory;
        }

        private static FakeBot BotOver(FakeMemoryClient memory, string game, Action? afterRead = null)
        {
            PokemonMetadataService metadata = new(null!);
            foreach (int id in (int[])[41, 74, 390, 393, Starly])
            {
                metadata.Seed(new PokemonMetadata { Id = id, PokemonName = $"Pokemon {id}", PokeApiName = $"pokemon-{id}" });
            }
            return new(Task.CompletedTask, game == "Dp" ? DpptProfile.CreateDp(metadata) : DpptProfile.CreatePt(metadata))
            {
                ChainBlocks = blocks =>
                {
                    ChainBlockResult[] read = memory.ReadChainBlocksAsync(blocks).Result;
                    afterRead?.Invoke();
                    return read;
                },
                State = new DpptStateReader(memory, TableOf(game)),
            };
        }

        private static void AssertOneRequestWithinTheLimits(FakeMemoryClient memory)
        {
            (IReadOnlyList<ChainBlockRequest> blocks, _) = Assert.Single(memory.ChainReads);
            Assert.All(blocks, block =>
            {
                Assert.InRange(block.Hops.Length, 0, 8);
                Assert.InRange(block.Length, 1, 0x1000);
            });
            Assert.Empty(memory.ByteReads);
            Assert.Empty(memory.PointerReads);
            Assert.Null(memory.LastPartyRead);
        }

        [Theory]
        [InlineData("Dp", 74, 24, 35, 40)]
        [InlineData("Pt", 41, 19, 34, 39)]
        public async Task State_AfterASwitch_IsTheBattlerAndTheUnmovedParty(string game, int wild, int wildHp, int tacklePp, int growlPp)
        {
            FakeBot bot = BotOver(Battle(game), game);

            PokemonBattleState state = await DpptBattleReader.ReadStateAsync(bot, TableOf(game), Window, CancellationToken.None);

            Assert.Equal([LeadOf(game), Starly], state.PartyPokemon.Select(p => p.Species));
            Assert.Same(state.PartyPokemon[1], state.ActivePokemon.Pokemon);
            Assert.Equal((Starly, 13, 13), (state.ActivePokemon.Species, state.ActivePokemon.HP, state.ActivePokemon.MaxHP));
            Assert.Equal((wild, wildHp), (state.EnemyPokemon.Species, state.EnemyPokemon.HP));
            Assert.Equal(state.EnemyPokemon.PID, state.EnemyPokemon.Pokemon.PID);
            Assert.Equal([(33, tacklePp), (45, growlPp), (0, 0), (0, 0)], state.Moves.Select(m => (m.Id, m.PP)));
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task State_HpAndPpAreTheBattlers(string game)
        {
            FakeMemoryClient memory = Battle(game);
            memory.Place(Battler0 + 0x4C, [7, 0]);
            memory.Place(Battler0 + 0x2C, [3, 2]);
            FakeBot bot = BotOver(memory, game);

            PokemonBattleState state = await DpptBattleReader.ReadStateAsync(bot, TableOf(game), Window, CancellationToken.None);

            Assert.Equal(7, state.ActivePokemon.HP);
            Assert.Equal([3, 2, 0, 0], state.Moves.Select(m => m.PP));
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task State_IsOneRequestWithinTheEmulatorsLimits(string game)
        {
            FakeMemoryClient memory = Battle(game);

            await DpptBattleReader.ReadStateAsync(BotOver(memory, game), TableOf(game), Window, CancellationToken.None);

            AssertOneRequestWithinTheLimits(memory);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task State_CorruptOnce_IsReadAgain(string game)
        {
            FakeMemoryClient memory = Battle(game);
            uint inSlot1 = PartySlot0 + SlotSize + 0x20;
            byte[] whole = memory.PlacedBytes(inSlot1, 1);
            memory.Place(inSlot1, [(byte)(whole[0] ^ 1)]);
            FakeBot bot = BotOver(memory, game, afterRead: () => memory.Place(inSlot1, whole));

            PokemonBattleState state = await DpptBattleReader.ReadStateAsync(bot, TableOf(game), Window, CancellationToken.None);

            Assert.Equal(2, memory.ChainReads.Count);
            Assert.Equal(Starly, state.PartyPokemon[1].Species);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task State_NeverReadable_ThrowsNamingTheBlock(string game)
        {
            FakeMemoryClient memory = Battle(game);
            memory.Place(App + 0x1C, [0, 0, 0, 0]);
            FakeBot bot = BotOver(memory, game);

            GameStateTimeoutException thrown = await Assert.ThrowsAsync<GameStateTimeoutException>(
                () => DpptBattleReader.ReadStateAsync(bot, TableOf(game), TimeSpan.FromMilliseconds(1), CancellationToken.None));

            Assert.Equal("the battle state (the battlers did not read: NullPointer at hop 3)", thrown.WaitingFor);
        }

        [Theory]
        [InlineData("Dp", 232, 55, 45, 33, 145)]
        [InlineData("Pt", 183, 55, 45, 33, 52)]
        public async Task EvolutionLearner_IsTheScenesPokemon(string game, int move, int move1, int move2, int move3, int move4)
        {
            FakeMemoryClient memory = OpenApp(game);
            memory.Place(App + 0x18, BitConverter.GetBytes(Setup));
            memory.Place(Setup + 0x198, BitConverter.GetBytes(Scene));
            memory.Place(Scene + 0x28, BitConverter.GetBytes(EvolvingPokemon));
            memory.Place(Scene + 0x6C, BitConverter.GetBytes(move));
            memory.Place(EvolvingPokemon, Convert.FromBase64String(game == "Dp" ? DpParty : PtParty)[0x08..(0x08 + SlotSize)]);

            (PokemonData learner, int offered) = await DpptBattleReader.ReadEvolutionLearnerAsync(BotOver(memory, game), TableOf(game), Window, CancellationToken.None);

            Assert.Equal(move, offered);
            Assert.Equal((LeadOf(game), 8), (learner.Species, learner.Level));
            Assert.Equal([move1, move2, move3, move4], learner.Moves.Select(m => m.Id));
            AssertOneRequestWithinTheLimits(memory);
        }
    }
}
