using Microsoft.Extensions.Options;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Discord;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;

namespace ShinyBotHunter.Games.Hgss
{
    public class MultiShinyHunterEvent : AbstractBotEvent<List<StarterPokemonData>>
    {
        private ShinyStarterGameState gameState = new ShinyStarterGameState() { Name = "Blank"};
        private int maxEmulators;
        private readonly TimeSpan stagger;
        private readonly Func<Task<ShinyStarterGameState>> load;
        private readonly Func<ShinyStarterGameState, Task> save;
        private readonly Func<string, string> romHandleFor;
        private readonly Func<string, int, int, Task> createSave;
        private readonly Func<string, int, int, CancellationToken, Task<PokemonData?>> hunt;
        private readonly Func<PersistPokemonData, string, Task> alert;
        private readonly Func<string, Task> notifyStop;
        private readonly ILogger<MultiShinyHunterEvent> logger;


        public int[] BotPositions 
        { 
            get 
            {
                int[] pos = new int[this.maxEmulators];
                for (int i = 0; i < this.maxEmulators; i++)
                {
                    pos[i] = i;
                }
                return pos;
            } 
        }

        public MultiShinyHunterEvent(IOptions<ApplicationSettings> appSettings, BotFactory botFactory, HgssShinyStarterEventFactory shinyStarterEventFactory, ShinyStarterStateStore store, RomInfoService romInfoService, ShinyAlertService alerts, ILogger<MultiShinyHunterEvent> logger)
            : this(
                appSettings.Value.MaxEmulatorsFor(ConsoleType.DS.ToString()),
                TimeSpan.FromSeconds(5),
                store.LoadOrCreateAsync,
                store.SaveAsync,
                name => RomHandleFor(romInfoService, name),
                (romHandle, gameId, placement) =>
                {
                    var context = botFactory.BuildGameContext(romHandle, gameId, placement);
                    using var emulatorScope = logger.BeginScope("{emulator}", context.GameName);
                    IBot bot = botFactory.CreateBot(context);
                    return new HgssCreateSaveEvent(bot, context, appSettings.Value.ROMBaseDirectory).ExecuteAsync(new GameState { Profile = bot.Profile });
                },
                async (romHandle, gameId, placement, token) =>
                {
                    var context = botFactory.BuildGameContext(romHandle, gameId, placement);
                    using var emulatorScope = logger.BeginScope("{emulator}", context.GameName);
                    IBot bot = botFactory.CreateBot(context);
                    StarterFind? find = await shinyStarterEventFactory.CreateEvent(bot, GameFlavor.HGSS).ExecuteWithResultAsync(new GameState { Profile = bot.Profile }, token);
                    if (find is { Stop: { } stop })
                    {
                        throw new StarterLeftOpenException(stop, find.Shiny.PokemonData);
                    }
                    return find?.Shiny.PokemonData;
                },
                alerts.NotifyTargetFoundAsync,
                alerts.NotifyStopAsync,
                logger)
        {
        }

        internal MultiShinyHunterEvent(int maxEmulators, TimeSpan stagger, Func<Task<ShinyStarterGameState>> load,
            Func<ShinyStarterGameState, Task> save, Func<string, string> romHandleFor,
            Func<string, int, int, Task> createSave,
            Func<string, int, int, CancellationToken, Task<PokemonData?>> hunt,
            Func<PersistPokemonData, string, Task> alert, Func<string, Task> notifyStop,
            ILogger<MultiShinyHunterEvent> logger)
        {
            this.maxEmulators = maxEmulators;
            this.stagger = stagger;
            this.load = load;
            this.save = save;
            this.romHandleFor = romHandleFor;
            this.createSave = createSave;
            this.hunt = hunt;
            this.alert = alert;
            this.notifyStop = notifyStop;
            this.logger = logger;
        }

        internal static Task<(IBotEvent Event, GameState State, string Name)> StartHgssStarterHuntAsync(HuntStart start)
        {
            GameProfiles profiles = start.Provider.GetRequiredService<GameProfiles>();
            start.RequireCapability(profiles.Get(GameFlavor.HGSS));
            if (start.Slots.Count != 0)
            {
                throw new InvalidOperationException("Multi shiny hunting in HGSS can be the only active bot[s].");
            }

            var ev = start.Provider.GetRequiredService<MultiShinyHunterEvent>();
            return Task.FromResult<(IBotEvent Event, GameState State, string Name)>((ev, new GameState { Profile = profiles.Get(GameFlavor.HGSS) }, "HGSS Shiny Starter Hunt"));
        }

