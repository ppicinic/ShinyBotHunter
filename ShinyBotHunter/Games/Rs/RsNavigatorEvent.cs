using System.Diagnostics;
using System.Numerics;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.BotEvents;
using Route = ShinyBotHunter.Pathfinding.Route;
using RsScriptRead = (byte Lock, byte Depth, byte Mode, uint Native, uint Stack0);

namespace ShinyBotHunter.Games.Rs
{
    // Readings: rs-navigation-and-training.md, "The navigator: the walk and the nurse, read frame by frame". The walk
    // sends the segments' d-pad and B holds only, never a press of A or B.
    public class RsNavigatorEvent : AbstractBotEvent<GameState>
    {
        private readonly PokemonStateReader pokemonStateReader;
        private readonly ILogger<RsNavigatorEvent> logger;

        public RsNavigatorEvent(PokemonStateReader pokemonStateReader, ILogger<RsNavigatorEvent> logger)
        {
            this.pokemonStateReader = pokemonStateReader;
            this.logger = logger;
        }

        // A segment not ended this long after its macro was sent stops the walk.
        internal TimeSpan SegmentStale { get; init; } = TimeSpan.FromSeconds(20);

        // A nurse read unchanged but for its frame this long stops; the heal holds it for 161 frames with one Pokémon,
        // longer with more.
        internal TimeSpan NurseStale { get; init; } = TimeSpan.FromSeconds(10);

        // The tile two below the nurse, the same in every Pokémon Center 1F by the data (read in Oldale's only).
        private const int CounterX = 7;
        private const int CounterY = 4;
        private const string CenterSuffix = "_PokemonCenter_1F";

        // gMain.inBattle is bit 1 of its byte (RsStateReader).
        private const byte InBattleBit = 0x02;

        // A tile at elevation 15 takes any elevation; the search starts a player on one at 0.
        private const byte AnyElevation = 15;

        // The nurse's gates: the facing is PlayerFacing's low nibble; the window waits for a button at 8 (5, 9 decomp
        // only); Yes/No takes A once data[2] is 5 (an A at 1 was dropped); the script's wait is status 0, mode 2.
        private const int FacingUp = 2;
        private static readonly int[] FieldButtonWaits = [5, 8, 9];
        private const int YesNoReady = 5;
        private const byte ScriptRunning = 0;
        private const byte NoScript = 2;
        private const byte NativeMode = 2;

        // struct Task (include/task.h): func u32 at + 0, isActive u8 at + 4, s16 data[16] at + 8, so data[2] at + 0x0C;
        // 16 tasks of 0x28. Decomp only.
        private const int TaskSize = 0x28;
        private const int TaskCount = 16;
        private const int TaskIsActive = 4;
        private const int TaskYesNoCounter = 0x0C;

        private const int RepelPressAttempts = 3;
        private const string PressA = "T.A;W.20";

        // Callback 1 at 0 is a transition, never free: after every warp it reads 0 with the lock 0 for 4 to 7 frames.
        // Running state and tile transition (gPlayerAvatar + 2, + 3): 0 and 0 at rest, 2 and 1 through a step.
        private readonly record struct WalkRead(byte Lock, uint Callback1, bool InBattle, uint Frame, int Map, int X, int Y, byte Running, byte TileTransition)
        {
            public bool Battle => Callback1 != 0 && InBattle;

            public bool Locked => Callback1 != 0 && !InBattle && Lock != 0;

            public bool Free => Callback1 != 0 && !InBattle && Lock == 0;

            public bool On(int map, int x, int y) => Map == map && X == x && Y == y;

            public override string ToString() =>
                $"(f {Frame}: map {Map >> 8}.{Map & 0xFF} ({X}, {Y}), lock {Lock}, callback 1 0x{Callback1:X8}, battle bit {(InBattle ? 1 : 0)}, running state {Running}, tile transition {TileTransition})";
        }

