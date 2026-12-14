using ShinyBotHunter.Persistence;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Dashboard
{

    public record PickupItemsResponse(string GameFileName, string Milestone, int Total, List<PickupItemCount> Items);
    public record PickupItemCount(int Id, string Name, int Count);

    public interface IElectronClient
    {
        Task RecieveEncounters(GameEncounterResponse pokemon);
        Task ReceiveDashboardConfig(DashboardConfig config);
        Task ReceiveDashboardState(Dictionary<int, EmulatorState> state);
        Task ReceivePickupItems(PickupItemsResponse items);
    }
}
