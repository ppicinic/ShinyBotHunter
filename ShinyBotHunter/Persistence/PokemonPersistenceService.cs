using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;

namespace ShinyBotHunter.Persistence
{

    public record EncounterNotification(GameFlavor game, string phase, string gameFileName);
    public record RecentEncounter(long Number, PokemonData Pokemon);
    public class PokemonPersistenceService : IAsyncDisposable
    {
        private IEncounterDao _encounterDao;
        private MongoCaughtPokemonDao _caughtPokemonDao;
        private readonly ILogger<PokemonPersistenceService> _logger;
        // One per game, held only while that game's tree is loaded, so two games' cold loads do not wait on each other.
        private readonly ConcurrentDictionary<GameFlavor, SemaphoreSlim> loadLocks = new();
        private List<INotify<EncounterNotification, CacheLoadRequest, GameEncounterResponse>> notifies;
        private Channel<List<PersistPokemonData>> EncounterChannel { get; set; }
        // Catches, wait ends (a Resume's catch check finished on a game file) and a resync's stored records, run in order by one consumer, the only writer of a loaded cache's caught bags, which never waits for a database: a wait's end never overtakes the catch queued before it.
        private Channel<Func<Task>> CaughtChannel { get; set; }
        // Set once by Init, read by DisposeAsync; Startup calls one after the other.
        private Task _encounterLoop = Task.CompletedTask;
        private Task _catchLoop = Task.CompletedTask;
        // Written once per game under that game's load lock; read lock-free. Nodes are added with GetOrAdd; counts
        // change through Interlocked, the phase count under its PhaseEncounterCache lock.
        private ConcurrentDictionary<GameFlavor, GameEncounterCache> gameCache = new();
        // Written only by ProcessEncounterAsync (via RecordInCache), read nowhere else, so no lock; zero at bot start.
        private long encounterNumber;

        public PokemonPersistenceService(IEncounterDao encounterDao, MongoCaughtPokemonDao mongoCaughtPokemonDao, ILogger<PokemonPersistenceService> logger)
        {
            this._encounterDao = encounterDao;
            this._caughtPokemonDao = mongoCaughtPokemonDao;
            _logger = logger;
            EncounterChannel = Channel.CreateUnbounded<List<PersistPokemonData>>();
            CaughtChannel = Channel.CreateUnbounded<Func<Task>>();
            notifies = new List<INotify<EncounterNotification, CacheLoadRequest, GameEncounterResponse>>();
        }

        public async Task AddEncounterAsync(PersistPokemonData pokemonData)
        {
            await AddEncounterAsync(new List<PersistPokemonData> { pokemonData });
        }

        public async Task AddEncounterAsync(List<PersistPokemonData> pokemonData)
        {
            await EncounterChannel.Writer.WriteAsync(pokemonData);
        }

        public async Task AddCaughtPokemonAsync(PersistPokemonData pokemonData)
        {
            await CaughtChannel.Writer.WriteAsync(() => RecordCatchAsync(pokemonData));
        }

        public async Task EndWaitAsync(GameFlavor game, string gameFileName, string milestone)
        {
            await CaughtChannel.Writer.WriteAsync(() => EndWaitNowAsync(game, gameFileName, milestone));
        }

        private async Task EndWaitNowAsync(GameFlavor game, string gameFileName, string milestone)
        {
            if (!gameCache.TryGetValue(game, out var cache) || !cache.EndWait(gameFileName, milestone)) return;
            await NotifyEncountersAsync(game, milestone, gameFileName);
        }

        public void Init()
        {
            _encounterLoop = Task.Run(() => BackgroundLoop.RunSupervisedAsync(ProcessEncounterAsync, _logger, nameof(ProcessEncounterAsync)));
            _catchLoop = Task.Run(() => BackgroundLoop.RunSupervisedAsync(ProcessCatchesAsync, _logger, nameof(ProcessCatchesAsync)));
            _ = Task.Run(async () =>
            {
                foreach (var game in Enum.GetValues<GameFlavor>())
                {
                    var started = false;
                    await BackgroundLoop.RunSupervisedAsync(() =>
                    {
                        if (started) return Task.CompletedTask;
                        started = true;
                        return LoadCacheAsync(game);
                    }, _logger, $"WarmCounts {game}");
                }
            });
        }

