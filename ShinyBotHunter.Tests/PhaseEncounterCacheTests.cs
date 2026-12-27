using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class PhaseEncounterCacheTests
    {
        // A default PokemonData has ShinyValue 0 and reads as shiny; TID 100 keeps ShinyValue at 100.
        private static PersistPokemonData Encounter(string milestone, string gameFileName, bool shiny) => new()
        {
            PokemonData = shiny ? new PokemonData() { FormCode = "a", Species = 1 } : new PokemonData() { FormCode = "a", Species = 1, TID = 100 },
            Game = GameFlavor.HGSS,
            Phase = milestone,
            GameFileName = gameFileName
        };

        private static GameEncounterCache Build(List<ProgressRow> progress, params PersistPokemonData[] keys)
        {
            var cache = PokemonPersistenceService.BuildGameCache(new List<CountRow>(), progress, new List<CaughtPokemon>());
            PokemonPersistenceService.EnsureKeys(cache, new CacheLoadRequest(keys.ToList()));
            return cache;
        }

        [Fact]
        public void Increment_Shiny_AddsOneAndHoldsBothCounts()
        {
            var shiny = Encounter("P1", "F1", true);
            var cache = Build(new List<ProgressRow> { new("P1", "F1", 1233, false), new("P1", null, 1233, false) }, shiny);

            cache.Increment(shiny, 1);

            Assert.Equal(1234, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(1234, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.True(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Release());
            Assert.True(cache.PhaseEncounterCache["P1"].Release());
        }

        [Fact]
        public void Increment_AfterShiny_StartsNewPhaseAtOne()
        {
            var shiny = Encounter("P1", "F1", true);
            var cache = Build(new List<ProgressRow> { new("P1", "F1", 1233, false), new("P1", null, 1233, false) }, shiny);

            cache.Increment(shiny, 1);
            cache.Increment(Encounter("P1", "F1", false), 2);

            Assert.Equal(1, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(1, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.False(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Release());
            Assert.False(cache.PhaseEncounterCache["P1"].Release());
        }

        [Fact]
        public void Increment_ShinyOnHeldCount_HoldsAgainAtOne()
        {
            var shiny = Encounter("P1", "F1", true);
            var cache = Build(new List<ProgressRow>(), shiny);

            cache.Increment(shiny, 1);
            cache.Increment(shiny, 2);

            var phase = cache.GameLevelCache["F1"].PhaseEncounterCache["P1"];
            Assert.Equal(1, phase.PhaseCount);
            Assert.True(phase.Release());
            Assert.Equal(0, phase.PhaseCount);
        }

        [Fact]
        public void ReleaseHeld_HeldOnAnyMilestone_GoesToZero()
        {
            var shinyP1 = Encounter("P1", "F1", true);
            var shinyP2 = Encounter("P2", "F1", true);
            var cache = Build(new List<ProgressRow> { new("P1", "F1", 40, false), new("P1", null, 40, false) }, shinyP1, shinyP2);
            cache.Increment(shinyP1, 1);
            cache.Increment(shinyP2, 2);

            var released = cache.ReleaseHeld("F1");

            Assert.Equal(new[] { "P1", "P2" }, released.Order());
            Assert.Equal(0, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(0, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(0, cache.GameLevelCache["F1"].PhaseEncounterCache["P2"].PhaseCount);
            Assert.Equal(0, cache.PhaseEncounterCache["P2"].PhaseCount);

            cache.Increment(Encounter("P1", "F1", false), 3);

            Assert.Equal(1, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(1, cache.PhaseEncounterCache["P1"].PhaseCount);
        }

        [Fact]
        public void ReleaseHeld_NotHeld_LeavesCount()
        {
            var cache = Build(new List<ProgressRow> { new("P1", "F1", 500, false), new("P1", null, 500, false) }, Encounter("P1", "F1", false));

            var released = cache.ReleaseHeld("F1");

            Assert.Empty(released);
            Assert.Equal(500, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(500, cache.PhaseEncounterCache["P1"].PhaseCount);
        }

        [Fact]
        public void ReleaseHeld_FileWithNoNode_ReleasesNothing()
        {
            var cache = Build(new List<ProgressRow> { new("P1", "F1", 500, true), new("P1", null, 500, true) }, Encounter("P1", "F1", true));

            Assert.Empty(cache.ReleaseHeld("F9"));
            Assert.Equal(500, cache.PhaseEncounterCache["P1"].PhaseCount);
        }

        [Fact]
        public void TwoFiles_AllFilesCount_ReleasedByOtherFilesEncounter()
        {
            var shinyF1 = Encounter("P1", "F1", true);
            var encounterF2 = Encounter("P1", "F2", false);
            var cache = Build(new List<ProgressRow> { new("P1", "F1", 9, false), new("P1", "F2", 20, false), new("P1", null, 29, false) }, shinyF1, encounterF2);
            cache.Increment(shinyF1, 1);

            cache.Increment(encounterF2, 2);

            Assert.Equal(1, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(10, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(21, cache.GameLevelCache["F2"].PhaseEncounterCache["P1"].PhaseCount);

            Assert.Equal(new[] { "P1" }, cache.ReleaseHeld("F1"));

            Assert.Equal(0, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(1, cache.PhaseEncounterCache["P1"].PhaseCount);
        }

        [Fact]
        public void TwoFiles_AllFilesCount_ReleasedByFindersPress()
        {
            var shinyF1 = Encounter("P1", "F1", true);
            var cache = Build(new List<ProgressRow> { new("P1", "F1", 9, false), new("P1", "F2", 20, false), new("P1", null, 29, false) }, shinyF1);
            cache.Increment(shinyF1, 1);

            Assert.Empty(cache.ReleaseHeld("F2"));
            Assert.Equal(30, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(20, cache.GameLevelCache["F2"].PhaseEncounterCache["P1"].PhaseCount);

            Assert.Equal(new[] { "P1" }, cache.ReleaseHeld("F1"));

            Assert.Equal(0, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(0, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(20, cache.GameLevelCache["F2"].PhaseEncounterCache["P1"].PhaseCount);
        }

        [Fact]
        public void Increment_Shiny_WaitsOnFileAndAllFilesCounts()
        {
            var shiny = Encounter("P1", "F1", true);
            var cache = Build(new List<ProgressRow>(), shiny);

            cache.Increment(shiny, 1);

            Assert.Equal(new[] { "a", "#1" }, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Waiting);
            Assert.Equal(new[] { "a", "#1" }, cache.PhaseEncounterCache["P1"].Waiting);
        }

        [Fact]
        public void Increment_FemaleShiny_WaitsOnItsGenderKeyToo()
        {
            var shiny = Encounter("P1", "F1", true);
            shiny.PokemonData.Gender = 2;
            var cache = Build(new List<ProgressRow>(), shiny);

            cache.Increment(shiny, 1);

            Assert.Equal(new[] { "a", "#1", "#1;f" }, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Waiting);
            Assert.Equal(new[] { "a", "#1", "#1;f" }, cache.PhaseEncounterCache["P1"].Waiting);
        }

        [Fact]
        public void Increment_NextEncounter_EndsTheWait()
        {
            var shiny = Encounter("P1", "F1", true);
            var cache = Build(new List<ProgressRow>(), shiny);
            cache.Increment(shiny, 1);

            cache.Increment(Encounter("P1", "F1", false), 2);

            Assert.Empty(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Waiting);
            Assert.Empty(cache.PhaseEncounterCache["P1"].Waiting);
        }

        [Fact]
        public void IncrementCaught_EndsTheWaitOnBothCounts()
        {
            var shiny = Encounter("P1", "F1", true);
            var cache = Build(new List<ProgressRow>(), shiny);
            cache.Increment(shiny, 1);
            var caught = new CaughtPokemon() { Pokemon = shiny.PokemonData, Game = GameFlavor.HGSS, Phase = "P1", GameFileName = "F1" };

            cache.Increment(caught, shiny);

            Assert.Empty(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Waiting);
            Assert.Empty(cache.PhaseEncounterCache["P1"].Waiting);
            Assert.Equal(1, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PokemonEncounterCache["a"].ShiniesCaught);
        }

        [Fact]
        public void EndWait_Waiting_EndsBothAndSaysSo()
        {
            var shiny = Encounter("P1", "F1", true);
            var cache = Build(new List<ProgressRow>(), shiny);
            cache.Increment(shiny, 1);

            Assert.True(cache.EndWait("F1", "P1"));

            Assert.Empty(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Waiting);
            Assert.Empty(cache.PhaseEncounterCache["P1"].Waiting);
            Assert.False(cache.EndWait("F1", "P1"));
        }

        [Fact]
        public void EndWait_FileWithNoNode_EndsNothing()
        {
            var cache = Build(new List<ProgressRow>(), Encounter("P1", "F1", false));

            Assert.False(cache.EndWait("F9", "P1"));
        }

        [Fact]
        public void ReleaseHeld_LeavesTheWait()
        {
            var shiny = Encounter("P1", "F1", true);
            var cache = Build(new List<ProgressRow>(), shiny);
            cache.Increment(shiny, 1);

            cache.ReleaseHeld("F1");

            Assert.Equal(0, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(0, cache.PhaseEncounterCache["P1"].PhaseCount);
            Assert.Equal(new[] { "a", "#1" }, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Waiting);
            Assert.Equal(new[] { "a", "#1" }, cache.PhaseEncounterCache["P1"].Waiting);
        }

        [Fact]
        public void TwoFiles_AllFilesWait_EndedByOtherFilesEncounter()
        {
            var shinyF1 = Encounter("P1", "F1", true);
            var encounterF2 = Encounter("P1", "F2", false);
            var cache = Build(new List<ProgressRow>(), shinyF1, encounterF2);
            cache.Increment(shinyF1, 1);

            cache.Increment(encounterF2, 2);

            Assert.Empty(cache.PhaseEncounterCache["P1"].Waiting);
            Assert.Equal(new[] { "a", "#1" }, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Waiting);
        }

        [Fact]
        public void TwoFiles_AllFilesWait_NotEndedByACheckOnAFileWithNothingWaiting()
        {
            var shinyF1 = Encounter("P1", "F1", true);
            var cache = Build(new List<ProgressRow>(), shinyF1, Encounter("P1", "F2", false));
            cache.Increment(shinyF1, 1);

            Assert.False(cache.EndWait("F2", "P1"));
            Assert.Equal(new[] { "a", "#1" }, cache.PhaseEncounterCache["P1"].Waiting);
            Assert.Equal(new[] { "a", "#1" }, cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Waiting);

            Assert.True(cache.EndWait("F1", "P1"));
            Assert.Empty(cache.PhaseEncounterCache["P1"].Waiting);
            Assert.Empty(cache.GameLevelCache["F1"].PhaseEncounterCache["P1"].Waiting);
        }
    }
}
