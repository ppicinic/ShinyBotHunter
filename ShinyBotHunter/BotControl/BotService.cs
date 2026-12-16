using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Plans;
using ShinyBotHunter.BotEvents.StarterHunt;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.BotControl
{
    public class BotService
    {
        private readonly EmulatorSlotRegistry slots;
        private readonly BotEventRunner runner;
        private BotFactory botFactory;
        private IServiceProvider provider;
        private IHubContext<ElectronHub, IElectronClient> hubContext;
        private ApplicationSettings settings;
        private RomInfoService romInfoService;
        private GameProfiles profiles;
        private readonly ILogger<BotService> logger;
        private readonly WildStart wild;
        public BotService(IOptions<ApplicationSettings> appSettings, BotFactory botFactory, IServiceProvider provider, IHubContext<ElectronHub, IElectronClient> hubContext, RomInfoService romInfoService, GameProfiles profiles,
            ILogger<BotService> logger, ILogger<BotEventRunner> runnerLogger)
        {
            this.logger = logger;
            this.profiles = profiles;
            this.settings = appSettings.Value;
            this.romInfoService = romInfoService;
            // Display slots and ports are one pool for all consoles: the ceiling is the sum of the per-console budgets.
            slots = new EmulatorSlotRegistry(appSettings.Value.TotalMaxEmulators);
            runner = new BotEventRunner(slots, RefreshDashboardState, runnerLogger);
            this.botFactory = botFactory;
            this.provider = provider;
            this.hubContext = hubContext;
            wild = new WildStart(provider, logger);
        }

        public async Task<Dictionary<int, EmulatorState>> ExecuteNewBotOrSpecialEvent(NewEventArguments args)
        {
            await slots.Gate.WaitAsync();
            try
            {
                return await ExecuteNewBotOrSpecialEventUnderGate(args);
            }
            finally
            {
                slots.Gate.Release();
            }
        }

        private async Task<Dictionary<int, EmulatorState>> ExecuteNewBotOrSpecialEventUnderGate(NewEventArguments args)
        {
            var entry = EventRegistry.Get(args.EventName);
            if (!entry.OwnsEmulators) throw new ArgumentException($"{args.EventName} is not a top-level action.");
            var (_, newPos) = slots.AllocatePosition();
            return await entry.Create(this, args, newPos);
        }

        internal async Task<Dictionary<int, EmulatorState>> StartLaunchBotAsync(NewEventArguments args, int newPos)
        {
            if(args is not null && args.GameName is not null)
            {
                var gameContext = botFactory.BuildGameContext(args.GameName, -1, newPos, args.SoundOn);
                var bot = botFactory.CreateBot(gameContext);
                await bot.LaunchAsync();
                if (!slots.Entries.TryAdd(newPos, new BotAndOrEvent(bot) { BotPosition = newPos, Context = gameContext }))
                {
                    throw new InvalidOperationException($"Position {newPos} is already taken.");
                }
                return GetBotDashboardState();
            }
            else
            {
                throw new ArgumentException("No game name was supplied to start bot");
            }
        }

        internal async Task<Dictionary<int, EmulatorState>> StartLaunchBotAndContinueAsync(NewEventArguments args, int newPos)
        {
            if (args is not null && args.GameName is not null)
            {
                var gameContext = botFactory.BuildGameContext(args.GameName, -1, newPos, args.SoundOn);
                var bot = botFactory.CreateBot(gameContext);
                await bot.LaunchAsync();
                try
                {
                    if (bot.Profile.WaitForIntro is { } waitForIntro && await waitForIntro(bot, CancellationToken.None) is { } stop)
                    {
                        throw new InvalidOperationException(stop);
                    }
                    bot.RunMacroString(MacroRegistry.Instance.GetMacro(gameContext.GameFlavor, "ContinueGame"));
                    await bot.WaitForMacroAsync();
                    // No actions are offered until the save has loaded, so nothing reads the party at the title screen.
                    if (bot.Profile.CreateStateReader is not null)
                    {
                        await Overworld.WaitForReadyAsync(bot.State, logger, CancellationToken.None);
                    }
                }
                finally
                {
                    // Registered on a failed load too, so the emulator can still be cancelled from the dashboard.
                    if (!slots.Entries.TryAdd(newPos, new BotAndOrEvent(bot) { BotPosition = newPos, Context = gameContext }))
                    {
                        throw new InvalidOperationException($"Position {newPos} is already taken.");
                    }
                }
                return GetBotDashboardState();
            }
            else
            {
                throw new ArgumentException("No game name was supplied to start bot");
            }
        }

        internal Task<Dictionary<int, EmulatorState>> StartShinyStarterHuntAsync(NewEventArguments args, int newPos)
        {
            if (StarterHuntMode(args.Mode) == GameFlavor.HGSS)
            {
                return StartHgssStarterHunt(newPos);
            }
            if (!slots.Entries.IsEmpty)
            {
                throw new InvalidOperationException("The shiny starter hunt manages its own emulators, so it has to be the only thing running.");
            }

            List<NewEventLegArguments> rawEntries;
            if (args.Legs is { Count: > 0 })
            {
                rawEntries = args.Legs;
            }
            else if (!string.IsNullOrWhiteSpace(args.GameName) && !string.IsNullOrWhiteSpace(args.Starter))
            {
                rawEntries = [new NewEventLegArguments { GameName = args.GameName, Starter = args.Starter, RecordingName = args.RecordingName }];
            }
            else
            {
                throw new ArgumentException("At least one starter entry (game + starter) is required for the shiny starter hunt.");
            }

            // The ROMs first: a queue that mixes games is refused before any entry is read against one game's settings.
            var roms = new List<RomInfo>();
            foreach (NewEventLegArguments raw in rawEntries)
            {
                if (string.IsNullOrWhiteSpace(raw.GameName)) throw new ArgumentException("Every starter entry must pick a game.");
                if (string.IsNullOrWhiteSpace(raw.Starter)) throw new ArgumentException("Every starter entry must pick a starter.");

                RomInfo rom = romInfoService.GetByHandle(raw.GameName)
                    ?? throw new ArgumentException($"No ROM named '{raw.GameName}' was found.");
                if (rom.Flavor is not { } flavor)
                {
                    throw new ArgumentException(
                        $"Shiny Starter Hunt needs {nameof(GameCapabilities.HasSoftResetStarterHunt)}; '{raw.GameName}' is {rom.DisplayName}, which has no game profile.");
                }
                RequireCapability(EventRegistry.Get("Shiny Starter Hunt"), profiles.Get(flavor));
                roms.Add(rom);
            }
            if (roms.Select(r => r.Flavor).Distinct().Count() > 1)
            {
                throw new ArgumentException("One hunt takes its starters from one game: Ruby and Sapphire, Diamond and Pearl, or Platinum.");
            }

            RomInfo firstRom = roms[0];
            GameFlavor huntFlavor = firstRom.Flavor!.Value;
            GameProfile huntProfile = profiles.Get(huntFlavor);
            StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(huntFlavor));
            PokemonMetadataService metadata = provider.GetRequiredService<PokemonMetadataService>();
            List<StarterHuntEntry> entries = rawEntries.Select((raw, i) => MultiStarterHuntEvent.From(raw, roms[i], args.PhaseName, config,
                name => provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(huntFlavor, name)?.Location, huntProfile, metadata)).ToList();

            int budget = settings.MaxEmulatorsFor(firstRom.Console.ToString());
            int requested = args.Emulators ?? 1;
            if (requested < 1 || requested > budget)
            {
                throw new ArgumentException($"Emulators must be between 1 and {budget} for {firstRom.Console}.");
            }

            var hunt = new MultiStarterHuntEvent(entries, requested, budget, huntFlavor, config, provider);

            // The dashboard reads this state: the event holds it at Waiting while a shiny is parked, surfacing Resume.
            var huntState = new GameState { Profile = huntProfile, RefreshDashboard = RefreshDashboardState, Milestone = entries[0].PhaseName, Target = new ShinyTarget() };
            huntState.State.Push(EventState.Running);
            var huntEvent = new BotAndOrEvent { GameState = huntState };
            slots.Entries[newPos] = huntEvent;
            runner.StartEvent(newPos, huntEvent, hunt, huntState, $"Shiny hunt: {string.Join(", ", entries.Select(e => e.Starter))}", huntEvent.Bot?.GameFileName, removeWhenDone: true);
            return Task.FromResult(GetBotDashboardState());
        }

        private static GameFlavor StarterHuntMode(string? mode)
        {
            if (string.IsNullOrWhiteSpace(mode))
            {
                return GameFlavor.RS;
            }
            if (!Enum.TryParse(mode, ignoreCase: true, out GameFlavor flavor))
            {
                throw new ArgumentException(
                    $"'{mode}' is not a starter hunt mode. Available: {string.Join(", ", Enum.GetNames<GameFlavor>())}.");
            }
            return flavor;
        }

        internal Task<Dictionary<int, EmulatorState>> StartHgssStarterHunt(int newPos)
        {
            RequireCapability(EventRegistry.Get("HGSS Shiny Starter Hunt"), profiles.Get(GameFlavor.HGSS));
            if (!slots.Entries.IsEmpty)
            {
                throw new InvalidOperationException("Multi shiny hunting in HGSS can be the only active bot[s].");
            }

            var ev = provider.GetRequiredService<MultiShinyHunterEvent>();
            var botEvent = new BotAndOrEvent();
            slots.Entries[newPos] = botEvent;
            runner.StartEvent(newPos, botEvent, ev, new GameState { Profile = profiles.Get(GameFlavor.HGSS) }, "HGSS Shiny Starter Hunt", botEvent.Bot?.GameFileName, removeWhenDone: true);
            return Task.FromResult(GetBotDashboardState());
        }

        internal Task<Dictionary<int, EmulatorState>> StartWishmakerJirachiAsync(NewEventArguments args, int newPos)
        {
            if (slots.Entries.Values.Any(e => e.Event is WishmakerJirachiEvent))
            {
                throw new ArgumentException("A Wishmaker Jirachi Hunt is already running.");
            }
            if (string.IsNullOrWhiteSpace(args.GameName)) throw new ArgumentException("A game must be chosen for the Wishmaker Jirachi Hunt.");
            if (string.IsNullOrWhiteSpace(args.PhaseName)) throw new ArgumentException("A milestone must be chosen for the Wishmaker Jirachi Hunt.");

            RomInfo rom = romInfoService.GetByHandle(args.GameName)
                ?? throw new ArgumentException($"No ROM named '{args.GameName}' was found.");
            EventRegistration entry = EventRegistry.Get("Wishmaker Jirachi Hunt");
            if (!entry.Options.GameFilter!.Matches(rom))
            {
                throw new ArgumentException(
                    $"Wishmaker Jirachi Hunt runs only on a tested Ruby or Sapphire ROM (revision 2); {args.GameName} is {rom.DisplayName}.");
            }
            RequireCapability(entry, profiles.Get(GameFlavor.RS));

            // The constructor checks the save and the Dolphin files, so each refusal is a 400 before anything launches.
            var hunt = new WishmakerJirachiEvent(args.GameName, args.PhaseName, rom.Extension, newPos, WishmakerJirachiConfig.Load(), provider);

            var huntState = new GameState { Profile = profiles.Get(GameFlavor.RS), RefreshDashboard = RefreshDashboardState, Milestone = args.PhaseName, Target = new ShinyTarget() };
            huntState.State.Push(EventState.Running);
            var huntEvent = new BotAndOrEvent { GameState = huntState };
            slots.Entries[newPos] = huntEvent;
            runner.StartEvent(newPos, huntEvent, hunt, huntState, $"Wishmaker Jirachi: {args.GameName}", args.GameName, removeWhenDone: true);
            return Task.FromResult(GetBotDashboardState());
        }

        public async Task<Dictionary<int, EmulatorState>> ExecuteEvent(int pos, NewEventArguments args)
        {
            await slots.Gate.WaitAsync();
            try
            {
                return await ExecuteEventUnderGate(pos, args);
            }
            finally
            {
                slots.Gate.Release();
            }
        }

        private async Task<Dictionary<int, EmulatorState>> ExecuteEventUnderGate(int pos, NewEventArguments args)
        {
            if (!slots.Entries.ContainsKey(pos))
            {
                throw new ArgumentException($"There is no bot at position: {pos}");
            }
            var entry = EventRegistry.Get(args.EventName);
            // Before the valid-actions check, which would refuse a filtered-out action without naming the capability.
            if (slots.Entries[pos].Bot is { } bot) RequireCapability(entry, bot.Profile);
            var validActions = GetAvailableActions(pos);
            if(validActions.Where(x => x.Name == args.EventName).Count() == 0)
            {
                throw new ArgumentException($"{args.EventName} is not a valid action to run currently.");
            }
            var started = await entry.Create(this, args, pos);
            if (slots.Entries[pos].Bot is { } pressed) await provider.GetRequiredService<PokemonPersistenceService>().ReleaseHeldPhasesAsync(pressed.GameFlavor, pressed.GameFileName);
            if (slots.Entries[pos] is { Bot: { } hunter, GameState.Milestone: { } milestone }) await provider.GetRequiredService<AdminService>().FollowHuntAsync(hunter.GameFlavor, hunter.GameFileName, milestone);
            return started;
        }

        internal async Task<Dictionary<int, EmulatorState>> StartAsync(Func<HuntStart, Task<(IBotEvent Event, GameState State, string Name)>> start, NewEventArguments args, int pos)
        {
            var (ev, state, name) = await start(new HuntStart(args, slots.Entries[pos].Bot, provider, RefreshDashboardState, logger));
            slots.Entries[pos].GameState = state;
            runner.StartEvent(pos, slots.Entries[pos], ev, state, name, slots.Entries[pos].Bot?.GameFileName, removeWhenDone: false);
            return GetBotDashboardState();
        }

        internal async Task<Dictionary<int, EmulatorState>> StartPlanAsync(NewEventArguments args, int pos)
        {
            IBot bot = slots.Entries[pos].Bot!;
            Plan plan = await provider.GetRequiredService<MongoHuntPlanDao>().LoadAsync(bot.GameFlavor, args.HuntPlan!)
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
                    var (location, complete) = await RefusedAsStepAsync(label, () => StaticStepAsync(bot, body, pos));
                    // Never encounters: the plan ends it on the anchor. ShinyTarget stops it on a shiny met on the way.
                    EventLeg walk = new(new ShinyTarget(), body.PhaseName!, new EncounterParams(EncounterType.Spin, 0, 0), TrainType.None, null, null);
                    steps.Add((body, body.PhaseName!, walk, new MilestoneAnchor(location.Anchor, location.Facing), location));
                    if (complete)
                    {
                        doneAtStart.Add(body);
                        logger.LogInformation("[Plan] {Plan}: {Label}, {Phase}, is complete on {Handle}; it is never begun", plan.Name, label, body.PhaseName, bot.GameFileName);
                    }
                    continue;
                }
                var (leg, anchor, _) = await RefusedAsStepAsync(label, () => wild.BuildWildLegAsync(bot, body, planStep: true));
                steps.Add((body, leg.PhaseName, leg, anchor, null));
            }
            var state = new GameState { Profile = bot.Profile, RefreshDashboard = RefreshDashboardState, Bot = bot };
            state.State.Push(EventState.Init);
            slots.Entries[pos].GameState = state;
            runner.StartEvent(pos, slots.Entries[pos], new HgssPlanEvent(provider, plan, steps, doneAtStart), state, PlanEventName(plan.Name), slots.Entries[pos].Bot?.GameFileName, removeWhenDone: false);
            return GetBotDashboardState();
        }

        // A complete step skips the free-slot check, so a full party after its shiny never blocks the plan.
        private async Task<(StaticLocation Location, bool Complete)> StaticStepAsync(IBot bot, NewEventArguments body, int pos)
        {
            StaticLocation location = Milestone.StaticLocationFor(bot.Profile.Milestones, body.StaticEncounter);
            if (Milestone.StaticChoiceRefusal(body.PhaseName!, wild.Located(bot, body.PhaseName), location) is { } wrongChoice)
            {
                throw new ArgumentException(wrongChoice);
            }
            // A name that is no saved milestone counts as complete, as OrchestratorEvent.IsCompleteAsync has it.
            bool complete = true;
            if (provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(bot.GameFlavor, body.PhaseName!) is { } phase)
            {
                var caught = (await provider.GetRequiredService<PokemonPersistenceService>().GetCaughtPokemonAsync(bot.GameFlavor)).Where(c => c.GameFileName == bot.GameFileName);
                complete = MilestoneRows.IsPhaseComplete(MilestoneRows.Counted(phase, bot.Profile.Milestones, romInfoService.GetByHandle(bot.GameFileName)?.Version), caught);
            }
            if (!complete)
            {
                // Before the free slot: five and the egg make six; the full-party advice would send the egg to the PC.
                if (ReceivedEggRefusal(await wild.ReadPartyAsync(bot), location, planStart: true) is { } refusal)
                {
                    throw new InvalidOperationException(refusal);
                }
                await EnsurePartyHasRoomForEggAsync(pos);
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

        internal static string PlanEventName(string plan) => "Plan " + plan;

        // A plan is in use while a hunt of it holds its event, running or parked in Waiting, which resumes that plan.
        internal static string? PlanInUseRefusal(IEnumerable<KeyValuePair<int, BotAndOrEvent>> entries, GameFlavor game, string name)
            => entries.FirstOrDefault(e => e.Value.Event is not null && e.Value.Bot?.GameFlavor == game && e.Value.EventName == PlanEventName(name)) is { Value: not null } inUse
                ? $"{name} is in use by the hunt on bot #{inUse.Key}; cancel that hunt first."
                : null;

        // Under the gate, as Start reads the plan, so a delete never lands between Start's read and the hunt's name.
        public async Task DeletePlanAsync(GameFlavor game, string name)
        {
            await slots.Gate.WaitAsync();
            try
            {
                if (PlanInUseRefusal(slots.Entries, game, name) is { } inUse)
                {
                    throw new InvalidOperationException(inUse);
                }
                if (!await provider.GetRequiredService<MongoHuntPlanDao>().DeleteAsync(game, name))
                {
                    throw new ArgumentException($"No hunt plan named {name}.");
                }
            }
            finally
            {
                slots.Gate.Release();
            }
        }

        // Under the gate, as DeletePlanAsync, so a save never lands while a hunt of the plan starts.
        public async Task SavePlanAsync(Plan plan)
        {
            await slots.Gate.WaitAsync();
            try
            {
                if (PlanInUseRefusal(slots.Entries, plan.Game, plan.Name) is { } inUse)
                {
                    throw new InvalidOperationException(inUse);
                }
                await provider.GetRequiredService<MongoHuntPlanDao>().SaveAsync(plan);
            }
            finally
            {
                slots.Gate.Release();
            }
        }

        // Refused while in use: the hunt's name would name no plan, and a delete of the new name would miss the hunt.
        public async Task RenamePlanAsync(GameFlavor game, string name, string? to)
        {
            if (string.IsNullOrWhiteSpace(to))
            {
                throw new ArgumentException("The plan needs a name.");
            }
            await slots.Gate.WaitAsync();
            try
            {
                if (PlanInUseRefusal(slots.Entries, game, name) is { } inUse)
                {
                    throw new InvalidOperationException(inUse);
                }
                var plans = provider.GetRequiredService<MongoHuntPlanDao>();
                Plan plan = await plans.LoadAsync(game, name) ?? throw new ArgumentException($"No hunt plan named {name}.");
                if (await plans.LoadAsync(game, to) is not null)
                {
                    throw new ArgumentException($"A plan named {to} already exists.");
                }
                await plans.SaveAsync(plan with { Name = to });
                await plans.DeleteAsync(game, name);
            }
            finally
            {
                slots.Gate.Release();
            }
        }

        internal async Task<Dictionary<int, EmulatorState>> StartTogepiEggAsync(NewEventArguments args, int pos)
        {
            if (args.PhaseName is null)
            {
                throw new ArgumentException("PhaseName cannot be null for the Togepi egg hunt.");
            }
            await EnsurePartyHasRoomForEggAsync(pos);
            // The constructor validates the config (facing, hatching corridor), so a bad one fails the start request.
            var eggEvent = new HgssTogepiEggEvent(slots.Entries[pos].Bot!, slots.Entries[pos].Bot!.GameFlavor, args.PhaseName, provider, RefreshDashboardState);
            slots.Entries[pos].GameState = new GameState()
            {
                Profile = slots.Entries[pos].Bot!.Profile,
                RefreshDashboard = RefreshDashboardState,
                Bot = slots.Entries[pos].Bot!,
                Milestone = args.PhaseName,
                Target = new ShinyTarget(),
            };
            runner.StartEvent(pos, slots.Entries[pos], eggEvent, slots.Entries[pos].GameState!, $"Togepi Egg: {args.PhaseName}", slots.Entries[pos].Bot?.GameFileName, removeWhenDone: false);

            return GetBotDashboardState();
        }

        private async Task<Dictionary<int, EmulatorState>> StartPrimoEggAsync(string phase, StaticLocation location, int pos)
        {
            IBot bot = slots.Entries[pos].Bot!;
            // Before the free slot: five and the egg make six; the full-party advice would send the egg to the PC.
            if (ReceivedEggRefusal(await wild.ReadPartyAsync(bot), location, planStart: false) is { } refusal)
            {
                throw new InvalidOperationException(refusal);
            }
            await EnsurePartyHasRoomForEggAsync(pos);
            PrimoEggConfig config = PrimoEggConfig.Load(PrimoEggConfig.DefaultPath);
            var eggEvent = new HgssPrimoEggEvent(bot, phase, location, config, provider, RefreshDashboardState);
            slots.Entries[pos].GameState = new GameState()
            {
                Profile = bot.Profile,
                RefreshDashboard = RefreshDashboardState,
                Bot = bot,
                Milestone = phase,
                Target = new ShinyTarget(),
            };
            runner.StartEvent(pos, slots.Entries[pos], eggEvent, slots.Entries[pos].GameState!, $"Primo Egg: {phase}", slots.Entries[pos].Bot?.GameFileName, removeWhenDone: false);

            return GetBotDashboardState();
        }

        private const int SpeciesArceus = 493;
        private const string OffTheStage = "Stand on the Mystri Stage in the Sinjoh Ruins.";
        private const string FieldNotFree = "Close any menu or text first: the player must be free to walk on the stage.";
        private const string NotOneArceus = "The party must be one Arceus and nothing else.";
        private const string NotTheEventArceus = "This Arceus is not the event Arceus or the Hall of Origin one.";
        // MAPSEC_HALL_OF_ORIGIN as a Gen 4 met location; the rule is MonMetadataMatchesEvent's, src/trainer_memo.c.
        private const int MetLocationHallOfOrigin = 86;
        private const string NoPathToTheCircle = "No path from here to the circle. Stand on the stage in front of the circles.";

        internal async Task<string?> StaticEncounterRefusalAsync(IBot bot, StaticLocation location, CancellationToken ct)
        {
            if (await bot.Overworld.GetMapIdAsync(ct) != location.Anchor.Map)
            {
                return OffTheStage;
            }
            if ((await bot.State.ReadAsync(ct)).Screen != GameScreen.FieldFree)
            {
                return FieldNotFree;
            }
            PokemonState? party = await wild.ReadPartyAsync(bot);
            if (party is null)
            {
                return WildStart.PartyUnreadable;
            }
            if (party.PartySize != 1 || party.PartyPokemon[0]!.Species != SpeciesArceus || party.PartyPokemon[0]!.IsEgg)
            {
                return NotOneArceus;
            }
            // A copy, because PK4 decrypts the block it is given in place.
            var arceus = new PKHeX.Core.PK4(party.PartyPokemon[0]!.RawBytes!.ToArray());
            bool hallOfOrigin = arceus.Version is PKHeX.Core.GameVersion.D or PKHeX.Core.GameVersion.P or PKHeX.Core.GameVersion.Pt
                && arceus.MetLocation == MetLocationHallOfOrigin;
            if (!arceus.FatefulEncounter && !hallOfOrigin)
            {
                return NotTheEventArceus;
            }
            return null;
        }

        internal static (string ToAnchor, string ToCircle)? StaticWalks(PathfindingService p, StaticLocation location, StaticEncounterConfig.Entry entry,
            short x, short y, Direction facing)
        {
            // Pathfind returns null for a walk of no steps, so standing on the anchor is the empty walk.
            string? toAnchor = x == location.Anchor.X && y == location.Anchor.Y ? ""
                : p.Pathfind(location.Anchor.Map, x, y, location.Anchor.X, location.Anchor.Y, new Capability(), (byte)facing);
            string? toCircle = p.Pathfind(location.Anchor.Map, location.Anchor.X, location.Anchor.Y, entry.Spot[0], entry.Spot[1], new Capability(), (byte)location.Facing);
            if (toAnchor is null || toCircle is null)
            {
                return null;
            }
            return (toAnchor, toCircle);
        }

        internal async Task<Dictionary<int, EmulatorState>> StartStaticEncounterAsync(NewEventArguments args, int pos)
        {
            if (args.PhaseName is null)
            {
                throw new ArgumentException("PhaseName cannot be null for the static encounter hunt.");
            }
            IBot bot = slots.Entries[pos].Bot!;
            StaticLocation location = Milestone.StaticLocationFor(bot.Profile.Milestones, args.StaticEncounter);
            if (Milestone.StaticChoiceRefusal(args.PhaseName, wild.Located(bot, args.PhaseName), location) is { } wrongChoice)
            {
                throw new ArgumentException(wrongChoice);
            }
            if (location.Kind == StaticKind.Egg)
            {
                return await StartPrimoEggAsync(args.PhaseName, location, pos);
            }
            StaticEncounterConfig config = StaticEncounterConfig.Load(StaticEncounterConfig.DefaultPath);
            StaticEncounterConfig.Entry encounter = config.Find(location.Species);
            if (await StaticEncounterRefusalAsync(bot, location, CancellationToken.None) is { } refusal)
            {
                throw new InvalidOperationException(refusal);
            }
            var (x, y) = await bot.Overworld.GetPositionAsync(CancellationToken.None);
            Direction facing = await bot.Overworld.GetFacingAsync(CancellationToken.None);
            var walks = StaticWalks(bot.Profile.Pathfinding!, location, encounter, x, y, facing)
                ?? throw new InvalidOperationException(NoPathToTheCircle);
            var staticEvent = new HgssStaticEncounterEvent(bot, config, location, encounter, walks.ToAnchor, walks.ToCircle, provider,
                RefreshDashboardState, ct => StaticEncounterRefusalAsync(bot, location, ct));
            slots.Entries[pos].GameState = new GameState()
            {
                Profile = bot.Profile,
                RefreshDashboard = RefreshDashboardState,
                Bot = bot,
                Milestone = args.PhaseName,
                Target = new ShinyTarget(),
            };
            runner.StartEvent(pos, slots.Entries[pos], staticEvent, slots.Entries[pos].GameState!, $"Static: {location.Name}", slots.Entries[pos].Bot?.GameFileName, removeWhenDone: false);

            return GetBotDashboardState();
        }

        internal async Task<Dictionary<int, EmulatorState>> ResumeAsync(NewEventArguments args, int pos)
        {
            if (slots.Entries[pos].Event is MultiStarterHuntEvent multiHunt)
            {
                // Resume is a call into the running hunt, not a restart. Awaited under the gate, so a second Resume
                // click settles the next parked shiny rather than the same one, and a fault fails this request.
                var resumeState = new GameState { Profile = slots.Entries[pos].GameState!.Profile, RefreshDashboard = RefreshDashboardState, Target = new ShinyTarget() };
                resumeState.State.Push(EventState.Resume);
                await multiHunt.ExecuteWithResultAsync(resumeState, CancellationToken.None);
                Dictionary<int, EmulatorState> state = GetBotDashboardState();
                // The teardown removes the entry only once it takes the gate this request holds; an answer carrying the
                // entry can land after the teardown's push and leave a card for a hunt that is gone.
                if (multiHunt.QueueFinished) state.Remove(pos);
                await hubContext.Clients.All.ReceiveDashboardState(state);
                return state;
            }
            slots.Entries[pos].GameState!.SwapState(EventState.Resume);
            runner.StartEvent(pos, slots.Entries[pos], slots.Entries[pos].Event!, slots.Entries[pos].GameState!, slots.Entries[pos].GetName(pos), slots.Entries[pos].Bot?.GameFileName, removeWhenDone: false);
            return GetBotDashboardState();
        }

        // Checked at Start so the operator gets a plain error; an event that throws only faults its own task.
        private async Task EnsurePartyHasRoomForEggAsync(int pos)
        {
            const int fullPartySize = 6;
            List<PartySlotInfo> party;
            try
            {
                party = await GetPartyAsync(pos);
            }
            catch (Exception ex) when (PokemonStateReader.IsPartyReadFailure(ex))
            {
                // A transient bad read does not refuse the start: the event polls the party and reports a real failure.
                logger.LogWarning(ex, "[BotService] Could not read the party to check for a free egg slot.");
                return;
            }
            if (party.Count >= fullPartySize)
            {
                throw new InvalidOperationException(HgssPrimoEggEvent.PartyFull(party.Count));
            }
        }

        // At a plan's Start a failed or empty read is refused: a wild step, or the walk to Primo, saves on a shiny
        // before the event reads the party. At Run none is: the event reads it before any press, stopping on a failure.
        internal static string? ReceivedEggRefusal(PokemonState? party, StaticLocation location, bool planStart)
            => party is null ? (planStart ? WildStart.PartyUnreadable : null) : HgssPrimoEggEvent.AlreadyReceived(party, location.Species);

        // Party only: not GetPokemonState, which also pulls all 18 boxes and is too slow for a dashboard dropdown.
        public async Task<List<PartySlotInfo>> GetPartyAsync(int pos)
        {
            if (!slots.Entries.ContainsKey(pos) || slots.Entries[pos].Bot is null)
            {
                throw new ArgumentException($"There is no bot at position: {pos}");
            }
            var reader = provider.GetRequiredService<PokemonStateReader>();
            var partyState = await reader.GetPartyState(slots.Entries[pos].Bot!);
            var result = new List<PartySlotInfo>();
            for (int i = 0; i < partyState.PartySize; i++)
            {
                var pokemon = partyState.PartyPokemon[i];
                if (pokemon is null)
                {
                    continue;
                }
                result.Add(new PartySlotInfo(i + 1, pokemon.Name, pokemon.Level, pokemon.HP, pokemon.MaxHP, pokemon.IsShiny));
            }
            return result;
        }

        public async Task<BotMilestones?> GetMilestonesAsync(int pos)
        {
            if (GetBotAt(pos) is not { } bot)
            {
                return null;
            }
            var list = MilestonePicker.List(provider.GetRequiredService<PhaseInfoService>().GetAllPhases([bot.GameFlavor])[bot.GameFlavor],
                profiles.Get(bot.GameFlavor).Milestones, romInfoService.GetByHandle(bot.GameFileName)?.Version, bot.GameFileName,
                await provider.GetRequiredService<PokemonPersistenceService>().GetCaughtPokemonAsync(bot.GameFlavor));
            return new BotMilestones(bot.GameFileName, list);
        }

        public async Task<MilestoneAnchor?> SetAnchorAsync(int pos, GameFlavor game, string name, EncounterType type, int xRange, int yRange)
        {
            if (GetBotAt(pos) is not { } bot)
            {
                throw new ArgumentException($"There is no bot at position: {pos}");
            }
            var phaseInfos = provider.GetRequiredService<PhaseInfoService>();
            if (phaseInfos.GetPhaseInfo(game, name) is not { } phase)
            {
                return null;
            }
            Modality? modality = phase.Location is { } location && profiles.Get(game).Milestones is { } milestones
                ? PhaseInfoService.At(milestones, location).Values.FirstOrDefault()?.Modality
                : null;
            if (AnchorRefusal(pos, bot.GameFlavor, bot.Profile.Capabilities, game, name, modality, type, xRange, yRange) is { } refusal)
            {
                throw new ArgumentException(refusal);
            }
            if ((await bot.State.ReadAsync(CancellationToken.None)).Screen != GameScreen.FieldFree)
            {
                throw new InvalidOperationException(WildStart.StandInTheField);
            }
            int map = await bot.Overworld.GetMapIdAsync(CancellationToken.None);
            var (x, y) = await bot.Overworld.GetPositionAsync(CancellationToken.None);
            bool spin = type == EncounterType.Spin;
            var anchor = new MilestoneAnchor(new Anchor(map, x, y, spin ? 0 : xRange, spin ? 0 : yRange), await bot.Overworld.GetFacingAsync(CancellationToken.None));
            return await phaseInfos.SetAnchorAsync(game, name, anchor) ? anchor : null;
        }

        public async Task<(string GameFileName, List<TreeOption> Trees)?> TreeOptionsAsync(int pos, GameFlavor game, string name)
        {
            if (GetBotAt(pos) is not { } bot)
            {
                throw new ArgumentException($"There is no bot at position: {pos}");
            }
            if (provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(game, name) is not { } phase)
            {
                return null;
            }
            if (bot.GameFlavor != game)
            {
                throw new ArgumentException($"Bot #{pos} plays {bot.GameFlavor}; {name} is a {game} milestone.");
            }
            if (wild.Located(bot, name) is not { Modality: Modality.Headbutt } generated)
            {
                throw new ArgumentException($"{name} is not at a headbutt location.");
            }
            PokemonState? party = await wild.RefuseFromFreshPartyAsync(bot, headbutt: true, pickup: false);
            uint trainerId = await WildStart.HeadbuttTrainerIdAsync(bot, party!, logger);
            var caught = await provider.GetRequiredService<PokemonPersistenceService>().GetCaughtPokemonAsync(bot.GameFlavor);
            var wanted = MilestoneRows.Wanted(MilestoneRows.Counted(phase, bot.Profile.Milestones, romInfoService.GetByHandle(bot.GameFileName)?.Version),
                caught.Where(c => c.GameFileName == bot.GameFileName));
            return (bot.GameFileName, HeadbuttTrees.Options(generated, trainerId, wanted));
        }

        internal static string? AnchorRefusal(int pos, GameFlavor botGame, GameCapabilities caps, GameFlavor game, string name, Modality? modality,
            EncounterType type, int xRange, int yRange)
        {
            if (botGame != game)
            {
                return $"Bot #{pos} plays {botGame}; {name} is a {game} milestone.";
            }
            if (modality == Modality.Headbutt)
            {
                return $"{name} is at a headbutt location; pick a tree instead.";
            }
            if (modality == Modality.Static)
            {
                return $"{name} is at a static location; its anchor is the game data's.";
            }
            if (!caps.HasOverworldNavigation)
            {
                return $"{botGame} cannot walk to an anchor.";
            }
            if (type == EncounterType.Spin)
            {
                return null;
            }
            if (xRange < 0 || yRange < 0)
            {
                return "X and Y range must be non-negative values";
            }
            if (xRange == 0 && yRange == 0)
            {
                return "A x or y range must be supplied for Run Encounter Event";
            }
            return xRange > 0 && yRange > 0 ? "Only x or y range must be supplied, not both." : null;
        }

        // Headbutt and Pickup come from the cached party read, made once per idle period, or again on the next call
        // while the read fails: the read is started under the gate and awaited outside it.
        public async Task<List<EventArgumentOptions>> GetBotActionsAsync(int pos)
        {
            var actions = GetAvailableActions(pos);
            int staticIndex = actions.FindIndex(a => a.Name == "Static Encounter");
            if (staticIndex >= 0)
            {
                actions[staticIndex] = actions[staticIndex] with { Choices = new() { ["StaticEncounter"] = Milestone.StaticLocations(GetBotAt(pos)!.Profile.Milestones).Select(l => l.Choice).ToArray() } };
            }
            // Only an idle bot is offered these, so the entry has a bot. It can still be closed between the two reads.
            if (!actions.Any(a => a.Name is "Wild Encounter" or "Chained Encounter") || !slots.Entries.TryGetValue(pos, out var entry))
            {
                return actions;
            }
            Task<PokemonState?>? read = entry.PartyRead;
            if (read is null)
            {
                await slots.Gate.WaitAsync();
                try
                {
                    read = entry.PartyRead ??= wild.ReadPartyAsync(entry.Bot!);
                }
                finally
                {
                    slots.Gate.Release();
                }
            }
            PokemonState? party = await read;
            if (party is null)
            {
                // Not kept, so the next call reads again: a bot is idle at the title screen after a launch. Only this
                // task is dropped, never a later fill.
                await slots.Gate.WaitAsync();
                try
                {
                    if (entry.PartyRead == read)
                    {
                        entry.PartyRead = null;
                    }
                }
                finally
                {
                    slots.Gate.Release();
                }
            }
            // A capability reason wins over the party's for the same choice.
            var disabled = WildStart.DisabledByCapabilities(entry.Bot!.Profile.Capabilities);
            if (WildStart.HeadbuttRefusal(party) is { } headbutt)
            {
                disabled.TryAdd("EncounterType", new());
                disabled["EncounterType"].TryAdd(nameof(EncounterType.Headbutt), headbutt);
            }
            if (WildStart.PickupRefusal(party, entry.Bot!.Profile.IsPickupMember!) is { } pickup)
            {
                disabled.TryAdd("Pickup", new());
                disabled["Pickup"].TryAdd("true", pickup);
            }
            if (disabled.Count == 0)
            {
                return actions;
            }
            // Copies of the two that change, so the registry's own options are never touched.
            return actions.Select(a => a.Name switch
            {
                "Wild Encounter" => a with { DisabledChoices = disabled },
                "Chained Encounter" => a with { LegParameters = a.LegParameters! with { DisabledChoices = disabled } },
                _ => a,
            }).ToList();
        }

        public async Task<List<EventArgumentOptions>> GetBotActionsWithSavedPlansAsync(int pos, MongoHuntPlanDao plans)
        {
            var actions = await GetBotActionsAsync(pos);
            int i = actions.FindIndex(a => a.Name == "Plan");
            if (i >= 0 && GetBotAt(pos) is { } bot)
            {
                actions[i] = EventRegistry.PlanChoices((await plans.ListAsync(bot.GameFlavor)).Select(p => p.Name));
            }
            return actions;
        }

        // Separate from GetPartyAsync, which is also called under the gate, and the gate is not re-entrant.
        public async Task<List<PartySlotInfo>> ReloadPartyAsync(int pos)
        {
            await slots.Gate.WaitAsync();
            try
            {
                if (slots.Entries.TryGetValue(pos, out var entry))
                {
                    entry.PartyRead = null;
                }
            }
            finally
            {
                slots.Gate.Release();
            }
            return await GetPartyAsync(pos);
        }

        public List<EventArgumentOptions> GetAvailableActions(int pos)
        {
            if (!slots.Entries.TryGetValue(pos, out var botEvent))
            {
                return [];
            }
            // Each field read once: a writer may replace it between reads. Idleness is EventTask, cleared only by the
            // teardown under the gate, so a running loop is never idle whatever its stack shows.
            GameState? gameState = botEvent.GameState;
            Task? eventTask = botEvent.EventTask;
            IBot? bot = botEvent.Bot;
            if(gameState is not null && gameState.State.TryPeek(out var top) && top == EventState.Waiting
                && (eventTask is null || botEvent.Event is MultiStarterHuntEvent))
            {
                return [EventRegistry.Get("Resume").Options];
            }
            else if(eventTask is null && bot is not null)
            {
                // A hunt's entry has no bot, and is visible idle while it starts and tears down.
                return EventRegistry.All
                    .Where(e => !e.OwnsEmulators && e.Name != "Resume")
                    .Where(e => e.Requires is not { } need || need.Has(bot.Profile.Capabilities))
                    .Select(e => e.Options)
                    .ToList();
            }
            else
            {
                return [];
            }
        }

        private static void RequireCapability(EventRegistration entry, GameProfile profile)
        {
            if (entry.Requires is { } need && !need.Has(profile.Capabilities))
            {
                throw new ArgumentException($"{entry.Name} needs {need.Capability}, which {profile.Flavor} does not have.");
            }
        }

        public IBot? GetBotAt(int pos)
            => slots.Entries.TryGetValue(pos, out var entry) ? entry.Bot : null;

        public bool HasRunningEvent(int pos)
            => slots.Entries.TryGetValue(pos, out var entry) && entry.Event is not null;

        public Dictionary<int, EmulatorState> GetBotDashboardState()
        {
            return slots.Entries.Select(x =>
            {
                GameState? gameState = x.Value.GameState;
                EventState top = gameState is not null && gameState.State.TryPeek(out var peeked) ? peeked : EventState.None;
                string name = x.Value.Event is HgssPlanEvent { StepName.Length: > 0 } plan ? $"{x.Value.GetName(x.Key)}: {plan.StepName}" : x.Value.GetName(x.Key);
                return new KeyValuePair<int, EmulatorState>(x.Key, new EmulatorState(name, top, x.Value.Bot?.GameFlavor ?? gameState?.Profile.Flavor ?? GameFlavor.HGSS, gameState?.SpeedLines));
            }).ToDictionary();
        }

        public async Task<Dictionary<int, EmulatorState>> CancelBotOrEventAsync(int pos)
        {
            await runner.CancelAsync(pos);
            return GetBotDashboardState();
        }

        public EventArgumentOptions[] GetTopLevelOptions()
        {
            return EventRegistry.All.Where(e => e.OwnsEmulators && e.Name != "HGSS Shiny Starter Hunt").Select(e => e.Options).ToArray();
        }

        public async Task RefreshDashboardState()
        {
            await this.hubContext.Clients.All.ReceiveDashboardState(GetBotDashboardState());
        }
    }
}