        public async Task ProcessEncounterAsync()
        {
            await foreach(var encounters in EncounterChannel.Reader.ReadAllAsync())
            {
                await GetOrLoadCacheAsync(new CacheLoadRequest(encounters));
                foreach (var encounter in encounters)
                {
                    await AddEncounterToCacheAsync(encounter);
                }
                await _encounterDao.WriteToQueueAsync(encounters);
                await NotifyEncountersAsync(encounters[0].Game, encounters[0].Phase, encounters[0].GameFileName);
            }
        }

        private async Task NotifyEncountersAsync(GameFlavor game, string phase, string gameFileName)
        {
            foreach(var notify in notifies)
            {
                var gameEvent = new EncounterNotification(game, phase, gameFileName);
                CacheLoadRequest request = await notify.BuildNotificationRequestAsync(gameEvent);
                GameEncounterResponse rsp = await DashboardLoadRequestAsync(request);
                await notify.NotifyAsync(rsp, gameEvent);
            }
        }

        // A Run or Resume on this game file ends its finished phases. A game whose cache is not loaded is skipped: no
        // card shows it, and its load marks the counts held, so the next encounter starts them at 1.
        public async Task ReleaseHeldPhasesAsync(GameFlavor game, string gameFileName)
        {
            if (!gameCache.TryGetValue(game, out var cache)) return;
            foreach (var milestone in cache.ReleaseHeld(gameFileName))
            {
                // Not caught: the cache is loaded, and a SignalR send logs a broken client instead of throwing.
                await NotifyEncountersAsync(game, milestone, gameFileName);
            }
        }

        public void SubscribeToNotifications(INotify<EncounterNotification, CacheLoadRequest, GameEncounterResponse> notify)
        {
            this.notifies.Add(notify);
        }

        public async Task ProcessCatchesAsync()
        {
            await foreach(var work in CaughtChannel.Reader.ReadAllAsync())
            {
                await work();
            }
        }

        private async Task RecordCatchAsync(PersistPokemonData pokemon)
        {
            var caughtPokemon = _caughtPokemonDao.CreateCaughtPokemonEntry(pokemon);
            await AddCatchToCacheAsync(pokemon, caughtPokemon);
            await _caughtPokemonDao.AddCaughtPokemon(caughtPokemon);
            await NotifyEncountersAsync(caughtPokemon.Game, caughtPokemon.Phase, caughtPokemon.GameFileName);
        }

        public async Task StoreResyncAsync(GameFlavor game, string gameFileName, List<CaughtPokemon> records, IEnumerable<string> milestones)
        {
            await StoreResyncAsync(records, _caughtPokemonDao.SaveAsync, stored => ReplaceCaughtAsync(game, gameFileName, stored));
            foreach (var milestone in milestones)
            {
                await NotifyEncountersAsync(game, milestone, gameFileName);
            }
        }

        internal static async Task StoreResyncAsync(List<CaughtPokemon> records, Func<CaughtPokemon, Task> save, Func<List<CaughtPokemon>, Task> replaceCaught)
        {
            var stored = new List<CaughtPokemon>();
            try
            {
                foreach (var record in records)
                {
                    await save(record);
                    stored.Add(record);
                }
            }
            finally
            {
                await replaceCaught(stored);
            }
        }

        private async Task ReplaceCaughtAsync(GameFlavor game, string gameFileName, List<CaughtPokemon> stored)
        {
            var replaced = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await CaughtChannel.Writer.WriteAsync(() =>
            {
                try
                {
                    var cache = gameCache[game];
                    cache.ReplaceCaught(stored);
                    cache.GameLevelCache[gameFileName].ReplaceCaught(stored);
                    replaced.SetResult();
                    return Task.CompletedTask;
                }
                catch (Exception e)
                {
                    replaced.SetException(e);
                    throw;
                }
            });
            await replaced.Task;
        }

