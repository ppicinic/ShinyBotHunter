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

        [Fact]
        public void NoWarningOrLintSuppressions()
        {
            var pragma = new Regex(@"#pragma\s+warning\s+disable");
            var csharp = Files("ShinyBotHunter", ".cs")
                .Concat(Files("ShinyBotHunter.Tests", ".cs"))
                .Concat(Files("ApiHawk", ".cs"))
                .Where(f => !f.Split('/').Contains("Migrations"))
                .Where(f => pragma.IsMatch(Read(f)));
            // Each lint script's scope: the dashboard's src, and the QA specs' top folder.
            var typescript = Files("PokemonDashboard/src", ".ts", ".tsx")
                .Concat(Files("ShinyBotHunter.Qa/dashboard", ".ts").Where(f => f.Count(c => c == '/') == 2))
                .Where(f => Read(f).Contains("eslint-disable"));

            var problems = csharp.Concat(typescript)
                .Select(f => $"{f}: Suppressing a rule hides the problem it found. Fix the code, or if the rule is wrong here, change the rule's exemption list in a PR that says why.")
                .ToList();

            Assert.True(problems.Count == 0, string.Join("\n", problems));
        }
    }
}
