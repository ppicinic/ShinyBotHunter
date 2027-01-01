using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using System.Threading.Channels;

namespace ShinyBotHunter.BotEvents.WildEncounter
{
    public class OrchestratorEvent : AbstractBotEvent<EventState>
    {
        private static readonly TimeSpan CatchReadStale = TimeSpan.FromSeconds(12);

        // As Overworld.WaitForReadyAsync: the snapshot may stay unchanged this long before Resume parks again.
        private static readonly TimeSpan TrainerResumeStale = TimeSpan.FromSeconds(10);

        internal const string SlowTransitionLine = "A first Pokémon at or below the wild level gets the long battle transition.";

        private EncounterParams encounterParams;
        private IServiceProvider provider;
        // Made at the first BattleStart from the bot profile; one orchestrator runs one bot loop in sequence, no lock.
        private IBotEvent<GameState>? battleEvent;
        // Made at the first navigation state from the profile; one orchestrator runs one bot loop in sequence, no lock.
        private IBotEvent<GameState>? navigatorEvent;
        private PokemonStateReader reader;
        private PokemonMetadataService metadataService;
        private PokemonPersistenceService persistenceService;
        private PhaseInfoService phaseInfoService;
        private readonly LiveRates liveRates;
        private readonly ILogger<OrchestratorEvent> logger;
        private readonly MilestoneAnchor? anchor;
        // True from the Init that walks to the anchor until that walk ends; one bot loop in sequence, no lock.
        private bool walkingToAnchor;
        private readonly Func<GameState, bool>? endsHere;
        // Null until Init's read, true once the milestone was complete at Start or has been told; written and read
        // only by the orchestrator's one loop, no lock.
        private bool? milestoneTold;

        public OrchestratorEvent(IServiceProvider provider, EncounterParams encounterParams, MilestoneAnchor? anchor = null, Func<GameState, bool>? endsHere = null)
        {
            this.encounterParams = encounterParams;
            this.anchor = anchor;
            this.endsHere = endsHere;
            this.provider = provider;
            this.reader = provider.GetRequiredService<PokemonStateReader>();
            this.metadataService = provider.GetRequiredService<PokemonMetadataService>();
            this.persistenceService = provider.GetRequiredService<PokemonPersistenceService>();
            this.phaseInfoService = provider.GetRequiredService<PhaseInfoService>();
            this.liveRates = provider.GetRequiredService<LiveRates>();
            this.logger = provider.GetRequiredService<ILogger<OrchestratorEvent>>();
        }

