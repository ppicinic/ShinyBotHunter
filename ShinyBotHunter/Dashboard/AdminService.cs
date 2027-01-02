using System.Globalization;
using Microsoft.AspNetCore.SignalR;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;

namespace ShinyBotHunter.Dashboard
{
    public class AdminService
    {
        private static readonly string[] ThemeIds = ["midnight", "hgss-drift", "hgss-dusk", "rs-drift", "ruby", "sapphire", "dp-drift", "diamond", "pearl", "platinum", "distortion", "christmas", "christmas-night"];

        // Guards gamePhases, RecentEncounterCount, recentWindows, pickupGameFiles and appearance. Held only around a
        // mutation or the snapshot copy, never across an await.
        private readonly object gamePhasesLock = new();
        // Mutated by dashboard requests and FollowHuntAsync on bot threads; read and written only under gamePhasesLock.
        private readonly HashSet<GamePhase> gamePhases = new HashSet<GamePhase>();
        // Set once in the constructor; the hub context and MongoDB collection behind them are thread-safe, and the two
        // files are touched only inside saveGate and once in InitAsync before the host starts.
        private readonly Func<DashboardConfig, Task> push;
        private readonly Func<Task<(DashboardConfig Config, Appearance? Appearance)?>> loadShared;
        private readonly Func<Task<DashboardConfig?>> loadSubscriptions;
        private readonly Func<DashboardConfig, Task> saveSubscriptions;
        private readonly Func<Task<Appearance?>> loadAppearance;
        private readonly Func<Appearance, Task> saveAppearance;
        private readonly ILogger logger;
        // Read and written only under gamePhasesLock, so a pushed config is one consistent snapshot.
        private int RecentEncounterCount = 10;
        // These three are replaced whole, never changed in place, so a snapshot may share them; accessed only under gamePhasesLock.
        private Appearance appearance = new();
        private RecentWindow[] recentWindows = [];
        private string[] pickupGameFiles = [];
        // Held from the snapshot to the end of the write, so the last write is the newest snapshot. A semaphore because
        // it is held across an await; gamePhasesLock is taken inside it only for the copy.
        private readonly SemaphoreSlim saveGate = new(1, 1);

        public AdminService(IHubContext<ElectronHub, IElectronClient> hubContext, MongoDashboardConfigDao dao, SubscriptionsFile subscriptions, AppearanceFile file, ILogger<AdminService> logger)
            : this(config => hubContext.Clients.All.ReceiveDashboardConfig(config), dao.LoadAsync, subscriptions.LoadAsync, subscriptions.SaveAsync, file.LoadAsync, file.SaveAsync, logger)
        {
        }

        // The test seam for the SignalR, MongoDB, subscriptions file and appearance file boundaries.
        internal AdminService(
            Func<DashboardConfig, Task> push,
            Func<Task<(DashboardConfig Config, Appearance? Appearance)?>> loadShared,
            Func<Task<DashboardConfig?>> loadSubscriptions,
            Func<DashboardConfig, Task> saveSubscriptions,
            Func<Task<Appearance?>> loadAppearance,
            Func<Appearance, Task> saveAppearance,
            ILogger logger)
        {
            this.push = push;
            this.loadShared = loadShared;
            this.loadSubscriptions = loadSubscriptions;
            this.saveSubscriptions = saveSubscriptions;
            this.loadAppearance = loadAppearance;
            this.saveAppearance = saveAppearance;
            this.logger = logger;
        }

