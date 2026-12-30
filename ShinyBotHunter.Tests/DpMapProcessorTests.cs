using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ShinyBotHunter.Generators.Maps;
using ShinyBotHunter.Pathfinding;
using System.Buffers.Binary;

namespace ShinyBotHunter.Tests
{
    // In the collection because MapService opens maps.bin without read sharing, as StaticEncounterRunTests says.
    [Collection("macro-registry")]
    public class DpMapProcessorTests
    {
        private const int Overworld = 342;
        private const int Route201 = 342;
        private const int Sandgem = 418;
        private const int PokemonCenter = 420;
        private const int PokemonCenter2F = 421;
        private const int AssistantHouse1F = 423;
        private const int AssistantHouse2F = 424;
        private const int OldChateau = 295;

        private const int FlagField = 4;
        private const int ScriptField = 5;

        private const ushort Blocked = 0x8000;
        private const byte StairsEast = 0x5E;
        private const byte StairsWest = 0x5F;
        private const byte SideEntranceEast = 0x62;
        private const byte Mat = 0x65;
        private const byte WarpPanel = 0x67;
        private const byte Door = 0x69;
        private const byte Escalator = 0x6A;
        private const byte StoreEscalator = 0x6B;
        private const byte NorthExit = 0x6E;
        private const byte SouthExit = 0x6F;
        private const byte LedgeEast = 0x38;
        private const byte LedgeWest = 0x39;
        private const byte LedgeSouth = 0x3B;
        private const byte RockClimb = 0x4B;
        private const byte Ice = 0x20;
        private const byte BikeBridgeFirst = 0x76;
        private const byte BikeBridgeLast = 0x7D;
        private const byte SnowFirst = 0xA1;
        private const byte MudWithGrass = 0xA6;
        private const byte SnowLast = 0xA8;
        private const byte BikeSlopeTop = 0xD9;
        private const byte BikeSlopeBottom = 0xDA;
        private const byte Shelf = 0xE5;
        private const byte TallGrass = 0x02;
        private const byte VeryTallGrass = 0x03;
        private const byte CaveFloor = 0x08;
        private const byte OldChateauFloor = 0x0B;
        private const byte River = 0x10;
        private const byte Sea = 0x15;
        private const byte Waterfall = 0x13;
        private const byte BridgeStart = 0x70;
        private const byte BridgeFirst = 0x71;
        private const byte BridgeLast = 0x75;
        private const byte Sand = 0x21;

        private static readonly string Committed = Path.Combine(RepoPaths.AppProject, "Data", "DP");
        private static readonly string Fixture = Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "pokediamond");

        private static DpMapProcessor Processor(string checkout) => new(PokediamondReader.Read(checkout), Path.Combine(Path.GetTempPath(), "unused"));

        [Theory]
        [InlineData(Door, Constant.MAP_Portal1)]
        [InlineData(Door | Blocked, Constant.MAP_Portal1)]
        [InlineData(NorthExit, Constant.MAP_Portal1)]
        [InlineData(WarpPanel, Constant.MAP_Portal1)]
        [InlineData(StoreEscalator, Constant.MAP_Portal1)]
        [InlineData(LedgeEast, Constant.MAP_RightLedge)]
        [InlineData(LedgeWest, Constant.MAP_LeftLedge)]
        [InlineData(LedgeSouth, Constant.MAP_DownLedge)]
        [InlineData(LedgeSouth | Blocked, Constant.MAP_DownLedge)]
        [InlineData(Blocked, Constant.MAP_Blocked)]
        [InlineData(RockClimb | Blocked, Constant.MAP_Blocked)]
        [InlineData(TallGrass | Blocked, Constant.MAP_Blocked)]
        [InlineData(Ice, Constant.MAP_Blocked)]
        [InlineData(BikeBridgeFirst, Constant.MAP_Blocked)]
        [InlineData(BikeBridgeLast, Constant.MAP_Blocked)]
        [InlineData(SnowFirst, Constant.MAP_Blocked)]
        [InlineData(MudWithGrass, Constant.MAP_Blocked)]
        [InlineData(SnowLast, Constant.MAP_Blocked)]
        [InlineData(BikeSlopeTop, Constant.MAP_Blocked)]
        [InlineData(BikeSlopeBottom, Constant.MAP_Blocked)]
        [InlineData(Shelf, Constant.MAP_Blocked)]
        [InlineData(StairsEast, Constant.MAP_Portal2)]
        [InlineData(SideEntranceEast, Constant.MAP_Portal2)]
        [InlineData(SideEntranceEast | Blocked, Constant.MAP_Blocked)]
        [InlineData(Escalator, Constant.MAP_Portal2)]
        [InlineData(SouthExit, Constant.MAP_Portal2)]
        [InlineData(TallGrass, Constant.MAP_Grass)]
        [InlineData(VeryTallGrass, Constant.MAP_Grass)]
        [InlineData(CaveFloor, Constant.MAP_CaveFloor)]
        [InlineData(OldChateauFloor, Constant.MAP_CaveFloor)]
        [InlineData(River, Constant.MAP_Surf)]
        [InlineData(Sea, Constant.MAP_Surf)]
        [InlineData(Waterfall, Constant.MAP_Waterfall)]
        [InlineData(BridgeStart, Constant.MAP_BridgeStart)]
        [InlineData(BridgeFirst, Constant.MAP_Bridge)]
        [InlineData(BridgeLast, Constant.MAP_Bridge)]
        [InlineData(0, Constant.MAP_Free)]
        [InlineData(Sand, Constant.MAP_Free)]
        public void KindOf_FollowsTheBehaviourTable(int tile, byte kind)
        {
            Assert.Equal(kind, DpMapProcessor.KindOf((ushort)tile));
        }

