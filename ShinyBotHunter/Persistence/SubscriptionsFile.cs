using System.Text.Json;
using System.Text.Json.Serialization;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Persistence
{
    public class SubscriptionsFile
    {
        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            RespectNullableAnnotations = true,
            Converters = { new JsonStringEnumConverter() },
        };

        // Set once in the constructor; callers serialise access (AdminService's saveGate, start-up).
        private readonly string path;
        private readonly ILogger logger;

        public SubscriptionsFile(ILogger<SubscriptionsFile> logger)
            : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShinyBotHunter", "subscriptions.json"), logger)
        {
        }

        internal SubscriptionsFile(string path, ILogger logger)
        {
            this.path = path;
            this.logger = logger;
        }

        // Null with no file; no subscriptions and the default count when it cannot be read, the file left as it is.
        public async Task<DashboardConfig?> LoadAsync()
        {
            if (!File.Exists(path))
            {
                return null;
            }
            string text = await File.ReadAllTextAsync(path);
            DashboardConfig? loaded;
            try
            {
                loaded = JsonSerializer.Deserialize<DashboardConfig>(text, Options);
            }
            catch (JsonException e)
            {
                logger.LogWarning(e, "Subscriptions file {Path} cannot be read; using no subscriptions", path);
                return Unreadable();
            }
            // RespectNullableAnnotations skips a top-level null, a left-out constructor parameter and an array element.
            if (loaded?.GamePhases == null || loaded.GamePhases.Any(gp => gp == null || gp.phase == null))
            {
                logger.LogWarning("Subscriptions file {Path} cannot be read: it is null, has no subscriptions list or has a subscription without a milestone; using no subscriptions", path);
                return Unreadable();
            }
            return loaded;
        }

        public async Task SaveAsync(DashboardConfig config)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new { config.GamePhases, config.RecentEncounterCount, config.RecentWindows }, Options));
        }

        // 10 is AdminService's default RecentEncounterCount, so an unreadable file starts like a new install.
        private static DashboardConfig Unreadable() => new([]) { RecentEncounterCount = 10 };
    }
}
