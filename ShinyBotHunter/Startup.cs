using CmdScale.EntityFrameworkCore.TimescaleDB;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents.Plans;
using ShinyBotHunter.BotEvents.StarterHunt;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Generators;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Persistence.PostgreSQL;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShinyBotHunter
{
    public class Startup
    {
        public async Task MainAsync(string[] args)
        {
            if (await SetupCommands.TryRunAsync(args, ReadConfiguration, ConfigureLogging))
            {
                return;
            }
            var config = ReadConfiguration(args);
            var builder = WebApplication.CreateBuilder();
            var logDirectory = ConfigureLogging(builder.Logging, config);
            builder.Services.AddControllers(o => o.Filters.Add<ControllerExceptionFilter>()).AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
            builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
            CreateServices(builder.Services, config);
            var app = builder.Build();
            var services = app.Services;
            if (logDirectory != null)
            {
                app.Logger.LogInformation("Log files go to {Directory}", logDirectory);
            }
            // On the app, not the builder: CreateServices replaces the host's IConfiguration, dropping builder urls.
            // Not launchSettings.json. All interfaces so other PCs reach the bot; Debug and smoke on loopback, so no firewall prompt per build folder.
            var host = DebugBuild || SmokePorts(args) is not null ? "localhost" : "*";
            app.Urls.Add($"http://{host}:5000");
            app.Urls.Add($"http://{host}:5001");
            app.MapControllers().AsRequiredPort(5000);
            app.MapHub<ElectronHub>("/socket-api").AsRequiredPort(5001);

            await services.GetRequiredService<DiscordBotService>().StartAsync();
            services.GetRequiredService<IEncounterDao>().Init();
            await services.GetRequiredService<PokemonMetadataService>().InitAsync();
            await services.GetRequiredService<PhaseInfoService>().InitAsync();
            await services.GetRequiredService<AdminService>().InitAsync();
            await services.GetRequiredService<RomInfoService>().InitAsync();
            services.GetRequiredService<NotificationService>().Init();
            services.GetRequiredService<MongoCaughtPokemonDao>().Init();
            services.GetRequiredService<PokemonPersistenceService>().Init();
            app.Logger.LogInformation("{Args}", string.Join(", ", args));
            await MainRunnerAsync(app, services);

            await services.GetRequiredService<SmogonDamageService>().DisposeAsync();
            await services.GetRequiredService<DiscordBotService>().StopAsync();
            await services.GetRequiredService<PokemonPersistenceService>().DisposeAsync();
            await services.GetRequiredService<IEncounterDao>().DisposeAsync();
            await services.GetRequiredService<MongoCaughtPokemonDao>().DisposeAsync();
            services.GetRequiredService<MongoDbConnection>().Dispose();
        }

        private async Task MainRunnerAsync(WebApplication app, IServiceProvider services)
        {
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var startedRegistration = app.Lifetime.ApplicationStarted.Register(() => started.TrySetResult());
            var running = app.RunAsync();
            await await Task.WhenAny(started.Task, running);

            string? s = "";
            do
            {
                s = Console.ReadLine();
            } while (s != "end");
        }

        public static string? ConfigureLogging(ILoggingBuilder logging, IConfiguration config)
        {
            logging.ClearProviders();
            logging.AddJsonConsole(o =>
            {
                o.IncludeScopes = true;
                o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffzzz";
                o.JsonWriterOptions = new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            });
            switch (config["ApplicationSettings:LogMode"])
            {
                case "Development":
                    return null;
                case "Production":
                    var directory = Path.GetFullPath(config["ApplicationSettings:LogDirectory"]!);
                    logging.Services.AddSingleton<ILoggerProvider>(sp =>
                    {
                        var formatters = sp.GetServices<ConsoleFormatter>().ToList();
                        return new FileLoggerProvider(directory, formatters.Single(f => f.Name == ConsoleFormatterNames.Json), new ConsoleLoggerProvider(sp.GetRequiredService<IOptionsMonitor<ConsoleLoggerOptions>>(), formatters));
                    });
                    return directory;
                case var mode:
                    throw new InvalidOperationException($"ApplicationSettings:LogMode is '{mode}'; use Development or Production.");
            }
        }

        internal static IConfigurationRoot ReadConfiguration(string[] args)
        {
            var builder = new ConfigurationBuilder().AddJsonFile("appsettings.json", optional: false);
            if (SmokePorts(args) is not var (postgresPort, mongoPort))
            {
                return builder.AddUserSecrets<Startup>().Build();
            }
            var config = builder.AddInMemoryCollection(SmokeConfiguration(postgresPort, mongoPort)).Build();
            RefuseOtherStores(config, postgresPort, mongoPort);
            return config;
        }

        internal static (int Postgres, int Mongo)? SmokePorts(string[] args)
        {
            if (args is [] or ["--applicationName", _])
            {
                return null;
            }
            if (args is ["--smoke", var postgres, var mongo, .. var rest] && rest is [] or ["--applicationName", _]
                && Port(postgres) is int postgresPort && Port(mongo) is int mongoPort)
            {
                return (postgresPort, mongoPort);
            }
            throw new InvalidOperationException($"Unknown arguments '{string.Join(' ', args)}'. The bot starts with none; the smoke run takes exactly: --smoke <postgresPort> <mongoPort>.");
        }

#if DEBUG
        private static readonly bool DebugBuild = true;
#else
        private static readonly bool DebugBuild = false;
#endif

        private static int? Port(string text) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535 ? port : null;

        internal static Dictionary<string, string?> SmokeConfiguration(int postgresPort, int mongoPort) => new()
        {
            ["ConnectionStrings:DefaultConnection"] = $"Host=127.0.0.1;Port={postgresPort};Database=smoke;Username=postgres;Password=smoke",
            ["ApplicationSettings:MongoDbUrl"] = $"127.0.0.1:{mongoPort}",
            ["ApplicationSettings:MongoDbDatabase"] = "smoke",
            ["ApplicationSettings:DiscordToken"] = "",
            ["ApplicationSettings:LogMode"] = "Development",
            ["ApplicationSettings:ROMBaseDirectory"] = Environment.GetEnvironmentVariable("APPDATA"),
        };

        internal static void RefuseOtherStores(IConfiguration config, int postgresPort, int mongoPort)
        {
            var expected = SmokeConfiguration(postgresPort, mongoPort);
            foreach (var key in new[] { "ConnectionStrings:DefaultConnection", "ApplicationSettings:MongoDbUrl", "ApplicationSettings:DiscordToken" })
            {
                if (config[key] != expected[key])
                {
                    throw new InvalidOperationException($"The smoke run refuses {key}: it must be the smoke run's own value.");
                }
            }
        }

        public void CreateServices(IServiceCollection services, IConfiguration config)
        {
            InteractionServiceConfig interactionServiceConfig = new InteractionServiceConfig()
            {
                DefaultRunMode = RunMode.Async
            };
            var provider = services
                .Configure<ApplicationSettings>(config.GetSection("ApplicationSettings"))
                .AddDbContextFactory<PokemonDbContext>(options =>
                    options.UseNpgsql(config.GetConnectionString("DefaultConnection"))
                    .UseTimescaleDb())
                .AddSingleton<IConfiguration>(config)
                .AddTransient<MultiShinyHunterEvent>()
                .AddSingleton<BotFactory>()
                .AddSingleton<BizHawkReaderWriterLock>()
                .AddSingleton<MongoDbMetadataDao>()
                .AddSingleton<PokemonMetadataService>()
                .AddSingleton(sp => new GameProfiles(
                    HgssProfile.Create(sp.GetRequiredService<PokemonMetadataService>()),
                    RsProfile.Create(sp.GetRequiredService<PokemonMetadataService>(), sp.GetRequiredService<IOptions<ApplicationSettings>>().Value.BizHawkBaseDirectory),
                    DpptProfile.CreateDp(sp.GetRequiredService<PokemonMetadataService>()),
                    DpptProfile.CreatePt(sp.GetRequiredService<PokemonMetadataService>())))
                .AddSingleton<HgssShinyStarterEventFactory>()
                .AddSingleton<PokemonPersistenceService>()
                .AddSingleton<IEncounterDao, PostgreSQLEncounterDao>()
                .AddSingleton<MongoDbConnection>()
                .AddSingleton<MongoCaughtPokemonDao>()
                .AddSingleton<MongoDashboardConfigDao>()
                .AddSingleton<MongoHuntPlanDao>()
                .AddSingleton<AppearanceFile>()
                .AddSingleton<SubscriptionsFile>()
                .AddSingleton<PhaseInfoStore>()
                .AddSingleton<PhaseInfoService>()
                .AddSingleton<LiveRates>()
                .AddSingleton<RomInfoService>()
                .AddSingleton<AdminService>()
                .AddSingleton<BotService>()
                .AddSingleton<MacroRecordingService>()
                .AddSingleton<LocationService>()
                .AddSingleton<PokemonStateReader>()
                .AddSingleton<SmogonDamageService>()
                .AddTransient<HgssBattleOrchestratorEvent>()
                .AddTransient<HgssNavigatorEvent>()
                .AddSingleton<LegalityService>()
                .AddSingleton<RsStartMenuService>()
                .AddSingleton<StarterHuntStateStore>()
                .AddSingleton<ShinyStarterStateStore>()
                .AddSingleton<PickupTally>()
                .AddSingleton(new DiscordSocketConfig
                {
                    UseInteractionSnowflakeDate = false,
                    AlwaysDownloadUsers = true,
                    GatewayIntents = GatewayIntents.All
                })
                .AddSingleton<DiscordSocketClient>()
                .AddSingleton<InteractionService>(sp => new InteractionService(sp.GetRequiredService<DiscordSocketClient>(), interactionServiceConfig))
                .AddSingleton<DiscordBotService>()
                .AddSingleton<ShinyAlertService>()
                .AddSingleton<NotificationService>();
        }
    }

    public static class RouteExtensions
    {
        public static TBuilder AsRequiredPort<TBuilder>(this TBuilder builder, int port)
            where TBuilder : IEndpointConventionBuilder
        {
            builder.Add(endpointBuilder =>
            {
                var originalDelegate = endpointBuilder.RequestDelegate;
                endpointBuilder.RequestDelegate = async context =>
                {
                    if (context.Connection.LocalPort != port)
                    {
                        context.Response.StatusCode = StatusCodes.Status404NotFound;
                        await context.Response.WriteAsync("Endpoint not available on this port.");
                        return;
                    }
                    await originalDelegate!(context);
                };
            });
            return builder;
        }
    }
}
