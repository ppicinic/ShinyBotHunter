using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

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

        [Fact]
        public void FlavorNamedFilesLiveInTheirFlavorFolder()
        {
            // Gen3 code is RS code, so a Gen3 file belongs in Games/Rs/.
            var flavorName = new Regex(@"^(Hgss|Rs|Dppt|Gen3)[A-Z]");
            var found = Files("ShinyBotHunter", ".cs")
                .Select(f => (File: f, Match: flavorName.Match(Path.GetFileName(f))))
                .Where(x => x.Match.Success)
                .Select(x => (x.File, Flavor: x.Match.Groups[1].Value == "Gen3" ? "Rs" : x.Match.Groups[1].Value))
                .Where(x => !x.File.StartsWith($"ShinyBotHunter/Games/{x.Flavor}/", StringComparison.Ordinal))
                .Where(x => !x.File.StartsWith("ShinyBotHunter/Generators/", StringComparison.Ordinal))
                .Select(x => (x.File, $"Flavor-specific code outside Games/{x.Flavor}/ and Generators/ belongs in Games/{x.Flavor}/ so the next flavor has one place to look."));

            Baseline.Check("R13", found);
        }

        [Fact]
        public void PackagesComeFromTheAllowlist()
        {
            var nuget = new[] { "ShinyBotHunter/ShinyBotHunter.csproj", "ShinyBotHunter.Tests/ShinyBotHunter.Tests.csproj", "ApiHawk/ApiHawk.csproj" }
                .SelectMany(f => XDocument.Parse(Read(f)).Descendants("PackageReference"))
                .Select(r => ("nuget", (string)r.Attribute("Include")!));
            var npm = new[] { "PokemonDashboard/package.json", "ShinyBotHunter.Qa/dashboard/package.json" }
                .Select(f => JsonDocument.Parse(Read(f)).RootElement)
                .SelectMany(root => new[] { "dependencies", "devDependencies" }
                    .Where(section => root.TryGetProperty(section, out _))
                    .SelectMany(section => root.GetProperty(section).EnumerateObject().Select(p => ("npm", p.Name))));

            var found = nuget.Concat(npm)
                .Select(p => ($"{p.Item1} {p.Item2}", $"{p.Item2} is not on the allowlist. Say what the code looks like without it. If it is needed, add it to ShinyBotHunter.Tests/Baselines/R7.txt and to docs/decisions/global.md."));

            Baseline.Check("R7", found);
        }

        private static readonly string[] Programs = ["dotnet", "npm", "npx", "git", "gh", "powershell", "pwsh", "cd"];

        [Fact]
        public void CommandsInInstructionFilesExist()
        {
            var script = new Regex(@"Scripts[/\\][\w.-]+\.ps1");
            var span = new Regex(@"`([^`\n]+)`");
            var firstWord = new Regex(@"^[a-z][a-z0-9-]*$");
            var files = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, ".claude", "agents"), "*.md")
                .Select(p => ".claude/agents/" + Path.GetFileName(p))
                .Concat(Files("", ".md").Where(f => Path.GetFileName(f) == "AGENTS.md"));

            var problems = new List<string>();
            foreach (var file in files)
            {
                var text = Read(file);
                var commands = new List<string>();
                var inFence = false;
                foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')))
                {
                    if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
                    {
                        inFence = !inFence;
                    }
                    else if (inFence)
                    {
                        var words = Words(line);
                        if (words.Length > 0 && Programs.Contains(words[0]))
                        {
                            commands.Add(line.Trim());
                        }
                    }
                    else
                    {
                        commands.AddRange(span.Matches(line).Select(m => m.Groups[1].Value)
                            .Where(c => Words(c).Length >= 2 && firstWord.IsMatch(Words(c)[0])));
                    }
                }

                var missing = script.Matches(text).Select(m => m.Value)
                    .Where(s => !File.Exists(Path.Combine(RepoPaths.Root, s.Replace('\\', '/'))))
                    .Concat(commands.Where(c => !Exists(c)));
                problems.AddRange(missing.Distinct()
                    .Select(c => $"{file} tells agents to run '{c}', which does not exist. Fix the instruction or add the command."));
            }

            Assert.True(problems.Count == 0, string.Join("\n", problems));
        }

        private static string[] Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // A command exists when each '&&' part starts with a known program, its path arguments exist
        // relative to the last 'cd', and an 'npm run' names a script in that folder's package.json.
        private static bool Exists(string command)
        {
            string? dir = null;
            foreach (var words in command.Split("&&").Select(Words))
            {
                if (!Programs.Contains(words[0]))
                {
                    return false;
                }
                if (words[0] == "cd")
                {
                    dir = words[1];
                    if (!Directory.Exists(Path.Combine(RepoPaths.Root, dir)))
                    {
                        return false;
                    }
                    continue;
                }

                var paths = words.Skip(1).Where(w => (w.Contains('/') || w.Contains('\\')) && !w.Contains('<') && !w.Contains('*') && !w.StartsWith('-'));
                if (paths.Any(p => !Path.Exists(Path.Combine(RepoPaths.Root, dir ?? "", p))))
                {
                    return false;
                }

                if (words is ["npm", "run", var name, ..])
                {
                    var manifests = (dir is null ? new[] { "PokemonDashboard", "ShinyBotHunter.Qa/dashboard" } : new[] { dir })
                        .Select(d => Path.Combine(d, "package.json"))
                        .Where(m => File.Exists(Path.Combine(RepoPaths.Root, m)));
                    if (!manifests.Any(m => JsonDocument.Parse(Read(m)).RootElement.GetProperty("scripts").TryGetProperty(name, out _)))
                    {
                        return false;
                    }
                }
            }
            return true;
        }
    }
}