        // YesNo is the Yes/No task's data[2], null when that task is not active.
        private readonly record struct NurseRead(byte Lock, uint Callback1, ushort Window, byte Status, byte Mode, uint Native,
            short? YesNo, uint Frame, byte Facing, byte TileTransition)
        {
            // Tile transition 0 is also read through a turn in place, which is why the talk's gate adds the facing.
            public bool AtRest => Callback1 != 0 && Lock == 0 && TileTransition == 0;

            public bool FacesUp => (Facing & 0x0F) == FacingUp;

            public bool AtPageBreak => Lock != 0 && FieldButtonWaits.Contains(Window);

            // Equal but for the frame, so a nurse wait's stale counts a read that only moved the frame as unchanged.
            public bool Equals(NurseRead other) => Unframed == other.Unframed;

            public override int GetHashCode() => Unframed.GetHashCode();

            private (byte, uint, ushort, byte, byte, uint, short?, byte, byte) Unframed =>
                (Lock, Callback1, Window, Status, Mode, Native, YesNo, Facing, TileTransition);

            public override string ToString() =>
                $"(f {Frame}: lock {Lock}, callback 1 0x{Callback1:X8}, window {Window}, status {Status}, mode {Mode}, native 0x{Native:X8}, "
                + $"yes/no {(YesNo is { } counter ? counter.ToString() : "none")}, facing 0x{Facing:X2}, tile transition {TileTransition})";
        }

        public override async Task<GameState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            await RunAsync(state, cancellationToken);
            return state;
        }

        internal Task<string?> RunAsync(GameState state, CancellationToken ct) => state.State.Peek() switch
        {
            EventState.GoToPokemonCenter => WalkToAsync(state, true, ct),
            EventState.ReturnToStart => WalkToAsync(state, false, ct),
            EventState.HealAtPokemonCenter => HealAsync(state, ct),
            EventState other => throw new InvalidOperationException($"RsNavigatorEvent does not serve {other}."),
        };

        // A battle or a lock pushes BattleStart over the state, which plans afresh when it is on top again.
        private async Task<string?> WalkToAsync(GameState state, bool toCenter, CancellationToken ct)
        {
            IBot bot = state.Bot;
            RsSession session = new(bot);
            RsPointerService addresses = session.Addresses;
            MapService maps = bot.Profile.Maps!;

            try
            {
                await Overworld.WaitForReadyAsync(bot.State, logger, ct);
            }
            catch (GameStateTimeoutException ex)
            {
                return Stop(state, ex.Message, null, logger);
            }

            // The flags and variables once per plan; nothing about a route is kept between entries.
            WalkRead at = await ReadAsync(bot, addresses, ct);
            Stopwatch watch = Stopwatch.StartNew();
            (byte[] flags, byte[] vars) = await session.ReadScriptStateAsync(ct);
            long scriptMs = watch.ElapsedMilliseconds;
            byte tileElevation = maps.GetMap(at.Map, true).ElevationAt(at.Y, at.X);
            int elevation = tileElevation == AnyElevation ? 0 : tileElevation;
            Func<int, int, int, bool> isGoal = toCenter
                ? (map, x, y) => x == CounterX && y == CounterY && maps.GetMapLookup(map).InternalName.EndsWith(CenterSuffix)
                : (map, x, y) => map == state.StartMapId && x == state.StartX && y == state.StartY;
            watch.Restart();
            Route? route = new RouteSearch(maps, addresses.RunWatchX, addresses.RunWatchY, ":" + MacroRegistry.Instance.GetMacro(GameFlavor.RS, "RunHold"))
                .Find(at.Map, at.X, at.Y, elevation, isGoal, flags, vars, new Capability());
            long searchMs = watch.ElapsedMilliseconds;
            if (route is null)
            {
                return Stop(state, toCenter
                    ? $"No route to a Pokémon Center on foot from {Tile(maps, at.Map, at.X, at.Y)}."
                    : $"No route back to the start tile {Tile(maps, state.StartMapId, state.StartX, state.StartY)} from {Tile(maps, at.Map, at.X, at.Y)}.", at, logger);
            }

            (int Map, int X, int Y) goal = route.Steps.Count == 0 ? (at.Map, at.X, at.Y) : (route.Steps[^1].Map, route.Steps[^1].X, route.Steps[^1].Y);
            string crossed = route.LiveTriggers.Count == 0 ? "none" : string.Join(", ", route.LiveTriggers.Select(t => Tile(maps, t.Map, t.X, t.Y)));
            logger.LogInformation("[Navigator] plan to {Goal} from {From} elevation {Elevation}: "
                + "cost {Cost}, {Steps} steps, {Segments} segments, {Flags} flags set, "
                + "live triggers crossed: {Crossed}; script state {ScriptMs} ms, search {SearchMs} ms",
                Tile(maps, goal.Map, goal.X, goal.Y), Tile(maps, at.Map, at.X, at.Y), elevation, route.Cost, route.Steps.Count, route.Segments.Count,
                flags.Sum(b => BitOperations.PopCount(b)), crossed, scriptMs, searchMs);

            (bool arrived, string? stopped) = route.Segments.Count == 0 ? (true, null) : await WalkAsync(state, maps, addresses, route, at, ct);
            if (!arrived)
            {
                return stopped;
            }
            if (toCenter)
            {
                state.SwapState(EventState.HealAtPokemonCenter);
            }
            else
            {
                OrchestratorEvent.FinishReturn(state, route.Segments.Count == 0 ? "already at start" : "arrived back at start", logger);
            }
            return null;
        }

