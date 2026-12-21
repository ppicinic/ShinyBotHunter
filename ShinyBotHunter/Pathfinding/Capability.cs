namespace ShinyBotHunter.Pathfinding
{
    [Flags]
    public enum CapabilityType
    {
        None = 0x0,
        Cut = 0x1,
        Surf = 0x2,
        RockSmash = 0x4,
        Waterfall = 0x8,
        Whirlpool = 0x10,
        Strength = 0x20,
        RockClimb = 0x40,
        Dive = 0x80,
    }

    public class Capability
    {
        public bool CanCut
        {
            get => (CapabilityMask & 0x1) == 0x1;
            set => CapabilityMask = value ? (CapabilityMask | 0x1) : (CapabilityMask & ~0x1);
        }

        public bool CanSurf
        {
            get => (CapabilityMask & 0x2) == 0x2;
            set => CapabilityMask = value ? (CapabilityMask | 0x2) : (CapabilityMask & ~0x2);
        }

        public bool CanRockSmash
        {
            get => (CapabilityMask & 0x4) == 0x4;
            set => CapabilityMask = value ? (CapabilityMask | 0x4) : (CapabilityMask & ~0x4);
        }

        public bool CanWaterfall
        {
            get => (CapabilityMask & 0x8) == 0x8;
            set => CapabilityMask = value ? (CapabilityMask | 0x8) : (CapabilityMask & ~0x8);
        }

        public bool CanWhirlpool
        {
            get => (CapabilityMask & 0x10) == 0x10;
            set => CapabilityMask = value ? (CapabilityMask | 0x10) : (CapabilityMask & ~0x10);
        }

        public bool CanStrength
        {
            get => (CapabilityMask & 0x20) == 0x20;
            set => CapabilityMask = value ? (CapabilityMask | 0x20) : (CapabilityMask & ~0x20);
        }

        public bool CanRockClimb
        {
            get => (CapabilityMask & 0x40) == 0x40;
            set => CapabilityMask = value ? (CapabilityMask | 0x40) : (CapabilityMask & ~0x40);
        }

        public bool CanDive
        {
            get => (CapabilityMask & 0x80) == 0x80;
            set => CapabilityMask = value ? (CapabilityMask | 0x80) : (CapabilityMask & ~0x80);
        }

        public int CapabilityMask { get; set; }
    }
}
