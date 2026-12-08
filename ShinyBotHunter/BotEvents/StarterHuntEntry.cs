using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.BotEvents
{
    /// <summary>
    /// One hunt: which ROM to play, which starter to take, what to file encounters under, and
    /// whether only a female counts -- per entry, since breeding plans differ per starter.
    /// PhaseName is the milestone the entry's encounters and done record go under: the hunt's on
    /// Ruby and Sapphire, the entry's own on Diamond, Pearl and Platinum. The three names are null
    /// on Ruby and Sapphire; on Diamond, Pearl and Platinum TrainerGender is "Boy" or "Girl".
    /// </summary>
    public record StarterHuntEntry(string RomHandle, string Starter, string RecordingName, bool RequireFemale, string PhaseName,
        string? TrainerName = null, string? TrainerGender = null, string? RivalName = null)
    {
        /// <summary>
        /// The entry a starter box asks for, or an ArgumentException with the one sentence Start
        /// refuses it with. The box's game and starter are already checked present and its ROM found.
        /// </summary>
        internal static StarterHuntEntry From(NewEventLegArguments box, RomInfo rom, string? huntMilestone, StarterHuntConfig config,
            Func<string, string?> locationOf, GameProfile profile, PokemonMetadataService metadata)
        {
            string gameName = box.GameName!;
            string starter = box.Starter!;
            if (!config.StarterMacros.ContainsKey(starter))
            {
                string[] starters = config.StarterMacros.Keys.ToArray();
                string named = starters.Length == 1 ? starters[0] : $"{string.Join(", ", starters[..^1])} and {starters[^1]}";
                throw new ArgumentException($"{rom.Version} has {named}.");
            }
            string recordingName = string.IsNullOrWhiteSpace(box.RecordingName) ? gameName : box.RecordingName;
            bool requireFemale = box.RequireFemale ?? false;

            if (rom.Flavor == GameFlavor.RS)
            {
                if (!string.IsNullOrWhiteSpace(box.PhaseName) || !string.IsNullOrWhiteSpace(box.TrainerName)
                    || !string.IsNullOrWhiteSpace(box.TrainerGender) || !string.IsNullOrWhiteSpace(box.RivalName))
                {
                    throw new ArgumentException("Milestone per starter, trainer name, gender and rival name are for Diamond, Pearl and Platinum.");
                }
                if (string.IsNullOrWhiteSpace(huntMilestone)) throw new ArgumentException("A milestone must be chosen for the shiny starter hunt.");
                return new StarterHuntEntry(gameName, starter, recordingName, requireFemale, huntMilestone);
            }

            if (string.IsNullOrWhiteSpace(box.TrainerName)) throw new ArgumentException("Every Diamond, Pearl or Platinum starter needs a trainer name.");
            if (string.IsNullOrWhiteSpace(box.RivalName)) throw new ArgumentException("Every Diamond, Pearl or Platinum starter needs a rival name.");
            if (string.IsNullOrWhiteSpace(box.PhaseName)) throw new ArgumentException("Every Diamond, Pearl or Platinum starter needs a milestone.");
            if (!IsGameName(box.TrainerName)) throw new ArgumentException("TrainerName must be 1 to 7 letters or digits.");
            if (!IsGameName(box.RivalName)) throw new ArgumentException("RivalName must be 1 to 7 letters or digits.");
            string gender = string.IsNullOrEmpty(box.TrainerGender) ? "Boy" : box.TrainerGender;
            if (gender is not ("Boy" or "Girl")) throw new ArgumentException("TrainerGender must be Boy or Girl.");

            if (locationOf(box.PhaseName) is { } location)
            {
                StaticLocation place = PhaseTarget.FindMilestone(profile.Milestones, rom.Version, location)?.Static
                    ?? throw new ArgumentException("That milestone is not at a Diamond, Pearl or Platinum starter's place.");
                if (place.Species != metadata.GetPokemonMetadata(starter).Id)
                {
                    string species = metadata.GetPokemonMetadata(place.Species).PokemonName;
                    throw new ArgumentException($"That milestone is for {species} at {place.Name.Split(" - ")[0]}.");
                }
            }

            return new StarterHuntEntry(gameName, starter, recordingName, requireFemale, box.PhaseName, box.TrainerName, gender, box.RivalName);
        }

        private static bool IsGameName(string name) => name.Length is >= 1 and <= 7 && name.All(char.IsAsciiLetterOrDigit);
    }
}
