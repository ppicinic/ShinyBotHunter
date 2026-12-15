using ShinyBotHunter.Games;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.BotEvents
{
    public class EggHuntConfig
    {
        public const string DefaultPath = "./Configs/Events/TogepiEgg.json";

        // Walks to the NPC, clears the dialogue to holding the egg, and ends standing on the pacing corridor.
        public string ReceiveEggMacro { get; set; } = "ReceiveTogepiEgg";

        public string SaveMacro { get; set; } = "SaveGame";

        // Randomized: a soft reset lands on the title screen at the same frame every time, so fixed waits would advance
        // the RNG the same each attempt; the W.R[min,max] waits start each attempt from a different seed.
        public string ContinueMacro { get; set; } = "ContinueGameWithRandom";

        public string SoftResetMacro { get; set; } = "SoftReset";

        public int EggSpecies { get; set; } = 175;

        public int StartMapId { get; set; } = 157;

        public int StartX { get; set; } = 6;
        public int StartY { get; set; } = 9;

        public string StartFacing { get; set; } = "Up";

        public string HatchAxis { get; set; } = "y";

        // Absolute tiles on HatchAxis: the receive macro puts the bot on the corridor, so they are deterministic.
        public int HatchLow { get; set; }
        public int HatchHigh { get; set; }

        // The walk macro reports done a frame or two before the step animation ends and input is accepted again;
        // starting the receive macro on that frame drops its first press.
        public int StartPositionSettleMs { get; set; } = 1000;

        public int EggWaitTimeoutMs { get; set; } = 60000;

        // Time for the console to come back up after a soft reset, before the continue macro.
        public int SoftResetDelayMs { get; set; } = 15000;

        // Time for the save to finish loading after the continue macro.
        public int PostContinueDelayMs { get; set; } = 4000;

        // Safety margin after a save so the flush lands before anything else happens.
        public int PostSaveDelayMs { get; set; } = 10000;

        public static EggHuntConfig Load(string path)
        {
            var config = EventConfigFile.Read<EggHuntConfig>(path,
                $"Egg hunt config not found at '{path}'. It holds the macro names and the hatching corridor, neither of which has a sensible default.");
            config.Validate(path);
            return config;
        }

        public void Validate(string path)
        {
            if (!Enum.TryParse<Direction>(StartFacing, ignoreCase: true, out var facing) || facing == Direction.None)
            {
                throw new InvalidOperationException($"{path}: startFacing must be Up, Down, Left or Right, got '{StartFacing}'.");
            }
            string axis = HatchAxis?.ToLowerInvariant() ?? "";
            if (axis != "x" && axis != "y")
            {
                throw new InvalidOperationException($"{path}: hatchAxis must be 'x' or 'y', got '{HatchAxis}'.");
            }
            if (HatchLow == HatchHigh)
            {
                throw new InvalidOperationException($"{path}: hatchLow and hatchHigh are both {HatchLow}, so the bot would never take a step.");
            }
            if (HatchLow > HatchHigh)
            {
                throw new InvalidOperationException($"{path}: hatchLow ({HatchLow}) must be less than hatchHigh ({HatchHigh}).");
            }
        }

        // Validated at load.
        public Direction StartFacingDirection =>
            Enum.TryParse<Direction>(StartFacing, ignoreCase: true, out var d) ? d : Direction.Up;

        public bool IsVerticalCorridor => (HatchAxis?.ToLowerInvariant() ?? "y") == "y";
    }
}
