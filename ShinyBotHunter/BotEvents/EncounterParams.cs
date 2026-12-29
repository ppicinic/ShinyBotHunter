using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.BotEvents
{
    public enum EncounterType
    {
        Spin,
        Run,
        Headbutt,
        FishOldRod,
        FishGoodRod,
        FishSuperRod
    }
    // TreeKind and TreeLocation: the kind of the headbutt tree a Headbutt Start hunts and its location's id, set on a
    // wild Start's or plan step's leg; both null for a tree that gives nothing and on every other leg.
    public record EncounterParams(EncounterType type, int yRange = 0, int xRange = 0, SlotCondition? TreeKind = null, string? TreeLocation = null)
    {
        public static Modality? RodOf(EncounterType type) => type switch
        {
            EncounterType.FishOldRod => Modality.OldRod,
            EncounterType.FishGoodRod => Modality.GoodRod,
            EncounterType.FishSuperRod => Modality.SuperRod,
            _ => null,
        };
    }
}
