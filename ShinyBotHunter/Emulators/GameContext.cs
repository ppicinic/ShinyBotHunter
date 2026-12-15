using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Emulators
{
    public class GameContext
    {
        // The ROM copy this emulator opened: a handle, not an identity. The game comes from Rom, read from the header.
        public required string SourceGameName { get; set; }
        public int GameId { get; set; } = -1;
        public string GameName { get { 
            if(GameId == -1)
                {
                    return SourceGameName;
                }
                else
                {
                    return $"{SourceGameName}{GameId}";
                }
            } 
        }
        public int CommandPort { get; set; }
        public int MemoryPort { get; set; }
        public int DisplayPosition { get; set; }
        public int Width { get; set; } = 205;
        public int Height { get; set; } = 399;
        public int WidthOffset { get; set; } = 0;

        public int Rows { get; set; } = 2;
        public ConsoleType ConsoleType { get; set; } = ConsoleType.DS;
        public GameFlavor GameFlavor { get; set; } = GameFlavor.HGSS;
        public bool SoundOn { get; set; }

        // Null when the ROM could not be identified: it still launches, but flavor-dependent code must refuse it.
        public RomInfo? Rom { get; set; }

        public int Revision => Rom?.Revision ?? 0;

        // Named by ROM copy, not slot, so a save says which copy produced it.
        public string SaveSlotName
        {
            get
            {
                string name = GameName;
                foreach (char invalid in Path.GetInvalidFileNameChars())
                {
                    name = name.Replace(invalid, '_');
                }
                return name;
            }
        }

        // BizHawk picks its core from the extension, so this also selects melonDS or mGBA.
        public string RomExtension => ConsoleType switch
        {
            ConsoleType.GBA => ".gba",
            ConsoleType.DS => ".nds",
            _ => throw new InvalidOperationException($"No ROM extension known for console {ConsoleType}.")
        };

        public static string SaveRamDirectory(string bizHawkDirectory, ConsoleType console) => Path.Combine(bizHawkDirectory, console switch
        {
            ConsoleType.GBA => "GBA",
            ConsoleType.DS => "NDS",
            _ => throw new InvalidOperationException($"No BizHawk folder known for console {console}.")
        }, "SaveRAM");

        public static string SaveRamFile(string bizHawkDirectory, ConsoleType console, string romName)
            => Path.Combine(SaveRamDirectory(bizHawkDirectory, console), $"{romName}.SaveRAM");


    }
}
