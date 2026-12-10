using ShinyBotHunter.Macro;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Games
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
                // One entry for every starter hunt. HGSS keeps its own long-standing event and takes no
                // parameters; every other mode uses the generalized hunt, so the starter boxes and Emulators
                // appear in every mode but HGSS. Ruby and Sapphire take one milestone for the hunt; Diamond,
                // Pearl and Platinum take a milestone and the save's names in each box.
                // Macros, timings and the save-menu id live in each flavor's Configs/Events/<flavor>StarterHunt.json
                // (StarterHuntConfig.PathFor).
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
            // Off the menu, which now reaches this through the unified action's HGSS mode, but
            // still accepted so a direct API call or a saved script keeps working.
            new("HGSS Shiny Starter Hunt",
                new EventArgumentOptions { Name = "HGSS Shiny Starter Hunt" },
                (nameof(GameCapabilities.HasShinyStarterHunt), c => c.HasShinyStarterHunt), OwnsEmulators: true,
                (s, _, pos) => s.StartHgssStarterHunt(pos)),
            // Macros, timings and the Dolphin paths live in Configs/Events/WishmakerJirachi.json and
            // the settings, so the only choices are the ROM and where to log the encounters.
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
                (s, args, pos) => s.StartWildEncounter(args, pos)),
            new("Chained Encounter",
                new EventArgumentOptions() { Name = "Chained Encounter", LegParameters = EncounterParameters("Leg") },
                (nameof(GameCapabilities.HasChainedEncounter), c => c.HasChainedEncounter), OwnsEmulators: false,
                (s, args, pos) => s.StartChainedEncounter(args, pos)),
            // Everything else the egg hunt needs -- macros, corridor, touch coordinates -- lives in
            // Configs/Events/TogepiEgg.json, so the only thing to pick here is where to log it.
            new("HGSS Togepi Egg",
                new EventArgumentOptions() { Name = "HGSS Togepi Egg", RequiredParameters = ["PhaseName"] },
                (nameof(GameCapabilities.HasEggs), c => c.HasEggs), OwnsEmulators: false,
                (s, args, pos) => s.StartTogepiEggAsync(args, pos)),
            // The choices are the game data's static locations, filled per listing by BotService; the hunts' macros and timings
            // live in Configs/Events/StaticEncounter.json and Configs/Events/PrimoEgg.json.
            new("Static Encounter",
                new EventArgumentOptions() { Name = "Static Encounter", RequiredParameters = ["PhaseName", "StaticEncounter"] },
                (nameof(GameCapabilities.HasStaticEncounter), c => c.HasStaticEncounter), OwnsEmulators: false,
                (s, args, pos) => s.StartStaticEncounterAsync(args, pos)),
            // A saved plan by name; its choices are the game's saved plans, filled per listing by BotController.
            new("Plan",
                new EventArgumentOptions() { Name = "Plan", RequiredParameters = ["HuntPlan"] },
                (nameof(GameCapabilities.HasHuntPlans), c => c.HasHuntPlans), OwnsEmulators: false,
                (s, args, pos) => s.StartPlanAsync(args, pos)),
            new("Resume",
                new EventArgumentOptions() { Name = "Resume" },
                null, OwnsEmulators: false, (s, args, pos) => s.ResumeAsync(args, pos)),
        ];

        public static EventRegistration Get(string name)
            => All.FirstOrDefault(e => e.Name == name) ?? throw new ArgumentException($"{name} does not exist.");

        // The Plan action offering these saved plan names, sorted. A copy, so the registry's own options are never touched.
        public static EventArgumentOptions PlanChoices(IEnumerable<string> names)
            => Get("Plan").Options with { Choices = new() { ["HuntPlan"] = [.. names.Order()] } };

        // The parameters of a single encounter. Also serves as the per-leg schema of a chain, so the
        // dashboard renders one set of fields per leg without a second definition to keep in sync.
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
    }
}
