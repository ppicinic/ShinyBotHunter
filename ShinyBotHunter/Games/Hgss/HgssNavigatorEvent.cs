using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;
using System.Threading.Channels;

namespace ShinyBotHunter.Games.Hgss
{
    public class HgssNavigatorEvent : AbstractBotEvent<GameState>
    {
        private readonly HgssPoisonWatch poisonWatch;
        private readonly HgssSegmentWalk segment;
        private readonly Func<string, Task> notifyStop;
        private readonly ILogger<HgssNavigatorEvent> logger;

        // Written when a route is planned, read by its later runs after a battle or Resume; one bot loop in sequence, no lock.
        private Capability routeCapability = new();

        // Large next to a step (1, or 2 through a turn) so A* detours, finite so the tile stays usable as the only way.
        private const int StuckTilePenalty = 25;

        private const int MaxBlockedRetries = 3;
        private const int MoveCut = 15;

        // A warp wait whose screen and map id have not changed for this long parks the bot.
        private static readonly TimeSpan WarpStale = TimeSpan.FromSeconds(15);

        public HgssNavigatorEvent(PokemonStateReader reader, ShinyAlertService alerts, ILogger<HgssNavigatorEvent> logger) : this(reader, alerts.NotifyStopAsync, logger)
        {
        }

