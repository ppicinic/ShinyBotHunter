namespace ShinyBotHunter.Pathfinding
{
    public class MapPoint
    {
        public MapPoint()
        {

        }
        public MapPoint(Direction direction)
        {
            this.direction = direction;
        }
        public int X { get; set; }
        public int Y { get; set; }
        public MapPoint? CameFrom { get; set; } = null;
        public bool InitialStrength { get; set; }
        public BoulderState[] BoulderState { get; set; } = [];
        public MoveAction ActionNeeded { get; set; } = MoveAction.None;
        public int Cost { get; set; }
        private Direction? direction = null;
        public Direction Direction { get
            {
                if(direction is not null)
                {
                    return direction.Value;
                }
                direction = Direction.None;
                if(CameFrom is null)
                {
                    return direction.Value;
                }
                if(X - CameFrom.X == 0)
                {
                    if(Y - CameFrom.Y < 0)
                    {
                        direction = Direction.Up;
                    }
                    else if(Y - CameFrom.Y > 0)
                    {
                        direction = Direction.Down;
                    }
                }
                else if(X - CameFrom.X < 0)
                {
                    direction = Direction.Left;
                }
                else if(X - CameFrom.X > 0)
                {
                    direction = Direction.Right;
                }
                return direction.Value;
            } 
        }

        public PlayerState PlayerState
        {
            get
            {
                return new PlayerState(X, Y, ActionNeeded, BoulderState) { InitialStrength = InitialStrength };
            }
        }

        internal void PushBoulder(int boulderX, int boulderY, int pushX, int pushY)
        {
            BoulderState[] newBoulders = new BoulderState[BoulderState.Length];
            for(int i = 0; i < BoulderState.Length; i++)
            {
                if (BoulderState[i].X == boulderX && BoulderState[i].Y == boulderY)
                {
                    newBoulders[i] = new BoulderState(pushX, pushY);
                }
                else
                {
                    newBoulders[i] = new BoulderState(BoulderState[i].X, BoulderState[i].Y);
                }
            }
            BoulderState = newBoulders;
        }
    }

    public enum MoveAction
    {
        None,
        Cut,
        Surf,
        RockSmash,
        Bridge,
        Waterfall,
        Whirlpool,
        Strength,
        Portal,
        Dive
    }

    

    public class PlayerState : IEquatable<PlayerState>
    {
        public int X { get; private set; }
        public int Y { get; private set; }
        public bool InitialStrength { get; set; } = false;
        public BoulderState[] Boulders { get; private set; }
        public MoveAction MoveAction { get; private set; }
        
        public PlayerState(int x, int y, MoveAction moveAction, BoulderState[]? boulders = null)
        {
            X = x;
            Y = y;
            MoveAction = moveAction;
            if(boulders is null)
            {
                Boulders = [];
            }
            else
            {
                Boulders = boulders;
            }
        }

        public bool Equals(PlayerState? other)
        {
            if(other is null)
            {
                return false;
            }
            if(X != other.X || Y != other.Y)
            {
                return false;
            }
            if (Boulders.Length != other.Boulders.Length)
            {
                return false;
            }
            if(MoveAction != other.MoveAction)
            {
                return false;
            }
            for(int i = 0; i < Boulders.Length; i++)
            {
                if (Boulders[i].X != other.Boulders[i].X || Boulders[i].Y != other.Boulders[i].Y)
                {
                    return false;
                }
            }
            return true;
        }

        public override int GetHashCode()
        {
            HashCode hc = new HashCode();
            hc.Add(X);
            hc.Add(Y);
            hc.Add(MoveAction);
            foreach(var b in Boulders)
            {
                hc.Add(b.X);
                hc.Add(b.Y);
            }
            return hc.ToHashCode();
        }
    }

    public class BoulderState
    {
        public int X { get; private set; }
        public int Y { get; private set; }
        public BoulderState(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    public class NodePoint
    {
        public NodePoint? CameFrom { get; set; }
        public int Cost { get; set; }
        public Node Node { get; set; } = null!;
    }
}
