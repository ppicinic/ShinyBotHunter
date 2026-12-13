using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Service.Pointers;
using ShinyBotHunter.Util;
using System.Buffers.Binary;

namespace ShinyBotHunter.Pathfinding
{
    // Segments: each M macro with the map and tile the player is on once the field is free after it; for a segment that
    // waits for a door tile's coordinate that is the warp's landing, not the tile waited for.
    public sealed record Route(
        int Cost,
        IReadOnlyList<(int Map, int X, int Y, Direction Direction, MoveAction Action)> Steps,
        IReadOnlyList<(string Macro, int Map, int X, int Y)> Segments,
        IReadOnlyList<(int Map, int X, int Y)> LiveTriggers);

    // Separate from HGSS's search because the cross-map state and edges fit neither its per-map A* nor its graph. Rules and costs:
    // docs/research/rs-navigation-and-training.md, "The generated data", "HMs in the data and the search", "Search and macros".
    public sealed class RouteSearch
    {
        private static readonly Direction[] Directions = [Direction.Up, Direction.Down, Direction.Left, Direction.Right];

        private readonly MapService maps;
        private readonly IPointerService addresses;
        private readonly GameFlavor flavor;

        // Boulders: empty while the map's boulders stand where the data puts them, else two chars (x, y) per boulder in data order.
        private readonly record struct State(int Map, int X, int Y, int Elevation, bool Surfing, string Boulders);

        private sealed record Node(State State, int Cost, Direction Direction, MoveAction Action, bool LiveTrigger, Node? Parent);

        public RouteSearch(MapService maps, IPointerService addresses, GameFlavor flavor)
        {
            this.maps = maps;
            this.addresses = addresses;
            this.flavor = flavor;
        }

        // flags and vars: the save's flag and variable blocks exactly as read. isGoal is checked as a tile leaves the queue, so the first goal is the cheapest.
        public Route? Find(int map, int x, int y, int elevation, Func<int, int, int, bool> isGoal, byte[] flags, byte[] vars, Capability capability)
        {
            // No facing input, so the first step never turns (the spike's prototype, as walked on the emulator).
            Node start = new(new State(map, x, y, elevation, maps.GetMap(map, true)[y, x] == Constant.MAP_Surf, ""), 0, Direction.None, MoveAction.None, false, null);
            Dictionary<State, int> best = new() { [start.State] = 0 };
            // Ties break on (cost, map, x, y, elevation), the prototype's order, so the search finds the route it walked.
            PriorityQueue<Node, (int, int, int, int, int)> queue = new();
            queue.Enqueue(start, (0, map, x, y, elevation));
            while (queue.TryDequeue(out Node? node, out _))
            {
                State state = node.State;
                if (node.Cost > best[state])
                {
                    continue;
                }
                if (isGoal(state.Map, state.X, state.Y))
                {
                    return ToRoute(node);
                }
                foreach (Node next in Neighbours(node, flags, vars, capability))
                {
                    if (!best.TryGetValue(next.State, out int known) || next.Cost < known)
                    {
                        best[next.State] = next.Cost;
                        queue.Enqueue(next, (next.Cost, next.State.Map, next.State.X, next.State.Y, next.State.Elevation));
                    }
                }
            }
            return null;
        }

        private IEnumerable<Node> Neighbours(Node node, byte[] flags, byte[] vars, Capability capability)
        {
            State state = node.State;
            Map map = maps.GetMap(state.Map, true);
            MapWarp? standingOn = map[state.Y, state.X] == Constant.MAP_Portal1 ? WarpAt(map, state.X, state.Y) : null;
            foreach (Direction direction in Directions)
            {
                Node? next;
                if (standingOn is not null && standingOn.Arrow == direction)
                {
                    next = Land(node, direction, MoveAction.Portal, standingOn.Map, standingOn.ToX, standingOn.ToY, flags, capability);
                }
                else
                {
                    (int Map, int X, int Y)? ahead = Neighbour(state.Map, map, state.X, state.Y, direction);
                    int factor = node.Direction != Direction.None && node.Direction != direction ? 2 : 1;
                    next = ahead is null ? null : Enter(node, direction, factor, ahead.Value.Map, ahead.Value.X, ahead.Value.Y, false, flags, vars, capability);
                }
                if (next is not null)
                {
                    yield return next;
                }
            }
            foreach (MapDive dive in map.Events.Dive)
            {
                Node? next = capability.CanDive && dive.X == state.X && dive.Y == state.Y
                    ? Land(node, Direction.None, MoveAction.Dive, dive.Map, dive.X, dive.Y, flags, capability)
                    : null;
                if (next is not null)
                {
                    yield return next;
                }
            }
        }

