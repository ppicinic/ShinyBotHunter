namespace ShinyBotHunter.Tests
{
    // A baseline is ShinyBotHunter.Tests/Baselines/{name}.txt in the source tree, one known violation per line. New and stale
    // lines both fail; UPDATE_BASELINES=1 removes stale lines and writes lowered counts, and refuses any other new line.
    public static class Baseline
    {
        public static void Check(string name, IEnumerable<(string Line, string Message)> found, IReadOnlySet<string>? lowered = null) =>
            Check(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Baselines"),
                  Environment.GetEnvironmentVariable("UPDATE_BASELINES") == "1", name, found, lowered ?? new HashSet<string>());

        internal static void Check(string directory, bool update, string name, IEnumerable<(string Line, string Message)> found, IReadOnlySet<string> lowered)
        {
            var path = Path.Combine(directory, name + ".txt");
            var messages = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (line, message) in found)
            {
                messages.TryAdd(line, message);
            }

            var known = File.Exists(path)
                ? File.ReadAllText(path).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);

            if (update)
            {
                var refused = messages.Where(m => !known.Contains(m.Key) && !lowered.Contains(m.Key)).OrderBy(m => m.Key, StringComparer.Ordinal)
                    .Select(m => $"`{m.Key}` is not in Baselines/{name}.txt. UPDATE_BASELINES only removes lines and lowers counts; " +
                                 $"if this line is intended, add it to the file by hand. {m.Value}")
                    .ToList();
                if (refused.Count > 0)
                {
                    Assert.Fail(string.Join("\n", refused));
                }
                var sorted = messages.Keys.Order(StringComparer.Ordinal);
                File.WriteAllText(path, string.Concat(sorted.Select(l => l + "\n")));
                return;
            }

            var problems = new List<string>();
            foreach (var (line, message) in messages.OrderBy(m => m.Key, StringComparer.Ordinal))
            {
                if (!known.Contains(line))
                {
                    problems.Add($"{line}: {message}");
                }
            }
            foreach (var line in known.Where(l => !messages.ContainsKey(l)).Order(StringComparer.Ordinal))
            {
                problems.Add($"`{line}` is in Baselines/{name}.txt but is no longer a violation; delete the line in this PR");
            }

            if (problems.Count > 0)
            {
                Assert.Fail(string.Join("\n", problems));
            }
        }
    }
}
