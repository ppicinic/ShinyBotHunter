namespace ShinyBotHunter.Emulators
{
    public enum PartyAddressing : byte
    {
        // A pointer to dereference first: Gen 4 relocates its save block, so only a moving anchor reaches its party.
        Anchor = 0x00,

        // The party itself: Gen 3 keeps it fixed, and a dereference would read the party's bytes as a pointer.
        Absolute = 0x01,
    }

    // The stored-pokemon structure slots are validated against; the wrong one rejects every slot.
    public enum PokemonScheme : byte
    {
        Gen4 = 0x00,
        Gen3 = 0x01,
    }
}
