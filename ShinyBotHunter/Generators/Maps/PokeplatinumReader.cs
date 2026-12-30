using Newtonsoft.Json.Linq;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using System.Text;
using static ShinyBotHunter.Generators.Maps.DpMapProcessor;

namespace ShinyBotHunter.Generators.Maps
{
    internal static class PokeplatinumReader
    {
        private const string LabelPrefix = "MAP_HEADER_";
        private const string FirstLabelAfterTheMaps = "MAP_HEADER_COUNT";
        private const string LiftLabel = "MAP_HEADER_DYNAMIC";
        private const int LiftDestination = 4095;
        private const string NoChunk = "MAP_NONE";
        private const string NoFlag = "0";
        private const int MapNameBytes = 16;
        private const int Route206 = 350;

        private static readonly string[] ObstacleScripts = ["FieldMoves_CutTree", "FieldMoves_Rock", "FieldMoves_Boulder"];

        private static readonly (int Map, int X, int Y) GalleryOverTheDiningRoomDoor = (295, 9, 4);

        // Wayward Cave's mouth lies under the Cycling Road bridge; the map is flat, so its node would join the bridge to the ground.
        private static readonly (int Map, int X, int Y) MouthUnderTheBridge = (Route206, 299, 611);

        private static readonly Dictionary<int, string> StagesOfTheStory = new()
        {
            [286] = "Ruin Maniac Cave Stage 1",
            [311] = "Lake Verity (before Saturn at Lake Valor)",
            [312] = "Lake Verity (after Saturn at Lake Valor)",
            [512] = "Ruin Maniac Cave Stage 2",
            [513] = "Ruin Maniac Cave Stage 3 (Maniac Tunnel)",
        };

        private static readonly Dictionary<int, string> WithoutAnchor = new()
        {
            [225] = "each room has its own Unown, and the one the rule picks is behind the Maniac Tunnel",
            [245] = "the way through 1F goes under a bridge and on along its top",
            [246] = "the way through 1F goes under a bridge and on along its top",
            [247] = "the way through 1F goes under a bridge and on along its top",
            [248] = "the way through 1F goes under a bridge and on along its top",
        };

        internal static GameData Read(string pokeplatinumDir)
        {
            string[] labels = File.ReadLines(Path.Combine(pokeplatinumDir, "generated", "map_headers.txt"))
                .TakeWhile(label => label != FirstLabelAfterTheMaps)
                .ToArray();
            var ids = labels.Index().ToDictionary(map => map.Item, map => map.Index);
            ids.Add(LiftLabel, LiftDestination);
            var groups = JArray.Parse(File.ReadAllText(Path.Combine(pokeplatinumDir, "res", "field", "maps", "groups.json")));
            var headers = ReadHeaders(pokeplatinumDir, labels, groups);
            var species = File.ReadLines(Path.Combine(pokeplatinumDir, "generated", "species.txt")).Index().ToDictionary(line => line.Item, line => line.Index);
            return new GameData(
                headers,
                headers.Select(header => header.Matrix).Distinct().ToDictionary(number => number, number => ReadGrid(pokeplatinumDir, groups[number], ids)),
                ReadEvents(pokeplatinumDir, labels, ids),
                [GalleryOverTheDiningRoomDoor],
                StagesOfTheStory,
                new() { [MouthUnderTheBridge] = "Wayward Cave's mouth, under the Cycling Road bridge" },
                WithoutAnchor,
                headers.Select(header => header.Encounters).OfType<int>().ToDictionary(id => id, id => new Dictionary<RomVersion, EncounterTable>
                {
                    [RomVersion.Platinum] = ReadEncounters(MapFile(pokeplatinumDir, labels[id], "encounters.json"), species),
                }));
        }

