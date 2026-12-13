using ShinyBotHunter.Context;

namespace ShinyBotHunter
{
    public class ApplicationSettings
    {
        public Dictionary<string, int> MaxEmulators { get; set; } = null!;


        public int MaxEmulatorsFor(ConsoleType console)
        {
            if (!MaxEmulators.TryGetValue(console.ToString(), out int value))
                throw new InvalidOperationException(
                    $"appsettings has no MaxEmulators entry for console '{console}'.");
            return value;
        }

        // Display slots and ports are one pool shared by all consoles, so the global limits are sized against the sum.
        public int TotalMaxEmulators => MaxEmulators.Values.Sum();
        public string ROMBaseDirectory { get; set; } = null!;
        public string BizHawkBaseDirectory { get; set; } = null!;
        public string DolphinBaseDirectory { get; set; } = null!;
        public string GbaBiosPath { get; set; } = null!;
        public string ColosseumBonusDiscPath { get; set; } = null!;
        public Dictionary<string, int> DisplayWidth { get; set; } = null!;
        public Dictionary<string, int> DisplayHeight { get; set; } = null!;
        public Dictionary<string, int> WidthOffset { get; set; } = null!;

        // How many rows deep the emulator windows tile, per console: a GBA window is roughly half a DS one's height.
        public Dictionary<string, int> DisplayRows { get; set; } = null!;
        public string SpriteBaseDirectory { get; set; } = null!;
        public string MongoDbUrl { get; set; } = null!;
        public string MongoDbDatabase { get; set; } = null!;
        public string DiscordToken { get; set; } = null!;
        public ulong? DiscordGuildId { get; set; } = null!;
        public ulong? ShinyLogChannel { get; set; } = null!;
        public ulong? ShinyLogMention { get; set; } = null!;

        // When false the /api/dev/* routes 404 and the dashboard hides the macro recorder tab.
        public bool EnableMacroRecording { get; set; } = false;
        // At most this many frames records as T.<Btn> (3 frames on replay); longer keeps its count as H.<Btn>.<n>.
        public int MacroRecordTapMaxFrames { get; set; } = 5;
        // Pixel radius within which a recorded touch snaps to a CommandPreprocessor shorthand.
        public int MacroRecordTouchSnapRadius { get; set; } = 6;
        public ulong? DiscordNewMoveChannelId { get; set; }
    }
}
