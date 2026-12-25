using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using PKHeX.Core;
using System.Text.Json;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class MilestoneLocationTests
    {
        private const int Caterpie = 10, Metapod = 11, Weedle = 13, Kakuna = 14, Pidgey = 16, Rattata = 19, Hoothoot = 163, Ledyba = 165;
        private const int Spinarak = 167, Unown = 201, Linoone = 264, Whismur = 293, Bidoof = 399, Buizel = 418, Zubat = 41, Onix = 95;
        private const SlotCondition Morning = SlotCondition.Morning, Day = SlotCondition.Day, Night = SlotCondition.Night;

        // Female-form species in the families on Route 30, Zubat's and Onix's
        // (production's PokemonMetadata, read-only export, 2026-11-25).
        private static readonly HashSet<int> HasFemaleForm = [19, 20, 41, 42, 165, 166, 208, 399, 400, 418, 419];

        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Hgss =
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"));
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Rs =
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "RS"));
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Dp =
            MilestoneFile.LoadStatic(Path.Combine(RepoPaths.AppProject, "Data", "DP"), [RomVersion.Diamond, RomVersion.Pearl]);
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Pt =
            MilestoneFile.LoadStatic(Path.Combine(RepoPaths.AppProject, "Data", "Pt"), [RomVersion.Platinum]);

        private static PokemonMetadataService Metadata()
        {
            var metadata = new PokemonMetadataService(null!);
            for (ushort id = 1; id <= 493; id++)
            {
                string name = SpeciesName.GetSpeciesName(id, (int)LanguageID.English);
                metadata.Seed(new PokemonMetadata { Id = id, PokemonName = name, PokeApiName = name.ToLowerInvariant(), HasFemaleForm = HasFemaleForm.Contains(id) });
            }
            return metadata;
        }

        // Production's 20 phase documents as stored (read-only export, 2026-11-25).
        private static List<PhaseInfo> ProductionPhases() => BsonSerializer.Deserialize<List<PhaseInfo>>(
            File.ReadAllText(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "production-phases.json")));

        private static RomVersion[] Versions(RomVersion? version) => version is { } v ? [v] : [RomVersion.HeartGold, RomVersion.SoulSilver];

        private static List<(GoalEntry Entry, bool Hidden, RomVersion? Version, SlotCondition[] Times)> Route30(GoalPreset preset, RomVersion? version = null)
            => PhaseInfoService.Seed(Hgss, "34-land", Versions(version), preset, Metadata());

        private static List<(GoalEntry Entry, bool Hidden, RomVersion? Version, SlotCondition[] Times)> AnyForm(
            List<(GoalEntry Entry, bool Hidden, RomVersion? Version, SlotCondition[] Times)> rows) => rows.Where(r => r.Entry.FormCode is null).ToList();

        private static List<(GoalEntry Entry, bool Hidden)> RowsOf(List<(GoalEntry Entry, bool Hidden, RomVersion? Version, SlotCondition[] Times)> rows, int species)
            => rows.Where(r => r.Entry.Species == species).Select(r => (r.Entry, r.Hidden)).ToList();

        private static HashSet<int> SlotSpecies(RomVersion version) => Hgss[version].Single(m => m.Id == "34-land").Slots.Select(s => s.Species).ToHashSet();

        [Fact]
        public void StoredMilestones_WithoutNewFields_ReadAsToday()
        {
            var stored = BsonSerializer.Deserialize<List<BsonDocument>>(
                File.ReadAllText(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "production-phases.json")));

            var phases = ProductionPhases();

            Assert.Equal(20, phases.Count);
            Assert.All(stored, d => Assert.False(d.Contains("Location") || d.Contains("GameFiles") || d.Contains("Archived") || d.Contains("Anchor") || d.Contains("Trees") || d.Contains("EvolutionsCover")));
            Assert.All(phases, p => Assert.Null(p.Location));
            Assert.All(phases, p => Assert.Null(p.Anchor));
            Assert.All(phases, p => Assert.Null(p.Trees));
            Assert.All(phases, p => Assert.Empty(p.GameFiles));
            Assert.All(phases, p => Assert.False(p.Archived));
            Assert.Equal(stored.Select(d => d["Pokemon"]), phases.Select(p => p.ToBsonDocument()["Pokemon"]));
            Assert.All(phases.SelectMany(p => p.Pokemon), r => Assert.False(r.Hidden));
            Assert.All(stored.SelectMany(d => d["Pokemon"].AsBsonArray), r => Assert.False(r.AsBsonDocument.Contains("CoveredBy")));
            Assert.All(phases, p => Assert.False(p.EvolutionsCover));
            Assert.All(phases.SelectMany(p => p.Pokemon), r => Assert.Null(r.CoveredBy));
        }

        private static PhaseInfo WithRowChoices()
        {
            var phase = ProductionPhases().Single(p => p.Name == "1-4 Route 30");
            phase.EvolutionsCover = true;
            phase.Pokemon[0].Gender = 2;
            phase.Pokemon[1].CoveredBy = [];
            phase.Pokemon[2].CoveredBy = [new CoverCap(17, 2)];
            return phase;
        }

        private static void AssertRowChoices(PhaseInfo phase)
        {
            Assert.True(phase.EvolutionsCover);
            Assert.Equal(2, phase.Pokemon[0].Gender);
            Assert.Null(phase.Pokemon[0].CoveredBy);
            Assert.Empty(phase.Pokemon[1].CoveredBy!);
            Assert.Equal([new CoverCap(17, 2)], phase.Pokemon[2].CoveredBy!);
        }

        [Fact]
        public void WithLocation_WithAnchor_WithTrees_KeepTheSwitchAndRowChoices()
        {
            var phase = WithRowChoices();
            var anchor = new MilestoneAnchor(new Anchor(34, 546, 300, 2, 0), Direction.Right);

            AssertRowChoices(PhaseInfoService.WithLocation(phase, "34-land"));
            AssertRowChoices(PhaseInfoService.WithLocation(phase, null));
            AssertRowChoices(PhaseInfoService.WithAnchor(phase, anchor));
            AssertRowChoices(PhaseInfoService.WithAnchor(phase, null));
            AssertRowChoices(PhaseInfoService.WithTrees(phase, [new TreeChoice("HG-Headbutt", 3)]));
            AssertRowChoices(PhaseInfoService.WithTrees(phase, null));
        }

        [Fact]
        public void PhaseInfo_WebJsonRoundTrip_KeepsTheSwitchAndRowChoices()
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

            AssertRowChoices(JsonSerializer.Deserialize<PhaseInfo>(JsonSerializer.Serialize(WithRowChoices(), options), options)!);
        }

        [Fact]
        public void Milestone_BsonRoundTrip_DefaultsWriteNothing()
        {
            var document = WithRowChoices().ToBsonDocument();
            var off = ProductionPhases().Single(p => p.Name == "1-4 Route 30").ToBsonDocument();

            AssertRowChoices(BsonSerializer.Deserialize<PhaseInfo>(document));
            Assert.False(document["Pokemon"][0].AsBsonDocument.Contains("CoveredBy"));
            Assert.Equal(new BsonArray(), document["Pokemon"][1]["CoveredBy"]);
            Assert.False(off.Contains("EvolutionsCover"));
            Assert.All(off["Pokemon"].AsBsonArray, r => Assert.False(r.AsBsonDocument.Contains("CoveredBy")));
        }

        [Fact]
        public void Milestone_BsonRoundTrip_KeepsHiddenRow()
        {
            var phase = ProductionPhases().Single(p => p.Name == "1-4 Route 30");
            phase.Pokemon[0].Hidden = true;

            var document = phase.ToBsonDocument();
            var loaded = BsonSerializer.Deserialize<PhaseInfo>(document);

            Assert.True(loaded.Pokemon[0].Hidden);
            Assert.All(loaded.Pokemon.Skip(1), r => Assert.False(r.Hidden));
            Assert.True(document["Pokemon"][0].AsBsonDocument.Contains("Hidden"));
            Assert.False(document["Pokemon"][1].AsBsonDocument.Contains("Hidden"));
        }

        [Fact]
        public void PhaseInfo_WebJsonRoundTrip_KeepsHidden()
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var phase = ProductionPhases().Single(p => p.Name == "1-4 Route 30");
            phase.Pokemon[0].Hidden = true;

            var json = JsonSerializer.Serialize(phase, options);
            var loaded = JsonSerializer.Deserialize<PhaseInfo>(json, options)!;

            Assert.Contains("\"hidden\":true", json);
            Assert.True(loaded.Pokemon[0].Hidden);
            Assert.All(loaded.Pokemon.Skip(1), r => Assert.False(r.Hidden));
        }

        [Fact]
        public void Milestone_BsonRoundTrip_KeepsLocationFilesArchived()
        {
            var phase = ProductionPhases().Single(p => p.Name == "1-4 Route 30");
            phase.Location = "34-land";
            phase.GameFiles = ["Pokemon SoulSilver", "Pokemon HeartGold"];
            phase.Archived = true;

            var loaded = BsonSerializer.Deserialize<PhaseInfo>(phase.ToBsonDocument());

            Assert.Equal("34-land", loaded.Location);
            Assert.Equal(["Pokemon SoulSilver", "Pokemon HeartGold"], loaded.GameFiles);
            Assert.True(loaded.Archived);
        }

        [Fact]
        public void WithLocation_AttachThenDetach_ChangesNoRowOrAmount()
        {
            foreach (var phase in ProductionPhases())
            {
                var before = phase.ToBsonDocument();

                var attached = PhaseInfoService.WithLocation(phase, "34-land");
                var detached = PhaseInfoService.WithLocation(attached, null);

                var expected = before.DeepClone().AsBsonDocument;
                expected["Location"] = "34-land";
                Assert.Equal(expected, attached.ToBsonDocument());
                Assert.Equal(before, detached.ToBsonDocument());
                Assert.Equal(before, phase.ToBsonDocument());
            }
        }

        [Fact]
        public void WithLocation_StaticLocation_AttachThenDetach_ChangesNoRowOrAmount()
        {
            foreach (var phase in ProductionPhases())
            {
                var before = phase.ToBsonDocument();

                var attached = PhaseInfoService.WithLocation(phase, "158-static-218");
                var detached = PhaseInfoService.WithLocation(attached, null);

                var expected = before.DeepClone().AsBsonDocument;
                expected["Location"] = "158-static-218";
                Assert.Equal(expected, attached.ToBsonDocument());
                Assert.Equal(before, detached.ToBsonDocument());
            }
            Assert.Equal([RomVersion.HeartGold, RomVersion.SoulSilver], PhaseInfoService.At(Hgss, "158-static-218").Keys.Order());
        }

        [Fact]
        public void WithLocation_KeepsTheAnchor_TreesOnlyAtTheSameLocation()
        {
            var set = new MilestoneAnchor(new Anchor(34, 546, 300, 2, 0), Direction.Right);
            List<TreeChoice> trees = [new("HG-Headbutt", 3)];
            var phase = PhaseInfoService.WithTrees(PhaseInfoService.WithAnchor(
                PhaseInfoService.WithLocation(ProductionPhases().Single(p => p.Name == "1-4 Route 30"), "74-headbutt"), set), trees);

            Assert.Equal(set, PhaseInfoService.WithLocation(phase, "34-land").Anchor);
            Assert.Equal(set, PhaseInfoService.WithLocation(phase, null).Anchor);
            Assert.Same(trees, PhaseInfoService.WithLocation(phase, "74-headbutt").Trees);
            Assert.Same(trees, PhaseInfoService.WithAnchor(phase, null).Trees);
        }

        // The store drops them through KeptTrees and the cache through WithLocation; the same location keeps them.
        [Fact]
        public void TreeChoices_DroppedWhenTheLocationChanges()
        {
            List<TreeChoice> trees = [new("HG-Headbutt", 3)];
            var stored = PhaseInfoService.WithTrees(PhaseInfoService.WithLocation(ProductionPhases().Single(p => p.Name == "1-4 Route 30"), "74-headbutt"), trees);

            Assert.Null(PhaseInfoService.KeptTrees(stored, "34-land"));
            Assert.Null(PhaseInfoService.WithLocation(stored, "34-land").Trees);
            Assert.Null(PhaseInfoService.KeptTrees(stored, null));
            Assert.Null(PhaseInfoService.WithLocation(stored, null).Trees);
            Assert.Same(trees, PhaseInfoService.KeptTrees(stored, "74-headbutt"));
            Assert.Same(trees, PhaseInfoService.WithLocation(stored, "74-headbutt").Trees);
            Assert.Null(PhaseInfoService.KeptTrees(null, "74-headbutt"));
        }

        [Fact]
        public void WithTrees_PickThenClear_ChangesOnlyTheTrees()
        {
            foreach (var phase in ProductionPhases())
            {
                var before = phase.ToBsonDocument();
                List<TreeChoice> trees = [new("HG-Headbutt", 3), new("Pokemon.HeartGold", 0)];

                var picked = PhaseInfoService.WithTrees(phase, trees);
                var cleared = PhaseInfoService.WithTrees(picked, null);

                var expected = before.DeepClone().AsBsonDocument;
                expected["Trees"] = new BsonArray
                {
                    new BsonDocument { ["GameFile"] = "HG-Headbutt", ["Tree"] = 3 },
                    new BsonDocument { ["GameFile"] = "Pokemon.HeartGold", ["Tree"] = 0 }
                };
                Assert.Equal(expected, picked.ToBsonDocument());
                Assert.Equal(trees, BsonSerializer.Deserialize<PhaseInfo>(picked.ToBsonDocument()).Trees);
                Assert.Equal(before, cleared.ToBsonDocument());
                Assert.Equal(before, phase.ToBsonDocument());
            }
        }

        [Fact]
        public void WithAnchor_SetThenClear_ChangesOnlyTheAnchor()
        {
            foreach (var phase in ProductionPhases())
            {
                var before = phase.ToBsonDocument();
                var set = new MilestoneAnchor(new Anchor(34, 546, 300, 0, 0), Direction.Left);

                var withAnchor = PhaseInfoService.WithAnchor(phase, set);
                var cleared = PhaseInfoService.WithAnchor(withAnchor, null);

                var expected = before.DeepClone().AsBsonDocument;
                expected["Anchor"] = set.ToBsonDocument();
                Assert.Equal(expected, withAnchor.ToBsonDocument());
                Assert.Equal(before, cleared.ToBsonDocument());
                Assert.Equal(before, phase.ToBsonDocument());
            }
        }

        private static async Task<(string Refusal, PhaseInfoService Service)> Update(PhaseInfo phaseInfo)
        {
            var service = new PhaseInfoService(Metadata(), null!);
            var controller = new PhaseMetadataController(service, null!, null!, null!, null!, null!, null!, null!, null!);

            var e = await Assert.ThrowsAsync<ArgumentException>(() => controller.UpdatePhaseInfoAsync(phaseInfo));

            return (e.Message, service);
        }

        [Fact]
        public async Task UpdatePhaseInfo_EmptyRow_RefusedWith400_NothingWritten()
        {
            var phaseInfo = new PhaseInfo { GameName = "HGSS", Name = "Refused", Pokemon = [new PhasePokemonInfo { Name = " ", SpeciesId = 0, Amount = 1 }] };

            var (refusal, service) = await Update(phaseInfo);

            Assert.Equal("A Pokémon row has no name and no species.", refusal);
            Assert.Null(service.GetPhaseInfo(GameFlavor.HGSS, "Refused"));
        }

        [Fact]
        public async Task UpdatePhaseInfo_UnknownName_RefusedWith400_NothingWritten()
        {
            var phaseInfo = new PhaseInfo
            {
                GameName = "HGSS",
                Name = "Refused",
                Pokemon = [new PhasePokemonInfo { Name = "Pidgey", Amount = 1 }, new PhasePokemonInfo { Name = "Pidgy", Amount = 1 }]
            };

            var (refusal, service) = await Update(phaseInfo);

            Assert.Equal("\"Pidgy\" is not a Pokémon name.", refusal);
            Assert.Null(service.GetPhaseInfo(GameFlavor.HGSS, "Refused"));
        }

        [Fact]
        public async Task UpdatePhaseInfo_UnknownGame_RefusedWith400_NothingWritten()
        {
            var phaseInfo = new PhaseInfo { GameName = "Nope", Name = "Refused", Pokemon = [] };

            await Update(phaseInfo);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(RomVersion.HeartGold)]
        [InlineData(RomVersion.SoulSilver)]
        public void Seed_Route30Grass_ByVersionFilter(RomVersion? version)
        {
            var heartGold = SlotSpecies(RomVersion.HeartGold);
            var soulSilver = SlotSpecies(RomVersion.SoulSilver);

            var rows = Route30(GoalPreset.None, version);

            var expected = version switch
            {
                RomVersion.HeartGold => heartGold,
                RomVersion.SoulSilver => soulSilver,
                _ => heartGold.Union(soulSilver).ToHashSet()
            };
            Assert.Equal(expected.Order(), AnyForm(rows).Select(r => r.Entry.Species).Order());
            // Marked against both versions whatever the filter.
            Assert.All(rows, r => Assert.Equal(
                !soulSilver.Contains(r.Entry.Species) ? RomVersion.HeartGold : !heartGold.Contains(r.Entry.Species) ? RomVersion.SoulSilver : (RomVersion?)null,
                r.Version));
            Assert.Equal([Caterpie, Metapod, Spinarak], heartGold.Except(soulSilver).Order());
            Assert.Equal([Weedle, Kakuna, Ledyba], soulSilver.Except(heartGold).Order());
            if (version is { } only)
            {
                var otherOnly = only == RomVersion.HeartGold ? soulSilver.Except(heartGold) : heartGold.Except(soulSilver);
                Assert.DoesNotContain(rows, r => otherOnly.Contains(r.Entry.Species));
            }
        }

        [Fact]
        public void Seed_Route30Grass_InSlotOrder_FirstVersionThenNewOnes()
        {
            Assert.Equal([Pidgey, Caterpie, Metapod, Spinarak, Rattata, Hoothoot, Ledyba, Weedle, Kakuna],
                AnyForm(Route30(GoalPreset.None)).Select(r => r.Entry.Species));
        }

        [Fact]
        public void Seed_Route30Grass_Times()
        {
            var rows = AnyForm(Route30(GoalPreset.None));
            SlotCondition[] TimesOf(int species) => rows.Single(r => r.Entry.Species == species).Times;

            Assert.Equal([Night], TimesOf(Hoothoot));
            Assert.Equal([Morning, Day], TimesOf(Pidgey));
            Assert.Equal([Morning], TimesOf(Ledyba));
        }

        [Fact]
        public void Seed_Route32Grass_NoSoundSpecies()
        {
            var rows = PhaseInfoService.Seed(Hgss, "36-land", Versions(null), GoalPreset.None, Metadata());

            Assert.DoesNotContain(rows, r => r.Entry.Species is Whismur or Linoone or Buizel or Bidoof);
        }

        [Fact]
        public void Seed_Route30HoennSound()
        {
            var plain = AnyForm(Route30(GoalPreset.None)).Select(r => r.Entry.Species);

            var rows = AnyForm(PhaseInfoService.Seed(Hgss, "34-land-hoennsound", Versions(null), GoalPreset.None, Metadata()));

            Assert.Equal(plain.Append(Whismur).Append(Linoone).Order(), rows.Select(r => r.Entry.Species).Order());
            var whismur = rows.Single(r => r.Entry.Species == Whismur);
            Assert.Equal([Morning, Day, Night], whismur.Times);
            Assert.Null(whismur.Version);
            Assert.Equal([RomVersion.HeartGold, RomVersion.SoulSilver], PhaseInfoService.At(Hgss, "34-land-hoennsound").Keys.Order());
        }

        [Fact]
        public void Seed_Route30Grass_None_AllZero()
        {
            var rows = Route30(GoalPreset.None);

            Assert.All(rows, r => Assert.Equal(0, r.Entry.Amount));
            Assert.All(rows, r => Assert.False(r.Hidden));
            Assert.All(rows.GroupBy(r => r.Entry.Species), g => Assert.Single(g, r => r.Entry.FormCode is null));
        }

        // The game gives a static Pokémon once per save, so the living dex asks for one, not its line's size.
        [Fact]
        public void Seed_PrimoSlugma_LivingDex_One()
        {
            var row = Assert.Single(PhaseInfoService.Seed(Hgss, "158-static-218", Versions(null), GoalPreset.LivingDex, Metadata()));

            Assert.Equal(new GoalEntry(218, null, 1), row.Entry);
            Assert.False(row.Hidden);
        }

        [Fact]
        public void Seed_Dialga_LivingDex_One()
        {
            var row = Assert.Single(PhaseInfoService.Seed(Hgss, "522-static-483", Versions(null), GoalPreset.LivingDex, Metadata()));

            Assert.Equal(new GoalEntry(483, null, 1), row.Entry);
            Assert.False(row.Hidden);
        }

        [Theory]
        [InlineData(GoalPreset.None)]
        [InlineData(GoalPreset.FemaleForms)]
        [InlineData(GoalPreset.VersionExclusives)]
        public void Seed_Static_OtherPresets_Zero(GoalPreset preset)
        {
            var row = Assert.Single(PhaseInfoService.Seed(Hgss, "158-static-218", Versions(null), preset, Metadata()));

            Assert.Equal(new GoalEntry(218, null, 0), row.Entry);
        }

        [Theory]
        [InlineData(false, GoalPreset.LivingDex, 1)]
        [InlineData(false, GoalPreset.FemaleForms, 0)]
        [InlineData(false, GoalPreset.VersionExclusives, 0)]
        [InlineData(true, GoalPreset.LivingDex, 1)]
        [InlineData(true, GoalPreset.FemaleForms, 0)]
        public void Seed_DpptStarter_Presets_OneRow(bool platinum, GoalPreset preset, int amount)
        {
            var row = Assert.Single(platinum
                ? PhaseInfoService.Seed(Pt, "342-static-390", [RomVersion.Platinum], preset, Metadata())
                : PhaseInfoService.Seed(Dp, "334-static-390", [RomVersion.Diamond, RomVersion.Pearl], preset, Metadata()));

            Assert.Equal(new GoalEntry(390, null, amount), row.Entry);
            Assert.False(row.Hidden);
        }

        // A recorded female Bidoof on DP or Pt is "bidoof;f", the code of the female row seeded here.
        [Theory]
        [InlineData(RomVersion.Diamond)]
        [InlineData(RomVersion.Platinum)]
        public void Rows_Dppt_TwoLooks_AnyMaleFemale(RomVersion version)
        {
            var rows = GoalPresets.Rows(GoalPreset.FemaleForms, version, Bidoof, new Dictionary<string, int>(), Metadata()).ToList();

            Assert.Equal(["#399", "bidoof", "bidoof;f"], rows.Select(r => r.Entry.FormCode ?? CacheLoadRequest.SpeciesKey(r.Entry.Species)));
            Assert.Equal([true, false, false], rows.Select(r => r.Hidden));
        }

        [Fact]
        public void Seed_Route30Grass_LivingDex_LineSizes()
        {
            var rows = Route30(GoalPreset.LivingDex);
            int AmountOf(int species) => rows.Single(r => r.Entry.Species == species && r.Entry.FormCode is null).Entry.Amount;

            Assert.Equal(3, AmountOf(Pidgey));
            Assert.Equal(2, AmountOf(Rattata));
            Assert.Equal(3, AmountOf(Caterpie));
            Assert.Equal(2, AmountOf(Hoothoot));
            Assert.Equal(2, AmountOf(Ledyba));
        }

        [Fact]
        public void Seed_LivingDex_AddsLaterEvolutionsHiddenAtZero()
        {
            const int Pidgeotto = 17, Pidgeot = 18, Butterfree = 12, Ariados = 168, Raticate = 20, Noctowl = 164, Ledian = 166, Beedrill = 15;
            const int Doduo = 84, Dodrio = 85, Nincada = 290, Ninjask = 291, Shedinja = 292;

            var route30 = Route30(GoalPreset.LivingDex);
            var nincadaPlace = PhaseInfoService.Seed(Rs, "31-land", [RomVersion.Ruby, RomVersion.Sapphire], GoalPreset.LivingDex, Metadata());

            int[] added = [Pidgeotto, Pidgeot, Butterfree, Ariados, Raticate, Noctowl, Ledian, Beedrill];
            Assert.Equal(added.Select(s => (new GoalEntry(s, null, 0), true)), route30.TakeLast(added.Length).Select(r => (r.Entry, r.Hidden)));
            Assert.All(route30.SkipLast(added.Length), r => Assert.False(r.Hidden));
            Assert.Contains(nincadaPlace, r => r.Entry.Species == Nincada);
            Assert.Equal([(new GoalEntry(Ninjask, null, 0), true)], RowsOf(nincadaPlace, Ninjask));
            Assert.DoesNotContain(nincadaPlace, r => r.Entry.Species == Shedinja);
            foreach (RomVersion version in Versions(null))
            {
                var rows = PhaseInfoService.Seed(Hgss, "30-land", [version], GoalPreset.LivingDex, Metadata());
                Assert.Contains(rows, r => r.Entry.Species == Doduo);
                Assert.DoesNotContain(rows, r => r.Entry.Species == Dodrio && r.Hidden);
            }
            foreach (var preset in new[] { GoalPreset.None, GoalPreset.FemaleForms, GoalPreset.VersionExclusives })
            {
                Assert.DoesNotContain(Route30(preset), r => added.Contains(r.Entry.Species));
            }
        }

        [Fact]
        public void Seed_LivingDex_AddedRows_SameCatchesFinish()
        {
            var metadata = Metadata();
            var done = new HashSet<string>();
            foreach (var (game, milestones) in new[] { ("HGSS", Hgss), ("RS", Rs) })
            {
                foreach (string location in milestones.Values.SelectMany(v => v).Where(m => m.Modality != Modality.Static).Select(m => m.Id).Distinct())
                {
                    var seeded = PhaseInfoService.Seed(milestones, location, milestones.Keys.ToList(), GoalPreset.LivingDex, metadata);
                    foreach (var (version, here) in PhaseInfoService.At(milestones, location))
                    {
                        var met = here.Slots.Select(s => s.Species).Distinct().Order().ToList();
                        if (done.Add($"{game} {string.Join(",", met)} {string.Join(",", seeded.Select(r => r.Entry.Key).Order())}"))
                        {
                            AssertAddedRowsChangeNothing(game, location, version, milestones, seeded, met, metadata);
                        }
                    }
                }
            }
        }

        private static void AssertAddedRowsChangeNothing(string game, string location, RomVersion version, IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones,
            List<(GoalEntry Entry, bool Hidden, RomVersion? Version, SlotCondition[] Times)> seeded, List<int> met, PokemonMetadataService metadata)
        {
            foreach (bool cover in new[] { true, false })
            {
                PhaseInfo Phase(bool withAdded) => new()
                {
                    GameName = game,
                    Location = location,
                    EvolutionsCover = cover,
                    Pokemon = seeded.Where(r => withAdded || !r.Hidden).Select(r => new PhasePokemonInfo
                    {
                        SpeciesId = r.Entry.Species,
                        Name = metadata.GetPokemonMetadata(r.Entry.Species).PokemonName,
                        Amount = r.Entry.Amount,
                        FormCode = r.Entry.FormCode ?? metadata.GetPokemonMetadata(r.Entry.Species).PokeApiName,
                        RequireSpecificForm = r.Entry.FormCode is not null,
                        Hidden = r.Hidden
                    }).ToList()
                };
                PhaseInfo with = Phase(true), without = Phase(false);
                var rowsWith = MilestoneRows.Counted(with, milestones, version);
                var rowsWithout = MilestoneRows.Counted(without, milestones, version);
                var caught = new List<CaughtPokemon>();
                foreach (var (species, gender) in met.SelectMany(s => Enumerable.Repeat(s, seeded.First(r => r.Entry.Species == s).Entry.Amount))
                    .SelectMany(s => new[] { GoalPresets.Male, GoalPresets.Female }.Where(g => GoalPresets.CanBe(s, g)).Select(g => (s, g))))
                {
                    caught.Add(new CaughtPokemon
                    {
                        Phase = "",
                        GameFileName = "",
                        Pokemon = new PokemonData
                        {
                            Species = (ushort)species,
                            Name = metadata.GetPokemonMetadata(species).PokemonName,
                            Gender = gender,
                            FormCode = metadata.GetFormCode((ushort)species, gender, 0)
                        }
                    });
                    var pokemon = caught.Select(c => c.Pokemon).ToList();

                    Assert.Equal(MilestoneCount.Of(without, rowsWithout, pokemon, metadata), MilestoneCount.Of(with, rowsWith, pokemon, metadata).Take(rowsWithout.Count));
                    Assert.Equal(MilestoneRows.IsPhaseComplete(without, rowsWithout, caught, metadata), MilestoneRows.IsPhaseComplete(with, rowsWith, caught, metadata));
                }
            }
        }

        [Fact]
        public void Seed_Route30Grass_FemaleForms_FemaleAtFamilyCount_MaleAtZero()
        {
            var rows = Route30(GoalPreset.FemaleForms);

            Assert.Equal([(new GoalEntry(Rattata, null, 0), true), (new GoalEntry(Rattata, "rattata", 0), false), (new GoalEntry(Rattata, "rattata;f", 2), false)],
                RowsOf(rows, Rattata));
            Assert.Equal([(new GoalEntry(Ledyba, null, 0), true), (new GoalEntry(Ledyba, "ledyba", 0), false), (new GoalEntry(Ledyba, "ledyba;f", 2), false)],
                RowsOf(rows, Ledyba));
            Assert.Equal([(new GoalEntry(Pidgey, null, 0), false)], RowsOf(rows, Pidgey));
            Assert.Equal([(new GoalEntry(Hoothoot, null, 0), false)], RowsOf(rows, Hoothoot));
        }

        [Theory]
        [InlineData(GoalPreset.None, 0, false, 0, false, 0, false)]
        [InlineData(GoalPreset.LivingDex, 3, false, 2, false, 0, false)]
        [InlineData(GoalPreset.FemaleForms, 0, true, 0, false, 2, false)]
        [InlineData(GoalPreset.VersionExclusives, 0, false, 0, true, 0, true)]
        public void Seed_Route32_Zubat_PresetTable(GoalPreset preset, int any, bool anyHidden, int male, bool maleHidden, int female, bool femaleHidden)
        {
            var rows = PhaseInfoService.Seed(Hgss, "36-land", Versions(null), preset, Metadata());

            Assert.Equal([(new GoalEntry(Zubat, null, any), anyHidden), (new GoalEntry(Zubat, "zubat", male), maleHidden), (new GoalEntry(Zubat, "zubat;f", female), femaleHidden)],
                RowsOf(rows, Zubat));
        }

        [Fact]
        public void Seed_Route32_Zubat_ThreeDistinctKeys()
        {
            var rows = PhaseInfoService.Seed(Hgss, "36-land", Versions(null), GoalPreset.None, Metadata());

            Assert.Equal(["#41", "zubat", "zubat;f"], RowsOf(rows, Zubat).Select(r => r.Entry.Key));
        }

        [Theory]
        [InlineData(GoalPreset.None)]
        [InlineData(GoalPreset.LivingDex)]
        [InlineData(GoalPreset.FemaleForms)]
        [InlineData(GoalPreset.VersionExclusives)]
        public void Seed_Route30Grass_OneLook_AnyFormOnly(GoalPreset preset)
        {
            var pidgey = Assert.Single(RowsOf(Route30(preset), Pidgey));

            Assert.Null(pidgey.Entry.FormCode);
            Assert.False(pidgey.Hidden);
            if (preset == GoalPreset.FemaleForms)
            {
                Assert.Equal(0, pidgey.Entry.Amount);
            }
        }

        [Theory]
        [InlineData(GoalPreset.LivingDex, 2)]
        [InlineData(GoalPreset.FemaleForms, 0)]
        public void Seed_Onix_AnyFormOnlyAtFamilySize(GoalPreset preset, int amount)
        {
            // Union Cave 1F; Steelix has a female form, Onix has not.
            var rows = PhaseInfoService.Seed(Hgss, "99-land", Versions(null), preset, Metadata());

            Assert.Equal([(new GoalEntry(Onix, null, amount), false)], RowsOf(rows, Onix));
        }

        [Theory]
        [InlineData(null)]
        [InlineData(RomVersion.HeartGold)]
        [InlineData(RomVersion.SoulSilver)]
        public void Seed_Route30Grass_VersionExclusives_ExclusivesAtOne(RomVersion? version)
        {
            var exclusives = Versions(version).SelectMany(v => GoalPresets.Entries(GoalPreset.VersionExclusives, v, Hgss, Metadata()))
                .Select(e => e.Species).ToHashSet();

            var rows = Route30(GoalPreset.VersionExclusives, version);

            Assert.All(AnyForm(rows), r => Assert.Equal(exclusives.Contains(r.Entry.Species) ? 1 : 0, r.Entry.Amount));
            Assert.All(AnyForm(rows), r => Assert.False(r.Hidden));
            Assert.Contains(rows, r => r.Entry.Amount == 1);
            Assert.Contains(rows, r => r.Entry.Amount == 0);
            var forms = rows.Where(r => r.Entry.FormCode is not null).ToList();
            Assert.Contains(forms, r => r.Entry.Species == Rattata);
            Assert.All(forms, r => Assert.Equal(0, r.Entry.Amount));
            Assert.All(forms, r => Assert.True(r.Hidden));
        }

        [Fact]
        public void Seed_RuinsOfAlph_LivingDex_28UnownRows()
        {
            var rows = PhaseInfoService.Seed(Hgss, "315-land", Versions(null), GoalPreset.LivingDex, Metadata());

            Assert.Equal(28, rows.Count);
            Assert.All(rows, r => Assert.Equal(Unown, r.Entry.Species));
            Assert.All(rows, r => Assert.Equal(1, r.Entry.Amount));
            Assert.Equal(28, rows.Select(r => r.Entry.FormCode).Distinct().Count());
            Assert.All(rows, r => Assert.False(r.Hidden));
        }

        [Fact]
        public void Seed_RuinsOfAlph_None_OneAnyFormUnown()
        {
            var rows = PhaseInfoService.Seed(Hgss, "315-land", Versions(null), GoalPreset.None, Metadata());

            Assert.Equal([(new GoalEntry(Unown, null, 0), false)], RowsOf(rows, Unown));
        }

        [Theory]
        [InlineData(GoalPreset.None)]
        [InlineData(GoalPreset.LivingDex)]
        [InlineData(GoalPreset.VersionExclusives)]
        public void Seed_Rs_AnyFormOnly(GoalPreset preset)
        {
            // Granite Cave 1F.
            var rows = PhaseInfoService.Seed(Rs, "6151-land", [RomVersion.Ruby, RomVersion.Sapphire], preset, Metadata());

            Assert.All(rows, r => Assert.Null(r.Entry.FormCode));
            Assert.All(rows, r => Assert.Equal(preset == GoalPreset.LivingDex && r.Times.Length == 0, r.Hidden));
            var zubat = Assert.Single(RowsOf(rows, Zubat));
            if (preset == GoalPreset.LivingDex)
            {
                Assert.Equal(3, zubat.Entry.Amount);
            }
        }

        [Fact]
        public void Seed_Rs_FemaleForms_Throws()
        {
            var land = Rs[RomVersion.Ruby].First(m => m.Modality == Modality.Land).Id;

            Assert.Throws<ArgumentException>(() => PhaseInfoService.Seed(Rs, land, [RomVersion.Ruby, RomVersion.Sapphire], GoalPreset.FemaleForms, Metadata()));
        }

        [Fact]
        public void Times_Rs_AllDay()
        {
            var land = Rs[RomVersion.Ruby].First(m => m.Modality == Modality.Land);

            Assert.All(land.Slots, s => Assert.Equal([Morning, Day, Night], PhaseInfoService.Times([land], s.Species)));
        }

        [Fact]
        public void Times_NoneSlotUnderANightFishingSlot_MorningAndDayOnly()
        {
            var rod = new Milestone([1], Modality.GoodRod, false,
            [
                new Slot(0, 129, 10, 10, 60, SlotCondition.None),
                new Slot(1, 118, 10, 10, 40, SlotCondition.None),
                new Slot(1, 98, 10, 10, 40, SlotCondition.NightFishing)
            ], []);

            Assert.Equal([Morning, Day, Night], PhaseInfoService.Times([rod], 129));
            Assert.Equal([Morning, Day], PhaseInfoService.Times([rod], 118));
            Assert.Equal([Night], PhaseInfoService.Times([rod], 98));
            Assert.Empty(PhaseInfoService.Times([rod], Pidgey));
        }

        // The card's Route 32 rows as LocationRows builds them, for a milestone made from game data at
        // "Both versions": read for a file of this version, or, with null, the editor's read over both versions' slots.
        private static List<string> Route32Card(RomVersion? version, SlotCondition now)
        {
            var metadata = Metadata();
            var at = PhaseInfoService.At(Hgss, "36-land");
            IEnumerable<Milestone> scope = version is { } v ? [at[v]] : at.Values;
            var rows = AnyForm(PhaseInfoService.Seed(Hgss, "36-land", Versions(null), GoalPreset.None, metadata))
                .Select(r => (Name: metadata.RowName(r.Entry.Species, null), Only: r.Version, Times: PhaseInfoService.Times(scope, r.Entry.Species))).ToList();
            return rows.Where(r => PhaseInfoService.HiddenNow(r.Only, version, r.Times, now)).Select(r => r.Name).ToList();
        }

        [Theory]
        [InlineData(SlotCondition.Morning)]
        [InlineData(SlotCondition.Day)]
        [InlineData(SlotCondition.Night)]
        public void Route32Card_HeartGoldFile_SoulSilversEkansHiddenAndNeverComesBack(SlotCondition now)
        {
            // Today's rows hidden by the time of day, the same on the editor's read and on each version's file.
            List<string> byTime = now switch
            {
                SlotCondition.Morning => ["Wooper"],
                SlotCondition.Day => ["Zubat", "Wooper"],
                _ => ["Hoppip"]
            };
            // SoulSilver's Route 32 has Rattata in the morning and day only.
            List<string> soulSilver = now == Night ? ["Rattata", "Hoppip"] : byTime;

            var heartGold = Route32Card(RomVersion.HeartGold, now);
            var editor = Route32Card(null, now);
            var onSoulSilver = Route32Card(RomVersion.SoulSilver, now);

            Assert.Equal([.. byTime, "Ekans"], heartGold);
            Assert.Equal(byTime, editor);
            Assert.Equal(soulSilver, onSoulSilver);
        }

        [Fact]
        public void HiddenNow_LocationNotOnTheFilesVersion_OtherVersionRowShown()
        {
            Assert.False(PhaseInfoService.HiddenNow(RomVersion.SoulSilver, null, [], Day));
        }
    }
}
