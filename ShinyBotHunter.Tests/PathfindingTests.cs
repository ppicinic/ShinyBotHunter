using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pathfinding;
using System.IO.Compression;

namespace ShinyBotHunter.Tests
{
    // In the collection because MapService opens maps.bin without read sharing, as MapServiceTests says.
    [Collection("macro-registry")]
    public class PathfindingTests
    {
        private const byte FacingRight = (byte)Direction.Right;

        private static PathfindingService ServiceFor(Map map)
        {
            // ASearch never touches GraphService.
            var table = new HgssPointerService();
            return new PathfindingService(new MapService(new Dictionary<int, Map> { [1] = map }), graphService: null!, table.TrainerX, table.TrainerY, table.Anchor, table.MapIdOffset);
        }

        private static List<(int X, int Y)> Chain(MapPoint end)
        {
            var points = new List<(int X, int Y)>();
            for (MapPoint? p = end; p is not null; p = p.CameFrom)
            {
                points.Add((p.X, p.Y));
            }
            return points;
        }

        private static void Link(Node from, Node to, int cost, int capabilityMask = 0)
        {
            from.Edges.Add(new Edge { FromNodeId = from.Id, ToNodeId = to.Id, ToNode = to, Cost = cost, CapabilityMask = capabilityMask });
        }

        private static PathfindingService RealHgss()
        {
            string directory = Path.Combine(RepoPaths.AppProject, "Data", "HGSS");
            var table = new HgssPointerService();
            return new PathfindingService(new MapService(directory), new GraphService(directory), table.TrainerX, table.TrainerY, table.Anchor, table.MapIdOffset);
        }

        [Fact]
        public void ASearch_OpenGrid_ReturnsStraightLineCost()
        {
            var map = new Map(height: 3, width: 4);

            var result = ServiceFor(map).ASearch(1, 0, 0, 3, 0, new Capability(), FacingRight, internalId: true);

            Assert.NotNull(result);
            Assert.Equal((3, 0), (result.X, result.Y));
            Assert.Equal(3, result.Cost);
        }

        [Fact]
        public void ASearch_BlockedTile_DetoursAround()
        {
            var map = new Map(height: 2, width: 3);
            map[0, 1] = Constant.MAP_Blocked;

            var result = ServiceFor(map).ASearch(1, 0, 0, 2, 0, new Capability(), FacingRight, internalId: true);

            Assert.NotNull(result);
            var chain = Chain(result);
            Assert.DoesNotContain((1, 0), chain);
            Assert.Contains((1, 1), chain);
            Assert.Equal(7, result.Cost);
        }

        [Fact]
        public void ASearch_CutTile_RequiresCanCut()
        {
            var map = new Map(height: 1, width: 3);
            map[0, 1] = Constant.MAP_Cut;
            var service = ServiceFor(map);

            var withoutCut = service.ASearch(1, 0, 0, 2, 0, new Capability(), FacingRight, internalId: true);
            var withCut = service.ASearch(1, 0, 0, 2, 0, new Capability { CanCut = true }, FacingRight, internalId: true);

            Assert.Null(withoutCut);
            Assert.NotNull(withCut);
            Assert.Equal(MoveAction.Cut, withCut.CameFrom!.ActionNeeded);
            Assert.Equal((1, 0), (withCut.CameFrom.X, withCut.CameFrom.Y));
        }

        [Fact]
        public void Djitriska_ReturnsCheapestRoute()
        {
            var a = new Node { Id = 1 };
            var b = new Node { Id = 2 };
            var c = new Node { Id = 3 };
            var d = new Node { Id = 4 };
            Link(a, b, 1);
            Link(b, d, 1);
            Link(a, c, 1);
            Link(c, d, 5);

            var result = GraphSearch.Dijkstra(a, new Capability(), p => p.Node.Id == d.Id);

            Assert.NotNull(result);
            Assert.Equal(2, result.Cost);
            Assert.Same(b, result.CameFrom!.Node);
        }

