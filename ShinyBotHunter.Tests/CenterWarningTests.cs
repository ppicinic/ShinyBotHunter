using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Tests
{
    [Collection("macro-registry")]
    public class CenterWarningTests
    {
        private static readonly (int Map, int X, int Y) Route201 = (342, 143, 844);
        private static readonly (int Map, int X, int Y) Mountainside = (211, 12, 36);
        private static readonly (int Map, int X, int Y) VictoryRoad = (246, 7, 34);

        private static readonly GameProfile Dp;
        private static readonly GameProfile Pt;

        static CenterWarningTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
            Dp = DpptProfile.CreateDp(new PokemonMetadataService(null!));
            Pt = DpptProfile.CreatePt(new PokemonMetadataService(null!));
        }

        private static GameProfile Profile(GameFlavor flavor) => flavor == GameFlavor.DP ? Dp : Pt;

        private sealed class OneScreen(GameSnapshot game) : IGameStateReader
        {
            public int Reads { get; private set; }

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                Reads++;
                return Task.FromResult(game);
            }
        }

        private static GameSnapshot Standing(GameScreen screen, (int Map, int X, int Y)? tile) => new(screen, null, null, null, null, Tile: tile);

        private static string Warning(string place) => $"No way on foot to a Pokémon Center and back from {place}. When a heal is due, the hunt stops and waits for you.";

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public async Task AWayThereAndBack_SaysNothing(GameFlavor flavor)
        {
            Assert.Null(await WildStart.CenterWarningAsync(Profile(flavor), Route201));
        }

        [Theory]
        [InlineData(GameFlavor.DP, "Mt. Coronet South Mountainside (12, 36)")]
        [InlineData(GameFlavor.Pt, "Mt. Coronet Outside South (12, 36)")]
        public async Task NoWayToACenter_NamesThePlace(GameFlavor flavor, string place)
        {
            Assert.Equal(Warning(place), await WildStart.CenterWarningAsync(Profile(flavor), Mountainside));
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public async Task AWayThereButNotBack_Warns(GameFlavor flavor)
        {
            GameProfile profile = Profile(flavor);

            Assert.NotNull(await profile.Pathfinding!.FindClosestPokemonCenter(VictoryRoad.Map, VictoryRoad.X, VictoryRoad.Y, new Capability(), (byte)Direction.None));
            Assert.Equal(Warning("Victory Road B1F (7, 34)"), await WildStart.CenterWarningAsync(profile, VictoryRoad));
        }

        [Fact]
        public async Task WithAnAnchor_TheEmulatorIsNotRead()
        {
            var bot = new FakeBot(Task.CompletedTask, Dp);
            Assert.Throws<NotImplementedException>(() => bot.State);

            Assert.Equal(Warning("Mt. Coronet South Mountainside (12, 36)"), await BotService.CenterWarningAsync(new BotAndOrEvent(bot), Mountainside));
        }

        [Fact]
        public async Task NoAnchor_TheTileThePlayerStandsOn()
        {
            var state = new OneScreen(Standing(GameScreen.FieldFree, Mountainside));
            var sent = new List<string>();
            var bot = new FakeBot(Task.CompletedTask, Dp) { State = state, Pressed = sent.Add };

            Assert.Equal(Warning("Mt. Coronet South Mountainside (12, 36)"), await BotService.CenterWarningAsync(new BotAndOrEvent(bot), null));
            Assert.Equal(1, state.Reads);
            Assert.Empty(sent);
            Assert.Empty(bot.Macros);
        }

        [Theory]
        [InlineData(GameScreen.FieldTask)]
        [InlineData(GameScreen.BattleMenu)]
        [InlineData(GameScreen.Transitioning)]
        public async Task NoAnchor_NotInTheField_SaysNothing(GameScreen screen)
        {
            var bot = new FakeBot(Task.CompletedTask, Dp) { State = new OneScreen(Standing(screen, Mountainside)) };

            Assert.Null(await BotService.CenterWarningAsync(new BotAndOrEvent(bot), null));
        }

        [Fact]
        public async Task OtherGamesAndBusyBots_SayNothing()
        {
            var state = new OneScreen(Standing(GameScreen.FieldFree, Mountainside));
            var rs = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()));

            Assert.Null(await BotService.CenterWarningAsync(new BotAndOrEvent(new FakeBot(Task.CompletedTask) { State = state }), null));
            Assert.Null(await BotService.CenterWarningAsync(new BotAndOrEvent(new FakeBot(Task.CompletedTask, rs) { State = state }), null));
            Assert.Null(await BotService.CenterWarningAsync(new BotAndOrEvent(new FakeBot(Task.CompletedTask, Dp) { State = state }) { EventTask = new TaskCompletionSource().Task }, null));
            Assert.Equal(0, state.Reads);
        }

        [Fact]
        public async Task AMapTheGameDoesNotHave_IsRefused()
        {
            var refused = await Assert.ThrowsAsync<ArgumentException>(() => BotService.CenterWarningAsync(new BotAndOrEvent(new FakeBot(Task.CompletedTask, Dp)), (9999, 1, 1)));

            Assert.Equal("DP has no map 9999.", refused.Message);
        }

        [Theory]
        [InlineData(342, null, null)]
        [InlineData(342, 143, null)]
        [InlineData(null, 143, 844)]
        public async Task PartOfATile_IsRefused(int? map, int? x, int? y)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => new BotController(null!).GetCenterWarning(0, map, x, y));
        }
    }
}
