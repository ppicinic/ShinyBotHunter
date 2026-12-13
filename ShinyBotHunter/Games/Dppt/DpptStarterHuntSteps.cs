using System.Diagnostics;
using ShinyBotHunter.Bot;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Games.Dppt
{
    /// <summary>Diamond, Pearl and Platinum's starter hunt steps.</summary>
    public sealed class DpptStarterHuntSteps : IStarterHuntSteps
    {
        // How long the snapshot may stay unchanged before the continue counts as missed. The continue macro's last wait ends
        // as the player stands (research doc, "Frame sweep of the reset cycle"), so 10 s of nothing new means it missed.
        private static readonly TimeSpan AnchorStale = TimeSpan.FromSeconds(10);

        // The continue is run again after a missed one up to this many times in a row; the next miss stops (FR-15).
        private const int MissedContinues = 3;

        // The reset's gate (research doc, "Gates in place of the settles (#807)"): from any start state, [Anchor] does not
        // read from 44 to 46 frames after the hold begins, for 140 (Diamond) to 161 (Platinum) frames. The title screen
        // restarting by itself also leaves it unread, for 3 frames only. So the gate is two failed reads in a row,
        // ResetPoll apart: at least 3 frames apart down to 12 frames a second, too far apart for both to fall in a
        // restart, and many times inside a reset. No failed pair within ResetStale of the macro's end means the reset
        // was not taken.
        private static readonly TimeSpan ResetPoll = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan ResetStale = TimeSpan.FromSeconds(5);

        // The save after a shiny (FR-18). A press whose snapshot has not changed within DropWindow was dropped and is sent
        // once more (rule 16); every wait there runs out after SaveStale of nothing new. On the emulator X, Down and Up change
        // the snapshot on their last held frame, and the longest unchanged stretch is the write, 5.8 s (research doc, "The
        // save after a shiny").
        private static readonly TimeSpan DropWindow = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan SaveStale = TimeSpan.FromSeconds(10);

        // The start menu's state while it takes input (research doc, "Memory": u16 +0x2A, seen on both games).
        private const int StartMenuTakingInput = 1;

        // Diamond and Pearl's macro from the anchor tile to the last lake box, with the entry's TrainerGender added.
        private const string SceneToStarterPick = "SceneToStarterPick";

        // Making the save (FR-8, FR-9; research doc, "Making the save: title, fast text, walk, first save (T7c)"). Every
        // wait there runs out after NewGameStale of nothing new, the walk's after WalkStale and the first save's after
        // FirstSaveStale: the longest unchanged snapshot seen in the walk was 6.4 s, and in the first save's write 21.2 s
        // (Platinum). NewGameStale is the 10 s DpptNewGame and the save after a shiny use; the longest unchanged read seen in
        // its waits (the title to Rowan's intro on top, the options) was 118 frames (2 s, Diamond's title after its A).
        private static readonly TimeSpan NewGameStale = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan WalkStale = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan FirstSaveStale = TimeSpan.FromSeconds(30);
        private const string NewGameTitle = "NewGameTitle";
        private const string NewGameWalk = "NewGameWalk";
        private const string FirstSave = "FirstSave";

        // The top application at [Anchor]: +0x0C its overlay id, +0x14 its state.
        private const int TopOverlayAt = 0x0C;
        private const int TopStateAt = 0x14;

        // OPTIONS in the start menu, id 5 on both games. The options app's work [[[FS] + 4] + 0x1C], the same on both
        // games: +0x04 its state (2 taking input; on Platinum 5 while "Switch to the selected settings?" takes YES or NO,
        // YES first), +0x10 the cursor in bits 2 to 4 (6 is CONFIRM on Diamond and Pearl), +0x5E TEXT SPEED's choice.
        private const int OptionsMenuActionId = 5;
        private const int OptionsStateAt = 0x04;
        private const int OptionsCursorAt = 0x10;
        private const int OptionsTextSpeedAt = 0x5E;
        private const uint OptionsTakingInput = 2;
        private const uint OptionsYesNoTakingInput = 5;
        private const int OptionsConfirmRow = 6;
        // The save data SD = [FS + 0x0C].
        private const int SaveDataAt = 0x0C;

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

        /// <summary>
        /// FR-8 and FR-9, from the read that answers after power-on with no save: the title, the intro to the bedroom (with
        /// the intro's own drop window and stale), then <see cref="SaveFromBedroomAsync"/>. Every stop is an
        /// InvalidOperationException naming what it saw. The save itself is proven by the file after the emulator closes
        /// (StarterSaveFiles' SaveDifference).
        /// </summary>
        internal async Task MakeSaveAsync(DpptNewGame intro, TimeSpan dropWindow, TimeSpan stale, TimeSpan walkStale, TimeSpan saveStale,
            CancellationToken cancellationToken)
        {
            Stopwatch since = Stopwatch.StartNew();
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, NewGameTitle));
            await bot.WaitForMacroAsync(cancellationToken);
            await IntroOnTopAsync(stale, cancellationToken);
            await intro.PlayToBedroomAsync(entry.TrainerName!, entry.TrainerGender == "Girl", entry.RivalName!, cancellationToken);
            await SaveFromBedroomAsync(dropWindow, stale, walkStale, saveStale, cancellationToken);
            logger.LogInformation("[StarterHunt] {Handle}: new save made {Seconds:F1} s after the title.", bot.GameFileName, since.Elapsed.TotalSeconds);
        }

        /// <summary>From free to move in the bedroom: fast text, the walk to the anchor tile, the first save.</summary>
        internal async Task SaveFromBedroomAsync(TimeSpan dropWindow, TimeSpan stale, TimeSpan walkStale, TimeSpan saveStale, CancellationToken cancellationToken)
        {
            await FastTextAsync(dropWindow, stale, cancellationToken);
            await WalkAsync(walkStale, cancellationToken);
            await FirstSaveAsync(dropWindow, stale, saveStale, cancellationToken);
        }

        // The title's end, I0: Rowan's intro on top. The title presses are a macro with no byte of their own, so a press that
        // missed leaves the title (overlay 0xFFFFFFFF) on top, and the stop names it.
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

        // FR-9: TEXT SPEED to FAST in the options, from the start menu. Every press is gated on the byte it writes. A snapshot
        // wait that runs out stops naming what it waited for (the start menu, the options app, the start menu after the
        // options, free to move) and the snapshot it saw.
        private async Task FastTextAsync(TimeSpan dropWindow, TimeSpan stale, CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            try
            {
                GameSnapshot s = await StartMenuToAsync(OptionsMenuActionId, "OPTIONS", "", await bot.State.ReadAsync(cancellationToken), dropWindow, stale,
                    cancellationToken);
                await PressAsync(A, $"{copy}: A on OPTIONS", "the options app", s, x => x.Screen == GameScreen.OtherApp, dropWindow, stale, cancellationToken);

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
                s = await GameStateWait.UntilAsync(bot.State, "the start menu after the options", StartMenu, stale, logger, cancellationToken);

                // The proof: the options byte in the save data, which the save writes to the file.
                ChainBlockResult options = (await bot.ReadChainBlocksAsync([new(addresses.FieldSystem, [SaveDataAt, addresses.OptionsOffset], 1)], ct: cancellationToken))[0];
                if (options.Status != ChainBlockStatus.Ok || (options.Bytes[0] & 0x0F) != DpptSaveFile.FastTextSpeed)
                {
                    string read = options.Status == ChainBlockStatus.Ok ? $"text speed {options.Bytes[0] & 0x0F}" : $"{options.Status} at hop {options.Hop}";
                    throw new InvalidOperationException($"{copy}: the options closed, but the save data's options read {read}, not fast ({DpptSaveFile.FastTextSpeed}).");
                }

                await PressAsync(B, $"{copy}: B on the start menu", "free to move", s, x => x.Screen == GameScreen.FieldFree, dropWindow, stale, cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException($"{copy}: waited for {timeout.WaitingFor}; the game stayed {timeout.Last}.", timeout);
            }
        }

        // The walk is one macro (M moves, holds into the warps, the text); it is not awaited blind. The snapshot is polled
        // until the macro has ended with the player free to move on the anchor tile; a snapshot standing still for stale
        // (an M that cannot arrive, a script in the way) clears the macro and stops.
        private async Task WalkAsync(TimeSpan stale, CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            // The three starters of a flavor share the anchor tile (Data/DP, Data/Pt).
            Anchor anchor = bot.Profile.Milestones!.Values.SelectMany(m => m).First(m => m.Static is not null).Static!.Anchor;
            (int Map, int X, int Y) anchorTile = (anchor.Map, anchor.X, anchor.Y);
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, NewGameWalk));
            Task walked = bot.WaitForMacroAsync(cancellationToken);
            try
            {
                await GameStateWait.UntilAsync(bot.State, $"free to move on the anchor tile {anchorTile} after {NewGameWalk}",
                    s => walked.IsCompleted && s.Screen == GameScreen.FieldFree && s.Tile == anchorTile, stale, logger, cancellationToken);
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

        // The first save on the anchor tile: SAVE, then the macro (A on SAVE, A on YES; a first save asks nothing about
        // overwriting), then free to move once the write is done, and the file flushed.
        private async Task FirstSaveAsync(TimeSpan dropWindow, TimeSpan stale, TimeSpan saveStale, CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            try
            {
                await StartMenuToAsync(config.SaveMenuActionId, "SAVE", " Nothing was saved.", await bot.State.ReadAsync(cancellationToken), dropWindow, stale, cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException($"{copy}: waited for {timeout.WaitingFor}; the game stayed {timeout.Last}. Nothing was saved.", timeout);
            }

            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, FirstSave));
            await bot.WaitForMacroAsync(cancellationToken);
            try
            {
                await GameStateWait.UntilAsync(bot.State, $"free to move after {FirstSave}", x => x.Screen == GameScreen.FieldFree, saveStale, logger, cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException($"{copy}: {FirstSave} ran but the game stayed {timeout.Last}.", timeout);
            }
            await bot.FlushSave(cancellationToken);
        }

        // The options app's state, cursor row and TEXT SPEED's choice; null while the app is not open.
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

        // One press in the options, gated on its byte: unchanged after the drop window it was dropped and is sent once more;
        // unchanged after that, it is a stop.
        private async Task OptionsPressAsync(string press, string what, Func<(uint State, int Cursor, byte TextSpeed)?, bool> taken, TimeSpan dropWindow,
            CancellationToken cancellationToken)
        {
            bool pressed = false;
            (uint State, int Cursor, byte TextSpeed)? seen = null;
            var (matched, last) = await GameStateWait.TryPressUntilAsync(() => OptionsAsync(cancellationToken), async () =>
            {
                if (pressed) logger.LogWarning("[StarterHunt] {Handle}: {What}: no change within {DropWindowMs:F0} ms ({Options}); dropped, sent again.", bot.GameFileName, what, dropWindow.TotalMilliseconds, ShowOptions(seen));
                pressed = true;
                bot.RunMacroString(press);
                await bot.WaitForMacroAsync(cancellationToken);
            }, o => { seen = o; return taken(o); }, dropWindow, 2, cancellationToken);
            if (!matched) throw new InvalidOperationException($"{bot.GameFileName}: {what} was sent twice and its byte did not change; the options read {ShowOptions(last)}.");
        }

        // Polls the options until done; a stop once they have stood still for stale.
        private async Task OptionsUntilAsync(string what, Func<(uint State, int Cursor, byte TextSpeed)?, bool> done, TimeSpan stale, CancellationToken cancellationToken)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync(() => OptionsAsync(cancellationToken), done, stale, null, cancellationToken);
            if (!matched) throw new InvalidOperationException($"{bot.GameFileName}: waited for {what}; the options read {ShowOptions(last)}.");
        }

        public Task<bool> TakeStarterAsync(ushort species, CancellationToken cancellationToken)
            => TakeStarterAsync(species, AnchorStale, cancellationToken);

        /// <summary>
        /// FR-13's steps 1 to 4: the continue, free to move on the anchor tile, the entry's macro and its
        /// check (the battle open with one Pokémon in the party), the battle menu with the starter out. Nothing
        /// is pressed after the macro. Never returns false: every wait that runs out with a Pokémon in the party throws,
        /// naming the screen, and only a missed continue (an empty party at the anchor wait) resets.
        /// </summary>
        internal async Task<bool> TakeStarterAsync(ushort species, TimeSpan anchorStale, CancellationToken cancellationToken)
        {
            Anchor anchor = bot.Profile.Milestones!.Values.SelectMany(m => m).First(m => m.Static?.Species == species).Static!.Anchor;
            (int Map, int X, int Y) anchorTile = (anchor.Map, anchor.X, anchor.Y);
            string copy = bot.GameFileName;
            string continueMacro = MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.ContinueMacro);
            string starterMacro = config.MacroForStarter(entry.Starter);
            string starterPresses = MacroRegistry.Instance.GetMacro(bot.GameFlavor, starterMacro);
            if (bot.GameFlavor == GameFlavor.DP)
            {
                // Diamond and Pearl's scene before the pick is one box longer for a boy (Dawn's line takes two boxes), so it
                // is a macro per gender, run in front of the starter's in one press list: a second macro sent would replace
                // the first (research doc, "Diamond and Pearl: one list per gender (T5c)").
                string scene = SceneToStarterPick + entry.TrainerGender;
                starterPresses = MacroRegistry.Instance.GetMacro(GameFlavor.DP, scene) + ";" + starterPresses;
                starterMacro = $"{scene} + {starterMacro}";
            }
            TimeSpan battleStale = TimeSpan.FromMilliseconds(config.BattleWaitTimeoutMs);

            Stopwatch sinceContinue = new();
            for (int miss = 1; ; miss++)
            {
                bot.RunMacroString(continueMacro);
                sinceContinue.Restart();
                await bot.WaitForMacroAsync(cancellationToken);
                try
                {
                    await GameStateWait.UntilAsync(bot.State, $"free to move on the anchor tile {anchorTile}",
                        s => s.Screen == GameScreen.FieldFree && s.Tile == anchorTile, anchorStale, logger, cancellationToken);
                    break;
                }
                catch (GameStateTimeoutException timeout)
                {
                    // Transitioning is not "no save loaded": DpptStateReader also gives it with a save loaded (a paused map, an
                    // unreadable block). It is safe to count as empty here only because this wait follows nothing but the
                    // continue, whose presses cannot take a starter, and the save holds an empty party, so no unread Pokémon
                    // can exist before the SelectStarter macro runs. Never read Transitioning as an empty party after the pick.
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

            // FR-14: the macro presses through to the last press before the battle; no state is read while it runs.
            bot.RunMacroString(starterPresses);
            await bot.WaitForMacroAsync(cancellationToken);

            // The macro's check. From here on nothing is pressed: the battle's opening runs to the menu by itself.
            GameSnapshot opened;
            try
            {
                opened = await GameStateWait.UntilAsync(bot.State, "the battle to open",
                    s => s.Screen is GameScreen.BattleStarting or GameScreen.BattleMenu, battleStale, logger, cancellationToken);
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

        /// <summary>SoftReset, then the gate above. A reset that is not taken stops, naming the screen; there is no retry.</summary>
        internal async Task SoftResetAsync(TimeSpan stale, CancellationToken cancellationToken)
        {
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.SoftResetMacro));
            await bot.WaitForMacroAsync(cancellationToken);
            bool failedBefore = false;
            var (matched, last) = await GameStateWait.TryUntilAsync<(bool FailedTwice, ChainBlockStatus Status)>(async () =>
            {
                ChainBlockResult read = (await bot.ReadChainBlocksAsync([new(addresses.Anchor, [addresses.PartySize], 1)], ct: cancellationToken))[0];
                bool failed = read.Status != ChainBlockStatus.Ok;
                bool failedTwice = failed && failedBefore;
                failedBefore = failed;
                return (failedTwice, read.Status);
            }, r => r.FailedTwice, null, null, cancellationToken, deadline: stale, interval: ResetPoll);
            if (!matched)
            {
                throw new InvalidOperationException(
                    $"{bot.GameFileName}: sent SoftReset; [Anchor] still read {last.Status} {stale.TotalSeconds:F0} s later, " +
                    $"so the reset was not taken. The game is {await bot.State.ReadAsync(cancellationToken)}.");
            }
        }

        /// <summary>
        /// No wait: from power-on the copyright screen takes A from frame 522 (Platinum) or 500 (Diamond), under the
        /// continue's first wait of 564 or 544 frames counted from the read that answers (research doc, "Gates in place of
        /// the settles (#807)").
        /// </summary>
        public Task AfterLaunchAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveAfterShinyAsync(string saveRamFile, CancellationToken cancellationToken)
            => SaveAfterShinyAsync(saveRamFile, DropWindow, SaveStale, cancellationToken);

        /// <summary>
        /// FR-18: refused unless the player is free to move; then X, the cursor walked to SAVE one row at a time, the save
        /// macro, free to move again, and the flushed file's save counters above the ones before. Every refusal and stop is an
        /// InvalidOperationException naming what it saw, so the Resume answers with its sentence and the shiny stays parked.
        /// </summary>
        internal async Task SaveAfterShinyAsync(string saveRamFile, TimeSpan dropWindow, TimeSpan stale, CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            GameSnapshot s = await bot.State.ReadAsync(cancellationToken);
            if (s.Screen != GameScreen.FieldFree)
            {
                logger.LogWarning("[StarterHunt] {Handle}: Resume refused; the game is {Snapshot}.", copy, s);
                throw new InvalidOperationException("Finish the battle and the scene after it, then press Resume.");
            }

            // The file holds the save the copy launched from until a flush. Flushing first makes "before" the emulator's own
            // save now, one made by hand while parked included, so the flush after the save cannot pass a hand save off as it.
            await bot.FlushSave(cancellationToken);
            (uint Save, uint Block) before = DpptSaveFile.ReadFromFile(saveRamFile, bot.GameFlavor)?.Counters
                ?? throw new InvalidOperationException(
                    $"{copy}: the save file {saveRamFile} could not be read before saving; nothing was pressed. Press Resume again.");

            try
            {
                await StartMenuToAsync(config.SaveMenuActionId, "SAVE", " The shiny is still parked; nothing was saved.", s, dropWindow, stale, cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException(
                    $"{copy}: waited for {timeout.WaitingFor}; the game stayed {timeout.Last}. The shiny is still parked; nothing was saved.", timeout);
            }

            // The save is fixed waits; no state is read while it runs. Its check is the player free to move again.
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.SaveConfirmMacro));
            await bot.WaitForMacroAsync(cancellationToken);
            try
            {
                await GameStateWait.UntilAsync(bot.State, $"free to move after {config.SaveConfirmMacro}",
                    x => x.Screen == GameScreen.FieldFree, stale, logger, cancellationToken);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException(
                    $"{copy}: {config.SaveConfirmMacro} ran but the game stayed {timeout.Last}. " +
                    "The shiny is still on the emulator; save it by hand before closing anything.", timeout);
            }

            // The proof is the file: the counters (save, block) rise only when the game wrote a save; an ordinary save
            // raises the block counter alone (research doc, "The save after a shiny").
            await bot.FlushSave(cancellationToken);
            (uint Save, uint Block)? after = DpptSaveFile.ReadFromFile(saveRamFile, bot.GameFlavor)?.Counters;
            if (after is null || after.Value.CompareTo(before) <= 0)
            {
                throw new InvalidOperationException(
                    $"{copy}: the save counters did not rise (before {before}, after {after?.ToString() ?? "unreadable"}). " +
                    "The shiny is still on the emulator; save it by hand before closing anything.");
            }
            logger.LogInformation("[StarterHunt] {Handle}: saved, save counters {Before} -> {After}.", copy, before, after);
        }

        /// <summary>
        /// Read in this flavor's layout, then the other's: Diamond, Pearl and Platinum share the NDS SaveRAM folder,
        /// so a copy's trainer is compared with the other flavor's saves too. An HGSS save there reads as no save.
        /// </summary>
        public ushort? ReadTrainerId(string saveRamFile)
            => (DpptSaveFile.ReadFromFile(saveRamFile, bot.GameFlavor)
                ?? DpptSaveFile.ReadFromFile(saveRamFile, bot.GameFlavor == GameFlavor.Pt ? GameFlavor.DP : GameFlavor.Pt))?.TrainerId;

        public string? SaveDifference(string saveRamFile)
            => DpptSaveFile.ReadFromFile(saveRamFile, bot.GameFlavor) is { } save
                ? DpptSaveFile.Difference(save, entry.TrainerName!, entry.TrainerGender == "Girl", entry.RivalName!)
                : "the file holds no save";

        private bool StartMenu(GameSnapshot x) => x.Screen == GameScreen.FieldTask && x.TaskFunction == addresses.StartMenuTask
            && x.StartMenuState == StartMenuTakingInput;

        private Task<(GameSnapshot Confirmed, int Presses)> PressAsync(string macro, string what, string by, GameSnapshot at,
            Func<GameSnapshot, bool> confirmed, TimeSpan dropWindow, TimeSpan stale, CancellationToken cancellationToken)
            => RsBattleEvent.PressConfirmedAsync(bot, bot.State, macro, what, by, at, confirmed, dropWindow, stale, logger, cancellationToken, "StarterHunt");

        /// <summary>
        /// X on the field, then the start cursor walked to the entry with the given id; returns the start menu taking input
        /// on it. A menu without the entry stops with <paramref name="name"/> and <paramref name="stop"/> in the sentence.
        /// </summary>
        private async Task<GameSnapshot> StartMenuToAsync(int id, string name, string stop, GameSnapshot s, TimeSpan dropWindow, TimeSpan stale,
            CancellationToken cancellationToken)
        {
            string copy = bot.GameFileName;
            (s, _) = await PressAsync(X, $"{copy}: X on the field", "the start menu taking input", s, StartMenu, dropWindow, stale, cancellationToken);

            // The game remembers the start cursor; it is walked to the entry one press at a time, never through the wrap.
            int row = Array.IndexOf(s.MenuEntries!.Split(','), id.ToString());
            if (row < 0)
            {
                throw new InvalidOperationException($"{copy}: the start menu shows no {name} ({id}) in [{s.MenuEntries}].{stop}");
            }
            while (s.Prompt != row)
            {
                int from = s.Prompt!.Value;
                (string macro, string key, int next) = from > row ? (Up, "Up", from - 1) : (Down, "Down", from + 1);
                (s, _) = await PressAsync(macro, $"{copy}: {key} on the start menu {from} -> {next}", $"start cursor {next}", s,
                    x => StartMenu(x) && x.Prompt == next, dropWindow, stale, cancellationToken);
            }
            return s;
        }

        // The party count, [Anchor] + PartySize (research doc, "Memory"): the count only, never a slot. seen is the snapshot
        // the caller last saw, for the stop when the read fails.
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
