using ShinyBotHunter.Bot;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;
using ShinyBotHunter.Util;
using System.Diagnostics;

namespace ShinyBotHunter.BotEvents
{
    // The static encounter hunt (docs/specs/sinjoh-static.md, docs/research/sinjoh-static.md): save once at Run, then each
    // attempt replays the walk Run made to the circle. A step that goes wrong stops the hunt with its sentence.
    public class HgssStaticEncounterEvent : AbstractBotEvent<bool>
    {
        internal const string DidNotRespond = "The circle did not respond. This save has already received this Pokémon, or this Arceus has been used.";

        // How long the snapshot may stay the same during the walk: it stays FieldFree throughout, which takes 5.4 to 6.9 s.
        private static readonly TimeSpan WalkStale = TimeSpan.FromSeconds(15);

        // How long the snapshot may stay the same after a menu answer, and in a field script (the navigator's value).
        private static readonly TimeSpan MenuStale = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan ScriptStale = TimeSpan.FromSeconds(20);

        // How many times X may meet a script that started after the field was free before the hunt stops.
        internal const int StartMenuRounds = 3;

        // The field reads 6-frame holds; one-frame taps were missed in the spike (FR-14).
        private const string HoldA = "H.A.6;W.20";
        private const string HoldB = "H.B.6;W.20";

        // How long the tile may stay the same during the walk to the anchor.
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
        private readonly BotService botService;
        private readonly ILogger<HgssStaticEncounterEvent> logger;

        public HgssStaticEncounterEvent(IBot bot, StaticEncounterConfig config, StaticLocation location, StaticEncounterConfig.Entry encounter,
            string anchorWalk, string circleWalk, IServiceProvider provider, BotService botService)
        {
            this.bot = bot;
            this.config = config;
            this.location = location;
            this.encounter = encounter;
            this.anchorWalk = anchorWalk;
            this.circleWalk = circleWalk;
            this.botService = botService;
            this.reader = provider.GetRequiredService<PokemonStateReader>();
            this.persistenceService = provider.GetRequiredService<PokemonPersistenceService>();
            this.shinyAlertService = provider.GetRequiredService<ShinyAlertService>();
            this.logger = provider.GetRequiredService<ILogger<HgssStaticEncounterEvent>>();
        }

