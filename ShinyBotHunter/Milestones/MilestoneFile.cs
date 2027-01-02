using Newtonsoft.Json;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Pathfinding;
using System.IO.Compression;

namespace ShinyBotHunter.Milestones
{
    public static class MilestoneFile
    {
        private record MapNames(Dictionary<int, string> Maps, Dictionary<string, string> Groups);

        public static IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Load(string directory)
        {
            using FileStream file = new FileStream(Path.Combine(directory, "milestones.json.gz"), FileMode.Open, FileAccess.Read);
            using GZipStream stream = new GZipStream(file, CompressionMode.Decompress);
            using StreamReader reader = new StreamReader(stream);
            var versions = JsonConvert.DeserializeObject<Dictionary<RomVersion, Milestone[]>>(reader.ReadToEnd())!;
            var names = JsonConvert.DeserializeObject<MapNames>(File.ReadAllText(Path.Combine(directory, "map-names.json")))!;
            string staticPath = Path.Combine(directory, "static-encounters.json");
            StaticLocation[] statics = File.Exists(staticPath) ? JsonConvert.DeserializeObject<StaticLocation[]>(File.ReadAllText(staticPath))! : [];

            return versions.ToDictionary(
                v => v.Key,
                v => (IReadOnlyList<Milestone>)WithSounds(v.Value.Select(m => m with { Name = $"{Place(m, names)} - {Word(m)}" }).ToList())
                    .Concat(AsMilestones(statics))
                    .ToList());
        }

        public static IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> LoadStatic(string directory, IReadOnlyList<RomVersion> versions)
        {
            var statics = JsonConvert.DeserializeObject<StaticLocation[]>(File.ReadAllText(Path.Combine(directory, "static-encounters.json")))!;
            return versions.ToDictionary(v => v, v => (IReadOnlyList<Milestone>)AsMilestones(statics).ToList());
        }

        private static IEnumerable<Milestone> AsMilestones(StaticLocation[] statics) =>
            statics.Select(s => new Milestone([s.Anchor.Map], Modality.Static, false, [new Slot(0, s.Species, 1, 1, 100, SlotCondition.None)], [])
            {
                Name = s.Name,
                Static = s
            });

        private static readonly SlotCondition[] Sounds = [SlotCondition.HoennSound, SlotCondition.SinnohSound];

        // A table with sound slots gains an entry per sound: its time slots, with the sound's slot at its indexes.
        private static IReadOnlyList<Milestone> WithSounds(List<Milestone> named) =>
            named.Select(m => m with { Slots = m.Slots.Where(s => !Sounds.Contains(s.Condition)).ToArray() })
                .Concat(Sounds.SelectMany(sound => named
                    .Where(m => m.Slots.Any(s => s.Condition == sound))
                    .Select(m => m with
                    {
                        Sound = sound,
                        Name = $"{m.Name} - {(sound == SlotCondition.HoennSound ? "Hoenn Sound" : "Sinnoh Sound")}",
                        Slots = m.Slots.Where(s => s.Condition is SlotCondition.Morning or SlotCondition.Day or SlotCondition.Night)
                            .Select(s => m.Slots.FirstOrDefault(on => on.Condition == sound && on.Index == s.Index) is { } on
                                ? on with { Condition = s.Condition }
                                : s)
                            .ToArray()
                    })))
                .ToList();

        // A merged milestone is named only from Groups: a missing group entry is an error, not its first floor's name.
        private static string Place(Milestone milestone, MapNames names)
        {
            if (names.Groups.TryGetValue(milestone.Id, out var group))
                return group;
            if (milestone.Maps.Length == 1 && names.Maps.TryGetValue(milestone.Maps[0], out var map))
                return map;
            throw new InvalidDataException($"map-names.json has no name for milestone {milestone.Id}");
        }

        internal static string Word(Milestone milestone) => milestone.Modality switch
        {
            Modality.Land => milestone.HasGrass ? "Grass" : "Cave",
            Modality.Surf => "Surf",
            Modality.OldRod => "Old Rod",
            Modality.GoodRod => "Good Rod",
            Modality.SuperRod => "Super Rod",
            Modality.RockSmash => "Rock Smash",
            Modality.Headbutt => "Headbutt",
            Modality.BugContest => $"Bug-Catching Contest ({milestone.Day})",
            _ => throw new ArgumentOutOfRangeException(nameof(milestone), milestone.Modality, null)
        };

        internal static string? AnchorTileStop(Milestone milestone, Anchor anchor, MapService maps, byte kind)
            => maps.GetMap(anchor.Map)[anchor.Y, anchor.X] == kind ? null : $"{milestone.Name}: the anchor ({anchor.X}, {anchor.Y}) is not {Word(milestone)}.";
    }
}
