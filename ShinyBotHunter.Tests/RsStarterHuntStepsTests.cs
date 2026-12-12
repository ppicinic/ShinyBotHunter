using Microsoft.Extensions.DependencyInjection;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;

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

        private static (RsStarterHuntSteps Steps, FakeBot Bot) Steps(int battleWaitTimeoutMs, Func<GameProfile, FakeBot>? makeBot = null)
        {
            StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS));
            config.BattleWaitTimeoutMs = battleWaitTimeoutMs;
            var profile = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()));
            var bot = makeBot?.Invoke(profile) ?? new FakeBot(Task.CompletedTask, profile);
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

        private static Func<uint, int, byte[]> StartMenuOnSave(GameProfile profile)
        {
            var pointers = (RsPointerService)profile.Addresses(null, 1);
            return (address, length) =>
                address == pointers.StartMenuCursorPos ? [5]
                : address == pointers.StartMenuActionCount ? [7]
                : address == pointers.StartMenuActions ? [0, 1, 2, 3, 4, 5, 6, 0, 0, 0]
                : new byte[length];
        }

        private static byte[] NewerSave()
        {
            byte[] save = Gen3SaveFileTests.CompleteSave();
            foreach (var section in Gen3SaveFile.ReadSections(save, 0x0000))
            {
                BitConverter.GetBytes(4u).CopyTo(save, section.Offset + 0xFFC);
            }
            return save;
        }

        [Fact]
        public async Task SaveAfterShiny_NoNewerBlock_RefusesNamingTheCountersAndNeverResets()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            var (steps, bot) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile) { Memory = StartMenuOnSave(profile), Pressed = pressed.Add });

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, TimeSpan.FromMilliseconds(100), CancellationToken.None));

            Assert.Contains("above counter 3", ex.Message);
            Assert.Contains("block 0xE000 [3,", ex.Message);
            Assert.Contains("still on the emulator", ex.Message);
            Assert.Equal(["T.Start", MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SaveGame")], pressed);
            Assert.False(bot.Disposed);
        }

        [Fact]
        public async Task SaveAfterShiny_NoSaveFile_RefusesSayingTheShinyIsStillParkedAndPressesNothing()
        {
            var pressed = new List<string>();
            var (steps, bot) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile) { Memory = StartMenuOnSave(profile), Pressed = pressed.Add });

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, TimeSpan.FromMilliseconds(100), CancellationToken.None));

            Assert.Contains(file, ex.Message);
            Assert.Contains("still on the paused emulator", ex.Message);
            Assert.Empty(pressed);
            Assert.False(bot.Disposed);
        }

        [Fact]
        public async Task SaveAfterShiny_NewerBlockAfterTheSave_Returns()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            string saveGame = MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SaveGame");
            var events = new List<string>();
            var (steps, _) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile)
            {
                Memory = StartMenuOnSave(profile),
                Pressed = events.Add,
                Flushed = () =>
                {
                    if (events.Contains(saveGame))
                    {
                        File.WriteAllBytes(file, NewerSave());
                    }
                    events.Add("flush");
                    return Task.CompletedTask;
                },
            });

            await steps.SaveAfterShinyAsync(file, TimeSpan.FromSeconds(10), CancellationToken.None);

            Assert.Equal(["flush", "T.Start"], events.Take(2));
        }

        [Fact]
        public async Task RsProfileSaveGame_FlushesFirstAndWaitsForTheNewBlockInTheCopysFile()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"rs-bizhawk-{Guid.NewGuid()}");
            string copyFile = Path.Combine(dir, "GBA", "SaveRAM", "fake.nds.SaveRAM");
            Directory.CreateDirectory(Path.GetDirectoryName(copyFile)!);
            File.WriteAllBytes(copyFile, Gen3SaveFileTests.CompleteSave());
            string saveGame = MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SaveGame");
            var events = new List<string>();
            var profile = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), bizHawkDirectory: dir);
            var bot = new FakeBot(Task.CompletedTask, profile)
            {
                Memory = StartMenuOnSave(profile),
                Pressed = events.Add,
                Flushed = () =>
                {
                    if (events.Contains(saveGame))
                    {
                        File.WriteAllBytes(copyFile, NewerSave());
                    }
                    events.Add("flush");
                    return Task.CompletedTask;
                },
            };
            try
            {
                await profile.SaveGame!(new ServiceCollection().AddSingleton(new RsStartMenuService()).BuildServiceProvider(), bot);
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }

            Assert.Equal(["flush", "T.Start"], events.Take(2));
            Assert.Contains(saveGame, events);
        }

        [Fact]
        public async Task SaveAsync_NoNewerBlock_SaysTheCatchIsUnconfirmedWithTheCountersAndTheEmulatorOpen()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var (_, bot) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile) { Memory = StartMenuOnSave(profile) });
            StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS));

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RsStarterHuntSteps.SaveAsync(bot, new RsStartMenuService(),
                (RsPointerService)bot.Profile.Addresses(null, 1), config, file, TimeSpan.FromMilliseconds(100), RsProfile.CatchUnsaved, CancellationToken.None));

            Assert.Contains("above counter 3", ex.Message);
            Assert.Contains("block 0xE000 [3,", ex.Message);
            Assert.Contains("The Pokémon is caught", ex.Message);
            Assert.Contains("save was not confirmed", ex.Message);
            Assert.Contains("emulator is left open", ex.Message);
            Assert.Contains("save it by hand before closing anything", ex.Message);
        }
    }
}
