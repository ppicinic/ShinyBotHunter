using MongoDB.Bson.Serialization;
using PKHeX.Core;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class PhaseTargetTests
    {
        private const string File = "Pokemon SoulSilver";

        private static PokemonMetadataService Metadata(params int[] twoLooks)
        {
            var metadata = new PokemonMetadataService(null!);
            for (ushort id = 1; id <= 493; id++)
            {
                string name = SpeciesName.GetSpeciesName(id, (int)LanguageID.English);
                metadata.Seed(new PokemonMetadata { Id = id, PokemonName = name, PokeApiName = name.ToLowerInvariant(), HasFemaleForm = twoLooks.Contains(id) });
            }
            return metadata;
        }

        // Production's 20 phase documents as stored (read-only export, 2026-11-25), loaded as InitAsync does.
        private static List<PhaseInfo> ProductionPhases(PokemonMetadataService metadata)
        {
            var phases = BsonSerializer.Deserialize<List<PhaseInfo>>(
                System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "production-phases.json")));
            phases.ForEach(p => PhaseInfoService.Normalize(p, metadata));
            return phases;
        }

        // TID 0, SID 0 and PID 0 give shiny value 0, so every Pokemon made here is shiny.
        private static PokemonData Shiny(string name, int species, string formCode, byte gender = 0)
            => new() { Name = name, Species = (ushort)species, FormCode = formCode, Gender = gender };

        private static CaughtPokemon Caught(PokemonData pokemon) => new() { Pokemon = pokemon, Phase = "phase", GameFileName = File };

        // Main's loop, copied verbatim from PhaseTarget.cs lines 34-51 at b933e50 as the oracle; do not edit it.
        private static bool MainIsTarget(PhaseInfo phaseInfo, IEnumerable<CaughtPokemon> caughtPokemon, PokemonData pokemon)
        {
            foreach (var targetPokemon in phaseInfo.Pokemon.Where(x => x.Name == pokemon.Name))
            {
                if (targetPokemon.RequireSpecificForm)
                {
                    if(targetPokemon.FormCode == pokemon.FormCode)
                    {
                        return caughtPokemon.Count(x => x.Pokemon.FormCode == targetPokemon.FormCode) < targetPokemon.Amount; 
                    }
                }
                else
                {
                    if (targetPokemon.Name == pokemon.Name)
                    {
                        return caughtPokemon.Count(x => x.Pokemon.Name == targetPokemon.Name) < targetPokemon.Amount;
                    }
                }
            }
            return false;
        }

        [Fact]
        public void ProductionPhases_SameTargetsAsMain()
        {
            var metadata = Metadata();
            var phases = ProductionPhases(metadata);
            int cases = 0, targets = 0;

            Assert.Equal(20, phases.Count);
            foreach (var phase in phases)
            {
                foreach (var entry in phase.Pokemon)
                {
                    string slug = metadata.GetPokemonMetadata(entry.SpeciesId).PokeApiName;
                    foreach (string formCode in new[] { entry.FormCode, slug, slug + ";f" }.Distinct())
                    {
                        foreach (int caughtCount in new[] { 0, entry.Amount - 1, entry.Amount }.Where(n => n >= 0).Distinct())
                        {
                            var caught = Enumerable.Range(0, caughtCount).Select(_ => Caught(Shiny(entry.Name, entry.SpeciesId, entry.FormCode))).ToList();
                            var pokemon = Shiny(entry.Name, entry.SpeciesId, formCode);

                            bool expected = MainIsTarget(phase, caught, pokemon);
                            Assert.Equal(expected, MilestoneRows.IsTarget(phase, phase.Pokemon, caught, pokemon, metadata));
                            cases++;
                            targets += expected ? 1 : 0;
                        }
                    }
                }
            }
            Assert.True(cases > 200 && targets > 0 && targets < cases, $"{targets} targets in {cases} cases");
        }

        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Hgss =
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"));

        private const int Caterpie = 10, Weedle = 13, Pidgey = 16, Growlithe = 58;

        private static PhasePokemonInfo Row(string name, int species, int amount)
            => new() { Name = name, SpeciesId = species, Amount = amount, FormCode = name.ToLowerInvariant() };

        private static PhaseInfo Route30Milestone(params PhasePokemonInfo[] rows) => new() { Name = "1-4 Route 30", Pokemon = [.. rows], Location = "34-land" };

        // As PhaseTarget.IsTargetAsync decides: the rows that count on a file of this version, and that file's catches.
        private static bool IsTarget(PhaseInfo phase, RomVersion version, IEnumerable<CaughtPokemon> caught, PokemonData pokemon)
            => MilestoneRows.IsTarget(phase, MilestoneRows.Counted(phase, Hgss, version), caught.Where(c => c.GameFileName == File), pokemon, Metadata());

        private static CaughtPokemon CaughtOn(string gameFileName, string name, int species)
            => new() { Pokemon = Shiny(name, species, name.ToLowerInvariant()), Phase = "1-4 Route 30", GameFileName = gameFileName };

        [Fact]
        public void Located_OwnAmounts_TargetUntilCaughtOnThisFile()
        {
            var phase = Route30Milestone(Row("Pidgey", Pidgey, 2));
            var pidgey = Shiny("Pidgey", Pidgey, "pidgey");

            Assert.True(IsTarget(phase, RomVersion.SoulSilver, [], pidgey));
            Assert.True(IsTarget(phase, RomVersion.SoulSilver, [CaughtOn(File, "Pidgey", Pidgey)], pidgey));
            Assert.False(IsTarget(phase, RomVersion.SoulSilver, [CaughtOn(File, "Pidgey", Pidgey), CaughtOn(File, "Pidgey", Pidgey)], pidgey));
            Assert.True(IsTarget(phase, RomVersion.SoulSilver, [CaughtOn("Pokemon HeartGold", "Pidgey", Pidgey), CaughtOn("Pokemon HeartGold", "Pidgey", Pidgey)], pidgey));
        }

        // Weedle is SoulSilver's on Route 30 and Caterpie HeartGold's.
        [Theory]
        [InlineData(RomVersion.HeartGold, false, true)]
        [InlineData(RomVersion.SoulSilver, true, false)]
        public void Located_OtherVersionRow_NotATarget(RomVersion version, bool weedle, bool caterpie)
        {
            var phase = Route30Milestone(Row("Weedle", Weedle, 1), Row("Caterpie", Caterpie, 1));

            Assert.Equal(weedle, IsTarget(phase, version, [], Shiny("Weedle", Weedle, "weedle")));
            Assert.Equal(caterpie, IsTarget(phase, version, [], Shiny("Caterpie", Caterpie, "caterpie")));
        }

        [Theory]
        [InlineData(RomVersion.HeartGold)]
        [InlineData(RomVersion.SoulSilver)]
        public void Located_HandAddedRow_StillATarget(RomVersion version)
        {
            Assert.DoesNotContain(Hgss[version].Single(m => m.Id == "34-land").Slots, s => s.Species == Growlithe);
            Assert.True(IsTarget(Route30Milestone(Row("Growlithe", Growlithe, 1)), version, [], Shiny("Growlithe", Growlithe, "growlithe")));
        }

        private const int Rattata = 19, Raticate = 20, Zubat = 41, Golbat = 42;
        private const byte Male = 1, Female = 2;

        private static PhasePokemonInfo FormRow(string name, int species, string formCode, int amount)
            => new() { Name = name, SpeciesId = species, Amount = amount, FormCode = formCode, RequireSpecificForm = true };

        private static PhaseInfo Milestone(bool evolutionsCover, params PhasePokemonInfo[] rows)
            => new() { GameName = "HGSS", Name = "1", EvolutionsCover = evolutionsCover, Pokemon = [.. rows] };

        private static bool IsTarget(PhaseInfo phase, PokemonData[] caught, PokemonData pokemon, PokemonMetadataService metadata)
            => MilestoneRows.IsTarget(phase, phase.Pokemon, caught.Select(Caught), pokemon, metadata);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FemaleRowShort_OtherRowsAtZero_FemaleIsATarget(bool evolutionsCover)
        {
            var metadata = Metadata(Rattata, Raticate);
            var phase = Milestone(evolutionsCover, Row("Rattata", Rattata, 0), FormRow("Rattata", Rattata, "rattata", 0), FormRow("Rattata", Rattata, "rattata;f", 2));
            PokemonData male = Shiny("Rattata", Rattata, "rattata", Male), female = Shiny("Rattata", Rattata, "rattata;f", Female);

            Assert.True(IsTarget(phase, [], female, metadata));
            Assert.True(IsTarget(phase, [Shiny("Rattata", Rattata, "rattata;f", Female)], female, metadata));
            Assert.False(IsTarget(phase, [Shiny("Rattata", Rattata, "rattata;f", Female), Shiny("Rattata", Rattata, "rattata;f", Female)], female, metadata));
            Assert.False(IsTarget(phase, [], male, metadata));
            Assert.False(IsTarget(phase, [Shiny("Rattata", Rattata, "rattata;f", Female)], male, metadata));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnyFormRowFull_MaleRowShort_MaleIsATarget(bool evolutionsCover)
        {
            var metadata = Metadata(Zubat, Golbat);
            var phase = Milestone(evolutionsCover, Row("Zubat", Zubat, 3), FormRow("Zubat", Zubat, "zubat", 2));
            PokemonData Zubats(byte gender) => Shiny("Zubat", Zubat, gender == Female ? "zubat;f" : "zubat", gender);
            PokemonData[] females = [Zubats(Female), Zubats(Female), Zubats(Female)];

            Assert.True(IsTarget(phase, females, Zubats(Male), metadata));
            Assert.True(IsTarget(phase, [.. females, Zubats(Male)], Zubats(Male), metadata));
            Assert.False(IsTarget(phase, [.. females, Zubats(Male), Zubats(Male)], Zubats(Male), metadata));
            Assert.False(IsTarget(phase, females, Zubats(Female), metadata));
        }

        private const int Kakuna = 14, Beedrill = 15, Wurmple = 265, Ralts = 280, Kirlia = 281, Gardevoir = 282, Combee = 415, Vespiquen = 416, Gallade = 475;

        private static PokemonData[] Shinies(string name, int species, int count, byte gender = Male)
            => Enumerable.Range(0, count).Select(_ => Shiny(name, species, name.ToLowerInvariant(), gender)).ToArray();

        [Fact]
        public void SwitchOn_TargetWhenItRaisesAShortRow()
        {
            var metadata = Metadata();
            var line = Milestone(true, Row("Weedle", Weedle, 3), Row("Kakuna", Kakuna, 2), Row("Beedrill", Beedrill, 1));
            PokemonData weedle = Shinies("Weedle", Weedle, 1)[0], kakuna = Shinies("Kakuna", Kakuna, 1)[0], beedrill = Shinies("Beedrill", Beedrill, 1)[0];
            bool[] Targets(PokemonData[] caught) => [.. new[] { weedle, kakuna, beedrill }.Select(p => IsTarget(line, caught, p, metadata))];

            Assert.Equal([true, true, true], Targets([]));
            Assert.Equal([true, true, true], Targets(Shinies("Weedle", Weedle, 1)));
            Assert.Equal([true, false, false], Targets(Shinies("Kakuna", Kakuna, 2)));
            Assert.Equal([false, false, false], Targets(Shinies("Weedle", Weedle, 3)));

            Assert.True(IsTarget(Milestone(true, Row("Weedle", Weedle, 3)), [], kakuna, metadata));
            Assert.False(IsTarget(Milestone(false, Row("Weedle", Weedle, 3)), [], kakuna, metadata));
            Assert.True(IsTarget(Milestone(true, Row("Weedle", Weedle, 3), Row("Kakuna", Kakuna, 0)), [], kakuna, metadata));
            Assert.False(IsTarget(Milestone(false, Row("Weedle", Weedle, 3), Row("Kakuna", Kakuna, 0)), [], kakuna, metadata));

            var wurmple = Shinies("Wurmple", Wurmple, 1);
            Assert.False(IsTarget(Milestone(true, Row("Wurmple", Wurmple, 5)), wurmple, Shinies("Wurmple", Wurmple, 1)[0], metadata));

            var combee = Milestone(true, Row("Combee", Combee, 2), Row("Vespiquen", Vespiquen, 1));
            Assert.False(IsTarget(combee, Shinies("Combee", Combee, 1), Shinies("Combee", Combee, 1)[0], metadata));
            Assert.True(IsTarget(combee, Shinies("Combee", Combee, 1), Shinies("Combee", Combee, 1, Female)[0], metadata));
        }

        [Fact]
        public void SwitchOn_PlacementIsRedoneWithTheNewShiny()
        {
            var line = Milestone(true, Row("Ralts", Ralts, 4), Row("Kirlia", Kirlia, 3), Row("Gardevoir", Gardevoir, 1), Row("Gallade", Gallade, 1));

            Assert.True(IsTarget(line, [.. Shinies("Ralts", Ralts, 2, Female), .. Shinies("Kirlia", Kirlia, 1)], Shinies("Kirlia", Kirlia, 1, Female)[0], Metadata()));
        }

        private static CaughtPokemon Evolved(PokemonData original, PokemonData now)
            => new() { Pokemon = now, Original = original, Phase = "phase", GameFileName = File };

        [Fact]
        public void EvolvedCatch_TargetFollowsTheSwitch()
        {
            var metadata = Metadata(Rattata, Raticate);
            PokemonData weedle = Shiny("Weedle", Weedle, "weedle", Male), kakuna = Shiny("Kakuna", Kakuna, "kakuna", Male), beedrill = Shiny("Beedrill", Beedrill, "beedrill", Male);
            CaughtPokemon Cocoon() => Evolved(Shiny("Weedle", Weedle, "weedle", Male), Shiny("Kakuna", Kakuna, "kakuna", Male));
            bool Target(PhaseInfo phase, CaughtPokemon[] caught, PokemonData pokemon) => MilestoneRows.IsTarget(phase, phase.Pokemon, caught, pokemon, metadata);

            Assert.False(Target(Milestone(false, Row("Weedle", Weedle, 1)), [Cocoon()], weedle));
            Assert.True(Target(Milestone(false, Row("Kakuna", Kakuna, 1)), [Cocoon()], kakuna));

            var line = Milestone(true, Row("Weedle", Weedle, 3), Row("Kakuna", Kakuna, 2), Row("Beedrill", Beedrill, 1));
            Assert.Equal([true, false, false], new[] { weedle, kakuna, beedrill }.Select(p => Target(line, [Cocoon(), Cocoon()], p)));

            var raticate = Evolved(Shiny("Rattata", Rattata, "rattata;f", Female), Shiny("Raticate", Raticate, "raticate;f", Female));
            Assert.False(Target(Milestone(false, FormRow("Rattata", Rattata, "rattata;f", 1)), [raticate], Shiny("Rattata", Rattata, "rattata;f", Female)));
        }

        private const int Nincada = 290, Ninjask = 291, Shedinja = 292;

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ExtraShedinja_IsNoSecondNincada(bool evolutionsCover)
        {
            var nincada = Shiny("Nincada", Nincada, "nincada", Male);
            CaughtPokemon[] caught = [Evolved(nincada, Shiny("Ninjask", Ninjask, "ninjask", Male)), Evolved(nincada, Shiny("Shedinja", Shedinja, "shedinja"))];
            PhaseInfo two = Milestone(evolutionsCover, Row("Nincada", Nincada, 2)), shedinja = Milestone(evolutionsCover, Row("Shedinja", Shedinja, 1));

            Assert.True(MilestoneRows.IsTarget(two, two.Pokemon, caught, Shiny("Nincada", Nincada, "nincada", Male), Metadata()));
            Assert.True(MilestoneRows.IsPhaseComplete(shedinja, shedinja.Pokemon, caught, Metadata()));
        }

        [Fact]
        public void NonShinyRecord_IsNoCatch()
        {
            var phase = Milestone(false, Row("Pidgey", Pidgey, 1));
            var nonShiny = Shiny("Pidgey", Pidgey, "pidgey");
            nonShiny.PID = 0x00080000;

            Assert.True(IsTarget(phase, [nonShiny], Shiny("Pidgey", Pidgey, "pidgey"), Metadata()));
            Assert.False(MilestoneRows.IsPhaseComplete(phase, phase.Pokemon, [Caught(nonShiny)], Metadata()));
        }
    }
}
