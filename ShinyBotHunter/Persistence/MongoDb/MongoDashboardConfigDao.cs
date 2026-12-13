using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Persistence.MongoDb
{
    // The old shared document; nothing writes it; it is read only at start to copy to the per-PC files when missing.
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
