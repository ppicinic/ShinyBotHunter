using MongoDB.Driver;
using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Persistence.MongoDb
{
    public class ShinyStarterStateStore
    {
        internal static readonly FilterDefinition<BaseGameState> StartersKey
            = Builders<BaseGameState>.Filter.Where(x => x.Name == "1-1 Starters" && x.Game == GameFlavor.HGSS);

        // Set once in the constructor; IMongoCollection is thread-safe. Typed as the base so the _t discriminator is kept.
        private readonly IMongoCollection<BaseGameState> collection;

        public ShinyStarterStateStore(MongoDbConnection dbConnection)
        {
            collection = dbConnection.GetDatabase().GetCollection<BaseGameState>("PhaseStates");
        }

        internal static FilterDefinition<BaseGameState> ById(Guid id) => Builders<BaseGameState>.Filter.Eq(x => x.Id, id);

        public async Task<ShinyStarterGameState> LoadOrCreateAsync()
        {
            var state = await collection.Find(StartersKey).FirstOrDefaultAsync();
            if (state is not null)
            {
                return (state as ShinyStarterGameState)!;
            }
            var newState = new ShinyStarterGameState() { Name = "1-1 Starters", Game = GameFlavor.HGSS, Id = Guid.NewGuid() };
            newState.State = ShinyStarterStates.CreateOppisiteSaves;
            newState.PokemonData = new List<StarterPokemonData>();
            await SaveAsync(newState);
            return newState;
        }

        public async Task SaveAsync(ShinyStarterGameState state)
        {
            await collection.ReplaceOneAsync(ById(state.Id), state, new ReplaceOptions { IsUpsert = true });
        }
    }
}
