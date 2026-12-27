using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Persistence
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
        public string[] PickupGameFiles { get; set; } = [];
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
}
