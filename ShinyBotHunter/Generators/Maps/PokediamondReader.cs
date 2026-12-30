using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using static ShinyBotHunter.Generators.Maps.DpMapProcessor;

namespace ShinyBotHunter.Generators.Maps
{
    internal static class PokediamondReader
    {
        private const int ScriptCutTree = 10000;
        private const int ScriptStrengthBoulder = 10002;
        private const ushort NoChunk = 0xFFFF;
        private const int MapNameBytes = 16;
        private const int Route206 = 350;
        private const int LandRateWord = 0;
        private const int LandSlots = 12;
        private const int DaySpeciesWord = 27;
        private const int NightSpeciesWord = 29;
        private const int ReplacedSlots = 2;
        private const int WaterSlots = 5;

        private static readonly Dictionary<Modality, int> WaterRateWords = new()
        {
            [Modality.Surf] = 51,
            [Modality.OldRod] = 73,
            [Modality.GoodRod] = 84,
            [Modality.SuperRod] = 95,
        };

        private static readonly (int Map, int X, int Y) GalleryOverTheDiningRoomDoor = (295, 9, 4);

        // Wayward Cave's mouth lies under the Cycling Road bridge; the map is flat, so its node would join the bridge to the ground.
        private static readonly (int Map, int X, int Y) MouthUnderTheBridge = (Route206, 299, 611);

        private static readonly Dictionary<int, string> RuinManiacCaveStages = new()
        {
            [286] = "Ruin Maniac Cave Stage 1",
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

        internal static GameData Read(string pokediamondDir)
        {
            string fieldDataDir = Path.Combine(pokediamondDir, "files", "fielddata");
            var rows = ReadHeaders(pokediamondDir);
            var headers = rows.Select(row => row.Header).ToList();
            return new GameData(
                headers,
                headers.Select(header => header.Matrix).Distinct().ToDictionary(number => number, number => ReadMatrix(fieldDataDir, number)),
                rows.Select(row => ReadEvents(fieldDataDir, row.Events)).ToList(),
                [GalleryOverTheDiningRoomDoor],
                RuinManiacCaveStages,
                new() { [MouthUnderTheBridge] = "Wayward Cave's mouth, under the Cycling Road bridge" },
                WithoutAnchor,
                headers.Select(header => header.Encounters).OfType<int>().Distinct().ToDictionary(number => number, number => new Dictionary<RomVersion, EncounterTable>
                {
                    [RomVersion.Diamond] = ReadEncounters(fieldDataDir, "d_enc_data", number),
                    [RomVersion.Pearl] = ReadEncounters(fieldDataDir, "p_enc_data", number),
                }));
        }

        private static List<(Header Header, int Events)> ReadHeaders(string pokediamondDir)
        {
            var row = new Regex(@"NARC_map_matrix_narc_(\d+)_bin,.*? (?:0xFFFF|ENCDATA\(NARC_d_enc_data_narc_(\d+)_bin, \w+\)), NARC_zone_event_release_narc_(\d+)_bin, (MAPSEC_\w+),.*, (\w+) \}, // MAP_(\w+)");
            byte[] internalNames = File.ReadAllBytes(Path.Combine(pokediamondDir, "files", "fielddata", "maptable", "mapname.bin"));
            var sections = Regex.Matches(File.ReadAllText(Path.Combine(pokediamondDir, "include", "constants", "map_sections.h")), @"#define (MAPSEC_\w+)\s+(\d+)")
                .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);
            var areas = XDocument.Load(Path.Combine(pokediamondDir, "files", "msgdata", "msg", "narc_0382.gmm")).Descendants("row")
                .ToDictionary(text => text.Attribute("index")!.Value, text => text.Elements("language").Single(language => language.Attribute("name")!.Value == "English").Value);
            return File.ReadLines(Path.Combine(pokediamondDir, "arm9", "src", "map_header.c"))
                .Select(line => row.Match(line))
                .Where(match => match.Success)
                .Select((match, id) => (new Header(
                    id,
                    match.Groups[6].Value,
                    Encoding.ASCII.GetString(internalNames, id * MapNameBytes, MapNameBytes).TrimEnd('\0'),
                    int.Parse(match.Groups[1].Value),
                    match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : null,
                    areas[sections[match.Groups[4].Value]],
                    match.Groups[5].Value == "TRUE"), int.Parse(match.Groups[3].Value)))
                .ToList();
        }

