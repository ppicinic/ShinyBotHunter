using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ShinyBotHunter.Tests
{
    // R17 and R18 of docs/plans/2026-12-agent-readiness.md over the backend and test C# (not ApiHawk, not
    // TypeScript). A baseline line is "{file name} {count}", keyed by name so a file move does not rewrite it.
    public class CommentRulesTests
    {
        private static readonly SyntaxKind[] CommentKinds =
        [
            SyntaxKind.SingleLineCommentTrivia,
            SyntaxKind.MultiLineCommentTrivia,
            SyntaxKind.SingleLineDocumentationCommentTrivia,
            SyntaxKind.MultiLineDocumentationCommentTrivia,
        ];

        private static readonly Lazy<List<(string Path, SyntaxTree Tree)>> Trees = new(() =>
        {
            var options = new CSharpParseOptions(LanguageVersion.Latest);
            return Sources("ShinyBotHunter", "obj", "bin", "Migrations")
                .Concat(Sources("ShinyBotHunter.Tests", "obj", "bin"))
                .Select(p => (p, CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(RepoPaths.Root, p)), options, p)))
                .ToList();
        });

        private static IEnumerable<string> Sources(string folder, params string[] skipped) =>
            Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, folder), "*.cs", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(RepoPaths.Root, p).Replace('\\', '/'))
                .Where(p => !p.Split('/').Any(skipped.Contains));

        [Fact]
        public void CommentLinesPerFileMayNotRise()
        {
            Ratchet("R17", "comment lines", 2, Trees.Value.Select(t => (t.Path, CommentLines(t.Tree))), (file, n, m) =>
                $"{file} has {n} comment lines; the limit is {m}. Say it in the code (a name, a type, a test) instead. " +
                "If the comment records a memory fact, a measured value or how a field is protected, keep it to one line and raise the baseline in this PR.");
        }

        private static void Ratchet(string name, string counted, int allowance, IEnumerable<(string Path, int Count)> counts, Func<string, int, int, string> rising)
        {
            var limits = Limits(name);
            var found = new List<(string Line, string Message)>();
            foreach (var file in counts.GroupBy(c => Path.GetFileName(c.Path)).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var n = file.Sum(c => c.Count);
                if (n <= allowance)
                {
                    continue;
                }
                var path = file.First().Path;
                var m = limits.GetValueOrDefault(file.Key, allowance);
                var message = n > m
                    ? rising(path, n, m)
                    : $"{path} has {n} {counted}, below its baseline of {m}; lower the baseline in this PR (UPDATE_BASELINES=1)";
                found.Add(($"{file.Key} {n}", message));
            }
            Baseline.Check(name, found);
        }

        private static Dictionary<string, int> Limits(string name)
        {
            var path = Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Baselines", name + ".txt");
            return File.ReadAllText(path).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0)
                .ToDictionary(l => l[..l.LastIndexOf(' ')], l => int.Parse(l[(l.LastIndexOf(' ') + 1)..]));
        }

        private static IEnumerable<SyntaxTrivia> Comments(SyntaxTree tree) =>
            tree.GetRoot().DescendantTrivia().Where(t => CommentKinds.Contains(t.Kind()));

        private static int CommentLines(SyntaxTree tree)
        {
            var lines = new HashSet<int>();
            foreach (var comment in Comments(tree))
            {
                var span = tree.GetLineSpan(comment.Span);
                var start = span.StartLinePosition.Line;
                var end = span.EndLinePosition.Line;
                // A doc comment's span ends after its last newline.
                if (span.EndLinePosition.Character == 0 && end > start)
                {
                    end--;
                }
                for (var line = start; line <= end; line++)
                {
                    lines.Add(line);
                }
            }
            return lines.Count;
        }
    }
}
