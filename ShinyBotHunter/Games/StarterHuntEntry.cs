namespace ShinyBotHunter.Games
{
    // PhaseName is the hunt's milestone on Ruby and Sapphire, the entry's own on Diamond, Pearl and Platinum. The three
    // names are null on Ruby and Sapphire; on Diamond, Pearl and Platinum TrainerGender is "Boy" or "Girl".
    public record StarterHuntEntry(string RomHandle, string Starter, string RecordingName, bool RequireFemale, string PhaseName,
        string? TrainerName = null, string? TrainerGender = null, string? RivalName = null);
}
