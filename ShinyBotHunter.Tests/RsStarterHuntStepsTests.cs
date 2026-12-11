using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tests
{
    // The battle wait over a FakeBot whose reads are all zero, so the starter never comes out.
    [Collection("macro-registry")]
    public class RsStarterHuntStepsTests
    {
        private const ushort TreeckoDex = 252;

        public RsStarterHuntStepsTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private static (RsStarterHuntSteps Steps, FakeBot Bot) Steps(int battleWaitTimeoutMs)
        {
            StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS));
            config.BattleWaitTimeoutMs = battleWaitTimeoutMs;
            var profile = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()));
            var bot = new FakeBot(Task.CompletedTask, profile);
            var entry = new StarterHuntEntry("copy", "Treecko", "copy", false, "phase");
            return (new RsStarterHuntSteps(bot, entry, config, new RsStartMenuService()), bot);
        }

        [Fact]
        public async Task TakeStarter_StarterNeverOut_ReturnsFalseAtTheBound()
        {
            var (steps, bot) = Steps(battleWaitTimeoutMs: 100);

            bool starterOut = await steps.TakeStarterAsync(TreeckoDex, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(starterOut);
            Assert.Equal(["RP:" + MacroRegistry.Instance.GetMacro(GameFlavor.RS, "MashB"), "clear"], bot.Macros);
        }

        [Fact]
        public async Task TakeStarter_Cancelled_ThrowsInsteadOfReturning()
        {
            var (steps, bot) = Steps(battleWaitTimeoutMs: 60000);
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => steps.TakeStarterAsync(TreeckoDex, cts.Token));

            Assert.Equal("clear", bot.Macros[^1]);
        }
    }
}
