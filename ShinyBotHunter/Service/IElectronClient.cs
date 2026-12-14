using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.GameIdentity;
using static ShinyBotHunter.Service.PhaseInfoService;

namespace ShinyBotHunter.Service
{

    public class DashboardConfig
    {
        public DashboardConfig(GamePhase[] gamePhases)
        {
            GamePhases = gamePhases;
        }

        public GamePhase[] GamePhases { get; private set; }
        public int RecentEncounterCount { get; set; }
        public RecentWindow[] RecentWindows { get; set; } = [];
        public Appearance Appearance { get; set; } = new();
    }

    public record RecentWindow(string Name, GameFlavor[] Games);

    public class Appearance
    {
        public string DayStart { get; set; } = "07:00";
        public string NightStart { get; set; } = "19:00";
        public AnimationChoice Animations { get; set; } = new();
        public ThemeChoice Default { get; set; } = new() { Theme = "midnight" };
        public Dictionary<string, ThemeChoice> Windows { get; set; } = new();
    }

    public class ThemeChoice
    {
        public string Theme { get; set; } = null!;
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Night { get; set; }
    }

    // A member missing from the stored config is high.
    public class AnimationChoice
    {
        [BsonRepresentation(BsonType.String)]
        public AnimationLevel Gradients { get; set; } = AnimationLevel.high;
        [BsonRepresentation(BsonType.String)]
        public AnimationLevel Snow { get; set; } = AnimationLevel.high;
        [BsonRepresentation(BsonType.String)]
        public AnimationLevel Stars { get; set; } = AnimationLevel.high;
    }

    // Lowercase because the member names are the values on the wire and in Mongo.
    public enum AnimationLevel { off, low, medium, high }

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
