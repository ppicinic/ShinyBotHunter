using ShinyBotHunter.Macro;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Persistence.PostgreSQL;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using ShinyBotHunter.Tools;

namespace ShinyBotHunter.Tests
{
    public class RsSpeciesRepairTests
    {
        private static readonly DateTime Cutoff = new(2026, 12, 2, 23, 30, 0, DateTimeKind.Utc);

        // The issue's table, checked against pokeruby's include/constants/species.h.
        [Theory]
        [InlineData(284, 278)] // Masquerain -> Wingull
        [InlineData(279, 276)] // Pelipper -> Taillow
        [InlineData(368, 280)] // Gorebyss -> Ralts
        [InlineData(281, 285)] // Kirlia -> Shroomish
        [InlineData(286, 283)] // Breloom -> Surskit
        [InlineData(276, 290)] // Taillow -> Nincada
        [InlineData(312, 309)] // Minun -> Electrike
        public void Correct_MapsTheIssuesRowsBackToTheRealSpecies(ushort logged, ushort real)
        {
            Assert.Equal(real, RsSpeciesRepair.Correct(logged));
        }

        [Fact]
        public void Correct_LeavesTheThirtyEightRightSpeciesAndKantoJohtoAlone()
        {
            var right = Enumerable.Range(252, 24).Concat([333, 334, 358]).Concat(Enumerable.Range(371, 9)).Concat([385, 386]);
            Assert.Equal(38, right.Count());
            foreach (int dex in right.Concat(Enumerable.Range(1, 251)))
            {
                Assert.Equal(dex, RsSpeciesRepair.Correct((ushort)dex));
            }
        }

        [Fact]
        public void Correct_IsAPermutationOfTheHoennBlockMovingNinetySeven()
        {
            var hoenn = Enumerable.Range(252, 135).ToList();
            var images = hoenn.Select(dex => (int)RsSpeciesRepair.Correct((ushort)dex)).ToList();

            Assert.Equal(hoenn, images.OrderBy(x => x));
            Assert.Equal(97, hoenn.Count(dex => images[dex - 252] != dex));
            Assert.Equal(97, RsSpeciesRepair.Moved.Length);
        }

        [Fact]
        public void Repaired_RecomputesGenderFormCodeAndName()
        {
            var metadata = new PokemonMetadataService(null!);
            metadata.Seed(new PokemonMetadata { Id = 278, PokemonName = "Wingull", PokeApiName = "wingull" });
            metadata.Seed(new PokemonMetadata { Id = 284, PokemonName = "Masquerain", PokeApiName = "masquerain" });
            metadata.Seed(new PokemonMetadata { Id = 307, PokemonName = "Meditite", PokeApiName = "meditite", HasFemaleForm = true });
            uint malePid = 0xABCD00F0;
            uint femalePid = 0x12345610;

            var wingull = RsSpeciesRepair.Repaired(284, malePid, metadata);
            var meditite = RsSpeciesRepair.Repaired(331, femalePid, metadata);

            Assert.Equal(((ushort)278, metadata.GetGender(malePid, 278), "wingull", "Wingull"), wingull);
            Assert.Equal(((ushort)307, (byte)2, "meditite;f", "Meditite"), meditite);
        }

        [Fact]
        public void Repaired_ReturnsNullForAnUnmovedSpecies()
        {
            var metadata = new PokemonMetadataService(null!);

            Assert.Null(RsSpeciesRepair.Repaired(252, 0x12345678, metadata));
            Assert.Null(RsSpeciesRepair.Repaired(25, 0x12345678, metadata));
        }

        [Fact]
        public void EncountersToRepair_TakesOnlyRsRowsOfAMovedSpeciesBeforeTheCutoff()
        {
            var selects = RsSpeciesRepair.EncountersToRepair(Cutoff).Compile();
            PersistPokemonDataDao Row(GameFlavor game, short species, DateTime at) => new() { Game = game, Species = species, Timestamp = at };

            Assert.True(selects(Row(GameFlavor.RS, 284, Cutoff.AddSeconds(-1))));
            Assert.False(selects(Row(GameFlavor.RS, 284, Cutoff)));
            Assert.False(selects(Row(GameFlavor.RS, 252, Cutoff.AddDays(-1))));
            Assert.False(selects(Row(GameFlavor.HGSS, 284, Cutoff.AddDays(-1))));
        }

        [Fact]
        public void CatchesToRepair_UsesTheLatestEncounterRowOfTheSameFileAndPid()
        {
            CaughtPokemon Catch(GameFlavor game, ushort species, uint pid, string file) => new()
            {
                Pokemon = new PokemonData { Species = species, PID = pid },
                Game = game,
                Id = Guid.NewGuid(),
                Phase = "Route 104",
                GameFileName = file,
            };
            var before = Catch(GameFlavor.RS, 284, 0xF0000001, "ruby-1");
            var after = Catch(GameFlavor.RS, 284, 0xF0000002, "ruby-1");
            var noRow = Catch(GameFlavor.RS, 284, 0xF0000003, "ruby-1");
            var otherFile = Catch(GameFlavor.RS, 284, 0xF0000001, "ruby-2");
            var unmoved = Catch(GameFlavor.RS, 252, 0xF0000001, "ruby-1");
            var hgss = Catch(GameFlavor.HGSS, 284, 0xF0000001, "ruby-1");
            var rows = new[]
            {
                ("ruby-1", unchecked((int)0xF0000001), Cutoff.AddDays(-2)),
                ("ruby-1", unchecked((int)0xF0000001), Cutoff.AddDays(-1)),
                ("ruby-1", unchecked((int)0xF0000002), Cutoff.AddDays(-1)),
                ("ruby-1", unchecked((int)0xF0000002), Cutoff.AddHours(1)),
            };

            var result = RsSpeciesRepair.CatchesToRepair([before, after, noRow, otherFile, unmoved, hgss], rows, Cutoff);

            (CaughtPokemon, DateTime?, bool)[] expected =
                [(before, Cutoff.AddDays(-1), true), (after, Cutoff.AddHours(1), false), (noRow, null, false), (otherFile, null, false)];
            Assert.Equal(expected, result);
        }
    }
}
