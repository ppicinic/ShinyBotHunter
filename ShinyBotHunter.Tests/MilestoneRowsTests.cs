using MongoDB.Bson.Serialization;
using PKHeX.Core;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Games.Rs;

namespace ShinyBotHunter.Tests
{
    public class MilestoneRowsTests
    {
        private const int Caterpie = 10, Metapod = 11, Weedle = 13, Kakuna = 14, Pidgey = 16, Rattata = 19, Hoothoot = 163, Ledyba = 165;
        private const int Spinarak = 167, Unown = 201;
        private const string File = "Pokemon SoulSilver";

        // Female-form species in Route 30's families (production's PokemonMetadata, read-only export, 2026-11-25).
        private static readonly HashSet<int> HasFemaleForm = [19, 20, 165, 166, 399, 400, 418, 419];

        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Hgss =
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"));

        // Production's 20 phase documents as stored (read-only export, 2026-11-25).
        private static readonly List<PhaseInfo> ProductionPhases = BsonSerializer.Deserialize<List<PhaseInfo>>(
            System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "production-phases.json")));

        private static PokemonMetadataService Metadata(params int[] alsoTwoLooks)
        {
            var metadata = new PokemonMetadataService(null!);
            for (ushort id = 1; id <= 493; id++)
            {
                string name = SpeciesName.GetSpeciesName(id, (int)LanguageID.English);
                metadata.Seed(new PokemonMetadata { Id = id, PokemonName = name, PokeApiName = name.ToLowerInvariant(),
                    HasFemaleForm = HasFemaleForm.Contains(id) || alsoTwoLooks.Contains(id) });
            }
            return metadata;
        }

        private static Milestone Route30(RomVersion version) => Hgss[version].Single(m => m.Id == "34-land");

        // TID 0, SID 0 and PID 0 give shiny value 0; PID 0x00080000 gives 8, not shiny.
        private static CaughtPokemon Caught(string name, int species, string gameFileName, bool shiny = true) => new()
        {
            Pokemon = new PokemonData { Name = name, Species = (ushort)species, FormCode = name.ToLowerInvariant(), PID = shiny ? 0u : 0x00080000u },
            Phase = "1-4 Route 30",
            GameFileName = gameFileName
        };

        private static PhasePokemonInfo Row(string name, int species, int amount = 1)
            => new() { Name = name, SpeciesId = species, Amount = amount, FormCode = name.ToLowerInvariant() };

        // Both versions' Route 30 species, HeartGold's slot order first, and Growlithe, which neither has there.
        private static PhaseInfo Route30Milestone(string? location = "34-land") => new()
        {
            Name = "1-4 Route 30",
            Location = location,
            Pokemon =
            [
                Row("Caterpie", Caterpie), Row("Metapod", Metapod), Row("Spinarak", Spinarak), Row("Ledyba", Ledyba), Row("Weedle", Weedle),
                Row("Kakuna", Kakuna), Row("Pidgey", Pidgey), Row("Rattata", Rattata), Row("Hoothoot", Hoothoot), Row("Growlithe", Growlithe)
            ]
        };

        private const int Growlithe = 58;

        [Fact]
        public void Counted_NoLocation_EveryRow()
        {
            Assert.Equal(20, ProductionPhases.Count);
            Assert.All(ProductionPhases, p => Assert.All(new[] { RomVersion.HeartGold, RomVersion.SoulSilver },
                v => Assert.Equal(p.Pokemon, MilestoneRows.Counted(p, Hgss, v))));
        }

        [Theory]
        [InlineData(RomVersion.HeartGold, new[] { Weedle, Kakuna, Ledyba })]
        [InlineData(RomVersion.SoulSilver, new[] { Caterpie, Metapod, Spinarak })]
        public void Counted_Route30_LeavesOutTheOtherVersionsSpecies(RomVersion version, int[] leftOut)
        {
            var phase = Route30Milestone();

            var counted = MilestoneRows.Counted(phase, Hgss, version);

            Assert.Equal(phase.Pokemon.Where(r => !leftOut.Contains(r.SpeciesId)), counted);
            Assert.Contains(counted, r => r.SpeciesId == Pidgey);
        }

        [Fact]
        public void Counted_VersionUnknown_EveryRow()
        {
            var phase = Route30Milestone();

            Assert.Equal(phase.Pokemon, MilestoneRows.Counted(phase, Hgss, null));
            Assert.Equal(phase.Pokemon, MilestoneRows.Counted(phase, null, RomVersion.HeartGold));
        }

        [Theory]
        [InlineData(RomVersion.HeartGold)]
        [InlineData(RomVersion.SoulSilver)]
        public void Counted_HandAddedRow_Kept(RomVersion version)
        {
            Assert.Contains(MilestoneRows.Counted(Route30Milestone(), Hgss, version), r => r.SpeciesId == Growlithe);
        }

        [Fact]
        public void Wanted_RowsStillShort()
        {
            var phase = new PhaseInfo { Name = "1", Pokemon = [Row("Pidgey", Pidgey, 1), Row("Rattata", Rattata, 0), Row("Hoothoot", Hoothoot, 1)] };
            HashSet<int> Wanted(params IEnumerable<CaughtPokemon> caught) => MilestoneRows.Wanted(phase, phase.Pokemon, caught, [Pidgey, Rattata, Hoothoot], Metadata());

            Assert.Equal([Pidgey, Hoothoot], Wanted());
            Assert.Equal([Hoothoot], Wanted(Caught("Pidgey", Pidgey, File)));
            Assert.Equal([Pidgey, Hoothoot], Wanted(Caught("Pidgey", Pidgey, File, shiny: false)));
            // The caller passes the file's catches, as PhaseTarget and the picker do.
            var otherFile = new[] { Caught("Pidgey", Pidgey, "Pokemon HeartGold") };
            Assert.Equal([Pidgey, Hoothoot], Wanted(otherFile.Where(c => c.GameFileName == File)));
        }

        [Fact]
        public void Wanted_SwitchOn_AnEvolutionOfAShortRow()
        {
            HashSet<int> Wanted(bool evolutionsCover, PhasePokemonInfo[] rows, params CaughtPokemon[] caught) => MilestoneRows.Wanted(
                new PhaseInfo { GameName = "HGSS", Name = "1", EvolutionsCover = evolutionsCover, Pokemon = [.. rows] }, rows, caught, [Weedle, Kakuna, Beedrill, Pidgey], Metadata());

            Assert.Equal([Weedle, Kakuna, Beedrill], Wanted(true, [Row("Weedle", Weedle, 3)]));
            Assert.Equal([Weedle], Wanted(false, [Row("Weedle", Weedle, 3)]));
            Assert.Equal([Weedle], Wanted(true, [Row("Weedle", Weedle, 3), Row("Kakuna", Kakuna, 2), Row("Beedrill", Beedrill, 1)],
                Caught("Kakuna", Kakuna, File), Caught("Kakuna", Kakuna, File)));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Wanted_OnlyTheFemaleRowShort(bool evolutionsCover)
        {
            var phase = new PhaseInfo { GameName = "HGSS", Name = "1", EvolutionsCover = evolutionsCover, Pokemon = [Row("Heracross", Heracross, 0),
                new() { Name = "Heracross", SpeciesId = Heracross, Amount = 1, FormCode = "heracross;f", RequireSpecificForm = true }] };

            Assert.Equal([Heracross], MilestoneRows.Wanted(phase, phase.Pokemon, [], [Heracross], Metadata(Heracross)));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void IsTarget_GenderRow_OnlyItsGender(bool evolutionsCover)
        {
            var phase = new PhaseInfo { GameName = "HGSS", Name = "1", EvolutionsCover = evolutionsCover, Pokemon = [Row("Weedle", Weedle, 0), Row("Weedle", Weedle, 1)] };
            phase.Pokemon[1].Gender = 2;
            CaughtPokemon female = Caught("Weedle", Weedle, File), male = Caught("Weedle", Weedle, File);
            (female.Pokemon.Gender, male.Pokemon.Gender) = (2, 1);
            bool IsTarget(CaughtPokemon shiny, params CaughtPokemon[] caught) => MilestoneRows.IsTarget(phase, phase.Pokemon, caught, shiny.Pokemon, Metadata());

            Assert.True(IsTarget(female));
            Assert.False(IsTarget(male));
            Assert.False(IsTarget(female, female));
            Assert.False(IsTarget(male, female));
            Assert.False(MilestoneRows.IsPhaseComplete(phase, phase.Pokemon, [male], Metadata()));
            Assert.True(MilestoneRows.IsPhaseComplete(phase, phase.Pokemon, [female], Metadata()));
        }

        [Fact]
        public void IsPhaseComplete_OtherVersionRowDoesNotHoldItBack()
        {
            var phase = new PhaseInfo { Name = "1-4 Route 30", Location = "34-land", Pokemon = [Row("Weedle", Weedle), Row("Pidgey", Pidgey)] };
            CaughtPokemon[] caught = [Caught("Pidgey", Pidgey, File)];

            Assert.True(MilestoneRows.IsPhaseComplete(phase, MilestoneRows.Counted(phase, Hgss, RomVersion.HeartGold), caught, Metadata()));
            Assert.False(MilestoneRows.IsPhaseComplete(phase, MilestoneRows.Counted(phase, Hgss, RomVersion.SoulSilver), caught, Metadata()));
        }

        private const int Beedrill = 15;

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void IsPhaseComplete_SwitchOn_LineDoneByCoverage(bool evolutionsCover)
        {
            var phase = new PhaseInfo { GameName = "HGSS", Name = "1", EvolutionsCover = evolutionsCover,
                Pokemon = [Row("Weedle", Weedle, 3), Row("Kakuna", Kakuna, 2), Row("Beedrill", Beedrill, 1)] };
            var three = Enumerable.Range(0, 3).Select(_ => Caught("Weedle", Weedle, File)).ToList();

            Assert.False(MilestoneRows.IsPhaseComplete(phase, phase.Pokemon, three.Take(2), Metadata()));
            Assert.Equal(evolutionsCover, MilestoneRows.IsPhaseComplete(phase, phase.Pokemon, three, Metadata()));
        }

        [Fact]
        public void IsPhaseComplete_EvolvedCatch_FollowsTheSwitch()
        {
            var evolved = new CaughtPokemon
            {
                Pokemon = Caught("Kakuna", Kakuna, File).Pokemon,
                Original = Caught("Weedle", Weedle, File).Pokemon,
                Phase = "1",
                GameFileName = File
            };
            bool Complete(bool evolutionsCover, PhasePokemonInfo row) => MilestoneRows.IsPhaseComplete(
                new PhaseInfo { GameName = "HGSS", Name = "1", EvolutionsCover = evolutionsCover, Pokemon = [row] }, [row], [evolved], Metadata());
            var weedleByItself = Row("Weedle", Weedle);
            weedleByItself.CoveredBy = [];

            Assert.True(Complete(false, Row("Weedle", Weedle)));
            Assert.False(Complete(false, Row("Kakuna", Kakuna)));
            Assert.True(Complete(true, Row("Kakuna", Kakuna)));
            Assert.False(Complete(true, weedleByItself));
        }

        [Fact]
        public void FindMilestone_ByLocationId()
        {
            Assert.Equal("34-land", MilestoneRows.FindMilestone(Hgss, RomVersion.SoulSilver, "34-land")!.Id);
            Assert.Null(MilestoneRows.FindMilestone(Hgss, null, "34-land"));
            Assert.Null(MilestoneRows.FindMilestone(null, RomVersion.SoulSilver, "34-land"));
            Assert.Null(MilestoneRows.FindMilestone(Hgss, RomVersion.SoulSilver, null));
        }

        [Theory]
        [InlineData(3, SlotCondition.Night)]
        [InlineData(4, SlotCondition.Morning)]
        [InlineData(9, SlotCondition.Morning)]
        [InlineData(10, SlotCondition.Day)]
        [InlineData(19, SlotCondition.Day)]
        [InlineData(20, SlotCondition.Night)]
        [InlineData(23, SlotCondition.Night)]
        [InlineData(0, SlotCondition.Night)]
        public void TimeOfDay_Boundaries(int hour, SlotCondition expected)
        {
            Assert.Equal(expected, MilestoneRows.TimeOfDay(hour));
        }

        private const int Whismur = 293;

        // A plain entry saved with a sound species' row keeps the row, which has no share on the card.
        [Theory]
        [InlineData(RomVersion.HeartGold)]
        [InlineData(RomVersion.SoulSilver)]
        public void Counted_PlainEntry_KeepsSavedSoundSpeciesRows(RomVersion version)
        {
            var phase = new PhaseInfo { Name = "1-5 Route 32", Location = "36-land", Pokemon = [Row("Whismur", Whismur), Row("Rattata", Rattata)] };
            var route32 = Hgss[version].Single(m => m.Id == "36-land");

            var counted = MilestoneRows.Counted(phase, Hgss, version);

            Assert.Equal(phase.Pokemon, counted);
            Assert.False(MilestoneRows.IsPhaseComplete(phase, counted, [Caught("Rattata", Rattata, File)], Metadata()));
            Assert.DoesNotContain(Whismur, MilestoneRows.Shares(route32, HgssRates.Compute, Seen(12))!.Value.Species.Keys);
            Assert.Empty(PhaseInfoService.Times([route32], Whismur));
            Assert.False(PhaseInfoService.HiddenNow(null, version, [], SlotCondition.Day));
        }

        [Fact]
        public void RowName_UnownLetterRowsNameTheLetter()
        {
            var metadata = Metadata();
            var letters = Enumerable.Range(0, 28).Select(i => metadata.RowName(Unown, metadata.GetFormCode(Unown, 0, i))).ToList();

            Assert.Equal(Enumerable.Range('A', 26).Select(c => $"Unown ({(char)c})").Concat(["Unown (!)", "Unown (?)"]), letters);
        }

        [Fact]
        public void RowName_AnyFormUnownIsThePlainName()
        {
            Assert.Equal("Unown", Metadata().RowName(Unown, null));
        }

        [Theory]
        [InlineData("unown")]
        [InlineData("unown-")]
        [InlineData("u")]
        [InlineData("pidgey")]
        public void RowName_UnownCodeWithoutALetterIsThePlainName(string formCode)
        {
            Assert.Equal("Unown", Metadata().RowName(Unown, formCode));
        }

        [Fact]
        public void RowName_OtherSpeciesArePlain()
        {
            var metadata = Metadata();

            Assert.Equal(["Pidgey", "Ledyba", "Ledyba", "Giratina"],
                new[] { metadata.RowName(Pidgey, null), metadata.RowName(Ledyba, "ledyba;f"), metadata.RowName(Ledyba, "ledyba"), metadata.RowName(487, "giratina-origin") });
        }

        [Fact]
        public void RowNames_LetterRowsNameTheLetterAndAnyFormRowsThePlainName()
        {
            var metadata = Metadata();
            // Ruins of Alph rows as the editor saves them from game data: the plain name, a letter row's own form code.
            var letters = Enumerable.Range(0, 28).Select(i => new PhasePokemonInfo
                { Name = "Unown", SpeciesId = Unown, FormCode = metadata.GetFormCode(Unown, 0, i), RequireSpecificForm = true });
            var phase = new PhaseInfo { Name = "1-10 Ruins of Alph", Pokemon = [.. letters, Row("Unown", Unown), Row("Pidgey", Pidgey)] };

            Assert.Equal(Enumerable.Range('A', 26).Select(c => $"Unown ({(char)c})").Concat(["Unown (!)", "Unown (?)", "Unown", "Pidgey"]),
                PhaseMetadataController.RowNames(phase, metadata));
            Assert.All(phase.Pokemon, p => Assert.Equal(p.SpeciesId == Unown ? "Unown" : "Pidgey", p.Name));
        }

        private const int Ekans = 23, Zubat = 41, Bellsprout = 69, Mareep = 179, Hoppip = 187, Wooper = 194;

        private static Milestone Route32SoulSilver => Hgss[RomVersion.SoulSilver].Single(m => m.Id == "36-land");

        // A live hunt's inputs at the hour, Repel level and lead; weekday and Repel steps do not change a share.
        private static (RateInputs, bool) Seen(int hour, int? repelLevel = null, Ability lead = Ability.None, bool live = true)
            => (new RateInputs(1, hour, repelLevel is null ? 0 : 100, repelLevel, (byte)lead, 20, false), live);

        [Fact]
        public void Shares_SoulSilverRoute32NightRepel6()
        {
            var shares = MilestoneRows.Shares(Route32SoulSilver, HgssRates.Compute, Seen(21, repelLevel: 6))!.Value;

            Assert.Equal(0.65, shares.Survive, 6);
            Assert.Equal(35.0 / 65, shares.Species[Wooper].Share, 6);
            Assert.Equal(20.0 / 65, shares.Species[Bellsprout].Share, 6);
            Assert.Equal(10.0 / 65, shares.Species[Mareep].Share, 6);
            Assert.Null(shares.Species[Wooper].Reason);
            Assert.Equal((0.0, "blocked by Repel"), shares.Species[Ekans]);
            Assert.Equal((0.0, "blocked by Repel"), shares.Species[Zubat]);
            Assert.Equal((0.0, "morning and day only"), shares.Species[Hoppip]);
        }

        [Fact]
        public void Shares_HeartGoldRoute30Morning_NightSpeciesSayNightOnly()
        {
            var shares = MilestoneRows.Shares(Route30(RomVersion.HeartGold), HgssRates.Compute, Seen(6))!.Value;

            Assert.Equal(0.5, shares.Species[Caterpie].Share, 6);
            Assert.Equal(0.4, shares.Species[Pidgey].Share, 6);
            Assert.Equal(0.1, shares.Species[Metapod].Share, 6);
            Assert.All(new[] { Rattata, Spinarak, Hoothoot }, s => Assert.Equal((0.0, "night only"), shares.Species[s]));
            Assert.Equal(1, shares.Survive, 6);
        }

        [Fact]
        public void Shares_NotLive_LastSeenHourNoRepelNoLead()
        {
            var shares = MilestoneRows.Shares(Route32SoulSilver, HgssRates.Compute, Seen(21, repelLevel: 6, lead: Ability.KeenEye, live: false))!.Value;

            var (expected, survive) = HgssRates.Compute(Route32SoulSilver, SlotCondition.Night, null, 0, 1, false);
            Assert.Equal(survive, shares.Survive, 6);
            Assert.All(expected, e => Assert.Equal(e.Value, shares.Species[e.Key].Share, 6));
            Assert.Null(shares.Species[Ekans].Reason);
        }

        [Fact]
        public void Shares_NeverSeen_TimedSlots_Null()
        {
            Assert.Null(MilestoneRows.Shares(Route32SoulSilver, HgssRates.Compute, null));
        }

        // A static location's one row is always the whole table, so its card shows no share.
        [Fact]
        public void Shares_StaticLocation_Null()
        {
            var slugma = Hgss[RomVersion.SoulSilver].Single(m => m.Id == "158-static-218");

            Assert.Null(MilestoneRows.Shares(slugma, HgssRates.Compute, null));
            Assert.Null(MilestoneRows.Shares(slugma, HgssRates.Compute, Seen(21)));
        }

        private const int Wurmple = 265, Zigzagoon = 263, Poochyena = 261;

        // Sapphire's Route 101 land, as RsRatesTests has it.
        private static readonly Milestone Route101 = new([16], Modality.Land, true,
        [
            new(0, Wurmple, 2, 2, 20, SlotCondition.None), new(1, Zigzagoon, 2, 2, 20, SlotCondition.None),
            new(2, Wurmple, 2, 2, 10, SlotCondition.None), new(3, Wurmple, 3, 3, 10, SlotCondition.None),
            new(4, Zigzagoon, 3, 3, 10, SlotCondition.None), new(5, Zigzagoon, 3, 3, 10, SlotCondition.None),
            new(6, Wurmple, 3, 3, 5, SlotCondition.None), new(7, Zigzagoon, 3, 3, 5, SlotCondition.None),
            new(8, Poochyena, 2, 2, 4, SlotCondition.None), new(9, Poochyena, 2, 2, 4, SlotCondition.None),
            new(10, Poochyena, 3, 3, 1, SlotCondition.None), new(11, Poochyena, 3, 3, 1, SlotCondition.None)
        ], []);

        // RS as the decision reads it: no clock, the Repel counter, and the lead's level as the Repel level.
        private static (RateInputs, bool) RsSeen(int repelLevel, bool live) => (new RateInputs(null, null, 100, repelLevel, 0, repelLevel, false), live);

        [Fact]
        public void Shares_NeverSeen_UntimedSlots_PlainShares()
        {
            var shares = MilestoneRows.Shares(Route101, RsRates.Compute, null)!.Value;

            Assert.Equal(1, shares.Survive, 6);
            Assert.Equal(0.45, shares.Species[Wurmple].Share, 6);
            Assert.Equal(0.45, shares.Species[Zigzagoon].Share, 6);
            Assert.Equal(0.10, shares.Species[Poochyena].Share, 6);
        }

        // A Repel at level 3 cancels the level 2 slots: 42 of 100 rolls survive.
        [Fact]
        public void Shares_RsLive_NoClock_RepelCounts()
        {
            var shares = MilestoneRows.Shares(Route101, RsRates.Compute, RsSeen(3, live: true))!.Value;

            Assert.Equal(0.42, shares.Survive, 6);
            Assert.Equal(15.0 / 42, shares.Species[Wurmple].Share, 6);
            Assert.Equal(25.0 / 42, shares.Species[Zigzagoon].Share, 6);
            Assert.Equal(2.0 / 42, shares.Species[Poochyena].Share, 6);
            Assert.All(shares.Species.Values, s => Assert.Null(s.Reason));
        }

        [Fact]
        public void Shares_RsNotLive_NoClock_PlainShares()
        {
            var shares = MilestoneRows.Shares(Route101, RsRates.Compute, RsSeen(3, live: false))!.Value;

            Assert.Equal(1, shares.Survive, 6);
            Assert.Equal(0.45, shares.Species[Wurmple].Share, 6);
            Assert.Equal(0.45, shares.Species[Zigzagoon].Share, 6);
            Assert.Equal(0.10, shares.Species[Poochyena].Share, 6);
        }

        [Fact]
        public void Shares_NoRateRule_Null()
        {
            Assert.Null(MilestoneRows.Shares(Route32SoulSilver, null, Seen(21)));
        }

        [Fact]
        public void Shares_Headbutt_Null()
        {
            Assert.Null(MilestoneRows.Shares(Hgss[RomVersion.SoulSilver].Single(m => m.Id == "74-headbutt"), HgssRates.Compute, Seen(12)));
        }

        private const int Spearow = 21, Exeggcute = 102, Aipom = 190, Pineco = 204, Heracross = 214;

        private static Milestone AzaleaTown => Hgss[RomVersion.HeartGold].Single(m => m.Id == "74-headbutt");
        private static Milestone VioletCity => Hgss[RomVersion.HeartGold].Single(m => m.Id == "73-headbutt");

        private static (RateInputs, bool) TreeSeen(SlotCondition? kind, string? location, bool live = false, Ability lead = Ability.None, int level = 20)
            => (new RateInputs(1, 12, 0, null, (byte)lead, level, false, kind, location), live);

        [Fact]
        public void Shares_AzaleaTownCommonTree()
        {
            var shares = MilestoneRows.Shares(AzaleaTown, HgssRates.Compute, TreeSeen(SlotCondition.CommonTree, "74-headbutt"))!.Value;

            Assert.Equal(0.5, shares.Species[Spearow].Share, 6);
            Assert.Equal(0.3, shares.Species[Heracross].Share, 6);
            Assert.Equal(0.2, shares.Species[Aipom].Share, 6);
            Assert.Equal(1, shares.Survive, 6);
        }

        // A zero share is what leaves the row off the card.
        [Fact]
        public void Shares_AzaleaTownRareTree_HeracrossZero()
        {
            var shares = MilestoneRows.Shares(AzaleaTown, HgssRates.Compute, TreeSeen(SlotCondition.RareTree, "74-headbutt"))!.Value;

            Assert.Equal(0.8, shares.Species[Spearow].Share, 6);
            Assert.Equal(0.2, shares.Species[Aipom].Share, 6);
            Assert.Equal((0, null), shares.Species[Heracross]);
        }

        // Azalea Town's species share one level range, so only Violet City shows a Keen Eye lead's effect on shares.
        [Fact]
        public void Shares_VioletCityCommonTree_KeenEyeLeadLive()
        {
            var live = MilestoneRows.Shares(VioletCity, HgssRates.Compute, TreeSeen(SlotCondition.CommonTree, "73-headbutt", live: true, Ability.KeenEye, 10))!.Value;
            var notLive = MilestoneRows.Shares(VioletCity, HgssRates.Compute, TreeSeen(SlotCondition.CommonTree, "73-headbutt", live: false, Ability.KeenEye, 10))!.Value;

            Assert.Equal(25.0 / 75, live.Species[Hoothoot].Share, 6);
            Assert.Equal(30.0 / 75, live.Species[Pineco].Share, 6);
            Assert.Equal(20.0 / 75, live.Species[Exeggcute].Share, 6);
            Assert.Equal(0.75, live.Survive, 6);
            Assert.Equal(0.5, notLive.Species[Hoothoot].Share, 6);
            Assert.Equal(0.3, notLive.Species[Pineco].Share, 6);
            Assert.Equal(0.2, notLive.Species[Exeggcute].Share, 6);
        }

        [Fact]
        public void Shares_Headbutt_NoKind_Null()
        {
            Assert.Null(MilestoneRows.Shares(AzaleaTown, HgssRates.Compute, null));
            Assert.Null(MilestoneRows.Shares(AzaleaTown, HgssRates.Compute, TreeSeen(null, null, live: true)));
        }

        // The kind is of the location hunted, so another headbutt milestone on the file has none known.
        [Fact]
        public void Shares_KindSeenAtAzaleaTown_VioletCityNull()
        {
            Assert.Null(MilestoneRows.Shares(VioletCity, HgssRates.Compute, TreeSeen(SlotCondition.CommonTree, "74-headbutt", live: true)));
        }

        private const int Staryu = 120, Corsola = 222;

        private static Milestone SuperRod38HeartGold => Hgss[RomVersion.HeartGold].Single(m => m.Id == "38-superrod");

        [Fact]
        public void Shares_SuperRodNight_ReplacedSpeciesSaysMorningAndDayOnly()
        {
            var shares = MilestoneRows.Shares(SuperRod38HeartGold, HgssRates.Compute, Seen(21))!.Value;

            Assert.Equal((0.0, "morning and day only"), shares.Species[Corsola]);
            Assert.Equal((0.3, (string?)null), (Math.Round(shares.Species[Staryu].Share, 6), shares.Species[Staryu].Reason));
        }

        [Fact]
        public void Shares_RodWithRepel_NeverBlockedByRepel()
        {
            var shares = MilestoneRows.Shares(SuperRod38HeartGold, HgssRates.Compute, Seen(21, repelLevel: 50))!.Value;

            Assert.Equal((0.0, "morning and day only"), shares.Species[Corsola]);
            Assert.Equal(1, shares.Survive, 6);
        }

        [Fact]
        public void Shares_FormRowsShareTheSpecies()
        {
            var shares = MilestoneRows.Shares(Hgss[RomVersion.SoulSilver].Single(m => m.Id == "315-land"), HgssRates.Compute, Seen(12))!.Value;

            Assert.Equal([Unown], shares.Species.Keys);
            Assert.Equal((1.0, (string?)null), shares.Species[Unown]);
        }

        private const int Venusaur = 3, NidoranM = 32, Chansey = 113, Combee = 415;

        // A species' any-form, Male and Female rows as GoalPresets.Rows seeds them for a species with two looks.
        private static PhasePokemonInfo[] GenderRows(PokemonMetadataService metadata, int species)
        {
            string name = metadata.GetPokemonMetadata(species).PokemonName;
            return [Row(name, species),
                new() { Name = name, SpeciesId = species, FormCode = metadata.GetFormCode((ushort)species, 1, 0), RequireSpecificForm = true },
                new() { Name = name, SpeciesId = species, FormCode = metadata.GetFormCode((ushort)species, 2, 0), RequireSpecificForm = true }];
        }

        // The owner's card, 2026-11-30: HeartGold's Route 32 at night; each of a species' three rows reads its share.
        [Theory]
        [InlineData(Rattata, 0.30)]
        [InlineData(Zubat, 0.05)]
        [InlineData(Wooper, 0.35)]
        public void GenderFraction_HeartGoldRoute32Night_MaleAndFemaleSplitTheSpeciesShare(int species, double expected)
        {
            var metadata = Metadata(Zubat, Wooper);
            var route32 = Hgss[RomVersion.HeartGold].Single(m => m.Id == "36-land");
            double share = MilestoneRows.Shares(route32, HgssRates.Compute, Seen(21))!.Value.Species[species].Share;

            var shown = GenderRows(metadata, species).Select(r => share * MilestoneRows.GenderFraction(r, metadata)).ToList();

            Assert.Equal(expected, shown[0], 6);
            Assert.Equal(expected * 129 / 256, shown[1], 6);
            Assert.Equal(expected * 127 / 256, shown[2], 6);
        }

        [Theory]
        [InlineData(Venusaur)]
        [InlineData(Combee)]
        public void GenderFraction_EighthFemaleSpecies(int species)
        {
            var metadata = Metadata(species);

            Assert.Equal([1, 225.0 / 256, 31.0 / 256], GenderRows(metadata, species).Select(r => MilestoneRows.GenderFraction(r, metadata)));
        }

        // Threshold 0: no PID's low byte is below it. Seeded with two looks so it has a Female row to read.
        [Fact]
        public void GenderFraction_AlwaysMaleSpecies_FemaleRowZero()
        {
            var metadata = Metadata(NidoranM);

            Assert.Equal([1.0, 1, 0], GenderRows(metadata, NidoranM).Select(r => MilestoneRows.GenderFraction(r, metadata)));
        }

        [Fact]
        public void GenderFraction_AlwaysFemaleSpecies_MaleRowZero()
        {
            var metadata = Metadata(Chansey);

            Assert.Equal([1.0, 0, 1], GenderRows(metadata, Chansey).Select(r => MilestoneRows.GenderFraction(r, metadata)));
        }

        [Fact]
        public void GenderFraction_OneLookGenderRows()
        {
            PhasePokemonInfo any = Row("Pidgey", Pidgey), male = Row("Pidgey", Pidgey), female = Row("Pidgey", Pidgey);
            (male.Gender, female.Gender) = (1, 2);

            Assert.Equal([1, 129.0 / 256, 127.0 / 256], new[] { any, male, female }.Select(r => MilestoneRows.GenderFraction(r, Metadata())));
        }

        [Fact]
        public void GenderFraction_OneLookAndLetterRows_WholeShare()
        {
            var metadata = Metadata();
            PhasePokemonInfo[] rows = [Row("Pidgey", Pidgey), new() { Name = "Pidgey", SpeciesId = Pidgey, FormCode = "pidgey", RequireSpecificForm = true },
                new() { Name = "Unown", SpeciesId = Unown, FormCode = metadata.GetFormCode(Unown, 0, 0), RequireSpecificForm = true }];

            Assert.All(rows, r => Assert.Equal(1, MilestoneRows.GenderFraction(r, metadata)));
        }
    }
}
