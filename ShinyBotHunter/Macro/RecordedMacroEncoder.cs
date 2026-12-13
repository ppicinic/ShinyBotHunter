using System.Text;

namespace ShinyBotHunter.Macro
{
    public sealed record RecordedInputRun(int Frames, IReadOnlyList<string> Buttons, bool Touch, int X, int Y)
    {
        public bool IsIdle => Buttons.Count == 0 && !Touch;
    }

    public class RecordedMacroEncoder
    {
        // ApiHawk's stack stepper decrements the top entry before applying the joypad, so a macro's first entry
        // runs one frame short; one more makes a recording replay at its captured length.
        private const int FirstStepFrameCompensation = 1;

        private readonly int tapMaxFrames;
        private readonly int touchSnapRadius;

        public RecordedMacroEncoder(int tapMaxFrames = 5, int touchSnapRadius = 6)
        {
            this.tapMaxFrames = tapMaxFrames;
            this.touchSnapRadius = touchSnapRadius;
        }

        // One run per line, frames|btn1,btn2|x|y, x and y empty when not a touch; malformed lines are skipped.
        public static List<RecordedInputRun> ParseRuns(string text)
        {
            List<RecordedInputRun> runs = new();
            if (string.IsNullOrWhiteSpace(text)) return runs;

            foreach (string rawLine in text.Split('\n'))
            {
                string line = rawLine.Trim('\r', ' ');
                if (line.Length == 0) continue;

                string[] parts = line.Split('|');
                if (parts.Length < 4) continue;
                if (!int.TryParse(parts[0], out int frames) || frames <= 0) continue;

                List<string> buttons = parts[1]
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(b => b.Trim())
                    .Where(b => b.Length > 0)
                    .ToList();

                bool touch = int.TryParse(parts[2], out int x) & int.TryParse(parts[3], out int y);
                runs.Add(new RecordedInputRun(frames, buttons, touch, touch ? x : 0, touch ? y : 0));
            }

            return runs;
        }

        // Leading and trailing idle runs are encoded too: a trailing wait is often why the macro was recorded.
        public string Encode(IReadOnlyList<RecordedInputRun> runs, string macroName, GameFlavor flavor)
        {
            int capturedFrames = runs.Sum(r => r.Frames);

            StringBuilder sb = new();
            sb.Append("# Recorded macro — ").Append(capturedFrames).Append(" frames captured, ")
              .Append(runs.Count).Append(" input runs.").Append('\n');
            sb.Append("# Timings are a literal frame trace. Consider replacing fixed waits with W.R[min,max]\n");
            sb.Append("# where the game's timing actually varies.\n");
            sb.Append("name: ").Append(SanitizeName(macroName)).Append('\n');
            sb.Append("flavor: ").Append(flavor).Append('\n');

            if (runs.Count == 0)
            {
                sb.Append("# Nothing was captured.\n");
                sb.Append("steps: []\n");
                return sb.ToString();
            }

            sb.Append("steps:\n");
            for (int i = 0; i < runs.Count; i++)
            {
                int frames = runs[i].Frames + (i == 0 ? FirstStepFrameCompensation : 0);
                (List<string> actions, string comment) = EncodeRun(runs[i], frames);

                string body = actions.Count == 1
                    ? actions[0]
                    : "[" + string.Join(", ", actions.Select(a => "\"" + a + "\"")) + "]";

                sb.Append("  - ").Append(body);
                if (comment.Length > 0) sb.Append("  # ").Append(comment);
                sb.Append('\n');
            }

            return sb.ToString();
        }

        private (List<string> Actions, string Comment) EncodeRun(RecordedInputRun run, int frames)
        {
            if (run.IsIdle) return (new List<string> { $"W.{frames}" }, "");

            List<string> actions = new();
            string comment = "";

            if (run.Touch)
            {
                if (CommandPreprocessor.TryFindShorthand(run.X, run.Y, touchSnapRadius, out string name, out string[] alternates))
                {
                    // The bare form takes CommandPreprocessor's default tap length.
                    actions.Add(frames <= tapMaxFrames ? $"S.{name}" : $"S.{name}.{frames}");

                    // The raw pixel makes a wrong snap visible on review.
                    comment = $"recorded ({run.X},{run.Y})";
                    if (alternates.Length > 0)
                        comment += $"; same coords as {string.Join(", ", alternates)}";
                }
                else
                {
                    actions.Add($"S.{run.X}.{run.Y}.{frames}");
                }
            }

            foreach (string button in run.Buttons)
                actions.Add(frames <= tapMaxFrames ? $"T.{button}" : $"H.{button}.{frames}");

            return (actions, comment);
        }

        // Macro names are dictionary keys referenced from C# by literal, so they stay plain identifiers.
        private static string SanitizeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "RecordedMacro";

            StringBuilder sb = new();
            foreach (char c in name.Trim())
            {
                if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
            }

            if (sb.Length == 0) return "RecordedMacro";
            if (char.IsDigit(sb[0])) sb.Insert(0, '_');
            return sb.ToString();
        }
    }
}
