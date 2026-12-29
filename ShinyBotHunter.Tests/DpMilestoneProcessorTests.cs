using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Generators.Maps;
using ShinyBotHunter.Generators.Milestones;
using ShinyBotHunter.Milestones;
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
        private const int Zubat = 41, Psyduck = 54, Gastly = 92, Goldeen = 118, Magikarp = 129, Gyarados = 130;
        private const int Starly = 396, Staravia = 397, Bidoof = 399, Bibarel = 400, Bonsly = 438, MimeJr = 439;

        private static readonly string Fixture = Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "pokediamond");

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

        private static Milestone Find(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones, RomVersion version, string id)
            => milestones[version].Single(milestone => milestone.Id == id);

        private static async Task<(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Milestones, string Report)> Generate(string checkout)
        {
            string output = Path.Combine(Path.GetTempPath(), "dpmilestones-" + Guid.NewGuid().ToString("N"));
            try
            {
                new DpMapProcessor(checkout, output).Generate();
                string report = await new DpMilestoneProcessor(checkout, output).Generate();
                return (MilestoneFile.Load(output), report);
            }
            finally
            {
                Directory.Delete(output, recursive: true);
            }
        }

        private static async Task<(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Milestones, string Report)> GenerateWithRoute209()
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
                string headerFile = Path.Combine(copy, "arm9", "src", "map_header.c");
                string headers = File.ReadAllText(headerFile);
                foreach (var (map, number) in new[] { ("SANDGEM_POKECENTER", 140), ("SANDGEM_PROFESSOR_ASSISTANT_HOUSE_1F", 150), ("SANDGEM_PROFESSOR_ASSISTANT_HOUSE_2F", 150) })
                {
                    headers = Regex.Replace(headers, $@"0xFFFF(?=.*// MAP_{map}\r?$)", $"ENCDATA(NARC_d_enc_data_narc_0{number}_bin, NARC_p_enc_data_narc_0{number}_bin)", RegexOptions.Multiline);
                }
                File.WriteAllText(headerFile, headers);

                return await Generate(copy);
            }
            finally
            {
                Directory.Delete(copy, recursive: true);
            }
        }
    }
}
