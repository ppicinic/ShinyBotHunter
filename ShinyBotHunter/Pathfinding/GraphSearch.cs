namespace ShinyBotHunter.Pathfinding
{
    public class GraphSearch
    {
        private MapService mapService;
        private GraphService graphService;
        private TileSearch tiles;
        public GraphSearch(MapService mapService, GraphService graphService, TileSearch tiles)
        {
            this.mapService = mapService;
            this.graphService = graphService;
            this.tiles = tiles;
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

            var nodePoint = Dijkstra(startNode, capability, (x) => x.Node.MapId == botMapId && x.Node.X == destX && x.Node.Y == destY, extraEdges);
            if(nodePoint is null)
            {
                return null;
            }
            return ReconstructPath(nodePoint);
        }

        public async Task<IEnumerable<NodePoint>?> FindNodePath(int mapId, int startX, int startY, Capability capability, byte facing, Func<NodePoint, bool> predicate)
        {
            Node start = await BuildBeginningNode(mapId, startX, startY, capability, facing);
            NodePoint? nodePoint = Dijkstra(start, capability, predicate);
            if (nodePoint is null)
            {
                return null;
            }
            return ReconstructPath(nodePoint);
        }

        internal static NodePoint? Dijkstra(Node startNode, Capability capability, Func<NodePoint, bool> predicate, Dictionary<int, Edge>? extraEdges = null)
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
                IEnumerable<NodePoint> nodePoints = GetNeighboringPoints(top, capability, extraEdges);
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

        private static IEnumerable<NodePoint> GetNeighboringPoints(NodePoint point, Capability capability, Dictionary<int, Edge> extraEdges)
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

        private static void AddEdge(Edge edge, Capability capability, Dictionary<int, NodePoint> edges, NodePoint point)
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

        private async Task<Dictionary<int, Edge>> BuildEndingNode(int mapId, int x, int y, Capability capability, byte facing, bool internalId = false)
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

        private async Task<Node> BuildBeginningNode(int mapId, int startX, int startY, Capability capability, byte facing, bool internalId = false)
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
    }
}
