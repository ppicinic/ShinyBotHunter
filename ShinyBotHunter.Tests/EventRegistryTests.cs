using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Plans;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class EventRegistryTests
    {
        private static readonly NewEventArguments LaunchBot = new() { EventName = "Launch Bot", GameName = "fake.nds" };

        private static BotService Build(GameProfile? profile = null)
        {
            var settings = Options.Create(new ApplicationSettings { MaxEmulators = new() { ["DS"] = 2 } });
            // The launch and idle paths touch neither the hub nor the ROM index; the action list reads the party.
            var provider = new ServiceCollection().AddSingleton<PokemonStateReader>().BuildServiceProvider();
            return new BotService(settings, new FakeBotFactory(settings, Task.CompletedTask, profile), provider, null!, null!, null!, NullLogger<BotService>.Instance, NullLogger<BotEventRunner>.Instance);
        }

        [Fact]
        public void NamesAreUnique()
        {
            var names = EventRegistry.All.Select(e => e.Name).ToList();

            Assert.Equal(names.Distinct(), names);
        }

        [Fact]
        public void EveryRequiresIsAMemberTestOverGameCapabilities()
        {
            var constructor = typeof(GameCapabilities).GetConstructors().Single();
            foreach (EventRegistration entry in EventRegistry.All)
            {
                if (entry.Requires is not { } need) continue;

                Assert.Equal(typeof(bool), typeof(GameCapabilities).GetProperty(need.Capability)?.PropertyType);
                var onlyThat = (GameCapabilities)constructor.Invoke(constructor.GetParameters().Select(p => (object)(p.Name == need.Capability)).ToArray());
                var allButThat = (GameCapabilities)constructor.Invoke(constructor.GetParameters().Select(p => (object)(p.Name != need.Capability)).ToArray());
                Assert.True(need.Has(onlyThat), $"'{entry.Name}': {need.Capability} alone does not satisfy its predicate.");
                Assert.False(need.Has(allButThat), $"'{entry.Name}': its predicate holds without {need.Capability}.");
            }
        }

        [Fact]
        public async Task IdleHgssBotSeesTodaysActions()
        {
            var service = Build();
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var names = service.GetAvailableActions(0).Select(a => a.Name).ToList();

            Assert.Equal(["Wild Encounter", "Chained Encounter", "HGSS Togepi Egg", "Static Encounter", "Phone Stones", "Plan"], names);
        }

        [Fact]
        public async Task RsBotSeesWildEncounterOnly()
        {
            var service = Build(RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>())));
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var names = service.GetAvailableActions(0).Select(a => a.Name).ToList();

            Assert.Equal(["Wild Encounter"], names);
        }

        private static GameProfile DpptWithAnyRevision(GameFlavor flavor)
        {
            var metadata = new PokemonMetadataService(null!);
            metadata.Seed(new PokemonMetadata { Id = 387, PokemonName = "Turtwig", PokeApiName = "turtwig" });
            (GameProfile dppt, DpptPointerService table) = flavor == GameFlavor.DP
                ? (DpptProfile.CreateDp(metadata, new MapService(new Dictionary<int, Map>())), DpptPointerService.Dp)
                : (DpptProfile.CreatePt(metadata, new MapService(new Dictionary<int, Map>())), DpptPointerService.Pt);
            return new GameProfile(dppt.Flavor, dppt.Capabilities, [0], (_, _) => table, dppt.Parser, dppt.BattleParser,
                createOverworldReader: dppt.CreateOverworldReader, maps: dppt.Maps, createStateReader: dppt.CreateStateReader, createBattleEvent: dppt.CreateBattleEvent,
                saveGame: dppt.SaveGame, createNavigatorEvent: dppt.CreateNavigatorEvent, trainingRefusal: dppt.TrainingRefusal, isPickupMember: dppt.IsPickupMember, milestones: dppt.Milestones,
                createStarterHuntSteps: dppt.CreateStarterHuntSteps, rateInputs: dppt.RateInputs, closeRepelMessage: dppt.CloseRepelMessage);
        }

        [Theory]
        [InlineData(GameFlavor.DP, "dp-party-slot1.bin", "Diamond and Pearl have no Headbutt trees.", "Diamond and Pearl have no Pickup yet.", "Diamond and Pearl have no auto-catch.")]
        [InlineData(GameFlavor.Pt, "pt-party-slot1.bin", "Platinum has no Headbutt trees.", "Platinum has no Pickup yet.", "Platinum has no auto-catch.")]
        public async Task DpptBot_ListsWildEncounterOnly_WithWhatItCannotDoGreyed(GameFlavor flavor, string party, string noTrees, string noPickup, string noAutoCatch)
        {
            var settings = Options.Create(new ApplicationSettings { MaxEmulators = new() { ["DS"] = 2 } });
            var factory = new FakeBotFactory(settings, Task.CompletedTask, DpptWithAnyRevision(flavor));
            var provider = new ServiceCollection().AddSingleton<PokemonStateReader>().BuildServiceProvider();
            var service = new BotService(settings, factory, provider, null!, null!, null!, NullLogger<BotService>.Instance, NullLogger<BotEventRunner>.Instance);
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);
            factory.Bots[0].PartyBlocks = [File.ReadAllBytes(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", party))];

            var wild = Assert.Single(await service.GetBotActionsAsync(0));

            Assert.Equal("Wild Encounter", wild.Name);
            Assert.Equal(["CatchShinies", "EncounterType", "Pickup"], wild.DisabledChoices!.Keys.Order());
            Assert.Equal(new()
            {
                ["Headbutt"] = noTrees,
                ["FishOldRod"] = "This game has no fishing hunt yet.",
                ["FishGoodRod"] = "This game has no fishing hunt yet.",
                ["FishSuperRod"] = "This game has no fishing hunt yet.",
            }, wild.DisabledChoices["EncounterType"]);
            Assert.Equal(new() { ["true"] = noPickup }, wild.DisabledChoices["Pickup"]);
            Assert.Equal(new() { ["true"] = noAutoCatch }, wild.DisabledChoices["CatchShinies"]);
        }

        private static Task<(EventLeg Leg, MilestoneAnchor? Anchor, PokemonData? Lead)> BuildDpptLeg(GameFlavor flavor, NewEventArguments args)
        {
            var settings = Options.Create(new ApplicationSettings());
            var provider = new ServiceCollection().AddSingleton(new RomInfoService(settings, NullLogger<RomInfoService>.Instance))
                .AddSingleton(new PhaseInfoService(null!, null!)).BuildServiceProvider();
            return new WildStart(provider, NullLogger.Instance).BuildWildLegAsync(new FakeBot(Task.CompletedTask, DpptWithAnyRevision(flavor)), args, planStep: false);
        }

        [Theory]
        [InlineData(GameFlavor.DP, EncounterType.Spin, 0)]
        [InlineData(GameFlavor.DP, EncounterType.Run, 3)]
        [InlineData(GameFlavor.Pt, EncounterType.Spin, 0)]
        [InlineData(GameFlavor.Pt, EncounterType.Run, 3)]
        public async Task DpptStart_AnyShiny_NeedsNoMilestoneData(GameFlavor flavor, EncounterType type, int range)
        {
            var (leg, anchor, _) = await BuildDpptLeg(flavor, new() { PhaseName = "Route 201", TargetType = "ShinyTarget", EncounterType = type, xRange = range });

            Assert.IsType<ShinyTarget>(leg.Target);
            Assert.Equal((type, range, 0), (leg.EncounterParams.type, leg.EncounterParams.xRange, leg.EncounterParams.yRange));
            Assert.Null(anchor);
        }

        [Theory]
        [InlineData(GameFlavor.DP, "ShinyTarget", TrainType.Standard, null, typeof(ShinyTarget))]
        [InlineData(GameFlavor.DP, "ShinyTarget", TrainType.Switch, 2, typeof(ShinyTarget))]
        [InlineData(GameFlavor.DP, "NoTarget", TrainType.Standard, null, typeof(NoTarget))]
        [InlineData(GameFlavor.Pt, "ShinyTarget", TrainType.Standard, null, typeof(ShinyTarget))]
        [InlineData(GameFlavor.Pt, "ShinyTarget", TrainType.Switch, 2, typeof(ShinyTarget))]
        [InlineData(GameFlavor.Pt, "NoTarget", TrainType.Standard, null, typeof(NoTarget))]
        public async Task DpptStart_WithATrainType_IsBuilt(GameFlavor flavor, string target, TrainType trainType, int? switchSlot, Type targetType)
        {
            var (leg, _, _) = await BuildDpptLeg(flavor, new()
            {
                PhaseName = "Route 201", TargetType = target, EncounterType = EncounterType.Spin, TrainType = trainType, TargetLevel = 10,
            });

            Assert.IsType(targetType, leg.Target);
            Assert.Equal((trainType, 10, switchSlot), (leg.TrainType, leg.TargetLevel, leg.SwitchSlot));
        }

        [Theory]
        [InlineData(GameFlavor.DP, "ShinyTarget", EncounterType.Headbutt, "Diamond and Pearl have no Headbutt trees.")]
        [InlineData(GameFlavor.Pt, "ShinyTarget", EncounterType.Headbutt, "Platinum has no Headbutt trees.")]
        [InlineData(GameFlavor.DP, "ShinyTarget", EncounterType.Spin, "Diamond and Pearl have no Pickup yet.", true)]
        [InlineData(GameFlavor.DP, "ShinyTarget", EncounterType.Spin, "Diamond and Pearl have no Pickup yet.", true, TrainType.Standard)]
        [InlineData(GameFlavor.Pt, "ShinyTarget", EncounterType.Spin, "Platinum has no Pickup yet.", true)]
        [InlineData(GameFlavor.Pt, "ShinyTarget", EncounterType.Spin, "Platinum has no Pickup yet.", true, TrainType.Standard)]
        public async Task DpptStart_WithAnotherGreyedChoice_IsRefused(GameFlavor flavor, string target, EncounterType type, string reason, bool pickup = false, TrainType trainType = TrainType.None)
        {
            var refused = await Assert.ThrowsAsync<ArgumentException>(() => BuildDpptLeg(flavor, new() { PhaseName = "Route 201", TargetType = target, EncounterType = type, Pickup = pickup, TrainType = trainType, TargetLevel = 10 }));

            Assert.Equal(reason, refused.Message);
        }

        [Fact]
        public async Task IdleHgssBotListsTheStaticEncounterChoices()
        {
            var service = Build(HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService(),
                MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"))));
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var actions = await service.GetBotActionsAsync(0);

            var choices = actions.Single(a => a.Name == "Static Encounter").Choices!;
            Assert.Equal(["StaticEncounter"], choices.Keys);
            Assert.Equal(["Dialga (Sinjoh Ruins)", "Palkia (Sinjoh Ruins)", "Giratina (Sinjoh Ruins)", "Slugma (Primo's egg)"], choices["StaticEncounter"]);
            Assert.All(actions.Where(a => a.Name != "Static Encounter"), a => Assert.Null(a.Choices));
            Assert.Null(EventRegistry.Get("Static Encounter").Options.Choices);
        }

        [Fact]
        public async Task IdleHgssBot_PlanTakesTheHuntPlan()
        {
            var service = Build();
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var actions = await service.GetBotActionsAsync(0);

            Assert.Equal(["TrainType", "CatchShinies"], actions.Single(a => a.Name == "Wild Encounter").OptionalParameters!);
            Assert.Equal(["TrainType", "CatchShinies"], actions.Single(a => a.Name == "Chained Encounter").LegParameters!.OptionalParameters!);
            Assert.Equal(["HuntPlan"], actions.Single(a => a.Name == "Plan").RequiredParameters!);
        }

        [Fact]
        public void PlanChoices_AreTheSavedNamesSorted()
        {
            EventArgumentOptions plan = EventRegistry.PlanChoices(["Pickup days", "Johto nights"]);

            Assert.Equal(["HuntPlan"], plan.Choices!.Keys);
            Assert.Equal(["Johto nights", "Pickup days"], plan.Choices["HuntPlan"]);
            Assert.Null(EventRegistry.Get("Plan").Options.Choices);
        }

        [Fact]
        public void PlanEntry_NeedsTheClock()
        {
            EventRegistration entry = EventRegistry.Get("Plan");

            Assert.Equal(nameof(GameCapabilities.HasHuntPlans), entry.Requires?.Capability);
            Assert.False(entry.OwnsEmulators);
        }

        [Fact]
        public void PhoneStonesEntry_NeedsItsCapabilityAndOffersTheTwoAmounts()
        {
            EventRegistration entry = EventRegistry.Get("Phone Stones");

            Assert.Equal(["LeafStones", "FireStones"], entry.Options.OptionalParameters!);
            Assert.Null(entry.Options.RequiredParameters);
            Assert.Empty(entry.Options.ConditionalParameters);
            Assert.Equal(nameof(GameCapabilities.HasPhoneStones), entry.Requires?.Capability);
            Assert.False(entry.OwnsEmulators);
            Assert.DoesNotContain("Phone Stones", Plan.StepActions);
        }

        [Fact]
        public void Wait_IsNotARegistryName()
        {
            Assert.DoesNotContain(EventRegistry.All, e => e.Name == Plan.Wait);
        }

        [Fact]
        public async Task RsBot_WildEncounterHasNoHuntPlan()
        {
            var service = Build(RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>())));
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var actions = await service.GetBotActionsAsync(0);

            Assert.Equal(["TrainType", "CatchShinies"], actions.Single(a => a.Name == "Wild Encounter").OptionalParameters!);
        }

        [Fact]
        public void StaticEncounterEntryNeedsAMilestoneAndAnEncounter()
        {
            EventRegistration entry = EventRegistry.Get("Static Encounter");

            Assert.Equal(["PhaseName", "StaticEncounter"], entry.Options.RequiredParameters!);
            Assert.Equal(nameof(GameCapabilities.HasStaticEncounter), entry.Requires?.Capability);
            Assert.False(entry.OwnsEmulators);
            Assert.DoesNotContain(EventRegistry.All, e => e.Name is "HGSS Primo Egg" or "HGSS Static Encounter");
        }

        [Fact]
        public void ChainedEncounterNeedsHasChainedEncounter()
        {
            Assert.Equal(nameof(GameCapabilities.HasChainedEncounter), EventRegistry.Get("Chained Encounter").Requires?.Capability);
            Assert.Equal(nameof(GameCapabilities.HasWildEncounters), EventRegistry.Get("Wild Encounter").Requires?.Capability);
        }

        [Fact]
        public async Task WildEncountersWithoutNavigationListsWildButNotChained()
        {
            // RS-shaped: wild encounters, no navigation.
            GameProfile profile = new(
                GameFlavor.RS,
                new GameCapabilities(
                    HasOverworldNavigation: false,
                    HasWildEncounters: true,
                    HasTraining: false,
                    HasEggs: false,
                    CanReadBoxes: false,
                    HasSoftResetStarterHunt: false,
                    HasShinyStarterHunt: false,
                    HasWishmakerJirachi: false),
                [1],
                (_, _) => new RsPointerService(),
                new Gen3PokemonParser(new PokemonMetadataService(null!)),
                battleParser: null,
                createOverworldReader: (memory, t) => new RsOverworldReader(memory, (RsPointerService)t),
                createStateReader: (memory, t) => new RsStateReader(memory, (RsPointerService)t),
                createBattleEvent: _ => throw new NotImplementedException(),
                saveGame: (_, _) => Task.FromResult<string?>(null),
                rateInputs: (_, _) => throw new NotImplementedException(),
                closeRepelMessage: (_, _, _, _, _, _) => throw new NotImplementedException());
            var service = Build(profile);
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var names = service.GetAvailableActions(0).Select(a => a.Name).ToList();

            Assert.Equal(["Wild Encounter"], names);
        }

        [Fact]
        public async Task NavigatingTrainingProfileWithoutTheHgssMembers_ListsWildEncounterOnly()
        {
            // RS-shaped: navigation, training, wild encounters and the run checks.
            GameProfile profile = new(
                GameFlavor.RS,
                new GameCapabilities(
                    HasOverworldNavigation: true,
                    HasWildEncounters: true,
                    HasTraining: true,
                    HasEggs: false,
                    CanReadBoxes: false,
                    HasSoftResetStarterHunt: false,
                    HasShinyStarterHunt: false,
                    HasWishmakerJirachi: false,
                    HasWildRunChecks: true),
                [1],
                (_, _) => new RsPointerService(),
                new Gen3PokemonParser(new PokemonMetadataService(null!)),
                battleParser: null,
                createOverworldReader: (memory, t) => new RsOverworldReader(memory, (RsPointerService)t),
                maps: new MapService(new Dictionary<int, Map>()),
                createStateReader: (memory, t) => new RsStateReader(memory, (RsPointerService)t),
                createBattleEvent: _ => throw new NotImplementedException(),
                saveGame: (_, _) => Task.FromResult<string?>(null),
                createNavigatorEvent: _ => throw new NotImplementedException(),
                rateInputs: (_, _) => throw new NotImplementedException(),
                closeRepelMessage: (_, _, _, _, _, _) => throw new NotImplementedException());
            var service = Build(profile);
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var names = service.GetAvailableActions(0).Select(a => a.Name).ToList();

            Assert.Equal(["Wild Encounter"], names);
        }

        [Fact]
        public async Task UnsupportedActionIs400()
        {
            var service = Build(RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>())));
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);
            var args = new NewEventArguments { EventName = "Chained Encounter", PhaseName = "x" };

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, args));

            Assert.Contains("HasChainedEncounter", ex.Message);
            // No GameState was assigned, so no event was built.
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task ParkedHgssStarterHunt_OffersResume()
        {
            var hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService(),
                MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS")));
            ShinyStarterGameState progress = new() { Name = "1-1 Starters", State = ShinyStarterStates.HuntFirstShiny, PokemonData = [] };
            StarterFind parked = new(new PersistPokemonData { PokemonData = new() { Species = 155 }, Phase = progress.Name, GameFileName = "Pokemon HeartGold1" },
                "The save did not complete.", () => Task.FromResult<string?>(null));
            MultiShinyHunterEvent hunter = new(1, TimeSpan.Zero, () => Task.FromResult(progress), _ => Task.CompletedTask, name => name, (_, _, _) => Task.CompletedTask,
                (_, _, _, _) => Task.FromResult<StarterFind?>(parked), _ => Task.CompletedTask, _ => Task.CompletedTask, NullLogger<MultiShinyHunterEvent>.Instance);
            var settings = Options.Create(new ApplicationSettings { MaxEmulators = new() { ["DS"] = 2 } });
            var provider = new ServiceCollection().AddSingleton(new GameProfiles(hgss)).AddSingleton(hunter).BuildServiceProvider();
            PushedHub hub = new();
            var service = new BotService(settings, new FakeBotFactory(settings, Task.CompletedTask, null), provider, hub, null!, null!, NullLogger<BotService>.Instance, NullLogger<BotEventRunner>.Instance);

            await service.ExecuteNewBotOrSpecialEvent(new NewEventArguments { EventName = "HGSS Shiny Starter Hunt" });
            await hub.Pushed.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(["Resume"], service.GetAvailableActions(0).Select(a => a.Name));
            await service.CancelBotOrEventAsync(0);
        }

        private sealed class PushedHub : IHubContext<ElectronHub, IElectronClient>, IHubClients<IElectronClient>, IElectronClient
        {
            public TaskCompletionSource Pushed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public IHubClients<IElectronClient> Clients => this;
            public IGroupManager Groups => null!;
            public IElectronClient All => this;
            public IElectronClient AllExcept(IReadOnlyList<string> excludedConnectionIds) => this;
            public IElectronClient Client(string connectionId) => this;
            IElectronClient IHubClients<IElectronClient>.Clients(IReadOnlyList<string> connectionIds) => this;
            public IElectronClient Group(string groupName) => this;
            public IElectronClient GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => this;
            IElectronClient IHubClients<IElectronClient>.Groups(IReadOnlyList<string> groupNames) => this;
            public IElectronClient User(string userId) => this;
            public IElectronClient Users(IReadOnlyList<string> userIds) => this;
            public Task RecieveEncounters(GameEncounterResponse pokemon) => Task.CompletedTask;
            public Task ReceiveDashboardConfig(DashboardConfig config) => Task.CompletedTask;
            public Task ReceiveDashboardState(Dictionary<int, EmulatorState> state)
            {
                Pushed.TrySetResult();
                return Task.CompletedTask;
            }
            public Task ReceivePickupItems(PickupItemsResponse items) => Task.CompletedTask;
        }

        [Fact]
        public async Task StarterHuntBesideARunningBot_IsA400()
        {
            var service = Build();
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);
            var args = new NewEventArguments { EventName = "Shiny Starter Hunt", Mode = "RS" };

            var ex = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => new BotController(service).StartTopLevelAction(args));

            Assert.Equal("The shiny starter hunt manages its own emulators, so it has to be the only thing running.", ex.Message);
            Assert.Single(service.GetBotDashboardState());
        }

        [Fact]
        public async Task CancelOnMissingPosition_IsA400()
        {
            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(Build()).CancelAction(3));

            Assert.Contains("position 3", ex.Message);
        }

        [Fact]
        public async Task RsBot_StaticEncounterIs400NamingHasStaticEncounter()
        {
            var service = Build(RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>())));
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);
            var args = new NewEventArguments { EventName = "Static Encounter", PhaseName = "x", StaticEncounter = "Dialga (Sinjoh Ruins)" };

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, args));

            Assert.Contains("HasStaticEncounter", ex.Message);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task UnknownTopLevelActionIs400()
        {
            await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(Build()).StartTopLevelAction(new NewEventArguments { EventName = "No Such Action" }));
        }

        // A verbatim copy of Configs/SpecialEvents/SpecialEvents.json when the registry replaced it. The dashboard
        // renders the top-level forms from these options, so they must not drift from what it rendered before.
        private const string TodaysSpecialEvents = """
            [
              {
                "Name": "Launch Bot",
                "RequiredParameters": [ "GameName" ],
                "OptionalParameters": [ "SoundOn"]
              },
              {
                "Name": "Launch Bot + Continue",
                "RequiredParameters": [ "GameName" ],
                "OptionalParameters": [ "SoundOn"]
              },
              {
                // One entry for every starter hunt. HGSS keeps its own long-standing event and takes no
                // parameters; every other mode uses the generalized hunt.
                "Name": "Shiny Starter Hunt",
                "RequiredParameters": [ "Mode" ],
                "ConditionalParameters": [
                  {
                    "Name": "PhaseName",
                    "Required": true,
                    "Condition": { "ConditionType": "Eq", "Name": "Mode", "Value": "RS" }
                  },
                  {
                    "Name": "Emulators",
                    "Condition": { "ConditionType": "Neq", "Name": "Mode", "Value": "HGSS" }
                  }
                ],
                "LegCondition": { "ConditionType": "Neq", "Name": "Mode", "Value": "HGSS" },
                "LegParameters": {
                  "Name": "Starter",
                  "RequiredParameters": [ "GameName", "Starter" ],
                  "OptionalParameters": [ "RecordingName", "RequireFemale" ],
                  "ConditionalParameters": [
                    {
                      "Name": "PhaseName",
                      "Required": true,
                      "Condition": { "ConditionType": "Neq", "Name": "Mode", "Value": "RS" }
                    },
                    {
                      "Name": "TrainerName",
                      "Required": true,
                      "Condition": { "ConditionType": "Neq", "Name": "Mode", "Value": "RS" }
                    },
                    {
                      "Name": "TrainerGender",
                      "Condition": { "ConditionType": "Neq", "Name": "Mode", "Value": "RS" }
                    },
                    {
                      "Name": "RivalName",
                      "Required": true,
                      "Condition": { "ConditionType": "Neq", "Name": "Mode", "Value": "RS" }
                    }
                  ],
                  "Choices": {
                    "Starter": [ "Treecko", "Torchic", "Mudkip", "Turtwig", "Chimchar", "Piplup" ],
                    "TrainerGender": [ "Boy", "Girl" ]
                  },
                  "ModeChoices": {
                    "RS": { "Starter": [ "Treecko", "Torchic", "Mudkip" ] },
                    "DP": { "Starter": [ "Turtwig", "Chimchar", "Piplup" ] },
                    "Pt": { "Starter": [ "Turtwig", "Chimchar", "Piplup" ] }
                  }
                }
              },
              {
                "Name": "Wishmaker Jirachi Hunt",
                "RequiredParameters": [ "GameName", "PhaseName" ],
                "GameFilter": { "Flavor": "RS", "TestedOnly": true }
              }
            ]
            """;

        [Fact]
        public void TopLevelOptionsEqualTodaysSpecialEvents()
        {
            // The JSON options the file was read with in production, so the copy parses as it did.
            var options = new JsonSerializerOptions
            {
                Converters = { new JsonStringEnumConverter() },
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };
            var today = JsonSerializer.Deserialize<EventArgumentOptions[]>(TodaysSpecialEvents, options)!;

            var actual = Build().GetTopLevelOptions();

            Assert.Equal(JsonSerializer.Serialize(today, options), JsonSerializer.Serialize(actual, options));
        }

        [Fact]
        public void OnlySlotControlEntriesHaveNoStart()
        {
            Assert.Equal(["Launch Bot", "Launch Bot + Continue", "Resume"], EventRegistry.All.Where(e => e.Start is null).Select(e => e.Name));
        }

        [Fact]
        public void JirachiFilterTakesOnlyTestedRs()
        {
            GameFilter filter = EventRegistry.Get("Wishmaker Jirachi Hunt").Options.GameFilter!;
            static RomInfo Rom(GameFlavor flavor, RevisionSupport support)
                => new("Sapphire", @"D:\R\Sapphire.gba", ".gba", ConsoleType.GBA, flavor, "Pokemon Sapphire", "AXPE", "POKEMON SAPP", "English", 2, support);

            Assert.True(filter.Matches(Rom(GameFlavor.RS, RevisionSupport.Tested)));
            Assert.False(filter.Matches(Rom(GameFlavor.RS, RevisionSupport.SupportedUntested)));
            Assert.False(filter.Matches(Rom(GameFlavor.HGSS, RevisionSupport.Tested)));
        }

        private static IEnumerable<string> DeclaredParameters(EventArgumentOptions action)
        {
            foreach (string p in action.RequiredParameters ?? []) yield return p;
            foreach (string p in action.OptionalParameters ?? []) yield return p;
            foreach (var cp in action.ConditionalParameters) yield return cp.Name;
        }

        [Fact]
        public void EveryConditionNamesAParameterTheActionDeclares()
        {
            foreach (EventArgumentOptions action in EventRegistry.All.Select(e => e.Options))
            {
                string[] declared = DeclaredParameters(action).ToArray();

                foreach (var cp in action.ConditionalParameters)
                {
                    Assert.True(declared.Contains(cp.Condition.Name),
                        $"'{action.Name}': the condition on '{cp.Name}' watches '{cp.Condition.Name}', which the action does not declare.");
                }

                if (action.LegCondition is not null)
                {
                    Assert.True(declared.Contains(action.LegCondition.Name),
                        $"'{action.Name}': the leg condition watches '{action.LegCondition.Name}', which the action does not declare.");
                }
            }
        }

        [Fact]
        public void EveryModeConditionComparesAgainstARealFlavor()
        {
            // The dashboard's mode dropdown emits GameFlavor names, and the server parses them back
            // into the enum. A condition comparing against anything else can never be met.
            IEnumerable<Condition> conditions = EventRegistry.All.Select(e => e.Options).SelectMany(a =>
                a.ConditionalParameters.Select(cp => cp.Condition).Concat(a.LegCondition is null ? [] : new[] { a.LegCondition })
                    .Concat((a.LegParameters?.ConditionalParameters ?? []).Select(cp => cp.Condition)));

            foreach (Condition condition in conditions.Where(c => c.Name == "Mode"))
            {
                Assert.True(Enum.TryParse<GameFlavor>(condition.Value, ignoreCase: true, out _),
                    $"A mode condition compares against '{condition.Value}', which is not a GameFlavor.");
            }
        }

        [Fact]
        public void StarterHunt_BoxesAndEmulatorsShowForEveryModeButHgss()
        {
            EventArgumentOptions hunt = EventRegistry.Get("Shiny Starter Hunt").Options;
            Condition emulators = hunt.ConditionalParameters.Single(cp => cp.Name == "Emulators").Condition;
            ConditionalParameters milestone = hunt.ConditionalParameters.Single(cp => cp.Name == "PhaseName");

            Assert.Equal((ConditionType.Neq, "Mode", "HGSS"), (hunt.LegCondition!.ConditionType, hunt.LegCondition.Name, hunt.LegCondition.Value));
            Assert.Equal((ConditionType.Neq, "Mode", "HGSS"), (emulators.ConditionType, emulators.Name, emulators.Value));
            Assert.Equal((ConditionType.Eq, "Mode", "RS"), (milestone.Condition.ConditionType, milestone.Condition.Name, milestone.Condition.Value));
            Assert.True(milestone.Required);
        }

        [Fact]
        public void StarterBox_DpptFieldsShowOffRs()
        {
            EventArgumentOptions box = EventRegistry.Get("Shiny Starter Hunt").Options.LegParameters!;

            Assert.Equal(["PhaseName", "TrainerName", "TrainerGender", "RivalName"], box.ConditionalParameters.Select(cp => cp.Name));
            Assert.All(box.ConditionalParameters, cp => Assert.Equal((ConditionType.Neq, "Mode", "RS"), (cp.Condition.ConditionType, cp.Condition.Name, cp.Condition.Value)));
            Assert.Equal(["PhaseName", "TrainerName", "RivalName"], box.ConditionalParameters.Where(cp => cp.Required).Select(cp => cp.Name));
        }

        [Fact]
        public void StarterBox_StarterChoicesAreTheShippedConfigsStarters()
        {
            EventArgumentOptions box = EventRegistry.Get("Shiny Starter Hunt").Options.LegParameters!;
            IEnumerable<string> shipped = new[] { GameFlavor.RS, GameFlavor.DP, GameFlavor.Pt }
                .SelectMany(f => StarterHuntConfig.Load(StarterHuntConfig.PathFor(f)).StarterMacros.Keys).Distinct();

            Assert.Equal(shipped, box.Choices!["Starter"]);
            Assert.Equal(["Boy", "Girl"], box.Choices["TrainerGender"]);
        }

        [Fact]
        public void StarterBox_ModeChoicesAreEachFlavorsConfigStarters()
        {
            EventArgumentOptions box = EventRegistry.Get("Shiny Starter Hunt").Options.LegParameters!;
            GameFlavor[] flavors = [GameFlavor.RS, GameFlavor.DP, GameFlavor.Pt];

            Assert.Equal(flavors.Select(f => f.ToString()), box.ModeChoices!.Keys);
            foreach (GameFlavor flavor in flavors)
            {
                Assert.Equal(StarterHuntConfig.Load(StarterHuntConfig.PathFor(flavor)).StarterMacros.Keys, box.ModeChoices[flavor.ToString()]["Starter"]);
            }
        }

        [Fact]
        public void EncounterRangesStayConditionalOnRun()
        {
            EventArgumentOptions[] schemas = [EventRegistry.Get("Wild Encounter").Options, EventRegistry.Get("Chained Encounter").Options.LegParameters!];

            foreach (EventArgumentOptions schema in schemas)
            {
                Assert.Equal(["PhaseName", "TargetType", "EncounterType"], schema.RequiredParameters!);
                foreach (string range in new[] { "xRange", "yRange" })
                {
                    Condition condition = schema.ConditionalParameters.Single(cp => cp.Name == range).Condition;
                    Assert.Equal((ConditionType.Eq, "EncounterType", "Run"), (condition.ConditionType, condition.Name, condition.Value));
                }
            }
        }

        [Fact]
        public void EncounterPickupIsConditionalOnATrainMode()
        {
            EventArgumentOptions[] schemas = [EventRegistry.Get("Wild Encounter").Options, EventRegistry.Get("Chained Encounter").Options.LegParameters!];

            foreach (EventArgumentOptions schema in schemas)
            {
                ConditionalParameters pickup = schema.ConditionalParameters.Single(cp => cp.Name == "Pickup");
                Assert.Equal((ConditionType.Neq, "TrainType", "None"), (pickup.Condition.ConditionType, pickup.Condition.Name, pickup.Condition.Value));
                Assert.True(pickup.HideIfConditionNotMet);
            }
        }

        [Fact]
        public void EncounterCatchShiniesIsOptional()
        {
            EventArgumentOptions[] schemas = [EventRegistry.Get("Wild Encounter").Options, EventRegistry.Get("Chained Encounter").Options.LegParameters!];

            foreach (EventArgumentOptions schema in schemas)
            {
                Assert.Contains("CatchShinies", schema.OptionalParameters!);
                Assert.DoesNotContain(schema.ConditionalParameters, cp => cp.Name == "CatchShinies");
            }
        }

        [Fact]
        public void OnlyTheLegsThatHaveAConditionAreGated()
        {
            foreach (EventArgumentOptions action in EventRegistry.All.Select(e => e.Options).Where(a => a.LegCondition is not null))
            {
                Assert.NotNull(action.LegParameters);
            }
        }
    }
}
