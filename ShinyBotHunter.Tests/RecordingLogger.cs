using Microsoft.Extensions.Logging;

namespace ShinyBotHunter.Tests
{
    public class RecordingLogger<T> : ILogger<T>
    {
        // Guarded by entriesLock, as scopes is: hunt tasks log and open scopes at the same time; the properties hand out copies.
        private readonly List<(LogLevel Level, string Message, Exception? Exception)> entries = [];
        private readonly List<object> scopes = [];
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

        public List<object> OpenScopes
        {
            get
            {
                lock (entriesLock)
                {
                    return [.. scopes];
                }
            }
        }

        public Action<string>? Heard { get; init; }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            lock (entriesLock)
            {
                scopes.Add(state);
            }
            return new Scope(() =>
            {
                lock (entriesLock)
                {
                    scopes.Remove(state);
                }
            });
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var entry = (logLevel, formatter(state, exception), exception);
            lock (entriesLock)
            {
                entries.Add(entry);
            }
            Heard?.Invoke(entry.Item2);
        }

        private sealed class Scope(Action close) : IDisposable
        {
            public void Dispose() => close();
        }
    }
}
