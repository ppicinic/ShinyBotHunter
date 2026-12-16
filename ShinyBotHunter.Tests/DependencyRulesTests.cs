using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using System.Text.RegularExpressions;
using Xunit.Abstractions;

namespace ShinyBotHunter.Tests
{
    // R9 to R12, R19 and R20 of docs/plans/2026-12-agent-readiness.md are errors with no baseline. A finding is "{rule} {source} -> {target}",
    // types without namespace so a move does not rewrite it; a crossing of an unranked folder is "R19 legacy ...".
    public class DependencyRulesTests
    {
        private record Reference(string SourceFile, string SourceType, string TargetType, string? TargetFile, string TargetNamespace);

        // The plan's "The design: one direction" table. A folder missing here is unranked (legacy).
        private static readonly Dictionary<string, int> Ranks = new()
        {
            ["ApplicationSettings.cs"] = 0,
            ["GameIdentity"] = 1,
            ["Pokemon"] = 2,
            ["Macro"] = 3,
            ["Emulators"] = 4,
            ["Persistence"] = 5,
            ["Pokedex"] = 6,
            ["Discord"] = 7,
            ["Pathfinding"] = 8,
            ["Milestones"] = 9,
            ["Games"] = 10,
            ["Dashboard"] = 11,
            ["BotEvents"] = 12,
            ["Games/Hgss"] = 13,
            ["Games/Rs"] = 13,
            ["Games/Dppt"] = 13,
            ["BotControl"] = 14,
            ["Controllers"] = 15,
            ["Generators"] = 16,
            ["Startup.cs"] = 17,
            ["Program.cs"] = 17,
            ["FileLoggerProvider.cs"] = 17,
        };

        // The Web SDK's implicit usings; the backend has no other global usings.
        private const string ImplicitUsings = """
            global using System;
            global using System.Collections.Generic;
            global using System.IO;
            global using System.Linq;
            global using System.Net.Http;
            global using System.Net.Http.Json;
            global using System.Threading;
            global using System.Threading.Tasks;
            global using Microsoft.AspNetCore.Builder;
            global using Microsoft.AspNetCore.Hosting;
            global using Microsoft.AspNetCore.Http;
            global using Microsoft.AspNetCore.Routing;
            global using Microsoft.Extensions.Configuration;
            global using Microsoft.Extensions.DependencyInjection;
            global using Microsoft.Extensions.Hosting;
            global using Microsoft.Extensions.Logging;
            """;

        // Under dotnet test the trusted list holds the framework and every package the backend uses.
        private static readonly Lazy<List<MetadataReference>> MetadataReferences = new(() =>
            ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
                .Split(Path.PathSeparator)
                .Where(p => Path.GetFileName(p) is not ("ShinyBotHunter.dll" or "ShinyBotHunter.Tests.dll"))
                .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
                .ToList());

        private static readonly Lazy<(CSharpCompilation Compilation, List<Reference> References, List<Diagnostic> Errors, List<(string Rule, string Line, string Message)> Findings)> Backend = new(() =>
        {
            var files = Directory.EnumerateFiles(RepoPaths.AppProject, "*.cs", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(RepoPaths.AppProject, p).Replace('\\', '/'))
                .Where(p => !p.Split('/').Any(s => s is "obj" or "bin" or "Migrations"))
                .Select(p => (p, File.ReadAllText(Path.Combine(RepoPaths.AppProject, p))));
            var compilation = Compile(files);
            var (references, errors) = Walk(compilation);
            return (compilation, references, errors, Judge(references).Concat(MemoryReads(compilation)).ToList());
        });

        internal static CSharpCompilation BackendCompilation => Backend.Value.Compilation;

        private readonly ITestOutputHelper output;

