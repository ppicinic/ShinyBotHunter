using Newtonsoft.Json.Linq;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using System.Text.RegularExpressions;

namespace ShinyBotHunter.Generators.Milestones
{
    // Anchor rule: docs/specs/hunt-plans-and-milestone-builder.md; HM fallback: docs/research/milestone-builder.md.
    // Trainer sight and signs are not in the map data, so they are read from the decomp's zone events.
    public class HgssAnchorFinder
    {
        private static readonly Direction[] AllDirections = [Direction.Up, Direction.Down, Direction.Left, Direction.Right];

        private readonly Dictionary<string, string> zoneEvents;
        private readonly MapService maps;
        private readonly PathfindingService pathfinding;
        private readonly ushort[,] owners;

        public HgssAnchorFinder(string decompDir, MapService maps, PathfindingService pathfinding, ushort[,] owners)
        {
            // NNN_<internal name>.json; NNN is the file's position, not the map id.
            zoneEvents = Directory.GetFiles(Path.Combine(decompDir, "files", "fielddata", "eventdata", "zone_event"), "*.json")
                .ToDictionary(path => Regex.Match(Path.GetFileName(path), @"^\d+_(.+)\.json$").Groups[1].Value);
            this.maps = maps;
            this.pathfinding = pathfinding;
            this.owners = owners;
        }

        public async Task<Anchor?> FindAsync(IReadOnlyList<(int Id, string Internal, bool Overworld)> milestoneMaps, byte kind)
        {
            var tiles = milestoneMaps.Select(m => (m.Id, Tiles(m.Id, m.Internal, m.Overworld, kind))).ToList();
            var first = kind == Constant.MAP_Surf ? new Capability { CanSurf = true } : new Capability();
            return await FindAsync(pathfinding, tiles, first) ?? await FindAsync(pathfinding, tiles, new Capability { CapabilityMask = 0xFF });
        }

        public async Task<(Anchor Anchor, Direction Facing, string Case)?> RodStandAsync(IReadOnlyList<(int Id, string Internal, bool Overworld)> milestoneMaps)
        {
            List<(int Map, int X, int Y, Direction Facing)> Stands(byte kind) => milestoneMaps
                .SelectMany(m => Shores(maps.GetMap(m.Id), Tiles(m.Id, m.Internal, m.Overworld, kind)).Select(s => (m.Id, s.X, s.Y, s.Facing))).ToList();
            return await BestShore(Stands(Constant.MAP_Free), Stands(Constant.MAP_Grass), (map, x, y, capability) => CenterCost(pathfinding, map, x, y, capability));
        }

        internal static List<(int X, int Y, Direction Facing)> Shores(Map map, IReadOnlySet<(int X, int Y)> tiles)
        {
            var shores = new List<(int X, int Y, Direction Facing)>();
            foreach (var (x, y) in tiles.OrderBy(t => t.Y).ThenBy(t => t.X))
            {
                foreach (var facing in AllDirections)
                {
                    var (stepX, stepY) = facing switch { Direction.Up => (0, -1), Direction.Down => (0, 1), Direction.Left => (-1, 0), _ => (1, 0) };
                    int waterX = x + stepX, waterY = y + stepY;
                    if (waterX >= 0 && waterY >= 0 && waterX < map.Width && waterY < map.Height && map[waterY, waterX] == Constant.MAP_Surf)
                    {
                        shores.Add((x, y, facing));
                        break;
                    }
                }
            }
            return shores;
        }

        internal static async Task<(Anchor Anchor, Direction Facing, string Case)?> BestShore(IReadOnlyList<(int Map, int X, int Y, Direction Facing)> floor,
            IReadOnlyList<(int Map, int X, int Y, Direction Facing)> grass, Func<int, int, int, Capability, Task<int?>> cost)
        {
            foreach (var (capability, name) in new[] { (new Capability(), "no HM"), (new Capability { CapabilityMask = 0xFF }, "HMs") })
            {
                foreach (var stands in new[] { floor, grass })
                {
                    (Anchor Anchor, Direction Facing, string Case)? best = null;
                    int bestCost = int.MaxValue;
                    foreach (var (map, x, y, facing) in stands)
                    {
                        int? found = await cost(map, x, y, capability);
                        if (found < bestCost)
                        {
                            best = (new Anchor(map, x, y, 0, 0), facing, name);
                            bestCost = found.Value;
                        }
                    }
                    if (best is not null)
                    {
                        return best;
                    }
                }
            }
            return floor.Concat(grass)
                .Select(s => ((Anchor Anchor, Direction Facing, string Case)?)(new Anchor(s.Map, s.X, s.Y, 0, 0), s.Facing, "no walk check")).FirstOrDefault();
        }

