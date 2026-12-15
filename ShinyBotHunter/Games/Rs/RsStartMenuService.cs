using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.Service
{
    // The menu grows as things are unlocked and its cursor remembers where it was left, so SAVE is found by reading the
    // entry list, count and cursor, never by a fixed key sequence.
    public class RsStartMenuService
    {
        // The actions array is fixed-size regardless of how many entries are in use.
        private const int ActionsLength = 10;

        private readonly ILogger<RsStartMenuService> logger;

        public RsStartMenuService(ILogger<RsStartMenuService> logger)
        {
            this.logger = logger;
        }

        public record MenuState(int CursorPos, int Count, byte[] Actions)
        {
            public int IndexOf(int actionId) => Array.IndexOf(Actions, (byte)actionId, 0, Math.Min(Count, Actions.Length));

            public string Describe() => $"cursor {CursorPos}, {Count} entries [{string.Join(", ", Actions.Take(Count))}]";
        }

        public async Task<MenuState> ReadAsync(IMemoryClient memory, RsPointerService addresses)
        {
            byte cursor = await memory.ReadByteAsync(addresses.StartMenuCursorPos);
            byte count = await memory.ReadByteAsync(addresses.StartMenuActionCount);
            byte[] actions = await memory.ReadBytesAsync(addresses.StartMenuActions, ActionsLength);
            return new MenuState(cursor, count, actions);
        }

        // Negative means press Up. Throws with the menu contents rather than let A land on whatever is highlighted,
        // which here could open the bag or the option screen.
        public static int StepsTo(MenuState menu, int actionId)
        {
            if (menu.Count <= 0 || menu.Count > ActionsLength)
            {
                throw new InvalidOperationException(
                    $"Start menu reports {menu.Count} entries, which is not a menu that is open and populated. " +
                    "Either it has not been opened yet, or the read landed mid-write.");
            }

            int target = menu.IndexOf(actionId);
            if (target < 0)
            {
                throw new InvalidOperationException(
                    $"Start menu has no entry with action id {actionId} ({menu.Describe()}). " +
                    "Either the menu is not the one expected, or SaveMenuActionId is wrong for this game.");
            }

            if (menu.CursorPos < 0 || menu.CursorPos >= menu.Count)
            {
                throw new InvalidOperationException(
                    $"Start menu cursor is at {menu.CursorPos}, outside its {menu.Count} entries ({menu.Describe()}).");
            }

            return target - menu.CursorPos;
        }

        public static string BuildCursorMacro(int steps, int framesBetween = 8)
        {
            if (steps == 0) return string.Empty;

            string button = steps > 0 ? "Down" : "Up";
            int count = Math.Abs(steps);
            var parts = new List<string>(count * 2);
            for (int i = 0; i < count; i++)
            {
                parts.Add($"T.{button}");
                parts.Add($"W.{framesBetween}");
            }
            return string.Join(";", parts);
        }

        public async Task SaveViaStartMenuAsync(IBot bot, RsPointerService pointers, int saveMenuActionId, string saveConfirmMacro, int menuWaitTimeoutMs, int pollIntervalMs, CancellationToken cancellationToken)
        {
            bot.RunMacroString("T.Start");
            await bot.WaitForMacroAsync(cancellationToken);

            MenuState menu = await WaitForStartMenuAsync(bot, pointers, menuWaitTimeoutMs, pollIntervalMs, cancellationToken);
            int target = menu.IndexOf(saveMenuActionId);
            // This call only validates, with its diagnostic message; the cursor then moves one verified step at a time.
            RsStartMenuService.StepsTo(menu, saveMenuActionId);
            logger.LogInformation("[StartMenu] Start menu: {Menu}; SAVE is at position {Target}.", menu.Describe(), target);

            await MoveCursorToAsync(bot, pointers, target, cancellationToken);

            bot.RunMacroString(MacroRegistry.Instance.GetMacro(GameFlavor.RS, saveConfirmMacro));
            await bot.WaitForMacroAsync(cancellationToken);
        }

        // Each press is checked on the cursor before the next, so a swallowed press costs a retry instead of selecting
        // the wrong entry.
        private async Task MoveCursorToAsync(IBot bot, RsPointerService pointers, int target, CancellationToken cancellationToken)
        {
            const int MaxPresses = 24;
            for (int presses = 0; presses < MaxPresses; presses++)
            {
                MenuState menu = await ReadAsync(bot, pointers);
                if (menu.CursorPos == target)
                {
                    return;
                }

                bot.RunMacroString(menu.CursorPos < target ? "T.Down;W.15" : "T.Up;W.15");
                await bot.WaitForMacroAsync(cancellationToken);
            }

            MenuState final = await ReadAsync(bot, pointers);
            throw new InvalidOperationException(
                $"Start-menu cursor would not settle on position {target} after {MaxPresses} presses " +
                $"({final.Describe()}). Refusing to press A on whatever is highlighted.");
        }

        // Polls, not a fixed wait: read before it is populated, the menu looks identical to one without SAVE.
        private async Task<MenuState> WaitForStartMenuAsync(IBot bot, RsPointerService pointers, int menuWaitTimeoutMs, int pollIntervalMs, CancellationToken cancellationToken)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(menuWaitTimeoutMs);
            MenuState menu = await ReadAsync(bot, pointers);

            while (DateTime.UtcNow < deadline && !cancellationToken.IsCancellationRequested)
            {
                if (menu.Count > 0 && menu.Count <= 10 && menu.CursorPos < menu.Count)
                {
                    return menu;
                }
                await Task.Delay(pollIntervalMs, cancellationToken);
                menu = await ReadAsync(bot, pointers);
            }

            // Returned, not thrown, so StepsTo produces the failure with the menu contents in its message.
            return menu;
        }
    }
}