        public async Task<GameEncounterResponse> DashboardLoadRequestAsync(CacheLoadRequest request)
        {
            var cache = await GetOrLoadCacheAsync(request);
            var toReturn = new GameEncounterResponse()
            {
                Game = request.Game,
                AllPokemonCounts = cache.AllPokemonCounts.Clone(),
                PokemonEncounters = cache.PokemonEncounterCache.Where(x => request.FormCodes.Contains(x.Key)).Select(x => new KeyValuePair<string, PokemonCounts>(x.Key, x.Value.Clone())).ToDictionary(),
                PhaseEncounters = cache.PhaseEncounterCache.Where(x => request.Phases.Contains(x.Key)).Select(x => new KeyValuePair<string, PhaseEncounterResponse>(x.Key, new PhaseEncounterResponse()
                {
                    AllPokemonCounts = x.Value.AllPokemonCounts.Clone(),
                    PhaseCount = x.Value.PhaseCount,
                    WaitingKeys = x.Value.Waiting,
                    PokemonEncounters = x.Value.PokemonEncounterCache.Where(y => request.FormCodes.Contains(y.Key)).Select(y => new KeyValuePair<string, PokemonCounts>(y.Key, y.Value.Clone())).ToDictionary()
                })).ToDictionary(),
                LatestEncounters = cache.LatestEncounters.Reverse().ToArray(),
                CaughtPokemons = cache.CaughtPokemon.ToArray()
            };
            foreach(var gameFileName in request.GameFileNames)
            {
                toReturn.GameSpecificResponse.Add(gameFileName, LoadGameLevelDashboard(cache.GameLevelCache[gameFileName], gameFileName, request));
            }
            return toReturn;
        }

        private GameEncounterResponseBase LoadGameLevelDashboard(GameEncounterCacheBase cache, string gameFileName, CacheLoadRequest request)
        {
            var toReturn = new GameEncounterResponseBase()
            {
                AllPokemonCounts = cache.AllPokemonCounts.Clone(),
                PokemonEncounters = cache.PokemonEncounterCache.Where(x => request.FormCodes.Contains(x.Key)).Select(x => new KeyValuePair<string, PokemonCounts>(x.Key, x.Value.Clone())).ToDictionary(),
                PhaseEncounters = cache.PhaseEncounterCache.Where(x => request.Phases.Contains(x.Key)).Select(x => new KeyValuePair<string, PhaseEncounterResponse>(x.Key, new PhaseEncounterResponse()
                {
                    AllPokemonCounts = x.Value.AllPokemonCounts.Clone(),
                    PhaseCount = x.Value.PhaseCount,
                    WaitingKeys = x.Value.Waiting,
                    PokemonEncounters = x.Value.PokemonEncounterCache.Where(y => request.FormCodes.Contains(y.Key)).Select(y => new KeyValuePair<string, PokemonCounts>(y.Key, y.Value.Clone())).ToDictionary()
                })).ToDictionary(),
                CaughtPokemons = cache.CaughtPokemon.ToArray()
            };
            return toReturn;
        }

        private async Task AddEncounterToCacheAsync(PersistPokemonData encounter)
        {
            var cache = await GetOrLoadCacheAsync(new CacheLoadRequest(encounter));
            RecordInCache(cache, encounter);
        }

        internal void RecordInCache(GameEncounterCache cache, PersistPokemonData encounter) => cache.Increment(encounter, ++encounterNumber);

        private async Task AddCatchToCacheAsync(PersistPokemonData encounter, CaughtPokemon caughtPokemon)
        {
            var cache = await GetOrLoadCacheAsync(new CacheLoadRequest(encounter));
            cache.Increment(caughtPokemon, encounter);
        }

        public async Task<List<CaughtPokemon>> GetCaughtPokemonAsync(GameFlavor game)
        {
            await LoadCacheAsync(game);
            return this.gameCache[game].CaughtPokemon.ToList();
        }

        private async Task LoadCacheAsync(GameFlavor game)
        {
            await GetOrLoadCacheAsync(new CacheLoadRequest(game, new List<string>(), new List<string>(), new List<string>()));
        }


        private async Task<GameEncounterCache> GetOrLoadCacheAsync(CacheLoadRequest request)
        {
            if (!gameCache.TryGetValue(request.Game, out var cache))
            {
                var loadLock = loadLocks.GetOrAdd(request.Game, _ => new SemaphoreSlim(1, 1));
                await loadLock.WaitAsync();
                try
                {
                    if (!gameCache.TryGetValue(request.Game, out cache))
                    {
                        cache = await LoadGameCacheAsync(request.Game);
                        gameCache[request.Game] = cache;
                    }
                }
                finally
                {
                    loadLock.Release();
                }
            }
            EnsureKeys(cache, request);
            return cache;
        }

