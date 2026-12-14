using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Persistence
{
    public record GamePhase(GameFlavor game, string phase, string? gameFileName)
    {
        // A stored subscription has no such element and loads as a fixed card; a fixed card is saved without it.
        [BsonIgnoreIfDefault] public bool followsHunt { get; init; }
    }
}
