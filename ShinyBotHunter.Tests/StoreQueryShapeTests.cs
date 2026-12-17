using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence.MongoDb;

namespace ShinyBotHunter.Tests
{
    // The expected documents are the shapes MultiShinyHunterEvent and PhaseInfoService wrote before the stores.
    public class StoreQueryShapeTests
    {
        private static readonly Guid Id = Guid.Parse("6f1c2b8e-4d3a-4e5f-9a7b-1c2d3e4f5a6b");

        private static BsonDocument Render<T>(FilterDefinition<T> filter)
            => filter.Render(new RenderArgs<T>(BsonSerializer.LookupSerializer<T>(), BsonSerializer.SerializerRegistry));

        private static BsonValue Render<T>(UpdateDefinition<T> update)
            => update.Render(new RenderArgs<T>(BsonSerializer.LookupSerializer<T>(), BsonSerializer.SerializerRegistry));

        [Fact]
        public void PhaseInfoKey_IsNameAndGameName()
        {
            Assert.Equal(new BsonDocument { { "Name", "Route 32" }, { "GameName", "HGSS" } }, Render(PhaseInfoStore.KeyFor("HGSS", "Route 32")));
        }

        [Fact]
        public void PhaseInfoReplace_IsById()
        {
            Assert.Equal(new BsonDocument("_id", new BsonBinaryData(Id, GuidRepresentation.Standard)), Render(PhaseInfoStore.ById(Id)));
        }

        [Fact]
        public void LocationUpdate_KeepingTrees_SetsLocationOnly()
        {
            Assert.Equal(new BsonDocument("$set", new BsonDocument("Location", "34-land")), Render(PhaseInfoStore.LocationUpdate("34-land", dropTrees: false)));
        }

        [Fact]
        public void LocationUpdate_DroppingTrees_UnsetsTrees()
        {
            Assert.Equal(
                new BsonDocument { { "$set", new BsonDocument("Location", "34-land") }, { "$unset", new BsonDocument("Trees", 1) } },
                Render(PhaseInfoStore.LocationUpdate("34-land", dropTrees: true)));
        }

        [Fact]
        public void AnchorUpdate_Null_UnsetsAnchor()
        {
            Assert.Equal(new BsonDocument("$unset", new BsonDocument("Anchor", 1)), Render(PhaseInfoStore.AnchorUpdate(null)));
        }

        [Fact]
        public void AnchorUpdate_Set_SetsAnchor()
        {
            var anchor = new BsonDocument
            {
                { "Anchor", new BsonDocument { { "Map", 34 }, { "X", 546 }, { "Y", 300 }, { "XRange", 0 }, { "YRange", 0 } } },
                { "Facing", 2 },
            };

            Assert.Equal(new BsonDocument("$set", new BsonDocument("Anchor", anchor)),
                Render(PhaseInfoStore.AnchorUpdate(new MilestoneAnchor(new Anchor(34, 546, 300, 0, 0), Direction.Left))));
        }

        [Fact]
        public void TreesUpdate_Null_UnsetsTrees()
        {
            Assert.Equal(new BsonDocument("$unset", new BsonDocument("Trees", 1)), Render(PhaseInfoStore.TreesUpdate(null)));
        }

        [Fact]
        public void TreesUpdate_Some_SetsTrees()
        {
            var trees = new BsonArray { new BsonDocument { { "GameFile", "HeartGold 1" }, { "Tree", 2 } } };

            Assert.Equal(new BsonDocument("$set", new BsonDocument("Trees", trees)), Render(PhaseInfoStore.TreesUpdate([new TreeChoice("HeartGold 1", 2)])));
        }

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