        private async Task<GameEncounterCache> LoadGameCacheAsync(GameFlavor game)
        {
            var stopwatch = Stopwatch.StartNew();
            List<CountRow> counts = await _encounterDao.GetCountsAsync(game);
            long countsAt = stopwatch.ElapsedMilliseconds;
            List<ProgressRow> progress = await _encounterDao.GetPhaseProgressAsync(game);
            long progressAt = stopwatch.ElapsedMilliseconds;
            List<CaughtPokemon> caught = await _caughtPokemonDao.GetAllCaughtShiniesAsync(game);
            long caughtAt = stopwatch.ElapsedMilliseconds;
            var cache = BuildGameCache(counts, progress, caught);
            long builtAt = stopwatch.ElapsedMilliseconds;
            _logger.LogInformation("Loaded {Game} counts from 2 Postgres queries and 1 Mongo find: {CountRows} count rows in {CountsMs} ms, {ProgressRows} progress rows in {ProgressMs} ms, {Caught} caught in {CaughtMs} ms, tree built in {BuildMs} ms, in {ElapsedMs} ms",
                game, counts.Count, countsAt, progress.Count, progressAt - countsAt, caught.Count, caughtAt - progressAt, builtAt - caughtAt, builtAt);
            return cache;
        }

        // Every row counts under each of its keys (CacheLoadRequest.Keys), at game and phase level, on the game node and
        // its ROM copy's node. Single writer on an unpublished tree.
        internal static GameEncounterCache BuildGameCache(List<CountRow> counts, List<ProgressRow> progress, List<CaughtPokemon> caught)
        {
            var cache = new GameEncounterCache()
            {
                CaughtPokemon = new ConcurrentBag<CaughtPokemon>(caught)
            };
            foreach (var row in counts)
            {
                AddCounts(cache, row.Milestone, row.FormCode, row.Species, row.Gender, row.Encounters, row.ShinyEncounters, 0);
                AddCounts(cache.GameLevelCache.GetOrAdd(row.GameFileName, _ => new GameEncounterCacheBase()), row.Milestone, row.FormCode, row.Species, row.Gender, row.Encounters, row.ShinyEncounters, 0);
            }
            foreach (var caughtPokemon in caught)
            {
                var asCaught = caughtPokemon.AsCaught;
                int catches = caughtPokemon.IsExtraShedinja ? 0 : 1;
                AddCounts(cache, caughtPokemon.Phase, asCaught.FormCode, asCaught.Species, asCaught.Gender, 0, 0, catches);
                // A document without GameFileName (before 2026-05-01) loads it as null and counts for the game only.
                if (string.IsNullOrEmpty(caughtPokemon.GameFileName))
                {
                    continue;
                }
                var fileNode = cache.GameLevelCache.GetOrAdd(caughtPokemon.GameFileName, _ => new GameEncounterCacheBase());
                AddCounts(fileNode, caughtPokemon.Phase, asCaught.FormCode, asCaught.Species, asCaught.Gender, 0, 0, catches);
                fileNode.CaughtPokemon.Add(caughtPokemon);
            }
            foreach (var row in progress)
            {
                GameEncounterCacheBase node = row.GameFileName == null
                    ? cache
                    : cache.GameLevelCache.GetOrAdd(row.GameFileName, _ => new GameEncounterCacheBase());
                node.PhaseEncounterCache.GetOrAdd(row.Milestone, _ => new PhaseEncounterCache()).Load(row.SinceLastShiny, row.Held);
            }
            return cache;
        }

        private static void AddCounts(GameEncounterCacheBase node, string phase, string formCode, int species, int gender, long encounters, long shinyEncounters, long caught)
        {
            var keys = CacheLoadRequest.Keys(formCode, species, gender);
            var phaseNode = node.PhaseEncounterCache.GetOrAdd(phase, _ => new PhaseEncounterCache());
            PokemonCounts[] targets =
            [
                node.AllPokemonCounts,
                phaseNode.AllPokemonCounts,
                .. keys.Select(key => node.PokemonEncounterCache.GetOrAdd(key, _ => new PokemonCounts())),
                .. keys.Select(key => phaseNode.PokemonEncounterCache.GetOrAdd(key, _ => new PokemonCounts())),
            ];
            foreach (var target in targets)
            {
                target.Encounters += encounters;
                target.ShinyEncounters += shinyEncounters;
                target.ShiniesCaught += caught;
            }
        }

