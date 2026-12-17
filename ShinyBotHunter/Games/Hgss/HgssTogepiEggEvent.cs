using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;

namespace ShinyBotHunter.Games.Hgss
{
    // An egg's contents are fixed when it is received, so the reset point is before the NPC hands it over.
    // The shiny call waits for the hatch animation, which plays the sparkle: no player can see the egg's PID.
    public class HgssTogepiEggEvent : AbstractBotEvent<PokemonData?>
    {
        private enum EggHuntState
        {
            NotStarted,
            ReceivingEgg,
            Hatching,
            SoftResetting,
            Complete,
        }

        private static readonly TimeSpan HatchStale = TimeSpan.FromSeconds(30);

        private readonly IBot bot;
        private readonly GameFlavor flavor;
        private readonly string phase;
        private readonly PokemonStateReader reader;
        private readonly PathfindingService pathfindingService;
        private readonly PokemonPersistenceService persistenceService;
        private readonly ShinyAlertService shinyAlertService;
        private readonly Func<Task> refreshDashboard;
        private readonly EggHuntConfig config;
        private readonly HgssPointerService addresses;
        private readonly HgssEggHatch hatch;
        private readonly ILogger<HgssTogepiEggEvent> logger;

        private EggHuntState state = EggHuntState.NotStarted;

        public HgssTogepiEggEvent(IBot bot, GameFlavor flavor, string phase, IServiceProvider provider, Func<Task> refreshDashboard)
        {
            this.bot = bot;
            this.addresses = new HgssSession(bot).Addresses;
            this.flavor = flavor;
            this.phase = phase;
            this.refreshDashboard = refreshDashboard;
            this.reader = provider.GetRequiredService<PokemonStateReader>();
            this.pathfindingService = bot.Profile.Pathfinding!;
            this.persistenceService = provider.GetRequiredService<PokemonPersistenceService>();
            this.shinyAlertService = provider.GetRequiredService<ShinyAlertService>();
            this.logger = provider.GetRequiredService<ILogger<HgssTogepiEggEvent>>();
            // Loaded per run, not at boot, so the corridor can be corrected without a restart. Throws on anything
            // unmeasured, so it runs at construction, before the dashboard reports the event as started.
            this.config = EggHuntConfig.Load(EggHuntConfig.DefaultPath);
            this.hatch = new HgssEggHatch(bot, addresses, reader, HatchStale, provider.GetRequiredService<ILogger<HgssEggHatch>>());
        }

        internal static async Task<(IBotEvent Event, GameState State, string Name)> StartTogepiEggAsync(HuntStart start)
        {
            NewEventArguments args = start.Args;
            IBot bot = start.Bot!;
            if (args.PhaseName is null)
            {
                throw new ArgumentException("PhaseName cannot be null for the Togepi egg hunt.");
            }
            await HgssPrimoEggEvent.EnsurePartyHasRoomForEggAsync(bot, start.Provider, start.Logger);
            var eggEvent = new HgssTogepiEggEvent(bot, bot.GameFlavor, args.PhaseName, start.Provider, start.Refresh);
            var state = new GameState()
            {
                Profile = bot.Profile,
                RefreshDashboard = start.Refresh,
                Bot = bot,
                Milestone = args.PhaseName,
                Target = new ShinyTarget(),
            };
            return (eggEvent, state, $"Togepi Egg: {args.PhaseName}");
        }

        public override async Task<PokemonData?> ExecuteWithResultAsync(GameState gameState, CancellationToken cancellationToken)
        {
            PushRunningState(gameState);
            await RefreshDashboardAsync();

            try
            {
                await EnsureStartPositionAsync(cancellationToken);
                if (cancellationToken.IsCancellationRequested) return null;

                while (!cancellationToken.IsCancellationRequested)
                {
                    uint eggPid = await ReceiveEggAsync(cancellationToken);
                    if (cancellationToken.IsCancellationRequested) break;

                    SetState(EggHuntState.Hatching);
                    await hatch.PaceUntilHatchAsync(BuildPaceMacro(), cancellationToken);
                    PokemonData hatched = await hatch.HatchAsync(eggPid, cancellationToken);

                    var persistPokemon = new PersistPokemonData()
                    {
                        PokemonData = hatched,
                        DateTime = DateTime.UtcNow,
                        Game = flavor,
                        Phase = phase,
                        GameFileName = bot.GameFileName,
                    };
                    await persistenceService.AddEncounterAsync(persistPokemon);
                    logger.LogInformation("[TogepiEgg] Hatched {Name}, shinyValue={ShinyValue}, shiny={Shiny}", hatched.Name, hatched.ShinyValue, hatched.IsShiny);

                    if (hatched.IsShiny)
                    {
                        await SaveAndFinishAsync(persistPokemon);
                        state = EggHuntState.Complete;
                        CompleteState(gameState);
                        await RefreshDashboardAsync();
                        return hatched;
                    }

                    await SoftResetAsync(cancellationToken);
                }
            }
            finally
            {
                if (state != EggHuntState.Complete)
                {
                    try
                    {
                        bot.ClearMacro();
                    }
                    catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException) { }
                }
            }

