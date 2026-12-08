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
        public async Task MakeSaveAndSaveAfterShiny_ThrowNamingTheirTasks()
        {
            var steps = Steps(GameFlavor.DP);

            Assert.Contains("#779", (await Assert.ThrowsAsync<NotSupportedException>(() => steps.MakeSaveAsync(CancellationToken.None))).Message);
            Assert.Contains("#781", (await Assert.ThrowsAsync<NotSupportedException>(() => steps.SaveAfterShinyAsync("fake.SaveRAM", CancellationToken.None))).Message);
        }

        // Each press moves to the next stage; in a stage each read takes the next snapshot, the last repeating. The party
        // count read answers the stage's count.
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

        // The SelectStarter macros come with #777; until then the entry's starter takes ContinueGame and the other two
        // SoftReset, so the macro run after the continue shows which starter's was taken.
        private static StarterHuntConfig Config(GameFlavor flavor, string starter)
        {
            StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(flavor));
            config.StarterMacros = config.StarterMacros.Keys.ToDictionary(k => k, k => k == starter ? "ContinueGame" : "SoftReset");
            config.BattleWaitTimeoutMs = 50;
            config.StarterOnFieldSettleMs = 0;
            config.SoftResetSettleMs = 1;
            return config;
        }

        private static string Macro(GameFlavor flavor, string name) => MacroRegistry.Instance.GetMacro(flavor, name);

        // Pressed records each macro, PressedAt the snapshot last served when it was sent, CountReads each party count read.
        private static (DpptStarterHuntSteps Steps, FakeBot Bot, List<string> Pressed, List<GameSnapshot> PressedAt, List<IReadOnlyList<ChainBlockRequest>> CountReads)
            Attempt(GameFlavor flavor, string starter, params (int, GameSnapshot[])[] stages)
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
                    return [new ChainBlockResult(ChainBlockStatus.Ok, 1, [(byte)reader.Count])];
                },
            };
            bot.State = reader;
            var table = flavor == GameFlavor.Pt ? DpptPointerService.Pt : DpptPointerService.Dp;
            var entry = new StarterHuntEntry("copy", starter, "copy", false, "phase", "Spike", "Boy", "Barry");
            return (new DpptStarterHuntSteps(bot, table, entry, Config(flavor, starter)), bot, pressed, pressedAt, countReads);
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
            Assert.Equal([Macro(GameFlavor.Pt, "ContinueGameWithRandom"), Macro(GameFlavor.Pt, "ContinueGame")], pressed);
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
                Stage(0, Title), Stage(0, Title), Stage(0, PtAnchor), Stage(1, Opening, Menu));

            bool seen = await steps.TakeStarterAsync(390, Stale, CancellationToken.None);

            Assert.True(seen);
            string c = Macro(GameFlavor.Pt, "ContinueGameWithRandom");
            Assert.Equal([c, Macro(GameFlavor.Pt, "SoftReset"), c, Macro(GameFlavor.Pt, "ContinueGame")], pressed);
        }

        [Fact]
        public async Task AnchorWaitWithCountZeroOnTheField_SoftResetsAndRetries()
        {
            var (steps, _, pressed, _, _) = Attempt(GameFlavor.Pt, "Chimchar",
                Stage(0, Talking), Stage(0, Title), Stage(0, PtAnchor), Stage(1, Opening, Menu));

            await steps.TakeStarterAsync(390, Stale, CancellationToken.None);

            Assert.Equal(4, pressed.Count);
            Assert.Equal(Macro(GameFlavor.Pt, "SoftReset"), pressed[1]);
        }

        [Fact]
        public async Task ThreeMissedContinuesInARow_Stop()
        {
            var (steps, _, pressed, _, _) = Attempt(GameFlavor.Pt, "Chimchar",
                Stage(0, Title), Stage(0, Title), Stage(0, Title), Stage(0, Title), Stage(0, Title));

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
            Assert.Equal([Macro(GameFlavor.Pt, "ContinueGameWithRandom"), Macro(GameFlavor.Pt, "ContinueGame")], pressed);
        }

        [Fact]
        public async Task Attempt_UsesTheDpAnchorOnDiamond()
        {
            var (steps, _, pressed, pressedAt, _) = Attempt(GameFlavor.DP, "Piplup", Stage(0, DpAnchor), Stage(1, Opening, Menu));

            bool seen = await steps.TakeStarterAsync(393, Stale, CancellationToken.None);

            Assert.True(seen);
            Assert.Equal(DpAnchor, pressedAt[1]);
            Assert.Equal([Macro(GameFlavor.DP, "ContinueGameWithRandom"), Macro(GameFlavor.DP, "ContinueGame")], pressed);
        }
    }
}
