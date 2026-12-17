using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;
using System.Threading.Channels;

namespace ShinyBotHunter.Games.Hgss
{
    public class HgssNavigatorEvent : AbstractBotEvent<GameState>
    {
        private readonly PokemonStateReader reader;
        private readonly Func<string, Task> notifyStop;
        private readonly ILogger<HgssNavigatorEvent> logger;

        // Each poll is a party read plus decrypt, so this is far slower than the battle poll.
        private const int FaintPollIntervalMs = 1000;

        // Gap between a candidate poison event and the read that confirms it; the walk macro keeps running through it.
        private const int PoisonConfirmDelayMs = 250;

        private static readonly TimeSpan PartyReadWindow = TimeSpan.FromMilliseconds(750);

        // Gen 4's highest HP is 714 (Blissey at level 100), so a max HP above 999 means the read landed mid-rewrite.
        private const int MaxPossibleHp = 999;

        // The tile below the nurse's counter. Every HGSS center reuses one interior layout (*PC0101), so this tile
        // is right in all of them, as the graph's entrance node at (8,19) is.
        private const int PokemonCenterHealX = 8;
        private const int PokemonCenterHealY = 13;

        // Must outlast a warp transition, which freezes the coordinates for around a second.
        private const int StallTimeoutMs = 2500;

        // Large next to a step (1, or 2 through a turn) so A* detours, finite so the tile stays usable as the only way.
        private const int StuckTilePenalty = 25;

        private const int MaxBlockedRetries = 3;

        private static readonly TimeSpan ScriptStale = TimeSpan.FromSeconds(20);

        // A warp wait whose screen and map id have not changed for this long parks the bot.
        private static readonly TimeSpan WarpStale = TimeSpan.FromSeconds(15);

        // The prompt-press values of LevelUpFlow: a press that has not landed after a second is pressed again.
        private static readonly TimeSpan ScriptPressConfirm = TimeSpan.FromMilliseconds(1000);
        private const int ScriptPressAttempts = 3;

        // The 20-frame settle means the next read already sees the press's effect.
        private const string PressA = "T.A;W.20";
        private const string PressB = "T.B;W.20";

        // Faces the nurse and talks to her. The counter above the heal tile is a wall, so Up only turns.
        private const string StartNurseScriptMacro = "T.Up;W.5;T.A";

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

        // std_trainer_approach: a sight trainer has seen the player (milestone-builder.md, a trainer's challenge).
        private const int TrainerApproachScript = 3739;

        public HgssNavigatorEvent(PokemonStateReader reader, ShinyAlertService alerts, ILogger<HgssNavigatorEvent> logger) : this(reader, alerts.NotifyStopAsync, logger)
        {
        }

