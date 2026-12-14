using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Service.Pointers
{
    public interface IPointerService
    {
        uint Anchor { get; }
        uint BattlePokemon { get; }
        uint BattleEnemyPokemon { get; }
        uint BattlePartyPokemon { get; }
        int PartySize { get; }
        uint EnemyCount { get; }
        uint Enemy { get; } // this is encrypted Pokemon Data of the enemy

        // Offset from the dereferenced anchor to the first party slot.
        int PartySlots { get; }

        // Bytes in a party-sized stored pokemon, including its battle stats.
        int PartyPokemonSize { get; }

        // Bytes in a box-sized stored pokemon, which omits the battle stats.
        int BoxPokemonSize { get; }

        // Where the PC boxes are and how they are sized; null when box storage is not mapped.
        BoxLayout? BoxLayout { get; }

        // Whether Anchor is a pointer to dereference or the party itself.
        PartyAddressing PartyAddressing { get; }

        // Which generation's structure the emulator validates party slots against.
        PokemonScheme PokemonScheme { get; }

        // The address the M action reads four bytes at, comparing their upper half with the destination x.
        uint RunWatchX { get; }

        // The address the M action reads four bytes at, comparing their upper half with the destination y.
        uint RunWatchY { get; }
    }

    // Storage: offset to box storage from the dereferenced anchor, or from Anchor itself when PartyAddressing is
    // Absolute. Count: boxes. Capacity: slots in one box. Stride: bytes one box occupies, padding included.
    public sealed record BoxLayout(int Storage, int Count, int Capacity, int Stride);
}
