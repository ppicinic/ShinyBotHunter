using ShinyBotHunter.Bot;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Service.Pointers;
using ShinyBotHunter.Util;
using System.Diagnostics;

namespace ShinyBotHunter.BotEvents
{
    // The start both static hunts share (docs/specs/static-encounter-milestones.md FR-16 to FR-20a): the gated save, which
    // both shiny endings also call. Each press is sent once and confirmed by the byte it writes (AGENTS rule 16; the bytes
    // are docs/research/static-encounter-milestones.md reading 3). A stop is the sentence the hunt stops with.
    public static class HgssStaticStart
    {
        internal const string SaveTouch = "S.125.75.3";
        internal const string SaveA = "W.5;H.A.6";
        internal const string SaveB = "W.5;H.B.6";

        // The direct read outside the snapshot (16 blocks), one request per poll: the save counter, the last good sector,
        // and the save app's task function and state. A value is null when its chain did not resolve; Seen is what the
        // stop sentence prints.
        private readonly record struct SaveRead(uint? Counter, uint? Sector, uint? AppFunction, uint? AppState, string Seen)
        {
            public bool AppAt(HgssPointerService a, uint state) => AppFunction == a.SaveAppTaskFunction && AppState == state;
        }

        // The gated save from a free field (FR-19, FR-20a): the Save touch, A at "Would you like to save the game?", A at
        // the overwrite question when there is one, nothing during the write, B at the idle start menu. Returns the new
        // save counter, or the stop. stale is how long a wait may read the same; writeStale is the write's (8.4 to 17.1 s).
        internal static async Task<(uint Counter, string? Stop)> SaveAsync(IBot bot, HgssPointerService a, TimeSpan stale, TimeSpan writeStale, CancellationToken ct)
        {
            var (_, free, stop) = await WaitAsync(bot, a, "a free field to save from",
                (s, r) => s.Screen == GameScreen.FieldFree && r.Counter is not null && r.Sector is not null, stale, ct);
            if (stop is not null) return (0, stop);
            uint before = free.Counter!.Value;
            uint after = before + 1;
            uint sector = free.Sector!.Value;

            await PressAsync(bot, SaveTouch, ct);
            if ((await WaitAsync(bot, a, "the start menu to open the save after the Save touch",
                (s, _) => s.Screen == GameScreen.FieldTask && s.TaskFunction == a.StartMenuTask && s.StartMenuState == a.StartMenuSaving, stale, ct)).Stop is { } touchStop)
                return (0, touchStop);

            // The save app's task, found through a chain seen in one session; no A until it reads the app at 4.
            if ((await WaitAsync(bot, a, "the save app to ask \"Would you like to save the game?\"",
                (_, r) => r.AppAt(a, a.SaveAppAskSave), stale, ct)).Stop is { } askStop)
                return (0, askStop);

            await PressAsync(bot, SaveA, ct);
            if ((await WaitAsync(bot, a, "the save app to take the first A",
                (_, r) => r.AppFunction == a.SaveAppTaskFunction && r.AppState is not null && r.AppState != a.SaveAppAskSave, stale, ct)).Stop is { } firstStop)
                return (0, firstStop);

            // A file with a save asks to overwrite it; a file with none starts the write on the first A.
            var (_, asked, askedStop) = await WaitAsync(bot, a, "the overwrite question or the save counter to rise",
                (_, r) => r.AppAt(a, a.SaveAppAskOverwrite) || r.Counter == after, stale, ct);
            if (askedStop is not null) return (0, askedStop);
            if (asked.Counter != after)
            {
                await PressAsync(bot, SaveA, ct);
                if ((await WaitAsync(bot, a, $"the save counter to rise to {after} after the second A",
                    (_, r) => r.Counter == after, stale, ct)).Stop is { } secondStop)
                    return (0, secondStop);
            }

            // Nothing is pressed while the game writes.
            if ((await WaitAsync(bot, a, $"the write to end (the last good sector to leave {sector})",
                (_, r) => r.Sector is not null && r.Sector != sector, writeStale, ct)).Stop is { } writeStop)
                return (0, writeStop);
            if ((await WaitAsync(bot, a, "the start menu to be idle after the write",
                (s, _) => s.Screen == GameScreen.FieldTask && s.TaskFunction == a.StartMenuTask && s.StartMenuState == a.StartMenuIdle, stale, ct)).Stop is { } idleStop)
                return (0, idleStop);

            await PressAsync(bot, SaveB, ct);
            if ((await WaitAsync(bot, a, "the field free after B from the start menu",
                (s, _) => s.Screen == GameScreen.FieldFree, stale, ct)).Stop is { } bStop)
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
            Func<GameSnapshot, SaveRead, bool> until, TimeSpan stale, CancellationToken ct)
        {
            GameSnapshot game = await bot.State.ReadAsync(ct);
            SaveRead save = await ReadSaveAsync(bot, a, ct);
            Stopwatch unchanged = Stopwatch.StartNew();
            while (!until(game, save))
            {
                if (unchanged.Elapsed >= stale)
                {
                    return (game, save, $"Waited for {waitingFor}; the game state stayed {game}, {save.Seen}.");
                }
                await Task.Delay(Constant.PollIntervalMs, ct);
                GameSnapshot nextGame = await bot.State.ReadAsync(ct);
                SaveRead nextSave = await ReadSaveAsync(bot, a, ct);
                if (nextGame != game || nextSave != save)
                {
                    Console.WriteLine($"[Static] {waitingFor}: {nextGame}, {nextSave.Seen}");
                    unchanged.Restart();
                }
                (game, save) = (nextGame, nextSave);
            }
            return (game, save, null);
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
