using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Games.Hgss
{
    // Holds no state between cycles; the return macros are cached on GameState.EncounterMacros.
    public class HgssHeadbuttEncounterEvent : AbstractBotEvent<bool>
    {
        // A script has to start within 3 s of the A.
        private static readonly TimeSpan PressConfirm = TimeSpan.FromSeconds(1);
        private const int StartAttempts = 3;
        private const int CloseAttempts = 20;
        private static readonly TimeSpan ScriptStale = TimeSpan.FromSeconds(20);
        // The return macro is one step and a turn, well under a second. A blocked step holds the direction forever, so
        // the macro is cleared once nothing has changed for this long.
        private static readonly TimeSpan ReturnStale = TimeSpan.FromSeconds(3);

        private const string PressA = "T.A;W.20";
        private const string PressB = "T.B;W.20";

        private const string NothingInFront = "Nothing in front of you starts a script; stand facing a headbutt tree.";
        private const string NoPokemon = "The tree in front of you gave no Pokémon. It may give none for your trainer ID, or a Repel is active.";

        private readonly IBot bot;
        private readonly HgssPointerService addresses;
        private readonly ILogger<HgssHeadbuttEncounterEvent> logger;

        public HgssHeadbuttEncounterEvent(IBot bot, ILogger<HgssHeadbuttEncounterEvent> logger)
        {
            this.bot = bot;
            this.addresses = new HgssSession(bot).Addresses;
            this.logger = logger;
        }

        public override async Task<bool> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            string? park = await RunCycleAsync(state, bot, addresses, logger, cancellationToken);
            return park is null;
        }

        internal static bool LeftTheScript(GameSnapshot s) => s.Screen is not (GameScreen.Transitioning or GameScreen.FieldTask or GameScreen.OtherApp);

        // Null when a battle started, otherwise the reason the event parked in Waiting.
        internal static async Task<string?> RunCycleAsync(
            GameState state, IBot bot, HgssPointerService addresses, ILogger logger, CancellationToken ct)
        {
            IGameStateReader game = bot.State;
            IOverworldReader overworld = bot.Overworld;
            try
            {
                (string returned, string? stop) = await ReturnToTreeAsync(state, bot, addresses, logger, ct);
                if (stop is not null)
                {
                    return Park(state, stop, logger);
                }

                (short X, short Y) tile = await overworld.GetPositionAsync(ct);
                var (matched, last, presses) = await GameStateWait.TryPressUntilAsync(bot, PressA,
                    async () => (Snapshot: await game.ReadAsync(ct), Tile: await overworld.GetPositionAsync(ct)),
                    r => r.Snapshot.Screen == GameScreen.FieldTask && r.Snapshot.TaskFunction == addresses.RunScriptsTask, PressConfirm, StartAttempts, ct,
                    dropped: r => r.Snapshot.Screen == GameScreen.FieldFree && r.Tile == tile);
                if (!matched)
                {
                    return Park(state, NothingInFront, logger);
                }
                GameSnapshot started = last.Snapshot;
                if (started.Script != addresses.HeadbuttScript)
                {
                    await GameStateWait.PressUntilAsync(bot, game, PressB, "the other script to close",
                        s => s.Screen == GameScreen.FieldFree, PressConfirm, CloseAttempts, ct);
                    return Park(state, $"The thing in front of you is not a headbutt tree (script {started.Script}).", logger);
                }

                GameSnapshot end = await HgssNavigatorEvent.PressThroughScriptAsync(bot, addresses, "the headbutt script", ScriptStale, logger, ct, LeftTheScript);
                bool battle = end.Screen != GameScreen.FieldFree;
                logger.LogInformation("[Headbutt] start=script {Script} presses={Presses} end={End} return={Return}", started.Script, presses, battle ? "battle" : "nothing", returned);
                if (battle)
                {
                    state.State.Pop();
                    state.State.Push(EventState.BattleStart);
                    return null;
                }

                // The swap happens on a tree with no Pokémon too, so the player is put back before the park.
                (_, string? stopAfter) = await ReturnToTreeAsync(state, bot, addresses, logger, ct);
                return Park(state, stopAfter ?? NoPokemon, logger);
            }
            catch (GameStateTimeoutException ex)
            {
                return Park(state, ex.Message, logger);
            }
        }

        // Stop is set, with the position, when the player is not one step from the start or two macros missed.
        internal static async Task<(string Result, string? Stop)> ReturnToTreeAsync(
            GameState state, IBot bot, HgssPointerService addresses, ILogger logger, CancellationToken ct)
        {
            IGameStateReader game = bot.State;
            IOverworldReader overworld = bot.Overworld;
            await Overworld.WaitForReadyAsync(game, logger, ct);
            (int x, int y, Direction facing) = await ReadPositionAsync(overworld, ct);
            if (AtStart(state, x, y, facing))
            {
                return ("none", null);
            }
            // A swap only lands on a tile beside the start (headbutt.md, "The swap").
            if (Math.Abs(x - state.StartX) + Math.Abs(y - state.StartY) > 1)
            {
                return ("", $"The player is at ({x}, {y}) facing {facing}, more than one step from the start tile ({state.StartX}, {state.StartY}); that is not a swap.");
            }

            string key = Key(x, y, facing);
            string result = "cached";
            if (!state.EncounterMacros.TryGetValue(key, out string? macro))
            {
                macro = BuildReturn(state, addresses, x, y);
                state.EncounterMacros[key] = macro;
                result = $"built from ({x},{y},{facing})";
            }
            await RunReturnMacroAsync(bot, macro, logger, ct);
            await Overworld.WaitForReadyAsync(game, logger, ct);
            (x, y, facing) = await ReadPositionAsync(overworld, ct);
            if (AtStart(state, x, y, facing))
            {
                return (result, null);
            }

            logger.LogInformation("[Headbutt] Cache miss at ({X}, {Y}, {Facing}); rebuilt", x, y, facing);
            macro = BuildReturn(state, addresses, x, y);
            state.EncounterMacros[Key(x, y, facing)] = macro;
            string rebuilt = $"rebuilt from ({x},{y},{facing})";
            await RunReturnMacroAsync(bot, macro, logger, ct);
            await Overworld.WaitForReadyAsync(game, logger, ct);
            (x, y, facing) = await ReadPositionAsync(overworld, ct);
            if (AtStart(state, x, y, facing))
            {
                return (rebuilt, null);
            }
            return (rebuilt, $"The return to the tree missed twice; the player is at ({x}, {y}) facing {facing}, not ({state.StartX}, {state.StartY}) facing {state.StartFacing}.");
        }

        // On the stale the macro is cleared and waited out, and the caller's position check counts it as a miss.
        private static async Task RunReturnMacroAsync(IBot bot, string macro, ILogger logger, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Task macroTask = Task.CompletedTask;
            Task watch = Task.CompletedTask;
            Task first = await GameStateWait.WalkAsync(bot, macro, m =>
            {
                macroTask = m;
                watch = GameStateWait.UntilAsync(bot.State, "the return macro to end", _ => false, ReturnStale, logger, cts.Token);
                return Task.WhenAny(m, watch);
            }, ct);
            ct.ThrowIfCancellationRequested();
            cts.Cancel();
            if (ReferenceEquals(first, watch))
            {
                bot.ClearMacro();
                await macroTask;
                try
                {
                    await watch;
                }
                catch (GameStateTimeoutException ex)
                {
                    logger.LogWarning(ex, "[Headbutt] cleared the return macro");
                }
                return;
            }
            await macroTask;
        }

        private static async Task<(int X, int Y, Direction Facing)> ReadPositionAsync(IOverworldReader overworld, CancellationToken ct)
        {
            (short x, short y) = await overworld.GetPositionAsync(ct);
            return (x, y, await overworld.GetFacingAsync(ct));
        }

        private static bool AtStart(GameState state, int x, int y, Direction facing)
            => x == state.StartX && y == state.StartY && facing == state.StartFacing;

        private static string Key(int x, int y, Direction facing) => $"Headbutt:{x},{y},{facing}";

        // One step per axis that differs, then a press toward the tree, which the tree blocks so it only turns.
        private static string BuildReturn(GameState state, HgssPointerService addresses, int x, int y)
        {
            List<string> steps = [];
            if (x != state.StartX)
            {
                steps.Add($"M.{(state.StartX > x ? "Right" : "Left")}.{state.StartX}.{addresses.TrainerX}");
            }
            if (y != state.StartY)
            {
                steps.Add($"M.{(state.StartY > y ? "Down" : "Up")}.{state.StartY}.{addresses.TrainerY}");
            }
            steps.Add($"W.8;H.{state.StartFacing}.3;W.10");
            return string.Join(";", steps);
        }

        private static string Park(GameState state, string reason, ILogger logger)
        {
            logger.LogWarning("[Headbutt] {Reason}", reason);
            state.SwapState(EventState.Waiting);
            return reason;
        }
    }
}
