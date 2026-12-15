using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence.MongoDb;

namespace ShinyBotHunter.Tests
{
    // The expected documents are the shapes MultiShinyHunterEvent and PhaseInfoService wrote before the stores.
    public class StoreQueryShapeTests
    {
        private static readonly Guid Id = Guid.Parse("6f1c2b8e-4d3a-4e5f-9a7b-1c2d3e4f5a6b");

        private static BsonDocument Render<T>(FilterDefinition<T> filter)
            => filter.Render(new RenderArgs<T>(BsonSerializer.LookupSerializer<T>(), BsonSerializer.SerializerRegistry));

        [Fact]
        public void ShinyStarterKey_IsStartersOnHgss()
        {
            Assert.Equal(new BsonDocument { { "Name", "1-1 Starters" }, { "Game", 0 } }, Render(ShinyStarterStateStore.StartersKey));
        }

        [Fact]
        public void ShinyStarterSave_IsById()
        {
            Assert.Equal(new BsonDocument("_id", new BsonBinaryData(Id, GuidRepresentation.Standard)), Render(ShinyStarterStateStore.ById(Id)));
        }

        [Fact]
        public void ShinyStarterState_WrittenAsBase_KeepsDiscriminatorAndLoadsBack()
        {
            BaseGameState written = new ShinyStarterGameState
            {
                Id = Id,
                Name = "1-1 Starters",
                Game = GameFlavor.HGSS,
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new Dictionary<int, bool> { [3] = true },
            };

            var document = written.ToBsonDocument();
            var read = Assert.IsType<ShinyStarterGameState>(BsonSerializer.Deserialize<BaseGameState>(document));

            Assert.Equal("ShinyStarterGameState", document["_t"].AsString);
            Assert.Equal(ShinyStarterStates.HuntRestOfShinies, read.State);
            Assert.Empty(read.PokemonData);
            Assert.Equal(new Dictionary<int, bool> { [3] = true }, read.GameIds);
        }
    }
}
