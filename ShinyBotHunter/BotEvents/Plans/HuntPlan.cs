using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.BotEvents.Plans
{
    // One rule of a plan: at these times of day and weekdays (an empty list matches any), run this action's body.
    public record PlanStep(List<SlotCondition> Times, List<DayOfWeek> Weekdays, NewEventArguments Arguments);

    [BsonIgnoreExtraElements]
    public record Plan(GameFlavor Game, string Name, List<PlanStep> Rules, NewEventArguments Default, bool EndWhenComplete)
    {
        // Not a registry entry, so Bot Control never lists it.
        public const string Wait = "Wait";

        public static readonly string[] StepActions = ["Wild Encounter", "Static Encounter", Wait];

        public static string EventName(string plan) => "Plan " + plan;

        public NewEventArguments? Pick(DayOfWeek weekday, int hour, IReadOnlySet<NewEventArguments> done)
        {
            var time = MilestoneRows.TimeOfDay(hour);
            return Rules.FirstOrDefault(r => (r.Times.Count == 0 || r.Times.Contains(time)) && (r.Weekdays.Count == 0 || r.Weekdays.Contains(weekday))
                && !done.Contains(r.Arguments))?.Arguments ?? (done.Contains(Default) ? null : Default);
        }
    }
}
