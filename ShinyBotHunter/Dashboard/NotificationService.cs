using Microsoft.AspNetCore.SignalR;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;

namespace ShinyBotHunter.Dashboard
{
    public class NotificationService : INotify<EncounterNotification, CacheLoadRequest, GameEncounterResponse>
    {
        IHubContext<ElectronHub, IElectronClient> hub;
        private PhaseInfoService phaseInfoService;
        private readonly ILogger<NotificationService> logger;
        public NotificationService(PokemonPersistenceService service, IHubContext<ElectronHub, IElectronClient> hub, PhaseInfoService phaseInfoService, ILogger<NotificationService> logger)
        {
            this.logger = logger;
            service.SubscribeToNotifications(this);
            this.hub = hub;
            this.phaseInfoService = phaseInfoService;
        }

        public void Init()
        {

        }

        public Task<CacheLoadRequest> BuildNotificationRequestAsync(EncounterNotification message)
        {
            var phaseInfo = phaseInfoService.GetPhaseInfo(message.game, message.phase);
            return Task.FromResult(new CacheLoadRequest(message.game, (phaseInfo?.Pokemon ?? []).Select(x => x.RequireSpecificForm ? x.FormCode : CacheLoadRequest.SpeciesKey(x.SpeciesId)).ToList(), new List<string>() { message.phase }, new List<string>() { message.gameFileName }));
        }

        public async Task NotifyAsync(GameEncounterResponse response, EncounterNotification message)
        {
            try
            {
                logger.LogInformation("we get here {Game}_{Phase}", message.game.ToString(), message.phase);
                await hub.Clients.Group($"{message.game.ToString()}_{message.phase}").RecieveEncounters(response);
            }catch(Exception e)
            {
                logger.LogWarning(e, "NotificationService");
                throw;
            }
        }
    }
}
