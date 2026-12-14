using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.GameIdentity;
using static ShinyBotHunter.Service.PhaseInfoService;

namespace ShinyBotHunter.Service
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