        // Across a connection the landing is shifted by the connection's offset (pokeruby SetPositionFromConnection).
        private (int Map, int X, int Y)? Neighbour(int mapId, Map map, int x, int y, Direction direction)
        {
            (int X, int Y) ahead = Ahead(x, y, direction);
            if (ahead.X >= 0 && ahead.X < map.Width && ahead.Y >= 0 && ahead.Y < map.Height)
            {
                return (mapId, ahead.X, ahead.Y);
            }
            foreach (MapConnection connection in map.Events.Connections.Where(c => c.Direction == direction))
            {
                Map next = maps.GetMap(connection.Map, true);
                (int X, int Y) landing = direction switch
                {
                    Direction.Up => (ahead.X - connection.Offset, next.Height - 1),
                    Direction.Down => (ahead.X - connection.Offset, 0),
                    Direction.Left => (next.Width - 1, ahead.Y - connection.Offset),
                    _ => (0, ahead.Y - connection.Offset),
                };
                if (landing.X >= 0 && landing.X < next.Width && landing.Y >= 0 && landing.Y < next.Height)
                {
                    return (connection.Map, landing.X, landing.Y);
                }
            }
            return null;
        }

        // The game spawns the player at 0, then takes the tile's elevation unless it is 15. A landing is not always passable
        // (two Safari Zone mats land on the gate guard's 0x80 tile).
        private Node? Land(Node node, Direction direction, MoveAction action, int mapId, int x, int y, byte[] flags, Capability capability)
        {
            Map map = maps.GetMap(mapId, true);
            byte kind = map[y, x];
            if (kind == Constant.MAP_Blocked || kind == Constant.MAP_FlaggedNpc && !Hidden(map, x, y, flags) || kind == Constant.MAP_Surf && !capability.CanSurf)
            {
                return null;
            }
            byte elevation = map.ElevationAt(y, x);
            return new Node(new State(mapId, x, y, elevation == 15 ? 0 : elevation, kind == Constant.MAP_Surf, ""), node.Cost + 20, direction, action, false, node);
        }

        // Every 0x01 tile is a warp's: the generator writes the kind only where a warp fires.
        private static MapWarp WarpAt(Map map, int x, int y) => map.Events.Warps.First(w => w.X == x && w.Y == y);

