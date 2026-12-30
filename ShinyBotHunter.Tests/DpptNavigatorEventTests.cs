using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;
using System.Diagnostics;
using Xunit.Abstractions;

namespace ShinyBotHunter.Tests
{
    [Collection("macro-registry")]
    public class DpptNavigatorEventTests
    {
        private const uint DpPositionX = 0x021CEF70;
        private const uint PtPositionX = 0x021C5CE4;
        private const int Moving = 0xC000;
        private const int UntilCleared = -1;
        private const int Route201 = 342, Sandgem = 418, Center = 420, CenterUpstairs = 421, House = 423, HouseUpstairs = 424, CoronetPeak = 211;

        private const string MapCheck = ".34631596.4294908852.";
        private const string ToTheDoor = "M.Right.177.35450736:H.B.1;M.Up.842.35450744.34631596.4294908852.420:H.B.1";
        private const string ToTheEscalator = "M.Left.3.35450736:H.B.1;M.Up.10.35450744:H.B.1;M.Left.1.35450736.34631596.4294908852.421:H.B.1";
        private const string LeftToTheGrass = "M.Left.150.35450736:H.B.1";
        private const string UpToTheGrass = "M.Up.844.35450744:H.B.1";

        private static readonly (int Map, int X, int Y) Grass = (Route201, 150, 844);
        private static readonly MapService Dp = new(Path.Combine(RepoPaths.AppProject, "Data", "DP"), withEvents: true);
        private static readonly GraphService Graph = new(Path.Combine(RepoPaths.AppProject, "Data", "DP"), withMapsWithoutNodes: true);
        private static readonly MapService Pt = new(Path.Combine(RepoPaths.AppProject, "Data", "Pt"), withEvents: true);
        private static readonly GraphService PtGraph = new(Path.Combine(RepoPaths.AppProject, "Data", "Pt"), withMapsWithoutNodes: true);
        private static readonly string OverworldIds = string.Join('.', Dp.GetGameMapIds(3));

        private readonly ITestOutputHelper output;