        [Fact]
        public void Djitriska_SkipsEdgeWithCapabilityMask()
        {
            var a = new Node { Id = 1 };
            var b = new Node { Id = 2 };
            var c = new Node { Id = 3 };
            Link(a, b, 1, (int)CapabilityType.Surf);
            Link(a, c, 5);
            Link(c, b, 5);

            var result = GraphSearch.Dijkstra(a, new Capability(), p => p.Node.Id == b.Id);

            Assert.NotNull(result);
            Assert.Equal(10, result.Cost);
            Assert.Same(c, result.CameFrom!.Node);
        }

        [Fact]
        public void Djitriska_TakesSurfEdgeWithCanSurf()
        {
            var a = new Node { Id = 1 };
            var b = new Node { Id = 2 };
            var c = new Node { Id = 3 };
            Link(a, b, 1, (int)CapabilityType.Surf);
            Link(a, c, 5);
            Link(c, b, 5);

            var result = GraphSearch.Dijkstra(a, new Capability { CanSurf = true }, p => p.Node.Id == b.Id);

            Assert.NotNull(result);
            Assert.Equal(1, result.Cost);
            Assert.Same(a, result.CameFrom!.Node);
        }

        [Fact]
        public void Djitriska_SkipsEdgeNeedingCapabilityNotHeld()
        {
            var a = new Node { Id = 1 };
            var b = new Node { Id = 2 };
            var c = new Node { Id = 3 };
            Link(a, b, 1, (int)(CapabilityType.Surf | CapabilityType.Strength));
            Link(a, c, 5);
            Link(c, b, 5);

            var result = GraphSearch.Dijkstra(a, new Capability { CanSurf = true }, p => p.Node.Id == b.Id);

            Assert.NotNull(result);
            Assert.Equal(10, result.Cost);
            Assert.Same(c, result.CameFrom!.Node);
        }

        [Fact]
        public void CreateMacro_MoveStringsAreUnchanged()
        {
            var table = new HgssPointerService();
            var macros = new MacroWriter(table.TrainerX, table.TrainerY, table.Anchor, table.MapIdOffset);
            MapPoint[] right = [new(Direction.Right) { X = 0, Y = 0 }, new(Direction.Right) { X = 3, Y = 0 }];
            MapPoint[] up = [new(Direction.Up) { X = 0, Y = 5 }, new(Direction.Up) { X = 0, Y = 2 }];

            string? warpMove = macros.CreateMacro(right, destGameMapIds: [7, 9]);
            string? plainMove = macros.CreateMacro(up);

            Assert.Equal("M.Right.3.35497716.35471704.142756.7.9", warpMove);
            Assert.Equal("M.Up.2.35497724", plainMove);
        }

        [Fact]
        public void ASidewaysApproachToABuildingExitOvershootsThroughTheDoor()
        {
            // The Pokemon Center's exit in the HGSS data: the mat at (8, 19), the wall below it, floor elsewhere.
            var map = new Map(height: 21, width: 16);
            for (int x = 0; x < 16; x++) map[20, x] = Constant.MAP_Blocked;
            map[19, 8] = Constant.MAP_Portal2;
            // From Primo's tile: down to the exit's row, then left onto the mat.
            MapPoint[] route = [new(Direction.Up) { X = 12, Y = 12 }, new(Direction.Down) { X = 12, Y = 19 }, new(Direction.Left) { X = 8, Y = 19 }];

            Direction? exit = PathfindingService.ExitDirection(map, 8, 19);
            var table = new HgssPointerService();
            string? macro = new MacroWriter(table.TrainerX, table.TrainerY, table.Anchor, table.MapIdOffset).CreateMacro(route, destGameMapIds: [73], overshoot: exit);

            Assert.Equal(Direction.Down, exit);
            Assert.Equal("M.Down.19.35497724;M.Left.8.35497716;M.Down.20.35497724.35471704.142756.73", macro);
        }

