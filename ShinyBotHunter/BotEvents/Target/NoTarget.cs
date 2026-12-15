using ShinyBotHunter.Games;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.BotEvents.Target
{
    public class NoTarget : ITarget
    {
        public Task<bool> IsTargetAsync(PokemonData pokemon)
        {
            return Task.FromResult(false);
        }

        public bool UsesMilestone => false;
    }
}
