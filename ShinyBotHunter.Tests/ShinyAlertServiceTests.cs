using ShinyBotHunter.Discord;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class ShinyAlertServiceTests
    {
        [Fact]
        public void Title_NamesTheShinyAndTheCopy()
        {
            var found = new PersistPokemonData { PokemonData = new() { Name = "Chimchar" }, Phase = "Route 201 - Chimchar", GameFileName = "Pt-Shiny1" };

            Assert.Equal(":sparkles: Shiny Chimchar found on Pt-Shiny1! :sparkles:", ShinyAlertService.Title(found));
        }
    }
}
