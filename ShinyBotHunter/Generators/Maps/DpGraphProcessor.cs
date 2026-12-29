using Newtonsoft.Json;
using ShinyBotHunter.Pathfinding;
using System.IO.Compression;
using System.Text;
using Warp = ShinyBotHunter.Generators.Maps.DpMapProcessor.Warp;

namespace ShinyBotHunter.Generators.Maps
{
    public static class DpGraphProcessor
    {
        private const byte STAIRS_EAST = 0x5E;
        private const byte STAIRS_WEST = 0x5F;
        private const byte ENTRANCE_EAST = 0x62;
        private const byte ENTRANCE_WEST = 0x63;
        private const byte MAT = 0x65;
        private const byte WARP_PANEL = 0x67;
        private const byte DOOR = 0x69;
        private const byte ESCALATOR = 0x6A;
        private const byte STORE_ESCALATOR = 0x6B;
        private const byte EXIT_EAST = 0x6C;
        private const byte EXIT_WEST = 0x6D;
        private const byte EXIT_NORTH = 0x6E;
        private const byte EXIT_SOUTH = 0x6F;

        private const int Overworld = 0;
        private const int Route206 = 350;
        private const int WarpCost = 60;

        // Wayward Cave's mouth lies under the Cycling Road bridge; the map is flat, so its node would join the bridge to the ground.
        private static readonly (int Map, int X, int Y) MouthUnderTheBridge = (Route206, 299, 611);

        // Where the player stands after a warp onto the tile, as seen in the game; null for a kind not seen.
        internal static (int X, int Y)? Landing(Map map, int x, int y, byte behaviour) => behaviour switch
        {
            DOOR or EXIT_NORTH => (x, y + 1),
            ESCALATOR => (x + 1, y),
            STORE_ESCALATOR => map[y, x - 1] == Constant.MAP_Blocked ? (x + 1, y) : (x - 1, y),
            STAIRS_EAST or STAIRS_WEST or ENTRANCE_EAST or ENTRANCE_WEST or MAT or WARP_PANEL
                or EXIT_EAST or EXIT_WEST or EXIT_SOUTH => (x, y),
            _ => null,
        };

        private static Direction Arrow(byte behaviour) => behaviour switch
        {
            STAIRS_EAST or ENTRANCE_EAST or EXIT_EAST => Direction.Right,
            STAIRS_WEST or ENTRANCE_WEST or EXIT_WEST or ESCALATOR => Direction.Left,
            MAT or EXIT_SOUTH => Direction.Down,
            _ => Direction.None,
        };

