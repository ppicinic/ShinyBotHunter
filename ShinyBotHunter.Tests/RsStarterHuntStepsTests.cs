using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Tests
{
    // The battle wait over a FakeBot whose battle reads are all zero, so the starter never comes out.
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

        private static (RsStarterHuntSteps Steps, FakeBot Bot) Steps(Func<GameProfile, FakeBot>? makeBot = null)
        {
            StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS));
            var profile = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()));
            var bot = makeBot?.Invoke(profile) ?? new FakeBot(Task.CompletedTask, profile);
            var entry = new StarterHuntEntry("copy", "Treecko", "copy", false, "phase");
            return (new RsStarterHuntSteps(bot, entry, config, new RsStartMenuService(NullLogger<RsStartMenuService>.Instance), NullLogger<RsStarterHuntSteps>.Instance), bot);
        }

        private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);
        private static readonly string Continue = MacroRegistry.Instance.GetMacro(GameFlavor.RS, "ContinueGameWithRandom");
        private static readonly string Treecko = MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SelectStarterTreecko");
        private static readonly string Reset = MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SoftReset");
        private static readonly string[] AdvancedThenCleared = ["RP:" + MacroRegistry.Instance.GetMacro(GameFlavor.RS, "MashB"), "clear"];

        private static ChainBlockResult[] Check(uint callback2, byte fieldLock, short x, short y, byte group, byte number) =>
        [
            new(ChainBlockStatus.Ok, 0, BitConverter.GetBytes(callback2)), new(ChainBlockStatus.Ok, 0, [fieldLock]),
            new(ChainBlockStatus.Ok, 0, [.. BitConverter.GetBytes(x), .. BitConverter.GetBytes(y), group, number]),
        ];

        private static readonly ChainBlockResult[] AtTheBag = Check(0x080543C9, 0, 7, 15, 0, 16);
        private static readonly ChainBlockResult[] InBattle = Check(0x0800F809, 1, 7, 15, 0, 16);
        private static readonly ChainBlockResult[] OnTitle = Check(0, 1, 0, 0, 0, 0);

        // Sapphire, whose check reads follow the last macro sent (numbered from 1); a soft reset lands on the intro.
        private static (RsStarterHuntSteps Steps, FakeBot Bot, List<string> Pressed) Taking(Func<int, ChainBlockResult[]> afterContinue,
            Func<int, ChainBlockResult[]> afterStarter, Func<byte> partyCount)
        {
            var pressed = new List<string>();
            int continues = 0, starters = 0;
            var (steps, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile)
            {
                GameCode = "AXPE",
                Pressed = macro =>
                {
                    pressed.Add(macro);
                    continues += macro == Continue ? 1 : 0;
                    starters += macro == Treecko ? 1 : 0;
                },
                ChainBlocks = blocks => blocks[1].Anchor != 0x030006A4 ? Intro(IntroCallback2, 0, 22)
                    : pressed[^1] == Continue ? afterContinue(continues) : afterStarter(starters),
                Memory = (address, length) => address == 0x03004350 ? [partyCount()] : new byte[length],
            });
            return (steps, bot, pressed);
        }

        private static (RsStarterHuntSteps Steps, FakeBot Bot, List<string> Pressed) Landed() => Taking(_ => AtTheBag, _ => InBattle, () => 1);

        [Fact]
        public async Task TakeStarter_StarterNeverOut_ReturnsFalseAtTheBound()
        {
            var (steps, bot, _) = Landed();

            bool starterOut = await steps.TakeStarterAsync(TreeckoDex, Short, Short, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(starterOut);
            Assert.Equal(AdvancedThenCleared, bot.Macros);
        }

        [Fact]
        public async Task TakeStarter_Cancelled_ThrowsInsteadOfReturning()
        {
            var (steps, bot, _) = Landed();
            using var cts = new CancellationTokenSource(Short);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => steps.TakeStarterAsync(TreeckoDex, TimeSpan.FromSeconds(60), Short, cts.Token));

            Assert.Equal("clear", bot.Macros[^1]);
        }

        [Fact]
        public async Task TakeStarter_ContinueLanded_StarterFollowsWithNoCountRead()
        {
            int countReads = 0;
            var (steps, bot, pressed) = Taking(_ => AtTheBag, _ => InBattle, () => (byte)++countReads);

            await steps.TakeStarterAsync(TreeckoDex, Short, Short, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal([Continue, Treecko], pressed);
            Assert.Equal(AdvancedThenCleared, bot.Macros);
            Assert.Equal(0, countReads);
        }

        [Fact]
        public async Task TakeStarter_ContinueMissed_PartyEmpty_ResetsAndContinuesAgain()
        {
            var (steps, bot, pressed) = Taking(n => n == 1 ? OnTitle : AtTheBag, _ => InBattle, () => 0);

            await steps.TakeStarterAsync(TreeckoDex, Short, Short, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal([Continue, Reset, Continue, Treecko], pressed);
            Assert.Equal(AdvancedThenCleared, bot.Macros);
        }

        [Fact]
        public async Task TakeStarter_ContinueMissedEveryTime_StopsAfterThreeResetsNamingTheLastRead()
        {
            var (steps, _, pressed) = Taking(_ => OnTitle, _ => InBattle, () => 0);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.TakeStarterAsync(TreeckoDex, Short, Short, CancellationToken.None))
                .WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal([Continue, Reset, Continue, Reset, Continue, Reset, Continue], pressed);
            Assert.Contains("after 3 soft resets", ex.Message);
            Assert.Contains("last seen callback2 0x00000000, lock 1, map 0.0 at (0, 0), party count 0", ex.Message);
            Assert.Contains("this ROM's game code is AXPE", ex.Message);
        }

        [Fact]
        public async Task TakeStarter_ContinueMissed_PartyNotEmpty_StopsAndNeverResets()
        {
            var (steps, _, pressed) = Taking(_ => OnTitle, _ => InBattle, () => 1);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.TakeStarterAsync(TreeckoDex, Short, Short, CancellationToken.None));

            Assert.Equal([Continue], pressed);
            Assert.Contains("party count 1. Nothing was reset.", ex.Message);
        }

        [Fact]
        public async Task TakeStarter_ContinueMissed_CountReadThrows_StopsAndNeverResets()
        {
            var (steps, _, pressed) = Taking(_ => OnTitle, _ => InBattle, () => throw new HttpRequestException("down"));

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.TakeStarterAsync(TreeckoDex, Short, Short, CancellationToken.None));

            Assert.Equal([Continue], pressed);
            Assert.Contains("party count unreadable. Nothing was reset.", ex.Message);
        }

        [Fact]
        public async Task TakeStarter_StarterCheckMissed_PartyOne_NothingResetBeforeTheRead()
        {
            var (steps, bot, pressed) = Taking(_ => AtTheBag, _ => AtTheBag, () => 1);

            bool starterOut = await steps.TakeStarterAsync(TreeckoDex, Short, Short, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(starterOut);
            Assert.Equal([Continue, Treecko], pressed);
            Assert.Equal(AdvancedThenCleared, bot.Macros);
        }

        [Fact]
        public async Task TakeStarter_StarterCheckMissed_PartyEmpty_ResetsAndStartsOver()
        {
            var (steps, bot, pressed) = Taking(_ => AtTheBag, n => n == 1 ? AtTheBag : InBattle, () => 0);

            await steps.TakeStarterAsync(TreeckoDex, Short, Short, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal([Continue, Treecko, Reset, Continue, Treecko], pressed);
            Assert.Equal(AdvancedThenCleared, bot.Macros);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task TakeStarter_StarterCheckMissed_CountTwoOrReadThrows_NothingResetTheReadFollows(bool countThrows)
        {
            var (steps, bot, pressed) = Taking(_ => AtTheBag, _ => AtTheBag, () => countThrows ? throw new HttpRequestException("down") : (byte)2);

            await steps.TakeStarterAsync(TreeckoDex, Short, Short, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal([Continue, Treecko], pressed);
            Assert.Equal(AdvancedThenCleared, bot.Macros);
        }

        [Fact]
        public async Task TakeStarter_StarterCheckReadThrows_NothingResetTheReadFollows()
        {
            var (steps, bot, pressed) = Taking(_ => AtTheBag, _ => throw new HttpRequestException("down"), () => 1);

            await steps.TakeStarterAsync(TreeckoDex, Short, Short, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal([Continue, Treecko], pressed);
            Assert.Equal(AdvancedThenCleared, bot.Macros);
            Assert.False(bot.Disposed);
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

            var (matched, _) = await Gen3SaveFile.TryUntilSavedAsync(bot, file, 0, TimeSpan.FromSeconds(10), CancellationToken.None);

            Assert.True(matched);
            Assert.Equal(2, flushes);
        }

        [Fact]
        public async Task TryUntilSaved_NoNewerBlock_ReturnsFalseNamingBothBlocks()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var bot = new FakeBot(Task.CompletedTask);

            var (matched, last) = await Gen3SaveFile.TryUntilSavedAsync(bot, file, 3, TimeSpan.FromMilliseconds(100), CancellationToken.None);

            Assert.False(matched);
            Assert.Contains("block 0x0000 [2,", last);
            Assert.Contains("block 0xE000 [3,", last);
        }

        private const string Start = "H.Start.2";
        private const string Down = "H.Down.2";
        private static readonly RsPointerService Sapphire = RsPointerService.For("AXPE");

        private static Func<IReadOnlyList<ChainBlockRequest>, ChainBlockResult[]> StartMenuAt(Func<bool> open, Func<int> cursor) => blocks =>
        {
            Dictionary<uint, byte> ram = [];
            void Place(uint address, params byte[] bytes)
            {
                for (int i = 0; i < bytes.Length; i++) ram[(uint)(address + i)] = bytes[i];
            }
            Place(Sapphire.Callback1, 1);
            Place(Sapphire.Callback2, BitConverter.GetBytes(Sapphire.OverworldCallback2!.Value));
            Place(Sapphire.StartMenuCursorPos, (byte)cursor(), 7, 0, 1, 2, 3, 4, 5, 6);
            if (open())
            {
                Place(Sapphire.FieldControlsLock, 1);
                Place(Sapphire.Tasks, [.. BitConverter.GetBytes(Sapphire.StartMenuInputTask!.Value), 1, 0, 0, 0, 1, 0]);
            }
            return [.. blocks.Select(b => new ChainBlockResult(ChainBlockStatus.Ok, 0, [.. Enumerable.Range(0, b.Length).Select(i => ram.GetValueOrDefault((uint)(b.Anchor + i)))]))];
        };

        private static Func<IReadOnlyList<ChainBlockRequest>, ChainBlockResult[]> StartMenuOnSave(List<string> pressed)
            => StartMenuAt(() => pressed.Contains(Start), () => 5);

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
            var (steps, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile) { GameCode = "AXPE", ChainBlocks = StartMenuOnSave(pressed), Pressed = pressed.Add, State = Free });

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, TimeSpan.FromMilliseconds(100), CancellationToken.None));

            Assert.Contains("above counter 3", ex.Message);
            Assert.Contains("block 0xE000 [3,", ex.Message);
            Assert.Contains("still on the emulator", ex.Message);
            Assert.Equal([Start, MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SaveGame")], pressed);
            Assert.False(bot.Disposed);
        }

        [Fact]
        public async Task SaveAfterShiny_NoSaveFile_RefusesSayingTheShinyIsStillParkedAndPressesNothing()
        {
            var pressed = new List<string>();
            var (steps, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile) { ChainBlocks = StartMenuOnSave(pressed), Pressed = pressed.Add, State = Free });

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
            var (steps, _) = Steps(profile => new FakeBot(Task.CompletedTask, profile)
            {
                GameCode = "AXPE",
                ChainBlocks = StartMenuOnSave(events),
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

            Assert.Equal(["flush", Start], events.Take(2));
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
                GameCode = "AXPE",
                ChainBlocks = StartMenuOnSave(events),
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
                stop = await profile.SaveGame!(new ServiceCollection().AddSingleton(new RsStartMenuService(NullLogger<RsStartMenuService>.Instance)).BuildServiceProvider(), bot);
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }

            Assert.Null(stop);
            Assert.Equal(["flush", Start], events.Take(2));
            Assert.Contains(saveGame, events);
        }

        private static Task<string?> SaveAsync(FakeBot bot, StarterHuntConfig config, string saveRamFile, TimeSpan? menuWait = null) => RsStarterHuntSteps.SaveAsync(bot,
            new RsStartMenuService(NullLogger<RsStartMenuService>.Instance), Sapphire, config, saveRamFile,
            TimeSpan.FromMilliseconds(100), menuWait ?? TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(100), CancellationToken.None);

        [Fact]
        public async Task SaveAsync_NoNewerBlock_ReturnsTheStopWithTheCounters()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            var (_, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile) { ChainBlocks = StartMenuOnSave(pressed), Pressed = pressed.Add, State = Free });

            string? stop = await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file);

            Assert.Contains("above counter 3", stop);
            Assert.Contains("block 0xE000 [3,", stop);
            Assert.Equal([Start, MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SaveGame")], pressed);
        }

        [Fact]
        public async Task SaveAsync_CursorTwoAboveSave_OneDownPerRow()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            int cursor = 3;
            var (_, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile)
            {
                ChainBlocks = StartMenuAt(() => pressed.Contains(Start), () => cursor),
                Pressed = macro =>
                {
                    pressed.Add(macro);
                    if (macro == Down)
                    {
                        cursor++;
                    }
                },
                State = Free,
            });

            await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file);

            Assert.Equal([Start, Down, Down, MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SaveGame")], pressed);
        }

        [Fact]
        public async Task SaveAsync_DownDropped_SentAgainOnlyForTheDrop()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            int cursor = 4;
            int downs = 0;
            var (_, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile)
            {
                ChainBlocks = StartMenuAt(() => pressed.Contains(Start), () => cursor),
                Pressed = macro =>
                {
                    pressed.Add(macro);
                    if (macro == Down && ++downs > 1)
                    {
                        cursor++;
                    }
                },
                State = Free,
            });

            await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file);

            Assert.Equal([Start, Down, Down, MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SaveGame")], pressed);
        }

        [Fact]
        public async Task SaveAsync_CursorNeverMoves_ReturnsTheStopAfterTheSecondDown()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            var (_, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile) { ChainBlocks = StartMenuAt(() => pressed.Contains(Start), () => 0), Pressed = pressed.Add, State = Free });

            string? stop = await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file, TimeSpan.FromSeconds(2));

            Assert.StartsWith("Waited for start cursor 1 after Down on the start menu 0 -> 1", stop);
            Assert.Equal([Start, Down, Down], pressed);
        }

        [Fact]
        public async Task SaveAsync_FieldNotFree_ReturnsTheStopAndPressesNothing()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            var (_, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile)
            {
                ChainBlocks = StartMenuOnSave(pressed),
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
            var (_, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile) { ChainBlocks = StartMenuOnSave(pressed), Pressed = pressed.Add, State = Free });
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
            var (_, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile) { ChainBlocks = StartMenuOnSave(pressed), Pressed = pressed.Add, State = Free });

            string? stop = await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file);

            Assert.Equal($"No complete save in {file}, so nothing was pressed.", stop);
            Assert.Empty(pressed);
        }

        [Fact]
        public async Task SaveAfterShiny_NoCompleteSave_ThrowsWithItsSuffixAndPressesNothing()
        {
            File.WriteAllBytes(file, new byte[131072]);
            var pressed = new List<string>();
            var (steps, _) = Steps(profile => new FakeBot(Task.CompletedTask, profile) { ChainBlocks = StartMenuOnSave(pressed), Pressed = pressed.Add, State = Free });

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, TimeSpan.FromMilliseconds(100), CancellationToken.None));

            Assert.Equal($"fake.nds: No complete save in {file}, so nothing was pressed. The game is still on the emulator unsaved; save it by hand before closing anything.", ex.Message);
            Assert.Empty(pressed);
        }

        [Fact]
        public async Task SaveAsync_StartDroppedWithTheLastOpensBytesLeft_SentOnceMoreThenSaves()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            var (_, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile) { ChainBlocks = StartMenuAt(() => pressed.Count(p => p == Start) == 2, () => 5), Pressed = pressed.Add, State = Free });

            await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file);

            Assert.Equal([Start, Start, MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SaveGame")], pressed);
        }

        [Fact]
        public async Task SaveAsync_StartNeverTaken_ReturnsTheWaitStopAndNeverSaves()
        {
            File.WriteAllBytes(file, Gen3SaveFileTests.CompleteSave());
            var pressed = new List<string>();
            var (_, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile) { ChainBlocks = StartMenuAt(() => false, () => 5), Pressed = pressed.Add, State = Free });

            string? stop = await SaveAsync(bot, StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.RS)), file, TimeSpan.FromSeconds(2));

            Assert.StartsWith("Waited for the start menu taking keys after START", stop);
            Assert.Equal([Start, Start], pressed);
        }

        [Fact]
        public async Task RsProfileSaveGame_NoSaveFile_ReturnsTheStopAndPressesNothing()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"rs-bizhawk-{Guid.NewGuid()}");
            var pressed = new List<string>();
            var profile = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), bizHawkDirectory: dir);
            var bot = new FakeBot(Task.CompletedTask, profile) { Pressed = pressed.Add, State = Free };

            string? stop = await profile.SaveGame!(new ServiceCollection().AddSingleton(new RsStartMenuService(NullLogger<RsStartMenuService>.Instance)).BuildServiceProvider(), bot);

            Assert.Equal($"No save file at {Path.Combine(dir, "GBA", "SaveRAM", "fake.nds.SaveRAM")}, so nothing was pressed.", stop);
            Assert.Empty(pressed);
        }

        private const uint IntroCallback2 = 0x0813B7B9;
        private const uint CopyrightCallback2 = 0x0813BA65;

        private static ChainBlockResult[] Intro(uint callback2, byte fade, int counter) =>
            [new(ChainBlockStatus.Ok, 0, BitConverter.GetBytes(callback2)), new(ChainBlockStatus.Ok, 0, [fade]), new(ChainBlockStatus.Ok, 0, BitConverter.GetBytes(counter))];

        [Fact]
        public async Task AfterLaunch_GateValueOnTheThirdRead_ReturnsAndPressesNothing()
        {
            int reads = 0;
            var anchors = new List<uint>();
            var pressed = new List<string>();
            var (steps, bot) = Steps(profile => new FakeBot(Task.CompletedTask, profile)
            {
                Pressed = pressed.Add,
                ChainBlocks = blocks =>
                {
                    anchors = blocks.Select(b => b.Anchor).ToList();
                    return ++reads switch
                    {
                        1 => Intro(IntroCallback2, 0, 1),
                        2 => Intro(IntroCallback2, 0x80, 5),
                        _ => Intro(IntroCallback2, 0, 22),
                    };
                },
            });

            await steps.AfterLaunchAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(3, reads);
            Assert.Equal([0x03001774u, 0x0202F38Fu, 0x03005ED0u], anchors);
            Assert.Empty(pressed);
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public async Task AfterLaunch_GateNeverReached_ThrowsNamingTheLastReadAndPressesNothing()
        {
            var pressed = new List<string>();
            var (steps, _) = Steps(profile => new FakeBot(Task.CompletedTask, profile)
            {
                Pressed = pressed.Add,
                ChainBlocks = _ => Intro(CopyrightCallback2, 0x80, 0),
            });

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.AfterLaunchAsync(TimeSpan.FromMilliseconds(100), CancellationToken.None));

            Assert.Contains("callback2 0x0813BA65, fade 1, intro counter 0", ex.Message);
            Assert.EndsWith("Nothing was pressed.", ex.Message);
            Assert.Empty(pressed);
        }

        [Fact]
        public async Task AfterLaunch_Cancelled_ThrowsInsteadOfWaitingOutTheDeadline()
        {
            var (steps, _) = Steps(profile => new FakeBot(Task.CompletedTask, profile) { ChainBlocks = _ => Intro(CopyrightCallback2, 0, 0) });
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => steps.AfterLaunchAsync(cts.Token)).WaitAsync(TimeSpan.FromSeconds(5));
        }

        [Fact]
        public async Task SoftReset_SendsTheResetOnceAndReadsOnlyAfterTheMacroEnds()
        {
            int reads = 0;
            var pressed = new List<string>();
            var macroDone = new TaskCompletionSource();
            var (steps, _) = Steps(profile => new FakeBot(Task.CompletedTask, profile)
            {
                Pressed = pressed.Add,
                MacroDone = () => macroDone.Task,
                ChainBlocks = _ => ++reads switch
                {
                    1 => Intro(0x0800F809, 0, 251),
                    2 => Intro(CopyrightCallback2, 0x80, 251),
                    _ => Intro(IntroCallback2, 0, 22),
                },
            });

            Task reset = steps.SoftResetAsync(CancellationToken.None);
            Assert.False(reset.IsCompleted);
            Assert.Equal(0, reads);
            macroDone.SetResult();
            await reset.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(3, reads);
            Assert.Equal([MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SoftReset")], pressed);
        }

        [Fact]
        public async Task SoftReset_ResetNotTaken_ThrowsNamingTheBattleValueAndSendsNothingElse()
        {
            var pressed = new List<string>();
            var (steps, _) = Steps(profile => new FakeBot(Task.CompletedTask, profile)
            {
                Pressed = pressed.Add,
                ChainBlocks = _ => Intro(0x0800F809, 0, 251),
            });

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SoftResetAsync(TimeSpan.FromMilliseconds(100), CancellationToken.None));

            Assert.Contains("the reset was not taken; last seen callback2 0x0800F809, fade 0, intro counter 251", ex.Message);
            Assert.EndsWith("Nothing else was pressed.", ex.Message);
            Assert.Equal([MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SoftReset")], pressed);
        }
    }
}
