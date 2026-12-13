namespace ShinyBotHunter.Emulators
{
    public record MacroStruct(string macro, bool repeat = false);
    public interface ICommandClient : IAsyncDisposable
    {
        public void Connect();
        public void Tap(string button);
        public void Hold(string button);

        public void HoldFrames(string button, int frames);

        public void Release();

        public void Release(string button);

        public void RunMacroString(string macro);

        public void RunRepeatMacro(string macro);
        public void RunMacros(params MacroStruct[] macro);

        public void ClearMacro();

        public Task WaitForMacroAsync(CancellationToken ct = default);
        Task FlushSave(CancellationToken ct = default);

        // While recording, the emulator stops applying bot input entirely so a human can play
        // and have every frame captured. Starting clears any running macro.
        Task StartRecordingAsync(CancellationToken ct = default);

        // Returns the raw run-length-encoded frame text.
        Task<string> StopRecordingAsync(CancellationToken ct = default);

        // Raw status line: recording|runs|frames.
        Task<string> GetRecordingStatusAsync(CancellationToken ct = default);
    }
}
