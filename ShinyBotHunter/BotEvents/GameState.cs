using ShinyBotHunter.Bot;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.BotEvents
{
    public enum BattleMode
    {
        Flee,
        Battle,
    }

    public enum TrainType
    {
        None,
        Standard,
        // The trainee leads (slot 1) so it is sent out and earns participation EXP; the bot then switches to a stronger
        // party member, which does the fighting.
        Switch,
    }
    public class GameState
    {
        public ITarget Target { get; set; } = null!;
        public IBot Bot { get; set; } = null!;
        public BattleMode BattleMode { get; set; }
        public BattleMode OriginalBattleMode { get; set; }
        public Stack<EventState> State { get; private set; } = new Stack<EventState>();
        public required GameProfile Profile { get; set; }
        public GameFlavor GameFlavor => Profile.Flavor;
        public string Milestone { get; set; } = null!;

        public PokemonBattleState? BattleState { get; set; } = null;
        public List<int> BattlePositions { get; set; } = [];
        public PersistPokemonData? TargetPokemon { get; set; } = null;
        public Dictionary<string, string> EncounterMacros { get; set; } = new Dictionary<string, string>();
        public Dictionary<(uint, ushort), EvolutionMetadata> PendingEvolutions { get; set; } = new Dictionary<(uint, ushort), EvolutionMetadata>();
        public int StartY { get; set; } = -1;
        public int StartMapId { get; set; } = -1;
        public int StartX { get; set; } = -1;
        public Direction StartFacing { get; set; } = Direction.None;
        public bool MilestoneComplete { get; set; } = false;
        public BotService? BotService { get; set; }
        public List<NodePoint>? NavigationPath { get; set; } = null;
        public int NavigationPathIndex { get; set; } = 0;
        // A step Up onto the tile below a sign opens it and locks movement; the sign is not on the tile, so a cost, not
        // an obstacle, routes around it and leaves it usable. Shared across a chain's legs, gone on restart.
        public Dictionary<int, Dictionary<(int X, int Y), int>> TilePenalties { get; } = new Dictionary<int, Dictionary<(int X, int Y), int>>();
        public TrainType TrainType { get; set; } = TrainType.None;
        public int? TargetLevel { get; set; } = null;
        public bool Pickup { get; set; } = false;
        public bool TrainingComplete { get; set; } = false;
        // 1-based party slot of the battler switched to; set only when TrainType is Switch.
        public int? SwitchSlot { get; set; } = null;
        public bool SwitchPerformed { get; set; } = false;
        public bool CompleteAfterReturn { get; set; } = false;
        // Replaced, never mutated: written by the event's loop, read by GetBotDashboardState on request threads; the
        // reference swap is atomic.
        public IReadOnlyList<string>? SpeedLines { get; set; }
        public int LeadLevel { get; set; }
        // Resume waits for the free field before the hunt carries on. Set by the battle event, cleared by that Resume;
        // both run on the event's one loop, in sequence.
        public bool StoppedForTrainer { get; set; }
        // Null before the first decision. Replaced, never mutated: written by the decision on the event's loop and
        // read on that loop by the orchestrator and a plan's step; the reference swap is atomic.
        public RateInputs? RatesSeen { get; set; }

        public void SwapState(EventState newState)
        {
            State.Pop();
            State.Push(newState);
        }
    }
}
