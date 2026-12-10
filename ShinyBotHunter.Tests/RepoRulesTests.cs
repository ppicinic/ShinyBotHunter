using System.Text.RegularExpressions;

namespace ShinyBotHunter.Tests
{
    // The repo-rules of docs/plans/2026-12-agent-readiness.md that read files in the checkout.
    public class RepoRulesTests
    {
        private static readonly string[] SkippedFolders = ["bin", "obj", "node_modules", "out", "release", "qa-runs", ".claude"];

        // Repo-relative paths with '/' separators.
        private static IEnumerable<string> Files(string dir, params string[] extensions) =>
            Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, dir), "*", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(RepoPaths.Root, p).Replace('\\', '/'))
                .Where(p => !p.Split('/').Any(SkippedFolders.Contains))
                .Where(p => extensions.Contains(Path.GetExtension(p)));

        private static string Read(string path) => File.ReadAllText(Path.Combine(RepoPaths.Root, path));

        [Fact]
        public void NoDeployableProjectReferencesQaCode()
        {
            var qa = new Regex(@"ShinyBotHunter\.Qa|\.cht\b|cheat", RegexOptions.IgnoreCase);
            var files = Files("ShinyBotHunter", ".cs", ".csproj")
                .Concat(Files("ApiHawk", ".cs", ".csproj"))
                .Concat(Files("PokemonDashboard/src", ".ts", ".tsx"));

            var problems = files
                .SelectMany(f => qa.Matches(Read(f)).Select(m => m.Value).Distinct()
                    .Select(m => $"{f} references {m}. QA forces a shiny inside the emulator so production code sees a real one; no QA switch lives in shipped code."))
                .ToList();

            Assert.True(problems.Count == 0, string.Join("\n", problems));
        }
    }
}