        public DpptNavigatorEventTests(ITestOutputHelper output)
        {
            this.output = output;
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private sealed record Read(GameSnapshot Game, int LowX = 0x8000, int LowY = 0x8000);

        private static readonly Read Battle = new(new(GameScreen.BattleStarting, null, null, null, null, AppState: 9));
        private static readonly Read Fading = new(new(GameScreen.Transitioning, null, null, null, null));

        private static Read Free(int map, int x, int y) => new(new(GameScreen.FieldFree, null, null, null, null, Tile: (map, x, y)));

        private static Read Locked(int map, int x, int y) => new(new(GameScreen.FieldTask, null, null, null, 0x02038D49, Tile: (map, x, y)));

        // The reads come in stages, one per macro or clear sent so far, each repeating its last read.
        private sealed class Walk : IGameStateReader
        {
            private readonly Queue<Read>[] stages;
            private readonly DpptNavigatorEvent navigator;
            private readonly uint positionX;
            private TaskCompletionSource macro = new();
            private int reads;

            public FakeBot Bot { get; }
            public GameState State { get; }
            public List<string> Messages { get; } = [];
            public RecordingLogger<DpptNavigatorEvent> Logger { get; } = new();
            public Dictionary<int, int> ReadsInStage { get; } = [];
            public GameSnapshot? NotReady { get; init; }

            public int MacroRunsForReads { get; init; }
            public Action Reading { get; init; } = () => { };

            public Walk((int Map, int X, int Y) goal, TimeSpan stale, params Read[][] stages) : this(GameFlavor.DP, goal, stale, stages)
            {
            }

            public Walk(GameFlavor flavor, (int Map, int X, int Y) goal, TimeSpan stale, params Read[][] stages)
            {
                bool platinum = flavor == GameFlavor.Pt;
                (MapService maps, GraphService graph) = platinum ? (Pt, PtGraph) : (Dp, Graph);
                positionX = platinum ? PtPositionX : DpPositionX;
                this.stages = [.. stages.Select(stage => new Queue<Read>(stage))];
                DpptPointerService table = platinum ? DpptPointerService.Pt : DpptPointerService.Dp;
                PathfindingService pathfinding = new(maps, graph, table.RunWatchX, table.RunWatchY, table.Anchor, table.MapAndTileOffset,
                    ":" + MacroRegistry.Instance.GetMacro(flavor, "RunHold"));
                Bot = new FakeBot(Task.CompletedTask, new GameProfile(flavor, new GameCapabilities(false, false, false, false, false, false, false, false),
                    [], (_, _) => table, new Gen4PokemonParser(new PokemonMetadataService(null!)), null, maps: maps, graph: graph, pathfinding: pathfinding))
                {
                    Pressed = sent =>
                    {
                        Bot!.Macros.Add(sent);
                        macro = new();
                        if (MacroRunsForReads == 0)
                        {
                            macro.SetResult();
                        }
                    },
                    MacroDone = () => macro.Task,
                    Cleared = () => macro.TrySetResult(),
                    Memory = Position,
                    State = this,
                };
                State = new() { Bot = Bot, Profile = Bot.Profile };
                (State.StartMapId, State.StartX, State.StartY) = goal;
                State.State.Push(EventState.ReturnToStart);
                navigator = new DpptNavigatorEvent(message => { Messages.Add(message); return Task.CompletedTask; }, table, Logger) { Stale = stale };
            }

            public Task RunAsync(CancellationToken ct = default) => navigator.ExecuteWithResultAsync(State, ct);

            // What the four bytes between x and y hold is not known, so here they change on every read.
            private byte[] Position(uint address, int length)
            {
                Assert.Equal((positionX, 12), (address, length));
                Read read = stages[Bot.Macros.Count].Peek();
                (_, int x, int y) = read.Game.Tile ?? default;
                return [.. BitConverter.GetBytes((x << 16) | read.LowX), .. BitConverter.GetBytes(++reads), .. BitConverter.GetBytes((y << 16) | read.LowY)];
            }

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                if (NotReady is { } last)
                {
                    throw new GameStateTimeoutException("the overworld ready", last);
                }
                int stage = Bot.Macros.Count;
                ReadsInStage[stage] = ReadsInStage.GetValueOrDefault(stage) + 1;
                if (ReadsInStage[stage] == MacroRunsForReads)
                {
                    macro.TrySetResult();
                }
                Reading();
                return Task.FromResult((stages[stage].Count > 1 ? stages[stage].Dequeue() : stages[stage].Peek()).Game);
            }

            public void AssertStopped(string message)
            {
                Assert.Equal([message], Messages);
                Assert.Equal([EventState.Waiting, EventState.ReturnToStart], State.State);
            }
        }

        private static Walk Start((int Map, int X, int Y) goal, params Read[][] stages) => new(goal, TimeSpan.FromSeconds(20), stages);

        private static Walk StartImpatient((int Map, int X, int Y) goal, params Read[][] stages) => new(goal, TimeSpan.Zero, stages);

        [Fact]
        public async Task ToTheSecondFloor_DoorThenEscalator()
        {
            Walk walk = Start((CenterUpstairs, 3, 10), [Free(Route201, 150, 844)], [Free(Center, 8, 12)], [Free(CenterUpstairs, 3, 10)]);

            await walk.RunAsync();

            Assert.Equal([ToTheDoor, ToTheEscalator, "clear"], walk.Bot.Macros);
            Assert.Equal([EventState.DecideOverworldAction], walk.State.State);
            Assert.Empty(walk.Messages);
        }