        public DependencyRulesTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        private static CSharpCompilation Compile(IEnumerable<(string Path, string Code)> files)
        {
            var options = new CSharpParseOptions(LanguageVersion.Latest);
            var trees = files
                .Select(f => CSharpSyntaxTree.ParseText(f.Code, options, f.Path))
                .Append(CSharpSyntaxTree.ParseText(ImplicitUsings, options, "(implicit usings)"));
            return CSharpCompilation.Create("ShinyBotHunter", trees, MetadataReferences.Value,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        }

        private static (List<Reference> References, List<Diagnostic> Errors) Walk(CSharpCompilation compilation)
        {
            var references = new List<Reference>();
            var errors = new List<Diagnostic>();
            foreach (var tree in compilation.SyntaxTrees)
            {
                var model = compilation.GetSemanticModel(tree);
                errors.AddRange(model.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
                // A target-typed new() names no type, so its constructor is the reference.
                foreach (var name in tree.GetRoot().DescendantNodes().Where(n => n is SimpleNameSyntax or ImplicitObjectCreationExpressionSyntax))
                {
                    var declaration = name.Ancestors().FirstOrDefault(a => a is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax);
                    if (declaration is null)
                    {
                        continue;
                    }
                    var source = (INamedTypeSymbol)model.GetDeclaredSymbol(declaration)!;
                    var info = model.GetSymbolInfo(name);
                    foreach (var target in TypesOf(info.Symbol ?? info.CandidateSymbols.FirstOrDefault()))
                    {
                        if (SymbolEqualityComparer.Default.Equals(target, source))
                        {
                            continue;
                        }
                        references.Add(new Reference(tree.FilePath, NameOf(source), NameOf(target),
                            target.DeclaringSyntaxReferences.FirstOrDefault()?.SyntaxTree.FilePath,
                            target.ContainingNamespace.ToDisplayString()));
                    }
                }
            }
            return (references, errors);
        }

        private static IEnumerable<INamedTypeSymbol> TypesOf(ISymbol? symbol) => symbol switch
        {
            ITypeSymbol type => Expand(type),
            IMethodSymbol method => [(method.ReducedFrom ?? method).ContainingType.OriginalDefinition],
            IPropertySymbol or IFieldSymbol or IEventSymbol => [symbol.ContainingType.OriginalDefinition],
            _ => [],
        };

        private static IEnumerable<INamedTypeSymbol> Expand(ITypeSymbol type)
        {
            if (type is IArrayTypeSymbol array)
            {
                return Expand(array.ElementType);
            }
            if (type is INamedTypeSymbol named && named.TypeKind != TypeKind.Error && !named.IsAnonymousType)
            {
                return named.TypeArguments.SelectMany(Expand).Prepend(named.OriginalDefinition);
            }
            return [];
        }

        private static string NameOf(INamedTypeSymbol type) =>
            type.ContainingType is null ? type.Name : NameOf(type.ContainingType) + "." + type.Name;

        // Games/<flavor>/... gives Games/<flavor>, anything else its first segment (a root file its own name).
        private static string FolderOf(string path)
        {
            var parts = path.Split('/');
            return parts[0] == "Games" && parts.Length > 2 ? "Games/" + parts[1] : parts[0];
        }

        private static string TopOf(string path) => path.Contains('/') ? path[..path.IndexOf('/')] : "";

        private static bool IsFlavor(string folder) => folder.StartsWith("Games/", StringComparison.Ordinal);

        private static List<(string Rule, string Line, string Message)> Judge(List<Reference> references)
        {
            var findings = new List<(string Rule, string Line, string Message)>();
            foreach (var r in references)
            {
                var pair = $"{r.SourceType} -> {r.TargetType}";
                var type = r.TargetType[(r.TargetType.LastIndexOf('.') + 1)..];
                var fileName = Path.GetFileName(r.SourceFile);

                if ((r.TargetNamespace == "MongoDB.Driver" || r.TargetNamespace.StartsWith("MongoDB.Driver.", StringComparison.Ordinal))
                    && TopOf(r.SourceFile) is not ("Persistence" or "Pokedex" or "Generators")
                    && !fileName.EndsWith("Store.cs", StringComparison.Ordinal)
                    && !fileName.EndsWith("Dao.cs", StringComparison.Ordinal))
                {
                    findings.Add(("R12", "R12 " + pair, "Go through a store so collection names and document shapes have one owner."));
                }

                if (r.TargetFile is null || r.SourceFile is "Startup.cs" or "Program.cs")
                {
                    continue;
                }
                var a = FolderOf(r.SourceFile);
                var b = FolderOf(r.TargetFile);
                if (a == b)
                {
                    continue;
                }

                if (b == "Generators")
                {
                    findings.Add(("R9", "R9 " + pair, $"Generators are offline tools. Runtime code that needs {type} should own it; move the type out of Generators/."));
                }
                else if (IsFlavor(a) && IsFlavor(b))
                {
                    findings.Add(("R10", "R10 " + pair, $"{r.SourceFile} in {a} uses {b}. Flavors are independent. Move the shared part to Games/ or the profile."));
                }
                else if (IsFlavor(b) && a is not ("BotControl" or "Controllers" or "Generators"))
                {
                    findings.Add(("R11", "R11 " + pair, $"{r.SourceFile} names {type}. Shared code must work for every flavor: add the question to the flavor's reader or profile and implement it per flavor."));
                }
                else if (!Ranks.TryGetValue(a, out var rankA) || !Ranks.TryGetValue(b, out var rankB))
                {
                    var legacy = Ranks.ContainsKey(a) ? b : a;
                    findings.Add(("R19", "R19 legacy " + pair, $"{r.SourceFile} in {a} uses {type} from {b}. {legacy} is a legacy folder with no place in the order yet; no new reference may cross it. Move {type} down if it is plain data, pass it in as an argument, or move this code up. docs/architecture/system-overview.md has the order."));
                }
                else if (rankB > rankA)
                {
                    findings.Add(("R19", "R19 " + pair, $"{r.SourceFile} in {a} uses {type} from {b}, which sits later in the order. Move {type} down if it is plain data, pass it in as an argument, or move this code up. docs/architecture/system-overview.md has the order."));
                }
            }
            return findings;
        }

        private static List<(string Rule, string Line, string Message)> JudgeSources(params (string Path, string Code)[] files) =>
            Judge(Walk(Compile(files)).References);

        private static bool IsMemoryRead(IMethodSymbol method)
        {
            var memory = method.ContainingType.AllInterfaces.Append(method.ContainingType)
                .FirstOrDefault(t => t is { Name: "IMemoryClient", TypeKind: TypeKind.Interface });
            return memory is not null && memory.GetMembers().OfType<IMethodSymbol>()
                .Where(m => m.Name.StartsWith("Read", StringComparison.Ordinal) || m.Name == "WriteByteAsync")
                .Any(m => SymbolEqualityComparer.Default.Equals(m, method)
                    || SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(m), method));
        }

        private static List<(string Rule, string Line, string Message)> MemoryReads(CSharpCompilation compilation)
        {
            var findings = new List<(string Rule, string Line, string Message)>();
            foreach (var tree in compilation.SyntaxTrees.Where(t => TopOf(t.FilePath) is not ("Games" or "Emulators")))
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
                {
                    var info = model.GetSymbolInfo(name);
                    if ((info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is not IMethodSymbol method || !IsMemoryRead(method.OriginalDefinition))
                    {
                        continue;
                    }
                    var declaration = name.Ancestors().OfType<BaseTypeDeclarationSyntax>().First();
                    findings.Add(("R20", $"R20 {NameOf(model.GetDeclaredSymbol(declaration)!)} -> IMemoryClient.{method.Name}",
                        $"{tree.FilePath} reads the emulator's memory directly. Ask the flavor's session (HgssSession, RsSession), a reader (bot.Overworld, bot.State, PokemonStateReader) or a GameProfile question, and put the read there."));
                }
            }
            return findings;
        }

        private static bool IsFlavorFile(string path) =>
            IsFlavor(FolderOf(path)) || Regex.IsMatch(Path.GetFileName(path), "^(Hgss|Rs|Dppt|Gen3)[A-Z]");

        private static bool IsFlavorType(ITypeSymbol? type) =>
            type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                ? IsFlavorType(nullable.TypeArguments[0])
                : type is not null && type.OriginalDefinition.DeclaringSyntaxReferences.Any(r => IsFlavorFile(r.SyntaxTree.FilePath));

        private static bool Implements(INamedTypeSymbol type, string name) =>
            type.Name == name || type.AllInterfaces.Any(i => i.Name == name);

        private static (int Shared, int All, List<string> Sites) FlavorDowncasts(CSharpCompilation compilation)
        {
            var sites = new List<string>();
            foreach (var tree in compilation.SyntaxTrees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var node in tree.GetRoot().DescendantNodes())
                {
                    var operation = model.GetOperation(node);
                    if (operation is null || operation.Syntax != node)
                    {
                        continue;
                    }
                    var (from, to) = operation switch
                    {
                        IConversionOperation { IsImplicit: false, Conversion: { IsReference: true, IsImplicit: false } } c => (c.Operand.Type, c.Type),
                        IIsTypeOperation i => (i.ValueOperand.Type, i.TypeOperand),
                        IDeclarationPatternOperation or ITypePatternOperation or IRecursivePatternOperation => (((IPatternOperation)operation).InputType, ((IPatternOperation)operation).NarrowedType),
                        _ => (null, null),
                    };
                    if (IsFlavorType(to) && !IsFlavorType(from))
                    {
                        sites.Add($"{tree.FilePath}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
                    }
                }
            }
            return (sites.Count(s => !IsFlavorFile(s[..s.LastIndexOf(':')])), sites.Count, sites);
        }

        private static List<(string File, INamedTypeSymbol Type)> Uses(CSharpCompilation compilation, Func<ISymbol, bool> isMember)
        {
            var sites = new List<(string File, INamedTypeSymbol Type)>();
            foreach (var tree in compilation.SyntaxTrees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
                {
                    var info = model.GetSymbolInfo(name);
                    var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
                    var declaration = name.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
                    if (symbol is not null && declaration is not null && isMember(symbol))
                    {
                        sites.Add((tree.FilePath, model.GetDeclaredSymbol(declaration)!));
                    }
                }
            }
            return sites;
        }

        private static (int Outside, int All) FilesUsing(CSharpCompilation compilation, string contract, Func<ISymbol, bool> isMember, Func<string, bool> isOutside)
        {
            var files = Uses(compilation, s => isMember(s) && Implements(s.ContainingType, contract))
                .Where(u => !Implements(u.Type, contract))
                .Select(u => u.File)
                .Distinct()
                .ToList();
            return (files.Count(isOutside), files.Count);
        }

        private static (int Below, int Unranked) GetRequiredServiceBelowBotControl(CSharpCompilation compilation)
        {
            var below = Uses(compilation, s => s is IMethodSymbol { Name: "GetRequiredService" } m
                    && (m.ReducedFrom ?? m).ContainingType.Name == "ServiceProviderServiceExtensions")
                .Where(u => TopOf(u.File) != "")
                .Select(u => FolderOf(u.File))
                .Where(f => (!Ranks.TryGetValue(f, out var rank) || rank < Ranks["BotControl"]))
                .ToList();
            return (below.Count, below.Count(f => !Ranks.ContainsKey(f)));
        }

        private static List<string> TypeCycles(List<Reference> references, Func<string, bool> inScope)
        {
            static string Outer(string type) => type.Split('.')[0];
            var edges = references
                .Where(r => r.TargetFile is not null && inScope(r.SourceFile) && inScope(r.TargetFile))
                .Select(r => (From: Outer(r.SourceType), To: Outer(r.TargetType)))
                .Where(e => e.From != e.To)
                .ToHashSet();
            var next = edges.ToLookup(e => e.From, e => e.To);

            HashSet<string> Reachable(string from)
            {
                var seen = new HashSet<string>();
                var queue = new Queue<string>([from]);
                while (queue.Count > 0)
                {
                    foreach (var n in next[queue.Dequeue()])
                    {
                        if (seen.Add(n))
                        {
                            queue.Enqueue(n);
                        }
                    }
                }
                return seen;
            }

            var reach = edges.Select(e => e.From).Distinct().ToDictionary(t => t, Reachable);
            return reach.Keys
                .Select(t => reach[t].Where(o => reach.TryGetValue(o, out var back) && back.Contains(t)).Append(t).Distinct().Order(StringComparer.Ordinal))
                .Where(c => c.Count() > 1)
                .Select(c => string.Join(", ", c))
                .Distinct()
                .Order(StringComparer.Ordinal)
                .ToList();
        }

        [Fact]
        public void Backend_CompilesWithoutErrors()
        {
            var errors = Backend.Value.Errors;
            Assert.True(errors.Count == 0, string.Join("\n", errors.Take(10)));
        }

        // The analyzer skips an ID that names nothing, so a renamed member would lift its ban silently.
        private static List<string> UnresolvedBans(IEnumerable<string> lines) => lines
            .Select(l => l.Split(';')[0])
            .Where(id => DocumentationCommentId.GetSymbolsForDeclarationId(id, Backend.Value.Compilation).IsEmpty)
            .ToList();

        [Fact]
        public void BannedSymbols_AllResolve()
        {
            var unresolved = UnresolvedBans(File.ReadAllLines(Path.Combine(RepoPaths.AppProject, "BannedSymbols.txt")));
            Assert.True(unresolved.Count == 0, "These IDs in ShinyBotHunter/BannedSymbols.txt name no symbol in the backend, so nothing is banned by them. "
                + "Point each at the member's current name and parameter types:\n" + string.Join("\n", unresolved));
        }

        [Fact]
        public void BannedSymbols_RenamedMember_IsUnresolved()
        {
            Assert.Equal(["M:ShinyBotHunter.Games.Bot.Tapp(System.String)"],
                UnresolvedBans(["M:ShinyBotHunter.Games.Bot.Tap(System.String);R2", "M:ShinyBotHunter.Games.Bot.Tapp(System.String);R2"]));
        }

        [Theory]
        [InlineData("R9")]
        [InlineData("R10")]
        [InlineData("R11")]
        [InlineData("R12")]
        [InlineData("R19")]
        [InlineData("R20")]
        public void Rule_IsAnError(string rule)
        {
            var file = Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Baselines", rule + ".txt");
            Assert.False(File.Exists(file), $"Baselines/{rule}.txt exists. {rule} is an error and takes no baseline: delete the file and fix the reference.");
            var findings = Backend.Value.Findings.Where(f => f.Rule == rule).Select(f => $"{rule} is an error. {f.Line}: {f.Message}").ToList();
            Assert.True(findings.Count == 0, string.Join("\n", findings));
        }

        [Fact]
        public void Measures_ArePrinted()
        {
            var (compilation, references, _, _) = Backend.Value;
            Assert.NotEmpty(references);

            (List<string> InCycle, int Folders, int Mutual) FolderCycles(Func<string, string> node)
            {
                var folders = compilation.SyntaxTrees.Select(t => t.FilePath).Where(f => TopOf(f) != "").Select(node).ToHashSet();
                var edges = references
                    .Where(r => r.TargetFile is not null && TopOf(r.SourceFile) != "" && TopOf(r.TargetFile) != "")
                    .Select(r => (From: node(r.SourceFile), To: node(r.TargetFile!)))
                    .Where(e => e.From != e.To)
                    .ToHashSet();
                var next = edges.ToLookup(e => e.From, e => e.To);

                bool Reaches(string from, string to)
                {
                    var seen = new HashSet<string> { from };
                    var queue = new Queue<string>([from]);
                    while (queue.Count > 0)
                    {
                        foreach (var n in next[queue.Dequeue()])
                        {
                            if (n == to)
                            {
                                return true;
                            }
                            if (seen.Add(n))
                            {
                                queue.Enqueue(n);
                            }
                        }
                    }
                    return false;
                }

                return (folders.Where(f => Reaches(f, f)).Order(StringComparer.Ordinal).ToList(), folders.Count,
                    edges.Count(e => string.CompareOrdinal(e.From, e.To) < 0 && edges.Contains((e.To, e.From))));
            }

            var top = FolderCycles(TopOf);
            var flavors = FolderCycles(FolderOf);
            var backward = references
                .Where(r => r.TargetFile is not null
                    && Ranks.TryGetValue(FolderOf(r.SourceFile), out var a)
                    && Ranks.TryGetValue(FolderOf(r.TargetFile), out var b)
                    && b > a)
                .Select(r => (r.SourceType, r.TargetType))
                .Distinct()
                .Count();

            output.WriteLine($"Top-level folders in a dependency cycle: {top.InCycle.Count} of {top.Folders} ({string.Join(", ", top.InCycle)})");
            output.WriteLine($"Folder pairs that use each other: {top.Mutual}");
            output.WriteLine($"  with Games/<flavor> as its own folder: {flavors.InCycle.Count} of {flavors.Folders} in a cycle ({string.Join(", ", flavors.InCycle)}), {flavors.Mutual} pairs");
            output.WriteLine($"References that point backward in the order: {backward}");

            var downcasts = FlavorDowncasts(compilation);
            output.WriteLine($"Flavor downcasts in shared code: {downcasts.Shared} ({downcasts.All} in all code)");
            foreach (var site in downcasts.Sites)
            {
                output.WriteLine($"  {site}");
            }
            var presses = FilesUsing(compilation, "ICommandClient", s => s is IMethodSymbol { Name: "Tap" or "Hold" or "HoldFrames" or "RunMacroString" },
                f => TopOf(f) is not ("Games" or "Emulators"));
            output.WriteLine($"Files outside Games/ and Emulators/ that send a raw press: {presses.Outside} ({presses.All} files in all code)");
            var addresses = FilesUsing(compilation, "IBot", s => s is IPropertySymbol { Name: "Addresses" }, f => TopOf(f) != "Games");
            output.WriteLine($"Files outside Games/ that read bot.Addresses: {addresses.Outside} ({addresses.All} files in all code)");
            var gameState = compilation.GetSymbolsWithName("GameState", SymbolFilter.Type).OfType<INamedTypeSymbol>().Single();
            var members = gameState.GetMembers().Count(m => m.DeclaredAccessibility == Accessibility.Public && !m.IsImplicitlyDeclared
                && m is not IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.PropertyGet or MethodKind.PropertySet or MethodKind.EventAdd or MethodKind.EventRemove });
            output.WriteLine($"Public members on the record every hunt receives: {members}");
            var botServiceLines = compilation.GetSymbolsWithName("BotService", SymbolFilter.Type)
                .SelectMany(t => t.DeclaringSyntaxReferences.Select(r => r.SyntaxTree.FilePath))
                .Distinct()
                .Sum(f => File.ReadAllLines(Path.Combine(RepoPaths.AppProject, f)).Length);
            output.WriteLine($"BotService lines: {botServiceLines}");
            var services = GetRequiredServiceBelowBotControl(compilation);
            output.WriteLine($"GetRequiredService calls below BotControl/: {services.Below} ({services.Unranked} of them in unranked folders)");
            var cycles = TypeCycles(references, f => TopOf(f) == "Games");
            var rootCycles = TypeCycles(references, f => FolderOf(f) == "Games");
            output.WriteLine($"Type-level cycles inside Games/: {cycles.Count} ({rootCycles.Count} in the Games/ root alone)");
            foreach (var cycle in cycles)
            {
                output.WriteLine($"  {cycle}");
            }
        }

