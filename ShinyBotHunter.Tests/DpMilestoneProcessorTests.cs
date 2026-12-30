using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Generators.Maps;
using ShinyBotHunter.Generators.Milestones;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;
using System.Text.RegularExpressions;

namespace ShinyBotHunter.Tests
{
    // In the collection because MapService opens maps.bin without read sharing, as StaticEncounterRunTests says.
    [Collection("macro-registry")]
    public class DpMilestoneProcessorTests
    {
        private const string Route201 = "342-land";
        private const string PokemonCenterLand = "420-land";
        private const string HouseLand = "423-land";
        private const string HouseSurf = "423-surf";
        private const int Pikachu = 25, Pichu = 172, Zubat = 41, Psyduck = 54, Gastly = 92, Goldeen = 118, Magikarp = 129, Gyarados = 130;
        private const int Starly = 396, Staravia = 397, Bidoof = 399, Bibarel = 400, Kricketot = 401, Bonsly = 438, MimeJr = 439;

        private static readonly string Fixture = Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "pokediamond");
        private static readonly string PlatinumFixture = Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "pokeplatinum");
        private static readonly string Committed = Path.Combine(RepoPaths.AppProject, "Data", "DP");
        private static readonly string CommittedPlatinum = Path.Combine(RepoPaths.AppProject, "Data", "Pt");

        [Fact]
        public async Task Route201_IsStarlyAndBidoof()
        {
            var (milestones, _) = await Generate(Fixture);

            Assert.Equal([RomVersion.Diamond, RomVersion.Pearl], milestones.Keys);
            Assert.All(milestones.Values, list =>
            {
                var route = Assert.Single(list);
                Assert.Equal(Route201, route.Id);
                Assert.Equal("Route 201 - Grass", route.Name);
                Assert.Equal(36, route.Slots.Length);
                Assert.Equal([Starly, Bidoof], route.Slots.Select(slot => slot.Species).Distinct().Order());
                Assert.Equal(2, route.Slots.Min(slot => slot.MinLevel));
                Assert.Equal(3, route.Slots.Max(slot => slot.MaxLevel));
            });
        }

        [Fact]
        public async Task Route201_AtNight_SlotTwoIsBidoof()
        {
            var (milestones, _) = await Generate(Fixture);

            Assert.Equal(
                [new Slot(2, Starly, 3, 3, 10, SlotCondition.Morning), new Slot(2, Starly, 3, 3, 10, SlotCondition.Day), new Slot(2, Bidoof, 3, 3, 10, SlotCondition.Night)],
                milestones[RomVersion.Diamond][0].Slots.Where(slot => slot.Index == 2));
        }

        [Fact]
        public async Task Route201_AnchorIsALeftRightRun()
        {
            var (milestones, report) = await Generate(Fixture);

            Assert.All(milestones.Values, list => Assert.Equal(new Anchor(342, 143, 844, 5, 0), list[0].Anchor));
            Assert.Contains("Land anchors: run left-right 1, run up-down 0, spin 0, none 0", report);
        }

        [Fact]
        public async Task Platinum_Route201_IsStarlyBidoofAndKricketot()
        {
            var (milestones, report) = await Generate(ReadPlatinum());

            Assert.Equal([RomVersion.Platinum], milestones.Keys);
            var route = Assert.Single(milestones[RomVersion.Platinum]);
            Assert.Equal("Route 201 - Grass", route.Name);
            Assert.Equal([Starly, Bidoof, Kricketot], route.Slots.Select(slot => slot.Species).Distinct().Order());
            Assert.Equal((2, 3), (route.Slots.Min(slot => slot.MinLevel), route.Slots.Max(slot => slot.MaxLevel)));
            Assert.Equal([Starly, Starly, Kricketot], route.Slots.Where(slot => slot.Index == 2).Select(slot => slot.Species));
            Assert.Equal([Kricketot, Bidoof, Bidoof], route.Slots.Where(slot => slot.Index == 3).Select(slot => slot.Species));
            Assert.DoesNotContain("Only in", report);
        }

        [Fact]
        public async Task Platinum_Route201_AnchorIsALeftRightRun()
        {
            var (milestones, _) = await Generate(ReadPlatinum());

            var route = Assert.Single(milestones[RomVersion.Platinum]);
            Assert.Equal(new Anchor(route.Maps[0], 143, 844, 5, 0), route.Anchor);
        }

        [Fact]
        public async Task PlaceWithoutAnchor_IsReportedWithItsReason()
        {
            var data = PokediamondReader.Read(Fixture) with { WithoutAnchor = new() { [342] = "left out for the test" } };

            var (milestones, report) = await Generate(data);

            Assert.All(milestones.Values, list => Assert.Null(list[0].Anchor));
            Assert.Contains("none: 342-land Route 201: left out for the test", report);
        }

        [Fact]
        public async Task Route201_RunLeavesOutAFlaggedObjectsTile()
        {
            byte[] itsTile = [112, 0, 855 & 0xFF, 855 >> 8];
            byte[] onTheRun = [143, 0, 844 & 0xFF, 844 >> 8];
            var (milestones, _) = await GenerateChanged(copy =>
            {
                string events = Path.Combine(copy, "files", "fielddata", "eventdata", "zone_event_release", "narc_0327.bin");
                byte[] bytes = File.ReadAllBytes(events);
                onTheRun.CopyTo(bytes, bytes.AsSpan().IndexOf(itsTile));
                File.WriteAllBytes(events, bytes);
            });

            var anchor = milestones[RomVersion.Diamond][0].Anchor!;
            Assert.False(anchor.Y == 844 && Math.Abs(anchor.X - 143) <= anchor.XRange, anchor.ToString());
        }

        [Fact]
        public async Task DayAndNight_ReplaceSlotsTwoAndThree()
        {
            var (milestones, _) = await GenerateWithRoute209();
            var diamond = Find(milestones, RomVersion.Diamond, HouseLand).Slots.ToLookup(slot => slot.Condition);
            var pearl = Find(milestones, RomVersion.Pearl, HouseLand).Slots.ToLookup(slot => slot.Condition);

            Assert.Equal([MimeJr, MimeJr], diamond[SlotCondition.Morning].Skip(2).Take(2).Select(slot => slot.Species));
            Assert.Equal([Bonsly, Bonsly], pearl[SlotCondition.Morning].Skip(2).Take(2).Select(slot => slot.Species));
            Assert.Equal([Staravia, Bibarel], diamond[SlotCondition.Day].Skip(2).Take(2).Select(slot => slot.Species));
            Assert.Equal([Gastly, Zubat], diamond[SlotCondition.Night].Skip(2).Take(2).Select(slot => slot.Species));
            var others = diamond.Select(time => time.Where(slot => slot.Index is not (2 or 3)).Select(slot => slot with { Condition = SlotCondition.None }).ToArray()).ToList();
            Assert.Equal(3, others.Count);
            Assert.All(others, slots => Assert.Equal(others[0], slots));
        }

        [Fact]
        public async Task SurfAndRods_LevelsAndWeights()
        {
            var (milestones, _) = await GenerateWithRoute209();
            Slot SlotAt(string id, int index) => Find(milestones, RomVersion.Diamond, id).Slots[index];

            Assert.Equal(new Slot(0, Psyduck, 20, 30, 60, SlotCondition.None), SlotAt(HouseSurf, 0));
            Assert.Equal(new Slot(0, Magikarp, 4, 6, 60, SlotCondition.None), SlotAt("423-oldrod", 0));
            Assert.Equal(new Slot(1, Goldeen, 15, 20, 40, SlotCondition.None), SlotAt("423-goodrod", 1));
            Assert.Equal(new Slot(2, Gyarados, 40, 55, 15, SlotCondition.None), SlotAt("423-superrod", 2));
        }

        [Fact]
        public void Platinum_SurfAndRods_LevelsAndWeights()
        {
            var milestones = MilestoneFile.Load(CommittedPlatinum);
            Slot SlotAt(string id, int index) => Find(milestones, RomVersion.Platinum, id).Slots[index];

            Assert.Equal(new Slot(0, Psyduck, 20, 30, 60, SlotCondition.None), SlotAt("356-surf", 0));
            Assert.Equal(new Slot(0, Magikarp, 4, 6, 60, SlotCondition.None), SlotAt("356-oldrod", 0));
            Assert.Equal(new Slot(1, Goldeen, 15, 20, 40, SlotCondition.None), SlotAt("356-goodrod", 1));
            Assert.Equal(new Slot(2, Gyarados, 40, 55, 15, SlotCondition.None), SlotAt("356-superrod", 2));
        }

        [Fact]
        public async Task EqualMaps_AreOneMilestone()
        {
            var (milestones, _) = await GenerateWithRoute209();

            var house = Find(milestones, RomVersion.Diamond, HouseLand);
            Assert.Equal([423, 424], house.Maps);
            Assert.Equal("Sandgem Town Professor Assistant House 1F and Professor Assistant House 2F - Cave", house.Name);
            Assert.Equal([420], Find(milestones, RomVersion.Diamond, PokemonCenterLand).Maps);
            Assert.Equal("Sandgem Town - Surf", Find(milestones, RomVersion.Diamond, HouseSurf).Name);
        }

        [Fact]
        public async Task RateZero_GivesNoMilestone()
        {
            var (milestones, _) = await GenerateWithRoute209();

            Assert.Equal([PokemonCenterLand], milestones[RomVersion.Diamond].Where(milestone => milestone.Maps.Contains(420)).Select(milestone => milestone.Id));
        }

        [Fact]
        public async Task VersionExclusives_ComeFromTheSlots()
        {
            var (milestones, _) = await GenerateWithRoute209();
            var metadata = new PokemonMetadataService(null!);

            Assert.Equal([MimeJr], GoalPresets.Entries(GoalPreset.VersionExclusives, RomVersion.Diamond, milestones, metadata).Select(entry => entry.Species));
            Assert.Equal([Bonsly], GoalPresets.Entries(GoalPreset.VersionExclusives, RomVersion.Pearl, milestones, metadata).Select(entry => entry.Species));
        }

        [Fact]
        public async Task Report_CountsTheFilesOfEachKind()
        {
            var (_, report) = await GenerateWithRoute209();

            Assert.Contains("Encounter files: Land 2, Surf 1, OldRod 1, GoodRod 1, SuperRod 1", report);
        }

        [Fact]
        public async Task Committed_OreburghMine_RunsOnItsCaveFloor_ShortOfTheItemAt19()
        {
            var mine = Find(MilestoneFile.Load(Committed), RomVersion.Diamond, "198-land");
            var maps = new MapService(Committed);

            Assert.Equal(new Anchor(198, 13, 4, 5, 0), mine.Anchor);
            Assert.Equal(Constant.MAP_CaveFloor, maps.GetMap(198)[4, 13]);
            var (toCenter, back) = await ToACenterAndBack(Committed, maps, 198, 13, 4);
            Assert.NotNull(toCenter);
            Assert.NotNull(back);
        }

        [Fact]
        public async Task Platinum_OreburghMine_RunsOnItsCaveFloor()
        {
            var mine = Find(MilestoneFile.Load(CommittedPlatinum), RomVersion.Platinum, "198-land");
            var maps = new MapService(CommittedPlatinum);

            Assert.Equal(new Anchor(198, 12, 7, 8, 0), mine.Anchor);
            Assert.Equal(Constant.MAP_CaveFloor, maps.GetMap(198)[7, 12]);
            var (toCenter, back) = await ToACenterAndBack(CommittedPlatinum, maps, 198, 12, 7);
            Assert.NotNull(toCenter);
            Assert.NotNull(back);
        }

        [Theory]
        [InlineData("DP", 45, 41)]
        [InlineData("Pt", 45, 45)]
        public void Committed_EveryAnchorsRun_IsOnItsLocationsGround(string game, int with, int without)
        {
            string directory = game == "DP" ? Committed : CommittedPlatinum;
            var maps = new MapService(directory);
            var metadata = new PokemonMetadataService(null!);
            var landTileKind = (game == "DP" ? DpptProfile.CreateDp(metadata, maps) : DpptProfile.CreatePt(metadata, maps)).LandTileKind!;

            Assert.All(MilestoneFile.Load(directory).Values, list =>
            {
                var land = list.Where(milestone => milestone.Modality == Modality.Land).ToList();
                var anchored = land.Where(milestone => milestone.Anchor is not null).ToList();
                Assert.Equal((with, without), (anchored.Count, land.Count - anchored.Count));
                Assert.All(anchored, milestone =>
                {
                    var anchor = milestone.Anchor!;
                    Assert.Contains(anchor.Map, milestone.Maps);
                    Assert.True(anchor is { XRange: > 0, YRange: 0 });
                    Assert.All(Enumerable.Range(anchor.X - anchor.XRange, 2 * anchor.XRange + 1),
                        x => Assert.Null(MilestoneFile.AnchorTileStop(milestone, anchor with { X = x }, maps, landTileKind(milestone))));
                });
            });
        }

        [Fact]
        public async Task Committed_NoRouteBack_NoAnchor()
        {
            var fuegoIronworks = Find(MilestoneFile.Load(Committed), RomVersion.Diamond, "204-land");
            var maps = new MapService(Committed);
            var (x, y) = (178, 594);

            Assert.Null(fuegoIronworks.Anchor);
            Assert.Equal(Constant.MAP_Grass, maps.GetMap(204)[y, x]);
            var (toCenter, back) = await ToACenterAndBack(Committed, maps, 204, x, y);
            Assert.NotNull(toCenter);
            Assert.Null(back);
        }

        [Theory]
        [InlineData("DP")]
        [InlineData("Pt")]
        public void Committed_PlacesTheWalkCannotReallyReach_HaveNoAnchor(string game)
        {
            Assert.All(MilestoneFile.Load(game == "DP" ? Committed : CommittedPlatinum).Values, list =>
            {
                Assert.All(new[] { "225-land", "245-land", "246-land", "247-land", "248-land" }, id => Assert.Null(list.Single(milestone => milestone.Id == id).Anchor));
                Assert.Equal(new Anchor(244, 32, 66, 4, 0), list.Single(milestone => milestone.Id == "244-land").Anchor);
            });
        }

        [Fact]
        public void Committed_VersionExclusives()
        {
            var milestones = MilestoneFile.Load(Committed);
            var metadata = new PokemonMetadataService(null!);

            Assert.Equal([86, 87, 122, 123, 198, 266, 434, 435, 439],
                GoalPresets.Entries(GoalPreset.VersionExclusives, RomVersion.Diamond, milestones, metadata).Select(entry => (int)entry.Species));
            Assert.Equal([127, 185, 200, 268, 269, 363, 364, 431, 432, 438],
                GoalPresets.Entries(GoalPreset.VersionExclusives, RomVersion.Pearl, milestones, metadata).Select(entry => (int)entry.Species));
        }

        [Theory]
        [InlineData("DP")]
        [InlineData("Pt")]
        public void Committed_TrophyGarden_HasPichuAndPikachu(string game)
        {
            Assert.All(MilestoneFile.Load(game == "DP" ? Committed : CommittedPlatinum).Values, list =>
                Assert.Superset(new HashSet<int> { Pikachu, Pichu }, list.Single(milestone => milestone.Id == "287-land").Slots.Select(slot => slot.Species).ToHashSet()));
        }

        [Fact]
        public void Platinum_GreatMarsh_IsLeftOut()
        {
            Assert.DoesNotContain(MilestoneFile.Load(CommittedPlatinum)[RomVersion.Platinum].SelectMany(milestone => milestone.Maps), map => map is >= 504 and <= 509);
        }

        [Fact]
        public void Platinum_LakeVerity_IsTwoPlaces()
        {
            var milestones = MilestoneFile.Load(CommittedPlatinum);
            var before = Find(milestones, RomVersion.Platinum, "311-land");
            var after = Find(milestones, RomVersion.Platinum, "312-land");

            Assert.Equal(("Lake Verity (before Saturn at Lake Valor) - Grass", new Anchor(311, 48, 46, 1, 0)), (before.Name, before.Anchor));
            Assert.Equal(("Lake Verity (after Saturn at Lake Valor) - Grass", new Anchor(312, 48, 46, 1, 0)), (after.Name, after.Anchor));
            Assert.All(new[] { ("311-surf", "Surf"), ("311-oldrod", "Old Rod"), ("311-goodrod", "Good Rod"), ("311-superrod", "Super Rod") }, water =>
            {
                var place = Find(milestones, RomVersion.Platinum, water.Item1);
                Assert.Equal([311, 312], place.Maps);
                Assert.Equal($"Lake Verity - {water.Item2}", place.Name);
            });
        }

        private static async Task<(IEnumerable<NodePoint>? ToCenter, IEnumerable<NodePoint>? Back)> ToACenterAndBack(string directory, MapService maps, int map, int x, int y)
        {
            var search = new GraphSearch(maps, new GraphService(directory, withMapsWithoutNodes: true), new TileSearch(maps));
            var toCenter = await search.FindNodePath(map, x, y, new Capability(), 0, point => point.Node.IsPokemonCenter);
            var center = toCenter!.Last().Node;
            return (toCenter, await search.FindNodePath(center.MapId, center.X, center.Y, map, x, y, new Capability(), 0, startInternalId: true));
        }

        private static DpMapProcessor.GameData ReadPlatinum() => PokeplatinumReader.Read(PlatinumFixture) with { BlockedTiles = [] };

        private static Milestone Find(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones, RomVersion version, string id)
            => milestones[version].Single(milestone => milestone.Id == id);

        private static async Task<(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Milestones, string Report)> Generate(string checkout) => await Generate(PokediamondReader.Read(checkout));

        private static async Task<(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Milestones, string Report)> Generate(DpMapProcessor.GameData data)
        {
            string output = Path.Combine(Path.GetTempPath(), "dpmilestones-" + Guid.NewGuid().ToString("N"));
            try
            {
                new DpMapProcessor(data, output).Generate();
                string report = await new DpMilestoneProcessor(data, output).Generate();
                return (MilestoneFile.Load(output), report);
            }
            finally
            {
                Directory.Delete(output, recursive: true);
            }
        }

        private static async Task<(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Milestones, string Report)> GenerateWithRoute209() => await GenerateChanged(copy =>
        {
            string headerFile = Path.Combine(copy, "arm9", "src", "map_header.c");
            string headers = File.ReadAllText(headerFile);
            foreach (var (map, number) in new[] { ("SANDGEM_POKECENTER", 140), ("SANDGEM_PROFESSOR_ASSISTANT_HOUSE_1F", 150), ("SANDGEM_PROFESSOR_ASSISTANT_HOUSE_2F", 150) })
            {
                headers = Regex.Replace(headers, $@"0xFFFF(?=.*// MAP_{map}\r?$)", $"ENCDATA(NARC_d_enc_data_narc_0{number}_bin, NARC_p_enc_data_narc_0{number}_bin)", RegexOptions.Multiline);
            }
            File.WriteAllText(headerFile, headers);
        });

        private static async Task<(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Milestones, string Report)> GenerateChanged(Action<string> change)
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
                change(copy);

                return await Generate(copy);
            }
            finally
            {
                Directory.Delete(copy, recursive: true);
            }
        }
    }
}
