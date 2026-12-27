using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace ShinyBotHunter.Persistence.MongoDb
{
    // The old shared document, read only at start to fill missing per-PC files; nothing writes it. A list it lacks loads as null.
    public class MongoDashboardConfigDao
    {
        private const string Id = "dashboard";
        private static readonly FilterDefinition<BsonDocument> ById = Builders<BsonDocument>.Filter.Eq("_id", Id);

        // Set once in the constructor; IMongoCollection is thread-safe.
        private readonly IMongoCollection<BsonDocument> collection;

        public MongoDashboardConfigDao(MongoDbConnection dbConnection)
        {
            collection = dbConnection.GetDatabase().GetCollection<BsonDocument>("DashboardConfig");
        }

        public async Task<(DashboardConfig Config, Appearance? Appearance)?> LoadAsync()
        {
            BsonDocument? document = await collection.Find(ById).FirstOrDefaultAsync();
            return document == null ? null : FromDocument(document);
        }

        internal static (DashboardConfig Config, Appearance? Appearance) FromDocument(BsonDocument document)
        {
            document.Remove("_id");
            DashboardConfig config = BsonSerializer.Deserialize<DashboardConfig>(document);
            config.RecentWindows ??= [];
            config.PickupGameFiles ??= [];
            return (config, document.Contains("Appearance") ? config.Appearance : null);
        }
    }
}