        // No HM fallback, and no stand on water, a Cut tile or a Rock Smash tile: headbutt while surfing is not run.
        public async Task<HeadbuttTree[]> StandAsync(HeadbuttTree[] trees, int id, string internalName, bool overworld)
        {
            var map = maps.GetMap(id);
            var excluded = Unsafe(JObject.Parse(File.ReadAllText(zoneEvents[internalName])));
            var treeTiles = trees.SelectMany(t => t.Tiles).Select(t => (t[0], t[1])).ToHashSet();
            bool InMap(int x, int y) => x >= 0 && y >= 0 && x < map.Width && y < map.Height;
            bool Blocked(int x, int y) => InMap(x, y) && map[y, x] == Constant.MAP_Blocked;
            bool Allowed(int x, int y) => InMap(x, y) && map[y, x] is Constant.MAP_Free or Constant.MAP_Grass
                && (!overworld || owners[y / HgssMilestoneProcessor.CellSize, x / HgssMilestoneProcessor.CellSize] == id)
                && !excluded.Contains((x, y));
            var costs = new Dictionary<(int X, int Y), int?>();
            var result = new HeadbuttTree[trees.Length];
            for (int i = 0; i < trees.Length; i++)
            {
                (int X, int Y, Direction Facing)? best = null;
                int bestCost = int.MaxValue;
                foreach (var stand in Stands(trees[i], treeTiles, Blocked, Allowed))
                {
                    if (!costs.TryGetValue((stand.X, stand.Y), out int? cost))
                    {
                        cost = costs[(stand.X, stand.Y)] = await CenterCost(pathfinding, id, stand.X, stand.Y, new Capability());
                    }
                    if (cost < bestCost)
                    {
                        best = stand;
                        bestCost = cost.Value;
                    }
                }
                result[i] = best is { } found
                    ? trees[i] with { Anchor = new Anchor(id, found.X, found.Y, 0, 0), Facing = found.Facing, Cost = bestCost }
                    : trees[i];
            }
            return result;
        }

        // Only beside a blocked tree tile, so the hunt's turn press toward it only turns.
        internal static List<(int X, int Y, Direction Facing)> Stands(HeadbuttTree tree, IReadOnlySet<(int X, int Y)> treeTiles,
            Func<int, int, bool> blocked, Func<int, int, bool> allowed)
        {
            var stands = new List<(int X, int Y, Direction Facing)>();
            foreach (var tile in tree.Tiles.Where(t => blocked(t[0], t[1])))
            {
                foreach (var facing in AllDirections)
                {
                    var (stepX, stepY) = facing switch { Direction.Up => (0, -1), Direction.Down => (0, 1), Direction.Left => (-1, 0), _ => (1, 0) };
                    int x = tile[0] - stepX, y = tile[1] - stepY;
                    if (!treeTiles.Contains((x, y)) && allowed(x, y))
                    {
                        stands.Add((x, y, facing));
                    }
                }
            }
            return stands;
        }

        // A trainer (object type other than 0) sees param0 tiles: along its facing for movement 0 and 14 to 17, else
        // all four ways from its xRange/yRange box. Beaten trainers count; a sign (bg type 1) opens on Up from below.
        internal static HashSet<(int X, int Y)> Unsafe(JObject zoneEvent)
        {
            var tiles = new HashSet<(int X, int Y)>();
            foreach (var trainer in zoneEvent["objects"]?.Where(o => (int)o["type"]! != 0) ?? [])
            {
                int x = (int)trainer["x"]!, y = (int)trainer["z"]!, sight = (int)trainer["param0"]!, movement = (int)trainer["movement"]!;
                bool fixedFacing = movement is 0 or (>= 14 and <= 17);
                Direction[] directions = fixedFacing ? [(Direction)(int)trainer["facingDirection"]!] : AllDirections;
                int xRange = fixedFacing ? 0 : (int)trainer["xRange"]!, yRange = fixedFacing ? 0 : (int)trainer["yRange"]!;
                for (int dy = -yRange; dy <= yRange; dy++)
                {
                    for (int dx = -xRange; dx <= xRange; dx++)
                    {
                        foreach (var direction in directions)
                        {
                            var (stepX, stepY) = direction switch { Direction.Up => (0, -1), Direction.Down => (0, 1), Direction.Left => (-1, 0), _ => (1, 0) };
                            for (int step = 1; step <= sight; step++)
                            {
                                tiles.Add((x + dx + stepX * step, y + dy + stepY * step));
                            }
                        }
                    }
                }
            }
            foreach (var sign in zoneEvent["bgs"]?.Where(b => (int)b["type"]! == 1) ?? [])
            {
                tiles.Add(((int)sign["x"]!, (int)sign["z"]! + 1));
            }
            return tiles;
        }

