using ShinyBotHunter.Context;
using ShinyBotHunter.Macro;

namespace ShinyBotHunter.Service
{
    public enum RevisionSupport
    {
        // The revision macros are recorded against and addresses are live-verified on.
        Tested,
        // Runnable but unproven: logged as a warning, never refused.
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
}
