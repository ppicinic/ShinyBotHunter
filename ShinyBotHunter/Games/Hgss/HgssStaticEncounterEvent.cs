using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;
using System.Threading.Channels;

namespace ShinyBotHunter.Games.Hgss
{
    // Saves once at Run, then each attempt replays Run's walk to the circle (docs/research/sinjoh-static.md).
    public class HgssStaticEncounterEvent : AbstractBotEvent<bool>
    {
        internal const string DidNotRespond = "The circle did not respond. This save has already received this Pokémon, or this Arceus has been used.";

        // How long the snapshot may stay the same on the walk: it stays FieldFree throughout, which takes 5.4 to 6.9 s.
        private static readonly TimeSpan WalkStale = TimeSpan.FromSeconds(15);

        // How long the snapshot may stay the same after a menu answer, and in a field script (the navigator's value).
        private static readonly TimeSpan MenuStale = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan ScriptStale = TimeSpan.FromSeconds(20);

        private static readonly TimeSpan CutsceneStale = TimeSpan.FromSeconds(200);

        internal const int StartMenuRounds = 3;

        // The field reads 6-frame holds; one-frame taps were missed in the spike.
        private const string HoldA = "H.A.6;W.20";
        private const string HoldB = "H.B.6;W.20";

        private static readonly TimeSpan AnchorWalkStale = TimeSpan.FromSeconds(5);

        private readonly IBot bot;
        private readonly StaticEncounterConfig config;
        private readonly StaticLocation location;
        private readonly StaticEncounterConfig.Entry encounter;
        private readonly string anchorWalk;
        private readonly string circleWalk;
        private readonly PokemonStateReader reader;
        private readonly PokemonPersistenceService persistenceService;
        private readonly ShinyAlertService shinyAlertService;
        private readonly Func<Task> refreshDashboard;
        private readonly Func<CancellationToken, Task<string?>> refusal;
        private readonly ILogger<HgssStaticEncounterEvent> logger;

        public HgssStaticEncounterEvent(IBot bot, StaticEncounterConfig config, StaticLocation location, StaticEncounterConfig.Entry encounter,
            string anchorWalk, string circleWalk, IServiceProvider provider,
            Func<Task> refreshDashboard, Func<CancellationToken, Task<string?>> refusal)
        {
            this.bot = bot;
            this.config = config;
            this.location = location;
            this.encounter = encounter;
            this.anchorWalk = anchorWalk;
            this.circleWalk = circleWalk;
            this.refreshDashboard = refreshDashboard;
            this.refusal = refusal;
            this.reader = provider.GetRequiredService<PokemonStateReader>();
            this.persistenceService = provider.GetRequiredService<PokemonPersistenceService>();
            this.shinyAlertService = provider.GetRequiredService<ShinyAlertService>();
            this.logger = provider.GetRequiredService<ILogger<HgssStaticEncounterEvent>>();
        }

        private const int SpeciesArceus = 493;
        private const string OffTheStage = "Stand on the Mystri Stage in the Sinjoh Ruins.";
        private const string FieldNotFree = "Close any menu or text first: the player must be free to walk on the stage.";
        private const string NotOneArceus = "The party must be one Arceus and nothing else.";
        private const string NotTheEventArceus = "This Arceus is not the event Arceus or the Hall of Origin one.";
        private const int MetLocationHallOfOrigin = 86;
        private const string NoPathToTheCircle = "No path from here to the circle. Stand on the stage in front of the circles.";

        internal static async Task<string?> StaticEncounterRefusalAsync(WildStart wild, IBot bot, StaticLocation location, CancellationToken ct)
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
            byte[] copyThatPk4Decrypts = party.PartyPokemon[0]!.RawBytes!.ToArray();
            var arceus = new PKHeX.Core.PK4(copyThatPk4Decrypts);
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
            string? toAnchor = x == location.Anchor.X && y == location.Anchor.Y ? ""
                : p.Pathfind(location.Anchor.Map, x, y, location.Anchor.X, location.Anchor.Y, new Capability(), (byte)facing);
            string? toCircle = p.Pathfind(location.Anchor.Map, location.Anchor.X, location.Anchor.Y, entry.Spot[0], entry.Spot[1], new Capability(), (byte)location.Facing);
            if (toAnchor is null || toCircle is null)
            {
                return null;
            }
            return (toAnchor, toCircle);
        }

