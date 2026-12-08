using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tests
{
    public class DpptProfileTests
    {
        private static readonly PokemonMetadataService Metadata = new(null!);

        [Fact]
        public void Addresses_TestedRevision_ReturnsTheTable()
        {
            Assert.Same(DpptPointerService.Dp, DpptProfile.CreateDp(Metadata).Addresses(null, 5));
            Assert.Same(DpptPointerService.Pt, DpptProfile.CreatePt(Metadata).Addresses(null, 1));
        }

        [Fact]
        public void Addresses_OtherRevision_ThrowsNamingFlavorAndRevision()
        {
            var dp = Assert.Throws<NotSupportedException>(() => DpptProfile.CreateDp(Metadata).Addresses(null, 4));
            var pt = Assert.Throws<NotSupportedException>(() => DpptProfile.CreatePt(Metadata).Addresses(null, 0));

            Assert.Contains("DP revision 4", dp.Message);
            Assert.Contains("Pt revision 0", pt.Message);
        }

        [Fact]
        public void Profiles_DeclareTheStarterHuntOnly_WithTheGen4Parser()
        {
            var starterHuntOnly = new GameCapabilities(
                HasOverworldNavigation: false,
                HasWildEncounters: false,
                HasTraining: false,
                HasEggs: false,
                CanReadBoxes: false,
                HasSoftResetStarterHunt: true,
                HasShinyStarterHunt: false,
                HasWishmakerJirachi: false);

            GameProfile dp = DpptProfile.CreateDp(Metadata);
            GameProfile pt = DpptProfile.CreatePt(Metadata);

            Assert.Equal(GameFlavor.DP, dp.Flavor);
            Assert.Equal(GameFlavor.Pt, pt.Flavor);
            Assert.Equal(starterHuntOnly, dp.Capabilities);
            Assert.Equal(starterHuntOnly, pt.Capabilities);
            Assert.IsType<HgssPokemonParser>(dp.Parser);
            Assert.IsType<HgssPokemonParser>(pt.Parser);
        }
    }
}
