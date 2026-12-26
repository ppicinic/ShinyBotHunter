using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class CaughtResyncTests
    {
        private const string File = "Hero.sav";
        private const uint Pid = 0x0B77E3A9;

        private static PokemonData Pokemon(ushort species, string name, uint pid = Pid, byte gender = 1) => new()
        {
            PID = pid,
            Species = species,
            Name = name,
            FormCode = name.ToLowerInvariant(),
            FormIndex = species * 10,
            Gender = gender,
            Level = 30,
            IVs = 5,
            Nickname = "SEEN"
        };

        private static PokemonData Weedle => Pokemon(13, "Weedle");
        private static PokemonData Kakuna => Pokemon(14, "Kakuna");
        private static PokemonData Beedrill => Pokemon(15, "Beedrill");
        private static PokemonData Nincada => Pokemon(290, "Nincada");
        private static PokemonData Ninjask => Pokemon(291, "Ninjask");
        private static PokemonData Shedinja => Pokemon(292, "Shedinja", gender: 0);

        private static CaughtPokemon Record(PokemonData pokemon, string? file = File, string milestone = "Route 116") => new()
        {
            Pokemon = pokemon,
            Game = GameFlavor.HGSS,
            Id = Guid.NewGuid(),
            Phase = milestone,
            GameFileName = file!
        };

        private static CaughtPokemon Caught(PokemonData pokemon)
        {
            (pokemon.Level, pokemon.IVs, pokemon.Nickname) = (7, 0x3FFFFFFF, "CAUGHT");
            return Record(pokemon);
        }

        private static (ResyncDraft Draft, List<CaughtPokemon> Records) Draft(IEnumerable<CaughtPokemon> caught, params PokemonData[] seen)
            => CaughtResync.Draft(GameFlavor.HGSS, File, caught, seen);

        private static void AssertDraft(ResyncDraft draft, ResyncChange[] changes, int matching, int notFound)
        {
            Assert.Equal(changes, draft.Changes);
            Assert.Equal((matching, notFound, false), (draft.Matching, draft.NotFound, draft.Stored));
        }

        [Fact]
        public void Draft_OneStep_AndTwoSteps()
        {
            foreach (var seen in new[] { Kakuna, Beedrill })
            {
                seen.Gender = 2;
                var caught = Caught(Weedle);

                var (draft, records) = Draft([caught], seen);

                AssertDraft(draft, [new("Weedle", seen.Name, null, "Route 116", "0B77E3A9")], 0, 0);
                var record = Assert.Single(records);
                Assert.Equal((seen.Species, seen.Name, seen.FormCode, seen.FormIndex, seen.Gender),
                    (record.Pokemon.Species, record.Pokemon.Name, record.Pokemon.FormCode, record.Pokemon.FormIndex, record.Pokemon.Gender));
                Assert.Equal((Pid, (byte)7, 0x3FFFFFFFu, "CAUGHT"), (record.Pokemon.PID, record.Pokemon.Level, record.Pokemon.IVs, record.Pokemon.Nickname));
                Assert.Equal((caught.Id, caught.Phase, caught.Game, File), (record.Id, record.Phase, record.Game, record.GameFileName));
                Assert.Same(caught.Pokemon, record.Original);
                Assert.Equal((13, "Weedle", 1), (caught.Pokemon.Species, caught.Pokemon.Name, caught.Pokemon.Gender));
            }
        }

        [Fact]
        public void Draft_Branch_KirliaToGallade()
        {
            var caught = Record(Pokemon(281, "Kirlia"));
            var gallade = Pokemon(475, "Gallade");

            var hgss = CaughtResync.Draft(GameFlavor.HGSS, File, [caught], [gallade]);
            var rs = CaughtResync.Draft(GameFlavor.RS, File, [caught], [gallade]);

            AssertDraft(hgss.Draft, [new("Kirlia", "Gallade", null, "Route 116", "0B77E3A9")], 0, 0);
            AssertDraft(rs.Draft, [], 0, 1);
        }

        [Fact]
        public void Draft_Azurill_TakesTheGenderSeen()
        {
            var (_, records) = Draft([Record(Pokemon(298, "Azurill", gender: 2))], Pokemon(183, "Marill", gender: 1));

            var record = Assert.Single(records);
            Assert.Equal((1, 2), (record.Pokemon.Gender, record.Original!.Gender));
        }

        [Fact]
        public void Draft_NotALaterEvolution_IsLeftAlone()
        {
            var (draft, records) = Draft([Record(Kakuna)], Weedle, Pokemon(41, "Zubat"));

            AssertDraft(draft, [], 0, 1);
            Assert.Empty(records);
        }

        [Fact]
        public void Draft_AnotherFilesRecord_IsNotInIt()
        {
            var (draft, records) = Draft([Record(Weedle, "Other.sav"), Record(Weedle, null)], Kakuna);

            AssertDraft(draft, [], 0, 0);
            Assert.Empty(records);
        }

        [Fact]
        public void Draft_NotFound_IsCounted()
        {
            var (draft, _) = Draft([Record(Weedle), Record(Pokemon(41, "Zubat", pid: 5))], Pokemon(14, "Kakuna", pid: 6));

            AssertDraft(draft, [], 0, 2);
        }

        [Fact]
        public void Draft_SameSpecies_AlreadyMatches()
        {
            var egg = Pokemon(175, "Togepi", pid: 5);
            egg.IVs |= 1u << 30;

            var (draft, _) = Draft([Record(Weedle), Record(Pokemon(175, "Togepi", pid: 5))], Weedle, egg);

            AssertDraft(draft, [], 2, 0);
        }

        [Fact]
        public void Draft_Nincada_BothHalves()
        {
            var caught = Caught(Nincada);

            var (draft, records) = Draft([caught], Shedinja, Ninjask);

            AssertDraft(draft, [new("Nincada", "Ninjask", null, "Route 116", "0B77E3A9"), new(null, "Shedinja", "Nincada", "Route 116", "0B77E3A9")], 0, 0);
            Assert.Equal(caught.Id, records[0].Id);
            Assert.NotEqual(caught.Id, records[1].Id);
            Assert.Equal((292, "Shedinja", 0, 7, "CAUGHT"),
                (records[1].Pokemon.Species, records[1].Pokemon.Name, records[1].Pokemon.Gender, records[1].Pokemon.Level, records[1].Pokemon.Nickname));
            Assert.Equal(("Route 116", File, true), (records[1].Phase, records[1].GameFileName, records[1].IsExtraShedinja));
            Assert.All(records, r => Assert.Same(caught.Pokemon, r.Original));
        }

        [Fact]
        public void Draft_ShedinjaAlone()
        {
            var (draft, records) = Draft([Record(Nincada)], Shedinja);

            AssertDraft(draft, [new(null, "Shedinja", "Nincada", "Route 116", "0B77E3A9")], 0, 1);
            Assert.Single(records);
        }

        [Fact]
        public void Draft_ShedinjaSeenAfterTheNinjaskWasStored()
        {
            var ninjask = Assert.Single(Draft([Record(Nincada)], Ninjask).Records);

            var (draft, records) = Draft([ninjask], Ninjask, Shedinja);

            AssertDraft(draft, [new(null, "Shedinja", "Nincada", "Route 116", "0B77E3A9")], 1, 0);
            Assert.Equal("Nincada", Assert.Single(records).Original!.Name);
        }

        [Fact]
        public void Draft_TwoNincadaRecords_OneShedinja()
        {
            var (draft, _) = Draft([Record(Nincada), Record(Nincada)], Ninjask, Shedinja);

            Assert.Equal(["Ninjask", "Shedinja", "Ninjask"], draft.Changes.Select(c => c.To));
        }

        [Fact]
        public void Draft_SecondResync_ChangesNothing()
        {
            var weedle = Pokemon(13, "Weedle", pid: 5);
            var kakuna = Pokemon(14, "Kakuna", pid: 5);
            var first = Draft([Record(Nincada), Record(weedle)], Ninjask, Shedinja, kakuna).Records;

            var (draft, records) = Draft(first, Ninjask, Shedinja, kakuna);

            Assert.Equal(3, first.Count);
            AssertDraft(draft, [], 3, 0);
            Assert.Empty(records);
        }

        [Fact]
        public void Draft_SecondEvolution_KeepsTheFirstOriginal()
        {
            var first = Assert.Single(Draft([Record(Weedle)], Kakuna).Records);

            var (draft, records) = Draft([first], Beedrill);

            AssertDraft(draft, [new("Kakuna", "Beedrill", "Weedle", "Route 116", "0B77E3A9")], 0, 0);
            Assert.Equal("Weedle", Assert.Single(records).Original!.Name);
        }

        [Fact]
        public async Task Store_FailsHalfway_KeepsWhatWasStored()
        {
            var records = Draft([Record(Nincada), Record(Weedle, milestone: "Route 117")], Ninjask, Shedinja, Kakuna).Records;
            List<CaughtPokemon>? kept = null;

            await Assert.ThrowsAsync<IOException>(() => PokemonPersistenceService.StoreResyncAsync(records,
                r => r == records[1] ? Task.FromException(new IOException("no database")) : Task.CompletedTask,
                stored => { kept = stored; return Task.CompletedTask; }));

            Assert.Equal(3, records.Count);
            Assert.Equal([records[0]], kept);
        }
    }
}
