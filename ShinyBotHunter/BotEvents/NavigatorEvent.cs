using ShinyBotHunter.Bot;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Scripts.Maps;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;
using ShinyBotHunter.Util;
using System.Diagnostics;
using System.Threading.Channels;

namespace ShinyBotHunter.BotEvents
{
    public class NavigatorEvent : AbstractBotEvent<GameState>
    {
        private readonly PokemonStateReader reader;
        private readonly Func<string, Task> notifyStop;
        private readonly ILogger<NavigatorEvent> logger;

        // How often the party is re-read while walking to catch a poison faint. Each tick costs a
        // party read plus decrypt, so this is deliberately far slower than the battle poll.
        private const int FaintPollIntervalMs = 1000;

        // Gap between a candidate poison event and the read that confirms it. The walk macro keeps
        // running through this window -- nothing is interrupted until both reads agree.
        private const int PoisonConfirmDelayMs = 250;

        // How long a party read is retried before giving up on getting a plausible one.
        private static readonly TimeSpan PartyReadWindow = TimeSpan.FromMilliseconds(750);

        // Highest HP any gen 4 pokemon can have (Blissey at level 100 is 714). Anything above this
        // means the read landed mid-rewrite.
        private const int MaxPossibleHp = 999;

        // Tile directly below the nurse's counter, where the heal dialogue is started. Every HGSS
        // pokemon center is its own map id but reuses one interior layout (internal name *PC0101),
        // so this single tile is correct in all of them -- the same reason the graph puts every
        // center's entrance node at (8,19).
        private const int PokemonCenterHealX = 8;
        private const int PokemonCenterHealY = 13;

        // How long the trainer can stay on one tile mid-walk before the segment counts as blocked.
        // Has to outlast a warp transition, which freezes the coordinates for around a second.
        private const int StallTimeoutMs = 2500;

        // Extra cost applied to a tile the bot got stuck on. Large next to a normal step (1, or 2
        // through a turn) so A* takes any reasonable detour, but finite so the tile stays usable when
        // it is the only way through.
        private const int StuckTilePenalty = 25;

        // Recovery attempts allowed on one segment before the route is abandoned. Without a cap a
        // sign that cannot be routed around would retry forever.
        private const int MaxBlockedRetries = 3;

        // A field script whose snapshot has not changed for this long parks the bot (R18).
        private static readonly TimeSpan ScriptStale = TimeSpan.FromSeconds(20);

        // A warp wait whose screen and map id have not changed for this long parks the bot (R11).
        private static readonly TimeSpan WarpStale = TimeSpan.FromSeconds(15);

        // The prompt-press values of LevelUpFlow: a press that has not landed after a second is pressed again.
        private static readonly TimeSpan ScriptPressConfirm = TimeSpan.FromMilliseconds(1000);
        private const int ScriptPressAttempts = 3;

        // The 20-frame settle means the next read already sees the press's effect.
        private const string PressA = "T.A;W.20";
        private const string PressB = "T.B;W.20";

        // Faces the nurse and talks to her. The counter above the heal tile is a wall, so Up only turns.
        private const string StartNurseScriptMacro = "T.Up;W.5;T.A";

        // How a walk macro ended.
        private enum SegmentOutcome
        {
            Completed,
            Battle,
            PoisonEvent,
            Blocked,
            Sign,
            // "Repel's effect wore off..." stopped the walk mid-segment.
            RepelMessage,
            // The macro finished with that message up.
            CompletedUnderRepelMessage,
            // A sight trainer's challenge stopped the walk (TrainerApproachScript).
            Trainer,
        }

        // std_trainer_approach: a sight trainer has seen the player. Up from the frame the step into his line begins, with no
        // free or transitioning frame before it, and at the speech's arrow until A (docs/research/milestone-builder.md,
        // "HeartGold and SoulSilver: a trainer's challenge during a navigator walk").
        private const int TrainerApproachScript = 3739;

        public NavigatorEvent(PokemonStateReader reader, ShinyAlertService alerts, ILogger<NavigatorEvent> logger) : this(reader, alerts.NotifyStopAsync, logger)
        {
        }

        // The test seam for the Discord boundary (AGENTS rule 2's exception), as RsBattleEvent.RunAsync takes notifyStop.
        internal NavigatorEvent(PokemonStateReader reader, Func<string, Task> notifyStop, ILogger<NavigatorEvent> logger)
        {
            this.reader = reader;
            this.notifyStop = notifyStop;
            this.logger = logger;
        }

        public override async Task<GameState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            EventState topState = state.State.Peek();

            try
            {
                if (topState == EventState.GoToPokemonCenter)
                    await GoToPokemonCenterAsync(state, cancellationToken);
                else if (topState == EventState.HealAtPokemonCenter)
                    await HealAtPokemonCenterAsync(state, logger, cancellationToken);
                else if (topState == EventState.ReturnToStart)
                    await ReturnToStartAsync(state, cancellationToken);
            }
            catch (GameStateTimeoutException ex)
            {
                // A stale-timeout parks the bot for the operator rather than crashing the event.
                logger.LogWarning(ex, "[Navigator] ");
                state.SwapState(EventState.Waiting);
            }

            return state;
        }

        private async Task GoToPokemonCenterAsync(GameState state, CancellationToken cancellationToken)
        {
            await WaitForOverworldReadyAsync(state.Bot, logger, cancellationToken);
            if (state.NavigationPath is null)
            {
                var mapId = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
                var (x, y) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);
                var facing = await state.Bot.Overworld.GetFacingAsync(cancellationToken);
                var nodePath = await state.Bot.Profile.Pathfinding!.FindClosestPokemonCenter(mapId, x, y, new Capability(), (byte)facing);
                if (nodePath is null)
                {
                    logger.LogWarning("[Navigator] No pokemon center found from map={MapId} ({X},{Y})", mapId, x, y);
                    state.SwapState(EventState.Complete);
                    return;
                }
                state.NavigationPath = nodePath.ToList();
                // The graph only gets us to the center's entrance node. The walk from there to the
                // counter used to be baked into the heal macro, where a poison faint left it pressing
                // buttons into the faint dialogue. As a final path segment it goes through the same
                // A* and the same faint detection as every other leg.
                state.NavigationPath.Add(BuildHealTileNode(state.NavigationPath[^1].Node.MapId));
                state.NavigationPathIndex = 0;
                logger.LogInformation("[Navigator] Path found: {Path}", string.Join(" -> ", state.NavigationPath.Select(n => $"map={n.Node.MapId}({n.Node.X},{n.Node.Y})")));
                logger.LogInformation("[Navigator] Starting from map={MapId} ({X},{Y})", mapId, x, y);
            }