        // The test seam for the Discord boundary (AGENTS rule 2's exception).
        internal HgssNavigatorEvent(PokemonStateReader reader, Func<string, Task> notifyStop, ILogger<HgssNavigatorEvent> logger)
        {
            this.poisonWatch = new HgssPoisonWatch(reader, logger);
            this.segment = new HgssSegmentWalk(this.poisonWatch, logger);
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
                OrchestratorEvent.ClearNavigation(state, "a stale-timeout", logger);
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
                routeCapability = await ReadCapabilityAsync(state.Bot, session, cancellationToken);
                var nodePath = await state.Bot.Profile.Pathfinding!.FindClosestPokemonCenter(mapId, x, y, routeCapability, (byte)facing);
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
                routeCapability = await ReadCapabilityAsync(state.Bot, session, cancellationToken);
                var nodePath = await state.Bot.Profile.Pathfinding!.FindNodePath(
                    mapId, x, y,
                    state.StartMapId, state.StartX, state.StartY,
                    routeCapability, (byte)facing);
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

        private async Task<Capability> ReadCapabilityAsync(IBot bot, HgssSession session, CancellationToken cancellationToken)
        {
            Stopwatch sinceStart = Stopwatch.StartNew();
            PokemonState? party = await poisonWatch.ReadValidatedPartyWithRetriesAsync(bot, cancellationToken);
            bool knowsCut = party is not null && party.PartyPokemon.Any(p => p is { IsEgg: false } && p.Moves.Any(m => m.Id == MoveCut));
            bool? hiveBadge = knowsCut ? await session.HasHiveBadgeAsync(cancellationToken) : null;
            Capability capability = new() { CanCut = hiveBadge == true };
            logger.LogInformation("[Navigator] Cut is {Available} (party move: {PartyMove}, Hive Badge: {HiveBadge}), read in {Ms} ms",
                capability.CanCut ? "available" : "not available",
                party is null ? "party not read" : knowsCut ? "yes" : "no",
                hiveBadge switch { null => "not read", true => "yes", false => "no" }, sinceStart.ElapsedMilliseconds);
            return capability;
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
            (int X, int Y)? clearedTree = null;

            while (state.NavigationPathIndex < path.Count - 1)
            {
                if (state.NavigationPathIndex != retriesForSegment)
                {
                    retriesForSegment = state.NavigationPathIndex;
                    blockedRetries = 0;
                }

                var (macro, tree, mapId, warpDest) = await PlanSegmentAsync(state, path, clearedTree, cancellationToken);
                clearedTree = null;
                var (outcome, advance) = await WalkSegmentAsync(state, session, macro, mapId, warpDest, partyAtStart, cancellationToken);
                if (tree is not null)
                    advance = 0;
                switch (outcome)
                {
                    case SegmentOutcome.Completed when tree is { } ahead:
                        var (gone, stop) = await HgssFieldMove.CutAsync(state.Bot, session, (ahead.X, ahead.Y), ahead.Direction,
                            HgssFieldScript.ScriptPressConfirm, HgssFieldMove.Stale, logger, cancellationToken);
                        if (stop is not null)
                        {
                            logger.LogWarning("[Navigator] stopped: {Sentence}", stop);
                            OrchestratorEvent.ClearNavigation(state, "a stop at a Cut tree", logger);
                            state.SwapState(EventState.Waiting);
                            return SegmentOutcome.Blocked;
                        }
                        if (gone)
                        {
                            clearedTree = (ahead.X, ahead.Y);
                            break;
                        }
                        SegmentOutcome left = await segment.WaitForSegmentEndAsync(state, session, partyAtStart, cancellationToken);
                        if (left == SegmentOutcome.Battle)
                            return SegmentOutcome.Battle;
                        if (left == SegmentOutcome.Trainer)
                        {
                            await StopForTrainerAsync(state, cancellationToken);
                            return SegmentOutcome.Trainer;
                        }
                        break;
                    case SegmentOutcome.Battle:
                        state.NavigationPathIndex += advance;
                        return SegmentOutcome.Battle;
                    case SegmentOutcome.Trainer:
                        await StopForTrainerAsync(state, cancellationToken);
                        return SegmentOutcome.Trainer;
                    case SegmentOutcome.PoisonEvent:
                        await HgssPoisonWatch.ClearPoisonScriptAsync(state, session, logger, cancellationToken);
                        // The member that resolved is cured now, so a new snapshot stops it tripping the poll again.
                        partyAtStart = await poisonWatch.ReadPartySnapshotAsync(state.Bot, cancellationToken);
                        break;
                    case SegmentOutcome.RepelMessage or SegmentOutcome.CompletedUnderRepelMessage:
                        await HgssFieldScript.CloseRepelMessageAsync(state.Bot, session.Addresses, HgssFieldScript.ScriptStale, HgssFieldScript.ScriptPressConfirm,
                            logger, cancellationToken);
                        break;
                    case SegmentOutcome.Blocked or SegmentOutcome.Sign:
                        // Closed before the cap check, so a route that gives up leaves no sign open.
                        if (outcome == SegmentOutcome.Sign)
                            await HgssFieldScript.CloseSignAsync(state.Bot, session.Addresses, HgssFieldScript.ScriptStale, logger, cancellationToken);
                        bool midWalk = advance == 0;
                        if (midWalk)
                        {
                            blockedRetries++;
                            if (blockedRetries > MaxBlockedRetries)
                            {
                                logger.LogWarning("[Navigator] Segment {Index} blocked {MaxBlockedRetries} times; abandoning the route.", state.NavigationPathIndex, MaxBlockedRetries);
                                return SegmentOutcome.Completed;
                            }
                        }
                        await RecoverFromBlockedSegmentAsync(state, outcome == SegmentOutcome.Sign ? "Walked under a sign" : "Movement blocked",
                            cancellationToken);
                        break;
                }

                state.NavigationPathIndex += advance;
            }

            return SegmentOutcome.Completed;
        }

        private async Task<(string? Macro, (int X, int Y, Direction Direction)? Tree, int MapId, Node? WarpDest)> PlanSegmentAsync(GameState state, List<NodePoint> path,
            (int X, int Y)? clearedTree, CancellationToken cancellationToken)
        {
            var toNode = path[state.NavigationPathIndex + 1].Node;

            var mapId = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
            var (x, y) = await state.Bot.Overworld.GetPositionAsync(cancellationToken);
            var facing = await state.Bot.Overworld.GetFacingAsync(cancellationToken);

            // The final M. stops on the destination's map id: coordinates reset there, so a coordinate target would hold forever.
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
            var (macro, tree) = state.Bot.Profile.Pathfinding!.PlanWalk(mapId, x, y, destX, destY, routeCapability, (byte)facing, destBotMapId, overshoot, PenaltiesForMap(state, mapId), clearedTree);
            logger.LogInformation("[Navigator] Macro: {Macro}", macro ?? "null");

            return (macro, tree, mapId, toNodeIsPortal && tree is null ? path[state.NavigationPathIndex + 2].Node : null);
        }

        private async Task<(SegmentOutcome Outcome, int Advance)> WalkSegmentAsync(GameState state, HgssSession session, string? macro, int mapId, Node? warpDest,
            HgssPoisonWatch.PartySnapshot partyAtStart, CancellationToken cancellationToken)
        {
            if (macro is not null)
            {
                var outcome = await segment.ExecuteSegmentMacroAsync(state, session, macro, partyAtStart, cancellationToken);
                if (outcome != SegmentOutcome.Completed)
                    return (outcome, 0);
            }

            int advance = 1;
            var mapIdAfter = (int)await state.Bot.Overworld.GetMapIdAsync(cancellationToken);
            if (warpDest is not null)
            {
                await HgssSegmentWalk.WaitForWarpAsync(state.Bot,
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
                await HgssSegmentWalk.WaitForWarpAsync(state.Bot, [mapIdAfter], null, null, WarpStale, logger, cancellationToken);
            }

            if (macro is null)
                return (SegmentOutcome.Completed, advance);
            return (await segment.WaitForSegmentEndAsync(state, session, partyAtStart, cancellationToken), advance);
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

        // The field free (no app, no task, map up), so no route is planned from a bogus origin.
        private static Task WaitForOverworldReadyAsync(IBot bot, ILogger logger, CancellationToken cancellationToken)
            => Overworld.WaitForReadyAsync(bot.State, logger, cancellationToken);
    }
}
