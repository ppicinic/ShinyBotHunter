using Microsoft.Extensions.Options;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;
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

        public MultiShinyHunterEvent(IOptions<ApplicationSettings> appSettings, BotFactory botFactory, HgssShinyStarterEventFactory shinyStarterEventFactory, ShinyStarterStateStore store, RomInfoService romInfoService, ILogger<MultiShinyHunterEvent> logger)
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
                        throw new InvalidOperationException(stop);
                    }
                    return find?.Shiny.PokemonData;
                },
                logger)
        {
        }

        internal MultiShinyHunterEvent(int maxEmulators, TimeSpan stagger, Func<Task<ShinyStarterGameState>> load,
            Func<ShinyStarterGameState, Task> save, Func<string, string> romHandleFor,
            Func<string, int, int, Task> createSave,
            Func<string, int, int, CancellationToken, Task<PokemonData?>> hunt,
            ILogger<MultiShinyHunterEvent> logger)
        {
            this.maxEmulators = maxEmulators;
            this.stagger = stagger;
            this.load = load;
            this.save = save;
            this.romHandleFor = romHandleFor;
            this.createSave = createSave;
            this.hunt = hunt;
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
            CancellationTokenSource cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            List<Task<PokemonData?>> tasks = new List<Task<PokemonData?>>();
            for (int i = 0; i < maxEmulators; i++)
            {
                tasks.Add(hunt(romHandleFor("Pokemon HeartGold"), i + 1, i, cancellationTokenSource.Token));
                await Task.Delay(stagger);
            }
            var task = await Task.WhenAny(tasks);
            try
            {
                var pokemonData = await task;
                if (pokemonData is not null)
                {
                    gameState.PokemonData.Add(new StarterPokemonData() { PokemonData = pokemonData, Game = romHandleFor("Pokemon HeartGold"), GameId = (tasks.IndexOf(task) + 1).ToString() });
                    gameState.State = ShinyStarterStates.HuntRestOfShinies;
                    await save(gameState);
                    await cancellationTokenSource.CancelAsync();
                    await Task.WhenAll(tasks);
                }
                else
                {
                    await ((Task)Task.WhenAll(tasks)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }
            }
            catch (OperationCanceledException) when (cancellationTokenSource.IsCancellationRequested)
            {
                await cancellationTokenSource.CancelAsync();
                await ((Task)Task.WhenAll(tasks)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        private async Task HuntRestOfShinies(CancellationToken cancellationToken)
        {
            Channel<StarterPokemonData> channel = Channel.CreateUnbounded<StarterPokemonData>();
            CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
            // Locked with each start: StopAsync cancels, then copies it, so a placement is either copied or never started.
            List<Task> placements = new List<Task>();
            bool Place(Func<Task> start)
            {
                lock (placements)
                {
                    if (cancellationTokenSource.IsCancellationRequested)
                    {
                        return false;
                    }
                    placements.Add(start());
                    return true;
                }
            }
            async Task StopAsync()
            {
                await cancellationTokenSource.CancelAsync();
                Task[] running;
                lock (placements) { running = placements.ToArray(); }
                await Task.WhenAll(running).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                channel.Writer.TryComplete();
            }
            using CancellationTokenRegistration stopOnCancel = cancellationToken.Register(() => _ = StopAsync());
            List<int> gameIdsReady = gameState.GameIds.Where(x => !x.Value).OrderBy(x => x.Key).Select(x => x.Key).ToList();
            for (int i = 0; i < gameIdsReady.Count() && i < maxEmulators; i++) {
                int gameId = gameIdsReady[i];
                int placement = i;
                gameState.Placements.Add(gameId, placement);
                Place(() => ResumeHuntTask(gameId, placement, channel, cancellationTokenSource.Token));
                await Task.Delay(stagger);
            }
            int lastGameId = gameState.GameIds.OrderBy(x => x.Key).Select(x => x.Key).LastOrDefault(0);
            int lastPlacement = gameIdsReady.Count() - 1;
            if (gameIdsReady.Count() < maxEmulators)
            {
                for (int i = 0; i < maxEmulators - gameIdsReady.Count(); i++)
                {
                    lastGameId++;
                    int gameId = lastGameId;
                    lastPlacement++;
                    int placement = lastPlacement;
                    if (Place(() => CreateAndHuntTask(gameId, placement, channel, cancellationTokenSource.Token)))
                    {
                        gameState.Placements.Add(gameId, placement);
                        gameState.GameIds.Add(gameId, false);
                        await save(gameState);
                    }
                    await Task.Delay(stagger);
                }
            }
            bool complete = false;
            await foreach (var item in channel.Reader.ReadAllAsync())
            {
                gameState.PokemonData.Add(item);
                int finishedGameId = Int32.Parse(item.GameId);
                gameState.GameIds[finishedGameId] = true;
                await save(gameState);
                if (IsComplete())
                {
                    if (!complete)
                    {
                        complete = true;
                        gameState.State = ShinyStarterStates.Finished;
                        await save(gameState);
                        await StopAsync();
                    }
                }else
                {
                    int placement = gameState.Placements[Int32.Parse(item.GameId)];
                    List<int> readyGameIds = gameState.GameIds.Where(x => !x.Value && !gameState.Placements.ContainsKey(x.Key)).Select(x => x.Key).OrderBy(x => x).ToList();
                    if(readyGameIds.Count() > 0)
                    {
                        int gameId = readyGameIds[0];
                        gameState.Placements.Add(gameId, placement);
                        Place(() => ResumeHuntTask(gameId, placement, channel, cancellationTokenSource.Token));
                    }
                    else
                    {
                        int gameId = gameState.GameIds.Select(x => x.Key).OrderBy(x => x).LastOrDefault(0) + 1;
                        if (Place(() => CreateAndHuntTask(gameId, placement, channel, cancellationTokenSource.Token)))
                        {
                            gameState.Placements.Add(gameId, placement);
                            gameState.GameIds.Add(gameId, false);
                            await save(gameState);
                        }
                    }
                }
            }
            gameState.State = ShinyStarterStates.Finished;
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

        private Task ResumeHuntTask(int gameId, int placement, Channel<StarterPokemonData> channel, CancellationToken token)
        {
            return Task.Run(async () =>
            {
                var pokemonData = await hunt(romHandleFor("Pokemon SoulSilver"), gameId, placement, token);
                if (pokemonData is not null)
                {
                    await channel.Writer.WriteAsync(new StarterPokemonData() { Game = romHandleFor("Pokemon SoulSilver"), GameId = gameId.ToString(), PokemonData = pokemonData });
                }
            });
        }

        private Task CreateAndHuntTask(int gameId, int placement, Channel<StarterPokemonData> channel, CancellationToken token)
        {
            return Task.Run(async () => {
                await createSave(romHandleFor("Pokemon SoulSilver"), gameId, placement);
                var pokemonData = await hunt(romHandleFor("Pokemon SoulSilver"), gameId, placement, token);
                if (pokemonData is not null)
                {
                    await channel.Writer.WriteAsync(new StarterPokemonData() { Game = romHandleFor("Pokemon SoulSilver"), GameId = gameId.ToString(), PokemonData = pokemonData });
                }
            });
        }
    }
}
