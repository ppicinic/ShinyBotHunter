using System.Diagnostics;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.Games.Dppt
{
    public sealed class DpptStarterHuntSteps : IStarterHuntSteps
    {
        // The continue macro's last wait ends as the player stands (research doc, "Frame sweep of the reset cycle"), so
        // 10 s of nothing new means the continue missed.
        private static readonly TimeSpan AnchorStale = TimeSpan.FromSeconds(10);

        private static readonly TimeSpan DpBattleStale = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan PtBattleStale = TimeSpan.FromSeconds(90);

        private const int MissedContinues = 3;

        // [Anchor] does not read for 140 to 161 frames of a reset, for 3 only on a title restart ("Gates in place of
        // the settles"): two failed reads ResetPoll apart (3+ frames apart down to 12 frames a second) prove a reset.
        private static readonly TimeSpan ResetPoll = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan ResetStale = TimeSpan.FromSeconds(5);

        // X, Down and Up change the snapshot on their last held frame; an ordinary write then holds it 5.8 s. The save of a
        // lot of data reaches the free field 19.1 s after the macro is sent, 27 s on Platinum (dp- and pt-wild-hunt.md).
        private static readonly TimeSpan DropWindow = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan SaveStale = TimeSpan.FromSeconds(10);
        internal static TimeSpan CatchSaveStale(GameFlavor flavor) => TimeSpan.FromSeconds(flavor == GameFlavor.Pt ? 45 : 30);

        // The start menu's state while it takes input (research doc, "Memory": u16 +0x2A, seen on both games).
        private const int StartMenuTakingInput = 1;

        private const string SceneToStarterPick = "SceneToStarterPick";

        // Longest unchanged snapshots seen ("Making the save: title, fast text, walk, first save (T7c)"): walk 6.4 s,
        // first save write 21.2 s (Platinum), the title and options waits 118 frames (Diamond's title after its A).
        private static readonly TimeSpan NewGameStale = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan WalkStale = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan FirstSaveStale = TimeSpan.FromSeconds(30);
        private const string NewGameTitle = "NewGameTitle";
        private const string NewGameWalk = "NewGameWalk";
        private const string FirstSave = "FirstSave";

        // The top application at [Anchor]: +0x0C its overlay id, +0x14 its state.
        private const int TopOverlayAt = 0x0C;
        private const int TopStateAt = 0x14;

        // OPTIONS: start menu id 5. Work [[[FS] + 4] + 0x1C]: +0x04 state (2 taking input; Platinum 5 at its YES/NO,
        // YES first), +0x10 cursor in bits 2 to 4 (6 CONFIRM on DP), +0x5E TEXT SPEED's choice.
        private const int OptionsMenuActionId = 5;
        private const int OptionsStateAt = 0x04;
        private const int OptionsCursorAt = 0x10;
        private const int OptionsTextSpeedAt = 0x5E;
        private const uint OptionsTakingInput = 2;
        private const uint OptionsYesNoTakingInput = 5;
        private const int OptionsConfirmRow = 6;
        // The save data SD = [FS + 0x0C].
        private const int SaveDataAt = 0x0C;

        private const string StarterLog = "StarterHunt";

        private const string X = "H.X.4";
        private const string Down = "H.Down.4";
        private const string Up = "H.Up.4";
        private const string A = "H.A.4";
        private const string B = "H.B.4";
        private const string Right = "H.Right.4";

        private readonly IBot bot;
        private readonly DpptPointerService addresses;
        private readonly StarterHuntEntry entry;
        private readonly StarterHuntConfig config;
        private readonly ILogger<DpptStarterHuntSteps> logger;
        private readonly ILogger<DpptNewGame> newGameLogger;

        public DpptStarterHuntSteps(IBot bot, DpptPointerService addresses, StarterHuntEntry entry, StarterHuntConfig config,
            ILogger<DpptStarterHuntSteps> logger, ILogger<DpptNewGame> newGameLogger)
        {
            this.bot = bot;
            this.addresses = addresses;
            this.entry = entry;
            this.config = config;
            this.logger = logger;
            this.newGameLogger = newGameLogger;
        }

        public string ParkInstruction => "Play the battle and the scene after it until the game can be saved, then press Resume.";

        public Task MakeSaveAsync(string saveRamFile, CancellationToken cancellationToken)
            => MakeSaveAsync(new DpptNewGame(bot, addresses, newGameLogger), DropWindow, NewGameStale, WalkStale, FirstSaveStale, cancellationToken);

        // The save itself is proven by the file after the emulator closes (StarterSaveFiles' SaveDifference).
        internal async Task MakeSaveAsync(DpptNewGame intro, TimeSpan dropWindow, TimeSpan stale, TimeSpan walkStale, TimeSpan saveStale,
            CancellationToken cancellationToken)
        {
            Stopwatch since = Stopwatch.StartNew();
            await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, NewGameTitle),
                () => IntroOnTopAsync(stale, cancellationToken), cancellationToken);
            await intro.PlayToBedroomAsync(entry.TrainerName!, entry.TrainerGender == "Girl", entry.RivalName!, cancellationToken);
            await SaveFromBedroomAsync(dropWindow, stale, walkStale, saveStale, cancellationToken);
            logger.LogInformation("[StarterHunt] {Handle}: new save made {Seconds:F1} s after the title.", bot.GameFileName, since.Elapsed.TotalSeconds);
        }

        internal async Task SaveFromBedroomAsync(TimeSpan dropWindow, TimeSpan stale, TimeSpan walkStale, TimeSpan saveStale, CancellationToken cancellationToken)
        {
            await FastTextAsync(dropWindow, stale, cancellationToken);
            await WalkAsync(walkStale, cancellationToken);
            await FirstSaveAsync(dropWindow, stale, saveStale, cancellationToken);
        }

        // The title's end, I0: Rowan's intro on top. The title presses are a macro with no byte of their own, so a
        // press that missed leaves the title (overlay 0xFFFFFFFF) on top, and the stop names it.
        private async Task IntroOnTopAsync(TimeSpan stale, CancellationToken cancellationToken)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync<(bool OnTop, string Seen)>(async () =>
            {
                ChainBlockResult top = (await bot.ReadChainBlocksAsync([new(addresses.Anchor, [TopOverlayAt], TopStateAt - TopOverlayAt + 4)], ct: cancellationToken))[0];
                bool read = top.Status == ChainBlockStatus.Ok;
                return (read && BitConverter.ToUInt32(top.Bytes, 0) == addresses.IntroOverlayId, read
                    ? $"overlay {BitConverter.ToUInt32(top.Bytes, 0):X}, state {BitConverter.ToUInt32(top.Bytes, TopStateAt - TopOverlayAt)}"
                    : $"{top.Status} at hop {top.Hop}");
            }, r => r.OnTop, stale, null, cancellationToken);
            if (!matched)
                throw new InvalidOperationException(
                    $"{bot.GameFileName}: {NewGameTitle} ran; waited for Rowan's intro (overlay {addresses.IntroOverlayId:X}); the top application stayed {last.Seen}.");
        }

        private async Task FastTextAsync(TimeSpan dropWindow, TimeSpan stale, CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            try
            {
                GameSnapshot s = await StartMenuToAsync(bot, addresses, OptionsMenuActionId, "OPTIONS", "", await bot.State.ReadAsync(cancellationToken), dropWindow, stale,
                    StarterLog, logger, cancellationToken);
                await PressAsync(bot, A, $"{copy}: A on OPTIONS", "the options app", s, x => x.Screen == GameScreen.OtherApp, dropWindow, stale, StarterLog, logger, cancellationToken);

                await OptionsUntilAsync("the options taking input", o => o?.State == OptionsTakingInput, stale, cancellationToken);
                await OptionsPressAsync(Right, "Right on TEXT SPEED", o => o?.TextSpeed == DpptSaveFile.FastTextSpeed, dropWindow, cancellationToken);
                if (bot.GameFlavor == GameFlavor.Pt)
                {
                    await OptionsPressAsync(B, "B in the options", o => o is { } x && x.State != OptionsTakingInput, dropWindow, cancellationToken);
                    await OptionsUntilAsync("YES or NO at \"Switch to the selected settings?\"", o => o?.State == OptionsYesNoTakingInput,
                        stale, cancellationToken);
                    await OptionsPressAsync(A, "A on YES", o => o?.State != OptionsYesNoTakingInput, dropWindow, cancellationToken);
                }
                else
                {
                    await OptionsPressAsync(Up, "Up to CONFIRM", o => o?.Cursor == OptionsConfirmRow, dropWindow, cancellationToken);
                    await OptionsPressAsync(A, "A on CONFIRM", o => o?.State != OptionsTakingInput, dropWindow, cancellationToken);
                }
                s = await GameStateWait.UntilAsync(bot.State, "the start menu after the options", x => StartMenu(x, addresses), stale, logger, cancellationToken);

                // The proof: the options byte in the save data, which the save writes to the file.
                ChainBlockResult options = (await bot.ReadChainBlocksAsync([new(addresses.FieldSystem, [SaveDataAt, addresses.OptionsOffset], 1)], ct: cancellationToken))[0];
                if (options.Status != ChainBlockStatus.Ok || (options.Bytes[0] & 0x0F) != DpptSaveFile.FastTextSpeed)
                {
                    string read = options.Status == ChainBlockStatus.Ok ? $"text speed {options.Bytes[0] & 0x0F}" : $"{options.Status} at hop {options.Hop}";
                    throw new InvalidOperationException($"{copy}: the options closed, but the save data's options read {read}, not fast ({DpptSaveFile.FastTextSpeed}).");
                }

                await PressAsync(bot, B, $"{copy}: B on the start menu", "free to move", s, x => x.Screen == GameScreen.FieldFree, dropWindow, stale, StarterLog, logger, cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException($"{copy}: waited for {timeout.WaitingFor}; the game stayed {timeout.Last}.", timeout);
            }
        }

        private async Task WalkAsync(TimeSpan stale, CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            // The three starters of a flavor share the anchor tile (Data/DP, Data/Pt).
            Anchor anchor = bot.Profile.Milestones!.Values.SelectMany(m => m).First(m => m.Static is not null).Static!.Anchor;
            (int Map, int X, int Y) anchorTile = (anchor.Map, anchor.X, anchor.Y);
            Task walked = Task.CompletedTask;
            try
            {
                await GameStateWait.WalkAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, NewGameWalk), m =>
                {
                    walked = m;
                    return GameStateWait.UntilAsync(bot.State, $"free to move on the anchor tile {anchorTile} after {NewGameWalk}",
                        s => walked.IsCompleted && s.Screen == GameScreen.FieldFree && s.Tile == anchorTile, stale, logger, cancellationToken);
                }, cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                bot.ClearMacro();
                throw new InvalidOperationException(
                    $"{copy}: waited for free to move on the anchor tile {anchorTile} after {NewGameWalk}; the game stood still " +
                    $"{stale.TotalSeconds:F0} s at {timeout.Last}. The walk was cleared.", timeout);
            }
            await walked;
        }

        // A first save asks nothing about overwriting, so its macro is A on SAVE, A on YES.
        private async Task FirstSaveAsync(TimeSpan dropWindow, TimeSpan stale, TimeSpan saveStale, CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            try
            {
                await StartMenuToAsync(bot, addresses, config.SaveMenuActionId, "SAVE", " Nothing was saved.", await bot.State.ReadAsync(cancellationToken), dropWindow, stale,
                    StarterLog, logger, cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException($"{copy}: waited for {timeout.WaitingFor}; the game stayed {timeout.Last}. Nothing was saved.", timeout);
            }

            try
            {
                await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, FirstSave),
                    () => GameStateWait.UntilAsync(bot.State, $"free to move after {FirstSave}", x => x.Screen == GameScreen.FieldFree, saveStale, logger, cancellationToken),
                    cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException($"{copy}: {FirstSave} ran but the game stayed {timeout.Last}.", timeout);
            }
            await bot.FlushSave(cancellationToken);
        }

        private async Task<(uint State, int Cursor, byte TextSpeed)?> OptionsAsync(CancellationToken cancellationToken)
        {
            ChainBlockResult work = (await bot.ReadChainBlocksAsync([new(addresses.FieldSystem, [0x00, 0x04, 0x1C, 0x00], OptionsTextSpeedAt + 1)], ct: cancellationToken))[0];
            return work.Status == ChainBlockStatus.Ok
                ? (BitConverter.ToUInt32(work.Bytes, OptionsStateAt), work.Bytes[OptionsCursorAt] >> 2 & 7, work.Bytes[OptionsTextSpeedAt])
                : null;
        }

        private static string ShowOptions((uint State, int Cursor, byte TextSpeed)? o) => o is not { } x
            ? "not open"
            : $"state {x.State}, cursor {x.Cursor}, text speed {x.TextSpeed}";

        private async Task OptionsPressAsync(string press, string what, Func<(uint State, int Cursor, byte TextSpeed)?, bool> taken, TimeSpan dropWindow,
            CancellationToken cancellationToken)
        {
            (uint State, int Cursor, byte TextSpeed)? seen = null;
            var (matched, last, presses) = await GameStateWait.TryPressUntilAsync(bot, press, () => OptionsAsync(cancellationToken),
                o =>
                {
                    if (taken(o)) return true;
                    seen = o;
                    return false;
                }, dropWindow, 2, cancellationToken);
            if (presses > 1) logger.LogWarning("[StarterHunt] {Handle}: {What}: no change within {DropWindowMs:F0} ms ({Options}); dropped, sent again.", bot.GameFileName, what, dropWindow.TotalMilliseconds, ShowOptions(seen));
            if (!matched) throw new InvalidOperationException($"{bot.GameFileName}: {what} was sent twice and its byte did not change; the options read {ShowOptions(last)}.");
        }

        private async Task OptionsUntilAsync(string what, Func<(uint State, int Cursor, byte TextSpeed)?, bool> done, TimeSpan stale, CancellationToken cancellationToken)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync(() => OptionsAsync(cancellationToken), done, stale, null, cancellationToken);
            if (!matched) throw new InvalidOperationException($"{bot.GameFileName}: waited for {what}; the options read {ShowOptions(last)}.");
        }

        public Task<bool> TakeStarterAsync(ushort species, CancellationToken cancellationToken)
            => TakeStarterAsync(species, AnchorStale, bot.GameFlavor == GameFlavor.Pt ? PtBattleStale : DpBattleStale, cancellationToken);

        // Never returns false: every wait that runs out with a Pokémon in the party throws, and only a missed continue
        // (an empty party at the anchor wait) resets. Nothing is pressed after the entry's macro.
        internal async Task<bool> TakeStarterAsync(ushort species, TimeSpan anchorStale, TimeSpan battleStale, CancellationToken cancellationToken)
        {
            Anchor anchor = bot.Profile.Milestones!.Values.SelectMany(m => m).First(m => m.Static?.Species == species).Static!.Anchor;
            (int Map, int X, int Y) anchorTile = (anchor.Map, anchor.X, anchor.Y);
            string copy = bot.GameFileName;
            string continueMacro = MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.ContinueMacro);
            string starterMacro = config.MacroForStarter(entry.Starter);
            string starterPresses = MacroRegistry.Instance.GetMacro(bot.GameFlavor, starterMacro);
            if (bot.GameFlavor == GameFlavor.DP)
            {
                // The scene is one box longer for a boy: a macro per gender, in one press list with the starter's,
                // since a second macro sent would replace the first ("Diamond and Pearl: one list per gender (T5c)").
                string scene = SceneToStarterPick + entry.TrainerGender;
                starterPresses = MacroRegistry.Instance.GetMacro(GameFlavor.DP, scene) + ";" + starterPresses;
                starterMacro = $"{scene} + {starterMacro}";
            }

            Stopwatch sinceContinue = new();
            for (int miss = 1; ; miss++)
            {
                sinceContinue.Restart();
                try
                {
                    await GameStateWait.PressThenAsync(bot, continueMacro,
                        () => GameStateWait.UntilAsync(bot.State, $"free to move on the anchor tile {anchorTile}",
                            s => s.Screen == GameScreen.FieldFree && s.Tile == anchorTile, anchorStale, logger, cancellationToken), cancellationToken);
                    break;
                }
                catch (GameStateTimeoutException timeout)
                {
                    // Transitioning comes with a save loaded too; it is empty here only as this wait follows just the
                    // continue, which cannot take a starter, on an empty party. Never read it as empty after the pick.
                    int count = timeout.Last.Screen == GameScreen.Transitioning ? 0 : await PartyCountAsync(timeout.Last, cancellationToken);
                    if (count != 0)
                    {
                        throw new InvalidOperationException(
                            $"{copy}: waited for free to move on the anchor tile {anchorTile}; the game stayed {timeout.Last} " +
                            $"with {count} Pokémon in the party. Not resetting.", timeout);
                    }
                    if (miss == MissedContinues)
                    {
                        throw new InvalidOperationException(
                            $"{copy}: the continue missed the anchor tile {anchorTile} {MissedContinues} times in a row; " +
                            $"the game stayed {timeout.Last}.", timeout);
                    }
                    logger.LogWarning(
                        "[StarterHunt] {Handle}: the continue missed the anchor tile {AnchorTile}; the game stayed {Last}. " +
                        "Soft reset {Miss} of {Resets}.", copy, anchorTile, timeout.Last, miss, MissedContinues - 1);
                    await SoftResetAsync(cancellationToken);
                }
            }
            TimeSpan atAnchor = sinceContinue.Elapsed;

            // The macro presses through to the last press before the battle; no state is read while it runs.
            // The macro's check. From here on nothing is pressed: the battle's opening runs to the menu by itself.
            GameSnapshot opened;
            try
            {
                opened = await GameStateWait.PressThenAsync(bot, starterPresses,
                    () => GameStateWait.UntilAsync(bot.State, "the battle to open",
                        s => s.Screen is GameScreen.BattleStarting or GameScreen.BattleMenu, battleStale, logger, cancellationToken), cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException(
                    $"{copy}: waited for the battle to open after {starterMacro}; the game stayed {timeout.Last} " +
                    $"with {await PartyCountAsync(timeout.Last, cancellationToken)} Pokémon in the party. Not resetting.", timeout);
            }
            int given = await PartyCountAsync(opened, cancellationToken);
            if (given != 1)
            {
                throw new InvalidOperationException(
                    $"{copy}: the battle opened after {starterMacro} as {opened} with {given} Pokémon in the party. Not resetting.");
            }
            TimeSpan atGiven = sinceContinue.Elapsed;

            try
            {
                await GameStateWait.UntilAsync(bot.State, $"the battle menu with {entry.Starter} out",
                    s => s.Screen == GameScreen.BattleMenu, battleStale, logger, cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException(
                    $"{copy}: waited for the battle menu with {entry.Starter} out; the game stayed {timeout.Last}. " +
                    "One Pokémon is in the party and has not been read. Not resetting.", timeout);
            }
            TimeSpan atOut = sinceContinue.Elapsed;

            logger.LogInformation(
                "[StarterHunt] {Handle}: {Starter} anchor {Anchor:F1} s, given {Given:F1} s, " +
                "out {Out:F1} s after the continue.", copy, entry.Starter, atAnchor.TotalSeconds, atGiven.TotalSeconds, atOut.TotalSeconds);
            return true;
        }

        public Task SoftResetAsync(CancellationToken cancellationToken)
            => SoftResetAsync(ResetStale, cancellationToken);

        internal async Task SoftResetAsync(TimeSpan stale, CancellationToken cancellationToken)
        {
            bool failedBefore = false;
            var (matched, last) = await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.SoftResetMacro),
                () => GameStateWait.TryUntilAsync<(bool FailedTwice, ChainBlockStatus Status)>(async () =>
                {
                    ChainBlockResult read = (await bot.ReadChainBlocksAsync([new(addresses.Anchor, [addresses.PartySize], 1)], ct: cancellationToken))[0];
                    bool failed = read.Status != ChainBlockStatus.Ok;
                    bool failedTwice = failed && failedBefore;
                    failedBefore = failed;
                    return (failedTwice, read.Status);
                }, r => r.FailedTwice, null, null, cancellationToken, deadline: stale, interval: ResetPoll), cancellationToken);
            if (!matched)
            {
                throw new InvalidOperationException(
                    $"{bot.GameFileName}: sent SoftReset; [Anchor] still read {last.Status} {stale.TotalSeconds:F0} s later, " +
                    $"so the reset was not taken. The game is {await bot.State.ReadAsync(cancellationToken)}.");
            }
        }

        // No wait: from power-on the copyright screen takes A from frame 522 (Platinum) or 500 (Diamond), under the
        // continue's first wait of 564 or 544 frames from the read that answers ("Gates in place of the settles").
        public Task AfterLaunchAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ProbeMemoryAsync() => bot.ReadUShortAsync(addresses.Anchor);

        public Task SaveAfterShinyAsync(string saveRamFile, CancellationToken cancellationToken)
            => SaveAfterShinyAsync(saveRamFile, DropWindow, SaveStale, cancellationToken);

        internal async Task SaveAfterShinyAsync(string saveRamFile, TimeSpan dropWindow, TimeSpan stale, CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            GameSnapshot s = await bot.State.ReadAsync(cancellationToken);
            if (s.Screen != GameScreen.FieldFree)
            {
                logger.LogWarning("[StarterHunt] {Handle}: Resume refused; the game is {Snapshot}.", copy, s);
                throw new InvalidOperationException("Finish the battle and the scene after it, then press Resume.");
            }

            await SaveAsync(bot, addresses, config, saveRamFile, s, " The shiny is still parked; nothing was saved.",
                " The shiny is still on the emulator; save it by hand before closing anything.", dropWindow, stale, stale, StarterLog, logger, cancellationToken);
        }

        public static Task<string?> SaveAfterCatchAsync(IBot bot, DpptPointerService addresses, string saveRamFile, ILogger logger, CancellationToken cancellationToken)
            => SaveAfterCatchAsync(bot, addresses, saveRamFile, DropWindow, SaveStale, CatchSaveStale(bot.GameFlavor), logger, cancellationToken);

        internal static async Task<string?> SaveAfterCatchAsync(IBot bot, DpptPointerService addresses, string saveRamFile, TimeSpan dropWindow,
            TimeSpan stale, TimeSpan saveStale, ILogger logger, CancellationToken cancellationToken)
        {
            try
            {
                StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(bot.GameFlavor));
                GameSnapshot free = await GameStateWait.UntilAsync(bot.State, "a free field to save from", s => s.Screen == GameScreen.FieldFree, stale,
                    logger, cancellationToken);
                await SaveAsync(bot, addresses, config, saveRamFile, free, " Nothing was saved.", "", dropWindow, stale, saveStale, "WildSave", logger,
                    cancellationToken);
                return null;
            }
            catch (Exception ex) when (ex is InvalidOperationException or GameStateTimeoutException)
            {
                logger.LogWarning(ex, "[WildSave] {Handle}: the save after the catch stopped.", bot.GameFileName);
                return ex is GameStateTimeoutException ? $"{ex.Message}." : ex.Message;
            }
        }

        private static async Task SaveAsync(IBot bot, DpptPointerService addresses, StarterHuntConfig config, string saveRamFile, GameSnapshot free,
            string notSaved, string notConfirmed, TimeSpan dropWindow, TimeSpan stale, TimeSpan saveStale, string log, ILogger logger,
            CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            // Until a flush the file holds the launch save. Flushing first makes "before" the emulator's save now, a
            // hand save made while parked included, so the flush after the save cannot pass a hand save off as it.
            await bot.FlushSave(cancellationToken);
            (uint Save, uint Block) before = DpptSaveFile.ReadFromFile(saveRamFile, bot.GameFlavor)?.Counters
                ?? throw new InvalidOperationException(
                    $"{copy}: the save file {saveRamFile} could not be read before saving; nothing was pressed. Press Resume again.");

            try
            {
                await StartMenuToAsync(bot, addresses, config.SaveMenuActionId, "SAVE", notSaved, free, dropWindow, stale, log, logger, cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException(
                    $"{copy}: waited for {timeout.WaitingFor}; the game stayed {timeout.Last}.{notSaved}", timeout);
            }

            // The save is fixed waits; no state is read while it runs. Its check is the player free to move again.
            try
            {
                await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.SaveConfirmMacro),
                    () => GameStateWait.UntilAsync(bot.State, $"free to move after {config.SaveConfirmMacro}",
                        x => x.Screen == GameScreen.FieldFree, saveStale, logger, cancellationToken), cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException(
                    $"{copy}: {config.SaveConfirmMacro} ran but the game stayed {timeout.Last}.{notConfirmed}", timeout);
            }

            // The proof is the file: the counters (save, block) rise only when the game wrote a save; an ordinary save
            // raises the block counter alone (research doc, "The save after a shiny").
            await bot.FlushSave(cancellationToken);
            (uint Save, uint Block)? after = DpptSaveFile.ReadFromFile(saveRamFile, bot.GameFlavor)?.Counters;
            if (after is null || after.Value.CompareTo(before) <= 0)
            {
                throw new InvalidOperationException(
                    $"{copy}: the save counters did not rise (before {before}, after {after?.ToString() ?? "unreadable"}).{notConfirmed}");
            }
            logger.LogInformation("[{Log}] {Handle}: saved, save counters {Before} -> {After}.", log, copy, before, after);
        }

        // This flavor's layout, then the other's: DP and Pt share the NDS SaveRAM folder, so a copy's trainer is
        // compared with the other flavor's saves too. An HGSS save there reads as no save.
        public ushort? ReadTrainerId(string saveRamFile)
            => (DpptSaveFile.ReadFromFile(saveRamFile, bot.GameFlavor)
                ?? DpptSaveFile.ReadFromFile(saveRamFile, bot.GameFlavor == GameFlavor.Pt ? GameFlavor.DP : GameFlavor.Pt))?.TrainerId;

        public string? SaveDifference(string saveRamFile)
            => DpptSaveFile.ReadFromFile(saveRamFile, bot.GameFlavor) is { } save
                ? DpptSaveFile.Difference(save, entry.TrainerName!, entry.TrainerGender == "Girl", entry.RivalName!)
                : "the file holds no save";

        private static bool StartMenu(GameSnapshot x, DpptPointerService addresses) => x.Screen == GameScreen.FieldTask && x.TaskFunction == addresses.StartMenuTask
            && x.StartMenuState == StartMenuTakingInput;

        private static Task<(GameSnapshot Confirmed, int Presses)> PressAsync(IBot bot, string macro, string what, string by, GameSnapshot at,
            Func<GameSnapshot, bool> confirmed, TimeSpan dropWindow, TimeSpan stale, string log, ILogger logger, CancellationToken cancellationToken)
            => GameStateWait.PressConfirmedAsync(bot, bot.State, macro, what, by, at, confirmed, dropWindow, stale, logger, cancellationToken, log);

        private static async Task<GameSnapshot> StartMenuToAsync(IBot bot, DpptPointerService addresses, int id, string name, string stop, GameSnapshot s,
            TimeSpan dropWindow, TimeSpan stale, string log, ILogger logger, CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            (s, _) = await PressAsync(bot, X, $"{copy}: X on the field", "the start menu taking input", s, x => StartMenu(x, addresses), dropWindow, stale,
                log, logger, cancellationToken);

            // The game remembers the start cursor; it is walked to the entry one press at a time, never through a wrap.
            int row = Array.IndexOf(s.MenuEntries!.Split(','), id.ToString());
            if (row < 0)
            {
                throw new InvalidOperationException($"{copy}: the start menu shows no {name} ({id}) in [{s.MenuEntries}].{stop}");
            }
            while (s.Prompt != row)
            {
                int from = s.Prompt!.Value;
                (string macro, string key, int next) = from > row ? (Up, "Up", from - 1) : (Down, "Down", from + 1);
                (s, _) = await PressAsync(bot, macro, $"{copy}: {key} on the start menu {from} -> {next}", $"start cursor {next}", s,
                    x => StartMenu(x, addresses) && x.Prompt == next, dropWindow, stale, log, logger, cancellationToken);
            }
            return s;
        }

        // [Anchor] + PartySize (research doc, "Memory"): the count only, never a slot.
        private async Task<int> PartyCountAsync(GameSnapshot seen, CancellationToken cancellationToken)
        {
            ChainBlockResult read = (await bot.ReadChainBlocksAsync([new(addresses.Anchor, [addresses.PartySize], 1)], ct: cancellationToken))[0];
            if (read.Status != ChainBlockStatus.Ok)
                throw new InvalidOperationException(
                    $"{bot.GameFileName}: the party count read failed: {read.Status} at hop {read.Hop}; the game was {seen}. Not resetting.");
            return read.Bytes[0];
        }
    }
}