        internal static async Task<(IBotEvent Event, GameState State, string Name)> StartStaticEncounterAsync(HuntStart start)
        {
            NewEventArguments args = start.Args;
            IBot bot = start.Bot!;
            var wild = new WildStart(start.Provider, start.Logger);
            if (args.PhaseName is null)
            {
                throw new ArgumentException("PhaseName cannot be null for the static encounter hunt.");
            }
            StaticLocation location = Milestone.StaticLocationFor(bot.Profile.Milestones, args.StaticEncounter);
            if (Milestone.StaticChoiceRefusal(args.PhaseName, wild.Located(bot, args.PhaseName), location) is { } wrongChoice)
            {
                throw new ArgumentException(wrongChoice);
            }
            if (location.Kind == StaticKind.Egg)
            {
                return await HgssPrimoEggEvent.StartPrimoEggAsync(start, wild, args.PhaseName, location);
            }
            StaticEncounterConfig config = StaticEncounterConfig.Load(StaticEncounterConfig.DefaultPath);
            StaticEncounterConfig.Entry encounter = config.Find(location.Species);
            if (await StaticEncounterRefusalAsync(wild, bot, location, CancellationToken.None) is { } refusal)
            {
                throw new InvalidOperationException(refusal);
            }
            var (x, y) = await bot.Overworld.GetPositionAsync(CancellationToken.None);
            Direction facing = await bot.Overworld.GetFacingAsync(CancellationToken.None);
            var walks = StaticWalks(bot.Profile.Pathfinding!, location, encounter, x, y, facing)
                ?? throw new InvalidOperationException(NoPathToTheCircle);
            var staticEvent = new HgssStaticEncounterEvent(bot, config, location, encounter, walks.ToAnchor, walks.ToCircle, start.Provider,
                start.Refresh, ct => StaticEncounterRefusalAsync(wild, bot, location, ct));
            var state = new GameState()
            {
                Profile = bot.Profile,
                RefreshDashboard = start.Refresh,
                Bot = bot,
                Milestone = args.PhaseName,
                Target = new ShinyTarget(),
            };
            return (staticEvent, state, $"Static: {location.Name}");
        }

        public override async Task<bool> ExecuteWithResultAsync(GameState gameState, CancellationToken cancellationToken)
        {
            PushRunningState(gameState);
            await refreshDashboard();

            bool complete = false;
            try
            {
                complete = await HuntAsync(gameState, bot, config, CutsceneStale, location, encounter, anchorWalk, circleWalk,
                    () => refusal(cancellationToken),
                    () => reader.GetPartyState(bot),
                    persistenceService.AddEncounterAsync,
                    p => shinyAlertService.NotifyTargetFoundAsync(p, "received"),
                    persistenceService.AddCaughtPokemonAsync,
                    shinyAlertService.NotifyStopAsync,
                    logger, cancellationToken) is null;
                return complete;
            }
            finally
            {
                if (!complete)
                {
                    bot.ClearMacro();
                }
            }
        }

        // The dashboard decides which actions a slot offers from the top of this stack.
        private static void PushRunningState(GameState gameState)
        {
            if (gameState.State.Count == 0)
            {
                gameState.State.Push(EventState.Running);
            }
            else
            {
                gameState.SwapState(EventState.Running);
            }
        }

        private static void CompleteState(GameState gameState)
        {
            if (gameState.State.Count == 0)
            {
                gameState.State.Push(EventState.Complete);
            }
            else
            {
                gameState.SwapState(EventState.Complete);
            }
        }

        // Leaves the slot idle, so Run is offered again and checks again. Not Waiting: Resume would run the save at
        // Run again from wherever the stop left the game.
        private static string Stop(GameState state, IBot bot, string sentence, ILogger logger)
        {
            bot.ClearMacro();
            logger.LogWarning("[Static] stopped: {Sentence}", sentence);
            state.SwapState(EventState.None);
            return sentence;
        }

