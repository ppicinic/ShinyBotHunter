using Microsoft.Extensions.Options;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;

namespace ShinyBotHunter.BotControl
{
    public record MacroRecordResult(string Yaml, int FrameCount, int StepCount);

    public record MacroRecordStatus(bool Recording, int RunCount, int FrameCount);

    public class MacroRecordingService
    {
        private readonly BotService botService;
        private readonly ApplicationSettings settings;

        public MacroRecordingService(BotService botService, IOptions<ApplicationSettings> appSettings)
        {
            this.botService = botService;
            this.settings = appSettings.Value;
        }

        public bool Enabled => settings.EnableMacroRecording;

        public async Task StartAsync(int pos, CancellationToken ct = default)
        {
            IBot bot = ResolveBot(pos);

            // A running event would fight over the joypad, and the recording would capture its input, not the human's.
            if (botService.HasRunningEvent(pos))
                throw new InvalidOperationException($"Emulator {pos} is running an event. Cancel it before recording.");

            await bot.StartRecordingAsync(ct);
        }

        public async Task<MacroRecordResult> StopAsync(int pos, string macroName, CancellationToken ct = default)
        {
            IBot bot = ResolveBot(pos);

            string raw = await bot.StopRecordingAsync(ct);
            List<RecordedInputRun> runs = RecordedMacroEncoder.ParseRuns(raw);

            RecordedMacroEncoder encoder = new(settings.MacroRecordTapMaxFrames, settings.MacroRecordTouchSnapRadius);
            string yaml = encoder.Encode(runs, macroName, bot.GameFlavor);

            int frameCount = runs.Sum(r => r.Frames);
            int stepCount = yaml.Split('\n').Count(l => l.StartsWith("  - "));
            return new MacroRecordResult(yaml, frameCount, stepCount);
        }

        public async Task<MacroRecordStatus> GetStatusAsync(int pos, CancellationToken ct = default)
        {
            IBot bot = ResolveBot(pos);

            // Wire format: "recording|<runs>|<frames>"
            string raw = (await bot.GetRecordingStatusAsync(ct)).Trim();
            string[] parts = raw.Split('|');
            if (parts.Length < 3) return new MacroRecordStatus(false, 0, 0);

            int.TryParse(parts[1], out int runs);
            int.TryParse(parts[2], out int frames);
            return new MacroRecordStatus(parts[0] == "recording", runs, frames);
        }

        private IBot ResolveBot(int pos)
        {
            return botService.GetBotAt(pos)
                ?? throw new InvalidOperationException($"No emulator running at position {pos}.");
        }
    }
}
