using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service.BattlePokemonParser;

namespace ShinyBotHunter.Service
{
    public class PokemonState
    {
        public PokemonData?[] PartyPokemon { get; set; } = new PokemonData[6];
        public PokemonData?[][] BoxPokemon { get; set; } = [];
        public int PartySize { get; set; }

        // GetPartyState leaves the boxes empty, and a box query there would answer "not present", which the catch check
        // reads as "got away", so box queries refuse instead.
        public bool BoxesLoaded { get; set; } = false;

        private void RequireBoxes(string caller)
        {
            if (!BoxesLoaded)
            {
                throw new InvalidOperationException(
                    $"{caller} searches the PC boxes, but this state came from a party-only read. Use GetPokemonState, not GetPartyState.");
            }
        }

        public bool Search(PokemonData pokemon)
        {
            RequireBoxes(nameof(Search));
            for(int i = 0; i < PartySize; i++)
            {
                var compare = PartyPokemon[i]!;
                if(pokemon.PID == compare.PID && pokemon.Species == compare.Species)
                {
                    return true;
                }
            }
            for(int box = 0; box < BoxPokemon.Length; box++)
            {
                for(int slot = 0; slot < BoxPokemon[box].Length; slot++)
                {
                    var compare = BoxPokemon[box][slot];
                    if(compare is not null && compare.PID == pokemon.PID && compare.Species == pokemon.Species)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public List<PokemonData> ToList()
        {
            RequireBoxes(nameof(ToList));
            var list = new List<PokemonData>();
            for(int i = 0; i < PartySize; i++)
            {
                list.Add(PartyPokemon[i]!);
            }
            for(int box = 0; box < BoxPokemon.Length; box++)
            {
                for(int slot = 0; slot < BoxPokemon[box].Length; slot++)
                {
                    if (BoxPokemon[box][slot] is not null)
                    {
                        list.Add(BoxPokemon[box][slot]!);
                    }
                }
            }
            return list;
        }
    }

    public class PokemonBattleState
    {
        public BattlePokemon ActivePokemon { get; set; } = null!;
        public BattlePokemon EnemyPokemon { get; set; } = null!;
        public List<PokemonData> PartyPokemon { get; set; } = new List<PokemonData>();

        public Move[] Moves
        {
            get
            {
                var moves = ActivePokemon.Pokemon.Moves;
                for(int i = 0; i < moves.Length; i++)
                {
                    moves[i].PP = ActivePokemon.MovePP[i];
                }
                return moves;
            }
        }
    }
}
