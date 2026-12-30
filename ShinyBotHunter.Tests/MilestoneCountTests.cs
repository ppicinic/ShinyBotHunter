using PKHeX.Core;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class MilestoneCountTests
    {
        private const byte Any = 0, Male = 1, Female = 2;
        private const int Poliwhirl = 61, Poliwrath = 62, Politoed = 186, Eevee = 133, Espeon = 196, Unown = 201;
        private const int Weedle = 13, Kakuna = 14, Beedrill = 15, Zubat = 41, Golbat = 42, Crobat = 169, Geodude = 74, Bidoof = 399;
        private const int Wurmple = 265, Silcoon = 266, Beautifly = 267, Cascoon = 268, Dustox = 269;
        private const int Ralts = 280, Kirlia = 281, Gardevoir = 282, Gallade = 475, Nincada = 290, Ninjask = 291, Shedinja = 292;
        private const int Snorunt = 361, Glalie = 362, Froslass = 478, Burmy = 412, Wormadam = 413, Mothim = 414, Combee = 415, Vespiquen = 416;

        // Production's PokemonMetadata HasFemaleForm, species 1 to 493 (read-only export, 2026-11-25).
        private static readonly HashSet<int> HasFemaleForm =
        [
            3, 12, 19, 20, 25, 26, 29, 30, 31, 41, 42, 44, 45, 64, 65, 84, 85, 97, 111, 112, 113, 115, 118, 119, 123, 124, 129, 130,
            133, 154, 165, 166, 178, 185, 186, 190, 194, 195, 198, 202, 203, 207, 208, 212, 214, 215, 217, 221, 224, 229, 232, 238,
            241, 242, 255, 256, 257, 267, 269, 272, 274, 275, 307, 308, 314, 315, 316, 317, 322, 323, 332, 350, 369, 380, 396, 397,
            398, 399, 400, 401, 402, 403, 404, 405, 407, 413, 415, 416, 417, 418, 419, 424, 440, 443, 444, 445, 449, 450, 453, 454,
            456, 457, 459, 460, 461, 464, 465, 473, 478, 488
        ];

        private static readonly PokemonMetadataService Metadata = CreateMetadata();

        private static PokemonMetadataService CreateMetadata()
        {
            var metadata = new PokemonMetadataService(null!);
            for (ushort id = 1; id <= 493; id++)
            {
                string name = SpeciesName.GetSpeciesName(id, (int)LanguageID.English);
                metadata.Seed(new PokemonMetadata { Id = id, PokemonName = name, PokeApiName = name.ToLowerInvariant(), HasFemaleForm = HasFemaleForm.Contains(id) });
            }
            return metadata;
        }

        private static PhasePokemonInfo Row(int species, int amount, byte gender = Any, List<CoverCap>? coveredBy = null, GameFlavor game = GameFlavor.HGSS)
        {
            bool form = gender != Any && GoalPresets.TwoLooks(game, species, Metadata);
            return new()
            {
                SpeciesId = species,
                Name = Metadata.GetPokemonMetadata(species).PokemonName,
                Amount = amount,
                FormCode = Metadata.GetFormCode((ushort)species, form ? gender : Any, 0),
                RequireSpecificForm = form,
                Gender = form ? Any : gender,
                CoveredBy = coveredBy
            };
        }

        private static PhaseInfo Milestone(params PhasePokemonInfo[] rows) => new() { GameName = "HGSS", Name = "1", EvolutionsCover = true, Pokemon = [.. rows] };

        // TID 0, SID 0 and PID 0 give shiny value 0; PID 0x00080000 gives 8, not shiny.
        private static List<PokemonData> Catch(int species, byte gender = Any, int count = 1, bool shiny = true)
            => Enumerable.Range(0, count).Select(_ => new PokemonData
            {
                Species = (ushort)species,
                Name = Metadata.GetPokemonMetadata(species).PokemonName,
                Gender = gender,
                FormCode = Metadata.GetFormCode((ushort)species, gender, 0),
                PID = shiny ? 0u : 0x00080000u
            }).ToList();

        private static List<RowCount> Count(PhaseInfo phase, IEnumerable<PokemonData> caught) => MilestoneCount.Of(phase, phase.Pokemon, caught, Metadata);

        private static string Shown(PhaseInfo phase, params IEnumerable<PokemonData>[] caught)
            => string.Join(" ", Count(phase, caught.SelectMany(c => c)).Zip(phase.Pokemon, (c, r) => $"{c.Count}/{r.Amount}"));

        private static int Species(byte gender, char letter) => (gender == Any ? 13 : 403) + "WKB".IndexOf(letter);

        private static PhaseInfo Line(byte gender, int w = 3, int k = 2, int b = 1)
            => Milestone(Row(Species(gender, 'W'), w, gender), Row(Species(gender, 'K'), k, gender), Row(Species(gender, 'B'), b, gender));

        private static List<PokemonData> LineCatch(byte gender, string letters)
        {
            var caught = letters.SelectMany(l => Catch(Species(gender, l), gender)).ToList();
            byte other = gender == Male ? Female : Male;
            return gender == Any ? caught : [.. caught, .. "WWWKKB".SelectMany(l => Catch(Species(gender, l), other))];
        }

        private static void AssertLine(PhaseInfo line, byte gender, string caught, string expected)
            => Assert.Equal(expected, Shown(line, LineCatch(gender, caught)));

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void Line_DocTable(byte gender)
        {
            AssertLine(Line(gender), gender, "K", "1/3 1/2 0/1");
            AssertLine(Line(gender), gender, "KK", "2/3 2/2 1/1");
            AssertLine(Line(gender), gender, "KB", "2/3 2/2 1/1");
            AssertLine(Line(gender), gender, "KKB", "2/3 2/2 1/1");
            AssertLine(Line(gender), gender, "WWW", "3/3 2/2 1/1");
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void EarlierCatch_CountsLaterOnlyWhenSpare(byte gender)
        {
            AssertLine(Line(gender), gender, "W", "1/3 0/2 0/1");
            AssertLine(Line(gender), gender, "WW", "2/3 1/2 0/1");
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void Split_CaughtLaterEarlier(byte gender)
        {
            Assert.Equal(new RowCount(0, 2, 0), Count(Line(gender), LineCatch(gender, "KB"))[0]);
            Assert.Equal(new RowCount(0, 0, 1), Count(Line(gender), LineCatch(gender, "WW"))[1]);
        }

        [Theory]
        [InlineData(Male, Female)]
        [InlineData(Female, Male)]
        public void GenderRow_OneLook_DocTable(byte gender, byte other)
        {
            var line = Milestone(Row(Weedle, 3, gender), Row(Kakuna, 2, gender), Row(Beedrill, 1, gender));
            List<PokemonData> others = [.. Catch(Weedle, other, 3), .. Catch(Kakuna, other, 2), .. Catch(Beedrill, other)];

            Assert.Equal("1/3 1/2 0/1", Shown(line, others, Catch(Kakuna, gender)));
            Assert.Equal("2/3 2/2 1/1", Shown(line, others, Catch(Kakuna, gender, 2)));
            Assert.Equal("2/3 2/2 1/1", Shown(line, others, Catch(Kakuna, gender), Catch(Beedrill, gender)));
            Assert.Equal("2/3 2/2 1/1", Shown(line, others, Catch(Kakuna, gender, 2), Catch(Beedrill, gender)));
            Assert.Equal("3/3 2/2 1/1", Shown(line, others, Catch(Weedle, gender, 3)));
            Assert.Equal("1/3 0/2 0/1", Shown(line, others, Catch(Weedle, gender)));
            Assert.Equal("2/3 1/2 0/1", Shown(line, others, Catch(Weedle, gender, 2)));
        }

        [Fact]
        public void GenderRow_SwitchOff_CountsItsGender()
        {
            var phase = Milestone(Row(Weedle, 3), Row(Weedle, 2, Female), Row(Weedle, 0, Male));
            phase.EvolutionsCover = false;

            Assert.Equal("3/3 2/2 1/0", Shown(phase, Catch(Weedle, Female, 2), Catch(Weedle, Male), Catch(Weedle, Female, shiny: false)));
        }

        [Theory]
        [InlineData(GameFlavor.DP, Geodude, true)]
        [InlineData(GameFlavor.DP, Geodude, false)]
        [InlineData(GameFlavor.DP, Bidoof, true)]
        [InlineData(GameFlavor.DP, Bidoof, false)]
        [InlineData(GameFlavor.Pt, Geodude, true)]
        [InlineData(GameFlavor.Pt, Geodude, false)]
        [InlineData(GameFlavor.Pt, Bidoof, true)]
        [InlineData(GameFlavor.Pt, Bidoof, false)]
        public void DpptGenderRows_CountTheirGenderAndItsEncounters(GameFlavor game, int species, bool evolutionsCover)
        {
            PhasePokemonInfo[] rows = [Row(species, 1, game: game), Row(species, 1, Female, game: game), Row(species, 1, Male, game: game)];
            var phase = Milestone(rows);
            (phase.GameName, phase.EvolutionsCover) = (game.ToString(), evolutionsCover);
            CountRow Encounters(byte gender, int count) => new("1", "File-1", Metadata.GetFormCode((ushort)species, gender, 0), species, gender, count, 0);

            var cache = PokemonPersistenceService.BuildGameCache([Encounters(Male, 10), Encounters(Female, 20)], [], []);

            Assert.Equal("1/1 1/1 0/1", Shown(phase, Catch(species, Female)));
            Assert.Equal([30, 20, 10], rows.Select(r => cache.PhaseEncounterCache["1"].PokemonEncounterCache[NotificationService.RowKey(r)].Encounters));
        }

        [Theory]
        [InlineData(Combee, 1, 1, "2/2 1/1", "2/2 1/2")]
        [InlineData(Combee, 2, 0, "1/2 1/1", "1/2 0/2")]
        [InlineData(Combee, 0, 2, "2/2 0/1", "2/2 2/2")]
        [InlineData(Ralts, 0, 4, "3/4", "3/4")]
        [InlineData(Ralts, 1, 3, "4/4", "4/4")]
        [InlineData(Kirlia, 0, 3, "2/3", "2/3")]
        [InlineData(Kirlia, 1, 3, "3/3", "3/3")]
        [InlineData(Snorunt, 3, 0, "2/3", "2/3")]
        [InlineData(Snorunt, 3, 1, "3/3", "3/3")]
        [InlineData(Burmy, 3, 0, "2/3", "2/3")]
        [InlineData(Burmy, 3, 1, "3/3", "3/3")]
        [InlineData(Burmy, 0, 3, "2/3", "2/3")]
        [InlineData(Burmy, 1, 3, "3/3", "3/3")]
        public void DpptLivingDex_RequiresWhatOnlyOneGenderBecomes(int species, int males, int females, string maleSprites, string femaleSprites)
        {
            List<PokemonData> caught = [.. Catch(species, Male, males), .. Catch(species, Female, females)];

            Assert.Equal(maleSprites, DpptSeededShown(GameFlavor.DP, GoalPreset.LivingDex, species, caught));
            Assert.Equal(femaleSprites, DpptSeededShown(GameFlavor.DP, GoalPreset.LivingDexFemale, species, caught));
            Assert.Equal(maleSprites, DpptSeededShown(GameFlavor.Pt, GoalPreset.LivingDex, species, caught));
            Assert.Equal(femaleSprites, DpptSeededShown(GameFlavor.Pt, GoalPreset.LivingDexFemale, species, caught));
        }

        private static string DpptSeededShown(GameFlavor game, GoalPreset preset, int species, List<PokemonData> caught)
        {
            Milestone[] land = [new([1], Modality.Land, true, [new Slot(0, species, 5, 5, 100, SlotCondition.None)], [])];
            RomVersion[] versions = game == GameFlavor.Pt ? [RomVersion.Platinum] : [RomVersion.Diamond, RomVersion.Pearl];
            var places = versions.ToDictionary(v => v, _ => (IReadOnlyList<Milestone>)land);
            var phase = Milestone([.. PhaseInfoService.Seed(places, "1-land", versions, preset, Metadata)
                .Select(r => new PhasePokemonInfo
                {
                    SpeciesId = r.Entry.Species,
                    Name = Metadata.GetPokemonMetadata(r.Entry.Species).PokemonName,
                    Amount = r.Entry.Amount,
                    FormCode = r.Entry.FormCode ?? Metadata.GetPokemonMetadata(r.Entry.Species).PokeApiName,
                    RequireSpecificForm = r.Entry.FormCode is not null
                })]);
            phase.GameName = game.ToString();
            return string.Join(" ", Count(phase, caught).Zip(phase.Pokemon).Where(r => r.Second.Amount > 0).Select(r => $"{r.First.Count}/{r.Second.Amount}"));
        }

        [Fact]
        public void RubySapphire_TwoLookSpecies_CountsByGenderRow()
        {
            var on = Milestone(Row(Zubat, 3, Female, game: GameFlavor.RS), Row(Golbat, 2, Female, game: GameFlavor.RS), Row(Crobat, 1, Female, game: GameFlavor.RS));
            on.GameName = "RS";
            var off = new PhaseInfo { GameName = "RS", Name = "1", Pokemon = on.Pokemon };

            Assert.Equal("zubat;f", Catch(Zubat, Female)[0].FormCode);
            Assert.Equal("3/3 2/2 1/1", Shown(on, Catch(Zubat, Female, 3)));
            Assert.Equal("3/3 0/2 0/1", Shown(off, Catch(Zubat, Female, 3)));
            Assert.Equal("0/3 0/2 0/1", Shown(on, Catch(Zubat, Male, 3)));
            Assert.Equal("0/3 0/2 0/1", Shown(off, Catch(Zubat, Male, 3)));
        }

        [Fact]
        public void GenderRow_GenderLocked()
        {
            var line = Milestone(Row(Kirlia, 2, Female), Row(Gardevoir, 1, Female), Row(Gallade, 1, Male));

            Assert.Equal("2/2 1/1 0/1", Shown(line, Catch(Kirlia, Female, 2)));
        }

        [Fact]
        public void SpareWurmple_FillsNothingAbove()
        {
            var line = Milestone(Row(Wurmple, 5), Row(Silcoon, 2), Row(Beautifly, 1), Row(Cascoon, 2), Row(Dustox, 1));

            Assert.Equal("1/5 0/2 0/1 0/2 0/1", Shown(line, Catch(Wurmple, Male, 5)));
            Assert.Equal("1/5 0/2 0/1 0/2 0/1", Shown(line, Catch(Wurmple, Male, 6)));
            Assert.Equal("2/5 1/2 0/1 0/2 0/1", Shown(line, Catch(Wurmple, Male, 2), Catch(Silcoon, Male)));
            Assert.Equal("2/5 1/2 0/1 0/2 0/1", Shown(line, Catch(Wurmple, Male, 5), Catch(Silcoon, Male)));
            Assert.Equal(new RowCount(1, 1, 0), Count(line, [.. Catch(Wurmple, Male, 5), .. Catch(Silcoon, Male)])[0]);
            Assert.Equal("1/1", Shown(Milestone(Row(Wurmple, 1)), Catch(Wurmple, Male)));
            Assert.Equal("1/1", Shown(Milestone(Row(Wurmple, 1)), Catch(Silcoon, Male)));
            Assert.Equal("0/1", Shown(Milestone(Row(Beautifly, 1, Female)), Catch(Wurmple, Female, 3)));
        }

        [Fact]
        public void ChosenBranch_RowFirst_ThenLowerNumber()
        {
            var poliwhirl = Milestone(Row(Poliwhirl, 3), Row(Poliwrath, 1), Row(Politoed, 1));

            Assert.Equal("2/8 1/1", Shown(Milestone(Row(Eevee, 8), Row(Espeon, 1)), Catch(Eevee, Male, 2)));
            Assert.Equal("2/3 1/1 0/1", Shown(poliwhirl, Catch(Poliwhirl, Male, 2)));
            Assert.Equal([new RowCount(2, 1, 0), new RowCount(1, 0, 0), new RowCount(0, 0, 1)],
                Count(poliwhirl, [.. Catch(Poliwhirl, Male, 2), .. Catch(Poliwrath, Male)]));
            Assert.Equal([new RowCount(2, 1, 0), new RowCount(0, 0, 1), new RowCount(1, 0, 0)],
                Count(poliwhirl, [.. Catch(Poliwhirl, Male, 2), .. Catch(Politoed, Male)]));
            Assert.Equal("1/1", Shown(Milestone(Row(Politoed, 1, Female)), Catch(Poliwhirl, Female, 2)));
            Assert.Equal("0/1", Shown(Milestone(Row(Politoed, 1, Female)), Catch(Poliwhirl, Male, 2)));
        }

        [Fact]
        public void GenderLocked_SpareOnlyWhereItsGenderCanGo()
        {
            var combee = Milestone(Row(Combee, 2), Row(Vespiquen, 1));
            var females = Milestone(Row(Combee, 2, Female), Row(Vespiquen, 1, Female));

            Assert.Equal("1/2 0/1", Shown(combee, Catch(Combee, Male, 2)));
            Assert.Equal("2/2 1/1", Shown(combee, Catch(Combee, Male), Catch(Combee, Female)));
            Assert.Equal("1/1", Shown(Milestone(Row(Combee, 1)), Catch(Combee, Male)));
            Assert.Equal("1/1", Shown(Milestone(Row(Combee, 1)), Catch(Vespiquen, Female)));
            Assert.Equal("2/3 1/1 0/1", Shown(Milestone(Row(Kirlia, 3), Row(Gardevoir, 1), Row(Gallade, 1)), Catch(Kirlia, Female, 3)));
            Assert.Equal("2/3 1/1 0/1", Shown(Milestone(Row(Snorunt, 3), Row(Glalie, 1), Row(Froslass, 1)), Catch(Snorunt, Male, 3)));
            Assert.Equal("2/2 1/1", Shown(females, Catch(Combee, Female, 2)));
            Assert.Equal("0/2 0/1", Shown(females, Catch(Combee, Male, 2)));
        }

        [Fact]
        public void Ralts_LastCatchFinishesTheLine()
        {
            var line = Milestone(Row(Ralts, 4), Row(Kirlia, 3), Row(Gardevoir, 1), Row(Gallade, 1));

            Assert.Equal("3/4 2/3 1/1 0/1", Shown(line, Catch(Ralts, Female, 2), Catch(Kirlia, Male)));
            Assert.Equal("4/4 3/3 1/1 1/1", Shown(line, Catch(Ralts, Female, 2), Catch(Kirlia, Male), Catch(Kirlia, Female)));
        }

        private static readonly (PhaseInfo Line, (int Species, byte Gender, int[] Rows)[] Kinds)[] GenderLockedLines =
        [
            (Milestone(Row(Ralts, 4), Row(Kirlia, 3), Row(Gardevoir, 1), Row(Gallade, 1)),
                [(Ralts, Male, [0, 1, 2, 3]), (Ralts, Female, [0, 1, 2]), (Kirlia, Male, [1, 2, 3]), (Kirlia, Female, [1, 2]),
                 (Gardevoir, Male, [2]), (Gardevoir, Female, [2]), (Gallade, Male, [3])]),
            (Milestone(Row(Burmy, 3), Row(Wormadam, 1), Row(Mothim, 1)),
                [(Burmy, Male, [0, 2]), (Burmy, Female, [0, 1]), (Wormadam, Female, [1]), (Mothim, Male, [2])]),
            (Milestone(Row(Combee, 2), Row(Vespiquen, 1)),
                [(Combee, Male, [0]), (Combee, Female, [0, 1]), (Vespiquen, Female, [1])]),
            (Milestone(Row(Snorunt, 3), Row(Glalie, 1), Row(Froslass, 1)),
                [(Snorunt, Male, [0, 1]), (Snorunt, Female, [0, 1, 2]), (Glalie, Male, [1]), (Glalie, Female, [1]), (Froslass, Female, [2])])
        ];

        private static IEnumerable<int[]> Sets(int kinds, int most, int from = 0)
            => most == 0 ? [[]] : [[], .. Enumerable.Range(from, kinds - from).SelectMany(k => Sets(kinds, most - 1, k).Select(s => (int[])[k, .. s]))];

        private static int MostFilled((int Species, byte Gender, int[] Rows)[] kinds, int[] set, int next = 0, int taken = 0)
            => next == set.Length ? 0 : kinds[set[next]].Rows.Where(r => (taken & (1 << r)) == 0)
                .Select(r => 1 + MostFilled(kinds, set, next + 1, taken | (1 << r))).Append(MostFilled(kinds, set, next + 1, taken)).Max();

        private static IEnumerable<int[]> Orders(int[] set)
            => set.Length < 2 ? [set] : set.SelectMany((k, i) => Orders([.. set[..i], .. set[(i + 1)..]]).Select(o => (int[])[k, .. o]));

        private static string ShownSet(PhaseInfo line, (int Species, byte Gender, int[] Rows)[] kinds, IEnumerable<int> set)
            => Shown(line, set.SelectMany(k => Catch(kinds[k].Species, kinds[k].Gender)));

        [Fact]
        public void GenderLockedLines_FillAsManyAsBruteForce()
        {
            int sets = 0;
            foreach (var (line, kinds) in GenderLockedLines)
            {
                foreach (var set in Sets(kinds.Length, 5))
                {
                    var shown = ShownSet(line, kinds, set);
                    Assert.Equal($"{MostFilled(kinds, set)}", shown[..shown.IndexOf('/')]);
                    Assert.All(set.Length <= 3 ? Orders(set) : [], order => Assert.Equal(shown, ShownSet(line, kinds, order)));
                    sets++;
                }
            }
            Assert.Equal(1226, sets);
        }

        [Fact]
        public void OneMoreCatch_LowersNoRow()
        {
            foreach (var (line, kinds) in GenderLockedLines)
            {
                foreach (var set in Sets(kinds.Length, 4))
                {
                    var before = Count(line, set.SelectMany(k => Catch(kinds[k].Species, kinds[k].Gender)));
                    for (int more = 0; more < kinds.Length; more++)
                    {
                        var after = Count(line, set.Append(more).SelectMany(k => Catch(kinds[k].Species, kinds[k].Gender)));
                        Assert.All(before.Zip(after), c => Assert.True(c.Second.Count >= c.First.Count));
                    }
                }
            }

            var burmy = Milestone(Row(Burmy, 1), Row(Wormadam, 1), Row(Mothim, 2));
            Assert.Equal("1/1 1/1 1/2", Shown(burmy, Catch(Burmy, Female), Catch(Burmy, Male)));
            Assert.Equal("1/1 1/1 2/2", Shown(burmy, Catch(Burmy, Female), Catch(Burmy, Male), Catch(Mothim, Male)));
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void RowByItself_BothDirections(byte gender)
        {
            var kakuna = Line(gender);
            kakuna.Pokemon[1].CoveredBy = [];
            var weedle = Line(gender);
            weedle.Pokemon[0].CoveredBy = [];

            AssertLine(kakuna, gender, "B", "0/3 0/2 1/1");
            AssertLine(kakuna, gender, "WWW", "3/3 2/2 0/1");
            AssertLine(kakuna, gender, "KKK", "2/3 2/2 0/1");
            AssertLine(weedle, gender, "WKB", "1/3 2/2 1/1");
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void OwnList_CapIsTheMost(byte gender)
        {
            var one = Line(gender);
            one.Pokemon[0].CoveredBy = [new CoverCap(Species(gender, 'K'), 1)];
            var beedrill = Line(gender);
            beedrill.Pokemon[0].CoveredBy = [new CoverCap(Species(gender, 'B'), 1)];

            AssertLine(one, gender, "KK", "1/3 2/2 1/1");
            AssertLine(beedrill, gender, "B", "0/3 1/2 1/1");
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void OwnList_CapAtTheAmount_LeavesNoOwnSlot(byte gender)
        {
            var line = Line(gender, w: 2);
            line.Pokemon[0].CoveredBy = [new CoverCap(Species(gender, 'K'), 2)];

            AssertLine(line, gender, "KK", "2/2 2/2 1/1");
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void LineAtOneEach_OneCatchFinishesIt(byte gender)
        {
            foreach (string caught in new[] { "B", "WWW", "W", "K" })
            {
                AssertLine(Line(gender, 1, 1, 1), gender, caught, "1/1 1/1 1/1");
            }
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void SpeciesWithNoRow_CountsAsUnseenSlots(byte gender)
        {
            var noKakuna = Line(gender);
            noKakuna.Pokemon.RemoveAt(1);
            var onlyKakuna = Milestone(Row(Species(gender, 'K'), 2, gender));

            AssertLine(noKakuna, gender, "K", "1/3 0/1");
            AssertLine(noKakuna, gender, "WW", "2/3 0/1");
            AssertLine(onlyKakuna, gender, "W", "0/2");
            AssertLine(onlyKakuna, gender, "WW", "1/2");
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void RowAtZero_PassesCatchesAlong(byte gender)
        {
            AssertLine(Line(gender, k: 0), gender, "B", "1/3 0/0 1/1");
            AssertLine(Line(gender, k: 0), gender, "KB", "2/3 1/0 1/1");
            AssertLine(Line(gender, k: 0), gender, "WWW", "3/3 0/0 1/1");
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void RowAtZero_ByItself_CutsTheLine(byte gender)
        {
            var line = Line(gender, k: 0);
            line.Pokemon[1].CoveredBy = [];

            AssertLine(line, gender, "B", "0/3 0/0 1/1");
            AssertLine(line, gender, "KB", "1/3 1/0 1/1");
            AssertLine(line, gender, "WWW", "3/3 0/0 0/1");
        }

        [Fact]
        public void RowAtZero_OwnLimits_PassOnlyWhatTheyAllow()
        {
            var own = Milestone(Row(Ralts, 3, coveredBy: [new CoverCap(Kirlia, 2)]),
                Row(Kirlia, 0, coveredBy: [new CoverCap(Gardevoir, 1), new CoverCap(Gallade, 0)]), Row(Gardevoir, 0), Row(Gallade, 0));
            own.Pokemon[1].Hidden = true;
            var line = Milestone(Row(Ralts, 3, coveredBy: [new CoverCap(Kirlia, 2)]), Row(Kirlia, 0), Row(Gardevoir, 0), Row(Gallade, 0));

            Assert.Equal("0/3 0/0 0/0 1/0", Shown(own, Catch(Gallade, Male)));
            Assert.Equal("1/3 0/0 1/0 0/0", Shown(own, Catch(Gardevoir, Female)));
            Assert.Equal("1/3 0/0 0/0 1/0", Shown(line, Catch(Gallade, Male)));
        }

        [Fact]
        public void SecondRowAtZero_IsNotRead()
        {
            var line = Line(Any);
            line.Pokemon.Insert(0, Row(Kakuna, 0, coveredBy: []));

            AssertLine(line, Any, "KB", "1/0 2/3 2/2 1/1");
            AssertLine(line, Any, "B", "0/0 1/3 1/2 1/1");
        }

        [Fact]
        public void TwoRowsAtZero_TheFirstIsRead()
        {
            var line = Milestone(Row(Weedle, 3), Row(Kakuna, 0, coveredBy: []), Row(Kakuna, 0));

            AssertLine(line, Any, "B", "0/3 0/0 0/0");
        }

        [Fact]
        public void GenderRowAtZero_IsReadForItsGenderOnly()
        {
            var line = Milestone(Row(Weedle, 3), Row(Weedle, 3, Female), Row(Kakuna, 0, Female, []));

            Assert.Equal("1/3 0/3 0/0", Shown(line, Catch(Beedrill, Female)));
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void NextRowHoldsFewerThanTheCap_RowCanStillFinish(byte gender)
        {
            var line = Line(gender, k: 1);
            line.Pokemon[1].CoveredBy = [];

            AssertLine(line, gender, "WWW", "3/3 1/1 0/1");
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void HiddenRow_CountsAsShown(byte gender)
        {
            var line = Line(gender);
            line.Pokemon[1].Hidden = true;

            AssertLine(line, gender, "K", "1/3 1/2 0/1");
            AssertLine(line, gender, "KK", "2/3 2/2 1/1");
            AssertLine(line, gender, "KB", "2/3 2/2 1/1");
            AssertLine(line, gender, "KKB", "2/3 2/2 1/1");
            AssertLine(line, gender, "WWW", "3/3 2/2 1/1");
        }

        [Theory]
        [InlineData(Male)]
        [InlineData(Female)]
        public void Nincada_NinjaskCoversOne_ShedinjaNone(byte gender)
        {
            var line = Milestone(Row(Nincada, 2), Row(Ninjask, 1), Row(Shedinja, 1));

            Assert.Equal("2/2 1/1 0/1", Shown(line, Catch(Nincada, gender, 2)));
            Assert.Equal("1/2 1/1 0/1", Shown(line, Catch(Ninjask, gender)));
            Assert.Equal("0/2 0/1 1/1", Shown(line, Catch(Shedinja)));
        }

        [Theory]
        [InlineData(Any)]
        [InlineData(Male)]
        [InlineData(Female)]
        public void SwitchOff_EachRowByItself_ShiniesOnly(byte gender)
        {
            var line = Line(gender);
            line.EvolutionsCover = false;
            line.Pokemon[0].CoveredBy = [new CoverCap(Species(gender, 'K'), 2)];

            AssertLine(line, gender, "WKB", "1/3 1/2 1/1");
            AssertLine(line, gender, "WWWWW", "5/3 0/2 0/1");
            Assert.Equal("1/3 0/2 0/1", Shown(line, Catch(Species(gender, 'W'), gender), Catch(Species(gender, 'W'), gender, shiny: false)));
        }

        [Fact]
        public void FormRowThatIsNoGender_CountsItsForm()
        {
            var row = Row(Unown, 1);
            (row.FormCode, row.RequireSpecificForm) = ("unown-a", true);
            var b = Catch(Unown);
            b[0].FormCode = "unown-b";

            Assert.Equal("0/1", Shown(Milestone(row), b));
            Assert.Equal("1/1", Shown(Milestone(row), b, Catch(Unown)));
        }

        [Fact]
        public void NonShiny_CountsNothing()
            => Assert.Equal("0/3 0/2 0/1", Shown(Line(Any), Catch(Species(Any, 'W'), count: 3, shiny: false)));

        [Theory]
        [InlineData(GameFlavor.HGSS, 493)]
        [InlineData(GameFlavor.RS, 386)]
        public void Default_CapsAddUpToTheAmountLessOne(GameFlavor game, int last)
        {
            for (int species = 1; species <= last; species++)
            {
                foreach (byte gender in new[] { Any, Male, Female })
                {
                    var (amount, caps) = GoalPresets.Default(game, species, gender, Metadata);
                    Assert.True(amount == 0 || caps.Sum(c => c.UpTo) == amount - 1, $"{species}, gender {gender}");
                }
            }
            Assert.Equal([new CoverCap(Ninjask, 1), new CoverCap(Shedinja, 0)], GoalPresets.Default(game, Nincada, Any, Metadata).Caps);
        }
    }
}
