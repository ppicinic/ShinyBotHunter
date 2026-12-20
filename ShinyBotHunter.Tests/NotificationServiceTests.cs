using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;

namespace ShinyBotHunter.Tests
{
    public class NotificationServiceTests
    {
        [Fact]
        public async Task BuildNotificationRequestAsync_MilestoneWithNoDefinitionNamesItWithNoSpecies()
        {
            var service = new NotificationService(
                new PokemonPersistenceService(null!, null!, NullLogger<PokemonPersistenceService>.Instance),
                null!,
                new PhaseInfoService(null!, null!),
                NullLogger<NotificationService>.Instance);

            CacheLoadRequest request = await service.BuildNotificationRequestAsync(new EncounterNotification(GameFlavor.HGSS, "36-land", "HG-Complete"));

            Assert.Empty(request.FormCodes);
            Assert.Equal(["36-land"], request.Phases);
            Assert.Equal(["HG-Complete"], request.GameFileNames);
        }
    }
}
