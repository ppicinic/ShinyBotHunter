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
            TakeStarterAsync(species, BattleWait, FieldStale, cancellationToken);

        internal async Task<bool> TakeStarterAsync(ushort species, TimeSpan battleWait, TimeSpan checkStale, CancellationToken cancellationToken)
        {
            for (int resets = 0; ; resets++)
            {
                RunMacro(config.ContinueMacro);
                await bot.WaitForMacroAsync(cancellationToken);
                var (atBag, field) = await GameStateWait.TryUntilAsync(() => ReadCheckAsync(cancellationToken), AtTheBag, checkStale, null, cancellationToken);
                if (!atBag)
                {
                    byte? count = await ReadPartyCountAsync(cancellationToken);
                    if (count != 0 || resets == ResetBound)
                    {
                        throw Stop(config.ContinueMacro, "the field at the bag", field, count, resets, checkStale);
                    }
                    await SoftResetAsync(cancellationToken);
                    continue;
                }

                RunMacro(config.MacroForStarter(entry.Starter));
                await bot.WaitForMacroAsync(cancellationToken);
                var (inBattle, battle) = await GameStateWait.TryUntilAsync(() => ReadCheckAsync(cancellationToken),
                    s => s?.Callback2 == pointers.BattleMainCallback2, checkStale, null, cancellationToken);
                if (!inBattle)
                {
                    byte? count = await ReadPartyCountAsync(cancellationToken);
                    logger.LogWarning("[StarterHunt] {Recording}: the battle did not start after {Macro}; last seen {Seen}, party count {Count}.",
                        entry.RecordingName, config.MacroForStarter(entry.Starter), Describe(battle), Describe(count));
                    if (count == 0)
                    {
                        if (resets == ResetBound)
                        {
                            throw Stop(config.MacroForStarter(entry.Starter), "the battle", battle, count, resets, checkStale);
                        }
                        await SoftResetAsync(cancellationToken);
                        continue;
                    }
                }

                // The in-battle structures store internal indices rather than dex numbers.
                return await AdvanceUntilStarterIsOutAsync(Gen3PokemonParser.ToInternalSpecies(species), battleWait, cancellationToken);
            }
        }

        private InvalidOperationException Stop(string macro, string awaited, Check? seen, byte? count, int resets, TimeSpan checkStale) => new(
            $"{bot.GameFileName}: sent {macro} after {resets} soft resets; {awaited} did not come within {checkStale.TotalSeconds:0} s unchanged; " +
            $"last seen {Describe(seen)}, party count {Describe(count)}. {(count == 0 ? "No starter was taken." : "Nothing was reset.")} " +
            $"The check knows Sapphire (AXPE) and Ruby (AXVE); this ROM's game code is {bot.GameCode ?? "unknown"}.");

        private readonly record struct Check(uint Callback2, byte Lock, short X, short Y, byte MapGroup, byte MapNumber);

        private async Task<Check?> ReadCheckAsync(CancellationToken cancellationToken)
        {
            try
            {
                ChainBlockResult[] read = await bot.ReadChainBlocksAsync(
                    [new(pointers.Callback2, [], 4), new(pointers.FieldControlsLock, [], 1), new(pointers.PlayerPosition, [], 6)],
                    ct: cancellationToken);
                byte[] position = read[2].Bytes;
                return new Check(BitConverter.ToUInt32(read[0].Bytes), read[1].Bytes[0], BitConverter.ToInt16(position, 0),
                    BitConverter.ToInt16(position, 2), position[4], position[5]);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested
                && ex is HttpRequestException or IOException or TaskCanceledException or InvalidOperationException)
            {
                logger.LogWarning(ex, "[StarterHunt] {Recording}: the state check read failed.", entry.RecordingName);
                return null;
            }
        }

        private async Task<byte?> ReadPartyCountAsync(CancellationToken cancellationToken)
        {
            try
            {
                return await bot.ReadByteAsync(pointers.Anchor);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested
                && ex is HttpRequestException or IOException or TaskCanceledException or InvalidOperationException)
            {
                logger.LogWarning(ex, "[StarterHunt] {Recording}: the party count read failed.", entry.RecordingName);
                return null;
            }
        }

        private bool AtTheBag(Check? s) => s is { } c && c.Callback2 == pointers.OverworldCallback2 && c.Lock == 0
            && (c.X, c.Y, c.MapGroup, c.MapNumber) == (BagX, BagY, BagMapGroup, BagMapNumber);

        private static string Describe(Check? s) => s is { } c
            ? $"callback2 0x{c.Callback2:X8}, lock {c.Lock}, map {c.MapGroup}.{c.MapNumber} at ({c.X}, {c.Y})"
            : "no read";

        private static string Describe(byte? count) => count?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unreadable";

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

        private const short BagX = 7;
        private const short BagY = 15;
        private const byte BagMapGroup = 0;
        private const byte BagMapNumber = 16;

        private const int ResetBound = 3;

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