        // The tile reads 8 or 16 frames before its step ends: the next macro takes the step over, but after the last
        // one a direction held as a step ends is a walk, so it ends only once running state and tile transition read 0.
        private async Task<(bool Arrived, string? Stopped)> WalkAsync(GameState state, MapService maps, RsPointerService addresses, Route route, WalkRead at, CancellationToken ct)
        {
            IBot bot = state.Bot;
            TimeSpan handOff = bot.Profile.SeekLockHandOff!.Value;
            uint walkStart = at.Frame;
            int count = route.Segments.Count;
            Task macroEnded = Task.CompletedTask;
            for (int i = 0; i < count; i++)
            {
                (string macro, int map, int x, int y) = route.Segments[i];
                bool last = i == count - 1;
                string segment = $"[Navigator] segment {i + 1}/{count}:";
                logger.LogInformation("{Segment} {Macro} to {Tile}", segment, macro, Tile(maps, map, x, y));
                uint sent = at.Frame;
                WalkRead? lockedFrom = null;
                Stopwatch locked = new();
                bool handedOff = false, onTile = false;
                (bool ended, at) = await GameStateWait.WalkAsync(bot, macro, m =>
                {
                    macroEnded = m;
                    return GameStateWait.TryUntilAsync(() => ReadAsync(bot, addresses, ct), r =>
                    {
                        if (r.Battle)
                        {
                            return true;
                        }
                        if (!r.Locked)
                        {
                            lockedFrom = null;
                        }
                        else if (lockedFrom is not { } from || !r.On(from.Map, from.X, from.Y))
                        {
                            lockedFrom = r;
                            locked.Restart();
                        }
                        else if (locked.Elapsed >= handOff)
                        {
                            return handedOff = true;
                        }
                        onTile = macroEnded.IsCompleted && r.Free && r.On(map, x, y);
                        return onTile && (!last || (r.Running == 0 && r.TileTransition == 0));
                    }, null, null, ct, deadline: SegmentStale);
                }, ct);
                if (at.Battle)
                {
                    logger.LogInformation("{Segment} battle bit on {Tile} after {Frames} frames; planning again after the battle", segment, Tile(maps, at.Map, at.X, at.Y), at.Frame - sent);
                    await ClearAsync(bot, macroEnded);
                    state.State.Push(EventState.BattleStart);
                    return (false, null);
                }
                if (handedOff)
                {
                    logger.LogInformation("{Segment} field locked {Frames} frames on {Tile} with no battle; handing the lock to the battle event", segment, at.Frame - lockedFrom!.Value.Frame, Tile(maps, at.Map, at.X, at.Y));
                    await ClearAsync(bot, macroEnded);
                    state.State.Push(EventState.BattleStart);
                    return (false, null);
                }
                if (!ended)
                {
                    await ClearAsync(bot, macroEnded);
                    return (false, Stop(state, onTile
                        ? $"The last step to {Tile(maps, map, x, y)} did not end (running state {at.Running}, tile transition {at.TileTransition})."
                        : $"Stuck walking to {Tile(maps, map, x, y)}.", at, logger));
                }
                logger.LogInformation("{Segment} on {Tile} after {Frames} frames", segment, Tile(maps, map, x, y), at.Frame - sent);
            }
            // The last segment's hold keeps B down until the macro is cleared.
            await ClearAsync(bot, macroEnded);
            logger.LogInformation("[Navigator] arrived on {Tile}: {Count} segments, {Frames} frames", Tile(maps, at.Map, at.X, at.Y), count, at.Frame - walkStart);
            return (true, null);
        }

