using System.Diagnostics;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games
{
    public sealed record GameProfile
    {
        public GameFlavor Flavor { get; }

        public GameCapabilities Capabilities { get; }

        public Func<string?, int, IPointerService> Addresses { get; }

        public IPokemonParser Parser { get; }

        public IBattlePokemonParser? BattleParser { get; }

        public Func<IMemoryClient, IPointerService, IOverworldReader>? CreateOverworldReader { get; }

        public MapService? Maps { get; }

        public GraphService? Graph { get; }

        public PathfindingService? Pathfinding { get; }

        public Func<IMemoryClient, IPointerService, IGameStateReader>? CreateStateReader { get; }

        public Func<IServiceProvider, IBotEvent<GameState>>? CreateBattleEvent { get; }

        // Saves after a catch: null when the save is confirmed, otherwise the stop with its reads.
        public Func<IServiceProvider, IBot, Task<string?>>? SaveGame { get; }

        // How long a seek lets the field stay locked before it hands the lock to the battle event, which reads what
        // locked it. Null when the seek waits for the battle screen alone.
        public TimeSpan? SeekLockHandOff { get; }

        public Func<IServiceProvider, IBotEvent<GameState>>? CreateNavigatorEvent { get; }

        public Func<IPointerService, string?>? TrainingRefusal { get; }

        public Func<IBot, CancellationToken, Task<string?>>? WildStartRefusal { get; }

        public Func<PokemonData, bool>? IsPickupMember { get; }

        // Done with true when every Pickup member is empty-handed, false when it parked in Waiting.
        public Func<IServiceProvider, IBot, IBotEvent<bool>>? CreatePickupVisit { get; }

        public Func<IBot, ILoggerFactory, IBotEvent>? CreateHeadbuttEncounter { get; }

        public Func<IMemoryClient, CancellationToken, Task<uint?>>? ReadTrainerId { get; }

        public Func<IBot, Modality, ILoggerFactory, IBotEvent>? CreateFishingEncounter { get; }

        public Func<IMemoryClient, CancellationToken, Task<Modality[]?>>? ReadRodsInBag { get; }

        public Func<IBot, PokemonState?, Stopwatch, ILogger, CancellationToken, Task<Capability>>? ReadWalkCapability { get; }

        // (milestone, time of day or for headbutt the tree kind, Repel level or null, lead ability, lead level,
        // lead is egg) to the milestone's species shares and survive share.
        public Func<Milestone, SlotCondition, int?, byte, int, bool, (IReadOnlyDictionary<int, double> Shares, double Survive)>? Rates { get; }

        public IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? Milestones { get; }

        // The map data's tile kind of a land milestone's encounter tiles, which its anchor must stand on.
        public Func<Milestone, byte>? LandTileKind { get; }

        public Func<IServiceProvider, IBot, StarterHuntEntry, StarterHuntConfig, IStarterHuntSteps>? CreateStarterHuntSteps { get; }

        public Func<IBot, CancellationToken, Task<string?>>? WaitForIntro { get; }

        public Func<IBot, CancellationToken, Task<(int? Weekday, int? Hour, int? RepelSteps)>>? RateInputs { get; }

        public Func<GameSnapshot, bool>? IsRepelMessage { get; }

        public Func<GameSnapshot, bool>? IsTrainerChallenge { get; }

        public Func<IBot, GameSnapshot, TimeSpan, TimeSpan, ILogger, CancellationToken, Task<(bool Shown, string? Stop)>>? CloseRepelMessage { get; }

        public bool TellsSeekStops { get; init; }

        public Func<IBot, ILogger, CancellationToken, Task>? CloseJournal { get; init; }

        public GameProfile(
            GameFlavor flavor,
            GameCapabilities capabilities,
            IReadOnlyList<int> revisions,
            Func<string?, int, IPointerService> addresses,
            IPokemonParser parser,
            IBattlePokemonParser? battleParser,
            Func<IMemoryClient, IPointerService, IOverworldReader>? createOverworldReader = null,
            MapService? maps = null,
            GraphService? graph = null,
            PathfindingService? pathfinding = null,
            Func<IMemoryClient, IPointerService, IGameStateReader>? createStateReader = null,
            Func<IServiceProvider, IBotEvent<GameState>>? createBattleEvent = null,
            Func<IServiceProvider, IBot, Task<string?>>? saveGame = null,
            TimeSpan? seekLockHandOff = null,
            Func<IServiceProvider, IBotEvent<GameState>>? createNavigatorEvent = null,
            Func<IPointerService, string?>? trainingRefusal = null,
            Func<PokemonData, bool>? isPickupMember = null,
            Func<IServiceProvider, IBot, IBotEvent<bool>>? createPickupVisit = null,
            Func<Milestone, SlotCondition, int?, byte, int, bool, (IReadOnlyDictionary<int, double> Shares, double Survive)>? rates = null,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones = null,
            Func<Milestone, byte>? landTileKind = null,
            Func<IServiceProvider, IBot, StarterHuntEntry, StarterHuntConfig, IStarterHuntSteps>? createStarterHuntSteps = null,
            Func<IBot, CancellationToken, Task<string?>>? waitForIntro = null,
            Func<IBot, CancellationToken, Task<(int? Weekday, int? Hour, int? RepelSteps)>>? rateInputs = null,
            Func<GameSnapshot, bool>? isRepelMessage = null,
            Func<IBot, GameSnapshot, TimeSpan, TimeSpan, ILogger, CancellationToken, Task<(bool Shown, string? Stop)>>? closeRepelMessage = null,
            Func<IBot, ILoggerFactory, IBotEvent>? createHeadbuttEncounter = null,
            Func<IBot, CancellationToken, Task<string?>>? wildStartRefusal = null,
            Func<IMemoryClient, CancellationToken, Task<uint?>>? readTrainerId = null,
            Func<GameSnapshot, bool>? isTrainerChallenge = null,
            Func<IBot, Modality, ILoggerFactory, IBotEvent>? createFishingEncounter = null,
            Func<IMemoryClient, CancellationToken, Task<Modality[]?>>? readRodsInBag = null,
            Func<IBot, PokemonState?, Stopwatch, ILogger, CancellationToken, Task<Capability>>? readWalkCapability = null)
        {
            if (capabilities.HasOverworldNavigation && createOverworldReader is null)
            {
                throw new ArgumentException($"{flavor} declares HasOverworldNavigation but has no overworld reader.");
            }
            if (capabilities.HasOverworldNavigation && maps is null)
            {
                throw new ArgumentException($"{flavor} declares HasOverworldNavigation but has no maps.");
            }
            if (capabilities.HasOverworldNavigation && createNavigatorEvent is null)
            {
                throw new ArgumentException($"{flavor} declares HasOverworldNavigation but has no navigator event.");
            }
            // The static start walks to the spot with Pathfinding itself, outside any navigator part.
            if (capabilities.HasStaticEncounter && graph is null)
            {
                throw new ArgumentException($"{flavor} declares HasStaticEncounter but has no graph.");
            }
            if (capabilities.HasStaticEncounter && pathfinding is null)
            {
                throw new ArgumentException($"{flavor} declares HasStaticEncounter but has no pathfinding.");
            }
            if (capabilities.HasWildEncounters && createStateReader is null)
            {
                throw new ArgumentException($"{flavor} declares HasWildEncounters but has no state reader.");
            }
            // The orchestrator's Init reads the start tile, and its loop runs the profile's battle and save.
            if (capabilities.HasWildEncounters && createOverworldReader is null)
            {
                throw new ArgumentException($"{flavor} declares HasWildEncounters but has no overworld reader.");
            }
            if (capabilities.HasWildEncounters && createBattleEvent is null)
            {
                throw new ArgumentException($"{flavor} declares HasWildEncounters but has no battle event.");
            }
            if (capabilities.HasWildEncounters && saveGame is null)
            {
                throw new ArgumentException($"{flavor} declares HasWildEncounters but has no save.");
            }
            if (capabilities.HasWildEncounters && rateInputs is null)
            {
                throw new ArgumentException($"{flavor} declares HasWildEncounters but has no rate inputs.");
            }
            if (capabilities.HasWildEncounters && closeRepelMessage is null)
            {
                throw new ArgumentException($"{flavor} declares HasWildEncounters but has no Repel message close.");
            }
            if (capabilities.HasHeadbuttTrees && createHeadbuttEncounter is null)
            {
                throw new ArgumentException($"{flavor} declares HasHeadbuttTrees but has no headbutt encounter.");
            }
            if (capabilities.HasHeadbuttTrees && readTrainerId is null)
            {
                throw new ArgumentException($"{flavor} declares HasHeadbuttTrees but has no trainer ID read.");
            }
            if (capabilities.HasFishing && createFishingEncounter is null)
            {
                throw new ArgumentException($"{flavor} declares HasFishing but has no fishing encounter.");
            }
            if (capabilities.HasFishing && readRodsInBag is null)
            {
                throw new ArgumentException($"{flavor} declares HasFishing but has no rod read.");
            }
            if (capabilities.HasFishing && readWalkCapability is null)
            {
                throw new ArgumentException($"{flavor} declares HasFishing but has no walk capability read.");
            }
            // No battle parser rule: training's decisions read the party record, which carries HP and PP through
            // the battle (docs/research/rs-navigation-and-training.md, R8).
            if (capabilities.HasTraining && !capabilities.HasOverworldNavigation)
            {
                throw new ArgumentException($"{flavor} declares HasTraining but not HasOverworldNavigation.");
            }
            // A chained leg may train, and the chained start greys no choice by capability, so a training leg must
            // find the navigator part that HasTraining brings.
            if (capabilities.HasChainedEncounter && !capabilities.HasTraining)
            {
                throw new ArgumentException($"{flavor} declares HasChainedEncounter but not HasTraining.");
            }
            if (capabilities.HasSoftResetStarterHunt && createStarterHuntSteps is null)
            {
                throw new ArgumentException($"{flavor} declares HasSoftResetStarterHunt but has no starter hunt steps.");
            }
            if (capabilities.CanReadBoxes)
            {
                foreach (int revision in revisions)
                {
                    // A null game code means the RAM-only table, with no per-game part; the box layout is in RAM.
                    if (addresses(null, revision).BoxLayout is null)
                    {
                        throw new ArgumentException($"{flavor} declares CanReadBoxes but revision {revision} has no box layout.");
                    }
                }
            }
            Flavor = flavor;
            Capabilities = capabilities;
            Addresses = addresses;
            Parser = parser;
            BattleParser = battleParser;
            CreateOverworldReader = createOverworldReader;
            Maps = maps;
            Graph = graph;
            Pathfinding = pathfinding;
            CreateStateReader = createStateReader;
            CreateBattleEvent = createBattleEvent;
            SaveGame = saveGame;
            SeekLockHandOff = seekLockHandOff;
            CreateNavigatorEvent = createNavigatorEvent;
            TrainingRefusal = trainingRefusal;
            IsPickupMember = isPickupMember;
            CreatePickupVisit = createPickupVisit;
            Rates = rates;
            Milestones = milestones;
            LandTileKind = landTileKind;
            CreateStarterHuntSteps = createStarterHuntSteps;
            WaitForIntro = waitForIntro;
            RateInputs = rateInputs;
            IsRepelMessage = isRepelMessage;
            CloseRepelMessage = closeRepelMessage;
            CreateHeadbuttEncounter = createHeadbuttEncounter;
            WildStartRefusal = wildStartRefusal;
            ReadTrainerId = readTrainerId;
            IsTrainerChallenge = isTrainerChallenge;
            CreateFishingEncounter = createFishingEncounter;
            ReadRodsInBag = readRodsInBag;
            ReadWalkCapability = readWalkCapability;
        }
    }
}
