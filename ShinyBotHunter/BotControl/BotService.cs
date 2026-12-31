using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Plans;
using ShinyBotHunter.BotEvents.StarterHunt;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.Discord;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.BotControl
{
    public class BotService
    {
        private static readonly TimeSpan StartAnswerDeadline = TimeSpan.FromSeconds(10);

        private readonly EmulatorSlotRegistry slots;
        private readonly BotEventRunner runner;
        private BotFactory botFactory;
        private IServiceProvider provider;
        private IHubContext<ElectronHub, IElectronClient> hubContext;
        private RomInfoService romInfoService;
        private GameProfiles profiles;
        private readonly ILogger<BotService> logger;
        private readonly WildStart wild;
        public BotService(IOptions<ApplicationSettings> appSettings, BotFactory botFactory, IServiceProvider provider, IHubContext<ElectronHub, IElectronClient> hubContext, RomInfoService romInfoService, GameProfiles profiles,
            ILogger<BotService> logger, ILogger<BotEventRunner> runnerLogger)
        {
            this.logger = logger;
            this.profiles = profiles;
            this.romInfoService = romInfoService;
            // Display slots and ports are one pool for all consoles: the ceiling is the sum of the per-console budgets.
            slots = new EmulatorSlotRegistry(appSettings.Value.TotalMaxEmulators);
            runner = new BotEventRunner(slots, RefreshDashboardState, s => provider.GetRequiredService<ShinyAlertService>().NotifyStopAsync(s), runnerLogger);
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
            return args.EventName switch
            {
                "Launch Bot" => await StartLaunchBotAsync(args, newPos),
                "Launch Bot + Continue" => await StartLaunchBotAndContinueAsync(args, newPos),
                "Shiny Starter Hunt" when StarterHuntMode(args.Mode) == GameFlavor.HGSS => await StartAsync(EventRegistry.Get("HGSS Shiny Starter Hunt"), args, newPos),
                "Wishmaker Jirachi Hunt" when slots.Entries.Values.Any(e => e.Event is WishmakerJirachiEvent) => throw new ArgumentException("A Wishmaker Jirachi Hunt is already running."),
                _ => await StartAsync(entry, args, newPos),
            };
        }

        private async Task<Dictionary<int, EmulatorState>> StartLaunchBotAsync(NewEventArguments args, int newPos)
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

        private async Task<Dictionary<int, EmulatorState>> StartLaunchBotAndContinueAsync(NewEventArguments args, int newPos)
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
                    await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(gameContext.GameFlavor, "ContinueGame"), async () =>
                    {
                        // No actions are offered until the save has loaded, so nothing reads the party at the title screen.
                        if (bot.Profile.CreateStateReader is not null)
                        {
                            if (bot.Profile.CloseJournal is { } closeJournal)
                            {
                                await closeJournal(bot, logger, CancellationToken.None);
                            }
                            await Overworld.WaitForReadyAsync(bot.State, logger, CancellationToken.None);
                        }
                    });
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
            if (args.EventName != "Resume" && slots.Entries[pos].Bot is { } idle
                && !await GameStateWait.AnswersWithinAsync(idle, idle.Addresses, idle.GameFileName, StartAnswerDeadline, logger))
            {
                throw new InvalidOperationException($"The emulator did not answer within {StartAnswerDeadline.TotalSeconds} s. Check its window, then start again.");
            }
            var started = args.EventName == "Resume" ? await ResumeAsync(args, pos) : await StartAsync(entry, args, pos);
            if (slots.Entries[pos].Bot is { } pressed) await provider.GetRequiredService<PokemonPersistenceService>().ReleaseHeldPhasesAsync(pressed.GameFlavor, pressed.GameFileName);
            if (slots.Entries[pos] is { Bot: { } hunter } followed && FollowedMilestone(followed) is { } milestone) await provider.GetRequiredService<AdminService>().FollowHuntAsync(hunter.GameFlavor, hunter.GameFileName, milestone);
            return started;
        }

        private async Task<Dictionary<int, EmulatorState>> StartAsync(EventRegistration entry, NewEventArguments args, int pos)
        {
            IBot? bot = GetBotAt(pos);
            var (ev, state, name) = await entry.Start!(new HuntStart(args, bot, pos, [.. slots.Entries.Values.Select(e => e.EventName)], profile => RequireCapability(entry, profile), provider, RefreshDashboardState, logger));
            if (entry.OwnsEmulators)
            {
                slots.Entries[pos] = new BotAndOrEvent();
            }
            slots.Entries[pos].GameState = state;
            runner.StartEvent(pos, slots.Entries[pos], ev, state, name, bot?.GameFileName ?? args.GameName, removeWhenDone: entry.OwnsEmulators);
            return GetBotDashboardState();
        }

        // A plan is in use while a hunt of it holds its event, running or parked in Waiting, which resumes that plan.
        internal static string? PlanInUseRefusal(IEnumerable<KeyValuePair<int, BotAndOrEvent>> entries, GameFlavor game, string name)
            => entries.FirstOrDefault(e => e.Value.Event is not null && e.Value.Bot?.GameFlavor == game && e.Value.EventName == Plan.EventName(name)) is { Value: not null } inUse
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

        private async Task<Dictionary<int, EmulatorState>> ResumeAsync(NewEventArguments args, int pos)
        {
            if (slots.Entries[pos].Event is { } multiHunt and (MultiStarterHuntEvent or MultiShinyHunterEvent))
            {
                // Resume is a call into the running hunt, not a restart. Awaited under the gate, so a second Resume
                // click settles the next parked shiny rather than the same one, and a fault fails this request.
                var resumeState = new GameState { Profile = slots.Entries[pos].GameState!.Profile, RefreshDashboard = RefreshDashboardState, Target = new ShinyTarget() };
                resumeState.State.Push(EventState.Resume);
                await multiHunt.ExecuteAsync(resumeState, CancellationToken.None);
                Dictionary<int, EmulatorState> state = GetBotDashboardState();
                // The teardown removes the entry only once it takes the gate this request holds; an answer carrying the
                // entry can land after the teardown's push and leave a card for a hunt that is gone.
                if (multiHunt is MultiStarterHuntEvent { QueueFinished: true }) state.Remove(pos);
                await hubContext.Clients.All.ReceiveDashboardState(state);
                return state;
            }
            slots.Entries[pos].GameState!.SwapState(EventState.Resume);
            runner.StartEvent(pos, slots.Entries[pos], slots.Entries[pos].Event!, slots.Entries[pos].GameState!, slots.Entries[pos].GetName(pos), slots.Entries[pos].Bot?.GameFileName, removeWhenDone: false);
            return GetBotDashboardState();
        }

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

        public async Task<PhoneStonesEstimate> EstimatePhoneStonesAsync(int pos, int leaf, int fire)
        {
            if (leaf is < 0 or > 99 || fire is < 0 or > 99)
            {
                throw new ArgumentException("An amount of stones is 0 to 99.");
            }
            if (GetBotAt(pos) is not { GameFlavor: GameFlavor.HGSS } bot)
            {
                throw new ArgumentException($"There is no HeartGold or SoulSilver bot at position: {pos}");
            }
            return await HgssSession.ReadRegisteredContactsAsync(bot, CancellationToken.None) is { } registered
                && await HgssSession.ReadItemsPocketCountAsync(bot, HgssPhoneStonesEstimate.LeafStone, CancellationToken.None) is { } leafInBag
                && await HgssSession.ReadItemsPocketCountAsync(bot, HgssPhoneStonesEstimate.FireStone, CancellationToken.None) is { } fireInBag
                ? HgssPhoneStonesEstimate.Compute(registered, (leaf, fire), (leafInBag, fireInBag))
                : throw new InvalidOperationException($"{bot.GameFileName}: the phone contacts and the bag could not be read. Try again once the game is in the field.");
        }

        public async Task<string?> CenterWarningAsync(int pos, (int Map, int X, int Y)? anchor)
            => slots.Entries.TryGetValue(pos, out var entry) ? await CenterWarningAsync(entry, anchor) : null;

        internal static async Task<string?> CenterWarningAsync(BotAndOrEvent entry, (int Map, int X, int Y)? anchor)
        {
            if (entry is not { EventTask: null, Bot: { GameFlavor: GameFlavor.DP or GameFlavor.Pt } bot })
            {
                return null;
            }
            (int Map, int X, int Y)? spot = anchor;
            if (spot is null)
            {
                GameSnapshot game = await bot.State.ReadAsync(CancellationToken.None);
                spot = game.Screen == GameScreen.FieldFree ? game.Tile : null;
            }
            return spot is { } tile ? await WildStart.CenterWarningAsync(bot.Profile, tile) : null;
        }

        public async Task<BotMilestones?> GetMilestonesAsync(int pos)
        {
            if (GetBotAt(pos) is not { } bot)
            {
                return null;
            }
            var list = MilestonePicker.List(provider.GetRequiredService<PhaseInfoService>().GetAllPhases([bot.GameFlavor])[bot.GameFlavor],
                profiles.Get(bot.GameFlavor).Milestones, romInfoService.GetByHandle(bot.GameFileName)?.Version, bot.GameFileName,
                await provider.GetRequiredService<PokemonPersistenceService>().GetCaughtPokemonAsync(bot.GameFlavor), provider.GetRequiredService<PokemonMetadataService>(),
                bot.Profile.Capabilities.HasFishing);
            return new BotMilestones(bot.GameFileName, list);
        }

        public Task<MilestoneAnchor?> SetAnchorAsync(int pos, GameFlavor game, string name, EncounterType type, int xRange, int yRange)
        {
            if (GetBotAt(pos) is not { } bot)
            {
                throw new ArgumentException($"There is no bot at position: {pos}");
            }
            return wild.SetAnchorAsync(pos, bot, game, name, type, xRange, yRange);
        }

        public Task<(string GameFileName, List<TreeOption> Trees)?> TreeOptionsAsync(int pos, GameFlavor game, string name)
        {
            if (GetBotAt(pos) is not { } bot)
            {
                throw new ArgumentException($"There is no bot at position: {pos}");
            }
            return wild.TreeOptionsAsync(pos, bot, game, name);
        }

        internal static string? ResyncRefusal(BotAndOrEvent entry) => entry.EventTask is null
            ? null
            : "A hunt is running on this bot. Resync works when it waits for Resume or is stopped.";

        internal static string? FollowedMilestone(BotAndOrEvent entry)
            => entry is { Bot: not null, Event: not HgssPhoneStonesEvent } ? entry.GameState?.Milestone : null;

        private IBot BotForResync(int pos)
        {
            if (!slots.Entries.TryGetValue(pos, out var entry) || entry.Bot is not { } bot)
            {
                throw new ArgumentException($"There is no bot at position: {pos}");
            }
            return ResyncRefusal(entry) is { } refusal ? throw new InvalidOperationException(refusal) : bot;
        }

        public async Task<ResyncDraft> ResyncAsync(int pos, List<ResyncChange>? reviewed = null)
        {
            IBot bot = BotForResync(pos);
            List<PokemonData> seen = await ReadPartyAndBoxesAsync(bot);
            await slots.Gate.WaitAsync();
            try
            {
                BotForResync(pos);
                var persistence = provider.GetRequiredService<PokemonPersistenceService>();
                var (draft, records) = CaughtResync.Draft(bot.GameFlavor, bot.GameFileName, await persistence.GetCaughtPokemonAsync(bot.GameFlavor), seen);
                return await CaughtResync.CommitAsync(draft, records, reviewed, changed => persistence.StoreResyncAsync(bot.GameFlavor, bot.GameFileName, changed,
                    provider.GetRequiredService<PhaseInfoService>().GetAllPhases([bot.GameFlavor])[bot.GameFlavor].Select(m => m.Name)));
            }
            finally
            {
                slots.Gate.Release();
            }
        }

        private async Task<List<PokemonData>> ReadPartyAndBoxesAsync(IBot bot)
        {
            string unread = $"{bot.GameFileName}: the party and boxes could not be read.";
            PokemonState state;
            try
            {
                state = await provider.GetRequiredService<PokemonStateReader>().GetPokemonState(bot);
            }
            catch (Exception ex) when (PokemonStateReader.IsPartyReadFailure(ex))
            {
                throw new InvalidOperationException($"{unread} {ex.Message}", ex);
            }
            return state.PartySize == 0 ? throw new InvalidOperationException($"{unread} The party is empty; try again once the game is in the field.") : state.ToList();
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
            var disabled = WildStart.DisabledByCapabilities(entry.Bot!.Profile.Flavor, entry.Bot!.Profile.Capabilities, entry.Bot!.Profile.IsPickupMember is not null);
            if (WildStart.HeadbuttRefusal(party) is { } headbutt)
            {
                disabled.TryAdd("EncounterType", new());
                disabled["EncounterType"].TryAdd(nameof(EncounterType.Headbutt), headbutt);
            }
            if (entry.Bot!.Profile.IsPickupMember is { } isPickupMember && WildStart.PickupRefusal(party, isPickupMember) is { } pickup)
            {
                disabled.TryAdd("Pickup", new());
                disabled["Pickup"].TryAdd("true", pickup);
            }
            if (entry.Bot!.Profile.Capabilities.HasFishing)
            {
                Modality[]? rods = party is null ? null : await wild.ReadRodsAsync(entry.Bot!);
                foreach (EncounterType type in WildStart.FishingTypes)
                {
                    if ((party is null ? WildStart.PartyUnreadable : WildStart.RodRefusal(type, rods)) is { } fishing)
                    {
                        disabled.TryAdd("EncounterType", new());
                        disabled["EncounterType"].TryAdd(type.ToString(), fishing);
                    }
                }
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
                && (eventTask is null || botEvent.Event is MultiStarterHuntEvent or MultiShinyHunterEvent))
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
