namespace ShinyBotHunter.Pokemon
{
    public interface IPokemonParser
    {
        // Null when the bytes cannot be a Pokemon; IsCorrupt set when they decode but fail validation.
        // Callers retry rather than fail: a read can land mid-write.
        PokemonData? Parse(byte[] raw);
    }
}