        [Fact]
        public void BackwardReference_IsReportedWithR19Message()
        {
            var findings = JudgeSources(
                ("Pokemon/A.cs", "using ShinyBotHunter.Milestones; namespace ShinyBotHunter.Pokemon { public class A { public B? Field; } }"),
                ("Milestones/B.cs", "namespace ShinyBotHunter.Milestones { public class B { } }"));

            var finding = Assert.Single(findings);
            Assert.Equal("R19 A -> B", finding.Line);
            Assert.Equal("Pokemon/A.cs in Pokemon uses B from Milestones, which sits later in the order. Move B down if it is plain data, pass it in as an argument, or move this code up. docs/architecture/system-overview.md has the order.", finding.Message);
        }

        [Fact]
        public void FlavorFolder_RanksAboveBotEvents_GamesDoesNot()
        {
            var findings = JudgeSources(
                ("Games/Hgss/H.cs", "namespace ShinyBotHunter.Games.Hgss { public class H { public ShinyBotHunter.BotEvents.E? Field; } }"),
                ("Games/G.cs", "namespace ShinyBotHunter.Games { public class G { public ShinyBotHunter.BotEvents.E? Field; } }"),
                ("BotEvents/E.cs", "namespace ShinyBotHunter.BotEvents { public class E { } }"));

            Assert.Equal(["R19 G -> E"], findings.Select(f => f.Line));
        }

