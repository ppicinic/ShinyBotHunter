using System.Diagnostics;

namespace ShinyBotHunter.Games.Hgss
{
    internal static class HgssFieldScript
    {
        internal static readonly TimeSpan ScriptStale = TimeSpan.FromSeconds(20);

        // The prompt-press values of LevelUpFlow: a press that has not landed after a second is pressed again.
        internal static readonly TimeSpan ScriptPressConfirm = TimeSpan.FromMilliseconds(1000);
        internal const int ScriptPressAttempts = 3;

        // The 20-frame settle means the next read already sees the press's effect.
        private const string PressA = "T.A;W.20";
        private const string PressB = "T.B;W.20";

        // std_trainer_approach: a sight trainer has seen the player (milestone-builder.md, a trainer's challenge).
        private const int TrainerApproachScript = 3739;

        // A up to the Yes at the menu, then B, which can't start a talk or answer a menu; with yesAtEveryMenu, A and Yes
        // throughout. No press while text draws, in movement, WaitStd, touch menu, bytecode, child tasks or a transition.
        internal static async Task<GameSnapshot> PressThroughScriptAsync(
            IBot bot, HgssPointerService addresses, string waitingFor, TimeSpan stale, ILogger logger, CancellationToken ct,
            Func<GameSnapshot, bool>? until = null, string pressA = PressA, string pressB = PressB, bool yesAtEveryMenu = false)
        {
            IGameStateReader game = bot.State;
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
                    await GameStateWait.PressUntilAsync(bot, game, GameStateWait.MenuWait + pressA, $"{waitingFor} Yes",
                        s => s.Native != addresses.MenuChoiceNative, ScriptPressConfirm, ScriptPressAttempts, ct);
                    logger.LogInformation("[Navigator] {WaitingFor}: Yes at the menu native", waitingFor);
                    yesGiven = !yesAtEveryMenu;
                }
                else if (native == addresses.PrintingNative)
                {
                    if (snapshot.AtTextArrow())
                    {
                        (_, int presses) = await GameStateWait.PressUntilAsync(bot, game, yesGiven ? pressB : pressA, $"{waitingFor} box",
                            s => s.Native != addresses.PrintingNative || !s.AtTextArrow() || s.TextCursor != snapshot.TextCursor,
                            ScriptPressConfirm, ScriptPressAttempts, ct);
                        logger.LogInformation("[Navigator] {WaitingFor}: {Key} at native 0x{Native:X8} (printer {Printer}) after {Presses} press(es)",
                            waitingFor, yesGiven ? "T.B" : "T.A", native, snapshot.TextPrinter, presses);
                    }
                }
                else if (native == addresses.WaitButtonNative || decompOnly || native == addresses.MenuChoiceNative)
                {
                    string macro = native == addresses.MenuChoiceNative ? GameStateWait.MenuWait + pressB : yesGiven ? pressB : pressA;
                    (_, int presses) = await GameStateWait.PressUntilAsync(bot, game, macro, $"{waitingFor} button",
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
            (GameSnapshot taken, int presses) = await GameStateWait.PressUntilAsync(bot, game, PressA, "the Repel message to take the A",
                s => !waitingForA(s), pressConfirm, ScriptPressAttempts, ct);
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
            IBot bot, HgssPointerService addresses, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            IGameStateReader game = bot.State;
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
                (GameSnapshot confirmed, int presses) = await GameStateWait.PressUntilAsync(bot, game, PressB, "the sign close",
                    taken, ScriptPressConfirm, ScriptPressAttempts, ct);
                logger.LogInformation("[Navigator] Sign: T.B at native 0x{Native:X8} after {Presses} press(es), confirmed by {Confirmed}", at.Native, presses, confirmed);
            }
        }
    }
}
