namespace ShinyBotHunter.Games.Hgss
{
    // Presses and gates: docs/research/phone-stones.md. The ring, the Pokégear and the snapshot are read on separate
    // frames, so no gate or drop test combines two of them. No script and no stop: the ring ended unanswered.
    internal static class HgssPhoneCall
    {
        private const string X = "H.X.4";
        private const string PokegearTouch = "S.40.160.4";
        private const string A = "H.A.4";
        private const string CloseTouch = "S.232.180.4";

        private const int CallPlaying = 1;
        private const int CallWaitingForButton = 2;
        private const int PhoneContactList = 1;

        private const string GameState = "the game state";
        private const string Pokegear = "the Pokégear";

        internal static async Task<(ushort? Script, string? Stop)> AnswerAsync(
            IBot bot, byte contact, TimeSpan stale, TimeSpan pressConfirm, ILogger logger, CancellationToken ct)
        {
            try
            {
                await GameStateWait.UntilAsync(bot.State, $"a free field to answer contact {contact} from", IsFree, stale, logger, ct);
                var (open, xPresses, xStop) = await PressXAsync(bot, contact, pressConfirm, ct);
                LogResent(logger, "X", xPresses);
                if (!open) return (null, xStop);

                await GameStateWait.UntilAsync(bot.State, "the start menu to be idle after X", IsMenuIdle, stale, logger, ct);
                var (ringing, ringStop) = await ReadRingingAsync(bot, contact, "the POKéGEAR touch", ct);
                if (ringStop is not null) return (null, ringStop);
                if (!ringing) return (null, await CloseMenuAsync(bot, stale, pressConfirm, logger, ct));

                if (await PressAsync(bot, "POKéGEAR", PokegearTouch, GameState, () => bot.State.ReadAsync(ct), IsMenuIdle, pressConfirm, logger, ct) is { } touchStop)
                    return (null, touchStop);
                var (call, callStop) = await WaitForPokegearAsync(bot, $"contact {contact}'s call after the POKéGEAR touch",
                    g => g.CallState == CallPlaying && g.Caller == contact, stale, ct);
                if (callStop is not null) return (null, callStop);

                string? stop = await PressThroughBoxesAsync(bot, stale, pressConfirm, logger, ct)
                    ?? await HangUpAsync(bot, stale, pressConfirm, logger, ct)
                    ?? await CloseMenuAsync(bot, stale, pressConfirm, logger, ct);
                return stop is null ? (call.Script, null) : (null, stop);
            }
            catch (GameStateTimeoutException ex)
            {
                return (null, ex.Message);
            }
        }

        private static bool IsFree(GameSnapshot s) => s.Screen == GameScreen.FieldFree;

        private static bool IsMenuIdle(GameSnapshot s) => s.StartMenuState == HgssSession.Table.StartMenuIdle;

        private static async Task<(bool Open, int Presses, string? Stop)> PressXAsync(IBot bot, byte contact, TimeSpan pressConfirm, CancellationToken ct)
        {
            for (int presses = 1; ; presses++)
            {
                var (ringing, ringStop) = await ReadRingingAsync(bot, contact, "X", ct);
                if (!ringing) return (false, presses - 1, ringStop);
                var (open, last, _) = await GameStateWait.TryPressUntilAsync(bot, X, () => bot.State.ReadAsync(ct),
                    s => s.TaskFunction == HgssSession.Table.StartMenuTask, pressConfirm, 1, ct);
                if (open) return (true, presses, null);
                if (!IsFree(last) || presses == HgssFieldScript.ScriptPressAttempts)
                    return (false, presses, $"Waited for the start menu after X; the game state stayed {last}.");
            }
        }

