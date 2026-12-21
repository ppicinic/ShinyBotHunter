using MongoDB.Driver;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence.MongoDb;

namespace ShinyBotHunter.BotEvents.StarterHunt
{
    // Same PhaseStates collection and (name, game) key as the HGSS hunt, so both hunts' states sit together.
    public class StarterHuntStateStore
    {
        private readonly IMongoCollection<StarterHuntGameState> collection;
        private readonly ILogger<StarterHuntStateStore> logger;

        public StarterHuntStateStore(MongoDbConnection connection, ILogger<StarterHuntStateStore> logger)
        {
            this.logger = logger;
            collection = connection.GetDatabase().GetCollection<StarterHuntGameState>("PhaseStates");
        }

        private static FilterDefinition<StarterHuntGameState> KeyFor(GameFlavor game, string milestone)
            => Builders<StarterHuntGameState>.Filter.Where(x => x.Name == milestone && x.Game == game);

        public async Task<StarterHuntGameState> LoadOrCreateAsync(GameFlavor game, string milestone)
        {
            StarterHuntGameState? existing = await collection.Find(KeyFor(game, milestone)).FirstOrDefaultAsync();
            if (existing is not null)
            {
                return existing;
            }

            return new StarterHuntGameState
            {
                Id = Guid.NewGuid(),
                Name = milestone,
                Game = game,
                StartedUtc = DateTime.UtcNow,
                UpdatedUtc = DateTime.UtcNow,
            };
        }

        // Upserted on the key it was loaded by, so a hunt keeps a single record rather than a new one each save.
        public async Task SaveAsync(StarterHuntGameState state)
        {
            state.UpdatedUtc = DateTime.UtcNow;
            await collection.ReplaceOneAsync(
                KeyFor(state.Game, state.Name),
                state,
                new ReplaceOptions { IsUpsert = true });
        }

        // A save belongs to a ROM copy, so created saves are one document per flavor: a missed record replays the
        // new-game macro on a copy with a save, and its Continue entry puts every press a row off.
        private const string CreatedSavesDocName = "Created Saves";

        public async Task<bool> IsSaveCreatedAsync(GameFlavor game, string romHandle)
        {
            StarterHuntGameState? saves = await FindCreatedSavesDocAsync(game);
            if (saves is not null && saves.SavesCreated.Contains(romHandle, StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }

            // Older saves sit inside the per-milestone hunt documents; missing them would re-create those copies.
            var legacy = await collection.Find(x => x.Game == game && x.Name != CreatedSavesDocName).ToListAsync();
            return legacy.Any(x => x.SavesCreated.Contains(romHandle, StringComparer.OrdinalIgnoreCase));
        }

        // Added to the stored list, not by writing the document back: several emulators create their saves at once, and
        // a replace would drop what another just recorded.
        public Task MarkSaveCreatedAsync(GameFlavor game, string romHandle)
            => collection.UpdateOneAsync(
                KeyFor(game, CreatedSavesDocName),
                Builders<StarterHuntGameState>.Update
                    .AddToSet(x => x.SavesCreated, romHandle)
                    .SetOnInsert(x => x.Id, Guid.NewGuid())
                    .Set(x => x.UpdatedUtc, DateTime.UtcNow),
                new UpdateOptions { IsUpsert = true });

        public static bool IsDone(StarterHuntGameState state, string starter)
            => state.CompletedStarters.Contains(starter, StringComparer.OrdinalIgnoreCase);

        public async Task<IReadOnlyList<string>> GetRetiredCopiesAsync(GameFlavor game)
        {
            StarterHuntGameState? doc = await FindCreatedSavesDocAsync(game);
            return doc?.RetiredCopies ?? new List<string>();
        }

        // A document made by a bare upsert has an ObjectId _id that does not read as the Guid (FormatException): it is
        // dropped and logged, as it held only the created-saves bookkeeping, which rebuilds itself.
        private async Task<StarterHuntGameState?> FindCreatedSavesDocAsync(GameFlavor game)
        {
            try
            {
                return await collection.Find(KeyFor(game, CreatedSavesDocName)).FirstOrDefaultAsync();
            }
            catch (FormatException)
            {
                var raw = collection.Database.GetCollection<MongoDB.Bson.BsonDocument>("PhaseStates");
                var filter = MongoDB.Driver.Builders<MongoDB.Bson.BsonDocument>.Filter.And(
                    MongoDB.Driver.Builders<MongoDB.Bson.BsonDocument>.Filter.Eq("Name", CreatedSavesDocName),
                    MongoDB.Driver.Builders<MongoDB.Bson.BsonDocument>.Filter.Eq("Game", (int)game));
                long dropped = (await raw.DeleteManyAsync(filter)).DeletedCount;
                logger.LogInformation(
                    "[StarterHuntStateStore] Dropped {Dropped} malformed created-saves record(s) for {Game}: " +
                    "their ObjectId _id predates the Guid fix. Save-creation bookkeeping rebuilds itself.", dropped, game);
                return null;
            }
        }

        // Called when the shiny is saved onto the copy, because from that moment its save file is the shiny.
        public Task RetireCopyAsync(GameFlavor game, string copyHandle)
            => collection.UpdateOneAsync(
                KeyFor(game, CreatedSavesDocName),
                Builders<StarterHuntGameState>.Update
                    .AddToSet(x => x.RetiredCopies, copyHandle)
                    .SetOnInsert(x => x.Id, Guid.NewGuid())
                    .Set(x => x.UpdatedUtc, DateTime.UtcNow),
                new UpdateOptions { IsUpsert = true });

        internal static UpdateDefinition<StarterHuntGameState> PendingShinyAdded(PendingShiny pending, Guid id, DateTime now)
            => Builders<StarterHuntGameState>.Update
                .Push(x => x.PendingShinies, pending)
                .SetOnInsert(x => x.Id, id)
                .Set(x => x.UpdatedUtc, now);

        public Task AddPendingShinyAsync(GameFlavor game, string milestone, PendingShiny pending)
            => collection.UpdateOneAsync(
                KeyFor(game, milestone),
                PendingShinyAdded(pending, Guid.NewGuid(), DateTime.UtcNow),
                new UpdateOptions { IsUpsert = true });

        internal static UpdateDefinition<StarterHuntGameState> StarterCompleted(CompletedFind find, Guid id, DateTime now)
            => Builders<StarterHuntGameState>.Update
                .AddToSet(x => x.CompletedStarters, find.Starter)
                .Push(x => x.CompletedFinds, find)
                .PullFilter(x => x.PendingShinies, p => p.RomHandle == find.CopyHandle)
                .SetOnInsert(x => x.Id, id)
                .Set(x => x.UpdatedUtc, now);

        // Also records which copy's save the shiny lives on, so it is found without opening save folders one by one.
        public Task MarkStarterCompletedAsync(GameFlavor game, string milestone, CompletedFind find)
            => collection.UpdateOneAsync(
                KeyFor(game, milestone),
                StarterCompleted(find, Guid.NewGuid(), DateTime.UtcNow),
                new UpdateOptions { IsUpsert = true });

        // Never hands out a retired copy or one a parked shiny is sitting on.
        public static List<int> AllocateCopyIds(string sourceHandle, int count, IEnumerable<string> unavailableHandles)
        {
            var unavailable = new HashSet<string>(unavailableHandles, StringComparer.OrdinalIgnoreCase);
            var ids = new List<int>();
            for (int id = 1; ids.Count < count; id++)
            {
                if (!unavailable.Contains($"{sourceHandle}{id}"))
                {
                    ids.Add(id);
                }
            }
            return ids;
        }
    }
}
