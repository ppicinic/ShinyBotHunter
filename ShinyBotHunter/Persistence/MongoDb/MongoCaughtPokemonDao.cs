using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using MongoDB.Driver.Linq;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Pokemon;
using System.Threading.Channels;

namespace ShinyBotHunter.Persistence.MongoDb
{
    public class MongoCaughtPokemonDao : IAsyncDisposable
    {
        private IMongoCollection<CaughtPokemon> _caughtPokemon;
        private readonly ILogger<MongoCaughtPokemonDao> _logger;
        private Channel<CaughtPokemon> ProducerQueue { get; set; }
        // Set once by Init, read by DisposeAsync; Startup calls one after the other.
        private Task _writer = Task.CompletedTask;
        public MongoCaughtPokemonDao(MongoDbConnection dbConnection, ILogger<MongoCaughtPokemonDao> logger) {
            _logger = logger;
            _caughtPokemon = dbConnection.GetDatabase().GetCollection<CaughtPokemon>("CaughtPokemon");
            ProducerQueue = Channel.CreateUnbounded<CaughtPokemon>();
        }

        public CaughtPokemon CreateCaughtPokemonEntry(PersistPokemonData pokemon)
        {
            return new CaughtPokemon()
            {
                Pokemon = pokemon.PokemonData,
                Game = pokemon.Game,
                Id = Guid.NewGuid(),
                Phase = pokemon.Phase,
                GameFileName = pokemon.GameFileName
            };
        }

        public async Task AddCaughtPokemon(CaughtPokemon pokemon)
        {
            await ProducerQueue.Writer.WriteAsync(pokemon);
        }

        public void Init()
        {
            _writer = Task.Run(() => BackgroundLoop.RunSupervisedAsync(ProcessAsync, _logger, nameof(MongoCaughtPokemonDao)));
        }

        private async Task ProcessAsync()
        {
            await foreach(var pokemon in ProducerQueue.Reader.ReadAllAsync())
            {
                await _caughtPokemon.InsertOneAsync(pokemon);
            }
        }

        public async ValueTask DisposeAsync()
        {
            ProducerQueue.Writer.TryComplete();
            await _writer;
        }

        public async Task<List<CaughtPokemon>> GetAllCaughtShiniesAsync(GameFlavor game)
        {
            var filter = Builders<CaughtPokemon>.Filter.Eq(x => x.Game, game);
            return await _caughtPokemon.Find(filter).ToListAsync();
        }
    }

    public class CaughtPokemon
    {
        private const ushort Shedinja = 292;

        public required PokemonData Pokemon { get; set; }
        [BsonIgnoreIfNull]
        public PokemonData? Original { get; init; }
        public GameFlavor Game { get; set; }
        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid Id { get; set; }
        public required string Phase { get; set; }
        public required string GameFileName { get; set; }

        // One Nincada gives a Ninjask and a Shedinja, and the Ninjask's record is the catch.
        internal bool IsExtraShedinja => Original is not null && Pokemon.Species == Shedinja;
        internal PokemonData AsCaught => IsExtraShedinja ? Pokemon : Original ?? Pokemon;
    }
}