        [Theory]
        [InlineData(0, 5)]
        [InlineData(Sea, 5)]
        [InlineData(LedgeEast | Blocked, 5)]
        [InlineData(RockClimb | Blocked, 5)]
        [InlineData(SnowFirst, 5)]
        [InlineData(Door, 7)]
        [InlineData(Blocked, 7)]
        public void Areas_JoinWhereAPlayerCanCross(int borderTile, int area)
        {
            ushort[][] tiles = [Enumerable.Repeat(Blocked, 64).ToArray()];
            (tiles[0][31], tiles[0][32], tiles[0][33]) = (0, (ushort)borderTile, 0);

            var areas = DpMapProcessor.Areas([[7, 5]], tiles);

            Assert.Equal((area, 5), (areas[7], areas[5]));
        }

        [Fact]
        public void Areas_AMapInTwoParts_JoinsBothItsNeighbours()
        {
            ushort[][] tiles = Enumerable.Range(0, 128).Select(_ => new[] { Blocked }).ToArray();
            foreach (int y in new[] { 31, 32, 95, 96 })
            {
                tiles[y][0] = 0;
            }

            var areas = DpMapProcessor.Areas([[9], [8], [7], [9]], tiles);

            Assert.Equal((7, 7, 7), (areas[7], areas[8], areas[9]));
        }

        [Fact]
        public void Route201_Rows_AreTheGames()
        {
            Map map = Processor(Fixture).Build()[Overworld];

            Assert.All(Enumerable.Range(140, 9), x => Assert.Equal(Constant.MAP_Grass, map[844, x]));
            Assert.Equal(Constant.MAP_Free, map[844, 149]);
            Assert.Equal(Constant.MAP_Free, map[844, 150]);
            Assert.All(Enumerable.Range(149, 5), x => Assert.Equal(Constant.MAP_DownLedge, map[848, x]));
        }

        [Fact]
        public void BlockedTiles_AreTheGames()
        {
            var data = PokediamondReader.Read(Fixture);
            static byte Tile(DpMapProcessor.GameData game) => new DpMapProcessor(game, "unused").Build()[Overworld][844, 150];

            Assert.Equal(Constant.MAP_Free, Tile(data));
            Assert.Equal(Constant.MAP_Blocked, Tile(data with { BlockedTiles = [(Route201, 150, 844)] }));
        }

        [Fact]
        public void SandgemsFiveDoors_AreListedWithBothTiles()
        {
            var processor = Processor(Fixture);

            Map map = processor.Build()[Overworld];
            var doors = processor.Warps().Where(warp => warp.Map == Sandgem).ToList();

            Assert.Equal([(187, 842, 419), (177, 842, 420), (168, 842, 422), (176, 854, 423), (167, 854, 425)], doors.Select(door => (door.X, door.Y, door.ToMap)));
            Assert.All(doors, door => Assert.Equal((Door, Mat), (door.Behaviour, door.ToBehaviour)));
            Assert.All(doors, door => Assert.Equal(Constant.MAP_Portal1, map[door.Y, door.X]));
            Assert.Equal((8, 12), (doors[1].ToX, doors[1].ToY));
        }

