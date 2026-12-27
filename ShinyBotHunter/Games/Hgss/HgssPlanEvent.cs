using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Plans;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Games.Hgss
{
    // The step the in-game clock picks runs as one whole hunt over the shared GameState. Steps are told apart by
    // reference, one entry per step even when two steps have the same body.
    public class HgssPlanEvent : AbstractBotEvent<EventState>
    {
        private static readonly TimeSpan WaitPoll = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan WaitStale = TimeSpan.FromMinutes(65);

        private readonly IServiceProvider provider;
        private readonly Plan plan;
        private readonly IReadOnlyList<(NewEventArguments Body, string Name, EventLeg? Leg, MilestoneAnchor? Anchor, StaticLocation? Static)> steps;
        private readonly Func<EventLeg, MilestoneAnchor?, Func<GameState, bool>, Func<GameState, CancellationToken, Task<EventState>>> hunt;
        private readonly Func<StaticLocation, string, Func<DayOfWeek, int, bool>, Func<GameState, CancellationToken, Task<EventState>>> egg;
        private readonly TimeSpan poll;
        private readonly TimeSpan stale;
        private readonly ILogger<HgssPlanEvent> logger;

        // current, run, switching and done are written and read only by this event's one loop, in sequence (the
        // hook runs inside the step's hunt, on that loop); Resume restarts the loop only after it returns: no lock.
        private (NewEventArguments Body, string Name, EventLeg? Leg, MilestoneAnchor? Anchor, StaticLocation? Static) current;
        // The step's hunt, kept while parked so Resume carries on the same hunt; null between steps and in a Wait.
        private Func<GameState, CancellationToken, Task<EventState>>? run;
        private bool switching;
        // The steps whose hunt ended on its own in this run, and those Start found complete on the file; it only
        // grows, so a complete step is skipped until the next Start.
        private readonly HashSet<NewEventArguments> done = new(ReferenceEqualityComparer.Instance);

        public HgssPlanEvent(IServiceProvider provider, Plan plan, IReadOnlyList<(NewEventArguments Body, string Name, EventLeg? Leg, MilestoneAnchor? Anchor, StaticLocation? Static)> steps,
            IEnumerable<NewEventArguments> doneAtStart)
            : this(provider, plan, steps, doneAtStart,
                (leg, anchor, endsHere) => new OrchestratorEvent(provider, leg.EncounterParams, anchor, endsHere).ExecuteWithResultAsync,
                // Built per call: the Primo event keeps a parked shiny on the shared GameState, not on itself.
                (location, milestone, endsAt) => async (s, ct) =>
                {
                    await new HgssPrimoEggEvent(s.Bot, milestone, location, PrimoEggConfig.Load(PrimoEggConfig.DefaultPath), provider, s.RefreshDashboard!, endsAt)
                        .ExecuteWithResultAsync(s, ct);
                    return s.State.Peek();
                },
                WaitPoll, WaitStale)
        {
        }

        // The test seam for the database boundary: the hunts' constructors resolve Mongo-backed services.
        internal HgssPlanEvent(IServiceProvider provider, Plan plan, IReadOnlyList<(NewEventArguments Body, string Name, EventLeg? Leg, MilestoneAnchor? Anchor, StaticLocation? Static)> steps,
            IEnumerable<NewEventArguments> doneAtStart,
            Func<EventLeg, MilestoneAnchor?, Func<GameState, bool>, Func<GameState, CancellationToken, Task<EventState>>> hunt,
            Func<StaticLocation, string, Func<DayOfWeek, int, bool>, Func<GameState, CancellationToken, Task<EventState>>> egg, TimeSpan poll, TimeSpan stale)
        {
            this.provider = provider;
            this.plan = plan;
            this.steps = steps;
            this.hunt = hunt;
            this.egg = egg;
            this.poll = poll;
            this.stale = stale;
            this.logger = provider.GetRequiredService<ILogger<HgssPlanEvent>>();
            done.UnionWith(doneAtStart);
        }

        internal static async Task<(IBotEvent Event, GameState State, string Name)> StartPlanAsync(HuntStart start)
        {
            NewEventArguments args = start.Args;
            IBot bot = start.Bot!;
            var wild = new WildStart(start.Provider, start.Logger);
            Plan plan = await start.Provider.GetRequiredService<MongoHuntPlanDao>().LoadAsync(bot.GameFlavor, args.HuntPlan!)
                ?? throw new ArgumentException($"No hunt plan named {args.HuntPlan}.");
            var steps = new List<(NewEventArguments Body, string Name, EventLeg? Leg, MilestoneAnchor? Anchor, StaticLocation? Static)>();
            var doneAtStart = new List<NewEventArguments>();
            foreach (var (body, label) in plan.Rules.Select((r, i) => (r.Arguments, $"Rule {i + 1}")).Append((plan.Default, "The default")))
            {
                if (body.EventName == Plan.Wait)
                {
                    steps.Add((body, Plan.Wait, null, null, null));
                    continue;
                }
                if (body.EventName == "Static Encounter")
                {
                    var (location, complete) = await RefusedAsStepAsync(label, () => StaticStepAsync(start, wild, bot, body));
                    EventLeg walk = new(new ShinyTarget(), body.PhaseName!, new EncounterParams(EncounterType.Spin, 0, 0), TrainType.None, null, null);
                    steps.Add((body, body.PhaseName!, walk, new MilestoneAnchor(location.Anchor, location.Facing), location));
                    if (complete)
                    {
                        doneAtStart.Add(body);
                        start.Logger.LogInformation("[Plan] {Plan}: {Label}, {Phase}, is complete on {Handle}; it is never begun", plan.Name, label, body.PhaseName, bot.GameFileName);
                    }
                    continue;
                }
                var (leg, anchor, _) = await RefusedAsStepAsync(label, () => wild.BuildWildLegAsync(bot, body, planStep: true));
                steps.Add((body, leg.PhaseName, leg, anchor, null));
            }
            var state = new GameState { Profile = bot.Profile, RefreshDashboard = start.Refresh, Bot = bot };
            state.State.Push(EventState.Init);
            return (new HgssPlanEvent(start.Provider, plan, steps, doneAtStart), state, Plan.EventName(plan.Name));
        }

        private static async Task<(StaticLocation Location, bool Complete)> StaticStepAsync(HuntStart start, WildStart wild, IBot bot, NewEventArguments body)
        {
            StaticLocation location = Milestone.StaticLocationFor(bot.Profile.Milestones, body.StaticEncounter);
            if (Milestone.StaticChoiceRefusal(body.PhaseName!, wild.Located(bot, body.PhaseName), location) is { } wrongChoice)
            {
                throw new ArgumentException(wrongChoice);
            }
            bool complete = true;
            if (start.Provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(bot.GameFlavor, body.PhaseName!) is { } phase)
            {
                var caught = (await start.Provider.GetRequiredService<PokemonPersistenceService>().GetCaughtPokemonAsync(bot.GameFlavor)).Where(c => c.GameFileName == bot.GameFileName);
                complete = MilestoneRows.IsPhaseComplete(phase, MilestoneRows.Counted(phase, bot.Profile.Milestones, start.Provider.GetRequiredService<RomInfoService>().GetByHandle(bot.GameFileName)?.Version), caught,
                    start.Provider.GetRequiredService<PokemonMetadataService>());
            }
            if (!complete)
            {
                if (HgssPrimoEggEvent.ReceivedEggRefusal(await wild.ReadPartyAsync(bot), location, planStart: true) is { } refusal)
                {
                    throw new InvalidOperationException(refusal);
                }
                await HgssPrimoEggEvent.EnsurePartyHasRoomForEggAsync(bot, start.Provider, start.Logger);
            }
            return (location, complete);
        }

        internal static async Task<T> RefusedAsStepAsync<T>(string label, Func<Task<T>> build)
        {
            try
            {
                return await build();
            }
            catch (ArgumentException ex)
            {
                throw new ArgumentException($"{label}: {ex.Message}", ex);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException($"{label}: {ex.Message}", ex);
            }
        }

        // Written by the loop, read by GetBotDashboardState on request threads; the reference write is atomic, and
        // a stale read shows the previous step for one refresh.
        public string StepName { get; private set; } = "";

        public override async Task<EventState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            HgssSession session = new(state.Bot);
            if (run is null && state.State.Peek() == EventState.Resume)
            {
                // Parked by a stale Wait: Resume re-enters the plan, not a bare step.
                state.SwapState(EventState.Init);
            }
            while (!cancellationToken.IsCancellationRequested)
            {
                if (run is null)
                {
                    // Before a pick, so a plan whose every shiny step was complete at Start ends too. A static
                    // step's walk leg has ShinyTarget, so it counts.
                    var shinySteps = steps.Where(s => s.Leg?.Target.UsesMilestone == true).ToList();
                    if (plan.EndWhenComplete && shinySteps.Count > 0 && shinySteps.All(s => done.Contains(s.Body)))
                    {
                        state.SwapState(EventState.Complete);
                        return EventState.Complete;
                    }
                    if (!await BeginPickedStepAsync(state, session, cancellationToken))
                    {
                        return EventState.Waiting;
                    }
                }
                EventState last = await run!(state, cancellationToken);
                if (last != EventState.Complete)
                {
                    // Waiting or cancelled: the step stays parked and run is kept, so Resume continues the same hunt.
                    return last;
                }
                run = null;
                if (!switching)
                {
                    done.Add(current.Body);
                }
            }
            return state.State.Peek();
        }

        private async Task<bool> BeginPickedStepAsync(GameState state, HgssSession session, CancellationToken ct)
        {
            var (weekday, hour) = await ReadClockAsync(session, ct);
            NewEventArguments? pick = plan.Pick(weekday, hour, done);
            if (pick is null || pick.EventName == Plan.Wait)
            {
                (pick, weekday, hour) = await WaitAsync(state, session, weekday, hour, ct);
                if (pick is null)
                {
                    return false;
                }
            }
            current = steps.First(s => ReferenceEquals(s.Body, pick));
            EventLeg leg = current.Leg!;
            logger.LogInformation("[Plan] {Plan}: {Weekday} {Hour}h picks {Pick}", plan.Name, weekday, hour, current.Name);
            switching = false;
            ChainedOrchestratorEvent.ApplyLeg(state, leg);
            // The step's Init captures the start tile and walks to its anchor, or hunts where the bot stands.
            (state.StartMapId, state.StartX, state.StartY, state.StartFacing) = (-1, -1, -1, Direction.None);
            state.SwapState(EventState.Init);
            StepName = leg.PhaseName;
            await provider.GetRequiredService<AdminService>().FollowHuntAsync(state.Bot.GameFlavor, state.Bot.GameFileName, leg.PhaseName);
            await RefreshDashboardAsync(state);
            // A static step walks to its anchor as a wild step does, with a hook that ends the walk at its first
            // decision, on the anchor; then the Primo event, which asks the plan at its own point.
            run = current.Static is { } location
                ? WalkThen(hunt(leg, current.Anchor, _ => true), egg(location, current.Name, EndsAt))
                : hunt(leg, current.Anchor, EndsHere);
            return true;
        }

        // One kept run, so Resume carries on whichever half parked: a walk's end other than Complete is handed back.
        private static Func<GameState, CancellationToken, Task<EventState>> WalkThen(Func<GameState, CancellationToken, Task<EventState>> walk,
            Func<GameState, CancellationToken, Task<EventState>> then)
        {
            // Written and read only by the plan's one loop, which calls this run; Resume calls it again only after
            // the loop has returned, so no lock.
            bool walked = false;
            return async (state, ct) =>
            {
                if (!walked)
                {
                    EventState end = await walk(state, ct);
                    if (end != EventState.Complete)
                    {
                        return end;
                    }
                    walked = true;
                    // The Primo event reads a set TargetPokemon as its own unsaved shiny and only saves (Resume),
                    // so it starts with none; a shiny met on the walk had its catch check before the walk completed.
                    state.TargetPokemon = null;
                }
                return await then(state, ct);
            };
        }

        private bool EndsHere(GameState state) => EndsAt((DayOfWeek)state.RatesSeen!.Weekday!.Value, state.RatesSeen.Hour!.Value);

        private bool EndsAt(DayOfWeek weekday, int hour) => switching = !ReferenceEquals(plan.Pick(weekday, hour, done), current.Body);

        private async Task<(NewEventArguments? Pick, DayOfWeek Weekday, int Hour)> WaitAsync(GameState state, HgssSession session, DayOfWeek weekday, int hour, CancellationToken ct)
        {
            StepName = Plan.Wait;
            // Running, not the Init or Complete under it: Bot Control offers actions on Complete; nothing is parked.
            state.SwapState(EventState.Running);
            await RefreshDashboardAsync(state);
            logger.LogInformation("[Plan] {Plan}: {Weekday} {Hour}h picks {Pick}", plan.Name, weekday, hour, Plan.Wait);
            var (matched, last) = await GameStateWait.TryUntilAsync(() => ReadClockAsync(session, ct),
                c => plan.Pick(c.Weekday, c.Hour, done) is { } p && p.EventName != Plan.Wait, stale, null, ct, interval: poll);
            if (matched)
            {
                return (plan.Pick(last.Weekday, last.Hour, done), last.Weekday, last.Hour);
            }
            logger.LogWarning("[Plan] {Plan}: the in-game clock stayed at {Weekday} {Hour}h for {Minutes:0} minutes; waiting for Resume.", plan.Name, last.Weekday, last.Hour, stale.TotalMinutes);
            state.SwapState(EventState.Waiting);
            return (null, last.Weekday, last.Hour);
        }

        private static async Task<(DayOfWeek Weekday, int Hour)> ReadClockAsync(HgssSession session, CancellationToken ct)
        {
            var (weekday, hour, _) = await session.ReadClockAndRepelAsync(ct);
            return ((DayOfWeek)weekday, hour);
        }

        // The refresh is absent when a test drives the plan.
        private static async Task RefreshDashboardAsync(GameState state)
        {
            if (state.RefreshDashboard is not null)
            {
                await state.RefreshDashboard();
            }
        }
    }
}
