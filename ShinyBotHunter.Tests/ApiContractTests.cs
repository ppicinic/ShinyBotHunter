using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Plans;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ShinyBotHunter.Tests
{
    public class ApiContractTests
    {
        private const string ApiTs = "PokemonDashboard/src/renderer/src/types/api.ts";
        private const string WindowContractsTs = "PokemonDashboard/src/shared/windowContracts.ts";
        private const string Controller = "Controllers/PhaseMetadataController.cs";

        private static readonly Dictionary<string, Type> Named = new()
        {
            ["DashboardConfig"] = typeof(DashboardConfig),
            ["PokemonCounts"] = typeof(PokemonCounts),
            ["PhaseEncounterResponse"] = typeof(PhaseEncounterResponse),
            ["CaughtPokemon"] = typeof(CaughtPokemon),
            ["RowCount"] = typeof(RowCount),
            ["GameEncounterResponseBase"] = typeof(GameEncounterResponseBase),
            ["GameEncounterResponse"] = typeof(GameEncounterResponse),
            ["RecentEncounter"] = typeof(RecentEncounter),
            ["PokemonData"] = typeof(PokemonData),
            ["PhasePokemonInfo"] = typeof(PhasePokemonInfo),
            ["CoverCap"] = typeof(CoverCap),
            ["RowDefault"] = typeof(RowDefault),
            ["PhaseInfo"] = typeof(PhaseInfo),
            ["TreeChoice"] = typeof(TreeChoice),
            ["GameMetadata"] = typeof(GameMetadata),
            ["AdminMetadata"] = typeof(AdminMetadata),
            ["StaticLocation"] = typeof(StaticLocation),
            ["Anchor"] = typeof(Anchor),
            ["MilestoneAnchor"] = typeof(MilestoneAnchor),
            ["PickerMilestone"] = typeof(PickerMilestone),
            ["BotMilestones"] = typeof(BotMilestones),
            ["ResyncChange"] = typeof(ResyncChange),
            ["ResyncDraft"] = typeof(ResyncDraft),
            ["GameRomInfo"] = typeof(GameRomInfo),
            ["MacroRecordResult"] = typeof(MacroRecordResult),
            ["MacroRecordStatus"] = typeof(MacroRecordStatus),
            ["LocationInfo"] = typeof(LocationInfo),
            ["Condition"] = typeof(Condition),
            ["ConditionalParameter"] = typeof(ConditionalParameters),
            ["EventArgumentOptions"] = typeof(EventArgumentOptions),
            ["GameFilter"] = typeof(GameFilter),
            ["NewEventLegArguments"] = typeof(NewEventLegArguments),
            ["PartySlotInfo"] = typeof(PartySlotInfo),
            ["PhoneStonesEstimate"] = typeof(PhoneStonesEstimate),
            ["PhoneStonesFirst"] = typeof(PhoneStonesFirst),
            ["EmulatorState"] = typeof(EmulatorState),
            ["PlanStep"] = typeof(PlanStep),
            ["Plan"] = typeof(Plan),
            ["Appearance"] = typeof(Appearance),
            ["ThemeChoice"] = typeof(ThemeChoice),
            ["RecentWindowSetting"] = typeof(RecentWindow),
            ["SharedDashboardConfig"] = typeof(DashboardConfig),
            ["PickupItem"] = typeof(PickupItemCount),
            ["PickupTally"] = typeof(PickupItemsResponse),
        };

        // The PhaseMetadataController method and the anonymous object's index among the method's.
        private static readonly Dictionary<string, (string Method, int Index)> Anonymous = new()
        {
            ["PhaseInfoResponse"] = ("GetPhaseInfo", 0),
            ["MilestoneLocation"] = ("LocationRows", 0),
            ["LocationOption"] = ("GetLocations", 0),
            ["SeedRow"] = ("GetSeed", 1),
            ["TreeOption"] = ("GetTreesAsync", 1),
        };

        // Dashboard-only. ActiveSubscription and PhaseWindowRequest carry gameName, the main process's name for gameFileName.
        private static readonly HashSet<string> NotWire =
        [
            "AppConfig", "SubscriptionState", "ActiveSubscription",
            "WindowBounds", "WindowInfo", "PhaseWindowRequest", "SignalRSnapshot", "EncountersPayload",
        ];

        private static readonly Regex Open = new(@"^export interface (\w+)(?: extends (\w+))? \{");
        private static readonly Regex Member = new(@"^  (\w+)\??:");

        private static Dictionary<string, List<string>> Interfaces(string text)
        {
            var found = new Dictionary<string, (string? Base, List<string> Members)>();
            List<string>? current = null;
            foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')))
            {
                if (Open.Match(line) is { Success: true } open)
                {
                    current = [];
                    found[open.Groups[1].Value] = (open.Groups[2].Success ? open.Groups[2].Value : null, current);
                }
                else if (line.StartsWith('}'))
                {
                    current = null;
                }
                else if (current is not null && Member.Match(line) is { Success: true } member)
                {
                    current.Add(member.Groups[1].Value);
                }
            }
            return found.ToDictionary(f => f.Key, f => f.Value.Base is { } b ? [.. found[b].Members, .. f.Value.Members] : f.Value.Members);
        }

        private static (string Source, List<string> Names) Wire(string name)
        {
            var compilation = DependencyRulesTests.BackendCompilation;
            if (Named.TryGetValue(name, out var type))
            {
                var file = compilation.GetTypeByMetadataName(type.FullName!)!.DeclaringSyntaxReferences[0].SyntaxTree.FilePath;
                return ($"{type.Name} in ShinyBotHunter/{file}", JsonSerializerOptions.Web.GetTypeInfo(type).Properties.Select(p => p.Name).ToList());
            }
            var (method, index) = Anonymous[name];
            var tree = compilation.SyntaxTrees.Single(t => t.FilePath == Controller);
            var creation = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.Text == method)
                .DescendantNodes().OfType<AnonymousObjectCreationExpressionSyntax>().ElementAt(index);
            var properties = compilation.GetSemanticModel(tree).GetTypeInfo(creation).Type!.GetMembers().OfType<IPropertySymbol>();
            return ($"anonymous object {index} of {method} in ShinyBotHunter/{Controller}",
                properties.Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).ToList());
        }

        private static List<string> Findings(string path, string text)
        {
            var findings = new List<string>();
            foreach (var (name, members) in Interfaces(text))
            {
                var lists = (Named.ContainsKey(name) ? 1 : 0) + (Anonymous.ContainsKey(name) ? 1 : 0) + (NotWire.Contains(name) ? 1 : 0);
                if (lists != 1)
                {
                    findings.Add($"{path} {name}: in {lists} lists of ShinyBotHunter.Tests/ApiContractTests.cs. Put it in exactly one of Named, Anonymous or NotWire.");
                }
                else if (!NotWire.Contains(name))
                {
                    var (source, wire) = Wire(name);
                    findings.AddRange(members.Except(wire).Select(m => $"{path} {name}.{m}: not a property of {source} (wire: {string.Join(", ", wire)}). "
                        + "Rename it to the C# property's camelCase name, or delete it if nothing reads it."));
                }
            }
            return findings;
        }

        [Theory]
        [InlineData(ApiTs)]
        [InlineData(WindowContractsTs)]
        public void TsTypes_PropertiesExistOnTheWire(string path)
        {
            var findings = Findings(path, File.ReadAllText(Path.Combine(RepoPaths.Root, path)));
            Assert.True(findings.Count == 0, string.Join("\n", findings));
        }

        [Fact]
        public void RenamedProperty_OfANamedType_IsReported()
        {
            var finding = Assert.Single(Findings("api.ts", "export interface PartySlotInfo {\n  slot: number\n  maxHP?: number\n}\n"));
            Assert.StartsWith("api.ts PartySlotInfo.maxHP: not a property of PartySlotInfo in ShinyBotHunter/Dashboard/ViewRecords.cs (wire: slot, name, level, hp, maxHp, isShiny).", finding);
        }

        [Fact]
        public void RenamedProperty_OfAnAnonymousType_IsReported()
        {
            var finding = Assert.Single(Findings("api.ts", "export interface TreeOption {\n  tree: number\n  isUseful: boolean\n}\n"));
            Assert.StartsWith("api.ts TreeOption.isUseful: not a property of anonymous object 1 of GetTreesAsync in ShinyBotHunter/Controllers/PhaseMetadataController.cs "
                + "(wire: tree, kind, species, stand, facing, useful).", finding);
        }

        [Fact]
        public void UnlistedInterface_IsReported()
        {
            Assert.Equal(["api.ts Unlisted: in 0 lists of ShinyBotHunter.Tests/ApiContractTests.cs. Put it in exactly one of Named, Anonymous or NotWire."],
                Findings("api.ts", "export interface Unlisted {\n  x: number\n}\n"));
        }
    }
}