        [Fact]
        public void VarAndFullyQualifiedReferences_AreSeen()
        {
            var findings = JudgeSources(
                ("Pokemon/A.cs", "namespace ShinyBotHunter.Pokemon { public class A { public void Run() { var x = PokemonMaker.Make(); ShinyBotHunter.Milestones.C.Run(); } } }"),
                ("Pokemon/PokemonMaker.cs", "namespace ShinyBotHunter.Pokemon { public static class PokemonMaker { public static ShinyBotHunter.Milestones.B Make() => new(); } }"),
                ("Milestones/B.cs", "namespace ShinyBotHunter.Milestones { public class B { } }"),
                ("Milestones/C.cs", "namespace ShinyBotHunter.Milestones { public static class C { public static void Run() { } } }"));

            var lines = findings.Select(f => f.Line).ToList();
            Assert.Contains("R19 A -> B", lines);
            Assert.Contains("R19 A -> C", lines);
        }

        [Fact]
        public void FlavorToFlavor_IsR10_SharedToFlavor_IsR11()
        {
            var findings = JudgeSources(
                ("Games/Rs/R.cs", "namespace ShinyBotHunter.Games.Rs { public class R { public ShinyBotHunter.Games.Hgss.H? Field; } }"),
                ("BotEvents/E.cs", "namespace ShinyBotHunter.BotEvents { public class E { public ShinyBotHunter.Games.Hgss.H? Field; } }"),
                ("Games/Hgss/H.cs", "namespace ShinyBotHunter.Games.Hgss { public class H { } }"));

            Assert.Equal(["R10 R -> H", "R11 E -> H"], findings.Select(f => f.Line).Distinct());
        }

