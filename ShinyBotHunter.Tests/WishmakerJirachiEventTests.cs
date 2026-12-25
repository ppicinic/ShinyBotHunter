using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    // The pure parts of the Wishmaker hunt; the cycle itself needs BizHawk and Dolphin and is QA (rs-jirachi-soak).
    public class WishmakerJirachiEventTests : IDisposable
    {
        private const int FooterOffset = 0xFF4;
        private const int LiveBlock = 0xE000; // the live block of Gen3SaveFileTests.CompleteSave

        private readonly string folder = Path.Combine(Path.GetTempPath(), $"wishmaker-{Guid.NewGuid()}");
        private readonly string huntSave;
        private readonly string dolphinExe;
        private readonly string bios;
        private readonly string iso;

        public WishmakerJirachiEventTests()
        {
            Directory.CreateDirectory(folder);
            huntSave = Path.Combine(folder, "Sapphire.SaveRAM");
            dolphinExe = Path.Combine(folder, "Dolphin.exe");
            bios = Path.Combine(folder, "gba_bios.bin");
            iso = Path.Combine(folder, "bonus.iso");
            foreach (string file in new[] { dolphinExe, bios, iso })
            {
                File.WriteAllBytes(file, [0]);
            }
        }

        public void Dispose()
        {
            Directory.Delete(folder, recursive: true);
        }

        private static byte[] Base() => Gen3SaveFileTests.CompleteSave();

        private static void Resign(byte[] save, int id)
        {
            var section = Gen3SaveFile.ReadSections(save, LiveBlock).Single(s => s.Id == id);
            BitConverter.GetBytes(section.ComputedChecksum).CopyTo(save, section.Offset + FooterOffset + 2);
        }

        private string Refusal(byte[]? save)
        {
            if (save is not null)
            {
                File.WriteAllBytes(huntSave, save);
            }
            return Assert.Throws<ArgumentException>(() => WishmakerJirachiEvent.CheckSetup(huntSave, dolphinExe, bios, iso)).Message;
        }

        [Fact]
        public void PathsAreTheHuntSaveAndTheSuffixedPair()
        {
            var paths = WishmakerJirachiEvent.PathsFor(@"X:\ROMs\", @"X:\BizHawk", "Sapphire", ".gba");

            Assert.Equal(@"X:\BizHawk\GBA\SaveRAM\Sapphire.SaveRAM", paths.HuntSave);
            Assert.Equal(@"X:\BizHawk\GBA\SaveRAM\Sapphire-WISHMKR.SaveRAM", paths.ResultSave);
            Assert.Equal(@"X:\ROMs\Sapphire.gba", paths.HuntRom);
            Assert.Equal(@"X:\ROMs\Sapphire-WISHMKR.gba", paths.ResultRom);
        }

        [Fact]
        public void CatchAndEncounterAreRecordedUnderTheHuntsGameFile()
        {
            var jirachi = new PokemonData { Species = 385 };

            var record = WishmakerJirachiEvent.Record(jirachi, "Jirachi", "Pokemon Sapphire");

            Assert.Equal("Pokemon Sapphire", record.GameFileName);
            Assert.Equal("Jirachi", record.Phase);
            Assert.Equal(GameFlavor.RS, record.Game);
            Assert.Same(jirachi, record.PokemonData);
        }

        [Fact]
        public void GoodSetupPasses()
        {
            File.WriteAllBytes(huntSave, Base());

            WishmakerJirachiEvent.CheckSetup(huntSave, dolphinExe, bios, iso);
        }

        [Fact]
        public void MissingSaveIsRefused()
        {
            Assert.Contains("No save", Refusal(null));
        }

        [Fact]
        public void ShortSaveIsRefused()
        {
            Assert.Contains("shorter than", Refusal(Base()[..131071]));
        }

        [Fact]
        public void IncompleteLiveBlockIsRefused()
        {
            byte[] save = Base();
            save[Gen3SaveFile.ReadSections(save, LiveBlock)[5].Offset] ^= 0xFF;

            Assert.Contains("no complete save block", Refusal(save));
        }

        [Fact]
        public void NoPokedexIsRefused()
        {
            byte[] save = Base();
            int section2 = Gen3SaveFile.ReadSections(save, LiveBlock).Single(s => s.Id == 2).Offset;
            save[section2 + 0x3A0] &= unchecked((byte)~0x02);
            Resign(save, 2);

            Assert.Contains("no Pokédex", Refusal(save));
        }

        [Fact]
        public void FullPartyIsRefused()
        {
            byte[] save = Base();
            int section1 = Gen3SaveFile.ReadSections(save, LiveBlock).Single(s => s.Id == 1).Offset;
            save[section1 + 0x234] = 6;
            Resign(save, 1);

            Assert.Contains("full party", Refusal(save));
        }

        [Fact]
        public void MissingDolphinIsRefused()
        {
            File.Delete(dolphinExe);

            Assert.Contains("DolphinBaseDirectory", Refusal(Base()));
        }

        [Fact]
        public void MissingBiosIsRefused()
        {
            File.Delete(bios);

            Assert.Contains("GbaBiosPath", Refusal(Base()));
        }

        [Fact]
        public void MissingIsoIsRefused()
        {
            File.Delete(iso);

            Assert.Contains("ColosseumBonusDiscPath", Refusal(Base()));
        }

        [Fact]
        public void SaveAgainWhenTheFirstBlockDidNotAdvance()
        {
            byte[] before = Base();
            Assert.False(WishmakerJirachiEvent.FirstBlockAdvanced(before, Base()));

            byte[] after = Base();
            foreach (var section in Gen3SaveFile.ReadSections(after, 0x0000))
            {
                BitConverter.GetBytes(section.Counter + 2).CopyTo(after, section.Offset + FooterOffset + 8);
            }
            Assert.True(WishmakerJirachiEvent.FirstBlockAdvanced(before, after));
        }

        private static readonly RsPointerService Sapphire = RsPointerService.For("AXPE");
        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);

        private static GameSnapshot StartMenu(string entries) =>
            new(GameScreen.FieldTask, null, null, 4, Sapphire.StartMenuInputTask, AppState: 0, MenuEntries: entries);

        private sealed class Scripted(Func<GameSnapshot> read) : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(read());
        }

        private static Task<string?> Continue(FakeBot bot, Func<(uint, byte)> read) =>
            WishmakerJirachiEvent.ContinueAsync(bot, "ContinueGame", () => Task.FromResult(read()), Sapphire.OverworldCallback2,
                TimeSpan.FromMilliseconds(200), NullLogger.Instance, CancellationToken.None);

        [Fact]
        public async Task ContinueEndsOnAFreeField()
        {
            var pressed = new List<string>();
            var bot = new FakeBot(Task.CompletedTask) { Pressed = pressed.Add };

            string? stop = await Continue(bot, () => (Sapphire.OverworldCallback2!.Value, 0));

            Assert.Null(stop);
            Assert.Equal(["ContinueGame"], pressed);
        }

        [Fact]
        public async Task ContinueMissStopsNamingTheLastSnapshotAndPressesNothingMore()
        {
            var pressed = new List<string>();
            var bot = new FakeBot(Task.CompletedTask) { Pressed = pressed.Add };

            string? stop = await Continue(bot, () => (0x08054635, 0));

            Assert.Contains("last seen callback2 0x08054635, lock 0", stop);
            Assert.Equal(["ContinueGame"], pressed);
        }

        private static Task Save(FakeBot bot, Func<GameSnapshot> read, (bool, string) saved) =>
            WishmakerJirachiEvent.SaveAsync(bot, new Scripted(read), Sapphire, 5, "SaveGame", () => Task.FromResult(saved), 81, 40000, NullLogger.Instance);

        [Fact]
        public async Task SaveMacroIsNotSentWhenTheStartMenuDoesNotOpenOnSave()
        {
            var pressed = new List<string>();
            var bot = new FakeBot(Task.CompletedTask) { Pressed = pressed.Add };

            await Assert.ThrowsAsync<InvalidOperationException>(() => Save(bot, () => pressed.Count == 0 ? Free : StartMenu("0,1,2,3"), (true, "")));

            Assert.Equal(["H.Start.2"], pressed);
        }

        [Fact]
        public async Task SaveNotOnDiskThrowsWithTheCounters()
        {
            var pressed = new List<string>();
            var bot = new FakeBot(Task.CompletedTask) { Pressed = pressed.Add };

            var ex = await Assert.ThrowsAsync<TimeoutException>(() => Save(bot, () => pressed.Count == 0 ? Free : StartMenu("0,1,2,4,5,6,7"), (false, "block 0x0000 [80]")));

            Assert.Contains("above 81 within 40000 ms; last seen block 0x0000 [80]", ex.Message);
            Assert.Equal(["H.Start.2", "SaveGame"], pressed);
        }

        [Fact]
        public async Task PlayStretchCountsFramesNotTime()
        {
            var frames = new Queue<uint>([100, 140, 400, 401]);

            await WishmakerJirachiEvent.WaitFramesAsync(() => Task.FromResult(frames.Dequeue()), 250, TimeSpan.FromSeconds(5), "the play stretch", CancellationToken.None);

            Assert.Equal([401u], frames);
        }

        [Fact]
        public async Task PlayStretchStopsNamingACounterThatDoesNotMove()
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                WishmakerJirachiEvent.WaitFramesAsync(() => Task.FromResult(100u), 250, TimeSpan.FromMilliseconds(200), "the play stretch", CancellationToken.None));

            Assert.Contains("vblankCounter1) stopped at 100", ex.Message);
        }

        private const uint Predicted = 0x987ED636;
        private static readonly string[] SummaryPath = ["H.Start.2", "H.A.2", "H.Down.2", "H.A.2", "H.A.2"];

        private static GameSnapshot AfterPresses(int presses) => presses switch
        {
            0 => Free,
            1 => StartMenu("0,1,2,4,5,6,7") with { Prompt = 1 },
            2 => new(GameScreen.OtherApp, null, null, null, Sapphire.FieldPartyMenuTask, AppState: 0, PartyMonIndex: 0),
            3 => new(GameScreen.OtherApp, null, null, null, Sapphire.FieldPartyMenuTask, AppState: 0, PartyMonIndex: 1),
            4 => new(GameScreen.OtherApp, null, null, 0, Sapphire.PokemonMenuTask, AppState: 0, MenuEntries: "0,1,2,3"),
            _ => new(GameScreen.FieldTask, null, null, null, null),
        };

        private static PokemonState Party(ushort species, uint pid, ushort tid = 0) =>
            new() { PartySize = 2, PartyPokemon = [new PokemonData { Species = 1 }, new PokemonData { Species = species, PID = pid, TID = tid }, null, null, null, null] };

        private static (uint, byte) OnView => (Sapphire.SummaryMainCallback2, 0);

        private static Task<(PokemonData? Jirachi, string? Park)> ReadResult(FakeBot bot, List<string> pressed, Func<(uint, byte)> summary,
            Func<Task<PokemonState>> party, string? fieldStop = null, Func<uint>? frame = null)
        {
            uint frames = 0;
            return WishmakerJirachiEvent.ReadResultAsync(bot, new Scripted(() => AfterPresses(pressed.Count)), Sapphire, () => Task.FromResult(fieldStop),
                () => Task.FromResult(summary()), () => Task.FromResult(frame?.Invoke() ?? (frames += 100)), party, 0xECDD, Predicted,
                TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300), NullLogger.Instance, CancellationToken.None);
        }

        private static FakeBot PartyOfTwo(List<string> pressed) => new(Task.CompletedTask) { Pressed = pressed.Add, Memory = (_, length) => [2] };

        [Fact]
        public async Task SummaryPathPressesInOrderAndWaitsForTheFade()
        {
            var pressed = new List<string>();
            var reads = new Queue<(uint, byte)>([(Sapphire.PartyMenuMainCallback2!.Value, 0), (Sapphire.SummaryMainCallback2, 0x80), OnView]);

            var (jirachi, park) = await ReadResult(PartyOfTwo(pressed), pressed, () => reads.Count > 0 ? reads.Dequeue() : OnView,
                () => Task.FromResult(Party(385, Predicted)));

            Assert.Null(park);
            Assert.Equal(Predicted, jirachi!.PID);
            Assert.Equal(SummaryPath, pressed);
            Assert.Empty(reads);
        }

        [Fact]
        public async Task SummaryNeverOnViewParksWithNothingPressedAfterTheA()
        {
            var pressed = new List<string>();

            var (jirachi, park) = await ReadResult(PartyOfTwo(pressed), pressed, () => (Sapphire.PartyMenuMainCallback2!.Value, 0),
                () => throw new InvalidOperationException("the party must not be read"));

            Assert.Null(jirachi);
            Assert.Contains("did not come on view", park);
            Assert.Contains("last seen callback2 0x0806AF01, fade 0", park);
            Assert.Equal(SummaryPath, pressed);
        }

        [Fact]
        public async Task FieldStopParksWithNothingPressed()
        {
            var pressed = new List<string>();

            var (jirachi, park) = await ReadResult(PartyOfTwo(pressed), pressed, () => OnView, () => Task.FromResult(Party(385, Predicted)), fieldStop: "no field");

            Assert.Null(jirachi);
            Assert.Equal("no field", park);
            Assert.Empty(pressed);
        }

        [Fact]
        public async Task StartMenuThatNeverOpensParksAfterOneResend()
        {
            var pressed = new List<string>();
            var bot = PartyOfTwo(pressed);

            var (_, park) = await WishmakerJirachiEvent.ReadResultAsync(bot, new Scripted(() => Free), Sapphire, () => Task.FromResult<string?>(null),
                () => Task.FromResult(OnView), () => Task.FromResult(0u), () => Task.FromResult(Party(385, Predicted)), 0xECDD, Predicted,
                TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300), NullLogger.Instance, CancellationToken.None);

            Assert.StartsWith("Waited for the start menu taking keys after START", park);
            Assert.Equal(["H.Start.2", "H.Start.2"], pressed);
        }

        [Fact]
        public async Task HoldThatStopsAndUnreadablePartyPark()
        {
            var pressed = new List<string>();
            var (_, held) = await ReadResult(PartyOfTwo(pressed), pressed, () => OnView, () => Task.FromResult(Party(385, Predicted)), frame: () => 7);
            Assert.Contains("frames into the summary hold", held);
            Assert.Equal(SummaryPath, pressed);

            pressed.Clear();
            var (_, unread) = await ReadResult(PartyOfTwo(pressed), pressed, () => OnView, () => throw new PartyReadUnavailableException("no party"));
            Assert.Equal("no party", unread);
            Assert.Equal(SummaryPath, pressed);
        }

        [Fact]
        public async Task EmuHawkNotAnsweringParksWithNothingPressedAfter()
        {
            var pressed = new List<string>();

            var (jirachi, park) = await ReadResult(PartyOfTwo(pressed), pressed, () => OnView, () => throw new HttpRequestException("connection refused"));

            Assert.Null(jirachi);
            Assert.Equal("fake.nds: EmuHawk did not answer (connection refused). Nothing more was pressed.", park);
            Assert.Equal(SummaryPath, pressed);
        }

        [Fact]
        public async Task WrongSpeciesParksWithNoJirachi()
        {
            var pressed = new List<string>();

            var (jirachi, park) = await ReadResult(PartyOfTwo(pressed), pressed, () => OnView, () => Task.FromResult(Party(25, Predicted)));

            Assert.Null(jirachi);
            Assert.StartsWith("Jirachi not in the RAM party: party size 2, slot 1 is species 25", park);
            Assert.Equal(SummaryPath, pressed);
        }

        [Fact]
        public async Task PidMismatchParksWithTheJirachiAndSaysWhetherItIsShiny()
        {
            var pressed = new List<string>();

            var (shiny, shinyPark) = await ReadResult(PartyOfTwo(pressed), pressed, () => OnView, () => Task.FromResult(Party(385, 0x00010001, tid: 0)));
            var plainPressed = new List<string>();
            var (plain, plainPark) = await ReadResult(PartyOfTwo(plainPressed), plainPressed, () => OnView, () => Task.FromResult(Party(385, 0x12345678, tid: 1)));

            Assert.True(shiny!.IsShiny);
            Assert.EndsWith("It is shiny.", shinyPark);
            Assert.False(plain!.IsShiny);
            Assert.EndsWith("It is not shiny.", plainPark);
            Assert.Equal(SummaryPath, pressed);
        }
    }
}