        [Fact]
        public async Task BackToTheGrass_EscalatorMatThenThePlainRun()
        {
            Walk walk = Start(Grass, [Free(CenterUpstairs, 3, 10)], [Free(Center, 3, 10)], [Free(Sandgem, 177, 843)], [Free(Route201, 150, 844)]);

            await walk.RunAsync();

            Assert.Equal(
                [
                    $"M.Left.1.35450736{MapCheck}420:H.B.1",
                    $"M.Right.8.35450736:H.B.1;M.Down.13.35450744{MapCheck}{OverworldIds}:H.B.1",
                    $"M.Left.166.35450736:H.B.1;M.Down.844.35450744:H.B.1;{LeftToTheGrass}",
                    "clear",
                ], walk.Bot.Macros);
            Assert.Equal([EventState.DecideOverworldAction], walk.State.State);
        }

        [Fact]
        public async Task Stairs_HoldTheirDirection()
        {
            Walk walk = Start((HouseUpstairs, 6, 5), [Free(House, 5, 8)], [Battle]);

            await walk.RunAsync();

            Assert.EndsWith($";M.Left.8.35450736{MapCheck}424:H.B.1", walk.Bot.Macros[0]);
        }

        [Fact]
        public async Task Platinum_DoorThenEscalator_OnItsOwnAddresses()
        {
            Walk walk = new(GameFlavor.Pt, (CenterUpstairs, 3, 10), TimeSpan.FromSeconds(20), [Free(Route201, 150, 844)], [Free(Center, 8, 12)], [Free(CenterUpstairs, 3, 10)]);

            await walk.RunAsync();

            Assert.Equal(
                [
                    "M.Right.177.35413220:H.B.1;M.Up.842.35413228.34610476.4294909324.420:H.B.1",
                    "M.Left.3.35413220:H.B.1;M.Up.10.35413228:H.B.1;M.Left.1.35413220.34610476.4294909324.421:H.B.1",
                    "clear",
                ], walk.Bot.Macros);
            Assert.Equal([EventState.DecideOverworldAction], walk.State.State);
        }

        [Fact]
        public async Task Platinum_EscalatorMatThenThePlainRun_OnItsOwnAddresses()
        {
            Walk walk = new(GameFlavor.Pt, Grass, TimeSpan.FromSeconds(20), [Free(CenterUpstairs, 3, 10)], [Free(Center, 3, 10)], [Free(Sandgem, 177, 843)], [Free(Route201, 150, 844)]);

            await walk.RunAsync();

            Assert.Equal(
                [
                    "M.Left.1.35413220.34610476.4294909324.420:H.B.1",
                    "M.Right.8.35413220:H.B.1;M.Down.13.35413228.34610476.4294909324.3.334.342.343.344.345.391.392.411.418.467:H.B.1",
                    "M.Left.166.35413220:H.B.1;M.Down.844.35413228:H.B.1;M.Left.150.35413220:H.B.1",
                    "clear",
                ], walk.Bot.Macros);
            Assert.Equal([EventState.DecideOverworldAction], walk.State.State);
        }

        [Fact]
        public async Task Platinum_Stairs_HoldTheirDirection()
        {
            Walk walk = new(GameFlavor.Pt, (HouseUpstairs, 6, 5), TimeSpan.FromSeconds(20), [Free(House, 5, 8)], [Battle]);

            await walk.RunAsync();

            Assert.Equal("M.Right.9.35413220:H.B.1;M.Up.3.35413228:H.B.1;M.Left.8.35413220.34610476.4294909324.424:H.B.1", walk.Bot.Macros[0]);
        }

        [Theory]
        [InlineData(Center, 8, 12, Route201, 150, 844, "M.Down.13.35450744")]
        [InlineData(HouseUpstairs, 6, 3, House, 5, 8, "M.Right.7.35450736")]
        public async Task StartOnAWarpTile_PressesItsDirection(int map, int x, int y, int goalMap, int goalX, int goalY, string press)
        {
            Walk walk = Start((goalMap, goalX, goalY), [Free(map, x, y)], [Battle]);

            await walk.RunAsync();

            Assert.Equal([$"{press}{MapCheck}{(goalMap == Route201 ? OverworldIds : goalMap)}:H.B.1", "clear"], walk.Bot.Macros);
        }

