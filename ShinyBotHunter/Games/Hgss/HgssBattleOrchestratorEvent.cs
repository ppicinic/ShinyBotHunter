using Microsoft.Extensions.Options;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;
using System.Threading.Channels;

namespace ShinyBotHunter.Games.Hgss
{
    public class HgssBattleOrchestratorEvent : AbstractBotEvent<GameState>
    {
        private static readonly Dictionary<int, string> SwitchSlotMacros = new Dictionary<int, string>()
        {
            { 1, "SwitchToPartySlotOne" },
            { 2, "SwitchToPartySlotTwo" },
            { 3, "SwitchToPartySlotThree" },
            { 4, "SwitchToPartySlotFour" },
            { 5, "SwitchToPartySlotFive" },
            { 6, "SwitchToPartySlotSix" },
        };

        private PokemonPersistenceService persistenceService;
        private PokemonMetadataService metadataService;
        private ApplicationSettings appSettings;
        private SmogonDamageService damageService;
        private ShinyAlertService shinyAlertService;
        private readonly LevelUpFlow levelUpFlow;
        private readonly HgssAutoCatch autoCatch;
        private readonly ILogger<HgssBattleOrchestratorEvent> logger;

        // Must outlast the switch animation plus the opponent's reply.
        private const int SwitchConfirmTimeoutMs = 4000;

        private const int MaxSwitchAttempts = 3;

        // "What will X do?" clears before ctx.sel turns 1, 0.9 s before the first menu snapshot (hgss-state-reader.md,
        // "Stale-timeouts"), so the window is zero: only a printer still up is waited out. Stale 15 s, as prompt waits.
        private static readonly TimeSpan MenuMessageSeenWithin = TimeSpan.Zero;
        private static readonly TimeSpan MenuMessageStale = TimeSpan.FromSeconds(15);

        private static readonly TimeSpan FoeWindow = TimeSpan.FromSeconds(2);

        // One instance serves one bot's battles in sequence, so a plain field is enough; reset per battle.
        private int switchAttempts = 0;

        // When this turn's battle menu was first seen. One instance serves one bot's battles in sequence, so a plain
        // field is enough.
        private Stopwatch? menuSince;
        public HgssBattleOrchestratorEvent(PokemonPersistenceService persistenceService, IOptions<ApplicationSettings> appSettings, DiscordBotService discordBotService, PokemonStateReader reader,
                                        PokemonMetadataService metadataService, SmogonDamageService damageService, ShinyAlertService shinyAlertService, ILogger<LevelUpFlow> levelUpLogger,
                                        ILogger<HgssBattleOrchestratorEvent> logger)
        {
            this.persistenceService = persistenceService;
            this.appSettings = appSettings.Value;
            this.metadataService = metadataService;
            this.damageService = damageService;
            this.shinyAlertService = shinyAlertService;
            this.logger = logger;
            levelUpFlow = new LevelUpFlow(reader, metadataService, discordBotService, levelUpLogger);
            autoCatch = new HgssAutoCatch(damageService, logger);
        }

        public override async Task<GameState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            HgssSession session = new(state.Bot);
            while (state.State.Peek() is not (EventState.BattleComplete or EventState.Waiting or EventState.Resume) && !cancellationToken.IsCancellationRequested)
            {
                try
                {
                    EventState topState = state.State.Peek();
                    if (topState == EventState.BattleStart)
                    {
                        if (await StopForTrainerAsync(state, session, shinyAlertService.NotifyStopAsync, logger, cancellationToken))
                        {
                            continue;
                        }
                        state.State.Pop();
                        state.State.Push(EventState.PokemonDataPending);
                    }
                    else if (topState == EventState.PokemonDataPending)
                    {
                        await PokemonDataPending(state, session, cancellationToken);
                    }
                    else if (topState == EventState.DecideAction)
                    {
                        DecideAction(state);
                    }
                    else if (topState == EventState.Fight)
                    {
                        await SelectMove(state, cancellationToken);
                    }
                    else if (topState == EventState.SwitchPokemon)
                    {
                        await SwitchPokemon(state, session, cancellationToken);
                    }
                    else if (topState == EventState.WaitForMovesEnd)
                    {
                        await WaitForMoveEnd(state, session, cancellationToken);
                    }
                    else if (topState == EventState.OurPokemonFainted || topState == EventState.BothPokemonFainted)
                    {
                        state.State.Pop();
                        state.State.Push(EventState.Waiting);
                    }
                    else if (topState == EventState.EnemyFainted)
                    {
                        await levelUpFlow.WaitForLevelUpOrField(state, cancellationToken);
                    }
                    else if (topState == EventState.LevelUp)
                    {
                        await levelUpFlow.ProcessLevelUp(state, session, cancellationToken);
                    }
                    else if (topState == EventState.EvolutionInit)
                    {
                        await levelUpFlow.EvolutionInit(state, cancellationToken);
                    }
                    else if(topState == EventState.Flee)
                    {
                        await Flee(state, cancellationToken);
                    }
                }
                catch (GameStateTimeoutException ex)
                {
                    // A stale-timeout parks the bot for the operator rather than crashing the event.
                    logger.LogWarning(ex, "[Battle] ");
                    state.SwapState(EventState.Waiting);
                }
            }
            state.BattleState = null;
            return state;
        }

