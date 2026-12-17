using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;

namespace ShinyBotHunter.Games.Rs
{
    public sealed class RsStarterHuntSteps : IStarterHuntSteps
    {
        private readonly IBot bot;
        private readonly StarterHuntEntry entry;
        private readonly StarterHuntConfig config;
        private readonly RsStartMenuService startMenu;
        private readonly RsPointerService pointers;
        private readonly ILogger<RsStarterHuntSteps> logger;

        internal static readonly TimeSpan SaveDeadline = TimeSpan.FromSeconds(40);
        internal static readonly TimeSpan FieldStale = TimeSpan.FromSeconds(10);
        internal static readonly TimeSpan BattleWait = TimeSpan.FromSeconds(30);
        internal static readonly TimeSpan LaunchDeadline = TimeSpan.FromSeconds(35);
        internal static readonly TimeSpan ResetDeadline = TimeSpan.FromSeconds(35);

        public RsStarterHuntSteps(IBot bot, StarterHuntEntry entry, StarterHuntConfig config, RsStartMenuService startMenu, ILogger<RsStarterHuntSteps> logger)
        {
            this.bot = bot;
            this.entry = entry;
            this.config = config;
            this.startMenu = startMenu;
            this.logger = logger;
            pointers = new RsSession(bot).Addresses;
        }

        public string ParkInstruction => "Play out the battle, then Resume to save.";

        public async Task MakeSaveAsync(string saveRamFile, CancellationToken cancellationToken)
        {
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(GameFlavor.RS, config.CreateSaveMacro));
            await bot.WaitForMacroAsync(cancellationToken);
            var (saved, last) = await Gen3SaveFile.TryUntilSavedAsync(bot, saveRamFile, 0, SaveDeadline, cancellationToken);
            if (!saved)
            {
                throw new InvalidOperationException(
                    $"{bot.GameFileName}: the new save did not reach {saveRamFile}: no block with 14 valid sections above counter 0 within {SaveDeadline.TotalSeconds:0} s; last seen {last}.");
            }
        }

        public Task<bool> TakeStarterAsync(ushort species, CancellationToken cancellationToken) =>
            TakeStarterAsync(species, BattleWait, cancellationToken);

        internal async Task<bool> TakeStarterAsync(ushort species, TimeSpan battleWait, CancellationToken cancellationToken)
        {
            RunMacro(config.ContinueMacro);
            await bot.WaitForMacroAsync(cancellationToken);

            RunMacro(config.MacroForStarter(entry.Starter));
            await bot.WaitForMacroAsync(cancellationToken);

            // The in-battle structures store internal indices rather than dex numbers.
            return await AdvanceUntilStarterIsOutAsync(Gen3PokemonParser.ToInternalSpecies(species), battleWait, cancellationToken);
        }

        public Task AfterLaunchAsync(CancellationToken cancellationToken) => AfterLaunchAsync(LaunchDeadline, cancellationToken);

        public Task ProbeMemoryAsync() => bot.ReadUShortAsync(pointers.Anchor);

        internal async Task AfterLaunchAsync(TimeSpan deadline, CancellationToken cancellationToken)
        {
            if (await WaitForIntroAsync(bot, deadline, cancellationToken) is { } stop)
            {
                throw new InvalidOperationException(stop);
            }
        }

        internal static async Task<string?> WaitForIntroAsync(IBot bot, TimeSpan deadline, CancellationToken cancellationToken)
        {
            var pointers = new RsSession(bot).Addresses;
            var (ready, last) = await GameStateWait.TryUntilAsync(() => ReadIntroAsync(bot, pointers, cancellationToken),
                intro => IntroTakesKeys(pointers, intro), stale: null, changed: null, cancellationToken, deadline);
            return ready ? null
                : $"{bot.GameFileName}: launched, but the intro did not start taking keys within {deadline.TotalSeconds:0} s; last seen {Describe(last)}. Nothing was pressed.";
        }

        private static async Task<(uint Callback2, bool Fading, int IntroFrames)> ReadIntroAsync(IBot bot, RsPointerService pointers,
            CancellationToken cancellationToken)
        {
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(
                [new(pointers.Callback2, [], 4), new(pointers.PaletteFadeActive, [], 1), new(pointers.IntroFrameCounter, [], 4)],
                ct: cancellationToken);
            return (BitConverter.ToUInt32(read[0].Bytes), (read[1].Bytes[0] & 0x80) != 0, BitConverter.ToInt32(read[2].Bytes));
        }

        // Counter 0 and 1 are the one key read between the save load and the fade-in, before the macros' screen.
        private static bool IntroTakesKeys(RsPointerService pointers, (uint Callback2, bool Fading, int IntroFrames) intro) =>
            intro.Callback2 == pointers.IntroCallback2 && !intro.Fading && intro.IntroFrames >= 2;

        private static string Describe((uint Callback2, bool Fading, int IntroFrames) intro) =>
            $"callback2 0x{intro.Callback2:X8}, fade {(intro.Fading ? 1 : 0)}, intro counter {intro.IntroFrames}";

        public Task SoftResetAsync(CancellationToken cancellationToken) => SoftResetAsync(ResetDeadline, cancellationToken);

        internal async Task SoftResetAsync(TimeSpan deadline, CancellationToken cancellationToken)
        {
            RunMacro(config.SoftResetMacro);
            await bot.WaitForMacroAsync(cancellationToken);
            var (ready, last) = await GameStateWait.TryUntilAsync(() => ReadIntroAsync(bot, pointers, cancellationToken),
                intro => IntroTakesKeys(pointers, intro), stale: null, changed: null, cancellationToken, deadline);
            if (!ready)
            {
                throw new InvalidOperationException(
                    $"{bot.GameFileName}: sent {config.SoftResetMacro}; the intro did not start taking keys within {deadline.TotalSeconds:0} s, so the reset was not taken; last seen {Describe(last)}. Nothing else was pressed.");
            }
        }

