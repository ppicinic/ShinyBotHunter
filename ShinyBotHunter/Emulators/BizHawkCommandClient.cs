using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;

namespace ShinyBotHunter.Emulators
{
    public class BizHawkCommandClient : BizHawkClientBase, ICommandClient
    {
        private readonly CommandPreprocessor _preprocessor;

        public BizHawkCommandClient(ILogger<BizHawkCommandClient> logger, string host = "127.0.0.1", int port = 20000, ConsoleType console = ConsoleType.DS)
            : base("BizHawkCommandClient", host, port, logger, TimeSpan.FromSeconds(60))
        {
            _preprocessor = new CommandPreprocessor(console);
        }

        protected override void Disconnect()
        {
        }

        public void Tap(string button)
            => SendCommand($"hold_{button}_{_preprocessor.DefaultTapFrames}");

        public void Hold(string button)
            => SendCommand($"hold_{button}");

        public void HoldFrames(string button, int frames)
            => SendCommand($"hold_{button}_{frames}");

        public void Release()
            => SendCommand("release");

        public void Release(string button)
            => SendCommand($"release_{button}");

        public void RunMacroString(string macro)
            => SendCommand($"macro_string_{_preprocessor.Process(macro)}");

        public void RunMacros(params MacroStruct[] macroStructs)
        {
            string macro = String.Join("|", macroStructs.Select(x =>
                $"{(x.repeat ? "RP_" : "macro_string_")}{_preprocessor.Process(x.macro)}"));
            SendCommand(macro);
        }

        public void RunRepeatMacro(string macro)
            => SendCommand($"RP_{_preprocessor.Process(macro)}");

        public void ClearMacro()
            => SendCommand("macro_clear");

        public async Task WaitForMacroAsync(CancellationToken ct = default)
        {
            // Long-poll: the server holds each request for a bounded window and returns "done" only when
            // the macro completes, otherwise "pending": loop, or a macro longer than one window reads as finished.
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                string result = await ExecuteWithRetryAsync(async () =>
                {
                    using var resp = await _http.PostAsync("wait-macro", new StringContent(""), ct).ConfigureAwait(false);
                    resp.EnsureSuccessStatusCode();
                    return (await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false)).Trim();
                }, ct).ConfigureAwait(false);

                if (result == "done")
                    return;
            }
        }

        public async Task FlushSave(CancellationToken ct = default)
        {
            await ExecuteWithRetryAsync(async () =>
            {
                using var resp = await _http.PostAsync("flush", new StringContent(""), ct).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();
                return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }, ct);
        }

        // A BotServer.dll built before macro recording has no /record/* route and answers 404: permanent, and
        // as a plain HttpRequestException it would burn the retry budget and report a bare "404 (Not Found)".
        private const string StaleToolMessage =
            "The emulator's BotServer.dll has no /record endpoints, so it predates macro recording. "
            + "Rebuild the ApiHawk project, copy BotServer.dll into your BizHawk ExternalTools folder, "
            + "and restart the emulator.";

        public Task StartRecordingAsync(CancellationToken ct = default)
            => PostRecordAsync("record/start", ct);

        public Task<string> StopRecordingAsync(CancellationToken ct = default)
            => PostRecordAsync("record/stop", ct);

        public Task<string> GetRecordingStatusAsync(CancellationToken ct = default)
            => ExecuteWithRetryAsync(async () =>
            {
                using var resp = await _http.GetAsync("record/status", ct).ConfigureAwait(false);
                ThrowIfStaleTool(resp);
                resp.EnsureSuccessStatusCode();
                return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }, ct);

        private Task<string> PostRecordAsync(string path, CancellationToken ct)
            => ExecuteWithRetryAsync(async () =>
            {
                using var resp = await _http.PostAsync(path, new StringContent(""), ct).ConfigureAwait(false);
                ThrowIfStaleTool(resp);
                resp.EnsureSuccessStatusCode();
                return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }, ct);

        // InvalidOperationException is deliberate: BizHawkClientBase.IsTransient does not match it, so
        // this fails on the first attempt instead of retrying.
        private static void ThrowIfStaleTool(HttpResponseMessage resp)
        {
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new InvalidOperationException(StaleToolMessage);
        }

        // Synchronous send: blocks until the server acks the command, preserving ordering
        // with a subsequent WaitForMacroAsync.
        private void SendCommand(string line)
        {
            ExecuteWithRetry(() =>
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, "command")
                {
                    Content = new StringContent(line),
                };
                using var resp = _http.Send(req);
                resp.EnsureSuccessStatusCode();
            });
        }
    }
}
