using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.Tests
{
    // The shared start's gated steps over scripted snapshots and a fake memory; values from
    // docs/research/static-encounter-milestones.md readings 3 and 5 (saves 20 to 22; the stage's anchor (16, 14) on map 522).
    public class HgssStaticStartTests
    {
        private static readonly HgssPointerService Table = new();
        // Stale for the tests that time out; Long for those whose scripted reads repeat over a few polls on the way.
        private static readonly TimeSpan Stale = TimeSpan.FromMilliseconds(50);
        private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

        // Where the pointers point; any RAM values work.
        private const uint FieldSystem = 0x02300000;
        private const uint SaveData = 0x02310000;
        private const uint TaskList = 0x02320000;
        private const uint SaveAppTask = 0x02330000;
        private const uint SaveAppData = 0x02340000;

        private const uint SaveApp = 0x0225D701;
        private const uint StartMenuTask = 0x0203BEF1;

        private const string Touch = "S.125.75.3";
        private const string A = "W.5;H.A.6";
        private const string B = "W.5;H.B.6";

        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);

        private static GameSnapshot Menu(int state) => new(GameScreen.FieldTask, null, null, null, StartMenuTask, StartMenuState: state);

        // One poll's game: the snapshot, the player, and the save's bytes. A null AppFunction is an empty task slot
        // ([[root] + 0x08] is NULL, so the app's chain stops at hop 1).
        private sealed record Frame(GameSnapshot Snapshot)
        {
            public Direction Facing { get; init; } = Direction.Up;
            public int X { get; init; } = 16;
            public int Y { get; init; } = 14;
            public uint Counter { get; init; } = 22;
            public ushort Sector { get; init; } = 1;
            public uint? AppFunction { get; init; }
            public uint AppState { get; init; }
        }

        private static Frame At(GameSnapshot snapshot) => new(snapshot);

        private static Frame App(GameSnapshot snapshot, uint state, uint counter = 22, ushort sector = 1)
            => new(snapshot) { AppFunction = SaveApp, AppState = state, Counter = counter, Sector = sector };

        // Serves each stage's frames in turn, one per snapshot read, the last repeating, and writes each frame's bytes into
        // the memory the direct read and the overworld reads see; every press moves to the next stage and records the frame
        // it was sent at. A test does not depend on how many polls a step makes.
        private sealed class Game : IGameStateReader
        {
            private readonly Frame[][] stages;
            private int stage;
            private Queue<Frame> queue;

            public Game(params Frame[][] stages)
            {
                this.stages = stages;
                queue = new(stages[0]);
                Last = stages[0][0];
                Memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
                Memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)522));
                Memory.Place((uint)(FieldSystem + Table.SaveDataOffset), BitConverter.GetBytes(SaveData));
                Memory.Place(Table.SaveAppTaskRoot, BitConverter.GetBytes(TaskList));
                Memory.Place((uint)(SaveAppTask + Table.SaveAppDataOffset), BitConverter.GetBytes(SaveAppData));
                Apply(Last);
                Bot = new FakeBot(Task.CompletedTask)
                {
                    State = this,
                    Overworld = new HgssOverworldReader(Memory, Table),
                    Pressed = Press,
                    ChainBlocks = blocks => Memory.ReadChainBlocksAsync(blocks).Result,
                };
            }

            public FakeMemoryClient Memory { get; } = new();
            public FakeBot Bot { get; }
            public Frame Last { get; private set; }
            public List<(string Macro, Frame At)> Presses { get; } = new();
            public List<string> Macros => Presses.Select(p => p.Macro).ToList();

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                Last = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                Apply(Last);
                return Task.FromResult(Last.Snapshot);
            }

            private void Press(string macro)
            {
                Presses.Add((macro, Last));
                if (stage < stages.Length - 1)
                {
                    queue = new(stages[++stage]);
                    Apply(queue.Peek());
                }
            }

            private void Apply(Frame f)
            {
                Memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)f.Facing]);
                Memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)f.X << 16));
                Memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)f.Y << 16));
                Memory.Place((uint)(SaveData + Table.SaveCounterOffset), BitConverter.GetBytes(f.Counter));
                Memory.Place((uint)(SaveData + Table.LastGoodSectorOffset), BitConverter.GetBytes(f.Sector));
                Memory.Place((uint)(TaskList + Table.SaveAppTaskOffset), BitConverter.GetBytes(f.AppFunction is null ? 0u : SaveAppTask));
                Memory.Place((uint)(SaveAppTask + Table.SaveAppTaskFunctionOffset), BitConverter.GetBytes(f.AppFunction ?? 0u));
                Memory.Place((uint)(SaveAppData + Table.SaveAppStateOffset), BitConverter.GetBytes(f.AppState));
            }
        }

        // Reading 3, stage by stage: the free field; the touch (menu 6, 7, then the app at 4); the first A (5, 2, then 7);
        // the second A (10, 2, 11, 12 and the counter up, the write, the sector flip, the app freed, menu 3); the B.
        private static readonly Frame[] Field = [At(Free)];
        private static readonly Frame[] AfterTouch = [At(Menu(6)), At(Menu(7)), App(Menu(7), 4)];
        private static readonly Frame[] AfterFirstA = [App(Menu(7), 5), App(Menu(7), 2), App(Menu(7), 7)];
        private static readonly Frame[] AfterSecondA =
            [App(Menu(7), 10), App(Menu(7), 2), App(Menu(7), 11), App(Menu(7), 12, 23), App(Menu(7), 12, 23), App(Menu(7), 12, 23), App(Menu(7), 15, 23, 0),
             At(Menu(3)) with { Counter = 23, Sector = 0 }];
        private static readonly Frame[] AfterB = [At(Free) with { Counter = 23, Sector = 0 }];

        [Fact]
        public async Task Save_WithAnOverwriteQuestion_TouchAAB()
        {
            Game game = new(Field, AfterTouch, AfterFirstA, AfterSecondA, AfterB);

            var (counter, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal(23u, counter);
            Assert.Equal([Touch, A, A, B], game.Macros);
            // Each A at the question it answers, not at the transients 5 and 2 between them.
            Assert.Equal(App(Menu(7), 4), game.Presses[1].At);
            Assert.Equal(App(Menu(7), 7), game.Presses[2].At);
        }

        [Fact]
        public async Task ProfileSaveGame_IsTheGatedSave()
        {
            Game game = new(Field, AfterTouch, AfterFirstA, AfterSecondA, AfterB);

            string? stop = await game.Bot.Profile.SaveGame!(new ServiceCollection().AddLogging().BuildServiceProvider(), game.Bot);

            Assert.Null(stop);
            Assert.Equal([Touch, A, A, B], game.Macros);
        }

        [Fact]
        public async Task ProfileSaveGame_StartMenuOpen_ReturnsTheStopAndPressesNothing()
        {
            Game game = new([At(Menu(3))]);

            string? stop = await game.Bot.Profile.SaveGame!(new ServiceCollection().AddLogging().BuildServiceProvider(), game.Bot);

            Assert.StartsWith("Waited for a free field to save from;", stop);
            Assert.Empty(game.Macros);
        }

        [Fact]
        public async Task Save_FileWithNoSave_TheFirstAIsConfirmedByTheCounter()
        {
            Frame[] field = [At(Free) with { Counter = 0 }];
            Frame[] afterTouch = [At(Menu(7)) with { Counter = 0 }, App(Menu(7), 4, 0)];
            Frame[] afterA = [App(Menu(7), 10, 0), App(Menu(7), 2, 0), App(Menu(7), 11, 0), App(Menu(7), 12, 1), App(Menu(7), 12, 1), App(Menu(7), 15, 1, 0),
                At(Menu(3)) with { Counter = 1, Sector = 0 }];
            Game game = new(field, afterTouch, afterA, [At(Free) with { Counter = 1, Sector = 0 }]);

            var (counter, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal(1u, counter);
            Assert.Equal([Touch, A, B], game.Macros);
            Assert.Equal(App(Menu(7), 4, 0), game.Presses[1].At);
            Assert.Equal(At(Menu(3)) with { Counter = 1, Sector = 0 }, game.Presses[2].At);
        }

        [Fact]
        public async Task Save_NothingIsPressedDuringTheWrite()
        {
            Frame writing = App(Menu(7), 12, 23);
            Frame[] afterSecondA = [writing, writing, writing, writing, writing, At(Menu(3)) with { Counter = 23, Sector = 0 }];
            Game game = new(Field, AfterTouch, AfterFirstA, afterSecondA, AfterB);

            var (_, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal([Touch, A, A, B], game.Macros);
            Assert.Equal((ushort)0, game.Presses[3].At.Sector);
        }

        [Fact]
        public async Task Save_BWaitsForTheMenuToBeIdle()
        {
            Frame written = App(Menu(7), 15, 23, 0);
            Frame[] afterSecondA = [App(Menu(7), 12, 23), written, written, written, written, At(Menu(3)) with { Counter = 23, Sector = 0 }];
            Game game = new(Field, AfterTouch, AfterFirstA, afterSecondA, AfterB);

            var (_, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal([Touch, A, A, B], game.Macros);
            Assert.Equal(Menu(3), game.Presses[3].At.Snapshot);
        }

        [Fact]
        public async Task Save_NotFromAFreeField_PressesNothing()
        {
            Game game = new([At(Menu(3))]);

            var (_, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Stale, Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Equal($"Waited for a free field to save from; the game state stayed {Menu(3)}, save counter 22, last good sector 1, save app NullPointer at hop 1.", stop);
            Assert.Empty(game.Macros);
        }

        [Fact]
        public async Task Save_TouchNotTaken_StaleStopNamesTheField()
        {
            Game game = new(Field, Field);

            var (_, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Stale, Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Equal($"Waited for the start menu to open the save after the Save touch; the game state stayed {Free}, save counter 22, last good sector 1, save app NullPointer at hop 1.", stop);
            Assert.Equal([Touch], game.Macros);
        }

        [Fact]
        public async Task Save_SaveAppChainDoesNotResolve_NoA()
        {
            Game game = new(Field, [At(Menu(7))]);

            var (_, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Stale, Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Equal($"Waited for the save app to ask \"Would you like to save the game?\"; the game state stayed {Menu(7)}, save counter 22, last good sector 1, save app NullPointer at hop 1.", stop);
            Assert.Equal([Touch], game.Macros);
        }

        [Fact]
        public async Task Save_SaveAppTaskWithAnotherFunction_NoA()
        {
            Game game = new(Field, [App(Menu(7), 4) with { AppFunction = 0x0225D801 }]);

            var (_, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Stale, Stale, NullLogger.Instance, CancellationToken.None);

            Assert.EndsWith("save app function 0x0225D801.", stop);
            Assert.Equal([Touch], game.Macros);
        }

        [Fact]
        public async Task Save_FirstANotTaken_StaleStopNamesState4()
        {
            Game game = new(Field, AfterTouch, [App(Menu(7), 4)]);

            var (_, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Stale, Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Equal($"Waited for the save app to take the first A; the game state stayed {Menu(7)}, save counter 22, last good sector 1, save app state 4.", stop);
            Assert.Equal([Touch, A], game.Macros);
        }

        [Fact]
        public async Task Save_SecondANotTaken_StaleStopNamesTheCounter()
        {
            Game game = new(Field, AfterTouch, AfterFirstA, [App(Menu(7), 7)]);

            var (_, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Stale, Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Equal($"Waited for the save counter to rise to 23 after the second A; the game state stayed {Menu(7)}, save counter 22, last good sector 1, save app state 7.", stop);
            Assert.Equal([Touch, A, A], game.Macros);
        }

        [Fact]
        public async Task Save_WriteNeverEnds_StaleStopNamesTheSector()
        {
            Game game = new(Field, AfterTouch, AfterFirstA, [App(Menu(7), 12, 23)]);

            var (_, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Long, Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Equal($"Waited for the write to end (the last good sector to leave 1); the game state stayed {Menu(7)}, save counter 23, last good sector 1, save app state 12.", stop);
            Assert.Equal([Touch, A, A], game.Macros);
        }

        [Fact]
        public async Task Save_BNotTaken_StaleStop()
        {
            Game game = new(Field, AfterTouch, AfterFirstA, AfterSecondA, [At(Menu(3)) with { Counter = 23, Sector = 0 }]);

            var (_, stop) = await HgssStaticStart.SaveAsync(game.Bot, Table, Stale, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Equal($"Waited for the field free after B from the start menu; the game state stayed {Menu(3)}, save counter 23, last good sector 0, save app NullPointer at hop 1.", stop);
            Assert.Equal([Touch, A, A, B], game.Macros);
        }

        // The trio's stage anchor, as static-encounters.json has it.
        private static readonly StaticLocation Stage = new("Sinjoh Ruins - Dialga", "Dialga (Sinjoh Ruins)", StaticKind.Gift, 483,
            new Anchor(522, 16, 14, 0, 0), Direction.Up, false);

        private const string Up = "H.Up.3";

        private static readonly Frame[] FacingDown = [At(Free) with { Facing = Direction.Down }];

        [Fact]
        public async Task Turn_AlreadyFacing_NothingPressed()
        {
            Game game = new(Field);

            string? stop = await HgssStaticStart.TurnAsync(game.Bot, Stage, Stale, Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Empty(game.Macros);
        }

        [Fact]
        public async Task Turn_FromDown_OneUpConfirmedByFacingWithTheTileUnchanged()
        {
            Game game = new(FacingDown, Field);

            string? stop = await HgssStaticStart.TurnAsync(game.Bot, Stage, Long, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal([Up], game.Macros);
        }

        [Fact]
        public async Task Turn_DroppedPress_PressedAgainOnlyWhileTheOldFacingAndTile()
        {
            Game game = new(FacingDown, FacingDown, Field);

            string? stop = await HgssStaticStart.TurnAsync(game.Bot, Stage, Stale, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal([Up, Up], game.Macros);
        }

        [Fact]
        public async Task Turn_AStepInsteadOfATurn_StopsWithoutASecondPress()
        {
            Game game = new(FacingDown, [At(Free) with { Y = 13 }]);

            string? stop = await HgssStaticStart.TurnAsync(game.Bot, Stage, Stale, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Equal("The turn to face up moved the player to (16, 13).", stop);
            Assert.Equal([Up], game.Macros);
        }

        [Fact]
        public async Task Turn_AnotherFacing_StopsWithoutASecondPress()
        {
            Game game = new(FacingDown, [At(Free) with { Facing = Direction.Left }]);

            string? stop = await HgssStaticStart.TurnAsync(game.Bot, Stage, Stale, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Equal("The turn to face up left the player on map 522, tile (16, 14), facing left.", stop);
            Assert.Equal([Up], game.Macros);
        }

        [Fact]
        public async Task Turn_ThreeDroppedPresses_StopNamesWhatWasRead()
        {
            Game game = new(FacingDown);

            string? stop = await HgssStaticStart.TurnAsync(game.Bot, Stage, Stale, Long, NullLogger.Instance, CancellationToken.None);

            Assert.Equal("The turn to face up was not taken after 3 presses: map 522, tile (16, 14), facing down.", stop);
            Assert.Equal([Up, Up, Up], game.Macros);
        }

        [Fact]
        public async Task Run_WalkEndsOffTheAnchor_StopsNamingTileAndWalker_NothingPressed()
        {
            Game game = new([At(Free) with { X = 15 }]);

            string? stop = await HgssStaticStart.RunAsync(game.Bot, Table, Stage, () => Task.FromResult("the walk M.Right.16"), NullLogger.Instance, CancellationToken.None);

            Assert.Equal("The walk to Sinjoh Ruins - Dialga's anchor ended on map 522, tile (15, 14), the walk M.Right.16; the anchor is map 522, tile (16, 14).", stop);
            Assert.Empty(game.Macros);
        }

        [Fact]
        public async Task Run_WalksTurnsSavesFlushes_InOrder()
        {
            Game game = new(FacingDown, Field, AfterTouch, AfterFirstA, AfterSecondA, AfterB);
            int pressedBeforeTheWalk = -1;

            string? stop = await HgssStaticStart.RunAsync(game.Bot, Table, Stage, () =>
            {
                pressedBeforeTheWalk = game.Presses.Count;
                return Task.FromResult("the walk M.Right.16;M.Down.14");
            }, NullLogger.Instance, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal(0, pressedBeforeTheWalk);
            Assert.Equal([Up, Touch, A, A, B], game.Macros);
        }

        private static ChainBlockResult[] Intro(uint exec, byte skipAllowed)
            => [new(ChainBlockStatus.Ok, 1, BitConverter.GetBytes(exec)), new(ChainBlockStatus.Ok, 2, [skipAllowed])];

        private static FakeBot IntroBot(List<IReadOnlyList<ChainBlockRequest>> requests, List<string> presses, params ChainBlockResult[][] reads)
        {
            Queue<ChainBlockResult[]> queue = new(reads);
            return new FakeBot(Task.CompletedTask)
            {
                ChainBlocks = blocks =>
                {
                    requests.Add(blocks);
                    return queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                },
                Pressed = presses.Add,
            };
        }

        [Fact]
        public async Task IntroGate_TrueOnTheThirdRead_ReturnsNullAndPressesNothing()
        {
            List<IReadOnlyList<ChainBlockRequest>> requests = [];
            List<string> presses = [];
            FakeBot bot = IntroBot(requests, presses,
                [new(ChainBlockStatus.NullPointer, 0, []), new(ChainBlockStatus.NullPointer, 0, [])], Intro(0x021E6C09, 0), Intro(0x021E6C09, 1));

            string? stop = await HgssStaticStart.WaitForIntroAsync(bot, Table, Long, CancellationToken.None);

            Assert.Null(stop);
            Assert.Equal(3, requests.Count);
            Assert.Equal(2, requests[0].Count);
            Assert.Equal(0x0211186Cu, requests[0][0].Anchor);
            Assert.Equal([0x04], requests[0][0].Hops);
            Assert.Equal(4, requests[0][0].Length);
            Assert.Equal(0x0211186Cu, requests[0][1].Anchor);
            Assert.Equal([0x1C, 0x628], requests[0][1].Hops);
            Assert.Equal(1, requests[0][1].Length);
            Assert.Empty(presses);
        }

        [Fact]
        public async Task IntroGate_SkipAllowedUnderAnotherApp_IsNotTheGate()
        {
            FakeBot bot = IntroBot([], [], Intro(0x021E59C9, 1));

            string? stop = await HgssStaticStart.WaitForIntroAsync(bot, Table, TimeSpan.FromMilliseconds(100), CancellationToken.None);

            Assert.NotNull(stop);
            Assert.Contains("exec 0x021E59C9, skipAllowed 1", stop);
        }

        [Fact]
        public async Task IntroGate_NeverTrue_StopNamesTheLastReadAndPressesNothing()
        {
            List<string> presses = [];
            FakeBot bot = IntroBot([], presses, Intro(0x021E6C09, 0));

            string? stop = await HgssStaticStart.WaitForIntroAsync(bot, Table, TimeSpan.FromMilliseconds(100), CancellationToken.None);

            Assert.NotNull(stop);
            Assert.StartsWith("fake.nds: the intro did not start taking keys within 0.1 s; last seen exec 0x021E6C09, skipAllowed 0.", stop);
            Assert.EndsWith("Nothing was pressed.", stop);
            Assert.Empty(presses);
        }

        [Fact]
        public async Task IntroGate_Cancelled_Throws()
        {
            FakeBot bot = IntroBot([], [], Intro(0x021E6C09, 0));
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(100));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => HgssStaticStart.WaitForIntroAsync(bot, Table, TimeSpan.FromSeconds(30), cts.Token));
        }
    }
}
