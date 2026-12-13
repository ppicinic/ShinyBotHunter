using ShinyBotHunter.Bot;
using ShinyBotHunter.BotEvents.Factories;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Service.Pointers;
using System.Diagnostics;
using RsScriptRead = (byte Lock, byte Depth, byte Mode, uint Native, uint Stack0);

namespace ShinyBotHunter.BotEvents
{
    public class RunEncounterEvent : AbstractBotEvent<GameState>
    {
        internal const string OffTheRunLine = "The player is off the run line.";

        // FR-9; init so a test can shorten it.
        internal TimeSpan NoBattleWithin { get; init; } = TimeSpan.FromSeconds(15);

        // The profile's SeekLockHandOff, set where the orchestrator builds the encounter (SpinEncounterEvent.SeekAsync).
        internal TimeSpan? LockedHandOff { get; init; }

        // The Repel message's waits and its A (CloseRepelMessageAsync); init so a test can shorten them.
        internal TimeSpan RepelStale { get; init; } = TimeSpan.FromSeconds(20);
        internal TimeSpan RepelPressConfirm { get; init; } = TimeSpan.FromSeconds(1);
        private const int RepelPressAttempts = 3;
        private const string PressA = "T.A;W.20";

        private EncounterParams param;
        private IBot bot;
        private readonly IPointerService addresses;
        private readonly ILogger<RunEncounterEvent> logger;
        private string? macro = null;

        public RunEncounterEvent(IBot bot, EncounterParams param, ILogger<RunEncounterEvent> logger)
        {
            this.bot = bot;
            this.addresses = bot.Addresses;
            this.param = param;
            this.logger = logger;
        }

        public override async Task<GameState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            // M holds its direction until the coordinate equals the end of the line, so from outside the line it holds for ever.
            (short X, short Y) tile = await bot.Overworld.GetPositionAsync(cancellationToken);
            if (OffTheLine(param, state.StartX, state.StartY, tile) is { } stop)
            {
                (string axis, int range) = param.yRange > 0 ? ("y", param.yRange) : ("x", param.xRange);
                logger.LogWarning("[Run] {Stop} At ({X}, {Y}); the line is {Axis} +-{Range} from ({StartX}, {StartY}).", stop, tile.X, tile.Y, axis, range, state.StartX, state.StartY);
                state.SwapState(EventState.Waiting);
                return state;
            }
            if (!state.EncounterMacros.ContainsKey("Run"))
            {
                state.EncounterMacros.Add("Run", RunMacro(addresses, bot.GameFlavor, param, state.StartX, state.StartY));
            }