        [Fact]
        public void PokemonCenterExit_LeadsBackToTheDoor()
        {
            var processor = Processor(Fixture);

            Map map = processor.Build()[PokemonCenter];

            Assert.Contains(new DpMapProcessor.Warp(PokemonCenter, 8, 12, Mat, Sandgem, 177, 842, Door), processor.Warps());
            Assert.Equal(Constant.MAP_Portal2, map[12, 8]);
        }

        [Fact]
        public void Warps_OfOtherKinds_AreListed()
        {
            var warps = Processor(Fixture).Warps();

            Assert.Contains(warps, warp => (warp.Map, warp.ToMap, warp.Behaviour, warp.ToBehaviour) == (PokemonCenter, PokemonCenter2F, Escalator, Escalator));
            Assert.Contains(warps, warp => (warp.Map, warp.ToMap, warp.Behaviour, warp.ToBehaviour) == (AssistantHouse1F, AssistantHouse2F, StairsWest, StairsEast));
        }

        [Fact]
        public void StandingPerson_Blocks()
        {
            Assert.Equal(Constant.MAP_Blocked, Processor(Fixture).Build()[Overworld][847, 153]);
        }

        [Fact]
        public void WalkingPerson_PricesTheRange()
        {
            Map map = Processor(Fixture).Build()[Overworld];

            Assert.Equal(
                [Constant.MAP_Blocked, Constant.MAP_WalkingTrainer, Constant.MAP_Blocked, Constant.MAP_WalkingTrainer, Constant.MAP_WalkingTrainer],
                map.Tiles[854][169..174]);
        }

        [Fact]
        public void FlaggedPerson_IsLeftOut()
        {
            Map map = Processor(Fixture).Build()[Overworld];

            Assert.Equal(Constant.MAP_Free, map[845, 168]);
            Assert.Equal(Constant.MAP_Portal1, map[842, 168]);
        }

        [Fact]
        public void FlaggedRock_IsBlocked()
        {
            Map map = OverworldWithSandgemPerson(4, ScriptField, 10300, 10001);

            Assert.Equal(Constant.MAP_Blocked, map[845, 168]);
        }

        [Fact]
        public void StandingPerson_OnAWarp_LeavesTheWarp()
        {
            Map map = OverworldWithSandgemPerson(3, FlagField, 437, 0);

            Assert.Equal(Constant.MAP_Portal1, map[842, 168]);
        }

        [Fact]
        public void CaveFloor_IsWalkedOn()
        {
            int CostAcross(byte kind)
            {
                var map = new Map(1, 5);
                Array.Fill(map.Tiles[0], kind);
                return new TileSearch(new MapService(new Dictionary<int, Map> { [1] = map }))
                    .ASearch(1, 0, 0, 4, 0, new Capability(), (byte)Direction.Right, internalId: true)!.Cost;
            }

            Assert.Equal(CostAcross(Constant.MAP_Free), CostAcross(Constant.MAP_CaveFloor));
        }

        [Fact]
        public void RouteAndTown_AreOneArea()
        {
            WithGeneratedData((_, service) =>
            {
                Assert.Equal(Overworld, service.GetMapLookup(Route201).BotMapId);
                Assert.Equal(Overworld, service.GetMapLookup(Sandgem).BotMapId);
                Assert.Equal(PokemonCenter, service.GetMapLookup(PokemonCenter).BotMapId);
                Map overworld = service.GetMap(Overworld, internalId: true);
                Assert.Equal((960, 960), (overworld.Height, overworld.Width));
            });
        }

        [Fact]
        public void Generate_LoadsThroughMapService()
        {
            WithGeneratedData((directory, service) =>
            {
                foreach (var (id, map) in Processor(Fixture).Build())
                {
                    Assert.Equal(map.Tiles, service.GetMap(id, internalId: true).Tiles);
                }
                Assert.Equal("T02PC0101", service.GetMapLookup(PokemonCenter).InternalName);
                JObject names = JObject.Parse(File.ReadAllText(Path.Combine(directory, "map-names.json")));
                Assert.Equal("Route 201", (string)names["Maps"]![Route201.ToString()]!);
                Assert.Empty(names["Groups"]!);
            });
        }

