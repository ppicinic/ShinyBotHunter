using System.Text;

namespace ShinyBotHunter.Pathfinding
{
    public class PathfindingService
    {
        private readonly string XAddr;
        private readonly string YAddr;
        private readonly uint MapAnchorAddr;
        private readonly uint MapNegOffset;
        private MapService mapService;
        private GraphService graphService;
        private TileSearch tiles;
        public PathfindingService(MapService mapService, GraphService graphService, uint trainerX, uint trainerY, uint fieldSystem, int mapIdOffset)
        {
            this.mapService = mapService;
            this.graphService = graphService;
            tiles = new TileSearch(mapService);
            XAddr = trainerX.ToString();
            YAddr = trainerY.ToString();
            MapAnchorAddr = fieldSystem;
            MapNegOffset = (uint)-mapIdOffset;
        }

        public async Task<IEnumerable<NodePoint>?> FindClosestPokemonCenter(int mapId, int startX, int startY, Capability capability, byte facing)
        {
            return await FindNodePath(mapId, startX, startY, capability, facing, (x) => x.Node.IsPokemonCenter);
        }

        public async Task<IEnumerable<NodePoint>?> FindNodePath(int startMapId, int startX, int startY, int destMapId, int destX, int destY, Capability capability, byte facing, bool startInternalId = false, bool endInternalId = false)
        {
            var firstNodeTask = BuildBeginningNode(startMapId, startX, startY, capability, facing, startInternalId);
            var endNodeTask = BuildEndingNode(destMapId, destX, destY, capability, 0, endInternalId);
            await Task.WhenAll(firstNodeTask, endNodeTask);
            var startNode = await firstNodeTask;
            var extraEdges = await endNodeTask;
            var botMapId = mapService.GetMapLookups(destMapId, endInternalId)[0].BotMapId;

            // The start node has edges only to graph nodes, so a same-map trip would detour through a load zone;
            // the direct walk is one more edge, so Dijkstra picks it on cost and falls back to the graph when blocked.
            if (startNode.MapId == botMapId && !extraEdges.ContainsKey(startNode.Id))
            {
                var direct = tiles.ASearch(startMapId, startX, startY, destX, destY, capability, facing, startInternalId);
                if (direct is not null)
                {
                    var lookup = mapService.GetMapLookups(destMapId, endInternalId)[0];
                    extraEdges.Add(startNode.Id, new Edge()
                    {
                        FromNodeId = startNode.Id,
                        ToNodeId = -2,
                        ToNode = new Node()
                        {
                            Id = -2,
                            MapId = botMapId,
                            IsPokemonCenter = lookup.InternalName.EndsWith("PC0101"),
                            X = destX,
                            Y = destY,
                        },
                        CapabilityMask = capability.CapabilityMask,
                        Cost = direct.Cost,
                    });
                }
            }

            var nodePoint = Djitriska(startNode, capability, (x) => x.Node.MapId == botMapId && x.Node.X == destX && x.Node.Y == destY, extraEdges);
            if(nodePoint is null)
            {
                return null;
            }
            return ReconstructPath(nodePoint);
        }

        public async Task<IEnumerable<NodePoint>?> FindNodePath(int mapId, int startX, int startY, Capability capability, byte facing, Func<NodePoint, bool> predicate)
        {
            Node start = await BuildBeginningNode(mapId, startX, startY, capability, facing);
            NodePoint? nodePoint = Djitriska(start, capability, predicate);
            if (nodePoint is null)
            {
                return null;
            }
            return ReconstructPath(nodePoint);
        }