        public Task SaveAfterShinyAsync(string saveRamFile, CancellationToken cancellationToken) =>
            SaveAfterShinyAsync(saveRamFile, SaveDeadline, cancellationToken);

        internal async Task SaveAfterShinyAsync(string saveRamFile, TimeSpan deadline, CancellationToken cancellationToken)
        {
            await bot.FlushSave(cancellationToken);
            if (await SaveAsync(bot, startMenu, pointers, config, saveRamFile, FieldStale, BattleWait, deadline, cancellationToken) is { } stop)
            {
                throw new InvalidOperationException(
                    $"{bot.GameFileName}: {stop} The game is still on the emulator unsaved; save it by hand before closing anything.");
            }
        }

        internal static async Task<string?> SaveAsync(IBot bot, RsStartMenuService startMenu, RsPointerService pointers, StarterHuntConfig config,
            string saveRamFile, TimeSpan fieldStale, TimeSpan menuWait, TimeSpan deadline, CancellationToken cancellationToken)
        {
            if (!File.Exists(saveRamFile))
            {
                return $"No save file at {saveRamFile}, so nothing was pressed.";
            }
            var (free, game) = await GameStateWait.TryUntilAsync(() => bot.State.ReadAsync(cancellationToken),
                s => s.Screen == GameScreen.FieldFree, fieldStale, null, cancellationToken);
            if (!free)
            {
                return $"Waited for a free field to save from; the game state stayed {game}.";
            }
            byte[] save;
            try
            {
                using var stream = new FileStream(saveRamFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                save = new byte[stream.Length];
                stream.ReadExactly(save);
            }
            catch (IOException ex)
            {
                return $"Could not read {saveRamFile}, so nothing was pressed: {ex.Message}";
            }
            if (Gen3SaveFile.LiveBlockOffset(save) is not int live)
            {
                return $"No complete save in {saveRamFile}, so nothing was pressed.";
            }
            uint before = Gen3SaveFile.ReadSections(save, live).Max(s => s.Counter);
            try
            {
                await startMenu.SaveViaStartMenuAsync(
                    bot,
                    pointers,
                    saveMenuActionId: config.SaveMenuActionId,
                    saveConfirmMacro: config.SaveConfirmMacro,
                    menuWaitTimeoutMs: (int)menuWait.TotalMilliseconds,
                    pollIntervalMs: config.BattlePollIntervalMs,
                    cancellationToken: cancellationToken);
            }
            catch (InvalidOperationException ex)
            {
                return ex.Message;
            }
            var (saved, last) = await Gen3SaveFile.TryUntilSavedAsync(bot, saveRamFile, before, deadline, cancellationToken);
            return saved
                ? null
                : $"{config.SaveConfirmMacro} ran but no block with 14 valid sections above counter {before} reached {saveRamFile} within {deadline.TotalSeconds:0} s; last seen {last}.";
        }

        public ushort? ReadTrainerId(string saveRamFile) => Gen3SaveFile.ReadTrainerIdFromFile(saveRamFile);

        // Ruby and Sapphire's entries name no trainer, gender or rival, so every save is the one asked for.
        public string? SaveDifference(string saveRamFile) => null;

        // gBattleCommunication[1] at the action menu; values in rs-wild-encounter.md, "Memory read by the spike".
        private const byte ActionMenuCommValue = 4;

        private async Task<bool> AdvanceUntilStarterIsOutAsync(ushort expectedInternalSpecies, TimeSpan battleWait, CancellationToken cancellationToken)
        {
            bot.RunRepeatMacro(MacroRegistry.Instance.GetMacro(GameFlavor.RS, config.BattleAdvanceMacro));
            try
            {
                DateTime started = DateTime.UtcNow;
                bool seenOnField = false;

                var (menuUp, _) = await GameStateWait.TryUntilAsync(async () =>
                {
                    try
                    {
                        if (!seenOnField && await bot.ReadUShortAsync(pointers.BattlePokemon) == expectedInternalSpecies)
                        {
                            seenOnField = true;
                        }

                        byte[] comm = await bot.ReadBytesAsync(pointers.BattleCommunication, 4);

                        if (config.LogBattleStateProbe)
                        {
                            byte cursor = await bot.ReadByteAsync(pointers.ActionSelectionCursor);
                            logger.LogInformation(
                                "[StarterHunt] probe t+{ElapsedMs}ms " +
                                "onField={OnField} comm=[{Comm}] cursor={Cursor}", (int)(DateTime.UtcNow - started).TotalMilliseconds, seenOnField, string.Join(",", comm), cursor);
                        }

                        // Both: the species appears mid-intro, and the menu value alone could recur with another party.
                        return seenOnField && comm[1] == ActionMenuCommValue;
                    }
                    catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
                    {
                        logger.LogWarning(ex, "[StarterHunt] {Recording}: battle state check failed.", entry.RecordingName);
                        return false;
                    }
                }, up => up, stale: null, changed: null, cancellationToken, battleWait);

                if (menuUp)
                {
                    return true;
                }

                // A cancelled wave can reach here at the deadline with no await throwing; it must not read the starter.
                cancellationToken.ThrowIfCancellationRequested();
                return seenOnField;
            }
            finally
            {
                bot.ClearMacro();
            }
        }

        private void RunMacro(string macroName)
        {
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(GameFlavor.RS, macroName));
        }
    }
}
