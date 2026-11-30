using ShinyBotHunter.Games;

namespace ShinyBotHunter.Milestones
{
    // Which table an HGSS headbutt tree gives (FR-21), and which tree the bot faces (E-13). The rule is the game's
    // (src/field/headbutt.c at 8946577): a regular tree's kind is a lookup on the trainer ID's last digit, trainerId % 10
    // on the full 32-bit ID (profile->id, visible half in the low 16 bits), and the tree's position in its map's list.
    // That reading is from the source, not observed on the emulator.
    // One row of the Milestone Editor's tree list (E-9): the tree's index in its location's list, its kind on the file, the species
    // that kind gives, its stand, and whether it holds a species the milestone still wants on the file.
    public record TreeOption(int Tree, SlotCondition? Kind, int[] Species, Anchor Stand, Direction Facing, bool Useful);

    public static class HeadbuttTrees
    {
        private static readonly SlotCondition? C = SlotCondition.CommonTree, R = SlotCondition.RareTree, N = null;

        // sRareTreeLUT_1 to sRareTreeLUT_5Plus, headbutt.c lines 35 to 100, by digit then tree; TREETYPE_NONE is null.
        // _1 has 12 rows; a digit reaches only the first 10.
        private static readonly SlotCondition?[][][] Tables =
        [
            [[C], [R], [C], [R], [C], [R], [C], [R], [C], [R], [C], [C]],
            [[C, R], [R, C], [C, R], [R, C], [C, R], [R, C], [C, R], [R, C], [C, R], [R, C]],
            [[C, R, N], [C, N, R], [R, C, N], [R, N, C], [N, C, R], [N, R, C], [C, R, N], [C, N, R], [R, C, N], [R, N, C]],
            [[N, C, C, R], [R, N, C, C], [R, R, N, C], [C, R, R, N], [C, C, R, R], [N, C, R, C], [R, N, C, R], [C, R, N, C], [R, C, R, N], [C, R, C, R]],
            [[N, C, C, R, R], [R, N, C, C, R], [R, R, N, C, C], [C, R, R, N, C], [C, C, R, R, N], [N, C, R, C, R], [R, N, C, R, C], [C, R, N, C, R], [R, C, R, N, C], [C, R, C, R, N]],
        ];

        // E-13: the index of the first tree in list order with the tile one step ahead in its Tiles, stand or no stand; null on a
        // map that is not the milestone's or when no tree has that tile. Tiles are the player's own global X and Y.
        internal static int? Faced(Milestone milestone, int map, int x, int y, Direction facing)
        {
            if (!milestone.Maps.Contains(map))
            {
                return null;
            }
            (int X, int Y) ahead = facing switch
            {
                Direction.Up => (x, y - 1),
                Direction.Down => (x, y + 1),
                Direction.Left => (x - 1, y),
                _ => (x + 1, y),
            };
            int index = Array.FindIndex(milestone.Trees, t => t.Tiles.Any(tile => tile[0] == ahead.X && tile[1] == ahead.Y));
            return index < 0 ? null : index;
        }

        // The file's tree: among the trees with a stand whose kind holds a wanted species, or with nothing wanted gives any
        // Pokémon, the cheapest to a Pokémon Center, the first in list order at equal cost. Null when there is none.
        public static MilestoneAnchor? AnchorFor(Milestone milestone, uint trainerId, IReadOnlySet<int> wantedSpecies)
            => Choose(milestone, trainerId, wantedSpecies) is { } tree ? Stand(milestone, tree) : null;

        // The index of AnchorFor's tree. Only wanted species the milestone's slots have choose it, so hand-added ones alone leave
        // the cheapest tree.
        internal static int? Choose(Milestone milestone, uint trainerId, IReadOnlySet<int> wantedSpecies)
        {
            var wanted = wantedSpecies.Where(s => milestone.Slots.Any(x => x.Species == s)).ToHashSet();
            var kinds = milestone.Slots.Where(s => wanted.Count == 0 || wanted.Contains(s.Species)).Select(s => s.Condition).ToHashSet();
            return Enumerable.Range(0, milestone.Trees.Length)
                .Where(i => milestone.Trees[i].Anchor is not null && Kind(milestone, i, trainerId) is { } kind && kinds.Contains(kind))
                .Select(i => (int?)i)
                .MinBy(i => milestone.Trees[i!.Value].Cost);
        }

        // Whether the index is a tree of the list with a stand; a stored choice can lose its stand when the data is regenerated.
        internal static bool HasStand(Milestone milestone, int tree) => milestone.Trees.ElementAtOrDefault(tree)?.Anchor is not null;

        // The stand of a tree that has one.
        internal static MilestoneAnchor Stand(Milestone milestone, int tree) => new(milestone.Trees[tree].Anchor!, milestone.Trees[tree].Facing);

        // E-9: every tree with a stand, with its kind for this ID and the distinct species of that kind's slots (none for a tree
        // that gives nothing); useful when one of them is still wanted. Useful first, then the cheapest, then in list order.
        internal static List<TreeOption> Options(Milestone milestone, uint trainerId, IReadOnlySet<int> wantedSpecies)
            => Enumerable.Range(0, milestone.Trees.Length)
                .Where(i => milestone.Trees[i].Anchor is not null)
                .Select(i =>
                {
                    SlotCondition? kind = Kind(milestone, i, trainerId);
                    int[] species = kind is null ? [] : milestone.Slots.Where(s => s.Condition == kind).Select(s => s.Species).Distinct().ToArray();
                    return new TreeOption(i, kind, species, milestone.Trees[i].Anchor!, milestone.Trees[i].Facing, species.Any(wantedSpecies.Contains));
                })
                .OrderByDescending(o => o.Useful).ThenBy(o => milestone.Trees[o.Tree].Cost).ThenBy(o => o.Tree)
                .ToList();

        // Headbutt_GetTreeType_Regular: with five or more regular trees the column is the index mod 5, otherwise the
        // table of that many trees. Secret trees come after the regular ones in the list.
        internal static SlotCondition? Kind(Milestone milestone, int index, uint trainerId)
        {
            if (milestone.Trees[index].Secret)
            {
                return SlotCondition.SecretTree;
            }
            int regular = milestone.Trees.Count(t => !t.Secret);
            var row = Tables[Math.Min(regular, 5) - 1][trainerId % 10];
            return row[regular >= 5 ? index % 5 : index];
        }
    }
}