        internal static async Task<string?> HuntAsync(GameState state, IBot bot, StaticEncounterConfig config, TimeSpan cutsceneStale, StaticLocation location,
            StaticEncounterConfig.Entry encounter, string anchorWalk, string circleWalk, Func<Task<string?>> checks, Func<Task<PokemonState>> readParty,
            Func<PersistPokemonData, Task> addEncounter, Func<PersistPokemonData, Task> alert, Func<PersistPokemonData, Task> addCaught,
            Func<string, Task> notifyStop, ILogger logger, CancellationToken ct)
        {
            var session = new HgssSession(bot);
            var addresses = session.Addresses;
            // Resume after a parked shiny: the save alone, from the free field the operator left.
            if (state.TargetPokemon is not null)
            {
                return await SaveShinyAsync(state, bot, addresses, location, addCaught, notifyStop, HgssStaticStart.Stale, HgssStaticStart.WriteStale, logger);
            }
            logger.LogInformation("[Static] {Name}: species {Species}, circle ({SpotX}, {SpotY}) on map {Map}; " +
                "walk to the anchor: {AnchorWalk}; from the anchor facing {Facing}: {CircleWalk}",
                location.Name, encounter.Species, encounter.Spot[0], encounter.Spot[1], location.Anchor.Map, anchorWalk, location.Facing.ToString().ToLowerInvariant(), circleWalk);
            try
            {
                // Once, after Run's checks, so every reset returns to the checked game at the anchor.
                if (await HgssStaticStart.RunAsync(bot, addresses, location, () => WalkToAnchorAsync(bot, location, anchorWalk, AnchorWalkStale, ct), logger, ct) is { } startStop)
                {
                    return Stop(state, bot, startStop, logger);
                }

                int attempt = 0;
                while (true)
                {
                    attempt++;
                    logger.LogInformation("[Static] attempt {Attempt}", attempt);
                    if (await WalkAsync(bot, location, encounter, circleWalk, WalkStale, logger, ct) is { } walkStop)
                    {
                        return Stop(state, bot, walkStop, logger);
                    }
                    if (await PromptAsync(bot, addresses, ScriptStale, MenuStale, logger, ct) is { } promptStop)
                    {
                        return Stop(state, bot, promptStop, logger);
                    }
                    if (await CutsceneAsync(bot, bot, addresses, cutsceneStale, MenuStale, logger, ct) is { } cutsceneStop)
                    {
                        return Stop(state, bot, cutsceneStop, logger);
                    }
                    Stopwatch after = Stopwatch.StartNew();
                    if (await StartMenuAsync(bot, addresses, "the scripts after the hand-over", ScriptStale, MenuStale, logger, ct) is { } menuStop)
                    {
                        return Stop(state, bot, menuStop, logger);
                    }
                    logger.LogInformation("[Static] after the hand-over {Ms} ms, field free on map {Map}", after.ElapsedMilliseconds, await bot.Overworld.GetMapIdAsync(ct));

                    var (mon, summaryStop) = await SummaryAsync(bot, addresses, location, encounter, readParty, MenuStale, logger, ct);
                    if (summaryStop is not null)
                    {
                        return Stop(state, bot, summaryStop, logger);
                    }
                    var persist = new PersistPokemonData
                    {
                        PokemonData = mon!,
                        DateTime = DateTime.UtcNow,
                        Game = bot.GameFlavor,
                        Phase = state.Milestone,
                        GameFileName = bot.GameFileName,
                    };
                    await addEncounter(persist);
                    logger.LogInformation("[Static] attempt {Attempt}: {Name} species {Species}, pid {Pid:X8}, shinyValue {ShinyValue}, shiny {Shiny}", attempt, location.Name, mon!.Species, mon.PID, mon.ShinyValue, mon.IsShiny);

                    if (mon.IsShiny)
                    {
                        // Written here and read by the Resume task, which starts only once this teardown has
                        // cleared EventTask under the slot gate; ResumeAsync holds that gate too. No lock.
                        state.TargetPokemon = persist;
                        await FinishAsync(bot, addresses, persist, alert, MenuStale, logger, ct);
                        return await SaveShinyAsync(state, bot, addresses, location, addCaught, notifyStop, HgssStaticStart.Stale, HgssStaticStart.WriteStale, logger);
                    }
                    if (await ResetAsync(bot, session, config, ((short)location.Anchor.X, (short)location.Anchor.Y, location.Facing), checks, MenuStale, logger, ct) is { } resetStop)
                    {
                        return Stop(state, bot, resetStop, logger);
                    }
                }
            }
            catch (GameStateTimeoutException ex)
            {
                // Its message already names what was awaited and the state that stayed.
                if (state.TargetPokemon is not null)
                {
                    bot.ClearMacro();
                    logger.LogWarning(ex, "[Static] parked: {Stop}", ex.Message);
                    state.SwapState(EventState.Waiting);
                    await TellParkedAsync(notifyStop, bot.GameFileName, ex.Message, logger);
                    return ex.Message;
                }
                return Stop(state, bot, ex.Message, logger);
            }
        }