        public override async Task<EventState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            // Resume can sit on an unfinished state: an encounter during a heal trip or the walk home leaves the
            // navigation state underneath, and popping back to it lets that leg carry on.
            if(state.State.Count > 0 && state.State.Peek() == EventState.Resume)
            {
                await ResumeAsync(state, () => CheckForCatchAndEndWaitAsync(state, NotifyStopAsync, caughtByBot: false, cancellationToken),
                    TrainerResumeStale, logger, cancellationToken);
            }
            if(state.State.Count > 0 && state.State.Peek() == EventState.Init)
            {
                if(state.StartX == -1 && state.StartY == -1 && state.StartMapId == -1)
                {
                    await CaptureStartAsync(state, state.Bot.Overworld, logger, cancellationToken);
                    walkingToAnchor = UseAnchor(state, anchor);
                }
                // Every Init: a chained leg re-enters with the start tile set and needs its milestone state read fresh.
                await UpdateMilestoneState(state);
                state.SwapState(walkingToAnchor ? EventState.ReturnToStart : EventState.DecideOverworldAction);
            }
            try
            {
                while(state.State.Count != 0 && state.State.Peek() != EventState.Complete && state.State.Peek() != EventState.Waiting && !cancellationToken.IsCancellationRequested)
                {
                    EventState topState = state.State.Peek();
                    logger.LogInformation("[Orchestrator] State: {TopState}", topState);
                    if(topState == EventState.DecideOverworldAction)
                    {
                        await DecideOverworldAction(state, reader, metadataService.GetPokemonMoveMetadata, provider, logger, cancellationToken, endsHere);
                        if (state.RatesSeen is { } seen)
                        {
                            liveRates.RecordLive(state.Bot.GameFileName, seen with { TreeKind = encounterParams.TreeKind, TreeLocation = encounterParams.TreeLocation });
                        }
                    }
                    else if(topState == EventState.Encountering)
                    {
                        await BuildEncounter(state.Bot, encounterParams, provider.GetRequiredService<ILoggerFactory>(),
                            s => TellAsync(provider.GetRequiredService<ShinyAlertService>().NotifyStopAsync, s, logger)).ExecuteAsync(state, cancellationToken);
                    }
                    else if(topState == EventState.BattleStart)
                    {
                        await (battleEvent ??= state.Bot.Profile.CreateBattleEvent!(provider)).ExecuteWithResultAsync(state, cancellationToken);
                    }
                    else if(topState == EventState.Resume)
                    {
                        await ResumeAfterBotCatchAsync(state, tell => CheckForCatchAndEndWaitAsync(state, tell, caughtByBot: true, cancellationToken),
                            NotifyStopAsync, TrainerResumeStale, logger, cancellationToken);
                    }
                    else if(topState == EventState.BattleComplete)
                    {
                        state.State.Pop();
                        if (state.State.Count == 0)
                        {
                            state.State.Push(EventState.DecideOverworldAction);
                        }
                    }
                    else if(topState == EventState.GoToPokemonCenter
                         || topState == EventState.HealAtPokemonCenter
                         || topState == EventState.ReturnToStart)
                    {
                        await (navigatorEvent ??= state.Bot.Profile.CreateNavigatorEvent!(provider)).ExecuteWithResultAsync(state, cancellationToken);
                        if (walkingToAnchor)
                        {
                            walkingToAnchor = AnchorWalkGoesOn(state, anchor!.Anchor, state.Milestone, logger);
                        }
                    }
                }
            }
            finally
            {
                liveRates.EndLive(state.Bot.GameFileName);
            }
            return state.State.Count == 0 ? EventState.NotStarted : state.State.Peek();
        }

        private Task NotifyStopAsync(string sentence) => provider.GetRequiredService<ShinyAlertService>().NotifyStopAsync(sentence);

        private async Task<bool> CheckForCatchAndEndWaitAsync(GameState state, Func<string, Task> notifyStop, bool caughtByBot, CancellationToken ct)
        {
            if (!await CheckForCatchAsync(state, reader, provider, persistenceService.AddCaughtPokemonAsync, UpdateMilestoneState, notifyStop, logger, ct, caughtByBot))
            {
                return false;
            }
            // Queued after the check, so it runs behind any catch the check queued.
            await persistenceService.EndWaitAsync(state.Profile.Flavor, state.Bot.GameFileName, state.Milestone);
            return true;
        }

        internal static async Task ResumeAfterBotCatchAsync(GameState state, Func<Func<string, Task>, Task<bool>> checkForCatch, Func<string, Task> notifyStop,
            TimeSpan fieldFreeStale, ILogger logger, CancellationToken ct)
        {
            bool told = false;
            await ResumeAsync(state, () => checkForCatch(sentence =>
            {
                told = true;
                return notifyStop(sentence);
            }), fieldFreeStale, logger, ct);
            if (state.State.Peek() == EventState.Waiting && !told)
            {
                await TellAsync(notifyStop, $"{state.Bot.GameFileName}: auto-catch caught the shiny {state.TargetPokemon!.PokemonData.Name}, but it was not found in the party or the boxes, or they could not be read. It is not saved and not recorded. The hunt is waiting: look for it in the game, then press Resume to check once more. If it is still not found then, the hunt goes on without recording it.", logger);
            }
        }

