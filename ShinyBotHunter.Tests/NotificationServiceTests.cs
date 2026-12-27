using Microsoft.Extensions.Logging.Abstractions;
using PKHeX.Core;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class NotificationServiceTests
    {
        private const int Caterpie = 10, Weedle = 13, Kakuna = 14, Beedrill = 15, Pidgey = 16, Rattata = 19;
        private const string FileA = "HG-A", FileB = "HG-B";

        private static readonly PokemonMetadataService Metadata = CreateMetadata();

        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Hgss =
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"));

        private static PokemonMetadataService CreateMetadata()
        {
            var metadata = new PokemonMetadataService(null!);
            for (ushort id = 1; id <= 493; id++)
            {
                string name = SpeciesName.GetSpeciesName(id, (int)LanguageID.English);
                metadata.Seed(new PokemonMetadata { Id = id, PokemonName = name, PokeApiName = name.ToLowerInvariant(), HasFemaleForm = id == Rattata });
            }
            return metadata;
        }

        private static PhasePokemonInfo Row(int species, int amount, bool female = false, bool hidden = false) => new()
        {
            SpeciesId = species,
            Name = Metadata.GetPokemonMetadata(species).PokemonName,
            Amount = amount,
            FormCode = Metadata.GetFormCode((ushort)species, (byte)(female ? 2 : 0), 0),
            RequireSpecificForm = female,
            Hidden = hidden
        };

        private static PhaseInfo Phase(params PhasePokemonInfo[] rows) => new() { GameName = "HGSS", Name = "1", EvolutionsCover = true, Pokemon = [.. rows] };

        // TID 0, SID 0 and PID 0 give shiny value 0, so every catch made here is shiny.
        private static CaughtPokemon Caught(int species, string file, byte gender = 0) => new()
        {
            Pokemon = new PokemonData
            {
                Species = (ushort)species,
                Name = Metadata.GetPokemonMetadata(species).PokemonName,
                Gender = gender,
                FormCode = Metadata.GetFormCode((ushort)species, gender, 0)
            },
            Phase = "1",
            GameFileName = file
        };

        private static GameEncounterResponse Response(params CaughtPokemon[] caught) => new()
        {
            CaughtPokemons = caught,
            GameSpecificResponse = { [FileA] = new GameEncounterResponseBase { CaughtPokemons = caught.Where(c => c.GameFileName == FileA).ToArray() } }
        };

        [Fact]
        public void RowCounts_FileCountsItsOwn_AllFilesPools()
        {
            var response = Response(Caught(Kakuna, FileA), Caught(Kakuna, FileB));

            NotificationService.AddRowCounts(response, Phase(Row(Weedle, 3), Row(Kakuna, 2), Row(Beedrill, 1)), null, null, Metadata);

            Assert.Equal(new Dictionary<string, RowCount> { ["#13"] = new(0, 1, 0), ["#14"] = new(1, 0, 0), ["#15"] = new(0, 0, 0) },
                response.GameSpecificResponse[FileA].RowCounts);
            Assert.Equal(new Dictionary<string, RowCount> { ["#13"] = new(0, 2, 0), ["#14"] = new(2, 0, 0), ["#15"] = new(0, 0, 1) }, response.RowCounts);
            Assert.Equal(2, response.RowCounts["#13"].Count);
        }

        [Fact]
        public void RowCounts_OtherVersionsRow_OnlyOnAllFiles()
        {
            var phase = Phase(Row(Caterpie, 1), Row(Pidgey, 1));
            phase.Location = "34-land";
            var soulSilver = Response();
            var unknown = Response();

            NotificationService.AddRowCounts(soulSilver, phase, Hgss, RomVersion.SoulSilver, Metadata);
            NotificationService.AddRowCounts(unknown, phase, Hgss, null, Metadata);

            Assert.Equal(["#16"], soulSilver.GameSpecificResponse[FileA].RowCounts.Keys);
            Assert.Equal(["#10", "#16"], soulSilver.RowCounts.Keys);
            Assert.Equal(["#10", "#16"], unknown.GameSpecificResponse[FileA].RowCounts.Keys);
        }

        [Fact]
        public void RowCounts_KeyedByRow()
        {
            var female = Row(Rattata, 1, female: true);
            var response = Response(Caught(Rattata, FileA, gender: 1), Caught(Rattata, FileA, gender: 2));

            NotificationService.AddRowCounts(response, Phase(Row(Rattata, 2), female), null, null, Metadata);

            Assert.Equal(new Dictionary<string, RowCount> { ["#19"] = new(2, 0, 0), [female.FormCode] = new(1, 0, 0) }, response.RowCounts);
        }

        [Fact]
        public void RowKey_IsOneOfThePokemonsKeys()
        {
            PhasePokemonInfo any = Row(Weedle, 1), female = Row(Weedle, 1), male = Row(Weedle, 1);
            (female.Gender, male.Gender) = (2, 1);

            Assert.Equal(["#13", "#13;f", "#13;m", "rattata;f"],
                new[] { any, female, male, Row(Rattata, 1, female: true) }.Select(NotificationService.RowKey));
            Assert.Contains(NotificationService.RowKey(female), CacheLoadRequest.Keys("weedle", Weedle, 2));
            Assert.DoesNotContain(NotificationService.RowKey(female), CacheLoadRequest.Keys("weedle", Weedle, 1));
        }

        [Fact]
        public void RowCounts_HiddenAndZeroRows_AreSent()
        {
            var response = Response(Caught(Weedle, FileA), Caught(Pidgey, FileA), Caught(Pidgey, FileA));

            NotificationService.AddRowCounts(response, Phase(Row(Weedle, 3, hidden: true), Row(Pidgey, 0)), null, null, Metadata);

            Assert.Equal(1, response.RowCounts["#13"].Count);
            Assert.Equal(2, response.RowCounts["#16"].Count);
        }

        [Fact]
        public void RowCounts_EvolvedCatch_FollowsTheSwitch()
        {
            var evolved = new CaughtPokemon
            {
                Pokemon = Caught(Kakuna, FileA).Pokemon,
                Original = Caught(Weedle, FileA).Pokemon,
                Phase = "1",
                GameFileName = FileA
            };
            Dictionary<string, RowCount> Counts(bool evolutionsCover, params PhasePokemonInfo[] rows)
            {
                var phase = Phase(rows);
                phase.EvolutionsCover = evolutionsCover;
                var response = Response(evolved);
                NotificationService.AddRowCounts(response, phase, null, null, Metadata);
                Assert.Equal(response.RowCounts, response.GameSpecificResponse[FileA].RowCounts);
                return response.RowCounts;
            }

            Assert.Equal(new Dictionary<string, RowCount> { ["#13"] = new(1, 0, 0), ["#14"] = new(0, 0, 0) }, Counts(false, Row(Weedle, 3), Row(Kakuna, 2)));
            Assert.Equal(new Dictionary<string, RowCount> { ["#13"] = new(0, 1, 0), ["#14"] = new(1, 0, 0) }, Counts(true, Row(Weedle, 3), Row(Kakuna, 2)));
            Assert.Equal(0, Counts(true, Row(Weedle, 0))["#13"].Count);
        }

        [Fact]
        public void RowCounts_SamePokemonTwice_DoesNotThrow()
        {
            var response = Response(Caught(Pidgey, FileA));

            NotificationService.AddRowCounts(response, Phase(Row(Pidgey, 1), Row(Pidgey, 1)), null, null, Metadata);

            Assert.Equal(["#16"], response.RowCounts.Keys);
        }

        [Fact]
        public async Task BuildNotificationRequestAsync_MilestoneWithNoDefinitionNamesItWithNoSpecies()
        {
            var service = new NotificationService(
                new PokemonPersistenceService(null!, null!, NullLogger<PokemonPersistenceService>.Instance),
                null!,
                new PhaseInfoService(null!, null!),
                null!,
                null!,
                null!,
                NullLogger<NotificationService>.Instance);

            CacheLoadRequest request = await service.BuildNotificationRequestAsync(new EncounterNotification(GameFlavor.HGSS, "36-land", "HG-Complete"));

            Assert.Empty(request.FormCodes);
            Assert.Equal(["36-land"], request.Phases);
            Assert.Equal(["HG-Complete"], request.GameFileNames);
        }
    }
}