        // A key the request names but no row produced gets a zero node, so increments have somewhere to land.
        internal static void EnsureKeys(GameEncounterCache cache, CacheLoadRequest request)
        {
            void Ensure(GameEncounterCacheBase node)
            {
                foreach (var formCode in request.FormCodes)
                {
                    node.PokemonEncounterCache.GetOrAdd(formCode, _ => new PokemonCounts());
                }
                foreach (var phase in request.Phases)
                {
                    var phaseNode = node.PhaseEncounterCache.GetOrAdd(phase, _ => new PhaseEncounterCache());
                    foreach (var formCode in request.FormCodes)
                    {
                        phaseNode.PokemonEncounterCache.GetOrAdd(formCode, _ => new PokemonCounts());
                    }
                }
            }

            Ensure(cache);
            foreach (var gameFileName in request.GameFileNames)
            {
                Ensure(cache.GameLevelCache.GetOrAdd(gameFileName, _ => new GameEncounterCacheBase()));
            }
        }

        public async ValueTask DisposeAsync()
        {
            EncounterChannel.Writer.TryComplete();
            await _encounterLoop;
            CaughtChannel.Writer.TryComplete();
            await _catchLoop;
        }
    }

    public class CacheLoadRequest
    {
        public CacheLoadRequest(GameFlavor game, List<string> formCodes, List<string> phases, List<string> gameFileNames)
        {
            Game = game;
            FormCodes = formCodes;
            Phases = phases;
            GameFileNames = gameFileNames;
        }

        public CacheLoadRequest(PersistPokemonData pokemonData) : this(new List<PersistPokemonData>() { pokemonData }) { }

        public CacheLoadRequest(List<PersistPokemonData> pokemonData)
        {
            Game = pokemonData[0].Game;
            HashSet<string> formCodes = new HashSet<string>();
            HashSet<string> phases = new HashSet<string>();
            HashSet<string> gameNames = new HashSet<string>();
            foreach(var pokemon in pokemonData)
            {
                formCodes.UnionWith(Keys(pokemon.PokemonData.FormCode, pokemon.PokemonData.Species, pokemon.PokemonData.Gender));
                phases.Add(pokemon.Phase);
                gameNames.Add(pokemon.GameFileName);
            }
            FormCodes = formCodes.ToList();
            Phases = phases.ToList();
            GameFileNames = gameNames.ToList();
        }

        public static string SpeciesKey(int speciesId) => "#" + speciesId;
        public static string GenderKey(int speciesId, int gender) => SpeciesKey(speciesId) + (gender == 2 ? ";f" : ";m");
        internal static string[] Keys(string formCode, int speciesId, int gender) =>
            gender == 0 ? [formCode, SpeciesKey(speciesId)] : [formCode, SpeciesKey(speciesId), GenderKey(speciesId, gender)];

        public GameFlavor Game { get; private set; }
        public List<string> FormCodes { get; private set;  }
        public List<string> Phases { get; private set; }
        public List<string> GameFileNames { get; private set; } = new List<string>();
    }

    public class GameEncounterResponse : GameEncounterResponseBase
    {
        public GameFlavor Game { get; set; }
        public RecentEncounter[] LatestEncounters { get; set; } = [];
        public Dictionary<string, GameEncounterResponseBase> GameSpecificResponse { get; set; } = new();
    }

    public record RowCount(int Caught, int FromLater, int FromEarlier)
    {
        public int Count => Caught + FromLater + FromEarlier;
    }

