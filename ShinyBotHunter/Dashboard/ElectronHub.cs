using Microsoft.AspNetCore.SignalR;

namespace ShinyBotHunter.Dashboard
{
    public class ElectronHub : Hub<IElectronClient>
    {
        private AdminService adminService;
        private readonly ILogger<ElectronHub> logger;
        public ElectronHub(AdminService adminService, ILogger<ElectronHub> logger)
        {
            this.adminService = adminService;
            this.logger = logger;
        }

        public override async Task OnConnectedAsync()
        {
            await base.OnConnectedAsync();
            logger.LogInformation("SignalR Client Connected.");
            await adminService.UpdateDashboardsAsync();
            logger.LogInformation("Updated Dashboards Completed.");
        }

        public async Task SubscribeToGamePhase(string game, string phase)
        {
            try
            {
                var groupname = BuildGroupName(game, phase);
                logger.LogInformation("{GroupName}", groupname);
                await Groups.AddToGroupAsync(Context.ConnectionId, groupname);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "ElectronHub");
                throw;
            }
        }

        private string BuildGroupName(string game, string phase) => $"{game}_{phase}";
    }
}
