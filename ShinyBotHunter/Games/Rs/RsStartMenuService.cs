using System.Globalization;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;

namespace ShinyBotHunter.Games.Rs
{
    // The menu grows as things are unlocked and its cursor remembers where it was left, so SAVE is found by reading the
    // entry list, count and cursor, never by a fixed key sequence.
    public class RsStartMenuService
    {
        private readonly ILogger<RsStartMenuService> logger;

        public RsStartMenuService(ILogger<RsStartMenuService> logger)
        {
            this.logger = logger;
        }

        public async Task<T> SaveViaStartMenuAsync<T>(IBot bot, RsPointerService pointers, int saveMenuActionId, string saveConfirmMacro, TimeSpan stale,
            Func<Task<T>> saved, CancellationToken cancellationToken)
        {
            GameSnapshot menu = await OpenOnAsync(bot, new RsStateReader(bot, pointers, trainingReads: true), pointers, saveMenuActionId,
                RsPickupTakeEvent.RetryAfter, stale, logger, cancellationToken);
            logger.LogInformation("[StartMenu] Start menu: cursor {Cursor}, entries [{Entries}]; SAVE is at position {Target}.", menu.Prompt, menu.MenuEntries, menu.Prompt);

            return await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(GameFlavor.RS, saveConfirmMacro), saved, cancellationToken);
        }

        // START is checked on the input task, as the count and cursor keep their values after the menu closes (rs-pickup.md).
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
    }
}