        // Walks onto each door tile from each of its open sides on the committed HGSS data, as a door segment
        // into the gatehouse (bot map 55), and checks the walk ends with the step into the door's wall.
        private static void AssertEachOpenSideEndsWith(int liveMapId, (int X, int Y)[] door, string finalMove)
        {
            var maps = new MapService(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"));
            var table = new HgssPointerService();
            var service = new PathfindingService(maps, graphService: null!, table.TrainerX, table.TrainerY, table.Anchor, table.MapIdOffset);
            Map map = maps.GetMap(liveMapId);
            foreach (var (x, y) in door)
            {
                (int X, int Y)[] open = new[] { (x, y - 1), (x, y + 1), (x - 1, y), (x + 1, y) }
                    .Where(n => map[n.Item2, n.Item1] is not (Constant.MAP_Blocked or Constant.MAP_Portal1 or Constant.MAP_Portal2))
                    .ToArray();
                Assert.NotEmpty(open);
                foreach (var (nx, ny) in open)
                {
                    string? macro = service.Pathfind(liveMapId, nx, ny, x, y, new Capability(), FacingRight, destBotMapId: 55);
                    Assert.NotNull(macro);
                    Assert.EndsWith(finalMove, macro);
                }
            }
        }

        [Fact]
        public void VioletGatehouseDoorStepsRightFromEachOpenSide()
        {
            AssertEachOpenSideEndsWith(73, [(511, 269), (511, 270)], "M.Right.512.35497716.35471704.142756.97");
        }

        [Fact]
        public void Route31GatehouseDoorStepsLeft()
        {
            AssertEachOpenSideEndsWith(35, [(518, 269), (518, 270)], "M.Left.517.35497716.35471704.142756.97");
        }

        [Fact]
        public void EveryKindTwoDoorRunHasOneDirection()
        {
            // Battle Hall's door on the Battle Frontier (bot map 210) is open on both sides across its run, so the walk
            // takes no step there and the door wait times out naming the next map.
            (int Map, int X, int Y)[] battleHall = [(210, 19, 34), (210, 19, 35)];
            var maps = new Dictionary<int, Map>();
            using (var file = File.OpenRead(Path.Combine(RepoPaths.AppProject, "Data", "HGSS", "maps.bin")))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            using (var reader = new BinaryReader(gzip))
            {
                int count = reader.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    int id = reader.ReadInt32();
                    var map = new Map(reader.ReadInt32(), reader.ReadInt32());
                    for (int y = 0; y < map.Height; y++)
                    {
                        map.Tiles[y] = reader.ReadBytes(map.Width);
                    }
                    maps.Add(id, map);
                }
            }

            var missing = new List<(int Map, int X, int Y)>();
            foreach (var (id, map) in maps)
            {
                bool Portal2(int x, int y) => y >= 0 && y < map.Height && x >= 0 && x < map.Width && map[y, x] == Constant.MAP_Portal2;
                for (int y = 0; y < map.Height; y++)
                {
                    for (int x = 0; x < map.Width; x++)
                    {
                        bool inRun = Portal2(x, y) && (Portal2(x, y - 1) || Portal2(x, y + 1) || Portal2(x - 1, y) || Portal2(x + 1, y));
                        if (inRun && PathfindingService.ExitDirection(map, x, y) is null)
                            missing.Add((id, x, y));
                    }
                }
            }

            Assert.Equal(battleHall, missing);
        }

        [Fact]
        public void RealMapPlainWalkOnRoute32()
        {
            PathfindingService s = RealHgss();
            var none = new Capability();

            string? walk = s.Pathfind(36, 474, 294, 466, 289, none, (byte)Direction.Down);
            string? sameTile = s.Pathfind(36, 474, 294, 474, 294, none, (byte)Direction.Down);

            Assert.Equal("M.Left.466.35497716;M.Up.289.35497724", walk);
            Assert.Null(sameTile);
        }

        [Fact]
        public void RealMapDoorIntoAVioletCityHouse()
        {
            PathfindingService s = RealHgss();

            string? macro = s.Pathfind(73, 462, 256, 459, 254, new Capability(), (byte)Direction.Down, destBotMapId: 115, overshootFinalStep: true);

            Assert.Equal("M.Left.459.35497716;M.Up.253.35497724.35471704.142756.160", macro);
        }

