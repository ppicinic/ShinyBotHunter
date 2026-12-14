namespace ShinyBotHunter.Pathfinding
{
    public class Constant
    {
        // Close to the frame rate (~30 fps): memory reads go over concurrent HTTP.
        public const int PollIntervalMs = 33;

        public const byte MAP_Free = 0;
        public const byte MAP_Portal1 = 1;
        public const byte MAP_Portal2 = 2;
        public const byte MAP_Grass = 3;
        public const byte MAP_Surf = 4;
        public const byte MAP_RightLedge = 5;
        public const byte MAP_LeftLedge = 6;
        public const byte MAP_DownLedge = 7;
        public const byte MAP_RockClimb = 0x08;
        public const byte MAP_Whirlpool = 0x09;
        public const byte MAP_BridgeStart = 0x0A;
        public const byte MAP_BridgeMiddle = 0x0B;
        public const byte MAP_Bridge = 0x0C;
        public const byte MAP_Waterfall = 0x0D;
        public const byte MAP_Ice = 0x0E;
        public const byte MAP_Cut = 0x0F;
        public const byte MAP_RockSmash = 0x10;
        public const byte MAP_WalkingTrainer = 0x11;
        public const byte MAP_FlaggedNpc = 0x12;
        public const byte MAP_ScriptTrigger = 0x14;
        public const byte MAP_Blocked = 0x80;
    }
}