            logger.LogInformation("[Run] from ({X}, {Y}) macro={Macro}", tile.X, tile.Y, state.EncounterMacros["Run"]);
            // On HGSS the seek stops at "Repel's effect wore off..." (FR-29), which waits for A with no battle to follow it.
            HgssPointerService? hgss = addresses as HgssPointerService;
            Func<GameSnapshot, bool>? repelMessage = hgss is null ? null : s => IsRepelMessage(s, hgss);
            while (true)
            {
                bot.RunRepeatMacro(state.EncounterMacros["Run"]);
                Stopwatch sinceMacro = Stopwatch.StartNew();
                bool battle = true;
                TimeSpan toBattle = TimeSpan.Zero;
                GameSnapshot at = default;
                long seekMs = 0;
                try
                {
                    (toBattle, at) = await SpinEncounterEvent.SeekAsync(bot.State, NoBattleWithin, LockedHandOff, logger, cancellationToken, repelMessage);
                    seekMs = sinceMacro.ElapsedMilliseconds - (long)toBattle.TotalMilliseconds;
                }
                catch (GameStateTimeoutException ex)
                {
                    logger.LogWarning(ex, "[Run] {NotAWildBattle} ", SpinEncounterEvent.NotAWildBattle);
                    battle = false;
                }
                finally
                {
                    bot.ClearMacro();
                }
                await bot.WaitForMacroAsync();
                if (!battle)
                {
                    state.SwapState(EventState.Waiting);
                    return state;
                }
                if (repelMessage?.Invoke(at) == true)
                {
                    try
                    {
                        await CloseRepelMessageAsync(bot, hgss!, RepelStale, RepelPressConfirm, logger, cancellationToken);
                    }
                    catch (GameStateTimeoutException ex)
                    {
                        logger.LogWarning(ex, "[Run] The Repel message did not close. ");
                        state.SwapState(EventState.Waiting);
                        return state;
                    }
                    // RunMacro's coordinates are absolute, so the line resumes from wherever the message stopped it.
                    continue;
                }
                // On RS (FR-29) the seek's lock hand-off is where "REPEL's effect wore off..." is seen. The seek's clear has
                // released the Run macro's held B, and a new B would close the box ungated, so nothing but the gated A is
                // sent until the field is free.
                if (at.Screen == GameScreen.FieldTask && addresses is RsPointerService { WaitForAorBPress: not null, RepelWoreOffReturn: not null } rs)
                {
                    RsScriptRead script = await ReadRsScriptAsync(bot, rs, cancellationToken);
                    if (IsRsRepelMessage(script, rs))
                    {
                        if (await CloseRsRepelMessageAsync(bot, rs, RepelStale, RepelPressConfirm, logger, cancellationToken) is { } notClosed)
                        {
                            logger.LogWarning("[Run] The Repel message did not close. {NotClosed}", notClosed);
                            state.SwapState(EventState.Waiting);
                            return state;
                        }
                        continue;
                    }
                    logger.LogInformation("[Run] lock handed over: not the Repel message ({Script})", Describe(script));
                }
                logger.LogInformation("[Run] seek: {SeekMs} ms from the macro to the field leaving free, {ToBattleMs} ms to the battle screen", seekMs, (long)toBattle.TotalMilliseconds);
                state.State.Pop();
                state.State.Push(EventState.BattleStart);
                return state;
            }
        }

        // std_repel_wore_off running, printing or waiting for A.
        internal static bool IsRepelMessage(GameSnapshot s, HgssPointerService hgss)
            => s.Screen == GameScreen.FieldTask && s.Script == hgss.RepelMessageScript;

        // Rule 16, from docs/research/milestone-builder.md R5: the message waits in WaitABPressNative in context 0 with no
        // printer, and one A takes ctx.mode 2 to 1, so the snapshot leaves that native. The A is sent only there; a snapshot
        // still waiting there after pressConfirm shows the press was dropped, and only then is it sent again. Every wait
        // throws, naming the snapshot it saw, when that snapshot stays unchanged for stale.
        internal static async Task CloseRepelMessageAsync(IBot bot, HgssPointerService hgss, TimeSpan stale, TimeSpan pressConfirm, ILogger logger, CancellationToken ct)
        {
            IGameStateReader game = bot.State;
            Func<GameSnapshot, bool> waitingForA = s => IsRepelMessage(s, hgss) && s.Native == hgss.WaitABPressNative;
            await GameStateWait.UntilAsync(game, "the Repel message to wait for A", waitingForA, stale, logger, ct);
            int presses = 0;
            GameSnapshot taken = await GameStateWait.PressUntilAsync(game, async () =>
            {
                presses++;
                bot.RunMacroString(PressA);
                await bot.WaitForMacroAsync(ct);
            }, "the Repel message to take the A", s => !waitingForA(s), pressConfirm, RepelPressAttempts, ct);
            await GameStateWait.UntilAsync(game, "the field free after the Repel message", s => s.Screen == GameScreen.FieldFree, stale, logger, ct);
            logger.LogInformation("[Repel] Repel's effect wore off: closed with {Presses} A, confirmed by {Taken}", presses, taken);
        }

        // One request of two blocks: FieldControlsLock, and the script context's stack depth (+ 0), mode (+ 1), native (+ 4)
        // and stack[0] (+ 0xC). Both are absolute IWRAM, which always reads.
        private static async Task<RsScriptRead> ReadRsScriptAsync(IBot bot, RsPointerService rs, CancellationToken ct)
        {
            ChainBlockResult[] blocks = await bot.ReadChainBlocksAsync([new(rs.FieldControlsLock, [], 1), new(rs.ScriptContext, [], 16)], ct: ct);
            byte[] context = blocks[1].Bytes;
            return (blocks[0].Bytes[0], context[0], context[1], BitConverter.ToUInt32(context, 4), BitConverter.ToUInt32(context, 0xC));
        }