        [Fact]
        public void AHoldIsJoinedToEveryRunIncludingTheOneIntoAWarp()
        {
            string directory = Path.Combine(RepoPaths.AppProject, "Data", "HGSS");
            var table = new HgssPointerService();
            var s = new PathfindingService(new MapService(directory), new GraphService(directory), table.TrainerX, table.TrainerY, table.Anchor, table.MapIdOffset, hold: ":H.B.1");

            string? macro = s.Pathfind(73, 462, 256, 459, 254, new Capability(), (byte)Direction.Down, destBotMapId: 115, overshootFinalStep: true);

            Assert.Equal("M.Left.459.35497716:H.B.1;M.Up.253.35497724.35471704.142756.160:H.B.1", macro);
        }

        [Fact]
        public void DiamondsMapCheckOffsetWraps()
        {
            DpptPointerService dp = DpptPointerService.Dp;
            var writer = new MacroWriter(dp.RunWatchX, dp.RunWatchY, dp.Anchor, dp.MapAndTileOffset, hold: ":H.B.1");
            var start = new MapPoint { X = 10, Y = 19 };
            MapPoint[] path = [start, new MapPoint { X = 10, Y = 20, CameFrom = start }];

            string? macro = writer.CreateMacro(path, destGameMapIds: [418]);

            Assert.Equal("M.Down.20.35450744.34631596.4294908852.418:H.B.1", macro);
        }

        [Fact]
        public void RealMapExitFromCherrygrovePokemonCenterOvershoots()
        {
            PathfindingService s = RealHgss();
            var none = new Capability();

            string? straight = s.Pathfind(69, 8, 13, 8, 19, none, (byte)Direction.Down, destBotMapId: 0, overshootFinalStep: true);
            string? sideways = s.Pathfind(69, 12, 19, 8, 19, none, (byte)Direction.Down, destBotMapId: 0, overshootFinalStep: true);

            Assert.Equal("M.Down.20.35497724.35471704.142756.35.34.30.67.33.60.31", straight);
            Assert.Equal("M.Left.8.35497716;M.Down.20.35497724.35471704.142756.35.34.30.67.33.60.31", sideways);
        }

        [Fact]
        public void RealMapStrengthBouldersInUnionCaveAndMtMortar()
        {
            PathfindingService s = RealHgss();
            var strength = new Capability { CanStrength = true };

            string? unionCave = s.Pathfind(153, 5, 13, 8, 13, strength, (byte)Direction.Down);
            string? mtMortar = s.Pathfind(250, 51, 73, 54, 70, strength, (byte)Direction.Down);

            Assert.Equal("T.Right;T.A;W.70;T.A;W.60;T.A;W.70;T.A;W.195;T.A;W.5;T.Right;M.Right.6.35497716;T.Right;M.Right.7.35497716;T.Right;M.Right.8.35497716", unionCave);
            Assert.Equal("M.Left.50.35497716;M.Up.72.35497724;T.Right;T.A;W.70;T.A;W.60;T.A;W.70;T.A;W.195;T.A;W.5;T.Right;M.Right.51.35497716;T.Right;M.Right.52.35497716;M.Up.70.35497724;M.Right.54.35497716", mtMortar);
        }

