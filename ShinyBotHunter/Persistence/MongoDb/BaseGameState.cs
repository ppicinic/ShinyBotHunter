using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Persistence.MongoDb
{
    [BsonIgnoreExtraElements]
    [BsonKnownTypes(typeof(ShinyStarterGameState))]
    public class BaseGameState
    {
        [BsonId]
        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid Id { get; set; }

        public required string Name { get; set; }
        public GameFlavor Game { get; set; }
    }
}