        internal static async Task<bool> StopForTrainerAsync(GameState state, HgssSession session, Func<string, Task> notifyStop, ILogger logger, CancellationToken ct)
        {
            GameSnapshot seen = await state.Bot.State.ReadAsync(ct);
            if (!HgssFieldScript.IsTrainerChallenge(seen, session.Addresses))
            {
                return false;
            }
            int mapId = await state.Bot.Overworld.GetMapIdAsync(ct);
            string sentence = $"A trainer battle started on {state.Bot.Profile.Maps!.GetMapLookup(mapId).InternalName}.";
            logger.LogWarning("[Battle] stopped: {Sentence} {Seen}", sentence, seen);
            state.SwapState(EventState.Waiting);
            state.StoppedForTrainer = true;
            try
            {
                await notifyStop(sentence);
            }
            catch (ChannelClosedException ex)
            {
                logger.LogWarning(ex, "[Battle] The trainer stop's message was not sent: {Sentence}", sentence);
            }
            return true;
        }

        private async Task Flee(GameState state, CancellationToken ct)
        {
            Stopwatch timer = Stopwatch.StartNew();
            await GameStateWait.WaitForPrinterSeenThenClearedAsync(state.Bot.State, "the battle menu", s => s.Screen == GameScreen.BattleMenu,
                MenuMessageSeenWithin, MenuMessageStale, logger, ct, menuSince);
            menuSince = null;
            long waitMs = timer.ElapsedMilliseconds;
            timer.Restart();
            // The menu takes input 10 frames to about 1 s after its first snapshot and nothing readable says when (one
            // press at W.10 was lost two times in three), so Run repeats every 13 frames; harmless on later screens.
            GameSnapshot left = await GameStateWait.RepeatUntilAsync(state.Bot, $"{GameStateWait.BattleMenuWait}S.Run.3",
                () => GameStateWait.UntilAsync(state.Bot.State, "the Run presses to leave the battle menu",
                    s => s.Screen != GameScreen.BattleMenu, MenuMessageStale, logger, ct));
            logger.LogInformation("[Battle] Run left the menu: {WaitMs} ms before the first press, {LeaveMs} ms to leave: {Left}", waitMs, timer.ElapsedMilliseconds, left);
            state.SwapState(EventState.WaitForMovesEnd);
        }

        private async Task WaitForMoveEnd(GameState state, HgssSession session, CancellationToken ct)
        {
            // BattleOver is not awaited: the app going is the end, and the teardown passes through BattleStarting.
            GameSnapshot end = await GameStateWait.UntilAsync(state.Bot.State, "the turn to end",
                s => s.Screen is GameScreen.BattleMenu or GameScreen.BattleExpPrompt or GameScreen.BattleMoveLearnPrompt
                    or GameScreen.FieldFree or GameScreen.FieldTask || s is { Screen: GameScreen.BattleScript, Script: 6 },
                TimeSpan.FromSeconds(20), logger, ct);
            if (end.Screen is GameScreen.FieldFree or GameScreen.FieldTask)
            {
                state.SwapState(EventState.BattleComplete);
                return;
            }

            if (end.Screen == GameScreen.BattleMenu)
            {
                menuSince = Stopwatch.StartNew();
            }
            var battleState = await session.GetPokemonBattleState(logger, ct: ct);
            if (end.Screen == GameScreen.BattleMenu)
            {
                if (battleState is null)
                {
                    logger.LogInformation("[Battle] Battle state unreadable at the menu; fleeing.");
                    state.SwapState(EventState.Flee);
                    return;
                }
                state.BattleState = battleState;
                state.SwapState(EventState.DecideAction);
                return;
            }

            // Script 6 or a prompt: a combatant fainted. Not stored, so GetLevelUp compares with the pre-level state.
            if (battleState is { ActivePokemon.HP: 0, EnemyPokemon.HP: 0 })
                state.SwapState(EventState.BothPokemonFainted);
            else if (battleState is { ActivePokemon.HP: 0 })
                state.SwapState(EventState.OurPokemonFainted);
            else
                state.SwapState(EventState.EnemyFainted);
        }

