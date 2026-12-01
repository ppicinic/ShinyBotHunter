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

    // What a static location gives: a gift Pokémon met in a cutscene, or an egg that hatches.
    public enum StaticKind
    {
        Gift,
        Egg
    }

    // When a slot applies. Ruby and Sapphire use only None.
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

    // One line of the game's table. Species is the national dex number; Index is the slot's position in the game's table.
    public record Slot(int Index, int Species, int MinLevel, int MaxLevel, int Weight, SlotCondition Condition);

    // One headbutt tree, in its map's list order; each tile is [x, y]. Anchor is the generated tile to stand on, facing Facing
    // toward one of the tiles, and Cost its route cost to a Pokémon Center; null when no tile beside the tree reaches one.
    public record HeadbuttTree(bool Secret, int[][] Tiles, Anchor? Anchor = null, Direction Facing = Direction.None, int Cost = 0);

    // Where a milestone is hunted: a tile on game map Map, run left and right XRange tiles each way, or up and down
    // YRange tiles each way, or with both 0 a spin.
    public record Anchor(int Map, int X, int Y, int XRange, int YRange);

    // One entry of the hand-written static-encounters.json: the location's name, the Static Encounter drop-down's choice, what
    // it gives, its species, the tile to stand on facing Facing, and whether a plan step can walk there.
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

        // The static-encounters.json entry on an entry MilestoneFile.Load makes from it; null on every entry in the generated file.
        [JsonIgnore]
        public StaticLocation? Static { get; init; }

        // Set by MilestoneFile.Load from map-names.json, or for a static entry from static-encounters.json.
        [JsonIgnore]
        public string Name { get; init; } = "";

        // The modalities some action hunts: Spin and Run hunt land, Headbutt hunts headbutt (FR-15a), Static Encounter static.
        [JsonIgnore]
        public bool Huntable => Modality is Modality.Land or Modality.Headbutt or Modality.Static;
    }
}
