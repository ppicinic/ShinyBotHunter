using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;
using System.Threading.Channels;

namespace ShinyBotHunter.Tests
{
    // Values from docs/research/sinjoh-static.md: map 522, Dialga's circle at (12, 15).
    [Collection("macro-registry")]
    public class HgssStaticEncounterEventTests
    {
        private static readonly HgssPointerService Table = new();
        private static readonly TimeSpan Stale = TimeSpan.FromMilliseconds(50);
        private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

        // Where the anchor points; any RAM value works.
        private const uint FieldSystem = 0x02300000;

        private const uint RunScripts = 0x0203FF45;
        private const uint Printing = 0x021EF349;
        private const uint MenuChoice = 0x020477C1;
        private const int CircleScript = 1;
        // Two of the cutscene's task functions, with no script native; any values work.
        private const uint CutsceneTask = 0x0221A001;
        private const uint CutsceneTask2 = 0x0221A101;

        private const string HoldA = "H.A.6;W.20";
        private const string HoldB = "H.B.6;W.20";
        private const string Yes = "W.5;H.A.6;W.20";

        // The pathfinder's macro to Dialga's circle from (16, 14) facing up.
        private const string WalkMacro = "M.Left.12.35497716;M.Down.15.35497724";

        // A walk to the anchor (16, 14) from (14, 13); any macro works, because the bot's presses move the player.
        private const string AnchorWalk = "M.Right.16.35497716;M.Down.14.35497724";

        private const string SaveTouch = "S.125.75.3";
        private const string SaveA = "W.5;H.A.6";
        private const string SaveB = "W.5;H.B.6";

        public HgssStaticEncounterEventTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private sealed class ScriptedReader(params GameSnapshot[] snapshots) : IGameStateReader
        {
            private readonly Queue<GameSnapshot> queue = new(snapshots);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
        }

        // Serves each stage's snapshots in turn, the last repeating; every press moves to the next stage, so a test
        // does not depend on how many polls a step makes.
        private sealed class PressedReader(params GameSnapshot[][] stages) : IGameStateReader
        {
            private int stage;
            private Queue<GameSnapshot> queue = new(stages[0]);

            public GameSnapshot Last { get; private set; }

            public void Advance() => queue = new(stages[++stage]);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                Last = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                return Task.FromResult(Last);
            }
        }

        private static GameSnapshot Script(uint? native, int? textPrinter = null)
            => new(GameScreen.FieldTask, null, CircleScript, null, RunScripts, native, TextPrinter: textPrinter);