        [Theory]
        [InlineData("running")]
        [InlineData("x")]
        [InlineData("y")]
        [InlineData("locked")]
        [InlineData("tile")]
        public async Task Leg_EndsOnlyAtRest(string notYet)
        {
            Read first = notYet switch
            {
                "x" => Free(Route201, 150, 844) with { LowX = Moving },
                "y" => Free(Route201, 150, 844) with { LowY = Moving },
                "locked" => Locked(Route201, 150, 844),
                "tile" => Free(Route201, 151, 844),
                _ => Free(Route201, 150, 844),
            };
            Walk walk = new(Grass, TimeSpan.FromSeconds(20), [Free(Route201, 160, 844)], [first, Free(Route201, 150, 844)]) { MacroRunsForReads = notYet == "running" ? 1 : 0 };

            await walk.RunAsync();

            Assert.Equal([LeftToTheGrass, "clear"], walk.Bot.Macros);
            Assert.Equal(2, walk.ReadsInStage[1]);
            Assert.Equal([EventState.DecideOverworldAction], walk.State.State);
        }

        [Fact]
        public async Task Warp_EndsOnTheLanding()
        {
            Walk walk = Start((CenterUpstairs, 3, 10), [Free(Route201, 150, 844)],
                [Locked(Sandgem, 177, 842), Fading, Locked(Center, 8, 12), Free(Center, 8, 11), Free(Center, 8, 12)], [Free(CenterUpstairs, 3, 10)]);

            await walk.RunAsync();

            Assert.Equal(5, walk.ReadsInStage[1]);
            Assert.Equal([ToTheDoor, ToTheEscalator, "clear"], walk.Bot.Macros);
        }

        [Fact]
        public async Task WrongLanding_IsStuck()
        {
            Walk walk = StartImpatient((CenterUpstairs, 3, 10), [Free(Route201, 150, 844)], [Free(Center, 8, 11)], []);

            await walk.RunAsync();

            Assert.Equal([ToTheDoor, "clear"], walk.Bot.Macros);
            walk.AssertStopped("fake.nds: the walk stopped. Stuck walking to Sandgem Town, indoors (3, 10): the player stands on Sandgem Town, indoors (8, 11), free to move, "
                + "and Sandgem Town, indoors (8, 12) was expected. Walk the player on by hand, then press Resume.");
            Assert.Contains(walk.Logger.Entries, e => e.Message.Contains("stopped") && e.Message.Contains("T02PC0101"));
        }

        [Fact]
        public async Task WrongMap_StopsAtOnce()
        {
            Walk walk = new(Grass, TimeSpan.FromSeconds(20), [Free(Center, 8, 12)], [Locked(House, 6, 10), Free(House, 6, 10)], []) { MacroRunsForReads = UntilCleared };

            await walk.RunAsync();

            Assert.Equal(2, walk.ReadsInStage[1]);
            Assert.Equal("clear", walk.Bot.Macros[1]);
            walk.AssertStopped("fake.nds: the walk stopped. Stuck walking to Route 201 (150, 844): the player stands on Sandgem Town, indoors (6, 10), free to move, "
                + "and the overworld (177, 843) was expected. Walk the player on by hand, then press Resume.");
        }

        [Fact]
        public async Task BattleMidLeg_IsHandedOver_AndTheWalkPlansAgain()
        {
            Walk walk = Start(Grass, [Free(Route201, 160, 844)], [Free(Route201, 155, 844), Battle], [Free(Route201, 150, 846)], [Free(Route201, 150, 844)]);

            await walk.RunAsync();

            Assert.Equal([LeftToTheGrass, "clear"], walk.Bot.Macros);
            Assert.Equal([EventState.BattleStart, EventState.ReturnToStart], walk.State.State);

            walk.State.State.Pop();
            await walk.RunAsync();

            Assert.Equal([LeftToTheGrass, "clear", UpToTheGrass, "clear"], walk.Bot.Macros);
            Assert.Equal([EventState.DecideOverworldAction], walk.State.State);
        }