            SegmentOutcome walked = await ExecuteNavigationAsync(state, cancellationToken);

            if (walked == SegmentOutcome.Battle)
            {
                state.State.Push(EventState.BattleStart);
            }
            else if (walked == SegmentOutcome.Completed)
            {
                ClearNavigation(state, "arrived at pokemon center", logger);
                state.SwapState(EventState.HealAtPokemonCenter);
            }
        }

        // Synthetic end-of-route node for the tile in front of the nurse. Only MapId/X/Y are read
        // back out during navigation, and the id follows the convention the pathfinder already uses
        // for nodes that aren't in the graph (-1 start, -2 end).
        private static NodePoint BuildHealTileNode(int pokemonCenterMapId)
        {
            return new NodePoint()
            {
                Node = new Node()
                {
                    Id = -3,
                    MapId = pokemonCenterMapId,
                    X = PokemonCenterHealX,
                    Y = PokemonCenterHealY,
                },
            };
        }

        private static async Task HealAtPokemonCenterAsync(GameState state, ILogger logger, CancellationToken cancellationToken)
        {
            // Navigation has already walked us onto the counter tile.
            logger.LogInformation("[Navigator] Healing with the script press loop");
            var addresses = (HgssPointerService)state.Bot.Addresses;
            Func<string, Task> press = Press(state.Bot, cancellationToken);
            // Retried rather than settled first: an A eaten by the last step's animation is pressed again.
            await GameStateWait.PressUntilAsync(state.Bot.State, () => press(StartNurseScriptMacro), "the nurse's script to start",
                s => s.Screen == GameScreen.FieldTask && s.TaskFunction == addresses.RunScriptsTask,
                ScriptPressConfirm, ScriptPressAttempts, cancellationToken);
            await PressThroughScriptAsync(state.Bot.State, addresses, press, "the nurse's script", ScriptStale, logger, cancellationToken);
            state.SwapState(EventState.ReturnToStart);
        }

        private static Func<string, Task> Press(IBot bot, CancellationToken cancellationToken) => async macro =>
        {
            bot.RunMacroString(macro);
            await bot.WaitForMacroAsync(cancellationToken);
        };

        /// <summary>
        /// Presses through a field script until the field is free, or until <paramref name="until"/> when given, and returns
        /// the snapshot that ended it (R18, R19): A once per arrow of the printing
        /// native's printer and at every poll in the wait-button natives, one A at the menu native (Yes), then B for
        /// every later wait, since B closes a message as well as A and cannot start a second conversation or answer a
        /// second menu. The printing native's press is confirmed by the printer leaving the arrow, or by the printer's current
        /// character not being the one the press was sent at (the next box at its own arrow), and none is sent while
        /// the text draws or no printer is read (env.printer is not slot 0: the stale-timeout then names the script
        /// and its snapshot). Nothing is pressed during movement, WaitStd, the touch menu, bytecode, child tasks or a
        /// transition. The Yes also counts as given once the heal animation task is seen, because it only runs after Yes, so an A that
        /// landed on the menu by race is never followed by another A. Throws when the snapshot has not changed for
        /// stale; the clock is not restarted by a press, so a box that never closes under presses still times out.
        /// </summary>
        internal static async Task<GameSnapshot> PressThroughScriptAsync(
            IGameStateReader game, HgssPointerService addresses, Func<string, Task> press, string waitingFor, TimeSpan stale, ILogger logger, CancellationToken ct,
            Func<GameSnapshot, bool>? until = null, string pressA = PressA, string pressB = PressB)
        {
            until ??= s => s.Screen == GameScreen.FieldFree;
            GameSnapshot? last = null;
            Stopwatch unchanged = Stopwatch.StartNew();
            bool yesGiven = false;
            while (true)
            {
                GameSnapshot snapshot = await game.ReadAsync(ct);
                if (snapshot != last)
                {
                    logger.LogInformation("[GameState] {WaitingFor}: {Snapshot}", waitingFor, snapshot);
                    last = snapshot;
                    unchanged.Restart();
                }
                if (until(snapshot))
                {
                    return snapshot;
                }
                if (unchanged.Elapsed >= stale)
                {
                    throw new GameStateTimeoutException(waitingFor, snapshot);
                }
                if (snapshot.TaskFunction == addresses.HealAnimationTask)
                {
                    yesGiven = true;
                }

                uint? native = snapshot.Native;
                bool decompOnly = native == addresses.WaitButtonOrDelayNative || native == addresses.WaitButtonOrDpadNative;
                if (native == addresses.MenuChoiceNative && !yesGiven)
                {
                    await GameStateWait.PressUntilAsync(game, () => press(GameStateWait.MenuWait + pressA), $"{waitingFor} Yes",
                        s => s.Native != addresses.MenuChoiceNative, ScriptPressConfirm, ScriptPressAttempts, ct);
                    logger.LogInformation("[Navigator] {WaitingFor}: Yes at the menu native", waitingFor);
                    yesGiven = true;
                }
                else if (native == addresses.PrintingNative)
                {
                    if (snapshot.AtTextArrow())
                    {
                        int presses = 0;
                        await GameStateWait.PressUntilAsync(game, () => { presses++; return press(yesGiven ? pressB : pressA); }, $"{waitingFor} box",
                            s => s.Native != addresses.PrintingNative || !s.AtTextArrow() || s.TextCursor != snapshot.TextCursor,
                            ScriptPressConfirm, ScriptPressAttempts, ct);
                        logger.LogInformation("[Navigator] {WaitingFor}: {Key} at native 0x{Native:X8} (printer {Printer}) after {Presses} press(es)",
                            waitingFor, yesGiven ? "T.B" : "T.A", native, snapshot.TextPrinter, presses);
                    }
                }
                else if (native == addresses.WaitButtonNative || decompOnly || native == addresses.MenuChoiceNative)
                {
                    await press(yesGiven ? pressB : pressA);
                    logger.LogInformation("[Navigator] {WaitingFor}: {Key} at native 0x{Native:X8}{DecompOnly}", waitingFor, yesGiven ? "T.B" : "T.A", native,
                        decompOnly ? " (decomp-only)" : "");
                }
                await Task.Delay(Constant.PollIntervalMs, ct);
            }
        }

        // A sign is up (FR-1): the field script runs one of the two sign natives. Read from the native alone, never from
        // the script id or time.
        internal static bool IsSign(GameSnapshot s, HgssPointerService addresses)
            => s.Screen == GameScreen.FieldTask && s.TaskFunction == addresses.RunScriptsTask
                && (s.Native == addresses.SignWaitNative || s.Native == addresses.SignPrintingNative);

        // A trainer's challenge (#604): the approach script under the script task, read from the script alone. Used only by the
        // walk's two readers; during the battle the snapshot carries no script, so it is never read as the stop going on.
        internal static bool IsTrainerChallenge(GameSnapshot s, HgssPointerService addresses)
            => s.Screen == GameScreen.FieldTask && s.TaskFunction == addresses.RunScriptsTask && s.Script == TrainerApproachScript;

        // The overworld-ready wait that also stops at a sign, at "Repel's effect wore off..." printing or waiting (FR-29), or at a
        // trainer's challenge; a warp, a poison script or a battle behaves as in Overworld.WaitForReadyAsync.
        internal static Task<GameSnapshot> WaitForFieldFreeOrSignAsync(IGameStateReader game, HgssPointerService addresses, ILogger logger, CancellationToken ct)
            => GameStateWait.UntilAsync(game, "the overworld ready",
                s => s.Screen == GameScreen.FieldFree || IsSign(s, addresses) || RunEncounterEvent.IsRepelMessage(s, addresses)
                    || IsTrainerChallenge(s, addresses),
                TimeSpan.FromSeconds(10), logger, ct);

        /// <summary>
        /// Closes a sign with B until the field is free (FR-3, rule 16). A B is sent only at the sign's wait native, or at
        /// the text sign's printing native once its printer is at the arrow, and is confirmed by that state changing; a B
        /// that is not taken is sent again, up to the attempts, then throws "the sign close". Nothing is pressed while the
        /// board slides in or the text draws; a state that never takes a key throws "the sign to take a key" after stale.
        /// </summary>
        internal static async Task CloseSignAsync(
            IGameStateReader game, HgssPointerService addresses, Func<string, Task> press, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            while (true)
            {
                GameSnapshot at = await GameStateWait.UntilAsync(game, "the sign to take a key",
                    s => s.Screen == GameScreen.FieldFree || s.Native == addresses.SignWaitNative
                        || (s.Native == addresses.SignPrintingNative && s.AtTextArrow()),
                    stale, logger, ct);
                if (at.Screen == GameScreen.FieldFree)
                {
                    logger.LogInformation("[Navigator] Sign closed: {At}", at);
                    return;
                }
                Func<GameSnapshot, bool> taken = at.Native == addresses.SignWaitNative
                    ? s => s.Native != addresses.SignWaitNative
                    : s => s.Native != addresses.SignPrintingNative || !s.AtTextArrow() || s.TextCursor != at.TextCursor;
                int presses = 0;
                GameSnapshot confirmed = await GameStateWait.PressUntilAsync(game, () => { presses++; return press(PressB); }, "the sign close",
                    taken, ScriptPressConfirm, ScriptPressAttempts, ct);
                logger.LogInformation("[Navigator] Sign: T.B at native 0x{Native:X8} after {Presses} press(es), confirmed by {Confirmed}", at.Native, presses, confirmed);
            }
        }

        private async Task ReturnToStartAsync(GameState state, CancellationToken cancellationToken)
        {
            await WaitForOverworldReadyAsync(state.Bot, logger, cancellationToken);
            if (state.NavigationPath is null)
            {
                var mapId = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
                var (x, y) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);

                // Already home -- pathfinding a zero-length route would either fail or emit an
                // empty macro, so short circuit. Common when the run ends between encounters.
                if (mapId == state.StartMapId && x == state.StartX && y == state.StartY)
                {
                    FinishReturn(state, "already at start", logger);
                    return;
                }

                var facing = await state.Bot.Overworld.GetFacingAsync(cancellationToken);
                var nodePath = await state.Bot.Profile.Pathfinding!.FindNodePath(
                    mapId, x, y,
                    state.StartMapId, state.StartX, state.StartY,
                    new Capability(), (byte)facing);
                if (nodePath is null)
                {
                    logger.LogWarning("[Navigator] No path back to start from map={MapId} ({X},{Y}) -- completing in place", mapId, x, y);
                    state.CompleteAfterReturn = false;
                    state.SwapState(EventState.Complete);
                    return;
                }
                state.NavigationPath = nodePath.ToList();
                state.NavigationPathIndex = 0;
                logger.LogInformation("[Navigator] Return path found: {Path}", string.Join(" -> ", state.NavigationPath.Select(n => $"map={n.Node.MapId}({n.Node.X},{n.Node.Y})")));
                logger.LogInformation("[Navigator] Returning to start map={StartMapId} ({StartX},{StartY}) from map={MapId} ({X},{Y})",
                    state.StartMapId, state.StartX, state.StartY, mapId, x, y);
            }

            SegmentOutcome walked = await ExecuteNavigationAsync(state, cancellationToken);

            if (walked == SegmentOutcome.Battle)
            {
                state.State.Push(EventState.BattleStart);
            }
            else if (walked == SegmentOutcome.Completed)
            {
                FinishReturn(state, "arrived back at start", logger);
            }
        }

        /// <summary>
        /// Ends a return-to-start leg. A run whose end condition is already met finishes here rather
        /// than at the point the condition was noticed, so the next event always begins from the
        /// same tile.
        /// </summary>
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

        // Single place navigation state is dropped, so the log always says which leg finished
        // and how far through the path it got.
        private static void ClearNavigation(GameState state, string reason, ILogger logger)
        {
            int segments = state.NavigationPath is null ? 0 : state.NavigationPath.Count - 1;
            logger.LogInformation("[Navigator] Clearing navigation path ({Reason}) at segment {Index}/{Segments}", reason, state.NavigationPathIndex, segments);
            state.NavigationPath = null;
            state.NavigationPathIndex = 0;
        }

        // Walks the NodePath segment by segment, running A* for each leg.
        // Returns Battle if a battle was encountered (NavigationPathIndex is left at the
        // in-progress segment so the A* can be recomputed on resume), Trainer once a trainer's
        // challenge has parked the bot, and Completed when the walk arrived or was abandoned.
        private async Task<SegmentOutcome> ExecuteNavigationAsync(GameState state, CancellationToken cancellationToken)
        {
            // Covers resuming navigation right after a mid-route battle, where the first
            // segment's position read would otherwise hit the post-battle (0,0).
            await WaitForOverworldReadyAsync(state.Bot, logger, cancellationToken);

            var path = state.NavigationPath!;

            // Party state at the start of this navigation. A field poison tick resolving mid-walk
            // puts dialogue on screen, which swallows the rest of the macro.
            var partyAtStart = await ReadPartySnapshotAsync(state.Bot, cancellationToken);

            int blockedRetries = 0;
            int retriesForSegment = state.NavigationPathIndex;

            while (state.NavigationPathIndex < path.Count - 1)
            {
                // The cap is per segment, so progress resets the budget.
                if (state.NavigationPathIndex != retriesForSegment)
                {
                    retriesForSegment = state.NavigationPathIndex;
                    blockedRetries = 0;
                }

                var toNode = path[state.NavigationPathIndex + 1].Node;

                var mapId = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
                var (x, y) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);
                var facing = await state.Bot.Overworld.GetFacingAsync(cancellationToken);

                // If the node after toNode is on a different map, toNode is a portal tile
                // (door/cave entrance). Pass the destination node's internal map id so the
                // final M. command stops the instant the warp fires and the live map id
                // becomes one of that internal map's raw game ids. This prevents the
                // infinite button hold caused by coordinates resetting on the new map.
                bool toNodeIsPortal = state.NavigationPathIndex + 2 < path.Count
                    && path[state.NavigationPathIndex + 2].Node.MapId != toNode.MapId;
                int? destBotMapId = toNodeIsPortal
                    ? path[state.NavigationPathIndex + 2].Node.MapId
                    : null;

                // When crossing a portal, the graph node may point to the spawn position
                // rather than the actual warp trigger tile. Eagerly scan adjacent tiles
                // and move toward the portal tile, prioritising the direction of travel.
                int destX = toNode.X, destY = toNode.Y;
                bool overshoot = false;
                if (toNodeIsPortal)
                {
                    var portalTile = state.Bot.Profile.Pathfinding!.GetAdjacentPortalTarget(mapId, toNode.X, toNode.Y, x, y);
                    if (portalTile.HasValue)
                    {
                        destX = portalTile.Value.X;
                        destY = portalTile.Value.Y;
                    }
                    else
                    {
                        // Building exit — no portal tile marker, so overshoot by 1 to press
                        // through the exit tile and trigger the warp.
                        overshoot = true;
                    }
                }

                logger.LogInformation("[Navigator] Segment {Index}: map={MapId} ({X},{Y}) -> ({DestX},{DestY}) portal={Portal} overshoot={Overshoot}",
                    state.NavigationPathIndex, mapId, x, y, destX, destY, toNodeIsPortal, overshoot);
                string? macro = state.Bot.Profile.Pathfinding!.Pathfind(mapId, x, y, destX, destY, new Capability(), (byte)facing, destBotMapId, overshoot, PenaltiesForMap(state, mapId));
                logger.LogInformation("[Navigator] Macro: {Macro}", macro ?? "null");

                if (macro is not null)
                {
                    var outcome = await ExecuteSegmentMacroAsync(state, macro, partyAtStart, cancellationToken);
                    if (outcome == SegmentOutcome.Battle)
                        return SegmentOutcome.Battle;
                    if (outcome == SegmentOutcome.Trainer)
                    {
                        await StopForTrainerAsync(state, cancellationToken);
                        return SegmentOutcome.Trainer;
                    }
                    if (outcome == SegmentOutcome.PoisonEvent)
                    {
                        await ClearPoisonScriptAsync(state, logger, cancellationToken);
                        // The mon that just resolved is now fainted or no longer poisoned, so
                        // re-snapshotting stops it from tripping the poll again -- each event is
                        // handled exactly once.
                        partyAtStart = await ReadPartySnapshotAsync(state.Bot, cancellationToken);
                        // Retry this same segment: the walk stopped somewhere short of the node, so
                        // the loop re-reads our real position and recomputes the A* from there.
                        continue;
                    }
                    if (outcome == SegmentOutcome.RepelMessage)
                    {
                        await RunEncounterEvent.CloseRepelMessageAsync(state.Bot, (HgssPointerService)state.Bot.Addresses, ScriptStale, ScriptPressConfirm,
                            logger, cancellationToken);
                        // The A replaced the walk macro, and the player stands on the tile the box came up on, so the segment is
                        // walked again from the tile read next, as after poison.
                        continue;
                    }
                    if (outcome is SegmentOutcome.Blocked or SegmentOutcome.Sign)
                    {
                        // Closed before the cap check, so a route that gives up leaves no sign open.
                        if (outcome == SegmentOutcome.Sign)
                            await CloseSignAsync(state.Bot.State, (HgssPointerService)state.Bot.Addresses, Press(state.Bot, cancellationToken),
                                ScriptStale, logger, cancellationToken);
                        blockedRetries++;
                        if (blockedRetries > MaxBlockedRetries)
                        {
                            logger.LogWarning("[Navigator] Segment {Index} blocked {MaxBlockedRetries} times; abandoning the route.", state.NavigationPathIndex, MaxBlockedRetries);
                            return SegmentOutcome.Completed;
                        }
                        await RecoverFromBlockedSegmentAsync(state, outcome == SegmentOutcome.Sign ? "Walked under a sign" : "Movement blocked",
                            cancellationToken);
                        // Retry with the penalty in place, so the recomputed A* prefers another way.
                        continue;
                    }
                }

                // After a portal crossing, poll until we're on the destination map
                // and coordinates are valid.
                int advance = 1;
                var mapIdAfter = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
                if (toNodeIsPortal)
                {
                    var warpDest = path[state.NavigationPathIndex + 2].Node;
                    await WaitForWarpAsync(state.Bot.State, state.Bot.Overworld, Press(state.Bot, cancellationToken),
                        state.Bot.Profile.Maps!.GetGameMapIds(warpDest.MapId), warpDest.X, warpDest.Y, WarpStale, logger, cancellationToken);
                    // The warp wait accepts a landing within one tile of the spawn node, and walking
                    // back onto the spawn node can step onto the door again, so the next segment goes
                    // from where we landed to the node after it. When the spawn node is the last
                    // node, this ends the walk.
                    var (landX, landY) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);
                    logger.LogInformation("[Navigator] Portal crossed: at ({LandX},{LandY}) on map {MapIdAfter}, skipping the spawn node ({SpawnX},{SpawnY})",
                        landX, landY, mapIdAfter, warpDest.X, warpDest.Y);
                    advance = 2;
                }
                else if (mapIdAfter != mapId)
                {
                    await WaitForWarpAsync(state.Bot.State, state.Bot.Overworld, Press(state.Bot, cancellationToken),
                        [mapIdAfter], null, null, WarpStale, logger, cancellationToken);
                }

                if (macro is not null)
                {
                    // The walked segment is done, so whatever the field settled in is handled and the walk goes on to the next.
                    var end = await WaitForSegmentEndAsync(state, partyAtStart, cancellationToken);
                    if (end == SegmentOutcome.CompletedUnderRepelMessage)
                    {
                        await RunEncounterEvent.CloseRepelMessageAsync(state.Bot, (HgssPointerService)state.Bot.Addresses, ScriptStale, ScriptPressConfirm,
                            logger, cancellationToken);
                    }
                    else if (end == SegmentOutcome.Sign)
                    {
                        await CloseSignAsync(state.Bot.State, (HgssPointerService)state.Bot.Addresses, Press(state.Bot, cancellationToken),
                            ScriptStale, logger, cancellationToken);
                        await RecoverFromBlockedSegmentAsync(state, "Walked under a sign", cancellationToken);
                    }
                    else if (end == SegmentOutcome.PoisonEvent)
                    {
                        await ClearPoisonScriptAsync(state, logger, cancellationToken);
                        partyAtStart = await ReadPartySnapshotAsync(state.Bot, cancellationToken);
                    }
                    else if (end == SegmentOutcome.Battle)
                    {
                        state.NavigationPathIndex += advance;
                        return SegmentOutcome.Battle;
                    }
                    else if (end == SegmentOutcome.Trainer)
                    {
                        await StopForTrainerAsync(state, cancellationToken);
                        return SegmentOutcome.Trainer;
                    }
                }

                state.NavigationPathIndex += advance;
            }

            return SegmentOutcome.Completed;
        }

        /// <summary>
        /// A trainer's challenge stops the walk (#604), as Ruby and Sapphire stop on a trainer: nothing is pressed (the macro's
        /// clear, already sent, only released the held direction), the route is dropped so the leg is planned again from the tile
        /// read at Resume, and Waiting goes over the leg with StoppedForTrainer set, so Resume waits for the free field. The tile
        /// logged can be the one the player was leaving (the research's R2) and no wait is added for a better one. The sentence is
        /// sent once; a failed send is logged in full and the bot stays parked (AGENTS rule 10).
        /// </summary>
        private async Task StopForTrainerAsync(GameState state, CancellationToken cancellationToken)
        {
            GameSnapshot seen = await state.Bot.State.ReadAsync(cancellationToken);
            int mapId = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
            (int x, int y) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);
            string sentence = $"A trainer battle started on {state.Bot.Profile.Maps!.GetMapLookup(mapId).InternalName}.";
            logger.LogWarning("[Navigator] stopped: {Sentence} ({X}, {Y}), {Seen}", sentence, x, y, seen);
            ClearNavigation(state, "a trainer's challenge", logger);
            state.StoppedForTrainer = true;
            state.State.Push(EventState.Waiting);
            try
            {
                await notifyStop(sentence);
            }
            catch (ChannelClosedException ex)
            {
                logger.LogWarning(ex, "[Navigator] The trainer stop's message was not sent: {Sentence}", sentence);
            }
        }

        // Runs macro and races it against battle detection and a party faint.
        // Returns what interrupted the macro, if anything.
        private async Task<SegmentOutcome> ExecuteSegmentMacroAsync(GameState state, string macro, PartySnapshot partyAtStart, CancellationToken cancellationToken)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            state.Bot.RunMacroString(macro);

            Task macroTask = state.Bot.WaitForMacroAsync(cancellationToken);
            Task battleTask = WaitForBattleAsync(state.Bot, cts.Token);
            Task poisonTask = WaitForPoisonEventAsync(state.Bot, partyAtStart, cts.Token);
            Task<GameSnapshot?> stallTask = WaitForStallAsync(state.Bot, logger, cts.Token);

            Task first = await Task.WhenAny(macroTask, battleTask, poisonTask, stallTask);

            cancellationToken.ThrowIfCancellationRequested();

            cts.Cancel();

            if (!ReferenceEquals(first, macroTask))
            {
                state.Bot.ClearMacro();
                await state.Bot.WaitForMacroAsync(cancellationToken);
                // A faulted racer (a stale-timeout or a read failure) rethrows here rather than being
                // read as its outcome.
                await first;
                if (ReferenceEquals(first, battleTask)) return SegmentOutcome.Battle;
                if (ReferenceEquals(first, poisonTask)) return SegmentOutcome.PoisonEvent;
                GameSnapshot? stopped = await stallTask;
                return stopped is null ? SegmentOutcome.Blocked
                    : IsTrainerChallenge(stopped.Value, (HgssPointerService)state.Bot.Addresses) ? SegmentOutcome.Trainer
                    : RunEncounterEvent.IsRepelMessage(stopped.Value, (HgssPointerService)state.Bot.Addresses) ? SegmentOutcome.RepelMessage
                    : SegmentOutcome.Sign;
            }

            return SegmentOutcome.Completed;
        }

        /// <summary>
        /// The state a completed segment's field settles in, read after any warp wait so that wait sees the door transition
        /// itself. The macro can answer done with the Repel message already up (docs/research/milestone-builder.md, "HeartGold:
        /// the message during a navigator walk"), and a battle, a sign or the poison script can start on the last step too, so
        /// the segment ends on that state, not on the reply. The Repel message is taken at its wait, so the close sees it in
        /// its wait already. A sign and the Repel message log as the stall watch logs them, and the poison script logs the
        /// party's event as the poison watch does, since that watch lost the race to the macro.
        /// </summary>
        private async Task<SegmentOutcome> WaitForSegmentEndAsync(GameState state, PartySnapshot partyAtStart, CancellationToken cancellationToken)
        {
            var hgss = (HgssPointerService)state.Bot.Addresses;
            GameSnapshot end = await GameStateWait.UntilAsync(state.Bot.State, "the field after the segment",
                s => s.Screen is not (GameScreen.Transitioning or GameScreen.FieldTask or GameScreen.OtherApp) || IsSign(s, hgss)
                    || s.Script == hgss.SurvivePoisoningScript || (RunEncounterEvent.IsRepelMessage(s, hgss) && s.Native == hgss.WaitABPressNative)
                    || IsTrainerChallenge(s, hgss),
                TimeSpan.FromSeconds(10), logger, cancellationToken);
            if (end.Screen == GameScreen.FieldFree) return SegmentOutcome.Completed;
            if (IsTrainerChallenge(end, hgss))
            {
                logger.LogInformation("[Navigator] Trainer challenge seen: {End}", end);
                return SegmentOutcome.Trainer;
            }
            if (RunEncounterEvent.IsRepelMessage(end, hgss))
            {
                logger.LogInformation("[Navigator] Repel message seen: {End}", end);
                return SegmentOutcome.CompletedUnderRepelMessage;
            }
            if (IsSign(end, hgss))
            {
                logger.LogInformation("[Navigator] Sign seen: {End}", end);
                return SegmentOutcome.Sign;
            }
            if (end.Script == hgss.SurvivePoisoningScript)
            {
                // The script on screen is the proof here; the party read names the member, as the poison watch's line does.
                var party = await ReadValidatedPartyWithRetriesAsync(state.Bot, cancellationToken);
                var poison = party is null ? null : FindPoisonEvent(party, partyAtStart);
                if (poison is null)
                    logger.LogInformation("[Navigator] Poison script at the end of the segment; the party read shows no poison event");
                else
                    logger.LogInformation("[Navigator] Poison event confirmed: {Poison}", poison);
                return SegmentOutcome.PoisonEvent;
            }
            return SegmentOutcome.Battle;
        }

        /// <summary>
        /// Completes when the trainer has stopped moving for <see cref="StallTimeoutMs"/> while a walk
        /// macro is still running and the field is free. The macro holds a direction until the
        /// coordinate reaches its target, so anything that blocks movement holds that direction forever
        /// with nothing else noticing. A script or a warp is not a stall: while the screen is not
        /// <see cref="GameScreen.FieldFree"/> the timer is held, bounded by the overworld-ready wait. Returns null on a
        /// stall, and the snapshot when the held wait ends at a sign (<see cref="IsSign"/>), the Repel message or a trainer's
        /// challenge (<see cref="IsTrainerChallenge"/>).
        /// </summary>
        internal static async Task<GameSnapshot?> WaitForStallAsync(IBot bot, ILogger logger, CancellationToken cancellationToken)
        {
            while (true)
            {
                GameSnapshot seen = default;
                var (notFree, _) = await GameStateWait.TryUntilAsync<(short X, short Y)?>(async () =>
                {
                    seen = await bot.State.ReadAsync(cancellationToken);
                    return seen.Screen == GameScreen.FieldFree ? await bot.Overworld.GetPositionAsync(cancellationToken) : null;
                }, t => t is null, TimeSpan.FromMilliseconds(StallTimeoutMs), null, cancellationToken);
                if (!notFree)
                {
                    return null;
                }
                logger.LogInformation("[Navigator] Stall timer held: {Seen}", seen);
                GameSnapshot ready = await WaitForFieldFreeOrSignAsync(bot.State, (HgssPointerService)bot.Addresses, logger, cancellationToken);
                if (ready.Screen != GameScreen.FieldFree)
                {
                    if (IsTrainerChallenge(ready, (HgssPointerService)bot.Addresses))
                        logger.LogInformation("[Navigator] Trainer challenge seen: {Ready}", ready);
                    else if (RunEncounterEvent.IsRepelMessage(ready, (HgssPointerService)bot.Addresses))
                        logger.LogInformation("[Navigator] Repel message seen: {Ready}", ready);
                    else
                        logger.LogInformation("[Navigator] Sign seen: {Ready}", ready);
                    return ready;
                }
            }
        }

        /// <summary>
        /// Makes the tile we are standing on expensive, so the recomputed route prefers to go around
        /// it. The tile is the trainer's own position, not the obstacle it is facing: the obstacle is
        /// already impassable to A*, and it is stepping onto this tile that opens a sign above it.
        /// </summary>
        private async Task RecoverFromBlockedSegmentAsync(GameState state, string reason, CancellationToken cancellationToken)
        {
            int mapId = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
            (int x, int y) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);

            int cost = AddStuckTilePenalty(state, mapId, x, y);

            logger.LogInformation("[Navigator] {Reason} at map={MapId} ({X},{Y}); set tile cost {Cost}.", reason, mapId, x, y, cost);
        }

        // Adds the stuck-tile penalty to one tile and returns its new cost.
        internal static int AddStuckTilePenalty(GameState state, int mapId, int x, int y)
        {
            if (!state.TilePenalties.TryGetValue(mapId, out var penalties))
            {
                penalties = new Dictionary<(int X, int Y), int>();
                state.TilePenalties[mapId] = penalties;
            }
            penalties.TryGetValue((x, y), out int existing);
            penalties[(x, y)] = existing + StuckTilePenalty;
            return penalties[(x, y)];
        }

        private static IReadOnlyDictionary<(int X, int Y), int>? PenaltiesForMap(GameState state, int mapId)
        {
            return state.TilePenalties.TryGetValue(mapId, out var penalties) ? penalties : null;
        }

        // Presses through std_survive_poisoning so the overworld accepts input again (R19). Seeing the script first
        // means the party diff saw the real message, not a garbage read.
        private static async Task ClearPoisonScriptAsync(GameState state, ILogger logger, CancellationToken cancellationToken)
        {
            var addresses = (HgssPointerService)state.Bot.Addresses;
            await GameStateWait.UntilAsync(state.Bot.State, "the survive-poisoning script",
                s => s.Screen == GameScreen.FieldTask && s.Script == addresses.SurvivePoisoningScript, ScriptStale, logger, cancellationToken);
            await PressThroughScriptAsync(state.Bot.State, addresses, Press(state.Bot, cancellationToken), "the survive-poisoning script",
                ScriptStale, logger, cancellationToken);
        }

        // Party members that could still produce a field poison message, keyed by PID rather than
        // slot so a party reorder can't be read as a state change.
        private record PartySnapshot(HashSet<uint> Alive, HashSet<uint> Poisoned);

        // A party member whose state says a field poison tick just resolved.
        private record PoisonEvent(uint Pid, string Name, int Hp, int MaxHp, byte Status, string Reason)
        {
            public override string ToString() => $"{Name} pid={Pid:X8} hp={Hp}/{MaxHp} status=0x{Status:X2} ({Reason})";
        }

        /// <summary>
        /// Rejects a party entry whose live stats can't be real. The battle stats block sits past the
        /// range the parser checksums, so a read landing while the game rewrites it comes back
        /// "valid" with garbage -- HP above max, or a status byte with a sleep counter and poison set
        /// at once. Acting on those is what aborted routes mid-walk for no reason.
        /// </summary>
        private static bool IsPlausible(PokemonData pokemon)
        {
            if (pokemon.Level < 1 || pokemon.Level > 100)
                return false;
            if (pokemon.MaxHP < 1 || pokemon.MaxHP > MaxPossibleHp)
                return false;
            if (pokemon.HP > pokemon.MaxHP)
                return false;
            return IsValidStatus(pokemon.Status);
        }

        // Only one major status at a time, so the byte is either clear, a sleep counter, or exactly
        // one of the single-status bits.
        private static bool IsValidStatus(byte status)
        {
            if (status == 0)
                return true;
            if ((status & 0x07) != 0)
                return (status & 0xF8) == 0;
            return status == 0x08 || status == 0x10 || status == 0x20 || status == 0x40 || status == 0x80;
        }

        // A party read with every live entry plausible, or null when the read caught a rewrite.
        private async Task<PokemonState?> ReadValidatedPartyAsync(IBot bot)
        {
            PokemonState party;
            try
            {
                party = await reader.GetPartyState(bot);
            }
            catch (PartyReadUnavailableException ex)
            {
                // The emulator already retried per frame and gave up. Nothing to add by retrying here.
                logger.LogWarning(ex, "[Navigator] Party read unavailable: ");
                return null;
            }
            for (int i = 0; i < party.PartySize; i++)
            {
                var pokemon = party.PartyPokemon[i];
                if (pokemon is not null && !IsPlausible(pokemon))
                {
                    logger.LogInformation("[Navigator] Discarded implausible party read: slot {Slot} {Name} lv={Level} hp={Hp}/{MaxHp} status=0x{Status:X2}",
                        i + 1, pokemon.Name, pokemon.Level, pokemon.HP, pokemon.MaxHP, pokemon.Status);
                    return null;
                }
            }
            return party;
        }

        private async Task<PokemonState?> ReadValidatedPartyWithRetriesAsync(IBot bot, CancellationToken cancellationToken)
        {
            var (_, party) = await GameStateWait.TryUntilAsync(() => ReadValidatedPartyAsync(bot), p => p is not null, null, null, cancellationToken, PartyReadWindow);
            return party;
        }

        /// <summary>
        /// The baseline every later poll is compared against, so a single bad read here would make
        /// every subsequent good read look like a state change. Two agreeing reads are required
        /// before a member counts as alive or poisoned; anything they disagree on is left out, which
        /// costs at most a missed event rather than a route aborted on garbage.
        /// </summary>
        private async Task<PartySnapshot> ReadPartySnapshotAsync(IBot bot, CancellationToken cancellationToken)
        {
            var first = await ReadValidatedPartyWithRetriesAsync(bot, cancellationToken);
            await Task.Delay(PoisonConfirmDelayMs, cancellationToken);
            var second = await ReadValidatedPartyWithRetriesAsync(bot, cancellationToken);
            if (first is null || second is null)
            {
                // Nothing trustworthy to watch. An empty snapshot simply means no poison event can
                // fire for this leg -- a real faint still stops the walk when the battle check or
                // the next segment's snapshot catches up.
                logger.LogInformation("[Navigator] Party snapshot unavailable (reads kept coming back implausible); poison watch disabled for this leg");
                return new PartySnapshot([], []);
            }

            var alive = new HashSet<uint>();
            var poisoned = new HashSet<uint>();
            var poisonedNames = new List<string>();
            var secondById = new Dictionary<uint, PokemonData>();
            for (int i = 0; i < second.PartySize; i++)
            {
                var pokemon = second.PartyPokemon[i];
                if (pokemon is not null)
                    secondById[pokemon.PID] = pokemon;
            }
            for (int i = 0; i < first.PartySize; i++)
            {
                var pokemon = first.PartyPokemon[i];
                if (pokemon is null || !secondById.TryGetValue(pokemon.PID, out var confirm))
                    continue;
                if (pokemon.HP > 0 && confirm.HP > 0)
                    alive.Add(pokemon.PID);
                if (pokemon.IsPoisoned && confirm.IsPoisoned)
                {
                    poisoned.Add(pokemon.PID);
                    poisonedNames.Add($"{pokemon.Name} (0x{pokemon.Status:X2})");
                }
                else if (pokemon.IsPoisoned != confirm.IsPoisoned)
                {
                    logger.LogInformation("[Navigator] Snapshot reads disagree on {Name} poison (0x{Status:X2} vs 0x{ConfirmStatus:X2}); not watching it",
                        pokemon.Name, pokemon.Status, confirm.Status);
                }
            }
            logger.LogInformation("[Navigator] Party snapshot: {Alive} alive, poisoned: {Poisoned}", alive.Count,
                poisonedNames.Count == 0 ? "none" : string.Join(", ", poisonedNames));
            return new PartySnapshot(alive, poisoned);
        }

        /// <summary>
        /// A field poison tick resolving on a party member -- either someone who was alive is now at
        /// 0 HP, or someone who was poisoned no longer is (the game clears the status when the tick
        /// is survived). Both put dialogue on screen. Only members that were already poisoned are
        /// watched for the status change, since nothing else clears poison mid-walk.
        /// </summary>
        private static PoisonEvent? FindPoisonEvent(PokemonState party, PartySnapshot partyAtStart)
        {
            for (int i = 0; i < party.PartySize; i++)
            {
                var pokemon = party.PartyPokemon[i];
                if (pokemon is null)
                    continue;
                if (pokemon.HP == 0 && partyAtStart.Alive.Contains(pokemon.PID))
                    return new PoisonEvent(pokemon.PID, pokemon.Name, pokemon.HP, pokemon.MaxHP, pokemon.Status, "fainted");
                if (!pokemon.IsPoisoned && partyAtStart.Poisoned.Contains(pokemon.PID))
                    return new PoisonEvent(pokemon.PID, pokemon.Name, pokemon.HP, pokemon.MaxHP, pokemon.Status, "poison cleared");
            }
            return null;
        }

        // Completes once a poison event is seen by two separate party reads. The battle stats block
        // -- status, HP, level -- sits past the range the parser checksums, so a read that lands
        // while the game is rewriting it comes back "valid" with garbage status. One such read used
        // to be enough to abort a route mid-walk. The macro keeps running across the confirmation
        // window, so an unconfirmed candidate costs nothing but a log line.
        private async Task WaitForPoisonEventAsync(IBot bot, PartySnapshot partyAtStart, CancellationToken cancellationToken)
        {
            bool waitedOneInterval = false;
            // Bounded by the segment's stall racer (R12), which ends or times out the race.
            // Cancels out of the loop once another racer wins, so a losing poll can never
            // complete successfully and be mistaken for a poison event.
            await GameStateWait.TryUntilAsync(async () =>
            {
                if (!waitedOneInterval)
                {
                    waitedOneInterval = true;
                    return false;
                }
                var candidateParty = await ReadValidatedPartyAsync(bot);
                if (candidateParty is null)
                    return false;
                var candidate = FindPoisonEvent(candidateParty, partyAtStart);
                if (candidate is null)
                    return false;

                await Task.Delay(PoisonConfirmDelayMs, cancellationToken);
                var confirmParty = await ReadValidatedPartyAsync(bot);
                if (confirmParty is null)
                {
                    logger.LogInformation("[Navigator] Discarded unconfirmed poison event: saw {Candidate}, re-read was implausible", candidate);
                    return false;
                }
                var confirm = FindPoisonEvent(confirmParty, partyAtStart);
                if (confirm is not null && confirm.Pid == candidate.Pid && confirm.Reason == candidate.Reason)
                {
                    logger.LogInformation("[Navigator] Poison event confirmed: {Confirm}", confirm);
                    return true;
                }

                logger.LogInformation("[Navigator] Discarded unconfirmed poison event: saw {Candidate}, re-read gave {Confirm}", candidate,
                    confirm is null ? "nothing" : confirm.ToString());
                return false;
            }, confirmed => confirmed, null, null, cancellationToken, interval: TimeSpan.FromMilliseconds(FaintPollIntervalMs));
        }

        // Waits until the field is free on one of the destination map ids (and, when given, within a tile of
        // the destination). Throws after the stale time with neither the screen nor the map id changing (R11).
        internal static async Task WaitForWarpAsync(IGameStateReader game, IOverworldReader overworld, Func<string, Task> press,
            IReadOnlyList<int> destMapIds, int? destX, int? destY, TimeSpan stale, ILogger logger, CancellationToken cancellationToken)
        {
            string dest = string.Join("/", destMapIds);
            GameSnapshot snapshot = default;
            (GameScreen Screen, int MapId)? logged = null;
            var (matched, last) = await GameStateWait.TryUntilAsync(async () =>
            {
                snapshot = await game.ReadAsync(cancellationToken);
                int mapId = await overworld.GetMapIdAsync(cancellationToken);
                if (logged != (snapshot.Screen, mapId))
                {
                    logger.LogInformation("[Navigator] Warp to map {Dest}: on map {MapId}, {Snapshot}", dest, mapId, snapshot);
                    logged = (snapshot.Screen, mapId);
                }
                bool arrived = false;
                if (destMapIds.Contains(mapId) && snapshot.Screen == GameScreen.FieldFree)
                {
                    if (!destX.HasValue || !destY.HasValue)
                        arrived = true;
                    else
                    {
                        var (x, y) = await overworld.GetPositionAsync(cancellationToken);
                        arrived = Math.Abs(x - destX.Value) <= 1 && Math.Abs(y - destY.Value) <= 1;
                    }
                }
                return (snapshot.Screen, MapId: mapId, Arrived: arrived);
            }, r => r.Arrived, stale, null, cancellationToken);
            if (!matched)
                throw new GameStateTimeoutException($"the warp to map {dest} (still on map {last.MapId})", snapshot);
            await press("W.60");
        }

        // Wait until the field is free: no app, no task, map up, so we don't pathfind from a bogus origin.
        private static Task WaitForOverworldReadyAsync(IBot bot, ILogger logger, CancellationToken cancellationToken)
            => Overworld.WaitForReadyAsync(bot.State, logger, cancellationToken);

        private async Task WaitForBattleAsync(IBot bot, CancellationToken cancellationToken)
        {
            await GameStateWait.UntilAsync(bot.State, "a battle",
                s => s.Screen is not (GameScreen.Transitioning or GameScreen.FieldFree or GameScreen.FieldTask or GameScreen.OtherApp),
                stale: null, logger, cancellationToken);
        }
    }
}
