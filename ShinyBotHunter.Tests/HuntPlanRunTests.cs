using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Factories;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Scripts.Maps;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.Tests
{
    // A saved plan's run (R6b) through PlanEvent's seam: each step's hunt is a scripted function in place of an orchestrator,
    // which resolves services that open a database. The clock is the real HGSS read over the fake bot's chain blocks.
    public class HuntPlanRunTests
    {
        private static readonly HgssPointerService Table = new();
        private const string PlanName = "Johto nights";
        private const string Route30 = "1-4 Route 30", Route32 = "2-1 Route 32";

        // A Morning rule that flees on Route 30, and a default that trains to 30 with Pickup on Route 32; both have an anchor.
        private static readonly EventLeg MorningLeg = new(new ShinyTarget(), Route30, new EncounterParams(EncounterType.Run, 2, 0), TrainType.None, null, null);
        private static readonly EventLeg DefaultLeg = new(new ShinyTarget(), Route32, new EncounterParams(EncounterType.Run, 0, 2), TrainType.Standard, 30, null, Pickup: true);
        private static readonly MilestoneAnchor MorningAnchor = new(new Anchor(29, 10, 20, 0, 2), Direction.None);
        private static readonly MilestoneAnchor DefaultAnchor = new(new Anchor(36, 458, 339, 2, 0), Direction.Down);

        private static NewEventArguments Wild(string milestone) => new() { EventName = "Wild Encounter", PhaseName = milestone };

        // The plan and its steps as Start resolves them; the bodies are the plan's own, so the run tells steps apart by them.
        private static (Plan Plan, (NewEventArguments, string, EventLeg?, MilestoneAnchor?, StaticLocation?)[] Steps) MorningOn30(bool endWhenComplete = false)
        {
            NewEventArguments morning = Wild(Route30), @default = Wild(Route32);
            Plan plan = new(GameFlavor.HGSS, PlanName, [new PlanStep([SlotCondition.Morning], [], morning)], @default, endWhenComplete);
            return (plan, [(morning, Route30, MorningLeg, MorningAnchor, null), (@default, Route32, DefaultLeg, DefaultAnchor, null)]);
        }

        // Night is Wait; any other time is the default.
        private static (Plan Plan, (NewEventArguments, string, EventLeg?, MilestoneAnchor?, StaticLocation?)[] Steps) WaitAtNight()
        {
            NewEventArguments wait = new() { EventName = Plan.Wait }, @default = Wild(Route32);
            Plan plan = new(GameFlavor.HGSS, PlanName, [new PlanStep([SlotCondition.Night], [], wait)], @default, false);
            return (plan, [(wait, Plan.Wait, null, null, null), (@default, Route32, DefaultLeg, DefaultAnchor, null)]);
        }

        // The clock reads Thursday at the scripted hours in order, the last one repeating; each read is counted.
        private sealed class Clock(params int[] hours)
        {
            public List<int> Hours { get; } = [.. hours];
            public int Reads { get; private set; }
            public Action<int>? OnRead { get; set; }

            public ChainBlockResult[] Read(IReadOnlyList<ChainBlockRequest> blocks)
            {
                int hour = Hours[Math.Min(Reads, Hours.Count - 1)];
                Reads++;
                OnRead?.Invoke(Reads);
                return [new(ChainBlockStatus.Ok, 0, [.. BitConverter.GetBytes(4u), .. BitConverter.GetBytes((uint)hour)]), new(ChainBlockStatus.NullPointer, 0, [])];
            }
        }

        private static FakeBot BotWith(Clock clock, List<string> pressed)
        {
            FakeBot bot = new(Task.CompletedTask) { ChainBlocks = clock.Read, Pressed = pressed.Add };
            bot.State = new HgssFieldSystemStateReader(bot, Table);
            return bot;
        }

        // An AdminService from its test constructor with a follows-the-hunt card on the bot's file, so each follow is one push.
        private static async Task<(IServiceProvider Provider, List<DashboardConfig> Pushes)> ProviderAsync()
        {
            List<DashboardConfig> pushes = [];
            AdminService admin = new(c => { pushes.Add(c); return Task.CompletedTask; }, () => Task.FromResult<(DashboardConfig, Appearance?)?>(null),
                () => Task.FromResult<DashboardConfig?>(null), _ => Task.CompletedTask, () => Task.FromResult<Appearance?>(null), _ => Task.CompletedTask, NullLogger.Instance);
            await admin.SubscribeGamePhaseAsync("HGSS", "none yet", "fake.nds", followsHunt: true);
            pushes.Clear();
            return (new ServiceCollection().AddSingleton(admin).BuildServiceProvider(), pushes);
        }

        private static string[] Follows(List<DashboardConfig> pushes) => [.. pushes.Select(c => c.GamePhases.Single(p => p.followsHunt).phase)];

        // What a step's hunt saw when it first ran.
        private sealed record Entry(EventLeg Leg, MilestoneAnchor? Anchor, TrainType TrainType, int? TargetLevel, bool Pickup, bool TrainingComplete,
            BattleMode OriginalBattleMode, BattleMode BattleMode, int StartMapId, int StartX, int StartY, EventState[] Stack, string Milestone);

        private delegate EventState Step(EventLeg leg, Func<GameState, bool> endsHere, GameState state, int call);

        // The seam's hunt: each hunt made is recorded with what it saw on its first run; every run calls the script with the
        // hunt's leg, the plan's hook and that hunt's call number, and leaves the script's state on top, as a hunt returns.
        private static Func<EventLeg, MilestoneAnchor?, Func<GameState, bool>, Func<GameState, CancellationToken, Task<EventState>>> Hunt(List<Entry> made, Step step)
            => (leg, anchor, endsHere) =>
            {
                int calls = 0;
                return (s, _) =>
                {
                    if (calls == 0)
                    {
                        made.Add(new Entry(leg, anchor, s.TrainType, s.TargetLevel, s.Pickup, s.TrainingComplete, s.OriginalBattleMode, s.BattleMode,
                            s.StartMapId, s.StartX, s.StartY, [.. s.State], s.Milestone));
                    }
                    EventState result = step(leg, endsHere, s, ++calls);
                    s.SwapState(result);
                    return Task.FromResult(result);
                };
            };

        // A decision of the hunt on the clock at this hour: the hook is asked as the real decision asks it, and a true ends the
        // hunt with Complete.
        private static EventState DecideAt(GameState state, Func<GameState, bool> endsHere, int hour, EventState otherwise, int weekday = 4)
        {
            state.RatesSeen = new RateInputs(weekday, hour, null, null, 0, 12, false);
            return endsHere(state) ? EventState.Complete : otherwise;
        }

        private static GameState StartState(FakeBot bot)
        {
            GameState state = new() { Bot = bot, Profile = bot.Profile };
            state.State.Push(EventState.Init);
            return state;
        }

        // What a static step's egg saw when it first ran.
        private sealed record EggEntry(StaticLocation Location, string Milestone, string StateMilestone, PersistPokemonData? TargetPokemon, EventState[] Stack);

        private delegate EventState EggStep(Func<DayOfWeek, int, bool> endsAt, GameState state, int call);

        // The seam's egg, as Hunt: each egg made is recorded with what it saw on its first run; every run calls the script with
        // the plan's hook and that egg's call number, and leaves the script's state on top.
        private static Func<StaticLocation, string, Func<DayOfWeek, int, bool>, Func<GameState, CancellationToken, Task<EventState>>> Egg(List<EggEntry> made, EggStep step)
            => (location, milestone, endsAt) =>
            {
                int calls = 0;
                return (s, _) =>
                {
                    if (calls == 0)
                    {
                        made.Add(new EggEntry(location, milestone, s.Milestone, s.TargetPokemon, [.. s.State]));
                    }
                    EventState result = step(endsAt, s, ++calls);
                    s.SwapState(result);
                    return Task.FromResult(result);
                };
            };

        private static PlanEvent Event(IServiceProvider provider, (Plan Plan, (NewEventArguments, string, EventLeg?, MilestoneAnchor?, StaticLocation?)[] Steps) plan,
            Func<EventLeg, MilestoneAnchor?, Func<GameState, bool>, Func<GameState, CancellationToken, Task<EventState>>> hunt, TimeSpan? stale = null,
            Func<StaticLocation, string, Func<DayOfWeek, int, bool>, Func<GameState, CancellationToken, Task<EventState>>>? egg = null,
            IEnumerable<NewEventArguments>? doneAtStart = null)
            => new(provider, plan.Plan, plan.Steps, doneAtStart ?? [], hunt, egg ?? Egg([], (_, _, _) => EventState.Waiting), TimeSpan.Zero, stale ?? TimeSpan.FromMinutes(65));

        [Fact]
        public async Task Start_RunsTheStepTheClockPicks()
        {
            var (provider, pushes) = await ProviderAsync();
            Clock clock = new(9);
            List<string> pressed = [];
            GameState state = StartState(BotWith(clock, pressed));
            List<Entry> made = [];
            PlanEvent plan = Event(provider, MorningOn30(), Hunt(made, (_, _, _, _) => EventState.Waiting));

            EventState result = await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Waiting, result);
            Entry hunt = Assert.Single(made);
            Assert.Same(MorningLeg, hunt.Leg);
            Assert.Same(MorningAnchor, hunt.Anchor);
            Assert.Equal((TrainType.None, false), (hunt.TrainType, hunt.Pickup));
            Assert.Equal((-1, -1, -1), (hunt.StartMapId, hunt.StartX, hunt.StartY));
            Assert.Equal([EventState.Init], hunt.Stack);
            Assert.Equal([Route30], Follows(pushes));
            Assert.Equal(Route30, plan.StepName);
            Assert.Equal(1, clock.Reads);
        }

        // Acceptance: the flee step's decision at 10:00 ends its hunt, and the default's hunt starts training with Pickup.
        [Fact]
        public async Task Switch_FleeToTrainWithPickup_AtTheBoundary()
        {
            var (provider, pushes) = await ProviderAsync();
            Clock clock = new(9, 10);
            GameState state = StartState(BotWith(clock, []));
            state.StartMapId = 29;
            List<Entry> made = [];
            bool? morningPickedAgain = null;
            PlanEvent plan = Event(provider, MorningOn30(), Hunt(made, (leg, endsHere, s, _) =>
            {
                if (leg == MorningLeg)
                {
                    return DecideAt(s, endsHere, 10, EventState.Waiting);
                }
                // Asked at 9h and parked: the Morning step was switched away from, not done, so the plan would pick it again.
                morningPickedAgain = DecideAt(s, endsHere, 9, EventState.Waiting) == EventState.Complete;
                return EventState.Waiting;
            }));

            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([MorningLeg, DefaultLeg], made.Select(m => m.Leg));
            Entry train = made[1];
            Assert.Equal((TrainType.Standard, 30, true), (train.TrainType, train.TargetLevel, train.Pickup));
            Assert.Equal((BattleMode.Battle, BattleMode.Battle), (train.OriginalBattleMode, train.BattleMode));
            Assert.Equal((-1, -1, -1), (train.StartMapId, train.StartX, train.StartY));
            Assert.Equal([EventState.Init], train.Stack);
            Assert.Equal([Route30, Route32], Follows(pushes));
            Assert.Equal(Route32, plan.StepName);
            Assert.True(morningPickedAgain);
        }

        [Fact]
        public async Task SameStep_AtTheDecision_DoesNotEnd()
        {
            var (provider, _) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(9), []));
            List<Entry> made = [];
            EventState? decided = null;
            PlanEvent plan = Event(provider, MorningOn30(), Hunt(made, (_, endsHere, s, _) => (decided = DecideAt(s, endsHere, 9, EventState.Waiting)).Value));

            EventState result = await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Waiting, decided);
            Assert.Equal(EventState.Waiting, result);
            Assert.Single(made);
        }

        // Acceptance (default 8): a step whose hunt ended on its own is skipped for the rest of the run.
        [Fact]
        public async Task CompleteStep_IsSkipped()
        {
            var (provider, _) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(9), []));
            List<Entry> made = [];
            EventState? defaultDecided = null;
            PlanEvent plan = Event(provider, MorningOn30(), Hunt(made, (leg, endsHere, s, _) => leg == MorningLeg
                ? EventState.Complete
                : (defaultDecided = DecideAt(s, endsHere, 9, EventState.Waiting)).Value));

            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([MorningLeg, DefaultLeg], made.Select(m => m.Leg));
            // Still Morning at 9h, and the default's decision does not end: the Morning step is not picked again.
            Assert.Equal(EventState.Waiting, defaultDecided);
        }

        // Default 8: returning to a training step is a new hunt with the step's own target level, not a done step.
        [Fact]
        public async Task TrainingStep_ReturnedTo_KeepsItsTargetLevel()
        {
            var (provider, _) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(12, 4, 10), []));
            List<Entry> made = [];
            PlanEvent plan = Event(provider, MorningOn30(), Hunt(made, (leg, endsHere, s, call) =>
            {
                if (leg == MorningLeg)
                {
                    return DecideAt(s, endsHere, 10, EventState.Waiting);
                }
                if (made.Count(m => m.Leg == DefaultLeg) == 1)
                {
                    s.TrainingComplete = true;
                    return DecideAt(s, endsHere, 4, EventState.Waiting, weekday: 5);
                }
                return EventState.Waiting;
            }));

            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([DefaultLeg, MorningLeg, DefaultLeg], made.Select(m => m.Leg));
            Assert.Equal((30, false), (made[2].TargetLevel, made[2].TrainingComplete));
        }

        // Acceptance (no switch mid-battle): a hunt parked in Waiting is not ended though the clock has crossed the boundary;
        // Resume carries on the same hunt, and the switch comes only at its decision.
        [Fact]
        public async Task ClockCrossesTheBoundaryMidBattle_HuntIsNotEnded()
        {
            var (provider, pushes) = await ProviderAsync();
            Clock clock = new(9, 10);
            GameState state = StartState(BotWith(clock, []));
            List<Entry> made = [];
            int morningCalls = 0;
            PlanEvent plan = Event(provider, MorningOn30(), Hunt(made, (leg, endsHere, s, call) =>
            {
                if (leg != MorningLeg)
                {
                    return EventState.Waiting;
                }
                morningCalls = call;
                // The first run parks in a battle's trainer stop with the clock already at 10h; the resumed run reaches its decision.
                return call == 1 ? EventState.Waiting : DecideAt(s, endsHere, 10, EventState.Waiting);
            }));

            EventState parked = await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Waiting, parked);
            Assert.Single(made);
            Assert.Equal(1, clock.Reads);
            Assert.Equal([Route30], Follows(pushes));

            state.SwapState(EventState.Resume);
            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(2, morningCalls);
            Assert.Equal([MorningLeg, DefaultLeg], made.Select(m => m.Leg));
        }

        // Rule 16: Wait presses nothing, and ends when the clock picks a step.
        [Fact]
        public async Task Wait_PressesNothing_EndsWhenTheClockPicksAStep()
        {
            var (provider, pushes) = await ProviderAsync();
            Clock clock = new(21, 21, 4);
            List<string> pressed = [];
            FakeBot bot = BotWith(clock, pressed);
            GameState state = StartState(bot);
            List<Entry> made = [];
            List<(string, EventState)> atRead = [];
            PlanEvent plan = Event(provider, WaitAtNight(), Hunt(made, (_, _, _, _) => EventState.Waiting));
            clock.OnRead = _ => atRead.Add((plan.StepName, state.State.Peek()));

            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(3, clock.Reads);
            Assert.Equal([DefaultLeg], made.Select(m => m.Leg));
            // During the Wait the dashboard reads Running, which offers no action and no Resume.
            Assert.Equal([("", EventState.Init), (Plan.Wait, EventState.Running), (Plan.Wait, EventState.Running)], atRead);
            Assert.Equal([EventState.Init], made[0].Stack);
            Assert.Empty(bot.Macros);
            Assert.Empty(pressed);
            Assert.Equal([Route32], Follows(pushes));
        }

        [Fact]
        public async Task Wait_ClockStale_ParksWithTheSentence_ResumeReentersThePlan()
        {
            var (provider, _) = await ProviderAsync();
            Clock clock = new(21);
            GameState state = StartState(BotWith(clock, []));
            List<Entry> made = [];
            PlanEvent plan = Event(provider, WaitAtNight(), Hunt(made, (_, _, _, _) => EventState.Waiting), stale: TimeSpan.Zero);

            EventState parked = await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Waiting, parked);
            Assert.Equal([EventState.Waiting], state.State);
            Assert.Empty(made);

            clock.Hours[0] = 4;
            state.SwapState(EventState.Resume);
            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Entry hunt = Assert.Single(made);
            Assert.Same(DefaultLeg, hunt.Leg);
            Assert.Equal([EventState.Init], hunt.Stack);
        }

        [Fact]
        public async Task Wait_Cancelled_Ends()
        {
            var (provider, _) = await ProviderAsync();
            using CancellationTokenSource cts = new();
            Clock clock = new(21) { OnRead = _ => cts.Cancel() };
            GameState state = StartState(BotWith(clock, []));
            List<Entry> made = [];
            PlanEvent plan = Event(provider, WaitAtNight(), Hunt(made, (_, _, _, _) => EventState.Waiting));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plan.ExecuteWithResultAsync(state, cts.Token));

            Assert.Empty(made);
        }

        // Default 9: with endWhenComplete, the plan ends once every shiny-hunt step's hunt has ended on its own.
        [Fact]
        public async Task EndWhenComplete_EveryShinyStepDone_EndsThePlan()
        {
            var (provider, _) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(9), []));
            List<Entry> made = [];
            PlanEvent plan = Event(provider, MorningOn30(endWhenComplete: true), Hunt(made, (_, _, _, _) => EventState.Complete));

            EventState result = await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Complete, result);
            Assert.Equal([MorningLeg, DefaultLeg], made.Select(m => m.Leg));
            Assert.Equal([EventState.Complete], state.State);
        }

        // Default 9: without it, nothing open is a Wait, which reads the clock again until cancelled.
        [Fact]
        public async Task EndWhenComplete_False_NothingOpen_Waits()
        {
            var (provider, _) = await ProviderAsync();
            using CancellationTokenSource cts = new();
            Clock clock = new(9) { OnRead = reads => { if (reads == 4) cts.Cancel(); } };
            GameState state = StartState(BotWith(clock, []));
            List<Entry> made = [];
            PlanEvent plan = Event(provider, MorningOn30(), Hunt(made, (_, _, _, _) => EventState.Complete));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plan.ExecuteWithResultAsync(state, cts.Token));

            Assert.Equal([MorningLeg, DefaultLeg], made.Select(m => m.Leg));
            Assert.Equal(4, clock.Reads);
            Assert.Equal(Plan.Wait, plan.StepName);
        }

        // Default 7: a step's Start refusal is re-thrown with the step's label and its own type, so it stays a 400. Plan Start
        // itself loads the plan from Mongo, so it is not driven here.
        [Fact]
        public async Task StartPlan_StepRefusal_NamesTheStepAndKeepsItsType()
        {
            var argument = await Assert.ThrowsAsync<ArgumentException>(() => BotService.RefusedAsStepAsync<int>("The default",
                () => throw new ArgumentException("No Pokémon in the party has Pickup.")));
            var invalid = await Assert.ThrowsAsync<InvalidOperationException>(() => BotService.RefusedAsStepAsync<int>("Rule 2",
                () => throw new InvalidOperationException("The anchor is not set.")));

            Assert.Equal("The default: No Pokémon in the party has Pickup.", argument.Message);
            Assert.Equal("Rule 2: The anchor is not set.", invalid.Message);
            Assert.Equal(7, await BotService.RefusedAsStepAsync("Rule 1", () => Task.FromResult(7)));
        }

        private const string Slugma = "Slugma";
        private static readonly GameProfile HgssData = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()), new GraphService(),
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS")));
        private static readonly StaticLocation Primo = BotService.StaticLocationFor(HgssData, "Slugma (Primo's egg)");

        // A static step as plan Start builds it: the walk leg and the location's anchor.
        private static readonly EventLeg SlugmaWalk = new(new ShinyTarget(), Slugma, new EncounterParams(EncounterType.Spin, 0, 0), TrainType.None, null, null);
        private static readonly MilestoneAnchor PrimoAnchor = new(Primo.Anchor, Primo.Facing);

        // A Night rule of Slugma's egg; the default hunts Route 32.
        private static (Plan Plan, (NewEventArguments, string, EventLeg?, MilestoneAnchor?, StaticLocation?)[] Steps) SlugmaAtNight(bool endWhenComplete = false)
        {
            NewEventArguments night = new() { EventName = "Static Encounter", PhaseName = Slugma, StaticEncounter = Primo.Choice }, @default = Wild(Route32);
            Plan plan = new(GameFlavor.HGSS, PlanName, [new PlanStep([SlotCondition.Night], [], night)], @default, endWhenComplete);
            return (plan, [(night, Slugma, SlugmaWalk, PrimoAnchor, Primo), (@default, Route32, DefaultLeg, DefaultAnchor, null)]);
        }

        private static PersistPokemonData Shiny() => new() { PokemonData = new PokemonData { PID = 0x00010001 }, Phase = Slugma, GameFileName = "fake.nds" };

        // FR-27: the step is applied first, walks to Primo's anchor through the wild walk, and only then runs the egg.
        [Fact]
        public async Task StaticStep_WalksThroughTheLegToTheAnchor_ThenRunsTheEgg()
        {
            var (provider, pushes) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(22), []));
            List<Entry> made = [];
            List<EggEntry> eggs = [];
            EventState? walkHook = null;
            int huntsBeforeTheEgg = -1;
            string? stepAtTheEgg = null;
            PlanEvent plan = null!;
            plan = Event(provider, SlugmaAtNight(), Hunt(made, (leg, endsHere, s, _) =>
                leg == SlugmaWalk ? (walkHook = DecideAt(s, endsHere, 22, EventState.Waiting)).Value : EventState.Waiting),
                egg: Egg(eggs, (_, s, _) => { huntsBeforeTheEgg = made.Count; stepAtTheEgg = plan.StepName; return EventState.Waiting; }));

            EventState result = await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Waiting, result);
            Entry walk = Assert.Single(made);
            Assert.Same(SlugmaWalk, walk.Leg);
            Assert.IsType<ShinyTarget>(walk.Leg.Target);
            Assert.Equal((Slugma, TrainType.None), (walk.Milestone, walk.TrainType));
            Assert.Equal((158, 12, 12, Direction.Up), (walk.Anchor!.Anchor.Map, walk.Anchor.Anchor.X, walk.Anchor.Anchor.Y, walk.Anchor.Facing));
            Assert.Equal([EventState.Init], walk.Stack);
            // At 22h the plan picks this same step, and still the walk's hook ends it on the anchor.
            Assert.Equal(EventState.Complete, walkHook);
            EggEntry egg = Assert.Single(eggs);
            Assert.Equal(1, huntsBeforeTheEgg);
            Assert.Same(Primo, egg.Location);
            Assert.Equal((Slugma, Slugma), (egg.Milestone, egg.StateMilestone));
            Assert.Null(egg.TargetPokemon);
            Assert.Equal([Slugma], Follows(pushes));
            Assert.Equal(Slugma, stepAtTheEgg);
        }

        // A shiny met on the walk parks the plan for the catch; Resume carries on the same walk, and the egg starts with no
        // TargetPokemon, which it would read as its own unsaved shiny and only save.
        [Fact]
        public async Task StaticStep_WalkParkedOnAShiny_ResumeCarriesOnTheWalk_ThenTheEggStartsWithNoTarget()
        {
            var (provider, pushes) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(22), []));
            List<Entry> made = [];
            List<EggEntry> eggs = [];
            int walkCalls = 0;
            PlanEvent plan = Event(provider, SlugmaAtNight(), Hunt(made, (_, _, s, call) =>
            {
                walkCalls = call;
                if (call == 1)
                {
                    s.TargetPokemon = Shiny();
                    return EventState.Waiting;
                }
                // Completes with TargetPokemon still set: the hand-over clears it whatever the walk leaves.
                return EventState.Complete;
            }), egg: Egg(eggs, (_, _, _) => EventState.Waiting));

            EventState parked = await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Waiting, parked);
            Assert.Empty(eggs);
            Assert.NotNull(state.TargetPokemon);

            state.SwapState(EventState.Resume);
            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(2, walkCalls);
            Assert.Single(made);
            EggEntry egg = Assert.Single(eggs);
            Assert.Null(egg.TargetPokemon);
            Assert.Equal([Slugma], Follows(pushes));
        }

        // FR-28 and D3b's Resume: the egg parked (a full party, or its own shiny's save); Resume goes to the egg, not the walk,
        // and the egg's own TargetPokemon is kept for it.
        [Fact]
        public async Task StaticStep_EggParked_ResumeGoesToTheEggNotTheWalk()
        {
            var (provider, pushes) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(22), []));
            List<Entry> made = [];
            List<EggEntry> eggs = [];
            int walkCalls = 0, eggCalls = 0;
            PersistPokemonData? atSecondCall = null;
            PersistPokemonData hatched = Shiny();
            PlanEvent plan = Event(provider, SlugmaAtNight(), Hunt(made, (_, _, _, call) => { walkCalls = call; return EventState.Complete; }),
                egg: Egg(eggs, (_, s, call) =>
                {
                    eggCalls = call;
                    if (call == 1)
                    {
                        s.TargetPokemon = hatched;
                        return EventState.Waiting;
                    }
                    atSecondCall = s.TargetPokemon;
                    return EventState.Waiting;
                }));

            Assert.Equal(EventState.Waiting, await plan.ExecuteWithResultAsync(state, CancellationToken.None));
            state.SwapState(EventState.Resume);
            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal((1, 2), (walkCalls, eggCalls));
            Assert.Single(eggs);
            Assert.Same(hatched, atSecondCall);
            Assert.Equal([Slugma], Follows(pushes));
        }

        // FR-29 and FR-31: the egg's hook after a reset picks the default; the step is left, not done, and the next night begins
        // it again with a new walk and a new egg.
        [Fact]
        public async Task StaticStep_LeftAtTheHook_IsNotDone_AndBeginsAgain()
        {
            var (provider, pushes) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(22, 4, 22), []));
            List<Entry> made = [];
            List<EggEntry> eggs = [];
            bool? left = null;
            PlanEvent plan = Event(provider, SlugmaAtNight(), Hunt(made, (leg, endsHere, s, _) =>
                leg == SlugmaWalk ? EventState.Complete : DecideAt(s, endsHere, 22, EventState.Waiting)),
                egg: Egg(eggs, (endsAt, _, _) =>
                {
                    if (eggs.Count == 1)
                    {
                        left = endsAt(DayOfWeek.Thursday, 4);
                        return EventState.Complete;
                    }
                    return EventState.Waiting;
                }));

            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.True(left);
            Assert.Equal([SlugmaWalk, DefaultLeg, SlugmaWalk], made.Select(m => m.Leg));
            Assert.Equal(2, eggs.Count);
            Assert.Equal([Slugma, Route32, Slugma], Follows(pushes));
        }

        [Fact]
        public async Task StaticStep_SameStepAtTheHook_GoesOn()
        {
            var (provider, _) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(22), []));
            List<Entry> made = [];
            List<EggEntry> eggs = [];
            bool? left = null;
            PlanEvent plan = Event(provider, SlugmaAtNight(), Hunt(made, (_, _, _, _) => EventState.Complete),
                egg: Egg(eggs, (endsAt, _, _) => { left = endsAt(DayOfWeek.Thursday, 23); return EventState.Waiting; }));

            EventState result = await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.False(left);
            Assert.Equal(EventState.Waiting, result);
            Assert.Single(eggs);
            Assert.Equal(Slugma, plan.StepName);
        }

        // FR-31: a step whose shiny hatched is done; at night the plan goes on with the default.
        [Fact]
        public async Task StaticStep_ShinyComplete_IsDone()
        {
            var (provider, _) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(22), []));
            List<Entry> made = [];
            List<EggEntry> eggs = [];
            PlanEvent plan = Event(provider, SlugmaAtNight(), Hunt(made, (leg, _, _, _) => leg == SlugmaWalk ? EventState.Complete : EventState.Waiting),
                egg: Egg(eggs, (_, _, _) => EventState.Complete));

            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([SlugmaWalk, DefaultLeg], made.Select(m => m.Leg));
            Assert.Single(eggs);
            Assert.Equal(Route32, plan.StepName);
        }

        // FR-32: a step complete on the file at Start is done from the start and never begun.
        [Fact]
        public async Task StaticStep_CompleteAtStart_IsNeverBegun()
        {
            var (provider, _) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(22), []));
            List<Entry> made = [];
            List<EggEntry> eggs = [];
            var slugmaAtNight = SlugmaAtNight();
            PlanEvent plan = Event(provider, slugmaAtNight, Hunt(made, (_, _, _, _) => EventState.Waiting), egg: Egg(eggs, (_, _, _) => EventState.Waiting),
                doneAtStart: [slugmaAtNight.Plan.Rules[0].Arguments]);

            await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Empty(eggs);
            Assert.Equal([DefaultLeg], made.Select(m => m.Leg));
        }

        // FR-33: a static step counts as a shiny hunt for endWhenComplete.
        [Fact]
        public async Task EndWhenComplete_CountsAStaticStep()
        {
            var (provider, _) = await ProviderAsync();
            GameState state = StartState(BotWith(new Clock(22), []));
            List<Entry> made = [];
            List<EggEntry> eggs = [];
            PlanEvent plan = Event(provider, SlugmaAtNight(endWhenComplete: true), Hunt(made, (_, _, _, _) => EventState.Complete),
                egg: Egg(eggs, (_, _, _) => EventState.Complete));

            EventState result = await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Complete, result);
            Assert.Equal([SlugmaWalk, DefaultLeg], made.Select(m => m.Leg));
            Assert.Single(eggs);
            Assert.Equal([EventState.Complete], state.State);
        }

        // FR-32 with FR-33: every shiny step done at Start ends the plan before the clock is read or anything is made.
        [Fact]
        public async Task EndWhenComplete_EveryShinyStepDoneAtStart_EndsBeforeAnyStep()
        {
            var (provider, _) = await ProviderAsync();
            Clock clock = new(22);
            GameState state = StartState(BotWith(clock, []));
            List<Entry> made = [];
            List<EggEntry> eggs = [];
            var slugmaAtNight = SlugmaAtNight(endWhenComplete: true);
            PlanEvent plan = Event(provider, slugmaAtNight, Hunt(made, (_, _, _, _) => EventState.Waiting), egg: Egg(eggs, (_, _, _) => EventState.Waiting),
                doneAtStart: [slugmaAtNight.Plan.Rules[0].Arguments, slugmaAtNight.Plan.Default]);

            EventState result = await plan.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Complete, result);
            Assert.Empty(made);
            Assert.Empty(eggs);
            Assert.Equal(0, clock.Reads);
            Assert.Equal([EventState.Complete], state.State);
        }

        // FR-26: an unknown choice is refused at plan Start with the step's label, as Static Encounter's Start refuses it.
        [Fact]
        public async Task StaticLocationFor_UnknownChoice_RefusedWithTheStepsLabel()
        {
            var ex = await Assert.ThrowsAsync<ArgumentException>(() => BotService.RefusedAsStepAsync("Rule 2",
                () => Task.FromResult(BotService.StaticLocationFor(HgssData, "Ho-Oh"))));

            Assert.Equal("Rule 2: 'Ho-Oh' is not a static encounter. Choose one of: Dialga (Sinjoh Ruins), Palkia (Sinjoh Ruins), Giratina (Sinjoh Ruins), Slugma (Primo's egg).",
                ex.Message);
        }
    }
}
