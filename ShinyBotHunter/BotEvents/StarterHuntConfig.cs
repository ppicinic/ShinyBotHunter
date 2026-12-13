using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;

namespace ShinyBotHunter.BotEvents
{
    // Validated when the event is built, so a bad value is a refused start, not presses at the wrong screen an hour in.
    public class StarterHuntConfig
    {
        public const string DefaultPath = "./Configs/Events/RsStarterHunt.json";

        public static string PathFor(GameFlavor flavor) => flavor switch
        {
            GameFlavor.RS => DefaultPath,
            GameFlavor.DP => "./Configs/Events/DpStarterHunt.json",
            GameFlavor.Pt => "./Configs/Events/PtStarterHunt.json",
            _ => throw new ArgumentOutOfRangeException(nameof(flavor), flavor, "No soft-reset starter hunt settings for this flavor."),
        };

        public string ContinueMacro { get; set; } = "ContinueGameWithRandom";
        public string CreateSaveMacro { get; set; } = "CreateNewSave";
        public string SoftResetMacro { get; set; } = "SoftReset";
        public string BattleAdvanceMacro { get; set; } = "MashB";

        // Confirms the save, starting with the cursor already on SAVE.
        public string SaveConfirmMacro { get; set; } = "SaveGame";

        public Dictionary<string, string> StarterMacros { get; set; } = new();

        public int PartyRetryFrames { get; set; } = 120;
        public int BattleWaitTimeoutMs { get; set; } = 30000;
        public int BattlePollIntervalMs { get; set; } = 250;
        // A budget, not an expected wait: several emulators starting together take longer than one.
        public int LaunchReadyTimeoutMs { get; set; } = 240000;

        // Booting is the expensive part (a window, a surface, a ROM and a tool each): a wave booted together lagged the
        // machine and left emulators that never finished appearing.
        public int ConcurrentLaunches { get; set; } = 1;

        // For order, not pacing (ConcurrentLaunches paces): runs started at once reach the launch gate, and the screen,
        // in any order. It only has to outlast a database round trip.
        public int LaunchOrderDelayMs { get; set; } = 2000;

        // Times a new save is remade when its trainer ID already belongs to another save.
        public int SaveTrainerIdRetries { get; set; } = 10;

        // A budget for the game to settle, not an expected wait: the battle flag turns on before the starter is out.
        public int StarterReadTimeoutMs { get; set; } = 20000;

        public int StarterReadPollIntervalMs { get; set; } = 500;

        public int SaveMenuActionId { get; set; } = 5;

        public bool LogLegalityForEveryEncounter { get; set; } = true;

        // Logs the candidate action-menu variables during the battle, to identify one.
        public bool LogBattleStateProbe { get; set; }


        public static StarterHuntConfig Load(string path = DefaultPath)
        {
            StarterHuntConfig config = EventConfigFile.Read<StarterHuntConfig>(path, $"Starter hunt config not found at {path}.");
            config.Validate(path);
            return config;
        }

        public void Validate(string path = DefaultPath)
        {
            void Require(string value, string name)
            {
                if (string.IsNullOrWhiteSpace(value))
                    throw new InvalidOperationException($"{path}: {name} must name a macro.");
            }

            Require(ContinueMacro, nameof(ContinueMacro));
            Require(CreateSaveMacro, nameof(CreateSaveMacro));
            Require(SoftResetMacro, nameof(SoftResetMacro));
            Require(BattleAdvanceMacro, nameof(BattleAdvanceMacro));
            Require(SaveConfirmMacro, nameof(SaveConfirmMacro));

            if (StarterMacros.Count == 0)
            {
                throw new InvalidOperationException($"{path}: StarterMacros is empty, so no starter can be chosen.");
            }
            foreach (var (starter, macro) in StarterMacros)
            {
                if (string.IsNullOrWhiteSpace(macro))
                    throw new InvalidOperationException($"{path}: StarterMacros['{starter}'] must name a macro.");
            }

            void Positive(int value, string name)
            {
                if (value <= 0)
                    throw new InvalidOperationException($"{path}: {name} must be greater than zero (was {value}).");
            }

            Positive(PartyRetryFrames, nameof(PartyRetryFrames));
            Positive(BattleWaitTimeoutMs, nameof(BattleWaitTimeoutMs));
            Positive(BattlePollIntervalMs, nameof(BattlePollIntervalMs));
            Positive(LaunchReadyTimeoutMs, nameof(LaunchReadyTimeoutMs));
            Positive(ConcurrentLaunches, nameof(ConcurrentLaunches));
            Positive(LaunchOrderDelayMs, nameof(LaunchOrderDelayMs));
            if (SaveTrainerIdRetries < 0)
            {
                throw new InvalidOperationException($"{path}: SaveTrainerIdRetries cannot be negative.");
            }
            Positive(StarterReadTimeoutMs, nameof(StarterReadTimeoutMs));
            Positive(StarterReadPollIntervalMs, nameof(StarterReadPollIntervalMs));
            if (StarterReadPollIntervalMs > StarterReadTimeoutMs)
            {
                throw new InvalidOperationException(
                    $"{path}: StarterReadPollIntervalMs ({StarterReadPollIntervalMs}) exceeds " +
                    $"StarterReadTimeoutMs ({StarterReadTimeoutMs}), so the starter would be read once at most.");
            }

            if (BattlePollIntervalMs > BattleWaitTimeoutMs)
            {
                throw new InvalidOperationException(
                    $"{path}: BattlePollIntervalMs ({BattlePollIntervalMs}) exceeds BattleWaitTimeoutMs " +
                    $"({BattleWaitTimeoutMs}), so the battle would never be polled for.");
            }

            if (SaveMenuActionId < 0)
            {
                throw new InvalidOperationException($"{path}: SaveMenuActionId cannot be negative.");
            }
        }

        public string MacroForStarter(string starter)
        {
            if (!StarterMacros.TryGetValue(starter, out string? macro))
            {
                throw new InvalidOperationException(
                    $"No macro configured for starter '{starter}'. Configured: {string.Join(", ", StarterMacros.Keys)}.");
            }
            return macro;
        }
    }
}
