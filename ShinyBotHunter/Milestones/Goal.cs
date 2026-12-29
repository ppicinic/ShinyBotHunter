using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;

namespace ShinyBotHunter.Milestones
{
    // A species in any form (FormCode null) or in one form, at Amount; an amount of 0 is never a target.
    public record GoalEntry(int Species, string? FormCode, int Amount)
    {
        [BsonIgnore]
        public string Key => FormCode ?? CacheLoadRequest.SpeciesKey(Species);
    }

    // A list entry, not a dictionary key: a game file name can hold a "." and a key would be a Mongo field name.
    public record TreeChoice(string GameFile, int Tree);

    // Facing is the player's when it was set, or a generated rod stand's toward its water; None keeps the bot's at Start.
    public record MilestoneAnchor(Anchor Anchor, Direction Facing)
    {
        public static MilestoneAnchor? For(MilestoneAnchor? set, TreeChoice? chosen, Milestone? generated)
            => generated is { Static: { } s }
                ? new MilestoneAnchor(s.Anchor, s.Facing)
                : generated is { Modality: Modality.Headbutt }
                ? chosen is { } c
                    ? HeadbuttTrees.HasStand(generated, c.Tree)
                        ? HeadbuttTrees.Stand(generated, c.Tree)
                        : throw new InvalidOperationException($"{generated.Name}: tree {c.Tree + 1} chosen for {c.GameFile} has no stand; choose another in the Milestone Editor.")
                    : null
                : set ?? (generated?.Anchor is { } anchor ? new MilestoneAnchor(anchor, generated.Facing ?? Direction.None) : null);
    }
}
