using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Games.Dppt
{
    public class DpptNavigatorEvent : AbstractBotEvent<GameState>
    {
        private const ushort LowHalfAtRest = 0x8000;
        private const int CounterX = 8;
        private const int CounterY = 6;
        private static readonly TimeSpan ReadyStale = TimeSpan.FromSeconds(10);

        private readonly Func<string, Task> notifyStop;
        private readonly DpptPointerService addresses;
        private readonly ILogger<DpptNavigatorEvent> logger;

        public DpptNavigatorEvent(Func<string, Task> notifyStop, DpptPointerService addresses, ILogger<DpptNavigatorEvent> logger)
        {
            this.notifyStop = notifyStop;
            this.addresses = addresses;
            this.logger = logger;
        }

        internal TimeSpan Stale { get; init; } = TimeSpan.FromSeconds(20);

        private sealed record Leg(int Map, int X, int Y, Direction Arrow, int ToMap, int ToX, int ToY);

        private readonly record struct WalkRead(bool MacroEnded, int PositionX, int PositionY, GameSnapshot Game)
        {
            public bool AtRest => (ushort)PositionX == LowHalfAtRest && (ushort)PositionY == LowHalfAtRest;

            public bool Battle => Game.Screen is GameScreen.BattleStarting or GameScreen.BattleMenu;
        }

        public override async Task<GameState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            MapService maps = state.Bot.Profile.Maps!;
            GameSnapshot ready;
            try
            {
                ready = await GameStateWait.UntilAsync(state.Bot.State, "the overworld ready", s => s.Screen == GameScreen.FieldFree || StopsTheWalk(s), ReadyStale, logger, cancellationToken);
                if (DpptFieldScript.IsPoisonMessage(ready))
                {
                    ready = await DpptFieldScript.PressThroughAsync(state.Bot, addresses, "the poison message", Stale, logger, cancellationToken);
                }
            }
            catch (GameStateTimeoutException ex)
            {
                await StopAsync(state, $"The player cannot walk yet: {Seen(maps, ex.Last)}. A menu or a message is probably open: close it, then press Resume.", $"{ex.Last}, on {InternalName(maps, ex.Last)}, field task 0x{ex.Last.TaskFunction ?? 0:X8}");
                return state;
            }

            (int map, int x, int y) = ready.Tile!.Value;
            if (DpptFieldScript.IsTrainerChallenge(ready, addresses))
            {
                state.StoppedForTrainer = true;
                await StopAsync(state, $"A trainer challenged the player on {Tile(maps, map, x, y)}. Finish the battle by hand, then press Resume.", $"{ready}, on {InternalName(maps, ready)}");
                return state;
            }
            if (state.State.Peek() == EventState.HealAtPokemonCenter)
            {
                await HealAsync(state, ready, cancellationToken);
                return state;
            }
            bool toHeal = state.State.Peek() == EventState.GoToPokemonCenter;
            if (!toHeal && (maps.GetMapLookup(map).BotMapId, x, y) == (maps.GetMapLookup(state.StartMapId).BotMapId, state.StartX, state.StartY))
            {
                OrchestratorEvent.FinishReturn(state, "already at start", logger);
                return state;
            }
            PathfindingService pathfinding = state.Bot.Profile.Pathfinding!;
            List<NodePoint>? route = (toHeal
                ? await pathfinding.FindClosestPokemonCenter(map, x, y, new Capability(), (byte)Direction.None)
                : await pathfinding.FindNodePath(map, x, y, state.StartMapId, state.StartX, state.StartY, new Capability(), (byte)Direction.None))?.ToList();
            if (route is null && toHeal)
            {
                state.SwapState(EventState.DecideOverworldAction);
                await StopAsync(state, $"No way on foot from {Tile(maps, map, x, y)} to a Pokémon Center is known. Heal by hand and walk back to the hunting spot, or walk into any Pokémon Center, then press Resume.", $"{ready}, on {InternalName(maps, ready)}");
                return state;
            }
            string goal = toHeal ? Tile(maps, route![^1].Node.MapId, CounterX, CounterY) : Tile(maps, state.StartMapId, state.StartX, state.StartY);
            if (route is null)
            {
                await StopAsync(state, $"No way on foot from {Tile(maps, map, x, y)} to {goal} is known. Walk the player to the hunting spot by hand, then press Resume.", $"{ready}, on {InternalName(maps, ready)}");
                return state;
            }
            if (toHeal)
            {
                route.Add(new() { Node = new() { MapId = route[^1].Node.MapId, X = CounterX, Y = CounterY } });
            }

            (bool battle, bool script, (string Reason, string Read)? stop) = await WalkAsync(state.Bot, Legs(maps, route), (x, y), goal, cancellationToken);
            if (stop is { } stuck)
            {
                await StopAsync(state, stuck.Reason, stuck.Read);
            }
            else if (battle)
            {
                state.State.Push(EventState.BattleStart);
            }
            else if (toHeal && !script)
            {
                state.SwapState(EventState.HealAtPokemonCenter);
            }
            else if (!script)
            {
                OrchestratorEvent.FinishReturn(state, "arrived back at start", logger);
            }
            return state;
        }

        private bool StopsTheWalk(GameSnapshot game) => DpptFieldScript.IsPoisonMessage(game) || DpptFieldScript.IsTrainerChallenge(game, addresses);

        private async Task HealAsync(GameState state, GameSnapshot ready, CancellationToken ct)
        {
            IBot bot = state.Bot;
            try
            {
                Direction facing = await bot.Overworld.GetFacingAsync(ct);
                if (facing != Direction.Up)
                {
                    (bool turned, _, _) = await GameStateWait.TryPressUntilAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, "SpinUp"), () => bot.Overworld.GetFacingAsync(ct),
                        f => f == Direction.Up, DpptFieldScript.PressConfirm, DpptFieldScript.PressAttempts, ct, dropped: f => f == facing);
                    if (!turned)
                    {
                        throw new GameStateTimeoutException("the player to face the nurse", ready);
                    }
                }
                await GameStateWait.PressUntilAsync(bot, bot.State, DpptFieldScript.PressA, "the nurse's script to start", s => s.TaskFunction == addresses.ScriptTask,
                    DpptFieldScript.PressConfirm, DpptFieldScript.PressAttempts, ct, dropped: s => s.Screen == GameScreen.FieldFree);
                await DpptFieldScript.PressThroughAsync(bot, addresses, "the nurse's script", Stale, logger, ct);
                state.SwapState(EventState.ReturnToStart);
            }
            catch (GameStateTimeoutException ex)
            {
                MapService maps = bot.Profile.Maps!;
                await StopAsync(state, $"The nurse did not heal the party: {Seen(maps, ex.Last)}. Close what is open, then press Resume.", $"{ex.Message}, on {InternalName(maps, ex.Last)}");
            }
        }

        private static List<Leg> Legs(MapService maps, List<NodePoint> route)
        {
            List<Leg> legs = [];
            foreach ((Node from, Node to) in route.Zip(route.Skip(1), (from, to) => (from.Node, to.Node)))
            {
                if (from.MapId == to.MapId)
                {
                    continue;
                }
                MapWarp warp = maps.GetMap(from.MapId, true).Events.Warps.Single(w => (w.Map, w.ToX, w.ToY) == (to.MapId, to.X, to.Y));
                legs.Add(new(from.MapId, warp.X, warp.Y, warp.Arrow, to.MapId, to.X, to.Y));
            }
            Node goal = route[^1].Node;
            legs.Add(new(goal.MapId, goal.X, goal.Y, Direction.None, goal.MapId, goal.X, goal.Y));
            return legs;
        }

        // B stays held from one leg's macro to the next; the clear lets go of it and of a direction still held.
        private async Task<(bool Battle, bool Script, (string Reason, string Read)? Stop)> WalkAsync(IBot bot, List<Leg> legs, (int X, int Y) at, string goal, CancellationToken ct)
        {
            MapService maps = bot.Profile.Maps!;
            Task macroEnded = Task.CompletedTask;
            try
            {
                foreach (Leg leg in legs)
                {
                    string? macro = bot.Profile.Pathfinding!.PlanWalk(maps.GetGameMapIds(leg.Map)[0], at.X, at.Y, leg.X, leg.Y, new Capability(),
                        (byte)Direction.None, leg.ToMap == leg.Map ? null : leg.ToMap, arrow: leg.Arrow).Macro;
                    string expected = maps.GetGameMapIds(leg.ToMap).Count > 1 ? $"the overworld ({leg.ToX}, {leg.ToY})" : Tile(maps, leg.ToMap, leg.ToX, leg.ToY);
                    logger.LogInformation("[Navigator] walking to {Goal}, now to {Expected}, {InternalName}: {Macro}", goal, expected, maps.GetMapLookup(leg.ToMap).InternalName, macro);

                    bool Arrived(WalkRead r) => r.MacroEnded && r.AtRest && r.Game.Screen == GameScreen.FieldFree
                        && r.Game.Tile is { } tile && (maps.GetMapLookup(tile.Map).BotMapId, tile.X, tile.Y) == (leg.ToMap, leg.ToX, leg.ToY);
                    bool OnAnotherMap(WalkRead r) => r.Game.Screen == GameScreen.FieldFree
                        && r.Game.Tile is { } tile && maps.GetMapLookup(tile.Map).BotMapId is int on && on != leg.Map && on != leg.ToMap;
                    Task<(bool Ended, WalkRead Last)> Wait(Task ended)
                    {
                        macroEnded = ended;
                        return GameStateWait.TryUntilAsync(() => ReadAsync(bot, ended, ct), r => r.Battle || StopsTheWalk(r.Game) || Arrived(r) || OnAnotherMap(r), Stale, null, ct);
                    }
                    (_, WalkRead last) = macro is null ? await Wait(Task.CompletedTask) : await GameStateWait.WalkAsync(bot, macro, Wait, ct);
                    if (last.Battle)
                    {
                        logger.LogInformation("[Navigator] a battle on the way to {Expected}; the walk is planned again after it", expected);
                        return (true, false, null);
                    }
                    if (StopsTheWalk(last.Game))
                    {
                        logger.LogInformation("[Navigator] field script {Script} on the way to {Expected}; the walk is planned again after it", last.Game.Script, expected);
                        return (false, true, null);
                    }
                    if (!Arrived(last))
                    {
                        bool landedElsewhere = last.Game.Tile is { } tile && maps.GetMapLookup(tile.Map).BotMapId is int on && on != leg.Map
                            && (on, tile.X, tile.Y) != (leg.ToMap, leg.ToX, leg.ToY);
                        string reason = $"Stuck walking to {goal}: {Seen(maps, last.Game)}"
                            + (landedElsewhere ? $", and {expected} was expected." : $", and has not got any further for {Stale.TotalSeconds:0} s.")
                            + " Walk the player on by hand, then press Resume.";
                        return (false, false, (reason, $"to {expected}, macro {macro}, last read {last}, on {InternalName(maps, last.Game)}, field task 0x{last.Game.TaskFunction ?? 0:X8}"));
                    }
                    at = (leg.ToX, leg.ToY);
                }
                return (false, false, null);
            }
            finally
            {
                bot.ClearMacro();
                await macroEnded;
            }
        }

        // In this order, so that once the macro reads ended the positions and the tile are from after its end.
        private async Task<WalkRead> ReadAsync(IBot bot, Task macroEnded, CancellationToken ct)
        {
            bool ended = macroEnded.IsCompleted;
            byte[] position = await bot.ReadBytesAsync(addresses.RunWatchX, 12, ct);
            GameSnapshot game = await bot.State.ReadAsync(ct);
            return new(ended, BitConverter.ToInt32(position, 0), BitConverter.ToInt32(position, (int)(addresses.RunWatchY - addresses.RunWatchX)), game);
        }

        private static string Tile(MapService maps, int map, int x, int y) => $"{maps.GetMapLookup(map).Place} ({x}, {y})";

        private static string InternalName(MapService maps, GameSnapshot game) => game.Tile is { } tile ? maps.GetMapLookup(tile.Map).InternalName : "no map";

        private static string Seen(MapService maps, GameSnapshot game) => game.Tile is { } tile
            ? $"the player stands on {Tile(maps, tile.Map, tile.X, tile.Y)}, {(game.Screen == GameScreen.FieldFree ? "free to move" : "unable to move")}"
            : $"the game shows {game.Screen}, with no tile to read";

        private async Task StopAsync(GameState state, string reason, string read)
        {
            string sentence = $"{state.Bot.GameFileName}: the walk stopped. {reason}";
            logger.LogWarning("[Navigator] stopped: {Sentence} ({Read})", sentence, read);
            if (state.State.Peek() == EventState.HealAtPokemonCenter)
            {
                state.SwapState(EventState.GoToPokemonCenter);
            }
            state.State.Push(EventState.Waiting);
            await OrchestratorEvent.TellAsync(notifyStop, sentence, logger);
        }
    }
}
