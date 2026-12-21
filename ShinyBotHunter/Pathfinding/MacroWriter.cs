using System.Text;

namespace ShinyBotHunter.Pathfinding
{
    public class MacroWriter
    {
        private readonly string XAddr;
        private readonly string YAddr;
        private readonly uint MapAnchorAddr;
        private readonly uint MapNegOffset;
        public MacroWriter(uint trainerX, uint trainerY, uint fieldSystem, int mapIdOffset)
        {
            XAddr = trainerX.ToString();
            YAddr = trainerY.ToString();
            MapAnchorAddr = fieldSystem;
            MapNegOffset = (uint)-mapIdOffset;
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
    }
}