        // Each press is sent once on its gate and confirmed by the value it changes, with no retry: every gate is the
        // value on which the game takes the press, and the one dropped A seen (Yes/No at data[2] 1) is one it excludes.
        private async Task<string?> HealAsync(GameState state, CancellationToken ct)
        {
            IBot bot = state.Bot;
            RsPointerService addresses = new RsSession(bot).Addresses;
            NurseRead at = await ReadNurseAsync(bot, addresses, ct);
            uint start = at.Frame;
            string waitingFor = "the player at rest on the counter tile";
            bool spun = false, talked = false, yes = false, last = false;
            int presses = 0;
            (string Macro, string Confirming, Func<NurseRead, bool> Confirmed)? Choose(NurseRead r)
            {
                if (!talked && r.AtRest && r.FacesUp)
                {
                    talked = true;
                    return ("FieldAdvance", "the field locked after the talk", n => n.Lock != 0);
                }
                if (!talked && r.AtRest && !spun)
                {
                    spun = true;
                    return ("SpinUp", "the facing up after SpinUp", n => n.FacesUp);
                }
                if (talked && r.AtPageBreak)
                {
                    ushort window = r.Window;
                    return ("FieldAdvance", $"the window leaving {window}", n => n.Window != window);
                }
                if (talked && !yes && r.YesNo == YesNoReady)
                {
                    yes = true;
                    return ("FieldAdvance", "the Yes/No task gone after Yes", n => n.YesNo is null);
                }
                // The native alone is stale after any script ends: only after the Yes, and with status 0 and mode 2.
                if (yes && r.Status == ScriptRunning && r.Mode == NativeMode && r.Native == addresses.WaitForAorBPress)
                {
                    last = true;
                    return ("FieldAdvance", "the lock 0 and status 2 after the last line", n => n.Lock == 0 && n.Status == NoScript);
                }
                return null;
            }
            Task<NurseRead> Read() => ReadNurseAsync(bot, addresses, ct);
            while (true)
            {
                var press = Choose(at);
                if (press is null)
                {
                    (bool open, at) = await GameStateWait.TryUntilAsync(Read, r => (press = Choose(r)) is not null, NurseStale, null, ct);
                    if (!open)
                    {
                        return Stop(state, $"Waited for {waitingFor}; the game state stayed {at}.", null, logger);
                    }
                }
                var p = press!.Value;
                NurseRead pressedOn = at;
                (bool taken, at) = await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(GameFlavor.RS, p.Macro),
                    () => GameStateWait.TryUntilAsync(Read, p.Confirmed, NurseStale, null, ct), ct);
                presses++;
                if (!taken)
                {
                    return Stop(state, $"Waited for {p.Confirming}; the game state stayed {at}.", null, logger);
                }
                logger.LogInformation("[Navigator] nurse: {Macro} at {PressedOn}, confirmed by {At} after {Frames} frames", p.Macro, pressedOn, at, at.Frame - pressedOn.Frame);
                if (last)
                {
                    break;
                }
                waitingFor = yes ? "a page break or the script's last button wait"
                    : talked ? "a page break or the Yes/No with its counter at 5"
                    : "the player at rest on the counter tile facing up";
            }
            logger.LogInformation("[Navigator] nurse: {Presses} presses, {Frames} frames", presses, at.Frame - start);