        private static List<Header> ReadHeaders(string pokeplatinumDir, string[] labels, JArray groups)
        {
            var matrices = groups.Index().ToDictionary(group => (string)group.Item["id"]!, group => group.Index);
            var areas = JObject.Parse(File.ReadAllText(Path.Combine(pokeplatinumDir, "res", "text", "location_names.json")))["messages"]!
                .ToDictionary(text => (string)text["id"]!, text => (string)text["en_US"]!);
            byte[] internalNames = File.ReadAllBytes(Path.Combine(pokeplatinumDir, "res", "prebuilt", "fielddata", "maptable", "mapname.bin"));
            return labels.Select((label, id) =>
            {
                var header = JObject.Parse(File.ReadAllText(MapFile(pokeplatinumDir, label, "header.json")));
                bool hasEncounters = File.Exists(MapFile(pokeplatinumDir, label, "encounters.json")) && !header.ContainsKey("overrideNoEncounters");
                return new Header(
                    id,
                    label[LabelPrefix.Length..],
                    Encoding.ASCII.GetString(internalNames, id * MapNameBytes, MapNameBytes).TrimEnd('\0'),
                    matrices[(string)header["mapGroup"]!],
                    hasEncounters ? id : null,
                    areas[(string)header["locationName"]!],
                    (bool)header["isFlyAllowed"]!);
            }).ToList();
        }

        private static Grid ReadGrid(string pokeplatinumDir, JToken group, Dictionary<string, int> ids)
        {
            var owners = group["headers"]!.Select(row => row.Select(label => (ushort)ids[(string)label!]).ToArray()).ToArray();
            var land = group["maps"]!
                .Select(row => row.Select(chunk => (string)chunk! == NoChunk ? null : File.ReadAllBytes(LandFile(pokeplatinumDir, (string)chunk!))).ToArray())
                .ToArray();
            return Grid.FromLand(owners.Length == 0 ? null : owners, land);
        }

        private static List<(Person[] People, WarpEvent[] Warps)> ReadEvents(string pokeplatinumDir, string[] labels, Dictionary<string, int> ids)
        {
            var files = labels
                .Select(label => MapFile(pokeplatinumDir, label, "events.json"))
                .Select(file => JObject.Parse(File.ReadAllText(File.Exists(file) ? file : MapFile(pokeplatinumDir, labels[0], "events.json"))))
                .ToList();
            var warpIds = files.Select(file => file["warp_events"]!.Select(warp => (string)warp["id"]!).ToList()).ToList();
            WarpEvent ReadWarp(JToken warp)
            {
                int to = ids[(string)warp["dest_header_id"]!];
                return new WarpEvent((int)warp["x"]!, (int)warp["z"]!, to, to == LiftDestination ? 0 : warpIds[to].IndexOf((string)warp["dest_warp_id"]!));
            }
            return files.Select(file => (file["object_events"]!.Select(ReadPerson).ToArray(), file["warp_events"]!.Select(ReadWarp).ToArray())).ToList();
        }

        // A clone, the copy of a person on the next map, has no hidden_flag.
        private static Person ReadPerson(JToken person) => new(
            (int)person["x"]!,
            (int)person["z"]!,
            (int)person["movement_range_x"]!,
            (int)person["movement_range_z"]!,
            ObstacleScripts.Contains((string?)person["script"]),
            MayBeHidden: (string?)person["hidden_flag"] != NoFlag);

        private static EncounterTable ReadEncounters(string file, Dictionary<string, int> species)
        {
            var table = JObject.Parse(File.ReadAllText(file));
            int SpeciesId(JToken name) => species[(string)name!];
            (int Rate, (int Species, int MinLevel, int MaxLevel)[] Slots) Water(string kind) => (
                (int)table[$"{kind}_rate"]!,
                table[$"{kind}_encounters"]!.Select(slot => (SpeciesId(slot["species"]!), (int)slot["level_min"]!, (int)slot["level_max"]!)).ToArray());
            return new EncounterTable(
                (int)table["land_rate"]!,
                table["land_encounters"]!.Select(slot => (SpeciesId(slot["species"]!), (int)slot["level"]!)).ToArray(),
                table["day"]!.Select(SpeciesId).ToArray(),
                table["night"]!.Select(SpeciesId).ToArray(),
                new()
                {
                    [Modality.Surf] = Water("surf"),
                    [Modality.OldRod] = Water("old_rod"),
                    [Modality.GoodRod] = Water("good_rod"),
                    [Modality.SuperRod] = Water("super_rod"),
                });
        }

        private static string MapFile(string pokeplatinumDir, string label, string file) =>
            Path.Combine(pokeplatinumDir, "res", "field", "maps", label[LabelPrefix.Length..].ToLowerInvariant(), file);

        private static string LandFile(string pokeplatinumDir, string chunk) =>
            Path.Combine(pokeplatinumDir, "res", "field", "mapmodels", "data", $"map_data_{chunk["MAP_".Length..]}.bin");
    }
}