        private void DecideAction(GameState state)
        {
            var lambda = (GameState s) =>
            {
                if(s.BattleMode == BattleMode.Flee)
                {
                    return EventState.Flee;
                }
                // In switch training slot 1 is the trainee and never fights, so the battler must be standing.
                int checkSlot = s.TrainType == TrainType.Switch ? s.SwitchSlot!.Value - 1 : 0;
                if (checkSlot >= state.BattleState!.PartyPokemon.Count() || state.BattleState.PartyPokemon[checkSlot].HP == 0)
                {
                    return EventState.Flee;
                }
                else if (s.TrainType == TrainType.Switch && !s.SwitchPerformed)
                {
                    return EventState.SwitchPokemon;
                }
                else if(BattleReadiness.IsTooHurtToFight(state.BattleState.ActivePokemon.HP, state.BattleState.ActivePokemon.MaxHP) || TotalDamagePP(state.BattleState.ActivePokemon) == 0)
                {
                    return EventState.Flee;
                }
                else
                {
                    return EventState.Fight;
                }
            };
            EventState nextState = lambda(state);
            state.State.Pop();
            state.State.Push(nextState);
        }

        private int TotalDamagePP(BattlePokemon activePokemon)
        {
            var moves = activePokemon.Moves;
            int total = 0;
            foreach(var move in moves)
            {
                if(move.Id > 0 && metadataService.GetPokemonMoveMetadata(move.Id).IsDamageMove)
                {
                    total += move.PP;
                }
            }
            return total;
        }

        private async Task SelectMove(GameState state, CancellationToken ct)
        {
            int move = damageService.PickBestMove(state.BattleState!);
            if(move == -1)
            {
                state.State.Pop();
                state.State.Push(EventState.Flee);
            }
            else
            {
                string moveStr = LevelUpFlow.MoveShorthands[move];
                string macro = $"{GameStateWait.BattleMenuWait}S.{moveStr}";
                Stopwatch timer = Stopwatch.StartNew();
                await GameStateWait.WaitForPrinterSeenThenClearedAsync(state.Bot.State, "the battle menu", s => s.Screen == GameScreen.BattleMenu,
                    MenuMessageSeenWithin, MenuMessageStale, logger, ct, menuSince);
                menuSince = null;
                long waitMs = timer.ElapsedMilliseconds;
                timer.Restart();
                // The Fight press passes through BattleTurn before the move list is up, so only the list confirms it.
                var (_, fightPresses) = await GameStateWait.PressUntilAsync(state.Bot, state.Bot.State, macro, "the Fight press to open the move list",
                    s => s.Screen == GameScreen.BattleMoveList, TimeSpan.FromMilliseconds(1000), 3, ct, dropped: s => s.Screen == GameScreen.BattleMenu);
                var (chosen, movePresses) = await GameStateWait.PressUntilAsync(state.Bot, state.Bot.State, macro, $"the {moveStr} press to leave the move list",
                    s => s.Screen != GameScreen.BattleMoveList, TimeSpan.FromMilliseconds(1000), 3, ct);
                logger.LogInformation("[Battle] {Move} chosen after {Presses} press(es), {WaitMs} ms before the first press, {LeaveMs} ms to leave: {Chosen}", moveStr, fightPresses + movePresses, waitMs, timer.ElapsedMilliseconds, chosen);
                state.State.Pop();
                state.State.Push(EventState.WaitForMovesEnd);
            }

        }

