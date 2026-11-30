using ShinyBotHunter.Games;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tests
{
    public class HeadbuttTreesTests
    {
        // The owner's HG-Headbutt save: visible ID 15613, secret ID 35374. The game's % 10 is on the full ID (digit 7),
        // read from the decomp; the visible half alone ends in 3.
        private const uint OwnersId = 35374u << 16 | 15613u;
        private const uint VisibleHalf = 15613;
        private const int Heracross = 214;

        private static Milestone Azalea()
            => MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"))[RomVersion.HeartGold].Single(m => m.Id == "74-headbutt");

        // Trees one tile each, at (i, 0), with an optional stand below each costing Cost.
        private static Milestone Hand(Slot[] slots, params (bool Secret, int? Cost)[] trees)
            => new([1], Modality.Headbutt, false, slots, trees.Select((t, i) => new HeadbuttTree(t.Secret, [[i, 0]],
                t.Cost is null ? null : new Anchor(1, i, 1, 0, 0), t.Cost is null ? Direction.None : Direction.Up, t.Cost ?? 0)).ToArray());

        private static Slot Slot(int species, SlotCondition condition) => new(0, species, 1, 1, 100, condition);

        [Fact]
        public void Kind_AzaleaTree2_NoneForTheFullId_RareForTheVisibleHalf()
        {
            Assert.Equal(2318286077u, OwnersId);
            Assert.Null(HeadbuttTrees.Kind(Azalea(), 2, OwnersId));
            Assert.Equal(SlotCondition.RareTree, HeadbuttTrees.Kind(Azalea(), 2, VisibleHalf));
        }

        [Fact]
        public void Kind_AzaleaTree0_CommonForTheOwnersFile()
        {
            Assert.Equal(SlotCondition.CommonTree, HeadbuttTrees.Kind(Azalea(), 0, OwnersId));
        }

        [Fact]
        public void Kind_SmallMaps_ReadTheirOwnTables()
        {
            var one = Hand([], (false, null));
            Assert.Equal(SlotCondition.RareTree, HeadbuttTrees.Kind(one, 0, 1));
            Assert.Equal(SlotCondition.CommonTree, HeadbuttTrees.Kind(one, 0, 10));

            var three = Hand([], (false, null), (false, null), (false, null));
            Assert.Equal(new SlotCondition?[] { SlotCondition.CommonTree, SlotCondition.RareTree, null }, Enumerable.Range(0, 3).Select(i => HeadbuttTrees.Kind(three, i, 0)));

            var four = Hand([], (false, null), (false, null), (false, null), (false, null));
            Assert.Equal(new SlotCondition?[] { SlotCondition.CommonTree, SlotCondition.RareTree, SlotCondition.RareTree, null },
                Enumerable.Range(0, 4).Select(i => HeadbuttTrees.Kind(four, i, 13)));
        }

        [Fact]
        public void Kind_SecretTree_IsSecretForEveryId()
        {
            var milestone = Hand([], (false, null), (false, null), (true, null));

            for (uint digit = 0; digit < 10; digit++)
            {
                Assert.Equal(SlotCondition.SecretTree, HeadbuttTrees.Kind(milestone, 2, digit));
            }
        }

        // Tree 0 of 74-headbutt has tiles (426, 465) and (427, 465); the owner's save headbutts it from (426, 464) facing Down.
        [Fact]
        public void Faced_AzaleaTree0_FromTheOwnersTile()
        {
            Assert.Equal(0, HeadbuttTrees.Faced(Azalea(), 74, 426, 464, Direction.Down));
            Assert.Equal(0, HeadbuttTrees.Faced(Azalea(), 74, 427, 464, Direction.Down));
        }

        // (425, 465) is in no tree's list: the hgss-headbutt-dead-tree tile.
        [Fact]
        public void Faced_DeadTreeTile_Null()
        {
            Assert.Null(HeadbuttTrees.Faced(Azalea(), 74, 425, 464, Direction.Down));
        }

        [Fact]
        public void Faced_OtherMap_Null()
        {
            Assert.Null(HeadbuttTrees.Faced(Azalea(), 73, 426, 464, Direction.Down));
        }

        [Fact]
        public void Faced_EachDirection_AndATreeWithNoStand()
        {
            var milestone = new Milestone([1], Modality.Headbutt, false, [], [new HeadbuttTree(false, [[5, 5]])]);

            Assert.Equal(0, HeadbuttTrees.Faced(milestone, 1, 5, 6, Direction.Up));
            Assert.Equal(0, HeadbuttTrees.Faced(milestone, 1, 5, 4, Direction.Down));
            Assert.Equal(0, HeadbuttTrees.Faced(milestone, 1, 6, 5, Direction.Left));
            Assert.Equal(0, HeadbuttTrees.Faced(milestone, 1, 4, 5, Direction.Right));
            Assert.Null(HeadbuttTrees.Faced(milestone, 1, 5, 6, Direction.Down));
        }

        [Fact]
        public void AnchorFor_AzaleaTown_15613_35374_WantsHeracross()
        {
            // Digit 7: trees 0, 3, 5, 8, 10 and 13 are common, the only table with Heracross; tree 3's stand is the cheapest (71).
            var anchor = HeadbuttTrees.AnchorFor(Azalea(), OwnersId, new HashSet<int> { Heracross });

            Assert.Equal(new MilestoneAnchor(new Anchor(74, 407, 456, 0, 0), Direction.Up), anchor);
        }

        [Fact]
        public void AnchorFor_AzaleaTown_VisibleHalfAlone_GivesAnotherTree()
        {
            // Digit 3: trees 0, 4, 5, 9, 10 and 14 are common; tree 14's stand is the cheapest (81).
            var anchor = HeadbuttTrees.AnchorFor(Azalea(), VisibleHalf, new HashSet<int> { Heracross });

            Assert.Equal(new MilestoneAnchor(new Anchor(74, 412, 476, 0, 0), Direction.Down), anchor);
        }

        [Fact]
        public void AnchorFor_AzaleaTown_NothingWanted_CheapestTreeThatGivesPokemon()
        {
            var azalea = Azalea();
            int[] none = [2, 7, 12];
            var cheapest = azalea.Trees.Where((t, i) => !none.Contains(i)).MinBy(t => t.Cost)!;

            var anchor = HeadbuttTrees.AnchorFor(azalea, OwnersId, new HashSet<int>());

            Assert.Equal(new MilestoneAnchor(cheapest.Anchor!, cheapest.Facing), anchor);
        }

        [Fact]
        public void AnchorFor_NoTreeOfTheWantedKind_Null()
        {
            // Two trees, digit 0: common then rare. Only the rare table holds species 2, and the rare tree has no stand.
            var milestone = Hand([Slot(1, SlotCondition.CommonTree), Slot(2, SlotCondition.RareTree)], (false, 5), (false, null));

            Assert.Null(HeadbuttTrees.AnchorFor(milestone, 0, new HashSet<int> { 2 }));
            Assert.Equal(new MilestoneAnchor(new Anchor(1, 0, 1, 0, 0), Direction.Up), HeadbuttTrees.AnchorFor(milestone, 0, new HashSet<int> { 1 }));
        }

        [Fact]
        public void AnchorFor_CheapestOfTheWantedKind_FirstAtEqualCost()
        {
            // Five trees, digit 4 (common, common, rare, rare, none): the commons cost 9 and 7, the rares 3 and 3, the none 1.
            var milestone = Hand([Slot(1, SlotCondition.CommonTree), Slot(2, SlotCondition.RareTree)],
                (false, 9), (false, 7), (false, 3), (false, 3), (false, 1));

            Assert.Equal(1, HeadbuttTrees.AnchorFor(milestone, 4, new HashSet<int> { 1 })!.Anchor.X);
            Assert.Equal(2, HeadbuttTrees.AnchorFor(milestone, 4, new HashSet<int>())!.Anchor.X);
        }

        // E-9: every tree with a stand, its kind for the owner's ID, and Heracross's trees (the common ones) first, cheapest first.
        [Fact]
        public void Options_AzaleaTown_OwnersId()
        {
            var azalea = Azalea();
            int[] common = [0, 3, 5, 8, 10, 13];

            var options = HeadbuttTrees.Options(azalea, OwnersId, new HashSet<int> { Heracross });

            Assert.Equal(Enumerable.Range(0, azalea.Trees.Length).Where(i => azalea.Trees[i].Anchor is not null).ToHashSet(), options.Select(o => o.Tree).ToHashSet());
            Assert.All(options, o => Assert.Equal(HeadbuttTrees.Kind(azalea, o.Tree, OwnersId), o.Kind));
            Assert.All(options, o => Assert.Equal((azalea.Trees[o.Tree].Anchor, azalea.Trees[o.Tree].Facing), (o.Stand, o.Facing)));
            Assert.Equal(common.Where(i => azalea.Trees[i].Anchor is not null).OrderBy(i => azalea.Trees[i].Cost).ThenBy(i => i),
                options.TakeWhile(o => o.Useful).Select(o => o.Tree));
            Assert.Equal(3, options[0].Tree);
            Assert.All(options.SkipWhile(o => o.Useful), o => Assert.False(o.Useful));
            Assert.All(options.Where(o => o.Kind == SlotCondition.CommonTree), o => Assert.Contains(Heracross, o.Species));
        }

        [Fact]
        public void Options_NothingShort_AllUseless()
        {
            var milestone = Hand([Slot(1, SlotCondition.CommonTree), Slot(2, SlotCondition.RareTree)], (false, 9), (false, 3));

            var options = HeadbuttTrees.Options(milestone, 0, new HashSet<int>());

            Assert.Equal([1, 0], options.Select(o => o.Tree));
            Assert.All(options, o => Assert.False(o.Useful));
        }

        // Three trees, digit 0: common, rare, none. A tree that gives nothing is listed, with no species, and a tree with no
        // stand is not.
        [Fact]
        public void Options_KindNone_EmptySpecies()
        {
            var milestone = Hand([Slot(1, SlotCondition.CommonTree), Slot(1, SlotCondition.CommonTree), Slot(2, SlotCondition.RareTree)],
                (false, 1), (false, null), (false, 2));

            var options = HeadbuttTrees.Options(milestone, 0, new HashSet<int> { 1 });

            Assert.Equal([0, 2], options.Select(o => o.Tree));
            Assert.Equal(SlotCondition.CommonTree, options[0].Kind);
            Assert.Equal([1], options[0].Species);
            Assert.True(options[0].Useful);
            Assert.Null(options[1].Kind);
            Assert.Empty(options[1].Species);
            Assert.False(options[1].Useful);
        }
    }
}
