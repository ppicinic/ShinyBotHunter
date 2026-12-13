using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Games
{
    // Weekday (0 Sunday) and Hour are HGSS's live clock, null on RS. RepelLevel is the level of the first party member
    // neither fainted nor an egg (script_pokemon_util.c:117), while RepelSteps > 0. TreeKind, TreeLocation: headbutt.
    public record RateInputs(int? Weekday, int? Hour, int? RepelSteps, int? RepelLevel, byte LeadAbility, int LeadLevel, bool LeadIsEgg,
        SlotCondition? TreeKind = null, string? TreeLocation = null)
    {
        public static RateInputs Of(int? weekday, int? hour, int? repelSteps, PokemonState party)
        {
            PokemonData lead = party.PartyPokemon[0]!;
            int? repelLevel = repelSteps > 0
                ? party.PartyPokemon.Take(party.PartySize).FirstOrDefault(p => p!.HP > 0 && !p.IsEgg)?.Level
                : null;
            return new RateInputs(weekday, hour, repelSteps, repelLevel, lead.Ability, lead.Level, lead.IsEgg);
        }
    }
}