        // Runs before the host starts, so no dashboard is connected yet and nothing is pushed. Each missing file is
        // filled once from the older shared document, each keyed only on its own file.
        public async Task InitAsync()
        {
            var shared = await loadShared();
            Appearance? fromAppearanceFile = await loadAppearance();
            DashboardConfig? fromSubscriptionsFile = await loadSubscriptions();
            Appearance? copiedAppearance = fromAppearanceFile == null ? shared?.Appearance : null;
            DashboardConfig? copiedSubscriptions = fromSubscriptionsFile == null ? shared?.Config : null;
            Appearance restored = Normalise(fromAppearanceFile ?? copiedAppearance ?? new Appearance());
            DashboardConfig? subscriptions = fromSubscriptionsFile ?? copiedSubscriptions;
            lock (gamePhasesLock)
            {
                if (subscriptions != null)
                {
                    gamePhases.UnionWith(subscriptions.GamePhases);
                    RecentEncounterCount = subscriptions.RecentEncounterCount;
                    recentWindows = subscriptions.RecentWindows;
                    pickupGameFiles = subscriptions.PickupGameFiles;
                }
                appearance = restored;
            }
            if (copiedAppearance != null)
            {
                await saveAppearance(restored);
            }
            if (copiedSubscriptions != null)
            {
                await saveSubscriptions(Snapshot());
            }
        }

        // A game file has at most one follows-the-hunt card, so a second one replaces the first's milestone.
        public async Task SubscribeGamePhaseAsync(string game, string phase, string? gameFileName, bool followsHunt = false)
        {
            GamePhase gp = new GamePhase(Enum.Parse<GameFlavor>(game), phase, gameFileName) { followsHunt = followsHunt };
            lock (gamePhasesLock)
            {
                if (followsHunt)
                {
                    gamePhases.RemoveWhere(x => x.followsHunt && x.game == gp.game && x.gameFileName == gameFileName);
                }
                gamePhases.Add(gp);
            }
            await UpdateDashboardsAsync();
            await SaveAsync(saveSubscriptions);
        }

        public async Task FollowHuntAsync(GameFlavor game, string gameFileName, string phase)
        {
            lock (gamePhasesLock)
            {
                GamePhase? card = gamePhases.FirstOrDefault(x => x.followsHunt && x.game == game && x.gameFileName == gameFileName);
                if (card == null || card.phase == phase)
                {
                    return;
                }
                gamePhases.Remove(card);
                gamePhases.Add(card with { phase = phase });
            }
            // A failed write of the subscriptions file is logged, not thrown: the move is pushed and stays in memory.
            try
            {
                await UpdateDashboardsAsync();
                await SaveAsync(saveSubscriptions);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogError(ex, "Moving the follows-the-hunt card of {Game} {GameFile} to {Phase} was not saved", game, gameFileName, phase);
            }
        }

        // A follows-the-hunt card is removed whatever milestone it shows, as subscribe replaces it whatever it shows.
        public async Task UnsubscribeGamePhaseAsync(string game, string phase, string? gameFileName, bool followsHunt = false)
        {
            GamePhase gp = new GamePhase(Enum.Parse<GameFlavor>(game), phase, gameFileName) { followsHunt = followsHunt };
            bool removed;
            lock (gamePhasesLock)
            {
                removed = followsHunt
                    ? gamePhases.RemoveWhere(x => x.followsHunt && x.game == gp.game && x.gameFileName == gameFileName) > 0
                    : gamePhases.Remove(gp);
            }
            if (removed)
            {
                await UpdateDashboardsAsync();
                await SaveAsync(saveSubscriptions);
            }
        }

        public async Task UpdateRecentEncounterCount(int count)
        {
            lock (gamePhasesLock)
            {
                RecentEncounterCount = count;
            }
            await UpdateDashboardsAsync();
            await SaveAsync(saveSubscriptions);
        }

