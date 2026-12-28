using System.Diagnostics;
using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Games
{
    // The bounded waits of docs/specs/hgss-state-reader.md ("Stale-timeouts").
    public static class GameStateWait
    {
        // Close to the frame rate (~30 fps): memory reads go over concurrent HTTP.
        public const int PollIntervalMs = 33;

        // Reads until until holds, the read is unchanged for stale, or deadline passes; unbounded, until cancelled.
        public static async Task<(bool Matched, T Last)> TryUntilAsync<T>(
            Func<Task<T>> read, Func<T, bool> until, TimeSpan? stale, Action<T>? changed, CancellationToken ct, TimeSpan? deadline = null,
            TimeSpan? interval = null)
        {
            Stopwatch sinceStart = Stopwatch.StartNew();
            T last = await read();
            Stopwatch unchanged = Stopwatch.StartNew();
            while (!until(last))
            {
                if (stale is not null && unchanged.Elapsed >= stale)
                {
                    return (false, last);
                }
                if (deadline is not null && sinceStart.Elapsed >= deadline)
                {
                    return (false, last);
                }
                await Task.Delay(interval ?? TimeSpan.FromMilliseconds(PollIntervalMs), ct);
                T next = await read();
                if (!EqualityComparer<T>.Default.Equals(next, last))
                {
                    changed?.Invoke(next);
                    unchanged.Restart();
                }
                last = next;
            }
            return (true, last);
        }

        public static async Task<GameSnapshot> UntilAsync(
            IGameStateReader reader, string waitingFor, Func<GameSnapshot, bool> until, TimeSpan? stale, ILogger logger, CancellationToken ct)
        {
            var (matched, last) = await TryUntilAsync(() => reader.ReadAsync(ct), until, stale,
                next => logger.LogInformation("[GameState] {WaitingFor}: {Next}", waitingFor, next), ct);
            return matched ? last : throw new GameStateTimeoutException(waitingFor, last);
        }

        internal static async Task<bool> AnswersWithinAsync(IMemoryClient memory, IPointerService addresses, string name, TimeSpan deadline, ILogger logger)
        {
            using CancellationTokenSource cts = new(deadline);
            try
            {
                await memory.ReadBytesAsync(addresses.Anchor, 1, cts.Token);
                return true;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
            {
                logger.LogWarning(ex, "[GameState] {Name} did not answer a read within {Seconds} s", name, deadline.TotalSeconds);
                return false;
            }
        }

        // For a menu built after its message prints: waits for a printer at the screen, or seenWithin there (the
        // message printed between polls), then for no printer. Zero seenWithin skips the first wait (message up first).
        public static async Task<GameSnapshot> WaitForPrinterSeenThenClearedAsync(
            IGameStateReader reader, string waitingFor, Func<GameSnapshot, bool> atScreen, TimeSpan seenWithin, TimeSpan stale, ILogger logger, CancellationToken ct,
            Stopwatch? atScreenSince = null)
        {
            await UntilAsync(reader, $"{waitingFor}'s message to start printing", s =>
            {
                if (!atScreen(s)) return false;
                atScreenSince ??= Stopwatch.StartNew();
                return s.TextPrinter is not null || atScreenSince.Elapsed >= seenWithin;
            }, stale, logger, ct);
            return await UntilAsync(reader, $"{waitingFor}'s message to print", s => atScreen(s) && s.TextPrinter is null, stale, logger, ct);
        }

        // Frames, so frame drops do not shift it. The battle UI clears isTouchDisabled 5 frames after building a menu
        // (pointer-discovery.md, "Battle menu input-ready gap"); 10 frames also cover the build after ctx.sel turns 1.
        public const string BattleMenuWait = "W.10;";

        // The 5-frame gap alone.
        public const string MenuWait = "W.5;";

        public static async Task<(bool Matched, T Last)> TryPressUntilAsync<T>(
            Func<Task<T>> read, Func<Task> press, Func<T, bool> expect, TimeSpan confirm, int attempts, CancellationToken ct,
            Func<T, bool>? dropped = null)
        {
            T last = default!;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (attempt == 0 || dropped is null || dropped(last))
                {
                    await press();
                }
                Stopwatch sincePress = Stopwatch.StartNew();
                while (true)
                {
                    last = await read();
                    if (expect(last))
                    {
                        return (true, last);
                    }
                    if (sincePress.Elapsed >= confirm)
                    {
                        break;
                    }
                    await Task.Delay(PollIntervalMs, ct);
                }
            }
            return (false, last);
        }

        public static async Task<GameSnapshot> PressUntilAsync(
            IGameStateReader reader, Func<Task> press, string waitingFor, Func<GameSnapshot, bool> expect,
            TimeSpan confirm, int attempts, CancellationToken ct, Func<GameSnapshot, bool>? dropped = null)
        {
            var (matched, last) = await TryPressUntilAsync(() => reader.ReadAsync(ct), press, expect, confirm, attempts, ct, dropped);
            return matched ? last : throw new GameStateTimeoutException(waitingFor, last);
        }

        // A snapshot still equal to at (screen and cursor) cursorWait after the press proves the key dropped, as each
        // confirming byte changes on the frame the key is read: sent once more, never a third; a changed one gets none.
        internal static async Task<(GameSnapshot Confirmed, int Presses)> PressConfirmedAsync(IBot bot, IGameStateReader reader,
            string macro, string what, string by, GameSnapshot at, Func<GameSnapshot, bool> confirmed, TimeSpan cursorWait,
            TimeSpan stale, ILogger logger, CancellationToken ct, string log = "RsBattle")
        {
            int presses = await PressAsync(bot, macro, ct);
            Stopwatch since = Stopwatch.StartNew();
            bool moved = false;
            GameSnapshot s = await GameStateWait.UntilAsync(reader, $"{by} after {what}",
                x => confirmed(x) || (moved |= x != at) || since.Elapsed >= cursorWait, stale, logger, ct);
            string dropped = "";
            if (!confirmed(s) && !moved)
            {
                presses += await PressAsync(bot, macro, ct);
                dropped = "; dropped, sent again";
            }
            if (!confirmed(s))
            {
                s = await GameStateWait.UntilAsync(reader, $"{by} after {what}", confirmed, stale, logger, ct);
            }
            logger.Log(dropped.Length == 0 ? LogLevel.Information : LogLevel.Warning, "[{Log}] {What}, {Ms} ms: confirmed by {By} ({Snapshot}){Dropped}", log, what, since.ElapsedMilliseconds, by, s, dropped);
            return (s, presses);
        }

        internal static async Task<(GameSnapshot Last, int Presses)> PressThenUntilAsync(IBot bot, IGameStateReader reader, string macro,
            string waitingFor, Func<GameSnapshot, bool> until, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            int presses = await PressAsync(bot, macro, ct);
            return (await UntilAsync(reader, waitingFor, until, stale, logger, ct), presses);
        }

        internal static async Task<(bool Matched, T Last, int Presses)> TryPressUntilAsync<T>(IBot bot, string macro,
            Func<Task<T>> read, Func<T, bool> expect, TimeSpan confirm, int attempts, CancellationToken ct,
            Func<T, bool>? dropped = null, Func<Task>? ready = null)
        {
            int presses = 0;
            var (matched, last) = await TryPressUntilAsync(read, async () =>
            {
                if (ready is not null)
                {
                    await ready();
                }
                presses++;
                await SendAsync(bot, macro, ct);
            }, expect, confirm, attempts, ct, dropped);
            return (matched, last, presses);
        }

        internal static async Task<(GameSnapshot Last, int Presses)> PressUntilAsync(IBot bot, IGameStateReader reader, string macro,
            string waitingFor, Func<GameSnapshot, bool> expect, TimeSpan confirm, int attempts, CancellationToken ct,
            Func<GameSnapshot, bool>? dropped = null)
        {
            var (matched, last, presses) = await TryPressUntilAsync(bot, macro, () => reader.ReadAsync(ct), expect, confirm, attempts, ct, dropped);
            return matched ? (last, presses) : throw new GameStateTimeoutException(waitingFor, last);
        }

        internal static async Task PressThenAsync(IBot bot, string macro, Func<Task> check, CancellationToken ct = default)
        {
            await SendAsync(bot, macro, ct);
            await check();
        }

        internal static async Task<T> PressThenAsync<T>(IBot bot, string macro, Func<Task<T>> check, CancellationToken ct = default)
        {
            await SendAsync(bot, macro, ct);
            return await check();
        }

        internal static Task<T> WalkAsync<T>(IBot bot, string macro, Func<Task, Task<T>> race, CancellationToken ct = default) =>
            race(SendAsync(bot, macro, ct));

        internal static Task<T> SeekAsync<T>(IBot bot, string macro, Func<Task<T>> until) => RepeatAsync(bot, macro, until);

        internal static Task<T> RepeatUntilAsync<T>(IBot bot, string macro, Func<Task<T>> until) => RepeatAsync(bot, macro, until);

        private static async Task<T> RepeatAsync<T>(IBot bot, string macro, Func<Task<T>> until)
        {
            bot.RunRepeatMacro(macro);
            try
            {
                return await until();
            }
            finally
            {
                bot.ClearMacro();
            }
        }

        private static async Task<int> PressAsync(IBot bot, string macro, CancellationToken ct)
        {
            await SendAsync(bot, macro, ct);
            return macro.Split(';').Length;
        }

        private static Task SendAsync(IBot bot, string macro, CancellationToken ct)
        {
            bot.RunMacroString(macro);
            return bot.WaitForMacroAsync(ct);
        }
    }

    public class GameStateTimeoutException : Exception
    {
        public string WaitingFor { get; }

        public GameSnapshot Last { get; }

        public GameStateTimeoutException(string waitingFor, GameSnapshot last)
            : base($"Waited for {waitingFor}; the game state stayed {last}")
        {
            WaitingFor = waitingFor;
            Last = last;
        }
    }
}
