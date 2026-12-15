using MongoDB.Driver;
using ShinyBotHunter.Persistence.MongoDb;

namespace ShinyBotHunter.Milestones
{
    public class PhaseInfoStore
    {
        // Set once in the constructor; IMongoCollection is thread-safe.
        private readonly IMongoCollection<PhaseInfo> collection;

        public PhaseInfoStore(MongoDbConnection dbConnection)
        {
            collection = dbConnection.GetDatabase().GetCollection<PhaseInfo>("PhaseInfos");
        }

        internal static FilterDefinition<PhaseInfo> KeyFor(string gameName, string name)
        {
            var builder = Builders<PhaseInfo>.Filter;
            return builder.Eq(x => x.Name, name) & builder.Eq(x => x.GameName, gameName);
        }

        internal static FilterDefinition<PhaseInfo> ById(Guid id) => Builders<PhaseInfo>.Filter.Eq(x => x.Id, id);

        internal static UpdateDefinition<PhaseInfo> LocationUpdate(string? location, bool dropTrees)
        {
            var update = Builders<PhaseInfo>.Update.Set(x => x.Location, location);
            return dropTrees ? update.Unset(x => x.Trees) : update;
        }

        internal static UpdateDefinition<PhaseInfo> AnchorUpdate(MilestoneAnchor? anchor)
            => anchor is null ? Builders<PhaseInfo>.Update.Unset(x => x.Anchor) : Builders<PhaseInfo>.Update.Set(x => x.Anchor, anchor);

        internal static UpdateDefinition<PhaseInfo> TreesUpdate(List<TreeChoice>? trees)
            => trees is null ? Builders<PhaseInfo>.Update.Unset(x => x.Trees) : Builders<PhaseInfo>.Update.Set(x => x.Trees, trees);

        public Task<List<PhaseInfo>> LoadAllAsync() => collection.Find(Builders<PhaseInfo>.Filter.Empty).ToListAsync();

        public Task InsertManyAsync(List<PhaseInfo> phaseInfos) => collection.InsertManyAsync(phaseInfos);

        public async Task<PhaseInfo?> FindAsync(string gameName, string name) => await collection.Find(KeyFor(gameName, name)).FirstOrDefaultAsync();

        public Task InsertAsync(PhaseInfo phaseInfo) => collection.InsertOneAsync(phaseInfo);

        public Task ReplaceAsync(PhaseInfo phaseInfo) => collection.ReplaceOneAsync(ById(phaseInfo.Id), phaseInfo);

        public Task SetLocationAsync(string gameName, string name, string? location, bool dropTrees)
            => collection.UpdateOneAsync(KeyFor(gameName, name), LocationUpdate(location, dropTrees));

        public Task SetAnchorAsync(string gameName, string name, MilestoneAnchor? anchor)
            => collection.UpdateOneAsync(KeyFor(gameName, name), AnchorUpdate(anchor));

        public Task SetTreesAsync(string gameName, string name, List<TreeChoice>? trees)
            => collection.UpdateOneAsync(KeyFor(gameName, name), TreesUpdate(trees));
    }
}
