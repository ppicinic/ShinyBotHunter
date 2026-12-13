using Newtonsoft.Json;
using ShinyBotHunter.Games;

namespace ShinyBotHunter.Milestones
{
    public enum Modality
    {
        Land,
        Surf,
        OldRod,
        GoodRod,
        SuperRod,
        RockSmash,
        Headbutt,
        Static
    }

    public enum StaticKind
    {
        Gift,
        Egg
    }

    // Ruby and Sapphire use only None.
    public enum SlotCondition
    {
        None,
        Morning,
        Day,
        Night,
        HoennSound,
        SinnohSound,
        NightFishing,
        CommonTree,
        RareTree,
        SecretTree
    }

    // Species is the national dex number; Index is the slot's position in the game's table.
    public record Slot(int Index, int Species, int MinLevel, int MaxLevel, int Weight, SlotCondition Condition);

    // Each tile is [x, y]; Cost is the stand's route cost to a Pokémon Center; Anchor is null when no tile beside the tree reaches one.
    public record HeadbuttTree(bool Secret, int[][] Tiles, Anchor? Anchor = null, Direction Facing = Direction.None, int Cost = 0);

    // Run left and right XRange tiles each way, or up and down YRange tiles each way, or with both 0 a spin.
    public record Anchor(int Map, int X, int Y, int XRange, int YRange);

    public record StaticLocation(string Name, string Choice, StaticKind Kind, int Species, Anchor Anchor, Direction Facing, bool Walkable);

    // One map, or several of one location that share a table, and one way of hunting it.
    public record Milestone(int[] Maps, Modality Modality, bool HasGrass, Slot[] Slots, HeadbuttTree[] Trees, Anchor? Anchor = null)
    {
        // Stable across name corrections and regenerations; never stored in the file.
        [JsonIgnore]
        public string Id => Sound is { } sound
            ? $"{Maps[0]}-{Modality.ToString().ToLowerInvariant()}-{sound.ToString().ToLowerInvariant()}"
            : Static is { } s
                ? $"{Maps[0]}-static-{s.Species}"
                : $"{Maps[0]}-{Modality.ToString().ToLowerInvariant()}";

        // HoennSound or SinnohSound on an entry MilestoneFile.Load makes with that sound playing; null on every entry in the file.
        [JsonIgnore]
        public SlotCondition? Sound { get; init; }

        [JsonIgnore]
        public StaticLocation? Static { get; init; }

        [JsonIgnore]
        public string Name { get; init; } = "";

        [JsonIgnore]
        public bool Huntable => Modality is Modality.Land or Modality.Headbutt or Modality.Static;
    }
}
