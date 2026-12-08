using ShinyBotHunter.Bot;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Games.Dppt
{
    /// <summary>Diamond, Pearl and Platinum's starter hunt steps.</summary>
    public sealed class DpptStarterHuntSteps : IStarterHuntSteps
    {
        private readonly IBot bot;
        private readonly StarterHuntEntry entry;

        public DpptStarterHuntSteps(IBot bot, StarterHuntEntry entry)
        {
            this.bot = bot;
            this.entry = entry;
        }

        public Task MakeSaveAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException("Making a Diamond, Pearl or Platinum save lands with #779.");

        public Task<bool> TakeStarterAsync(ushort species, CancellationToken cancellationToken)
            => throw new NotSupportedException("Taking a Diamond, Pearl or Platinum starter lands with #780.");

        public Task SaveAfterShinyAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException("Saving after a Diamond, Pearl or Platinum shiny lands with #781.");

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
    }
}
