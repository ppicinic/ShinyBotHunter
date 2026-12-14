using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ShinyBotHunter.Tests
{
    // R17 and R18 of docs/plans/2026-12-agent-readiness.md over backend and test C# (not ApiHawk), and R17 over the
    // dashboard and QA TypeScript. A baseline line is "{file name} {count}", keyed by name: a move does not rewrite it.
    public class CommentRulesTests
    {
        private static readonly SyntaxKind[] CommentKinds =
        [
            SyntaxKind.SingleLineCommentTrivia,
            SyntaxKind.MultiLineCommentTrivia,
            SyntaxKind.SingleLineDocumentationCommentTrivia,
            SyntaxKind.MultiLineDocumentationCommentTrivia,
        ];

        private static readonly Regex[] BannedPatterns =
        [
            new(@"\b[A-Z]{1,3}-\d+[a-z]?\b|\b(?i:FR|NFR|RW|MC|HS|PC|SP|NF)-?\d{1,3}[a-z]?\b"),
            new(@"(?<![\w&])#\d+\b"),
            new(@"[-=*#~_─━═]{3,}"),
            new(@"\b(previously|originally|formerly|used to|was changed|now uses|instead of the old)\b", RegexOptions.IgnoreCase),
            new(@"/(?:issues|pull)/\d+"),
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
            Ratchet("R17", "comment lines", 2, Trees.Value.Select(t => (t.Path, CommentLines(t.Tree))), CommentLinesRising);
        }

        [Fact]
        public void TypeScriptCommentLinesPerFileMayNotRise()
        {
            var files = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Qa", "dashboard"), "*.ts")
                .Concat(Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "PokemonDashboard", "src"), "*", SearchOption.AllDirectories)
                    .Where(p => p.EndsWith(".ts") || p.EndsWith(".tsx")));
            Ratchet("R17-ts", "comment lines", 2, files.Select(p => (Path.GetRelativePath(RepoPaths.Root, p).Replace('\\', '/'), TypeScriptCommentLines(File.ReadAllText(p)))), CommentLinesRising);
        }

        private static string CommentLinesRising(string file, int n, int m) =>
            $"{file} has {n} comment lines; the limit is {m}. Say it in the code (a name, a type, a test) instead, or cut another comment in this file. " +
            "Baselines only shrink: if a memory fact, a measured value or how a field is protected needs the line, report it to the owner; do not raise the baseline.";

        private static int TypeScriptCommentLines(string text)
        {
            var lines = new HashSet<int>();
            var substitutions = new Stack<int>();
            var (line, depth, last) = (0, 0, ';');
            char At(int k) => k < text.Length ? text[k] : '\0';
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '\n')
                {
                    line++;
                }
                else if (c == '/' && At(i + 1) == '/')
                {
                    lines.Add(line);
                    while (At(i + 1) is not ('\n' or '\0'))
                    {
                        i++;
                    }
                }
                else if (c == '/' && At(i + 1) == '*')
                {
                    lines.Add(line);
                    for (i += 2; i < text.Length && !(text[i] == '*' && At(i + 1) == '/'); i++)
                    {
                        if (text[i] == '\n')
                        {
                            lines.Add(++line);
                        }
                    }
                    i++;
                }
                else if (c is '\'' or '"' || (c == '/' && "(,=:[!&|?{};".Contains(last)))
                {
                    var inClass = false;
                    for (i++; i < text.Length && (inClass || text[i] != c) && text[i] != '\n'; i++)
                    {
                        if (text[i] == '\\')
                        {
                            line += At(++i) == '\n' ? 1 : 0;
                        }
                        else if (c == '/')
                        {
                            inClass = text[i] == '[' || (inClass && text[i] != ']');
                        }
                    }
                    if (At(i) == '\n')
                    {
                        i--;
                    }
                    last = c;
                }
                else if (c == '`' || (c == '}' && substitutions.TryPeek(out var open) && open == depth))
                {
                    if (c == '}')
                    {
                        substitutions.Pop();
                    }
                    for (i++; i < text.Length && text[i] != '`' && !(text[i] == '$' && At(i + 1) == '{'); i++)
                    {
                        if ((text[i] == '\\' ? At(++i) : text[i]) == '\n')
                        {
                            line++;
                        }
                    }
                    if (At(i) == '$')
                    {
                        substitutions.Push(depth);
                        i++;
                    }
                    last = At(i) == '{' ? '{' : '`';
                }
                else if (!char.IsWhiteSpace(c))
                {
                    depth += c == '{' ? 1 : c == '}' ? -1 : 0;
                    last = c;
                }
            }
            return lines.Count;
        }

        [Fact]
        public void BannedCommentPatternsMayNotRise()
        {
            var matches = Trees.Value.ToDictionary(t => t.Path, t => BannedMatches(t.Tree));
            Ratchet("R18", "banned comment patterns", 0, matches.Select(m => (m.Key, m.Value.Count)), (file, n, m) =>
                $"{file} has {n} banned comment patterns; the limit is {m}. Comments describe what is true now. " +
                "History and requirement links belong in the PR and the spec; git blame finds them. " +
                $"Remove '{string.Join("', '", matches[file].Distinct())}'.");
        }

        [Theory]
        [InlineData("// FR12")]
        [InlineData("// fr-12")]
        [InlineData("// Fr12b")]
        [InlineData("// NFR3")]
        [InlineData("// FR-12")]
        [InlineData("// https://github.com/o/r/issues/123")]
        [InlineData("// see /pull/45")]
        public void BannedPatternsMatchRequirementIdsAndIssueUrls(string comment)
        {
            Assert.Single(BannedPatterns.SelectMany(p => p.Matches(comment)));
        }

        [Theory]
        [InlineData("D4")]
        [InlineData("X2")]
        [InlineData("ARM9")]
        [InlineData("UTF8")]
        [InlineData("0xFF12")]
        [InlineData("Gen3")]
        [InlineData("R1")]
        [InlineData("R19")]
        [InlineData("Route33")]
        [InlineData("PC0101")]
        [InlineData("CA1031")]
        [InlineData("MEM1")]
        [InlineData("u8")]
        [InlineData("of-14")]
        public void BannedPatternsSkipFormatSpecifiersAndHex(string word)
        {
            Assert.Empty(BannedPatterns.SelectMany(p => p.Matches($"// {word}")));
        }

        [Fact]
        public void CommentsOnDirectiveLinesAreCounted()
        {
            var tree = CSharpSyntaxTree.ParseText("#if DEBUG\nclass A { }\n#endif // fr-3\n");
            Assert.Equal(1, CommentLines(tree));
            Assert.Contains("fr-3", BannedMatches(tree));
        }

        [Fact]
        public void TypeScriptScannerSkipsStringsTemplatesAndRegex()
        {
            var text = """
                const a = 'x // y';
                const b = `a ${ `${c}` } // z`; // real
                const r = /\/\//; x = a / b; // two
                /* a
                 b */
                return <div>{/* jsx */}</div>;
                """;
            Assert.Equal(5, TypeScriptCommentLines(text));
        }

        private static void Ratchet(string name, string counted, int allowance, IEnumerable<(string Path, int Count)> counts, Func<string, int, int, string> rising)
        {
            var limits = Limits(name);
            var found = new List<(string Line, string Message)>();
            var lowered = new HashSet<string>(StringComparer.Ordinal);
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
                if (n < m)
                {
                    lowered.Add($"{file.Key} {n}");
                }
            }
            Baseline.Check(name, found, lowered);
        }

        private static Dictionary<string, int> Limits(string name)
        {
            var path = Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Baselines", name + ".txt");
            return File.ReadAllText(path).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0)
                .ToDictionary(l => l[..l.LastIndexOf(' ')], l => int.Parse(l[(l.LastIndexOf(' ') + 1)..]));
        }

        private static IEnumerable<SyntaxTrivia> Comments(SyntaxTree tree) =>
            tree.GetRoot().DescendantTrivia(descendIntoTrivia: true).Where(t => CommentKinds.Contains(t.Kind()));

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

        private static List<string> BannedMatches(SyntaxTree tree)
        {
            var root = tree.GetRoot();
            var matches = Comments(tree)
                .SelectMany(c => BannedPatterns.SelectMany(p => p.Matches(c.ToFullString()).Select(m => m.Value)))
                .ToList();
            matches.AddRange(root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.RegionDirectiveTrivia)).Select(_ => "#region"));
            foreach (var member in root.DescendantNodes().OfType<MemberDeclarationSyntax>())
            {
                if (member is BaseNamespaceDeclarationSyntax or EnumMemberDeclarationSyntax
                    || member.Parent is InterfaceDeclarationSyntax
                    || member.Modifiers.Any(SyntaxKind.PublicKeyword)
                    || !member.GetLeadingTrivia().Any(t => t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) || t.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia)))
                {
                    continue;
                }
                matches.Add($"/// on {NameOf(member)}");
            }
            return matches;
        }

        private static string NameOf(MemberDeclarationSyntax member) => member is BaseFieldDeclarationSyntax field
            ? field.Declaration.Variables[0].Identifier.Text
            : member.ChildTokens().FirstOrDefault(t => t.IsKind(SyntaxKind.IdentifierToken)).Text is { Length: > 0 } name ? name : member.Kind().ToString();
    }
}
