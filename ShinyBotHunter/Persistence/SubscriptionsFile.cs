using System.Text.Json;
using System.Text.Json.Serialization;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Persistence
{
    // The dashboard subscriptions, the recent count and the named Recent Encounters windows of this PC, saved as JSON beside appearance.json (docs/specs/subscriptions-per-pc.md SP-1).
    public class SubscriptionsFile
    {
        // The same options as AppearanceFile, copied rather than shared so that file stays as it is.
        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            RespectNullableAnnotations = true,
            Converters = { new JsonStringEnumConverter() },
        };

        // Set once in the constructor; the class holds no mutable state, and its callers serialise access (AdminService's saveGate, start-up).
        private readonly string path;
        private readonly ILogger logger;

        public SubscriptionsFile(ILogger<SubscriptionsFile> logger)
            : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShinyBotHunter", "subscriptions.json"), logger)
        {
        }

        // The test seam for the file's location.
        internal SubscriptionsFile(string path, ILogger logger)
        {
            this.path = path;
            this.logger = logger;
        }

        // Null when there is no file (SP-3 copies only then); no subscriptions and the default count when the file cannot be read (SP-5), which is left as it is.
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
            // RespectNullableAnnotations does not reach a top-level null, a constructor parameter left out, or an array element.
            if (loaded?.GamePhases == null || loaded.GamePhases.Any(gp => gp == null || gp.phase == null))
            {
                logger.LogWarning("Subscriptions file {Path} cannot be read: it is null, has no subscriptions list or has a subscription without a milestone; using no subscriptions", path);
                return Unreadable();
            }
            return loaded;
        }

        // Appearance is left out: it has its own file.
        public async Task SaveAsync(DashboardConfig config)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new { config.GamePhases, config.RecentEncounterCount, config.RecentWindows }, Options));
        }

        // The count is AdminService's default; a file that cannot be read starts like a new install.
        private static DashboardConfig Unreadable() => new([]) { RecentEncounterCount = 10 };
    }
}
