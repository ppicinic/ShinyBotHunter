using Newtonsoft.Json;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Pathfinding;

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
        BugContest,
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

    // Each tile is [x, y]; Cost is the stand's route cost to a Pokémon Center.
    // Anchor is null when no tile beside the tree reaches one.
    public record HeadbuttTree(bool Secret, int[][] Tiles, Anchor? Anchor = null, Direction Facing = Direction.None, int Cost = 0);

    // Map is a game map id; run left and right XRange tiles each way, or up and down YRange; with both 0 a spin.
    public record Anchor(int Map, int X, int Y, int XRange, int YRange);

    public record StaticLocation(string Name, string Choice, StaticKind Kind, int Species, Anchor Anchor, Direction Facing, bool Walkable);

    public record Milestone(int[] Maps, Modality Modality, bool HasGrass, Slot[] Slots, HeadbuttTree[] Trees, Anchor? Anchor = null,
        [property: JsonProperty(NullValueHandling = NullValueHandling.Ignore)] Direction? Facing = null,
        [property: JsonProperty(NullValueHandling = NullValueHandling.Ignore)] DayOfWeek? Day = null)
    {
        // Stable across name corrections and regenerations; never stored in the file.
        [JsonIgnore]
        public string Id => Sound is { } sound
            ? $"{Maps[0]}-{Modality.ToString().ToLowerInvariant()}-{sound.ToString().ToLowerInvariant()}"
            : Static is { } s
                ? $"{Maps[0]}-static-{s.Species}"
                : Day is { } day
                    ? $"{Maps[0]}-{Modality.ToString().ToLowerInvariant()}-{day.ToString().ToLowerInvariant()}"
                    : $"{Maps[0]}-{Modality.ToString().ToLowerInvariant()}";

        // HoennSound or SinnohSound, set by MilestoneFile.Load for that sound; null on every entry in the file.
        [JsonIgnore]
        public SlotCondition? Sound { get; init; }

        [JsonIgnore]
        public StaticLocation? Static { get; init; }

        [JsonIgnore]
        public string Name { get; init; } = "";

        internal static bool IsRod(Modality? modality) => modality is Modality.OldRod or Modality.GoodRod or Modality.SuperRod;

        public bool HuntableWith(bool fishing) => Modality is Modality.Land or Modality.Headbutt or Modality.BugContest or Modality.Static || (fishing && IsRod(Modality));

        internal static string? NoHuntYet(Milestone? generated, bool fishing) => generated is not null && !generated.HuntableWith(fishing) ? $"{generated.Name}: no hunt yet." : null;

        internal static string? StaticChoiceRefusal(string milestone, Milestone? generated, StaticLocation chosen)
            => generated is not null && generated.Static?.Choice != chosen.Choice ? $"{milestone} is at {generated.Name}, not {chosen.Choice}." : null;

        internal static IEnumerable<StaticLocation> StaticLocations(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones)
            => milestones?.Values.First().Select(m => m.Static).OfType<StaticLocation>() ?? [];

        internal static StaticLocation StaticLocationFor(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones, string? choice)
        {
            StaticLocation[] locations = [.. StaticLocations(milestones)];
            return locations.FirstOrDefault(l => l.Choice == choice)
                ?? throw new ArgumentException($"'{choice}' is not a static encounter. Choose one of: {string.Join(", ", locations.Select(l => l.Choice))}.");
        }
    }
}
