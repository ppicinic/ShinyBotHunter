using Microsoft.Extensions.Options;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Emulators.Dolphin;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Target;

namespace ShinyBotHunter.Games.Rs
{
    // The Jirachi is a function of the save, so each cycle's PID is checked against the one the save predicts. The bot
    // never writes save bytes: the hunt save changes only by the game saving.
    public class WishmakerJirachiEvent : AbstractBotEvent<PokemonData?>
    {
        private const string ResultSuffix = "-WISHMKR";

        // Below this the save is not a whole 128 KiB flash image (BizHawk adds a 16-byte footer).
        internal const int FlashSize = 131072;

        private const int MenuPollMs = 250;
        private const int CycleWarnMs = 300000;
        // pokeruby's MENU_ACTION order: POKéMON is 1, as SAVE is 5.
        private const int PokemonMenuActionId = 1;
        // pokeruby pokemon_menu.c: SUMMARY is entry id 0 of the Pokémon submenu.
        private const string SummaryAction = "0";
        // A display hold for the person watching; it gates nothing.
        private const int SummaryHoldFrames = 180;
        private const ushort JirachiSpecies = 385;
        internal static readonly GameFilter Roms = new() { Flavor = GameFlavor.RS, TestedOnly = true };

        private readonly string gameName;
        private readonly string phaseName;
        private readonly int position;
        private readonly WishmakerJirachiConfig config;
        private readonly BotFactory botFactory;
        private readonly PokemonPersistenceService persistence;
        private readonly ShinyAlertService alerts;
        private readonly PokemonStateReader reader;
        private readonly ApplicationSettings settings;
        private readonly (string HuntSave, string ResultSave, string HuntRom, string ResultRom) paths;
        private readonly ILogger<WishmakerJirachiEvent> logger;

        public WishmakerJirachiEvent(string gameName, string phaseName, string extension, int position,
            WishmakerJirachiConfig config, IServiceProvider provider)
        {
            this.gameName = gameName;
            this.phaseName = phaseName;
            this.position = position;
            this.config = config;
            botFactory = provider.GetRequiredService<BotFactory>();
            persistence = provider.GetRequiredService<PokemonPersistenceService>();
            alerts = provider.GetRequiredService<ShinyAlertService>();
            reader = provider.GetRequiredService<PokemonStateReader>();
            settings = provider.GetRequiredService<IOptions<ApplicationSettings>>().Value;
            logger = provider.GetRequiredService<ILogger<WishmakerJirachiEvent>>();

            paths = PathsFor(settings.ROMBaseDirectory, settings.BizHawkBaseDirectory, gameName, extension);
            // Runs in BotService's Start, so each refusal comes back as a 400 before anything launches.
            CheckSetup(paths.HuntSave, Path.Combine(settings.DolphinBaseDirectory, "Dolphin.exe"),
                settings.GbaBiosPath, settings.ColosseumBonusDiscPath);
        }

        internal static Task<(IBotEvent Event, GameState State, string Name)> StartWishmakerJirachiAsync(HuntStart start)
        {
            NewEventArguments args = start.Args;
            if (string.IsNullOrWhiteSpace(args.GameName)) throw new ArgumentException("A game must be chosen for the Wishmaker Jirachi Hunt.");
            if (string.IsNullOrWhiteSpace(args.PhaseName)) throw new ArgumentException("A milestone must be chosen for the Wishmaker Jirachi Hunt.");

            RomInfo rom = start.Provider.GetRequiredService<RomInfoService>().GetByHandle(args.GameName)
                ?? throw new ArgumentException($"No ROM named '{args.GameName}' was found.");
            if (!Roms.Matches(rom))
            {
                throw new ArgumentException(
                    $"Wishmaker Jirachi Hunt runs only on a tested Ruby or Sapphire ROM (revision 2); {args.GameName} is {rom.DisplayName}.");
            }
            GameProfiles profiles = start.Provider.GetRequiredService<GameProfiles>();
            start.RequireCapability(profiles.Get(GameFlavor.RS));

            var hunt = new WishmakerJirachiEvent(args.GameName, args.PhaseName, rom.Extension, start.Position, WishmakerJirachiConfig.Load(), start.Provider);

            var huntState = new GameState { Profile = profiles.Get(GameFlavor.RS), RefreshDashboard = start.Refresh, Milestone = args.PhaseName, Target = new ShinyTarget() };
            huntState.State.Push(EventState.Running);
            return Task.FromResult<(IBotEvent Event, GameState State, string Name)>((hunt, huntState, $"Wishmaker Jirachi: {args.GameName}"));
        }

