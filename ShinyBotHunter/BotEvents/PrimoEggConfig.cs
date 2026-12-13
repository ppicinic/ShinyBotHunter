using ShinyBotHunter.Games;

namespace ShinyBotHunter.BotEvents
{
    public class PrimoEggConfig
    {
        public const string DefaultPath = "./Configs/Events/PrimoEgg.json";

        public int EggSpecies { get; set; } = 218;

        // The egg the password asks for: 8 Mareep, 9 Wooper, 10 Slugma.
        public int Egg { get; set; } = 10;

        // The tile the navigator's walk from the start tile ends on, where pacing starts.
        public int LineMapId { get; set; } = 73;
        public int LineX { get; set; } = 469;
        public int LineY { get; set; } = 258;

        public string HatchAxis { get; set; } = "x";

        public int HatchLow { get; set; }
        public int HatchHigh { get; set; }

        public string SoftResetMacro { get; set; } = "SoftReset";

        // Randomized rather than plain ContinueGame, so each attempt starts from a different seed.
        public string ContinueMacro { get; set; } = "ContinueGameWithRandom";

        // How long the pacing counter or a hatch wait may see nothing change before it gives up.
        public int HatchStaleMs { get; set; } = 30000;

        public static PrimoEggConfig Load(string path)
        {
            var config = EventConfigFile.Read<PrimoEggConfig>(path,
                $"Primo egg config not found at '{path}'. It holds the line's start tile and the line, none of which has a sensible default.");
            config.Validate(path);
            return config;
        }

        public void Validate(string path)
        {
            string axis = HatchAxis?.ToLowerInvariant() ?? "";
            if (axis != "x" && axis != "y")
            {
                throw new InvalidOperationException($"{path}: hatchAxis must be 'x' or 'y', got '{HatchAxis}'.");
            }
            if (HatchLow >= HatchHigh)
            {
                throw new InvalidOperationException($"{path}: hatchLow ({HatchLow}) must be less than hatchHigh ({HatchHigh}).");
            }
            if (Egg is < 8 or > 10)
            {
                throw new InvalidOperationException($"{path}: egg must be 8 (Mareep), 9 (Wooper) or 10 (Slugma), got {Egg}.");
            }
            if (HatchStaleMs <= 0)
            {
                throw new InvalidOperationException($"{path}: hatchStaleMs must be above 0, got {HatchStaleMs}.");
            }
        }

        public bool IsVerticalCorridor => HatchAxis.ToLowerInvariant() == "y";
    }
}
