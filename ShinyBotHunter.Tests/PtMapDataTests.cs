using Newtonsoft.Json.Linq;
using ShinyBotHunter.Generators.Maps;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Tests
{
    [Collection("macro-registry")]
    public class PtMapDataTests
    {
        private const int Route201 = 1;
        private const int Sandgem = 2;
        private const int Mart = 3;
        private const int PokemonCenter = 4;
        private const int ResearchLab = 6;
        private const int CounterpartHouse = 7;
        private const int House = 9;
        private const int Overworld = Route201;

        private const int OldChateau = 295;
        private const int Route206 = 350;

        private const ushort Blocked = 0x8000;
        private const byte Mat = 0x65;
        private const byte Door = 0x69;

        private static readonly int[] TurnbackCaveRoomsWithoutEncounters = [268, 269, 270, 532];

        private static readonly string Committed = Path.Combine(RepoPaths.AppProject, "Data", "Pt");
        private static readonly string Fixture = Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "pokeplatinum");

        private static DpMapProcessor.GameData Read() => PokeplatinumReader.Read(Fixture) with { BlockedTiles = [] };

        private static DpMapProcessor Processor() => new(Read(), "unused");

        [Fact]
        public void Headers_ComeFromTheJson()
        {
            var headers = Read().Headers;

            Assert.Equal(new DpMapProcessor.Header(PokemonCenter, "SANDGEM_TOWN_POKECENTER_1F", "T02PC0101", Matrix: 1, Encounters: null, "Sandgem Town", CanFly: false), headers[PokemonCenter]);
            Assert.Equal(("ROUTE_201", "Route 201", true), (headers[Route201].Name, headers[Route201].Area, headers[Route201].CanFly));
            Assert.Equal([Route201], headers.Where(header => header.Encounters is not null).Select(header => header.Id));
        }

        [Fact]
        public void Route201_Rows_AreTheGames()
        {
            var map = Processor().Build()[Overworld];

            Assert.All(Enumerable.Range(140, 9), x => Assert.Equal(Constant.MAP_Grass, map[844, x]));
            Assert.All(Enumerable.Range(149, 2), x => Assert.Equal(Constant.MAP_Free, map[844, x]));
            Assert.All(Enumerable.Range(149, 5), x => Assert.Equal(Constant.MAP_DownLedge, map[848, x]));
        }

        [Fact]
        public void SandgemsFiveDoors_LeadInside()
        {
            var doors = Processor().Warps().Where(warp => warp.Map == Sandgem).ToList();

            Assert.Equal(
                [(187, 842, Mart), (177, 842, PokemonCenter), (168, 842, ResearchLab), (176, 854, CounterpartHouse), (167, 854, House)],
                doors.Select(door => (door.X, door.Y, door.ToMap)));
            Assert.All(doors, door => Assert.Equal((Door, Mat), (door.Behaviour, door.ToBehaviour)));
        }

        [Fact]
        public void PokemonCenterExit_LeadsBackToTheDoor()
        {
            Assert.Contains(new DpMapProcessor.Warp(PokemonCenter, 8, 12, Mat, Sandgem, 177, 842, Door), Processor().Warps());
        }

        [Fact]
        public void FlaggedPerson_IsLeftOut()
        {
            Assert.Contains(Read().Events[Sandgem].People, person => (person.X, person.Y, person.IsFlagged) == (168, 845, true));
            Assert.Equal(Constant.MAP_Free, Processor().Build()[Overworld][845, 168]);
        }

        [Fact]
        public void ClonedPerson_MayBeHidden()
        {
            var people = Read().Events[Sandgem].People;

            Assert.All(new[] { (179, 866), (183, 825), (151, 843), (153, 847) }, tile => Assert.True(people.Single(person => (person.X, person.Y) == tile).MayBeHidden));
        }

        [Theory]
        [InlineData(0x5A, Constant.MAP_Blocked)]
        [InlineData(0x5B, Constant.MAP_Blocked)]
        [InlineData(0x5C, Constant.MAP_Blocked)]
        [InlineData(0x5D, Constant.MAP_Blocked)]
        [InlineData(0xA9, Constant.MAP_Blocked)]
        [InlineData(0x1D, Constant.MAP_Free)]
        [InlineData(0x2C, Constant.MAP_Free)]
        [InlineData(0x2D, Constant.MAP_Free)]
        [InlineData(0x3C, Constant.MAP_Free)]
        [InlineData(0x3D, Constant.MAP_Free)]
        public void KindOf_PlatinumsTileKinds(int tile, byte kind)
        {
            Assert.Equal(kind, DpMapProcessor.KindOf((ushort)tile));
            Assert.Equal(Constant.MAP_Blocked, DpMapProcessor.KindOf((ushort)(tile | Blocked)));
        }

        [Fact]
        public void CommittedData_KeepsDiamondsMapIds()
        {
            var (platinum, diamond) = (new MapService(Committed), new MapService(Path.Combine(RepoPaths.AppProject, "Data", "DP")));
            static (int, string) Ids(MapService maps, int id) => (maps.GetMapLookup(id).BotMapId, maps.GetMapLookup(id).InternalName);

            Assert.All(Enumerable.Range(0, 559), id => Assert.Equal(Ids(diamond, id), Ids(platinum, id)));
            Assert.All(Enumerable.Range(559, 34), id => Assert.Equal(id, platinum.GetMapLookup(id).BotMapId));
        }

        [Fact]
        public void CommittedData_DistortionWorld_HasNoNode()
        {
            var maps = new MapService(Committed);
            var graph = new GraphService(Committed, withMapsWithoutNodes: true);
            var distortionWorld = Enumerable.Range(0, 593).Where(id => maps.GetMapLookup(id).Place!.StartsWith("Distortion World"));

            Assert.Equal([570, .. Enumerable.Range(573, 11)], distortionWorld);
            Assert.All(distortionWorld, id => Assert.Empty(graph.GetNodesFromMap(id)));
        }

        [Fact]
        public void CommittedData_HandMadeExceptions()
        {
            var maps = new MapService(Committed, withEvents: true);
            var route206 = maps.GetMap(Route206);

            Assert.Equal(Constant.MAP_Blocked, maps.GetMap(OldChateau)[4, 9]);
            Assert.Equal(45, maps.GetMapLookup(Route206).BotMapId);
            Assert.Equal(Constant.MAP_Portal1, route206[611, 299]);
            Assert.DoesNotContain(route206.Events.Warps, warp => (warp.X, warp.Y) == (299, 611));
        }

        [Fact]
        public void CommittedData_Names_LeaveOutTheMapsWithEncountersSwitchedOff()
        {
            var names = JObject.Parse(File.ReadAllText(Path.Combine(Committed, "map-names.json")))["Maps"]!.ToObject<Dictionary<int, string>>()!;

            Assert.Equal(154, names.Count);
            Assert.All(TurnbackCaveRoomsWithoutEncounters, id => Assert.DoesNotContain(id, names.Keys));
        }
    }
}