        internal static async Task TellParkedAsync(Func<string, Task> notifyStop, string gameFileName, string stop, ILogger logger)
        {
            string sentence = $"{gameFileName}: the hunt stopped before the shiny was saved. {stop} The shiny is in the party and still on the emulator; it is not recorded yet. " +
                "The hunt is waiting: press Resume once the game stands in the field, or save by hand and then press Resume.";
            try
            {
                await notifyStop(sentence);
            }
            catch (ChannelClosedException ex)
            {
                logger.LogWarning(ex, "The stop notice was not sent: {Sentence}", sentence);
            }
        }

        internal static async Task<string> WalkToAnchorAsync(IBot bot, StaticLocation location, string macro, TimeSpan stale, CancellationToken ct)
        {
            if (macro.Length == 0)
            {
                return "no walk (already on the anchor)";
            }
            Task ended = Task.CompletedTask;
            await GameStateWait.WalkAsync(bot, macro, m =>
            {
                ended = m;
                return GameStateWait.TryUntilAsync(() => bot.Overworld.GetPositionAsync(ct), t => t == (location.Anchor.X, location.Anchor.Y), stale, null, ct);
            }, ct);
            bot.ClearMacro();
            await ended;
            return $"the walk {macro}";
        }

        // Raced against the circle's script starting, which is the arrival. The gate is the free field, seen after
        // the save or the reset.
        internal static async Task<string?> WalkAsync(IBot bot, StaticLocation location, StaticEncounterConfig.Entry encounter, string walkMacro, TimeSpan stale,
            ILogger logger, CancellationToken ct)
        {
            Stopwatch walk = Stopwatch.StartNew();
            Task ended = Task.CompletedTask;
            GameSnapshot started;
            try
            {
                started = await GameStateWait.WalkAsync(bot, walkMacro, m =>
                {
                    ended = m;
                    return GameStateWait.UntilAsync(bot.State, "the circle to start its script",
                        s => s.Screen == GameScreen.FieldTask && s.Script is not null, stale, logger, ct);
                }, ct);
            }
            catch (GameStateTimeoutException)
            {
                bot.ClearMacro();
                await ended;
                ushort map = await bot.Overworld.GetMapIdAsync(ct);
                (short x, short y) = await bot.Overworld.GetPositionAsync(ct);
                if (map == location.Anchor.Map && x == encounter.Spot[0] && y == encounter.Spot[1])
                {
                    return DidNotRespond;
                }
                Direction facing = await bot.Overworld.GetFacingAsync(ct);
                return $"The walk to {location.Name} ended on map {map}, tile ({x}, {y}), facing {facing.ToString().ToLowerInvariant()}; " +
                    $"the circle is at ({encounter.Spot[0]}, {encounter.Spot[1]}).";
            }
            // The step that started the script was the macro's last; the clear ends its wait.
            bot.ClearMacro();
            await ended;
            logger.LogInformation("[Static] walk {Ms} ms, script {Script}", walk.ElapsedMilliseconds, started.Script);
            return null;
        }

        // Nothing is pressed at the menu, since until is checked first; the presser's only press is A at a text arrow,
        // confirmed by the printer leaving it. A dropped Yes hold is not repeated: the stale stop names the menu.
        internal static async Task<string?> PromptAsync(IBot bot, HgssPointerService addresses,
            TimeSpan scriptStale, TimeSpan menuStale, ILogger logger, CancellationToken ct)
        {
            GameSnapshot ended = await HgssNavigatorEvent.PressThroughScriptAsync(bot, addresses, "the circle script", scriptStale, logger, ct,
                s => s.Native == addresses.MenuChoiceNative || s.Screen == GameScreen.FieldFree, HoldA, HoldB);
            if (ended.Screen == GameScreen.FieldFree)
            {
                return DidNotRespond;
            }
            await GameStateWait.PressThenUntilAsync(bot, bot.State, GameStateWait.MenuWait + HoldA, "the circle menu to take the Yes",
                s => s.Native != addresses.MenuChoiceNative, menuStale, logger, ct);
            logger.LogInformation("[Static] Yes");
            return null;
        }

        // The party count, [FieldSystem] - 0x23F44: the count only, so nothing of the Pokémon is read here.
        internal static async Task<int> ReadPartyCountAsync(IMemoryClient memory, HgssPointerService addresses, CancellationToken ct)
        {
            ChainBlockResult read = (await memory.ReadChainBlocksAsync(
                new[] { new ChainBlockRequest(addresses.Anchor, new[] { addresses.PartySize }, 1) }, ct: ct))[0];
            if (read.Status != ChainBlockStatus.Ok)
                throw new InvalidOperationException($"[Static] the party count read failed: {read.Status} at hop {read.Hop}");
            return read.Bytes[0];
        }