    public class GameEncounterResponseBase
    {
        public PokemonCounts AllPokemonCounts { get; set; } = new();
        // Keyed by form code, not species: a milestone can list several forms of one species (male/female, Unown's 28).
        public Dictionary<string, PokemonCounts> PokemonEncounters { get; set; } = new();
        public Dictionary<string, PhaseEncounterResponse> PhaseEncounters { get; set; } = new();
        public CaughtPokemon[] CaughtPokemons { get; set; } = [];
        public Dictionary<string, RowCount> RowCounts { get; set; } = new();
    }
    public class PhaseEncounterResponse
    {
        public PokemonCounts AllPokemonCounts { get; set; } = new();
        public Dictionary<string, PokemonCounts> PokemonEncounters { get; set; } = new();
        public int PhaseCount { get; set; } = 0;
        // The keys (CacheLoadRequest.Keys) of the shiny whose catch is not yet checked, or empty.
        public string[] WaitingKeys { get; set; } = [];
    }

    public class GameEncounterCache : GameEncounterCacheBase
    {
        // Only the persistence consumer loop writes it, through Increment; readers take a snapshot with ToArray.
        public ConcurrentQueue<RecentEncounter> LatestEncounters { get; set; } = new();
        public ConcurrentDictionary<string, GameEncounterCacheBase> GameLevelCache { get; set; } = new();

        internal void Increment(PersistPokemonData encounter, long number)
        {
            // The only place LatestEncounters is filled: empty at load, it keeps the last 20 recorded here.
            RecentEncounter? remove;
            if (LatestEncounters.Count() > 19)
            {
                LatestEncounters.TryDequeue(out remove);
            }
            LatestEncounters.Enqueue(new RecentEncounter(number, encounter.PokemonData));
            base.Increment(encounter);
            GameLevelCache[encounter.GameFileName].Increment(encounter);
        }

        internal override void Increment(CaughtPokemon caughtPokemon, PersistPokemonData encounter)
        {
            base.Increment(caughtPokemon, encounter);
            GameLevelCache[encounter.GameFileName].Increment(caughtPokemon, encounter);
        }

        // Releases every held count of the game file and, for each, the milestone's all-files count if held. A game
        // file with no logged encounter and no card has no node.
        internal List<string> ReleaseHeld(string gameFileName)
        {
            var released = new List<string>();
            if (!GameLevelCache.TryGetValue(gameFileName, out var fileNode))
            {
                return released;
            }
            foreach (var (milestone, phase) in fileNode.PhaseEncounterCache)
            {
                if (phase.Release())
                {
                    PhaseEncounterCache[milestone].Release();
                    released.Add(milestone);
                }
            }
            return released;
        }

        // The all-files count's wait ends only when the file's own did: a check on a file with nothing waiting ends no
        // other file's shiny.
        internal bool EndWait(string gameFileName, string milestone)
        {
            if (!GameLevelCache.TryGetValue(gameFileName, out var fileNode)
                || !fileNode.PhaseEncounterCache.TryGetValue(milestone, out var phase)
                || !phase.EndWait())
            {
                return false;
            }
            PhaseEncounterCache[milestone].EndWait();
            return true;
        }
    }

    public class GameEncounterCacheBase
    {
        public PokemonCounts AllPokemonCounts { get; set; } = new();
        public ConcurrentDictionary<string, PhaseEncounterCache> PhaseEncounterCache { get; set; } = new();
        public ConcurrentDictionary<string, PokemonCounts> PokemonEncounterCache { get; set; } = new();
        public ConcurrentBag<CaughtPokemon> CaughtPokemon { get; set; } = new();

        internal void ReplaceCaught(List<CaughtPokemon> records)
        {
            var ids = records.Select(r => r.Id).ToHashSet();
            CaughtPokemon = new ConcurrentBag<CaughtPokemon>([.. CaughtPokemon.Where(c => !ids.Contains(c.Id)), .. records]);
        }

        internal void Increment(PersistPokemonData encounter)
        {
            AllPokemonCounts.Increment(encounter);
            foreach (var key in CacheLoadRequest.Keys(encounter.PokemonData.FormCode, encounter.PokemonData.Species, encounter.PokemonData.Gender))
            {
                PokemonEncounterCache[key].Increment(encounter);
            }
            PhaseEncounterCache[encounter.Phase].Increment(encounter);
        }
        internal virtual void Increment(CaughtPokemon caughtPokemon, PersistPokemonData encounter)
        {
            AllPokemonCounts.Increment(caughtPokemon, encounter);
            CaughtPokemon.Add(caughtPokemon);
            PhaseEncounterCache[encounter.Phase].Increment(caughtPokemon, encounter);
            foreach (var key in CacheLoadRequest.Keys(encounter.PokemonData.FormCode, encounter.PokemonData.Species, encounter.PokemonData.Gender))
            {
                PokemonEncounterCache[key].Increment(caughtPokemon, encounter);
            }
        }
    }

