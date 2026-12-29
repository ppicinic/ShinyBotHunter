using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pathfinding;
using System.Diagnostics;

namespace ShinyBotHunter.BotEvents.WildEncounter
{
    public class SpinEncounterEvent : AbstractBotEvent<bool>
    {
        internal const string MovedWhileTurning = "The player moved while turning.";
        internal const string NotAWildBattle = "Something other than a wild battle started.";

        internal const string CannotWalkYet = "The player cannot walk yet: a menu or a message is probably open. Close it, walk back to the hunting spot if the player has left it, then press Resume.";
        internal const string CannotMove = "The player cannot move, and no wild battle has started. The bot cannot tell why: most likely a trainer, a Repel that ran out, poison or a sign. Finish it by hand, walk back to the hunting spot if the player has left it, then press Resume.";
        internal const string OnAnotherMap = "The player is on another map than the hunting spot, perhaps after a blackout: walk back to the hunting spot, then press Resume.";

        internal TimeSpan NoBattleWithin { get; init; } = TimeSpan.FromSeconds(15);

        // The profile's SeekLockHandOff, set where the orchestrator builds the encounter.
        internal TimeSpan? LockedHandOff { get; init; }

        internal Func<string, Task> Tell { get; init; } = _ => Task.CompletedTask;

        private IBot bot;
        private readonly ILogger<SpinEncounterEvent> logger;
        Queue<Direction> directions = new Queue<Direction>();
        Dictionary<Direction, string> cachedMacros = new Dictionary<Direction, string>();

        public SpinEncounterEvent(IBot bot, ILogger<SpinEncounterEvent> logger)
        {
            this.bot = bot; 
            this.logger = logger;
            directions.Enqueue(Direction.Up);
            directions.Enqueue(Direction.Left);
            directions.Enqueue(Direction.Down);
            directions.Enqueue(Direction.Right);
        }

        public override async Task<bool> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            // Straight after a battle the field is still fading in and the facing byte has not settled; read early, it
            // picks a rotation that starts from the wrong direction.
            GameSnapshot ready;
            try
            {
                ready = await WaitForReadyOrBattleAsync(bot.State, null, bot.Profile.IsTrainerChallenge, logger, cancellationToken);
            }
            catch (GameStateTimeoutException ex)
            {
                // A stale-timeout parks the bot for the operator rather than crashing the event.
                logger.LogWarning(ex, "[Spin] ");
                state.SwapState(EventState.Waiting);
                await Tell(CannotWalkYet);
                return false;
            }
            if (ready.Screen != GameScreen.FieldFree)
            {
                logger.LogInformation("[Spin] A battle before the tile read: {Ready}", ready);
                state.State.Pop();
                state.State.Push(EventState.BattleStart);
                return true;
            }
            Stopwatch sinceReady = Stopwatch.StartNew();

            // Turning never leaves the tile, so a seek that starts anywhere else stops before anything is pressed.
            (short x, short y) = await bot.Overworld.GetPositionAsync(cancellationToken);
            if (x != state.StartX || y != state.StartY)
            {
                logger.LogWarning("[Spin] {MovedWhileTurning} At ({X}, {Y}), started on ({StartX}, {StartY}).", MovedWhileTurning, x, y, state.StartX, state.StartY);
                state.SwapState(EventState.Waiting);
                if (bot.Profile.TellsSeekStops)
                {
                    await Tell(await bot.Overworld.GetMapIdAsync(cancellationToken) == state.StartMapId
                        ? $"The player is not on the tile the hunt turns on. That tile is {WayBack(state.StartX, state.StartY, (x, y))} from where the player stands: walk back to it, then press Resume."
                        : OnAnotherMap);
                }
                return false;
            }

            Direction facing = await bot.Overworld.GetFacingAsync(cancellationToken);
            string macro = GetSpinMacro(facing);
            logger.LogInformation("[Spin] facing={Facing} macro={Macro}", facing, macro);
            bool battle = true;
            TimeSpan toBattle = TimeSpan.Zero;
            long seekMs = 0;
            try
            {
                (toBattle, seekMs) = await GameStateWait.SeekAsync(bot, macro, async () =>
                {
                    Stopwatch sinceMacro = Stopwatch.StartNew();
                    var seek = await SeekAsync(bot.State, NoBattleWithin, LockedHandOff, logger, cancellationToken, bot.Profile.IsTrainerChallenge);
                    return (seek.ToBattle, sinceMacro.ElapsedMilliseconds - (long)seek.ToBattle.TotalMilliseconds);
                });
            }
            catch (GameStateTimeoutException ex)
            {
                logger.LogWarning(ex, "[Spin] {NotAWildBattle} ", NotAWildBattle);
                battle = false;
            }
            await bot.WaitForMacroAsync();
            if (!battle)
            {
                state.SwapState(EventState.Waiting);
                await Tell(CannotMove);
                return false;
            }

