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

        /// <summary>
        /// Creates the save this hunt resets back to, if the per-instance ROM copy does not exist yet.
        /// Each emulator gets its own copy so each gets its own save file.
        /// </summary>
        public async Task EnsureSaveExistsAsync(Func<CancellationToken, Task> launchAndWaitReady, CancellationToken cancellationToken)
        {
            // Whether the save exists is recorded, not inferred from the copy being on disk. The copy
            // is made first and the save written minutes later, so a run interrupted in between leaves
            // a copy with nothing behind it -- and treating that as ready means continuing a game that
            // was never started, which desyncs every macro after it instead of failing.
            bool recordedSaveExists = await stateStore.IsSaveCreatedAsync(bot.GameFlavor, context.GameName);
            string extension = context.RomExtension;
            string target = $"{romDirectory}{context.GameName}{extension}";

            // All three have to hold. The record alone is not enough -- a copy deleted by hand takes
            // its save with it while the record survives -- the copy alone is not enough either, since
            // it exists for minutes before its save does, and the save file is checked directly
            // because the record cannot know it was moved or removed underneath it. The save must also be the
            // one the entry asks for: a copy made with other names or another gender is wiped and made again.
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

            // A duplicated trainer is thrown away and made again. Two saves sharing one agree on
            // exactly which PIDs are shiny, so the second explores nothing the first did not: it is
            // a wasted copy rather than a broken one, which is why running out of attempts is
            // reported and accepted instead of failing the hunt.
            for (int attempt = 1; ; attempt++)
            {
                // A fresh copy must start saveless, and the copy file is not where the save lives:
                // BizHawk keeps it in the copy's save-slot directory, which survives the copy being
                // deleted and recreated. Left in place, the new-game macro boots into a game that
                // already has a save -- the title menu gains a Continue entry and every recorded
                // press from there lands one row off.
                WipeSaveSlot();

                logger.LogInformation("[StarterHunt] {Recording}: creating a new save on {GameName}.", entry.RecordingName, context.GameName);

                await launchAndWaitReady(cancellationToken);
                await steps.MakeSaveAsync(SaveRamFile, cancellationToken);
                await bot.DisposeAsync();

                // A save that is not the one the entry asks for is remade on the same attempts as a clashing
                // trainer, but running out of them stops the hunt: a hunt on the wrong save is not a wasted copy.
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
                    // The save is verified separately by the hunt itself; an unreadable trainer id
                    // is not grounds to sit here remaking it.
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

            // Only now, once the save is actually on disk. Recording it earlier would make an
            // interrupted creation look complete.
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

        /// <summary>
        /// Where this copy's save lives. The fork names SaveRAM after the ROM file, so the path is
        /// derived rather than discovered -- one file per copy, in one directory.
        /// </summary>
        public string SaveRamFile => Path.Combine(SaveRamDirectory, $"{context.GameName}.SaveRAM");

        /// <summary>
        /// The name of another save already using this trainer id, or null when it is new. Every save
        /// on this console the flavor's reader can read is compared, not just this game's copies: two
        /// saves that agree on a trainer agree on which pokemon are shiny regardless of which game they
        /// belong to. Diamond, Pearl and Platinum read each other's saves; an HGSS save in the same
        /// folder reads as no save and is skipped.
        /// </summary>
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

        /// <summary>
        /// Removes this copy's save and the backups BizHawk keeps beside it. The .bak files matter:
        /// left behind, BizHawk restores one and the new-game macro boots into a game that already
        /// has a save, where the title menu gains a Continue entry and every recorded press from
        /// there lands one row off.
        /// </summary>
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
