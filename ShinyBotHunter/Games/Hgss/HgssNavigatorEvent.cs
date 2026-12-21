using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Pathfinding;
using System.Threading.Channels;

namespace ShinyBotHunter.Games.Hgss
{
    public class HgssNavigatorEvent : AbstractBotEvent<GameState>
    {
        private readonly HgssPoisonWatch poisonWatch;
        private readonly Func<string, Task> notifyStop;
        private readonly ILogger<HgssNavigatorEvent> logger;

        // Must outlast a warp transition, which freezes the coordinates for around a second.
        private const int StallTimeoutMs = 2500;

        // Large next to a step (1, or 2 through a turn) so A* detours, finite so the tile stays usable as the only way.
        private const int StuckTilePenalty = 25;

        private const int MaxBlockedRetries = 3;

        // A warp wait whose screen and map id have not changed for this long parks the bot.
        private static readonly TimeSpan WarpStale = TimeSpan.FromSeconds(15);

        private enum SegmentOutcome
        {
            Completed,
            Battle,
            PoisonEvent,
            Blocked,
            Sign,
            // "Repel's effect wore off..." stopped the walk mid-segment.
            RepelMessage,
            CompletedUnderRepelMessage,
            Trainer,
        }

        public HgssNavigatorEvent(PokemonStateReader reader, ShinyAlertService alerts, ILogger<HgssNavigatorEvent> logger) : this(reader, alerts.NotifyStopAsync, logger)
        {
        }

        // The test seam for the Discord boundary (AGENTS rule 2's exception).
        internal HgssNavigatorEvent(PokemonStateReader reader, Func<string, Task> notifyStop, ILogger<HgssNavigatorEvent> logger)
        {
            this.poisonWatch = new HgssPoisonWatch(reader, logger);
            this.notifyStop = notifyStop;
            this.logger = logger;
        }

        public override async Task<GameState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            EventState topState = state.State.Peek();
            HgssSession session = new(state.Bot);

            try
            {
                if (topState == EventState.GoToPokemonCenter)
                    await GoToPokemonCenterAsync(state, session, cancellationToken);
                else if (topState == EventState.HealAtPokemonCenter)
                    await HgssPokemonCenter.HealAtPokemonCenterAsync(state, session, logger, cancellationToken);
                else if (topState == EventState.ReturnToStart)
                    await ReturnToStartAsync(state, session, cancellationToken);
            }
            catch (GameStateTimeoutException ex)
            {
                // A stale-timeout parks the bot for the operator rather than crashing the event.
                logger.LogWarning(ex, "[Navigator] ");
                state.SwapState(EventState.Waiting);
            }

            return state;
        }

