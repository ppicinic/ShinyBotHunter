namespace ShinyBotHunter.Games.Dppt
{
    internal static class DpptFieldScript
    {
        internal static readonly TimeSpan PressConfirm = TimeSpan.FromSeconds(1);
        internal const int PressAttempts = 2;
        internal const string PressA = "H.A.4";

        private const int PoisonMessageScript = 2003;

        internal static bool IsTrainerChallenge(GameSnapshot s, DpptPointerService addresses)
            => s.Screen == GameScreen.FieldTask && s.Script == addresses.TrainerChallengeScript;

        internal static bool IsPoisonMessage(GameSnapshot s) => s.Screen == GameScreen.FieldTask && s.Script == PoisonMessageScript;

        internal static async Task<GameSnapshot> PressThroughAsync(IBot bot, DpptPointerService addresses, string what, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            int? script = null;
            bool TakesA(GameSnapshot s) => (script is null || s.Script == script)
                && (s.AtTextArrow() || s.Native == addresses.YesNoWait || s.Native == addresses.ButtonWait);
            while (true)
            {
                GameSnapshot at = await GameStateWait.UntilAsync(bot.State, $"{what} to take A or end", s => s.Screen == GameScreen.FieldFree || TakesA(s), stale, logger, ct);
                if (at.Screen == GameScreen.FieldFree)
                {
                    return at;
                }
                script = at.Script;
                bool Unchanged(GameSnapshot s) => (s.Native, s.TextPrinter, s.TextCursor) == (at.Native, at.TextPrinter, at.TextCursor);
                // The Yes/No box drops an A on its first two frames; an arrow and the last wait take it from the first.
                string macro = at.Native == addresses.YesNoWait ? GameStateWait.MenuWait + PressA : PressA;
                (GameSnapshot taken, int presses) = await GameStateWait.PressUntilAsync(bot, bot.State, macro, $"{what} to take the A",
                    s => !Unchanged(s), PressConfirm, PressAttempts, ct, dropped: Unchanged);
                logger.Log(presses == 1 ? LogLevel.Information : LogLevel.Warning, "[Navigator] {What}: A at {At}, confirmed by {Taken} (sent: {Presses})", what, at, taken, presses);
            }
        }
    }
}
