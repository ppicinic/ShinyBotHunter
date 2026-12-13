using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.Bot
{
    public interface IBot : ILauncher, ICommandClient, IMemoryClient
    {
        GameFlavor GameFlavor { get; }

        GameProfile Profile { get; }

        IPointerService Addresses { get; }

        // Throws InvalidOperationException for a flavor without overworld reads.
        IOverworldReader Overworld { get; }

        // Throws InvalidOperationException for a flavor without a state reader.
        IGameStateReader State { get; }
    }
}
