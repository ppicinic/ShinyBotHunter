using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tools
{
    /// <summary>
    /// Rewrites the Ruby and Sapphire rows logged before #712's fix under the wrong species: logged number, back through
    /// the old arithmetic to the internal index the game held, forward through the fixed table. Run once by the owner.
    /// </summary>
    public static class RsSpeciesRepair
    {
        internal static readonly short[] Moved = Enumerable.Range(252, 135)
            .Where(dex => Correct((ushort)dex) != dex)
            .Select(dex => (short)dex)
            .ToArray();

        // The parser's conversion before #712, kept only to trace logged rows back.
        private static ushort OldToInternalSpecies(ushort nationalDex)
        {
            const ushort LastJohto = 251;
            const ushort ChimechoNational = 358;
            const ushort ChimechoIndex = 411;

            if (nationalDex == 0) return 0;
            if (nationalDex <= LastJohto) return nationalDex;
            if (nationalDex == ChimechoNational) return ChimechoIndex;
            if (nationalDex > 386) return 0;

            ushort index = (ushort)(nationalDex + 25);
            if (nationalDex > ChimechoNational) index--;
            return index;
        }

        internal static ushort Correct(ushort logged) => Gen3PokemonParser.ToNationalDex(OldToInternalSpecies(logged));

        // The same three calls Gen3PokemonParser.Parse makes, so a repaired row equals what the fixed parser logs.
        internal static (ushort Species, byte Gender, string FormCode, string Name)? Repaired(ushort logged, uint pid, PokemonMetadataService metadata)
        {
            ushort species = Correct(logged);
            if (species == logged)
            {
                return null;
            }
            byte gender = metadata.GetGender(pid, species);
            return (species, gender, metadata.GetFormCode(species, gender, 0), metadata.GetPokemonMetadata(species).PokemonName);
        }
    }
}