        public NodePoint? Djitriska(Node startNode, Capability capability, Func<NodePoint, bool> predicate, Dictionary<int, Edge>? extraEdges = null)
        {
            if(extraEdges is null)
            {
                extraEdges = new Dictionary<int, Edge>();
            }
            PriorityQueue<NodePoint, int> queue = new PriorityQueue<NodePoint, int>();
            Dictionary<int, int> visited = new Dictionary<int, int>();
            visited.Add(startNode.Id, 0);
            queue.Enqueue(new NodePoint() { Node = startNode, Cost = 0 }, 0);
            while(queue.Count > 0)
            {
                NodePoint top = queue.Dequeue();
                if (predicate(top))
                {
                    return top;
                }
                IEnumerable<NodePoint> nodePoints = GetNeighoringPoints(top, capability, extraEdges);
                foreach (var nodePoint in nodePoints)
                {
                    if (!visited.ContainsKey(nodePoint.Node.Id))
                    {
                        visited.Add(nodePoint.Node.Id, nodePoint.Cost);
                        queue.Enqueue(nodePoint, nodePoint.Cost);
                    }
                    else if (nodePoint.Cost < visited[nodePoint.Node.Id])
                    {
                        visited[nodePoint.Node.Id] = nodePoint.Cost;
                        queue.Enqueue(nodePoint, nodePoint.Cost);
                    }
                }
            }
            return null;
        }

        private IEnumerable<NodePoint> GetNeighoringPoints(NodePoint point, Capability capability, Dictionary<int, Edge> extraEdges)
        {
            Dictionary<int, NodePoint> edges = new Dictionary<int, NodePoint>();
            foreach(var edge in point.Node.Edges)
            {
                AddEdge(edge, capability, edges, point);
            }
            if (extraEdges.ContainsKey(point.Node.Id))
            {
                AddEdge(extraEdges[point.Node.Id], capability, edges, point);
            }
            return edges.Values;
        }

        private void AddEdge(Edge edge, Capability capability, Dictionary<int, NodePoint> edges, NodePoint point)
        {
            if ((edge.CapabilityMask & ~capability.CapabilityMask) == 0)
            {
                if (!edges.ContainsKey(edge.ToNodeId))
                {
                    edges.Add(edge.ToNodeId, new NodePoint()
                    {
                        CameFrom = point,
                        Cost = edge.Cost + point.Cost,
                        Node = edge.ToNode
                    });
                }
                else if (edge.Cost < edges[edge.ToNodeId].Cost)
                {
                    edges[edge.ToNodeId] = new NodePoint()
                    {
                        CameFrom = point,
                        Cost = edge.Cost + point.Cost,
                        Node = edge.ToNode
                    };
                }
            }
        }

        public async Task<Dictionary<int, Edge>> BuildEndingNode(int mapId, int x, int y, Capability capability, byte facing, bool internalId = false)
        {
            List<Node> nodes = graphService.GetNodesFromMap(mapId, internalId);
            var lookup = mapService.GetMapLookups(mapId, internalId)[0];
            Node node = new Node()
            {
                Id = -2,
                MapId = lookup.BotMapId,
                IsPokemonCenter = lookup.InternalName.EndsWith("PC0101"),
                X = x,
                Y = y,
            };
            List<Task<Edge?>> tasks = new List<Task<Edge?>>();
            Dictionary<int, Edge> edges = new Dictionary<int, Edge>();
            foreach (var toNode in nodes)
            {
                tasks.Add(Task.Run(() =>
                {
                    var mapPoint = tiles.ASearch(mapId, toNode.X, toNode.Y, node.X, node.Y, capability, facing, internalId);
                    if (mapPoint is not null)
                    {
                        Edge edge = new Edge()
                        {
                            FromNodeId = toNode.Id,
                            ToNode = node,
                            ToNodeId = node.Id,
                            CapabilityMask = capability.CapabilityMask,
                            Cost = mapPoint.Cost
                        };
                        return edge;
                    }
                    return null;
                }));

            }
            await Task.WhenAll(tasks);
            foreach (var task in tasks)
            {
                var edge = await task;
                if (edge is not null)
                {
                    edges.Add(edge.FromNodeId, edge);
                }
            }
            return edges;
        }

