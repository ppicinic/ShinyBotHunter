using System.Globalization;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;

namespace ShinyBotHunter.Games.Rs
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

        public async Task<T> SaveViaStartMenuAsync<T>(IBot bot, RsPointerService pointers, int saveMenuActionId, string saveConfirmMacro, int menuWaitTimeoutMs, int pollIntervalMs,
            Func<Task<T>> saved, CancellationToken cancellationToken)
        {
            MenuState menu = await GameStateWait.PressThenAsync(bot, "T.Start",
                () => WaitForStartMenuAsync(bot, pointers, menuWaitTimeoutMs, pollIntervalMs, cancellationToken), cancellationToken);
            int target = menu.IndexOf(saveMenuActionId);
            // This call only validates, with its diagnostic message; the cursor then moves one verified step at a time.
            RsStartMenuService.StepsTo(menu, saveMenuActionId);
            logger.LogInformation("[StartMenu] Start menu: {Menu}; SAVE is at position {Target}.", menu.Describe(), target);

            await MoveCursorToAsync(bot, pointers, target, cancellationToken);

            return await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(GameFlavor.RS, saveConfirmMacro), saved, cancellationToken);
        }

        internal static async Task<GameSnapshot> OpenOnAsync(IBot bot, IGameStateReader game, RsPointerService addresses, int actionId,
            TimeSpan retryAfter, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            if (addresses.StartMenuInputTask is null)
            {
                throw new InvalidOperationException(
                    "The start menu's check needs a US Ruby or Sapphire ROM (game code AXVE or AXPE), so nothing was pressed.");
            }
            bool Open(GameSnapshot x) => x.Screen == GameScreen.FieldTask && x.TaskFunction == addresses.StartMenuInputTask && x.AppState == 0;
            Task<(GameSnapshot Confirmed, int Presses)> Press(string macro, string what, string by, GameSnapshot at, Func<GameSnapshot, bool> confirmed)
                => GameStateWait.PressConfirmedAsync(bot, game, macro, what, by, at, confirmed, retryAfter, stale, logger, ct, "StartMenu");

            GameSnapshot s = await GameStateWait.UntilAsync(game, "the field free before START", x => x.Screen == GameScreen.FieldFree, stale, logger, ct);
            (s, _) = await Press(RsPickupTakeEvent.Start, "START", "the start menu taking keys", s, Open);

            int target = Array.IndexOf(s.MenuEntries!.Split(','), actionId.ToString(CultureInfo.InvariantCulture));
            if (target < 0)
            {
                throw new InvalidOperationException(
                    $"Start menu has no entry with action id {actionId} (cursor {s.Prompt}, entries [{s.MenuEntries}]), so nothing was selected.");
            }
            while (s.Prompt != target)
            {
                int from = s.Prompt!.Value;
                (string macro, string name, int next) = from > target ? (RsPickupTakeEvent.Up, "Up", from - 1) : (RsPickupTakeEvent.Down, "Down", from + 1);
                (s, _) = await Press(macro, $"{name} on the start menu {from} -> {next}", $"start cursor {next}", s, x => Open(x) && x.Prompt == next);
            }
            return s;
        }

        // Each press is checked on the cursor before the next, so a swallowed press costs a retry instead of selecting
        // the wrong entry.
        private async Task MoveCursorToAsync(IBot bot, RsPointerService pointers, int target, CancellationToken cancellationToken)
        {
            const int MaxPresses = 24;
            MenuState menu = await ReadAsync(bot, pointers);
            for (int presses = 0; presses < MaxPresses; presses++)
            {
                if (menu.CursorPos == target)
                {
                    return;
                }

                menu = await GameStateWait.PressThenAsync(bot, menu.CursorPos < target ? "T.Down;W.15" : "T.Up;W.15",
                    () => ReadAsync(bot, pointers), cancellationToken);
            }

            throw new InvalidOperationException(
                $"Start-menu cursor would not settle on position {target} after {MaxPresses} presses " +
                $"({menu.Describe()}). Refusing to press A on whatever is highlighted.");
        }

        // Polls, not a fixed wait: read before it is populated, the menu looks identical to one without SAVE.
        private async Task<MenuState> WaitForStartMenuAsync(IBot bot, RsPointerService pointers, int menuWaitTimeoutMs, int pollIntervalMs, CancellationToken cancellationToken)
        {
            var (_, menu) = await GameStateWait.TryUntilAsync(() => ReadAsync(bot, pointers),
                m => m.Count > 0 && m.Count <= 10 && m.CursorPos < m.Count, stale: null, changed: null, cancellationToken,
                TimeSpan.FromMilliseconds(menuWaitTimeoutMs), TimeSpan.FromMilliseconds(pollIntervalMs));

            // Returned, not thrown, so StepsTo produces the failure with the menu contents in its message.
            return menu;
        }
    }
}
