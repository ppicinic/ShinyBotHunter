namespace ShinyBotHunter.GameIdentity
{
    public enum RevisionSupport
    {
        Tested,
        SupportedUntested
    }

    public enum RomVersion
    {
        HeartGold,
        SoulSilver,
        Ruby,
        Sapphire,
        Diamond,
        Pearl,
        Platinum
    }

    // Handle means only which file on disk: the bot copies a ROM per emulator so each gets its own save, so the handle
    // names the copy, never the game.
    public record RomInfo(
        string Handle,
        string FilePath,
        string Extension,
        ConsoleType Console,
        GameFlavor? Flavor,
        string GameName,
        string GameCode,
        string Title,
        string Language,
        int Revision,
        RevisionSupport RevisionSupport)
    {
        // Null for a game the bot recognises but has no flavor for.
        public RomVersion? Version { get; init; }

        public bool IsKnownGame => Flavor is not null;

        public string DisplayName => $"{GameName} ({Language}, rev{Revision})";
    }

    public class GameFilter
    {
        public GameFlavor Flavor { get; set; }
        public bool TestedOnly { get; set; }

        public bool Matches(RomInfo rom)
            => rom.Flavor == Flavor && (!TestedOnly || rom.RevisionSupport == RevisionSupport.Tested);
    }
}