        private static GameSnapshot ChildTask(uint function) => new(GameScreen.FieldTask, null, null, null, function);

        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);

        private static ChainBlockResult[] Intro(byte skipAllowed)
            => [new(ChainBlockStatus.Ok, 1, BitConverter.GetBytes(0x021E6C09u)), new(ChainBlockStatus.Ok, 2, [skipAllowed])];

        private static readonly ChainBlockResult[] IntroTakesKeys = Intro(1);

        private static StaticEncounterConfig.Entry Dialga => StaticEncounterConfig.Load(StaticEncounterConfig.DefaultPath).Find(483);

        private static readonly StaticLocation DialgaLocation =
            new("Sinjoh Ruins - Dialga", "Dialga (Sinjoh Ruins)", StaticKind.Gift, 483, new Anchor(522, 16, 14, 0, 0), Direction.Up, Walkable: false);

        private static void Stand(FakeMemoryClient memory, int map, int x, int y, Direction facing)
        {
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)map));
            memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)facing]);
            memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)x << 16));
            memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)y << 16));
        }

        private static FakeMemoryClient PartyCount(int count)
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place((uint)(FieldSystem + Table.PartySize), [(byte)count]);
            return memory;
        }

        private static FakeBot Recording(IGameStateReader reader, List<string> presses) => new(Task.CompletedTask) { State = reader, Pressed = presses.Add };

        private static FakeBot WalkingBot(List<string> presses, IGameStateReader state, int x, int y, Direction facing)
        {
            FakeMemoryClient memory = new();
            Stand(memory, 522, x, y, facing);
            return new FakeBot(Task.CompletedTask)
            {
                Pressed = presses.Add, State = state, Overworld = new HgssOverworldReader(memory, Table), ChainBlocks = _ => IntroTakesKeys,
            };
        }

        private static FakeBot HeldWalkingBot(List<string> presses, IGameStateReader state, int x, int y, Direction facing)
        {
            FakeMemoryClient memory = new();
            Stand(memory, 522, x, y, facing);
            FakeBot bot = null!;
            bot = new FakeBot(Task.CompletedTask)
            {
                Pressed = presses.Add, State = state, Overworld = new HgssOverworldReader(memory, Table), MacroDone = () => Cleared(bot),
            };
            return bot;
        }

        private static async Task Cleared(FakeBot bot)
        {
            while (!bot.Macros.Contains("clear"))
            {
                await Task.Delay(10);
            }
        }

        [Fact]
        public async Task TheWalkEndsWhenTheCirclesScriptStarts()
        {
            List<string> presses = [];
            FakeBot bot = WalkingBot(presses, new ScriptedReader(Free, Free, Free, Script(null)), 12, 15, Direction.Down);

            string? stop = await HgssStaticEncounterEvent.WalkAsync(bot, DialgaLocation, Dialga, WalkMacro, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal([WalkMacro], presses);
            Assert.Equal(["clear"], bot.Macros);
        }

        [Fact]
        public async Task TheWalkIsWaitedOutAfterTheClear()
        {
            List<string> presses = [];
            FakeBot bot = HeldWalkingBot(presses, new ScriptedReader(Free, Script(null)), 12, 15, Direction.Down);

            string? stop = await HgssStaticEncounterEvent.WalkAsync(bot, DialgaLocation, Dialga, WalkMacro, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal([WalkMacro], presses);
            Assert.Equal(["clear"], bot.Macros);
        }

        [Fact]
        public async Task TheWalkEndingOnTheSpotWithNoScriptDidNotRespond()
        {
            List<string> presses = [];
            FakeBot bot = WalkingBot(presses, new ScriptedReader(Free), 12, 15, Direction.Down);

            string? stop = await HgssStaticEncounterEvent.WalkAsync(bot, DialgaLocation, Dialga, WalkMacro, Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(HgssStaticEncounterEvent.DidNotRespond, stop);
        }

        [Fact]
        public async Task TheWalkEndingOffTheSpotNamesTheTile()
        {
            List<string> presses = [];
            FakeBot bot = WalkingBot(presses, new ScriptedReader(Free), 14, 14, Direction.Left);

            string? stop = await HgssStaticEncounterEvent.WalkAsync(bot, DialgaLocation, Dialga, WalkMacro, Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Equal("The walk to Sinjoh Ruins - Dialga ended on map 522, tile (14, 14), facing left; the circle is at (12, 15).", stop);
        }

        [Fact]
        public async Task ThePresserSendsTheGivenPresses()
        {
            ScriptedReader reader = new(
                Script(Printing, 0), Script(Printing, 2), Script(Printing), Script(MenuChoice), Script(Printing, 0), Script(Printing, 2), Script(Printing), Free);

            List<string> presses = [];
            await HgssNavigatorEvent.PressThroughScriptAsync(Recording(reader, presses), Table, "the script", Long, NullLogger.Instance, CancellationToken.None,
                pressA: HoldA, pressB: HoldB);

            Assert.Equal([HoldA, Yes, HoldB], presses);
        }

        [Fact]
        public async Task TheCirclesMenuGetsOneAAndNothingElse()
        {
            ScriptedReader reader = new(Script(null), Script(MenuChoice), Script(MenuChoice), Script(MenuChoice), Script(MenuChoice), Script(null));

            List<string> presses = [];
            string? stop = await HgssStaticEncounterEvent.PromptAsync(Recording(reader, presses), Table, Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal([Yes], presses);
        }

        [Fact]
        public async Task TheCircleRefusingIsTheDidNotRespondStop()
        {
            ScriptedReader reader = new(Script(Printing, 0), Script(Printing, 2), Script(Printing), Free);

            List<string> presses = [];
            string? stop = await HgssStaticEncounterEvent.PromptAsync(Recording(reader, presses), Table, Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(HgssStaticEncounterEvent.DidNotRespond, stop);
            Assert.Equal([HoldA], presses);
        }

        [Fact]
        public async Task TheMenuThatNeverClosesIsAStaleTimeoutNamingTheMenu()
        {
            ScriptedReader reader = new(Script(MenuChoice));

            List<string> presses = [];
            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(
                () => HgssStaticEncounterEvent.PromptAsync(Recording(reader, presses), Table, Long, Stale, NullLogger.Instance, CancellationToken.None));

            Assert.Equal("the circle menu to take the Yes", ex.WaitingFor);
            Assert.Equal([Yes], presses);
        }

        [Fact]
        public async Task PartyCountIsReadFromTheFieldSystem()
        {
            FakeMemoryClient memory = PartyCount(2);

            int count = await HgssStaticEncounterEvent.ReadPartyCountAsync(memory, Table, CancellationToken.None);

            Assert.Equal(2, count);
            var (blocks, _) = Assert.Single(memory.ChainReads);
            ChainBlockRequest block = Assert.Single(blocks);
            Assert.Equal(Table.Anchor, block.Anchor);
            Assert.Equal([Table.PartySize], block.Hops);
            Assert.Equal(1, block.Length);
        }

        // Three task functions with no native; the printer drawing, at its arrow, drawing again; the nickname menu,
        // which stays up until after the No.
        [Fact]
        public async Task TheCutscenePressesAOnlyAtTheArrow()
        {
            ScriptedReader reader = new(
                ChildTask(CutsceneTask), ChildTask(CutsceneTask2), ChildTask(CutsceneTask), Script(Printing, 0), Script(Printing, 2), Script(Printing, 0),
                Script(MenuChoice), Script(MenuChoice), Script(MenuChoice), Script(null));

            List<string> presses = [];
            string? stop = await HgssStaticEncounterEvent.CutsceneAsync(Recording(reader, presses), PartyCount(2), Table, Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal([HoldA, "W.5;H.B.6;W.20"], presses);
        }

        [Fact]
        public async Task TheCutscenesStaleTimeoutNamesWhatItSaw()
        {
            ScriptedReader reader = new(ChildTask(CutsceneTask));

            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() =>
                HgssStaticEncounterEvent.CutsceneAsync(Recording(reader, []), PartyCount(1), Table, Stale, Long, NullLogger.Instance, CancellationToken.None));

            Assert.StartsWith("Waited for the cutscene to reach the nickname question; the game state stayed", ex.Message);
            Assert.Contains($"TaskFunction = {CutsceneTask}", ex.Message);
        }

        [Fact]
        public async Task TheNicknameQuestionWithoutTheHandOverStops()
        {
            ScriptedReader reader = new(Script(MenuChoice));

            List<string> presses = [];
            string? stop = await HgssStaticEncounterEvent.CutsceneAsync(Recording(reader, presses), PartyCount(1), Table, Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Equal("At the nickname question the party holds 1, not 2.", stop);
            Assert.Empty(presses);
        }

        private const uint PartyMenuInit = 0x02078E31;
        private const uint SummaryInit = 0x02088299;
        private const uint StartMenuTask = 0x0203BEF1;

        // The start menu idle (3), the only state that takes input.
        private static readonly GameSnapshot StartMenu = ChildTask(StartMenuTask) with { StartMenuState = 3 };
        private static readonly GameSnapshot PartyList = new(GameScreen.OtherApp, null, null, null, null, AppState: 1, PartyMonIndex: 0, AppInit: PartyMenuInit);
        private static readonly GameSnapshot SummaryScreen = new(GameScreen.OtherApp, null, null, null, null, AppState: 2, AppInit: SummaryInit);

        private static GameSnapshot SummaryLoading(int state) => new(GameScreen.OtherApp, null, null, null, null, AppState: state, AppInit: SummaryInit);

        private static GameSnapshot StartMenuAt(int state) => ChildTask(StartMenuTask) with { StartMenuState = state };

        private static GameSnapshot ContextMenu(int slot) => new(GameScreen.OtherApp, null, null, null, null, AppState: 2, PartyMonIndex: slot, AppInit: PartyMenuInit);

        private static readonly string[] SummaryRoute = ["W.5;S.44.77.3", "W.5;S.195.34.3", "W.5;S.195.41.3"];

        // Each confirm comes only after two reads of the snapshot the press was sent at.
        private static readonly GameSnapshot[][] ToTheSummarySlowly =
        [
            [StartMenu],
            [StartMenu, StartMenu, PartyList],
            [PartyList, PartyList, ContextMenu(1)],
            [ContextMenu(1), ContextMenu(1), SummaryScreen],
        ];

        private static PokemonState Party(ushort species, uint pid) => new()
        {
            PartySize = 2,
            PartyPokemon = [new PokemonData { Species = 493 }, new PokemonData { Species = species, PID = pid }, null, null, null, null],
        };

        private static FakeBot Advancing(PressedReader reader, List<(string Macro, GameSnapshot At)> presses) => new(Task.CompletedTask)
        {
            State = reader,
            Pressed = macro =>
            {
                presses.Add((macro, reader.Last));
                reader.Advance();
            },
        };

        [Fact]
        public async Task TheSummaryRouteWaitsOnEachStateBeforeTheNext()
        {
            PressedReader reader = new(ToTheSummarySlowly);
            List<(string Macro, GameSnapshot At)> presses = [];

            var (mon, stop) = await HgssStaticEncounterEvent.SummaryAsync(Advancing(reader, presses), Table, DialgaLocation, Dialga,
                () => Task.FromResult(Party(483, 0x12345678)), Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal(0x12345678u, mon!.PID);
            Assert.Equal(SummaryRoute, presses.Select(p => p.Macro));
            // POKéMON's gate, the start menu, was confirmed by StartMenuAsync before the step;
            // each later touch is sent at the confirm before it.
            Assert.Equal([PartyList, ContextMenu(1)], presses.Skip(1).Select(p => p.At));
        }

        [Fact]
        public async Task SlotTwoIsReadOnlyWithTheSummaryOnScreen()
        {
            PressedReader reader = new(ToTheSummarySlowly);
            List<GameSnapshot> readAt = [];

            await HgssStaticEncounterEvent.SummaryAsync(Advancing(reader, []), Table, DialgaLocation, Dialga, () =>
            {
                readAt.Add(reader.Last);
                return Task.FromResult(Party(483, 0x12345678));
            }, Long, NullLogger.Instance, CancellationToken.None);

            GameSnapshot at = Assert.Single(readAt);
            Assert.Equal(SummaryInit, at.AppInit);
        }

        [Fact]
        public async Task SlotTwoIsReadOnlyOnceTheSummaryIsDrawn()
        {
            PressedReader reader = new([StartMenu], [PartyList], [ContextMenu(1)], [SummaryLoading(0), SummaryLoading(1), SummaryScreen]);
            List<GameSnapshot> readAt = [];

            var (mon, _) = await HgssStaticEncounterEvent.SummaryAsync(Advancing(reader, []), Table, DialgaLocation, Dialga, () =>
            {
                readAt.Add(reader.Last);
                return Task.FromResult(Party(483, 0x12345678));
            }, Long, NullLogger.Instance, CancellationToken.None);

            GameSnapshot at = Assert.Single(readAt);
            Assert.Equal(SummaryInit, at.AppInit);
            Assert.Equal(2, at.AppState);
            Assert.Equal(0x12345678u, mon!.PID);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public async Task ASummaryThatStaysLoadingIsAStaleTimeout(int state)
        {
            PressedReader reader = new([StartMenu], [PartyList], [ContextMenu(1)], [SummaryLoading(state)]);
            List<(string Macro, GameSnapshot At)> presses = [];

            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() => HgssStaticEncounterEvent.SummaryAsync(Advancing(reader, presses), Table,
                DialgaLocation, Dialga, () => throw new InvalidOperationException("slot 2 read"), Stale, NullLogger.Instance, CancellationToken.None));

            Assert.Equal("slot 2's summary after SUMMARY", ex.WaitingFor);
            Assert.Contains($"AppState = {state}", ex.Message);
            Assert.Contains($"AppInit = {SummaryInit}", ex.Message);
            Assert.Equal(SummaryRoute, presses.Select(p => p.Macro));
        }

        [Fact]
        public async Task AContextMenuOnAnotherSlotIsNotTheSummaryRoute()
        {
            PressedReader reader = new([StartMenu], [PartyList], [ContextMenu(0)]);
            List<(string Macro, GameSnapshot At)> presses = [];

            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() => HgssStaticEncounterEvent.SummaryAsync(Advancing(reader, presses), Table,
                DialgaLocation, Dialga, () => throw new InvalidOperationException("slot 2 read"), Stale, NullLogger.Instance, CancellationToken.None));

            Assert.Equal("slot 2's context menu", ex.WaitingFor);
            Assert.Equal(SummaryRoute[..2], presses.Select(p => p.Macro));
        }

        // The warp's fade task, a field task with no script that is not the start menu.
        private const uint FadeTask = 0x0205528D;

        [Fact]
        public async Task EachXIsSentAtAFreeFieldAndTheMenuIsItsOwnState()
        {
            PressedReader reader = new([Free], [Script(Printing, 2)], [Free], [StartMenu]);
            List<(string Macro, GameSnapshot At)> presses = [];

            string? stop = await HgssStaticEncounterEvent.StartMenuAsync(Advancing(reader, presses), Table, "the scene", Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal(["H.X.6", HoldA, "H.X.6"], presses.Select(p => p.Macro));
            Assert.All(presses.Where(p => p.Macro == "H.X.6"), p => Assert.Equal(Free, p.At));
        }

        [Fact]
        public async Task XConfirmedByAFieldTaskThatIsNotTheStartMenuDoesNotCount()
        {
            PressedReader reader = new([Free], [ChildTask(FadeTask)]);
            List<(string Macro, GameSnapshot At)> presses = [];

            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() =>
                HgssStaticEncounterEvent.StartMenuAsync(Advancing(reader, presses), Table, "the scene", Long, Stale, NullLogger.Instance, CancellationToken.None));

            Assert.Equal("the start menu after X", ex.WaitingFor);
            Assert.Contains($"TaskFunction = {FadeTask}", ex.Message);
            Assert.Equal(["H.X.6"], presses.Select(p => p.Macro));
        }

        [Fact]
        public async Task XConfirmedByAStartMenuNotYetIdleDoesNotCount()
        {
            PressedReader reader = new([Free], [StartMenuAt(0x11)]);
            List<(string Macro, GameSnapshot At)> presses = [];

            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() =>
                HgssStaticEncounterEvent.StartMenuAsync(Advancing(reader, presses), Table, "the scene", Long, Stale, NullLogger.Instance, CancellationToken.None));

            Assert.Equal("the start menu after X", ex.WaitingFor);
            Assert.Contains("StartMenuState = 17", ex.Message);
            Assert.Equal(["H.X.6"], presses.Select(p => p.Macro));
        }

        [Fact]
        public async Task AScriptAfterEveryXStopsAfterTheRounds()
        {
            // Each X meets a script at its arrow, and each A frees the field.
            GameSnapshot[][] stages = [.. Enumerable.Range(0, HgssStaticEncounterEvent.StartMenuRounds).SelectMany(_ => new[] { new[] { Free }, [Script(Printing, 2)] })];
            PressedReader reader = new(stages);
            List<(string Macro, GameSnapshot At)> presses = [];

            string? stop = await HgssStaticEncounterEvent.StartMenuAsync(Advancing(reader, presses), Table, "the scene", Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Equal($"{HgssStaticEncounterEvent.StartMenuRounds} times in a row a script started after the field was free, instead of the start menu after X (the scene).", stop);
            var xs = presses.Where(p => p.Macro == "H.X.6").ToList();
            Assert.Equal(HgssStaticEncounterEvent.StartMenuRounds, xs.Count);
            Assert.All(xs, p => Assert.Equal(Free, p.At));
        }

        [Fact]
        public async Task AWrongSpeciesInSlotTwoStops()
        {
            PressedReader reader = new(ToTheSummarySlowly);

            var (mon, stop) = await HgssStaticEncounterEvent.SummaryAsync(Advancing(reader, []), Table, DialgaLocation, Dialga,
                () => Task.FromResult(Party(25, 0x12345678)), Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(mon);
            Assert.Equal("Party slot 2 is species 25, not Sinjoh Ruins - Dialga's species 483.", stop);
        }

        private const string NotOneArceus = "The party must be one Arceus and nothing else.";

        private static readonly GameSnapshot[] AfterTheWalk = [Free, Script(null), Script(MenuChoice)];


        // The save's direct read, moved by its presses as reading 3 has it: the touch opens the save app at 4,
        // the first A moves it to 7, the second A raises the counter, flips the last good sector and frees the app.
        private sealed class SaveBytes
        {
            public uint Counter { get; private set; } = 22;
            public ushort Sector { get; private set; } = 1;
            public uint? App { get; private set; }
            // How many saves the game writes; a second A after that is never taken.
            public int Writes { get; set; } = int.MaxValue;

            public void Press(string macro)
            {
                if (macro == SaveTouch) App = 4;
                else if (macro == SaveA && App == 4) App = 7;
                else if (macro == SaveA && App == 7 && Writes > 0)
                {
                    Writes--;
                    Counter++;
                    Sector = (ushort)(1 - Sector);
                    App = null;
                }
            }

            public ChainBlockResult[] Read() =>
            [
                new(ChainBlockStatus.Ok, 2, BitConverter.GetBytes(Counter)),
                new(ChainBlockStatus.Ok, 2, BitConverter.GetBytes(Sector)),
                App is null ? new(ChainBlockStatus.NullPointer, 1, []) : new(ChainBlockStatus.Ok, 2, BitConverter.GetBytes(Table.SaveAppTaskFunction)),
                App is null ? new(ChainBlockStatus.NullPointer, 1, []) : new(ChainBlockStatus.Ok, 3, BitConverter.GetBytes(App.Value)),
            ];
        }

        // From a free field: after the touch, after the first A, after the second A (the idle start menu), after B.
        private static readonly GameSnapshot[][] ThroughTheSave = [[StartMenuAt(7)], [StartMenuAt(7)], [StartMenu], [Free]];

        // On the anchor facing up: before any press, through the save, after the walk.
        private static readonly GameSnapshot[][] ToTheCircle = [[Free], .. ThroughTheSave, AfterTheWalk];

        // After the Yes, after the cutscene's A at the arrow, after the nickname's No.
        private static readonly GameSnapshot[][] ThroughTheHandOver =
        [
            [ChildTask(CutsceneTask), ChildTask(CutsceneTask2), Script(Printing, 0), Script(Printing, 2)],
            [Script(Printing), Script(MenuChoice)],
            [Script(null), Free],
        ];

        // After X, after POKéMON, after slot 2, after SUMMARY.
        private static readonly GameSnapshot[][] ToTheSummary = [[StartMenu], [PartyList], [ContextMenu(1)], [SummaryScreen]];

        // After the soft reset, after the continue.
        private static readonly GameSnapshot[][] ThroughTheReset = [[Free], [Free]];

        private static readonly GameSnapshot[][] FirstAttempt = [.. ToTheCircle, .. ThroughTheHandOver, .. ToTheSummary, .. ThroughTheReset];

        // From the walk's press to the reset's continue.
        private static readonly GameSnapshot[][] AnotherAttempt = [AfterTheWalk, .. ThroughTheHandOver, .. ToTheSummary, .. ThroughTheReset];

        // Trainer ID and secret ID are 0, so PID 0x00010001 has shiny value 0.
        private const uint NotShinyPid = 0x12345678;
        private const uint ShinyPid = 0x00010001;

        private sealed class Boundaries(uint pid, params string?[] checkAnswers)
        {
            private int checks;

            public List<(string Call, PokemonData? Mon)> Calls { get; } = [];

            public Task<string?> Checks()
            {
                Calls.Add(("checks", null));
                return Task.FromResult(checkAnswers[checks++]);
            }

            public Task<PokemonState> ReadParty()
            {
                Calls.Add(("readParty", null));
                return Task.FromResult(Party(483, pid));
            }

            public Func<PersistPokemonData, Task> Record(string call) => persist =>
            {
                Calls.Add((call, persist.PokemonData));
                return Task.CompletedTask;
            };

            public int Count(string call) => Calls.Count(c => c.Call == call);

            public List<string> Told { get; } = [];

            public Task Tell(string sentence)
            {
                Told.Add(sentence);
                return Task.CompletedTask;
            }
        }

        private static StaticEncounterConfig Config() => StaticEncounterConfig.Load(StaticEncounterConfig.DefaultPath);

        // Its profile's map service is empty, so a search would throw.
        private static FakeBot HuntingBot(List<string> presses, PressedReader reader, int partyCount, SaveBytes? save = null,
            (int X, int Y, Direction Facing)? at = null, Action<string, FakeMemoryClient>? moved = null)
        {
            save ??= new SaveBytes();
            var (x, y, facing) = at ?? (16, 14, Direction.Up);
            FakeMemoryClient memory = new();
            Stand(memory, 522, x, y, facing);
            return new FakeBot(Task.CompletedTask)
            {
                Pressed = macro =>
                {
                    presses.Add(macro);
                    save.Press(macro);
                    moved?.Invoke(macro, memory);
                    reader.Advance();
                },
                ChainBlocks = blocks => blocks.Count == 4 ? save.Read()
                    : blocks.Count == 2 ? IntroTakesKeys
                    : [new ChainBlockResult(ChainBlockStatus.Ok, 1, [(byte)partyCount])],
                State = reader,
                Overworld = new HgssOverworldReader(memory, Table),
            };
        }

        private static Task<string?> HuntAsync(GameState state, FakeBot bot, StaticEncounterConfig config, Boundaries? boundaries = null, string anchorWalk = "",
            TimeSpan? cutsceneStale = null)
        {
            boundaries ??= new Boundaries(NotShinyPid, NotOneArceus);
            return HgssStaticEncounterEvent.HuntAsync(state, bot, config, cutsceneStale ?? TimeSpan.FromSeconds(200), DialgaLocation, config.Find(483), anchorWalk, WalkMacro,
                boundaries.Checks, boundaries.ReadParty, boundaries.Record("addEncounter"), boundaries.Record("alert"), boundaries.Record("addCaught"), boundaries.Tell, NullLogger.Instance,
                CancellationToken.None);
        }

        private static string Macro(string name) => MacroRegistry.Instance.GetMacro(GameFlavor.HGSS, name);

        private static GameState Running()
        {
            GameState state = new() { Profile = FakeBot.DefaultProfile() };
            state.State.Push(EventState.Running);
            return state;
        }

        [Fact]
        public async Task AResetLandingOnAnotherTileStops()
        {
            List<string> presses = [];
            FakeBot bot = WalkingBot(presses, new ScriptedReader(Free), 16, 15, Direction.Down);
            StaticEncounterConfig config = Config();

            string? stop = await HgssStaticEncounterEvent.ResetAsync(bot, new HgssSession(bot), config, (16, 14, Direction.Up), () => Task.FromResult<string?>(null),
                Long, NullLogger.Instance, CancellationToken.None);

            Assert.Equal("After the soft reset the player is at tile (16, 15) facing down, not (16, 14) facing up, where the walk was made from.", stop);
            Assert.Equal([MacroRegistry.Instance.GetMacro(GameFlavor.HGSS, config.SoftResetMacro), MacroRegistry.Instance.GetMacro(GameFlavor.HGSS, config.ContinueMacro)],
                presses);
        }

        private static FakeBot ResettingBot(PressedReader reader, List<(string Macro, GameSnapshot At)> presses,
            Func<IReadOnlyList<ChainBlockRequest>, ChainBlockResult[]>? intro = null)
        {
            FakeMemoryClient memory = new();
            Stand(memory, 522, 16, 14, Direction.Up);
            return new FakeBot(Task.CompletedTask)
            {
                Pressed = macro =>
                {
                    presses.Add((macro, reader.Last));
                    reader.Advance();
                },
                ChainBlocks = intro ?? (_ => IntroTakesKeys),
                State = reader,
                Overworld = new HgssOverworldReader(memory, Table),
            };
        }

        private static readonly GameSnapshot Rebooting = new(GameScreen.Transitioning, null, null, null, null);

        [Fact]
        public async Task TheContinueWaitsForTheSummaryToLeave()
        {
            // Before the reset, after the reset, after the continue.
            PressedReader reader = new([SummaryScreen], [SummaryScreen, SummaryScreen, Rebooting], [Free]);
            List<(string Macro, GameSnapshot At)> presses = [];
            FakeBot bot = ResettingBot(reader, presses);

            string? stop = await HgssStaticEncounterEvent.ResetAsync(bot, new HgssSession(bot), Config(), (16, 14, Direction.Up), () => Task.FromResult<string?>(null),
                Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal([Macro("SoftResetHeld"), Macro("ContinueGameWithRandom")], presses.Select(p => p.Macro));
            Assert.Equal(Rebooting, presses[1].At);
        }

        [Fact]
        public async Task TheContinueWaitsForTheIntroToTakeKeys()
        {
            PressedReader reader = new([SummaryScreen], [Rebooting], [Free]);
            List<(string Macro, GameSnapshot At)> presses = [];
            List<int> pressesAtRead = [];
            FakeBot bot = ResettingBot(reader, presses, _ =>
            {
                pressesAtRead.Add(presses.Count);
                return pressesAtRead.Count < 3 ? Intro(0) : IntroTakesKeys;
            });

            string? stop = await HgssStaticEncounterEvent.ResetAsync(bot, new HgssSession(bot), Config(), (16, 14, Direction.Up), () => Task.FromResult<string?>(null),
                Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal([1, 1, 1], pressesAtRead);
            Assert.Equal([Macro("SoftResetHeld"), Macro("ContinueGameWithRandom")], presses.Select(p => p.Macro));
        }

        [Fact]
        public async Task AResetThatDoesNotTakeStopsBeforeTheContinue()
        {
            PressedReader reader = new([SummaryScreen], [SummaryScreen]);
            List<(string Macro, GameSnapshot At)> presses = [];
            FakeBot bot = ResettingBot(reader, presses);
            int checks = 0;

            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() => HgssStaticEncounterEvent.ResetAsync(bot, new HgssSession(bot), Config(), (16, 14, Direction.Up),
                () => { checks++; return Task.FromResult<string?>(null); }, Stale, NullLogger.Instance, CancellationToken.None));

            Assert.StartsWith("Waited for the soft reset to leave the summary; the game state stayed", ex.Message);
            Assert.Contains($"AppInit = {SummaryInit}", ex.Message);
            Assert.Equal([Macro("SoftResetHeld")], presses.Select(p => p.Macro));
            Assert.Equal(0, checks);
        }

        [Fact]
        public async Task OnTheAnchorFacingUpTheFirstPressesAreTheSave()
        {
            List<string> presses = [];
            FakeBot bot = HuntingBot(presses, new PressedReader(FirstAttempt), partyCount: 2);

            string? stop = await HuntAsync(Running(), bot, Config());

            Assert.Equal(NotOneArceus, stop);
            Assert.Equal([SaveTouch, SaveA, SaveA, SaveB, WalkMacro, Yes, HoldA, "W.5;H.B.6;W.20", "H.X.6", .. SummaryRoute, Macro("SoftResetHeld"),
                Macro("ContinueGameWithRandom")], presses);
            Assert.Single(presses, p => p == SaveTouch);
        }

        [Fact]
        public async Task RunWalksToTheAnchorTurnsAndSavesBeforeTheFirstAttempt()
        {
            List<string> presses = [];
            // Before any press, after the walk, after the turn, then the first attempt from the save on.
            PressedReader reader = new([[Free], [Free], [Free], .. FirstAttempt[1..]]);
            FakeBot bot = HuntingBot(presses, reader, partyCount: 2, at: (14, 13, Direction.Down), moved: (macro, memory) =>
            {
                if (macro == AnchorWalk) Stand(memory, 522, 16, 14, Direction.Down);
                if (macro == "H.Up.3") Stand(memory, 522, 16, 14, Direction.Up);
            });

            string? stop = await HuntAsync(Running(), bot, Config(), anchorWalk: AnchorWalk);

            Assert.Equal(NotOneArceus, stop);
            Assert.Equal([AnchorWalk, "H.Up.3", SaveTouch, SaveA, SaveA, SaveB, WalkMacro], presses[..7]);
        }

        [Fact]
        public async Task AStartThatEndsOffTheAnchorStopsIdleBeforeAnyAttempt()
        {
            List<string> presses = [];
            FakeBot bot = HuntingBot(presses, new PressedReader([Free], [Free]), partyCount: 2, at: (14, 13, Direction.Left));
            GameState state = Running();
            Boundaries boundaries = new(NotShinyPid, NotOneArceus);

            string? stop = await HuntAsync(state, bot, Config(), boundaries, anchorWalk: AnchorWalk);

            Assert.Equal($"The walk to Sinjoh Ruins - Dialga's anchor ended on map 522, tile (14, 13), the walk {AnchorWalk}; " +
                "the anchor is map 522, tile (16, 14).", stop);
            Assert.Equal(EventState.None, state.State.Peek());
            Assert.Equal([AnchorWalk], presses);
            Assert.Empty(boundaries.Told);
        }

        [Fact]
        public async Task WalkToAnchor_ABlockedStepIsAStaleAndClearsTheMacro()
        {
            List<string> presses = [];
            FakeBot bot = WalkingBot(presses, new ScriptedReader(Free), 14, 13, Direction.Left);

            string walker = await HgssStaticEncounterEvent.WalkToAnchorAsync(bot, DialgaLocation, AnchorWalk, Stale, CancellationToken.None);

            Assert.Equal($"the walk {AnchorWalk}", walker);
            Assert.Equal([AnchorWalk], presses);
            Assert.Equal(["clear"], bot.Macros);
        }

        [Fact]
        public async Task WalkToAnchor_TheWalkIsWaitedOutAfterTheClear()
        {
            List<string> presses = [];
            FakeBot bot = HeldWalkingBot(presses, new ScriptedReader(Free), 14, 13, Direction.Left);

            string walker = await HgssStaticEncounterEvent.WalkToAnchorAsync(bot, DialgaLocation, AnchorWalk, Stale, CancellationToken.None);

            Assert.Equal($"the walk {AnchorWalk}", walker);
            Assert.Equal(["clear"], bot.Macros);
        }

        [Fact]
        public async Task WalkToAnchor_EmptyMacroPressesAndClearsNothing()
        {
            List<string> presses = [];
            FakeBot bot = WalkingBot(presses, new ScriptedReader(Free), 16, 14, Direction.Up);

            string walker = await HgssStaticEncounterEvent.WalkToAnchorAsync(bot, DialgaLocation, "", Stale, CancellationToken.None);

            Assert.Equal("no walk (already on the anchor)", walker);
            Assert.Empty(presses);
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public async Task AScriptAfterTheFreeFieldIsPressedThroughAndXGatedAgain()
        {
            List<string> presses = [];
            // The first X meets the researcher's script; its A frees the field; the second X opens the start menu.
            GameSnapshot[][] stages = [.. ToTheCircle, .. ThroughTheHandOver, [Script(Printing, 2)], [Free], .. ToTheSummary, .. ThroughTheReset];
            FakeBot bot = HuntingBot(presses, new PressedReader(stages), partyCount: 2);

            string? stop = await HuntAsync(Running(), bot, Config());

            Assert.Equal(NotOneArceus, stop);
            Assert.Equal([SaveTouch, SaveA, SaveA, SaveB, WalkMacro, Yes, HoldA, "W.5;H.B.6;W.20", "H.X.6", HoldA, "H.X.6", .. SummaryRoute,
                Macro("SoftResetHeld"), Macro("ContinueGameWithRandom")], presses);
        }

        [Fact]
        public async Task TheShinyEndingClosesEachScreenBeforeTheNext()
        {
            // Each confirm comes only after two reads of the snapshot the press was sent at.
            PressedReader reader = new([SummaryScreen], [SummaryScreen, SummaryScreen, PartyList], [PartyList, PartyList, StartMenu],
                [StartMenu, StartMenu, Free]);
            List<(string Macro, GameSnapshot At)> presses = [];
            FakeBot bot = ResettingBot(reader, presses);
            int? pressesAtAlert = null;
            PersistPokemonData persist = new() { PokemonData = new PokemonData { PID = ShinyPid }, Phase = "", GameFileName = "" };

            await HgssStaticEncounterEvent.FinishAsync(bot, Table, persist, _ => { pressesAtAlert = presses.Count; return Task.CompletedTask; }, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(["W.5;H.B.6", "W.5;H.B.6", "W.5;H.B.6"], presses.Select(p => p.Macro));
            // The first B's gate, the drawn summary, was confirmed by SummaryAsync before the ending;
            // each later press is sent at the confirm before it.
            Assert.Equal([PartyList, StartMenu], presses.Skip(1).Select(p => p.At));
            Assert.Equal(0, pressesAtAlert);
        }

        [Fact]
        public async Task APartyListBThatDoesNotReachTheStartMenuStopsWithoutSaving()
        {
            // B from the party list lands on the field, not the start menu.
            PressedReader reader = new([SummaryScreen], [PartyList], [Free]);
            List<(string Macro, GameSnapshot At)> presses = [];
            FakeBot bot = ResettingBot(reader, presses);
            PersistPokemonData persist = new() { PokemonData = new PokemonData { PID = ShinyPid }, Phase = "", GameFileName = "" };

            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() => HgssStaticEncounterEvent.FinishAsync(bot, Table,
                persist, _ => Task.CompletedTask, Stale, NullLogger.Instance, CancellationToken.None));

            Assert.Equal("the start menu after B from the party list", ex.WaitingFor);
            Assert.Contains("Screen = FieldFree", ex.Message);
            Assert.Equal(["W.5;H.B.6", "W.5;H.B.6"], presses.Select(p => p.Macro));
        }

        // Returning from the party app the menu (0x0F, then 0x11) ignores B; the closing B waits for it to be idle.
        [Fact]
        public async Task TheClosingBWaitsForTheStartMenuToBeIdle()
        {
            PressedReader reader = new([SummaryScreen], [PartyList], [StartMenuAt(0x0F), StartMenuAt(0x11), StartMenu], [Free]);
            List<(string Macro, GameSnapshot At)> presses = [];
            FakeBot bot = ResettingBot(reader, presses);
            PersistPokemonData persist = new() { PokemonData = new PokemonData { PID = ShinyPid }, Phase = "", GameFileName = "" };

            await HgssStaticEncounterEvent.FinishAsync(bot, Table, persist, _ => Task.CompletedTask, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(["W.5;H.B.6", "W.5;H.B.6", "W.5;H.B.6"], presses.Select(p => p.Macro));
            Assert.Equal(StartMenu, presses[2].At);
        }

        [Fact]
        public async Task AStartMenuThatNeverIdlesIsAStaleTimeoutAndNothingIsSaved()
        {
            PressedReader reader = new([SummaryScreen], [PartyList], [StartMenuAt(0x11)]);
            List<(string Macro, GameSnapshot At)> presses = [];
            FakeBot bot = ResettingBot(reader, presses);
            PersistPokemonData persist = new() { PokemonData = new PokemonData { PID = ShinyPid }, Phase = "", GameFileName = "" };

            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() => HgssStaticEncounterEvent.FinishAsync(bot, Table,
                persist, _ => Task.CompletedTask, Stale, NullLogger.Instance, CancellationToken.None));

            Assert.Equal("the start menu after B from the party list", ex.WaitingFor);
            Assert.Contains("StartMenuState = 17", ex.Message);
            Assert.Equal(["W.5;H.B.6", "W.5;H.B.6"], presses.Select(p => p.Macro));
        }

        public static TheoryData<string> Stops => ["did not respond", "no hand-over", "stale cutscene"];

        [Theory]
        [MemberData(nameof(Stops))]
        public async Task EveryStopClearsTheMacroAndThrowsNothing(string stopAt)
        {
            List<string> presses = [];
            GameSnapshot[][] stages = [.. ToTheCircle, .. ThroughTheHandOver];
            int partyCount = 2;
            TimeSpan cutsceneStale = TimeSpan.FromSeconds(200);
            string expected;
            switch (stopAt)
            {
                case "did not respond":
                    // The circle's script prints its refusal and ends with the field free.
                    stages = [[Free], .. ThroughTheSave, [Free, Script(null), Script(Printing, 0), Script(Printing, 2)], [Script(Printing), Free]];
                    expected = HgssStaticEncounterEvent.DidNotRespond;
                    break;
                case "no hand-over":
                    partyCount = 1;
                    expected = "At the nickname question the party holds 1, not 2.";
                    break;
                default:
                    stages = [.. ToTheCircle, [ChildTask(CutsceneTask)]];
                    cutsceneStale = TimeSpan.FromMilliseconds(100);
                    expected = "Waited for the cutscene to reach the nickname question; the game state stayed";
                    break;
            }
            FakeBot bot = HuntingBot(presses, new PressedReader(stages), partyCount);
            GameState state = Running();

            string? stop = await HuntAsync(state, bot, Config(), cutsceneStale: cutsceneStale);

            Assert.StartsWith(expected, stop);
            // The walk's clear, once the circle's script started, and the stop's.
            Assert.Equal(["clear", "clear"], bot.Macros);
            Assert.Equal(EventState.None, state.State.Peek());
            Assert.Single(presses, p => p == WalkMacro);
        }

        [Fact]
        public async Task SeveralAttemptsReplayTheMacroAndNeverSearch()
        {
            List<string> presses = [];
            FakeBot bot = HuntingBot(presses, new PressedReader([.. FirstAttempt, .. AnotherAttempt]), partyCount: 2);
            Boundaries boundaries = new(NotShinyPid, null, NotOneArceus);

            string? stop = await HuntAsync(Running(), bot, Config(), boundaries);

            Assert.Equal(NotOneArceus, stop);
            Assert.Equal([WalkMacro, WalkMacro], presses.Where(p => p.StartsWith("M.")));
            Assert.Single(presses, p => p == SaveTouch);
            Assert.Equal(2, presses.Count(p => p == Macro("SoftResetHeld")));
            Assert.Equal(2, boundaries.Count("addEncounter"));
            Assert.Equal(2, boundaries.Count("checks"));
            Assert.Equal(0, boundaries.Count("alert"));
            Assert.Equal(0, boundaries.Count("addCaught"));
        }

        [Fact]
        public async Task AShinyAlertsOnceSavesRecordsAndCompletes()
        {
            List<string> presses = [];
            // After B from the summary, after B from the list, after B from the start menu, then through the save.
            GameSnapshot[][] stages = [.. ToTheCircle, .. ThroughTheHandOver, .. ToTheSummary, [PartyList], [StartMenu], [Free], .. ThroughTheSave];
            FakeBot bot = HuntingBot(presses, new PressedReader(stages), partyCount: 2);
            Boundaries boundaries = new(ShinyPid);
            GameState state = Running();

            string? stop = await HuntAsync(state, bot, Config(), boundaries);

            Assert.Null(stop);
            Assert.Equal(["W.5;H.B.6", "W.5;H.B.6", "W.5;H.B.6", SaveTouch, SaveA, SaveA, SaveB], presses[^7..]);
            Assert.Equal(2, presses.Count(p => p == SaveTouch));
            // Only the X before the summary; the ending sends none.
            Assert.Single(presses, p => p == "H.X.6");
            Assert.DoesNotContain(Macro("SoftResetHeld"), presses);
            // Only the walk's clear, once the circle's script started; no stop's.
            Assert.Equal(["clear"], bot.Macros);
            Assert.Equal(["readParty", "addEncounter", "alert", "addCaught"], boundaries.Calls.Select(c => c.Call));
            PokemonData alerted = boundaries.Calls.Single(c => c.Call == "alert").Mon!;
            Assert.Equal(ShinyPid, alerted.PID);
            Assert.Same(alerted, boundaries.Calls.Single(c => c.Call == "addCaught").Mon);
            Assert.Equal(EventState.Complete, state.State.Peek());
            Assert.Null(state.TargetPokemon);
            Assert.Empty(boundaries.Told);
        }

        [Fact]
        public async Task AShinyWhoseEndingStallsParksWithTheShinyKept()
        {
            List<string> presses = [];
            GameSnapshot[][] stages = [.. ToTheCircle, .. ThroughTheHandOver, .. ToTheSummary, [PartyList], [Free]];
            FakeBot bot = HuntingBot(presses, new PressedReader(stages), partyCount: 2);
            Boundaries boundaries = new(ShinyPid);
            GameState state = Running();

            string? stop = await HuntAsync(state, bot, Config(), boundaries);

            Assert.StartsWith("Waited for the start menu after B from the party list", stop);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(ShinyPid, state.TargetPokemon!.PokemonData.PID);
            Assert.Equal(0, boundaries.Count("addCaught"));
            Assert.DoesNotContain(Macro("SoftResetHeld"), presses);
            Assert.Contains("clear", bot.Macros);
            string told = Assert.Single(boundaries.Told);
            Assert.StartsWith("fake.nds: the hunt stopped before the shiny was saved. Waited for the start menu after B from the party list", told);
            Assert.Contains("Resume", told);
        }

        // A shiny before its save, or after a park as Resume leaves it: the shiny kept and the top swapped to Running.
        private static GameState Parked()
        {
            GameState state = Running();
            state.TargetPokemon = new PersistPokemonData { PokemonData = new PokemonData { PID = ShinyPid }, Phase = "", GameFileName = "" };
            return state;
        }

        [Fact]
        public async Task AShinyWhoseSaveFailsParksInWaitingWithoutAReset()
        {
            List<string> presses = [];
            // From the free field the ending left; the second A is never taken, so the menu stays at the question.
            PressedReader reader = new([Free], [StartMenuAt(7)], [StartMenuAt(7)], [StartMenuAt(7)]);
            FakeBot bot = HuntingBot(presses, reader, partyCount: 2, save: new SaveBytes { Writes = 0 });
            Boundaries boundaries = new(ShinyPid);
            GameState state = Parked();

            string? stop = await HgssStaticEncounterEvent.SaveShinyAsync(state, bot, Table, DialgaLocation, boundaries.Record("addCaught"), boundaries.Tell,
                Stale, Stale, NullLogger.Instance);

            Assert.Equal($"Waited for the save counter to rise to 23 after the second A; the game state stayed {StartMenuAt(7)}, " +
                "save counter 22, last good sector 1, save app state 7.", stop);
            Assert.Equal([SaveTouch, SaveA, SaveA], presses);
            Assert.Equal(["clear"], bot.Macros);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(0, boundaries.Count("addCaught"));
            Assert.DoesNotContain(Macro("SoftResetHeld"), presses);
            Assert.Equal(ShinyPid, state.TargetPokemon!.PokemonData.PID);
            string told = Assert.Single(boundaries.Told);
            Assert.StartsWith("fake.nds: the hunt stopped before the shiny was saved. ", told);
            Assert.Contains(stop!, told);
            Assert.Contains("Resume", told);
        }

        [Fact]
        public async Task AShinyWhoseSaveTimesOutParksWithTheSentence()
        {
            FakeBot bot = new(Task.CompletedTask) { ChainBlocks = _ => throw FakeBot.HttpClientTimeoutAfterRetries(), State = new ScriptedReader(Free) };
            Boundaries boundaries = new(ShinyPid);
            GameState state = Parked();

            string? stop = await HgssStaticEncounterEvent.SaveShinyAsync(state, bot, Table, DialgaLocation, boundaries.Record("addCaught"), boundaries.Tell,
                Stale, Stale, NullLogger.Instance);

            Assert.StartsWith("The emulator did not answer during the save (TaskCanceledException:", stop);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(ShinyPid, state.TargetPokemon!.PokemonData.PID);
            Assert.Equal(0, boundaries.Count("addCaught"));
            string told = Assert.Single(boundaries.Told);
            Assert.StartsWith("fake.nds: the hunt stopped before the shiny was saved. ", told);
            Assert.Contains(stop!, told);
            Assert.Contains("Resume", told);
        }

        [Fact]
        public async Task ResumeAfterAParkedShinySavesOnlyThenRecordsAndCompletes()
        {
            List<string> presses = [];
            FakeBot bot = HuntingBot(presses, new PressedReader([[Free], .. ThroughTheSave]), partyCount: 2);
            Boundaries boundaries = new(ShinyPid);
            GameState state = Parked();

            string? stop = await HuntAsync(state, bot, Config(), boundaries, anchorWalk: AnchorWalk);

            Assert.Null(stop);
            Assert.Equal([SaveTouch, SaveA, SaveA, SaveB], presses);
            Assert.Equal(["addCaught"], boundaries.Calls.Select(c => c.Call));
            Assert.Equal(ShinyPid, boundaries.Calls[0].Mon!.PID);
            Assert.Equal(EventState.Complete, state.State.Peek());
            Assert.Null(state.TargetPokemon);
            Assert.Empty(boundaries.Told);
        }

        [Fact]
        public async Task ResumeWhoseSaveFailsAgainParksAgain()
        {
            List<string> presses = [];
            FakeBot bot = HuntingBot(presses, new PressedReader([StartMenu]), partyCount: 2);
            Boundaries boundaries = new(ShinyPid);
            GameState state = Parked();

            string? stop = await HgssStaticEncounterEvent.SaveShinyAsync(state, bot, Table, DialgaLocation, boundaries.Record("addCaught"), boundaries.Tell,
                Stale, Stale, NullLogger.Instance);

            Assert.StartsWith("Waited for a free field to save from; the game state stayed", stop);
            Assert.Empty(presses);
            Assert.Empty(boundaries.Calls);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(ShinyPid, state.TargetPokemon!.PokemonData.PID);
            string told = Assert.Single(boundaries.Told);
            Assert.StartsWith("fake.nds: the hunt stopped before the shiny was saved. ", told);
            Assert.Contains(stop!, told);
            Assert.Contains("Resume", told);
        }

        [Fact]
        public async Task AParkWhoseNoticeCannotBeSentStillParks()
        {
            FakeBot bot = new(Task.CompletedTask) { ChainBlocks = _ => throw FakeBot.HttpClientTimeoutAfterRetries(), State = new ScriptedReader(Free) };
            Boundaries boundaries = new(ShinyPid);
            GameState state = Parked();
            ChannelClosedException closed = new();
            RecordingLogger<HgssStaticEncounterEvent> logger = new();

            string? stop = await HgssStaticEncounterEvent.SaveShinyAsync(state, bot, Table, DialgaLocation, boundaries.Record("addCaught"), _ => throw closed,
                Stale, Stale, logger);

            Assert.StartsWith("The emulator did not answer during the save (TaskCanceledException:", stop);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(ShinyPid, state.TargetPokemon!.PokemonData.PID);
            Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Exception == closed);
        }
    }
}