        private static Grid ReadMatrix(string fieldDataDir, int number)
        {
            using var reader = new BinaryReader(File.OpenRead(NarcFile(fieldDataDir, "mapmatrix", "map_matrix", number)));
            int width = reader.ReadByte();
            int height = reader.ReadByte();
            bool hasMapIds = reader.ReadBoolean();
            bool hasAltitudes = reader.ReadBoolean();
            reader.ReadString();
            ushort[][] ReadChunks() => Enumerable.Range(0, height).Select(_ => Enumerable.Range(0, width).Select(_ => reader.ReadUInt16()).ToArray()).ToArray();
            var owners = hasMapIds ? ReadChunks() : null;
            reader.ReadBytes(hasAltitudes ? width * height : 0);
            var land = ReadChunks()
                .Select(row => row.Select(chunk => chunk == NoChunk ? null : File.ReadAllBytes(NarcFile(fieldDataDir, "land_data", "land_data_release", chunk))).ToArray())
                .ToArray();
            return Grid.FromLand(owners, land);
        }

        // Sections, each after its count: signs (20 bytes), people (32: id, sprite, movement, type, flag, script, facing, 3 values, ranges, x, y, height), warps (12).
        private static (Person[] People, WarpEvent[] Warps) ReadEvents(string fieldDataDir, int number)
        {
            using var reader = new BinaryReader(File.OpenRead(NarcFile(fieldDataDir, "eventdata", "zone_event_release", number)));
            reader.ReadBytes(reader.ReadInt32() * 20);
            var people = new Person[reader.ReadInt32()];
            for (int i = 0; i < people.Length; i++)
            {
                ushort[] fields = Enumerable.Range(0, 16).Select(_ => reader.ReadUInt16()).ToArray();
                bool isObstacle = fields[5] is >= ScriptCutTree and <= ScriptStrengthBoulder;
                people[i] = new Person(fields[12], fields[13], fields[10], fields[11], isObstacle, MayBeHidden: fields[4] != 0);
            }
            var warps = new WarpEvent[reader.ReadInt32()];
            for (int i = 0; i < warps.Length; i++)
            {
                warps[i] = new WarpEvent(reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16());
                reader.ReadInt32();
            }
            return (people, warps);
        }

        private static EncounterTable ReadEncounters(string fieldDataDir, string archive, int number)
        {
            int[] words = MemoryMarshal.Cast<byte, int>(File.ReadAllBytes(NarcFile(fieldDataDir, "encountdata", archive, number))).ToArray();
            (int Species, int MinLevel, int MaxLevel) WaterSlot(int rateWord, int slot)
            {
                int levels = words[rateWord + 1 + slot * 2];
                return (words[rateWord + 2 + slot * 2], (levels >> 8) & 0xFF, levels & 0xFF);
            }
            return new EncounterTable(
                words[LandRateWord],
                Enumerable.Range(0, LandSlots).Select(slot => (words[LandRateWord + 2 + slot * 2], words[LandRateWord + 1 + slot * 2])).ToArray(),
                words[DaySpeciesWord..(DaySpeciesWord + ReplacedSlots)],
                words[NightSpeciesWord..(NightSpeciesWord + ReplacedSlots)],
                WaterRateWords.ToDictionary(table => table.Key, table => (words[table.Value], Enumerable.Range(0, WaterSlots).Select(slot => WaterSlot(table.Value, slot)).ToArray())));
        }

        private static string NarcFile(string fieldDataDir, string folder, string archive, int number) => Path.Combine(fieldDataDir, folder, archive, $"narc_{number:D4}.bin");
    }
}
