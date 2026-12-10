namespace ShinyBotHunter.Tests
{
    // A baseline is ShinyBotHunter.Tests/Baselines/{name}.txt in the source tree, one known violation per
    // line. UPDATE_BASELINES=1 rewrites it from what was found; otherwise new and stale lines both fail.
    public static class Baseline
    {
        public static void Check(string name, IEnumerable<(string Line, string Message)> found)
        {
            var path = Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Baselines", name + ".txt");
            var messages = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (line, message) in found)
            {
                messages.TryAdd(line, message);
            }

            if (Environment.GetEnvironmentVariable("UPDATE_BASELINES") == "1")
            {
                var sorted = messages.Keys.Order(StringComparer.Ordinal);
                File.WriteAllText(path, string.Concat(sorted.Select(l => l + "\n")));
                return;
            }

            var known = File.Exists(path)
                ? File.ReadAllText(path).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);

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
