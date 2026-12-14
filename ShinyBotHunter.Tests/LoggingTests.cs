using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace ShinyBotHunter.Tests
{
    public class LoggingTests
    {
        private static WebApplication Build(string mode, string directory)
        {
            IConfiguration config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ApplicationSettings:LogMode"] = mode,
                    ["ApplicationSettings:LogDirectory"] = directory,
                })
                .Build();
            var builder = WebApplication.CreateBuilder();
            Startup.ConfigureLogging(builder.Logging, config);
            return builder.Build();
        }

        private static string TempDirectory() => Path.Combine(Path.GetTempPath(), "shinybothunter-logging-" + Guid.NewGuid().ToString("N"));

        private static JsonElement OnlyLine(string directory)
        {
            string file = Assert.Single(Directory.GetFiles(directory));
            Assert.Matches(@"^shinybothunter-\d{4}-\d{2}-\d{2}\.log$", Path.GetFileName(file));
            string line = Assert.Single(File.ReadAllLines(file));
            return JsonDocument.Parse(line).RootElement.Clone();
        }

        [Fact]
        public async Task DevelopmentWritesOnlyTheJsonConsole()
        {
            string directory = TempDirectory();
            try
            {
                await using var app = Build("Development", directory);

                Assert.IsType<ConsoleLoggerProvider>(Assert.Single(app.Services.GetServices<ILoggerProvider>()));
                Assert.Equal(ConsoleFormatterNames.Json, app.Services.GetRequiredService<IOptionsMonitor<ConsoleLoggerOptions>>().CurrentValue.FormatterName);
                app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Test").LogInformation("[Test] hello");
                Assert.False(Directory.Exists(directory));
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }

        [Fact]
        public async Task ProductionAddsTheDatedFileNextToTheConsole()
        {
            string directory = TempDirectory();
            try
            {
                await using var app = Build("Production", directory);

                var providers = app.Services.GetServices<ILoggerProvider>().ToList();

                Assert.Equal(2, providers.Count);
                Assert.Contains(providers, p => p is ConsoleLoggerProvider);
                Assert.Contains(providers, p => p is FileLoggerProvider);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task AFileLineIsOnDiskWhenLogReturns()
        {
            string directory = TempDirectory();
            var app = Build("Production", directory);
            try
            {
                var logger = app.Services.GetRequiredService<ILogger<LoggingTests>>();
                using (logger.BeginScope("{event} on {emulator} ({flavor})", "Headbutt: Route 32", "HeartGold 2", "HGSS"))
                {
                    logger.LogInformation("[Headbutt] presses={Presses}", 4);
                }

                JsonElement line = OnlyLine(directory);

                Assert.Equal("Information", line.GetProperty("LogLevel").GetString());
                Assert.Equal("[Headbutt] presses=4", line.GetProperty("Message").GetString());
                JsonElement scope = line.GetProperty("Scopes")[0];
                Assert.Equal("Headbutt: Route 32", scope.GetProperty("event").GetString());
                Assert.Equal("HeartGold 2", scope.GetProperty("emulator").GetString());
                Assert.Equal("HGSS", scope.GetProperty("flavor").GetString());
            }
            finally
            {
                await app.DisposeAsync();
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task AnExceptionGoesInItsOwnField()
        {
            string directory = TempDirectory();
            try
            {
                await using var app = Build("Production", directory);

                app.Services.GetRequiredService<ILogger<LoggingTests>>().LogError(new InvalidOperationException("boom"), "[Battle] crashed on 'Route <32>'");

                JsonElement line = OnlyLine(directory);
                Assert.Equal("[Battle] crashed on 'Route <32>'", line.GetProperty("Message").GetString());
                Assert.Contains("\"Message\":\"[Battle] crashed on 'Route <32>'\"", File.ReadAllText(Directory.GetFiles(directory).Single()));
                Assert.StartsWith("System.InvalidOperationException: boom", line.GetProperty("Exception").GetString());
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task ALockedFileDoesNotStopTheCallerAndTheNextLineLands()
        {
            string directory = TempDirectory();
            var app = Build("Production", directory);
            try
            {
                var logger = app.Services.GetRequiredService<ILogger<LoggingTests>>();
                string path = Path.Combine(directory, $"shinybothunter-{DateTime.Now:yyyy-MM-dd}.log");
                using (new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                {
                    logger.LogInformation("[Test] while locked");
                }

                logger.LogInformation("[Test] after release");

                Assert.Equal("[Test] after release", OnlyLine(directory).GetProperty("Message").GetString());
            }
            finally
            {
                await app.DisposeAsync();
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void AnUnknownLogModeStopsStartup()
        {
            var ex = Assert.Throws<InvalidOperationException>(() => Build("production", TempDirectory()));

            Assert.Contains("'production'", ex.Message);
        }
    }
}
