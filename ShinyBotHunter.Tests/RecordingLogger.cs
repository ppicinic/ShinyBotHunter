using Microsoft.Extensions.Logging;

namespace ShinyBotHunter.Tests
{
    public class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];
        public List<object> OpenScopes { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            OpenScopes.Add(state);
            return new Scope(() => OpenScopes.Remove(state));
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception), exception));
        }

        private sealed class Scope(Action close) : IDisposable
        {
            public void Dispose() => close();
        }
    }
}
