using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace ShinyBotHunter
{
    public sealed class FileLoggerProvider : ILoggerProvider, ISupportExternalScope
    {
        private readonly string directory;
        private readonly ConsoleFormatter formatter;
        private readonly ConsoleLoggerProvider console;
        private readonly ILogger failures;
        // Serialises appends from every logger and guards failing; held for one synchronous write, never across an await.
        private readonly Lock gate = new();
        private bool failing;
        // Set once by the logger factory before it creates any logger.
        private IExternalScopeProvider? scopes;

        public FileLoggerProvider(string directory, ConsoleFormatter formatter, ConsoleLoggerProvider console)
        {
            this.directory = directory;
            this.formatter = formatter;
            this.console = console;
            failures = console.CreateLogger(typeof(FileLoggerProvider).FullName!);
            Directory.CreateDirectory(directory);
        }

        public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => scopes = scopeProvider;

        public void Dispose() => console.Dispose();

        private void Append(string line)
        {
            var path = Path.Combine(directory, $"shinybothunter-{DateTime.Now:yyyy-MM-dd}.log");
            lock (gate)
            {
                try
                {
                    File.AppendAllText(path, line);
                    failing = false;
                }
                catch (IOException ex)
                {
                    ReportFailure(path, ex);
                }
                catch (UnauthorizedAccessException ex)
                {
                    ReportFailure(path, ex);
                }
            }
        }

        private void ReportFailure(string path, Exception ex)
        {
            if (!failing)
            {
                failing = true;
                failures.LogError(ex, "Log file {File} could not be written; lines go to the window only until it can", path);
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
