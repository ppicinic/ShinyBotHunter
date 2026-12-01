using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Games;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Milestones
{
    // One entry of the bot control's milestone picker: a saved milestone, with its location's modality on this file's version, or
    // null with no location. Anchor is where its hunt starts on this file (MilestoneAnchor.For), null when hunted where the bot
    // stands; AnchorSet is true when that is the anchor set on the milestone, or at a headbutt location the tree chosen for this
    // file. Tree is the index of the tree chosen for this file at a headbutt location, null elsewhere and when none is chosen
    // (E-12, E-13). A chosen tree with no stand is listed with no anchor, its Tree and AnchorSet true, so one stale choice fails
    // only its Start. Choice is the Static Encounter drop-down's choice at a static location, null elsewhere (FR-13).
    public record PickerMilestone(string Name, Modality? Modality, bool Huntable, bool Complete, Anchor? Anchor, bool AnchorSet, int? Tree, string? Choice);

    public static class MilestonePicker
    {
        // FR-15: the saved milestones ticked for the file, or for no file, that are not archived, in natural name order.
        public static List<PickerMilestone> List(IEnumerable<PhaseInfo> phases, IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones,
            RomVersion? version, string gameFileName, IReadOnlyList<CaughtPokemon> caught)
        {
            var fileCaught = caught.Where(c => c.GameFileName == gameFileName).ToList();
            return phases.Where(p => !p.Archived && (p.GameFiles.Count == 0 || p.GameFiles.Contains(gameFileName)))
                .Select(p => Entry(p, milestones, version, gameFileName, fileCaught))
                .OrderBy(e => e.Name, Natural)
                .ToList();
        }

        private static PickerMilestone Entry(PhaseInfo phase, IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones, RomVersion? version,
            string gameFileName, List<CaughtPokemon> fileCaught)
        {
            Milestone? located = PhaseTarget.FindMilestone(milestones, version, phase.Location);
            var rows = MilestoneRows.Counted(phase, milestones, version);
            TreeChoice? chosen = phase.Trees?.FirstOrDefault(t => t.GameFile == gameFileName);
            bool headbutt = located is { Modality: Modality.Headbutt };
            MilestoneAnchor? anchor = headbutt && chosen is { } c && !HeadbuttTrees.HasStand(located!, c.Tree)
                ? null
                : MilestoneAnchor.For(phase.Anchor, chosen, located);
            int? tree = headbutt ? chosen?.Tree : null;
            return new(phase.Name, located?.Modality, located?.Huntable ?? true, OrchestratorEvent.IsPhaseComplete(rows, fileCaught),
                anchor?.Anchor, headbutt ? chosen is not null : anchor is not null && ReferenceEquals(anchor, phase.Anchor), tree, located?.Static?.Choice);
        }

        private static readonly NaturalComparer Natural = new();

        // Digit runs compare as numbers, so "1-4" comes before "1-10"; other characters compare ignoring case.
        private sealed class NaturalComparer : IComparer<string?>
        {
            public int Compare(string? a, string? b)
            {
                if (a is null || b is null)
                {
                    return (a is null).CompareTo(b is null);
                }
                int i = 0, j = 0;
                while (i < a.Length && j < b.Length)
                {
                    if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
                    {
                        int startA = i, startB = j;
                        while (i < a.Length && char.IsAsciiDigit(a[i])) i++;
                        while (j < b.Length && char.IsAsciiDigit(b[j])) j++;
                        string numberA = a[startA..i].TrimStart('0'), numberB = b[startB..j].TrimStart('0');
                        int byNumber = numberA.Length != numberB.Length ? numberA.Length.CompareTo(numberB.Length) : string.CompareOrdinal(numberA, numberB);
                        if (byNumber != 0) return byNumber;
                    }
                    else
                    {
                        int byChar = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                        if (byChar != 0) return byChar;
                        i++;
                        j++;
                    }
                }
                int byRest = (a.Length - i).CompareTo(b.Length - j);
                return byRest != 0 ? byRest : string.CompareOrdinal(a, b);
            }
        }
    }
}
