using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace ShinyBotHunter
{
    public sealed class FileLoggerProvider : ILoggerProvider, ISupportExternalScope
    {
        private readonly string directory;
        private readonly ConsoleFormatter formatter;
        // Serialises appends from every logger; held for one synchronous write, never across an await.
        private readonly Lock gate = new();
        // Set once by the logger factory before it creates any logger.
        private IExternalScopeProvider? scopes;

        public FileLoggerProvider(string directory, ConsoleFormatter formatter)
        {
            this.directory = directory;
            this.formatter = formatter;
            Directory.CreateDirectory(directory);
        }

        public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => scopes = scopeProvider;

        public void Dispose()
        {
        }

        private void Append(string line)
        {
            lock (gate)
            {
                File.AppendAllText(Path.Combine(directory, $"shinybothunter-{DateTime.Now:yyyy-MM-dd}.log"), line);
            }
        }

        private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                using var writer = new StringWriter();
                provider.formatter.Write(new LogEntry<TState>(logLevel, category, eventId, state, exception, formatter), provider.scopes, writer);
                provider.Append(writer.ToString());
            }
        }
    }
}