        // Asks what the ROMs are, not a filename: a renamed ROM works, and a missing one fails here by name.
        private static string RomHandleFor(RomInfoService romInfoService, string gameName)
        {
            var rom = romInfoService.FindByGame(gameName).FirstOrDefault();
            if (rom is null)
            {
                throw new InvalidOperationException(
                    $"No ROM in the ROM folder identifies as {gameName}. The starter hunt needs one.");
            }
            return rom.Handle;
        }

        public async override Task<List<StarterPokemonData>> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            logger.LogInformation("Load state");
            gameState = await load();

            while (gameState.State != ShinyStarterStates.Finished && !cancellationToken.IsCancellationRequested)
            {
                if (gameState.State == ShinyStarterStates.CreateOppisiteSaves)
                {
                    await CreateOppositeSaves();
                }
                else if(gameState.State == ShinyStarterStates.HuntFirstShiny)
                {
                    await HuntFirstShiny(cancellationToken);
                }
                else if(gameState.State == ShinyStarterStates.HuntRestOfShinies)
                {
                    await HuntRestOfShinies(cancellationToken);
                }
            }
            return gameState.PokemonData;
        }

        private async Task CreateOppositeSaves()
        {
            List<Task> tasks = new List<Task>();
            for(int i = 0; i < maxEmulators; i++)
            {
                tasks.Add(createSave(romHandleFor("Pokemon HeartGold"), i + 1, i));
                await Task.Delay(stagger);
            }
            await Task.WhenAll(tasks);
            gameState.State = ShinyStarterStates.HuntFirstShiny;
            await save(gameState);
        }

