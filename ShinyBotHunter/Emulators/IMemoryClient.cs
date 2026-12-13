namespace ShinyBotHunter.Emulators
{
    public interface IMemoryClient : IAsyncDisposable
    {
        public void Connect();
        public Task<byte> ReadByteAsync(uint address);
        public Task<ushort> ReadUShortAsync(uint address);
        public Task<uint> ReadUIntAsync(uint address);

        public Task<byte[]> ReadBytesAsync(uint address, int length, CancellationToken ct = default);

        public Task WriteByteAsync(uint address, byte value);

        // Follows the chain and reads where it lands in one emulator frame; as two calls the pointer is a frame stale.
        // Each hop reads a 4-byte pointer at the current address and adds that hop's offset (signed, most negative).
        public Task<byte[]> ReadBytesViaPointerAsync(uint anchorAddress, int length, CancellationToken ct, params int[] hopOffsets);

        public Task<byte> ReadByteViaPointerAsync(uint anchorAddress, params int[] hopOffsets);
        public Task<ushort> ReadUShortViaPointerAsync(uint anchorAddress, params int[] hopOffsets);
        public Task<uint> ReadUIntViaPointerAsync(uint anchorAddress, params int[] hopOffsets);

        // One frame, every slot validated by the emulator (checksum, species range, the unchecksummed battle stats);
        // a failing slot is retried next frame, so this returns a party consistent at one instant or throws.
        public Task<byte[][]> ReadValidatedPartyAsync(
            uint anchorAddress,
            int countOffset,
            int slotsOffset,
            int slotSize,
            int slotStride,
            int maxSlots,
            int maxRetryFrames,
            PartyAddressing addressing = PartyAddressing.Anchor,
            PokemonScheme scheme = PokemonScheme.Gen4,
            CancellationToken ct = default);

        // All on one frame; one status per block, in request order: NullPointer is "nothing here", OutOfRange a pointer
        // caught mid-write; while any block is OutOfRange every chain is re-followed for up to retryFrames more frames.
        public Task<ChainBlockResult[]> ReadChainBlocksAsync(IReadOnlyList<ChainBlockRequest> blocks, int retryFrames = 0, CancellationToken ct = default);
    }
}