        [Theory]
        [InlineData(Route201, "Route 201")]
        [InlineData(Sandgem, "Sandgem Town")]
        [InlineData(PokemonCenter, "Sandgem Town, indoors")]
        [InlineData(PokemonCenter2F, "Sandgem Town, indoors")]
        public void Places_AreTheNamesThePlayerKnows(int map, string place)
        {
            WithGeneratedData((_, service) =>
            {
                Assert.Equal(place, service.GetMapLookup(map).Place);
                Assert.Equal("T02PC0101", service.GetMapLookup(PokemonCenter).InternalName);
            });
        }

        [Fact]
        public void CommittedData_OverworldAreas()
        {
            var maps = new MapService(Committed);
            int[] AreasOf(params int[] ids) => [.. ids.Select(id => maps.GetMapLookup(id).BotMapId)];

            Assert.Equal([3, 3, 3, 3], AreasOf(Route201, Sandgem, 411, 3));
            Assert.Equal([45, 86, 356, 388], AreasOf(45, 86, 356, 388));
            Assert.Equal([120, 120], AreasOf(399, 472));
            Assert.Equal([504, 504, 504, 504, 504, 504], AreasOf(504, 505, 506, 507, 508, 509));
            Assert.All(maps.GetGameMapIds(0), id => Assert.Equal("Mystery Zone", maps.GetMapLookup(id).Place));
            Assert.Equal("Floaroma Meadow", maps.GetMapLookup(256).Place);
        }

        [Fact]
        public void Place_IsNotWritten_WhereAGameHasNone()
        {
            var lookup = new MapLookup { BotMapId = 30, InternalName = "T20" };

            Assert.Equal("""{"BotMapId":30,"InternalName":"T20"}""", JsonConvert.SerializeObject(lookup));
            Assert.Equal("""{"BotMapId":30,"InternalName":"T20"}""", System.Text.Json.JsonSerializer.Serialize(lookup));
        }

        [Theory]
        [InlineData(9, 3)]
        [InlineData(1, 6)]
        [InlineData(17, 6)]
        public void CommittedData_OldChateausGallery_GoesRoundByTheStairs(int x, int y)
        {
            var path = new List<(int X, int Y)>();
            for (MapPoint? point = new TileSearch(new MapService(Committed)).ASearch(OldChateau, x, y, 9, 5, new Capability(), 0); point is not null; point = point.CameFrom)
            {
                path.Add((point.X, point.Y));
            }

            Assert.Equal([(9, 5), (9, 6)], path.Take(2));
            Assert.DoesNotContain((9, 4), path);
        }

        [Fact]
        public void CommittedData_RuinManiacCave_IsThreeStages()
        {
            JToken names = JObject.Parse(File.ReadAllText(Path.Combine(Committed, "map-names.json")))["Maps"]!;

            Assert.Equal(
                ["Ruin Maniac Cave Stage 1", "Ruin Maniac Cave Stage 2", "Ruin Maniac Cave Stage 3 (Maniac Tunnel)"],
                new[] { "286", "512", "513" }.Select(id => (string)names[id]!));
        }

        private static Map OverworldWithSandgemPerson(int person, int field, ushort from, ushort to)
        {
            string copy = Path.Combine(Path.GetTempPath(), "dpfixture-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string file in Directory.GetFiles(Fixture, "*", SearchOption.AllDirectories))
                {
                    string target = Path.Combine(copy, Path.GetRelativePath(Fixture, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target);
                }
                string eventFile = Path.Combine(copy, "files", "fielddata", "eventdata", "zone_event_release", "narc_0396.bin");
                byte[] events = File.ReadAllBytes(eventFile);
                Span<byte> value = events.AsSpan(8 + person * 32 + field * 2);
                Assert.Equal(from, BinaryPrimitives.ReadUInt16LittleEndian(value));
                BinaryPrimitives.WriteUInt16LittleEndian(value, to);
                File.WriteAllBytes(eventFile, events);

                return Processor(copy).Build()[Overworld];
            }
            finally
            {
                Directory.Delete(copy, recursive: true);
            }
        }

        private static void WithGeneratedData(Action<string, MapService> check)
        {
            string output = Path.Combine(Path.GetTempPath(), "dpmaps-" + Guid.NewGuid().ToString("N"));
            try
            {
                new DpMapProcessor(PokediamondReader.Read(Fixture), output).Generate();
                check(output, new MapService(output));
            }
            finally
            {
                Directory.Delete(output, recursive: true);
            }
        }
    }
}