        [Fact]
        public async Task LockedField_IsNotABattle()
        {
            Walk walk = Start(Grass, [Free(Route201, 160, 844)], [Locked(Route201, 155, 844), Locked(Route201, 155, 844), Battle]);

            await walk.RunAsync();

            Assert.Equal(3, walk.ReadsInStage[1]);
            Assert.Equal([EventState.BattleStart, EventState.ReturnToStart], walk.State.State);
        }

        [Fact]
        public async Task BattleOnTheLastStep_IsNotAnArrival()
        {
            Walk walk = Start(Grass, [Free(Route201, 160, 844)], [Free(Route201, 150, 844) with { LowX = Moving }, Locked(Route201, 150, 844), Battle]);

            await walk.RunAsync();

            Assert.Equal([EventState.BattleStart, EventState.ReturnToStart], walk.State.State);
        }

        [Fact]
        public async Task Stuck_ToldOnce()
        {
            Walk walk = StartImpatient(Grass, [Free(Route201, 160, 844)], [Locked(Route201, 155, 844)]);

            await walk.RunAsync();

            Assert.Equal([LeftToTheGrass, "clear"], walk.Bot.Macros);
            walk.AssertStopped("fake.nds: the walk stopped. Stuck walking to Route 201 (150, 844): the player stands on Route 201 (155, 844), unable to move, "
                + "and has not got any further for 0 s. Walk the player on by hand, then press Resume.");
        }

        [Fact]
        public async Task HeldOnTheRightLanding_IsNotAWrongLanding()
        {
            Walk walk = StartImpatient((CenterUpstairs, 3, 10), [Free(Route201, 150, 844)], [Locked(Center, 8, 12)], []);

            await walk.RunAsync();

            walk.AssertStopped("fake.nds: the walk stopped. Stuck walking to Sandgem Town, indoors (3, 10): the player stands on Sandgem Town, indoors (8, 12), unable to move, "
                + "and has not got any further for 0 s. Walk the player on by hand, then press Resume.");
            Assert.Contains(walk.Logger.Entries, e => e.Message.Contains("field task 0x02038D49"));
        }

        [Fact]
        public async Task NotReady_ToldOnce()
        {
            Walk walk = new(Grass, TimeSpan.Zero) { NotReady = Fading.Game };

            await walk.RunAsync();

            Assert.Empty(walk.Bot.Macros);
            walk.AssertStopped("fake.nds: the walk stopped. The player cannot walk yet: the game shows Transitioning, with no tile to read. "
                + "A menu or a message is probably open: close it, then press Resume.");
        }

        [Fact]
        public async Task NoRoute_ToldOnce()
        {
            Walk walk = Start(Grass, [Free(CoronetPeak, 12, 36)]);

            await walk.RunAsync();

            Assert.Empty(walk.Bot.Macros);
            walk.AssertStopped("fake.nds: the walk stopped. No way on foot from Mt. Coronet South Mountainside (12, 36) to Route 201 (150, 844) is known. "
                + "Walk the player to the hunting spot by hand, then press Resume.");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ReadsThatMove_DoNotPark_UntilTheyStop(bool byTheTile)
        {
            Read[] moving = [.. Enumerable.Range(0, 10).Select(i => byTheTile ? Free(Route201, 160 - i, 844) : Free(Route201, 155, 844) with { LowX = i * 0x1000 })];
            Walk walk = new(Grass, TimeSpan.FromMilliseconds(100), [Free(Route201, 160, 844)], moving, []) { MacroRunsForReads = UntilCleared };

            await walk.RunAsync();

            Assert.True(walk.ReadsInStage[1] > moving.Length);
            Assert.Single(walk.Messages);
            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], walk.State.State);
        }

