using Newtonsoft.Json.Linq;
using ShinyBotHunter.Generators.Milestones;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Tests
{
    public class HgssAnchorFinderTests
    {
        private static JObject Trainer(int movement, int facing, int sight)
            => JObject.Parse($$"""
                { "objects": [ { "type": 1, "movement": {{movement}}, "facingDirection": {{facing}}, "param0": {{sight}},
                                 "xRange": 0, "yRange": 0, "x": 5, "z": 5, "y": 0 } ] }
                """);

        [Fact]
        public void Unsafe_TrainerFacingRight_ExcludesItsSightLineOnly()
        {
            var tiles = HgssAnchorFinder.Unsafe(Trainer(movement: 17, facing: 3, sight: 3));

            Assert.Equal([(6, 5), (7, 5), (8, 5)], tiles.OrderBy(t => t.X));
        }

        [Fact]
        public void Unsafe_TurningTrainer_ExcludesAllFourDirections()
        {
            var tiles = HgssAnchorFinder.Unsafe(Trainer(movement: 2, facing: 0, sight: 2));

            Assert.Equal(new HashSet<(int X, int Y)> { (5, 4), (5, 3), (5, 6), (5, 7), (4, 5), (3, 5), (6, 5), (7, 5) }, tiles);
        }

        [Fact]
        public void Unsafe_Sign_ExcludesTheTileBelow()
        {
            var zoneEvent = JObject.Parse("""
                { "bgs": [ { "type": 1, "x": 4, "z": 4, "y": 0 }, { "type": 0, "x": 8, "z": 8, "y": 0 }, { "type": 2, "x": 9, "z": 9, "y": 0 } ] }
                """);

            var tiles = HgssAnchorFinder.Unsafe(zoneEvent);

            Assert.Equal([(4, 5)], tiles);
        }

        [Fact]
        public void Runs_FindsMaximalRunsBothWays()
        {
            // 5 x 3 with the middle tile (2, 1) missing.
            var tiles = new HashSet<(int X, int Y)>();
            for (int y = 0; y < 3; y++)
            {
                for (int x = 0; x < 5; x++)
                {
                    if ((x, y) != (2, 1))
                    {
                        tiles.Add((x, y));
                    }
                }
            }

            var runs = HgssAnchorFinder.Runs(tiles);

            Assert.Equal([(0, 0, 5), (0, 1, 2), (3, 1, 2), (0, 2, 5)], runs.Where(r => r.Horizontal).Select(r => (r.X, r.Y, r.Length)));
            Assert.Equal([(0, 0, 3), (1, 0, 3), (2, 0, 1), (3, 0, 3), (4, 0, 3), (2, 2, 1)], runs.Where(r => !r.Horizontal).Select(r => (r.X, r.Y, r.Length)));
        }

        [Fact]
        public void Stands_TreeOfTwoTiles_EveryFreeNeighbourFacingIt()
        {
            var tree = new HeadbuttTree(false, [[5, 5], [6, 5]]);
            var treeTiles = new HashSet<(int X, int Y)> { (5, 5), (6, 5) };

            var stands = HgssAnchorFinder.Stands(tree, treeTiles, (_, _) => true, (_, _) => true);

            Assert.Equal([(5, 6, Direction.Up), (5, 4, Direction.Down), (4, 5, Direction.Right), (6, 6, Direction.Up), (6, 4, Direction.Down), (7, 5, Direction.Left)], stands);
        }

        [Fact]
        public void Stands_OtherTreeTrainerSightAndUnblockedTile_LeftOut()
        {
            var tree = new HeadbuttTree(false, [[5, 5], [6, 5]]);
            // Another tree at (4, 5); a trainer at (6, 4) facing Left sees (5, 4); (6, 5) is open, so nothing faces it.
            var treeTiles = new HashSet<(int X, int Y)> { (5, 5), (6, 5), (4, 5) };
            var sight = HgssAnchorFinder.Unsafe(JObject.Parse("""
                { "objects": [ { "type": 1, "movement": 0, "facingDirection": 2, "param0": 1, "xRange": 0, "yRange": 0, "x": 6, "z": 4, "y": 0 } ] }
                """));

            var stands = HgssAnchorFinder.Stands(tree, treeTiles, (x, y) => (x, y) != (6, 5), (x, y) => !sight.Contains((x, y)));

            Assert.Equal([(5, 6, Direction.Up)], stands);
        }

        private static Map Pond(params (int X, int Y)[] water)
        {
            var map = new Map(5, 5);
            foreach (var (x, y) in water)
            {
                map[y, x] = Constant.MAP_Surf;
            }
            return map;
        }

        private static HashSet<(int X, int Y)> FloorOf(Map map)
            => Enumerable.Range(0, 25).Select(i => (X: i % 5, Y: i / 5)).Where(t => map[t.Y, t.X] == Constant.MAP_Free).ToHashSet();

        [Fact]
        public void Shores_FloorBesideWater_FacesIt()
        {
            var map = Pond((2, 2), (3, 3));

            var shores = HgssAnchorFinder.Shores(map, FloorOf(map));

            Assert.Equal([(2, 1, Direction.Down), (1, 2, Direction.Right), (3, 2, Direction.Down), (2, 3, Direction.Up), (4, 3, Direction.Left), (3, 4, Direction.Up)], shores);
        }

        [Fact]
        public void Shores_TrainerSightAndSign_LeftOut()
        {
            var map = Pond((2, 2));
            var tiles = FloorOf(map);
            tiles.ExceptWith(HgssAnchorFinder.Unsafe(JObject.Parse("""
                { "objects": [ { "type": 1, "movement": 0, "facingDirection": 3, "param0": 2, "xRange": 0, "yRange": 0, "x": 0, "z": 1, "y": 0 } ],
                  "bgs": [ { "type": 1, "x": 1, "z": 1, "y": 0 } ] }
                """)));

            var shores = HgssAnchorFinder.Shores(map, tiles);

            Assert.Equal([(3, 2, Direction.Left), (2, 3, Direction.Up)], shores);
        }

        private static Func<int, int, int, Capability, Task<int?>> Costs(Dictionary<int, int> noHm, Dictionary<int, int> hms)
            => (_, x, _, capability) => Task.FromResult((capability.CapabilityMask == 0 ? noHm : hms).TryGetValue(x, out int cost) ? cost : (int?)null);

        [Fact]
        public async Task BestShore_CheapestFloorBeforeCheaperGrass()
        {
            var best = await HgssAnchorFinder.BestShore([(1, 1, 0, Direction.Up), (1, 2, 0, Direction.Left), (1, 3, 0, Direction.Down)], [(1, 4, 0, Direction.Right)],
                Costs(new() { [1] = 30, [2] = 20, [3] = 20, [4] = 5 }, []));

            Assert.Equal((new Anchor(1, 2, 0, 0, 0), Direction.Left, "no HM"), best);
        }

        [Fact]
        public async Task BestShore_NoHmBeforeHms()
        {
            var best = await HgssAnchorFinder.BestShore([(1, 1, 0, Direction.Up), (1, 2, 0, Direction.Left)], [], Costs(new() { [1] = 30 }, new() { [1] = 30, [2] = 5 }));
            var onlyHms = await HgssAnchorFinder.BestShore([(1, 1, 0, Direction.Up), (1, 2, 0, Direction.Left)], [], Costs([], new() { [1] = 30, [2] = 5 }));

            Assert.Equal((new Anchor(1, 1, 0, 0, 0), Direction.Up, "no HM"), best);
            Assert.Equal((new Anchor(1, 2, 0, 0, 0), Direction.Left, "HMs"), onlyHms);
        }

        [Fact]
        public async Task BestShore_NoneReached_FirstFloorThenFirstGrass()
        {
            var unreached = Costs([], []);

            Assert.Equal((new Anchor(1, 1, 0, 0, 0), Direction.Up, "no walk check"),
                await HgssAnchorFinder.BestShore([(1, 1, 0, Direction.Up), (1, 2, 0, Direction.Left)], [(1, 4, 0, Direction.Right)], unreached));
            Assert.Equal((new Anchor(1, 4, 0, 0, 0), Direction.Right, "no walk check"),
                await HgssAnchorFinder.BestShore([], [(1, 4, 0, Direction.Right), (1, 5, 0, Direction.Down)], unreached));
            Assert.Null(await HgssAnchorFinder.BestShore([], [], unreached));
        }
    }
}
