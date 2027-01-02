using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    [Collection("macro-registry")]
    public class GameProfileTests
    {
        // The DAO is only read by InitAsync, so a null one is never touched by these tests.
        private static PokemonMetadataService Metadata() => new(null!);

        [Fact]
        public void HgssProfileIsConsistent()
        {
            MapService maps = new(new Dictionary<int, Map>());
            GraphService graph = new();

            GameProfile profile = HgssProfile.Create(Metadata(), maps, graph);

            Assert.Equal(GameFlavor.HGSS, profile.Flavor);
            Assert.Equal(new GameCapabilities(
                HasOverworldNavigation: true,
                HasWildEncounters: true,
                HasTraining: true,
                HasEggs: true,
                CanReadBoxes: true,
                HasSoftResetStarterHunt: false,
                HasShinyStarterHunt: true,
                HasWishmakerJirachi: false,
                HasChainedEncounter: true,
                HasStaticEncounter: true,
                HasHeadbuttTrees: true,
                HasWildRunChecks: false,
                HasHuntPlans: true,
                HasPhoneStones: true,
                HasFishing: true,
                HasAutoCatch: true), profile.Capabilities);
            Assert.NotNull(profile.BattleParser);
            Assert.NotNull(profile.CreateOverworldReader);
            Assert.NotNull(profile.CreateStateReader);
            Assert.Equal(new BoxLayout(-0x148D8, 18, 30, 4096), profile.Addresses(null, 0).BoxLayout);
            Assert.Same(maps, profile.Maps);
            Assert.Same(graph, profile.Graph);
            Assert.NotNull(profile.Pathfinding);
            Assert.NotNull(profile.CreateBattleEvent);
            Assert.NotNull(profile.SaveGame);
            HgssNavigatorEvent navigator = new(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance);
            Assert.Same(navigator, profile.CreateNavigatorEvent!(new ServiceCollection().AddSingleton(navigator).BuildServiceProvider()));
            Assert.Null(profile.TrainingRefusal);
            Assert.True(profile.IsPickupMember!(new PokemonData { Ability = 53 }));
            Assert.False(profile.IsPickupMember!(new PokemonData { Ability = 66 }));
            // The visit loads the shipped Pickup.json.
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
            var pickupProvider = new ServiceCollection().AddSingleton<PokemonStateReader>().AddSingleton(new PickupTally(_ => Task.CompletedTask)).AddLogging().BuildServiceProvider();
            Assert.IsType<HgssPickupTakeEvent>(profile.CreatePickupVisit!(pickupProvider, new FakeBot(Task.CompletedTask)));
            Assert.IsType<HgssHeadbuttEncounterEvent>(profile.CreateHeadbuttEncounter!(new FakeBot(Task.CompletedTask), NullLoggerFactory.Instance));
            Assert.IsType<HgssFishingEncounterEvent>(profile.CreateFishingEncounter!(new FakeBot(Task.CompletedTask), Modality.OldRod, NullLoggerFactory.Instance));
            Assert.NotNull(profile.ReadRodsInBag);
            Assert.NotNull(profile.ReadWalkCapability);
        }

        [Fact]
        public void RsProfileIsConsistent()
        {
            MapService maps = new(new Dictionary<int, Map>());

            GameProfile profile = RsProfile.Create(Metadata(), maps);

            Assert.Equal(GameFlavor.RS, profile.Flavor);
            Assert.Equal(new GameCapabilities(
                HasOverworldNavigation: true,
                HasWildEncounters: true,
                HasTraining: true,
                HasEggs: false,
                CanReadBoxes: true,
                HasSoftResetStarterHunt: true,
                HasShinyStarterHunt: false,
                HasWishmakerJirachi: true,
                HasChainedEncounter: false,
                HasStaticEncounter: false,
                HasHeadbuttTrees: false,
                HasWildRunChecks: true), profile.Capabilities);
            Assert.Null(profile.BattleParser);
            Assert.NotNull(profile.CreateOverworldReader);
            Assert.NotNull(profile.CreateStateReader);
            Assert.IsType<RsPointerService>(profile.Addresses("AXPE", 1));
            Assert.IsType<RsPointerService>(profile.Addresses("AXVE", 2));
            Assert.NotNull(profile.Addresses("AXPE", 1).BoxLayout);
            Assert.NotNull(profile.Addresses("AXVE", 2).BoxLayout);
            Assert.Same(maps, profile.Maps);
            Assert.Null(profile.Graph);
            Assert.Null(profile.Pathfinding);
            Assert.NotNull(profile.CreateBattleEvent);
            Assert.NotNull(profile.SaveGame);
            var provider = new ServiceCollection().AddSingleton<PokemonStateReader>().AddLogging().BuildServiceProvider();
            Assert.IsType<RsNavigatorEvent>(profile.CreateNavigatorEvent!(provider));
            Assert.Null(profile.TrainingRefusal!(RsPointerService.For("AXPE")));
            Assert.Null(profile.TrainingRefusal!(RsPointerService.For("AXVE")));
            Assert.Equal(RsProfile.NoTrainingAddresses, profile.TrainingRefusal!(RsPointerService.For(null)));
            Assert.Equal(RsProfile.NoTrainingAddresses, profile.TrainingRefusal!(RsPointerService.For("AXPJ")));
            Assert.Null(profile.CreateHeadbuttEncounter);
        }

        [Fact]
        public void RsProfileHasStarterHuntSteps()
        {
            GameProfile profile = RsProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()));

            Assert.NotNull(profile.CreateStarterHuntSteps);
        }

        [Theory]
        [InlineData(263, 0, false, true)]
        [InlineData(264, 0, false, true)]
        [InlineData(52, 0, false, true)]
        [InlineData(216, 0, false, true)]
        [InlineData(231, 0, false, true)]
        [InlineData(190, 1, false, true)]
        [InlineData(190, 0, false, false)]
        [InlineData(263, 0, true, false)]
        [InlineData(258, 0, false, false)]
        public void RsPickupMember_IsTheSpeciesInItsSlot(ushort species, byte slot, bool egg, bool expected)
        {
            GameProfile profile = RsProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()));

            bool member = profile.IsPickupMember!(new PokemonData { Species = species, Ability = slot, IVs = egg ? 1u << 30 : 0 });

            Assert.Equal(expected, member);
        }

        [Theory]
        [InlineData("AXPE")]
        [InlineData("AXVE")]
        public void Revision1_HasThePerGamePart(string gameCode)
        {
            GameProfile profile = RsProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()));

            IPointerService table = profile.Addresses(gameCode, 1);

            Assert.NotNull(((RsPointerService)table).DeleteMoveYesNo);
            Assert.NotNull(((RsPointerService)table).PartyMenuMainCallback2);
            Assert.Null(profile.TrainingRefusal!(table));
        }

        [Fact]
        public void UnknownRevisionThrows()
        {
            GameProfile hgss = HgssProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()), new GraphService());
            GameProfile rs = RsProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()));

            var hgssError = Assert.Throws<NotSupportedException>(() => hgss.Addresses(null, 1));
            var rsError = Assert.Throws<NotSupportedException>(() => rs.Addresses(null, 0));

            Assert.Contains("HGSS revision 1", hgssError.Message);
            Assert.Contains("RS revision 0", rsError.Message);
            Assert.IsType<HgssPointerService>(hgss.Addresses(null, 0));
        }

        [Fact]
        public void HgssAndRsWaitForTheIntro_DpptDoesNot()
        {
            Assert.NotNull(HgssProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()), new GraphService()).WaitForIntro);
            Assert.NotNull(RsProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>())).WaitForIntro);
            Assert.Null(DpptProfile.CreateDp(Metadata(), new MapService(new Dictionary<int, Map>())).WaitForIntro);
            Assert.Null(DpptProfile.CreatePt(Metadata(), new MapService(new Dictionary<int, Map>())).WaitForIntro);
        }

        [Fact]
        public void OnlyDpptClosesAJournal()
        {
            Assert.Null(HgssProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()), new GraphService()).CloseJournal);
            Assert.Null(RsProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>())).CloseJournal);
            Assert.NotNull(DpptProfile.CreateDp(Metadata(), new MapService(new Dictionary<int, Map>())).CloseJournal);
            Assert.NotNull(DpptProfile.CreatePt(Metadata(), new MapService(new Dictionary<int, Map>())).CloseJournal);
        }

        [Fact]
        public void WildStartRefusalOnRsOnly_ReadTrainerIdOnHgssOnly()
        {
            var hgss = HgssProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()), new GraphService());
            var rs = RsProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()));

            Assert.Null(hgss.WildStartRefusal);
            Assert.NotNull(hgss.ReadTrainerId);
            Assert.NotNull(rs.WildStartRefusal);
            Assert.Null(rs.ReadTrainerId);
            Assert.All([DpptProfile.CreateDp(Metadata(), new MapService(new Dictionary<int, Map>())), DpptProfile.CreatePt(Metadata(), new MapService(new Dictionary<int, Map>()))], dppt =>
            {
                Assert.Null(dppt.WildStartRefusal);
                Assert.Null(dppt.ReadTrainerId);
            });
        }

        [Fact]
        public void RsAndDpptCannotFish()
        {
            GameProfile rs = RsProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()));

            Assert.All([rs, DpptProfile.CreateDp(Metadata(), new MapService(new Dictionary<int, Map>())), DpptProfile.CreatePt(Metadata(), new MapService(new Dictionary<int, Map>()))], profile =>
            {
                Assert.False(profile.Capabilities.HasFishing);
                Assert.Null(profile.CreateFishingEncounter);
                Assert.Null(profile.ReadRodsInBag);
                Assert.Null(profile.ReadWalkCapability);
            });
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void DeclaredCapabilityWithoutItsPartThrows(bool hasWildEncounters, bool hasOverworldNavigation)
        {
            GameCapabilities capabilities = new(
                HasOverworldNavigation: hasOverworldNavigation,
                HasWildEncounters: hasWildEncounters,
                HasTraining: false,
                HasEggs: false,
                CanReadBoxes: false,
                HasSoftResetStarterHunt: false,
                HasShinyStarterHunt: false,
                HasWishmakerJirachi: false);

            // No state reader and no overworld reader: each case declares one missing part.
            Assert.Throws<ArgumentException>(() => new GameProfile(
                GameFlavor.RS,
                capabilities,
                [1],
                (_, _) => new RsPointerService(),
                new Gen3PokemonParser(Metadata()),
                battleParser: null));
        }

        [Fact]
        public void WildEncountersWithoutStateReaderThrows()
        {
            HgssPointerService table = new();
            MapService maps = new(new Dictionary<int, Map>());
            GraphService graph = new();

            var error = Assert.Throws<ArgumentException>(() => new GameProfile(
                GameFlavor.HGSS,
                new GameCapabilities(
                    HasOverworldNavigation: true,
                    HasWildEncounters: true,
                    HasTraining: false,
                    HasEggs: false,
                    CanReadBoxes: false,
                    HasSoftResetStarterHunt: false,
                    HasShinyStarterHunt: false,
                    HasWishmakerJirachi: false),
                [0],
                (_, _) => table,
                new Gen4PokemonParser(Metadata()),
                new Gen4BattlePokemonParser(),
                createOverworldReader: (memory, t) => new HgssOverworldReader(memory, (HgssPointerService)t),
                maps,
                graph,
                new PathfindingService(maps, graph, table.TrainerX, table.TrainerY, table.Anchor, table.MapIdOffset),
                createNavigatorEvent: _ => throw new NotImplementedException()));

            Assert.Contains("no state reader", error.Message);
        }

        [Fact]
        public void TrainingWithoutOverworldNavigationThrows()
        {
            var error = Assert.Throws<ArgumentException>(() => new GameProfile(
                GameFlavor.HGSS,
                new GameCapabilities(
                    HasOverworldNavigation: false,
                    HasWildEncounters: false,
                    HasTraining: true,
                    HasEggs: false,
                    CanReadBoxes: false,
                    HasSoftResetStarterHunt: false,
                    HasShinyStarterHunt: false,
                    HasWishmakerJirachi: false),
                [0],
                (_, _) => new HgssPointerService(),
                new Gen4PokemonParser(Metadata()),
                new Gen4BattlePokemonParser()));

            Assert.Contains("declares HasTraining but not HasOverworldNavigation", error.Message);
        }

        // A chained leg that trains must reach a navigator part.
        [Fact]
        public void ChainedEncounterWithoutTrainingThrows()
        {
            var error = Assert.Throws<ArgumentException>(() => new GameProfile(
                GameFlavor.HGSS,
                new GameCapabilities(
                    HasOverworldNavigation: false,
                    HasWildEncounters: false,
                    HasTraining: false,
                    HasEggs: false,
                    CanReadBoxes: false,
                    HasSoftResetStarterHunt: false,
                    HasShinyStarterHunt: false,
                    HasWishmakerJirachi: false,
                    HasChainedEncounter: true),
                [0],
                (_, _) => new HgssPointerService(),
                new Gen4PokemonParser(Metadata()),
                new Gen4BattlePokemonParser()));

            Assert.Contains("declares HasChainedEncounter but not HasTraining", error.Message);
        }

        [Fact]
        public void SoftResetStarterHuntWithoutStepsThrows()
        {
            var error = Assert.Throws<ArgumentException>(() => new GameProfile(
                GameFlavor.DP,
                new GameCapabilities(
                    HasOverworldNavigation: false,
                    HasWildEncounters: false,
                    HasTraining: false,
                    HasEggs: false,
                    CanReadBoxes: false,
                    HasSoftResetStarterHunt: true,
                    HasShinyStarterHunt: false,
                    HasWishmakerJirachi: false),
                [5],
                (_, _) => DpptPointerService.Dp,
                new Gen4PokemonParser(Metadata()),
                battleParser: null));

            Assert.Equal("DP declares HasSoftResetStarterHunt but has no starter hunt steps.", error.Message);
        }

        // RS-shaped navigation and training: maps, an overworld reader and a navigator part, and no graph, pathfinding
        // or battle parser.
        private static GameProfile RsShapedNavigatingProfile(bool navigator = true) => new(
            GameFlavor.RS,
            new GameCapabilities(
                HasOverworldNavigation: true,
                HasWildEncounters: false,
                HasTraining: true,
                HasEggs: false,
                CanReadBoxes: false,
                HasSoftResetStarterHunt: false,
                HasShinyStarterHunt: false,
                HasWishmakerJirachi: false),
            [1],
            (_, _) => new RsPointerService(),
            new Gen3PokemonParser(Metadata()),
            battleParser: null,
            createOverworldReader: (memory, t) => new RsOverworldReader(memory, (RsPointerService)t),
            maps: new MapService(new Dictionary<int, Map>()),
            createNavigatorEvent: navigator ? _ => throw new NotImplementedException() : null);

        [Fact]
        public void NavigationWithoutANavigatorEventThrows()
        {
            var error = Assert.Throws<ArgumentException>(() => RsShapedNavigatingProfile(navigator: false));

            Assert.Contains("declares HasOverworldNavigation but has no navigator event", error.Message);
        }

        [Fact]
        public void NavigationWithMapsAndANavigatorButNoGraphIsAccepted()
        {
            GameProfile profile = RsShapedNavigatingProfile();

            Assert.True(profile.Capabilities.HasOverworldNavigation);
            Assert.Null(profile.Graph);
            Assert.Null(profile.Pathfinding);
        }

        [Fact]
        public void TrainingWithoutBattleParserIsAccepted()
        {
            GameProfile profile = RsShapedNavigatingProfile();

            Assert.True(profile.Capabilities.HasTraining);
            Assert.Null(profile.BattleParser);
        }

        [Theory]
        [InlineData(false, "no graph")]
        [InlineData(true, "no pathfinding")]
        public void StaticEncounterWithoutPathfindingThrows(bool withGraph, string missing)
        {
            var error = Assert.Throws<ArgumentException>(() => new GameProfile(
                GameFlavor.HGSS,
                new GameCapabilities(
                    HasOverworldNavigation: false,
                    HasWildEncounters: false,
                    HasTraining: false,
                    HasEggs: false,
                    CanReadBoxes: false,
                    HasSoftResetStarterHunt: false,
                    HasShinyStarterHunt: false,
                    HasWishmakerJirachi: false,
                    HasStaticEncounter: true),
                [0],
                (_, _) => new HgssPointerService(),
                new Gen4PokemonParser(Metadata()),
                new Gen4BattlePokemonParser(),
                graph: withGraph ? new GraphService() : null));

            Assert.Contains($"declares HasStaticEncounter but has {missing}", error.Message);
        }

        // Wild encounters with every part they need, and no navigation or battle parser.
        private static GameProfile RsShapedWildProfile(bool overworldReader = true, bool battleEvent = true, bool save = true, bool rateInputs = true,
            bool closeRepel = true, bool headbuttTrees = false, bool headbuttEncounter = true, bool trainerId = true,
            bool fishing = false, bool fishingEncounter = true, bool rodRead = true, bool walkCapability = true) => new(
            GameFlavor.RS,
            new GameCapabilities(
                HasOverworldNavigation: false,
                HasWildEncounters: true,
                HasTraining: false,
                HasEggs: false,
                CanReadBoxes: false,
                HasSoftResetStarterHunt: false,
                HasShinyStarterHunt: false,
                HasWishmakerJirachi: false,
                HasHeadbuttTrees: headbuttTrees,
                HasFishing: fishing),
            [1],
            (_, _) => new RsPointerService(),
            new Gen3PokemonParser(Metadata()),
            battleParser: null,
            createOverworldReader: overworldReader ? (memory, t) => new RsOverworldReader(memory, (RsPointerService)t) : null,
            createStateReader: (memory, t) => new RsStateReader(memory, (RsPointerService)t),
            createBattleEvent: battleEvent ? _ => throw new NotImplementedException() : null,
            saveGame: save ? (_, _) => Task.FromResult<string?>(null) : null,
            rateInputs: rateInputs ? (_, _) => throw new NotImplementedException() : null,
            closeRepelMessage: closeRepel ? (_, _, _, _, _, _) => throw new NotImplementedException() : null,
            createHeadbuttEncounter: headbuttEncounter ? (_, _) => throw new NotImplementedException() : null,
            readTrainerId: trainerId ? (_, _) => throw new NotImplementedException() : null,
            createFishingEncounter: fishingEncounter ? (_, _, _) => throw new NotImplementedException() : null,
            readRodsInBag: rodRead ? (_, _) => throw new NotImplementedException() : null,
            readWalkCapability: walkCapability ? (_, _, _, _, _) => throw new NotImplementedException() : null);

        [Fact]
        public void WildEncountersWithoutNavigationOrBattleParserIsAccepted()
        {
            GameProfile profile = RsShapedWildProfile();

            Assert.True(profile.Capabilities.HasWildEncounters);
            Assert.Null(profile.BattleParser);
            Assert.Null(profile.Pathfinding);
        }

        [Theory]
        [InlineData(false, true, true, true, true, "no overworld reader")]
        [InlineData(true, false, true, true, true, "no battle event")]
        [InlineData(true, true, false, true, true, "no save")]
        [InlineData(true, true, true, false, true, "no rate inputs")]
        [InlineData(true, true, true, true, false, "no Repel message close")]
        public void WildEncountersWithoutItsPartThrows(bool overworldReader, bool battleEvent, bool save, bool rateInputs, bool closeRepel, string missing)
        {
            var error = Assert.Throws<ArgumentException>(() => RsShapedWildProfile(overworldReader, battleEvent, save, rateInputs, closeRepel));

            Assert.Contains($"declares HasWildEncounters but has {missing}", error.Message);
        }

        [Theory]
        [InlineData(false, true, "no headbutt encounter")]
        [InlineData(true, false, "no trainer ID read")]
        public void HeadbuttTreesWithoutItsPartThrows(bool headbuttEncounter, bool trainerId, string missing)
        {
            var error = Assert.Throws<ArgumentException>(() => RsShapedWildProfile(headbuttTrees: true, headbuttEncounter: headbuttEncounter, trainerId: trainerId));

            Assert.Contains($"declares HasHeadbuttTrees but has {missing}", error.Message);
        }

        [Theory]
        [InlineData(false, true, true, "no fishing encounter")]
        [InlineData(true, false, true, "no rod read")]
        [InlineData(true, true, false, "no walk capability read")]
        public void FishingWithoutItsPartsThrows(bool fishingEncounter, bool rodRead, bool walkCapability, string missing)
        {
            var error = Assert.Throws<ArgumentException>(() => RsShapedWildProfile(fishing: true, fishingEncounter: fishingEncounter, rodRead: rodRead, walkCapability: walkCapability));

            Assert.Contains($"declares HasFishing but has {missing}", error.Message);
        }

        [Fact]
        public void HgssBattleEventIsBattleOrchestratorEvent()
        {
            // The battle event's constructor only stores its arguments, so the services it never reaches are null.
            HgssBattleOrchestratorEvent battle = new(null!, Options.Create(new ApplicationSettings()), null!, new PokemonStateReader(), Metadata(), null!, null!,
                NullLogger<LevelUpFlow>.Instance, NullLogger<HgssBattleOrchestratorEvent>.Instance);
            var provider = new ServiceCollection().AddSingleton(battle).BuildServiceProvider();
            GameProfile profile = HgssProfile.Create(Metadata(), new MapService(new Dictionary<int, Map>()), new GraphService());

            Assert.Same(battle, profile.CreateBattleEvent!(provider));
        }
    }
}