        // The trainee leads to bank participation EXP, then the battler swaps in, which burns the turn. The switch
        // counts only once the battler's PID is the active one.
        private async Task SwitchPokemon(GameState state, HgssSession session, CancellationToken ct)
        {
            int battlerIndex = state.SwitchSlot!.Value - 1;
            uint expectedPid = state.BattleState!.PartyPokemon[battlerIndex].PID;
            string battlerName = state.BattleState.PartyPokemon[battlerIndex].Name;

            string macro = MacroRegistry.Instance.GetMacro(state.Profile.Flavor, SwitchSlotMacros[state.SwitchSlot!.Value]);
            menuSince = null;
            SwitchOutcome outcome = await GameStateWait.PressThenAsync(state.Bot, macro, () => WaitForSwitchAsync(state, session, expectedPid, ct), ct);
            if (outcome == SwitchOutcome.Landed)
            {
                switchAttempts = 0;
                state.SwitchPerformed = true;
                state.State.Pop();
                state.State.Push(EventState.WaitForMovesEnd);
                return;
            }

            if (outcome == SwitchOutcome.BattleOver)
            {
                logger.LogInformation("[Battle] Battle ended while switching.");
                state.State.Pop();
                state.State.Push(EventState.BattleComplete);
                return;
            }

            switchAttempts++;
            if (switchAttempts < MaxSwitchAttempts)
            {
                logger.LogWarning("[Battle] Switch to slot {Slot} ({Battler}) did not land, retrying ({Attempts}/{MaxAttempts}).", state.SwitchSlot!.Value, battlerName, switchAttempts, MaxSwitchAttempts);
                return;
            }

            // Fighting on would put the trainee in the battler's place, the opposite of switch training, so it flees.
            logger.LogInformation("[Battle] Switch to slot {Slot} ({Battler}) failed {Attempts} times; fleeing. Check the party-screen tap coordinates and the SwitchPokemonInit settle.", state.SwitchSlot!.Value, battlerName, switchAttempts);
            switchAttempts = 0;
            state.State.Pop();
            state.State.Push(EventState.Flee);
        }

        private enum SwitchOutcome
        {
            Landed,
            NotLanded,
            BattleOver,
        }

        // The switch animation and the opponent's reply run on after the macro, so one read straight after can still
        // show the trainee.
        private async Task<SwitchOutcome> WaitForSwitchAsync(GameState state, HgssSession session, uint expectedPid, CancellationToken ct)
        {
            var (_, outcome) = await GameStateWait.TryUntilAsync(async () =>
            {
                if ((await state.Bot.State.ReadAsync(ct)).Screen is GameScreen.FieldFree or GameScreen.FieldTask)
                {
                    return SwitchOutcome.BattleOver;
                }
                var battleState = await session.GetPokemonBattleState(logger, ct: ct);
                if (battleState is not null && battleState.ActivePokemon.PID == expectedPid)
                {
                    state.BattleState = battleState;
                    return SwitchOutcome.Landed;
                }
                return SwitchOutcome.NotLanded;
            }, o => o != SwitchOutcome.NotLanded, null, null, ct, deadline: TimeSpan.FromMilliseconds(SwitchConfirmTimeoutMs));
            return outcome;
        }

        private async Task PokemonDataPending(GameState state, HgssSession session, CancellationToken ct)
        {
            switchAttempts = 0;
            menuSince = await BattleStartAsync(state, session, persistenceService.AddEncounterAsync, p => shinyAlertService.NotifyTargetFoundAsync(p), FoeWindow, logger, ct);
            await HandOverAsync(state, () => autoCatch.RunAsync(state, CatchThrow.Bag, ct), shinyAlertService.NotifyStopAsync,
                () => persistenceService.EndWaitAsync(state.Profile.Flavor, state.Bot.GameFileName, state.Milestone), logger);
        }