        internal static string Write(string outputDir, IReadOnlyList<Warp> warps)
        {
            var maps = new MapService(outputDir);
            var all = warps.ToHashSet();
            var reasons = warps.ToLookup(warp => WhyLeftOut(maps, all, warp));
            var kept = reasons[null].ToList();
            var nodes = kept.Select((warp, id) =>
            {
                var (x, y) = Landing(maps.GetMap(warp.Map), warp.X, warp.Y, warp.Behaviour)!.Value;
                var lookup = maps.GetMapLookup(warp.Map);
                return new NodeData { Id = (short)id, MapId = (short)lookup.BotMapId, X = (short)x, Y = (short)y, IsPokemonCenter = lookup.InternalName.EndsWith("PC0101") };
            }).ToList();

            var nodeByWarp = kept.Zip(nodes).ToDictionary(pair => pair.First, pair => pair.Second);
            var edges = new List<EdgeData>();
            var events = nodes.Select(node => (int)node.MapId).Distinct().ToDictionary(id => id, _ => new MapEvents());
            foreach (var (warp, node) in nodeByWarp)
            {
                var to = nodeByWarp[Back(warp)];
                edges.Add(new EdgeData { FromNodeId = node.Id, ToNodeId = to.Id, Cost = WarpCost });
                events[node.MapId].Warps.Add(new MapWarp(warp.X, warp.Y, to.MapId, to.X, to.Y, Arrow(warp.Behaviour)));
            }

            var search = new TileSearch(maps);
            var notJoined = new List<string>();
            foreach (var map in nodes.GroupBy(node => node.MapId))
            {
                var pairs = map.SelectMany(from => map.Where(to => to != from).Select(to => (From: from, To: to))).ToList();
                var joined = pairs
                    .Select(pair => (pair.From, pair.To, Point: search.ASearch(map.Key, pair.From.X, pair.From.Y, pair.To.X, pair.To.Y, new Capability(), 0, internalId: true)))
                    .Where(pair => pair.Point is not null)
                    .Select(pair => new EdgeData { FromNodeId = pair.From.Id, ToNodeId = pair.To.Id, Cost = pair.Point!.Cost })
                    .ToList();
                edges.AddRange(joined);
                if (map.Key != Overworld && joined.Count < pairs.Count)
                {
                    notJoined.Add($"  {maps.GetMapLookup(map.Key).InternalName} ({map.Key}): {map.Count()} nodes, {joined.Count} of {pairs.Count} ways");
                }
            }

            GraphProcessor.WriteGraph(outputDir, nodes, edges);
            using (var writer = new StreamWriter(new GZipStream(File.Create(Path.Combine(outputDir, "events.json.gz")), CompressionLevel.SmallestSize)))
            {
                writer.Write(JsonConvert.SerializeObject(events));
            }

            var report = new StringBuilder();
            report.AppendLine($"Graph: {nodes.Count} nodes, {nodes.Count(node => node.IsPokemonCenter)} of them in a Pokemon Center, {edges.Count} edges, {kept.Count} of them across a warp");
            foreach (var reason in reasons.Where(reason => reason.Key is not null))
            {
                report.AppendLine($"Left out, {reason.Key}: {reason.Count()}");
                foreach (var warp in reason)
                {
                    report.AppendLine($"  {End(maps, warp.Map, warp.X, warp.Y, warp.Behaviour)} to {End(maps, warp.ToMap, warp.ToX, warp.ToY, warp.ToBehaviour)}");
                }
            }
            report.AppendLine($"Maps off the overworld whose nodes are not all joined on foot: {notJoined.Count}");
            notJoined.ForEach(line => report.AppendLine(line));
            return report.ToString();
        }

        private static string? WhyLeftOut(MapService maps, HashSet<Warp> all, Warp warp)
        {
            Map from = maps.GetMap(warp.Map);
            Map to = maps.GetMap(warp.ToMap);
            var landing = Landing(from, warp.X, warp.Y, warp.Behaviour);
            var toLanding = Landing(to, warp.ToX, warp.ToY, warp.ToBehaviour);
            if (landing is null || toLanding is null)
            {
                return "a kind with no seen landing at either end";
            }
            if (!all.Contains(Back(warp)))
            {
                return "the destination does not lead back";
            }
            if (from == to)
            {
                return "both ends on one map";
            }
            if ((warp.Map, warp.X, warp.Y) == MouthUnderTheBridge || (warp.ToMap, warp.ToX, warp.ToY) == MouthUnderTheBridge)
            {
                return "Wayward Cave's mouth, under the Cycling Road bridge";
            }
            bool blocked = from[warp.Y, warp.X] == Constant.MAP_Blocked || from[landing.Value.Y, landing.Value.X] == Constant.MAP_Blocked
                || to[warp.ToY, warp.ToX] == Constant.MAP_Blocked || to[toLanding.Value.Y, toLanding.Value.X] == Constant.MAP_Blocked;
            return blocked ? "a warp tile or a landing is blocked" : null;
        }

        private static Warp Back(Warp warp) => new(warp.ToMap, warp.ToX, warp.ToY, warp.ToBehaviour, warp.Map, warp.X, warp.Y, warp.Behaviour);

        private static string End(MapService maps, int map, int x, int y, byte behaviour) => $"{maps.GetMapLookup(map).InternalName} ({map}) ({x}, {y}) 0x{behaviour:X2}";
    }
}
