using System.Diagnostics;
using ShinyBotHunter.Util;

namespace ShinyBotHunter.Games
{
    // The bounded waits of docs/specs/hgss-state-reader.md ("Stale-timeouts").
    public static class GameStateWait
    {
        // Reads until until holds, the read has not changed for stale, or deadline has passed; unbounded, until cancelled.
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
                await Task.Delay(interval ?? TimeSpan.FromMilliseconds(Constant.PollIntervalMs), ct);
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

        // The snapshot wait: logs each change, and throws where TryUntilAsync returns false.
        public static async Task<GameSnapshot> UntilAsync(
            IGameStateReader reader, string waitingFor, Func<GameSnapshot, bool> until, TimeSpan? stale, ILogger logger, CancellationToken ct)
        {
            var (matched, last) = await TryUntilAsync(() => reader.ReadAsync(ct), until, stale,
                next => logger.LogInformation("[GameState] {WaitingFor}: {Next}", waitingFor, next), ct);
            return matched ? last : throw new GameStateTimeoutException(waitingFor, last);
        }

        // For a menu the game builds only once the message above it has printed (the battle menu's "What will X do?", the
        // getter's Yes/No questions): waits until the printer is seen at the screen, or seenWithin has passed there (a
        // message that printed between two polls), then until the screen shows no printer. Returns that snapshot. A caller
        // that saw the screen first passes its stopwatch as atScreenSince. A zero seenWithin skips the first wait: the
        // screen alone is enough, and only a printer that is up at it is waited out (the battle menu, whose message prints
        // before the screen exists).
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

        // Macro prefixes that wait before a press, in frames, so frame drops do not shift them as a wait in milliseconds
        // would. The battle UI clears isTouchDisabled 5 frames after it builds a menu, so a press at the first snapshot that
        // shows the menu can land before input is accepted (pointer-discovery.md, "Battle menu input-ready gap").
        //
        // BattleMenuWait: Run, Fight, the move slot, and the getter's Yes/No (21, 34) once its question's printer has
        // cleared. ctx.sel turns 1 before the player's controller builds the menu, and the Yes/No menu is built only after
        // its question prints, so 10 frames, double the gap, also covers the build.
        public const string BattleMenuWait = "W.10;";

        // MenuWait: the gap alone, for the stat boxes, the forget-move screen, the evolution scene's touches and 35, the
        // summary app's touches and the field Yes.
        public const string MenuWait = "W.5;";

        // Presses, then polls up to confirm for the expected read; repeats up to attempts times.
        public static async Task<(bool Matched, T Last)> TryPressUntilAsync<T>(
            Func<Task<T>> read, Func<Task> press, Func<T, bool> expect, TimeSpan confirm, int attempts, CancellationToken ct)
        {
            T last = default!;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                await press();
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
                    await Task.Delay(Constant.PollIntervalMs, ct);
                }
            }
            return (false, last);
        }

        public static async Task<GameSnapshot> PressUntilAsync(
            IGameStateReader reader, Func<Task> press, string waitingFor, Func<GameSnapshot, bool> expect,
            TimeSpan confirm, int attempts, CancellationToken ct)
        {
            var (matched, last) = await TryPressUntilAsync(() => reader.ReadAsync(ct), press, expect, confirm, attempts, ct);
            return matched ? last : throw new GameStateTimeoutException(waitingFor, last);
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
