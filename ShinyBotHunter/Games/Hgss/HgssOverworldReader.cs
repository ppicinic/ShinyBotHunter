using ShinyBotHunter.Emulators;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.Games.Hgss
{
    public class HgssOverworldReader : IOverworldReader
    {
        private readonly IMemoryClient memory;
        private readonly HgssPointerService addresses;

        public HgssOverworldReader(IMemoryClient memory, HgssPointerService addresses)
        {
            this.memory = memory;
            this.addresses = addresses;
        }

        // The map id and facing go through the anchor: the ViaPointer reads do both hops in one frame, where two calls
        // could see the pointer move between them.

        public async Task<ushort> GetMapIdAsync(CancellationToken cancellationToken)
        {
            return await memory.ReadUShortViaPointerAsync(addresses.Anchor, addresses.MapIdOffset);
        }

        public async Task<(short X, short Y)> GetPositionAsync(CancellationToken cancellationToken)
        {
            short x = to_s16(await memory.ReadUIntAsync(addresses.TrainerX));
            short y = to_s16(await memory.ReadUIntAsync(addresses.TrainerY));
            return (x, y);
        }

        public async Task<Direction> GetFacingAsync(CancellationToken cancellationToken)
        {
            return (Direction)await memory.ReadByteViaPointerAsync(addresses.Anchor, addresses.FacingOffset);
        }

        private static short to_s16(uint u32)
        {
            return (short)(((u32 / 65536) + 32768) % 65536 - 32768);
        }
    }
}
