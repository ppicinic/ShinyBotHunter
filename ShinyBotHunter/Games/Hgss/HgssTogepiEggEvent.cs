using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokemon;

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
        private readonly PokemonPersistenceService persistenceService;
        private readonly ShinyAlertService shinyAlertService;
        private readonly Func<Task> refreshDashboard;
        private readonly EggHuntConfig config;
        private readonly StaticLocation location;
        private readonly HgssSession session;
        private readonly HgssPointerService addresses;
        private readonly HgssEggHatch hatch;
        private readonly HgssNavigatorEvent navigator;
        private readonly ILogger<HgssTogepiEggEvent> logger;

        private EggHuntState state = EggHuntState.NotStarted;

        public HgssTogepiEggEvent(IBot bot, GameFlavor flavor, string phase, IServiceProvider provider, Func<Task> refreshDashboard)
        {
            this.bot = bot;
            this.session = new HgssSession(bot);
            this.addresses = session.Addresses;
            this.flavor = flavor;
            this.phase = phase;
            this.refreshDashboard = refreshDashboard;
            this.reader = provider.GetRequiredService<PokemonStateReader>();
            this.persistenceService = provider.GetRequiredService<PokemonPersistenceService>();
            this.shinyAlertService = provider.GetRequiredService<ShinyAlertService>();
            this.logger = provider.GetRequiredService<ILogger<HgssTogepiEggEvent>>();
            // Loaded per run, not at boot, so the corridor can be corrected without a restart. Throws on anything
            // unmeasured, so it runs at construction, before the dashboard reports the event as started.
            this.config = EggHuntConfig.Load(EggHuntConfig.DefaultPath);
            this.location = new StaticLocation("Togepi egg", "", StaticKind.Egg, config.EggSpecies,
                new Anchor(config.StartMapId, config.StartX, config.StartY, 0, 0), config.StartFacingDirection, true);
            this.hatch = new HgssEggHatch(bot, addresses, reader, HatchStale, provider.GetRequiredService<ILogger<HgssEggHatch>>());
            this.navigator = new HgssNavigatorEvent(reader, shinyAlertService, provider.GetRequiredService<ILogger<HgssNavigatorEvent>>());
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
                // Resume after a parked shiny: the save alone, from the free field the operator left.
                if (gameState.TargetPokemon is { } unsaved)
                {
                    if (await SaveShinyAsync(gameState) is null)
                    {
                        state = EggHuntState.Complete;
                    }
                    await RefreshDashboardAsync();
                    return state == EggHuntState.Complete ? unsaved.PokemonData : null;
                }

                await EnsureStartPositionAsync(bot, addresses, location, async () =>
                    $"the navigator in {await HgssPrimoEggEvent.NavigateAsync(bot, navigator, location.Anchor.Map, location.Anchor.X, location.Anchor.Y, cancellationToken)}",
                    logger, cancellationToken);

                while (!cancellationToken.IsCancellationRequested)
                {
                    SetState(EggHuntState.ReceivingEgg);
                    uint eggPid = await ReceiveEggAsync(bot, reader, config, logger, cancellationToken);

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
                        // Read by the Resume task, which starts only after this teardown, under the slot gate. No lock.
                        gameState.TargetPokemon = persistPokemon;
                        logger.LogInformation("[TogepiEgg] Shiny {Name}. Saving.", hatched.Name);
                        await shinyAlertService.NotifyTargetFoundAsync(persistPokemon, "hatched");
                        if (await SaveShinyAsync(gameState) is not null)
                        {
                            return null;
                        }
                        state = EggHuntState.Complete;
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
        internal static async Task EnsureStartPositionAsync(IBot bot, HgssPointerService a, StaticLocation location, Func<Task<string>> walk,
            ILogger logger, CancellationToken cancellationToken)
        {
            await Overworld.WaitForReadyAsync(bot.State, logger, cancellationToken);

            Anchor start = location.Anchor;
            ushort mapId = await bot.Overworld.GetMapIdAsync(cancellationToken);
            (short x, short y) = await bot.Overworld.GetPositionAsync(cancellationToken);
            Direction facing = await bot.Overworld.GetFacingAsync(cancellationToken);

            if (mapId == start.Map && x == start.X && y == start.Y && facing == location.Facing)
            {
                logger.LogInformation("[TogepiEgg] Already at the start position (map={Map} ({X},{Y}) facing={Facing}).", mapId, x, y, location.Facing);
                return;
            }

            // No cross-map routing: the save is meant to be in this area, so another map is not fixed by walking.
            if (mapId != start.Map)
            {
                throw new InvalidOperationException(
                    $"Bot is on map {mapId} but the hunt starts on map {start.Map}. Load a save in the right area before starting this hunt.");
            }

            logger.LogInformation("[TogepiEgg] At map={Map} ({X},{Y}) facing={Facing}; going to the start tile ({StartX},{StartY}) and saving so soft resets return here.",
                mapId, x, y, facing, start.X, start.Y);
            if (await HgssStaticStart.RunAsync(bot, a, location, walk, logger, cancellationToken) is { } stop)
            {
                throw new InvalidOperationException(stop);
            }
        }

        // Returns the egg's PID, which the hatched pokemon keeps and is identified by later.
        internal static async Task<uint> ReceiveEggAsync(IBot bot, PokemonStateReader reader, EggHuntConfig config, ILogger logger, CancellationToken cancellationToken)
        {
            await Overworld.WaitForReadyAsync(bot.State, logger, cancellationToken);
            // A failed trace also ends on a free field, so only an egg past the count before the macro passes (R1).
            int before = (await reader.GetPartyState(bot)).PartySize;

            var (received, last) = await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.ReceiveEggMacro),
                () => GameStateWait.TryUntilAsync(
                    async () => (Game: await bot.State.ReadAsync(cancellationToken), Party: await TryReadPartyAsync(bot, reader, logger)),
                    v => v.Game.Screen == GameScreen.FieldFree && NewEggSlot(v.Party, before, config.EggSpecies) is not null,
                    null, null, cancellationToken, TimeSpan.FromMilliseconds(config.EggWaitTimeoutMs)), cancellationToken);
            if (!received)
            {
                string party = last.Party is null ? "did not read" : $"holds species {string.Join(", ", last.Party.Select(m => m!.Species))}";
                throw new InvalidOperationException(
                    $"No new species {config.EggSpecies} egg with a free field {config.EggWaitTimeoutMs}ms after the '{config.ReceiveEggMacro}' macro ended: " +
                    $"the screen stayed {last.Game}, and the party held {before} before the macro and {party} after it. " +
                    "The macro is most likely out of step with the save file.");
            }

            int slot = NewEggSlot(last.Party, before, config.EggSpecies)!.Value;
            PokemonData egg = last.Party![slot]!;
            logger.LogInformation("[TogepiEgg] Egg in party slot {Slot}, pid={Pid:X8}, ivs=0x{Ivs:X8}.", slot + 1, egg.PID, egg.IVs);
            return egg.PID;
        }

        private static int? NewEggSlot(PokemonData?[]? party, int before, int species)
        {
            if (party is null)
            {
                return null;
            }
            for (int i = before; i < party.Length; i++)
            {
                if (party[i]!.IsEgg && party[i]!.Species == species)
                {
                    return i;
                }
            }
            return null;
        }

        private async Task SoftResetAsync(CancellationToken cancellationToken)
        {
            SetState(EggHuntState.SoftResetting);
            if (await session.SoftResetAsync(config.SoftResetMacro, null, cancellationToken) is { } introStop)
            {
                throw new InvalidOperationException(introStop);
            }
            await session.ContinueAsync(config.ContinueMacro, logger, cancellationToken);

            string? where = await HgssPrimoEggEvent.WrongPlaceAsync(bot.Overworld, location, cancellationToken);
            if (where is not null)
            {
                throw new InvalidOperationException(
                    $"After the soft reset the player is on {where}, not on the Togepi egg's start, map {location.Anchor.Map}, tile ({location.Anchor.X}, {location.Anchor.Y}), " +
                    $"facing {location.Facing.ToString().ToLowerInvariant()}.");
            }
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

        private Task<string?> SaveShinyAsync(GameState gameState)
            => HgssPrimoEggEvent.SaveShinyAsync(gameState, bot, addresses, persistenceService.AddCaughtPokemonAsync, shinyAlertService.NotifyStopAsync,
                HgssStaticStart.Stale, HgssStaticStart.WriteStale, logger);

        // Not the bytes read here: the emulator re-reads every slot once per frame until the party validates, while
        // an HTTP retry gives up in the overworld reload after the hatch, when the party is unreadable for many frames.
        private static async Task<PokemonData?[]?> TryReadPartyAsync(IBot bot, PokemonStateReader reader, ILogger logger)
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

        private async Task RefreshDashboardAsync()
        {
            await refreshDashboard();
        }
    }
}