        [Fact]
        public void MongoDriver_OutsideStores_IsR12()
        {
            var findings = JudgeSources(
                ("BotEvents/E.cs", "namespace ShinyBotHunter.BotEvents { public class E { public MongoDB.Driver.IMongoCollection<int>? Field; } }"),
                ("Service/FooStore.cs", "namespace ShinyBotHunter.Service { public class FooStore { public MongoDB.Driver.IMongoCollection<int>? Field; } }"),
                ("Persistence/P.cs", "namespace ShinyBotHunter.Persistence { public class P { public MongoDB.Driver.IMongoCollection<int>? Field; } }"));

            Assert.Equal(["R12 E -> IMongoCollection"], findings.Select(f => f.Line).Distinct());
        }

        [Fact]
        public void LegacyCrossing_IsR19Legacy_RankedBackward_IsR19_StartupExempt()
        {
            var findings = JudgeSources(
                ("Service/S.cs", "namespace ShinyBotHunter.Service { public class S { public ShinyBotHunter.Pokemon.P? Field; } }"),
                ("Pokemon/P.cs", "namespace ShinyBotHunter.Pokemon { public class P { public ShinyBotHunter.Milestones.M? Field; } }"),
                ("Milestones/M.cs", "namespace ShinyBotHunter.Milestones { public class M { } }"),
                ("Startup.cs", "namespace ShinyBotHunter { public class Startup { public ShinyBotHunter.Service.S? Field; } }"));

            Assert.Equal(["R19 legacy S -> P", "R19 P -> M"], findings.Select(f => f.Line).Distinct());
        }