        // About 127 s of the cutscene shows no native and gets no press; it is a stall only if the whole snapshot
        // stays the same for cutsceneStale. The presser presses only A at the printer's arrow; the No is not repeated.
        internal static async Task<string?> CutsceneAsync(IBot bot, IMemoryClient memory, HgssPointerService addresses,
            TimeSpan cutsceneStale, TimeSpan menuStale, ILogger logger, CancellationToken ct)
        {
            Stopwatch cutscene = Stopwatch.StartNew();
            await HgssNavigatorEvent.PressThroughScriptAsync(bot, addresses, "the cutscene to reach the nickname question", cutsceneStale, logger, ct,
                s => s.Native == addresses.MenuChoiceNative, HoldA, HoldB);
            int count = await ReadPartyCountAsync(memory, addresses, ct);
            if (count != 2)
            {
                return $"At the nickname question the party holds {count}, not 2.";
            }
            logger.LogInformation("[Static] cutscene {Ms} ms (Yes to party count 2)", cutscene.ElapsedMilliseconds);
            await GameStateWait.PressThenUntilAsync(bot, bot.State, GameStateWait.MenuWait + HoldB, "the nickname menu to take the No",
                s => s.Native != addresses.MenuChoiceNative, menuStale, logger, ct);
            logger.LogInformation("[Static] No to the nickname");
            return null;
        }

        // X is confirmed by the start menu's idle state (3), the only one that takes input. A free field also
        // occurs between a scene's scripts: a script after X means X opened nothing, and X is gated again.
        internal static async Task<string?> StartMenuAsync(IBot bot, HgssPointerService addresses, string scene,
            TimeSpan scriptStale, TimeSpan menuStale, ILogger logger, CancellationToken ct)
        {
            for (int round = 1; round <= StartMenuRounds; round++)
            {
                await HgssNavigatorEvent.PressThroughScriptAsync(bot, addresses, scene, scriptStale, logger, ct, pressA: HoldA, pressB: HoldB);
                (GameSnapshot after, _) = await GameStateWait.PressThenUntilAsync(bot, bot.State, "H.X.6", "the start menu after X",
                    s => s.Screen == GameScreen.FieldTask && (s.TaskFunction == addresses.StartMenuTask && s.Script is null && s.StartMenuState == addresses.StartMenuIdle || s.Script is not null), menuStale, logger, ct);
                if (after.Script is null)
                {
                    return null;
                }
                logger.LogInformation("[Static] a script started after the field was free: script {Script}, round {Round} of {Rounds} ({Scene})", after.Script, round, StartMenuRounds, scene);
            }
            return $"{StartMenuRounds} times in a row a script started after the field was free, instead of the start menu after X ({scene}).";
        }

        // Each press is sent once, gated on the state the one before confirmed; the summary is told apart by its init
        // function, drawn at state 2. Slot 2 is read only once the summary is on screen, as a player would see it.
        internal static async Task<(PokemonData? Mon, string? Stop)> SummaryAsync(IBot bot, HgssPointerService addresses,
            StaticLocation location, StaticEncounterConfig.Entry encounter, Func<Task<PokemonState>> readParty, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            Stopwatch route = Stopwatch.StartNew();
            await GameStateWait.PressThenUntilAsync(bot, bot.State, Touch(encounter.PokemonTouch), "the party list after POKéMON",
                s => s.Screen == GameScreen.OtherApp && s.AppInit == addresses.PartyMenuInit && s.AppState == addresses.PartyMenuList, stale, logger, ct);

            await GameStateWait.PressThenUntilAsync(bot, bot.State, Touch(encounter.SlotTouch), "slot 2's context menu",
                s => s.AppInit == addresses.PartyMenuInit && s.AppState == addresses.PartyMenuContextMenu && s.PartyMonIndex == 1, stale, logger, ct);

            await GameStateWait.PressThenUntilAsync(bot, bot.State, Touch(encounter.SummaryTouch), "slot 2's summary after SUMMARY",
                s => s.Screen == GameScreen.OtherApp && s.AppInit == addresses.SummaryInit && s.AppState == addresses.SummaryShown, stale, logger, ct);
            logger.LogInformation("[Static] summary on screen {Ms} ms", route.ElapsedMilliseconds);

            PokemonData mon = (await readParty()).PartyPokemon[1]!;
            if (mon.Species != encounter.Species)
            {
                return (null, $"Party slot 2 is species {mon.Species}, not {location.Name}'s species {encounter.Species}.");
            }
            return (mon, null);
        }

