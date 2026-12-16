using System.Text.Json;
using System.Text.Json.Serialization;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Plans;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.BotControl
{
    public static class EventRegistry
    {
        // The order is the order the dashboard lists the actions in.
        public static readonly IReadOnlyList<EventRegistration> All =
        [
            new("Launch Bot",
                new EventArgumentOptions { Name = "Launch Bot", RequiredParameters = ["GameName"], OptionalParameters = ["SoundOn"] },
                null, OwnsEmulators: true, (s, args, pos) => s.StartLaunchBotAsync(args, pos)),
            new("Launch Bot + Continue",
                new EventArgumentOptions { Name = "Launch Bot + Continue", RequiredParameters = ["GameName"], OptionalParameters = ["SoundOn"] },
                null, OwnsEmulators: true, (s, args, pos) => s.StartLaunchBotAndContinueAsync(args, pos)),
            new("Shiny Starter Hunt",
                new EventArgumentOptions
                {
                    Name = "Shiny Starter Hunt",
                    RequiredParameters = ["Mode"],
                    ConditionalParameters =
                    [
                        new ConditionalParameters { Name = "PhaseName", Required = true, Condition = new Condition { ConditionType = ConditionType.Eq, Name = "Mode", Value = "RS" } },
                        new ConditionalParameters { Name = "Emulators", Condition = new Condition { ConditionType = ConditionType.Neq, Name = "Mode", Value = "HGSS" } },
                    ],
                    LegCondition = new Condition { ConditionType = ConditionType.Neq, Name = "Mode", Value = "HGSS" },
                    LegParameters = new EventArgumentOptions
                    {
                        Name = "Starter",
                        RequiredParameters = ["GameName", "Starter"],
                        OptionalParameters = ["RecordingName", "RequireFemale"],
                        ConditionalParameters =
                        [
                            new ConditionalParameters { Name = "PhaseName", Required = true, Condition = new Condition { ConditionType = ConditionType.Neq, Name = "Mode", Value = "RS" } },
                            new ConditionalParameters { Name = "TrainerName", Required = true, Condition = new Condition { ConditionType = ConditionType.Neq, Name = "Mode", Value = "RS" } },
                            new ConditionalParameters { Name = "TrainerGender", Condition = new Condition { ConditionType = ConditionType.Neq, Name = "Mode", Value = "RS" } },
                            new ConditionalParameters { Name = "RivalName", Required = true, Condition = new Condition { ConditionType = ConditionType.Neq, Name = "Mode", Value = "RS" } },
                        ],
                        Choices = new()
                        {
                            ["Starter"] = ["Treecko", "Torchic", "Mudkip", "Turtwig", "Chimchar", "Piplup"],
                            ["TrainerGender"] = ["Boy", "Girl"],
                        },
                        ModeChoices = new()
                        {
                            ["RS"] = new() { ["Starter"] = ["Treecko", "Torchic", "Mudkip"] },
                            ["DP"] = new() { ["Starter"] = ["Turtwig", "Chimchar", "Piplup"] },
                            ["Pt"] = new() { ["Starter"] = ["Turtwig", "Chimchar", "Piplup"] },
                        },
                    },
                },
                (nameof(GameCapabilities.HasSoftResetStarterHunt), c => c.HasSoftResetStarterHunt), OwnsEmulators: true,
                (s, args, pos) => s.StartShinyStarterHuntAsync(args, pos)),
            // Off the menu (the action above reaches it in HGSS mode); kept for direct API calls and saved scripts.
            new("HGSS Shiny Starter Hunt",
                new EventArgumentOptions { Name = "HGSS Shiny Starter Hunt" },
                (nameof(GameCapabilities.HasShinyStarterHunt), c => c.HasShinyStarterHunt), OwnsEmulators: true,
                (s, _, pos) => s.StartHgssStarterHunt(pos)),
            new("Wishmaker Jirachi Hunt",
                new EventArgumentOptions
                {
                    Name = "Wishmaker Jirachi Hunt",
                    RequiredParameters = ["GameName", "PhaseName"],
                    GameFilter = new() { Flavor = GameFlavor.RS, TestedOnly = true },
                },
                (nameof(GameCapabilities.HasWishmakerJirachi), c => c.HasWishmakerJirachi), OwnsEmulators: true,
                (s, args, pos) => s.StartWishmakerJirachiAsync(args, pos)),
            new("Wild Encounter",
                EncounterParameters("Wild Encounter"),
                (nameof(GameCapabilities.HasWildEncounters), c => c.HasWildEncounters), OwnsEmulators: false,
                (s, args, pos) => s.StartAsync(WildStart.StartWildEncounter, args, pos)),
            new("Chained Encounter",
                new EventArgumentOptions() { Name = "Chained Encounter", LegParameters = EncounterParameters("Leg") },
                (nameof(GameCapabilities.HasChainedEncounter), c => c.HasChainedEncounter), OwnsEmulators: false,
                (s, args, pos) => s.StartAsync(WildStart.StartChainedEncounter, args, pos)),
            new("HGSS Togepi Egg",
                new EventArgumentOptions() { Name = "HGSS Togepi Egg", RequiredParameters = ["PhaseName"] },
                (nameof(GameCapabilities.HasEggs), c => c.HasEggs), OwnsEmulators: false,
                (s, args, pos) => s.StartAsync(HgssTogepiEggEvent.StartTogepiEggAsync, args, pos)),
            // The choices are the game data's static locations, filled per listing by BotService.
            new("Static Encounter",
                new EventArgumentOptions() { Name = "Static Encounter", RequiredParameters = ["PhaseName", "StaticEncounter"] },
                (nameof(GameCapabilities.HasStaticEncounter), c => c.HasStaticEncounter), OwnsEmulators: false,
                (s, args, pos) => s.StartAsync(HgssStaticEncounterEvent.StartStaticEncounterAsync, args, pos)),
            // A saved plan by name; its choices are the game's saved plans, filled per listing by BotService.
            new("Plan",
                new EventArgumentOptions() { Name = "Plan", RequiredParameters = ["HuntPlan"] },
                (nameof(GameCapabilities.HasHuntPlans), c => c.HasHuntPlans), OwnsEmulators: false,
                (s, args, pos) => s.StartAsync(HgssPlanEvent.StartPlanAsync, args, pos)),
            new("Resume",
                new EventArgumentOptions() { Name = "Resume" },
                null, OwnsEmulators: false, (s, args, pos) => s.ResumeAsync(args, pos)),
        ];

        public static EventRegistration Get(string name)
            => All.FirstOrDefault(e => e.Name == name) ?? throw new ArgumentException($"{name} does not exist.");

        // A copy, so the registry's own options are never touched.
        public static EventArgumentOptions PlanChoices(IEnumerable<string> names)
            => Get("Plan").Options with { Choices = new() { ["HuntPlan"] = [.. names.Order()] } };

        // Also the per-leg schema of a chain, so the dashboard renders one set of fields per leg from one definition.
        private static EventArgumentOptions EncounterParameters(string name) => new EventArgumentOptions()
        {
            Name = name,
            RequiredParameters = ["PhaseName", "TargetType", "EncounterType"],
            OptionalParameters = ["TrainType"],
            ConditionalParameters = [new ConditionalParameters() { Condition = new Condition() { ConditionType = ConditionType.Eq, Name = "EncounterType", Value = "Run" }, Name = "xRange" },
                new ConditionalParameters() { Condition = new Condition() { ConditionType = ConditionType.Eq, Name = "EncounterType", Value = "Run" }, Name = "yRange" },
                new ConditionalParameters() { Condition = new Condition() { ConditionType = ConditionType.Neq, Name = "TrainType", Value = "None" }, Name = "TargetLevel" },
                new ConditionalParameters() { Condition = new Condition() { ConditionType = ConditionType.Eq, Name = "TrainType", Value = "Switch" }, Name = "SwitchSlot" },
                new ConditionalParameters() { Condition = new Condition() { ConditionType = ConditionType.Neq, Name = "TrainType", Value = "None" }, Name = "Pickup" }
            ]
        };

        internal static EventArgumentOptions StepSchema(string action)
            => action == Plan.Wait ? new EventArgumentOptions { Name = Plan.Wait } : EventRegistry.Get(action).Options;

        private static readonly JsonSerializerOptions StepJson = new() { Converters = { new JsonStringEnumConverter() } };

        // Rules first, then the default; the first refusal is returned. A step on a milestone in located (a location or
        // an anchor set) may leave out EncounterType: Start then hunts it with the location's values.
        internal static string? PlanError(Plan plan, GameCapabilities caps, IReadOnlySet<string> located, IReadOnlyList<StaticLocation> statics)
        {
            if (!caps.HasHuntPlans)
            {
                return $"{plan.Game} has no in-game clock, so it has no plans.";
            }
            if (plan.Rules is null || plan.Rules.Any(r => r?.Times is null || r.Weekdays is null))
            {
                return "The plan's rules are malformed: each rule needs its times and weekdays lists.";
            }
            for (int i = 0; i < plan.Rules.Count; i++)
            {
                if (StepError(plan.Rules[i].Arguments, $"Rule {i + 1}", located, statics) is { } error)
                {
                    return error;
                }
            }
            return StepError(plan.Default, "The default", located, statics);
        }

        private static string? StepError(NewEventArguments? body, string step, IReadOnlySet<string> located, IReadOnlyList<StaticLocation> statics)
        {
            if (string.IsNullOrWhiteSpace(body?.EventName))
            {
                return $"{step} has no action.";
            }
            string action = body.EventName;
            if (action != Plan.Wait && EventRegistry.All.All(e => e.Name != action))
            {
                return $"{step}: {action} is not an action.";
            }
            if (!Plan.StepActions.Contains(action))
            {
                return $"{step}: {action} cannot be a plan step yet; a step is {string.Join(" or ", Plan.StepActions)}.";
            }
            EventArgumentOptions schema = StepSchema(action);
            var set = new Dictionary<string, string>();
            foreach (JsonProperty p in JsonSerializer.SerializeToElement(body, StepJson).EnumerateObject())
            {
                if (p.Name == nameof(NewEventArguments.EventName) || p.Value.ValueKind == JsonValueKind.Null || p.Value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(p.Value.GetString()))
                {
                    continue;
                }
                set[p.Name] = p.Value.ValueKind switch
                {
                    JsonValueKind.String => p.Value.GetString()!,
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    _ => p.Value.GetRawText()
                };
            }
            string[] declared = [.. schema.RequiredParameters ?? [], .. schema.OptionalParameters ?? [], .. schema.ConditionalParameters.Select(c => c.Name)];
            if (set.Keys.FirstOrDefault(name => !declared.Contains(name)) is { } undeclared)
            {
                return $"{step}: {undeclared} is not a parameter of {action}.";
            }
            foreach (ConditionalParameters cp in schema.ConditionalParameters.Where(c => set.ContainsKey(c.Name)))
            {
                bool equal = set.TryGetValue(cp.Condition.Name, out string? value) && value == cp.Condition.Value;
                if (cp.Condition.ConditionType == ConditionType.Eq && !equal)
                {
                    return $"{step}: {cp.Name} applies only when {cp.Condition.Name} is {cp.Condition.Value}.";
                }
                if (cp.Condition.ConditionType == ConditionType.Neq && equal)
                {
                    return $"{step}: {cp.Name} applies only when {cp.Condition.Name} is not {cp.Condition.Value}.";
                }
            }
            bool atALocation = body.PhaseName is { } phase && located.Contains(phase);
            if ((schema.RequiredParameters ?? []).FirstOrDefault(name => !set.ContainsKey(name) && !(atALocation && name == nameof(NewEventArguments.EncounterType))) is { } missing)
            {
                return $"{step}: {action} needs {missing}.";
            }
            // A plan walks between its steps, so only a location that can be walked to can be one.
            if (action == "Static Encounter" && statics.FirstOrDefault(l => l.Choice == body.StaticEncounter) is { Walkable: false } stage)
            {
                return $"{step}: {stage.Choice} cannot be a plan step: the Mystri Stage cannot be walked to.";
            }
            return null;
        }
    }
}