        private static async Task<string?> PressThroughBoxesAsync(IBot bot, TimeSpan stale, TimeSpan pressConfirm, ILogger logger, CancellationToken ct)
        {
            while (true)
            {
                var (matched, last) = await GameStateWait.TryUntilAsync<(HgssSession.PokegearRead Gear, GameSnapshot? Game)>(async () =>
                {
                    HgssSession.PokegearRead gear = await HgssSession.ReadPokegearAsync(bot, ct);
                    return (gear, gear.CallState == CallWaitingForButton ? null : await bot.State.ReadAsync(ct));
                }, v => v.Game is not { } s || s.Screen == GameScreen.OtherApp && s.AppInit == HgssSession.Table.PokegearInit && s.AtTextArrow(), stale, null, ct);
                if (!matched) return $"Waited for the call's next box or its end; the Pokégear stayed {last.Gear}, the game state {last.Game}.";
                if (last.Game is not { } box) return null;
                if (await PressAsync(bot, "A at a box", A, GameState, () => bot.State.ReadAsync(ct),
                    s => s.AtTextArrow() && s.TextCursor == box.TextCursor, pressConfirm, logger, ct) is { } stop)
                    return stop;
            }
        }

        private static async Task<string?> HangUpAsync(IBot bot, TimeSpan stale, TimeSpan pressConfirm, ILogger logger, CancellationToken ct)
            => await PressAsync(bot, "hang-up A", A, Pokegear, () => HgssSession.ReadPokegearAsync(bot, ct),
                    g => g.CallState == CallWaitingForButton, pressConfirm, logger, ct)
                ?? (await WaitForPokegearAsync(bot, "the contact list after the hang-up", g => g.PhoneState == PhoneContactList, stale, ct)).Stop
                ?? await PressAsync(bot, "close icon", CloseTouch, Pokegear, () => HgssSession.ReadPokegearAsync(bot, ct),
                    g => g.PhoneState == PhoneContactList, pressConfirm, logger, ct);

        private static async Task<string?> CloseMenuAsync(IBot bot, TimeSpan stale, TimeSpan pressConfirm, ILogger logger, CancellationToken ct)
        {
            GameSnapshot at = await GameStateWait.UntilAsync(bot.State, "the field free or the start menu idle", s => IsFree(s) || IsMenuIdle(s), stale, logger, ct);
            if (IsFree(at)) return null;
            logger.LogInformation("[PhoneStones] the start menu is idle: closing it with B");
            if (await PressAsync(bot, "B", HgssStaticStart.SaveB, GameState, () => bot.State.ReadAsync(ct), IsMenuIdle, pressConfirm, logger, ct) is { } stop)
                return stop;
            await GameStateWait.UntilAsync(bot.State, "the field free after B", IsFree, stale, logger, ct);
            return null;
        }

        private static async Task<(bool Ringing, string? Stop)> ReadRingingAsync(IBot bot, byte contact, string before, CancellationToken ct)
            => await HgssSession.ReadRingAsync(bot, ct) is { } ring
                ? (ring == (true, contact), null)
                : (false, $"The ring manager did not read before {before}, with contact {contact} ringing.");

        private static async Task<(HgssSession.PokegearRead Last, string? Stop)> WaitForPokegearAsync(
            IBot bot, string waitingFor, Func<HgssSession.PokegearRead, bool> until, TimeSpan stale, CancellationToken ct)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync(() => HgssSession.ReadPokegearAsync(bot, ct), until, stale, null, ct);
            return (last, matched ? null : $"Waited for {waitingFor}; the Pokégear stayed {last}.");
        }

        private static async Task<string?> PressAsync<T>(IBot bot, string press, string macro, string screen, Func<Task<T>> read,
            Func<T, bool> dropped, TimeSpan confirm, ILogger logger, CancellationToken ct)
        {
            var (taken, last, presses) = await GameStateWait.TryPressUntilAsync(
                bot, macro, read, v => !dropped(v), confirm, HgssFieldScript.ScriptPressAttempts, ct);
            LogResent(logger, press, presses);
            return taken ? null : $"Waited for {press} to be taken; {screen} stayed {last}.";
        }

        private static void LogResent(ILogger logger, string press, int presses)
        {
            if (presses > 1) logger.LogWarning("[PhoneStones] {Press} sent {Presses} times", press, presses);
        }
    }
}
