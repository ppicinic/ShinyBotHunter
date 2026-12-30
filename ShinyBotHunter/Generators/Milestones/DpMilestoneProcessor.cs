using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Generators.Maps;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace ShinyBotHunter.Generators.Milestones
{
    // Weights and slot rules, in pret/pokediamond b623abef: ov06_0223C5AC, _0223C648, _0223C694 and _0223B944.
    public class DpMilestoneProcessor
    {
        private const int FirstReplacedSlot = 2;
        private const int LastReplacedSlot = 3;
        private const int Overworld = 0;
        private const string LeftOutArea = "Great Marsh";

        private static readonly int[] LandWeights = [20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1];
        private static readonly int[] SurfAndOldRodWeights = [60, 30, 5, 4, 1];
        private static readonly int[] GoodAndSuperRodWeights = [40, 40, 15, 4, 1];
        private static readonly (Modality Modality, int[] Weights)[] RangeTables =
        [
            (Modality.Surf, SurfAndOldRodWeights),
            (Modality.OldRod, SurfAndOldRodWeights),
            (Modality.GoodRod, GoodAndSuperRodWeights),
            (Modality.SuperRod, GoodAndSuperRodWeights),
        ];
        private static readonly RomVersion[] Versions = [RomVersion.Diamond, RomVersion.Pearl];
        private static readonly StringComparer NaturalOrder = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering);

        private record Entry(DpMapProcessor.Header Header, Modality Modality, bool HasGrass, Dictionary<RomVersion, Slot[]> Slots);

        private readonly DpMapProcessor.GameData data;
        private readonly string outputDir;

        internal DpMilestoneProcessor(DpMapProcessor.GameData data, string outputDir)
        {
            this.data = data;
            this.outputDir = outputDir;
        }

        public async Task<string> Generate()
        {
            var maps = new MapService(outputDir);
            var entries = ReadEntries(maps);
            var kept = entries.Where(entry => entry.Header.Area != LeftOutArea).ToList();
            var groups = kept
                .GroupBy(entry => (entry.Header.Area, entry.Modality, Slots: string.Join(';', Versions.SelectMany(version => entry.Slots[version]))))
                .Select(group => group.ToArray())
                .OrderBy(group => group[0].Header.Id).ThenBy(group => group[0].Modality)
                .ToList();
            var anchors = await FindAnchors(maps, groups.Where(group => group[0].Modality == Modality.Land));
            var milestones = Versions.ToDictionary(version => version, version => groups.Select(group => new Milestone(
                group.Select(entry => entry.Header.Id).ToArray(), group[0].Modality, group.Any(entry => entry.HasGrass), group[0].Slots[version], [],
                anchors.GetValueOrDefault(group))).ToList());
            using (var gzip = new GZipStream(File.Create(Path.Combine(outputDir, "milestones.json.gz")), CompressionLevel.SmallestSize))
            {
                gzip.Write(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(milestones, new StringEnumConverter())));
            }

            string namesPath = Path.Combine(outputDir, "map-names.json");
            var names = JObject.Parse(File.ReadAllText(namesPath));
            var merged = milestones[RomVersion.Diamond].Zip(groups)
                .Where(pair => pair.Second.Length > 1)
                .ToDictionary(pair => pair.First.Id, pair => MergedName(pair.Second, kept, names["Maps"]!));
            names["Groups"] = JObject.FromObject(merged);
            File.WriteAllText(namesPath, names.ToString(Formatting.Indented));

            var withoutAnchor = milestones[RomVersion.Diamond].Where(milestone => milestone is { Modality: Modality.Land, Anchor: null })
                .Select(milestone => $"{milestone.Id} {merged.GetValueOrDefault(milestone.Id) ?? (string)names["Maps"]![milestone.Maps[0].ToString()]!}"
                    + (data.WithoutAnchor.TryGetValue(milestone.Maps[0], out string? reason) ? $": {reason}" : ""));
            return Report(entries, kept, milestones, merged) + AnchorReport(anchors.Values, withoutAnchor);
        }

        private async Task<Dictionary<Entry[], Anchor?>> FindAnchors(MapService maps, IEnumerable<Entry[]> landGroups)
        {
            var table = DpptPointerService.Dp;
            var pathfinding = new PathfindingService(maps, new GraphService(outputDir, withMapsWithoutNodes: true), table.RunWatchX, table.RunWatchY, table.Anchor, table.MapAndTileOffset);
            var owners = data.Grids[Overworld].Owners!;
            var anchors = new Dictionary<Entry[], Anchor?>();
            foreach (var group in landGroups)
            {
                if (data.WithoutAnchor.ContainsKey(group[0].Header.Id))
                {
                    anchors[group] = null;
                    continue;
                }
                byte kind = group.Any(entry => entry.HasGrass) ? Constant.MAP_Grass : Constant.MAP_CaveFloor;
                anchors[group] = await HgssAnchorFinder.FindAsync(pathfinding, group.Select(entry => (entry.Header.Id, Tiles(maps, owners, entry.Header, kind).Except(data.Events[entry.Header.Id].People.Select(person => (person.X, person.Y))).ToHashSet())).ToList(), new Capability());
            }
            return anchors;
        }

        private static HashSet<(int X, int Y)> Tiles(MapService maps, ushort[][] owners, DpMapProcessor.Header header, byte kind)
        {
            var map = maps.GetMap(header.Id);
            var tiles = new HashSet<(int X, int Y)>();
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    if (map[y, x] == kind && (header.Matrix != Overworld || owners[y / HgssMilestoneProcessor.CellSize][x / HgssMilestoneProcessor.CellSize] == header.Id))
                    {
                        tiles.Add((x, y));
                    }
                }
            }
            return tiles;
        }

        private List<Entry> ReadEntries(MapService maps)
        {
            var entries = new List<Entry>();
            foreach (var header in data.Headers)
            {
                if (header.Encounters is not { } number)
                {
                    continue;
                }
                var tables = data.Encounters[number];
                var diamond = tables[RomVersion.Diamond];
                if (diamond.LandRate > 0)
                {
                    bool hasGrass = header.Matrix == Overworld || maps.GetMap(header.Id).Tiles.Any(row => row.Contains(Constant.MAP_Grass));
                    entries.Add(new Entry(header, Modality.Land, hasGrass, tables.ToDictionary(table => table.Key, table => LandSlots(table.Value))));
                }
                foreach (var (modality, weights) in RangeTables.Where(range => diamond.Water[range.Modality].Rate > 0))
                {
                    entries.Add(new Entry(header, modality, false, tables.ToDictionary(table => table.Key, table => RangeSlots(table.Value.Water[modality].Slots, weights))));
                }
            }
            return entries;
        }

        private static Slot[] LandSlots(DpMapProcessor.EncounterTable table)
        {
            var slots = new List<Slot>();
            foreach (var (condition, replacements) in new[] { (SlotCondition.Morning, (int[]?)null), (SlotCondition.Day, table.Day), (SlotCondition.Night, table.Night) })
            {
                for (int i = 0; i < LandWeights.Length; i++)
                {
                    var (species, level) = table.Land[i];
                    if (replacements is not null && i is >= FirstReplacedSlot and <= LastReplacedSlot)
                    {
                        species = replacements[i - FirstReplacedSlot];
                    }
                    slots.Add(new Slot(i, species, level, level, LandWeights[i], condition));
                }
            }
            return slots.ToArray();
        }

        private static Slot[] RangeSlots((int Species, int MinLevel, int MaxLevel)[] slots, int[] weights)
            => slots.Select((slot, i) => new Slot(i, slot.Species, slot.MinLevel, slot.MaxLevel, weights[i], SlotCondition.None)).ToArray();

        private static string MergedName(Entry[] group, List<Entry> kept, JToken mapNames)
        {
            string area = group[0].Header.Area;
            if (group.Length == kept.Count(entry => entry.Modality == group[0].Modality && entry.Header.Area == area))
            {
                return area;
            }
            string[] parts = group.Select(entry => ((string)mapNames[entry.Header.Id.ToString()]!)[area.Length..].Trim()).Order(NaturalOrder).ToArray();
            return $"{area} {string.Join(", ", parts[..^1])} and {parts[^1]}";
        }

        private static string Report(List<Entry> entries, List<Entry> kept, Dictionary<RomVersion, List<Milestone>> milestones, Dictionary<string, string> merged)
        {
            var report = new StringBuilder();
            report.AppendLine($"Encounter files: {PerKind(entries.DistinctBy(entry => (entry.Modality, entry.Header.Encounters)).Select(entry => entry.Modality))}");
            report.AppendLine($"Maps without the {LeftOutArea}: {PerKind(kept.Select(entry => entry.Modality))}");
            foreach (var (version, list) in milestones)
            {
                report.AppendLine($"{version}: {list.Count} milestones ({PerKind(list.Select(milestone => milestone.Modality))})");
            }
            report.AppendLine($"Merged: {merged.Count}");
            foreach (var milestone in milestones[RomVersion.Diamond].Where(milestone => merged.ContainsKey(milestone.Id)))
            {
                report.AppendLine($"  {milestone.Id}: {string.Join(", ", milestone.Maps)}: {merged[milestone.Id]}");
            }
            var species = milestones.ToDictionary(version => version.Key, version => version.Value.SelectMany(milestone => milestone.Slots).Select(slot => slot.Species).ToHashSet());
            report.AppendLine($"Only in Diamond: {string.Join(", ", species[RomVersion.Diamond].Except(species[RomVersion.Pearl]).Order())}");
            report.AppendLine($"Only in Pearl: {string.Join(", ", species[RomVersion.Pearl].Except(species[RomVersion.Diamond]).Order())}");
            return report.ToString();
        }

        private static string AnchorReport(IReadOnlyCollection<Anchor?> anchors, IEnumerable<string> without)
        {
            var report = new StringBuilder();
            report.AppendLine($"Land anchors: run left-right {anchors.Count(anchor => anchor?.XRange > 0)}, run up-down {anchors.Count(anchor => anchor?.YRange > 0)}, "
                + $"spin {anchors.Count(anchor => anchor is { XRange: 0, YRange: 0 })}, none {anchors.Count(anchor => anchor is null)}");
            foreach (string location in without)
            {
                report.AppendLine($"  none: {location}");
            }
            return report.ToString();
        }

        private static string PerKind(IEnumerable<Modality> modalities)
            => string.Join(", ", modalities.CountBy(modality => modality).OrderBy(kind => kind.Key).Select(kind => $"{kind.Key} {kind.Value}"));
    }
}