        [Fact]
        public void RealMapWhirlpoolInDragonsDen()
        {
            PathfindingService s = RealHgss();
            var w = new Capability { CanSurf = true, CanWhirlpool = true };

            string? surfFromLand = s.Pathfind(253, 8, 31, 14, 40, w, (byte)Direction.Down);
            string? surfAfterAStep = s.Pathfind(253, 8, 32, 13, 39, w, (byte)Direction.Up);
            string? whirlpoolAfterAStep = s.Pathfind(253, 14, 39, 13, 34, w, (byte)Direction.Down);
            string? whirlpoolFirst = s.Pathfind(253, 13, 39, 13, 34, w, (byte)Direction.Down);

            Assert.Equal("T.Right;W.5;T.A;W.90;T.A;W.65;T.A;M.Right.14.35497716;M.Down.35.35497724;W.5;T.A;W.100;T.A;W.70;T.A;W.5;M.Down.40.35497724", surfFromLand);
            Assert.Equal("M.Up.31.35497724;T.Right;W.5;T.A;W.90;T.A;W.65;T.A;M.Right.13.35497716;M.Down.35.35497724;W.5;T.A;W.100;T.A;W.70;T.A;W.5;M.Down.39.35497724", surfAfterAStep);
            Assert.Equal("M.Left.13.35497716;T.Up;W.5;T.A;W.100;T.A;W.70;T.A;W.5;M.Up.34.35497724", whirlpoolAfterAStep);
            Assert.Equal("T.Up;W.5;T.A;W.100;T.A;W.70;T.A;W.5;M.Up.34.35497724", whirlpoolFirst);
        }

        [Fact]
        public void RealMapTilePenaltyDetoursOnRoute32()
        {
            PathfindingService s = RealHgss();
            var none = new Capability();

            string? direct = s.Pathfind(36, 462, 294, 472, 294, none, (byte)Direction.Right);
            string? detour = s.Pathfind(36, 462, 294, 472, 294, none, (byte)Direction.Right, tilePenalties: new Dictionary<(int X, int Y), int> { [(467, 294)] = 25 });

            Assert.Equal("M.Right.472.35497716", direct);
            Assert.Equal("M.Right.466.35497716;M.Down.295.35497724;M.Right.472.35497716;M.Up.294.35497724", detour);
        }

        [Fact]
        public async Task RealMapRouteAcrossMapsToVioletPokemonCenter()
        {
            static string Nodes(IEnumerable<NodePoint>? path) => string.Join(" -> ", path!.Select(p => $"{p.Node.MapId}({p.Node.X},{p.Node.Y}) {p.Cost}"));
            PathfindingService s = RealHgss();
            var none = new Capability();

            string toCenter = Nodes(await s.FindClosestPokemonCenter(36, 474, 294, none, (byte)Direction.Down));
            string? firstLeg = s.Pathfind(36, 474, 294, 497, 271, none, (byte)Direction.Down, destBotMapId: 113, overshootFinalStep: true);
            string walkBack = Nodes(await s.FindNodePath(113, 8, 19, 36, 474, 294, none, (byte)Direction.Down, startInternalId: true));
            string sameMap = Nodes(await s.FindNodePath(36, 474, 294, 36, 466, 289, none, (byte)Direction.Down));

            Assert.Equal("3(474,294) 0 -> 3(497,271) 80 -> 113(8,19) 140", toCenter);
            Assert.Equal("M.Left.471.35497716;M.Up.274.35497724;M.Left.469.35497716;M.Up.264.35497724;M.Right.494.35497716;M.Down.272.35497724;M.Right.497.35497716;M.Up.270.35497724.35471704.142756.158", firstLeg);
            Assert.Equal("113(8,19) 0 -> 113(8,19) 0 -> 3(497,271) 60 -> 3(474,294) 142", walkBack);
            Assert.Equal("3(474,294) 0 -> 3(466,289) 15", sameMap);
        }

        [Theory]
        [InlineData(36, 463, 321, 462, 318, Direction.Up, "M.Left.462.35497716", 462, 320, Direction.Up)]
        [InlineData(117, 16, 65, 16, 60, Direction.Up, "M.Up.63.35497724", 16, 62, Direction.Up)]
        [InlineData(39, 378, 261, 366, 268, Direction.Down, "M.Right.380.35497716;M.Down.264.35497724", 380, 265, Direction.Down)]
        [InlineData(39, 366, 268, 378, 261, Direction.Up, "M.Up.267.35497724;M.Right.380.35497716;M.Up.266.35497724", 380, 265, Direction.Up)]
        public void RealMapWalkEndsBeforeTheCutTree(int mapId, int startX, int startY, int destX, int destY, Direction facing, string macro, int treeX, int treeY, Direction treeDirection)
        {
            var plan = RealHgss().PlanWalk(mapId, startX, startY, destX, destY, new Capability { CanCut = true }, (byte)facing);

            Assert.Equal((macro, (treeX, treeY, treeDirection)), plan);
        }