        // Returns why the list is refused, or null when it is taken.
        public async Task<string?> SetRecentWindowsAsync(RecentWindow[] windows)
        {
            HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
            RecentWindow[] trimmed = new RecentWindow[windows.Length];
            for (int i = 0; i < windows.Length; i++)
            {
                string? name = windows[i].Name?.Trim();
                if (string.IsNullOrEmpty(name))
                {
                    return "A Recent Encounters window needs a name.";
                }
                if (!names.Add(name))
                {
                    return $"Two Recent Encounters windows are named '{name}'; names must differ, ignoring case.";
                }
                if (windows[i].Games == null || windows[i].Games.Length == 0)
                {
                    return $"The Recent Encounters window '{name}' needs at least one game set.";
                }
                foreach (GameFlavor game in windows[i].Games)
                {
                    if (!Enum.IsDefined(game))
                    {
                        return $"The Recent Encounters window '{name}' has a game set the bot does not know: {game}.";
                    }
                }
                trimmed[i] = windows[i] with { Name = name };
            }
            lock (gamePhasesLock)
            {
                recentWindows = trimmed;
            }
            await UpdateDashboardsAsync();
            await SaveAsync(saveSubscriptions);
            return null;
        }

        public async Task AddPickupGameFileAsync(string gameFileName)
        {
            lock (gamePhasesLock)
            {
                if (!pickupGameFiles.Contains(gameFileName))
                {
                    pickupGameFiles = [.. pickupGameFiles, gameFileName];
                }
            }
            await UpdateDashboardsAsync();
            await SaveAsync(saveSubscriptions);
        }

        public async Task RemovePickupGameFileAsync(string gameFileName)
        {
            lock (gamePhasesLock)
            {
                if (!pickupGameFiles.Contains(gameFileName))
                {
                    return;
                }
                pickupGameFiles = pickupGameFiles.Where(x => x != gameFileName).ToArray();
            }
            await UpdateDashboardsAsync();
            await SaveAsync(saveSubscriptions);
        }

        public async Task SetAppearanceAsync(Appearance appearance)
        {
            lock (gamePhasesLock)
            {
                this.appearance = appearance;
            }
            await UpdateDashboardsAsync();
            await SaveAsync(config => saveAppearance(config.Appearance));
        }

        // Pushes only; a SignalR connect calls this and never saves.
        public async Task UpdateDashboardsAsync()
        {
            await push(Snapshot());
        }

        // Runs after the push, so a failed write still leaves every dashboard showing the state in memory.
        private async Task SaveAsync(Func<DashboardConfig, Task> save)
        {
            await saveGate.WaitAsync();
            try
            {
                await save(Snapshot());
            }
            finally
            {
                saveGate.Release();
            }
        }

        private Appearance Normalise(Appearance loaded)
        {
            loaded.DayStart = Time(loaded.DayStart, "07:00", "dayStart");
            loaded.NightStart = Time(loaded.NightStart, "19:00", "nightStart");
            Choice(loaded.Default, "default");
            foreach ((string window, ThemeChoice choice) in loaded.Windows)
            {
                Choice(choice, window);
            }
            return loaded;
        }

        private string Time(string value, string fallback, string name)
        {
            if (TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                return value;
            }
            logger.LogWarning("Saved dashboard config has {Name} {Value}, not HH:mm; using {Fallback}", name, value, fallback);
            return fallback;
        }

        private void Choice(ThemeChoice choice, string window)
        {
            if (!ThemeIds.Contains(choice.Theme))
            {
                logger.LogWarning("Saved dashboard config has unknown theme {Theme} for {Window}; using midnight", choice.Theme, window);
                choice.Theme = "midnight";
            }
            if (choice.Night != null && !ThemeIds.Contains(choice.Night))
            {
                logger.LogWarning("Saved dashboard config has unknown night theme {Night} for {Window}; using midnight", choice.Night, window);
                choice.Night = "midnight";
            }
        }

        private DashboardConfig Snapshot()
        {
            lock (gamePhasesLock)
            {
                return new DashboardConfig(gamePhases.ToArray())
                {
                    RecentEncounterCount = RecentEncounterCount,
                    RecentWindows = recentWindows,
                    PickupGameFiles = pickupGameFiles,
                    Appearance = appearance,
                };
            }
        }
    }
}