        public override async Task<PokemonData?> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            // One-time backup, never written again. Not "{name}.SaveRAM.bak": BizHawk writes that
            // itself on every flush.
            string backup = paths.HuntSave + ".wishmaker.bak";
            if (!File.Exists(backup))
            {
                File.Copy(paths.HuntSave, backup);
                logger.LogInformation("[Wishmaker] Backed up the hunt save to {Backup}.", backup);
            }
            if (!File.Exists(paths.ResultRom))
            {
                File.Copy(paths.HuntRom, paths.ResultRom);
            }

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PokemonData jirachi = await CycleAsync(state, cancellationToken);
                if (jirachi.IsShiny)
                {
                    return jirachi;
                }
            }
        }

        private async Task<PokemonData> CycleAsync(GameState state, CancellationToken ct)
        {
            DateTime started = DateTime.UtcNow;

            await PlayAndSaveAsync(ct);
            ct.ThrowIfCancellationRequested();

            byte[] preDisc = File.ReadAllBytes(paths.HuntSave);
            ushort seed = Gen3SaveFile.ReadWishmakerSeed(preDisc);
            uint predicted = Gen3SaveFile.PredictWishmakerPid(seed);
            logger.LogInformation("[Wishmaker] Seed {Seed:X4} predicts PID {Predicted:X8}.", seed, predicted);

            await RunDiscAsync(ct);
            ct.ThrowIfCancellationRequested();

            PokemonData jirachi = await ShowAndReadResultAsync(state, seed, predicted, ct);

            double elapsedMs = (DateTime.UtcNow - started).TotalMilliseconds;
            if (elapsedMs > CycleWarnMs)
            {
                logger.LogInformation("[Wishmaker] Cycle took {Seconds:0} s, over the {Budget} s budget.", elapsedMs / 1000, CycleWarnMs / 1000);
            }
            return jirachi;
        }

        // Disposing the bot flushes and closes it, on success and on failure alike.
        private async Task PlayAndSaveAsync(CancellationToken ct)
        {
            byte[] before = File.ReadAllBytes(paths.HuntSave);
            uint previousMax = MaxLiveCounter(before);

            IBot bot = botFactory.CreateBot(botFactory.BuildGameContext(gameName, -1, position));
            try
            {
                var pointers = new RsSession(bot).Addresses;
                var game = new RsStateReader(bot, pointers, trainingReads: true);
                await bot.LaunchAsync();
                await WaitUntilReadyAsync(bot, pointers, "", ct);
                if (await ReachFieldAsync(bot, pointers, ct) is { } stop)
                {
                    throw new InvalidOperationException(stop);
                }

                await WaitFramesAsync(FrameReader(bot, pointers, ct), Random.Shared.Next(config.MinPlayMs, config.MaxPlayMs + 1) * 60 / 1000,
                    RsStarterHuntSteps.FieldStale, "the play stretch", ct);

                string saveMacro = MacroRegistry.Instance.GetMacro(GameFlavor.RS, config.SaveMacro);
                // Never cancelled: a cancel lands after the save, never mid-write.
                Task Save(uint max) => SaveAsync(bot, game, pointers, config.SaveMenuActionId, saveMacro,
                    () => Gen3SaveFile.TryUntilSavedAsync(bot, paths.HuntSave, max, TimeSpan.FromMilliseconds(config.SaveTimeoutMs), CancellationToken.None),
                    max, config.SaveTimeoutMs, logger);
                await Save(previousMax);
                byte[] after = ReadHuntSave();
                if (!FirstBlockAdvanced(before, after))
                {
                    logger.LogWarning("[Wishmaker] The save landed in the second block; saving again.");
                    await Save(MaxLiveCounter(after));
                }
            }
            finally
            {
                await bot.DisposeAsync();
            }
        }

        private async Task WaitUntilReadyAsync(IBot bot, RsPointerService pointers, string after, CancellationToken ct)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(config.LaunchReadyTimeoutMs);
            string lastProblem = "no attempt completed";
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    await bot.ReadUShortAsync(pointers.Anchor);
                    return;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
                {
                    lastProblem = ex.Message;
                }
                await Task.Delay(MenuPollMs, ct);
            }
            throw new TimeoutException(
                $"EmuHawk for {gameName} was not responding {config.LaunchReadyTimeoutMs} ms after launch ({lastProblem}).{after}");
        }

        private async Task<string?> ReachFieldAsync(IBot bot, RsPointerService pointers, CancellationToken ct) =>
            await RsStarterHuntSteps.WaitForIntroAsync(bot, RsStarterHuntSteps.LaunchDeadline, ct)
                ?? await ContinueAsync(bot, MacroRegistry.Instance.GetMacro(GameFlavor.RS, config.ContinueMacro), async () =>
                {
                    ChainBlockResult[] read = await bot.ReadChainBlocksAsync([new(pointers.Callback2, [], 4), new(pointers.FieldControlsLock, [], 1)], ct: ct);
                    return (BitConverter.ToUInt32(read[0].Bytes), read[1].Bytes[0]);
                }, pointers.OverworldCallback2, RsStarterHuntSteps.FieldStale, logger, ct);

        // The load's first frames read lock 0 with callback 1 set (press-readings.md, Wishmaker R-A), so the free field
        // is callback 2 CB2_Overworld with lock 0, read in one request.
        internal static async Task<string?> ContinueAsync(IBot bot, string macro, Func<Task<(uint Callback2, byte Lock)>> readField, uint? overworld,
            TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            var (free, last) = await GameStateWait.PressThenAsync(bot, macro,
                () => GameStateWait.TryUntilAsync(readField, f => f.Callback2 == overworld && f.Lock == 0, stale, null, ct), ct);
            string field = $"callback2 0x{last.Callback2:X8}, lock {last.Lock}";
            if (!free)
            {
                return $"{bot.GameFileName}: sent the continue, but the free field (CB2_Overworld, lock 0) did not come within {stale.TotalSeconds:0} s unchanged; last seen {field}. Nothing more was pressed.";
            }
            logger.LogInformation("[Wishmaker] in the field after the continue ({Field}).", field);
            return null;
        }

        private static Func<Task<uint>> FrameReader(IBot bot, RsPointerService pointers, CancellationToken ct) =>
            async () => BitConverter.ToUInt32((await bot.ReadChainBlocksAsync([new(pointers.VBlankCounter, [], 4)], ct: ct))[0].Bytes);

        internal static async Task WaitFramesAsync(Func<Task<uint>> readFrame, int frames, TimeSpan stale, string stretch, CancellationToken ct)
        {
            uint start = await readFrame();
            var (done, last) = await GameStateWait.TryUntilAsync(readFrame, f => unchecked(f - start) >= frames, stale, null, ct);
            if (!done)
            {
                throw new InvalidOperationException(
                    $"The frame counter (gMain.vblankCounter1) stopped at {last} for {stale.TotalSeconds:0} s, {unchecked(last - start)} of {frames} frames into {stretch}.");
            }
        }

        internal static async Task SaveAsync(IBot bot, IGameStateReader game, RsPointerService pointers, int saveActionId, string saveMacro,
            Func<Task<(bool Matched, string Last)>> saved, uint previousMax, int timeoutMs, ILogger logger)
        {
            await RsStartMenuService.OpenOnAsync(bot, game, pointers, saveActionId, RsPickupTakeEvent.RetryAfter, RsPickupTakeEvent.Stale, logger, CancellationToken.None);
            var (matched, last) = await GameStateWait.PressThenAsync(bot, saveMacro, saved);
            if (!matched)
            {
                throw new TimeoutException(
                    $"In-game save: no complete block with counters above {previousMax} within {timeoutMs} ms; last seen {last}.");
            }
        }

        // One read after the poll saw the block, shared as the poll reads it; no Jirachi exists yet, so a failed read stops.
        private byte[] ReadHuntSave()
        {
            byte[] save;
            try
            {
                using var stream = new FileStream(paths.HuntSave, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                save = new byte[stream.Length];
                stream.ReadExactly(save);
            }
            catch (IOException ex)
            {
                throw new InvalidOperationException($"The in-game save reached {paths.HuntSave}, but reading it back for the first block failed: {ex.Message}", ex);
            }
            return save.Length >= FlashSize ? save
                : throw new InvalidOperationException($"The in-game save reached {paths.HuntSave}, but reading it back for the first block gave a {save.Length}-byte file.");
        }

        private async Task RunDiscAsync(CancellationToken ct)
        {
            // Created first, so it is listening when Dolphin's DSU client looks for it.
            await using var pad = new DolphinPad(config.DsuPort);
            await using var launcher = new DolphinLauncher(settings.DolphinBaseDirectory, settings.ColosseumBonusDiscPath);
            await launcher.LaunchAsync(paths.HuntSave, paths.HuntRom, TimeSpan.FromMilliseconds(config.LaunchReadyTimeoutMs), ct);

            await BonusDisc.DriveGiftAsync(
                launcher.Memory.ReadByte,
                (button, c) => pad.PressAsync(button, BonusDisc.HoldMs, c),
                c => new DolphinGbaWindow(launcher.ProcessId).ResetAsync(TimeSpan.FromMilliseconds(config.DiscPromptTimeoutMs), c),
                launcher.GbaSavePath,
                config.DiscMenuTimeoutMs / BonusDisc.RightIntervalMs,
                config.DiscMenuTimeoutMs / BonusDisc.PlayIntervalMs,
                config.DiscPromptTimeoutMs / BonusDisc.PromptIntervalMs,
                TimeSpan.FromMilliseconds(config.TransferTimeoutMs),
                logger,
                ct);

            File.Copy(launcher.GbaSavePath, paths.ResultSave, overwrite: true);
        }

        // After this EmuHawk answers the Jirachi exists only in the result save, so a failed check parks with it open; the
        // bot is disposed on every way out, the park's Cancel included.
        private async Task<PokemonData> ShowAndReadResultAsync(GameState state, ushort seed, uint predicted, CancellationToken ct)
        {
            // The header stays the original's: the suffixed ROM is a byte copy of it.
            var context = botFactory.BuildGameContext(gameName, -1, position);
            context.SourceGameName = gameName + ResultSuffix;
            IBot bot = botFactory.CreateBot(context);
            try
            {
                var pointers = new RsSession(bot).Addresses;
                await bot.LaunchAsync();
                await WaitUntilReadyAsync(bot, pointers, $" The Jirachi is in {paths.ResultSave}, unread.", ct);

                var (jirachi, park) = await ReadResultAsync(bot, new RsStateReader(bot, pointers, trainingReads: true), pointers,
                    () => ReachFieldAsync(bot, pointers, ct),
                    async () =>
                    {
                        ChainBlockResult[] read = await bot.ReadChainBlocksAsync([new(pointers.Callback2, [], 4), new(pointers.PaletteFadeActive, [], 1)], ct: ct);
                        return (BitConverter.ToUInt32(read[0].Bytes), read[1].Bytes[0]);
                    },
                    FrameReader(bot, pointers, ct), () => reader.GetPartyState(bot), seed, predicted,
                    RsPickupTakeEvent.RetryAfter, RsPickupTakeEvent.Stale, logger, ct);
                if (park is not null)
                {
                    if (jirachi is { IsShiny: true })
                    {
                        await alerts.NotifyTargetFoundAsync(Record(jirachi, phaseName, gameName));
                    }
                    await ParkAsync(state, LogLevel.Warning, $"{park} The Jirachi is in {paths.ResultSave}; EmuHawk is left as it is. Cancel to close it.", ct);
                }

                PersistPokemonData record = Record(jirachi!, phaseName, gameName);
                await persistence.AddEncounterAsync(record);

                if (jirachi!.IsShiny)
                {
                    await persistence.AddCaughtPokemonAsync(record);
                    await alerts.NotifyTargetFoundAsync(record);
                    state.TargetPokemon = record;
                    await ParkAsync(state, LogLevel.Information,
                        $"SHINY Jirachi PID {jirachi.PID:X8} in {paths.ResultSave}, open in EmuHawk at its summary. Cancel to close it.", ct);
                }
                return jirachi;
            }
            finally
            {
                await bot.DisposeAsync();
            }
        }

        // The Jirachi once its summary has been on view, or the park reason; nothing is pressed after a failed check. A
        // PID mismatch comes with the Jirachi, so the park can say whether it is shiny.
        internal static async Task<(PokemonData? Jirachi, string? Park)> ReadResultAsync(IBot bot, IGameStateReader game, RsPointerService pointers,
            Func<Task<string?>> reachField, Func<Task<(uint Callback2, byte Fade)>> readSummary, Func<Task<uint>> readFrame,
            Func<Task<PokemonState>> readParty, ushort seed, uint predicted, TimeSpan retryAfter, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            bool List(GameSnapshot x, int cursor) => x.Screen == GameScreen.OtherApp && x.TaskFunction == pointers.FieldPartyMenuTask
                && x.AppState == 0 && x.TextPrinter is null && x.PartyMonIndex == cursor;
            bool PokemonMenu(GameSnapshot x, int prompt) => x.Screen == GameScreen.OtherApp && x.TaskFunction == pointers.PokemonMenuTask
                && x.AppState == 0 && x.Prompt == prompt;
            Task<(GameSnapshot Confirmed, int Presses)> Press(string macro, string what, string by, GameSnapshot at, Func<GameSnapshot, bool> confirmed)
                => GameStateWait.PressConfirmedAsync(bot, game, macro, what, by, at, confirmed, retryAfter, stale, logger, ct, "Wishmaker");

            PokemonState party;
            try
            {
                if (await reachField() is { } stop)
                {
                    return (null, stop);
                }
                // Steers the presses only; the logged value is read after the summary is on view.
                int last = await bot.ReadByteAsync(pointers.Anchor) - 1;
                GameSnapshot s = await RsStartMenuService.OpenOnAsync(bot, game, pointers, PokemonMenuActionId, retryAfter, stale, logger, ct);
                (s, _) = await Press(RsPickupTakeEvent.A, "A on POKéMON", "the party list taking keys on cursor 0", s, x => List(x, 0));
                for (int cursor = 0; cursor < last; cursor++)
                {
                    int from = cursor;
                    (s, _) = await Press(RsPickupTakeEvent.Down, $"Down on the party list {from} -> {from + 1}", $"the party cursor on {from + 1}", s,
                        x => List(x, from + 1));
                }
                (s, _) = await Press(RsPickupTakeEvent.A, $"A on cursor {last}", $"slot {last + 1}'s Pokémon menu", s,
                    x => PokemonMenu(x, 0) && x.MenuEntries is not null);
                int summary = Array.IndexOf(s.MenuEntries!.Split(','), SummaryAction);
                while (s.Prompt < summary)
                {
                    int from = s.Prompt!.Value;
                    (s, _) = await Press(RsPickupTakeEvent.Down, $"Down on slot {last + 1}'s menu {from} -> {from + 1}", $"the menu cursor on {from + 1}", s,
                        x => PokemonMenu(x, from + 1));
                }
                await Press(RsPickupTakeEvent.A, "A on SUMMARY", "the Pokémon menu task gone", s, x => x.TaskFunction != pointers.PokemonMenuTask);

                var (onView, seen) = await GameStateWait.TryUntilAsync(readSummary,
                    x => x.Callback2 == pointers.SummaryMainCallback2 && (x.Fade & 0x80) == 0, stale, null, ct);
                if (!onView)
                {
                    return (null, $"{bot.GameFileName}: sent A on SUMMARY, but the summary (callback2 0x{pointers.SummaryMainCallback2:X8}, fade 0) did not come on view within {stale.TotalSeconds:0} s unchanged; last seen callback2 0x{seen.Callback2:X8}, fade {seen.Fade >> 7}. Nothing more was pressed.");
                }
                logger.LogInformation("[Wishmaker] summary on view");
                await WaitFramesAsync(readFrame, SummaryHoldFrames, stale, "the summary hold", ct);
                party = await readParty();
            }
            catch (Exception ex) when (ex is GameStateTimeoutException or InvalidOperationException or PartyReadUnavailableException)
            {
                return (null, ex.Message);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
            {
                return (null, $"{bot.GameFileName}: EmuHawk did not answer ({ex.Message}). Nothing more was pressed.");
            }

            // The gift lands in the first free slot, which is the last one filled.
            PokemonData jirachi = party.PartyPokemon[party.PartySize - 1]!;
            if (jirachi.Species != JirachiSpecies)
            {
                return (null, $"Jirachi not in the RAM party: party size {party.PartySize}, slot {party.PartySize - 1} is species {jirachi.Species}.");
            }
            if (jirachi.PID != predicted)
            {
                return (jirachi, $"Jirachi PID {jirachi.PID:X8} is not the {predicted:X8} that seed {seed:X4} predicts: " +
                    $"the disc read a different save than the hunt wrote. It is {(jirachi.IsShiny ? "shiny" : "not shiny")}.");
            }
            logger.LogInformation("[Wishmaker] predicted {Predicted:X8} got {Pid:X8}{Shiny}", predicted, jirachi.PID, jirachi.IsShiny ? " SHINY" : "");
            return (jirachi, null);
        }

        private async Task ParkAsync(GameState state, LogLevel level, string sentence, CancellationToken ct)
        {
            state.State.Push(EventState.Waiting);
            logger.Log(level, "[Wishmaker] {Sentence}", sentence);
            await Task.Delay(Timeout.Infinite, ct);
        }

        internal static PersistPokemonData Record(PokemonData jirachi, string phaseName, string gameName) => new()
        {
            PokemonData = jirachi,
            Game = GameFlavor.RS,
            Phase = phaseName,
            GameFileName = gameName,
            DateTime = DateTime.UtcNow,
        };

        private static uint MaxLiveCounter(byte[] save) =>
            Gen3SaveFile.ReadSections(save, Gen3SaveFile.LiveBlockOffset(save)!.Value).Max(s => s.Counter);

        // The fork names SaveRAM after the ROM file, so EmuHawk on the suffixed ROM opens the result, not the hunt's.
        internal static (string HuntSave, string ResultSave, string HuntRom, string ResultRom) PathsFor(
            string romDirectory, string bizHawkDirectory, string gameName, string extension)
        {
            return (
                GameContext.SaveRamFile(bizHawkDirectory, ConsoleType.GBA, gameName),
                GameContext.SaveRamFile(bizHawkDirectory, ConsoleType.GBA, gameName + ResultSuffix),
                $"{romDirectory}{gameName}{extension}",
                $"{romDirectory}{gameName}{ResultSuffix}{extension}");
        }

        // One sentence each, in the order the operator would fix them.
        internal static void CheckSetup(string huntSave, string dolphinExe, string biosPath, string isoPath)
        {
            if (!File.Exists(huntSave))
            {
                throw new ArgumentException($"No save at {huntSave}: start the game in BizHawk and save once before hunting Jirachi.");
            }

            byte[] save = File.ReadAllBytes(huntSave);
            if (save.Length < FlashSize)
            {
                throw new ArgumentException($"The save at {huntSave} is {save.Length} bytes, shorter than a {FlashSize}-byte Gen 3 save.");
            }

            int? live = Gen3SaveFile.LiveBlockOffset(save);
            if (live is null || !Gen3SaveFile.ReadSections(save, live.Value).All(s => s.Valid))
            {
                throw new ArgumentException($"The save at {huntSave} has no complete save block: save again in-game before hunting Jirachi.");
            }

            if (!Gen3SaveFile.HasPokedex(save))
            {
                throw new ArgumentException($"The save at {huntSave} has no Pokédex yet: the Bonus Disc needs one.");
            }

            if (Gen3SaveFile.ReadPartyCount(save) == 6)
            {
                throw new ArgumentException($"The save at {huntSave} has a full party: leave a slot free for Jirachi.");
            }

            if (!File.Exists(dolphinExe))
            {
                throw new ArgumentException($"Dolphin is not at {dolphinExe}: check DolphinBaseDirectory.");
            }
            if (!File.Exists(biosPath))
            {
                throw new ArgumentException($"The GBA BIOS is not at {biosPath}: check GbaBiosPath.");
            }
            if (!File.Exists(isoPath))
            {
                throw new ArgumentException($"The Colosseum Bonus Disc is not at {isoPath}: check ColosseumBonusDiscPath.");
            }
        }

        // The disc seeds Jirachi from the block at 0x0000, so a save that landed only in the second block would repeat
        // the last Jirachi.
        internal static bool FirstBlockAdvanced(byte[] before, byte[] after)
        {
            return Gen3SaveFile.ReadSections(after, 0).Max(s => s.Counter) > Gen3SaveFile.ReadSections(before, 0).Max(s => s.Counter);
        }
    }
}
