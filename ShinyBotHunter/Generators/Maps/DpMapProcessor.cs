using Newtonsoft.Json;
using ShinyBotHunter.Pathfinding;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ShinyBotHunter.Generators.Maps
{
    // Writes Data/DP from a pret/pokediamond checkout. Bot map id = the lowest game map id among those a player can cross between without a warp.
    public class DpMapProcessor
    {
        private const byte TALL_GRASS = 0x02;
        private const byte VERY_TALL_GRASS = 0x03;
        private const byte CAVE_FLOOR = 0x08;
        private const byte OLD_CHATEAU_FLOOR = 0x0B;
        private const byte WATER_RIVER = 0x10;
        private const byte WATERFALL = 0x13;
        private const byte WATER_SEA = 0x15;
        private const byte ICE = 0x20;
        private const byte JUMP_EAST = 0x38;
        private const byte JUMP_WEST = 0x39;
        private const byte JUMP_SOUTH = 0x3B;
        private const byte ROCK_CLIMB_N_S = 0x4B;
        private const byte ROCK_CLIMB_E_W = 0x4C;
        private const byte WARP_STAIRS_EAST = 0x5E;
        private const byte WARP_PANEL = 0x67;
        private const byte DOOR = 0x69;
        private const byte ESCALATOR = 0x6B;
        private const byte WARP_NORTH = 0x6E;
        private const byte WARP_SOUTH = 0x6F;
        private const byte BRIDGE_START = 0x70;
        private const byte BRIDGE = 0x71;
        private const byte BRIDGE_OVER_SNOW = 0x75;
        private const byte BIKE_BRIDGE_N_S = 0x76;
        private const byte BIKE_BRIDGE_E_W_OVER_SAND = 0x7D;
        private const byte SNOW_DEEP = 0xA1;
        private const byte SNOW_SHALLOW = 0xA8;
        private const byte BIKE_SLOPE_TOP = 0xD9;
        private const byte BIKE_SLOPE_BOTTOM = 0xDA;
        private const byte MART_SHELF = 0xE5;

        private const int ScriptCutTree = 10000;
        private const int ScriptStrengthBoulder = 10002;
        private const ushort BlockedBit = 0x8000;
        private const ushort NoChunk = 0xFFFF;
        private const int LiftDestination = 4095;
        private const int ChunkSize = 32;
        private const int LandHeaderBytes = 16;
        private const int MapNameBytes = 16;
        private const int Overworld = 0;

        private static readonly (int Map, int X, int Y) GalleryOverTheDiningRoomDoor = (295, 9, 4);

        private static readonly Dictionary<int, string> RuinManiacCaveStages = new()
        {
            [286] = "Ruin Maniac Cave Stage 1",
            [512] = "Ruin Maniac Cave Stage 2",
            [513] = "Ruin Maniac Cave Stage 3 (Maniac Tunnel)",
        };

        internal record Header(int Id, string Name, string InternalName, int Matrix, int Events, int? Encounters, string Area, bool CanFly);

        internal record Warp(int Map, int X, int Y, byte Behaviour, int ToMap, int ToX, int ToY, byte ToBehaviour);

        private record WarpEvent(int X, int Y, int ToMap, int ToWarp);

        private record Person(int Flag, int Script, int RangeX, int RangeY, int X, int Y)
        {
            public bool IsObstacle => Script is >= ScriptCutTree and <= ScriptStrengthBoulder;
            public bool IsFlagged => !IsObstacle && Flag != 0;
            public bool Walks => !IsObstacle && Flag == 0 && (RangeX != 0 || RangeY != 0);
        }

        private readonly string fieldDataDir;
        private readonly string outputDir;
        private readonly List<Header> headers;
        private readonly List<(Person[] People, WarpEvent[] Warps)> events;
        private readonly Dictionary<int, int> botMapIds = new();
        private readonly SortedDictionary<int, ushort[][]> tilesByBotMap = new();

        public DpMapProcessor(string pokediamondDir, string outputDir)
        {
            this.outputDir = outputDir;
            fieldDataDir = Path.Combine(pokediamondDir, "files", "fielddata");
            headers = ReadHeaders(pokediamondDir);
            events = headers.Select(header => ReadEvents(header.Events)).ToList();
            foreach (var maps in headers.GroupBy(header => header.Matrix))
            {
                var (chunkMaps, tiles) = ReadMatrix(maps.Key);
                if (chunkMaps is null)
                {
                    foreach (var header in maps)
                    {
                        botMapIds[header.Id] = header.Id;
                        tilesByBotMap[header.Id] = tiles;
                    }
                    continue;
                }
                var areas = Areas(chunkMaps, tiles);
                int AreaOf(int id) => areas.GetValueOrDefault(id, maps.First().Id);
                foreach (var header in maps)
                {
                    botMapIds[header.Id] = AreaOf(header.Id);
                }
                foreach (int area in maps.Select(header => AreaOf(header.Id)).Distinct())
                {
                    tilesByBotMap[area] = tiles
                        .Select((row, y) => row.Select((tile, x) => AreaOf(chunkMaps[y / ChunkSize][x / ChunkSize]) == area ? tile : BlockedBit).ToArray())
                        .ToArray();
                }
            }
        }

        internal static List<Header> ReadHeaders(string pokediamondDir)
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
                .Select((match, id) => new Header(
                    id,
                    match.Groups[6].Value,
                    Encoding.ASCII.GetString(internalNames, id * MapNameBytes, MapNameBytes).TrimEnd('\0'),
                    int.Parse(match.Groups[1].Value),
                    int.Parse(match.Groups[3].Value),
                    match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : null,
                    areas[sections[match.Groups[4].Value]],
                    match.Groups[5].Value == "TRUE"))
                .ToList();
        }

        internal static byte KindOf(ushort tile) => (byte)tile switch
        {
            DOOR or WARP_NORTH or WARP_PANEL or ESCALATOR => Constant.MAP_Portal1,
            JUMP_EAST => Constant.MAP_RightLedge,
            JUMP_WEST => Constant.MAP_LeftLedge,
            JUMP_SOUTH => Constant.MAP_DownLedge,
            _ when (tile & BlockedBit) != 0 => Constant.MAP_Blocked,
            ICE or (>= BIKE_BRIDGE_N_S and <= BIKE_BRIDGE_E_W_OVER_SAND) or (>= SNOW_DEEP and <= SNOW_SHALLOW)
                or BIKE_SLOPE_TOP or BIKE_SLOPE_BOTTOM or MART_SHELF => Constant.MAP_Blocked,
            >= WARP_STAIRS_EAST and <= WARP_SOUTH => Constant.MAP_Portal2,
            TALL_GRASS or VERY_TALL_GRASS => Constant.MAP_Grass,
            CAVE_FLOOR or OLD_CHATEAU_FLOOR => Constant.MAP_CaveFloor,
            WATER_RIVER or WATER_SEA => Constant.MAP_Surf,
            WATERFALL => Constant.MAP_Waterfall,
            BRIDGE_START => Constant.MAP_BridgeStart,
            >= BRIDGE and <= BRIDGE_OVER_SNOW => Constant.MAP_Bridge,
            _ => Constant.MAP_Free,
        };

        private static bool CanCross(ushort tile) => (byte)tile switch
        {
            >= WARP_STAIRS_EAST and <= WARP_SOUTH => false,
            JUMP_EAST or JUMP_WEST or JUMP_SOUTH or ROCK_CLIMB_N_S or ROCK_CLIMB_E_W => true,
            _ => (tile & BlockedBit) == 0,
        };

        internal static Dictionary<int, int> Areas(ushort[][] chunkMaps, ushort[][] tiles)
        {
            var areas = new Dictionary<int, int>();
            for (int y = 0; y < tiles.Length; y++)
            {
                for (int x = 0; x < tiles[y].Length; x++)
                {
                    if (!CanCross(tiles[y][x]))
                    {
                        continue;
                    }
                    int map = chunkMaps[y / ChunkSize][x / ChunkSize];
                    areas.TryAdd(map, map);
                    if (x > 0 && CanCross(tiles[y][x - 1]))
                    {
                        Join(areas, map, chunkMaps[y / ChunkSize][(x - 1) / ChunkSize]);
                    }
                    if (y > 0 && CanCross(tiles[y - 1][x]))
                    {
                        Join(areas, map, chunkMaps[(y - 1) / ChunkSize][x / ChunkSize]);
                    }
                }
            }
            return areas;
        }

        private static void Join(Dictionary<int, int> areas, int map, int other)
        {
            int from = Math.Max(areas[map], areas[other]);
            int to = Math.Min(areas[map], areas[other]);
            if (from == to)
            {
                return;
            }
            foreach (int id in areas.Keys.Where(id => areas[id] == from).ToList())
            {
                areas[id] = to;
            }
        }

        internal Dictionary<int, Map> Build()
        {
            var maps = new Dictionary<int, Map>();
            foreach (var (id, tiles) in tilesByBotMap)
            {
                var map = new Map(tiles.Length, tiles[0].Length);
                for (int y = 0; y < map.Height; y++)
                {
                    for (int x = 0; x < map.Width; x++)
                    {
                        map[y, x] = KindOf(tiles[y][x]);
                    }
                }
                maps.Add(id, map);
            }
            foreach (var header in headers)
            {
                foreach (var person in events[header.Id].People.Where(person => !person.IsFlagged))
                {
                    Place(maps[botMapIds[header.Id]], person);
                }
            }
            var gallery = GalleryOverTheDiningRoomDoor;
            maps[botMapIds[gallery.Map]][gallery.Y, gallery.X] = Constant.MAP_Blocked;
            return maps;
        }

        internal IEnumerable<(int X, int Y)> ObjectTiles(int mapId) => events[mapId].People.Select(person => (person.X, person.Y));

        internal List<Warp> Warps()
        {
            var warps = new List<Warp>();
            foreach (var header in headers)
            {
                foreach (var warp in events[header.Id].Warps.Where(warp => warp.ToMap != LiftDestination))
                {
                    var to = events[warp.ToMap].Warps[warp.ToWarp];
                    warps.Add(new Warp(header.Id, warp.X, warp.Y, BehaviourAt(header.Id, warp), warp.ToMap, to.X, to.Y, BehaviourAt(warp.ToMap, to)));
                }
            }
            return warps;
        }

        public string Generate()
        {
            var maps = Build();
            Directory.CreateDirectory(outputDir);
            using (var writer = new BinaryWriter(new GZipStream(File.Create(Path.Combine(outputDir, "maps.bin")), CompressionLevel.SmallestSize)))
            {
                writer.Write(maps.Count);
                foreach (var (id, map) in maps)
                {
                    writer.Write(id);
                    writer.Write(map.Height);
                    writer.Write(map.Width);
                    foreach (byte[] row in map.Tiles)
                    {
                        writer.Write(row);
                    }
                }
            }
            var locationNames = LocationNames();
            var lookup = headers.ToDictionary(header => header.Id, header => new MapLookup
            {
                BotMapId = botMapIds[header.Id],
                InternalName = header.InternalName,
                Place = locationNames.GetValueOrDefault(header.Id) ?? (header.Matrix == Overworld || header.CanFly ? header.Area : $"{header.Area}, indoors"),
            });
            File.WriteAllText(Path.Combine(outputDir, "mapreverselookup.json"), JsonConvert.SerializeObject(lookup));
            File.WriteAllText(Path.Combine(outputDir, "boulders.json"), "{}");
            var names = new { Maps = locationNames, Groups = new Dictionary<string, string>() };
            File.WriteAllText(Path.Combine(outputDir, "map-names.json"), JsonConvert.SerializeObject(names, Formatting.Indented));
            return Report(maps, names.Maps.Count) + DpGraphProcessor.Write(outputDir, Warps());
        }

        private string Report(Dictionary<int, Map> maps, int nameCount)
        {
            var people = events.SelectMany(file => file.People).ToList();
            int obstacles = people.Count(person => person.IsObstacle);
            int flagged = people.Count(person => person.IsFlagged);
            int walking = people.Count(person => person.Walks);
            var warps = Warps();
            var report = new StringBuilder();
            report.AppendLine($"Maps: {maps.Count} from {headers.Count} headers, {maps.Values.Sum(map => map.Height * map.Width)} tiles, {nameCount} location names");
            report.AppendLine($"People: {people.Count}: {obstacles} trees, rocks and boulders blocked, {flagged} with an event flag left out, {walking} walking, {people.Count - obstacles - flagged - walking} standing");
            report.AppendLine($"Warps: {warps.Count}, and {events.Sum(file => file.Warps.Length) - warps.Count} with no destination");
            foreach (var kind in warps.GroupBy(warp => (warp.Behaviour, warp.ToBehaviour)).OrderBy(kind => kind.Key))
            {
                report.AppendLine($"  0x{kind.Key.Behaviour:X2} to 0x{kind.Key.ToBehaviour:X2}: {kind.Count()}");
            }
            return report.ToString();
        }

        private static void Place(Map map, Person person)
        {
            if (map[person.Y, person.X] is not (Constant.MAP_Portal1 or Constant.MAP_Portal2))
            {
                map[person.Y, person.X] = Constant.MAP_Blocked;
            }
            if (!person.Walks)
            {
                return;
            }
            for (int y = Math.Max(0, person.Y - person.RangeY); y <= Math.Min(map.Height - 1, person.Y + person.RangeY); y++)
            {
                for (int x = Math.Max(0, person.X - person.RangeX); x <= Math.Min(map.Width - 1, person.X + person.RangeX); x++)
                {
                    if (map[y, x] is Constant.MAP_Free or Constant.MAP_CaveFloor or Constant.MAP_Grass)
                    {
                        map[y, x] = Constant.MAP_WalkingTrainer;
                    }
                }
            }
        }

        private SortedDictionary<int, string> LocationNames()
        {
            var names = new SortedDictionary<int, string>();
            foreach (var area in headers.Where(header => header.Encounters is not null).GroupBy(header => header.Area))
            {
                var words = area.ToDictionary(header => header.Id, header => header.Name.Split('_'));
                string[] first = words.Values.First();
                int shared = Enumerable.Range(0, first.Length + 1).Last(count => words.Values.All(name => name.Take(count).SequenceEqual(first.Take(count))));
                foreach (var (id, name) in words)
                {
                    names.Add(id, RuinManiacCaveStages.GetValueOrDefault(id) ?? string.Join(' ', name.Skip(shared).Select(Word).Prepend(area.Key)));
                }
            }
            return names;
        }

        private static string Word(string word) => word.Any(char.IsDigit) ? word : word[0] + word[1..].ToLowerInvariant();

        private byte BehaviourAt(int mapId, WarpEvent warp) => (byte)tilesByBotMap[botMapIds[mapId]][warp.Y][warp.X];

        private (ushort[][]? ChunkMaps, ushort[][] Tiles) ReadMatrix(int number)
        {
            using var reader = new BinaryReader(File.OpenRead(NarcFile("mapmatrix", "map_matrix", number)));
            int width = reader.ReadByte();
            int height = reader.ReadByte();
            bool hasMapIds = reader.ReadBoolean();
            bool hasAltitudes = reader.ReadBoolean();
            reader.ReadString();
            var chunkMaps = hasMapIds
                ? Enumerable.Range(0, height).Select(_ => Enumerable.Range(0, width).Select(_ => reader.ReadUInt16()).ToArray()).ToArray()
                : null;
            reader.ReadBytes(hasAltitudes ? width * height : 0);
            var tiles = Enumerable.Range(0, height * ChunkSize).Select(_ => new ushort[width * ChunkSize]).ToArray();
            for (int chunk = 0; chunk < width * height; chunk++)
            {
                ushort land = reader.ReadUInt16();
                byte[]? bytes = land == NoChunk ? null : File.ReadAllBytes(NarcFile("land_data", "land_data_release", land));
                for (int tile = 0; tile < ChunkSize * ChunkSize; tile++)
                {
                    tiles[chunk / width * ChunkSize + tile / ChunkSize][chunk % width * ChunkSize + tile % ChunkSize]
                        = bytes is null ? BlockedBit : BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(LandHeaderBytes + tile * 2));
                }
            }
            return (chunkMaps, tiles);
        }

        // Sections, each after its count: signs (20 bytes), people (32: id, sprite, movement, type, flag, script, facing, 3 values, ranges, x, y, height), warps (12).
        private (Person[] People, WarpEvent[] Warps) ReadEvents(int number)
        {
            using var reader = new BinaryReader(File.OpenRead(NarcFile("eventdata", "zone_event_release", number)));
            reader.ReadBytes(reader.ReadInt32() * 20);
            var people = new Person[reader.ReadInt32()];
            for (int i = 0; i < people.Length; i++)
            {
                ushort[] fields = Enumerable.Range(0, 16).Select(_ => reader.ReadUInt16()).ToArray();
                people[i] = new Person(fields[4], fields[5], fields[10], fields[11], fields[12], fields[13]);
            }
            var warps = new WarpEvent[reader.ReadInt32()];
            for (int i = 0; i < warps.Length; i++)
            {
                warps[i] = new WarpEvent(reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16());
                reader.ReadInt32();
            }
            return (people, warps);
        }

        private string NarcFile(string folder, string archive, int number) => Path.Combine(fieldDataDir, folder, archive, $"narc_{number:D4}.bin");
    }
}