            return null;
        }

        // ReceiveTogepiEgg is a fixed input trace from one tile and facing, so the event walks there once and saves,
        // making it the reset point. Already there: no walk and no save, so a correct save is never rewritten.
        private async Task EnsureStartPositionAsync(CancellationToken cancellationToken)
        {
            await Overworld.WaitForReadyAsync(bot.State, logger, cancellationToken);

            ushort mapId = await bot.Overworld.GetMapIdAsync(cancellationToken);
            (short x, short y) = await bot.Overworld.GetPositionAsync(cancellationToken);
            Direction facing = await bot.Overworld.GetFacingAsync(cancellationToken);

            if (mapId == config.StartMapId && x == config.StartX && y == config.StartY && facing == config.StartFacingDirection)
            {
                logger.LogInformation("[TogepiEgg] Already at the start position (map={Map} ({X},{Y}) facing={Facing}).", mapId, x, y, config.StartFacingDirection);
                return;
            }

            // No cross-map routing: the save is meant to be in this area, so another map is not fixed by walking.
            if (mapId != config.StartMapId)
            {
                throw new InvalidOperationException(
                    $"Bot is on map {mapId} but the hunt starts on map {config.StartMapId}. Load a save in the right area before starting this hunt.");
            }

            if (x != config.StartX || y != config.StartY)
            {
                logger.LogInformation("[TogepiEgg] At map={Map} ({X},{Y}); walking to the start tile ({StartX},{StartY}).", mapId, x, y, config.StartX, config.StartY);
                string? walk = pathfindingService.Pathfind(mapId, x, y, config.StartX, config.StartY, new Capability(), (byte)facing);
                if (walk is null)
                {
                    throw new InvalidOperationException(
                        $"No route from ({x},{y}) to the start tile ({config.StartX},{config.StartY}) on map {mapId}.");
                }
                bot.RunMacroString(walk);
                await bot.WaitForMacroAsync(cancellationToken);
                await Overworld.WaitForReadyAsync(bot.State, logger, cancellationToken);

                (x, y) = await bot.Overworld.GetPositionAsync(cancellationToken);
                if (x != config.StartX || y != config.StartY)
                {
                    throw new InvalidOperationException(
                        $"Walked to the start tile but ended up at ({x},{y}) instead of ({config.StartX},{config.StartY}).");
                }
                facing = await bot.Overworld.GetFacingAsync(cancellationToken);
            }

            if (facing != config.StartFacingDirection)
            {
                // A short tap turns in place rather than stepping; only safe because the facing differs, since tapping
                // the direction already faced would walk off the tile.
                bot.RunMacroString($"T.{config.StartFacingDirection};W.5");
                await bot.WaitForMacroAsync(cancellationToken);
            }

            await Task.Delay(config.StartPositionSettleMs, cancellationToken);

            logger.LogInformation("[TogepiEgg] At the start position; saving so soft resets return here.");
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(flavor, config.SaveMacro));
            await bot.WaitForMacroAsync(cancellationToken);
            await bot.FlushSave();
            await Task.Delay(config.PostSaveDelayMs, cancellationToken);
        }

        // Returns the egg's PID, which the hatched pokemon keeps and is identified by later.
        private async Task<uint> ReceiveEggAsync(CancellationToken cancellationToken)
        {
            SetState(EggHuntState.ReceivingEgg);
            // The macro opens by pressing A immediately, so it has to start from a settled overworld.
            await Overworld.WaitForReadyAsync(bot.State, logger, cancellationToken);
            await Task.Delay(config.StartPositionSettleMs, cancellationToken);

            bot.RunMacroString(MacroRegistry.Instance.GetMacro(flavor, config.ReceiveEggMacro));
            await bot.WaitForMacroAsync(cancellationToken);

            var sw = Stopwatch.StartNew();
            while (!cancellationToken.IsCancellationRequested)
            {
                PokemonData?[]? party = await TryReadPartyAsync();
                if (party is not null)
                {
                    for (int i = 0; i < party.Length; i++)
                    {
                        var mon = party[i]!;
                        if (mon.IsEgg && mon.Species == config.EggSpecies)
                        {
                            logger.LogInformation("[TogepiEgg] Egg in party slot {Slot}, pid={Pid:X8}, ivs=0x{Ivs:X8}.", i + 1, mon.PID, mon.IVs);
                            return mon.PID;
                        }
                    }
                }
                if (sw.ElapsedMilliseconds > config.EggWaitTimeoutMs)
                {
                    throw new InvalidOperationException(
                        $"No species {config.EggSpecies} egg appeared in the party {config.EggWaitTimeoutMs}ms after the '{config.ReceiveEggMacro}' macro finished. " +
                        "The macro is most likely a placeholder, out of sync with the save file, or ended before the NPC handed the egg over.");
                }
                await Task.Delay(GameStateWait.PollIntervalMs, cancellationToken);
            }
            return 0;
        }

        private async Task SaveAndFinishAsync(PersistPokemonData persistPokemon)
        {
            logger.LogInformation("[TogepiEgg] Shiny {Name}. Saving.", persistPokemon.PokemonData.Name);
            await shinyAlertService.NotifyTargetFoundAsync(persistPokemon, "hatched");

            bot.RunMacroString(MacroRegistry.Instance.GetMacro(flavor, config.SaveMacro));
            await bot.WaitForMacroAsync();
            await persistenceService.AddCaughtPokemonAsync(persistPokemon);
            await Task.Delay(1000);
            await bot.FlushSave();
            await Task.Delay(config.PostSaveDelayMs);
        }

        private async Task SoftResetAsync(CancellationToken cancellationToken)
        {
            SetState(EggHuntState.SoftResetting);
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(flavor, config.SoftResetMacro));
            await bot.WaitForMacroAsync(cancellationToken);
            await Task.Delay(config.SoftResetDelayMs, cancellationToken);

            bot.RunMacroString(MacroRegistry.Instance.GetMacro(flavor, config.ContinueMacro));
            await bot.WaitForMacroAsync(cancellationToken);
            await Task.Delay(config.PostContinueDelayMs, cancellationToken);
            await Overworld.WaitForReadyAsync(bot.State, logger, cancellationToken);
        }

        // The M command holds a direction until the coordinate lands, so one entry per end is a complete round trip.
        private string BuildPaceMacro()
        {
            if (config.IsVerticalCorridor)
            {
                // Up decreases y.
                return $"M.Up.{config.HatchLow}.{addresses.TrainerY};M.Down.{config.HatchHigh}.{addresses.TrainerY}";
            }
            return $"M.Left.{config.HatchLow}.{addresses.TrainerX};M.Right.{config.HatchHigh}.{addresses.TrainerX}";
        }

        // Not the bytes read here: the emulator re-reads every slot once per frame until the party validates, while
        // an HTTP retry gives up in the overworld reload after the hatch, when the party is unreadable for many frames.
        private async Task<PokemonData?[]?> TryReadPartyAsync()
        {
            try
            {
                PokemonState state = await reader.GetPartyState(bot);
                var party = new PokemonData?[state.PartySize];
                for (int i = 0; i < state.PartySize; i++)
                {
                    party[i] = state.PartyPokemon[i];
                }
                return party;
            }
            catch (PartyReadUnavailableException ex)
            {
                // Expected while the party is mid-write or the field is loading; the caller polls. An egg rejected by
                // ApiHawk's PokemonValidator would land here too, with the failing check named in the reason text.
                logger.LogWarning(ex, "[TogepiEgg] Party not readable yet: ");
                return null;
            }
        }

        private void SetState(EggHuntState next)
        {
            state = next;
            logger.LogInformation("[TogepiEgg] State: {State}", next);
        }

        // The dashboard decides a slot's actions from this stack's top; Running is neither Complete nor Waiting.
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

        private async Task RefreshDashboardAsync()
        {
            await refreshDashboard();
        }
    }
}
