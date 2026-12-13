using ShinyBotHunter.Bot;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.BotEvents
{
    // The start both static hunts share (docs/specs/static-encounter-milestones.md FR-16 to FR-20a): the walk to the
    // anchor, the turn and the gated save, which both shiny endings also call. Each press is sent once and confirmed by the byte it writes (AGENTS rule 16; the bytes
    // are docs/research/static-encounter-milestones.md reading 3). A stop is the sentence the hunt stops with.
    public static class HgssStaticStart
    {
        internal const string SaveTouch = "S.125.75.3";
        internal const string SaveA = "W.5;H.A.6";
        internal const string SaveB = "W.5;H.B.6";

        // How long a gate may read the same at the anchor (the trio's menu value), and the write's (7.1 to 17.5 s in
        // reading 3).
        internal static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);
        internal static readonly TimeSpan WriteStale = TimeSpan.FromSeconds(120);

        // The turn read facing 0 after 0.20 s with the tile unchanged (reading 5).
        private static readonly TimeSpan TurnConfirm = TimeSpan.FromSeconds(1);

        // The turn's presses in all, the first included, each sent only after the one before is read as dropped (FR-18).
        internal const int TurnPresses = 3;

        private const uint MainOverlayManager = 0x0211186C;
        private const int OverlayExecOffset = 0x04;
        private const uint IntroMovieMain = 0x021E6C09;
        private const int IntroSkipAllowedOffset = 0x628;

        internal static readonly TimeSpan IntroDeadline = TimeSpan.FromSeconds(35);

        internal static async Task<string?> WaitForIntroAsync(IBot bot, HgssPointerService a, TimeSpan deadline, CancellationToken ct)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync<(bool Gate, string Seen)>(async () =>
            {
                ChainBlockResult[] read = await bot.ReadChainBlocksAsync(new[]
                {
                    new ChainBlockRequest(MainOverlayManager, new[] { OverlayExecOffset }, 4),
                    new ChainBlockRequest(MainOverlayManager, new[] { a.AppDataOffset, IntroSkipAllowedOffset }, 1),
                }, ct: ct);
                if (read[0].Status != ChainBlockStatus.Ok)
                {
                    return (false, $"overlay manager {Fault(read[0])}");
                }
                uint exec = BitConverter.ToUInt32(read[0].Bytes, 0);
                if (read[1].Status != ChainBlockStatus.Ok)
                {
                    return (false, $"exec 0x{exec:X8}, skipAllowed {Fault(read[1])}");
                }
                byte skipAllowed = read[1].Bytes[0];
                return (exec == IntroMovieMain && skipAllowed == 1, $"exec 0x{exec:X8}, skipAllowed {skipAllowed}");
            }, v => v.Gate, stale: null, changed: null, ct, deadline);
            return matched ? null
                : $"{bot.GameFileName}: the intro did not start taking keys within {deadline.TotalSeconds:0.#} s; last seen {last.Seen}. Nothing was pressed.";
        }

        // The shared start (FR-16, FR-17, FR-19): the caller's walk, the tile check, the turn, the save, the flush. walk
        // returns a phrase naming the walker for the stop sentence. Null at the anchor, saved; otherwise the stop.
        internal static async Task<string?> RunAsync(IBot bot, HgssPointerService a, StaticLocation location, Func<Task<string>> walk,
            ILogger logger, CancellationToken ct)
        {
            Anchor anchor = location.Anchor;
            string walker = await walk();
            ushort map = await bot.Overworld.GetMapIdAsync(ct);
            (short x, short y) = await bot.Overworld.GetPositionAsync(ct);
            if (map != anchor.Map || x != anchor.X || y != anchor.Y)
            {
                return $"The walk to {location.Name}'s anchor ended on map {map}, tile ({x}, {y}), {walker}; " +
                    $"the anchor is map {anchor.Map}, tile ({anchor.X}, {anchor.Y}).";
            }
            if (await TurnAsync(bot, location, TurnConfirm, Stale, logger, ct) is { } turnStop)
            {
                return turnStop;
            }
            var (counter, saveStop) = await SaveAsync(bot, a, Stale, WriteStale, logger, ct);
            if (saveStop is not null)
            {
                return saveStop;
            }
            await bot.FlushSave(ct);
            logger.LogInformation("[Static] saved at the anchor map {Map} ({X}, {Y}), save {Counter}", anchor.Map, anchor.X, anchor.Y, counter);
            return null;
        }

        // The turn to the anchor's facing (FR-18): nothing when the player already faces it, otherwise H.<facing>.3 from a
        // free field, confirmed by the facing read being the anchor's with the tile unchanged. Pressed again only while
        // the facing is still the old one on the same tile; a step, another facing or TurnPresses dropped presses stop.
        internal static async Task<string?> TurnAsync(IBot bot, StaticLocation location, TimeSpan confirm, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            Direction before = await bot.Overworld.GetFacingAsync(ct);
            if (before == location.Facing)
            {
                return null;
            }
            (short X, short Y) tile = await bot.Overworld.GetPositionAsync(ct);
            string turn = $"The turn to face {location.Facing.ToString().ToLowerInvariant()}";
            try
            {
                var (matched, last) = await GameStateWait.TryPressUntilAsync(
                    async () => (Facing: await bot.Overworld.GetFacingAsync(ct), Tile: await bot.Overworld.GetPositionAsync(ct)),
                    async () =>
                    {
                        await GameStateWait.UntilAsync(bot.State, "a free field to turn in", s => s.Screen == GameScreen.FieldFree, stale, logger, ct);
                        await PressAsync(bot, $"H.{location.Facing}.3", ct);
                    },
                    v => v.Tile != tile || v.Facing != before, confirm, TurnPresses, ct);
                if (!matched)
                {
                    return $"{turn} was not taken after {TurnPresses} presses: map {await bot.Overworld.GetMapIdAsync(ct)}, tile ({tile.X}, {tile.Y}), " +
                        $"facing {last.Facing.ToString().ToLowerInvariant()}.";
                }
                if (last.Tile != tile)
                {
                    return $"{turn} moved the player to ({last.Tile.X}, {last.Tile.Y}).";
                }
                if (last.Facing != location.Facing)
                {
                    return $"{turn} left the player on map {await bot.Overworld.GetMapIdAsync(ct)}, tile ({tile.X}, {tile.Y}), " +
                        $"facing {last.Facing.ToString().ToLowerInvariant()}.";
                }
                return null;
            }
            catch (GameStateTimeoutException ex)
            {
                // Its message already names what was awaited and the state that stayed.
                return ex.Message;
            }
        }

        // The direct read outside the snapshot (16 blocks), one request per poll: the save counter, the last good sector,
        // and the save app's task function and state. A value is null when its chain did not resolve; Seen is what the
        // stop sentence prints.
        private readonly record struct SaveRead(uint? Counter, uint? Sector, uint? AppFunction, uint? AppState, string Seen)
        {
            public bool AppAt(HgssPointerService a, uint state) => AppFunction == a.SaveAppTaskFunction && AppState == state;
        }

        // The gated save from a free field (FR-19, FR-20a): the Save touch, A at "Would you like to save the game?", A at
        // the overwrite question when there is one, nothing during the write, B at the idle start menu. Returns the new
        // save counter, or the stop. stale is how long a wait may read the same; writeStale is the write's (7.1 to 17.5 s).
        internal static async Task<(uint Counter, string? Stop)> SaveAsync(IBot bot, HgssPointerService a, TimeSpan stale, TimeSpan writeStale, ILogger logger, CancellationToken ct)
        {
            var (_, free, stop) = await WaitAsync(bot, a, "a free field to save from",
                (s, r) => s.Screen == GameScreen.FieldFree && r.Counter is not null && r.Sector is not null, stale, logger, ct);
            if (stop is not null) return (0, stop);
            uint before = free.Counter!.Value;
            uint after = before + 1;
            uint sector = free.Sector!.Value;

            await PressAsync(bot, SaveTouch, ct);
            if ((await WaitAsync(bot, a, "the start menu to open the save after the Save touch",
                (s, _) => s.Screen == GameScreen.FieldTask && s.TaskFunction == a.StartMenuTask && s.StartMenuState == a.StartMenuSaving, stale, logger, ct)).Stop is { } touchStop)
                return (0, touchStop);

            // The save app's task, found through a chain seen in one session; no A until it reads the app at 4.
            if ((await WaitAsync(bot, a, "the save app to ask \"Would you like to save the game?\"",
                (_, r) => r.AppAt(a, a.SaveAppAskSave), stale, logger, ct)).Stop is { } askStop)
                return (0, askStop);

            await PressAsync(bot, SaveA, ct);
            if ((await WaitAsync(bot, a, "the save app to take the first A",
                (_, r) => r.AppFunction == a.SaveAppTaskFunction && r.AppState is not null && r.AppState != a.SaveAppAskSave, stale, logger, ct)).Stop is { } firstStop)
                return (0, firstStop);

            // A file with a save asks to overwrite it; a file with none starts the write on the first A.
            var (_, asked, askedStop) = await WaitAsync(bot, a, "the overwrite question or the save counter to rise",
                (_, r) => r.AppAt(a, a.SaveAppAskOverwrite) || r.Counter == after, stale, logger, ct);
            if (askedStop is not null) return (0, askedStop);
            if (asked.Counter != after)
            {
                await PressAsync(bot, SaveA, ct);
                if ((await WaitAsync(bot, a, $"the save counter to rise to {after} after the second A",
                    (_, r) => r.Counter == after, stale, logger, ct)).Stop is { } secondStop)
                    return (0, secondStop);
            }

            // Nothing is pressed while the game writes.
            if ((await WaitAsync(bot, a, $"the write to end (the last good sector to leave {sector})",
                (_, r) => r.Sector is not null && r.Sector != sector, writeStale, logger, ct)).Stop is { } writeStop)
                return (0, writeStop);
            if ((await WaitAsync(bot, a, "the start menu to be idle after the write",
                (s, _) => s.Screen == GameScreen.FieldTask && s.TaskFunction == a.StartMenuTask && s.StartMenuState == a.StartMenuIdle, stale, logger, ct)).Stop is { } idleStop)
                return (0, idleStop);

            await PressAsync(bot, SaveB, ct);
            if ((await WaitAsync(bot, a, "the field free after B from the start menu",
                (s, _) => s.Screen == GameScreen.FieldFree, stale, logger, ct)).Stop is { } bStop)
                return (0, bStop);
            return (after, null);
        }

        private static async Task PressAsync(IBot bot, string macro, CancellationToken ct)
        {
            bot.RunMacroString(macro);
            await bot.WaitForMacroAsync(ct);
        }

        // Polls the snapshot and the direct read until until holds, cancellation, or both stay the same for stale; the stop
        // names the wait and everything read.
        private static async Task<(GameSnapshot Game, SaveRead Save, string? Stop)> WaitAsync(IBot bot, HgssPointerService a, string waitingFor,
            Func<GameSnapshot, SaveRead, bool> until, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync(
                async () => (Game: await bot.State.ReadAsync(ct), Save: await ReadSaveAsync(bot, a, ct)),
                v => until(v.Game, v.Save), stale,
                next => logger.LogInformation("[Static] {WaitingFor}: {Game}, {Seen}", waitingFor, next.Game, next.Save.Seen), ct);
            return (last.Game, last.Save, matched ? null : $"Waited for {waitingFor}; the game state stayed {last.Game}, {last.Save.Seen}.");
        }

        private static async Task<SaveRead> ReadSaveAsync(IMemoryClient memory, HgssPointerService a, CancellationToken ct)
        {
            ChainBlockResult[] read = await memory.ReadChainBlocksAsync(new[]
            {
                new ChainBlockRequest(a.Anchor, new[] { a.SaveDataOffset, a.SaveCounterOffset }, 4),
                new ChainBlockRequest(a.Anchor, new[] { a.SaveDataOffset, a.LastGoodSectorOffset }, 2),
                new ChainBlockRequest(a.SaveAppTaskRoot, new[] { a.SaveAppTaskOffset, a.SaveAppTaskFunctionOffset }, 4),
                new ChainBlockRequest(a.SaveAppTaskRoot, new[] { a.SaveAppTaskOffset, a.SaveAppDataOffset, a.SaveAppStateOffset }, 4),
            }, ct: ct);
            uint? counter = read[0].Status == ChainBlockStatus.Ok ? BitConverter.ToUInt32(read[0].Bytes, 0) : null;
            uint? sector = read[1].Status == ChainBlockStatus.Ok ? BitConverter.ToUInt16(read[1].Bytes, 0) : null;
            uint? function = read[2].Status == ChainBlockStatus.Ok ? BitConverter.ToUInt32(read[2].Bytes, 0) : null;
            uint? state = read[3].Status == ChainBlockStatus.Ok ? BitConverter.ToUInt32(read[3].Bytes, 0) : null;

            string app = function is null ? Fault(read[2])
                : function != a.SaveAppTaskFunction ? $"function 0x{function.Value:X8}"
                : state is null ? Fault(read[3])
                : $"state {state}";
            string seen = $"save counter {counter?.ToString() ?? Fault(read[0])}, " +
                $"last good sector {sector?.ToString() ?? Fault(read[1])}, save app {app}";
            return new SaveRead(counter, sector, function, state, seen);
        }

        private static string Fault(ChainBlockResult read) => $"{read.Status} at hop {read.Hop}";
    }
}