        private async Task GoToPokemonCenterAsync(GameState state, HgssSession session, CancellationToken cancellationToken)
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
                // The graph ends at the center's entrance node; the walk to the counter is a last segment, so it gets
                // the same A* and faint detection as every other leg.
                state.NavigationPath.Add(HgssPokemonCenter.BuildHealTileNode(state.NavigationPath[^1].Node.MapId));
                state.NavigationPathIndex = 0;
                logger.LogInformation("[Navigator] Path found: {Path}", string.Join(" -> ", state.NavigationPath.Select(n => $"map={n.Node.MapId}({n.Node.X},{n.Node.Y})")));
                logger.LogInformation("[Navigator] Starting from map={MapId} ({X},{Y})", mapId, x, y);
            }

            SegmentOutcome walked = await ExecuteNavigationAsync(state, session, cancellationToken);

            if (walked == SegmentOutcome.Battle)
            {
                state.State.Push(EventState.BattleStart);
            }
            else if (walked == SegmentOutcome.Completed)
            {
                OrchestratorEvent.ClearNavigation(state, "arrived at pokemon center", logger);
                state.SwapState(EventState.HealAtPokemonCenter);
            }
        }

        private async Task ReturnToStartAsync(GameState state, HgssSession session, CancellationToken cancellationToken)
        {
            await WaitForOverworldReadyAsync(state.Bot, logger, cancellationToken);
            if (state.NavigationPath is null)
            {
                var mapId = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
                var (x, y) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);

                // A zero-length route would fail or give an empty macro.
                if (mapId == state.StartMapId && x == state.StartX && y == state.StartY)
                {
                    OrchestratorEvent.FinishReturn(state, "already at start", logger);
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

            SegmentOutcome walked = await ExecuteNavigationAsync(state, session, cancellationToken);

            if (walked == SegmentOutcome.Battle)
            {
                state.State.Push(EventState.BattleStart);
            }
            else if (walked == SegmentOutcome.Completed)
            {
                OrchestratorEvent.FinishReturn(state, "arrived back at start", logger);
            }
        }

        // A battle mid-segment leaves NavigationPathIndex on that segment, so its A* is recomputed on resume.
        private async Task<SegmentOutcome> ExecuteNavigationAsync(GameState state, HgssSession session, CancellationToken cancellationToken)
        {
            // Right after a mid-route battle the first position read would otherwise be the post-battle (0,0).
            await WaitForOverworldReadyAsync(state.Bot, logger, cancellationToken);

            var path = state.NavigationPath!;

            // A field poison tick resolving mid-walk puts dialogue on screen, which swallows the rest of the macro.
            var partyAtStart = await poisonWatch.ReadPartySnapshotAsync(state.Bot, cancellationToken);

            int blockedRetries = 0;
            int retriesForSegment = state.NavigationPathIndex;

            while (state.NavigationPathIndex < path.Count - 1)
            {
                if (state.NavigationPathIndex != retriesForSegment)
                {
                    retriesForSegment = state.NavigationPathIndex;
                    blockedRetries = 0;
                }

                var toNode = path[state.NavigationPathIndex + 1].Node;

                var mapId = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
                var (x, y) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);
                var facing = await state.Bot.Overworld.GetFacingAsync(cancellationToken);

                // A portal tile: the final M. command stops when the live map id becomes the destination's, since the
                // coordinates reset on the new map and a coordinate target would hold the button forever.
                bool toNodeIsPortal = state.NavigationPathIndex + 2 < path.Count
                    && path[state.NavigationPathIndex + 2].Node.MapId != toNode.MapId;
                int? destBotMapId = toNodeIsPortal
                    ? path[state.NavigationPathIndex + 2].Node.MapId
                    : null;

                // The graph node can be the spawn position, not the warp tile, so aim at an adjacent portal tile.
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
                        // A building exit has no portal tile marker, so overshoot by 1 through the exit tile to warp.
                        overshoot = true;
                    }
                }

                logger.LogInformation("[Navigator] Segment {Index}: map={MapId} ({X},{Y}) -> ({DestX},{DestY}) portal={Portal} overshoot={Overshoot}",
                    state.NavigationPathIndex, mapId, x, y, destX, destY, toNodeIsPortal, overshoot);
                string? macro = state.Bot.Profile.Pathfinding!.Pathfind(mapId, x, y, destX, destY, new Capability(), (byte)facing, destBotMapId, overshoot, PenaltiesForMap(state, mapId));
                logger.LogInformation("[Navigator] Macro: {Macro}", macro ?? "null");

                if (macro is not null)
                {
                    var outcome = await ExecuteSegmentMacroAsync(state, session, macro, partyAtStart, cancellationToken);
                    if (outcome == SegmentOutcome.Battle)
                        return SegmentOutcome.Battle;
                    if (outcome == SegmentOutcome.Trainer)
                    {
                        await StopForTrainerAsync(state, cancellationToken);
                        return SegmentOutcome.Trainer;
                    }
                    if (outcome == SegmentOutcome.PoisonEvent)
                    {
                        await HgssPoisonWatch.ClearPoisonScriptAsync(state, session, logger, cancellationToken);
                        // The member that resolved is cured now, so a new snapshot stops it tripping the poll again.
                        partyAtStart = await poisonWatch.ReadPartySnapshotAsync(state.Bot, cancellationToken);
                        continue;
                    }
                    if (outcome == SegmentOutcome.RepelMessage)
                    {
                        await HgssFieldScript.CloseRepelMessageAsync(state.Bot, session.Addresses, HgssFieldScript.ScriptStale, HgssFieldScript.ScriptPressConfirm,
                            logger, cancellationToken);
                        continue;
                    }
                    if (outcome is SegmentOutcome.Blocked or SegmentOutcome.Sign)
                    {
                        // Closed before the cap check, so a route that gives up leaves no sign open.
                        if (outcome == SegmentOutcome.Sign)
                            await HgssFieldScript.CloseSignAsync(state.Bot, session.Addresses, HgssFieldScript.ScriptStale, logger, cancellationToken);
                        blockedRetries++;
                        if (blockedRetries > MaxBlockedRetries)
                        {
                            logger.LogWarning("[Navigator] Segment {Index} blocked {MaxBlockedRetries} times; abandoning the route.", state.NavigationPathIndex, MaxBlockedRetries);
                            return SegmentOutcome.Completed;
                        }
                        await RecoverFromBlockedSegmentAsync(state, outcome == SegmentOutcome.Sign ? "Walked under a sign" : "Movement blocked",
                            cancellationToken);
                        continue;
                    }
                }

                int advance = 1;
                var mapIdAfter = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
                if (toNodeIsPortal)
                {
                    var warpDest = path[state.NavigationPathIndex + 2].Node;
                    await WaitForWarpAsync(state.Bot,
                        state.Bot.Profile.Maps!.GetGameMapIds(warpDest.MapId), warpDest.X, warpDest.Y, WarpStale, logger, cancellationToken);
                    // The warp wait accepts a landing within a tile of the spawn node, and stepping back onto it can
                    // hit the door again, so the next segment goes from the landing to the node after the spawn node.
                    var (landX, landY) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);
                    logger.LogInformation("[Navigator] Portal crossed: at ({LandX},{LandY}) on map {MapIdAfter}, skipping the spawn node ({SpawnX},{SpawnY})",
                        landX, landY, mapIdAfter, warpDest.X, warpDest.Y);
                    advance = 2;
                }
                else if (mapIdAfter != mapId)
                {
                    await WaitForWarpAsync(state.Bot, [mapIdAfter], null, null, WarpStale, logger, cancellationToken);
                }

                if (macro is not null)
                {
                    var end = await WaitForSegmentEndAsync(state, session, partyAtStart, cancellationToken);
                    if (end == SegmentOutcome.CompletedUnderRepelMessage)
                    {
                        await HgssFieldScript.CloseRepelMessageAsync(state.Bot, session.Addresses, HgssFieldScript.ScriptStale, HgssFieldScript.ScriptPressConfirm,
                            logger, cancellationToken);
                    }
                    else if (end == SegmentOutcome.Sign)
                    {
                        await HgssFieldScript.CloseSignAsync(state.Bot, session.Addresses, HgssFieldScript.ScriptStale, logger, cancellationToken);
                        await RecoverFromBlockedSegmentAsync(state, "Walked under a sign", cancellationToken);
                    }
                    else if (end == SegmentOutcome.PoisonEvent)
                    {
                        await HgssPoisonWatch.ClearPoisonScriptAsync(state, session, logger, cancellationToken);
                        partyAtStart = await poisonWatch.ReadPartySnapshotAsync(state.Bot, cancellationToken);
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

        // Nothing is pressed; the macro's clear only let go of the direction. The logged tile may be one being left.
        private async Task StopForTrainerAsync(GameState state, CancellationToken cancellationToken)
        {
            GameSnapshot seen = await state.Bot.State.ReadAsync(cancellationToken);
            int mapId = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
            (int x, int y) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);
            string sentence = $"A trainer battle started on {state.Bot.Profile.Maps!.GetMapLookup(mapId).InternalName}.";
            logger.LogWarning("[Navigator] stopped: {Sentence} ({X}, {Y}), {Seen}", sentence, x, y, seen);
            OrchestratorEvent.ClearNavigation(state, "a trainer's challenge", logger);
            state.StoppedForTrainer = true;
            state.State.Push(EventState.Waiting);
            try
            {
                await notifyStop(sentence);
            }
            catch (ChannelClosedException ex)
            {
                // A failed send is logged in full and the bot stays parked.
                logger.LogWarning(ex, "[Navigator] The trainer stop's message was not sent: {Sentence}", sentence);
            }
        }

        private async Task<SegmentOutcome> ExecuteSegmentMacroAsync(GameState state, HgssSession session, string macro, HgssPoisonWatch.PartySnapshot partyAtStart, CancellationToken cancellationToken)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            return await GameStateWait.WalkAsync(state.Bot, macro, async macroTask =>
            {
                Task battleTask = WaitForBattleAsync(state.Bot, cts.Token);
                Task poisonTask = poisonWatch.WaitForPoisonEventAsync(state.Bot, partyAtStart, cts.Token);
                Task<GameSnapshot?> stallTask = WaitForStallAsync(state.Bot, session.Addresses, logger, cts.Token);

                Task first = await Task.WhenAny(macroTask, battleTask, poisonTask, stallTask);

                cancellationToken.ThrowIfCancellationRequested();

                cts.Cancel();

                if (!ReferenceEquals(first, macroTask))
                {
                    state.Bot.ClearMacro();
                    await state.Bot.WaitForMacroAsync(cancellationToken);
                    // A faulted racer (a stale-timeout or a read failure) rethrows here, not read as its outcome.
                    await first;
                    if (ReferenceEquals(first, battleTask)) return SegmentOutcome.Battle;
                    if (ReferenceEquals(first, poisonTask)) return SegmentOutcome.PoisonEvent;
                    GameSnapshot? stopped = await stallTask;
                    return stopped is null ? SegmentOutcome.Blocked
                        : HgssFieldScript.IsTrainerChallenge(stopped.Value, session.Addresses) ? SegmentOutcome.Trainer
                        : HgssFieldScript.IsRepelMessage(stopped.Value, session.Addresses) ? SegmentOutcome.RepelMessage
                        : SegmentOutcome.Sign;
                }

                return SegmentOutcome.Completed;
            }, cancellationToken);
        }

        // Read after any warp wait, so that wait sees the door. The macro can answer done with the Repel message (taken
        // at its wait, so the close finds it there), a battle, a sign or the poison script up: the segment ends on it.
        private async Task<SegmentOutcome> WaitForSegmentEndAsync(GameState state, HgssSession session, HgssPoisonWatch.PartySnapshot partyAtStart, CancellationToken cancellationToken)
        {
            var hgss = session.Addresses;
            GameSnapshot end = await WaitForSegmentSettledAsync(state.Bot.State, session, TimeSpan.FromSeconds(10), logger, cancellationToken);
            if (end.Screen == GameScreen.FieldFree) return SegmentOutcome.Completed;
            if (HgssFieldScript.IsTrainerChallenge(end, hgss))
            {
                logger.LogInformation("[Navigator] Trainer challenge seen: {End}", end);
                return SegmentOutcome.Trainer;
            }
            if (HgssFieldScript.IsRepelMessage(end, hgss))
            {
                logger.LogInformation("[Navigator] Repel message seen: {End}", end);
                return SegmentOutcome.CompletedUnderRepelMessage;
            }
            if (HgssFieldScript.IsSign(end, hgss))
            {
                logger.LogInformation("[Navigator] Sign seen: {End}", end);
                return SegmentOutcome.Sign;
            }
            if (end.Script == hgss.SurvivePoisoningScript)
            {
                // The script on screen is the proof; the party read only names the member.
                var party = await poisonWatch.ReadValidatedPartyWithRetriesAsync(state.Bot, cancellationToken);
                var poison = party is null ? null : HgssPoisonWatch.FindPoisonEvent(party, partyAtStart);
                if (poison is null)
                    logger.LogInformation("[Navigator] Poison script at the end of the segment; the party read shows no poison event");
                else
                    logger.LogInformation("[Navigator] Poison event confirmed: {Poison}", poison);
                return SegmentOutcome.PoisonEvent;
            }
            logger.LogInformation("[Navigator] Battle at the segment's end: {End}", end);
            return SegmentOutcome.Battle;
        }

        internal static async Task<GameSnapshot> WaitForSegmentSettledAsync(IGameStateReader game, HgssSession session, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            HgssPointerService hgss = session.Addresses;
            var (settled, last) = await GameStateWait.TryUntilAsync(async () =>
                {
                    GameSnapshot s = await game.ReadAsync(ct);
                    return (Snapshot: s, Step: s.Screen == GameScreen.FieldFree ? await session.ReadStepEndAsync(ct) : ((bool Ended, string Seen)?)null);
                },
                r => r.Step is { } step ? step.Ended
                    : r.Snapshot.Screen is not (GameScreen.Transitioning or GameScreen.FieldTask or GameScreen.OtherApp) || HgssFieldScript.IsSign(r.Snapshot, hgss)
                        || r.Snapshot.Script == hgss.SurvivePoisoningScript || (HgssFieldScript.IsRepelMessage(r.Snapshot, hgss) && r.Snapshot.Native == hgss.WaitABPressNative)
                        || HgssFieldScript.IsTrainerChallenge(r.Snapshot, hgss),
                stale, r => logger.LogInformation("[GameState] the field after the segment: {Next} (step: {Step})", r.Snapshot, r.Step?.Seen), ct);
            return settled ? last.Snapshot : throw new GameStateTimeoutException($"the field after the segment (step: {last.Step?.Seen})", last.Snapshot);
        }

        // The macro holds a direction until the coordinate reaches its target, so a block holds it forever. A script or
        // a warp is not a stall: while the screen is not FieldFree the timer is held, bounded by the overworld wait.
        internal static async Task<GameSnapshot?> WaitForStallAsync(IBot bot, HgssPointerService addresses, ILogger logger, CancellationToken cancellationToken)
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
                GameSnapshot ready = await HgssFieldScript.WaitForFieldFreeOrSignAsync(bot.State, addresses, logger, cancellationToken);
                if (ready.Screen != GameScreen.FieldFree)
                {
                    if (HgssFieldScript.IsTrainerChallenge(ready, addresses))
                        logger.LogInformation("[Navigator] Trainer challenge seen: {Ready}", ready);
                    else if (HgssFieldScript.IsRepelMessage(ready, addresses))
                        logger.LogInformation("[Navigator] Repel message seen: {Ready}", ready);
                    else
                        logger.LogInformation("[Navigator] Sign seen: {Ready}", ready);
                    return ready;
                }
            }
        }

        // The penalty goes on the player's own tile, not the obstacle: the obstacle is already impassable to A*, and
        // stepping onto this tile is what opens a sign above it.
        private async Task RecoverFromBlockedSegmentAsync(GameState state, string reason, CancellationToken cancellationToken)
        {
            int mapId = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
            (int x, int y) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);

            int cost = AddStuckTilePenalty(state, mapId, x, y);

            logger.LogInformation("[Navigator] {Reason} at map={MapId} ({X},{Y}); set tile cost {Cost}.", reason, mapId, x, y, cost);
        }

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

        internal static async Task WaitForWarpAsync(IBot bot, IReadOnlyList<int> destMapIds, int? destX, int? destY, TimeSpan stale, ILogger logger, CancellationToken cancellationToken)
        {
            IGameStateReader game = bot.State;
            IOverworldReader overworld = bot.Overworld;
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
            bot.RunMacroString("W.60");
            await bot.WaitForMacroAsync(cancellationToken);
        }

        // The field free (no app, no task, map up), so no route is planned from a bogus origin.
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