        [Theory]
        [InlineData(false, EventState.DecideOverworldAction)]
        [InlineData(true, EventState.Complete)]
        public async Task Resume_AfterAStop_PlansFromWhereThePlayerStands(bool walkHome, EventState end)
        {
            Walk walk = StartImpatient(Grass, [Free(Route201, 160, 844)], [Free(Route201, 155, 844)], [Free(Route201, 150, 846)], [Free(Route201, 150, 844)]);
            walk.State.CompleteAfterReturn = walkHome;
            await walk.RunAsync();

            walk.State.SwapState(EventState.Resume);
            await OrchestratorEvent.ResumeAsync(walk.State, () => Task.FromResult(true), TimeSpan.Zero, NullLogger.Instance, CancellationToken.None);
            await walk.RunAsync();

            Assert.Equal([LeftToTheGrass, "clear", UpToTheGrass, "clear"], walk.Bot.Macros);
            Assert.Equal([end], walk.State.State);
            Assert.Single(walk.Messages);
        }

        [Fact]
        public async Task AlreadyOnTheStartTile_SendsNothing()
        {
            Walk walk = Start(Grass, [Free(Sandgem, 150, 844)]);

            await walk.RunAsync();

            Assert.Empty(walk.Bot.Macros);
            Assert.Equal([EventState.DecideOverworldAction], walk.State.State);
        }

        [Fact]
        public async Task WalkHome_EndsInComplete()
        {
            Walk walk = Start(Grass, [Free(Route201, 160, 844)], [Free(Route201, 150, 844)]);
            walk.State.CompleteAfterReturn = true;

            await walk.RunAsync();

            Assert.Equal([LeftToTheGrass, "clear"], walk.Bot.Macros);
            Assert.Equal([EventState.Complete], walk.State.State);
        }

        [Fact]
        public async Task Cancel_ClearsTheMacro()
        {
            using CancellationTokenSource stop = new();
            int reads = 0;
            Walk walk = new(Grass, TimeSpan.FromSeconds(20), [Free(Route201, 160, 844)], [Free(Route201, 155, 844)])
            {
                MacroRunsForReads = UntilCleared,
                Reading = () =>
                {
                    if (++reads == 2)
                    {
                        stop.Cancel();
                    }
                },
            };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => walk.RunAsync(stop.Token));

            Assert.Equal([LeftToTheGrass, "clear"], walk.Bot.Macros);
            Assert.Equal([EventState.ReturnToStart], walk.State.State);
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public async Task Plan_BetweenTheFarthestAnchors_IsQuick(GameFlavor flavor)
        {
            PokemonMetadataService metadata = new(null!);
            GameProfile dp = DpptProfile.CreateDp(metadata);
            PathfindingService pathfinding = (flavor == GameFlavor.Pt ? DpptProfile.CreatePt(metadata) : dp).Pathfinding!;
            Anchor ravagedPath = dp.Milestones![RomVersion.Diamond].Single(m => m.Id == "254-land").Anchor!;
            Anchor route213 = dp.Milestones[RomVersion.Diamond].Single(m => m.Id == "373-land").Anchor!;

            Stopwatch planning = Stopwatch.StartNew();
            IEnumerable<NodePoint>? route = await pathfinding.FindNodePath(ravagedPath.Map, ravagedPath.X, ravagedPath.Y, route213.Map, route213.X, route213.Y, new Capability(), (byte)Direction.None);
            planning.Stop();

            string took = $"{flavor}: {ravagedPath} to {route213} was planned in {planning.Elapsed.TotalMilliseconds:0} ms";
            output.WriteLine(took);
            Assert.NotNull(route);
            Assert.True(planning.Elapsed < TimeSpan.FromSeconds(2), took);
        }
    }
}
