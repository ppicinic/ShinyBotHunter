using System.Buffers.Binary;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Games.Dppt
{
    public class DpptOverworldReader : IOverworldReader
    {
        private readonly IMemoryClient memory;
        private readonly DpptPointerService addresses;

        public DpptOverworldReader(IMemoryClient memory, DpptPointerService addresses)
        {
            this.memory = memory;
            this.addresses = addresses;
        }

        public async Task<ushort> GetMapIdAsync(CancellationToken cancellationToken)
        {
            return await memory.ReadUShortViaPointerAsync(addresses.Anchor, addresses.MapAndTileOffset);
        }

        // One read, so x and y come from the same frame.
        public async Task<(short X, short Y)> GetPositionAsync(CancellationToken cancellationToken)
        {
            byte[] tile = await memory.ReadBytesViaPointerAsync(addresses.Anchor, 8, cancellationToken, addresses.MapAndTileOffset + 8);
            return ((short)BinaryPrimitives.ReadInt32LittleEndian(tile), (short)BinaryPrimitives.ReadInt32LittleEndian(tile.AsSpan(4)));
        }

        public async Task<Direction> GetFacingAsync(CancellationToken cancellationToken)
        {
            return (Direction)await memory.ReadByteViaPointerAsync(addresses.FieldSystem, addresses.FacingHops);
        }
    }
}
