using ShinyBotHunter.Bot;
using ShinyBotHunter.Context;
using ShinyBotHunter.Games;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.BotEvents
{
    public class StarterSaveFiles
    {
        private readonly IBot bot;
        private readonly GameContext context;
        private readonly StarterHuntEntry entry;
        private readonly StarterHuntConfig config;
        private readonly StarterHuntStateStore stateStore;
        private readonly IStarterHuntSteps steps;
        private readonly string romDirectory;
        private readonly string bizHawkDirectory;
        private readonly ILogger<StarterSaveFiles> logger;

        public StarterSaveFiles(IBot bot, GameContext context, StarterHuntEntry entry, StarterHuntConfig config, StarterHuntStateStore stateStore, IStarterHuntSteps steps, string romDirectory, string bizHawkDirectory, ILogger<StarterSaveFiles> logger)
        {
            this.bot = bot;
            this.context = context;
            this.entry = entry;
            this.config = config;
            this.stateStore = stateStore;
            this.steps = steps;
            this.romDirectory = romDirectory;
            this.bizHawkDirectory = bizHawkDirectory;
            this.logger = logger;
        }

        // Each emulator gets its own ROM copy, so each gets its own save file.
        public async Task EnsureSaveExistsAsync(Func<CancellationToken, Task> launchAndWaitReady, CancellationToken cancellationToken)
        {
            bool recordedSaveExists = await stateStore.IsSaveCreatedAsync(bot.GameFlavor, context.GameName);
            string extension = context.RomExtension;
            string target = $"{romDirectory}{context.GameName}{extension}";

            // All three: a copy deleted by hand leaves its record, a copy exists minutes before its save, and the
            // record cannot see a save moved underneath it. A save not the entry's (other names or gender) is remade.
            if (recordedSaveExists && File.Exists(target) && File.Exists(SaveRamFile))
            {
                string? difference = steps.SaveDifference(SaveRamFile);
                if (difference is null)
                {
                    return;
                }
                logger.LogInformation(
                    "[StarterHunt] {Recording}: the save on {GameName} differs from the entry ({Difference}); " +
                    "wiping it and making it again.", entry.RecordingName, context.GameName, difference);
            }

            if (!File.Exists(target))
            {
                File.Copy($"{romDirectory}{context.SourceGameName}{extension}", target);
            }

            // Two saves sharing a trainer agree on which PIDs are shiny, so a duplicate is remade; it is a wasted copy,
            // not a broken one, so running out of attempts is reported and accepted.
            for (int attempt = 1; ; attempt++)
            {
                // BizHawk keeps the save in the copy's save-slot directory, which survives the copy being deleted and
                // recreated; a fresh copy must start saveless.
                WipeSaveSlot();

                logger.LogInformation("[StarterHunt] {Recording}: creating a new save on {GameName}.", entry.RecordingName, context.GameName);

                await launchAndWaitReady(cancellationToken);
                await steps.MakeSaveAsync(SaveRamFile, cancellationToken);
                await bot.DisposeAsync();

                // A save not the entry's is remade on the same attempts as a clashing trainer, but running out stops
                // the hunt: a hunt on the wrong save is not a wasted copy.
                string? difference = steps.SaveDifference(SaveRamFile);
                if (difference is not null)
                {
                    if (attempt >= config.SaveTrainerIdRetries)
                    {
                        throw new InvalidOperationException(
                            $"{entry.RecordingName}: the new save on {context.GameName} still differs from the entry after {attempt} attempts: {difference}.");
                    }
                    logger.LogWarning(
                        "[StarterHunt] {Recording}: the new save on {GameName} differs from the entry ({Difference}). " +
                        "Wiping and creating the save again (attempt {Attempt} of {Attempts}).",
                        entry.RecordingName, context.GameName, difference, attempt + 1, config.SaveTrainerIdRetries);
                    continue;
                }

                ushort? trainerId = steps.ReadTrainerId(SaveRamFile);
                if (trainerId is null)
                {
                    // The hunt verifies the save itself; an unreadable trainer id is no reason to remake it.
                    logger.LogInformation(
                        "[StarterHunt] {Recording}: could not read a trainer id from the new save " +
                        "on {GameName}; keeping it and continuing.", entry.RecordingName, context.GameName);
                    break;
                }

                string? clash = SaveSharingTrainerId(trainerId.Value);
                if (clash is null)
                {
                    logger.LogInformation("[StarterHunt] {Recording}: trainer id {TrainerId} on {GameName}.", entry.RecordingName, trainerId, context.GameName);
                    break;
                }

                if (attempt >= config.SaveTrainerIdRetries)
                {
                    logger.LogInformation(
                        "[StarterHunt] {Recording}: trainer id {TrainerId} still clashes with {Clash} after " +
                        "{Attempt} attempts. Keeping it -- the save-creation macro may not reach enough RNG frames " +
                        "to produce a distinct trainer.", entry.RecordingName, trainerId, clash, attempt);
                    break;
                }

                logger.LogWarning(
                    "[StarterHunt] {Recording}: trainer id {TrainerId} already belongs to {Clash}. " +
                    "Wiping and creating the save again (attempt {Attempt} of {Attempts}).",
                    entry.RecordingName, trainerId, clash, attempt + 1, config.SaveTrainerIdRetries);
            }

            // Only once the save is on disk; recorded earlier, an interrupted creation would look complete.
            await stateStore.MarkSaveCreatedAsync(bot.GameFlavor, context.GameName);
            logger.LogInformation("[StarterHunt] {Recording}: save created on {GameName}.", entry.RecordingName, context.GameName);
        }

        private string SaveRamDirectory
            => Path.Combine(bizHawkDirectory, BizHawkSystemFolder(context.ConsoleType), "SaveRAM");

        // BizHawk's own per-system folder names under its install (GBA, NDS), not ours: DS is "NDS" there.
        private static string BizHawkSystemFolder(ConsoleType console) => console switch
        {
            ConsoleType.GBA => "GBA",
            ConsoleType.DS => "NDS",
            _ => throw new InvalidOperationException($"No BizHawk folder known for console {console}.")
        };

        // The fork names SaveRAM after the ROM file, so the path is derived, not discovered.
        public string SaveRamFile => Path.Combine(SaveRamDirectory, $"{context.GameName}.SaveRAM");

        // Every save on this console the flavor's reader can read is compared, not just this game's copies: Diamond,
        // Pearl and Platinum read each other's saves; an HGSS save in the same folder reads as none and is skipped.
        private string? SaveSharingTrainerId(ushort trainerId)
        {
            if (!Directory.Exists(SaveRamDirectory))
            {
                return null;
            }

            string mine = Path.GetFileName(SaveRamFile);
            foreach (string save in Directory.EnumerateFiles(SaveRamDirectory, "*.SaveRAM"))
            {
                if (string.Equals(Path.GetFileName(save), mine, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (steps.ReadTrainerId(save) == trainerId)
                {
                    return Path.GetFileNameWithoutExtension(save);
                }
            }
            return null;
        }

        // The .bak files go too: left behind, BizHawk restores one, the title menu gains a Continue entry and every
        // recorded press of the new-game macro lands one row off.
        private void WipeSaveSlot()
        {
            if (!Directory.Exists(SaveRamDirectory))
            {
                return;
            }

            string prefix = Path.GetFileName(SaveRamFile);
            string[] stale = Directory.EnumerateFiles(SaveRamDirectory, $"{prefix}*").ToArray();
            if (stale.Length == 0)
            {
                return;
            }

            logger.LogInformation("[StarterHunt] {Recording}: wiping {Stale} stale save file(s) for {GameName}.", entry.RecordingName, stale.Length, context.GameName);
            foreach (string file in stale)
            {
                File.Delete(file);
            }
        }
    }
}
