using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Persistence.PostgreSQL;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class GameEncounterCacheBuilderTests
    {
        private static void AssertCounts(PokemonCounts counts, long encounters, long shinyEncounters, long shiniesCaught)
        {
            Assert.Equal(encounters, counts.Encounters);
            Assert.Equal(shinyEncounters, counts.ShinyEncounters);
            Assert.Equal(shiniesCaught, counts.ShiniesCaught);
        }

        [Fact]
        public void BuildGameCache_SumsEveryNodeFromRows()
        {
            var counts = new List<CountRow>
            {
                new("P1", "F1", "a", 1, 0, 10, 1),
                new("P1", "F1", "b", 2, 0, 20, 0),
                new("P1", "F2", "a", 1, 0, 30, 0),
                new("P2", "F1", "c", 3, 0, 40, 0),
                new("P2", "F2", "b", 2, 0, 50, 0),
                new("P2", "F2", "c", 3, 0, 60, 0),
            };
            var caughtF1 = new CaughtPokemon() { Pokemon = new PokemonData() { FormCode = "a", Species = 1 }, Game = GameFlavor.HGSS, Phase = "P1", GameFileName = "F1" };
            var caughtF2 = new CaughtPokemon() { Pokemon = new PokemonData() { FormCode = "c", Species = 3 }, Game = GameFlavor.HGSS, Phase = "P2", GameFileName = "F2" };

            var cache = PokemonPersistenceService.BuildGameCache(counts, new List<ProgressRow>(), new List<CaughtPokemon> { caughtF1, caughtF2 });

            // game: 10+20+30+40+50+60 = 210, one shiny (row 1), two caught
            AssertCounts(cache.AllPokemonCounts, 210, 1, 2);
            AssertCounts(cache.PokemonEncounterCache["a"], 40, 1, 1);
            AssertCounts(cache.PokemonEncounterCache["b"], 70, 0, 0);
            AssertCounts(cache.PokemonEncounterCache["c"], 100, 0, 1);
            AssertCounts(cache.PokemonEncounterCache["#1"], 40, 1, 1);
            AssertCounts(cache.PokemonEncounterCache["#3"], 100, 0, 1);
            // phase: P1 = 10+20+30, P2 = 40+50+60
            AssertCounts(cache.PhaseEncounterCache["P1"].AllPokemonCounts, 60, 1, 1);
            AssertCounts(cache.PhaseEncounterCache["P1"].PokemonEncounterCache["a"], 40, 1, 1);
            AssertCounts(cache.PhaseEncounterCache["P1"].PokemonEncounterCache["b"], 20, 0, 0);
            AssertCounts(cache.PhaseEncounterCache["P2"].AllPokemonCounts, 150, 0, 1);
            AssertCounts(cache.PhaseEncounterCache["P2"].PokemonEncounterCache["c"], 100, 0, 1);
            // file: F1 = 10+20+40, F2 = 30+50+60
            AssertCounts(cache.GameLevelCache["F1"].AllPokemonCounts, 70, 1, 1);
            AssertCounts(cache.GameLevelCache["F1"].PokemonEncounterCache["a"], 10, 1, 1);
            AssertCounts(cache.GameLevelCache["F1"].PokemonEncounterCache["c"], 40, 0, 0);
            AssertCounts(cache.GameLevelCache["F2"].AllPokemonCounts, 140, 0, 1);
            AssertCounts(cache.GameLevelCache["F2"].PokemonEncounterCache["c"], 60, 0, 1);
            // file and phase: F1/P1 = 10+20, F2/P1 = 30, F2/P2 = 50+60
            AssertCounts(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].AllPokemonCounts, 30, 1, 1);
            AssertCounts(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PokemonEncounterCache["a"], 10, 1, 1);
            AssertCounts(cache.GameLevelCache["F2"].PhaseEncounterCache["P1"].AllPokemonCounts, 30, 0, 0);
            AssertCounts(cache.GameLevelCache["F2"].PhaseEncounterCache["P2"].AllPokemonCounts, 110, 0, 1);
            AssertCounts(cache.GameLevelCache["F2"].PhaseEncounterCache["P2"].PokemonEncounterCache["c"], 60, 0, 1);

            Assert.Equal(2, cache.CaughtPokemon.Count);
            Assert.Equal(caughtF1, Assert.Single(cache.GameLevelCache["F1"].CaughtPokemon));
            Assert.Equal(caughtF2, Assert.Single(cache.GameLevelCache["F2"].CaughtPokemon));
        }

        [Fact]
        public void BuildGameCache_CaughtWithoutGameFileName_CountsForGameAndPhaseOnly()
        {
            // Documents written before 2026-05-01 have no GameFileName and load with it null.
            var legacy = new CaughtPokemon() { Pokemon = new PokemonData() { FormCode = "a", Species = 1 }, Game = GameFlavor.HGSS, Phase = "P1", GameFileName = null! };
            var empty = new CaughtPokemon() { Pokemon = new PokemonData() { FormCode = "a", Species = 1 }, Game = GameFlavor.HGSS, Phase = "P1", GameFileName = "" };
            var withFile = new CaughtPokemon() { Pokemon = new PokemonData() { FormCode = "a", Species = 1 }, Game = GameFlavor.HGSS, Phase = "P1", GameFileName = "F1" };

            var cache = PokemonPersistenceService.BuildGameCache(
                new List<CountRow> { new("P1", "F1", "a", 1, 0, 10, 0) },
                new List<ProgressRow>(),
                new List<CaughtPokemon> { legacy, empty, withFile });

            // game and phase: all three catches; file F1: only its own
            AssertCounts(cache.AllPokemonCounts, 10, 0, 3);
            AssertCounts(cache.PokemonEncounterCache["a"], 10, 0, 3);
            AssertCounts(cache.PokemonEncounterCache["#1"], 10, 0, 3);
            AssertCounts(cache.PhaseEncounterCache["P1"].AllPokemonCounts, 10, 0, 3);
            AssertCounts(cache.PhaseEncounterCache["P1"].PokemonEncounterCache["a"], 10, 0, 3);
            Assert.Equal(3, cache.CaughtPokemon.Count);
            Assert.Equal(new[] { "F1" }, cache.GameLevelCache.Keys);
            AssertCounts(cache.GameLevelCache["F1"].AllPokemonCounts, 10, 0, 1);
            Assert.Equal(withFile, Assert.Single(cache.GameLevelCache["F1"].CaughtPokemon));
        }

        [Fact]
        public void EnsureKeys_MissingKey_CreatesZeroNodeThatTakesAnIncrement()
        {
            var cache = PokemonPersistenceService.BuildGameCache(
                new List<CountRow> { new("P1", "F1", "a", 1, 0, 10, 0) },
                new List<ProgressRow>(),
                new List<CaughtPokemon>());
            // TID 100 keeps ShinyValue at 100; a default PokemonData has ShinyValue 0 and reads as shiny.
            var encounter = new PersistPokemonData()
            {
                PokemonData = new PokemonData() { FormCode = "z", Species = 9, TID = 100 },
                Game = GameFlavor.HGSS,
                Phase = "P9",
                GameFileName = "F9"
            };

            PokemonPersistenceService.EnsureKeys(cache, new CacheLoadRequest(encounter));

            AssertCounts(cache.PokemonEncounterCache["z"], 0, 0, 0);
            AssertCounts(cache.PokemonEncounterCache["#9"], 0, 0, 0);
            AssertCounts(cache.PhaseEncounterCache["P9"].AllPokemonCounts, 0, 0, 0);
            AssertCounts(cache.PhaseEncounterCache["P9"].PokemonEncounterCache["z"], 0, 0, 0);
            AssertCounts(cache.GameLevelCache["F9"].AllPokemonCounts, 0, 0, 0);
            AssertCounts(cache.GameLevelCache["F9"].PokemonEncounterCache["z"], 0, 0, 0);
            AssertCounts(cache.GameLevelCache["F9"].PhaseEncounterCache["P9"].PokemonEncounterCache["#9"], 0, 0, 0);

            cache.Increment(encounter, 1);

            AssertCounts(cache.AllPokemonCounts, 11, 0, 0);
            AssertCounts(cache.PokemonEncounterCache["z"], 1, 0, 0);
            AssertCounts(cache.PokemonEncounterCache["#9"], 1, 0, 0);
            AssertCounts(cache.PhaseEncounterCache["P9"].AllPokemonCounts, 1, 0, 0);
            AssertCounts(cache.PhaseEncounterCache["P9"].PokemonEncounterCache["z"], 1, 0, 0);
            Assert.Equal(1, cache.PhaseEncounterCache["P9"].PhaseCount);
            AssertCounts(cache.GameLevelCache["F9"].AllPokemonCounts, 1, 0, 0);
            AssertCounts(cache.GameLevelCache["F9"].PokemonEncounterCache["z"], 1, 0, 0);
            AssertCounts(cache.GameLevelCache["F9"].PhaseEncounterCache["P9"].PokemonEncounterCache["#9"], 1, 0, 0);
            Assert.Equal(1, cache.GameLevelCache["F9"].PhaseEncounterCache["P9"].PhaseCount);
        }

        [Fact]
        public void Increment_RecordsTheEncounterInAnEmptyLatestList()
        {
            var cache = PokemonPersistenceService.BuildGameCache(
                new List<CountRow> { new("P1", "F1", "a", 1, 0, 10, 0) },
                new List<ProgressRow>(),
                new List<CaughtPokemon>());
            Assert.Empty(cache.LatestEncounters);
            var encounter = new PersistPokemonData()
            {
                PokemonData = new PokemonData() { FormCode = "z", Species = 9, TID = 100 },
                Game = GameFlavor.HGSS,
                Phase = "P9",
                GameFileName = "F9"
            };
            PokemonPersistenceService.EnsureKeys(cache, new CacheLoadRequest(encounter));

            cache.Increment(encounter, 42);

            RecentEncounter recent = Assert.Single(cache.LatestEncounters);
            Assert.Equal(42, recent.Number);
            Assert.Same(encounter.PokemonData, recent.Pokemon);
        }

        [Fact]
        public void RecordInCache_TwoGameSetsInTurnGiveRisingNumbers()
        {
            // The constructor only stores its arguments; RecordInCache touches neither database.
            var service = new PokemonPersistenceService(null!, null!, NullLogger<PokemonPersistenceService>.Instance);
            PersistPokemonData Encounter(GameFlavor game) => new()
            {
                PokemonData = new PokemonData() { FormCode = "a", Species = 1, TID = 100 },
                Game = game,
                Phase = "P1",
                GameFileName = "F1"
            };
            GameEncounterCache Cache(GameFlavor game)
            {
                var cache = PokemonPersistenceService.BuildGameCache(new List<CountRow>(), new List<ProgressRow>(), new List<CaughtPokemon>());
                PokemonPersistenceService.EnsureKeys(cache, new CacheLoadRequest(Encounter(game)));
                return cache;
            }
            var hgss = Cache(GameFlavor.HGSS);
            var rs = Cache(GameFlavor.RS);

            service.RecordInCache(hgss, Encounter(GameFlavor.HGSS));
            service.RecordInCache(rs, Encounter(GameFlavor.RS));
            service.RecordInCache(hgss, Encounter(GameFlavor.HGSS));

            Assert.Equal(new long[] { 1, 3 }, hgss.LatestEncounters.Select(x => x.Number));
            Assert.Equal(new long[] { 2 }, rs.LatestEncounters.Select(x => x.Number));
        }

        [Fact]
        public void RecentEncounterHasTheSpecJsonNames()
        {
            JsonSerializerOptions options = new JsonHubProtocolOptions().PayloadSerializerOptions;

            JsonObject json = JsonSerializer.SerializeToNode(new RecentEncounter(7, new PokemonData()), options)!.AsObject();

            Assert.Equal(new[] { "number", "pokemon" }, json.Select(x => x.Key));
            Assert.Equal(7, json["number"]!.GetValue<long>());
        }

        [Theory]
        [InlineData(GameFlavor.HGSS, "HGSS")]
        [InlineData(GameFlavor.RS, "RS")]
        public void EncounterResponseNamesItsGameSet(GameFlavor game, string expected)
        {
            JsonSerializerOptions options = new JsonHubProtocolOptions().PayloadSerializerOptions;
            options.Converters.Add(new JsonStringEnumConverter());

            JsonObject json = JsonSerializer.SerializeToNode(new GameEncounterResponse() { Game = game }, options)!.AsObject();

            Assert.Equal(expected, (string?)json["game"]);
        }

        [Fact]
        public void Increment_IllegalShiny_CountsAsAnEncounterNotAShiny()
        {
            var cache = PokemonPersistenceService.BuildGameCache(
                new List<CountRow> { new("P1", "F1", "a", 1, 0, 10, 0) },
                new List<ProgressRow> { new("P1", null, 10, false), new("P1", "F1", 10, false) },
                new List<CaughtPokemon>());
            // A default PokemonData has ShinyValue 0: shiny by its bytes, but it failed the legality check.
            var encounter = new PersistPokemonData()
            {
                PokemonData = new PokemonData() { FormCode = "a", Species = 1 },
                Game = GameFlavor.RS,
                Phase = "P1",
                GameFileName = "F1",
                LegalityFailed = true
            };

            cache.Increment(encounter, 1);

            AssertCounts(cache.AllPokemonCounts, 11, 0, 0);
            AssertCounts(cache.PokemonEncounterCache["a"], 11, 0, 0);
            AssertCounts(cache.PhaseEncounterCache["P1"].AllPokemonCounts, 11, 0, 0);
            Assert.Equal(11, cache.PhaseEncounterCache["P1"].PhaseCount);
            AssertCounts(cache.GameLevelCache["F1"].AllPokemonCounts, 11, 0, 0);
            AssertCounts(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PokemonEncounterCache["a"], 11, 0, 0);
            Assert.Equal(11, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.False(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Release());
            var row = new PersistPokemonDataDao(encounter);
            Assert.False(row.IsShiny);
            Assert.Equal(0, row.ShinyValue);
        }

        [Fact]
        public void BuildGameCache_PlacesPhaseProgressAtPhaseAndFileLevel()
        {
            var counts = new List<CountRow>
            {
                new("P1", "F1", "a", 1, 0, 4, 1),
                new("P1", "F2", "a", 1, 0, 6, 1),
                new("P2", "F1", "b", 2, 0, 8, 0),
            };
            var progress = new List<ProgressRow>
            {
                new("P1", null, 5, false),
                new("P1", "F1", 2, false),
                new("P1", "F2", 3, false),
            };

            var cache = PokemonPersistenceService.BuildGameCache(counts, progress, new List<CaughtPokemon>());

            Assert.Equal(5, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(2, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(3, cache.GameLevelCache["F2"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(0, cache.PhaseEncounterCache["P2"].PhaseCount);
            Assert.Equal(0, cache.GameLevelCache["F1"].PhaseEncounterCache["P2"].PhaseCount);
        }

        [Fact]
        public void BuildGameCache_HeldRow_LoadsHeld()
        {
            var progress = new List<ProgressRow>
            {
                new("P1", "F1", 16, true),
                new("P1", null, 16, true),
                new("P2", "F1", 10, false),
            };
            var cache = PokemonPersistenceService.BuildGameCache(new List<CountRow>(), progress, new List<CaughtPokemon>());
            // TID 100 keeps ShinyValue at 100: not a shiny.
            PersistPokemonData Encounter(string milestone) => new()
            {
                PokemonData = new PokemonData() { FormCode = "a", Species = 1, TID = 100 },
                Game = GameFlavor.HGSS,
                Phase = milestone,
                GameFileName = "F1"
            };
            PokemonPersistenceService.EnsureKeys(cache, new CacheLoadRequest(new List<PersistPokemonData> { Encounter("P1"), Encounter("P2") }));

            Assert.Equal(16, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(16, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(10, cache.GameLevelCache["F1"].PhaseEncounterCache["P2"].PhaseCount);

            cache.Increment(Encounter("P1"), 1);
            cache.Increment(Encounter("P2"), 2);

            Assert.Equal(1, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(1, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(11, cache.GameLevelCache["F1"].PhaseEncounterCache["P2"].PhaseCount);
        }

        [Fact]
        public void BuildGameCache_HeldRow_LoadsNotWaiting()
        {
            var progress = new List<ProgressRow>
            {
                new("P1", "F1", 16, true),
                new("P1", null, 16, true),
            };

            var cache = PokemonPersistenceService.BuildGameCache(new List<CountRow>(), progress, new List<CaughtPokemon>());

            Assert.Equal(16, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(16, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.Empty(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Waiting);
            Assert.Empty(cache.PhaseEncounterCache["P1"].Waiting);
            Assert.False(cache.EndWait("F1", "P1"));
        }

        [Fact]
        public void BuildGameCache_SpeciesKeySumsFormsOfOneSpecies()
        {
            var counts = new List<CountRow>
            {
                new("P1", "F1", "201-a", 201, 0, 5, 1),
                new("P1", "F1", "201-b", 201, 0, 7, 0),
            };

            var cache = PokemonPersistenceService.BuildGameCache(counts, new List<ProgressRow>(), new List<CaughtPokemon>());

            // Species 201's key: 5+7 encounters, 1+0 shinies
            AssertCounts(cache.PokemonEncounterCache["#201"], 12, 1, 0);
            AssertCounts(cache.PokemonEncounterCache["201-a"], 5, 1, 0);
            AssertCounts(cache.PokemonEncounterCache["201-b"], 7, 0, 0);
            AssertCounts(cache.PhaseEncounterCache["P1"].PokemonEncounterCache["#201"], 12, 1, 0);
            AssertCounts(cache.PhaseEncounterCache["P1"].PokemonEncounterCache["201-a"], 5, 1, 0);
            AssertCounts(cache.PhaseEncounterCache["P1"].PokemonEncounterCache["201-b"], 7, 0, 0);
            AssertCounts(cache.GameLevelCache["F1"].PokemonEncounterCache["#201"], 12, 1, 0);
            AssertCounts(cache.GameLevelCache["F1"].PokemonEncounterCache["201-a"], 5, 1, 0);
            AssertCounts(cache.GameLevelCache["F1"].PokemonEncounterCache["201-b"], 7, 0, 0);
            AssertCounts(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PokemonEncounterCache["#201"], 12, 1, 0);
        }

        [Fact]
        public void BuildGameCache_GenderKeysSplitASpecies()
        {
            var counts = new List<CountRow>
            {
                new("P1", "F1", "zubat", 41, 1, 10, 1),
                new("P1", "F1", "zubat", 41, 2, 20, 2),
                new("P1", "F1", "combee", 415, 1, 7, 0),
                new("P1", "F1", "combee;f", 415, 2, 3, 1),
                new("P1", "F1", "voltorb", 100, 0, 5, 0),
            };
            var caught = new CaughtPokemon() { Pokemon = new PokemonData() { FormCode = "zubat", Species = 41, Gender = 2 }, Game = GameFlavor.HGSS, Phase = "P1", GameFileName = "F1" };

            var cache = PokemonPersistenceService.BuildGameCache(counts, new List<ProgressRow>(), new List<CaughtPokemon> { caught });

            var file = cache.GameLevelCache["F1"];
            AssertCounts(cache.AllPokemonCounts, 45, 4, 1);
            AssertCounts(cache.PhaseEncounterCache["P1"].AllPokemonCounts, 45, 4, 1);
            AssertCounts(file.AllPokemonCounts, 45, 4, 1);
            AssertCounts(file.PhaseEncounterCache["P1"].AllPokemonCounts, 45, 4, 1);
            foreach (var level in new[] { cache.PokemonEncounterCache, cache.PhaseEncounterCache["P1"].PokemonEncounterCache, file.PokemonEncounterCache, file.PhaseEncounterCache["P1"].PokemonEncounterCache })
            {
                AssertCounts(level["zubat"], 30, 3, 1);
                AssertCounts(level["#41"], 30, 3, 1);
                AssertCounts(level["#41;m"], 10, 1, 0);
                AssertCounts(level["#41;f"], 20, 2, 1);
                AssertCounts(level["combee"], 7, 0, 0);
                AssertCounts(level["combee;f"], 3, 1, 0);
                AssertCounts(level["#415"], 10, 1, 0);
                AssertCounts(level["#415;m"], 7, 0, 0);
                AssertCounts(level["#415;f"], 3, 1, 0);
                AssertCounts(level["#100"], 5, 0, 0);
                Assert.DoesNotContain("#100;m", level.Keys);
                Assert.DoesNotContain("#100;f", level.Keys);
            }
        }

        private static CaughtPokemon Record(PokemonData pokemon, PokemonData? original) => new()
        {
            Pokemon = pokemon,
            Original = original,
            Game = GameFlavor.HGSS,
            Id = Guid.NewGuid(),
            Phase = "P1",
            GameFileName = "F1"
        };

        private static PokemonData Pokemon(string name, ushort species, byte gender = 1)
            => new() { Name = name, FormCode = name.ToLowerInvariant(), Species = species, Gender = gender };

        [Fact]
        public void CaughtRecord_WithoutOriginal_StoredAsToday()
        {
            var document = Record(Pokemon("Weedle", 13), null).ToBsonDocument();

            Assert.Equal(["Game", "GameFileName", "Phase", "Pokemon", "_id"], document.Names.Order(StringComparer.Ordinal));
            var read = BsonSerializer.Deserialize<CaughtPokemon>(document);
            Assert.Null(read.Original);
            Assert.Same(read.Pokemon, read.AsCaught);
        }

        [Fact]
        public void CaughtRecord_WithOriginal_RoundTrips()
        {
            var read = BsonSerializer.Deserialize<CaughtPokemon>(Record(Pokemon("Marill", 183), Pokemon("Azurill", 298, gender: 2)).ToBsonDocument());

            Assert.Equal(("Marill", "marill", (ushort)183, (byte)1, true),
                (read.Pokemon.Name, read.Pokemon.FormCode, read.Pokemon.Species, read.Pokemon.Gender, read.Pokemon.IsShiny));
            Assert.Equal(("Azurill", "azurill", (ushort)298, (byte)2, true),
                (read.Original!.Name, read.Original.FormCode, read.Original.Species, read.Original.Gender, read.Original.IsShiny));
        }

        private static Dictionary<string, long>[] CaughtByKey(GameEncounterCache cache)
        {
            var file = cache.GameLevelCache["F1"];
            return new[] { cache.PokemonEncounterCache, cache.PhaseEncounterCache["P1"].PokemonEncounterCache, file.PokemonEncounterCache, file.PhaseEncounterCache["P1"].PokemonEncounterCache }
                .Select(level => level.Where(k => k.Value.ShiniesCaught > 0).ToDictionary(k => k.Key, k => k.Value.ShiniesCaught)).ToArray();
        }

        [Fact]
        public void BuildGameCache_ChangedRecord_CountsUnderWhatItWasCaughtAs()
        {
            var cache = PokemonPersistenceService.BuildGameCache([], [],
                [Record(Pokemon("Kakuna", 14), Pokemon("Weedle", 13)), Record(Pokemon("Marill", 183), Pokemon("Azurill", 298, gender: 2))]);

            var expected = new Dictionary<string, long> { ["weedle"] = 1, ["#13"] = 1, ["#13;m"] = 1, ["azurill"] = 1, ["#298"] = 1, ["#298;f"] = 1 };
            Assert.All(CaughtByKey(cache), level => Assert.Equal(expected, level));
        }

        [Fact]
        public void BuildGameCache_ExtraShedinja_IsNoCatch()
        {
            var ninjask = Record(Pokemon("Ninjask", 291), Pokemon("Nincada", 290));
            var shedinja = Record(Pokemon("Shedinja", 292, gender: 0), Pokemon("Nincada", 290));

            var cache = PokemonPersistenceService.BuildGameCache([], [], [ninjask, shedinja]);

            var file = cache.GameLevelCache["F1"];
            var expected = new Dictionary<string, long> { ["nincada"] = 1, ["#290"] = 1, ["#290;m"] = 1 };
            Assert.All(CaughtByKey(cache), level => Assert.Equal(expected, level));
            Assert.All(new[] { cache.AllPokemonCounts, cache.PhaseEncounterCache["P1"].AllPokemonCounts, file.AllPokemonCounts, file.PhaseEncounterCache["P1"].AllPokemonCounts },
                counts => AssertCounts(counts, 0, 0, 1));
            Assert.Equivalent(new[] { ninjask, shedinja }, cache.CaughtPokemon, strict: true);
            Assert.Equivalent(new[] { ninjask, shedinja }, file.CaughtPokemon, strict: true);
        }

        [Fact]
        public void ReplaceCaught_LeavesTheTotalsAlone()
        {
            var nincada = Record(Pokemon("Nincada", 290), null);
            var zubat = Record(Pokemon("Zubat", 41), null);
            var cache = PokemonPersistenceService.BuildGameCache([new("P1", "F1", "nincada", 290, 1, 10, 1)], [], [nincada, zubat]);
            var file = cache.GameLevelCache["F1"];
            var shiny = new PersistPokemonData() { PokemonData = Pokemon("Nincada", 290), Game = GameFlavor.HGSS, Phase = "P1", GameFileName = "F1" };
            cache.Increment(shiny, 1);
            string Totals() => JsonSerializer.Serialize(new object[] { cache.AllPokemonCounts, cache.PokemonEncounterCache, cache.PhaseEncounterCache,
                file.AllPokemonCounts, file.PokemonEncounterCache, file.PhaseEncounterCache });
            string before = Totals();
            var ninjask = Record(Pokemon("Ninjask", 291), nincada.Pokemon);
            ninjask.Id = nincada.Id;
            var shedinja = Record(Pokemon("Shedinja", 292, gender: 0), nincada.Pokemon);

            cache.ReplaceCaught([ninjask, shedinja]);
            file.ReplaceCaught([ninjask, shedinja]);

            Assert.All(new[] { cache.CaughtPokemon, file.CaughtPokemon }, bag => Assert.Equivalent(new[] { zubat, ninjask, shedinja }, bag, strict: true));
            Assert.Equal(before, Totals());
            Assert.Equal(["nincada", "#290", "#290;m"], file.PhaseEncounterCache["P1"].Waiting);
        }

        [Fact]
        public void Increment_CountsUnderTheGenderKey()
        {
            var cache = PokemonPersistenceService.BuildGameCache(new List<CountRow>(), new List<ProgressRow>(), new List<CaughtPokemon>());
            var encounter = new PersistPokemonData()
            {
                PokemonData = new PokemonData() { FormCode = "z", Species = 9, Gender = 2 },
                Game = GameFlavor.HGSS,
                Phase = "P9",
                GameFileName = "F9"
            };
            PokemonPersistenceService.EnsureKeys(cache, new CacheLoadRequest(encounter));

            cache.Increment(encounter, 1);
            cache.Increment(new CaughtPokemon() { Pokemon = encounter.PokemonData, Game = GameFlavor.HGSS, Phase = "P9", GameFileName = "F9" }, encounter);

            var file = cache.GameLevelCache["F9"];
            foreach (var level in new[] { cache.PokemonEncounterCache, cache.PhaseEncounterCache["P9"].PokemonEncounterCache, file.PokemonEncounterCache, file.PhaseEncounterCache["P9"].PokemonEncounterCache })
            {
                AssertCounts(level["#9;f"], 1, 1, 1);
                AssertCounts(level["#9"], 1, 1, 1);
                Assert.DoesNotContain("#9;m", level.Keys);
            }
        }
    }
}