        public async Task<Node> BuildBeginningNode(int mapId, int startX, int startY, Capability capability, byte facing, bool internalId = false)
        {
            List<Node> nodes = graphService.GetNodesFromMap(mapId, internalId);
            var lookup = mapService.GetMapLookups(mapId, internalId)[0];
            Node node = new Node()
            {
                Id = -1,
                MapId = lookup.BotMapId,
                IsPokemonCenter = lookup.InternalName.EndsWith("PC0101"),
                X = startX,
                Y = startY,
            };
            List<Task<Edge?>> tasks = new List<Task<Edge?>>();
            foreach (var toNode in nodes)
            {
                tasks.Add(Task.Run(() => 
                { 
                    var mapPoint = tiles.ASearch(mapId, node.X, node.Y, toNode.X, toNode.Y, capability, facing, internalId);
                    if (mapPoint is not null)
                    {
                        Edge edge = new Edge()
                        {
                            FromNodeId = node.Id,
                            ToNode = toNode,
                            ToNodeId = toNode.Id,
                            CapabilityMask = capability.CapabilityMask,
                            Cost = mapPoint.Cost
                        };
                        return edge;
                    }
                    return null;
                }));
                
            }
            await Task.WhenAll(tasks);
            foreach(var task in tasks)
            {
                var edge = await task;
                if(edge is not null) 
                { 
                    node.Edges.Add(edge);
                }
            }
            return node;
        }

