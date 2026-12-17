using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Games
{
    public interface IBot : ILauncher, ICommandClient, IMemoryClient
    {
        GameFlavor GameFlavor { get; }

        GameProfile Profile { get; }

        IPointerService Addresses { get; }

        string? GameCode { get; }

        // Throws InvalidOperationException for a flavor without overworld reads.
        IOverworldReader Overworld { get; }

        // Throws InvalidOperationException for a flavor without a state reader.
        IGameStateReader State { get; }
    }
}
