using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Plans;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Tests
{
    public class HuntPlanTests
    {
        private static NewEventArguments Wild(string milestone) => new()
        {
            EventName = "Wild Encounter", PhaseName = milestone, TargetType = "ShinyTarget", EncounterType = EncounterType.Run,
        };

        private static NewEventArguments WaitStep() => new() { EventName = "Wait" };

        private static PlanStep Step(SlotCondition[] times, DayOfWeek[] weekdays, NewEventArguments arguments) => new([.. times], [.. weekdays], arguments);

        private static Plan Steps(NewEventArguments @default, params PlanStep[] rules) => new(GameFlavor.HGSS, "Johto nights", [.. rules], @default, false);

        private static readonly HashSet<NewEventArguments> NoneDone = [];

        [Fact]
        public void PlanPick_FirstMatchingRuleWins()
        {
            var first = Step([SlotCondition.Night], [], Wild("1-4 Route 30"));
            var plan = Steps(Wild("2-1 Route 32"), first, Step([SlotCondition.Night], [], Wild("1-5 Route 31")));

            Assert.Same(first.Arguments, plan.Pick(DayOfWeek.Monday, 21, NoneDone));
        }

        [Fact]
        public void PlanPick_NoRuleMatches_IsTheDefault()
        {
            var plan = Steps(Wild("2-1 Route 32"), Step([SlotCondition.Night], [], Wild("1-4 Route 30")));

            Assert.Same(plan.Default, plan.Pick(DayOfWeek.Monday, 12, NoneDone));
        }

        [Fact]
        public void PlanPick_Weekday_MatchesOnlyItsDay()
        {
            var friday = Step([], [DayOfWeek.Friday], Wild("Union Cave"));
            var plan = Steps(Wild("2-1 Route 32"), friday);

            Assert.Same(friday.Arguments, plan.Pick(DayOfWeek.Friday, 12, NoneDone));
            Assert.Same(plan.Default, plan.Pick(DayOfWeek.Thursday, 12, NoneDone));
        }

        [Fact]
        public void PlanPick_EmptyLists_MatchAny()
        {
            var any = Step([], [], Wild("1-4 Route 30"));
            var plan = Steps(Wild("2-1 Route 32"), any);

            Assert.Same(any.Arguments, plan.Pick(DayOfWeek.Sunday, 0, NoneDone));
            Assert.Same(any.Arguments, plan.Pick(DayOfWeek.Wednesday, 12, NoneDone));
        }

        [Theory]
        [InlineData(3, false)]
        [InlineData(4, true)]
        [InlineData(9, true)]
        [InlineData(10, false)]
        public void PlanPick_TimeBoundaries(int hour, bool matches)
        {
            var morning = Step([SlotCondition.Morning], [], Wild("1-4 Route 30"));
            var plan = Steps(Wild("2-1 Route 32"), morning);

            Assert.Same(matches ? morning.Arguments : plan.Default, plan.Pick(DayOfWeek.Monday, hour, NoneDone));
        }

        [Fact]
        public void PlanPick_DoneRuleSkipped_ThenDefault_ThenNull()
        {
            var first = Step([SlotCondition.Night], [], Wild("1-4 Route 30"));
            var second = Step([SlotCondition.Night], [], Wild("1-5 Route 31"));
            var plan = Steps(Wild("2-1 Route 32"), first, second);

            Assert.Same(second.Arguments, plan.Pick(DayOfWeek.Monday, 21, new HashSet<NewEventArguments> { first.Arguments }));
            Assert.Same(plan.Default, plan.Pick(DayOfWeek.Monday, 21, new HashSet<NewEventArguments> { first.Arguments, second.Arguments }));
            Assert.Null(plan.Pick(DayOfWeek.Monday, 21, new HashSet<NewEventArguments> { first.Arguments, second.Arguments, plan.Default }));
        }

        [Fact]
        public void Plan_BsonRoundTrip()
        {
            var run = Wild("1-4 Route 30");
            run.xRange = 2;
            run.TrainType = TrainType.Standard;
            run.Pickup = true;
            run.CatchShinies = true;
            var plan = new Plan(GameFlavor.HGSS, "Johto nights",
                [Step([SlotCondition.Night], [], run), Step([SlotCondition.Morning], [DayOfWeek.Friday, DayOfWeek.Saturday], WaitStep())],
                Wild("2-1 Route 32"), true);
            var document = plan.ToBsonDocument();
            document.InsertAt(0, new BsonElement("_id", ObjectId.GenerateNewId()));
            document["Default"].AsBsonDocument.Remove("CatchShinies");

            var read = BsonSerializer.Deserialize<Plan>(document);

            Assert.Equal((plan.Game, plan.Name, plan.EndWhenComplete), (read.Game, read.Name, read.EndWhenComplete));
            Assert.Equal(2, read.Rules.Count);
            Assert.Equal([SlotCondition.Night], read.Rules[0].Times);
            Assert.Empty(read.Rules[0].Weekdays);
            NewEventArguments readRun = read.Rules[0].Arguments;
            Assert.Equal(("Wild Encounter", "1-4 Route 30", "ShinyTarget", EncounterType.Run), (readRun.EventName, readRun.PhaseName, readRun.TargetType, readRun.EncounterType));
            Assert.Equal((2, (int?)null, TrainType.Standard, true, true), (readRun.xRange, readRun.yRange, readRun.TrainType, readRun.Pickup, readRun.CatchShinies));
            Assert.Equal([SlotCondition.Morning], read.Rules[1].Times);
            Assert.Equal([DayOfWeek.Friday, DayOfWeek.Saturday], read.Rules[1].Weekdays);
            Assert.Equal("Wait", read.Rules[1].Arguments.EventName);
            Assert.Null(read.Rules[1].Arguments.PhaseName);
            Assert.Equal(("Wild Encounter", "2-1 Route 32"), (read.Default.EventName, read.Default.PhaseName));
            Assert.Null(read.Default.CatchShinies);
        }

        [Fact]
        public void Plan_BsonRead_IgnoresAnArgumentFieldNoLongerDefined()
        {
            var document = Steps(Wild("2-1 Route 32"), Step([], [], WaitStep())).ToBsonDocument();
            document.InsertAt(0, new BsonElement("_id", ObjectId.GenerateNewId()));
            document["Default"].AsBsonDocument.Add("Removed", "gone");
            document["Rules"][0]["Arguments"].AsBsonDocument.Add("Removed", 3);

            var read = BsonSerializer.Deserialize<Plan>(document);

            Assert.Equal("2-1 Route 32", read.Default.PhaseName);
            Assert.Equal("Wait", read.Rules[0].Arguments.EventName);
        }

        private static readonly GameCapabilities Hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService()).Capabilities;

        private static readonly StaticLocation[] Statics = [.. MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS")).Values.First()
            .Select(m => m.Static).OfType<StaticLocation>()];

        private static string? Error(Plan plan) => EventRegistry.PlanError(plan, Hgss, new HashSet<string> { "1-4 Route 30" }, Statics);

        private static string? RuleError(NewEventArguments rule) => Error(Steps(WaitStep(), Step([], [], rule)));

        [Fact]
        public void PlanError_ValidPlan_IsNull()
        {
            var run = Wild("1-4 Route 30");
            run.xRange = 2;
            run.yRange = 1;
            var spinTrained = Wild("1-5 Route 31");
            spinTrained.EncounterType = EncounterType.Spin;
            spinTrained.TrainType = TrainType.Standard;
            spinTrained.TargetLevel = 101;
            spinTrained.Pickup = true;
            spinTrained.CatchShinies = true;
            var headbuttSwitch = Wild("2-2 Route 33");
            headbuttSwitch.EncounterType = EncounterType.Headbutt;
            headbuttSwitch.TargetType = "PhaseTarget";
            headbuttSwitch.TrainType = TrainType.Switch;
            headbuttSwitch.SwitchSlot = 2;
            var headbuttUntrained = Wild("2-2 Route 33");
            headbuttUntrained.EncounterType = EncounterType.Headbutt;
            headbuttUntrained.TrainType = TrainType.None;

            Assert.Null(Error(Steps(Wild("2-1 Route 32"), Step([SlotCondition.Night], [], run), Step([], [DayOfWeek.Friday], spinTrained),
                Step([SlotCondition.Morning], [], headbuttSwitch), Step([], [], headbuttUntrained), Step([SlotCondition.Day], [], WaitStep()))));
            Assert.Null(Error(Steps(WaitStep(), Step([SlotCondition.Night], [], run))));
        }

        [Theory]
        [InlineData("Chained Encounter")]
        [InlineData("HGSS Togepi Egg")]
        [InlineData("Plan")]
        [InlineData("Launch Bot")]
        public void PlanError_StepNotYet_Refused(string action)
        {
            Assert.Equal($"Rule 1: {action} cannot be a plan step yet; a step is Wild Encounter or Static Encounter or Wait.", RuleError(new NewEventArguments { EventName = action }));
        }

        [Fact]
        public void StepActions_AreWildStaticAndWait()
        {
            Assert.Equal(["Wild Encounter", "Static Encounter", "Wait"], Plan.StepActions);
        }

        private static NewEventArguments Static(string choice) => new() { EventName = "Static Encounter", PhaseName = "Slugma", StaticEncounter = choice };

        [Fact]
        public void PlanError_StaticStep_Slugma_IsNull()
        {
            Assert.Null(Error(Steps(Static("Slugma (Primo's egg)"), Step([SlotCondition.Night], [], Static("Slugma (Primo's egg)")))));
        }

        [Theory]
        [InlineData("Dialga (Sinjoh Ruins)")]
        [InlineData("Palkia (Sinjoh Ruins)")]
        [InlineData("Giratina (Sinjoh Ruins)")]
        public void PlanError_StaticStep_Sinjoh_Refused(string choice)
        {
            Assert.Equal($"Rule 1: {choice} cannot be a plan step: the Mystri Stage cannot be walked to.", RuleError(Static(choice)));
        }

        [Fact]
        public void PlanError_StaticStep_SinjohDefault_Refused()
        {
            Assert.Equal("The default: Dialga (Sinjoh Ruins) cannot be a plan step: the Mystri Stage cannot be walked to.", Error(Steps(Static("Dialga (Sinjoh Ruins)"))));
        }

        [Fact]
        public void Locations_StaticsInTheDataFilesOrder()
        {
            GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService(),
                MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS")));
            // The action reads only the game profiles.
            var controller = new PhaseMetadataController(null!, null!, null!, null!, null!, null!, new GameProfiles(hgss), null!, null!);

            var locations = Assert.IsAssignableFrom<IEnumerable<object>>(Assert.IsType<OkObjectResult>(controller.GetLocations("HGSS")).Value);

            string[] statics = [.. locations.Where(l => l.GetType().GetProperty("Static")!.GetValue(l) is not null).Select(l => (string)l.GetType().GetProperty("Name")!.GetValue(l)!)];
            Assert.Equal(["Sinjoh Ruins - Dialga", "Sinjoh Ruins - Palkia", "Sinjoh Ruins - Giratina", "Violet City - Primo's Slugma Egg"], statics);
        }

        [Fact]
        public void Locations_RodHasItsFacing()
        {
            GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService(),
                MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS")));
            var controller = new PhaseMetadataController(null!, null!, null!, null!, null!, null!, new GameProfiles(hgss), null!, null!);

            var locations = Assert.IsAssignableFrom<IEnumerable<object>>(Assert.IsType<OkObjectResult>(controller.GetLocations("HGSS")).Value);

            object? Facing(string id)
            {
                object location = locations.Single(l => (string)l.GetType().GetProperty("Id")!.GetValue(l)! == id);
                return location.GetType().GetProperty("Facing")!.GetValue(location);
            }
            Assert.Equal(Direction.Up, Facing("36-oldrod"));
            Assert.Null(Facing("36-land"));
        }

        [Fact]
        public void PlanError_StaticStep_NoChoice_Refused()
        {
            Assert.Equal("Rule 1: Static Encounter needs StaticEncounter.", RuleError(new NewEventArguments { EventName = "Static Encounter", PhaseName = "Slugma" }));
        }

        [Fact]
        public void PlanError_UnknownAction_Refused()
        {
            Assert.Equal("Rule 1: Fly is not an action.", RuleError(new NewEventArguments { EventName = "Fly" }));
        }

        [Fact]
        public void PlanError_NoAction_Refused()
        {
            Assert.Equal("Rule 1 has no action.", RuleError(new NewEventArguments { EventName = " " }));
            Assert.Equal("The default has no action.", Error(Steps(null!)));
        }

        [Fact]
        public void PlanError_UndeclaredParameter_Refused()
        {
            var withPlan = Wild("1-4 Route 30");
            withPlan.HuntPlan = "Johto nights";

            Assert.Equal("Rule 1: HuntPlan is not a parameter of Wild Encounter.", RuleError(withPlan));
            Assert.Equal("Rule 1: PhaseName is not a parameter of Wait.", RuleError(new NewEventArguments { EventName = "Wait", PhaseName = "1-4 Route 30" }));
        }

        [Fact]
        public void PlanError_ConditionUnmet_Refused()
        {
            var pickupUntrained = Wild("1-4 Route 30");
            pickupUntrained.TrainType = TrainType.None;
            pickupUntrained.Pickup = true;
            var spinRange = Wild("1-4 Route 30");
            spinRange.EncounterType = EncounterType.Spin;
            spinRange.xRange = 2;

            Assert.Equal("Rule 1: Pickup applies only when TrainType is not None.", RuleError(pickupUntrained));
            Assert.Equal("Rule 1: xRange applies only when EncounterType is Run.", RuleError(spinRange));
        }

        [Fact]
        public void PlanError_MissingRequired_Refused()
        {
            var noType = Wild("1-5 Route 31");
            noType.EncounterType = null;
            var noMilestone = Wild(" ");

            Assert.Equal("Rule 2: Wild Encounter needs EncounterType.", Error(Steps(WaitStep(), Step([], [], Wild("1-4 Route 30")), Step([], [], noType))));
            Assert.Equal("The default: Wild Encounter needs PhaseName.", Error(Steps(noMilestone)));
        }

        // A step on a milestone with a location may leave out its type; Start hunts it with the location's values.
        [Fact]
        public void PlanError_NoTypeAtALocation_IsNull()
        {
            var noType = Wild("1-4 Route 30");
            noType.EncounterType = null;

            Assert.Null(Error(Steps(noType, Step([], [], noType))));
        }

        [Fact]
        public void PlanError_RangeWithoutType_Refused()
        {
            var rangeOnly = Wild("1-4 Route 30");
            rangeOnly.EncounterType = null;
            rangeOnly.yRange = 1;

            Assert.Equal("Rule 1: yRange applies only when EncounterType is Run.", RuleError(rangeOnly));
        }

        [Fact]
        public void PlanError_MalformedRules_Refused()
        {
            const string sentence = "The plan's rules are malformed: each rule needs its times and weekdays lists.";

            Assert.Equal(sentence, Error(Steps(WaitStep()) with { Rules = null! }));
            Assert.Equal(sentence, Error(Steps(WaitStep()) with { Rules = [null!] }));
            Assert.Equal(sentence, Error(Steps(WaitStep(), new PlanStep(null!, [], WaitStep()))));
            Assert.Equal(sentence, Error(Steps(WaitStep(), new PlanStep([], null!, WaitStep()))));
        }

        [Fact]
        public void PlanError_NoClock_Refused()
        {
            var rs = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>())).Capabilities;

            Assert.Equal("RS has no in-game clock, so it has no plans.", EventRegistry.PlanError(Steps(WaitStep()) with { Game = GameFlavor.RS }, rs, new HashSet<string>(), Statics));
        }

        // The in-use check reads only the entry's event, bot and name, so the event never runs.
        private sealed class IdleEvent : IBotEvent
        {
            public Task ExecuteAsync(GameState state, CancellationToken cancellationToken) => Task.CompletedTask;
        }

        private static KeyValuePair<int, BotAndOrEvent> Hunt(int pos, string? eventName, bool hasEvent = true, GameProfile? profile = null)
            => new(pos, new BotAndOrEvent(new FakeBot(Task.CompletedTask, profile)) { BotPosition = pos, Event = hasEvent ? new IdleEvent() : null, EventName = eventName });

        [Fact]
        public void PlanInUse_RunningHunt_RefusedWithTheSentence()
        {
            var running = Hunt(2, Plan.EventName("Johto"));
            running.Value.EventTask = new TaskCompletionSource().Task;

            Assert.Equal("Johto is in use by the hunt on bot #2; cancel that hunt first.",
                BotService.PlanInUseRefusal([Hunt(0, null, hasEvent: false), running], GameFlavor.HGSS, "Johto"));
        }

        [Fact]
        public void PlanInUse_ParkedHunt_Refused()
        {
            var parked = Hunt(2, Plan.EventName("Johto"));
            parked.Value.GameState = new GameState { Profile = FakeBot.DefaultProfile() };
            parked.Value.GameState.State.Push(EventState.Waiting);

            Assert.Equal("Johto is in use by the hunt on bot #2; cancel that hunt first.",
                BotService.PlanInUseRefusal([parked], GameFlavor.HGSS, "Johto"));
        }

        [Fact]
        public void PlanInUse_FinishedOrOtherPlanOrOtherGame_IsNull()
        {
            var rs = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()));

            // A finished hunt keeps its name but not its event.
            Assert.Null(BotService.PlanInUseRefusal([Hunt(0, Plan.EventName("Johto"), hasEvent: false)], GameFlavor.HGSS, "Johto"));
            Assert.Null(BotService.PlanInUseRefusal([Hunt(0, Plan.EventName("Kanto"))], GameFlavor.HGSS, "Johto"));
            Assert.Null(BotService.PlanInUseRefusal([Hunt(0, "Johto")], GameFlavor.HGSS, "Johto"));
            Assert.Null(BotService.PlanInUseRefusal([Hunt(0, Plan.EventName("Johto"), profile: rs)], GameFlavor.HGSS, "Johto"));
        }

        [Fact]
        public async Task RenamePlan_BlankName_Refused()
        {
            var settings = Options.Create(new ApplicationSettings { MaxEmulators = new() { ["DS"] = 2 } });
            // No provider: the name is refused before the gate and before Mongo.
            var service = new BotService(settings, new FakeBotFactory(settings, Task.CompletedTask, null), null!, null!, null!, null!, NullLogger<BotService>.Instance, NullLogger<BotEventRunner>.Instance);

            var ex = await Assert.ThrowsAsync<ArgumentException>(() => service.RenamePlanAsync(GameFlavor.HGSS, "Johto", " "));

            Assert.Equal("The plan needs a name.", ex.Message);
        }

        [Fact]
        public void PlanEventName_IsWhatStartNames()
        {
            Assert.Equal("Plan Johto", Plan.EventName("Johto"));
        }
    }
}
