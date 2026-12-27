using Microsoft.AspNetCore.SignalR;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Dashboard
{
    public class NotificationService : INotify<EncounterNotification, CacheLoadRequest, GameEncounterResponse>
    {
        IHubContext<ElectronHub, IElectronClient> hub;
        private PhaseInfoService phaseInfoService;
        private readonly PokemonMetadataService metadata;
        private readonly GameProfiles profiles;
        private readonly RomInfoService romInfoService;
        private readonly ILogger<NotificationService> logger;
        public NotificationService(PokemonPersistenceService service, IHubContext<ElectronHub, IElectronClient> hub, PhaseInfoService phaseInfoService,
            PokemonMetadataService metadata, GameProfiles profiles, RomInfoService romInfoService, ILogger<NotificationService> logger)
        {
            this.logger = logger;
            service.SubscribeToNotifications(this);
            this.hub = hub;
            this.phaseInfoService = phaseInfoService;
            this.metadata = metadata;
            this.profiles = profiles;
            this.romInfoService = romInfoService;
        }

        public void Init()
        {

        }

        public Task<CacheLoadRequest> BuildNotificationRequestAsync(EncounterNotification message)
        {
            var phaseInfo = phaseInfoService.GetPhaseInfo(message.game, message.phase);
            return Task.FromResult(new CacheLoadRequest(message.game, (phaseInfo?.Pokemon ?? []).Select(RowKey).ToList(), new List<string>() { message.phase }, new List<string>() { message.gameFileName }));
        }

        public async Task NotifyAsync(GameEncounterResponse response, EncounterNotification message)
        {
            try
            {
                if (phaseInfoService.GetPhaseInfo(message.game, message.phase) is { } phase)
                {
                    AddRowCounts(response, phase, profiles.Get(message.game).Milestones, romInfoService.GetByHandle(message.gameFileName)?.Version, metadata);
                }
                logger.LogInformation("we get here {Game}_{Phase}", message.game.ToString(), message.phase);
                await hub.Clients.Group($"{message.game.ToString()}_{message.phase}").RecieveEncounters(response);
            }catch(Exception e)
            {
                logger.LogWarning(e, "NotificationService");
                throw;
            }
        }

        internal static string RowKey(PhasePokemonInfo row) => row.RequireSpecificForm ? row.FormCode
            : row.Gender == GoalPresets.AnyGender ? CacheLoadRequest.SpeciesKey(row.SpeciesId) : CacheLoadRequest.GenderKey(row.SpeciesId, row.Gender);

        internal static void AddRowCounts(GameEncounterResponse response, PhaseInfo phase,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones, RomVersion? fileVersion, PokemonMetadataService metadata)
        {
            response.RowCounts = Count(response, phase.Pokemon);
            var fileRows = MilestoneRows.Counted(phase, milestones, fileVersion);
            foreach (var file in response.GameSpecificResponse.Values)
            {
                file.RowCounts = Count(file, fileRows);
            }

            Dictionary<string, RowCount> Count(GameEncounterResponseBase scope, List<PhasePokemonInfo> rows)
            {
                // A milestone can list the same Pokémon twice, which ToDictionary would throw on.
                var counts = new Dictionary<string, RowCount>();
                foreach (var (row, count) in rows.Zip(MilestoneCount.Of(phase, rows, MilestoneCount.InputFor(phase, scope.CaughtPokemons), metadata)))
                {
                    counts[RowKey(row)] = count;
                }
                return counts;
            }
        }
    }
}
