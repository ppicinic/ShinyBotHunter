using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Persistence.MongoDb
{
    // The old shared document of subscriptions, the recent count and an older appearance; no longer written, and read only at start
    // to copy them to the per-PC files when those are missing (subscriptions-per-pc SP-3 and SP-6, appearance-per-pc FR-8).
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
            return (config, document.Contains("Appearance") ? config.Appearance : null);
        }
    }
}