        public string? Pathfind(int mapId, int startX, int startY, int destX, int destY, Capability capability, byte facing, int? destBotMapId = null, bool overshootFinalStep = false, IReadOnlyDictionary<(int X, int Y), int>? tilePenalties = null)
        {
            MapPoint? point = tiles.ASearch(mapId, startX, startY, destX, destY, capability, facing, tilePenalties: tilePenalties);
            if(point is null)
            {
                return null;
            }
            var path = ReconstructPath(point);
            // Through a warp, every game map id the destination may resolve to; the emulator stops when one goes live.
            IReadOnlyList<int>? destGameMapIds = destBotMapId.HasValue
                ? mapService.GetGameMapIds(destBotMapId.Value)
                : null;
            // A building exit warps on a step into the wall beyond its mat, not necessarily the way the route arrived.
            // A kind-2 door tile warps on a press into its wall while standing on it, never on the step onto it.
            Map map = mapService.GetMap(mapId);
            Direction? overshoot = overshootFinalStep ? ExitDirection(map, destX, destY) ?? point.Direction
                : destGameMapIds is not null && map[destY, destX] == Constant.MAP_Portal2 ? ExitDirection(map, destX, destY)
                : null;
            return CreateMacro(path, destGameMapIds, overshoot);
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

        private string FormatMove(string direction, int val, string addr, IReadOnlyList<int>? destGameMapIds)
        {
            if (destGameMapIds is not null && destGameMapIds.Count > 0)
                return $"M.{direction}.{val}.{addr}.{MapAnchorAddr}.{MapNegOffset}." + string.Join(".", destGameMapIds);
            return $"M.{direction}.{val}.{addr}";
        }

        public string? CreateMacro(IEnumerable<MapPoint> mapPoints, IReadOnlyList<int>? destGameMapIds = null, Direction? overshoot = null)
        {
            if(mapPoints.Count() < 2)
            {
                return null;
            }
            bool initialStrength = false;
            StringBuilder sb = new StringBuilder();
            var enumerator = mapPoints.GetEnumerator();
            int curX = -1;
            int curY = -1;
            Direction direction = Direction.None;
            MoveAction moveAction = MoveAction.None;
            if (!enumerator.MoveNext())
            {
                return "";
            }
            curX = enumerator.Current.X;
            curY = enumerator.Current.Y;
            int startX = curX;
            int startY = curY;
            direction = enumerator.Current.Direction;
            moveAction = enumerator.Current.ActionNeeded;
            bool first = true;
            while (enumerator.MoveNext())
            {
                if(enumerator.Current.ActionNeeded == MoveAction.Strength)
                {
                    if (first)
                    {
                        first = false;
                    }
                    else
                    {
                        sb.Append(";");
                    }
                    if (!(startX == curX && startY == curY))
                    {
                        string directionAddr = direction == Direction.Up || direction == Direction.Down ? YAddr : XAddr;
                        int val = direction == Direction.Up || direction == Direction.Down ? curY : curX;
                        sb.Append(FormatMove(direction.ToString(), val, directionAddr, null) + ";");
                        startX = curX;
                        startY = curY;
                    }
                    if (enumerator.Current.Direction != direction)
                    {
                        sb.Append($"T.{enumerator.Current.Direction};");
                    }
                    if (!initialStrength)
                    {
                        initialStrength = true;
                        sb.Append("T.A;W.70;T.A;W.60;T.A;W.70;T.A;W.195;T.A;W.5;");
                    }
                    sb.Append($"T.{enumerator.Current.Direction.ToString()}");
                }
                if (enumerator.Current.ActionNeeded == MoveAction.Whirlpool)
                {
                    if (first)
                    {
                        first = false;
                    }
                    else
                    {
                        sb.Append(";");
                    }
                    if (!(startX == curX && startY == curY))
                    {
                        string directionAddr = direction == Direction.Up || direction == Direction.Down ? YAddr : XAddr;
                        int val = direction == Direction.Up || direction == Direction.Down ? curY : curX;
                        sb.Append(FormatMove(direction.ToString(), val, directionAddr, null) + ";");
                        startX = curX;
                        startY = curY;
                    }
                    if (enumerator.Current.Direction != direction)
                    {
                        sb.Append($"T.{enumerator.Current.Direction};");
                    }
                    sb.Append("W.5;T.A;W.100;T.A;W.70;T.A;W.5");
                    curX = enumerator.Current.X;
                    curY = enumerator.Current.Y;
                    direction = enumerator.Current.Direction;
                    enumerator.MoveNext();
                }
                if (enumerator.Current.ActionNeeded == MoveAction.Waterfall)
                {

                    if (!(startX == curX && startY == curY))
                    {
                        if (first)
                        {
                            first = false;
                        }
                        else
                        {
                            sb.Append(";");
                        }
                        string directionAddr = direction == Direction.Up || direction == Direction.Down ? YAddr : XAddr;
                        int val = direction == Direction.Up || direction == Direction.Down ? curY : curX;
                        sb.Append(FormatMove(direction.ToString(), val, directionAddr, null));
                        startX = curX;
                        startY = curY;
                    }
                    if (enumerator.Current.Direction == Direction.Up)
                    {
                        if (first)
                        {
                            first = false;
                        }
                        else
                        {
                            sb.Append(";");
                        }
                        if (enumerator.Current.Direction != direction)
                        {
                            sb.Append($"T.{enumerator.Current.Direction};");
                        }
                        sb.Append("W.5;T.A;W.100;T.A;W.75;T.A;W.5");
                        curX = enumerator.Current.X;
                        curY = enumerator.Current.Y;
                        direction = enumerator.Current.Direction;
                        enumerator.MoveNext();
                    }
                }
                if (enumerator.Current.ActionNeeded == MoveAction.RockSmash)
                {
                    if (first)
                    {
                        first = false;
                    }
                    else
                    {
                        sb.Append(";");
                    }
                    if (!(startX == curX && startY == curY))
                    {
                        string directionAddr = direction == Direction.Up || direction == Direction.Down ? YAddr : XAddr;
                        int val = direction == Direction.Up || direction == Direction.Down ? curY : curX;
                        sb.Append(FormatMove(direction.ToString(), val, directionAddr, null) + ";");
                        startX = curX;
                        startY = curY;
                    }
                    if (enumerator.Current.Direction != direction)
                    {
                        sb.Append($"T.{enumerator.Current.Direction};");
                    }
                    sb.Append("W.5;T.A;W.100;T.A;W.70;T.A;W.350;T.A;W.210;T.A;W.5");
                }
                if (enumerator.Current.ActionNeeded == MoveAction.Cut)
                {
                    if (first)
                    {
                        first = false;
                    }
                    else
                    {
                        sb.Append(";");
                    }
                    if (!(startX == curX && startY == curY))
                    {
                        string directionAddr = direction == Direction.Up || direction == Direction.Down ? YAddr : XAddr;
                        int val = direction == Direction.Up || direction == Direction.Down ? curY : curX;
                        sb.Append(FormatMove(direction.ToString(), val, directionAddr, null) + ";");
                    }
                    if (enumerator.Current.Direction != direction)
                    {
                        sb.Append($"T.{enumerator.Current.Direction};");
                    }
                    sb.Append("W.5;T.A;W.100;T.A;W.65;T.A;W.5");
                }
                if(enumerator.Current.ActionNeeded == MoveAction.Surf && (moveAction != MoveAction.Surf && moveAction != MoveAction.Waterfall && moveAction != MoveAction.Whirlpool))
                {
                    if (first)
                    {
                        first = false;
                    }
                    else
                    {
                        sb.Append(";");
                    }
                    if (!(startX == curX && startY == curY))
                    {
                        string directionAddr = direction == Direction.Up || direction == Direction.Down ? YAddr : XAddr;
                        int val = direction == Direction.Up || direction == Direction.Down ? curY : curX;
                        sb.Append(FormatMove(direction.ToString(), val, directionAddr, null) + ";");
                        startX = curX;
                        startY = curY;
                    }
                    if (enumerator.Current.Direction != direction)
                    {
                        sb.Append($"T.{enumerator.Current.Direction};");
                    }
                    direction = enumerator.Current.Direction;
                    moveAction = MoveAction.Surf;
                    sb.Append($"W.5;T.A;W.90;T.A;W.65;T.A");
                    curX = enumerator.Current.X;
                    curY = enumerator.Current.Y;
                    enumerator.MoveNext();
                }
                if (enumerator.Current.Direction != direction)
                {
                    
                    string directionAddr = direction == Direction.Up || direction == Direction.Down ? YAddr : XAddr;
                    int val = direction == Direction.Up || direction == Direction.Down ? curY : curX;
                    if (!(startX == curX && startY == curY))
                    {
                        if (first)
                        {
                            first = false;
                        }
                        else
                        {
                            sb.Append(";");
                        }
                        sb.Append(FormatMove(direction.ToString(), val, directionAddr, null));
                        startX = curX;
                        startY = curY;
                    }

                    curX = enumerator.Current.X;
                    curY = enumerator.Current.Y;
                    direction = enumerator.Current.Direction;
                    moveAction = enumerator.Current.ActionNeeded;
                }
                else
                {
                    curX = enumerator.Current.X;
                    curY = enumerator.Current.Y;
                    moveAction = enumerator.Current.ActionNeeded;
                }
            }
            string directionAddr2 = direction == Direction.Up || direction == Direction.Down ? YAddr : XAddr;
            int val2 = direction == Direction.Up || direction == Direction.Down ? curY : curX;
            if (overshoot is not null && overshoot != direction)
            {
                // The final step runs sideways to the overshoot: finish it, then step in the overshoot's direction.
                if (!first)
                {
                    sb.Append(";");
                }
                sb.Append(FormatMove(direction.ToString(), val2, directionAddr2, null));
                first = false;
                direction = overshoot.Value;
                directionAddr2 = direction == Direction.Up || direction == Direction.Down ? YAddr : XAddr;
                val2 = direction == Direction.Up || direction == Direction.Down ? curY : curX;
            }
            if (overshoot is not null)
                val2 += (direction == Direction.Down || direction == Direction.Right) ? 1 : -1;
            if (!first)
            {
                sb.Append(";");
            }
            sb.Append(FormatMove(direction.ToString(), val2, directionAddr2, destGameMapIds));
            if (sb.Length == 0)
            {
                return null;
            }
            return sb.ToString();
        }

        private IEnumerable<NodePoint> ReconstructPath(NodePoint top)
        {
            LinkedList<NodePoint> path = new LinkedList<NodePoint>();
            NodePoint? current = top;
            while (current is not null)
            {
                path.AddFirst(current);
                current = current.CameFrom;
            }
            return path;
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
