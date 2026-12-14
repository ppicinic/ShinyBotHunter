using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Scripts.Maps;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tests
{
    public class GameProfilesTests
    {
        private static readonly GameProfile Hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService());

        [Fact]
        public void ReturnsTheProfileForItsFlavor()
        {
            Assert.Same(Hgss, new GameProfiles(Hgss).Get(GameFlavor.HGSS));
        }

        [Fact]
        public void UnregisteredFlavorThrows()
        {
            // A half-implemented flavor produces this error, so it names the flavor rather than a bare lookup failure.
            var ex = Assert.Throws<InvalidOperationException>(() => new GameProfiles(Hgss).Get(GameFlavor.RS));

            Assert.Contains("RS", ex.Message);
        }
    }
}