        // The test seam for the Discord boundary (AGENTS rule 2's exception).
        internal HgssNavigatorEvent(PokemonStateReader reader, Func<string, Task> notifyStop, ILogger<HgssNavigatorEvent> logger)
        {
            this.reader = reader;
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
                    await HealAtPokemonCenterAsync(state, session, logger, cancellationToken);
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
                state.NavigationPath.Add(BuildHealTileNode(state.NavigationPath[^1].Node.MapId));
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

        // Only MapId, X and Y are read back; the id follows the pathfinder's ids for nodes outside the graph (-1, -2).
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

        private static async Task HealAtPokemonCenterAsync(GameState state, HgssSession session, ILogger logger, CancellationToken cancellationToken)
        {
            logger.LogInformation("[Navigator] Healing with the script press loop");
            var addresses = session.Addresses;
            Func<string, Task> press = Press(state.Bot, cancellationToken);
            // Retried rather than settled first: an A eaten by the last step's animation is pressed again.
            await GameStateWait.PressUntilAsync(state.Bot.State, () => press(StartNurseScriptMacro), "the nurse's script to start",
                s => s.Screen == GameScreen.FieldTask && s.TaskFunction == addresses.RunScriptsTask,
                ScriptPressConfirm, ScriptPressAttempts, cancellationToken, dropped: s => s.Screen == GameScreen.FieldFree);
            await PressThroughScriptAsync(state.Bot.State, addresses, press, "the nurse's script", ScriptStale, logger, cancellationToken);
            state.SwapState(EventState.ReturnToStart);
        }

        private static Func<string, Task> Press(IBot bot, CancellationToken cancellationToken) => async macro =>
        {
            bot.RunMacroString(macro);
            await bot.WaitForMacroAsync(cancellationToken);
        };

        // A at each wait up to the Yes at the menu native, then B: it closes a message but can't start a talk or answer
        // a menu. No press while text draws, in movement, WaitStd, touch menu, bytecode, child tasks or a transition.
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
                // A press does not restart the clock, so a box that never closes under presses still times out.
                if (unchanged.Elapsed >= stale)
                {
                    throw new GameStateTimeoutException(waitingFor, snapshot);
                }
                // The heal animation runs only after Yes, so an A that raced onto the menu is not followed by another.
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
                    string macro = native == addresses.MenuChoiceNative ? GameStateWait.MenuWait + pressB : yesGiven ? pressB : pressA;
                    int presses = 0;
                    await GameStateWait.PressUntilAsync(game, () => { presses++; return press(macro); }, $"{waitingFor} button",
                        s => s.Native != native, ScriptPressConfirm, ScriptPressAttempts, ct);
                    logger.LogInformation("[Navigator] {WaitingFor}: {Key} at native 0x{Native:X8}{DecompOnly} after {Presses} press(es)", waitingFor,
                        yesGiven ? "T.B" : "T.A", native, decompOnly ? " (decomp-only)" : "", presses);
                }
                await Task.Delay(GameStateWait.PollIntervalMs, ct);
            }
        }

        // A sign is up: the field script runs one of the two sign natives. Read from the native, never the script id.
        internal static bool IsSign(GameSnapshot s, HgssPointerService addresses)
            => s.Screen == GameScreen.FieldTask && s.TaskFunction == addresses.RunScriptsTask
                && (s.Native == addresses.SignWaitNative || s.Native == addresses.SignPrintingNative);

        // In battle the snapshot carries no script, so a battle is never read as the challenge going on.
        internal static bool IsTrainerChallenge(GameSnapshot s, HgssPointerService addresses)
            => s.Screen == GameScreen.FieldTask && s.TaskFunction == addresses.RunScriptsTask && s.Script == TrainerApproachScript;

        internal static bool IsRepelMessage(GameSnapshot s, HgssPointerService hgss)
            => s.Screen == GameScreen.FieldTask && s.Script == hgss.RepelMessageScript;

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
            }, "the Repel message to take the A", s => !waitingForA(s), pressConfirm, ScriptPressAttempts, ct);
            await GameStateWait.UntilAsync(game, "the field free after the Repel message", s => s.Screen == GameScreen.FieldFree, stale, logger, ct);
            logger.LogInformation("[Repel] Repel's effect wore off: closed with {Presses} A, confirmed by {Taken}", presses, taken);
        }

        internal static Task<GameSnapshot> WaitForFieldFreeOrSignAsync(IGameStateReader game, HgssPointerService addresses, ILogger logger, CancellationToken ct)
            => GameStateWait.UntilAsync(game, "the overworld ready",
                s => s.Screen == GameScreen.FieldFree || IsSign(s, addresses) || IsRepelMessage(s, addresses)
                    || IsTrainerChallenge(s, addresses),
                TimeSpan.FromSeconds(10), logger, ct);

        // B only at the sign's wait native, or its printing native with the printer at the arrow; taken when that state
        // changes. Nothing is pressed while the board slides in or the text draws.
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
            var partyAtStart = await ReadPartySnapshotAsync(state.Bot, cancellationToken);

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
                        await ClearPoisonScriptAsync(state, session, logger, cancellationToken);
                        // The member that resolved is cured now, so a new snapshot stops it tripping the poll again.
                        partyAtStart = await ReadPartySnapshotAsync(state.Bot, cancellationToken);
                        continue;
                    }
                    if (outcome == SegmentOutcome.RepelMessage)
                    {
                        await CloseRepelMessageAsync(state.Bot, session.Addresses, ScriptStale, ScriptPressConfirm,
                            logger, cancellationToken);
                        continue;
                    }
                    if (outcome is SegmentOutcome.Blocked or SegmentOutcome.Sign)
                    {
                        // Closed before the cap check, so a route that gives up leaves no sign open.
                        if (outcome == SegmentOutcome.Sign)
                            await CloseSignAsync(state.Bot.State, session.Addresses, Press(state.Bot, cancellationToken),
                                ScriptStale, logger, cancellationToken);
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
                    await WaitForWarpAsync(state.Bot.State, state.Bot.Overworld, Press(state.Bot, cancellationToken),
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
                    await WaitForWarpAsync(state.Bot.State, state.Bot.Overworld, Press(state.Bot, cancellationToken),
                        [mapIdAfter], null, null, WarpStale, logger, cancellationToken);
                }

                if (macro is not null)
                {
                    var end = await WaitForSegmentEndAsync(state, session, partyAtStart, cancellationToken);
                    if (end == SegmentOutcome.CompletedUnderRepelMessage)
                    {
                        await CloseRepelMessageAsync(state.Bot, session.Addresses, ScriptStale, ScriptPressConfirm,
                            logger, cancellationToken);
                    }
                    else if (end == SegmentOutcome.Sign)
                    {
                        await CloseSignAsync(state.Bot.State, session.Addresses, Press(state.Bot, cancellationToken),
                            ScriptStale, logger, cancellationToken);
                        await RecoverFromBlockedSegmentAsync(state, "Walked under a sign", cancellationToken);
                    }
                    else if (end == SegmentOutcome.PoisonEvent)
                    {
                        await ClearPoisonScriptAsync(state, session, logger, cancellationToken);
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

        private async Task<SegmentOutcome> ExecuteSegmentMacroAsync(GameState state, HgssSession session, string macro, PartySnapshot partyAtStart, CancellationToken cancellationToken)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            state.Bot.RunMacroString(macro);

            Task macroTask = state.Bot.WaitForMacroAsync(cancellationToken);
            Task battleTask = WaitForBattleAsync(state.Bot, cts.Token);
            Task poisonTask = WaitForPoisonEventAsync(state.Bot, partyAtStart, cts.Token);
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
                    : IsTrainerChallenge(stopped.Value, session.Addresses) ? SegmentOutcome.Trainer
                    : IsRepelMessage(stopped.Value, session.Addresses) ? SegmentOutcome.RepelMessage
                    : SegmentOutcome.Sign;
            }

            return SegmentOutcome.Completed;
        }

        // Read after any warp wait, so that wait sees the door. The macro can answer done with the Repel message (taken
        // at its wait, so the close finds it there), a battle, a sign or the poison script up: the segment ends on it.
        private async Task<SegmentOutcome> WaitForSegmentEndAsync(GameState state, HgssSession session, PartySnapshot partyAtStart, CancellationToken cancellationToken)
        {
            var hgss = session.Addresses;
            GameSnapshot end = await WaitForSegmentSettledAsync(state.Bot.State, session, TimeSpan.FromSeconds(10), logger, cancellationToken);
            if (end.Screen == GameScreen.FieldFree) return SegmentOutcome.Completed;
            if (IsTrainerChallenge(end, hgss))
            {
                logger.LogInformation("[Navigator] Trainer challenge seen: {End}", end);
                return SegmentOutcome.Trainer;
            }
            if (IsRepelMessage(end, hgss))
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
                // The script on screen is the proof; the party read only names the member.
                var party = await ReadValidatedPartyWithRetriesAsync(state.Bot, cancellationToken);
                var poison = party is null ? null : FindPoisonEvent(party, partyAtStart);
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
                    : r.Snapshot.Screen is not (GameScreen.Transitioning or GameScreen.FieldTask or GameScreen.OtherApp) || IsSign(r.Snapshot, hgss)
                        || r.Snapshot.Script == hgss.SurvivePoisoningScript || (IsRepelMessage(r.Snapshot, hgss) && r.Snapshot.Native == hgss.WaitABPressNative)
                        || IsTrainerChallenge(r.Snapshot, hgss),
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
                GameSnapshot ready = await WaitForFieldFreeOrSignAsync(bot.State, addresses, logger, cancellationToken);
                if (ready.Screen != GameScreen.FieldFree)
                {
                    if (IsTrainerChallenge(ready, addresses))
                        logger.LogInformation("[Navigator] Trainer challenge seen: {Ready}", ready);
                    else if (IsRepelMessage(ready, addresses))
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

        // Seeing std_survive_poisoning first means the party diff saw the real message, not a garbage read.
        private static async Task ClearPoisonScriptAsync(GameState state, HgssSession session, ILogger logger, CancellationToken cancellationToken)
        {
            var addresses = session.Addresses;
            await GameStateWait.UntilAsync(state.Bot.State, "the survive-poisoning script",
                s => s.Screen == GameScreen.FieldTask && s.Script == addresses.SurvivePoisoningScript, ScriptStale, logger, cancellationToken);
            await PressThroughScriptAsync(state.Bot.State, addresses, Press(state.Bot, cancellationToken), "the survive-poisoning script",
                ScriptStale, logger, cancellationToken);
        }

        // Keyed by PID rather than slot, so a party reorder is not read as a state change.
        private record PartySnapshot(HashSet<uint> Alive, HashSet<uint> Poisoned);

        private record PoisonEvent(uint Pid, string Name, int Hp, int MaxHp, byte Status, string Reason)
        {
            public override string ToString() => $"{Name} pid={Pid:X8} hp={Hp}/{MaxHp} status=0x{Status:X2} ({Reason})";
        }

        // The battle stats block sits past the range the parser checksums, so a read during the game's rewrite comes
        // back "valid" with garbage: HP above max, or a status byte with a sleep counter and poison set at once.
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

        // Only one major status at a time, so the byte is clear, a sleep counter, or exactly one single-status bit.
        private static bool IsValidStatus(byte status)
        {
            if (status == 0)
                return true;
            if ((status & 0x07) != 0)
                return (status & 0xF8) == 0;
            return status == 0x08 || status == 0x10 || status == 0x20 || status == 0x40 || status == 0x80;
        }

        private async Task<PokemonState?> ReadValidatedPartyAsync(IBot bot)
        {
            PokemonState party;
            try
            {
                party = await reader.GetPartyState(bot);
            }
            catch (PartyReadUnavailableException ex)
            {
                // The emulator already retried per frame and gave up; retrying here adds nothing.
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

        // Every later poll is compared with this, so two reads must agree before a member counts as alive or poisoned;
        // a disagreement is left out, costing at most a missed event rather than a route aborted on garbage.
        private async Task<PartySnapshot> ReadPartySnapshotAsync(IBot bot, CancellationToken cancellationToken)
        {
            var first = await ReadValidatedPartyWithRetriesAsync(bot, cancellationToken);
            await Task.Delay(PoisonConfirmDelayMs, cancellationToken);
            var second = await ReadValidatedPartyWithRetriesAsync(bot, cancellationToken);
            if (first is null || second is null)
            {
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

        // A poison tick resolved: a poisoned member is cured (the game cures it at 1 HP), which puts dialogue up. Only
        // poisoned members are watched, as nothing else clears poison mid-walk.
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

        // Two reads must agree; the macro runs on across the gap, so an unconfirmed candidate costs only a log line.
        private async Task WaitForPoisonEventAsync(IBot bot, PartySnapshot partyAtStart, CancellationToken cancellationToken)
        {
            bool waitedOneInterval = false;
            // No stale: the segment's stall racer bounds the race; a losing poll is cancelled, not read as an event.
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
