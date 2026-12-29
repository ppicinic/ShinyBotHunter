namespace ShinyBotHunter.Pathfinding
{
    public class PathfindingService
    {
        private MapService mapService;
        private TileSearch tiles;
        private GraphSearch graph;
        private MacroWriter macros;
        public PathfindingService(MapService mapService, GraphService graphService, uint trainerX, uint trainerY, uint fieldSystem, int mapIdOffset, string hold = "")
        {
            this.mapService = mapService;
            tiles = new TileSearch(mapService);
            graph = new GraphSearch(mapService, graphService, tiles);
            macros = new MacroWriter(trainerX, trainerY, fieldSystem, mapIdOffset, hold);
        }

        public async Task<IEnumerable<NodePoint>?> FindClosestPokemonCenter(int mapId, int startX, int startY, Capability capability, byte facing)
        {
            return await graph.FindNodePath(mapId, startX, startY, capability, facing, (x) => x.Node.IsPokemonCenter);
        }

        public async Task<IEnumerable<NodePoint>?> FindNodePath(int startMapId, int startX, int startY, int destMapId, int destX, int destY, Capability capability, byte facing, bool startInternalId = false, bool endInternalId = false)
        {
            return await graph.FindNodePath(startMapId, startX, startY, destMapId, destX, destY, capability, facing, startInternalId, endInternalId);
        }

        public async Task<IEnumerable<NodePoint>?> FindNodePath(int mapId, int startX, int startY, Capability capability, byte facing, Func<NodePoint, bool> predicate)
        {
            return await graph.FindNodePath(mapId, startX, startY, capability, facing, predicate);
        }

        public string? Pathfind(int mapId, int startX, int startY, int destX, int destY, Capability capability, byte facing, int? destBotMapId = null, bool overshootFinalStep = false, IReadOnlyDictionary<(int X, int Y), int>? tilePenalties = null)
        {
            return PlanWalk(mapId, startX, startY, destX, destY, capability, facing, destBotMapId, overshootFinalStep, tilePenalties).Macro;
        }

        public (string? Macro, (int X, int Y, Direction Direction)? Tree) PlanWalk(int mapId, int startX, int startY, int destX, int destY, Capability capability, byte facing, int? destBotMapId = null, bool overshootFinalStep = false, IReadOnlyDictionary<(int X, int Y), int>? tilePenalties = null, (int X, int Y)? clearedTree = null, Direction arrow = Direction.None)
        {
            MapPoint? point = tiles.ASearch(mapId, startX, startY, destX, destY, capability, facing, tilePenalties: tilePenalties);
            if(point is null)
            {
                return (null, null);
            }
            if (arrow != Direction.None)
            {
                int right = arrow == Direction.Right ? 1 : arrow == Direction.Left ? -1 : 0;
                int down = arrow == Direction.Down ? 1 : arrow == Direction.Up ? -1 : 0;
                point = new MapPoint { X = destX + right, Y = destY + down, CameFrom = point };
            }
            var path = ReconstructPath(point);
            MapPoint? tree = path.FirstOrDefault(p => p.ActionNeeded == MoveAction.Cut && (p.X, p.Y) != clearedTree);
            if (tree is not null)
            {
                return (macros.CreateMacro(ReconstructPath(tree.CameFrom!)), (tree.X, tree.Y, tree.Direction));
            }
            // Through a warp, every game map id the destination may resolve to; the emulator stops when one goes live.
            IReadOnlyList<int>? destGameMapIds = destBotMapId.HasValue
                ? mapService.GetGameMapIds(destBotMapId.Value)
                : null;
            // A building exit warps on a step into the wall beyond its mat, not necessarily the way the route arrived.
            // A kind-2 door tile warps on a press into its wall while standing on it, never on the step onto it.
            Map map = mapService.GetMap(mapId);
            Direction? overshoot = arrow != Direction.None ? null
                : overshootFinalStep ? ExitDirection(map, destX, destY) ?? point.Direction
                : destGameMapIds is not null && map[destY, destX] == Constant.MAP_Portal2 ? ExitDirection(map, destX, destY)
                : null;
            return (macros.CreateMacro(path, destGameMapIds, overshoot), null);
        }

        // The direction from an exit tile into its one blocked or off-map neighbour; null when that is not exactly one.
        // In a run of kind-2 tiles only the two neighbours across the run count, not the wall closing the run's end.
        internal static Direction? ExitDirection(Map map, int x, int y)
        {
            bool OffMap(int nx, int ny) => ny < 0 || ny >= map.Height || nx < 0 || nx >= map.Width;
            bool Portal2(int nx, int ny) => !OffMap(nx, ny) && map[ny, nx] == Constant.MAP_Portal2;
            bool inVerticalRun = map[y, x] == Constant.MAP_Portal2 && (Portal2(x, y - 1) || Portal2(x, y + 1));
            bool inHorizontalRun = map[y, x] == Constant.MAP_Portal2 && (Portal2(x - 1, y) || Portal2(x + 1, y));
            (Direction Direction, int X, int Y)[] neighbours =
            [
                (Direction.Up, x, y - 1),
                (Direction.Down, x, y + 1),
                (Direction.Left, x - 1, y),
                (Direction.Right, x + 1, y),
            ];
            Direction[] walls = neighbours
                .Where(n => !(inVerticalRun && n.X == x) && !(inHorizontalRun && n.Y == y))
                .Where(n => OffMap(n.X, n.Y) || map[n.Y, n.X] == Constant.MAP_Blocked)
                .Select(n => n.Direction)
                .ToArray();
            return walls.Length == 1 ? walls[0] : null;
        }

        public (int X, int Y)? GetAdjacentPortalTarget(int mapId, int nodeX, int nodeY, int x, int y)
        {
            Map map = mapService.GetMap(mapId);
            (int X, int Y)[] candidates =
            [
                (nodeX,     nodeY - 1),
                (nodeX,     nodeY + 1),
                (nodeX - 1, nodeY),
                (nodeX + 1, nodeY),
            ];

            (int X, int Y)? best = null;
            int bestDist = int.MaxValue;

            foreach (var c in candidates)
            {
                if (c.Y < 0 || c.Y >= map.Height || c.X < 0 || c.X >= map.Width)
                    continue;
                byte tile = map[c.Y, c.X];
                if (tile != Constant.MAP_Portal1 && tile != Constant.MAP_Portal2)
                    continue;
                int dist = Math.Abs(c.X - x) + Math.Abs(c.Y - y);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = c;
                }
            }

            return best;
        }

        public MapPoint? ASearch(int mapId, int startX, int startY, int destX, int destY, Capability capability, byte facing, bool internalId = false, IReadOnlyDictionary<(int X, int Y), int>? tilePenalties = null)
        {
            return tiles.ASearch(mapId, startX, startY, destX, destY, capability, facing, internalId, tilePenalties);
        }

        private IEnumerable<MapPoint> ReconstructPath(MapPoint top)
        {
            LinkedList<MapPoint> path = new LinkedList<MapPoint>();
            MapPoint? current = top;
            while(current is not null)
            {
                path.AddFirst(current);
                current = current.CameFrom;
            }
            return path;
        }
    }
}
