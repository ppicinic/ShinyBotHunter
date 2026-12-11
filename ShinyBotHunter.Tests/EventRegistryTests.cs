using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Factories;
using ShinyBotHunter.Context;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Scripts.Maps;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;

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
            return new BotService(settings, new FakeBotFactory(settings, Task.CompletedTask, profile), provider, null!, null!, null!);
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

            Assert.Equal(["Wild Encounter", "Chained Encounter", "HGSS Togepi Egg", "Static Encounter", "Plan"], names);
        }

        [Fact]
        public async Task RsBotSeesWildEncounterOnly()
        {
            var service = Build(RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>())));
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var names = service.GetAvailableActions(0).Select(a => a.Name).ToList();

            Assert.Equal(["Wild Encounter"], names);
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public async Task DpptBot_ListsNoAction(GameFlavor flavor)
        {
            var metadata = new PokemonMetadataService(null!);
            var service = Build(flavor == GameFlavor.DP ? Games.Dppt.DpptProfile.CreateDp(metadata) : Games.Dppt.DpptProfile.CreatePt(metadata));
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var names = service.GetAvailableActions(0).Select(a => a.Name).ToList();

            Assert.Empty(names);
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

            Assert.Equal(["TrainType"], actions.Single(a => a.Name == "Wild Encounter").OptionalParameters!);
            Assert.Equal(["TrainType"], actions.Single(a => a.Name == "Chained Encounter").LegParameters!.OptionalParameters!);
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
        public void Wait_IsNotARegistryName()
        {
            Assert.DoesNotContain(EventRegistry.All, e => e.Name == Milestones.Plan.Wait);
        }

        [Fact]
        public async Task RsBot_WildEncounterHasNoHuntPlan()
        {
            var service = Build(RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>())));
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var actions = await service.GetBotActionsAsync(0);

            Assert.Equal(["TrainType"], actions.Single(a => a.Name == "Wild Encounter").OptionalParameters!);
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
            // RS as W6 declares it: wild encounters, no navigation.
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
                saveGame: (_, _) => Task.CompletedTask);
            var service = Build(profile);
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var names = service.GetAvailableActions(0).Select(a => a.Name).ToList();

            Assert.Equal(["Wild Encounter"], names);
        }

        [Fact]
        public async Task NavigatingTrainingProfileWithoutTheHgssMembers_ListsWildEncounterOnly()
        {
            // RS as T3b will declare it (FR-18a): navigation, training, wild encounters and the run checks.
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
                saveGame: (_, _) => Task.CompletedTask,
                createNavigatorEvent: _ => throw new NotImplementedException());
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

            var result = await new BotController(service).StartAction(0, args);

            var content = Assert.IsType<ContentResult>(result.Result);
            Assert.Equal(StatusCodes.Status400BadRequest, content.StatusCode);
            Assert.Contains("HasChainedEncounter", content.Content);
            // No GameState was assigned, so no event was built.
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task StarterHuntBesideARunningBot_IsA400()
        {
            var service = Build();
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);
            var args = new NewEventArguments { EventName = "Shiny Starter Hunt", Mode = "RS" };

            var result = await new BotController(service).StartTopLevelAction(args);

            var content = Assert.IsType<ContentResult>(result.Result);
            Assert.Equal(StatusCodes.Status400BadRequest, content.StatusCode);
            Assert.Equal("The shiny starter hunt manages its own emulators, so it has to be the only thing running.", content.Content);
            Assert.Single(service.GetBotDashboardState());
        }

        [Fact]
        public async Task CancelOnMissingPosition_IsA400()
        {
            var result = await new BotController(Build()).CancelAction(3);

            var content = Assert.IsType<ContentResult>(result.Result);
            Assert.Equal(StatusCodes.Status400BadRequest, content.StatusCode);
            Assert.Contains("position 3", content.Content);
        }

        [Fact]
        public async Task RsBot_StaticEncounterIs400NamingHasStaticEncounter()
        {
            var service = Build(RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>())));
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);
            var args = new NewEventArguments { EventName = "Static Encounter", PhaseName = "x", StaticEncounter = "Dialga (Sinjoh Ruins)" };

            var result = await new BotController(service).StartAction(0, args);

            var content = Assert.IsType<ContentResult>(result.Result);
            Assert.Equal(StatusCodes.Status400BadRequest, content.StatusCode);
            Assert.Contains("HasStaticEncounter", content.Content);
            Assert.Equal(EventState.None, service.GetBotDashboardState()[0].EventState);
        }

        [Fact]
        public async Task UnknownTopLevelActionIs400()
        {
            var result = await new BotController(Build()).StartTopLevelAction(new NewEventArguments { EventName = "No Such Action" });

            var content = Assert.IsType<ContentResult>(result.Result);
            Assert.Equal(StatusCodes.Status400BadRequest, content.StatusCode);
        }

        // A verbatim copy of Configs/SpecialEvents/SpecialEvents.json as it was when the registry
        // replaced it. The dashboard renders the top-level forms from these options, so they must
        // not drift from what it rendered before.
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
            // The options the deleted BotService.Init read the file with.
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
        public void OnlyTheLegsThatHaveAConditionAreGated()
        {
            // Chained encounters predate modes and must keep offering their legs unconditionally.
            foreach (EventArgumentOptions action in EventRegistry.All.Select(e => e.Options).Where(a => a.LegCondition is not null))
            {
                Assert.NotNull(action.LegParameters);
            }
        }
    }
}