        [Fact]
        public void RealMapStartBesideTheCutTreeGivesNoWalk()
        {
            PathfindingService s = RealHgss();
            var cut = new Capability { CanCut = true };

            var ilexForest = s.PlanWalk(117, 16, 63, 16, 60, cut, (byte)Direction.Down);
            var route35 = s.PlanWalk(39, 380, 264, 380, 267, cut, (byte)Direction.Down);

            Assert.Equal((null, (16, 62, Direction.Up)), ilexForest);
            Assert.Equal((null, (380, 265, Direction.Down)), route35);
        }

        [Fact]
        public void RealMapWalkGoesThroughTheClearedTree()
        {
            PathfindingService s = RealHgss();
            var cut = new Capability { CanCut = true };

            var cleared = s.PlanWalk(39, 380, 264, 366, 268, cut, (byte)Direction.Down, clearedTree: (380, 265));
            var otherTile = s.PlanWalk(39, 380, 264, 366, 268, cut, (byte)Direction.Down, clearedTree: (462, 320));

            Assert.Equal(("M.Down.267.35497724;M.Left.366.35497716;M.Down.268.35497724", null), cleared);
            Assert.Equal((null, (380, 265, Direction.Down)), otherTile);
        }

        [Fact]
        public void RealMapWarpAndOvershootAreNotAppliedBeforeTheCutTree()
        {
            var plan = RealHgss().PlanWalk(36, 463, 321, 462, 318, new Capability { CanCut = true }, (byte)Direction.Up, destBotMapId: 113, overshootFinalStep: true);

            Assert.Equal(("M.Left.462.35497716", (462, 320, Direction.Up)), plan);
        }

        [Fact]
        public void RealMapWalkWithoutATreeIsTheSameWithCut()
        {
            var plan = RealHgss().PlanWalk(36, 474, 294, 466, 289, new Capability { CanCut = true }, (byte)Direction.Down);

            Assert.Equal(("M.Left.466.35497716;M.Up.289.35497724", null), plan);
        }

        [Fact]
        public void RealMapRockSmashInDarkCave()
        {
            PathfindingService s = RealHgss();
            var smash = new Capability { CanRockSmash = true };

            string? afterAStep = s.Pathfind(176, 41, 14, 40, 11, smash, (byte)Direction.Up);
            string? smashFirst = s.Pathfind(176, 40, 14, 40, 11, smash, (byte)Direction.Down);

            Assert.Equal("M.Left.40.35497716;T.Up;W.5;T.A;W.100;T.A;W.70;T.A;W.350;T.A;W.210;T.A;W.5;M.Up.11.35497724", afterAStep);
            Assert.Equal("T.Up;W.5;T.A;W.100;T.A;W.70;T.A;W.350;T.A;W.210;T.A;W.5;M.Up.11.35497724", smashFirst);
        }

        [Fact]
        public void RealMapWaterfallInMtMortar()
        {
            PathfindingService s = RealHgss();
            var wf = new Capability { CanSurf = true, CanWaterfall = true };

            string? upAfterAStep = s.Pathfind(119, 39, 23, 38, 20, wf, (byte)Direction.Down);
            string? upFirst = s.Pathfind(119, 38, 23, 38, 20, wf, (byte)Direction.Down);
            string? downTheFall = s.Pathfind(119, 40, 19, 40, 25, wf, (byte)Direction.Down);

            Assert.Equal("M.Left.38.35497716;T.Up;W.5;T.A;W.100;T.A;W.75;T.A;W.5;M.Up.20.35497724", upAfterAStep);
            Assert.Equal("T.Up;W.5;T.A;W.100;T.A;W.75;T.A;W.5;M.Up.20.35497724", upFirst);
            Assert.Equal("M.Down.21.35497724;M.Down.25.35497724", downTheFall);
        }
    }
}
