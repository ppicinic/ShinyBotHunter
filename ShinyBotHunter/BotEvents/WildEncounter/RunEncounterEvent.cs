using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using System.Diagnostics;

namespace ShinyBotHunter.BotEvents.WildEncounter
{
    public class RunEncounterEvent : AbstractBotEvent<GameState>
    {
        internal const string OffTheRunLine = "The player is off the run line.";

        internal TimeSpan NoBattleWithin { get; init; } = TimeSpan.FromSeconds(15);

        // The profile's SeekLockHandOff, set where the orchestrator builds the encounter.
        internal TimeSpan? LockedHandOff { get; init; }

        internal Func<string, Task> Tell { get; init; } = _ => Task.CompletedTask;

        internal TimeSpan RepelStale { get; init; } = TimeSpan.FromSeconds(20);
        internal TimeSpan RepelPressConfirm { get; init; } = TimeSpan.FromSeconds(1);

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
            Func<GameSnapshot, bool> stopAt = s => bot.Profile.IsRepelMessage?.Invoke(s) == true || bot.Profile.IsTrainerChallenge?.Invoke(s) == true;
            while (true)
            {
                GameSnapshot ready;
                try
                {
                    ready = await SpinEncounterEvent.WaitForReadyOrBattleAsync(bot.State, LockedHandOff, stopAt, logger, cancellationToken);
                }
                catch (GameStateTimeoutException ex)
                {
                    logger.LogWarning(ex, "[Run] ");
                    state.SwapState(EventState.Waiting);
                    await Tell(SpinEncounterEvent.CannotWalkYet);
                    return state;
                }
                if (ready.Screen == GameScreen.FieldFree)
                {
                    break;
                }
                if (await CloseRepelMessageAsync(state, ready, cancellationToken) is not bool shownAtStart)
                {
                    return state;
                }
                if (shownAtStart)
                {
                    continue;
                }
                logger.LogInformation("[Run] {Ready} before the line read; handed to the battle event", ready);
                state.State.Pop();
                state.State.Push(EventState.BattleStart);
                return state;
            }

            // M holds its direction until the coordinate equals the line's end, so from off the line it holds for ever.
            (short X, short Y) tile = await bot.Overworld.GetPositionAsync(cancellationToken);
            if (OffTheLine(param, state.StartX, state.StartY, tile) is { } stop)
            {
                (string axis, int range) = param.yRange > 0 ? ("y", param.yRange) : ("x", param.xRange);
                logger.LogWarning("[Run] {Stop} At ({X}, {Y}); the line is {Axis} +-{Range} from ({StartX}, {StartY}).", stop, tile.X, tile.Y, axis, range, state.StartX, state.StartY);
                state.SwapState(EventState.Waiting);
                if (bot.Profile.TellsSeekStops)
                {
                    await Tell(await bot.Overworld.GetMapIdAsync(cancellationToken) == state.StartMapId
                        ? $"The player is off the line the hunt runs on. The middle of the line is {SpinEncounterEvent.WayBack(state.StartX, state.StartY, tile)} from where the player stands: walk back to it, then press Resume."
                        : SpinEncounterEvent.OnAnotherMap);
                }
                return state;
            }
            if (!state.EncounterMacros.ContainsKey("Run"))
            {
                state.EncounterMacros.Add("Run", RunMacro(addresses, bot.GameFlavor, param, state.StartX, state.StartY));
            }

            logger.LogInformation("[Run] from ({X}, {Y}) macro={Macro}", tile.X, tile.Y, state.EncounterMacros["Run"]);
            while (true)
            {
                bool battle = true;
                TimeSpan toBattle = TimeSpan.Zero;
                GameSnapshot at = default;
                long seekMs = 0;
                try
                {
                    (toBattle, at, seekMs) = await GameStateWait.SeekAsync(bot, state.EncounterMacros["Run"], async () =>
                    {
                        Stopwatch sinceMacro = Stopwatch.StartNew();
                        var seek = await SpinEncounterEvent.SeekAsync(bot.State, NoBattleWithin, LockedHandOff, logger, cancellationToken, stopAt);
                        return (seek.ToBattle, seek.At, sinceMacro.ElapsedMilliseconds - (long)seek.ToBattle.TotalMilliseconds);
                    });
                }
                catch (GameStateTimeoutException ex)
                {
                    logger.LogWarning(ex, "[Run] {NotAWildBattle} ", SpinEncounterEvent.NotAWildBattle);
                    battle = false;
                }
                await bot.WaitForMacroAsync();
                if (!battle)
                {
                    state.SwapState(EventState.Waiting);
                    await Tell(SpinEncounterEvent.CannotMove);
                    return state;
                }
                if (await CloseRepelMessageAsync(state, at, cancellationToken) is not bool shown)
                {
                    return state;
                }
                if (shown)
                {
                    // RunMacro's coordinates are absolute, so the line resumes from wherever the message stopped it.
                    continue;
                }
                logger.LogInformation("[Run] seek: {SeekMs} ms from the macro to the field leaving free, {ToBattleMs} ms to the battle screen", seekMs, (long)toBattle.TotalMilliseconds);
                state.State.Pop();
                state.State.Push(EventState.BattleStart);
                return state;
            }
        }

        private async Task<bool?> CloseRepelMessageAsync(GameState state, GameSnapshot at, CancellationToken cancellationToken)
        {
            (bool shown, string? notClosed) = (false, null);
            try
            {
                (shown, notClosed) = await bot.Profile.CloseRepelMessage!(bot, at, RepelStale, RepelPressConfirm, logger, cancellationToken);
            }
            catch (GameStateTimeoutException ex)
            {
                logger.LogWarning(ex, "[Run] The Repel message did not close. ");
                state.SwapState(EventState.Waiting);
                await Tell(SpinEncounterEvent.CannotWalkYet);
                return null;
            }
            if (notClosed is not null)
            {
                logger.LogWarning("[Run] The Repel message did not close. {NotClosed}", notClosed);
                state.SwapState(EventState.Waiting);
                return null;
            }
            return shown;
        }

        // RunHold (RS) is joined to the first move with ":" so the move is checked on the frame it starts; as a step of
        // its own it overshoots (rs-wild-encounter.md, "The Run macro's first frame").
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