        [Fact]
        public void RootFiles_SettingsAtTheBottom_StartupAtTheTop()
        {
            var findings = JudgeSources(
                ("Pokemon/A.cs", "namespace ShinyBotHunter.Pokemon { public class A { public ShinyBotHunter.ApplicationSettings? Field; } }"),
                ("Generators/G.cs", "namespace ShinyBotHunter.Generators { public class G { public ShinyBotHunter.Startup? Field; } }"),
                ("ApplicationSettings.cs", "namespace ShinyBotHunter { public class ApplicationSettings { } }"),
                ("Startup.cs", "namespace ShinyBotHunter { public class Startup { } }"));

            Assert.Equal(["R19 G -> Startup"], findings.Select(f => f.Line));
        }

        [Fact]
        public void EverySourceFile_HasARank()
        {
            var unranked = Backend.Value.Compilation.SyntaxTrees.Select(t => t.FilePath)
                .Where(p => p != "(implicit usings)" && !Ranks.ContainsKey(FolderOf(p)))
                .Order(StringComparer.Ordinal)
                .ToList();
            Assert.True(unranked.Count == 0, $"{string.Join(", ", unranked)} has no place in the order. Add its folder, or the root file's name, to Ranks with its row from \"The design: one direction\" in docs/plans/2026-12-agent-readiness.md.");
        }