        private async Task HuntFirstShiny(CancellationToken cancellationToken)
        {
            string handle = romHandleFor("Pokemon HeartGold");
            using CancellationTokenSource stage = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Dictionary<Task<PokemonData?>, int> running = [];
            try
            {
                for (int i = 0; i < maxEmulators; i++)
                {
                    running.Add(hunt(handle, i + 1, i, stage.Token), i + 1);
                    await Task.Delay(stagger);
                }
                Exception? firstFault = null;
                while (running.Count > 0)
                {
                    Task<PokemonData?> done = await Task.WhenAny(running.Keys);
                    running.Remove(done, out int gameId);
                    var (shiny, fault) = await OutcomeAsync(done, handle + gameId, stage.Token);
                    if (fault is not null)
                    {
                        firstFault ??= fault;
                        await stage.CancelAsync();
                    }
                    else if (shiny is not null)
                    {
                        await AlertAsync(shiny, handle + gameId, $"found and saved on {handle + gameId}");
                        gameState.PokemonData.Add(new StarterPokemonData() { PokemonData = shiny, Game = handle, GameId = gameId.ToString() });
                        gameState.State = ShinyStarterStates.HuntRestOfShinies;
                        await save(gameState);
                        await stage.CancelAsync();
                    }
                }
                if (firstFault is not null)
                {
                    ExceptionDispatchInfo.Throw(firstFault);
                }
            }
            finally
            {
                await stage.CancelAsync();
                await ((Task)Task.WhenAll(running.Keys)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        private async Task HuntRestOfShinies(CancellationToken cancellationToken)
        {
            string handle = romHandleFor("Pokemon SoulSilver");
            using CancellationTokenSource stage = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Dictionary<Task<PokemonData?>, int> running = [];
            try
            {
                List<int> gameIdsReady = gameState.GameIds.Where(x => !x.Value).OrderBy(x => x.Key).Select(x => x.Key).ToList();
                for (int i = 0; i < gameIdsReady.Count() && i < maxEmulators; i++) {
                    if (stage.IsCancellationRequested)
                    {
                        break;
                    }
                    int gameId = gameIdsReady[i];
                    int placement = i;
                    gameState.Placements.Add(gameId, placement);
                    running.Add(ResumeHuntTask(handle, gameId, placement, stage.Token), gameId);
                    await Task.Delay(stagger);
                }
                int lastGameId = gameState.GameIds.OrderBy(x => x.Key).Select(x => x.Key).LastOrDefault(0);
                int lastPlacement = gameIdsReady.Count() - 1;
                if (gameIdsReady.Count() < maxEmulators)
                {
                    for (int i = 0; i < maxEmulators - gameIdsReady.Count(); i++)
                    {
                        if (stage.IsCancellationRequested)
                        {
                            break;
                        }
                        lastGameId++;
                        int gameId = lastGameId;
                        lastPlacement++;
                        int placement = lastPlacement;
                        running.Add(CreateAndHuntTask(handle, gameId, placement, stage.Token), gameId);
                        gameState.Placements.Add(gameId, placement);
                        gameState.GameIds.Add(gameId, false);
                        await save(gameState);
                        await Task.Delay(stagger);
                    }
                }
                while (running.Count > 0)
                {
                    Task<PokemonData?> done = await Task.WhenAny(running.Keys);
                    running.Remove(done, out int finishedGameId);
                    var (shiny, fault) = await OutcomeAsync(done, handle + finishedGameId, stage.Token);
                    if (fault is not null)
                    {
                        if (!stage.IsCancellationRequested || fault is StarterLeftOpenException)
                        {
                            // Retired, its position not refilled: a window left open there still holds that position's ports.
                            gameState.GameIds[finishedGameId] = true;
                            await save(gameState);
                        }
                    }
                    else if (shiny is not null)
                    {
                        await AlertAsync(shiny, handle + finishedGameId, $"found and saved on {handle + finishedGameId}");
                        gameState.PokemonData.Add(new StarterPokemonData() { Game = handle, GameId = finishedGameId.ToString(), PokemonData = shiny });
                        gameState.GameIds[finishedGameId] = true;
                        if (IsComplete())
                        {
                            gameState.State = ShinyStarterStates.Finished;
                        }
                        await save(gameState);
                        if (gameState.State == ShinyStarterStates.Finished)
                        {
                            await stage.CancelAsync();
                        }
                        else if (!stage.IsCancellationRequested)
                        {
                            int placement = gameState.Placements[finishedGameId];
                            List<int> readyGameIds = gameState.GameIds.Where(x => !x.Value && !gameState.Placements.ContainsKey(x.Key)).Select(x => x.Key).OrderBy(x => x).ToList();
                            if(readyGameIds.Count() > 0)
                            {
                                int gameId = readyGameIds[0];
                                gameState.Placements.Add(gameId, placement);
                                running.Add(ResumeHuntTask(handle, gameId, placement, stage.Token), gameId);
                            }
                            else
                            {
                                int gameId = gameState.GameIds.Select(x => x.Key).OrderBy(x => x).LastOrDefault(0) + 1;
                                running.Add(CreateAndHuntTask(handle, gameId, placement, stage.Token), gameId);
                                gameState.Placements.Add(gameId, placement);
                                gameState.GameIds.Add(gameId, false);
                                await save(gameState);
                            }
                        }
                    }
                }
                if (!stage.IsCancellationRequested)
                {
                    throw new InvalidOperationException("Every SoulSilver emulator stopped with an error; the log names each.");
                }
            }
            finally
            {
                await stage.CancelAsync();
                await ((Task)Task.WhenAll(running.Keys)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        private async Task<(PokemonData? Shiny, Exception? Fault)> OutcomeAsync(Task<PokemonData?> placement, string copy, CancellationToken stage)
        {
            try
            {
                return (await placement, null);
            }
            catch (OperationCanceledException) when (stage.IsCancellationRequested)
            {
                return (null, null);
            }
            catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or IOException or UnauthorizedAccessException or TimeoutException or OperationCanceledException)
            {
                logger.LogError(ex, "[ShinyStarter] {Copy} stopped with an error.", copy);
                if (ex is StarterLeftOpenException { Shiny: var shiny })
                {
                    await SendAsync(() => notifyStop($"{copy} stopped and its window is left open: {ex.Message}" + (shiny is null ? ""
                        : $" A shiny {shiny.Name} (PID {shiny.PID:X8}) is in that game, not saved: take and save it by hand, then close the window.")), copy);
                    if (shiny is not null)
                    {
                        await AlertAsync(shiny, copy, $"found on {copy}, not saved: its window is left open");
                    }
                }
                return (null, ex);
            }
        }

        private Task AlertAsync(PokemonData shiny, string copy, string verb)
        {
            PersistPokemonData found = new() { PokemonData = shiny, Game = GameFlavor.HGSS, Phase = gameState.Name, GameFileName = copy };
            return SendAsync(() => alert(found, verb), copy);
        }

        private async Task SendAsync(Func<Task> send, string copy)
        {
            try
            {
                await send();
            }
            catch (ChannelClosedException ex)
            {
                logger.LogWarning(ex, "[ShinyStarter] A Discord message about {Copy} was not sent.", copy);
            }
        }

        private bool IsComplete()
        {
            bool[] found = new bool[3];
            foreach(var pokemon in gameState.PokemonData)
            {
                int species = pokemon.PokemonData.Species;
                if(species == 152)
                {
                    found[0] = true;
                }else if(species == 155)
                {
                    found[1] = true;
                }
                else if(species == 158)
                {
                    found[2] = true;
                }
            }
            return found[0] && found[1] && found[2];
        }

        private Task<PokemonData?> ResumeHuntTask(string handle, int gameId, int placement, CancellationToken token)
        {
            return Task.Run(() => hunt(handle, gameId, placement, token));
        }

        private Task<PokemonData?> CreateAndHuntTask(string handle, int gameId, int placement, CancellationToken token)
        {
            return Task.Run(async () => {
                await createSave(handle, gameId, placement);
                return await hunt(handle, gameId, placement, token);
            });
        }
    }
}