            logger.LogInformation("[Spin] seek: {SeekMs} ms from the macro to the field leaving free, {ToBattleMs} ms to the battle screen", seekMs, (long)toBattle.TotalMilliseconds);
            logger.LogInformation("[Spin] Found battle after {ElapsedMs} ms", sinceReady.ElapsedMilliseconds);
            // The orchestrator expects the encounter event to advance the state itself, as RunEncounterEvent does.
            state.State.Pop();
            state.State.Push(EventState.BattleStart);
            return true;
        }

        // A deadline from the field leaving free, not a stale: an RS field snapshot is the screen alone, so spinning
        // looks unchanged, and an HGSS lock's changing task fields would restart a stale clock. Free field: unbounded.
        internal static async Task<(TimeSpan ToBattle, GameSnapshot At)> SeekAsync(IGameStateReader game, TimeSpan noBattleWithin, TimeSpan? lockedHandOff,
            ILogger logger, CancellationToken ct, Func<GameSnapshot, bool>? stopAt = null)
        {
            Stopwatch? sinceLeftFree = null;
            GameSnapshot at = await GameStateWait.UntilAsync(game, "a battle", s =>
            {
                if (s.Screen is not (GameScreen.Transitioning or GameScreen.FieldFree or GameScreen.FieldTask or GameScreen.OtherApp))
                {
                    return true;
                }
                if (s.Screen == GameScreen.FieldFree)
                {
                    sinceLeftFree = null;
                    return false;
                }
                sinceLeftFree ??= Stopwatch.StartNew();
                if (stopAt?.Invoke(s) == true)
                {
                    return true;
                }
                // A field task this long returns as a battle would, so the battle event reads what locked the field.
                if (lockedHandOff is not null && s.Screen == GameScreen.FieldTask && sinceLeftFree.Elapsed >= lockedHandOff)
                {
                    return true;
                }
                if (sinceLeftFree.Elapsed >= noBattleWithin)
                {
                    throw new GameStateTimeoutException($"a battle within {noBattleWithin.TotalSeconds} s of the field leaving free", s);
                }
                return false;
            }, stale: null, logger, ct);
            return (sinceLeftFree?.Elapsed ?? TimeSpan.Zero, at);
        }

        internal static Task<GameSnapshot> WaitForReadyOrBattleAsync(IGameStateReader game, TimeSpan? lockedHandOff, Func<GameSnapshot, bool>? stopAt,
            ILogger logger, CancellationToken ct)
        {
            Stopwatch? locked = null;
            return GameStateWait.UntilAsync(game, "the overworld ready or a battle", s =>
            {
                if (s.Screen is not (GameScreen.Transitioning or GameScreen.FieldTask or GameScreen.OtherApp) || stopAt?.Invoke(s) == true)
                {
                    return true;
                }
                locked ??= Stopwatch.StartNew();
                return lockedHandOff is not null && s.Screen == GameScreen.FieldTask && locked.Elapsed >= lockedHandOff;
            }, TimeSpan.FromSeconds(10), logger, ct);
        }

        internal static string WayBack(int startX, int startY, (short X, short Y) tile)
        {
            static string Tiles(int count, string way) => $"{Math.Abs(count)} {(Math.Abs(count) == 1 ? "tile" : "tiles")} {way}";
            (int right, int down) = (startX - tile.X, startY - tile.Y);
            List<string> ways = [];
            if (right != 0) ways.Add(Tiles(right, right < 0 ? "left" : "right"));
            if (down != 0) ways.Add(Tiles(down, down < 0 ? "up" : "down"));
            return string.Join(" and ", ways);
        }

        private string GetSpinMacro(Direction facing)
        {
            if (cachedMacros.ContainsKey(facing))
            {
                return cachedMacros[facing];
            }
            else
            {
                // Bounded by the queue length: a facing outside 0-3, read with the field mid-load, never matches.
                for (int rotations = 0; rotations < directions.Count && facing != directions.Peek(); rotations++)
                {
                    directions.Enqueue(directions.Dequeue());
                }
                if (facing != directions.Peek())
                {
                    logger.LogInformation("[Spin] Unexpected facing value {Facing}; starting the rotation at {Start}.", facing, directions.Peek());
                }
                directions.Enqueue(directions.Dequeue());
                List<string> turns = new List<string>();

                for (int i = 0; i < 4; i++)
                {
                    Direction dir = directions.Dequeue();
                    turns.Add(MacroRegistry.Instance.GetMacro(bot.GameFlavor, "Spin" + dir));
                    directions.Enqueue(dir);
                }
                string macro = string.Join(";", turns);
                cachedMacros.Add(facing, macro);
                return macro;
            }
        }
    }
}
