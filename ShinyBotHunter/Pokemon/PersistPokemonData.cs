using ShinyBotHunter.GameIdentity;


namespace ShinyBotHunter.Pokemon
{
    public class PersistPokemonData
    {
        public required PokemonData PokemonData { get; set; }
        public DateTime DateTime { get; set; }
        public GameFlavor Game { get; set; }
        public required string Phase { get; set; }
        public required string GameFileName { get; set; }
        public bool LegalityFailed { get; init; }
        public bool CountsAsShiny => PokemonData.IsShiny && !LegalityFailed;
    }
}
