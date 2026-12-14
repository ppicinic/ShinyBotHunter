using System.Text.Json;

namespace ShinyBotHunter.Games
{
    public static class EventConfigFile
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        public static T Read<T>(string path, string notFoundMessage) where T : class
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException(notFoundMessage, path);
            }
            T? config;
            try
            {
                config = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
            }
            catch (JsonException ex)
            {
                // The controller maps InvalidOperationException to a 400; it does not map JsonException.
                throw new InvalidOperationException($"{path}: {ex.Message}", ex);
            }
            return config ?? throw new InvalidOperationException($"{path}: the file holds no settings.");
        }
    }
}
