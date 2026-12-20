using System.Diagnostics;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Macro;

namespace ShinyBotHunter.Games.Hgss
{
    public class HgssCreateSaveEvent : IBotEvent
    {
        // The free field, save counter 1 and last good sector 1 already held at the macro's reply on 8 of 8 boots
        // (static-encounter-milestones.md, reading 8b); longer than Stale, so an unchanged read stops first.
        internal static readonly TimeSpan SavedDeadline = TimeSpan.FromSeconds(15);

        private string romDir;
        private IBot bot;
        private GameContext context;
        public HgssCreateSaveEvent(IBot bot, GameContext context, string romDir)
        {
            this.romDir = romDir;
            this.bot = bot;
            this.context = context;
        }

        public async Task ExecuteAsync(GameState state, CancellationToken cancellationToken = default)
        {
            string ext = context.RomExtension;
            if (!File.Exists($"{romDir}{context.GameName}{ext}"))
            {
                File.Copy($"{romDir}{context.SourceGameName}{ext}", $"{romDir}{context.GameName}{ext}");
            }
            await RunAsync(bot, HgssStaticStart.IntroDeadline, HgssStaticStart.Stale, SavedDeadline, cancellationToken);
        }

        internal static async Task RunAsync(IBot bot, TimeSpan introDeadline, TimeSpan stale, TimeSpan deadline, CancellationToken ct)
        {
            try
            {
                await bot.LaunchAsync();
                if (await HgssStaticStart.WaitForIntroAsync(bot, HgssSession.Table, introDeadline, ct) is { } introStop)
                {
                    throw new InvalidOperationException(introStop);
                }
                await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, "CreateNewSave"),
                    () => WaitForSavedAsync(bot, stale, deadline, ct), ct);
                await bot.FlushSave(ct);
            }
            finally
            {
                await bot.DisposeAsync();
            }
        }

        private static async Task WaitForSavedAsync(IBot bot, TimeSpan stale, TimeSpan deadline, CancellationToken ct)
        {
            HgssPointerService a = HgssSession.Table;
            Stopwatch waited = Stopwatch.StartNew();
            var (matched, last) = await GameStateWait.TryUntilAsync(async () =>
            {
                GameSnapshot game = await bot.State.ReadAsync(ct);
                ChainBlockResult[] save = await bot.ReadChainBlocksAsync(new[]
                {
                    new ChainBlockRequest(a.Anchor, new[] { a.SaveDataOffset, a.SaveCounterOffset }, 4),
                    new ChainBlockRequest(a.Anchor, new[] { a.SaveDataOffset, a.LastGoodSectorOffset }, 2),
                }, ct: ct);
                uint? counter = save[0].Status == ChainBlockStatus.Ok ? BitConverter.ToUInt32(save[0].Bytes, 0) : null;
                uint? sector = save[1].Status == ChainBlockStatus.Ok ? BitConverter.ToUInt16(save[1].Bytes, 0) : null;
                string seen = $"save counter {counter?.ToString() ?? $"{save[0].Status} at hop {save[0].Hop}"}, " +
                    $"last good sector {sector?.ToString() ?? $"{save[1].Status} at hop {save[1].Hop}"}";
                return (Game: game, Counter: counter, Sector: sector, Seen: seen);
            }, v => v.Game.Screen == GameScreen.FieldFree && v.Counter == 1 && v.Sector == 1, stale, changed: null, ct, deadline);
            if (matched)
            {
                return;
            }
            string bound = waited.Elapsed >= deadline
                ? $"it did not hold within the {deadline.TotalSeconds:0.#} s deadline"
                : $"the reads stayed the same for {stale.TotalSeconds:0.#} s";
            throw new InvalidOperationException(
                $"{bot.GameFileName}: CreateNewSave did not end on a saved new game (the field free, save counter 1, last good sector 1); " +
                $"{bound}, last seen {last.Game}, {last.Seen}. Not reported as saved; the SaveRAM written when the emulator closes is not a confirmed save.");
        }
    }
}
