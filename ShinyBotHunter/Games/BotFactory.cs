using Microsoft.Extensions.Options;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Games
{
    public class BotFactory
    {
        private ApplicationSettings applicationSettings;
        private ILoggerFactory loggerFactory;
        private BizHawkReaderWriterLock bizHawkLock;
        private RomInfoService romInfoService;
        private GameProfiles profiles;
        public BotFactory(IOptions<ApplicationSettings> appSettings, ILoggerFactory loggerFactory, BizHawkReaderWriterLock bizHawkLock, RomInfoService romInfoService, GameProfiles profiles)
        {
            applicationSettings = appSettings.Value;
            this.loggerFactory = loggerFactory;
            this.bizHawkLock = bizHawkLock;
            this.romInfoService = romInfoService;
            this.profiles = profiles;
        }
        public virtual IBot CreateBot(GameContext context)
        {
            GameProfile profile = profiles.Get(context.GameFlavor);
            IPointerService addresses = profile.Addresses(context.Rom?.GameCode, context.Revision);
            var apiHawkLauncher = new BizHawkApiHawkLauncher(context, applicationSettings, bizHawkLock, loggerFactory.CreateLogger<BizHawkApiHawkLauncher>());
            ICommandClient commandClient = new BizHawkCommandClient(loggerFactory.CreateLogger<BizHawkCommandClient>(), port: apiHawkLauncher.CommandPort, console: context.ConsoleType);
            IMemoryClient memoryClient = new BizHawkMemoryClient(loggerFactory.CreateLogger<BizHawkMemoryClient>(), port: apiHawkLauncher.MemoryPort);
            return new Bot(apiHawkLauncher, commandClient, memoryClient, profile, addresses, loggerFactory.CreateLogger<Bot>(), context);
        }

        public virtual GameContext BuildGameContext(string sourceGame, int gameId, int displayPosition, bool? soundOn = null)
        {
            RomInfo? rom = romInfoService.GetByHandle(sourceGame);
            ConsoleType console = rom?.Console ?? ConsoleType.DS;
            string key = console.ToString();

            return new GameContext()
            {
                SourceGameName = sourceGame,
                GameId = gameId,
                DisplayPosition = displayPosition,
                // Below Windows' ephemeral range (49152 up), where other programs took these ports and ApiHawk's
                // HttpListener failed. Excluding that range instead stops http.sys registering the emulators too.
                MemoryPort = 20001 + (displayPosition * 2),
                CommandPort = 20000 + (displayPosition * 2),
                Width = Setting(applicationSettings.DisplayWidth, key),
                Height = Setting(applicationSettings.DisplayHeight, key),
                WidthOffset = Setting(applicationSettings.WidthOffset, key),
                Rows = Setting(applicationSettings.DisplayRows, key),
                SoundOn = soundOn is not null ? soundOn.Value : false,
                Rom = rom,
                ConsoleType = console,
                GameFlavor = rom?.Flavor ?? GameFlavor.HGSS,
            };
        }

        private static int Setting(Dictionary<string, int> settings, string consoleKey)
        {
            if (!settings.TryGetValue(consoleKey, out int value))
                throw new InvalidOperationException(
                    $"appsettings is missing a '{consoleKey}' entry for a per-console display setting.");
            return value;
        }
    }
}
