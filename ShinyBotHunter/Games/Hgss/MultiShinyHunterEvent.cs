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
        private readonly Func<string, int, int, CancellationToken, Task<StarterFind?>> hunt;
        private readonly Func<PersistPokemonData, string, Task> alert;
        private readonly Func<string, Task> notifyStop;
        private readonly ILogger<MultiShinyHunterEvent> logger;
        private readonly Channel<TaskCompletionSource> resumes = Channel.CreateUnbounded<TaskCompletionSource>();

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
                    return await shinyStarterEventFactory.CreateEvent(bot, GameFlavor.HGSS).ExecuteWithResultAsync(new GameState { Profile = bot.Profile }, token);
                },
                alerts.NotifyTargetFoundAsync,
                alerts.NotifyStopAsync,
                logger)
        {
        }

        internal MultiShinyHunterEvent(int maxEmulators, TimeSpan stagger, Func<Task<ShinyStarterGameState>> load,
            Func<ShinyStarterGameState, Task> save, Func<string, string> romHandleFor,
            Func<string, int, int, Task> createSave,
            Func<string, int, int, CancellationToken, Task<StarterFind?>> hunt,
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
            return Task.FromResult<(IBotEvent Event, GameState State, string Name)>((ev, new GameState { Profile = profiles.Get(GameFlavor.HGSS), RefreshDashboard = start.Refresh }, "HGSS Shiny Starter Hunt"));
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
            if (state.State.TryPeek(out EventState top) && top == EventState.Resume)
            {
                TaskCompletionSource request = new(TaskCreationOptions.RunContinuationsAsynchronously);
                if (!resumes.Writer.TryWrite(request))
                {
                    throw new InvalidOperationException("The HGSS starter hunt has ended; nothing waits for Resume.");
                }
                await request.Task;
                return [];
            }

            try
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
                        await HuntFirstShiny(state, cancellationToken);
                    }
                    else if(gameState.State == ShinyStarterStates.HuntRestOfShinies)
                    {
                        await HuntRestOfShinies(state, cancellationToken);
                    }
                }
                return gameState.PokemonData;
            }
            finally
            {
                EndResumes();
            }
        }

        private void EndResumes()
        {
            resumes.Writer.TryComplete();
            while (resumes.Reader.TryRead(out TaskCompletionSource? request))
            {
                request.TrySetException(new InvalidOperationException("The HGSS starter hunt ended before this Resume was read; the log names why."));
            }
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

        private async Task HuntFirstShiny(GameState shown, CancellationToken cancellationToken)
        {
            string handle = romHandleFor("Pokemon HeartGold");
            using CancellationTokenSource stage = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Dictionary<Task<StarterFind?>, int> running = [];
            List<(StarterFind Find, int GameId, string Copy)> parked = [];
            try
            {
                for (int i = 0; i < maxEmulators; i++)
                {
                    running.Add(hunt(handle, i + 1, i, stage.Token), i + 1);
                    await Task.Delay(stagger);
                }
                StarterLeftOpenException? leftOpen = null;
                Task<bool>? resumeWait = null;
                while (running.Count > 0 || parked.Count > 0)
                {
                    if (parked.Count > 0)
                    {
                        resumeWait ??= resumes.Reader.WaitToReadAsync(cancellationToken).AsTask();
                    }
                    Task done = await Task.WhenAny(parked.Count > 0 ? running.Keys.Append<Task>(resumeWait!) : running.Keys);
                    if (done == resumeWait)
                    {
                        resumeWait = null;
                        await (done.IsCanceled ? LeaveParkedAsync(parked, "the hunt was cancelled") : ResumeParkedAsync(shown, parked, Record));
                        continue;
                    }
                    running.Remove((Task<StarterFind?>)done, out int gameId);
                    var (find, fault) = await OutcomeAsync((Task<StarterFind?>)done, handle + gameId, stage.Token);
                    if (fault is StarterLeftOpenException open)
                    {
                        leftOpen ??= open;
                        await stage.CancelAsync();
                    }
                    else if (find is { Stop: null })
                    {
                        await AlertAsync(find.Shiny.PokemonData, handle + gameId, $"found and saved on {handle + gameId}");
                        await Record(gameId, find.Shiny.PokemonData);
                        await stage.CancelAsync();
                    }
                    else if (find is not null)
                    {
                        await ParkAsync(shown, parked, find, gameId, handle + gameId);
                        await stage.CancelAsync();
                    }
                }
                if (leftOpen is not null)
                {
                    ExceptionDispatchInfo.Throw(leftOpen);
                }
                if (!stage.IsCancellationRequested)
                {
                    throw new InvalidOperationException("Every HeartGold emulator stopped with an error; the log names each.");
                }
            }
            finally
            {
                await stage.CancelAsync();
                if (parked.Count > 0)
                {
                    await LeaveParkedAsync(parked, "the hunt stopped");
                }
                await ((Task)Task.WhenAll(running.Keys)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }

            async Task Record(int gameId, PokemonData shiny)
            {
                gameState.PokemonData.Add(new StarterPokemonData() { PokemonData = shiny, Game = handle, GameId = gameId.ToString() });
                gameState.State = ShinyStarterStates.HuntRestOfShinies;
                await save(gameState);
            }
        }

        private async Task HuntRestOfShinies(GameState shown, CancellationToken cancellationToken)
        {
            string handle = romHandleFor("Pokemon SoulSilver");
            using CancellationTokenSource stage = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Dictionary<Task<StarterFind?>, int> running = [];
            List<(StarterFind Find, int GameId, string Copy)> parked = [];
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
                Task<bool>? resumeWait = null;
                while (running.Count > 0 || parked.Count > 0)
                {
                    if (parked.Count > 0)
                    {
                        resumeWait ??= resumes.Reader.WaitToReadAsync(cancellationToken).AsTask();
                    }
                    Task done = await Task.WhenAny(parked.Count > 0 ? running.Keys.Append<Task>(resumeWait!) : running.Keys);
                    if (done == resumeWait)
                    {
                        resumeWait = null;
                        await (done.IsCanceled ? LeaveParkedAsync(parked, "the hunt was cancelled") : ResumeParkedAsync(shown, parked, Record));
                        continue;
                    }
                    running.Remove((Task<StarterFind?>)done, out int finishedGameId);
                    var (find, fault) = await OutcomeAsync((Task<StarterFind?>)done, handle + finishedGameId, stage.Token);
                    if (fault is not null)
                    {
                        if (!stage.IsCancellationRequested || fault is StarterLeftOpenException)
                        {
                            // Retired, its position not refilled: a window left open there still holds that position's ports.
                            gameState.GameIds[finishedGameId] = true;
                            await save(gameState);
                        }
                    }
                    else if (find is { Stop: null })
                    {
                        await AlertAsync(find.Shiny.PokemonData, handle + finishedGameId, $"found and saved on {handle + finishedGameId}");
                        await Record(finishedGameId, find.Shiny.PokemonData);
                    }
                    else if (find is not null)
                    {
                        await ParkAsync(shown, parked, find, finishedGameId, handle + finishedGameId);
                        gameState.GameIds[finishedGameId] = true;
                        await save(gameState);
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
                if (parked.Count > 0)
                {
                    await LeaveParkedAsync(parked, "the hunt stopped");
                }
                await ((Task)Task.WhenAll(running.Keys)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }

            async Task Record(int finishedGameId, PokemonData shiny)
            {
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

        private async Task ParkAsync(GameState shown, List<(StarterFind Find, int GameId, string Copy)> parked, StarterFind find, int gameId, string copy)
        {
            PokemonData shiny = find.Shiny.PokemonData;
            parked.Add((find, gameId, copy));
            await AlertAsync(shiny, copy, $"found on {copy}, not saved: waiting for Resume");
            await SendAsync(() => notifyStop($"{copy} stopped before the shiny {shiny.Name} (PID {shiny.PID:X8}) was saved: {find.Stop} Its window is left open and it is not recorded as caught. " +
                "If it is not in your party, take it by hand; then stand in the field and press Resume."), copy);
            if (parked.Count == 1)
            {
                shown.State.Push(EventState.Waiting);
                await shown.RefreshDashboard!();
            }
        }

        private async Task ResumeParkedAsync(GameState shown, List<(StarterFind Find, int GameId, string Copy)> parked, Func<int, PokemonData, Task> record)
        {
            resumes.Reader.TryRead(out TaskCompletionSource? read);
            TaskCompletionSource request = read!;
            try
            {
                foreach (var entry in parked.ToList())
                {
                    PokemonData shiny = entry.Find.Shiny.PokemonData;
                    if (await entry.Find.SaveAgain() is { } stop)
                    {
                        await SendAsync(() => notifyStop($"{entry.Copy}: Resume did not save the shiny {shiny.Name}: {stop} It still waits for Resume."), entry.Copy);
                    }
                    else
                    {
                        parked.Remove(entry);
                        await record(entry.GameId, shiny);
                    }
                }
                if (parked.Count == 0)
                {
                    shown.State.Pop();
                    await shown.RefreshDashboard!();
                }
                request.TrySetResult();
            }
            finally
            {
                request.TrySetException(new InvalidOperationException("The HGSS starter hunt stopped during this Resume; the log names why."));
            }
        }

        private async Task LeaveParkedAsync(List<(StarterFind Find, int GameId, string Copy)> parked, string why)
        {
            foreach (var (find, _, copy) in parked)
            {
                PokemonData shiny = find.Shiny.PokemonData;
                logger.LogError("[ShinyStarter] {Copy}: {Why} with the shiny {Name} (PID {Pid:X8}) not saved; its window is left open.", copy, why, shiny.Name, shiny.PID);
                await SendAsync(() => notifyStop($"{copy}: {why} with the shiny {shiny.Name} (PID {shiny.PID:X8}) not saved. Its window is left open and it is not recorded as caught: " +
                    "take and save it by hand, then close the window."), copy);
            }
            parked.Clear();
        }

        private async Task<(StarterFind? Find, Exception? Fault)> OutcomeAsync(Task<StarterFind?> placement, string copy, CancellationToken stage)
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

        private Task<StarterFind?> ResumeHuntTask(string handle, int gameId, int placement, CancellationToken token)
        {
            return Task.Run(() => hunt(handle, gameId, placement, token));
        }

        private Task<StarterFind?> CreateAndHuntTask(string handle, int gameId, int placement, CancellationToken token)
        {
            return Task.Run(async () => {
                await createSave(handle, gameId, placement);
                return await hunt(handle, gameId, placement, token);
            });
        }
    }
}
