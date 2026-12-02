using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PKHeX.Core;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Scripts.Maps;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;
using static ShinyBotHunter.Service.PhaseInfoService;

namespace ShinyBotHunter.Tests
{
    // Run's refusals for Static Encounter (FR-2), over a fake memory, one snapshot, PKHeX-built party blocks and the
    // pathfinder over the shipped map data. Values from docs/research/sinjoh-static.md: map 522, the save tile (16, 14) facing up.
    // In the collection because MapService opens maps.bin without read sharing, as ServiceRegistrationTests does.
    [Collection("macro-registry")]
    public class StaticEncounterRunTests
    {
        private static readonly HgssPointerService Table = new();
        private const uint FieldSystem = 0x02300000;

        private const string OffTheStage = "Stand on the Mystri Stage in the Sinjoh Ruins.";
        private const string FieldNotFree = "Close any menu or text first: the player must be free to walk on the stage.";
        private const string NotOneArceus = "The party must be one Arceus and nothing else.";
        private const string NoPath = "No path from here to the circle. Stand on the stage in front of the circles.";

        public StaticEncounterRunTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private sealed class OneSnapshot(GameScreen screen) : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(new GameSnapshot(screen, null, null, null, null));
        }

        // Reads the block the way the game holds it, encrypted, through PKHeX; a copy, because PK4 decrypts in place.
        private sealed class Pk4Parser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw)
            {
                var pk = new PK4(raw.ToArray());
                return new PokemonData { Species = pk.Species, IVs = pk.IV32, RawBytes = raw };
            }
        }

        // Fateful by default: the owner's save holds the event Arceus.
        private static byte[] Block(ushort species, bool egg = false, bool fateful = true, GameVersion version = GameVersion.HG, ushort metLocation = 0)
        {
            var pk = new PK4 { Species = species, PID = 0x12345678, FatefulEncounter = fateful, IsEgg = egg, Version = version, MetLocation = metLocation };
            pk.RefreshChecksum();
            byte[] block = pk.Data.ToArray();
            PokeCrypto.Encrypt45(block);
            return block;
        }

        private static void Stand(FakeMemoryClient memory, int map, int x, int y, Direction facing)
        {
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)map));
            memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)facing]);
            memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)x << 16));
            memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)y << 16));
        }

        // The game data, loaded once: the static locations are its four static entries.
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> GameData =
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"));

        private static StaticLocation Location(string choice)
            => GameData.Values.First().Select(m => m.Static).OfType<StaticLocation>().Single(l => l.Choice == choice);

        private static GameProfile Profile()
        {
            var hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(HgssProfile.DataDirectory), new GraphService());
            return new GameProfile(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, new Pk4Parser(), hgss.BattleParser,
                hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent, hgss.SaveGame,
                createNavigatorEvent: hgss.CreateNavigatorEvent, milestones: GameData);
        }

        // A launched bot at position 0, standing and seeing what the test says, and the service whose Run checks see it.
        private static Task<BotService> LaunchAsync(int map, int x, int y, GameScreen screen, params byte[][] party)
            => LaunchAsync(Admin([]), map, x, y, screen, party);

        private static async Task<BotService> LaunchAsync(AdminService admin, int map, int x, int y, GameScreen screen, params byte[][] party)
        {
            var settings = Options.Create(new ApplicationSettings { MaxEmulators = new() { ["DS"] = 1 } });
            GameProfile profile = Profile();
            var factory = new FakeBotFactory(settings, Task.CompletedTask, profile);
            // The hunt's event resolves these when Run builds it; the test cancels it before it reaches them.
            var provider = new ServiceCollection()
                .AddSingleton(new PokemonStateReader())
                .AddSingleton(new PokemonPersistenceService(null!, null!, null!))
                .AddSingleton(new ShinyAlertService(null!, settings))
                .AddSingleton(admin)
                .BuildServiceProvider();
            var service = new BotService(settings, factory, provider, null!, new RomInfoService(settings, NullLogger<RomInfoService>.Instance), new GameProfiles(profile));
            await service.ExecuteNewBotOrSpecialEvent(new NewEventArguments { EventName = "Launch Bot", GameName = "fake.nds" });
            FakeBot bot = factory.Bots[0];
            FakeMemoryClient memory = new();
            Stand(memory, map, x, y, Direction.Up);
            bot.Overworld = new HgssOverworldReader(memory, Table);
            bot.State = new OneSnapshot(screen);
            bot.PartyBlocks = party;
            return service;
        }

        // A start moves the follows-the-hunt card, so the provider needs an AdminService; its pushes land in the list.
        private static AdminService Admin(List<DashboardConfig> pushes)
            => new(
                config => { pushes.Add(config); return Task.CompletedTask; },
                () => Task.FromResult<(DashboardConfig Config, Appearance? Appearance)?>(null),
                () => Task.FromResult<DashboardConfig?>(null),
                _ => Task.CompletedTask,
                () => Task.FromResult<Appearance?>(null),
                _ => Task.CompletedTask,
                NullLogger.Instance);

        private static NewEventArguments Run(string? encounter = "Dialga (Sinjoh Ruins)", string? phase = "Dialga")
            => new() { EventName = "Static Encounter", PhaseName = phase, StaticEncounter = encounter };

        private static async Task AssertRefusedAsync(BotService service, NewEventArguments args, string sentence)
        {
            var result = await new BotController(service).StartAction(0, args);

            var content = Assert.IsType<ContentResult>(result.Result);
            Assert.Equal(StatusCodes.Status400BadRequest, content.StatusCode);
            Assert.Equal(sentence, content.Content);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        // Run starts the hunt; cancelled at once, because the hunt's steps are HgssStaticEncounterEventTests'. The started
        // slot's name, from the Ok result.
        private static async Task<string> AssertStartedAsync(BotService service, NewEventArguments? args = null)
        {
            var result = await new BotController(service).StartAction(0, args ?? Run());

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            await service.CancelBotOrEventAsync(0);
            return Assert.IsType<Dictionary<int, EmulatorState>>(ok.Value)[0].Name;
        }

        [Fact]
        public async Task OffTheStageIsRefused()
        {
            var service = await LaunchAsync(315, 16, 14, GameScreen.FieldFree, Block(493));

            await AssertRefusedAsync(service, Run(), OffTheStage);
        }

        [Fact]
        public async Task FieldNotFreeIsRefused()
        {
            var service = await LaunchAsync(522, 16, 14, GameScreen.FieldTask, Block(493));

            await AssertRefusedAsync(service, Run(), FieldNotFree);
        }

        public static TheoryData<byte[][]> NotOneArceus_Parties => new()
        {
            new[] { Block(493), Block(483) },
            new[] { Block(483) },
            new[] { Block(493, egg: true) },
        };

        [Theory]
        [MemberData(nameof(NotOneArceus_Parties))]
        public async Task PartyIsNotOneArceusIsRefused(byte[][] party)
        {
            var service = await LaunchAsync(522, 16, 14, GameScreen.FieldFree, party);

            await AssertRefusedAsync(service, Run(), NotOneArceus);
        }

        public static TheoryData<byte[]> NeitherEventNorHallOfOrigin => new()
        {
            Block(493, fateful: false, version: GameVersion.HG, metLocation: 86),
            Block(493, fateful: false, version: GameVersion.Pt, metLocation: 85),
        };

        [Theory]
        [MemberData(nameof(NeitherEventNorHallOfOrigin))]
        public async Task ArceusNeitherEventNorHallOfOriginIsRefused(byte[] arceus)
        {
            var service = await LaunchAsync(522, 16, 14, GameScreen.FieldFree, arceus);

            await AssertRefusedAsync(service, Run(), "This Arceus is not the event Arceus or the Hall of Origin one.");
        }

        [Fact]
        public async Task FatefulArceusPasses()
        {
            var service = await LaunchAsync(522, 16, 14, GameScreen.FieldFree, Block(493, fateful: true, version: GameVersion.HG));

            await AssertStartedAsync(service);
        }

        [Fact]
        public async Task HallOfOriginPlatinumArceusPasses()
        {
            var service = await LaunchAsync(522, 16, 14, GameScreen.FieldFree, Block(493, fateful: false, version: GameVersion.Pt, metLocation: 86));

            await AssertStartedAsync(service);
        }

        [Fact]
        public async Task NoPathIsRefused()
        {
            // (8, 1) is walkable in the shipped map, but the stage's left edge walls it off from every circle.
            var service = await LaunchAsync(522, 8, 1, GameScreen.FieldFree, Block(493));

            await AssertRefusedAsync(service, Run(), NoPath);
        }

        [Fact]
        public async Task OffTheAnchorOnTheStageStarts()
        {
            var service = await LaunchAsync(522, 14, 13, GameScreen.FieldFree, Block(493));

            await AssertStartedAsync(service);
        }

        [Fact]
        public void Walks_FromOffTheAnchor_ToTheAnchorThenFromItFacingUp()
        {
            PathfindingService p = Profile().Pathfinding!;
            StaticLocation dialga = Location("Dialga (Sinjoh Ruins)");
            StaticEncounterConfig.Entry entry = StaticEncounterConfig.Load(StaticEncounterConfig.DefaultPath).Find(dialga.Species);

            var walks = BotService.StaticWalks(p, dialga, entry, 14, 13, Direction.Left);

            Assert.NotNull(walks);
            Assert.NotEqual("", walks.Value.ToAnchor);
            Assert.Equal(p.Pathfind(522, 14, 13, 16, 14, new Capability(), (byte)Direction.Left), walks.Value.ToAnchor);
            Assert.Equal(p.Pathfind(522, 16, 14, entry.Spot[0], entry.Spot[1], new Capability(), (byte)Direction.Up), walks.Value.ToCircle);
        }

        [Fact]
        public void Walks_OnTheAnchor_NothingToWalk()
        {
            StaticLocation dialga = Location("Dialga (Sinjoh Ruins)");
            StaticEncounterConfig.Entry entry = StaticEncounterConfig.Load(StaticEncounterConfig.DefaultPath).Find(dialga.Species);

            var walks = BotService.StaticWalks(Profile().Pathfinding!, dialga, entry, 16, 14, Direction.Up);

            Assert.Equal("", walks!.Value.ToAnchor);
        }

        [Fact]
        public async Task AllChecksPassStartTheHunt()
        {
            var service = await LaunchAsync(522, 16, 14, GameScreen.FieldFree, Block(493));

            await AssertStartedAsync(service);
        }

        [Fact]
        public async Task StartingAHuntMovesTheFollowsTheHuntCard()
        {
            List<DashboardConfig> pushes = [];
            AdminService admin = Admin(pushes);
            await admin.SubscribeGamePhaseAsync("HGSS", "x", "fake.nds", followsHunt: true);
            var service = await LaunchAsync(admin, 522, 16, 14, GameScreen.FieldFree, Block(493));
            pushes.Clear();

            await AssertStartedAsync(service);

            Assert.Equal([new GamePhase(GameFlavor.HGSS, "Dialga", "fake.nds") { followsHunt = true }], Assert.Single(pushes).GamePhases);
        }

        [Fact]
        public async Task ARefusedStartLeavesTheFollowsTheHuntCard()
        {
            List<DashboardConfig> pushes = [];
            AdminService admin = Admin(pushes);
            await admin.SubscribeGamePhaseAsync("HGSS", "x", "fake.nds", followsHunt: true);
            var service = await LaunchAsync(admin, 315, 16, 14, GameScreen.FieldFree, Block(493));
            pushes.Clear();

            await AssertRefusedAsync(service, Run(), OffTheStage);

            Assert.Empty(pushes);
        }

        [Fact]
        public async Task UnknownEncounterIsRefused()
        {
            var service = await LaunchAsync(522, 16, 14, GameScreen.FieldFree, Block(493));

            await AssertRefusedAsync(service, Run(encounter: "Mew"),
                "'Mew' is not a static encounter. Choose one of: Dialga (Sinjoh Ruins), Palkia (Sinjoh Ruins), Giratina (Sinjoh Ruins), Slugma (Primo's egg).");
        }

        [Fact]
        public async Task GiftChoiceStartsTheSinjohHunt()
        {
            var service = await LaunchAsync(522, 16, 14, GameScreen.FieldFree, Block(493));

            Assert.Equal("Static: Sinjoh Ruins - Dialga", await AssertStartedAsync(service));
        }

        private static NewEventArguments RunPrimo => Run(encounter: "Slugma (Primo's egg)", phase: "Slugma");

        [Fact]
        public async Task EggChoiceStartsThePrimoHunt()
        {
            var service = await LaunchAsync(158, 12, 12, GameScreen.FieldFree, Block(493), Block(483), Block(484), Block(487), Block(25));

            Assert.Equal("Primo Egg: Slugma", await AssertStartedAsync(service, RunPrimo));
        }

        [Fact]
        public async Task Primo_FullPartyIs400()
        {
            var service = await LaunchAsync(158, 12, 12, GameScreen.FieldFree, Block(493), Block(483), Block(484), Block(487), Block(25), Block(152));

            var result = await new BotController(service).StartAction(0, RunPrimo);

            var content = Assert.IsType<ContentResult>(result.Result);
            Assert.Equal(StatusCodes.Status400BadRequest, content.StatusCode);
            Assert.Contains("Party is full (6/6)", content.Content);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        // #723: a party holding Primo's egg or its Slugma is a game that already had the egg; Run saves nothing.
        [Fact]
        public async Task Primo_SlugmaEggInParty_Is400BeforeAnythingStarts()
        {
            var service = await LaunchAsync(158, 12, 12, GameScreen.FieldFree, Block(493), Block(483), Block(484), Block(487), Block(218, egg: true));

            await AssertRefusedAsync(service, RunPrimo, HgssPrimoEggEvent.Received);
        }

        [Fact]
        public async Task Primo_HatchedSlugmaInParty_Is400()
        {
            var service = await LaunchAsync(158, 12, 12, GameScreen.FieldFree, Block(493), Block(218));

            await AssertRefusedAsync(service, RunPrimo, HgssPrimoEggEvent.Received);
        }

        [Fact]
        public async Task Primo_FiveAndAnEgg_IsTheReceivedSentenceNotPartyFull()
        {
            var service = await LaunchAsync(158, 12, 12, GameScreen.FieldFree, Block(493), Block(483), Block(484), Block(487), Block(25), Block(218, egg: true));

            await AssertRefusedAsync(service, RunPrimo, HgssPrimoEggEvent.Received);
        }

        // #723: at a plan's Start a party that could not be read is refused with the step's label, as the trio's Run is; at Run
        // it is not, because the event reads the party again before anything is pressed.
        [Fact]
        public async Task ReceivedEggRefusal_UnreadAtPlanStartIsRefusedWithTheStepsLabel()
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => BotService.RefusedAsStepAsync<int>("Rule 1",
                () => BotService.ReceivedEggRefusal(null, Location("Slugma (Primo's egg)"), planStart: true) is { } refusal
                    ? throw new InvalidOperationException(refusal)
                    : Task.FromResult(0)));

            Assert.Equal("Rule 1: The party could not be read; try again once the game is in the field.", ex.Message);
        }

        [Fact]
        public void ReceivedEggRefusal_UnreadAtRunRefusesNothing()
        {
            Assert.Null(BotService.ReceivedEggRefusal(null, Location("Slugma (Primo's egg)"), planStart: false));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReceivedEggRefusal_ASlugmaIsRefusedAndOtherwiseNothing(bool planStart)
        {
            PokemonState slugma = new() { PartySize = 2, PartyPokemon = [new PokemonData { Species = 25 }, new PokemonData { Species = 218 }, null, null, null, null] };
            PokemonState none = new() { PartySize = 1, PartyPokemon = [new PokemonData { Species = 25 }, null, null, null, null, null] };

            Assert.Equal(HgssPrimoEggEvent.Received, BotService.ReceivedEggRefusal(slugma, Location("Slugma (Primo's egg)"), planStart));
            Assert.Null(BotService.ReceivedEggRefusal(none, Location("Slugma (Primo's egg)"), planStart));
        }

        [Fact]
        public async Task Primo_AnywhereStarts()
        {
            var service = await LaunchAsync(158, 12, 13, GameScreen.FieldFree, Block(493), Block(483), Block(484), Block(487), Block(25));

            Assert.Equal("Primo Egg: Slugma", await AssertStartedAsync(service, RunPrimo));
        }

        // The generated milestone at a choice's static location.
        private static Milestone At(string choice) => GameData.Values.First().Single(m => m.Static?.Choice == choice);

        [Fact]
        public void ChoiceRefusal_AnotherStaticLocationIsRefused()
        {
            Assert.Equal("Sinjoh Dialga is at Sinjoh Ruins - Dialga, not Palkia (Sinjoh Ruins).",
                BotService.StaticChoiceRefusal("Sinjoh Dialga", At("Dialga (Sinjoh Ruins)"), Location("Palkia (Sinjoh Ruins)")));
            Assert.Equal("Primo is at Violet City - Primo's Slugma Egg, not Giratina (Sinjoh Ruins).",
                BotService.StaticChoiceRefusal("Primo", At("Slugma (Primo's egg)"), Location("Giratina (Sinjoh Ruins)")));
        }

        [Fact]
        public void ChoiceRefusal_ItsOwnLocationIsTaken()
        {
            Assert.Null(BotService.StaticChoiceRefusal("Sinjoh Dialga", At("Dialga (Sinjoh Ruins)"), Location("Dialga (Sinjoh Ruins)")));
            Assert.Null(BotService.StaticChoiceRefusal("Primo", At("Slugma (Primo's egg)"), Location("Slugma (Primo's egg)")));
        }

        [Theory]
        [InlineData("Dialga (Sinjoh Ruins)")]
        [InlineData("Palkia (Sinjoh Ruins)")]
        [InlineData("Giratina (Sinjoh Ruins)")]
        [InlineData("Slugma (Primo's egg)")]
        public void ChoiceRefusal_NoLocationTakesAnyChoice(string choice)
        {
            Assert.Null(BotService.StaticChoiceRefusal("Anything", null, Location(choice)));
        }

        [Fact]
        public void ChoiceRefusal_AWildLocationIsRefused()
        {
            Milestone route32 = GameData.Values.First().First(m => m.Name.StartsWith("Route 32 - ") && m.Modality == Modality.Land);

            Assert.Equal($"Route 32 grass is at {route32.Name}, not Dialga (Sinjoh Ruins).",
                BotService.StaticChoiceRefusal("Route 32 grass", route32, Location("Dialga (Sinjoh Ruins)")));
        }

        [Fact]
        public async Task MissingMilestoneIsRefused()
        {
            var service = await LaunchAsync(522, 16, 14, GameScreen.FieldFree, Block(493));

            await AssertRefusedAsync(service, Run(phase: null), "PhaseName cannot be null for the static encounter hunt.");
        }

        [Fact]
        public void PathfinderReachesEverySpotFromTheAnchor()
        {
            GameProfile profile = Profile();
            StaticEncounterConfig config = StaticEncounterConfig.Load(StaticEncounterConfig.DefaultPath);

            foreach (StaticLocation location in GameData.Values.First().Select(m => m.Static).OfType<StaticLocation>().Where(l => l.Kind == StaticKind.Gift))
            {
                StaticEncounterConfig.Entry entry = config.Find(location.Species);
                string? macro = profile.Pathfinding!.Pathfind(location.Anchor.Map, location.Anchor.X, location.Anchor.Y, entry.Spot[0], entry.Spot[1],
                    new Capability(), (byte)location.Facing);

                Assert.False(macro is null, $"No path from ({location.Anchor.X}, {location.Anchor.Y}) to {location.Name}'s spot.");
            }
        }
    }
}
