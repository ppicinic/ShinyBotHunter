using ShinyBotHunter.Generators.Maps;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Tests
{
    // In the collection because MapService opens maps.bin without read sharing, as StaticEncounterRunTests says.
    [Collection("macro-registry")]
    public class DpGraphProcessorTests
    {
        private const int Overworld = 342;
        private const int JubilifeArea = 3;
        private const int CoronetMountainside = 211;
        private const int Route201 = 342;
        private const int Route206 = 350;
        private const int Sandgem = 418;
        private const int PokemonCenter = 420;
        private const int PokemonCenter2F = 421;
        private const int AssistantHouse1F = 423;
        private const int AssistantHouse2F = 424;
        private const int WarpCost = 60;

        private const byte PalPark = 0x60;
        private const byte Escalator = 0x6A;
        private const byte StoreEscalator = 0x6B;

        private static readonly string Fixture = Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "pokediamond");
        private static readonly string Committed = Path.Combine(RepoPaths.AppProject, "Data", "DP");

        [Fact]
        public void Door_NodeIsOneTileSouth_AndTheMatsIsOnTheMat()
        {
            WithGraph(warps => warps, (_, _, graph) =>
            {
                Node door = NodeAt(graph, Overworld, 177, 843);
                Node mat = NodeAt(graph, PokemonCenter, 8, 12);

                Assert.Equal(WarpCost, door.Edges.Single(edge => edge.ToNode == mat).Cost);
                Assert.Equal(WarpCost, mat.Edges.Single(edge => edge.ToNode == door).Cost);
                Assert.True(mat.IsPokemonCenter);
                Assert.False(door.IsPokemonCenter);
                Assert.All(graph.GetNodesFromMap(PokemonCenter2F), node => Assert.False(node.IsPokemonCenter));
            });
        }

        [Fact]
        public void Escalators_LandOnTheOpenSide()
        {
            WithGraph(warps => warps, (_, _, graph) =>
            {
                Assert.Contains(NodeAt(graph, PokemonCenter, 3, 10).Edges, edge => edge.ToNode == NodeAt(graph, PokemonCenter2F, 3, 10));
            });

            var wallOnTheLeft = new Map(1, 3) { [0, 0] = Constant.MAP_Blocked };
            var wallOnTheRight = new Map(1, 3) { [0, 2] = Constant.MAP_Blocked };
            Assert.Equal((2, 0), DpGraphProcessor.Landing(wallOnTheLeft, 1, 0, StoreEscalator));
            Assert.Equal((0, 0), DpGraphProcessor.Landing(wallOnTheRight, 1, 0, StoreEscalator));
            Assert.Equal((2, 0), DpGraphProcessor.Landing(wallOnTheLeft, 1, 0, Escalator));
        }

        [Fact]
        public void Stairs_LandOnTheStair()
        {
            WithGraph(warps => warps, (_, _, graph) =>
            {
                Assert.Contains(NodeAt(graph, AssistantHouse1F, 9, 3).Edges, edge => edge.ToNode == NodeAt(graph, AssistantHouse2F, 6, 3));
            });
        }

        [Fact]
        public void NodesOfOneMap_AreJoinedAtTheTileSearchsCost()
        {
            WithGraph(warps => warps, (_, maps, graph) =>
            {
                int cost = NodeAt(graph, Overworld, 177, 843).Edges.Single(edge => edge.ToNode == NodeAt(graph, Overworld, 187, 843)).Cost;

                Assert.Equal(new TileSearch(maps).ASearch(Overworld, 177, 843, 187, 843, new Capability(), 0, internalId: true)!.Cost, cost);
            });
        }

        [Fact]
        public void UnknownKind_IsListedAndLeftOut()
        {
            WithGraph(warps => WithBehaviour(warps, AssistantHouse2F, 6, 3, PalPark), (report, _, graph) =>
            {
                Assert.DoesNotContain(graph.GetNodesFromMap(AssistantHouse1F), node => (node.X, node.Y) == (9, 3));
                Assert.Contains("Left out, a kind with no seen landing at either end: 2", report);
                Assert.Contains("(424) (6, 3) 0x60 to T02R0201 (423) (9, 3) 0x5F", report);
            });
        }

        [Fact]
        public void WarpToItsOwnMap_IsListedAndLeftOut()
        {
            static int Moved(int map) => map == AssistantHouse2F ? AssistantHouse1F : map;

            WithGraph(warps => warps.ConvertAll(warp => warp with { Map = Moved(warp.Map), ToMap = Moved(warp.ToMap) }), (report, _, graph) =>
            {
                Assert.DoesNotContain(graph.GetNodesFromMap(AssistantHouse1F), node => (node.X, node.Y) == (9, 3));
                Assert.Contains("Left out, both ends on one map: 2", report);
                Assert.Contains("(423) (9, 3) 0x5F to T02R0201 (423) (6, 3) 0x5E", report);
            });
        }

        [Fact]
        public void BlockedLanding_IsListedAndLeftOut()
        {
            WithGraph(warps => WithBehaviour(warps, Sandgem, 177, 842, Escalator), (report, maps, graph) =>
            {
                Assert.Equal(Constant.MAP_Blocked, maps.GetMap(Overworld)[842, 178]);
                Assert.DoesNotContain(graph.GetNodesFromMap(PokemonCenter), node => (node.X, node.Y) == (8, 12));
                Assert.Contains("Left out, a warp tile or a landing is blocked: 2", report);
                Assert.Contains("(177, 842) 0x6A to T02PC0101 (420) (8, 12) 0x65", report);
            });
        }

        [Fact]
        public void WarpLeftOutByHand_IsListedWithItsReason()
        {
            var data = PokediamondReader.Read(Fixture) with { WarpsLeftOut = new() { [(Sandgem, 177, 842)] = "left out for the test" } };

            WithGraph(data, warps => warps, (report, _, graph) =>
            {
                Assert.DoesNotContain(graph.GetNodesFromMap(Overworld), node => (node.X, node.Y) == (177, 843));
                Assert.Contains("Left out, left out for the test: 2", report);
            });
        }

        [Fact]
        public void Warps_CarryTheTileAndTheDirection()
        {
            WithGraph(warps => warps, (_, maps, _) =>
            {
                Assert.Contains(new MapWarp(177, 842, PokemonCenter, 8, 12, Direction.None), maps.GetMap(Overworld).Events.Warps);
                Assert.Contains(new MapWarp(8, 12, Overworld, 177, 843, Direction.Down), maps.GetMap(PokemonCenter).Events.Warps);
                Assert.Contains(new MapWarp(2, 10, PokemonCenter2F, 3, 10, Direction.Left), maps.GetMap(PokemonCenter).Events.Warps);
                Assert.Contains(new MapWarp(9, 3, AssistantHouse2F, 6, 3, Direction.Left), maps.GetMap(AssistantHouse1F).Events.Warps);
                Assert.Contains(new MapWarp(6, 3, AssistantHouse1F, 9, 3, Direction.Right), maps.GetMap(AssistantHouse2F).Events.Warps);
            });
        }

        [Fact]
        public async Task CommittedData_JoinsRoute201ToTheSecondFloor()
        {
            var route = await Search(withMapsWithoutNodes: true).FindNodePath(Route201, 150, 844, PokemonCenter2F, 3, 10, new Capability(), 0);

            Assert.Equal(
                [(JubilifeArea, 150, 844), (JubilifeArea, 177, 843), (PokemonCenter, 8, 12), (PokemonCenter, 3, 10), (PokemonCenter2F, 3, 10)],
                route!.Select(point => (point.Node.MapId, point.Node.X, point.Node.Y)));
        }

        [Fact]
        public void CommittedData_HasOneWarpForEveryWarpEdge()
        {
            var maps = new MapService(Committed, withEvents: true);
            var graph = new GraphService(Committed, withMapsWithoutNodes: true);
            var botMapIds = Enumerable.Range(0, 559).Select(id => maps.GetMapLookup(id).BotMapId).Distinct();

            var warpEdges = botMapIds.SelectMany(id => graph.GetNodesFromMap(id, isInternalId: true))
                .SelectMany(node => node.Edges, (node, edge) => (From: node.MapId, To: edge.ToNode))
                .Where(edge => edge.From != edge.To.MapId)
                .ToList();

            Assert.Equal(782, warpEdges.Count);
            Assert.All(warpEdges, edge => Assert.Single(maps.GetMap(edge.From, internalId: true).Events.Warps,
                warp => (warp.Map, warp.ToX, warp.ToY) == (edge.To.MapId, edge.To.X, edge.To.Y)));
        }

        [Fact]
        public async Task CommittedData_MapWithoutANode_HasNoRoute()
        {
            Assert.Null(await Search(withMapsWithoutNodes: true).FindNodePath(CoronetMountainside, 12, 36, PokemonCenter, 8, 12, new Capability(), 0));
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                Search(withMapsWithoutNodes: false).FindNodePath(CoronetMountainside, 12, 36, PokemonCenter, 8, 12, new Capability(), 0));
        }

        [Theory]
        [InlineData(302, 681)]
        [InlineData(304, 577)]
        public async Task CommittedData_CyclingRoadsGatehouses_HaveNoWayToTheGroundBelow(int x, int y)
        {
            GraphSearch search = Search(withMapsWithoutNodes: true);

            Assert.Null(await search.FindNodePath(Route206, x, y, Route206, 310, 608, new Capability(), 0));
            Assert.Null(await search.FindNodePath(Route206, 310, 608, Route206, x, y, new Capability(), 0));
        }

        private static GraphSearch Search(bool withMapsWithoutNodes)
        {
            var maps = new MapService(Committed);
            return new GraphSearch(maps, new GraphService(Committed, withMapsWithoutNodes), new TileSearch(maps));
        }

        private static Node NodeAt(GraphService graph, int map, int x, int y) =>
            graph.GetNodesFromMap(map).Single(node => (node.X, node.Y) == (x, y));

        private static List<DpMapProcessor.Warp> WithBehaviour(List<DpMapProcessor.Warp> warps, int map, int x, int y, byte behaviour)
        {
            return warps.ConvertAll(warp => warp with
            {
                Behaviour = (warp.Map, warp.X, warp.Y) == (map, x, y) ? behaviour : warp.Behaviour,
                ToBehaviour = (warp.ToMap, warp.ToX, warp.ToY) == (map, x, y) ? behaviour : warp.ToBehaviour,
            });
        }

        private static void WithGraph(Func<List<DpMapProcessor.Warp>, List<DpMapProcessor.Warp>> change, Action<string, MapService, GraphService> check)
            => WithGraph(PokediamondReader.Read(Fixture), change, check);

        private static void WithGraph(DpMapProcessor.GameData data, Func<List<DpMapProcessor.Warp>, List<DpMapProcessor.Warp>> change, Action<string, MapService, GraphService> check)
        {
            string output = Path.Combine(Path.GetTempPath(), "dpgraph-" + Guid.NewGuid().ToString("N"));
            try
            {
                var processor = new DpMapProcessor(data, output);
                processor.Generate();
                string report = DpGraphProcessor.Write(output, change(processor.Warps()), data.WarpsLeftOut);
                check(report, new MapService(output, withEvents: true), new GraphService(output));
            }
            finally
            {
                Directory.Delete(output, recursive: true);
            }
        }
    }
}
