using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Factories;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.Service
{
    public enum TargetType
    {
        PhaseTarget,
        ShinyTarget,
        NoTarget
    }

    public record BotMilestones(string GameFileName, IReadOnlyList<PickerMilestone> Milestones);

    public record EmulatorState(string Name, EventState EventState, GameFlavor GameFlavor, IReadOnlyList<string>? SpeedLines);

    public record PartySlotInfo(int Slot, string Name, int Level, int Hp, int MaxHp, bool IsShiny);

    public record EventArgumentOptions
    {
        public string Name { get; set; } = null!;
        public string[]? RequiredParameters { get; set; }
        public string[]? OptionalParameters { get; set; }
        public ConditionalParameters[] ConditionalParameters { get; set; } = [];
        // The dashboard renders one copy of this schema per leg.
        public EventArgumentOptions? LegParameters { get; set; }
        // The legs are offered only while this holds; null means always.
        public Condition? LegCondition { get; set; }
        // Only the ROMs that match are offered for GameName, and Start refuses any other. Null means every ROM.
        public GameFilter? GameFilter { get; set; }
        // Parameter name -> choice -> the reason it cannot be picked on this bot; null when nothing is disabled. Set
        // only on per-request copies, never on the registry's own options.
        public Dictionary<string, Dictionary<string, string>>? DisabledChoices { get; set; }
        // Parameter name -> the values it allows; null when the server offers no list. A list that changes per bot is
        // set only on per-request copies; a fixed list may sit in the registry.
        public Dictionary<string, string[]>? Choices { get; set; }
        // Mode value -> parameter name -> the values it allows under that Mode, in place of Choices' list; null when no
        // list depends on the Mode. A parameter a Mode does not name keeps Choices.
        public Dictionary<string, Dictionary<string, string[]>>? ModeChoices { get; set; }
    }

    public class GameFilter
    {
        public GameFlavor Flavor { get; set; }
        public bool TestedOnly { get; set; }

        public bool Matches(RomInfo rom)
            => rom.Flavor == Flavor && (!TestedOnly || rom.RevisionSupport == RevisionSupport.Tested);
    }

    public class ConditionalParameters
    {
        public Condition Condition { get; set; } = null!;
        public string Name { get; set; } = null!;
        public bool HideIfConditionNotMet { get; set; } = true;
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
        public string? Starter { get; set; }
        public int? Emulators { get; set; }
        // What this hunt's encounters are filed under; not GameName, which is the ROM to launch, shown as a picker.
        public string? RecordingName { get; set; }
        public string? StaticEncounter { get; set; }
        public string? HuntPlan { get; set; }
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
