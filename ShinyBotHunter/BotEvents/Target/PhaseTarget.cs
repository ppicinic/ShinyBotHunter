using ShinyBotHunter.Games;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.BotEvents.Target
{
    public class PhaseTarget : ITarget
    {
        // Set once in the constructor, as the fields below are.
        private readonly IServiceProvider provider;
        private readonly string phase;
        private PokemonPersistenceService persistenceService;
        private GameFlavor game;
        private string gameFileName;
        public PhaseTarget(IServiceProvider provider, GameFlavor game, string phase, string gameFileName)
        {
            persistenceService = provider.GetRequiredService<PokemonPersistenceService>();
            if(provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(game, phase) is null)
            {
                throw new ArgumentException($"{game.ToString()}:{phase} does not exist");
            }
            this.provider = provider;
            this.phase = phase;
            this.game = game;
            this.gameFileName = gameFileName;
        }
        public bool UsesMilestone => true;

        public async Task<bool> IsTargetAsync(PokemonData pokemon)
        {
            if (!pokemon.IsShiny)
            {
                return false;
            }
            var caughtPokemon = (await persistenceService.GetCaughtPokemonAsync(game)).Where(x => x.GameFileName == gameFileName);
            var phaseInfo = provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(game, phase)!;
            var rows = MilestoneRows.Counted(phaseInfo, provider.GetRequiredService<GameProfiles>().Get(game).Milestones,
                provider.GetRequiredService<RomInfoService>().GetByHandle(gameFileName)?.Version);
            return MilestoneRows.IsTarget(phaseInfo, rows, caughtPokemon, pokemon, provider.GetRequiredService<PokemonMetadataService>());
        }
    }
}