        // jumped: carried by a ledge or a waterfall, which skips the elevation check (pokeruby ShouldJumpLedge, field_player_avatar.c).
        private Node? Enter(Node node, Direction direction, int factor, int mapId, int x, int y, bool jumped, byte[] flags, byte[] vars, Capability capability)
        {
            State state = node.State;
            Map map = maps.GetMap(mapId, true);
            string boulders = mapId == state.Map ? state.Boulders : "";
            int boulder = mapId == state.Map ? BoulderAt(map, boulders, x, y) : -1;
            if (boulder >= 0)
            {
                return Push(node, map, boulders, boulder, direction, x, y, capability);
            }

            byte kind = map[y, x];
            // The game's IsZCoordMismatchAt; water is entered and left at any elevation (research, "HMs in the data and the search").
            byte elevation = map.ElevationAt(y, x);
            bool water = IsWater(kind) || IsWater(maps.GetMap(state.Map, true)[state.Y, state.X]);
            bool mismatch = !jumped && !water && elevation != 0 && elevation != 15 && state.Elevation != 0 && state.Elevation != elevation;
            int cost;
            MoveAction action = MoveAction.None;
            bool surfing = false;
            bool live = false;
            switch (kind)
            {
                case Constant.MAP_Free:
                    cost = 1;
                    break;
                case Constant.MAP_Portal1:
                    // Entered under the elevation rule (a Pokémon Center's stairs are at 4 between tiles at 3); the warp fires at any elevation.
                    MapWarp warp = WarpAt(map, x, y);
                    if (warp.Arrow == Direction.None)
                    {
                        return mismatch ? null : Land(node, direction, MoveAction.Portal, warp.Map, warp.ToX, warp.ToY, flags, capability);
                    }
                    cost = 1;
                    break;
                case Constant.MAP_Grass:
                    cost = 3;
                    break;
                case Constant.MAP_Surf:
                    if (!capability.CanSurf)
                    {
                        return null;
                    }
                    cost = state.Surfing ? 3 : 10;
                    action = MoveAction.Surf;
                    surfing = true;
                    break;
                case Constant.MAP_RightLedge:
                case Constant.MAP_LeftLedge:
                case Constant.MAP_DownLedge:
                    if (direction != (kind == Constant.MAP_RightLedge ? Direction.Right : kind == Constant.MAP_LeftLedge ? Direction.Left : Direction.Down))
                    {
                        return null;
                    }
                    return Beyond(node, direction, factor, mapId, map, x, y, flags, vars, capability);
                case Constant.MAP_Waterfall:
                    if (!capability.CanWaterfall)
                    {
                        return null;
                    }
                    if (direction == Direction.Left || direction == Direction.Right)
                    {
                        cost = 1;
                        action = MoveAction.Waterfall;
                        surfing = true;
                        break;
                    }
                    Node? climbed = Beyond(node, direction, factor, mapId, map, x, y, flags, vars, capability);
                    return climbed is null ? null : climbed with { Cost = climbed.Cost + 10, Action = MoveAction.Waterfall };
                case Constant.MAP_Cut:
                    if (!capability.CanCut)
                    {
                        return null;
                    }
                    cost = 10;
                    action = MoveAction.Cut;
                    break;
                case Constant.MAP_RockSmash:
                    // Always a rock: the side file has no flag for a rock the story removes.
                    if (!capability.CanRockSmash)
                    {
                        return null;
                    }
                    cost = 30;
                    action = MoveAction.RockSmash;
                    break;
                case Constant.MAP_WalkingTrainer:
                    cost = state.Surfing ? 30 : 10;
                    surfing = state.Surfing;
                    action = state.Surfing ? MoveAction.Surf : MoveAction.None;
                    break;
                case Constant.MAP_FlaggedNpc:
                    if (!Hidden(map, x, y, flags))
                    {
                        return null;
                    }
                    cost = 1;
                    break;
                case Constant.MAP_ScriptTrigger:
                    live = map.Events.Triggers.Any(t => t.X == x && t.Y == y && Live(t, vars));
                    cost = live ? 200 : 1;
                    break;
                default: // 0x80 blocked, 0x0E ice and sliding floor
                    return null;
            }

            if (mismatch)
            {
                return null;
            }
            State next = new(mapId, x, y, elevation == 15 ? state.Elevation : elevation, surfing, boulders);
            return new Node(next, node.Cost + cost * factor, direction, action, live, node);
        }

        private Node? Beyond(Node node, Direction direction, int factor, int mapId, Map map, int x, int y, byte[] flags, byte[] vars, Capability capability)
        {
            (int Map, int X, int Y)? ahead = Neighbour(mapId, map, x, y, direction);
            return ahead is null ? null : Enter(node, direction, factor, ahead.Value.Map, ahead.Value.X, ahead.Value.Y, true, flags, vars, capability);
        }

        private static Node? Push(Node node, Map map, string boulders, int boulder, Direction direction, int x, int y, Capability capability)
        {
            (int X, int Y) to = Ahead(x, y, direction);
            if (!capability.CanStrength || node.Direction == Direction.None
                || to.X < 0 || to.X >= map.Width || to.Y < 0 || to.Y >= map.Height || map[to.Y, to.X] != Constant.MAP_Free)
            {
                return null;
            }
            char[] moved = (boulders == "" ? string.Concat(map.Boulders.Select(b => $"{(char)b.X}{(char)b.Y}")) : boulders).ToCharArray();
            moved[boulder * 2] = (char)to.X;
            moved[boulder * 2 + 1] = (char)to.Y;
            int cost = 10 + (boulders == "" ? 0 : 30);
            return new Node(node.State with { Boulders = new string(moved) }, node.Cost + cost, direction, MoveAction.Strength, false, node);
        }

        private static int BoulderAt(Map map, string boulders, int x, int y)
        {
            for (int i = 0; i < map.Boulders.Length; i++)
            {
                (int bx, int by) = boulders == "" ? (map.Boulders[i].X, map.Boulders[i].Y) : (boulders[i * 2], boulders[i * 2 + 1]);
                if (bx == x && by == y)
                {
                    return i;
                }
            }
            return -1;
        }

