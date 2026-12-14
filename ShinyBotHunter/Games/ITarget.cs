using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games
{
    public interface ITarget
    {
        Task<bool> IsTargetAsync(PokemonData pokemon);

        // False: no milestone to finish, so the event stops on the training requirement.
        bool UsesMilestone { get; }
    }
}