        internal static List<(int X, int Y, int Length, bool Horizontal)> Runs(HashSet<(int X, int Y)> tiles)
        {
            var runs = new List<(int X, int Y, int Length, bool Horizontal)>();
            foreach (var (x, y) in tiles.OrderBy(t => t.Y).ThenBy(t => t.X))
            {
                if (!tiles.Contains((x - 1, y)))
                {
                    int length = 1;
                    while (tiles.Contains((x + length, y)))
                    {
                        length++;
                    }
                    runs.Add((x, y, length, true));
                }
                if (!tiles.Contains((x, y - 1)))
                {
                    int length = 1;
                    while (tiles.Contains((x, y + length)))
                    {
                        length++;
                    }
                    runs.Add((x, y, length, false));
                }
            }
            return runs;
        }

        private HashSet<(int X, int Y)> Tiles(int id, string internalName, bool overworld, byte kind)
        {
            var map = maps.GetMap(id);
            var excluded = Unsafe(JObject.Parse(File.ReadAllText(zoneEvents[internalName])));
            var tiles = new HashSet<(int X, int Y)>();
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    if (map[y, x] == kind && (!overworld || owners[y / HgssMilestoneProcessor.CellSize, x / HgssMilestoneProcessor.CellSize] == id)
                        && !excluded.Contains((x, y)))
                    {
                        tiles.Add((x, y));
                    }
                }
            }
            return tiles;
        }

        internal static async Task<Anchor?> FindAsync(PathfindingService pathfinding, List<(int Map, HashSet<(int X, int Y)> Tiles)> tiles, Capability capability)
        {
            var runs = tiles.SelectMany(t => Runs(t.Tiles).Where(r => r.Length >= 3).Select(r => (t.Map, r.X, r.Y, r.Length, r.Horizontal)));
            // Tier 0 left-right of range 3 or more, 1 left-right of range 1 or 2, 2 and 3 the same for up-down.
            foreach (var tier in runs.GroupBy(r => (r.Horizontal ? 0 : 2) + (r.Length >= 7 ? 0 : 1)).OrderBy(g => g.Key))
            {
                Anchor? best = null;
                int bestNearest = int.MaxValue, bestLength = 0;
                foreach (var run in tier)
                {
                    int range = (run.Length - 1) / 2;
                    var anchor = run.Horizontal ? new Anchor(run.Map, run.X + range, run.Y, range, 0) : new Anchor(run.Map, run.X, run.Y + range, 0, range);
                    int? nearest = await CenterCost(pathfinding, anchor.Map, anchor.X, anchor.Y, capability);
                    if (nearest is null)
                    {
                        continue;
                    }
                    // The bot never stands on the other tiles to leave or return, so they are scored one way only.
                    for (int i = 0; i < run.Length; i++)
                    {
                        int x = run.Horizontal ? run.X + i : run.X, y = run.Horizontal ? run.Y : run.Y + i;
                        if ((x, y) != (anchor.X, anchor.Y)
                            && await pathfinding.FindClosestPokemonCenter(run.Map, x, y, capability, (byte)Direction.Down) is { } toCenter)
                        {
                            nearest = Math.Min(nearest.Value, toCenter.Last().Cost);
                        }
                    }
                    if (nearest < bestNearest || nearest == bestNearest && run.Length > bestLength)
                    {
                        best = anchor;
                        bestNearest = nearest.Value;
                        bestLength = run.Length;
                    }
                }
                if (best is not null)
                {
                    return best;
                }
            }
            return await Cheapest(pathfinding, tiles.SelectMany(t => t.Tiles.OrderBy(p => p.Y).ThenBy(p => p.X).Select(p => new Anchor(t.Map, p.X, p.Y, 0, 0))), capability);
        }

        private static async Task<Anchor?> Cheapest(PathfindingService pathfinding, IEnumerable<Anchor> anchors, Capability capability)
        {
            Anchor? best = null;
            int bestCost = int.MaxValue;
            foreach (var anchor in anchors)
            {
                int? cost = await CenterCost(pathfinding, anchor.Map, anchor.X, anchor.Y, capability);
                if (cost < bestCost)
                {
                    best = anchor;
                    bestCost = cost.Value;
                }
            }
            return best;
        }

        private static async Task<int?> CenterCost(PathfindingService pathfinding, int map, int x, int y, Capability capability)
        {
            var toCenter = await pathfinding.FindClosestPokemonCenter(map, x, y, capability, (byte)Direction.Down);
            if (toCenter is null)
            {
                return null;
            }
            var center = toCenter.Last();
            var back = await pathfinding.FindNodePath(center.Node.MapId, center.Node.X, center.Node.Y, map, x, y, capability, (byte)Direction.Down, startInternalId: true);
            return back is null ? null : center.Cost;
        }
    }
}