        internal static async Task ResumeAsync(GameState state, Func<Task<bool>> checkForCatch, TimeSpan fieldFreeStale, ILogger logger, CancellationToken ct)
        {
            if (state.StoppedForTrainer)
            {
                // The speech or the battle may still be on: nothing is pressed or started until the field is free.
                try
                {
                    await GameStateWait.UntilAsync(state.Bot.State, "the free field after the trainer stop",
                        s => s.Screen == GameScreen.FieldFree, fieldFreeStale, logger, ct);
                }
                catch (Exception ex) when (ex is GameStateTimeoutException or HttpRequestException or IOException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
                {
                    logger.LogWarning(ex, "[Orchestrator] Resume: ");
                    state.SwapState(EventState.Waiting);
                    return;
                }
                state.StoppedForTrainer = false;
            }
            if (state.TargetPokemon is not null)
            {
                try
                {
                    await GameStateWait.UntilAsync(state.Bot.State, "the field before the catch check (the catch is not in the party or a box until the battle and its screens end)",
                        s => s.Screen is GameScreen.FieldFree or GameScreen.FieldTask, fieldFreeStale, logger, ct);
                }
                catch (Exception ex) when (ex is GameStateTimeoutException or HttpRequestException or IOException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
                {
                    logger.LogWarning(ex, "[Orchestrator] Resume: ");
                    state.SwapState(EventState.Waiting);
                    return;
                }
            }
            if (await checkForCatch())
            {
                state.State.Pop();
                if (state.State.Count == 0)
                {
                    state.State.Push(EventState.DecideOverworldAction);
                }
            }
            else
            {
                // Back to Waiting, not onwards: the event stays alive and another Resume can record the catch.
                state.SwapState(EventState.Waiting);
            }
        }

        internal static IBotEvent BuildEncounter(IBot bot, EncounterParams encounterParams, ILoggerFactory loggers, Func<string, Task> notifyStop)
        {
            Func<string, Task> tell = bot.Profile.TellsSeekStops
                ? seen => notifyStop($"{bot.GameFileName}: the hunt stopped. {seen}")
                : _ => Task.CompletedTask;
            return encounterParams.type switch
            {
                EncounterType.Spin => new SpinEncounterEvent(bot, loggers.CreateLogger<SpinEncounterEvent>()) { LockedHandOff = bot.Profile.SeekLockHandOff, Tell = tell },
                EncounterType.Headbutt => bot.Profile.CreateHeadbuttEncounter!(bot, loggers),
                _ when EncounterParams.RodOf(encounterParams.type) is { } rod => bot.Profile.CreateFishingEncounter!(bot, rod, loggers),
                _ => new RunEncounterEvent(bot, encounterParams, loggers.CreateLogger<RunEncounterEvent>()) { LockedHandOff = bot.Profile.SeekLockHandOff, Tell = tell },
            };
        }

        // The walk flees, as a heal trip does; DecideOverworldAction restores the battle mode.
        internal static bool UseAnchor(GameState state, MilestoneAnchor? anchor)
        {
            if (anchor is null)
            {
                return false;
            }
            state.StartMapId = anchor.Anchor.Map;
            state.StartX = anchor.Anchor.X;
            state.StartY = anchor.Anchor.Y;
            if (anchor.Facing != Direction.None)
            {
                state.StartFacing = anchor.Facing;
            }
            state.BattleMode = BattleMode.Flee;
            return true;
        }

        // HGSS's navigator completes in place when it finds no path, but a hunt that never reached its anchor is not
        // complete, so that walk parks.
        internal static bool AnchorWalkGoesOn(GameState state, Anchor anchor, string milestone, ILogger logger)
        {
            EventState top = state.State.Peek();
            if (top is EventState.ReturnToStart or EventState.BattleStart || (top == EventState.Waiting && state.StoppedForTrainer))
            {
                return true;
            }
            if (top == EventState.Complete)
            {
                logger.LogWarning("[Orchestrator] {Milestone}: no path to the anchor ({X}, {Y}).", milestone, anchor.X, anchor.Y);
                state.SwapState(EventState.Waiting);
            }
            return false;
        }

        internal static async Task CaptureStartAsync(GameState state, IOverworldReader overworld, ILogger logger, CancellationToken cancellationToken)
        {
            state.StartMapId = await overworld.GetMapIdAsync(cancellationToken);
            (state.StartX, state.StartY) = await overworld.GetPositionAsync(cancellationToken);
            state.StartFacing = await overworld.GetFacingAsync(cancellationToken);
            logger.LogInformation("[Orchestrator] Start tile captured: map={MapId} ({X},{Y}) facing={Facing}", state.StartMapId, state.StartX, state.StartY, state.StartFacing);
        }

        // The refresh is absent when the Test harness, not the dashboard, drives the orchestrator.
        private static async Task RefreshDashboardAsync(GameState state)
        {
            if (state.RefreshDashboard is not null)
            {
                await state.RefreshDashboard();
            }
        }

        // False when the check could not be carried out or the save after a catch stopped, so the caller leaves the run
        // parked rather than moving on and losing the catch.
        internal static async Task<bool> CheckForCatchAsync(GameState state, PokemonStateReader reader, IServiceProvider provider,
            Func<PersistPokemonData, Task> addCaughtPokemon, Func<GameState, Task> updateMilestoneState, Func<string, Task> notifyStop,
            ILogger logger, CancellationToken ct, bool caughtByBot = false)
        {
            if (state.TargetPokemon is null)
            {
                // Waiting wasn't a target sighting: a wipe parks here too, with nothing to look for in the party.
                await updateMilestoneState(state);
                return true;
            }
            // The boxes are read too: a caught pokemon may have gone straight to the PC.
            PokemonState? pokemonState = await ReadStateForCatchCheckAsync(state, reader, logger, ct);
            if (pokemonState is null)
            {
                // TargetPokemon is deliberately left set so a later resume can still record it.
                return false;
            }
            bool found = pokemonState.Search(state.TargetPokemon!.PokemonData);

            logger.LogInformation("Found pokemon: {Found}", found);
            if (found)
            {
                string? stop;
                Exception? transport = null;
                try
                {
                    stop = await state.Bot.Profile.SaveGame!(provider, state.Bot);
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
                {
                    transport = ex;
                    stop = $"The emulator did not answer during the save ({ex.GetType().Name}: {ex.Message}).";
                }
                if (stop is not null)
                {
                    string sentence = $"{state.Bot.GameFileName}: the save after the catch stopped. {stop} The Pokémon is caught and still on the emulator; the catch is not recorded yet. The hunt is waiting: press Resume again once the game stands in the field, or save by hand and then press Resume.";
                    logger.LogWarning(transport, "{Sentence}", sentence);
                    await TellAsync(notifyStop, sentence, logger);
                    return false;
                }
                await addCaughtPokemon(state.TargetPokemon!);
                state.TargetPokemon = null;
                await state.Bot.FlushSave();
            }
            else if (caughtByBot)
            {
                return false;
            }
            state.TargetPokemon = null;
            await updateMilestoneState(state);
            return true;
        }

        // Must never fault the event: the pokemon is already caught in game, so a dropped run never records it and the
        // milestone never completes. Null parks the run so the check can be retried.
        private static async Task<PokemonState?> ReadStateForCatchCheckAsync(GameState state, PokemonStateReader reader, ILogger logger, CancellationToken ct)
        {
            Exception? failed = null;
            var (matched, pokemonState) = await GameStateWait.TryUntilAsync<PokemonState?>(async () =>
            {
                try
                {
                    return await reader.GetPokemonState(state.Bot, ct);
                }
                catch (Exception ex) when (ex is PartyReadUnavailableException or HttpRequestException or IOException or TaskCanceledException)
                {
                    failed = ex;
                    return null;
                }
            }, s => s is not null, CatchReadStale, null, ct);
            if (matched) return pokemonState;
            logger.LogWarning(failed, "[Orchestrator] Could not read party and boxes to confirm the catch. The pokemon is caught in game but not yet recorded -- staying in Waiting so Resume can try again.");
            return null;
        }

        private async Task UpdateMilestoneState(GameState state)
        {
            if (!state.Target.UsesMilestone)
            {
                return;
            }
            bool milestoneComplete = await IsCompleteAsync(state, state.Milestone);
            milestoneTold = await TellIfCompleteAsync(milestoneTold, milestoneComplete,
                () => $"{state.Milestone} is complete on {state.Bot.GameFileName}.",
                s => TellAsync(provider.GetRequiredService<ShinyAlertService>().NotifyStopAsync, s, logger));
            state.MilestoneComplete = milestoneComplete;
        }

        private async Task<bool> IsCompleteAsync(GameState state, string milestone)
        {
            var phaseInfo = phaseInfoService.GetPhaseInfo(state.Profile.Flavor, milestone);
            if (phaseInfo is null)
            {
                return true;
            }
            var caughtPokemon = (await persistenceService.GetCaughtPokemonAsync(state.Profile.Flavor)).Where(x => x.GameFileName == state.Bot.GameFileName).ToList();
            return MilestoneRows.IsPhaseComplete(phaseInfo, MilestoneRows.Counted(phaseInfo, state.Bot.Profile.Milestones,
                provider.GetRequiredService<RomInfoService>().GetByHandle(state.Bot.GameFileName)?.Version), caughtPokemon, metadataService);
        }

        internal static async Task<bool> TellIfCompleteAsync(bool? told, bool complete, Func<string> sentence, Func<string, Task> tell)
        {
            if (told == false && complete)
            {
                await tell(sentence());
            }
            return told == true || complete;
        }

        // SendMessageAsync throws ChannelClosedException once StopAsync has completed the queue.
        internal static async Task TellAsync(Func<string, Task> send, string sentence, ILogger logger)
        {
            try
            {
                await send(sentence);
            }
            catch (ChannelClosedException ex)
            {
                logger.LogWarning(ex, "[Orchestrator] The milestone message was not sent: {Sentence}", sentence);
            }
        }

        internal static async Task FinishAsync(GameState state)
        {
            if (state.Bot.Profile.Capabilities.HasOverworldNavigation)
            {
                // Walk home first, so whatever runs next starts from a known tile.
                state.CompleteAfterReturn = true;
                state.BattleMode = BattleMode.Flee;
                state.SwapState(EventState.ReturnToStart);
                await RefreshDashboardAsync(state);
                return;
            }
            state.BattleMode = BattleMode.Flee;
            state.SwapState(EventState.Complete);
            await RefreshDashboardAsync(state);
        }

        // A run whose end condition is met finishes here, not where noticed, so the next event starts on the same tile.
        internal static void FinishReturn(GameState state, string reason, ILogger logger)
        {
            ClearNavigation(state, reason, logger);
            if (state.CompleteAfterReturn)
            {
                state.CompleteAfterReturn = false;
                state.SwapState(EventState.Complete);
            }
            else
            {
                state.SwapState(EventState.DecideOverworldAction);
            }
        }

        internal static void ClearNavigation(GameState state, string reason, ILogger logger)
        {
            int segments = state.NavigationPath is null ? 0 : state.NavigationPath.Count - 1;
            logger.LogInformation("[Navigator] Clearing navigation path ({Reason}) at segment {Index}/{Segments}", reason, state.NavigationPathIndex, segments);
            state.NavigationPath = null;
            state.NavigationPathIndex = 0;
        }

        internal static async Task<bool> LogEncounterAndAskTargetAsync(GameState state, PokemonData pokemon,
            Func<PersistPokemonData, Task> addEncounter, Func<PersistPokemonData, Task> notifyTargetFound, ILogger logger, bool legal = true)
        {
            var persistPokemon = new PersistPokemonData()
            {
                Game = state.Profile.Flavor,
                Phase = state.Milestone,
                PokemonData = pokemon,
                DateTime = DateTime.UtcNow,
                GameFileName = state.Bot.GameFileName,
                LegalityFailed = !legal,
            };
            await addEncounter(persistPokemon);
            if (state.SpeedLines is { } lines && pokemon.Level >= state.LeadLevel && !lines.Contains(SlowTransitionLine))
            {
                state.SpeedLines = [.. lines, SlowTransitionLine];
                logger.LogInformation("[Orchestrator] {SlowTransitionLine}", SlowTransitionLine);
                await RefreshDashboardAsync(state);
            }
            if (legal && await state.Target.IsTargetAsync(pokemon))
            {
                state.TargetPokemon = persistPokemon;
                await notifyTargetFound(persistPokemon);
                state.State.Pop();
                state.State.Push(EventState.Waiting);
                return true;
            }
            return false;
        }

        internal static async Task DecideOverworldAction(GameState state, PokemonStateReader reader, Func<int, PokemonMoveMetadata> moveMetadata,
            IServiceProvider provider, ILogger logger, CancellationToken cancellationToken, Func<GameState, bool>? endsHere = null)
        {
            // Party only: this runs before every encounter and reads only the lead and the battler, so the box dump
            // GetPokemonState performs (72KB, ~540 decrypts) would be thrown away every time.
            var pokeState = await reader.GetPartyState(state.Bot);
            var lead = pokeState.PartyPokemon[0]!;
            var (weekday, hour, repelSteps) = await state.Bot.Profile.RateInputs!(state.Bot, cancellationToken);
            state.RatesSeen = RateInputs.Of(weekday, hour, repelSteps, pokeState);
            bool training = state.TrainType != TrainType.None;

            // No battle is in flight here, so a switch that aborted mid-encounter can't leak into the next one.
            state.SwitchPerformed = false;

            if (training && !state.TrainingComplete)
            {
                // The trainee always leads, in both standard and switch training.
                if (lead.Level >= state.TargetLevel!.Value)
                {
                    state.TrainingComplete = true;
                    state.OriginalBattleMode = BattleMode.Flee;
                }
            }

            // NoTarget has no milestone, so training alone ends the event; BotService rejects it without training.
            bool milestoneSatisfied = !state.Target.UsesMilestone || state.MilestoneComplete;
            if (milestoneSatisfied && (!training || state.TrainingComplete))
            {
                await FinishAsync(state);
                return;
            }
            // A plan ends this step's hunt here, before a heal trip or a Pickup visit: nothing is in flight at the
            // decision, and nothing is pressed or walked, since the next step walks to its own anchor.
            if (endsHere is not null && endsHere(state))
            {
                state.SwapState(EventState.Complete);
                return;
            }
            if (state.OriginalBattleMode == BattleMode.Flee || CanFightNextEncounter(state, pokeState, lead, moveMetadata))
            {
                if (state.Pickup)
                {
                    // The visit is awaited inline; a stop has already parked the stack in Waiting.
                    if (!await state.Bot.Profile.CreatePickupVisit!(provider, state.Bot).ExecuteWithResultAsync(state, cancellationToken))
                    {
                        return;
                    }
                }
                state.BattleMode = state.OriginalBattleMode;
                state.SwapState(EventState.Encountering);
            }
            else
            {
                logger.LogInformation("[Orchestrator] {HealTripLine}", HealTripLine(state, pokeState, lead, moveMetadata));
                state.BattleMode = BattleMode.Flee;
                state.SwapState(EventState.GoToPokemonCenter);
            }
        }

        // In switch training the battler needs HP and PP, the lead only to be sent out; a fainted lead is fatal,
        // since the game would send out someone else and the trainee would bank no EXP.
        internal static bool CanFightNextEncounter(GameState state, PokemonState pokeState, PokemonData lead, Func<int, PokemonMoveMetadata> moveMetadata)
        {
            if (state.TrainType != TrainType.Switch)
            {
                return CanBattle(lead, moveMetadata);
            }
            var battler = Battler(state, pokeState);
            if (battler is null)
            {
                return false;
            }
            return lead.HP > 0 && CanBattle(battler, moveMetadata);
        }

        internal static string HealTripLine(GameState state, PokemonState pokeState, PokemonData lead, Func<int, PokemonMoveMetadata> moveMetadata)
        {
            PokemonData? member = state.TrainType == TrainType.Switch && lead.HP > 0 ? Battler(state, pokeState) : lead;
            return member is null
                ? $"heal trip: switch slot {state.SwitchSlot} is empty"
                : $"heal trip: {member.Name} HP {member.HP}/{member.MaxHP}, damaging PP {DamagingPp(member, moveMetadata)}";
        }

        private static PokemonData? Battler(GameState state, PokemonState pokeState)
        {
            int battlerIndex = state.SwitchSlot!.Value - 1;
            return battlerIndex < pokeState.PartySize ? pokeState.PartyPokemon[battlerIndex] : null;
        }

        private static bool CanBattle(PokemonData pokemon, Func<int, PokemonMoveMetadata> moveMetadata)
        {
            if(BattleReadiness.IsTooHurtToFight(pokemon.HP, pokemon.MaxHP))
            {
                return false;
            }
            return DamagingPp(pokemon, moveMetadata) >= 3;
        }

        private static int DamagingPp(PokemonData pokemon, Func<int, PokemonMoveMetadata> moveMetadata)
        {
            int moveCount = 0;
            foreach(var move in pokemon.Moves)
            {
                if(move.Id > 0 && moveMetadata(move.Id).IsDamageMove)
                {
                    moveCount += move.PP;
                }
            }
            return moveCount;
        }
    }
}
