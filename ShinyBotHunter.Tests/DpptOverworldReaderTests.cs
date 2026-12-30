using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Tests
{
    public class DpptOverworldReaderTests
    {
        // The statics of Diamond and Pearl, then where each struct sits in these tests; any in-range values work.
        private const uint AnchorStatic = 0x02106FAC;
        private const uint FieldSystemStatic = 0x021C5A08;
        private const uint TopApp = 0x02260340;
        private const uint Fs = 0x02100000;
        private const uint Avatar = 0x02110000;
        private const uint MapObject = 0x02120000;
        private const uint Slots = 0x02130000;
        private const uint App = 0x02140000;
        private const uint Setup = 0x02150000;
        private const uint Party = 0x02160000;
        private const uint AppWork = 0x02170000;
        private const uint BattleContext = 0x02180000;

        [Theory]
        [InlineData(342, -1, 149, 844)]
        [InlineData(420, 0, 8, 6)]
        public async Task MapAndTile_ReadFromTheLocationBlock(int map, int warp, int x, int z)
        {
            FakeMemoryClient memory = new();
            memory.Place(AnchorStatic, BitConverter.GetBytes(TopApp));
            memory.Place(TopApp + 0xE44C, BitConverter.GetBytes(map));
            memory.Place(TopApp + 0xE450, BitConverter.GetBytes(warp));
            memory.Place(TopApp + 0xE454, BitConverter.GetBytes(x));
            memory.Place(TopApp + 0xE458, BitConverter.GetBytes(z));
            DpptOverworldReader reader = new(memory, DpptPointerService.Dp);

            ushort mapId = await reader.GetMapIdAsync(CancellationToken.None);
            (short X, short Y) tile = await reader.GetPositionAsync(CancellationToken.None);

            Assert.Equal(map, mapId);
            Assert.Equal(((short)x, (short)z), tile);
        }

        [Theory]
        [InlineData(0, Direction.Up)]
        [InlineData(1, Direction.Down)]
        [InlineData(2, Direction.Left)]
        [InlineData(3, Direction.Right)]
        public async Task Facing_IsReadFromThePlayersMapObject(int value, Direction expected)
        {
            FakeMemoryClient memory = new();
            memory.Place(FieldSystemStatic, BitConverter.GetBytes(Fs));
            memory.Place(Fs + 0x38, BitConverter.GetBytes(Avatar));
            memory.Place(Avatar + 0x2C, BitConverter.GetBytes(MapObject));
            memory.Place(MapObject + 0x28, BitConverter.GetBytes(value));
            DpptOverworldReader reader = new(memory, DpptPointerService.Dp);

            Direction facing = await reader.GetFacingAsync(CancellationToken.None);

            Assert.Equal(expected, facing);
        }

        [Fact]
        public async Task BattleHops_ReachTheSetupBlockAndTheMenuByte()
        {
            DpptPointerService table = DpptPointerService.Dp;
            FakeMemoryClient memory = new();
            memory.Place(FieldSystemStatic, BitConverter.GetBytes(Fs));
            memory.Place(Fs, BitConverter.GetBytes(Slots));
            memory.Place(Slots + 0x04, BitConverter.GetBytes(App));
            memory.Place(App + 0x18, BitConverter.GetBytes(Setup));
            memory.Place(Setup, BitConverter.GetBytes(0x12345678u));
            memory.Place(Setup + 0x08, BitConverter.GetBytes(Party));
            memory.Place(Party + 0x04, BitConverter.GetBytes(1));
            memory.Place(Party + 0x08, [0xAB]);
            memory.Place(Party + 0x08 + 235, [0xCD]);
            memory.Place(App + 0x1C, BitConverter.GetBytes(AppWork));
            memory.Place(AppWork + 0x30, BitConverter.GetBytes(BattleContext));
            memory.Place(BattleContext, [1]);

            ChainBlockResult[] blocks = await memory.ReadChainBlocksAsync(
            [
                new(table.FieldSystem, table.BattleSetupFlagsHops, 4),
                new(table.FieldSystem, table.WildPartyHops, 4 + table.PartyPokemonSize),
                new(table.FieldSystem, table.BattleMenuHops, 1),
            ]);

            Assert.All(blocks, block => Assert.Equal(ChainBlockStatus.Ok, block.Status));
            Assert.Equal(0x12345678u, BitConverter.ToUInt32(blocks[0].Bytes));
            Assert.Equal(1, BitConverter.ToInt32(blocks[1].Bytes));
            Assert.Equal(240, blocks[1].Bytes.Length);
            Assert.Equal(0xAB, blocks[1].Bytes[4]);
            Assert.Equal(0xCD, blocks[1].Bytes[239]);
            Assert.Equal([1], blocks[2].Bytes);
        }

        [Fact]
        public async Task Platinum_MapTileAndFacing_ReadFromTheResearchBytes()
        {
            FakeMemoryClient memory = new();
            memory.Place(0x02101D2C, BitConverter.GetBytes(TopApp));
            memory.Place(TopApp + 0xE274, BitConverter.GetBytes(342));
            memory.Place(TopApp + 0xE278, BitConverter.GetBytes(-1));
            memory.Place(TopApp + 0xE27C, BitConverter.GetBytes(149));
            memory.Place(TopApp + 0xE280, BitConverter.GetBytes(844));
            memory.Place(0x021C07DC, BitConverter.GetBytes(Fs));
            memory.Place(Fs + 0x3C, BitConverter.GetBytes(Avatar));
            memory.Place(Avatar + 0x30, BitConverter.GetBytes(MapObject));
            memory.Place(MapObject + 0x28, BitConverter.GetBytes(2));
            DpptOverworldReader reader = new(memory, DpptPointerService.Pt);

            ushort mapId = await reader.GetMapIdAsync(CancellationToken.None);
            (short X, short Y) tile = await reader.GetPositionAsync(CancellationToken.None);
            Direction facing = await reader.GetFacingAsync(CancellationToken.None);

            Assert.Equal(342, mapId);
            Assert.Equal((149, 844), tile);
            Assert.Equal(Direction.Left, facing);
        }

        [Fact]
        public async Task Platinum_HourAndRepelSteps_AreReadFromTheirBytes()
        {
            DpptPointerService table = DpptPointerService.Pt;
            FakeMemoryClient memory = new();
            memory.Place(0x021BF5E8, BitConverter.GetBytes(12));
            memory.Place(0x02101D2C, BitConverter.GetBytes(TopApp));
            memory.Place(TopApp + 0x15067, [100]);

            ChainBlockResult[] read = await memory.ReadChainBlocksAsync([new(table.ClockHour, [], 4), new(table.Anchor, [table.RepelSteps], 1)]);

            Assert.Equal(12, BitConverter.ToInt32(read[0].Bytes));
            Assert.Equal([100], read[1].Bytes);
        }
    }
}
