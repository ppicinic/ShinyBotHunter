using System.Linq.Expressions;
using CmdScale.EntityFrameworkCore.TimescaleDB;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Persistence.PostgreSQL;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tools
{
    /// <summary>
    /// Rewrites the Ruby and Sapphire rows logged before #712's fix under the wrong species: logged number, back through
    /// the old arithmetic to the internal index the game held, forward through the fixed table. Run once by the owner.
    /// </summary>
    public static class RsSpeciesRepair
    {
        private const string MarkerId = "712-rs-species";

        private static readonly string[] Fields = ["Species", "Gender", "FormCode", "Name"];

        internal static readonly short[] Moved = Enumerable.Range(252, 135)
            .Where(dex => Correct((ushort)dex) != dex)
            .Select(dex => (short)dex)
            .ToArray();

        // The parser's conversion before #712, kept only to trace logged rows back.
        private static ushort OldToInternalSpecies(ushort nationalDex)
        {
            const ushort LastJohto = 251;
            const ushort ChimechoNational = 358;
            const ushort ChimechoIndex = 411;

            if (nationalDex == 0) return 0;
            if (nationalDex <= LastJohto) return nationalDex;
            if (nationalDex == ChimechoNational) return ChimechoIndex;
            if (nationalDex > 386) return 0;

            ushort index = (ushort)(nationalDex + 25);
            if (nationalDex > ChimechoNational) index--;
            return index;
        }

        internal static ushort Correct(ushort logged) => Gen3PokemonParser.ToNationalDex(OldToInternalSpecies(logged));

        // The same three calls Gen3PokemonParser.Parse makes, so a repaired row equals what the fixed parser logs.
        internal static (ushort Species, byte Gender, string FormCode, string Name)? Repaired(ushort logged, uint pid, PokemonMetadataService metadata)
        {
            ushort species = Correct(logged);
            if (species == logged)
            {
                return null;
            }
            byte gender = metadata.GetGender(pid, species);
            return (species, gender, metadata.GetFormCode(species, gender, 0), metadata.GetPokemonMetadata(species).PokemonName);
        }

        internal static Expression<Func<PersistPokemonDataDao, bool>> EncountersToRepair(DateTime cutoffUtc) =>
            e => e.Game == GameFlavor.RS && e.Timestamp < cutoffUtc && Moved.Contains(e.Species);

        // A catch has no time of its own: it takes the latest RS encounter row of its game file and PID, and is repaired
        // only when that row is before the cut-off. Null time: no such row, so the catch is listed and left alone.
        internal static List<(CaughtPokemon Catch, DateTime? EncounterUtc, bool Repair)> CatchesToRepair(
            IEnumerable<CaughtPokemon> rsCatches, IEnumerable<(string GameFileName, int PID, DateTime Timestamp)> rsEncounters, DateTime cutoffUtc)
        {
            var latest = rsEncounters
                .GroupBy(e => (e.GameFileName, e.PID))
                .ToDictionary(g => g.Key, g => g.Max(e => e.Timestamp));
            return rsCatches
                .Where(c => c.Game == GameFlavor.RS && Moved.Contains((short)c.Pokemon.Species))
                .Select(c =>
                {
                    DateTime? at = latest.TryGetValue((c.GameFileName, (int)c.Pokemon.PID), out var t) ? t : null;
                    return (c, at, at < cutoffUtc);
                })
                .ToList();
        }

        public static async Task RunAsync(IConfiguration config, DateTimeOffset cutoff, bool apply)
        {
            DateTime cutoffUtc = cutoff.UtcDateTime;
            Console.WriteLine($"Cut-off: {cutoff.ToLocalTime():yyyy-MM-dd HH:mm:ss} local, {cutoffUtc:yyyy-MM-dd HH:mm:ss} UTC");

            var settings = config.GetSection("ApplicationSettings").Get<ApplicationSettings>()!;
            using var mongo = new MongoDbConnection(Options.Create(settings));
            var metadata = new PokemonMetadataService(new MongoDbMetadataDao(mongo));
            await metadata.InitAsync();
            var repairs = mongo.GetDatabase().GetCollection<BsonDocument>("Repairs");
            var caught = mongo.GetDatabase().GetCollection<CaughtPokemon>("CaughtPokemon");
            await using var db = new PokemonDbContext(new DbContextOptionsBuilder<PokemonDbContext>()
                .UseNpgsql(config.GetConnectionString("DefaultConnection"))
                .UseTimescaleDb()
                .Options);

            var marker = await repairs.Find(new BsonDocument("_id", MarkerId)).FirstOrDefaultAsync();
            if (marker is not null)
            {
                PrintAlreadyApplied(marker);
                return;
            }

            if (apply)
            {
                Console.WriteLine("Back up both databases first: docs/guide/06-your-data.md, \"Back up your data\".");
            }
            Console.WriteLine($"Fields {(apply ? "rewritten" : "it would rewrite")}: encounters {string.Join(", ", Fields)}; "
                + $"CaughtPokemon {string.Join(", ", Fields.Select(f => "Pokemon." + f))}");

            var perSpecies = await db.Encounters.Where(EncountersToRepair(cutoffUtc))
                .GroupBy(e => e.Species)
                .Select(g => new { Species = g.Key, Rows = g.Count() })
                .OrderBy(g => g.Species)
                .ToListAsync();
            int after = await db.Encounters.CountAsync(e => e.Game == GameFlavor.RS && e.Timestamp >= cutoffUtc);

            var rsCatches = await caught.Find(c => c.Game == GameFlavor.RS).ToListAsync();
            var pids = rsCatches.Select(c => (int)c.Pokemon.PID).Distinct().ToList();
            var catchEncounters = (await db.Encounters
                    .Where(e => e.Game == GameFlavor.RS && pids.Contains(e.PID))
                    .Select(e => new { e.GameFileName, e.PID, e.Timestamp })
                    .ToListAsync())
                .Select(e => (e.GameFileName, e.PID, e.Timestamp));
            var catches = CatchesToRepair(rsCatches, catchEncounters, cutoffUtc);

            if (apply)
            {
                try
                {
                    await repairs.InsertOneAsync(new BsonDocument
                    {
                        { "_id", MarkerId },
                        { "AppliedUtc", DateTime.UtcNow },
                        { "CutOffUtc", cutoffUtc },
                    });
                }
                catch (MongoWriteException e) when (e.WriteError.Category == ServerErrorCategory.DuplicateKey)
                {
                    PrintAlreadyApplied(await repairs.Find(new BsonDocument("_id", MarkerId)).FirstAsync());
                    return;
                }
                // Everything after the marker is left to throw: the guide's recovery is restore, delete the marker, run again.
                foreach (var row in await db.Encounters.Where(EncountersToRepair(cutoffUtc)).ToListAsync())
                {
                    var r = Repaired((ushort)row.Species, (uint)row.PID, metadata)!.Value;
                    row.Species = (short)r.Species;
                    row.Gender = r.Gender;
                    row.FormCode = r.FormCode;
                    row.Name = r.Name;
                }
                await db.SaveChangesAsync();
                foreach (var c in catches.Where(c => c.Repair))
                {
                    var r = Repaired(c.Catch.Pokemon.Species, c.Catch.Pokemon.PID, metadata)!.Value;
                    await caught.UpdateOneAsync(x => x.Id == c.Catch.Id, Builders<CaughtPokemon>.Update
                        .Set(x => x.Pokemon.Species, r.Species)
                        .Set(x => x.Pokemon.Gender, r.Gender)
                        .Set(x => x.Pokemon.FormCode, r.FormCode)
                        .Set(x => x.Pokemon.Name, r.Name));
                }
            }

            string verb = apply ? "changed" : "to change";
            Console.WriteLine($"Encounters ({verb}):");
            foreach (var g in perSpecies)
            {
                ushort to = Correct((ushort)g.Species);
                Console.WriteLine($"  {Name(metadata, g.Species)} (#{g.Species}) -> {Name(metadata, to)} (#{to}): {g.Rows} rows");
            }
            Console.WriteLine($"  Total: {perSpecies.Sum(g => g.Rows)} rows");
            Console.WriteLine($"RS rows at or after the cut-off, left as they are: {after}");
            Console.WriteLine($"Caught Pokemon ({verb}):");
            foreach (var (c, at, repair) in catches)
            {
                ushort from = c.Pokemon.Species;
                ushort to = Correct(from);
                string when = at is null ? "no encounter row, not changed"
                    : repair ? $"encountered {at:yyyy-MM-dd HH:mm:ss} UTC"
                    : $"encountered {at:yyyy-MM-dd HH:mm:ss} UTC, after the cut-off, not changed";
                Console.WriteLine($"  {Name(metadata, from)} (#{from}) -> {Name(metadata, to)} (#{to}), {c.GameFileName}, PID {c.Pokemon.PID:X8}: {when}");
            }
            Console.WriteLine($"  Total: {catches.Count(c => c.Repair)} {verb}, {catches.Count(c => !c.Repair)} not changed");
        }

        private static string Name(PokemonMetadataService metadata, int species) => metadata.GetPokemonMetadata(species).PokemonName;

        private static void PrintAlreadyApplied(BsonDocument marker)
        {
            Console.Error.WriteLine($"Already applied on {marker["AppliedUtc"].ToUniversalTime():yyyy-MM-dd HH:mm:ss} UTC "
                + $"with cut-off {marker["CutOffUtc"].ToUniversalTime():yyyy-MM-dd HH:mm:ss} UTC; nothing done.");
            Environment.ExitCode = 1;
        }
    }
}
