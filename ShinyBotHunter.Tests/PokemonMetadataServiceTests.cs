using PKHeX.Core;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Tests
{
    public class PokemonMetadataServiceTests
    {
        private static readonly PokemonMetadataService Metadata = new(null!);

        [Fact]
        public void GetGender_EverySpecies_MatchesItsGamesRatio()
        {
            (string Game, IPersonalTable Table, ushort Last)[] games =
                [("RS", PersonalTable.RS, 386), ("DP", PersonalTable.DP, 493), ("Pt", PersonalTable.Pt, 493), ("HGSS", PersonalTable.HGSS, 493)];
            byte[] ours = [1, 2, 0];
            var wrong = new List<string>();

            foreach (var (game, table, last) in games)
            {
                for (ushort species = 1; species <= last; species++)
                {
                    byte ratio = table[species].Gender;
                    for (uint pid = 0; pid <= 0xFF; pid++)
                    {
                        if (Metadata.GetGender(pid, species) != ours[EntityGender.GetFromPIDAndRatio(pid, ratio)])
                        {
                            wrong.Add($"{game} species {species}, low byte {pid}");
                        }
                    }
                }
            }

            Assert.Empty(wrong);
        }

        [Theory]
        [InlineData(Species.Combee, 30, 2)]
        [InlineData(Species.Combee, 31, 1)]
        [InlineData(Species.Lapras, 126, 2)]
        [InlineData(Species.Lapras, 127, 1)]
        [InlineData(Species.Nincada, 126, 2)]
        [InlineData(Species.Nincada, 127, 1)]
        [InlineData(Species.Volbeat, 0, 1)]
        [InlineData(Species.Illumise, 255, 2)]
        [InlineData(Species.Cresselia, 255, 2)]
        [InlineData(Species.Unown, 0, 0)]
        public void GetGender_AtTheRatiosEdge(Species species, uint pid, byte expected)
        {
            Assert.Equal(expected, Metadata.GetGender(pid, (ushort)species));
        }
    }
}
