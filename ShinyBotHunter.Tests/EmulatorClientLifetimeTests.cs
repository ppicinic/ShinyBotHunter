using Microsoft.Extensions.Logging.Abstractions;
using System.Reflection;
using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Tests
{
    // A bot is disposed and launched again in a hunt (its save uses a throwaway session first), so reconnecting must
    // rebuild the HTTP client; these check the instance, as a request to a dead port burns the retry budget.
    public class EmulatorClientLifetimeTests
    {
        // Nothing binds this; no request is ever issued.
        private const int UnusedPort = 59997;

        private static HttpClient ClientOf(object target)
        {
            FieldInfo field = target.GetType()
                .GetField("_http", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? typeof(BizHawkClientBase).GetField("_http", BindingFlags.Instance | BindingFlags.NonPublic)!;
            return (HttpClient)field.GetValue(target)!;
        }

        private static bool IsDisposed(HttpClient client)
        {
            try
            {
                // Any property touch on a disposed HttpClient throws.
                _ = client.BaseAddress;
                client.Timeout = client.Timeout;
                return false;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        }

        [Fact]
        public async Task MemoryClient_ReconnectingAfterDisposeRebuildsTheClient()
        {
            var client = new BizHawkMemoryClient(NullLogger<BizHawkMemoryClient>.Instance, port: UnusedPort);
            client.Connect();
            HttpClient original = ClientOf(client);

            await client.DisposeAsync();
            Assert.True(IsDisposed(original), "Dispose should have torn down the underlying client.");

            client.Connect();
            HttpClient rebuilt = ClientOf(client);

            Assert.NotSame(original, rebuilt);
            Assert.False(IsDisposed(rebuilt), "Reconnecting must leave a usable client behind.");
            await client.DisposeAsync();
        }

        [Fact]
        public async Task CommandClient_ReconnectingAfterDisposeRebuildsTheClient()
        {
            var client = new BizHawkCommandClient(NullLogger<BizHawkCommandClient>.Instance, port: UnusedPort);
            client.Connect();
            HttpClient original = ClientOf(client);

            await client.DisposeAsync();
            client.Connect();

            Assert.NotSame(original, ClientOf(client));
            Assert.False(IsDisposed(ClientOf(client)));
            await client.DisposeAsync();
        }

        [Fact]
        public async Task ConnectingWithoutDisposingKeepsTheSameClient()
        {
            // Connect is called on every launch, so it must not churn the client needlessly.
            var client = new BizHawkMemoryClient(NullLogger<BizHawkMemoryClient>.Instance, port: UnusedPort);
            client.Connect();
            HttpClient first = ClientOf(client);

            client.Connect();

            Assert.Same(first, ClientOf(client));
            await client.DisposeAsync();
        }

        [Fact]
        public async Task DisposingTwiceIsHarmless()
        {
            var client = new BizHawkMemoryClient(NullLogger<BizHawkMemoryClient>.Instance, port: UnusedPort);

            await client.DisposeAsync();
            await client.DisposeAsync();
        }
    }
}
