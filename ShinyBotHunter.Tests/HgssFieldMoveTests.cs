using ShinyBotHunter.Games.Hgss;

namespace ShinyBotHunter.Tests
{
    // The tree and the tiles are Route 35's in docs/research/phone-stones.md, "The Cut tree, read from memory".
    public class HgssFieldMoveTests
    {
        private static readonly HgssPointerService Table = new();
        private static readonly (int X, int Y) Tree = (380, 265);

        private const uint FieldSystem = 0x02300000;
        private const uint SaveData = 0x02310000;
        private const uint ObjectManager = 0x02320000;
        private const uint ObjectArray = 0x02330000;
        private const int ObjectCapacity = 64;

        private static FakeMemoryClient MapMemory()
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place((uint)(FieldSystem + Table.SaveDataOffset), BitConverter.GetBytes(SaveData));
            memory.Place((uint)(FieldSystem + Table.MapObjectManagerOffset), BitConverter.GetBytes(ObjectManager));
            memory.Place((uint)(ObjectManager + Table.MapObjectCapacityOffset), BitConverter.GetBytes(ObjectCapacity));
            memory.Place((uint)(ObjectManager + Table.MapObjectArrayOffset), BitConverter.GetBytes(ObjectArray));
            return memory;
        }

        private static void PlaceObject(FakeMemoryClient memory, int entry, bool active, int script, int x, int y)
        {
            uint at = (uint)(ObjectArray + entry * Table.MapObjectSize);
            memory.Place((uint)(at + Table.MapObjectFlagsOffset), BitConverter.GetBytes(active ? 1u : 0u));
            memory.Place((uint)(at + Table.MapObjectScriptOffset), BitConverter.GetBytes(script));
            memory.Place((uint)(at + Table.MapObjectXOffset), BitConverter.GetBytes(x));
            memory.Place((uint)(at + Table.MapObjectYOffset), BitConverter.GetBytes(y));
        }

        private static HgssSession SessionOver(FakeMemoryClient memory)
            => new(new FakeBot(Task.CompletedTask) { ChainBlocks = blocks => memory.ReadChainBlocksAsync(blocks).Result });

        [Theory]
        [InlineData(3, true, 10000, 380, 265, true)]
        [InlineData(63, true, 10000, 380, 265, true)]
        [InlineData(3, false, 10000, 380, 265, false)]
        [InlineData(3, true, 1, 380, 265, false)]
        [InlineData(3, true, 10000, 380, 264, false)]
        [InlineData(3, true, 10000, 381, 265, false)]
        public async Task CutTreeStands_OnlyForAnActiveObjectWithTheCutScriptOnTheTile(int entry, bool active, int script, int x, int y, bool stands)
        {
            FakeMemoryClient memory = MapMemory();
            PlaceObject(memory, entry, active, script, x, y);

            Assert.Equal(stands, await SessionOver(memory).CutTreeStandsAsync(Tree.X, Tree.Y, CancellationToken.None));
        }

        [Fact]
        public async Task CutTreeStands_RequestStaysInsideApiHawksLimits()
        {
            FakeMemoryClient memory = MapMemory();

            await SessionOver(memory).CutTreeStandsAsync(Tree.X, Tree.Y, CancellationToken.None);

            Assert.All(memory.ChainReads, r => Assert.InRange(r.Blocks.Count, 1, 16));
            Assert.All(memory.ChainReads.SelectMany(r => r.Blocks), b => Assert.InRange(b.Length, 1, 0x1000));
            Assert.Equal(ObjectCapacity * Table.MapObjectSize, memory.ChainReads[^1].Blocks.Sum(b => b.Length));
        }

        [Theory]
        [InlineData(0x02, true)]
        [InlineData(0x0F, true)]
        [InlineData(0x00, false)]
        [InlineData(0x0D, false)]
        public async Task HasHiveBadge_ReadsBitOne(byte badges, bool has)
        {
            FakeMemoryClient memory = MapMemory();
            memory.Place((uint)(SaveData + Table.JohtoBadgesOffset), [badges]);

            Assert.Equal(has, await SessionOver(memory).HasHiveBadgeAsync(CancellationToken.None));
        }

        [Fact]
        public async Task UnreadableChain_ThrowsNamingTheStatus()
        {
            HgssSession session = SessionOver(new FakeMemoryClient());

            var badge = await Assert.ThrowsAsync<InvalidOperationException>(() => session.HasHiveBadgeAsync(CancellationToken.None));
            var tree = await Assert.ThrowsAsync<InvalidOperationException>(() => session.CutTreeStandsAsync(Tree.X, Tree.Y, CancellationToken.None));

            Assert.Equal("The Johto badges did not read: NullPointer at hop 0.", badge.Message);
            Assert.Equal("The map objects' capacity did not read: NullPointer at hop 0.", tree.Message);
        }
    }
}
