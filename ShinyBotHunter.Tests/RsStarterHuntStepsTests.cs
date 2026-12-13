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

        private sealed class Screen(GameScreen screen) : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(new GameSnapshot(screen, null, null, null, null));
        }

        private static readonly Screen Free = new(GameScreen.FieldFree);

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
            var (steps, bot) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile) { Memory = StartMenuOnSave(profile), Pressed = pressed.Add, State = Free });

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
            var (steps, bot) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile) { Memory = StartMenuOnSave(profile), Pressed = pressed.Add, State = Free });

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, TimeSpan.FromMilliseconds(100), CancellationToken.None));

            Assert.Contains($"No save file at {file}, so nothing was pressed.", ex.Message);
            Assert.Contains("still on the emulator", ex.Message);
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
                State = Free,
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
                State = Free,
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
            string? stop;
            try
            {
                stop = await profile.SaveGame!(new ServiceCollection().AddSingleton(new RsStartMenuService()).BuildServiceProvider(), bot);
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }

            Assert.Null(stop);
            Assert.Equal(["flush", "T.Start"], events.Take(2));
            Assert.Contains(saveGame, events);
        }

        private static Task<string?> SaveAsync(FakeBot bot, StarterHuntConfig config, string saveRamFile) => RsStarterHuntSteps.SaveAsync(bot,
            new RsStartMenuService(), (RsPointerService)bot.Profile.Addresses(null, 1), config, saveRamFile,
            TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100), CancellationToken.None);

        [Fact]
        public async Task SaveAsync_NoNewerBlock_ReturnsTheStopWithTheCounters()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            var (_, bot) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile) { Memory = StartMenuOnSave(profile), Pressed = pressed.Add, State = Free });

            string? stop = await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file);

            Assert.Contains("above counter 3", stop);
            Assert.Contains("block 0xE000 [3,", stop);
            Assert.Equal(["T.Start", MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SaveGame")], pressed);
        }

        [Fact]
        public async Task SaveAsync_FieldNotFree_ReturnsTheStopAndPressesNothing()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            var (_, bot) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile)
            {
                Memory = StartMenuOnSave(profile),
                Pressed = pressed.Add,
                State = new Screen(GameScreen.FieldTask),
            });

            string? stop = await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file);

            Assert.Equal($"Waited for a free field to save from; the game state stayed {new GameSnapshot(GameScreen.FieldTask, null, null, null, null)}.", stop);
            Assert.Empty(pressed);
        }

        [Fact]
        public async Task SaveAsync_SaveFileHeldOpen_ReturnsTheStopAndPressesNothing()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            var (_, bot) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile) { Memory = StartMenuOnSave(profile), Pressed = pressed.Add, State = Free });
            string? stop;
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                stop = await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file);
            }

            Assert.StartsWith($"Could not read {file}, so nothing was pressed: ", stop);
            Assert.Empty(pressed);
        }

        [Fact]
        public async Task SaveAsync_NoCompleteSave_ReturnsTheStopAndPressesNothing()
        {
            File.WriteAllBytes(file, new byte[131072]);
            var pressed = new List<string>();
            var (_, bot) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile) { Memory = StartMenuOnSave(profile), Pressed = pressed.Add, State = Free });

            string? stop = await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file);

            Assert.Equal($"No complete save in {file}, so nothing was pressed.", stop);
            Assert.Empty(pressed);
        }

        [Fact]
        public async Task SaveAfterShiny_NoCompleteSave_ThrowsWithItsSuffixAndPressesNothing()
        {
            File.WriteAllBytes(file, new byte[131072]);
            var pressed = new List<string>();
            var (steps, _) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile) { Memory = StartMenuOnSave(profile), Pressed = pressed.Add, State = Free });

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, TimeSpan.FromMilliseconds(100), CancellationToken.None));

            Assert.Equal($"fake.nds: No complete save in {file}, so nothing was pressed. The game is still on the emulator unsaved; save it by hand before closing anything.", ex.Message);
            Assert.Empty(pressed);
        }

        [Fact]
        public async Task SaveAsync_StartMenuNotPopulated_ReturnsTheStop()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            var (_, bot) = Steps(30000, profile => new FakeBot(Task.CompletedTask, profile) { Pressed = pressed.Add, State = Free });
            StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS));
            config.BattleWaitTimeoutMs = 100;

            string? stop = await SaveAsync(bot, config, file);

            Assert.Contains("Start menu reports 0 entries", stop);
            Assert.Equal(["T.Start"], pressed);
        }

        [Fact]
        public async Task RsProfileSaveGame_NoSaveFile_ReturnsTheStopAndPressesNothing()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"rs-bizhawk-{Guid.NewGuid()}");
            var pressed = new List<string>();
            var profile = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), bizHawkDirectory: dir);
            var bot = new FakeBot(Task.CompletedTask, profile) { Pressed = pressed.Add, State = Free };

            string? stop = await profile.SaveGame!(new ServiceCollection().AddSingleton(new RsStartMenuService()).BuildServiceProvider(), bot);

            Assert.Equal($"No save file at {Path.Combine(dir, "GBA", "SaveRAM", "fake.nds.SaveRAM")}, so nothing was pressed.", stop);
            Assert.Empty(pressed);
        }
    }
}