        [Fact]
        public void TargetTypedNew_IsAReference()
        {
            var findings = JudgeSources(
                ("Pokemon/A.cs", "namespace ShinyBotHunter.Pokemon { public class A { public void Run() { Sink.Take(new()); } } }"),
                ("Pokemon/Sink.cs", "namespace ShinyBotHunter.Pokemon { public static class Sink { public static void Take(ShinyBotHunter.Milestones.B b) { } } }"),
                ("Milestones/B.cs", "namespace ShinyBotHunter.Milestones { public class B { } }"));

            Assert.Contains("R19 A -> B", findings.Select(f => f.Line));
        }

        private static readonly (string Path, string Code)[] MemoryTypes =
        [
            ("Emulators/IMemoryClient.cs", "namespace ShinyBotHunter.Emulators { public interface IMemoryClient { Task<byte> ReadByteAsync(uint a); Task WriteByteAsync(uint a, byte v); void Connect(); } }"),
            ("Emulators/Client.cs", "namespace ShinyBotHunter.Emulators { public class Client : IMemoryClient { public Task<byte> ReadByteAsync(uint a) => Task.FromResult((byte)0); public Task WriteByteAsync(uint a, byte v) => Task.CompletedTask; public void Connect() { } } }"),
            ("Games/IBot.cs", "namespace ShinyBotHunter.Games { public interface IBot : ShinyBotHunter.Emulators.IMemoryClient { } }"),
            ("Games/Bot.cs", "namespace ShinyBotHunter.Games { public class Bot : IBot { public Task<byte> ReadByteAsync(uint a) => Task.FromResult((byte)0); public Task WriteByteAsync(uint a, byte v) => Task.CompletedTask; public void Connect() { } } }"),
        ];

