using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Factories;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.Service
{
    public enum TargetType
    {
        PhaseTarget,
        ShinyTarget,
        NoTarget
    }

    // The bot's milestone picker, with its game file's name.
    public record BotMilestones(string GameFileName, IReadOnlyList<PickerMilestone> Milestones);

    public record EmulatorState(string Name, EventState EventState, GameFlavor GameFlavor, IReadOnlyList<string>? SpeedLines);

    /// <summary>One occupied party slot, as offered to the dashboard for picking a switch-train battler.</summary>
    public record PartySlotInfo(int Slot, string Name, int Level, int Hp, int MaxHp, bool IsShiny);

    public record EventArgumentOptions
    {
        public string Name { get; set; } = null!;
        public string[]? RequiredParameters { get; set; }
        public string[]? OptionalParameters { get; set; }
        public ConditionalParameters[] ConditionalParameters { get; set; } = [];
        // Set on actions that take a list of legs instead of a single set of parameters. The
        // dashboard renders one copy of this schema per leg.
        public EventArgumentOptions? LegParameters { get; set; }
        // When set, the legs are only offered while this holds -- an action whose modes do not all
        // take a list. Null means always, which is every action that existed before modes.
        public Condition? LegCondition { get; set; }
        // When set, only the ROMs that match are offered for GameName, and Start refuses any other.
        // Null means every ROM.
        public GameFilter? GameFilter { get; set; }
        // Parameter name -> choice -> the reason it cannot be picked on this bot. Null when nothing
        // is disabled. Set only on per-request copies, never on the registry's own options.
        public Dictionary<string, Dictionary<string, string>>? DisabledChoices { get; set; }
        // Parameter name -> the values it allows. Null when the server offers no list. A list that
        // changes per bot is set only on per-request copies; a fixed list may sit in the registry.
        public Dictionary<string, string[]>? Choices { get; set; }
        // Mode value -> parameter name -> the values it allows under that Mode, in place of Choices'
        // list. Null when no list depends on the Mode; a parameter a Mode does not name keeps Choices.
        public Dictionary<string, Dictionary<string, string[]>>? ModeChoices { get; set; }
    }

    public class GameFilter
    {
        public GameFlavor Flavor { get; set; }
        /// <summary>Only the revision the flavor is tested on (<see cref="RevisionSupport.Tested"/>).</summary>
        public bool TestedOnly { get; set; }

        public bool Matches(RomInfo rom)
            => rom.Flavor == Flavor && (!TestedOnly || rom.RevisionSupport == RevisionSupport.Tested);
    }

    public class ConditionalParameters
    {
        public Condition Condition { get; set; } = null!;
        public string Name { get; set; } = null!;
        public bool HideIfConditionNotMet { get; set; } = true;
        /// <summary>Must be filled before the action can start, while its condition holds.</summary>
        public bool Required { get; set; }
    }

    public class Condition
    {
        public ConditionType ConditionType { get; set; }
        public string Name { get; set; } = null!;
        public string Value { get; set; } = null!;
    }

    public enum ConditionType
    {
        Eq,
        Neq
    }

    /// <summary>Parameters of one encounter leg. A chained action posts a list of these.</summary>
    public class NewEventLegArguments
    {
        public string? PhaseName { get; set; }
        public string? TargetType { get; set; }
        public EncounterType? EncounterType { get; set; }
        public int? yRange { get; set; }
        public int? xRange { get; set; }
        public TrainType? TrainType { get; set; }
        public int? TargetLevel { get; set; }
        public int? SwitchSlot { get; set; }
        public bool? Pickup { get; set; }

        // Starter-hunt queue entries. Each entry picks its own ROM and label, the way chained
        // encounter legs each pick their own phase.
        public string? GameName { get; set; }
        public string? Starter { get; set; }
        public string? RecordingName { get; set; }
        public bool? RequireFemale { get; set; }
        // Diamond, Pearl and Platinum entries only: the names their save is made with.
        public string? TrainerName { get; set; }
        public string? TrainerGender { get; set; }
        public string? RivalName { get; set; }
    }

    // Also a plan step's stored body: a property deleted later must not make every stored plan unreadable.
    [BsonIgnoreExtraElements]
    public class NewEventArguments
    {
        public string EventName { get; set; } = "";
        /// <summary>Which hunt an action that covers several game flavors should run.</summary>
        public string? Mode { get; set; }
        public string? GameName { get; set; }
        public string? PhaseName { get; set; }
        public string? TargetType { get; set; }
        public bool? SoundOn { get; set; }
        public EncounterType? EncounterType { get; set; }
        public int? yRange { get; set; }
        public int? xRange { get; set; }
        public TrainType? TrainType { get; set; }
        public int? TargetLevel { get; set; }
        public int? SwitchSlot { get; set; }
        public bool? Pickup { get; set; }
        /// <summary>Which starter to take, for the shiny starter hunt.</summary>
        public string? Starter { get; set; }
        /// <summary>How many emulators the shiny starter hunt should run at once.</summary>
        public int? Emulators { get; set; }
        /// <summary>
        /// What to file this hunt's encounters under. Deliberately not GameName, which already means
        /// which ROM to launch and renders as a ROM picker.
        /// </summary>
        public string? RecordingName { get; set; }
        public string? StaticEncounter { get; set; }
        /// <summary>The saved plan's name, the Plan action's one parameter.</summary>
        public string? HuntPlan { get; set; }
        // Only used by chained actions. The flat fields above stay in place for single encounters.
        public List<NewEventLegArguments>? Legs { get; set; }

        public NewEventLegArguments ToLeg()
        {
            return new NewEventLegArguments()
            {
                PhaseName = PhaseName,
                TargetType = TargetType,
                EncounterType = EncounterType,
                yRange = yRange,
                xRange = xRange,
                TrainType = TrainType,
                TargetLevel = TargetLevel,
                SwitchSlot = SwitchSlot,
                Pickup = Pickup,
            };
        }
    }
}
