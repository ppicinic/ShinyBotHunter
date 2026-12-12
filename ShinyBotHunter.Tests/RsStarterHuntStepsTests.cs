using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tests
{
    // The battle wait over a FakeBot whose reads are all zero, so the starter never comes out.
    [Collection("macro-registry")]
    public class RsStarterHuntStepsTests : IDisposable
    {
        private const ushort TreeckoDex = 252;

        private readonly string file = Path.Combine(Path.GetTempPath(), $"rs-steps-{Guid.NewGuid()}.SaveRAM");

        public RsStarterHuntStepsTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        public void Dispose() => File.Delete(file);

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

        [Fact]
        public async Task TryUntilSaved_FreshGame_MatchesTheFirstCompleteBlockAboveZero()
        {
            byte[] save = Gen3SaveFileTests.CompleteSave();
            Array.Fill(save, (byte)0xFF, 0, 0xE000);
            int flushes = 0;
            var bot = new FakeBot(Task.CompletedTask)
            {
                Flushed = () =>
                {
                    if (++flushes == 2)
                    {
                        File.WriteAllBytes(file, save);
                    }
                    return Task.CompletedTask;
                },
            };

            var (matched, _) = await RsStarterHuntSteps.TryUntilSavedAsync(bot, file, 0, TimeSpan.FromSeconds(10), CancellationToken.None);

            Assert.True(matched);
            Assert.Equal(2, flushes);
        }

        [Fact]
        public async Task TryUntilSaved_NoNewerBlock_ReturnsFalseNamingBothBlocks()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var bot = new FakeBot(Task.CompletedTask);

            var (matched, last) = await RsStarterHuntSteps.TryUntilSavedAsync(bot, file, 3, TimeSpan.FromMilliseconds(100), CancellationToken.None);

            Assert.False(matched);
            Assert.Contains("block 0x0000 [2,", last);
            Assert.Contains("block 0xE000 [3,", last);
        }
    }
}
