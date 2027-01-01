using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games
{
    public class Gen4BattlePokemonParser : IBattlePokemonParser
    {
        public Gen4BattlePokemonParser() 
        {
        }

        public BattlePokemon ParseBattlePokemon(byte[] data, PokemonData pokemon)
        {
            BattlePokemon result = ParseBattlePokemon(data);
            result.Pokemon = pokemon;
            return result;
        }

        private BattlePokemon ParseBattlePokemon(byte[] data)
        {
            return new BattlePokemon()
            {
                Species = BitConverter.ToUInt16(data, 0),
                HP = BitConverter.ToUInt16(data, 0x4C),
                MaxHP = BitConverter.ToUInt16(data, 0x50),
                Level = data[0x34],
                Move1PP = data[0x2C],
                Move2PP = data[0x2D],
                Move3PP = data[0x2E],
                Move4PP = data[0x2F],
                PID = BitConverter.ToUInt32(data, 0x68),
                Status = BitConverter.ToUInt32(data, 0x6C),
                MoveIds = Enumerable.Range(0, 4).Select(i => BitConverter.ToUInt16(data, 0x0C + 2 * i)).ToArray(),
                Type1 = data[0x24],
                Type2 = data[0x25],
                Ability = data[0x27],
                HeldItem = BitConverter.ToUInt16(data, 0x78),
                // HP, Attack, Defense, Speed, Sp. Atk, Sp. Def, accuracy, evasion; raw 6 is neutral; only 6 was observed.
                StatStages = data[0x18..0x20].Select(raw => (sbyte)(raw - 6)).ToArray(),
                // Decomp only down to MoveNoChoice; the five stats after it observed, HeartGold only.
                Status2 = BitConverter.ToUInt32(data, 0x70),
                TauntTurns = (int)(BitConverter.ToUInt32(data, 0x88) >> 8 & 7),
                DisabledMove = BitConverter.ToUInt16(data, 0xA8),
                EncoredMove = BitConverter.ToUInt16(data, 0xAC),
                MoveNoChoice = BitConverter.ToUInt16(data, 0xB8),
                Attack = BitConverter.ToUInt16(data, 0x02),
                Defense = BitConverter.ToUInt16(data, 0x04),
                Speed = BitConverter.ToUInt16(data, 0x06),
                SpAttack = BitConverter.ToUInt16(data, 0x08),
                SpDefense = BitConverter.ToUInt16(data, 0x0A)
            }; 
        }

        public BattlePokemon? ParseBattlePokemon(byte[] data, List<PokemonData> pokemonState)
        {
            var result = ParseBattlePokemon(data);
            for(int i = 0; i < pokemonState.Count(); i++)
            {
                if(result.Species == pokemonState[i].Species && result.PID == pokemonState[i].PID)
                {
                    result.Pokemon = pokemonState[i];
                    return result;
                }
            }
            return null;
        }
    }
}
