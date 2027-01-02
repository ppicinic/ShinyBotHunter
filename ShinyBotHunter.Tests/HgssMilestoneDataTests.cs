using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Tests
{
    // The committed Data/HGSS/milestones.json.gz, as --generatemilestoneshgss wrote it from pokeheartgold at 8946577.
    // In the collection because MapService opens maps.bin without read sharing.
    [Collection("macro-registry")]
    public class HgssMilestoneDataTests
    {
        private const int Caterpie = 10, Metapod = 11, Weedle = 13, Kakuna = 14, Pidgey = 16, Rattata = 19, Poliwag = 60;
        private const int Hoothoot = 163, Ledyba = 165, Spinarak = 167, Linoone = 264, Ralts = 280, Whismur = 293, Bidoof = 399, Buizel = 418;
        private const int Butterfree = 12, Beedrill = 15, Paras = 46, Venonat = 48, Scyther = 123, Pinsir = 127;
        private const int Zubat = 41, Bellsprout = 69, Mareep = 179, Hoppip = 187, Wooper = 194;
        private static readonly SlotCondition[] Times = [SlotCondition.Morning, SlotCondition.Day, SlotCondition.Night];

        private static readonly string DataDirectory = Path.Combine(RepoPaths.AppProject, "Data", "HGSS");

        private static IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Load() => MilestoneFile.Load(DataDirectory);

        private static Milestone Find(RomVersion version, string id) => Load()[version].Single(m => m.Id == id);

        // Weight per species over the slots of one condition, as the game's slot roll gives it.
        private static Dictionary<int, int> Shares(Milestone milestone, SlotCondition condition)
            => milestone.Slots.Where(s => s.Condition == condition).GroupBy(s => s.Species).ToDictionary(g => g.Key, g => g.Sum(s => s.Weight));

        [Fact]
        public void Route30Grass_HeartGold()
        {
            var route30 = Find(RomVersion.HeartGold, "34-land");

            Assert.Equal(new Dictionary<int, int> { [Caterpie] = 50, [Pidgey] = 40, [Metapod] = 10 }, Shares(route30, SlotCondition.Morning));
            Assert.Equal(new Dictionary<int, int> { [Pidgey] = 50, [Caterpie] = 35, [Metapod] = 15 }, Shares(route30, SlotCondition.Day));
            Assert.Equal(new Dictionary<int, int> { [Rattata] = 40, [Spinarak] = 30, [Hoothoot] = 30 }, Shares(route30, SlotCondition.Night));
            Assert.Equal("Route 30 - Grass", route30.Name);
        }

        [Fact]
        public void Route30Grass_SoulSilver()
        {
            var route30 = Find(RomVersion.SoulSilver, "34-land");

            Assert.Equal(new Dictionary<int, int> { [Weedle] = 50, [Ledyba] = 30, [Kakuna] = 10, [Pidgey] = 10 }, Shares(route30, SlotCondition.Morning));
            Assert.Equal(new Dictionary<int, int> { [Pidgey] = 50, [Weedle] = 35, [Kakuna] = 15 }, Shares(route30, SlotCondition.Day));
            Assert.Equal(new Dictionary<int, int> { [Hoothoot] = 60, [Rattata] = 40 }, Shares(route30, SlotCondition.Night));
        }

        [Fact]
        public void Route30Grass_Anchor()
        {
            Assert.Equal(new Anchor(34, 556, 376, 4, 0), Find(RomVersion.HeartGold, "34-land").Anchor);
            Assert.Equal(new Anchor(34, 556, 376, 4, 0), Find(RomVersion.SoulSilver, "34-land").Anchor);
        }

        [Fact]
        public void Route32Grass_Anchor()
        {
            Assert.Equal(new Anchor(36, 457, 391, 3, 0), Find(RomVersion.HeartGold, "36-land").Anchor);
            Assert.Equal(new Anchor(36, 457, 391, 3, 0), Find(RomVersion.SoulSilver, "36-land").Anchor);
        }

        [Fact]
        public void SoundEntries_OnePerSoundPerLandTable()
        {
            foreach (var milestones in Load().Values)
            {
                var byId = milestones.ToDictionary(m => m.Id);
                var plain = milestones.Where(m => m.Sound is null && m.Static is null).ToList();

                foreach (var land in plain.Where(m => m.Modality == Modality.Land))
                {
                    foreach (var (suffix, name) in new[] { ("hoennsound", "Hoenn Sound"), ("sinnohsound", "Sinnoh Sound") })
                    {
                        var sound = byId[$"{land.Id}-{suffix}"];
                        Assert.Equal(land.Maps, sound.Maps);
                        Assert.Equal(land.HasGrass, sound.HasGrass);
                        Assert.Equal(land.Anchor, sound.Anchor);
                        Assert.Equal($"{land.Name} - {name}", sound.Name);
                    }
                }
                Assert.DoesNotContain(milestones.SelectMany(m => m.Slots), s => s.Condition is SlotCondition.HoennSound or SlotCondition.SinnohSound);
                Assert.All(milestones.Where(m => m.Sound is not null), m => Assert.Equal(Modality.Land, m.Modality));
                Assert.Equal(19, milestones.Count(m => m.Sound == SlotCondition.HoennSound && m.Anchor is null));
                Assert.Equal(19, milestones.Count(m => m.Sound == SlotCondition.SinnohSound && m.Anchor is null));
                Assert.Equal(plain.Select(m => m.Id), milestones.Take(plain.Count).Select(m => m.Id));
            }
        }

        [Fact]
        public void Route32HoennSound_SpeciesAndSharesByTime()
        {
            var hoenn = Find(RomVersion.HeartGold, "36-land-hoennsound");
            var sinnoh = Find(RomVersion.HeartGold, "36-land-sinnohsound");
            var expected = new Dictionary<SlotCondition, Dictionary<int, int>>
            {
                [SlotCondition.Morning] = new() { [Rattata] = 25, [Zubat] = 5, [Bellsprout] = 20, [Hoppip] = 10, [Linoone] = 20, [Whismur] = 20 },
                [SlotCondition.Day] = new() { [Rattata] = 30, [Bellsprout] = 20, [Hoppip] = 10, [Linoone] = 20, [Whismur] = 20 },
                [SlotCondition.Night] = new() { [Rattata] = 20, [Zubat] = 5, [Mareep] = 10, [Wooper] = 25, [Linoone] = 20, [Whismur] = 20 }
            };

            Assert.Equal("Route 32 - Grass - Hoenn Sound", hoenn.Name);
            Assert.Equal("Route 32 - Grass - Sinnoh Sound", sinnoh.Name);
            Assert.Equal(new Anchor(36, 457, 391, 3, 0), hoenn.Anchor);
            foreach (var time in Times)
            {
                var weights = expected[time];
                Assert.Equal(weights, Shares(hoenn, time));
                AssertComputed(weights, hoenn, time);

                var sinnohWeights = weights.ToDictionary(w => w.Key switch { Linoone => Bidoof, Whismur => Buizel, _ => w.Key }, w => w.Value);
                Assert.Equal(sinnohWeights, Shares(sinnoh, time));
                AssertComputed(sinnohWeights, sinnoh, time);
            }
        }

        [Fact]
        public void Route32Grass_PlainEntry_NoSoundSpecies()
        {
            var route32 = Find(RomVersion.HeartGold, "36-land");

            foreach (var version in new[] { RomVersion.HeartGold, RomVersion.SoulSilver })
            {
                Assert.DoesNotContain(Find(version, "36-land").Slots, s => s.Species is Whismur or Linoone or Buizel or Bidoof);
            }
            Assert.Equal(new Dictionary<int, int> { [Rattata] = 35, [Zubat] = 5, [Bellsprout] = 30, [Mareep] = 20, [Hoppip] = 10 }, Shares(route32, SlotCondition.Morning));
            Assert.Equal(new Dictionary<int, int> { [Rattata] = 40, [Bellsprout] = 30, [Mareep] = 20, [Hoppip] = 10 }, Shares(route32, SlotCondition.Day));
            Assert.Equal(new Dictionary<int, int> { [Rattata] = 30, [Zubat] = 5, [Bellsprout] = 20, [Mareep] = 10, [Wooper] = 35 }, Shares(route32, SlotCondition.Night));
        }

        private static void AssertComputed(Dictionary<int, int> weights, Milestone milestone, SlotCondition time)
        {
            var shares = Gen4Rates.Compute(milestone, time, null, 0, 1, false).Shares;
            Assert.Equal(weights.Keys.Order(), shares.Keys.Order());
            Assert.All(weights, w => Assert.Equal(w.Value / 100.0, shares[w.Key], 9));
        }

        [Fact]
        public async Task UnionCave1F_AnchorIsReachedByThePathfinder()
        {
            var anchor = Find(RomVersion.HeartGold, "99-land").Anchor!;
            var maps = new MapService(DataDirectory);
            var pointers = new HgssPointerService();
            var pathfinding = new PathfindingService(maps, new GraphService(DataDirectory), pointers.TrainerX, pointers.TrainerY, pointers.Anchor, pointers.MapIdOffset);

            var toCenter = await pathfinding.FindClosestPokemonCenter(anchor.Map, anchor.X, anchor.Y, new Capability(), (byte)Direction.Down);
            Assert.NotNull(toCenter);
            var center = toCenter.Last().Node;
            var back = await pathfinding.FindNodePath(center.MapId, center.X, center.Y, anchor.Map, anchor.X, anchor.Y, new Capability(), (byte)Direction.Down, startInternalId: true);

            Assert.Equal(Constant.MAP_Free, maps.GetMap(anchor.Map)[anchor.Y, anchor.X]);
            Assert.NotNull(back);
        }

        [Fact]
        public async Task Route32Surf_Anchor()
        {
            var anchor = Find(RomVersion.HeartGold, "36-surf").Anchor!;
            var maps = new MapService(DataDirectory);
            var pointers = new HgssPointerService();
            var pathfinding = new PathfindingService(maps, new GraphService(DataDirectory), pointers.TrainerX, pointers.TrainerY, pointers.Anchor, pointers.MapIdOffset);

            var toCenter = await pathfinding.FindClosestPokemonCenter(anchor.Map, anchor.X, anchor.Y, new Capability { CanSurf = true }, (byte)Direction.Down);
            Assert.NotNull(toCenter);
            var center = toCenter.Last().Node;
            var back = await pathfinding.FindNodePath(center.MapId, center.X, center.Y, anchor.Map, anchor.X, anchor.Y, new Capability { CanSurf = true }, (byte)Direction.Down, startInternalId: true);

            Assert.Equal(new Anchor(36, 471, 377, 3, 0), anchor);
            Assert.Equal(new Anchor(36, 471, 377, 3, 0), Find(RomVersion.SoulSilver, "36-surf").Anchor);
            Assert.NotNull(back);
            Assert.Null(await pathfinding.FindClosestPokemonCenter(anchor.Map, anchor.X, anchor.Y, new Capability(), (byte)Direction.Down));
        }

        [Fact]
        public void SurfAnchors_Counts()
        {
            var surf = Load()[RomVersion.HeartGold].Where(m => m.Modality == Modality.Surf).ToList();

            Assert.Equal(53, surf.Count(m => m.Anchor is not null));
            Assert.Equal(["47-surf", "177-surf", "181-surf", "243-surf", "253-surf", "279-surf", "449-surf", "456-surf", "459-surf", "513-surf"],
                surf.Where(m => m.Anchor is null).Select(m => m.Id));
        }

        // Left-right before up-down, so no generated land or surf spot is up-down or a spin.
        [Fact]
        public void Anchors_CountsByDirection()
        {
            var milestones = Load()[RomVersion.HeartGold].Where(m => m.Sound is null).ToList();
            string Way(Anchor? anchor) => anchor is null ? "none" : anchor.XRange > 0 ? "left-right" : anchor.YRange > 0 ? "up-down" : "spin";
            int[] Counts(Modality modality) => new[] { "left-right", "up-down", "spin", "none" }.Select(w => milestones.Count(m => m.Modality == modality && Way(m.Anchor) == w)).ToArray();

            Assert.Equal([71, 0, 0, 19], Counts(Modality.Land));
            Assert.Equal([53, 0, 0, 10], Counts(Modality.Surf));
        }

        [Fact]
        public void Anchors_LieOnTheirKind()
        {
            var versions = Load();
            var maps = new MapService(DataDirectory);

            foreach (var milestone in versions[RomVersion.HeartGold].Where(m => m.Modality is Modality.Land or Modality.Surf && m.Anchor is not null))
            {
                var anchor = milestone.Anchor!;
                Assert.Contains(anchor.Map, milestone.Maps);
                byte kind = milestone.Modality == Modality.Surf ? Constant.MAP_Surf : milestone.HasGrass ? Constant.MAP_Grass : Constant.MAP_Free;
                var map = maps.GetMap(anchor.Map);
                for (int dx = -anchor.XRange; dx <= anchor.XRange; dx++)
                {
                    for (int dy = -anchor.YRange; dy <= anchor.YRange; dy++)
                    {
                        Assert.True(map[anchor.Y + dy, anchor.X + dx] == kind, $"{milestone.Id} ({anchor.X + dx}, {anchor.Y + dy})");
                    }
                }
            }
            Assert.Equal(versions[RomVersion.HeartGold].Select(m => m.Anchor), versions[RomVersion.SoulSilver].Select(m => m.Anchor));
        }

        private static bool IsRod(Milestone milestone) => milestone.Modality is Modality.OldRod or Modality.GoodRod or Modality.SuperRod;

        [Theory]
        [InlineData("36-oldrod")]
        [InlineData("36-goodrod")]
        [InlineData("36-superrod")]
        public void Route32Rods_Anchor(string id)
        {
            foreach (var version in new[] { RomVersion.HeartGold, RomVersion.SoulSilver })
            {
                var rod = Find(version, id);
                Assert.Equal((new Anchor(36, 467, 392, 0, 0), Direction.Up), (rod.Anchor, rod.Facing));
            }
        }

        [Theory]
        [InlineData(47, 660, 325, Direction.Down)]
        [InlineData(177, 21, 20, Direction.Down)]
        [InlineData(253, 27, 16, Direction.Left)]
        [InlineData(279, 39, 25, Direction.Left)]
        [InlineData(449, 7, 6, Direction.Down)]
        [InlineData(456, 30, 7, Direction.Down)]
        [InlineData(513, 7, 6, Direction.Down)]
        public void RodAnchors_WithoutTheWalkCheck(int map, int x, int y, Direction facing)
        {
            var rods = Load()[RomVersion.HeartGold].Where(m => IsRod(m) && m.Maps[0] == map).ToList();

            Assert.Equal(3, rods.Count);
            Assert.All(rods, m => Assert.Equal((new Anchor(map, x, y, 0, 0), facing), (m.Anchor, m.Facing)));
        }

        [Fact]
        public void RodAnchors_Counts()
        {
            var milestones = Load()[RomVersion.HeartGold];

            foreach (var (modality, none) in new (Modality, string[])[]
                { (Modality.OldRod, ["12-oldrod"]), (Modality.GoodRod, ["12-goodrod", "459-goodrod"]), (Modality.SuperRod, ["12-superrod", "459-superrod"]) })
            {
                var rods = milestones.Where(m => m.Modality == modality).ToList();
                Assert.Equal(57, rods.Count(m => m.Anchor is not null));
                Assert.Equal(none, rods.Where(m => m.Anchor is null).Select(m => m.Id));
            }
        }

        [Fact]
        public void RodAnchors_OnFloorFacingWater()
        {
            var versions = Load();
            var maps = new MapService(DataDirectory);

            foreach (var milestone in versions[RomVersion.HeartGold].Where(m => IsRod(m) && m.Anchor is not null))
            {
                var stand = milestone.Anchor!;
                var (stepX, stepY) = milestone.Facing switch { Direction.Up => (0, -1), Direction.Down => (0, 1), Direction.Left => (-1, 0), Direction.Right => (1, 0), _ => (0, 0) };
                var map = maps.GetMap(stand.Map);
                string where = $"{milestone.Id} stand ({stand.X}, {stand.Y}) {milestone.Facing}";
                Assert.Contains(stand.Map, milestone.Maps);
                Assert.Equal((0, 0), (stand.XRange, stand.YRange));
                Assert.True(map[stand.Y, stand.X] is Constant.MAP_Free or Constant.MAP_Grass, where);
                Assert.True(map[stand.Y + stepY, stand.X + stepX] == Constant.MAP_Surf, where);
            }
            Assert.All(versions.Values.SelectMany(m => m), m => Assert.Equal(IsRod(m) && m.Anchor is not null, m.Facing is not null));
            Assert.Equal(versions[RomVersion.HeartGold].Select(m => m.Facing), versions[RomVersion.SoulSilver].Select(m => m.Facing));
        }

        [Fact]
        public void HeadbuttStands_BesideTheirTreeFacingIt()
        {
            var versions = Load();
            var maps = new MapService(DataDirectory);

            foreach (var milestone in versions[RomVersion.HeartGold].Where(m => m.Modality == Modality.Headbutt))
            {
                var treeTiles = milestone.Trees.SelectMany(t => t.Tiles).Select(t => (t[0], t[1])).ToHashSet();
                var map = maps.GetMap(milestone.Maps[0]);
                foreach (var tree in milestone.Trees.Where(t => t.Anchor is not null))
                {
                    var stand = tree.Anchor!;
                    var (stepX, stepY) = tree.Facing switch { Direction.Up => (0, -1), Direction.Down => (0, 1), Direction.Left => (-1, 0), Direction.Right => (1, 0), _ => (0, 0) };
                    int x = stand.X + stepX, y = stand.Y + stepY;
                    string where = $"{milestone.Id} stand ({stand.X}, {stand.Y}) {tree.Facing}";
                    Assert.Equal(milestone.Maps[0], stand.Map);
                    Assert.True(tree.Tiles.Any(t => t[0] == x && t[1] == y), where);
                    Assert.True(map[y, x] == Constant.MAP_Blocked, where);
                    Assert.DoesNotContain((stand.X, stand.Y), treeTiles);
                }
            }
            // The tiles are arrays, which records compare by reference, so the versions' trees are compared as JSON.
            Assert.Equal(JsonConvert.SerializeObject(versions[RomVersion.HeartGold].Select(m => m.Trees)),
                JsonConvert.SerializeObject(versions[RomVersion.SoulSilver].Select(m => m.Trees)));
        }

        // No stand on water, Cut or Rock Smash tiles: headbutt while surfing is not run, and an HM tile is no stand.
        [Fact]
        public void HeadbuttStands_OnFreeOrGrass()
        {
            var maps = new MapService(DataDirectory);

            foreach (var milestone in Load()[RomVersion.HeartGold].Where(m => m.Modality == Modality.Headbutt))
            {
                foreach (var stand in milestone.Trees.Select(t => t.Anchor).OfType<Anchor>())
                {
                    byte kind = maps.GetMap(stand.Map)[stand.Y, stand.X];
                    Assert.True(kind is Constant.MAP_Free or Constant.MAP_Grass, $"{milestone.Id} ({stand.X}, {stand.Y}) kind {kind}");
                }
            }
        }

        // Tree 22 has no stand: its cheapest, (471, 439), is a Rock Smash tile reached only with every HM.
        [Fact]
        public async Task HeadbuttStands_Route32_ReachedWithNoHm()
        {
            var route32 = Find(RomVersion.HeartGold, "36-headbutt");
            var maps = new MapService(DataDirectory);
            var pointers = new HgssPointerService();
            var pathfinding = new PathfindingService(maps, new GraphService(DataDirectory), pointers.TrainerX, pointers.TrainerY, pointers.Anchor, pointers.MapIdOffset);

            foreach (var stand in route32.Trees.Select(t => t.Anchor).OfType<Anchor>())
            {
                var toCenter = await pathfinding.FindClosestPokemonCenter(stand.Map, stand.X, stand.Y, new Capability(), (byte)Direction.Down);
                Assert.NotNull(toCenter);
                var center = toCenter.Last().Node;
                var back = await pathfinding.FindNodePath(center.MapId, center.X, center.Y, stand.Map, stand.X, stand.Y, new Capability(), (byte)Direction.Down, startInternalId: true);
                Assert.NotNull(back);
            }
            Assert.Null(route32.Trees[22].Anchor);
            Assert.Equal(29, route32.Trees.Count(t => t.Anchor is not null));
        }

        [Fact]
        public void HeadbuttStands_Counts()
        {
            var headbutt = Load()[RomVersion.HeartGold].Where(m => m.Modality == Modality.Headbutt).ToList();

            Assert.Equal(686, headbutt.Sum(m => m.Trees.Count(t => t.Anchor is not null)));
            Assert.Equal(872, headbutt.Sum(m => m.Trees.Length));
            Assert.Equal(["9-headbutt", "47-headbutt", "49-headbutt", "93-headbutt", "460-headbutt"],
                headbutt.Where(m => m.Trees.All(t => t.Anchor is null)).Select(m => m.Id));
        }

        [Fact]
        public void Counts_PerVersion()
        {
            var versions = Load();

            foreach (var version in new[] { RomVersion.HeartGold, RomVersion.SoulSilver })
            {
                var counts = versions[version].Where(m => m.Sound is null).GroupBy(m => m.Modality).ToDictionary(g => g.Key, g => g.Count());
                Assert.Equal(new Dictionary<Modality, int>
                {
                    [Modality.Land] = 90, [Modality.Surf] = 63, [Modality.OldRod] = 58, [Modality.GoodRod] = 59,
                    [Modality.SuperRod] = 59, [Modality.RockSmash] = 9, [Modality.Headbutt] = 60, [Modality.BugContest] = 3,
                    [Modality.Static] = 4
                }, counts);
                var sounds = versions[version].Where(m => m.Sound is not null).ToList();
                Assert.Equal(90, sounds.Count(m => m.Sound == SlotCondition.HoennSound));
                Assert.Equal(90, sounds.Count(m => m.Sound == SlotCondition.SinnohSound));
                Assert.All(sounds, m => Assert.Equal(Modality.Land, m.Modality));
            }
            Assert.Equal(versions[RomVersion.HeartGold].Select(m => m.Id), versions[RomVersion.SoulSilver].Select(m => m.Id));
        }

        [Theory]
        [InlineData(RomVersion.HeartGold)]
        [InlineData(RomVersion.SoulSilver)]
        public void BugContest_OnePerContestDay(RomVersion version)
        {
            var milestones = Load()[version];
            var contests = milestones.Where(m => m.Modality == Modality.BugContest).ToList();

            Assert.Equal(
            [
                ("487-bugcontest-tuesday", DayOfWeek.Tuesday, "National Park - Bug-Catching Contest (Tuesday)"),
                ("487-bugcontest-thursday", DayOfWeek.Thursday, "National Park - Bug-Catching Contest (Thursday)"),
                ("487-bugcontest-saturday", DayOfWeek.Saturday, "National Park - Bug-Catching Contest (Saturday)")
            ], contests.Select(m => (m.Id, m.Day!.Value, m.Name)));
            Assert.All(contests, m => Assert.Equal(
            [
                new Slot(0, Caterpie, 7, 18, 20, SlotCondition.None), new Slot(1, Weedle, 7, 18, 20, SlotCondition.None),
                new Slot(2, Metapod, 9, 18, 10, SlotCondition.None), new Slot(3, Kakuna, 9, 18, 10, SlotCondition.None),
                new Slot(4, Butterfree, 12, 15, 10, SlotCondition.None), new Slot(5, Beedrill, 12, 15, 10, SlotCondition.None),
                new Slot(6, Venonat, 10, 16, 5, SlotCondition.None), new Slot(7, Paras, 10, 17, 5, SlotCondition.None),
                new Slot(8, Scyther, 13, 14, 5, SlotCondition.None), new Slot(9, Pinsir, 13, 14, 5, SlotCondition.None)
            ], m.Slots));
            Assert.DoesNotContain(milestones, m => m.Id == "487-land");
        }

        [Fact]
        public void Names_UniquePerVersion_AndEveryMapNamed()
        {
            var versions = Load();
            var named = JObject.Parse(File.ReadAllText(Path.Combine(DataDirectory, "map-names.json")))["Maps"]!
                .Cast<JProperty>().Select(p => int.Parse(p.Name)).ToHashSet();

            foreach (var milestones in versions.Values)
            {
                Assert.Empty(milestones.GroupBy(m => m.Name).Where(g => g.Count() > 1).Select(g => g.Key));
                Assert.Empty(milestones.Where(m => m.Static is null).SelectMany(m => m.Maps).Except(named));
            }
        }

        [Fact]
        public void StaticLocations_BothVersions_InFileOrder()
        {
            foreach (var milestones in Load().Values)
            {
                var statics = milestones.TakeLast(4).ToList();

                Assert.Equal(["522-static-483", "522-static-484", "522-static-487", "158-static-218"], statics.Select(m => m.Id));
                Assert.Equal(["Sinjoh Ruins - Dialga", "Sinjoh Ruins - Palkia", "Sinjoh Ruins - Giratina", "Violet City - Primo's Slugma Egg"], statics.Select(m => m.Name));
                Assert.Equal(["Sinjoh Ruins - Dialga", "Sinjoh Ruins - Palkia", "Sinjoh Ruins - Giratina", "Violet City - Primo's Slugma Egg"], statics.Select(m => m.Static!.Name));
                Assert.Equal(["Dialga (Sinjoh Ruins)", "Palkia (Sinjoh Ruins)", "Giratina (Sinjoh Ruins)", "Slugma (Primo's egg)"], statics.Select(m => m.Static!.Choice));
                Assert.Equal([StaticKind.Gift, StaticKind.Gift, StaticKind.Gift, StaticKind.Egg], statics.Select(m => m.Static!.Kind));
                Assert.Equal([false, false, false, true], statics.Select(m => m.Static!.Walkable));
                Assert.Equal(4, milestones.Count(m => m.Static is not null));
            }
        }

        [Fact]
        public void StaticLocation_OneSlot_DistinctIdsOnMap522()
        {
            foreach (var milestones in Load().Values)
            {
                var statics = milestones.Where(m => m.Static is not null).ToList();

                foreach (var m in statics)
                {
                    Assert.Equal(Modality.Static, m.Modality);
                    Assert.Equal([m.Static!.Anchor.Map], m.Maps);
                    Assert.Equal(m.Static.Species, m.Slots.Single().Species);
                    Assert.Equal(new Slot(0, m.Static.Species, 1, 1, 100, SlotCondition.None), m.Slots.Single());
                    Assert.Empty(m.Trees);
                    Assert.Null(m.Anchor);
                }
                Assert.Equal(3, statics.Where(m => m.Maps[0] == 522).Select(m => m.Id).Distinct().Count());
            }
        }

        [Fact]
        public void StaticLocation_AnchorAndFacing()
        {
            foreach (var milestones in Load().Values)
            {
                foreach (var id in new[] { "522-static-483", "522-static-484", "522-static-487" })
                {
                    var trio = milestones.Single(m => m.Id == id).Static!;
                    Assert.Equal((new Anchor(522, 16, 14, 0, 0), Direction.Up), (trio.Anchor, trio.Facing));
                }
                var slugma = milestones.Single(m => m.Id == "158-static-218").Static!;
                Assert.Equal((new Anchor(158, 12, 12, 0, 0), Direction.Up), (slugma.Anchor, slugma.Facing));
            }
        }

        [Fact]
        public void StaticFile_LeavesGeneratedEntriesUnchanged()
        {
            string withoutStatic = Path.Combine(Path.GetTempPath(), $"hgss-no-static-{Guid.NewGuid():N}");
            Directory.CreateDirectory(withoutStatic);
            try
            {
                File.Copy(Path.Combine(DataDirectory, "milestones.json.gz"), Path.Combine(withoutStatic, "milestones.json.gz"));
                File.Copy(Path.Combine(DataDirectory, "map-names.json"), Path.Combine(withoutStatic, "map-names.json"));

                var generated = MilestoneFile.Load(withoutStatic);
                var withStatic = Load();

                Assert.Equal(generated.Keys.Order(), withStatic.Keys.Order());
                foreach (var version in generated.Keys)
                {
                    var plain = withStatic[version].Where(m => m.Static is null).ToList();
                    Assert.DoesNotContain(generated[version], m => m.Static is not null);
                    Assert.Equal(generated[version].Select(m => m.Id), plain.Select(m => m.Id));
                    Assert.Equal(generated[version].Select(m => m.Name), plain.Select(m => m.Name));
                    Assert.Equal(generated[version].Select(m => m.Sound), plain.Select(m => m.Sound));
                    Assert.Equal(JsonConvert.SerializeObject(generated[version]), JsonConvert.SerializeObject(plain));
                }
            }
            finally
            {
                Directory.Delete(withoutStatic, recursive: true);
            }
        }

        [Fact]
        public void SharedTable_IsOneMilestone()
        {
            int[] bellTower = [332, 333, 334, 335, 336, 337, 338, 339, 341];

            var land = Load()[RomVersion.HeartGold].Where(m => m.Modality == Modality.Land && m.Sound is null).ToList();

            var tower = land.Single(m => m.Id == "332-land");
            Assert.Equal(bellTower, tower.Maps);
            Assert.Equal("Bell Tower - Cave", tower.Name);
            Assert.Single(land, m => m.Maps.Intersect(bellTower).Any());
        }

        [Fact]
        public void SlotConditions()
        {
            var route30 = Find(RomVersion.HeartGold, "34-land");
            Assert.Equal(12, route30.Slots.Count(s => s.Condition == SlotCondition.Morning));
            Assert.Equal(12, route30.Slots.Count(s => s.Condition == SlotCondition.Day));
            Assert.Equal(12, route30.Slots.Count(s => s.Condition == SlotCondition.Night));
            Assert.DoesNotContain(route30.Slots, s => s.Condition is SlotCondition.HoennSound or SlotCondition.SinnohSound);
            var hoenn = Find(RomVersion.HeartGold, "34-land-hoennsound").Slots.Where(s => s.Condition == SlotCondition.Morning && s.Index is >= 2 and <= 5).ToList();
            Assert.Equal([2, 3, 4, 5], hoenn.Select(s => s.Index));
            Assert.Equal([Whismur, Whismur, Linoone, Linoone], hoenn.Select(s => s.Species));
            Assert.Equal([Buizel, Buizel, Bidoof, Bidoof], Find(RomVersion.HeartGold, "34-land-sinnohsound").Slots
                .Where(s => s.Condition == SlotCondition.Morning && s.Index is >= 2 and <= 5).Select(s => s.Species));

            var goodRod = Find(RomVersion.HeartGold, "34-goodrod").Slots.Single(s => s.Condition == SlotCondition.NightFishing);
            Assert.Equal((3, Poliwag), (goodRod.Index, goodRod.Species));
            Assert.Equal(1, Find(RomVersion.HeartGold, "34-superrod").Slots.Single(s => s.Condition == SlotCondition.NightFishing).Index);
            Assert.All(Find(RomVersion.HeartGold, "34-oldrod").Slots, s => Assert.Equal(SlotCondition.None, s.Condition));
            Assert.All(Find(RomVersion.HeartGold, "34-surf").Slots, s => Assert.Equal(SlotCondition.None, s.Condition));

            var azalea = Find(RomVersion.HeartGold, "74-headbutt");
            Assert.Contains(azalea.Slots, s => s.Condition == SlotCondition.CommonTree);
            Assert.Contains(azalea.Slots, s => s.Condition == SlotCondition.RareTree);
            Assert.Equal(15, azalea.Trees.Length);
            Assert.Equal([[426, 465], [427, 465]], azalea.Trees[0].Tiles);
        }

        [Fact]
        public void NoSwarmSpecies()
        {
            var route34 = Load()[RomVersion.HeartGold].Where(m => m.Maps.Contains(38)).ToList();

            Assert.NotEmpty(route34);
            Assert.DoesNotContain(route34.SelectMany(m => m.Slots), s => s.Species == Ralts);
        }

        [Fact]
        public void Weights_SumTo100()
        {
            SlotCondition[] fullTables = [SlotCondition.None, SlotCondition.Morning, SlotCondition.Day, SlotCondition.Night,
                SlotCondition.CommonTree, SlotCondition.RareTree, SlotCondition.SecretTree];

            foreach (var milestone in Load().Values.SelectMany(m => m))
            {
                foreach (var table in milestone.Slots.Where(s => fullTables.Contains(s.Condition)).GroupBy(s => s.Condition))
                {
                    Assert.True(table.Sum(s => s.Weight) == 100, $"{milestone.Id} {table.Key}");
                }
            }
        }
    }
}
