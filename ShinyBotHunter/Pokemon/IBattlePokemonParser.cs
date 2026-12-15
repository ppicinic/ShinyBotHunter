namespace ShinyBotHunter.Pokemon
{
    public interface IBattlePokemonParser
    {
        BattlePokemon ParseBattlePokemon(byte[] data, PokemonData pokemon);
        BattlePokemon? ParseBattlePokemon(byte[] data, List<PokemonData> pokemonState);
    }
}