        public override async Task<bool> ExecuteWithResultAsync(GameState gameState, CancellationToken cancellationToken)
        {
            PushRunningState(gameState);
            await botService.RefreshDashboardState();

            bool complete = false;
            try
            {
                complete = await HuntAsync(gameState, bot, config, location, encounter, anchorWalk, circleWalk,
                    () => botService.StaticEncounterRefusalAsync(bot, location, cancellationToken),
                    () => reader.GetPartyState(bot),
                    persistenceService.AddEncounterAsync,
                    p => shinyAlertService.NotifyTargetFoundAsync(p, "received"),
                    persistenceService.AddCaughtPokemonAsync,
                    logger, cancellationToken) is null;
                return complete;
            }
            finally
            {
                if (!complete)
                {
                    // Stopped, cancelled or thrown out of: nothing is driving the bot any more, so nothing stays held.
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

        // Clears the macro, logs the sentence and leaves the slot idle, so Run is offered again and checks again. Not Waiting:
        // Resume would run the save at Run again from wherever the stop left the game.
        private static string Stop(GameState state, IBot bot, string sentence, ILogger logger)
        {
            bot.ClearMacro();
            logger.LogWarning("[Static] stopped: {Sentence}", sentence);
            state.SwapState(EventState.None);
            return sentence;
        }

        // -- Steps, internal for the tests --------------------------------------------------------

        // The run: the save at Run, then the attempts. Null when the hunt completed, otherwise the sentence it stopped with.
        // The delegates are the boundaries a test cannot run (AGENTS rule 2): Run's live checks, the emulator's party read,
        // the encounter log, the alert and the caught record.
        internal static async Task<string?> HuntAsync(GameState state, IBot bot, StaticEncounterConfig config, StaticLocation location,
            StaticEncounterConfig.Entry encounter, string anchorWalk, string circleWalk, Func<Task<string?>> checks, Func<Task<PokemonState>> readParty,
            Func<PersistPokemonData, Task> addEncounter, Func<PersistPokemonData, Task> alert, Func<PersistPokemonData, Task> addCaught,
            ILogger logger, CancellationToken ct)
        {
            var addresses = (HgssPointerService)bot.Addresses;
            // Resume after a parked shiny: the save alone, from the free field the operator left (FR-20a).
            if (state.TargetPokemon is not null)
            {
                return await SaveShinyAsync(state, bot, addresses, location, addCaught, HgssStaticStart.Stale, HgssStaticStart.WriteStale, logger);
            }
            Func<string, Task> press = async macro =>
            {
                bot.RunMacroString(macro);
                await bot.WaitForMacroAsync(ct);
            };
            // The one place the macro is printed (FR-12).
            logger.LogInformation("[Static] {Name}: species {Species}, circle ({SpotX}, {SpotY}) on map {Map}; " +
                "walk to the anchor: {AnchorWalk}; from the anchor facing {Facing}: {CircleWalk}",
                location.Name, encounter.Species, encounter.Spot[0], encounter.Spot[1], location.Anchor.Map, anchorWalk, location.Facing.ToString().ToLowerInvariant(), circleWalk);
            try
            {
                // Once, after Run's checks, so every reset returns to the checked game at the anchor (FR-3, FR-16).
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
                    if (await PromptAsync(bot.State, addresses, press, ScriptStale, MenuStale, logger, ct) is { } promptStop)
                    {
                        return Stop(state, bot, promptStop, logger);
                    }
                    if (await CutsceneAsync(bot.State, bot, addresses, press, TimeSpan.FromMilliseconds(config.CutsceneStaleMs), MenuStale, logger, ct) is { } cutsceneStop)
                    {
                        return Stop(state, bot, cutsceneStop, logger);
                    }
                    Stopwatch after = Stopwatch.StartNew();
                    if (await StartMenuAsync(bot.State, addresses, press, "the scripts after the hand-over", ScriptStale, MenuStale, logger, ct) is { } menuStop)
                    {
                        return Stop(state, bot, menuStop, logger);
                    }
                    logger.LogInformation("[Static] after the hand-over {Ms} ms, field free on map {Map}", after.ElapsedMilliseconds, await bot.Overworld.GetMapIdAsync(ct));

                    var (mon, summaryStop) = await SummaryAsync(bot.State, addresses, press, location, encounter, readParty, MenuStale, logger, ct);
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
                        // The unsaved shiny, read by Resume. Written by this hunt's task before it parks, read by the Resume
                        // task. BotEventRunner starts that task only after this task's teardown has cleared EventTask under
                        // the slot gate, and ResumeAsync runs under the same gate, so the two never run at once and the gate
                        // orders the write before the read. No lock.
                        state.TargetPokemon = persist;
                        await FinishAsync(bot, addresses, press, persist, alert, MenuStale, logger, ct);
                        return await SaveShinyAsync(state, bot, addresses, location, addCaught, HgssStaticStart.Stale, HgssStaticStart.WriteStale, logger);
                    }
                    if (await ResetAsync(bot, addresses, config, ((short)location.Anchor.X, (short)location.Anchor.Y, location.Facing), checks, MenuStale, logger, ct) is { } resetStop)
                    {
                        return Stop(state, bot, resetStop, logger);
                    }
                }
            }
            catch (GameStateTimeoutException ex)
            {
                // Its message already names what was awaited and the state that stayed.
                return Stop(state, bot, ex.Message, logger);
            }
        }

        // Run's walk to the anchor (FR-16): an empty macro is nothing to walk. Otherwise the macro runs until the tile is the
        // anchor's or stays the same for stale, then is cleared. Returns the phrase naming the walk; RunAsync checks the tile.
        internal static async Task<string> WalkToAnchorAsync(IBot bot, StaticLocation location, string macro, TimeSpan stale, CancellationToken ct)
        {
            if (macro.Length == 0)
            {
                return "no walk (already on the anchor)";
            }
            bot.RunMacroString(macro);
            await GameStateWait.TryUntilAsync(() => bot.Overworld.GetPositionAsync(ct), t => t == (location.Anchor.X, location.Anchor.Y), stale, null, ct);
            bot.ClearMacro();
            return $"the walk {macro}";
        }

        // Replays Run's walk, raced against the circle's script starting, which is the arrival (FR-5). The gate is the free
        // field, seen after the save or the reset. The event never searches: the macro is the parameter (FR-4).
        internal static async Task<string?> WalkAsync(IBot bot, StaticLocation location, StaticEncounterConfig.Entry encounter, string walkMacro, TimeSpan stale,
            ILogger logger, CancellationToken ct)
        {
            Stopwatch walk = Stopwatch.StartNew();
            bot.RunMacroString(walkMacro);
            GameSnapshot started;
            try
            {
                started = await GameStateWait.UntilAsync(bot.State, "the circle to start its script",
                    s => s.Screen == GameScreen.FieldTask && s.Script is not null, stale, logger, ct);
            }
            catch (GameStateTimeoutException)
            {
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
            // The step that started the script was the macro's last, so nothing of it is left to wait for.
            bot.ClearMacro();
            logger.LogInformation("[Static] walk {Ms} ms, script {Script}", walk.ElapsedMilliseconds, started.Script);
            return null;
        }

        // The circle's Yes/No (FR-6). The presser presses nothing at the menu, because until is checked first; its only presses
        // are A at a text arrow, for the refusal's text, each confirmed by the printer leaving the arrow. The Yes is one press,
        // not repeated: a dropped hold is the stale stop naming the menu.
        internal static async Task<string?> PromptAsync(IGameStateReader game, HgssPointerService addresses, Func<string, Task> press,
            TimeSpan scriptStale, TimeSpan menuStale, ILogger logger, CancellationToken ct)
        {
            GameSnapshot ended = await NavigatorEvent.PressThroughScriptAsync(game, addresses, press, "the circle script", scriptStale, logger, ct,
                s => s.Native == addresses.MenuChoiceNative || s.Screen == GameScreen.FieldFree, HoldA, HoldB);
            if (ended.Screen == GameScreen.FieldFree)
            {
                return DidNotRespond;
            }
            await press(GameStateWait.MenuWait + HoldA);
            await GameStateWait.UntilAsync(game, "the circle menu to take the Yes", s => s.Native != addresses.MenuChoiceNative, menuStale, logger, ct);
            logger.LogInformation("[Static] Yes");
            return null;
        }

        // The party count, [FieldSystem] - 0x23F44: the count only, never a slot, so nothing of the Pokémon is read here.
        internal static async Task<int> ReadPartyCountAsync(IMemoryClient memory, HgssPointerService addresses, CancellationToken ct)
        {
            ChainBlockResult read = (await memory.ReadChainBlocksAsync(
                new[] { new ChainBlockRequest(addresses.Anchor, new[] { addresses.PartySize }, 1) }, ct: ct))[0];
            if (read.Status != ChainBlockStatus.Ok)
                throw new InvalidOperationException($"[Static] the party count read failed: {read.Status} at hop {read.Hop}");
            return read.Bytes[0];
        }

        // From the Yes to the nickname question, then its No (FR-7, FR-8). The presser's only press here is A at the printer's
        // arrow, confirmed by the printer leaving it. About 127 s of the cutscene shows no native; that is pressed through by
        // nothing and is a stall only if the whole snapshot stays the same for cutsceneStale. The No is one press, not repeated.
        internal static async Task<string?> CutsceneAsync(IGameStateReader game, IMemoryClient memory, HgssPointerService addresses, Func<string, Task> press,
            TimeSpan cutsceneStale, TimeSpan menuStale, ILogger logger, CancellationToken ct)
        {
            Stopwatch cutscene = Stopwatch.StartNew();
            await NavigatorEvent.PressThroughScriptAsync(game, addresses, press, "the cutscene to reach the nickname question", cutsceneStale, logger, ct,
                s => s.Native == addresses.MenuChoiceNative, HoldA, HoldB);
            int count = await ReadPartyCountAsync(memory, addresses, ct);
            if (count != 2)
            {
                return $"At the nickname question the party holds {count}, not 2.";
            }
            logger.LogInformation("[Static] cutscene {Ms} ms (Yes to party count 2)", cutscene.ElapsedMilliseconds);
            await press(GameStateWait.MenuWait + HoldB);
            await GameStateWait.UntilAsync(game, "the nickname menu to take the No", s => s.Native != addresses.MenuChoiceNative, menuStale, logger, ct);
            logger.LogInformation("[Static] No to the nickname");
            return null;
        }

        // Presses through the scene's scripts to a free field, then X, confirmed by the start menu itself: its task function
        // with no script, in its idle state (3), the only state that takes input. A free field also occurs between two scripts of one scene, so a script running after the X means
        // the scene was not over: X opened nothing, the script is pressed through and X is gated again on the next free field.
        // X is sent once per free field and never while a script runs. Null with the start menu open.
        internal static async Task<string?> StartMenuAsync(IGameStateReader game, HgssPointerService addresses, Func<string, Task> press, string scene,
            TimeSpan scriptStale, TimeSpan menuStale, ILogger logger, CancellationToken ct)
        {
            for (int round = 1; round <= StartMenuRounds; round++)
            {
                await NavigatorEvent.PressThroughScriptAsync(game, addresses, press, scene, scriptStale, logger, ct, pressA: HoldA, pressB: HoldB);
                await press("H.X.6");
                GameSnapshot after = await GameStateWait.UntilAsync(game, "the start menu after X",
                    s => s.Screen == GameScreen.FieldTask && (s.TaskFunction == addresses.StartMenuTask && s.Script is null && s.StartMenuState == addresses.StartMenuIdle || s.Script is not null), menuStale, logger, ct);
                if (after.Script is null)
                {
                    return null;
                }
                logger.LogInformation("[Static] a script started after the field was free: script {Script}, round {Round} of {Rounds} ({Scene})", after.Script, round, StartMenuRounds, scene);
            }
            return $"{StartMenuRounds} times in a row a script started after the field was free, instead of the start menu after X ({scene}).";
        }

        // POKéMON, slot 2, SUMMARY, from the start menu StartMenuAsync confirmed (FR-9). Each press is
        // gated on the state the one before it confirmed and is sent once; the party menu and the summary are told apart by
        // the app's init function (FR-13), the summary by its init function with state 2, drawn. Slot 2 is read only once the
        // summary is on screen, as a player would see it.
        internal static async Task<(PokemonData? Mon, string? Stop)> SummaryAsync(IGameStateReader game, HgssPointerService addresses, Func<string, Task> press,
            StaticLocation location, StaticEncounterConfig.Entry encounter, Func<Task<PokemonState>> readParty, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            Stopwatch route = Stopwatch.StartNew();
            await press(Touch(encounter.PokemonTouch));
            await GameStateWait.UntilAsync(game, "the party list after POKéMON",
                s => s.Screen == GameScreen.OtherApp && s.AppInit == addresses.PartyMenuInit && s.AppState == addresses.PartyMenuList, stale, logger, ct);

            await press(Touch(encounter.SlotTouch));
            await GameStateWait.UntilAsync(game, "slot 2's context menu",
                s => s.AppInit == addresses.PartyMenuInit && s.AppState == addresses.PartyMenuContextMenu && s.PartyMonIndex == 1, stale, logger, ct);

            await press(Touch(encounter.SummaryTouch));
            await GameStateWait.UntilAsync(game, "slot 2's summary after SUMMARY",
                s => s.Screen == GameScreen.OtherApp && s.AppInit == addresses.SummaryInit && s.AppState == addresses.SummaryShown, stale, logger, ct);
            logger.LogInformation("[Static] summary on screen {Ms} ms", route.ElapsedMilliseconds);

            PokemonData mon = (await readParty()).PartyPokemon[1]!;
            if (mon.Species != encounter.Species)
            {
                return (null, $"Party slot 2 is species {mon.Species}, not {location.Name}'s species {encounter.Species}.");
            }
            return (mon, null);
        }

        // After the menu input-ready gap; a 3-frame touch (FR-14).
        private static string Touch(int[] xy) => $"{GameStateWait.MenuWait}S.{xy[0]}.{xy[1]}.3";

        // Back to the save from any screen, the summary included, then Run's checks and the tile and facing the walk was made
        // from, so the next attempt replays the walk from where it fits (FR-11). The reset is confirmed by the summary leaving
        // before the continue is pressed. Null when the game is back where it was saved.
        internal static async Task<string?> ResetAsync(IBot bot, HgssPointerService addresses, StaticEncounterConfig config,
            (short X, short Y, Direction Facing) start, Func<Task<string?>> checks, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            Stopwatch reset = Stopwatch.StartNew();
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.SoftResetMacro));
            await bot.WaitForMacroAsync(ct);
            await GameStateWait.UntilAsync(bot.State, "the soft reset to leave the summary",
                s => !(s.Screen == GameScreen.OtherApp && s.AppInit == addresses.SummaryInit), stale, logger, ct);
            if (await HgssStaticStart.WaitForIntroAsync(bot, addresses, HgssStaticStart.IntroDeadline, ct) is { } introStop)
            {
                return introStop;
            }
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.ContinueMacro));
            await bot.WaitForMacroAsync(ct);
            await Overworld.WaitForReadyAsync(bot.State, logger, ct);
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

