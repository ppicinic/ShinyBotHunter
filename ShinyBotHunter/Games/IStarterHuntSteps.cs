namespace ShinyBotHunter.Games
{
    /// <summary>
    /// The starter hunt's per-game steps for one emulator hunting one entry, made per StarterHuntEvent.
    /// The waves, the party read, legality, the log, the keep decision and parking stay in the shared classes.
    /// </summary>
    public interface IStarterHuntSteps
    {
        /// <summary>The sentence the park line ends with: what the owner plays before pressing Resume.</summary>
        string ParkInstruction { get; }

        /// <summary>
        /// From a launched, answering emulator on a copy with no save: plays a new game to the hunt's save point
        /// and saves there. Done when the save is flushed to disk; the caller closes the emulator and reads the file.
        /// </summary>
        Task MakeSaveAsync(string saveRamFile, CancellationToken cancellationToken);

        /// <summary>
        /// From the title screen after a launch or a soft reset: continues the save, takes the entry's starter
        /// (species is its dex number) and plays until it is out in the first battle. True when it was seen out;
        /// false when the wait ran out and the caller should read the party anyway. Throws to stop the emulator.
        /// </summary>
        Task<bool> TakeStarterAsync(ushort species, CancellationToken cancellationToken);

        /// <summary>From an emulator that has just answered its first read: done when the first macro may be sent.</summary>
        Task AfterLaunchAsync(CancellationToken cancellationToken);

        /// <summary>Soft-resets the game after an attempt. Done when the next TakeStarterAsync may start.</summary>
        Task SoftResetAsync(CancellationToken cancellationToken);

        /// <summary>
        /// From the game after the owner played the shiny's battle: saves. Done when the save is flushed to disk.
        /// Throws to refuse the Resume; the shiny stays parked. saveRamFile is the copy's SaveRAM file.
        /// </summary>
        Task SaveAfterShinyAsync(string saveRamFile, CancellationToken cancellationToken);

        /// <summary>The trainer ID in a save file, or null when the file holds no readable save.</summary>
        ushort? ReadTrainerId(string saveRamFile);

        /// <summary>
        /// Null when the save file holds the save the entry asks for; otherwise one sentence saying what differs.
        /// The caller wipes and remakes a save that differs.
        /// </summary>
        string? SaveDifference(string saveRamFile);
    }
}
