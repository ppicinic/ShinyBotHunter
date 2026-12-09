using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tests
{
    /// <summary>
    /// The save checks against the general blocks of the two spike saves, each put at 0x40000 in a 512KB file
    /// filled with 0xFF, as DpptSaveFileTests does. The attempt over scripted snapshots, with the anchors of
    /// Data/Pt and Data/DP.
    /// </summary>
    [Collection("macro-registry")]
    public class DpptStarterHuntStepsTests : IDisposable
    {
        private static readonly PokemonMetadataService Metadata = new(null!);
        private static readonly TimeSpan Stale = TimeSpan.FromMilliseconds(50);

        private static readonly GameSnapshot PtAnchor = new(GameScreen.FieldFree, null, null, null, null, Tile: (342, 113, 854));
        private static readonly GameSnapshot DpAnchor = new(GameScreen.FieldFree, null, null, null, null, Tile: (334, 81, 845));
        private static readonly GameSnapshot Title = new(GameScreen.Transitioning, null, null, null, null);
        // A field script on the anchor tile; any task function works.
        private static readonly GameSnapshot Talking = new(GameScreen.FieldTask, null, null, null, 0x0221A001, Tile: (342, 113, 854));
        private static readonly GameSnapshot Opening = new(GameScreen.BattleStarting, null, null, null, null, AppState: 8);
        private static readonly GameSnapshot Menu = new(GameScreen.BattleMenu, null, null, null, null);

        private readonly string file = Path.Combine(Path.GetTempPath(), $"dppt-steps-{Guid.NewGuid()}.SaveRAM");

        public DpptStarterHuntStepsTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        public void Dispose() => File.Delete(file);

        private static DpptStarterHuntSteps Steps(GameFlavor flavor, string trainerName = "Spike", string gender = "Boy", string rivalName = "Barry")
        {
            var profile = flavor == GameFlavor.Pt ? DpptProfile.CreatePt(Metadata) : DpptProfile.CreateDp(Metadata);
            var table = flavor == GameFlavor.Pt ? DpptPointerService.Pt : DpptPointerService.Dp;
            var entry = new StarterHuntEntry("copy", "Turtwig", "copy", false, "phase", trainerName, gender, rivalName);
            return new DpptStarterHuntSteps(new FakeBot(Task.CompletedTask, profile), table, entry, new StarterHuntConfig());
        }

        private void WriteSpikeSave(GameFlavor flavor)
        {
            var save = new byte[512 * 1024];
            Array.Fill(save, (byte)0xFF);
            File.ReadAllBytes(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures",
                flavor == GameFlavor.Pt ? "pt-briefcase-general.bin" : "d-lakefront-general.bin")).CopyTo(save, 0x40000);
            File.WriteAllBytes(file, save);
        }

        private void WriteBlankSave()
        {
            var save = new byte[512 * 1024];
            Array.Fill(save, (byte)0xFF);
            File.WriteAllBytes(file, save);
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public void SaveDifference_TheSpikeSaveWithItsOwnNames_IsNull(GameFlavor flavor)
        {
            WriteSpikeSave(flavor);

            Assert.Null(Steps(flavor).SaveDifference(file));
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public void SaveDifference_TheSpikeSaveWithOtherNames_NamesWhatDiffers(GameFlavor flavor)
        {
            WriteSpikeSave(flavor);

            string? difference = Steps(flavor, trainerName: "Lucas", gender: "Girl").SaveDifference(file);

            Assert.Equal("trainer name \"Spike\", the entry has \"Lucas\"; gender boy, the entry has girl", difference);
        }

        [Fact]
        public void SaveDifference_BlankFile_SaysNoSave()
        {
            WriteBlankSave();

            Assert.Equal("the file holds no save", Steps(GameFlavor.DP).SaveDifference(file));
        }

        [Fact]
        public void SaveDifference_TheOtherFlavorsSave_SaysNoSave()
        {
            WriteSpikeSave(GameFlavor.Pt);

            Assert.Equal("the file holds no save", Steps(GameFlavor.DP).SaveDifference(file));
        }

        [Theory]
        [InlineData(GameFlavor.DP, GameFlavor.Pt, 51312)]
        [InlineData(GameFlavor.Pt, GameFlavor.DP, 28266)]
        [InlineData(GameFlavor.DP, GameFlavor.DP, 28266)]
        public void ReadTrainerId_ReadsBothLayouts(GameFlavor copy, GameFlavor save, int trainerId)
        {
            WriteSpikeSave(save);

            Assert.Equal((ushort)trainerId, Steps(copy).ReadTrainerId(file));
        }

        [Fact]
        public void ReadTrainerId_BlankFile_IsNull()
        {
            WriteBlankSave();

            Assert.Null(Steps(GameFlavor.Pt).ReadTrainerId(file));
        }

        [Fact]
        public async Task MakeSave_ThrowsNamingItsTask()
        {
            var steps = Steps(GameFlavor.DP);

            Assert.Contains("#779", (await Assert.ThrowsAsync<NotSupportedException>(() => steps.MakeSaveAsync(CancellationToken.None))).Message);
        }

        // Each press moves to the next stage; in a stage each read takes the next snapshot, the last repeating. The party
        // count read answers the stage's count; a count of -1 is [Anchor] not reading, as after a soft reset.
        private sealed class StagedReader((int Count, GameSnapshot[] Snapshots)[] stages) : IGameStateReader
        {
            private int stage = -1;
            private Queue<GameSnapshot> queue = new();

            public int Count => stages[stage].Count;

            // The snapshot last served.
            public GameSnapshot Last { get; private set; }

            public void Advance() => queue = new(stages[++stage].Snapshots);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                Last = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                return Task.FromResult(Last);
            }
        }

        private static (int, GameSnapshot[]) Stage(int count, params GameSnapshot[] snapshots) => (count, snapshots);

        private static StarterHuntConfig Config(GameFlavor flavor)
        {
            StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(flavor));
            config.BattleWaitTimeoutMs = 50;
            return config;
        }

        private static string Macro(GameFlavor flavor, string name) => MacroRegistry.Instance.GetMacro(flavor, name);

        // Pressed records each macro, PressedAt the snapshot last served when it was sent, CountReads each party count read.
        private static (DpptStarterHuntSteps Steps, FakeBot Bot, List<string> Pressed, List<GameSnapshot> PressedAt, List<IReadOnlyList<ChainBlockRequest>> CountReads)
            Attempt(GameFlavor flavor, string starter, params (int, GameSnapshot[])[] stages) => Attempt(flavor, starter, "Boy", stages);

        private static (DpptStarterHuntSteps Steps, FakeBot Bot, List<string> Pressed, List<GameSnapshot> PressedAt, List<IReadOnlyList<ChainBlockRequest>> CountReads)
            Attempt(GameFlavor flavor, string starter, string gender, params (int, GameSnapshot[])[] stages)
        {
            var reader = new StagedReader(stages);
            var pressed = new List<string>();
            var pressedAt = new List<GameSnapshot>();
            var countReads = new List<IReadOnlyList<ChainBlockRequest>>();
            var profile = flavor == GameFlavor.Pt ? DpptProfile.CreatePt(Metadata) : DpptProfile.CreateDp(Metadata);
            var bot = new FakeBot(Task.CompletedTask, profile)
            {
                Pressed = m =>
                {
                    pressed.Add(m);
                    pressedAt.Add(reader.Last);
                    reader.Advance();
                },
                ChainBlocks = blocks =>
                {
                    countReads.Add(blocks);
                    return [reader.Count < 0
                        ? new ChainBlockResult(ChainBlockStatus.NullPointer, 0, [])
                        : new ChainBlockResult(ChainBlockStatus.Ok, 1, [(byte)reader.Count])];
                },
            };
            bot.State = reader;
            var table = flavor == GameFlavor.Pt ? DpptPointerService.Pt : DpptPointerService.Dp;
            var entry = new StarterHuntEntry("copy", starter, "copy", false, "phase", "Spike", gender, "Barry");
            return (new DpptStarterHuntSteps(bot, table, entry, Config(flavor)), bot, pressed, pressedAt, countReads);
        }

        [Theory]
        [InlineData("Turtwig", 387)]
        [InlineData("Chimchar", 390)]
        [InlineData("Piplup", 393)]
        public async Task Attempt_RunsTheContinueThenTheEntrysMacro_AndNoPressAfterIt(string starter, int species)
        {
            var (steps, bot, pressed, _, _) = Attempt(GameFlavor.Pt, starter, Stage(0, PtAnchor), Stage(1, Opening, Menu));

            bool seen = await steps.TakeStarterAsync((ushort)species, Stale, CancellationToken.None);

            Assert.True(seen);
            Assert.Equal([Macro(GameFlavor.Pt, "ContinueGameWithRandom"), Macro(GameFlavor.Pt, "SelectStarter" + starter)], pressed);
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public async Task Attempt_WaitsForTheAnchorTile_NotAnyFreeToMove()
        {
            GameSnapshot elsewhere = PtAnchor with { Tile = (342, 112, 854) };
            var (steps, _, pressed, pressedAt, _) = Attempt(GameFlavor.Pt, "Chimchar", Stage(0, elsewhere, elsewhere, PtAnchor), Stage(1, Opening, Menu));

            await steps.TakeStarterAsync(390, Stale, CancellationToken.None);

            Assert.Equal(2, pressed.Count);
            Assert.Equal(PtAnchor, pressedAt[1]);
        }

        [Fact]
        public async Task Attempt_NeverReadsTheParty()
        {
            var (steps, bot, _, _, countReads) = Attempt(GameFlavor.Pt, "Chimchar", Stage(0, PtAnchor), Stage(1, Opening, Menu));

            await steps.TakeStarterAsync(390, Stale, CancellationToken.None);

            Assert.Equal(0, bot.PartyReads);
            ChainBlockRequest count = Assert.Single(Assert.Single(countReads));
            Assert.Equal(DpptPointerService.Pt.Anchor, count.Anchor);
            Assert.Equal([DpptPointerService.Pt.PartySize], count.Hops);
            Assert.Equal(1, count.Length);
        }

        [Fact]
        public async Task EmptyPartyAtTheAnchorWait_SoftResetsAndRetries()
        {
            var (steps, _, pressed, _, _) = Attempt(GameFlavor.Pt, "Chimchar",
                Stage(0, Title), Stage(-1, Title), Stage(0, PtAnchor), Stage(1, Opening, Menu));

            bool seen = await steps.TakeStarterAsync(390, Stale, CancellationToken.None);

            Assert.True(seen);
            string c = Macro(GameFlavor.Pt, "ContinueGameWithRandom");
            Assert.Equal([c, Macro(GameFlavor.Pt, "SoftReset"), c, Macro(GameFlavor.Pt, "SelectStarterChimchar")], pressed);
        }

        [Fact]
        public async Task AnchorWaitWithCountZeroOnTheField_SoftResetsAndRetries()
        {
            var (steps, _, pressed, _, _) = Attempt(GameFlavor.Pt, "Chimchar",
                Stage(0, Talking), Stage(-1, Title), Stage(0, PtAnchor), Stage(1, Opening, Menu));

            await steps.TakeStarterAsync(390, Stale, CancellationToken.None);

            Assert.Equal(4, pressed.Count);
            Assert.Equal(Macro(GameFlavor.Pt, "SoftReset"), pressed[1]);
        }

        [Fact]
        public async Task ThreeMissedContinuesInARow_Stop()
        {
            var (steps, _, pressed, _, _) = Attempt(GameFlavor.Pt, "Chimchar",
                Stage(0, Title), Stage(-1, Title), Stage(0, Title), Stage(-1, Title), Stage(0, Title));

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.TakeStarterAsync(390, Stale, CancellationToken.None));

            Assert.Contains("3 times in a row", stop.Message);
            Assert.Contains("Transitioning", stop.Message);
            string c = Macro(GameFlavor.Pt, "ContinueGameWithRandom");
            string r = Macro(GameFlavor.Pt, "SoftReset");
            Assert.Equal([c, r, c, r, c], pressed);
        }

        [Fact]
        public async Task AnchorWaitWithAPokemonInTheParty_StopsWithoutAReset()
        {
            var (steps, _, pressed, _, _) = Attempt(GameFlavor.Pt, "Chimchar", Stage(1, Menu));

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.TakeStarterAsync(390, Stale, CancellationToken.None));

            Assert.Contains("BattleMenu", stop.Message);
            Assert.Contains("Not resetting", stop.Message);
            Assert.Equal([Macro(GameFlavor.Pt, "ContinueGameWithRandom")], pressed);
        }

        [Fact]
        public async Task MacroCheckRunsOut_StopsNamingTheScreen()
        {
            var (steps, _, pressed, _, _) = Attempt(GameFlavor.Pt, "Chimchar", Stage(0, PtAnchor), Stage(1, Talking));

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.TakeStarterAsync(390, Stale, CancellationToken.None));

            Assert.Contains("FieldTask", stop.Message);
            Assert.Contains("with 1 Pokémon in the party. Not resetting.", stop.Message);
            Assert.Equal(2, pressed.Count);
        }

        [Fact]
        public async Task BattleOpenWithoutOnePokemon_Stops()
        {
            var (steps, _, pressed, _, _) = Attempt(GameFlavor.Pt, "Chimchar", Stage(0, PtAnchor), Stage(0, Opening, Menu));

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.TakeStarterAsync(390, Stale, CancellationToken.None));

            Assert.Contains("BattleStarting", stop.Message);
            Assert.Contains("with 0 Pokémon in the party", stop.Message);
            Assert.Equal(2, pressed.Count);
        }

        [Fact]
        public async Task BattleMenuNeverComes_StopsNamingTheScreen()
        {
            var (steps, _, pressed, _, _) = Attempt(GameFlavor.Pt, "Chimchar", Stage(0, PtAnchor), Stage(1, Opening));

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.TakeStarterAsync(390, Stale, CancellationToken.None));

            Assert.Contains("BattleStarting", stop.Message);
            Assert.Contains("has not been read", stop.Message);
            Assert.Contains("Not resetting", stop.Message);
            Assert.Equal([Macro(GameFlavor.Pt, "ContinueGameWithRandom"), Macro(GameFlavor.Pt, "SelectStarterChimchar")], pressed);
        }

        [Fact]
        public async Task Attempt_UsesTheDpAnchorOnDiamond()
        {
            var (steps, _, pressed, pressedAt, _) = Attempt(GameFlavor.DP, "Piplup", Stage(0, DpAnchor), Stage(1, Opening, Menu));

            bool seen = await steps.TakeStarterAsync(393, Stale, CancellationToken.None);

            Assert.True(seen);
            Assert.Equal(DpAnchor, pressedAt[1]);
            Assert.Equal([Macro(GameFlavor.DP, "ContinueGameWithRandom"),
                Macro(GameFlavor.DP, "SceneToStarterPickBoy") + ";" + Macro(GameFlavor.DP, "SelectStarterPiplup")], pressed);
        }

        [Theory]
        [InlineData("Turtwig", 387, "Boy")]
        [InlineData("Turtwig", 387, "Girl")]
        [InlineData("Chimchar", 390, "Boy")]
        [InlineData("Chimchar", 390, "Girl")]
        [InlineData("Piplup", 393, "Boy")]
        [InlineData("Piplup", 393, "Girl")]
        public async Task Attempt_OnDiamond_RunsTheGendersSceneAndTheStartersMacroAsOnePressList(string starter, int species, string gender)
        {
            var (steps, bot, pressed, _, _) = Attempt(GameFlavor.DP, starter, gender, Stage(0, DpAnchor), Stage(1, Opening, Menu));

            await steps.TakeStarterAsync((ushort)species, Stale, CancellationToken.None);

            Assert.Equal([Macro(GameFlavor.DP, "ContinueGameWithRandom"),
                Macro(GameFlavor.DP, "SceneToStarterPick" + gender) + ";" + Macro(GameFlavor.DP, "SelectStarter" + starter)], pressed);
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public async Task Attempt_OnPlatinum_TheGenderPicksNothing()
        {
            var (steps, _, pressed, _, _) = Attempt(GameFlavor.Pt, "Turtwig", "Girl", Stage(0, PtAnchor), Stage(1, Opening, Menu));

            await steps.TakeStarterAsync(387, Stale, CancellationToken.None);

            Assert.Equal([Macro(GameFlavor.Pt, "ContinueGameWithRandom"), Macro(GameFlavor.Pt, "SelectStarterTurtwig")], pressed);
        }

        // The reset alone: each [Anchor] read takes the next status, the last repeating; the snapshot is always `at`.
        private static (DpptStarterHuntSteps Steps, List<string> Pressed) Reset(GameSnapshot at, params ChainBlockStatus[] reads)
        {
            var queue = new Queue<ChainBlockStatus>(reads);
            var pressed = new List<string>();
            var reader = new StagedReader([Stage(0, at)]);
            reader.Advance();
            var bot = new FakeBot(Task.CompletedTask, DpptProfile.CreatePt(Metadata))
            {
                Pressed = pressed.Add,
                ChainBlocks = _ =>
                {
                    ChainBlockStatus status = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                    return [new ChainBlockResult(status, 0, status == ChainBlockStatus.Ok ? [1] : [])];
                },
            };
            bot.State = reader;
            var entry = new StarterHuntEntry("copy", "Turtwig", "copy", false, "phase", "Spike", "Boy", "Barry");
            return (new DpptStarterHuntSteps(bot, DpptPointerService.Pt, entry, Config(GameFlavor.Pt)), pressed);
        }

        private static readonly TimeSpan ResetStale = TimeSpan.FromMilliseconds(600);

        [Fact]
        public async Task SoftReset_AnchorUnreadOnTwoReadsInARow_Returns()
        {
            var (steps, pressed) = Reset(Menu, ChainBlockStatus.Ok, ChainBlockStatus.OutOfRange, ChainBlockStatus.NullPointer);

            await steps.SoftResetAsync(ResetStale, CancellationToken.None);

            Assert.Equal([Macro(GameFlavor.Pt, "SoftReset")], pressed);
        }

        // The title screen restarting by itself leaves [Anchor] unread for 3 frames: one read, not a reset.
        [Fact]
        public async Task SoftReset_OneUnreadRead_IsNotAReset()
        {
            var (steps, pressed) = Reset(Title, ChainBlockStatus.Ok, ChainBlockStatus.NullPointer, ChainBlockStatus.Ok);

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SoftResetAsync(ResetStale, CancellationToken.None));

            Assert.Contains("the reset was not taken", stop.Message);
            Assert.Contains("Transitioning", stop.Message);
            Assert.Equal([Macro(GameFlavor.Pt, "SoftReset")], pressed);
        }

        [Fact]
        public async Task SoftReset_NotTaken_StopsNamingTheScreen()
        {
            var (steps, pressed) = Reset(Menu, ChainBlockStatus.Ok);

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SoftResetAsync(ResetStale, CancellationToken.None));

            Assert.Contains("BattleMenu", stop.Message);
            Assert.Equal([Macro(GameFlavor.Pt, "SoftReset")], pressed);
        }

        // The save after a shiny, on Platinum with the spike's save as the file before. When SaveGame is sent, the file after
        // is written: the same block in the copy at 0 with the same save counter and the block counter one higher, as the
        // game's second save writes it.
        private const string SaveGame = "SaveGame";
        private const int PtBlockSize = 0xCF2C;
        private static readonly TimeSpan DropWindow = TimeSpan.FromMilliseconds(10);

        // SAVE (4) fourth of six with 0 after them, as the emulator showed after the battle on both games (research doc,
        // "The save after a shiny").
        private const string Entries = "1,2,3,4,5,6,0";
        private static readonly GameSnapshot Free = PtAnchor;

        private static GameSnapshot StartMenu(int cursor, int state = 1, string entries = Entries) => new(GameScreen.FieldTask, null, null,
            cursor, DpptPointerService.Pt.StartMenuTask, StartMenuState: state, MenuEntries: entries, Tile: (342, 113, 854));

        // The first stage is read before any press. Pressed records each macro and PressedAt the snapshot last served when it was sent.
        private (DpptStarterHuntSteps Steps, List<string> Pressed, List<GameSnapshot> PressedAt) Save(bool counterRises, params (int, GameSnapshot[])[] stages)
        {
            var reader = new StagedReader(stages);
            reader.Advance();
            var pressed = new List<string>();
            var pressedAt = new List<GameSnapshot>();
            var bot = new FakeBot(Task.CompletedTask, DpptProfile.CreatePt(Metadata))
            {
                Pressed = m =>
                {
                    pressed.Add(m);
                    pressedAt.Add(reader.Last);
                    if (counterRises && m == Macro(GameFlavor.Pt, SaveGame))
                    {
                        byte[] save = File.ReadAllBytes(file);
                        save.AsSpan(0x40000, PtBlockSize).CopyTo(save);
                        BitConverter.GetBytes(BitConverter.ToUInt32(save, PtBlockSize - 16) + 1).CopyTo(save, PtBlockSize - 16);
                        File.WriteAllBytes(file, save);
                    }
                    reader.Advance();
                },
            };
            bot.State = reader;
            StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(GameFlavor.Pt));
            var entry = new StarterHuntEntry("copy", "Turtwig", "copy", false, "phase", "Spike", "Boy", "Barry");
            return (new DpptStarterHuntSteps(bot, DpptPointerService.Pt, entry, config), pressed, pressedAt);
        }

        private (uint Save, uint Block) Counters() => DpptSaveFile.ReadFromFile(file, GameFlavor.Pt)!.Counters;

        [Theory]
        [InlineData(GameScreen.BattleMenu)]
        [InlineData(GameScreen.BattleStarting)]
        [InlineData(GameScreen.FieldTask)]
        [InlineData(GameScreen.OtherApp)]
        [InlineData(GameScreen.Transitioning)]
        public async Task SaveAfterShiny_NotFreeToMove_RefusesWithTheSentence(GameScreen screen)
        {
            WriteSpikeSave(GameFlavor.Pt);
            byte[] before = File.ReadAllBytes(file);
            var (steps, pressed, _) = Save(true, Stage(0, new GameSnapshot(screen, null, null, null, null)));

            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, DropWindow, Stale, CancellationToken.None));

            Assert.Equal("Finish the battle and the scene after it, then press Resume.", refused.Message);
            Assert.Empty(pressed);
            Assert.Equal(before, File.ReadAllBytes(file));
        }

        [Fact]
        public async Task SaveAfterShiny_UnreadableFileBeforeSaving_StopsWithoutPressing()
        {
            WriteBlankSave();
            var (steps, pressed, _) = Save(true, Stage(0, Free));

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, DropWindow, Stale, CancellationToken.None));

            Assert.Contains("could not be read before saving; nothing was pressed", stop.Message);
            Assert.Empty(pressed);
        }

        [Fact]
        public async Task SaveAfterShiny_X_IsConfirmedByTheStartMenuTakingInput()
        {
            WriteSpikeSave(GameFlavor.Pt);
            var (steps, pressed, pressedAt) = Save(true, Stage(0, Free), Stage(0, StartMenu(3, state: 0), StartMenu(3)), Stage(0, Free));

            await steps.SaveAfterShinyAsync(file, DropWindow, Stale, CancellationToken.None);

            Assert.Equal(["H.X.4", Macro(GameFlavor.Pt, SaveGame)], pressed);
            Assert.Equal(StartMenu(3), pressedAt[1]);
        }

        [Fact]
        public async Task SaveAfterShiny_XDropped_IsSentOnceMore()
        {
            WriteSpikeSave(GameFlavor.Pt);
            var (steps, pressed, _) = Save(true, Stage(0, Free), Stage(0, Free), Stage(0, StartMenu(3)), Stage(0, Free));

            await steps.SaveAfterShinyAsync(file, DropWindow, Stale, CancellationToken.None);

            Assert.Equal(["H.X.4", "H.X.4", Macro(GameFlavor.Pt, SaveGame)], pressed);
        }

        [Theory]
        [InlineData(0, "H.Down.4", 3)]
        [InlineData(5, "H.Up.4", 2)]
        [InlineData(3, "", 0)]
        public async Task SaveAfterShiny_WalksTheCursorToSave(int from, string press, int presses)
        {
            WriteSpikeSave(GameFlavor.Pt);
            int step = from > 3 ? -1 : 1;
            var stages = new List<(int, GameSnapshot[])> { Stage(0, Free) };
            for (int i = 0; i <= presses; i++)
            {
                stages.Add(Stage(0, StartMenu(from + i * step)));
            }
            stages.Add(Stage(0, Free));
            var (steps, pressed, pressedAt) = Save(true, [.. stages]);

            await steps.SaveAfterShinyAsync(file, DropWindow, Stale, CancellationToken.None);

            Assert.Equal(["H.X.4", .. Enumerable.Repeat(press, presses), Macro(GameFlavor.Pt, SaveGame)], pressed);
            for (int i = 0; i <= presses; i++)
            {
                Assert.Equal(StartMenu(from + i * step), pressedAt[i + 1]);
            }
        }

        [Fact]
        public async Task SaveAfterShiny_CursorPressNotConfirmed_StopsStillParked()
        {
            WriteSpikeSave(GameFlavor.Pt);
            var (steps, pressed, _) = Save(true, Stage(0, Free), Stage(0, StartMenu(0)), Stage(0, StartMenu(2)));

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, DropWindow, Stale, CancellationToken.None));

            Assert.Contains("start cursor 1", stop.Message);
            Assert.Contains("FieldTask", stop.Message);
            Assert.Contains("The shiny is still parked; nothing was saved.", stop.Message);
            Assert.Equal(["H.X.4", "H.Down.4"], pressed);
        }

        [Fact]
        public async Task SaveAfterShiny_NoSaveEntry_StopsNamingTheEntries()
        {
            WriteSpikeSave(GameFlavor.Pt);
            var (steps, pressed, _) = Save(true, Stage(0, Free), Stage(0, StartMenu(0, entries: "1,2,3,5,6,0,0")));

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, DropWindow, Stale, CancellationToken.None));

            Assert.Contains("[1,2,3,5,6,0,0]", stop.Message);
            Assert.Equal(["H.X.4"], pressed);
        }

        [Fact]
        public async Task SaveAfterShiny_CounterRose_Returns()
        {
            WriteSpikeSave(GameFlavor.Pt);
            var before = Counters();
            var (steps, pressed, _) = Save(true, Stage(0, Free), Stage(0, StartMenu(1)), Stage(0, StartMenu(2)), Stage(0, StartMenu(3)), Stage(0, Free));

            await steps.SaveAfterShinyAsync(file, DropWindow, Stale, CancellationToken.None);

            Assert.Equal(["H.X.4", "H.Down.4", "H.Down.4", Macro(GameFlavor.Pt, SaveGame)], pressed);
            Assert.Equal((before.Save, before.Block + 1), Counters());
        }

        [Fact]
        public async Task SaveAfterShiny_CounterDidNotRise_Stops()
        {
            WriteSpikeSave(GameFlavor.Pt);
            var before = Counters();
            var (steps, _, _) = Save(false, Stage(0, Free), Stage(0, StartMenu(3)), Stage(0, Free));

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, DropWindow, Stale, CancellationToken.None));

            Assert.Contains($"the save counters did not rise (before {before}, after {before})", stop.Message);
            Assert.Contains("still on the emulator", stop.Message);
        }

        [Fact]
        public async Task SaveAfterShiny_NoFreeToMoveAfterSaveGame_Stops()
        {
            WriteSpikeSave(GameFlavor.Pt);
            var (steps, pressed, _) = Save(true, Stage(0, Free), Stage(0, StartMenu(3)), Stage(0, StartMenu(3)));

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => steps.SaveAfterShinyAsync(file, DropWindow, Stale, CancellationToken.None));

            Assert.Contains($"{SaveGame} ran but the game stayed", stop.Message);
            Assert.Contains("FieldTask", stop.Message);
            Assert.Equal(2, pressed.Count);
        }
    }
}