    public class PhaseEncounterCache
    {
        public PokemonCounts AllPokemonCounts { get; set; } = new();
        public ConcurrentDictionary<string, PokemonCounts> PokemonEncounterCache { get; set; } = new();
        // phaseCount, held and waiting: written by the two consumer loops and by Run or Resume (Release), read by
        // dashboard loads; read and written only under phaseLock, and nothing awaits inside it.
        private readonly object phaseLock = new();
        private int phaseCount = 0;
        // The last encounter counted here was a shiny: a finished phase, kept until Release or the next Increment.
        private bool held = false;
        // The shiny last counted here whose catch is not yet checked: its keys (CacheLoadRequest.Keys), or empty.
        // Replaced, never changed in place, so Waiting can hand out the array.
        private string[] waiting = [];
        public int PhaseCount { get { lock (phaseLock) return phaseCount; } }
        public string[] Waiting { get { lock (phaseLock) return waiting; } }

        internal void Load(int count, bool isHeld)
        {
            lock (phaseLock)
            {
                phaseCount = count;
                held = isHeld;
            }
        }

        internal void Increment(PersistPokemonData encounter)
        {
            AllPokemonCounts.Increment(encounter);
            foreach (var key in CacheLoadRequest.Keys(encounter.PokemonData.FormCode, encounter.PokemonData.Species, encounter.PokemonData.Gender))
            {
                PokemonEncounterCache[key].Increment(encounter);
            }
            lock (phaseLock)
            {
                if (held)
                {
                    phaseCount = 0;
                }
                phaseCount++;
                held = encounter.CountsAsShiny;
                waiting = encounter.CountsAsShiny ? CacheLoadRequest.Keys(encounter.PokemonData.FormCode, encounter.PokemonData.Species, encounter.PokemonData.Gender) : [];
            }
        }

        internal bool Release()
        {
            lock (phaseLock)
            {
                if (!held)
                {
                    return false;
                }
                phaseCount = 0;
                held = false;
                return true;
            }
        }

        internal bool EndWait()
        {
            lock (phaseLock)
            {
                if (waiting.Length == 0)
                {
                    return false;
                }
                waiting = [];
                return true;
            }
        }

        // Counts first, then the wait ends. The row counts the card's missed number reads go up after this returns, so
        // a load in between reads one miss too many until the catch's push replaces it.
        internal void Increment(CaughtPokemon caughtPokemon, PersistPokemonData encounter)
        {
            AllPokemonCounts.Increment(caughtPokemon, encounter);
            foreach (var key in CacheLoadRequest.Keys(encounter.PokemonData.FormCode, encounter.PokemonData.Species, encounter.PokemonData.Gender))
            {
                PokemonEncounterCache[key].Increment(caughtPokemon, encounter);
            }
            lock (phaseLock) waiting = [];
        }
    }

    public class PokemonCounts
    {
        private long encounters = 0;
        private long shinyEncounters = 0;
        private long shiniesCaught = 0;
        public long Encounters { get => encounters; set => Interlocked.Exchange(ref encounters, value); }
        public long ShinyEncounters { get => shinyEncounters; set => Interlocked.Exchange(ref shinyEncounters, value); }
        public long ShiniesCaught { get => shiniesCaught; set => Interlocked.Exchange(ref shiniesCaught, value); }

        public PokemonCounts Clone()
        {
            return new PokemonCounts()
            {
                Encounters = Encounters,
                ShinyEncounters = ShinyEncounters,
                ShiniesCaught = ShiniesCaught,
            };
        }

        internal void Increment(PersistPokemonData encounter)
        {
            Interlocked.Increment(ref encounters);
            if (encounter.CountsAsShiny)
            {
                Interlocked.Increment(ref shinyEncounters);
            }
        }

        internal void Increment(CaughtPokemon caughtPokemon, PersistPokemonData encounter)
        {
            if (caughtPokemon.Pokemon.IsShiny)
            {
                Interlocked.Increment(ref shiniesCaught);
            }
        }
    }
}
