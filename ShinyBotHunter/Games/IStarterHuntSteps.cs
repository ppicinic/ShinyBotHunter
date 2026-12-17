namespace ShinyBotHunter.Games
{
    public interface IStarterHuntSteps
    {
        // The sentence the park line ends with: what the owner plays before pressing Resume.
        string ParkInstruction { get; }

        // From a launched, answering emulator on a copy with no save: plays a new game to the hunt's save point and
        // saves there. Done when the save is flushed to disk.
        Task MakeSaveAsync(string saveRamFile, CancellationToken cancellationToken);

        // From the title screen: takes the starter (species, a dex number) and plays until it is out in the first
        // battle. False when the wait ran out and the caller should read the party anyway; throws to stop the emulator.
        Task<bool> TakeStarterAsync(ushort species, CancellationToken cancellationToken);

        // From an emulator that has just answered its first read: done when the first macro may be sent.
        Task AfterLaunchAsync(CancellationToken cancellationToken);

        Task ProbeMemoryAsync();

        // Done when the next TakeStarterAsync may start.
        Task SoftResetAsync(CancellationToken cancellationToken);

        // Done when the save is flushed to disk. Throws to refuse the Resume; the shiny stays parked.
        Task SaveAfterShinyAsync(string saveRamFile, CancellationToken cancellationToken);

        ushort? ReadTrainerId(string saveRamFile);

        // Null when the save file holds the save the entry asks for; otherwise one sentence saying what differs.
        string? SaveDifference(string saveRamFile);
    }
}
