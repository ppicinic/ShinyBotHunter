using ShinyBotHunter.Dashboard;
using ShinyBotHunter.Games;

namespace ShinyBotHunter.BotEvents.WildEncounter
{
    // New per-leg options belong here rather than on GameState, which every leg in the chain shares.
    public record EventLeg(
        ITarget Target,
        string PhaseName,
        EncounterParams EncounterParams,
        TrainType TrainType,
        int? TargetLevel,
        int? SwitchSlot,
        bool Pickup = false,
        bool CatchShinies = false);

    // Every leg ends by walking back to the start tile, so the next leg starts from the same position:
    // RunEncounterEvent anchors its run corridor wherever the trainer stands when the leg begins.
    public class ChainedOrchestratorEvent : AbstractBotEvent<EventState>
    {
        private readonly IServiceProvider provider;
        private readonly List<EventLeg> legs;
        private int currentLegIndex = 0;
        private OrchestratorEvent? currentLegEvent = null;
        private readonly ILogger<ChainedOrchestratorEvent> logger;

        public ChainedOrchestratorEvent(IServiceProvider provider, IEnumerable<EventLeg> legs)
        {
            this.provider = provider;
            this.legs = legs.ToList();
            this.logger = provider.GetRequiredService<ILogger<ChainedOrchestratorEvent>>();
            if (this.legs.Count == 0)
            {
                throw new ArgumentException("A chained event needs at least one leg.", nameof(legs));
            }
        }

        public int LegCount
        {
            get { return legs.Count; }
        }

        public int CurrentLegNumber => currentLegIndex + 1;

        public override async Task<EventState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            EventState last = EventState.NotStarted;
            while (!cancellationToken.IsCancellationRequested)
            {
                EventLeg? leg = TryGetLeg(currentLegIndex);
                if (leg is null)
                {
                    break;
                }

                if (currentLegEvent is null)
                {
                    logger.LogInformation("[Chain] Starting leg {Leg}/{LegCount}: phase={Phase} train={Train} targetLevel={TargetLevel} switchSlot={SwitchSlot}",
                        CurrentLegNumber, LegCount, leg.PhaseName, leg.TrainType, leg.TargetLevel?.ToString() ?? "", leg.SwitchSlot?.ToString() ?? "");
                    ApplyLeg(state, leg);
                    await provider.GetRequiredService<AdminService>().FollowHuntAsync(state.Bot.GameFlavor, state.Bot.GameFileName, leg.PhaseName);
                    currentLegEvent = new OrchestratorEvent(provider, leg.EncounterParams);
                }

                last = await currentLegEvent.ExecuteWithResultAsync(state, cancellationToken);

                if (last != EventState.Complete)
                {
                    // Waiting or an empty stack: the chain stays parked on this leg, its event kept for Resume.
                    return last;
                }

                currentLegEvent = null;
                currentLegIndex++;
                logger.LogInformation("[Chain] Leg {Leg}/{LegCount} complete.", currentLegIndex, LegCount);
                if (TryGetLeg(currentLegIndex) is not null)
                {
                    // Complete -> Init hands the next orchestrator a stack it recognises.
                    state.SwapState(EventState.Init);
                }
                if (state.RefreshDashboard is not null)
                {
                    await state.RefreshDashboard();
                }
            }
            return last;
        }

        private EventLeg? TryGetLeg(int index)
        {
            return index < legs.Count ? legs[index] : null;
        }

        // Resets everything a previous leg could have left dirty, and keeps the start tile, bot and pending evolutions,
        // which belong to the chain as a whole.
        internal static void ApplyLeg(GameState state, EventLeg leg)
        {
            state.Target = leg.Target;
            state.Milestone = leg.PhaseName;
            state.TrainType = leg.TrainType;
            state.Pickup = leg.Pickup;
            state.CatchShinies = leg.CatchShinies;
            state.TargetLevel = leg.TrainType != TrainType.None ? leg.TargetLevel : null;
            state.SwitchSlot = leg.SwitchSlot;
            state.TrainingComplete = false;
            state.SwitchPerformed = false;
            state.OriginalBattleMode = leg.TrainType != TrainType.None ? BattleMode.Battle : BattleMode.Flee;
            state.BattleMode = state.OriginalBattleMode;
            state.MilestoneComplete = false;
            state.CompleteAfterReturn = false;
            state.TargetPokemon = null;
            state.NavigationPath = null;
            state.NavigationPathIndex = 0;
            // Built from the start tile on first use, and this leg's ranges may differ.
            state.EncounterMacros.Remove("Run");
            foreach (string key in state.EncounterMacros.Keys.Where(k => k.StartsWith("Headbutt:")).ToList())
            {
                state.EncounterMacros.Remove(key);
            }
        }
    }
}
