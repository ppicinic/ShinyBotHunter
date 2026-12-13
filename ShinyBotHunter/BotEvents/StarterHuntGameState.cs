using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.BotEvents
{
    // Kept in MongoDB so a restart does not hunt a starter that is already done.
    public class StarterHuntGameState : BaseGameState
    {
        public List<string> CompletedStarters { get; set; } = new();

        // Which ROM copy's save holds each shiny; beside CompletedStarters so documents without this field still load.
        public List<CompletedFind> CompletedFinds { get; set; } = new();

        public string? CurrentStarter { get; set; }

        // Recorded once the save is flushed, not inferred from the copy: the ROM is copied minutes before the save is
        // written, and continuing a game never started desyncs every macro after it.
        public List<string> SavesCreated { get; set; } = new();

        // A retired copy's save is a caught shiny, so it is never allocated to a hunt again.
        public List<string> RetiredCopies { get; set; } = new();

        // Not carried across a restart: a parked shiny exists only as a live emulator, which dies with the process.
        // A hunt clears these when it starts and reports what it dropped.
        public List<PendingShiny> PendingShinies { get; set; } = new();

        public DateTime StartedUtc { get; set; }

        public DateTime UpdatedUtc { get; set; }
    }

    public class CompletedFind
    {
        public required string Starter { get; set; }

        public required string CopyHandle { get; set; }

        public string? RecordingName { get; set; }

        [BsonRepresentation(BsonType.Int64)]
        public uint PID { get; set; }

        public ushort Species { get; set; }

        public DateTime CaughtUtc { get; set; }
    }

    public class PendingShiny
    {
        public required string Starter { get; set; }

        public required string RomHandle { get; set; }

        public required string RecordingName { get; set; }

        // Int64 like PokemonData's uint fields: the driver stores a bare uint as a checked Int32, so a PID with the
        // high bit set throws an overflow.
        [BsonRepresentation(BsonType.Int64)]
        public uint PID { get; set; }

        public ushort Species { get; set; }

        public DateTime FoundUtc { get; set; }

        [BsonIgnoreIfNull]
        public PokemonData? PokemonData { get; set; }
    }
}
