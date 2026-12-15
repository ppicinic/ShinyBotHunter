using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.Dashboard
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
}
