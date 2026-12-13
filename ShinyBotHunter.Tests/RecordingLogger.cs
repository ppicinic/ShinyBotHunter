using Microsoft.Extensions.Logging;

namespace ShinyBotHunter.Tests
{
    public class RecordingLogger<T> : ILogger<T>
    {
        // Guarded by entriesLock: hunt tasks log at the same time; Entries hands out a copy.
        private readonly List<(LogLevel Level, string Message, Exception? Exception)> entries = [];
        private readonly Lock entriesLock = new();

        public List<(LogLevel Level, string Message, Exception? Exception)> Entries
        {
            get
            {
                lock (entriesLock)
                {
                    return [.. entries];
                }
            }
        }

        public List<object> OpenScopes { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            OpenScopes.Add(state);
            return new Scope(() => OpenScopes.Remove(state));
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var entry = (logLevel, formatter(state, exception), exception);
            lock (entriesLock)
            {
                entries.Add(entry);
            }
        }

        private sealed class Scope(Action close) : IDisposable
        {
            public void Dispose() => close();
        }
    }
}
