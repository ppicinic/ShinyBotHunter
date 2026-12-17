using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Milestones
{
    // The game's rule (src/field/headbutt.c at 8946577, from the source, not observed): a regular tree's kind is
    // a lookup on trainerId % 10 of the full 32-bit ID (profile->id) and the tree's position in its map's list.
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

        // Tiles are the player's own global X and Y.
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

        // A stored choice can lose its stand when the data is regenerated.
        internal static bool HasStand(Milestone milestone, int tree) => milestone.Trees.ElementAtOrDefault(tree)?.Anchor is not null;

        // The location is read on the game's first version, as SetAnchorAsync reads its modality.
        internal static string? TreeError(string name, string? location, IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones, int tree)
        {
            if (location is null || milestones is null
                || PhaseInfoService.At(milestones, location).Values.FirstOrDefault() is not { Modality: Modality.Headbutt } generated)
            {
                return $"{name} is not at a headbutt location.";
            }
            if (!HasStand(generated, tree))
            {
                return $"{generated.Name}: tree {tree + 1} has no stand.";
            }
            return null;
        }

        internal static MilestoneAnchor Stand(Milestone milestone, int tree) => new(milestone.Trees[tree].Anchor!, milestone.Trees[tree].Facing);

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

        // Headbutt_GetTreeType_Regular. Secret trees come after the regular ones in the list.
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

        internal const string TrainerIdUnreadable = "The trainer ID could not be read; list the trees once the game is in the field.";

        internal static string NoTreeFaced(string milestone, string gameFile)
            => $"{milestone}: no tree is chosen for {gameFile} and the bot is not facing one of its trees; choose a tree in the Milestone Editor or stand facing one.";

        internal static string PlanStepNeedsTree(string milestone, string gameFile)
            => $"{milestone}: no tree is chosen for {gameFile}, and a plan walks between its steps; choose a tree in the Milestone Editor.";

        internal static (bool Compared, string? Refusal) CrossCheckTrainerId(uint trainerId, PokemonState party)
        {
            var own = party.PartyPokemon.Take(party.PartySize).Select(p => p!.OTId).Where(ot => (ushort)ot == (ushort)trainerId).ToList();
            uint? differing = own.Where(ot => ot != trainerId).Select(ot => (uint?)ot).FirstOrDefault();
            return (own.Count > 0, differing is { } ot
                ? $"The trainer ID read as {trainerId}, but a party Pokémon with the visible ID {(ushort)trainerId} has the full ID {ot}; no headbutt tree can be chosen until the read is fixed."
                : null);
        }
    }
}
