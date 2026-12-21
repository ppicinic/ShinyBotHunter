namespace ShinyBotHunter.Games.Hgss
{
    internal enum SegmentOutcome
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

    internal sealed class HgssSegmentWalk(HgssPoisonWatch poisonWatch, ILogger logger)
    {
        // Must outlast a warp transition, which freezes the coordinates for around a second.
        private const int StallTimeoutMs = 2500;

        internal async Task<SegmentOutcome> ExecuteSegmentMacroAsync(GameState state, HgssSession session, string macro, HgssPoisonWatch.PartySnapshot partyAtStart, CancellationToken cancellationToken)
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
        internal async Task<SegmentOutcome> WaitForSegmentEndAsync(GameState state, HgssSession session, HgssPoisonWatch.PartySnapshot partyAtStart, CancellationToken cancellationToken)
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

        private async Task WaitForBattleAsync(IBot bot, CancellationToken cancellationToken)
        {
            await GameStateWait.UntilAsync(bot.State, "a battle",
                s => s.Screen is not (GameScreen.Transitioning or GameScreen.FieldFree or GameScreen.FieldTask or GameScreen.OtherApp),
                stale: null, logger, cancellationToken);
        }
    }
}
