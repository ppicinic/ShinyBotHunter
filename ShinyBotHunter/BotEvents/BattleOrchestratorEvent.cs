using Microsoft.Extensions.Options;
using ShinyBotHunter.Bot;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.BattlePokemonParser;
using ShinyBotHunter.Service.Pointers;
using System.Diagnostics;

namespace ShinyBotHunter.BotEvents
{
    public class BattleOrchestratorEvent : AbstractBotEvent<GameState>
    {
        internal static readonly Dictionary<int, string> MoveShorthands = new Dictionary<int, string>()
        {
            { 0, "MoveOne" },
            { 1, "MoveTwo" },
            { 2, "MoveThree" },
            { 3, "MoveFour" },
        };

        // Switch-train macros, keyed by the 1-based party slot of the battler we switch to.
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
        private PokemonStateReader reader;
        private SmogonDamageService damageService;
        private ShinyAlertService shinyAlertService;
        private readonly LevelUpFlow levelUpFlow;
        private readonly ILogger<BattleOrchestratorEvent> logger;

        // How long to wait for the battler to actually be out before calling the switch failed. Has to
        // outlast the switch animation plus the opponent's reply.
        private const int SwitchConfirmTimeoutMs = 4000;

        private const int MaxSwitchAttempts = 3;

        // "What will X do?" prints and clears before ctx.sel turns 1 (probe 2026-11-06, hgss-state-reader.md changelog: the
        // printer was gone 0.9 s before the turn's first menu snapshot), so Run and Fight do not wait to see its printer: a
        // zero window presses after the frame-counted W.10 unless a printer is still up, which is then waited out; 15 s
        // stale, as the prompt waits. The 1 s window (#160) could never see the message and cost a second on every Run (#270).
        private static readonly TimeSpan MenuMessageSeenWithin = TimeSpan.Zero;
        private static readonly TimeSpan MenuMessageStale = TimeSpan.FromSeconds(15);

        // Attempts spent on the current battle's switch. One instance serves one bot's battles in
        // sequence, so a field is enough; reset per battle in PokemonDataPending.
        private int switchAttempts = 0;

        // When this turn's battle menu was first seen, so Run and Fight count MenuMessageSeenWithin from it. Same reasoning
        // as switchAttempts: one instance serves one bot's battles in sequence. Started in PokemonDataPending and
        // WaitForMoveEnd, cleared once a press leaves the menu.
        private Stopwatch? menuSince;
        public BattleOrchestratorEvent(PokemonPersistenceService persistenceService, IOptions<ApplicationSettings> appSettings, DiscordBotService discordBotService, PokemonStateReader reader,
                                        PokemonMetadataService metadataService, SmogonDamageService damageService, ShinyAlertService shinyAlertService, IServiceProvider provider,
                                        ILogger<BattleOrchestratorEvent> logger)
        {
            this.persistenceService = persistenceService;
            this.appSettings = appSettings.Value;
            this.reader = reader;
            this.metadataService = metadataService;
            this.damageService = damageService;
            this.shinyAlertService = shinyAlertService;
            this.logger = logger;
            levelUpFlow = new LevelUpFlow(reader, metadataService, discordBotService, provider.GetRequiredService<ILogger<LevelUpFlow>>());
        }

