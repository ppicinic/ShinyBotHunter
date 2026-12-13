using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.BotEvents.Target
{
    public interface ITarget
    {
        Task<bool> IsTargetAsync(PokemonData pokemon);

        // False: no milestone to finish, so the event stops on the training requirement.
        bool UsesMilestone { get; }
    }
}
