namespace ShinyBotHunter.Emulators
{
    // How one block of a chain read ended. The values are the wire bytes of opcode 0x05.
    public enum ChainBlockStatus : byte
    {
        Ok = 0,

        // The pointer read at ChainBlockResult.Hop was zero; no bytes.
        NullPointer = 1,

        // The pointer read at ChainBlockResult.Hop was outside addressable RAM; no bytes.
        OutOfRange = 2,

        // The core returned fewer bytes than asked for: at a hop, no bytes; at the final read, the bytes it returned.
        ShortRead = 3,
    }

    // Each hop reads a 4-byte pointer at the current address and adds that hop's offset, starting at
    // Anchor. No hops is a direct read at the anchor.
    public record ChainBlockRequest(uint Anchor, int[] Hops, int Length);

    // Hop is the hop whose pointer stopped the walk, or the hop count when the walk reached the final read.
    public record ChainBlockResult(ChainBlockStatus Status, byte Hop, byte[] Bytes);
}
