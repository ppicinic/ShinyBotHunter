using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson.Serialization.Options;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Persistence.MongoDb
{
    public class StarterPokemonData
    {
        public required PokemonData PokemonData { get; set; }
        public required string Game { get; set; }
        public required string GameId { get; set; }
    }

    public enum ShinyStarterStates
    {
        CreateOppisiteSaves = 0,
        HuntFirstShiny = 1,
        CreatePlayingSaves = 2,
        HuntRestOfShinies = 3,
        Finished = 4,
    }

    public class ShinyStarterGameState : BaseGameState
    {
        public ShinyStarterStates State { get; set; }
        public List<StarterPokemonData> PokemonData { get; set; } = null!;
        [BsonDictionaryOptions(DictionaryRepresentation.ArrayOfDocuments)]
        public Dictionary<int, bool> GameIds { get; set; } = new Dictionary<int, bool>();
        [BsonIgnore]
        public Dictionary<int, int> Placements { get; set; } = new Dictionary<int, int>();
    }
}