        public override async Task<GameState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            while (state.State.Peek() != EventState.BattleComplete && state.State.Peek() != EventState.Waiting && !cancellationToken.IsCancellationRequested)
            {
                try
                {
                    EventState topState = state.State.Peek();
                    if (topState == EventState.BattleStart)
                    {
                        state.State.Pop();
                        state.State.Push(EventState.PokemonDataPending);
                    }
                    else if (topState == EventState.PokemonDataPending)
                    {
                        await PokemonDataPending(state, cancellationToken);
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
                        await SwitchPokemon(state, cancellationToken);
                    }
                    else if (topState == EventState.WaitForMovesEnd)
                    {
                        await WaitForMoveEnd(state, cancellationToken);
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
                        await levelUpFlow.ProcessLevelUp(state, cancellationToken);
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

        private async Task Flee(GameState state, CancellationToken ct)
        {
            Stopwatch timer = Stopwatch.StartNew();
            await GameStateWait.WaitForPrinterSeenThenClearedAsync(state.Bot.State, "the battle menu", s => s.Screen == GameScreen.BattleMenu,
                MenuMessageSeenWithin, MenuMessageStale, logger, ct, menuSince);
            menuSince = null;
            long waitMs = timer.ElapsedMilliseconds;
            timer.Restart();
            // The menu accepts input somewhere between 10 frames and about 1 s after its first snapshot, and nothing readable
            // says when (hgss-state-reader.md changelog, 2026-11-06): a single press at W.10 was lost two times in three, and
            // the retry's 500 ms confirm then cost more than the press saved. So Run repeats every 13 frames until the screen
            // leaves the menu; the touch is harmless on the screens that follow ("Got away safely!").
            GameSnapshot left;
            state.Bot.RunRepeatMacro($"{GameStateWait.BattleMenuWait}S.Run.3");
            try
            {
                left = await GameStateWait.UntilAsync(state.Bot.State, "the Run presses to leave the battle menu",
                    s => s.Screen != GameScreen.BattleMenu, MenuMessageStale, logger, ct);
            }
            finally
            {
                state.Bot.ClearMacro();
            }
            logger.LogInformation("[Battle] Run left the menu: {WaitMs} ms before the first press, {LeaveMs} ms to leave: {Left}", waitMs, timer.ElapsedMilliseconds, left);
            state.SwapState(EventState.WaitForMovesEnd);
        }

        private async Task WaitForMoveEnd(GameState state, CancellationToken ct)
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
            var battleState = await reader.GetPokemonBattleState(state.Bot, logger, ct: ct);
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

            // Script 6 or a prompt: a combatant fainted. Not stored, so GetLevelUp compares against the pre-level state.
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
                // In switch training slot 1 is the trainee and never fights, so the pokemon that has to
                // still be standing is the battler we switch to -- not the lead.
                int checkSlot = s.TrainType == TrainType.Switch ? s.SwitchSlot!.Value - 1 : 0;
                if (checkSlot >= state.BattleState!.PartyPokemon.Count() || state.BattleState.PartyPokemon[checkSlot].HP == 0)
                {
                    return EventState.Flee;
                }
                else if (s.TrainType == TrainType.Switch && !s.SwitchPerformed)
                {
                    return EventState.SwitchPokemon;
                }
                else if(BattleReadiness.IsTooHurtToFight(state.BattleState.ActivePokemon.HP, state.BattleState.ActivePokemon.MaxHP) || TotalDamagePP(state.BattleState.ActivePokemon) == 0) // if we can't kill or close to dying flee.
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
                string moveStr = MoveShorthands[move];
                int presses = 0;
                Func<Task> press = async () =>
                {
                    presses++;
                    state.Bot.RunMacroString($"{GameStateWait.BattleMenuWait}S.{moveStr}");
                    await state.Bot.WaitForMacroAsync(ct);
                };
                Stopwatch timer = Stopwatch.StartNew();
                await GameStateWait.WaitForPrinterSeenThenClearedAsync(state.Bot.State, "the battle menu", s => s.Screen == GameScreen.BattleMenu,
                    MenuMessageSeenWithin, MenuMessageStale, logger, ct, menuSince);
                menuSince = null;
                long waitMs = timer.ElapsedMilliseconds;
                timer.Restart();
                // The Fight press passes through BattleTurn before the move list is up, so only the list confirms it.
                await GameStateWait.PressUntilAsync(state.Bot.State, press, "the Fight press to open the move list",
                    s => s.Screen == GameScreen.BattleMoveList, TimeSpan.FromMilliseconds(1000), 3, ct);
                GameSnapshot chosen = await GameStateWait.PressUntilAsync(state.Bot.State, press, $"the {moveStr} press to leave the move list",
                    s => s.Screen != GameScreen.BattleMoveList, TimeSpan.FromMilliseconds(1000), 3, ct);
                logger.LogInformation("[Battle] {Move} chosen after {Presses} press(es), {WaitMs} ms before the first press, {LeaveMs} ms to leave: {Chosen}", moveStr, presses, waitMs, timer.ElapsedMilliseconds, chosen);
                state.State.Pop();
                state.State.Push(EventState.WaitForMovesEnd);
            }

        }

        /// <summary>
        /// Switch training: the trainee leads so it banks participation EXP, then we immediately swap to
        /// the configured battler. Switching burns our turn, so we hand off to WaitForMovesEnd and the
        /// next DecideAction fights normally with SwitchPerformed set.
        ///
        /// The switch is confirmed by PID before it counts as done. Marking it done blind used to mean
        /// a missed tap left the trainee out and the next DecideAction fought with it -- no EXP for the
        /// battler and nothing in the log to say so. A mistimed macro now retries and, if it keeps
        /// failing, flees loudly instead of quietly training the wrong pokemon.
        /// </summary>
        private async Task SwitchPokemon(GameState state, CancellationToken ct)
        {
            int battlerIndex = state.SwitchSlot!.Value - 1;
            uint expectedPid = state.BattleState!.PartyPokemon[battlerIndex].PID;
            string battlerName = state.BattleState.PartyPokemon[battlerIndex].Name;

            string macro = MacroRegistry.Instance.GetMacro(state.GameFlavor, SwitchSlotMacros[state.SwitchSlot!.Value]);
            menuSince = null;
            state.Bot.RunMacroString(macro);
            await state.Bot.WaitForMacroAsync(ct);

            SwitchOutcome outcome = await WaitForSwitchAsync(state, expectedPid, ct);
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
                // Escaped or wiped mid-switch; nothing left to switch into.
                logger.LogInformation("[Battle] Battle ended while switching.");
                state.State.Pop();
                state.State.Push(EventState.BattleComplete);
                return;
            }

            switchAttempts++;
            if (switchAttempts < MaxSwitchAttempts)
            {
                logger.LogWarning("[Battle] Switch to slot {Slot} ({Battler}) did not land, retrying ({Attempts}/{MaxAttempts}).", state.SwitchSlot!.Value, battlerName, switchAttempts, MaxSwitchAttempts);
                // Stay in SwitchPokemon so the macro runs again from the command menu.
                return;
            }

            // Fighting on would put EXP into the battler's place with the trainee, which is the exact
            // opposite of what switch training is for -- so give up on the encounter instead.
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

        /// <summary>
        /// Polls until the battler is the active pokemon. The switch animation and the opponent's reply
        /// run on after the macro ends, so a single read straight afterwards would often still show the
        /// trainee and be mistaken for a failed switch.
        /// </summary>
        private async Task<SwitchOutcome> WaitForSwitchAsync(GameState state, uint expectedPid, CancellationToken ct)
        {
            var (_, outcome) = await GameStateWait.TryUntilAsync(async () =>
            {
                if ((await state.Bot.State.ReadAsync(ct)).Screen is GameScreen.FieldFree or GameScreen.FieldTask)
                {
                    return SwitchOutcome.BattleOver;
                }
                var battleState = await reader.GetPokemonBattleState(state.Bot, logger, ct: ct);
                if (battleState is not null && battleState.ActivePokemon.PID == expectedPid)
                {
                    state.BattleState = battleState;
                    return SwitchOutcome.Landed;
                }
                return SwitchOutcome.NotLanded;
            }, o => o != SwitchOutcome.NotLanded, null, null, ct, deadline: TimeSpan.FromMilliseconds(SwitchConfirmTimeoutMs));
            return outcome;
        }

        private async Task PokemonDataPending(GameState state, CancellationToken ct)
        {
            IBot bot = state.Bot;
            // The foe count and the foe block from app.setup (BattleSetup), both in one request. A
            // block that is not Ok (no battle app yet, or mid-write) is polled like a zero count.
            var hgss = (HgssPointerService)bot.Addresses;
            ChainBlockRequest[] foeBlocks =
            [
                new(bot.Addresses.Anchor, [hgss.AppSlotsOffset, hgss.SubAppOffset, hgss.AppSetupOffset, (int)bot.Addresses.EnemyCount], 1),
                new(bot.Addresses.Anchor, [hgss.AppSlotsOffset, hgss.SubAppOffset, hgss.AppSetupOffset, (int)bot.Addresses.Enemy], bot.Addresses.PartyPokemonSize),
            ];
            await GameStateWait.TryUntilAsync(() => bot.ReadChainBlocksAsync(foeBlocks, ct: ct),
                f => f[0].Status == ChainBlockStatus.Ok && f[0].Bytes[0] != 0, null, null, ct);
            var (_, pokemon) = await GameStateWait.TryUntilAsync(async () =>
            {
                ChainBlockResult[] f = await bot.ReadChainBlocksAsync(foeBlocks, ct: ct);
                return f[1].Status == ChainBlockStatus.Ok ? bot.Profile.Parser.Parse(f[1].Bytes) : null;
            }, p => p is not null && !p.IsCorrupt, null, null, ct);


            // tap B until battle menu

            // this code is repeated but it's unique cause we need to progress through the first pokemon.
            bot.RunRepeatMacro("T.B;W.5");
            try
            {
                await GameStateWait.UntilAsync(bot.State, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.FromSeconds(30), logger, ct);
                menuSince = Stopwatch.StartNew();
            }
            finally
            {
                bot.ClearMacro();
            }
            try
            {
                await bot.WaitForMacroAsync(ct);
                state.BattleState = await reader.GetPokemonBattleState(bot, logger, ct: ct);
                state.PendingEvolutions = new Dictionary<(uint, ushort), EvolutionMetadata>();
                // New battle -- the trainee is back out front, so we owe another switch.
                state.SwitchPerformed = false;
                switchAttempts = 0;
                if (state.BattleState is null)
                {
                    // Same reasoning as the unreadable-pokemon case below: without a battle state
                    // there is nothing to decide an action from, and dereferencing it would fault the
                    // whole event.
                    logger.LogInformation("[Battle] Battle state unreadable at battle start; fleeing.");
                    state.State.Pop();
                    state.State.Push(EventState.Flee);
                    return;
                }
                if (pokemon is null)
                {
                    // corrupted state. this should never happen but if it does we just flee cause we can't recover.
                    logger.LogInformation("read pokemon too fast");
                    state.State.Pop();
                    state.State.Push(EventState.Flee);
                }
                else
                {
                    logger.LogInformation("{Name}, isShiny: {IsShiny}", pokemon.Name, pokemon.IsShiny);
                    if (!await OrchestratorEvent.LogEncounterAndAskTargetAsync(state, pokemon, persistenceService.AddEncounterAsync, p => shinyAlertService.NotifyTargetFoundAsync(p), logger))
                    {
                        state.State.Pop();
                        state.State.Push(EventState.DecideAction);
                    }
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "[Battle]");
                throw;
            }
        }

    }
}