        // The shiny (FR-11): the alert first, then B at the summary to the party list, B at the party list to the start menu
        // it was opened from (not the field) in its idle state (3), the only state that takes input, and B at the start menu to the free field, each confirmed before the next,
        // because the save starts from the field.
        internal static async Task FinishAsync(IBot bot, HgssPointerService addresses, Func<string, Task> press, PersistPokemonData persist,
            Func<PersistPokemonData, Task> alert, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            await alert(persist);

            await press(GameStateWait.MenuWait + "H.B.6");
            await GameStateWait.UntilAsync(bot.State, "the party list after B from the summary",
                s => s.AppInit == addresses.PartyMenuInit && s.AppState == addresses.PartyMenuList, stale, logger, ct);
            await press(GameStateWait.MenuWait + "H.B.6");
            await GameStateWait.UntilAsync(bot.State, "the start menu after B from the party list",
                s => s.Screen == GameScreen.FieldTask && s.Script is null && s.TaskFunction == addresses.StartMenuTask && s.StartMenuState == addresses.StartMenuIdle, stale, logger, ct);
            await press(GameStateWait.MenuWait + "H.B.6");
            await GameStateWait.UntilAsync(bot.State, "the field free after B from the start menu", s => s.Screen == GameScreen.FieldFree, stale, logger, ct);
        }

        // The shiny's gated save (FR-20, FR-20a), from the free field FinishAsync left or, on Resume, the one the operator
        // left; uncancellable, as the save it replaced was. A gate that fails parks the hunt in Waiting with the shiny kept and
        // nothing recorded or reset, so Resume saves again. Null when saved, recorded and complete; otherwise the sentence.
        internal static async Task<string?> SaveShinyAsync(GameState state, IBot bot, HgssPointerService a, StaticLocation location,
            Func<PersistPokemonData, Task> addCaught,
            TimeSpan stale, TimeSpan writeStale, ILogger logger)
        {
            var (_, stop) = await HgssStaticStart.SaveAsync(bot, a, stale, writeStale, logger, CancellationToken.None);
            if (stop is not null)
            {
                bot.ClearMacro();
                logger.LogWarning("[Static] parked: {Stop}", stop);
                state.SwapState(EventState.Waiting);
                return stop;
            }
            await addCaught(state.TargetPokemon!);
            await bot.FlushSave(CancellationToken.None);
            state.TargetPokemon = null;
            CompleteState(state);
            logger.LogInformation("[Static] Shiny {Name}. Saved.", location.Name);
            return null;
        }
    }
}
