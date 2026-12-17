using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Games
{
    public interface IBot : ILauncher, IMemoryClient
    {
        GameFlavor GameFlavor { get; }

        GameProfile Profile { get; }

        IPointerService Addresses { get; }

        string? GameCode { get; }

        // Throws InvalidOperationException for a flavor without overworld reads.
        IOverworldReader Overworld { get; }

        // Throws InvalidOperationException for a flavor without a state reader.
        IGameStateReader State { get; }

        void RunMacroString(string macro);

        void RunRepeatMacro(string macro);

        void ClearMacro();

        Task WaitForMacroAsync(CancellationToken ct = default);

        Task FlushSave(CancellationToken ct = default);

        Task StartRecordingAsync(CancellationToken ct = default);

        Task<string> StopRecordingAsync(CancellationToken ct = default);

        Task<string> GetRecordingStatusAsync(CancellationToken ct = default);
    }
}
