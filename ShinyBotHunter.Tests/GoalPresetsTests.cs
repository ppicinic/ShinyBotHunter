using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class GoalPresetsTests
    {
        private const int Pidgey = 16, Pidgeot = 18, Rattata = 19, Raichu = 26, Vulpix = 37, Zubat = 41, Golbat = 42, Crobat = 169;
        private const int Growlithe = 58, Onix = 95, Eevee = 133, Ledyba = 165, Aipom = 190, Wooper = 194, Unown = 201;
        private const int Zangoose = 335, Seviper = 336;
        private const int Caterpie = 10, Metapod = 11, Butterfree = 12, Scyther = 123;
        private const int Weedle = 13, Kakuna = 14, Beedrill = 15, Pikachu = 25, NidoranF = 29, Hitmonlee = 106, Hitmonchan = 107;
        private const int Pichu = 172, Tyrogue = 236, Hitmontop = 237, Wurmple = 265, Silcoon = 266, Cascoon = 268;
        private const int Ralts = 280, Kirlia = 281, Nincada = 290, Ninjask = 291, Shedinja = 292, Roselia = 315, Snorunt = 361;
        private const int Shinx = 403, Luxio = 404, Burmy = 412, Combee = 415, Vespiquen = 416;
        private const int Voltorb = 100, Kangaskhan = 115, Giratina = 487;
        private const int Geodude = 74, Graveler = 75, Golem = 76, Chansey = 113, Blissey = 242, Murkrow = 198, Misdreavus = 200, Chimchar = 390;

        // Production's PokemonMetadata HasFemaleForm, species 1 to 493 (read-only export, 2026-11-25).
        private static readonly HashSet<int> HasFemaleForm =
        [
            3, 12, 19, 20, 25, 26, 29, 30, 31, 41, 42, 44, 45, 64, 65, 84, 85, 97, 111, 112, 113, 115, 118, 119, 123, 124, 129, 130,
            133, 154, 165, 166, 178, 185, 186, 190, 194, 195, 198, 202, 203, 207, 208, 212, 214, 215, 217, 221, 224, 229, 232, 238,
            241, 242, 255, 256, 257, 267, 269, 272, 274, 275, 307, 308, 314, 315, 316, 317, 322, 323, 332, 350, 369, 380, 396, 397,
            398, 399, 400, 401, 402, 403, 404, 405, 407, 413, 415, 416, 417, 418, 419, 424, 440, 443, 444, 445, 449, 450, 453, 454,
            456, 457, 459, 460, 461, 464, 465, 473, 478, 488
        ];

        private static readonly Dictionary<int, string> Slugs = new()
        {
            [Pidgey] = "pidgey", [Rattata] = "rattata", [Zubat] = "zubat", [Golbat] = "golbat", [Ledyba] = "ledyba", [Wooper] = "wooper"
        };

        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Hgss =
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"));
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> WithoutContest =
            Hgss.ToDictionary(v => v.Key, v => (IReadOnlyList<Milestone>)v.Value.Where(m => m.Modality != Modality.BugContest).ToList());
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Rs =
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "RS"));
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Dp =
            MilestoneFile.LoadStatic(Path.Combine(RepoPaths.AppProject, "Data", "DP"), [RomVersion.Diamond, RomVersion.Pearl]);
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Pt =
            MilestoneFile.LoadStatic(Path.Combine(RepoPaths.AppProject, "Data", "Pt"), [RomVersion.Platinum]);
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> DpLand = new Dictionary<RomVersion, IReadOnlyList<Milestone>>
        {
            [RomVersion.Diamond] = [Land(Zubat, Chansey, Geodude, Unown, Murkrow)],
            [RomVersion.Pearl] = [Land(Zubat, Chansey, Geodude, Unown, Misdreavus)]
        };
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> PtLand = new Dictionary<RomVersion, IReadOnlyList<Milestone>>
        {
            [RomVersion.Platinum] = [Land(Zubat, Chansey, Geodude, Unown)]
        };

        private static Milestone Land(params int[] species)
            => new([1], Modality.Land, true, [.. species.Select((s, i) => new Slot(i, s, 5, 5, 20, SlotCondition.None))], []);

        private static PokemonMetadataService Metadata()
        {
            var metadata = new PokemonMetadataService(null!);
            for (int id = 1; id <= 493; id++)
            {
                metadata.Seed(new PokemonMetadata
                {
                    Id = id,
                    PokemonName = $"Species {id}",
                    PokeApiName = Slugs.GetValueOrDefault(id, $"species-{id}"),
                    HasFemaleForm = HasFemaleForm.Contains(id)
                });
            }
            return metadata;
        }

        private static int AnyForm(IEnumerable<GoalEntry> entries, int species) => entries.Single(e => e.Species == species && e.FormCode is null).Amount;

        private static int MaleForm(IEnumerable<GoalEntry> entries, int species)
            => entries.Single(e => e.Species == species && e.FormCode is not null && !e.FormCode.EndsWith(";f")).Amount;

        private static int FemaleForm(IEnumerable<GoalEntry> entries, int species)
            => entries.Single(e => e.Species == species && e.FormCode?.EndsWith(";f") == true).Amount;

        // TID 0, SID 0 and PID 0 give shiny value 0; PID 0x00080000 gives 8, not shiny.
        private static PokemonData Pokemon(int species, string formCode, bool shiny = true)
            => new PokemonData { Species = (ushort)species, FormCode = formCode, PID = shiny ? 0u : 0x00080000u };

        [Fact]
        public void HgssLivingDex_EverySpeciesAtWhatItFills()
        {
            var entries = GoalPresets.Entries(GoalPreset.LivingDex, RomVersion.SoulSilver, Hgss, Metadata());

            Assert.Equal(492, entries.Count(e => e.FormCode is null));
            Assert.Equal(Enumerable.Range(1, 493).Where(s => s != Unown), entries.Where(e => e.FormCode is null).Select(e => e.Species));
            var letters = entries.Where(e => e.Species == Unown).ToList();
            Assert.Equal(28, letters.Count);
            Assert.All(letters, e => Assert.Equal(1, e.Amount));
            Assert.Equal(["unown-a", "unown-z", "unown-exclamation", "unown-question"],
                new[] { letters[0], letters[25], letters[26], letters[27] }.Select(e => e.FormCode));
            Assert.Equal(3, AnyForm(entries, Pidgey));
            Assert.Equal(1, AnyForm(entries, Pidgeot));
            Assert.Equal(3, AnyForm(entries, Zubat));
            Assert.Equal(1, AnyForm(entries, Crobat));
            Assert.Equal(1, AnyForm(entries, Raichu));
            Assert.Equal(2, AnyForm(entries, Ledyba));
            Assert.Equal(2, AnyForm(entries, Onix));
            Assert.Equal(8, AnyForm(entries, Eevee));
            Assert.Equal(2, AnyForm(entries, Aipom));
            Assert.Contains(new GoalEntry(Zubat, "zubat", 2), entries);
            Assert.Contains(new GoalEntry(Golbat, "golbat", 1), entries);
            Assert.DoesNotContain(entries, e => (e.Species == Crobat || e.Species == Onix) && e.FormCode is not null);
            Assert.DoesNotContain(entries, e => e.FormCode?.EndsWith(";f") == true);
        }

        [Fact]
        public void RsLivingDex_EverySpeciesAtWhatItFills()
        {
            var entries = GoalPresets.Entries(GoalPreset.LivingDex, RomVersion.Ruby, Rs, Metadata());

            Assert.Equal(385, entries.Count(e => e.FormCode is null));
            Assert.Equal(28, entries.Count(e => e.Species == Unown));
            Assert.Equal(386, entries.Max(e => e.Species));
            Assert.Equal(6, AnyForm(entries, Eevee));
            Assert.Equal(1, AnyForm(entries, Aipom));
            Assert.Equal(2, AnyForm(entries, Onix));
            Assert.Equal(3, AnyForm(entries, Zubat));
            Assert.All(entries.Where(e => e.FormCode is not null), e => Assert.Equal(Unown, e.Species));
        }

        [Fact]
        public void HgssFemaleForms_FemaleAtWhatSheFills_MaleAtZero()
        {
            var entries = GoalPresets.Entries(GoalPreset.FemaleForms, RomVersion.HeartGold, Hgss, Metadata());

            Assert.Equal(2 * HasFemaleForm.Count, entries.Count);
            Assert.Equal(new[] { new GoalEntry(Zubat, "zubat;f", 2), new GoalEntry(Zubat, "zubat", 0) }, entries.Where(e => e.Species == Zubat));
            Assert.Equal(new[] { new GoalEntry(Golbat, "golbat;f", 1), new GoalEntry(Golbat, "golbat", 0) }, entries.Where(e => e.Species == Golbat));
            Assert.Equal(2, entries.Single(e => e.FormCode == "wooper;f").Amount);
            Assert.Equal(2, entries.Single(e => e.FormCode == "ledyba;f").Amount);
            Assert.Equal(2, entries.Single(e => e.FormCode == "rattata;f").Amount);
            Assert.DoesNotContain(entries, e => e.Species == Crobat);
            Assert.DoesNotContain(entries, e => e.Species == Pidgey);
        }

        [Theory]
        [InlineData(RomVersion.HeartGold)]
        [InlineData(RomVersion.SoulSilver)]
        [InlineData(RomVersion.Ruby)]
        [InlineData(RomVersion.Sapphire)]
        [InlineData(RomVersion.Diamond)]
        [InlineData(RomVersion.Pearl)]
        [InlineData(RomVersion.Platinum)]
        public void LivingDex_SpeciesAndWhatItEvolvesInto(RomVersion version)
        {
            var entries = GoalPresets.Entries(GoalPreset.LivingDex, version, Hgss, Metadata());

            Assert.Equal([3, 2, 1], new[] { Weedle, Kakuna, Beedrill }.Select(s => AnyForm(entries, s)));
            Assert.Equal([2, 1, 1], new[] { Nincada, Ninjask, Shedinja }.Select(s => AnyForm(entries, s)));
            Assert.Equal([3, 2, 1], new[] { Pichu, Pikachu, Raichu }.Select(s => AnyForm(entries, s)));
            Assert.Equal([5, 2, 2], new[] { Wurmple, Silcoon, Cascoon }.Select(s => AnyForm(entries, s)));
            Assert.Equal([4, 1, 1, 1], new[] { Tyrogue, Hitmonlee, Hitmonchan, Hitmontop }.Select(s => AnyForm(entries, s)));
        }

        [Fact]
        public void LivingDex_OnlyTheGamesOwnEvolutions()
        {
            var ruby = GoalPresets.Entries(GoalPreset.LivingDex, RomVersion.Ruby, Rs, Metadata());
            var heartGold = GoalPresets.Entries(GoalPreset.LivingDex, RomVersion.HeartGold, Hgss, Metadata());

            int[] species = [Eevee, Snorunt, Ralts, Kirlia, Roselia];
            Assert.Equal([6, 2, 3, 2, 1], species.Select(s => AnyForm(ruby, s)));
            Assert.Equal([8, 3, 4, 3, 2], species.Select(s => AnyForm(heartGold, s)));
        }

        [Fact]
        public void GenderRows_OnlyWhatThatGenderCanBecome()
        {
            var livingDex = GoalPresets.Entries(GoalPreset.LivingDex, RomVersion.HeartGold, Hgss, Metadata());
            var femaleForms = GoalPresets.Entries(GoalPreset.FemaleForms, RomVersion.HeartGold, Hgss, Metadata());

            Assert.Equal(2, AnyForm(livingDex, Combee));
            Assert.Equal([1, 3, 2, 1], new[] { Combee, Shinx, Luxio, Eevee }.Select(s => MaleForm(livingDex, s)));
            Assert.Equal([2, 1, 3, 3, 2], new[] { Combee, Vespiquen, NidoranF, Shinx, Luxio }.Select(s => FemaleForm(femaleForms, s)));
            int[] neverMale = [NidoranF, 30, 31, 113, 115, 124, 238, 241, 242, 314, 380, 413, Vespiquen, 440, 478, 488];
            Assert.All(neverMale, s => Assert.Equal(0, MaleForm(livingDex, s)));
            Assert.DoesNotContain(livingDex.Concat(femaleForms), e => e.Species is Burmy or Snorunt && e.FormCode is not null);
        }

        [Fact]
        public void RsFemaleForms_Refused()
        {
            Assert.Throws<ArgumentException>(() => GoalPresets.Entries(GoalPreset.FemaleForms, RomVersion.Sapphire, Rs, Metadata()));
        }

        [Fact]
        public void HgssVersionExclusives_OneEach()
        {
            var heartGold = GoalPresets.Entries(GoalPreset.VersionExclusives, RomVersion.HeartGold, Hgss, Metadata());
            var soulSilver = GoalPresets.Entries(GoalPreset.VersionExclusives, RomVersion.SoulSilver, Hgss, Metadata());

            Assert.Contains(new GoalEntry(Growlithe, null, 1), heartGold);
            Assert.DoesNotContain(heartGold, e => e.Species == Vulpix);
            Assert.Contains(new GoalEntry(Vulpix, null, 1), soulSilver);
            Assert.DoesNotContain(soulSilver, e => e.Species == Growlithe);
            Assert.All(heartGold.Concat(soulSilver), e => Assert.Equal(1, e.Amount));
            var heartGoldSlots = WithoutContest[RomVersion.HeartGold].SelectMany(m => m.Slots).Select(s => s.Species).ToHashSet();
            var soulSilverSlots = WithoutContest[RomVersion.SoulSilver].SelectMany(m => m.Slots).Select(s => s.Species).ToHashSet();
            Assert.All(heartGold, e => Assert.DoesNotContain(e.Species, soulSilverSlots));
            Assert.All(soulSilver, e => Assert.DoesNotContain(e.Species, heartGoldSlots));
        }

        [Theory]
        [InlineData(RomVersion.HeartGold, new[] { Caterpie, Metapod, Butterfree }, new[] { Weedle, Kakuna, Beedrill })]
        [InlineData(RomVersion.SoulSilver, new[] { Weedle, Kakuna, Beedrill }, new[] { Caterpie, Metapod, Butterfree })]
        public void HgssVersionExclusives_ContestChangesNothing(RomVersion version, int[] own, int[] others)
        {
            var entries = GoalPresets.Entries(GoalPreset.VersionExclusives, version, Hgss, Metadata());

            Assert.Equal(GoalPresets.Entries(GoalPreset.VersionExclusives, version, WithoutContest, Metadata()), entries);
            Assert.All(own, s => Assert.Contains(new GoalEntry(s, null, 1), entries));
            Assert.All(others, s => Assert.DoesNotContain(entries, e => e.Species == s));
        }

        [Fact]
        public void BugContestSeed()
        {
            var rows = PhaseInfoService.Seed(Hgss, "487-bugcontest-tuesday", [RomVersion.HeartGold, RomVersion.SoulSilver], GoalPreset.LivingDex, Metadata());

            Assert.Equal(3, AnyForm(rows.Select(r => r.Entry), Caterpie));
            Assert.Equal(2, AnyForm(rows.Select(r => r.Entry), Scyther));
            var met = rows.Where(r => !r.Hidden).ToList();
            Assert.Equal(10, met.Select(r => r.Entry.Species).Distinct().Count());
            Assert.All(met, r => Assert.Equal([SlotCondition.Morning, SlotCondition.Day, SlotCondition.Night], r.Times));
            Assert.All(rows, r => Assert.Null(r.Version));
        }

        [Fact]
        public void RsVersionExclusives_OneEach()
        {
            var ruby = GoalPresets.Entries(GoalPreset.VersionExclusives, RomVersion.Ruby, Rs, Metadata());
            var sapphire = GoalPresets.Entries(GoalPreset.VersionExclusives, RomVersion.Sapphire, Rs, Metadata());

            Assert.Contains(new GoalEntry(Zangoose, null, 1), ruby);
            Assert.DoesNotContain(ruby, e => e.Species == Seviper);
            Assert.Contains(new GoalEntry(Seviper, null, 1), sapphire);
            Assert.DoesNotContain(sapphire, e => e.Species == Zangoose);
            Assert.All(ruby.Concat(sapphire), e => Assert.Equal(1, e.Amount));
        }

        [Theory]
        [InlineData(RomVersion.Diamond)]
        [InlineData(RomVersion.Pearl)]
        [InlineData(RomVersion.Platinum)]
        public void DpptLivingDex_EverySpeciesAtWhatItFills(RomVersion version)
        {
            var entries = GoalPresets.Entries(GoalPreset.LivingDex, version, version == RomVersion.Platinum ? Pt : Dp, Metadata());

            Assert.Equal(492, entries.Count(e => e.FormCode is null));
            Assert.Equal(Enumerable.Range(1, 493).Where(s => s != Unown), entries.Where(e => e.FormCode is null).Select(e => e.Species));
            var letters = entries.Where(e => e.Species == Unown).ToList();
            Assert.Equal(28, letters.Count);
            Assert.All(letters, e => Assert.Equal(1, e.Amount));
            Assert.Equal(3, AnyForm(entries, Zubat));
            Assert.Contains(new GoalEntry(Zubat, "zubat", 2), entries);
            Assert.Contains(new GoalEntry(Golbat, "golbat", 1), entries);
            Assert.DoesNotContain(entries, e => e.FormCode?.EndsWith(";f") == true);
        }

        [Theory]
        [InlineData(RomVersion.Diamond)]
        [InlineData(RomVersion.Pearl)]
        [InlineData(RomVersion.Platinum)]
        public void DpptFemaleForms_FemaleAtWhatSheFills_MaleAtZero(RomVersion version)
        {
            var entries = GoalPresets.Entries(GoalPreset.FemaleForms, version, version == RomVersion.Platinum ? Pt : Dp, Metadata());

            Assert.Equal(2 * HasFemaleForm.Count, entries.Count);
            Assert.Equal(new[] { new GoalEntry(Zubat, "zubat;f", 2), new GoalEntry(Zubat, "zubat", 0) }, entries.Where(e => e.Species == Zubat));
            Assert.DoesNotContain(entries, e => e.Species == Crobat);
        }

        [Theory]
        [InlineData(RomVersion.Diamond)]
        [InlineData(RomVersion.Pearl)]
        [InlineData(RomVersion.Platinum)]
        public void DpptLivingDexFemale_FemaleInPlaceOfMale(RomVersion version)
        {
            var places = version == RomVersion.Platinum ? Pt : Dp;
            var male = GoalPresets.Entries(GoalPreset.LivingDex, version, places, Metadata());
            var female = GoalPresets.Entries(GoalPreset.LivingDexFemale, version, places, Metadata());

            Assert.Equal(male.Where(e => e.FormCode is null || e.Species == Unown), female.Where(e => e.FormCode is null || e.Species == Unown));
            Assert.Equal([3, 2, 2], new[] { Zubat, Chansey, Combee }.Select(s => AnyForm(female, s)));
            Assert.Equal([2, 0, 1], new[] { Zubat, Chansey, Combee }.Select(s => MaleForm(male, s)));
            Assert.Equal([2, 2, 2], new[] { Zubat, Chansey, Combee }.Select(s => FemaleForm(female, s)));
            Assert.All(female.Where(e => e.FormCode is not null && e.Species != Unown), e => Assert.EndsWith(";f", e.FormCode));
            Assert.Equal(28, female.Count(e => e.Species == Unown && e.Amount == 1));
        }

        [Theory]
        [InlineData(RomVersion.Diamond)]
        [InlineData(RomVersion.Pearl)]
        [InlineData(RomVersion.Platinum)]
        public void DpptLivingDexFemale_OneLookSpecies_NoGenderRow(RomVersion version)
        {
            var entries = GoalPresets.Entries(GoalPreset.LivingDexFemale, version, version == RomVersion.Platinum ? Pt : Dp, Metadata());

            Assert.Equal(HasFemaleForm.Append(Unown).Order(), entries.Where(e => e.FormCode is not null).Select(e => e.Species).Distinct().Order());
        }

        [Theory]
        [InlineData(RomVersion.Diamond, GoalPreset.LivingDex, 2, 0, 0, 0)]
        [InlineData(RomVersion.Pearl, GoalPreset.LivingDex, 2, 0, 0, 0)]
        [InlineData(RomVersion.Platinum, GoalPreset.LivingDex, 2, 0, 0, 0)]
        [InlineData(RomVersion.Diamond, GoalPreset.LivingDexFemale, 0, 2, 0, 2)]
        [InlineData(RomVersion.Pearl, GoalPreset.LivingDexFemale, 0, 2, 0, 2)]
        [InlineData(RomVersion.Platinum, GoalPreset.LivingDexFemale, 0, 2, 0, 2)]
        public void DpptSeed_LivingDex_MaleAndFemaleSprites(RomVersion version, GoalPreset preset, int zubatMale, int zubatFemale, int chanseyMale, int chanseyFemale)
        {
            var rows = PhaseInfoService.Seed(version == RomVersion.Platinum ? PtLand : DpLand, "1-land", [version], preset, Metadata());

            GoalEntry[] Of(int species) => rows.Where(r => r.Entry.Species == species && !r.Hidden).Select(r => r.Entry).ToArray();
            Assert.Equal([new(Zubat, null, 3), new(Zubat, "zubat", zubatMale), new(Zubat, "zubat;f", zubatFemale)], Of(Zubat));
            Assert.Equal([new(Chansey, null, 2), new(Chansey, "species-113", chanseyMale), new(Chansey, "species-113;f", chanseyFemale)], Of(Chansey));
            Assert.Equal([new GoalEntry(Geodude, null, 3)], Of(Geodude));
            Assert.Equal(28, Of(Unown).Count(e => e.FormCode is not null && e.Amount == 1));
            var hidden = rows.Where(r => r.Hidden).Select(r => r.Entry).ToList();
            Assert.All(new[] { Golbat, Crobat, Graveler, Golem, Blissey }, s => Assert.Contains(new GoalEntry(s, null, 0), hidden));
            Assert.DoesNotContain(hidden, e => e.Species is Zubat or Chansey or Geodude or Unown);
        }

        [Fact]
        public void DpSeed_Starter_LivingDexFemale_One()
        {
            var row = Assert.Single(PhaseInfoService.Seed(Dp, "334-static-390", [RomVersion.Diamond, RomVersion.Pearl], GoalPreset.LivingDexFemale, Metadata()));

            Assert.Equal((new GoalEntry(Chimchar, null, 1), false), (row.Entry, row.Hidden));
        }

        [Theory]
        [InlineData(RomVersion.Diamond, Murkrow)]
        [InlineData(RomVersion.Pearl, Misdreavus)]
        public void DpVersionExclusives_OneEach(RomVersion version, int species)
        {
            Assert.Equal([new GoalEntry(species, null, 1)], GoalPresets.Entries(GoalPreset.VersionExclusives, version, DpLand, Metadata()));
        }

        // Both versions' data holds the same three starters, so nothing is exclusive yet.
        [Theory]
        [InlineData(RomVersion.Diamond)]
        [InlineData(RomVersion.Pearl)]
        public void DpVersionExclusives_EmptyWhileOnlyTheStartersAreLoaded(RomVersion version)
        {
            Assert.Empty(GoalPresets.Entries(GoalPreset.VersionExclusives, version, Dp, Metadata()));
        }

        [Fact]
        public void PtVersionExclusives_Refused()
        {
            Assert.Throws<ArgumentException>(() => GoalPresets.Entries(GoalPreset.VersionExclusives, RomVersion.Platinum, Pt, Metadata()));
        }

        [Fact]
        public void HgssNone_IsEmpty()
        {
            Assert.Empty(GoalPresets.Entries(GoalPreset.None, RomVersion.HeartGold, Hgss, Metadata()));
        }

        [Fact]
        public void Defaults_OneEntryPerRowKey()
        {
            var formCodes = HasFemaleForm.Select(s => Slugs.GetValueOrDefault(s, $"species-{s}")).SelectMany(code => new[] { code, $"{code};f" });

            var hgss = GoalPresets.Defaults(GameFlavor.HGSS, Metadata()).Keys;
            var rs = GoalPresets.Defaults(GameFlavor.RS, Metadata()).Keys;

            Assert.Equal(Enumerable.Range(1, 493).Select(s => $"#{s}").Concat(formCodes).Order(), hgss.Where(k => !k.StartsWith('#') || !k.Contains(';')).Order());
            Assert.Equal(Enumerable.Range(1, 386).Select(s => $"#{s}").Order(), rs.Where(k => !k.Contains(';')).Order());
            Assert.Equal(["#13", "#13;f", "#13;m"], hgss.Where(k => k.Split(';')[0] == "#13").Order());
            Assert.Equal(["#41", "zubat", "zubat;f"], hgss.Where(k => k.Split(';')[0] is "#41" or "zubat").Order());
            Assert.Equal(["#41", "#41;f", "#41;m"], rs.Where(k => k.Split(';')[0] is "#41" or "zubat").Order());
        }

        [Fact]
        public void Defaults_GenderlessSpecies_HasNoGenderKey()
        {
            var keys = GoalPresets.Defaults(GameFlavor.HGSS, Metadata()).Keys;

            Assert.All(new[] { Voltorb, Unown, Shedinja, Giratina }, s => Assert.Equal([$"#{s}"], keys.Where(k => k.Split(';')[0] == $"#{s}")));
        }

        [Fact]
        public void Defaults_Dp_HasTheGenderRowKeys()
        {
            var defaults = GoalPresets.Defaults(GameFlavor.DP, Metadata());

            Assert.All(new[] { "#74;f", "#74;m", "zubat", "zubat;f" }, key => Assert.True(defaults[key].Amount > 0, key));
        }

        [Fact]
        public void Defaults_AGenderTheSpeciesCannotHave_IsAtZero()
        {
            var defaults = GoalPresets.Defaults(GameFlavor.HGSS, Metadata());

            foreach (int species in Enumerable.Range(1, 493).Where(s => !PKHeX.Core.PersonalTable.HGSS[s].Genderless))
            {
                var (male, female) = HasFemaleForm.Contains(species)
                    ? (Slugs.GetValueOrDefault(species, $"species-{species}"), $"{Slugs.GetValueOrDefault(species, $"species-{species}")};f")
                    : ($"#{species};m", $"#{species};f");
                Assert.Equal(GoalPresets.CanBe(species, GoalPresets.Male), defaults[male].Amount > 0);
                Assert.Equal(GoalPresets.CanBe(species, GoalPresets.Female), defaults[female].Amount > 0);
            }
            Assert.Equal(0, defaults[$"#{Hitmonlee};f"].Amount);
            Assert.Equal(0, defaults[$"species-{Kangaskhan}"].Amount);
            Assert.Equal(3, defaults["#13;f"].Amount);
            Assert.Equal([new CoverCap(Kakuna, 2)], defaults["#13;f"].CoveredBy);
        }

        [Fact]
        public void Defaults_NamesAmountsAndCaps()
        {
            var defaults = GoalPresets.Defaults(GameFlavor.HGSS, Metadata());

            Assert.Equal("Species 13", defaults["#13"].Name);
            Assert.Equal(3, defaults["#13"].Amount);
            Assert.Equal([new CoverCap(Kakuna, 2)], defaults["#13"].CoveredBy);
            Assert.Equal(1, defaults["#15"].Amount);
            Assert.Empty(defaults["#15"].CoveredBy);
            Assert.Equal("Species 41", defaults["zubat"].Name);
            Assert.Equal(2, defaults["zubat"].Amount);
            Assert.Equal([new CoverCap(Golbat, 1)], defaults["zubat"].CoveredBy);
            Assert.Equal(2, defaults["#290"].Amount);
            Assert.Equal([new CoverCap(Ninjask, 1), new CoverCap(Shedinja, 0)], defaults["#290"].CoveredBy);
        }

        [Theory]
        [InlineData("#14", "#13", null)]
        [InlineData("#14;f", "#13;f", null)]
        [InlineData("#13", null, null)]
        [InlineData("#266", null, null)]
        [InlineData("#268;m", null, null)]
        [InlineData("#267", "#266", null)]
        [InlineData("#282", "#281", null)]
        [InlineData("#475", "#281", GoalPresets.Male)]
        [InlineData("#475;m", "#281;m", null)]
        [InlineData("#475;f", null, null)]
        [InlineData("#478", "#361", GoalPresets.Female)]
        [InlineData("species-478;f", "#361;f", null)]
        [InlineData("species-478", null, null)]
        [InlineData("#416", "#415", GoalPresets.Female)]
        [InlineData("species-416;f", "species-415;f", null)]
        [InlineData("#292", "#290", null)]
        [InlineData("#101", "#100", null)]
        [InlineData("#30", "#29", null)]
        [InlineData("species-25", "#172;m", null)]
        [InlineData("#169;f", "golbat;f", null)]
        public void Defaults_WhereASpareComesFrom(string key, string? from, byte? gender)
        {
            var entry = GoalPresets.Defaults(GameFlavor.HGSS, Metadata())[key];

            Assert.Equal((from, gender), (entry.SpareFrom, entry.SpareGender));
        }

        [Theory]
        [InlineData(GameFlavor.HGSS)]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        [InlineData(GameFlavor.RS)]
        public void Defaults_ASpareComesFromAnEntryThatLeadsToIt(GameFlavor game)
        {
            var defaults = GoalPresets.Defaults(game, Metadata());

            Assert.All(defaults.Values.Where(e => e.SpareFrom is not null),
                e => Assert.Contains(defaults[e.SpareFrom!].CoveredBy, c => defaults[$"#{c.SpeciesId}"].Name == e.Name));
        }
    }
}
