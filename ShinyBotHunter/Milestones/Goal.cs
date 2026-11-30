using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.Games;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Milestones
{
    // A wanted species in any form (FormCode null) or in one form, at Amount; an amount of 0 is a row that is never a target.
    public record GoalEntry(int Species, string? FormCode, int Amount)
    {
        // The count cache's key: the form code, or the species key for any form.
        [BsonIgnore]
        public string Key => FormCode ?? CacheLoadRequest.SpeciesKey(Species);
    }

    // E-10: the headbutt tree picked for one game file, by its index in the location's tree list; a list entry on the PhaseInfo,
    // not a dictionary key, because a game file name can hold a "." and a key would be a Mongo field name.
    public record TreeChoice(string GameFile, int Tree);

    // A saved milestone's own anchor (E-1), stored on its PhaseInfo, or a generated spot or headbutt stand. Facing is the one the
    // player had when it was set; None keeps the facing the bot has at Start.
    public record MilestoneAnchor(Anchor Anchor, Direction Facing)
    {
        // E-5, FR-21 and FR-23: at a headbutt location, the stand of the tree chosen for the file even when its species are no
        // longer wanted (E-11), else with the trainer ID the file's tree for the species still wanted, and a set anchor is not used
        // there (E-9); elsewhere the milestone's set anchor, else the generated spot with the facing the bot has; else null, which
        // is hunted where the bot stands. A chosen tree left without a stand by a data change is refused, never replaced.
        public static MilestoneAnchor? For(MilestoneAnchor? set, TreeChoice? chosen, Milestone? generated, uint? trainerId, IEnumerable<int> wanted)
            => generated is { Modality: Modality.Headbutt }
                ? chosen is { } c
                    ? generated.Trees.ElementAtOrDefault(c.Tree)?.Anchor is null
                        ? throw new InvalidOperationException($"{generated.Name}: tree {c.Tree + 1} chosen for {c.GameFile} has no stand; choose another in the Milestone Editor.")
                        : HeadbuttTrees.Stand(generated, c.Tree)
                    : trainerId is { } id ? HeadbuttTrees.AnchorFor(generated, id, wanted.ToHashSet()) : null
                : set ?? (generated?.Anchor is { } anchor ? new MilestoneAnchor(anchor, Direction.None) : null);
    }
}
