using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    // The party blocks are four little-endian move ids, which the stub parser reads back as Move1 to Move4.
    public class HeadbuttAvailabilityTests
    {
        private sealed class MovesParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => new PokemonData
            {
                Move1 = BitConverter.ToUInt16(raw, 0),
                Move2 = BitConverter.ToUInt16(raw, 2),
                Move3 = BitConverter.ToUInt16(raw, 4),
                Move4 = BitConverter.ToUInt16(raw, 6),
                Ability = raw.Length > 8 ? raw[8] : (byte)0,
            };
        }

        private sealed class ThrowingEvent : IBotEvent
        {
            // Faults the returned task rather than throwing, because StartEvent calls this inline.
            public Task ExecuteAsync(GameState state, CancellationToken cancellationToken) =>
                Task.FromException(new InvalidOperationException("Event crashed"));
        }

        private sealed class CountingEvent : IBotEvent
        {
            public int Runs { get; private set; }

            public Task ExecuteAsync(GameState state, CancellationToken cancellationToken)
            {
                Runs++;
                return Task.CompletedTask;
            }
        }

        private const string NoAnswer = "The emulator did not answer within 10 s. Check its window, then start again.";
        private const string NoHeadbutt = "No Pokémon in your party knows Headbutt.";
        private const string ReadFailed = "The party could not be read; try again once the game is in the field.";
        private const string NoPickup = "No Pokémon in your party has the Pickup ability.";
        private const string NeedsTrainMode = "Pickup needs a train mode: the Pokémon must be knocked out, not fled from.";

        private const string NoGoodRod = "The Good Rod is not in your Key Items.";
        private const string BagReadFailed = "The Key Items could not be read; try again once the game is in the field.";

        private static readonly Modality[] AllRods = [Modality.OldRod, Modality.GoodRod, Modality.SuperRod];

        private static readonly NewEventArguments LaunchBot = new() { EventName = "Launch Bot", GameName = "fake.nds" };

        private static byte[] Moves(ushort move1, ushort move2, ushort move3, ushort move4)
            => [.. BitConverter.GetBytes(move1), .. BitConverter.GetBytes(move2), .. BitConverter.GetBytes(move3), .. BitConverter.GetBytes(move4)];

        private static readonly byte[][] WithoutHeadbutt = [Moves(33, 45, 0, 0), Moves(10, 0, 0, 0)];
        private static readonly byte[][] WithHeadbutt = [Moves(33, 45, 0, 0), Moves(10, 0, 0, 0), Moves(52, 43, 98, 29)];
        // ABILITY_PICKUP is 53; the fourth member is party slot 4.
        private static readonly byte[] PickupMember = [.. Moves(10, 0, 0, 0), 53];
        private static readonly byte[][] WithBoth = [.. WithHeadbutt, PickupMember];

        private static async Task<(BotService Service, FakeBot Bot)> LaunchAsync(byte[][] party, Func<Modality[]?>? rodsInBag = null)
        {
            var hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService());
            var profile = new GameProfile(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, new MovesParser(), hgss.BattleParser,
                hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent, hgss.SaveGame,
                createNavigatorEvent: hgss.CreateNavigatorEvent, isPickupMember: hgss.IsPickupMember, rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage,
                createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: (_, _) => Task.FromResult(rodsInBag is null ? AllRods : rodsInBag()),
                readWalkCapability: hgss.ReadWalkCapability);
            var settings = Options.Create(new ApplicationSettings { MaxEmulators = new() { ["DS"] = 2 } });
            var factory = new FakeBotFactory(settings, Task.CompletedTask, profile);
            // A start moves the follows-the-hunt card, so the provider needs an AdminService; nothing here watches it.
            var admin = new AdminService(_ => Task.CompletedTask, () => Task.FromResult<(DashboardConfig Config, Appearance? Appearance)?>(null),
                () => Task.FromResult<DashboardConfig?>(null), _ => Task.CompletedTask, () => Task.FromResult<Appearance?>(null), _ => Task.CompletedTask, NullLogger.Instance);
            // A start releases held phase counts: the provider needs a PokemonPersistenceService, idle with no cache.
            var persistence = new PokemonPersistenceService(null!, null!, NullLogger<PokemonPersistenceService>.Instance);
            var provider = new ServiceCollection().AddLogging().AddSingleton<PokemonStateReader>().AddSingleton(admin).AddSingleton(persistence).BuildServiceProvider();
            // A ROM directory never scanned: no game file has a version, so no phase name is a generated milestone.
            var service = new BotService(settings, factory, provider, null!, new RomInfoService(settings, NullLogger<RomInfoService>.Instance), new GameProfiles(profile), NullLogger<BotService>.Instance, NullLogger<BotEventRunner>.Instance);
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);
            FakeBot bot = factory.Bots[0];
            bot.PartyBlocks = party;
            return (service, bot);
        }

        private static EventArgumentOptions Wild(List<EventArgumentOptions> actions) => actions.Single(a => a.Name == "Wild Encounter");
        private static EventArgumentOptions Chained(List<EventArgumentOptions> actions) => actions.Single(a => a.Name == "Chained Encounter");

        [Fact]
        public async Task HeadbuttAsSlotThreesFourthMove_IsEnabled()
        {
            var (service, _) = await LaunchAsync(WithBoth);

            var actions = await service.GetBotActionsAsync(0);

            Assert.Null(Wild(actions).DisabledChoices);
            Assert.Null(Chained(actions).LegParameters!.DisabledChoices);
        }

        [Fact]
        public async Task NoPartyMemberKnowsHeadbutt_DisablesItWithTheSentence()
        {
            var (service, _) = await LaunchAsync(WithoutHeadbutt);

            var actions = await service.GetBotActionsAsync(0);

            Assert.Equal(NoHeadbutt, Wild(actions).DisabledChoices!["EncounterType"]["Headbutt"]);
            Assert.Equal(NoHeadbutt, Chained(actions).LegParameters!.DisabledChoices!["EncounterType"]["Headbutt"]);
            Assert.Null(actions.Single(a => a.Name == "HGSS Togepi Egg").DisabledChoices);
        }

        [Fact]
        public async Task PartyReadThatThrows_GivesTheReadSentence()
        {
            var (service, bot) = await LaunchAsync(WithHeadbutt);
            bot.PartyReadError = new PartyReadUnavailableException("No party passed validation.");

            var actions = await service.GetBotActionsAsync(0);

            Assert.Equal(ReadFailed, Wild(actions).DisabledChoices!["EncounterType"]["Headbutt"]);
            Assert.Equal(ReadFailed, Chained(actions).LegParameters!.DisabledChoices!["EncounterType"]["Headbutt"]);
            Assert.Equal(ReadFailed, Wild(actions).DisabledChoices!["Pickup"]["true"]);
            await service.GetBotActionsAsync(0);
            Assert.Equal(2, bot.PartyReads);
        }

        [Fact]
        public async Task EmptyParty_GivesTheReadSentenceAndIsNotCached()
        {
            var (service, bot) = await LaunchAsync([]);

            var actions = await service.GetBotActionsAsync(0);
            await service.GetBotActionsAsync(0);

            Assert.Equal(ReadFailed, Wild(actions).DisabledChoices!["EncounterType"]["Headbutt"]);
            Assert.Equal(ReadFailed, Wild(actions).DisabledChoices!["Pickup"]["true"]);
            Assert.Equal(2, bot.PartyReads);
        }

        [Fact]
        public async Task TwoCalls_MakeOneRead()
        {
            var (service, bot) = await LaunchAsync(WithoutHeadbutt);

            await service.GetBotActionsAsync(0);
            await service.GetBotActionsAsync(0);

            Assert.Equal(1, bot.PartyReads);
        }

        [Fact]
        public async Task EventStartAndEnd_ClearTheAnswer()
        {
            var slots = new EmulatorSlotRegistry(2);
            var runner = new BotEventRunner(slots, () => Task.CompletedTask, _ => Task.CompletedTask, NullLogger<BotEventRunner>.Instance);
            var state = new GameState { Profile = FakeBot.DefaultProfile() };
            var entry = new BotAndOrEvent(new FakeBot(Task.CompletedTask)) { GameState = state, PartyRead = Task.FromResult<PokemonState?>(new PokemonState()) };
            slots.Entries[0] = entry;

            await slots.Gate.WaitAsync();
            runner.StartEvent(0, entry, new ThrowingEvent(), state, "Route 33", entry.Bot?.GameFileName, removeWhenDone: false);
            Assert.Null(entry.PartyRead);
            entry.PartyRead = Task.FromResult<PokemonState?>(new PokemonState());
            Task running = entry.EventTask!;
            slots.Gate.Release();
            await running;

            Assert.Null(entry.PartyRead);
        }

        [Fact]
        public async Task GetParty_ClearsTheAnswer()
        {
            var (service, bot) = await LaunchAsync(WithoutHeadbutt);
            await service.GetBotActionsAsync(0);
            bot.PartyBlocks = WithBoth;

            await service.ReloadPartyAsync(0);
            var actions = await service.GetBotActionsAsync(0);

            Assert.Null(Wild(actions).DisabledChoices);
            Assert.Equal(3, bot.PartyReads);
        }

        [Fact]
        public async Task PickupInSlotFour_EnablesIt()
        {
            var (service, _) = await LaunchAsync([.. WithoutHeadbutt, Moves(33, 0, 0, 0), PickupMember]);

            var actions = await service.GetBotActionsAsync(0);

            Assert.False(Wild(actions).DisabledChoices!.ContainsKey("Pickup"));
            Assert.True(Wild(actions).DisabledChoices!.ContainsKey("EncounterType"));
        }

        [Fact]
        public async Task NoPickupMember_DisablesPickupWithTheSentence()
        {
            var (service, _) = await LaunchAsync(WithHeadbutt);

            var actions = await service.GetBotActionsAsync(0);

            Assert.Equal(NoPickup, Wild(actions).DisabledChoices!["Pickup"]["true"]);
            Assert.Equal(NoPickup, Chained(actions).LegParameters!.DisabledChoices!["Pickup"]["true"]);
            Assert.False(Wild(actions).DisabledChoices!.ContainsKey("EncounterType"));
        }

        [Fact]
        public async Task OneReadServesBothAnswers()
        {
            var (service, bot) = await LaunchAsync(WithoutHeadbutt);

            var actions = await service.GetBotActionsAsync(0);

            Assert.Equal(NoHeadbutt, Wild(actions).DisabledChoices!["EncounterType"]["Headbutt"]);
            Assert.Equal(NoPickup, Wild(actions).DisabledChoices!["Pickup"]["true"]);
            Assert.Equal(1, bot.PartyReads);
        }

        [Fact]
        public async Task RegistryOptionsAreNotMutated()
        {
            var (service, _) = await LaunchAsync(WithoutHeadbutt);

            var actions = await service.GetBotActionsAsync(0);

            EventArgumentOptions wild = EventRegistry.Get("Wild Encounter").Options;
            EventArgumentOptions chained = EventRegistry.Get("Chained Encounter").Options;
            Assert.Null(wild.DisabledChoices);
            Assert.Null(chained.LegParameters!.DisabledChoices);
            Assert.NotSame(wild, Wild(actions));
            Assert.NotSame(chained, Chained(actions));
            Assert.NotSame(chained.LegParameters, Chained(actions).LegParameters);
        }

        [Fact]
        public async Task StartWildEncounterWithHeadbutt_ReadsFreshAndIs400()
        {
            var (service, bot) = await LaunchAsync(WithHeadbutt);
            await service.GetBotActionsAsync(0);
            bot.PartyBlocks = WithoutHeadbutt;
            var args = new NewEventArguments { EventName = "Wild Encounter", PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.Headbutt };

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, args));

            Assert.Equal(NoHeadbutt, ex.Message);
            Assert.Equal(2, bot.PartyReads);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task StartChainedEncounterWithAHeadbuttLeg_ReadsFreshAndIs400()
        {
            var (service, bot) = await LaunchAsync(WithHeadbutt);
            await service.GetBotActionsAsync(0);
            bot.PartyBlocks = WithoutHeadbutt;
            var args = new NewEventArguments
            {
                EventName = "Chained Encounter",
                Legs =
                [
                    new() { PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.Spin },
                    new() { PhaseName = "y", TargetType = "ShinyTarget", EncounterType = EncounterType.Headbutt },
                ],
            };

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, args));

            Assert.Equal(NoHeadbutt, ex.Message);
            Assert.Equal(2, bot.PartyReads);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        private static NewEventArguments WildPickup(TrainType trainType) => new()
        {
            EventName = "Wild Encounter", PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.Spin,
            TrainType = trainType, TargetLevel = 101, Pickup = true,
        };

        private static NewEventArguments ChainedPickup(TrainType trainType, EncounterType encounterType) => new()
        {
            EventName = "Chained Encounter",
            Legs =
            [
                new() { PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.Spin },
                new() { PhaseName = "y", TargetType = "ShinyTarget", EncounterType = encounterType, TrainType = trainType, TargetLevel = 101, Pickup = true },
            ],
        };

        [Fact]
        public async Task StartWildEncounterWithPickupAndNoTrainMode_Is400WithoutARead()
        {
            var (service, bot) = await LaunchAsync(WithBoth);

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, WildPickup(TrainType.None)));

            Assert.Equal(NeedsTrainMode, ex.Message);
            Assert.Equal(0, bot.PartyReads);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task StartChainedEncounterWithAPickupLegAndNoTrainMode_Is400WithoutARead()
        {
            var (service, bot) = await LaunchAsync(WithBoth);

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, ChainedPickup(TrainType.None, EncounterType.Headbutt)));

            Assert.Equal(NeedsTrainMode, ex.Message);
            Assert.Equal(0, bot.PartyReads);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task StartWildEncounterWithPickupAndNoPickupMember_ReadsFreshAndIs400()
        {
            var (service, bot) = await LaunchAsync(WithBoth);
            await service.GetBotActionsAsync(0);
            bot.PartyBlocks = WithHeadbutt;

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, WildPickup(TrainType.Standard)));

            Assert.Equal(NoPickup, ex.Message);
            Assert.Equal(2, bot.PartyReads);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task StartChainedEncounterWithAPickupLegAndNoPickupMember_ReadsFreshAndIs400()
        {
            var (service, bot) = await LaunchAsync(WithBoth);
            await service.GetBotActionsAsync(0);
            bot.PartyBlocks = WithHeadbutt;

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, ChainedPickup(TrainType.Standard, EncounterType.Spin)));

            Assert.Equal(NoPickup, ex.Message);
            Assert.Equal(2, bot.PartyReads);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task StartChainedEncounterWithPickupInSlotFour_PassesTheGuards()
        {
            var (service, bot) = await LaunchAsync(WithBoth);
            var args = new NewEventArguments
            {
                EventName = "Chained Encounter",
                Legs = [new() { PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.Headbutt, TrainType = TrainType.Standard, TargetLevel = 101, Pickup = true }],
            };

            var result = await new BotController(service).StartAction(0, args);

            // Chained reads no game file, so Start passes the guards (one party read) and returns; the chain then fails
            // at once in OrchestratorEvent's constructor, since the stub provider has no PokemonMetadataService.
            Assert.IsType<OkObjectResult>(result.Result);
            Assert.Equal(1, bot.PartyReads);
            await service.CancelBotOrEventAsync(0);
        }

        [Fact]
        public async Task StartWildEncounterWithPickupInSlotFour_PassesTheGuards()
        {
            var (service, bot) = await LaunchAsync(WithBoth);

            // The stub provider cannot build the event, so it fails after the guards.
            var ex = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => new BotController(service).StartAction(0, WildPickup(TrainType.Standard)));

            Assert.DoesNotContain(NeedsTrainMode, ex.Message);
            Assert.DoesNotContain(NoPickup, ex.Message);
            Assert.Equal(1, bot.PartyReads);
        }

        [Fact]
        public void ChainedLegCarriesPickup()
        {
            var state = new GameState { Profile = FakeBot.DefaultProfile() };

            ChainedOrchestratorEvent.ApplyLeg(state, new EventLeg(null!, "a", new EncounterParams(EncounterType.Spin), TrainType.Standard, 101, null, Pickup: true));
            Assert.True(state.Pickup);
            ChainedOrchestratorEvent.ApplyLeg(state, new EventLeg(null!, "b", new EncounterParams(EncounterType.Spin), TrainType.Standard, 101, null));

            Assert.False(state.Pickup);
        }

        private static readonly GameProfile HgssWithNoMaps = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService());

        private static (FakeBot Bot, IServiceProvider Provider) ForAWildStart()
        {
            var settings = Options.Create(new ApplicationSettings());
            var metadata = new PokemonMetadataService(null!);
            var provider = new ServiceCollection().AddLogging().AddSingleton<PokemonStateReader>().AddSingleton(metadata).AddSingleton<LiveRates>()
                .AddSingleton(new PokemonPersistenceService(null!, null!, NullLogger<PokemonPersistenceService>.Instance))
                .AddSingleton(new PhaseInfoService(null!, null!)).AddSingleton(new RomInfoService(settings, NullLogger<RomInfoService>.Instance)).BuildServiceProvider();
            return (new FakeBot(Task.CompletedTask, HgssWithNoMaps), provider);
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(null, false)]
        public async Task WildEncounterRequest_CarriesCatchShiniesToTheGameState(bool? asked, bool expected)
        {
            var (bot, provider) = ForAWildStart();
            NewEventArguments args = new() { EventName = "Wild Encounter", PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.Spin, CatchShinies = asked };

            var (_, state, _) = await WildStart.StartWildEncounter(new(args, bot, 0, [], _ => { }, provider, () => Task.CompletedTask, NullLogger.Instance));

            Assert.Equal(expected, state.CatchShinies);
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(null, false)]
        public async Task PlanStep_CarriesCatchShiniesToTheGameState(bool? asked, bool expected)
        {
            var (bot, provider) = ForAWildStart();
            NewEventArguments step = new() { EventName = "Wild Encounter", PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.Spin, CatchShinies = asked };
            var state = new GameState { Profile = bot.Profile };

            var (leg, _, _) = await new WildStart(provider, NullLogger.Instance).BuildWildLegAsync(bot, step, planStep: true);
            ChainedOrchestratorEvent.ApplyLeg(state, leg);

            Assert.Equal(expected, state.CatchShinies);
        }

        [Fact]
        public void ChainedLegCarriesCatchShinies()
        {
            var state = new GameState { Profile = FakeBot.DefaultProfile() };

            ChainedOrchestratorEvent.ApplyLeg(state, new EventLeg(null!, "a", new EncounterParams(EncounterType.Spin), TrainType.None, null, null, CatchShinies: true));
            Assert.True(state.CatchShinies);
            ChainedOrchestratorEvent.ApplyLeg(state, new EventLeg(null!, "b", new EncounterParams(EncounterType.Spin), TrainType.None, null, null));

            Assert.False(state.CatchShinies);
        }

        [Fact]
        public async Task StartWithHeadbuttWhenThePartyCannotBeRead_Is400WithTheReadSentence()
        {
            var (service, bot) = await LaunchAsync(WithHeadbutt);
            bot.PartyReadError = new PartyReadUnavailableException("No party passed validation.");
            var args = new NewEventArguments { EventName = "Wild Encounter", PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.Headbutt };

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, args));

            Assert.Equal(ReadFailed, ex.Message);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task ARodNotInTheBag_GreysItsTypeOnly()
        {
            var (service, _) = await LaunchAsync(WithBoth, () => [Modality.OldRod, Modality.SuperRod]);

            var actions = await service.GetBotActionsAsync(0);

            foreach (var disabled in new[] { Wild(actions).DisabledChoices!, Chained(actions).LegParameters!.DisabledChoices! })
            {
                Assert.Equal(["EncounterType"], disabled.Keys);
                Assert.Equal(new() { ["FishGoodRod"] = NoGoodRod }, disabled["EncounterType"]);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task BagThatDoesNotRead_GreysTheThreeTypes(bool timesOut)
        {
            var (service, _) = await LaunchAsync(WithBoth, () => timesOut ? throw FakeBot.HttpClientTimeoutAfterRetries() : null);

            var disabled = Wild(await service.GetBotActionsAsync(0)).DisabledChoices!["EncounterType"];

            Assert.Equal(new() { ["FishOldRod"] = BagReadFailed, ["FishGoodRod"] = BagReadFailed, ["FishSuperRod"] = BagReadFailed }, disabled);
        }

        [Fact]
        public async Task PartyThatDoesNotRead_MakesNoBagRead()
        {
            int bagReads = 0;
            var (service, bot) = await LaunchAsync(WithBoth, () => { bagReads++; return AllRods; });
            bot.PartyReadError = new PartyReadUnavailableException("No party passed validation.");

            var disabled = Wild(await service.GetBotActionsAsync(0)).DisabledChoices!["EncounterType"];

            Assert.Equal(new() { ["Headbutt"] = ReadFailed, ["FishOldRod"] = ReadFailed, ["FishGoodRod"] = ReadFailed, ["FishSuperRod"] = ReadFailed }, disabled);
            Assert.Equal(0, bagReads);
        }

        [Fact]
        public async Task ARodPickedUp_ShowsOnTheNextCall()
        {
            Modality[] rods = [Modality.OldRod, Modality.SuperRod];
            var (service, bot) = await LaunchAsync(WithBoth, () => rods);
            Assert.Equal(NoGoodRod, Wild(await service.GetBotActionsAsync(0)).DisabledChoices!["EncounterType"]["FishGoodRod"]);
            rods = AllRods;

            var actions = await service.GetBotActionsAsync(0);

            Assert.Null(Wild(actions).DisabledChoices);
            Assert.Equal(1, bot.PartyReads);
        }

        private static NewEventArguments Fishing(bool chained, EncounterType type) => chained
            ? new()
            {
                EventName = "Chained Encounter",
                Legs =
                [
                    new() { PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.FishOldRod },
                    new() { PhaseName = "y", TargetType = "ShinyTarget", EncounterType = type },
                ],
            }
            : new() { EventName = "Wild Encounter", PhaseName = "x", TargetType = "ShinyTarget", EncounterType = type };

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task StartWithARodNotInTheBag_ReadsFreshAndIs400(bool chained)
        {
            int bagReads = 0;
            Modality[] rods = AllRods;
            var (service, _) = await LaunchAsync(WithBoth, () => { bagReads++; return rods; });
            await service.GetBotActionsAsync(0);
            rods = [Modality.OldRod];

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, Fishing(chained, EncounterType.FishGoodRod)));

            Assert.Equal(NoGoodRod, Filtered(ex).Value);
            Assert.Equal(2, bagReads);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task StartWithFishingWhenTheBagCannotBeRead_Is400(bool timesOut)
        {
            var (service, _) = await LaunchAsync(WithBoth, () => timesOut ? throw FakeBot.HttpClientTimeoutAfterRetries() : null);

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, Fishing(false, EncounterType.FishOldRod)));

            Assert.Equal(BagReadFailed, Filtered(ex).Value);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Theory]
        [InlineData(EncounterType.FishOldRod, "fish with the Old Rod")]
        [InlineData(EncounterType.FishGoodRod, "fish with the Good Rod")]
        [InlineData(EncounterType.FishSuperRod, "fish with the Super Rod")]
        [InlineData(EncounterType.Headbutt, "headbutt")]
        public void HowHunted_NamesTheRod(EncounterType type, string words)
        {
            Assert.Equal(words, WildStart.HowHunted(new EncounterParams(type)));
        }

        private static BadRequestObjectResult Filtered(Exception ex)
        {
            var context = new ExceptionContext(new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), []) { Exception = ex };
            new ControllerExceptionFilter(NullLogger<ControllerExceptionFilter>.Instance).OnException(context);
            return Assert.IsType<BadRequestObjectResult>(context.Result);
        }

        [Fact]
        public async Task StartWithHeadbuttWhenThePartyReadTimesOut_Is400WithTheReadSentence()
        {
            var (service, bot) = await LaunchAsync(WithHeadbutt);
            bot.PartyReadError = FakeBot.HttpClientTimeoutAfterRetries();
            var args = new NewEventArguments { EventName = "Wild Encounter", PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.Headbutt };

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, args));

            Assert.Equal(ReadFailed, Filtered(ex).Value);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task StartWithPickupWhenThePartyReadTimesOut_Is400WithTheReadSentence()
        {
            var (service, bot) = await LaunchAsync(WithBoth);
            bot.PartyReadError = FakeBot.HttpClientTimeoutAfterRetries();

            var ex = await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartAction(0, WildPickup(TrainType.Standard)));

            Assert.Equal(ReadFailed, Filtered(ex).Value);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task StartWhenTheEmulatorDoesNotAnswer_Is400BeforeThePartyIsRead()
        {
            var (service, bot) = await LaunchAsync(WithHeadbutt);
            bot.Memory = (_, _) => throw FakeBot.HttpClientTimeoutAfterRetries();
            var args = new NewEventArguments { EventName = "Wild Encounter", PhaseName = "x", TargetType = "ShinyTarget", EncounterType = EncounterType.Headbutt };

            var ex = await Assert.ThrowsAnyAsync<InvalidOperationException>(() => new BotController(service).StartAction(0, args));

            Assert.Equal(NoAnswer, Filtered(ex).Value);
            Assert.Equal(0, bot.PartyReads);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task ResumeWhenTheEmulatorDoesNotAnswer_StillRestartsTheParkedHunt()
        {
            var (service, bot) = await LaunchAsync(WithHeadbutt);
            bot.Memory = (_, _) => throw FakeBot.HttpClientTimeoutAfterRetries();
            var slots = (EmulatorSlotRegistry)typeof(BotService).GetField("slots", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(service)!;
            var parked = new CountingEvent();
            slots.Entries[0].Event = parked;
            slots.Entries[0].GameState = new GameState { Profile = bot.Profile };
            slots.Entries[0].GameState!.State.Push(EventState.Waiting);

            var result = await new BotController(service).StartAction(0, new NewEventArguments { EventName = "Resume" });

            Assert.IsType<OkObjectResult>(result.Result);
            Assert.Equal(1, parked.Runs);
        }
    }
}