        private static bool Hidden(Map map, int x, int y, byte[] flags) =>
            map.Events.Objects.Where(o => o.X == x && o.Y == y).All(o => o.Flag is int id && (flags[id >> 3] & (1 << (id & 7))) != 0);

        private static bool Live(MapTrigger trigger, byte[] vars) =>
            trigger.Var is not int id || BinaryPrimitives.ReadUInt16LittleEndian(vars.AsSpan((id - 0x4000) * 2)) == (trigger.Value & 0xFF);

        private static bool IsWater(byte kind) => kind == Constant.MAP_Surf || kind == Constant.MAP_Waterfall;

        private static (int X, int Y) Ahead(int x, int y, Direction direction) => direction switch
        {
            Direction.Up => (x, y - 1),
            Direction.Down => (x, y + 1),
            Direction.Left => (x - 1, y),
            _ => (x + 1, y),
        };

        private Route ToRoute(Node last)
        {
            List<Node> nodes = [];
            for (Node? node = last; node is not null; node = node.Parent)
            {
                nodes.Add(node);
            }
            nodes.Reverse();
            List<Node> steps = nodes.Skip(1).ToList();
            // The presses for an HM or Dive step belong to the later field-move step, so such a route has no macros.
            return new Route(
                last.Cost,
                steps.Select(n => (n.State.Map, n.State.X, n.State.Y, n.Direction, n.Action)).ToList(),
                steps.All(n => n.Action == MoveAction.None || n.Action == MoveAction.Portal) ? Segments(nodes) : [],
                steps.Where(n => n.LiveTrigger).Select(n => (n.State.Map, n.State.X, n.State.Y)).ToList());
        }

        // One M macro per straight run, each carrying its own RunHold. ApiHawk's M stops on equality from its first frame, so a
        // crossing run is cut at its landing tile: research, "R3: the search's cut segments".
        private List<(string, int, int, int)> Segments(List<Node> nodes)
        {
            string hold = MacroRegistry.Instance.TryGetMacro(flavor, "RunHold", out string? runHold) ? ":" + runHold : "";
            List<(string, int, int, int)> segments = [];
            void Add(Direction direction, Node end, bool onY, int coordinate) =>
                segments.Add(($"M.{direction}.{coordinate}.{(onY ? addresses.RunWatchY : addresses.RunWatchX)}{hold}",
                    end.State.Map, end.State.X, end.State.Y));
            bool Crosses(int i) => nodes[i].Action == MoveAction.Portal || nodes[i].State.Map != nodes[i - 1].State.Map;

            int first = 1;
            while (first < nodes.Count)
            {
                Direction direction = nodes[first].Direction;
                int last = first;
                while (last + 1 < nodes.Count && nodes[last + 1].Direction == direction && !Crosses(last + 1))
                {
                    last++;
                }
                bool vertical = direction == Direction.Up || direction == Direction.Down;
                State before = nodes[first - 1].State;
                State landing = nodes[first].State;
                State end = nodes[last].State;
                if (Crosses(first))
                {
                    List<(int X, int Y)> shown = [(before.X, before.Y)];
                    Map from = maps.GetMap(before.Map, true);
                    if (nodes[first].Action == MoveAction.Portal && !(from[before.Y, before.X] == Constant.MAP_Portal1 && WarpAt(from, before.X, before.Y).Arrow == direction))
                    {
                        shown.Add(Ahead(before.X, before.Y, direction));
                    }
                    if (shown.Any(p => vertical ? p.Y == end.Y : p.X == end.X))
                    {
                        bool newOnRunAxis = !shown.Any(p => vertical ? p.Y == landing.Y : p.X == landing.X);
                        bool newOnOtherAxis = !shown.Any(p => vertical ? p.X == landing.X : p.Y == landing.Y);
                        if (newOnRunAxis || newOnOtherAxis)
                        {
                            bool onY = newOnRunAxis ? vertical : !vertical;
                            Add(direction, nodes[first], onY, onY ? landing.Y : landing.X);
                        }
                        else
                        {
                            Add(direction, nodes[first], vertical, vertical ? shown[1].Y : shown[1].X);
                        }
                        first++;
                        continue;
                    }
                }
                Add(direction, nodes[last], vertical, vertical ? end.Y : end.X);
                first = last + 1;
            }
            return segments;
        }
    }
}
