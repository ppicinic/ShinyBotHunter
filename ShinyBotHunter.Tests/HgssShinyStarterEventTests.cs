using Microsoft.Extensions.Logging;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    // The starter screen, cursor and take over a fake memory; values from press-readings.md, "The HGSS starter hunt".
    public class HgssShinyStarterEventTests
    {
        private static readonly HgssPointerService Table = new();
        private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);
        private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

        private const uint OverlayManager = 0x02300000;
        private const uint IntroData = 0x02310000;
        private const uint FieldSystem = 0x02320000;
        private const uint Sub0 = 0x02330000;
        private const uint App = 0x02340000;
        private const uint AppData = 0x02350000;
        private const uint SaveData = 0x02360000;
        private const uint TaskList = 0x02370000;
        private const uint SaveAppTask = 0x02380000;
        private const uint SaveAppData = 0x02390000;

        private const uint Plain = 0x12345678;
        private const uint Shiny = 0x12341234;
        private static readonly ushort[] Species = [152, 155, 158];

        private const string Touch = "S.125.75.3";
        private const string A = "W.5;H.A.6";
        private const string B = "W.5;H.B.6";

        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);

        private static GameSnapshot Menu(int state) => new(GameScreen.FieldTask, null, null, null, Table.StartMenuTask, StartMenuState: state);

        public HgssShinyStarterEventTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private sealed class PidSpeciesParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => BitConverter.ToUInt16(raw, 4) == 0 ? null
                : new PokemonData { PID = BitConverter.ToUInt32(raw, 0), Species = BitConverter.ToUInt16(raw, 4), Name = $"species {BitConverter.ToUInt16(raw, 4)}" };
        }

        private enum Opening { Input, Drawing, Never }

        private sealed class Game : IGameStateReader
        {
            private readonly Queue<uint[]> cycles;
            private Queue<byte>? gate;
            private bool gateReady;
            private uint[] shown = [];
            private uint cursor;
            private uint appState;

            public Game(params uint[][] cycles)
            {
                this.cycles = new(cycles);
                Memory.Place(Table.MainOverlayManager, BitConverter.GetBytes(OverlayManager));
                Memory.Place((uint)(OverlayManager + Table.OverlayExecOffset), BitConverter.GetBytes(Table.IntroMovieMain));
                Memory.Place((uint)(OverlayManager + Table.AppDataOffset), BitConverter.GetBytes(IntroData));
                Memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
                Memory.Place((uint)(FieldSystem + Table.AppSlotsOffset), BitConverter.GetBytes(Sub0));
                Memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)61));
                Memory.Place(Table.TrainerX, BitConverter.GetBytes(8u << 16));
                Memory.Place(Table.TrainerY, BitConverter.GetBytes(5u << 16));
                Memory.Place((uint)(App + Table.AppDataOffset), BitConverter.GetBytes(AppData));
                Memory.Place(Table.SaveAppTaskRoot, BitConverter.GetBytes(TaskList));
                Memory.Place((uint)(SaveAppTask + Table.SaveAppDataOffset), BitConverter.GetBytes(SaveAppData));
                Memory.Place((uint)(SaveData + Table.SaveCounterOffset), BitConverter.GetBytes(1u));
                Memory.Place((uint)(SaveData + Table.LastGoodSectorOffset), BitConverter.GetBytes((ushort)1));
                Bot = new FakeBot(Task.CompletedTask)
                {
                    State = this,
                    Overworld = new HgssOverworldReader(Memory, Table),
                    ChainBlocks = Read,
                    Pressed = Press,
                    Flushed = () =>
                    {
                        Presses.Add("flush");
                        return Task.CompletedTask;
                    },
                };
            }

            public FakeMemoryClient Memory { get; } = new();
            public FakeBot Bot { get; }
            public RecordingLogger<HgssShinyStarterEvent> Logger { get; } = new();
            public List<string> Presses { get; } = new();
            public GameSnapshot Snapshot { get; private set; } = Free;

            public byte[] GateAtLaunch { get; init; } = [1];
            public byte[] GateAfterReset { get; init; } = [0, 1];
            public Queue<Opening> Openings { get; init; } = new();
            public uint CursorAtInput { get; init; } = 2;
            public Func<string, uint, uint> Turn { get; init; } = (press, at) => press == "T.Left" ? (at + 1) % 3 : (at + 2) % 3;
            public bool Takes { get; init; } = true;
            public uint? TakenPid { get; init; }
            public bool SaveReadable { get; init; } = true;
            public Action<string> OnPress { get; init; } = _ => { };

            public HgssShinyStarterEvent Event() => new(new PidSpeciesParser(), new PokemonPersistenceService(null!, null!, null!), Bot, GameFlavor.HGSS, Logger);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(Snapshot);

            public int Spids => Logger.Entries.Count(e => e.Message.StartsWith("SPID: "));

            private ChainBlockResult[] Read(IReadOnlyList<ChainBlockRequest> blocks)
            {
                if (blocks[0].Anchor == Table.MainOverlayManager)
                {
                    gate ??= new(GateAtLaunch);
                    byte skip = gate.Count > 1 ? gate.Dequeue() : gate.Peek();
                    Memory.Place((uint)(IntroData + Table.IntroSkipAllowedOffset), [skip]);
                    gateReady |= skip == 1;
                }
                return Memory.ReadChainBlocksAsync(blocks).Result;
            }

            private void Press(string macro)
            {
                string name = macro == Macro("SelectStarterFull") ? "SelectStarterFull" : macro == Macro("SoftReset") ? "SoftReset"
                    : macro == Macro("TakeStarter") ? "TakeStarter" : macro;
                Presses.Add(name == "SelectStarterFull" && !gateReady ? "SelectStarterFull before the gate" : name);
                switch (name)
                {
                    case "SelectStarterFull":
                        Open(Openings.Count > 0 ? Openings.Dequeue() : Opening.Input);
                        break;
                    case "SoftReset":
                        gateReady = false;
                        gate = new(GateAfterReset);
                        Place(Sub0 + (uint)Table.SubAppOffset, 0);
                        break;
                    case "T.Left" or "T.Right":
                        cursor = Turn(name, cursor);
                        Place(AppData + (uint)Table.StarterCursorOffset, cursor);
                        break;
                    case "TakeStarter" when Takes:
                        Place(Sub0 + (uint)Table.SubAppOffset, 0);
                        Memory.Place((uint)(FieldSystem + Table.PartySize), [1]);
                        Memory.Place((uint)(FieldSystem + Table.PartySlots), Block(TakenPid ?? shown[cursor], Species[cursor]));
                        break;
                    case Touch:
                        Snapshot = Menu(7);
                        Place(TaskList + (uint)Table.SaveAppTaskOffset, SaveAppTask);
                        Place(SaveAppTask + (uint)Table.SaveAppTaskFunctionOffset, Table.SaveAppTaskFunction);
                        Place(SaveAppData + (uint)Table.SaveAppStateOffset, appState = Table.SaveAppAskSave);
                        break;
                    case A when appState == Table.SaveAppAskSave:
                        Place(SaveAppData + (uint)Table.SaveAppStateOffset, appState = Table.SaveAppAskOverwrite);
                        break;
                    case A:
                        Snapshot = Menu(3);
                        Place(SaveData + (uint)Table.SaveCounterOffset, 2);
                        Memory.Place(SaveData + (uint)Table.LastGoodSectorOffset, BitConverter.GetBytes((ushort)0));
                        break;
                    case B:
                        Snapshot = Free;
                        break;
                }
                OnPress(name);
            }

            private void Open(Opening opening)
            {
                if (opening == Opening.Never)
                {
                    return;
                }
                if (SaveReadable)
                {
                    Place(FieldSystem + (uint)Table.SaveDataOffset, SaveData);
                }
                shown = cycles.Dequeue();
                cursor = opening == Opening.Input ? CursorAtInput : 0;
                Place(Sub0 + (uint)Table.SubAppOffset, App);
                Place(App + (uint)Table.OverlayExecOffset, Table.ChooseStarterMain);
                Place(App + (uint)Table.OverlayProcStateOffset, opening == Opening.Input ? Table.ChooseStarterInput : 0);
                Place(AppData + (uint)Table.StarterCursorOffset, cursor);
                for (int i = 0; i < 3; i++)
                {
                    Memory.Place((uint)(FieldSystem + Table.StarterPreviewOffset + i * Table.PartyPokemonSize), Block(shown[i], Species[i]));
                }
            }

            private void Place(uint address, uint value) => Memory.Place(address, BitConverter.GetBytes(value));
        }

        private static string Macro(string name) => MacroRegistry.Instance.GetMacro(GameFlavor.HGSS, name);

        private static byte[] Block(uint pid, ushort species) => [.. BitConverter.GetBytes(pid), .. BitConverter.GetBytes(species)];

        private static uint[] ShinyAt(int ball) => [.. Enumerable.Range(0, 3).Select(i => i == ball ? Shiny : Plain + (uint)i)];

        private static readonly uint[] NoShiny = [Plain, Plain + 1, Plain + 2];

        [Fact]
        public async Task NoShiny_RecordsThenSoftResetsThroughTheIntroWait()
        {
            using CancellationTokenSource cts = new();
            int resets = 0;
            Game game = new(NoShiny, [Plain + 3, Plain + 4, Plain + 5]) { OnPress = p => { if (p == "SoftReset" && ++resets == 2) cts.Cancel(); } };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => game.Event().RunAsync(Long, Long, Long, cts.Token));

            Assert.Equal(["SelectStarterFull", "SoftReset", "SelectStarterFull", "SoftReset"], game.Presses);
            Assert.Equal(6, game.Spids);
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task LaunchIntroNeverReady_ThrowsAndCloses_NothingPressed()
        {
            Game game = new(NoShiny) { GateAtLaunch = [0] };

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => game.Event().RunAsync(Short, Long, Long, CancellationToken.None));

            Assert.Contains("the intro did not start taking keys", ex.Message);
            Assert.Empty(game.Presses);
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task StarterScreenNotConfirmed_StopNamesLastSeen_NoResetAndLeftOpen()
        {
            Game game = new(ShinyAt(1)) { Openings = new([Opening.Drawing]) };

            var ex = await Assert.ThrowsAsync<StarterLeftOpenException>(() => game.Event().RunAsync(Long, Short, Long, CancellationToken.None));

            Assert.Contains($"exec 0x{Table.ChooseStarterMain:X8}, proc_state 0, cursor 0", ex.Message);
            Assert.Contains("The emulator is left open", ex.Message);
            Assert.Equal(["SelectStarterFull"], game.Presses);
            Assert.Equal(0, game.Spids);
            Assert.False(game.Bot.Disposed);
        }

        [Fact]
        public async Task ScreenNeverOpened_SoftResetsAndCarriesOn()
        {
            using CancellationTokenSource cts = new();
            int resets = 0;
            Game game = new(NoShiny) { Openings = new([Opening.Never]), OnPress = p => { if (p == "SoftReset" && ++resets == 2) cts.Cancel(); } };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => game.Event().RunAsync(Long, Short, Long, cts.Token));

            Assert.Equal(["SelectStarterFull", "SoftReset", "SelectStarterFull", "SoftReset"], game.Presses);
            Assert.Equal(3, game.Spids);
            Assert.Contains(game.Logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("never opened the starter screen"));
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task ResetIntroMissed_ThrowsAndCloses()
        {
            Game game = new(NoShiny) { GateAfterReset = [0] };

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => game.Event().RunAsync(Short, Long, Long, CancellationToken.None));

            Assert.Contains("the intro did not start taking keys", ex.Message);
            Assert.Equal(["SelectStarterFull", "SoftReset"], game.Presses);
            Assert.Equal(3, game.Spids);
            Assert.True(game.Bot.Disposed);
        }

        [Theory]
        [InlineData(0, "T.Left")]
        [InlineData(1, "T.Right")]
        [InlineData(2, null)]
        public async Task Shiny_MovesToItsBallTakesAndSaves(int ball, string? press)
        {
            Game game = new(ShinyAt(ball));

            StarterFind? found = await game.Event().RunAsync(Long, Long, Long, CancellationToken.None);

            Assert.Null(found!.Stop);
            Assert.Equal(Shiny, found.Shiny.PokemonData.PID);
            Assert.Equal(Species[ball], found.Shiny.PokemonData.Species);
            List<string> expected = press is null ? ["SelectStarterFull"] : ["SelectStarterFull", press];
            Assert.Equal([.. expected, "TakeStarter", Touch, A, A, B, "flush"], game.Presses);
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task CursorPressDropped_SentOnceMore_ThenStopsLeftOpen()
        {
            Game game = new(ShinyAt(0)) { Turn = (_, at) => at };

            StarterFind? found = await game.Event().RunAsync(Long, Long, Short, CancellationToken.None);

            Assert.Contains("the starter cursor read 2 after 2 T.Left, not 0", found!.Stop);
            Assert.Equal(["SelectStarterFull", "T.Left", "T.Left"], game.Presses);
            Assert.False(game.Bot.Disposed);
        }

        [Fact]
        public async Task CursorMovedToAnotherBall_NoResend_StopsLeftOpen()
        {
            Game game = new(ShinyAt(0)) { Turn = (_, _) => 1 };

            StarterFind? found = await game.Event().RunAsync(Long, Long, Short, CancellationToken.None);

            Assert.Contains("the starter cursor read 1 after 1 T.Left, not 0", found!.Stop);
            Assert.Equal(["SelectStarterFull", "T.Left"], game.Presses);
            Assert.False(game.Bot.Disposed);
        }

        [Fact]
        public async Task ShinyTotodile_CursorOffItsBall_NoTakeLeftOpen()
        {
            Game game = new(ShinyAt(2)) { CursorAtInput = 0 };

            var ex = await Assert.ThrowsAsync<StarterLeftOpenException>(() => game.Event().RunAsync(Long, Short, Long, CancellationToken.None));

            Assert.Contains("cursor 0", ex.Message);
            Assert.Equal((ushort)158, ex.Shiny?.Species);
            Assert.Equal(["SelectStarterFull"], game.Presses);
            Assert.False(game.Bot.Disposed);
        }

        [Fact]
        public async Task TakeNotConfirmed_NoSavePresses_LeftOpen()
        {
            Game game = new(ShinyAt(2)) { Takes = false };

            StarterFind? found = await game.Event().RunAsync(Long, Short, Long, CancellationToken.None);

            Assert.Contains("party 0, slot 1 PID unreadable", found!.Stop);
            Assert.Equal(["SelectStarterFull", "TakeStarter"], game.Presses);
            Assert.False(game.Bot.Disposed);
        }

        [Fact]
        public async Task TakeWrongPokemon_StopsBeforeSave_LeftOpen()
        {
            Game game = new(ShinyAt(2)) { TakenPid = Plain };

            StarterFind? found = await game.Event().RunAsync(Long, Short, Long, CancellationToken.None);

            Assert.Contains($"party 1, slot 1 PID {Plain:X8}", found!.Stop);
            Assert.Equal(["SelectStarterFull", "TakeStarter"], game.Presses);
            Assert.False(game.Bot.Disposed);
        }

        [Fact]
        public async Task SaveStops_NoFlush_LeftOpen()
        {
            Game game = new(ShinyAt(2)) { SaveReadable = false };

            StarterFind? found = await game.Event().RunAsync(Long, Short, Long, CancellationToken.None);

            Assert.StartsWith("Waited for a free field to save from;", found!.Stop);
            Assert.Equal(["SelectStarterFull", "TakeStarter"], game.Presses);
            Assert.False(game.Bot.Disposed);
        }

        [Fact]
        public async Task TransportFailureAfterShinyRead_ParksLeftOpen()
        {
            Game game = new(ShinyAt(2)) { OnPress = p => { if (p == "TakeStarter") throw new HttpRequestException("connection refused"); } };

            StarterFind? found = await game.Event().RunAsync(Long, Short, Long, CancellationToken.None);

            Assert.Equal("The emulator did not answer after the shiny was read (HttpRequestException: connection refused).", found!.Stop);
            Assert.Equal(Shiny, found.Shiny.PokemonData.PID);
            Assert.Equal(["SelectStarterFull", "TakeStarter"], game.Presses);
            Assert.False(game.Bot.Disposed);
        }

        [Fact]
        public async Task SaveAgain_AfterTakeByHand_SavesFlushesCloses()
        {
            Game game = new(ShinyAt(2)) { Takes = false };
            StarterFind? found = await game.Event().RunAsync(Long, Short, Long, CancellationToken.None);
            TakeByHand(game);

            string? stop = await found!.SaveAgain();

            Assert.Null(stop);
            Assert.Equal(["SelectStarterFull", "TakeStarter", Touch, A, A, B, "flush"], game.Presses);
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task SaveAgain_NotTaken_StopsNoPress_ThenSavesNextTime()
        {
            Game game = new(ShinyAt(2)) { Takes = false };
            StarterFind? found = await game.Event().RunAsync(Long, Short, Long, CancellationToken.None);

            string? first = await found!.SaveAgain();

            Assert.Contains("party 0, slot 1 PID unreadable", first);
            Assert.Contains("Nothing pressed", first);
            Assert.Equal(["SelectStarterFull", "TakeStarter"], game.Presses);
            Assert.False(game.Bot.Disposed);

            TakeByHand(game);
            string? second = await found.SaveAgain();

            Assert.Null(second);
            Assert.Equal(["SelectStarterFull", "TakeStarter", Touch, A, A, B, "flush"], game.Presses);
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task SaveAgain_SaveStops_LeftOpen()
        {
            Game game = new(ShinyAt(2)) { SaveReadable = false };
            StarterFind? found = await game.Event().RunAsync(Long, Short, Long, CancellationToken.None);

            string? stop = await found!.SaveAgain();

            Assert.StartsWith("Waited for a free field to save from;", stop);
            Assert.Equal(["SelectStarterFull", "TakeStarter"], game.Presses);
            Assert.False(game.Bot.Disposed);
        }

        private static void TakeByHand(Game game)
        {
            game.Memory.Place(FieldSystem + (uint)Table.PartySize, [1]);
            game.Memory.Place(FieldSystem + (uint)Table.PartySlots, Block(Shiny, Species[2]));
        }

        [Fact]
        public async Task CancelledAfterShinyRead_SaveStillCompletes()
        {
            using CancellationTokenSource cts = new();
            Game game = new(ShinyAt(0)) { OnPress = p => { if (p == "T.Left") cts.Cancel(); } };

            StarterFind? found = await game.Event().RunAsync(Long, Long, Long, cts.Token);

            Assert.Null(found!.Stop);
            Assert.Equal(Shiny, found.Shiny.PokemonData.PID);
            Assert.Equal(["SelectStarterFull", "T.Left", "TakeStarter", Touch, A, A, B, "flush"], game.Presses);
            Assert.True(game.Bot.Disposed);
        }
    }
}