        private static string Touch(int[] xy) => $"{GameStateWait.MenuWait}S.{xy[0]}.{xy[1]}.3";

        // The reset is confirmed by the summary leaving before the continue is pressed; the tile and facing are
        // checked so the next attempt replays the walk from where it fits.
        internal static async Task<string?> ResetAsync(IBot bot, HgssSession session, StaticEncounterConfig config,
            (short X, short Y, Direction Facing) start, Func<Task<string?>> checks, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            Stopwatch reset = Stopwatch.StartNew();
            if (await session.SoftResetAsync(config.SoftResetMacro, () => GameStateWait.UntilAsync(bot.State, "the soft reset to leave the summary",
                s => !(s.Screen == GameScreen.OtherApp && s.AppInit == session.Addresses.SummaryInit), stale, logger, ct), ct) is { } introStop)
            {
                return introStop;
            }
            await session.ContinueAsync(config.ContinueMacro, logger, ct);
            logger.LogInformation("[Static] reset {Ms} ms to the free field", reset.ElapsedMilliseconds);

            if (await checks() is { } refusal)
            {
                return refusal;
            }
            (short x, short y) = await bot.Overworld.GetPositionAsync(ct);
            Direction facing = await bot.Overworld.GetFacingAsync(ct);
            if (x != start.X || y != start.Y || facing != start.Facing)
            {
                return $"After the soft reset the player is at tile ({x}, {y}) facing {facing.ToString().ToLowerInvariant()}, " +
                    $"not ({start.X}, {start.Y}) facing {start.Facing.ToString().ToLowerInvariant()}, where the walk was made from.";
            }
            return null;
        }

        // Three Bs to the free field the save starts from, each confirmed before the next; B at the party list
        // returns to the start menu it was opened from, not the field.
        internal static async Task FinishAsync(IBot bot, HgssPointerService addresses, PersistPokemonData persist,
            Func<PersistPokemonData, Task> alert, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            await alert(persist);

            await GameStateWait.PressThenUntilAsync(bot, bot.State, GameStateWait.MenuWait + "H.B.6", "the party list after B from the summary",
                s => s.AppInit == addresses.PartyMenuInit && s.AppState == addresses.PartyMenuList, stale, logger, ct);
            await GameStateWait.PressThenUntilAsync(bot, bot.State, GameStateWait.MenuWait + "H.B.6", "the start menu after B from the party list",
                s => s.Screen == GameScreen.FieldTask && s.Script is null && s.TaskFunction == addresses.StartMenuTask && s.StartMenuState == addresses.StartMenuIdle, stale, logger, ct);
            await GameStateWait.PressThenUntilAsync(bot, bot.State, GameStateWait.MenuWait + "H.B.6", "the field free after B from the start menu", s => s.Screen == GameScreen.FieldFree, stale, logger, ct);
        }

        // Uncancellable. A failed gate parks the hunt in Waiting with the shiny kept and nothing recorded or reset,
        // so Resume saves again.
        internal static async Task<string?> SaveShinyAsync(GameState state, IBot bot, HgssPointerService a, StaticLocation location,
            Func<PersistPokemonData, Task> addCaught, Func<string, Task> notifyStop,
            TimeSpan stale, TimeSpan writeStale, ILogger logger)
        {
            string? stop;
            Exception? transport = null;
            try
            {
                (_, stop) = await HgssStaticStart.SaveAsync(bot, a, stale, writeStale, logger, CancellationToken.None);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
            {
                transport = ex;
                stop = $"The emulator did not answer during the save ({ex.GetType().Name}: {ex.Message}).";
            }
            if (stop is not null)
            {
                bot.ClearMacro();
                logger.LogWarning(transport, "[Static] parked: {Stop}", stop);
                state.SwapState(EventState.Waiting);
                await TellParkedAsync(notifyStop, bot.GameFileName, stop, logger);
                return stop;
            }
            await addCaught(state.TargetPokemon!);
            state.TargetPokemon = null;
            await bot.FlushSave(CancellationToken.None);
            CompleteState(state);
            logger.LogInformation("[Static] Shiny {Name}. Saved.", location.Name);
            return null;
        }
    }
}