        [Fact]
        public void MemoryRead_OutsideGamesAndEmulators_IsR20ThroughEveryReceiver()
        {
            var findings = MemoryReads(Compile([.. MemoryTypes,
                ("BotEvents/A.cs", "namespace ShinyBotHunter.BotEvents { public class A { public Task<byte> Run(ShinyBotHunter.Emulators.IMemoryClient m) => m.ReadByteAsync(1); } }"),
                ("BotEvents/B.cs", "namespace ShinyBotHunter.BotEvents { public class B { public Task<byte> Run(ShinyBotHunter.Games.IBot b) => b.ReadByteAsync(1); } }"),
                ("BotControl/C.cs", "namespace ShinyBotHunter.BotControl { public class C { public Task Run(ShinyBotHunter.Games.Bot b) => b.WriteByteAsync(1, 0); } }"),
                ("Milestones/D.cs", "namespace ShinyBotHunter.Milestones { public class D { public Task<byte> Run(ShinyBotHunter.Emulators.Client c) => c.ReadByteAsync(1); } }"),
                ("Startup.cs", "namespace ShinyBotHunter { public class E { public Func<uint, Task<byte>> Run(ShinyBotHunter.Games.IBot b) { b.Connect(); return b.ReadByteAsync; } } }"),
            ]));

            Assert.Equal(["R20 A -> IMemoryClient.ReadByteAsync", "R20 B -> IMemoryClient.ReadByteAsync", "R20 C -> IMemoryClient.WriteByteAsync",
                "R20 D -> IMemoryClient.ReadByteAsync", "R20 E -> IMemoryClient.ReadByteAsync"], findings.Select(f => f.Line));
            Assert.Equal("BotEvents/A.cs reads the emulator's memory directly. Ask the flavor's session (HgssSession, RsSession), a reader (bot.Overworld, bot.State, PokemonStateReader) or a GameProfile question, and put the read there.", findings[0].Message);
        }

        [Fact]
        public void MemoryRead_InsideGamesAndEmulators_IsNotReported()
        {
            var findings = MemoryReads(Compile([.. MemoryTypes,
                ("Games/Hgss/H.cs", "namespace ShinyBotHunter.Games.Hgss { public class H { public Task<byte> Run(ShinyBotHunter.Games.IBot b) => b.ReadByteAsync(1); } }"),
                ("Emulators/M.cs", "namespace ShinyBotHunter.Emulators { public class M { public Task Run(IMemoryClient m) => m.WriteByteAsync(1, 0); } }"),
            ]));

            Assert.Empty(findings);
        }

        [Fact]
        public void Downcast_ToFlavorType_IsCountedOnlyInSharedCode()
        {
            var compilation = Compile([
                ("Games/IThing.cs", "namespace ShinyBotHunter.Games { public interface IThing { } }"),
                ("Games/Hgss/HThing.cs", "namespace ShinyBotHunter.Games.Hgss { public class HThing : ShinyBotHunter.Games.IThing { } }"),
                ("Games/Hgss/P.cs", "namespace ShinyBotHunter.Games.Hgss { public class P { public HThing Run(ShinyBotHunter.Games.IThing x) => (HThing)x; } }"),
                ("BotEvents/E.cs", "using ShinyBotHunter.Games; using ShinyBotHunter.Games.Hgss; namespace ShinyBotHunter.BotEvents { public class E { public bool Run(IThing x) { var a = (HThing)x; var b = x as HThing; return x is HThing h; } } }"),
            ]);

            var (shared, all, sites) = FlavorDowncasts(compilation);
            Assert.Equal((3, 4), (shared, all));
            Assert.Equal(["Games/Hgss/P.cs:1", "BotEvents/E.cs:1", "BotEvents/E.cs:1", "BotEvents/E.cs:1"], sites);
        }

        [Fact]
        public void Downcast_FromNullableFlavorStruct_IsNotCounted()
        {
            var compilation = Compile([
                ("Games/Hgss/S.cs", "namespace ShinyBotHunter.Games.Hgss { public record struct S(int X); }"),
                ("BotEvents/E.cs", "using ShinyBotHunter.Games.Hgss; namespace ShinyBotHunter.BotEvents { public class E { public bool Run(S? x) => x is { } s; } }"),
            ]);

            var (shared, all, _) = FlavorDowncasts(compilation);
            Assert.Equal((0, 0), (shared, all));
        }

        [Fact]
        public void TypeCycle_InsideGames_IsOneComponentPerCycle()
        {
            var references = Walk(Compile([
                ("Games/A.cs", "namespace ShinyBotHunter.Games { public class A { public B? First; public ShinyBotHunter.BotEvents.D? Second; } }"),
                ("Games/B.cs", "namespace ShinyBotHunter.Games { public class B { public A? Field; } }"),
                ("Games/C.cs", "namespace ShinyBotHunter.Games { public class C { public A? Field; } }"),
                ("BotEvents/D.cs", "namespace ShinyBotHunter.BotEvents { public class D { public ShinyBotHunter.Games.A? Field; } }"),
            ])).References;

            Assert.Equal(["A, B"], TypeCycles(references, f => TopOf(f) == "Games"));
        }
    }
}