            PokemonState party = await pokemonStateReader.GetPartyState(bot);
            PokemonData[] members = party.PartyPokemon.Take(party.PartySize).Select(p => p!).ToArray();
            PokemonData[] hurt = members.Where(p => p.HP != p.MaxHP).ToArray();
            if (hurt.Length > 0)
            {
                return Stop(state, $"The party's HP was not full after the nurse: {string.Join(", ", hurt.Select(Hp))}.", null, logger);
            }
            logger.LogInformation("[Navigator] nurse: party HP {Party} (full)", string.Join(", ", members.Select(Hp)));
            state.SwapState(EventState.ReturnToStart);
            return null;
        }

        private static string Hp(PokemonData pokemon) => $"{pokemon.Name} {pokemon.HP}/{pokemon.MaxHP}";

        private static async Task<NurseRead> ReadNurseAsync(IBot bot, RsPointerService addresses, CancellationToken ct)
        {
            int[] direct = [];
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(
            [
                new(addresses.FieldControlsLock, direct, 1),
                new(addresses.Callback1, direct, 4),
                new(addresses.FieldMessageWindowState, direct, 2),
                new(addresses.ScriptContextStatus, direct, 1),
                new(addresses.ScriptContextMode, direct, 1),
                new(addresses.ScriptNative, direct, 4),
                new(addresses.Tasks, direct, TaskSize * TaskCount),
                new(addresses.VBlankCounter, direct, 4),
                new(addresses.PlayerFacing, direct, 1),
                new(addresses.PlayerTileTransition, direct, 1),
            ], ct: ct);
            byte[] tasks = read[6].Bytes;
            short? yesNo = null;
            for (int task = 0; task < tasks.Length; task += TaskSize)
            {
                if (tasks[task + TaskIsActive] != 0 && BitConverter.ToUInt32(tasks, task) == addresses.TaskHandleYesNoInput)
                {
                    yesNo = BitConverter.ToInt16(tasks, task + TaskYesNoCounter);
                    break;
                }
            }
            return new NurseRead(read[0].Bytes[0], BitConverter.ToUInt32(read[1].Bytes, 0), BitConverter.ToUInt16(read[2].Bytes, 0),
                read[3].Bytes[0], read[4].Bytes[0], BitConverter.ToUInt32(read[5].Bytes, 0), yesNo,
                BitConverter.ToUInt32(read[7].Bytes, 0), read[8].Bytes[0], read[9].Bytes[0]);
        }

        private static async Task<WalkRead> ReadAsync(IBot bot, RsPointerService addresses, CancellationToken ct)
        {
            int[] direct = [];
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(
            [
                new(addresses.FieldControlsLock, direct, 1),
                new(addresses.Callback1, direct, 4),
                new(addresses.InBattle, direct, 1),
                new(addresses.VBlankCounter, direct, 4),
                new(addresses.PlayerPosition, direct, 4),
                new(addresses.PlayerLocation, direct, 2),
                new(addresses.PlayerRunningState, direct, 2),
            ], ct: ct);
            return new WalkRead(read[0].Bytes[0], BitConverter.ToUInt32(read[1].Bytes, 0), (read[2].Bytes[0] & InBattleBit) != 0,
                BitConverter.ToUInt32(read[3].Bytes, 0), read[5].Bytes[0] * 256 + read[5].Bytes[1],
                BitConverter.ToInt16(read[4].Bytes, 0), BitConverter.ToInt16(read[4].Bytes, 2), read[6].Bytes[0], read[6].Bytes[1]);
        }

        // Clearing lets go of the held d-pad and B; the macro then ends.
        private static async Task ClearAsync(IBot bot, Task macroEnded)
        {
            bot.ClearMacro();
            await macroEnded;
        }

        private static string Tile(MapService maps, int map, int x, int y) => $"{maps.GetMapLookup(map).InternalName} ({x}, {y})";

        private static string Stop(GameState state, string sentence, WalkRead? last, ILogger logger)
        {
            logger.LogWarning("[Navigator] stopped: {Sentence}{Last}", sentence, last is null ? "" : $" {last}");
            state.SwapState(EventState.Waiting);
            return sentence;
        }

        internal static async Task<(bool Shown, string? Stop)> CloseRepelMessageAsync(IBot bot, GameSnapshot at, TimeSpan stale, TimeSpan pressConfirm, ILogger logger, CancellationToken ct)
        {
            if (at.Screen == GameScreen.FieldTask && new RsSession(bot).Addresses is { WaitForAorBPress: not null, RepelWoreOffReturn: not null } rs)
            {
                RsScriptRead script = await ReadRsScriptAsync(bot, rs, ct);
                if (IsRsRepelMessage(script, rs))
                {
                    return (true, await CloseRsRepelMessageAsync(bot, rs, stale, pressConfirm, logger, ct));
                }
                logger.LogInformation("[Run] lock handed over: not the Repel message ({Script})", Describe(script));
            }
            return (false, null);
        }

        private static async Task<RsScriptRead> ReadRsScriptAsync(IBot bot, RsPointerService rs, CancellationToken ct)
        {
            ChainBlockResult[] blocks = await bot.ReadChainBlocksAsync([new(rs.FieldControlsLock, [], 1), new(rs.ScriptContext, [], 16)], ct: ct);
            byte[] context = blocks[1].Bytes;
            return (blocks[0].Bytes[0], context[0], context[1], BitConverter.ToUInt32(context, 4), BitConverter.ToUInt32(context, 0xC));
        }

        private static bool IsRsRepelMessage(RsScriptRead s, RsPointerService rs) => s.Depth == 1 && s.Stack0 == rs.RepelWoreOffReturn;

        private static string Describe(RsScriptRead s) => $"lock {s.Lock}, mode {s.Mode}, native 0x{s.Native:X8}, depth {s.Depth}, stack[0] 0x{s.Stack0:X8}";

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
                (closed, last) = await GameStateWait.PressThenAsync(bot, PressA,
                    () => GameStateWait.TryUntilAsync(() => ReadRsScriptAsync(bot, rs, ct), s => s.Lock == 0, pressConfirm, null, ct), ct);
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
    }
}
