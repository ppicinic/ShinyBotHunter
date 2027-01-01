using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.Games;

namespace ShinyBotHunter.BotEvents
{
    public sealed record HuntStart(NewEventArguments Args, IBot? Bot, int Position, IReadOnlyCollection<string?> Slots, Action<GameProfile> RequireCapability, IServiceProvider Provider, Func<Task> Refresh, ILogger Logger);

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
        public bool? CatchShinies { get; set; }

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
        public bool? CatchShinies { get; set; }
        public string? Starter { get; set; }
        public int? Emulators { get; set; }
        // What this hunt's encounters are filed under; not GameName, which is the ROM to launch, shown as a picker.
        public string? RecordingName { get; set; }
        public string? StaticEncounter { get; set; }
        public string? HuntPlan { get; set; }
        public int? LeafStones { get; set; }
        public int? FireStones { get; set; }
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
                CatchShinies = CatchShinies,
            };
        }
    }
}
