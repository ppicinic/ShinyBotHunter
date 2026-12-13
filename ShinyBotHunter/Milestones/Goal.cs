using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.Games;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Milestones
{
    // A wanted species in any form (FormCode null) or in one form, at Amount; an amount of 0 is a row that is never a target.
    public record GoalEntry(int Species, string? FormCode, int Amount)
    {
        [BsonIgnore]
        public string Key => FormCode ?? CacheLoadRequest.SpeciesKey(Species);
    }

    // A list entry on the PhaseInfo, not a dictionary key, because a game file name can hold a "." and a key would be a Mongo field name.
    public record TreeChoice(string GameFile, int Tree);

    // Facing is the one the player had when it was set; None keeps the facing the bot has at Start.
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
                : set ?? (generated?.Anchor is { } anchor ? new MilestoneAnchor(anchor, Direction.None) : null);
    }
}
