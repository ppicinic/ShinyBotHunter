using ShinyBotHunter.Bot;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.Games.Rs
{
    /// <summary>Ruby and Sapphire's starter hunt steps.</summary>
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
        internal static readonly TimeSpan LaunchDeadline = TimeSpan.FromSeconds(35);
        internal static readonly TimeSpan ResetDeadline = TimeSpan.FromSeconds(35);
        private static readonly TimeSpan SavePoll = TimeSpan.FromSeconds(1);
        private const int FlashSize = 131072;

        public RsStarterHuntSteps(IBot bot, StarterHuntEntry entry, StarterHuntConfig config, RsStartMenuService startMenu, ILogger<RsStarterHuntSteps> logger)
        {
            this.bot = bot;
            this.entry = entry;
            this.config = config;
            this.startMenu = startMenu;
            this.logger = logger;
            pointers = (RsPointerService)bot.Addresses;
        }

        public string ParkInstruction => "Play out the battle, then Resume to save.";

        public async Task MakeSaveAsync(string saveRamFile, CancellationToken cancellationToken)
        {
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(GameFlavor.RS, config.CreateSaveMacro));
            await bot.WaitForMacroAsync(cancellationToken);
            var (saved, last) = await TryUntilSavedAsync(bot, saveRamFile, 0, SaveDeadline, cancellationToken);
            if (!saved)
            {
                throw new InvalidOperationException(
                    $"{bot.GameFileName}: the new save did not reach {saveRamFile}: no block with 14 valid sections above counter 0 within {SaveDeadline.TotalSeconds:0} s; last seen {last}.");
            }
        }

        internal static async Task<(bool Matched, string Last)> TryUntilSavedAsync(
            IBot bot, string saveRamFile, uint counterBefore, TimeSpan deadline, CancellationToken cancellationToken)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync(async Task<(byte[]? Save, string Seen)> () =>
            {
                await bot.FlushSave(cancellationToken);
                byte[] save;
                try
                {
                    using var stream = new FileStream(saveRamFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    save = new byte[stream.Length];
                    stream.ReadExactly(save);
                }
                catch (IOException ex)
                {
                    return ((byte[]?)null, ex.Message);
                }
                return save.Length < FlashSize ? (null, $"a {save.Length}-byte file") : (save, Counters(save));
            }, s => s.Save is not null && Gen3SaveFile.HasCompleteBlockAfter(s.Save, counterBefore),
                stale: null, changed: null, cancellationToken, deadline, SavePoll);
            return (matched, last.Seen);
        }

        private static string Counters(byte[] save) =>
            string.Join("; ", new[] { 0x0000, 0xE000 }.Select(block =>
                $"block 0x{block:X4} [{string.Join(",", Gen3SaveFile.ReadSections(save, block).Select(s => $"{s.Counter}{(s.Valid ? "" : "x")}"))}]"));

        public async Task<bool> TakeStarterAsync(ushort species, CancellationToken cancellationToken)
        {
            RunMacro(config.ContinueMacro);
            await bot.WaitForMacroAsync(cancellationToken);

            RunMacro(config.MacroForStarter(entry.Starter));
            await bot.WaitForMacroAsync(cancellationToken);

            // The in-battle structures store internal indices rather than dex numbers.
            return await AdvanceUntilStarterIsOutAsync(Gen3PokemonParser.ToInternalSpecies(species), cancellationToken);
        }

        public Task AfterLaunchAsync(CancellationToken cancellationToken) => AfterLaunchAsync(LaunchDeadline, cancellationToken);

        internal async Task AfterLaunchAsync(TimeSpan deadline, CancellationToken cancellationToken)
        {
            if (await WaitForIntroAsync(bot, deadline, cancellationToken) is { } stop)
            {
                throw new InvalidOperationException(stop);
            }
        }

        internal static async Task<string?> WaitForIntroAsync(IBot bot, TimeSpan deadline, CancellationToken cancellationToken)
        {
            var pointers = (RsPointerService)bot.Addresses;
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

        // Counter 0 and 1 are the one key read between the save load and the fade-in, before the screen the macros start on.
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
            if (await SaveAsync(bot, startMenu, pointers, config, saveRamFile, FieldStale, deadline, cancellationToken) is { } stop)
            {
                throw new InvalidOperationException(
                    $"{bot.GameFileName}: {stop} The game is still on the emulator unsaved; save it by hand before closing anything.");
            }
        }

        internal static async Task<string?> SaveAsync(IBot bot, RsStartMenuService startMenu, RsPointerService pointers, StarterHuntConfig config,
            string saveRamFile, TimeSpan fieldStale, TimeSpan deadline, CancellationToken cancellationToken)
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
                    menuWaitTimeoutMs: config.BattleWaitTimeoutMs,
                    pollIntervalMs: config.BattlePollIntervalMs,
                    cancellationToken: cancellationToken);
            }
            catch (InvalidOperationException ex)
            {
                return ex.Message;
            }
            var (saved, last) = await TryUntilSavedAsync(bot, saveRamFile, before, deadline, cancellationToken);
            return saved
                ? null
                : $"{config.SaveConfirmMacro} ran but no block with 14 valid sections above counter {before} reached {saveRamFile} within {deadline.TotalSeconds:0} s; last seen {last}.";
        }

        public ushort? ReadTrainerId(string saveRamFile) => Gen3SaveFile.ReadTrainerIdFromFile(saveRamFile);

        /// <summary>Ruby and Sapphire's entries name no trainer, gender or rival, so every save is the one asked for.</summary>
        public string? SaveDifference(string saveRamFile) => null;

        /// <summary>
        /// Holds B until the starter is out on the battlefield.
        ///
        /// The pressing has to continue for the whole stretch, which is what went wrong before: the
        /// mash was stopped as soon as gBattleTypeFlags turned on, but that is battle *start*, with
        /// the intro text still to advance. Nothing was pressing B after that, so the game sat waiting
        /// for input until the wait timed out and the run reset without the pokemon ever appearing.
        ///
        /// gBattleMons holds the active battler and carries the starter's species once it is on the
        /// field, so that is the condition to stop on. The precise "FIGHT/BAG/POKEMON/RUN is up"
        /// signal lives in gBattleMainFunc and gBattlerControllerFuncs, but those are ROM function
        /// pointers that move between revisions and would pin the hunt to rev2.
        /// </summary>
        /// <summary>
        /// The value gBattleCommunication[1] holds once the FIGHT/BAG/POKEMON/RUN menu is up and
        /// waiting for input. Derived from probing a live battle rather than from a symbol: the
        /// byte reads 0 for the whole intro, steps through 2 as the intro hands over, and settles at
        /// 4 when the menu appears. gBattleCommunication is RAM and revision-invariant, unlike the
        /// controller callbacks that would name this state directly but live in ROM and move per
        /// revision. Re-derivable any time by enabling LogBattleStateProbe.
        /// </summary>
        private const byte ActionMenuCommValue = 4;

        private async Task<bool> AdvanceUntilStarterIsOutAsync(ushort expectedInternalSpecies, CancellationToken cancellationToken)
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

                        // Both, not either: the species appears mid-intro, and the menu value alone
                        // could in principle recur in a state where the party is not what we think.
                        return seenOnField && comm[1] == ActionMenuCommValue;
                    }
                    catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
                    {
                        logger.LogWarning(ex, "[StarterHunt] {Recording}: battle state check failed.", entry.RecordingName);
                        return false;
                    }
                }, up => up, stale: null, changed: null, cancellationToken, TimeSpan.FromMilliseconds(config.BattleWaitTimeoutMs));

                if (menuUp)
                {
                    return true;
                }

                // A cancelled wave can land here as the deadline passes rather than through an
                // await, which used to fall through into the starter read and come out as a
                // refuse-to-reset error nothing cleaned up after. Cancellation is cancellation.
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