        internal static async Task HandOverAsync(GameState state, Func<Task<HgssCatchEnd>> autoCatch, Func<string, Task> notifyStop, Func<Task> endWait, ILogger logger)
        {
            if (!state.CatchShinies || state.State.Peek() != EventState.Waiting)
            {
                return;
            }
            state.SwapState(EventState.Running);
            HgssCatchEnd end;
            try
            {
                end = await autoCatch();
            }
            catch (GameStateTimeoutException ex)
            {
                end = new(CatchEndKind.Parked, ex.Message);
            }
            logger.LogInformation("[Battle] Auto-catch ended, {End}: {Sentence}", end.End, end.Sentence);
            string shiny = $"{state.Bot.GameFileName}: the shiny {state.TargetPokemon!.PokemonData.Name}";
            switch (end.End)
            {
                case CatchEndKind.Caught:
                    state.SwapState(EventState.Resume);
                    break;
                case CatchEndKind.Lost:
                    await OrchestratorEvent.TellAsync(notifyStop, $"{shiny} was not caught: {end.Sentence}. It stays on record as not caught. The hunt goes on.", logger);
                    state.TargetPokemon = null;
                    await endWait();
                    state.SwapState(EventState.EnemyFainted);
                    break;
                case CatchEndKind.NoneLeft:
                    await OrchestratorEvent.TellAsync(notifyStop, $"{shiny} was not caught: {end.Sentence}. It stays on record as not caught. The hunt is waiting: take the game back to the hunting place, then press Resume.", logger);
                    state.TargetPokemon = null;
                    state.SwapState(EventState.Waiting);
                    break;
                case CatchEndKind.Parked:
                    string seen = end.Sentence.Split([" (last seen: ", "; the game state stayed "], StringSplitOptions.None)[0];
                    state.SwapState(EventState.Waiting);
                    await OrchestratorEvent.TellAsync(notifyStop, $"{shiny} is waiting for you, auto-catch stopped: {seen}. Finish the battle by hand, then press Resume once the game stands in the field.", logger);
                    break;
            }
        }

        internal static async Task<Stopwatch> BattleStartAsync(GameState state, HgssSession session,
            Func<PersistPokemonData, Task> addEncounter, Func<PersistPokemonData, Task> notifyTargetFound, TimeSpan foeWindow, ILogger logger, CancellationToken ct)
        {
            IBot bot = state.Bot;
            // The foe count and block from app.setup (BattleSetup) in one request; a block that is not Ok (no battle
            // app yet, or mid-write) is polled like a zero count.
            ChainBlockRequest[] foeBlocks = HgssSession.FoeBlocks(session.Addresses);
            await GameStateWait.TryUntilAsync(() => bot.ReadChainBlocksAsync(foeBlocks, ct: ct),
                f => f[0].Status == ChainBlockStatus.Ok && f[0].Bytes[0] != 0, null, null, ct);
            var (foeRead, foe) = await GameStateWait.TryUntilAsync(async () =>
            {
                ChainBlockResult block = (await bot.ReadChainBlocksAsync(foeBlocks, ct: ct))[1];
                return (Pokemon: block.Status == ChainBlockStatus.Ok ? bot.Profile.Parser.Parse(block.Bytes) : null, Block: block);
            }, f => f.Pokemon is not null && !f.Pokemon.IsCorrupt, null, null, ct, deadline: foeWindow);
            if (!foeRead)
            {
                string seen = foe.Block.Status != ChainBlockStatus.Ok ? $"{foe.Block.Status} at hop {foe.Block.Hop}"
                    : foe.Pokemon is null ? "no Pokemon" : "parsed as corrupt";
                throw new GameStateTimeoutException($"the foe block to parse ({seen})", await bot.State.ReadAsync(ct));
            }
            PokemonData pokemon = foe.Pokemon!;

            Stopwatch menuSince = await GameStateWait.RepeatUntilAsync(bot, "T.B;W.5", async () =>
            {
                await GameStateWait.UntilAsync(bot.State, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.FromSeconds(30), logger, ct);
                return Stopwatch.StartNew();
            });
            try
            {
                await bot.WaitForMacroAsync(ct);
                state.PendingEvolutions = new Dictionary<(uint, ushort), EvolutionMetadata>();
                // A new battle puts the trainee back out front, so another switch is owed.
                state.SwitchPerformed = false;
                logger.LogInformation("{Name}, isShiny: {IsShiny}", pokemon.Name, pokemon.IsShiny);
                if (await OrchestratorEvent.LogEncounterAndAskTargetAsync(state, pokemon, addEncounter, notifyTargetFound, logger))
                {
                    return menuSince;
                }
                state.BattleState = await session.GetPokemonBattleState(logger, ct: ct);
                if (state.BattleState is null)
                {
                    // Without a battle state there is nothing to decide from; dereferencing it would fault the event.
                    logger.LogInformation("[Battle] Battle state unreadable at battle start; fleeing {Name}.", pokemon.Name);
                    state.State.Pop();
                    state.State.Push(EventState.Flee);
                    return menuSince;
                }
                state.State.Pop();
                state.State.Push(EventState.DecideAction);
                return menuSince;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "[Battle]");
                throw;
            }
        }

    }
}