        // Stack depth 1 with stack[0] = S_RepelWoreOff + 8 names this box and no other sign-style message.
        private static bool IsRsRepelMessage(RsScriptRead s, RsPointerService rs) => s.Depth == 1 && s.Stack0 == rs.RepelWoreOffReturn;

        private static string Describe(RsScriptRead s) => $"lock {s.Lock}, mode {s.Mode}, native 0x{s.Native:X8}, depth {s.Depth}, stack[0] 0x{s.Stack0:X8}";

        // Rule 16, from docs/research/milestone-builder.md "The Repel message on Ruby and Sapphire": the box waits for A at
        // lock 1, mode 2 and native WaitForAorBPress, and an A before that is eaten. One A takes mode 2 to 1 and the lock
        // reads 0 a frame later. A read still at the wait pressConfirm after the A shows it was dropped, and only then is
        // it sent again; any other read gets no second press. Every wait ends when its read has stayed unchanged for its
        // stale. Returns null once the field is free, else the sentence naming what was waited for and the last read.
        private static async Task<string?> CloseRsRepelMessageAsync(IBot bot, RsPointerService rs, TimeSpan stale, TimeSpan pressConfirm, ILogger logger, CancellationToken ct)
        {
            Func<RsScriptRead, bool> waitingForA = s => IsRsRepelMessage(s, rs) && s.Lock == 1 && s.Mode == 2 && s.Native == rs.WaitForAorBPress;
            (bool atWait, RsScriptRead last) = await GameStateWait.TryUntilAsync(() => ReadRsScriptAsync(bot, rs, ct), waitingForA, stale, null, ct);
            if (!atWait)
            {
                return $"Waited for the Repel message to wait for A; the script state stayed {Describe(last)}";
            }
            int presses = 0;
            bool closed;
            do
            {
                presses++;
                bot.RunMacroString(PressA);
                await bot.WaitForMacroAsync(ct);
                (closed, last) = await GameStateWait.TryUntilAsync(() => ReadRsScriptAsync(bot, rs, ct), s => s.Lock == 0, pressConfirm, null, ct);
            } while (!closed && waitingForA(last) && presses < RepelPressAttempts);
            if (!closed && !waitingForA(last))
            {
                (closed, last) = await GameStateWait.TryUntilAsync(() => ReadRsScriptAsync(bot, rs, ct), s => s.Lock == 0, stale, null, ct);
            }
            if (!closed)
            {
                return $"Waited for the Repel message to take the A; the script state stayed {Describe(last)}";
            }
            try
            {
                await GameStateWait.UntilAsync(bot.State, "the field free after the Repel message", s => s.Screen == GameScreen.FieldFree, stale, logger, ct);
            }
            catch (GameStateTimeoutException ex)
            {
                return ex.Message;
            }
            logger.LogInformation("[Run] REPEL's effect wore off: closed with {Presses} A, confirmed by lock 0 ({Last})", presses, Describe(last));
            return null;
        }

        // Up then Down, or Right then Left, on both games. RunHold (RS) is joined to the first move with ":" so the move
        // is checked on the frame it starts; as a step of its own it overshoots (docs/research/rs-wild-encounter.md,
        // "The Run macro's first frame").
        internal static string RunMacro(IPointerService addresses, GameFlavor flavor, EncounterParams param, int x, int y)
        {
            string hold = MacroRegistry.Instance.TryGetMacro(flavor, "RunHold", out string? runHold) ? ":" + runHold : "";
            if (param.yRange > 0)
            {
                return $"M.Up.{y - param.yRange}.{addresses.RunWatchY}{hold};M.Down.{y + param.yRange}.{addresses.RunWatchY}";
            }
            return $"M.Right.{x + param.xRange}.{addresses.RunWatchX}{hold};M.Left.{x - param.xRange}.{addresses.RunWatchX}";
        }

        internal static string? OffTheLine(EncounterParams param, int startX, int startY, (short X, short Y) tile)
        {
            bool onLine = param.yRange > 0
                ? tile.X == startX && Math.Abs(tile.Y - startY) <= param.yRange
                : tile.Y == startY && Math.Abs(tile.X - startX) <= param.xRange;
            return onLine ? null : OffTheRunLine;
        }
    }
}
