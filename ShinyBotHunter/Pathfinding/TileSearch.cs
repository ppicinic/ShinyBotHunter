namespace ShinyBotHunter.Pathfinding
{
    public class TileSearch
    {
        private MapService mapService;
        public TileSearch(MapService mapService)
        {
            this.mapService = mapService;
        }

        public MapPoint? ASearch(int mapId, int startX, int startY, int destX, int destY, Capability capability, byte facing, bool internalId = false, IReadOnlyDictionary<(int X, int Y), int>? tilePenalties = null)
        {
            Map map = mapService.GetMap(mapId, internalId);
            Dictionary<PlayerState, int> visited = new Dictionary<PlayerState, int>();
            var initBoulderState = CreateBoulderState(map.Boulders);
            visited.Add(new PlayerState(startX, startY, map[startY, startX] == Constant.MAP_Surf ? MoveAction.Surf : MoveAction.None, initBoulderState), 0);
            PriorityQueue<MapPoint, int> queue = new PriorityQueue<MapPoint, int>();
            Direction startDirection = (Direction)facing;
            queue.Enqueue(new MapPoint(startDirection)
            {
                X = startX,
                Y = startY,
                Cost = 0,
                ActionNeeded = map[startY,startX] == Constant.MAP_Surf ? MoveAction.Surf : MoveAction.None,
                BoulderState = initBoulderState,
            }, Math.Abs(destY - startY) + Math.Abs(destX - startX));
            while(queue.Count > 0)
            {
                MapPoint top = queue.Dequeue();
                if(top.X == destX && top.Y == destY)
                {
                    return top;

                }
                var points = GetNeighboringMapPoints(map, top, capability, tilePenalties);
                foreach(var point in points)
                {
                    var state = point.PlayerState;
                    if (!visited.ContainsKey(state)){
                        visited.Add(state, point.Cost);
                        queue.Enqueue(point, point.Cost + Math.Abs(destY - point.Y) + Math.Abs(destX - point.X));
                    }
                    else if (point.Cost < visited[state])
                    {
                        visited[state] = point.Cost;
                        queue.Enqueue(point, point.Cost + Math.Abs(destY - point.Y) + Math.Abs(destX - point.X));
                    }
                }
            }

            return null;
        }

        private BoulderState[] CreateBoulderState(BoulderData[] boulders)
        {
            BoulderState[] state = new BoulderState[boulders.Length];
            for(int i = 0; i < boulders.Length; i++)
            {
                state[i] = new BoulderState(boulders[i].X, boulders[i].Y);
            }
            return state;
        }

        private static int Penalty(IReadOnlyDictionary<(int X, int Y), int>? tilePenalties, int x, int y)
        {
            if (tilePenalties is null)
            {
                return 0;
            }
            return tilePenalties.TryGetValue((x, y), out int penalty) ? penalty : 0;
        }

        private List<MapPoint> GetNeighboringMapPoints(Map map, MapPoint top, Capability capability, IReadOnlyDictionary<(int X, int Y), int>? tilePenalties)
        {
            List<MapPoint> neighbors = new List<MapPoint>();
            if(top.ActionNeeded == MoveAction.Portal)
            {
                return neighbors;
            }
            MapPoint? left = GetNeighboringMapPoint(top.X - 1, top.Y, top, map, capability, tilePenalties);
            if(left is not null)
            {
                neighbors.Add(left);
            }
            MapPoint? right = GetNeighboringMapPoint(top.X + 1, top.Y, top, map, capability, tilePenalties);
            if (right is not null)
            {
                neighbors.Add(right);
            }
            MapPoint? up = GetNeighboringMapPoint(top.X, top.Y - 1, top, map, capability, tilePenalties);
            if (up is not null)
            {
                neighbors.Add(up);
            }
            MapPoint? down = GetNeighboringMapPoint(top.X, top.Y + 1, top, map, capability, tilePenalties);
            if (down is not null)
            {
                neighbors.Add(down);
            }
            return neighbors;
        }

        private MapPoint? GetNeighboringMapPoint(int x, int y, MapPoint top, Map map, Capability capability, IReadOnlyDictionary<(int X, int Y), int>? tilePenalties)
        {
            

            if (x < 0 || x >= map.Width || y < 0 || y >= map.Height)
            {
                return null;
            }
            byte tile = map[y, x];
            if (tile == 0x80)
            {
                return null;
            }
            MapPoint point = new MapPoint()
            {
                X = x,
                Y = y,
                CameFrom = top,
                // A tile the bot got stuck on (pressing into a sign) becomes expensive, not forbidden:
                // A* routes around it when there is an alternative and still uses it when there is not.
                Cost = top.Cost + Penalty(tilePenalties, x, y),
                BoulderState = top.BoulderState,
                InitialStrength = top.InitialStrength,
            };
            int thisCostFactor = 1;
            if (top.Direction != Direction.None && point.Direction != top.Direction)
            {
                thisCostFactor = 2;
            }
            BoulderState? boulder = null;
            foreach (var b in top.BoulderState)
            {
                if (point.X == b.X && point.Y == b.Y)
                {
                    boulder = b;
                }
            }
            if (boulder is not null)
            {
                if (capability.CanStrength)
                {
                    int pushY = point.Direction == Direction.Up ? point.Y - 1 : point.Direction == Direction.Down ? point.Y + 1 : point.Y;
                    int pushX = point.Direction == Direction.Left ? point.X - 1 : point.Direction == Direction.Right ? point.X + 1 : point.X;
                    if (top.Direction == Direction.None)
                    {
                        return null;
                    }
                    if (map[pushY, pushX] == Constant.MAP_Free)
                    {
                        int boulderX = point.X;
                        int boulderY = point.Y;
                        point.X = top.X;
                        point.Y = top.Y;
                        point.Cost += 10 + (point.InitialStrength ? 30 : 0);
                        point.PushBoulder(boulderX, boulderY, pushX, pushY);
                        point.InitialStrength = true;
                        point.ActionNeeded = MoveAction.Strength;
                        return point;
                    }
                    else
                    {
                        return null;
                    }
                }
                else
                {
                    return null;
                }
            }
            else if (tile == Constant.MAP_Free || tile == Constant.MAP_CaveFloor)
            {
                if (top.ActionNeeded == MoveAction.Bridge && map[top.Y, top.X] != Constant.MAP_BridgeStart)
                {
                    return null;
                }
                point.Cost += 1 * thisCostFactor;
                return point;
            }
            else if (tile == Constant.MAP_Portal1 || tile == Constant.MAP_Portal2)
            {
                point.Cost += 1 * thisCostFactor;
                point.ActionNeeded = MoveAction.Portal;
                return point;
            }
            else if(tile == Constant.MAP_LeftLedge)
            {
                if(top.X > x)
                {
                    return GetNeighboringMapPoint(x - 1, y, top, map, capability, tilePenalties);
                }
                return null;
            }
            else if(tile == Constant.MAP_RightLedge)
            {
                if(top.X < x)
                {
                    return GetNeighboringMapPoint(x + 1, y, top, map, capability, tilePenalties);
                }
                return null;
            }
            else if(tile == Constant.MAP_DownLedge)
            {
                if(top.Y < y)
                {
                    return GetNeighboringMapPoint(x, y + 1, top, map, capability, tilePenalties);
                }
            }
            else if(tile == Constant.MAP_Grass)
            {
                point.Cost += 3 * thisCostFactor;
                return point;
            }
            else if(tile == Constant.MAP_WalkingTrainer)
            {
                if(point.CameFrom.ActionNeeded == MoveAction.Bridge)
                {
                    point.ActionNeeded = MoveAction.Bridge;
                }
                else if(point.CameFrom.ActionNeeded == MoveAction.Surf)
                {
                    thisCostFactor *= 3;
                    point.ActionNeeded = MoveAction.Surf;
                }
                point.Cost += 10 * thisCostFactor;
                return point;
            }
            else if(tile == Constant.MAP_Surf)
            {
                if (capability.CanSurf && point.CameFrom.ActionNeeded != MoveAction.Bridge)
                {
                    if(point.CameFrom.ActionNeeded == MoveAction.Surf) 
                    {
                        point.Cost += 3 * thisCostFactor;
                    }
                    else
                    {
                        point.Cost += 10 * thisCostFactor;
                    }
                    point.ActionNeeded = MoveAction.Surf;
                    return point;
                }
                return null;
            }
            else if(tile == Constant.MAP_Cut)
            {
                if (capability.CanCut)
                {
                    point.Cost += 10 * thisCostFactor;
                    point.ActionNeeded = MoveAction.Cut;
                    return point;
                }
                return null;
            }
            else if(tile == Constant.MAP_RockSmash)
            {
                if (capability.CanRockSmash)
                {
                    point.Cost += 30 * thisCostFactor;
                    point.ActionNeeded = MoveAction.RockSmash;
                    return point;
                }
            }
            else if (tile == Constant.MAP_BridgeStart || tile == Constant.MAP_BridgeMiddle && point.CameFrom.ActionNeeded != MoveAction.Surf)
            {
                if (map[top.Y, top.X] == Constant.MAP_Bridge && top.ActionNeeded != MoveAction.Bridge)
                {
                    return null; // on a bridge tile but not on the bridge: underneath it
                }
                point.ActionNeeded = MoveAction.Bridge;
                return point;
            }
            else if(tile == Constant.MAP_Bridge)
            {
                if (point.CameFrom.ActionNeeded == MoveAction.Bridge)
                {
                    point.ActionNeeded = MoveAction.Bridge;
                    point.Cost += 1 * thisCostFactor;
                    return point;
                }
                else if (point.CameFrom.ActionNeeded == MoveAction.Surf)
                {
                    point.ActionNeeded = MoveAction.Surf;
                    point.Cost += 3 * thisCostFactor;
                    return point;
                }
                else if(top.ActionNeeded == MoveAction.None)
                {
                    point.Cost += 3 * thisCostFactor;
                    return point;
                }
                else
                {
                    throw new Exception("Somehow we are on a bridge without already being on the bridge or surfing/walking under it");
                }
            }
            else if(tile == Constant.MAP_Waterfall)
            {
                if (!capability.CanWaterfall) 
                {
                    return null;
                }
                if(point.Direction == Direction.Left || point.Direction == Direction.Right)
                {
                    point.Cost += 1 * thisCostFactor;
                    return point;
                }
                int newY = point.Direction == Direction.Up ? point.Y - 1 : point.Direction == Direction.Down ? point.Y + 1 : point.Y;
                int newX = point.Direction == Direction.Left ? point.X - 1 : point.Direction == Direction.Right ? point.X + 1 : point.X;
                var newPoint = GetNeighboringMapPoint(newX, newY, top, map, capability, tilePenalties);
                if(newPoint is null)
                {
                    return null;
                }
                newPoint.Cost += 10;
                newPoint.ActionNeeded = MoveAction.Waterfall;
                return newPoint;
            }
            else if (tile == Constant.MAP_Whirlpool)
            {
                if (!capability.CanWhirlpool)
                {
                    return null;
                }
                if(point.CameFrom.ActionNeeded != MoveAction.Surf && point.CameFrom.ActionNeeded != MoveAction.Whirlpool)
                {
                    return null;
                }
                int newY = point.Direction == Direction.Up ? point.Y - 1 : point.Direction == Direction.Down ? point.Y + 1 : point.Y;
                int newX = point.Direction == Direction.Left ? point.X - 1 : point.Direction == Direction.Right ? point.X + 1 : point.X;
                var newPoint = GetNeighboringMapPoint(newX, newY, top, map, capability, tilePenalties);
                if (newPoint is null)
                {
                    return null;
                }
                newPoint.Cost += 10;
                newPoint.ActionNeeded = MoveAction.Whirlpool;
                return newPoint;
            }
            return null;
        }
    }
}
