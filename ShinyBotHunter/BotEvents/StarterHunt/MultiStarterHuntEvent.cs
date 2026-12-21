using Microsoft.Extensions.Options;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using System.Threading.Channels;

namespace ShinyBotHunter.BotEvents.StarterHunt
{
    // A copy whose save is a shiny, parked or saved, is never allocated to a hunt again: reusing it would overwrite
    // that save. Retired copies are persisted; parked ones are excluded while parked.
    public class MultiStarterHuntEvent : AbstractBotEvent<PokemonData?>
    {
        private readonly StarterHuntConfig config;
        private readonly int emulatorsPerWave;
        private readonly IReadOnlyList<StarterHuntEntry> queue;
        private readonly int emulatorBudget;
        private readonly GameFlavor flavor;
        private readonly Func<StarterHuntEntry, int, int, Task<(string GameName, IBot Bot, AbstractBotEvent<PokemonData?> Hunt)>> open;
        private readonly Func<GameFlavor, string, Task<StarterHuntGameState>> load;
        private readonly Func<StarterHuntGameState, Task> save;
        private readonly Func<GameFlavor, Task<IReadOnlyList<string>>> retiredCopies;
        private readonly Func<GameFlavor, string, PendingShiny, Task> addPending;
        private readonly Func<GameFlavor, string, Task> retire;
        private readonly Func<GameFlavor, string, CompletedFind, Task> markCompleted;
        private readonly Func<PersistPokemonData, Task> alert;
        private readonly Func<string, Task> notifyStop;
        private readonly ILogger<MultiStarterHuntEvent> logger;

        private sealed record ParkedShiny(
            string Starter, string Milestone, IBot Bot, AbstractBotEvent<PokemonData?> Hunt, GameState HuntState, string CopyHandle, int Position);

        private readonly object gate = new();
        private readonly List<ParkedShiny> parked = new();
        private readonly HashSet<int> positionsInUse = new();
        // Written and read under gate.
        private bool queueDone;
        private readonly List<string> leftOpen = new();

        private GameState? sharedState;
        private TaskCompletionSource resumeHappened = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int[] BotPositions
        {
            get { lock (gate) { return positionsInUse.Count == 0 ? new[] { 0 } : positionsInUse.ToArray(); } }
        }

        // Stays true once true: nothing parks after the queue loop and only Resume shrinks parked. A Resume while the
        // last wave is still closing its losing emulators finds it false, and the hunt ends moments later.
        public bool QueueFinished
        {
            get { lock (gate) { return queueDone && parked.Count == 0; } }
        }

        public PokemonData? Result { get; private set; }

        public MultiStarterHuntEvent(IReadOnlyList<StarterHuntEntry> queue,
            int emulatorsPerWave, int emulatorBudget, GameFlavor flavor, StarterHuntConfig config, IServiceProvider provider)
            : this(queue, emulatorsPerWave, emulatorBudget, flavor, config,
                Opener(config, provider),
                provider.GetRequiredService<StarterHuntStateStore>().LoadOrCreateAsync,
                provider.GetRequiredService<StarterHuntStateStore>().SaveAsync,
                provider.GetRequiredService<StarterHuntStateStore>().GetRetiredCopiesAsync,
                provider.GetRequiredService<StarterHuntStateStore>().AddPendingShinyAsync,
                provider.GetRequiredService<StarterHuntStateStore>().RetireCopyAsync,
                provider.GetRequiredService<StarterHuntStateStore>().MarkStarterCompletedAsync,
                provider.GetRequiredService<ShinyAlertService>().NotifyTargetFoundAsync,
                provider.GetRequiredService<ShinyAlertService>().NotifyStopAsync,
                provider.GetRequiredService<ILogger<MultiStarterHuntEvent>>())
        {
        }

        internal MultiStarterHuntEvent(IReadOnlyList<StarterHuntEntry> queue,
            int emulatorsPerWave, int emulatorBudget, GameFlavor flavor, StarterHuntConfig config,
            Func<StarterHuntEntry, int, int, Task<(string GameName, IBot Bot, AbstractBotEvent<PokemonData?> Hunt)>> open,
            Func<GameFlavor, string, Task<StarterHuntGameState>> load, Func<StarterHuntGameState, Task> save,
            Func<GameFlavor, Task<IReadOnlyList<string>>> retiredCopies, Func<GameFlavor, string, PendingShiny, Task> addPending,
            Func<GameFlavor, string, Task> retire, Func<GameFlavor, string, CompletedFind, Task> markCompleted,
            Func<PersistPokemonData, Task> alert, Func<string, Task> notifyStop, ILogger<MultiStarterHuntEvent> logger)
        {
            this.queue = queue;
            this.emulatorsPerWave = emulatorsPerWave;
            this.emulatorBudget = emulatorBudget;
            this.flavor = flavor;
            this.config = config;
            this.open = open;
            this.load = load;
            this.save = save;
            this.retiredCopies = retiredCopies;
            this.addPending = addPending;
            this.retire = retire;
            this.markCompleted = markCompleted;
            this.alert = alert;
            this.notifyStop = notifyStop;
            this.logger = logger;
        }

        private static Func<StarterHuntEntry, int, int, Task<(string GameName, IBot Bot, AbstractBotEvent<PokemonData?> Hunt)>> Opener(
            StarterHuntConfig config, IServiceProvider provider)
        {
            config.Validate();
            // Owned by this hunt, so it gates this wave's emulators and nothing else on the machine.
            SemaphoreSlim launchGate = new(config.ConcurrentLaunches, config.ConcurrentLaunches);
            BotFactory botFactory = provider.GetRequiredService<BotFactory>();
            return async (entry, copyId, position) =>
            {
                GameContext context = botFactory.BuildGameContext(entry.RomHandle, copyId, position);
                IBot bot = botFactory.CreateBot(context);
                try
                {
                    return (context.GameName, bot, new StarterHuntEvent(bot, context, entry, config, launchGate, provider));
                }
                catch
                {
                    await bot.DisposeAsync();
                    throw;
                }
            };
        }

        public override async Task<PokemonData?> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            // Re-entered by Resume while the main run below still goes, so this call only settles one shiny.
            if (state.State.Count > 0 && state.State.Peek() == EventState.Resume)
            {
                await ResumeOldestAsync();
                return Result;
            }

            sharedState = state;
            // Each entry's done record is kept under its own milestone; on Ruby and Sapphire each entry has the hunt's.
            var progressByMilestone = new Dictionary<string, StarterHuntGameState>();
            foreach (string milestone in queue.Select(e => e.PhaseName).Distinct())
            {
                StarterHuntGameState progress = await load(flavor, milestone);
                ReportAndClearStalePending(progress);
                await save(progress);
                progressByMilestone[milestone] = progress;
            }

            try
            {
                foreach (StarterHuntEntry entry in queue)
                {
                    if (StarterHuntStateStore.IsDone(progressByMilestone[entry.PhaseName], entry.Starter))
                    {
                        logger.LogInformation("[StarterHunt] {Starter} is already caught for '{Phase}'; skipping.", entry.Starter, entry.PhaseName);
                        continue;
                    }

                    await HuntOneStarterAsync(entry, cancellationToken);
                    if (cancellationToken.IsCancellationRequested) break;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "[StarterHunt] The queue stopped with an error; {Parked} parked shiny battle(s) stay for Resume.", CountParked());
                await WaitForParkedAsync(cancellationToken);
                throw;
            }
            await WaitForParkedAsync(cancellationToken);

            SetDashboardState(EventState.Complete);
            logger.LogInformation("[StarterHunt] Queue finished.");
            return Result;
        }

        private async Task WaitForParkedAsync(CancellationToken cancellationToken)
        {
            lock (gate) { queueDone = true; }

            // The event stays alive until the last Resume, so the parked emulators stay owned.
            while (!cancellationToken.IsCancellationRequested)
            {
                Task waiter;
                lock (gate)
                {
                    if (parked.Count == 0) break;
                    waiter = resumeHappened.Task;
                }
                logger.LogInformation("[StarterHunt] {Parked} shiny battle(s) waiting to be played out and resumed.", CountParked());
                await waiter.WaitAsync(cancellationToken);
            }
        }

        private async Task HuntOneStarterAsync(StarterHuntEntry entry, CancellationToken cancellationToken)
        {
            // Parked emulators keep their slots, so a deep queue narrows the waves rather than exceed the budget.
            int waveSize = 0;
            while (!cancellationToken.IsCancellationRequested)
            {
                Task waiter;
                lock (gate)
                {
                    waveSize = Math.Min(emulatorsPerWave, emulatorBudget - parked.Count - leftOpen.Count);
                    if (waveSize >= 1) break;
                    waiter = resumeHappened.Task;
                }
                logger.LogInformation("[StarterHunt] All emulator slots are held by parked shinies or windows left open; resume a parked shiny to continue, or stop the hunt if none is parked.");
                await waiter.WaitAsync(cancellationToken);
            }
            if (cancellationToken.IsCancellationRequested) return;

            IReadOnlyList<string> retired = await retiredCopies(flavor);
            List<string> unavailable;
            lock (gate) { unavailable = retired.Concat(parked.Select(p => p.CopyHandle)).Concat(leftOpen).ToList(); }
            List<int> copyIds = StarterHuntStateStore.AllocateCopyIds(entry.RomHandle, waveSize, unavailable);

            logger.LogInformation(
                "[StarterHunt] Hunting {Starter} on {WaveSize} emulator(s) of {RomHandle}, copies [{Copies}].",
                entry.Starter, waveSize, entry.RomHandle, string.Join(", ", copyIds.Select(id => entry.RomHandle + id)));

            using var wave = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            // ConcurrentLaunches paces the boots; this delay only orders the runs, which do async work before the gate:
            // started at once they reach it, and tile the screen, in any order. It need only outlast a database trip.
            var runs = new List<Task<ParkedShiny?>>();
            foreach (int id in copyIds)
            {
                if (runs.Count > 0)
                {
                    await Task.Delay(config.LaunchOrderDelayMs, wave.Token);
                }
                runs.Add(RunOneAsync(entry, id, wave.Token));
            }

            // The first find cancels the wave, but a second emulator can find in the same instant: a real shiny, so it
            // parks too rather than being discarded or leaked as a paused emulator nothing tracks.
            bool waveCancelled = false;
            while (runs.Count > 0)
            {
                Task<ParkedShiny?> finished = await Task.WhenAny(runs);
                runs.Remove(finished);

                ParkedShiny? winner = null;
                try { winner = await finished; }
                catch (OperationCanceledException) { continue; }
                catch (StarterOnScreenException ex)
                {
                    logger.LogError(ex, "[StarterHunt] An emulator stopped with its window left open: ");
                    try
                    {
                        await notifyStop(ex.Message);
                    }
                    catch (ChannelClosedException sendFailure)
                    {
                        logger.LogWarning(sendFailure, "[StarterHunt] The Discord message for the window left open was not sent.");
                    }
                    continue;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "[StarterHunt] An emulator stopped with an error: ");
                    continue;
                }
                if (winner is null) continue;

                lock (gate) { parked.Add(winner); }
                Result = winner.HuntState.TargetPokemon?.PokemonData;
                SetDashboardState(EventState.Waiting);
                logger.LogInformation(
                    "[StarterHunt] Shiny {Starter} parked on {CopyHandle} (position {Position}). {Parked} waiting.",
                    entry.Starter, winner.CopyHandle, winner.Position, CountParked());

                if (!waveCancelled)
                {
                    waveCancelled = true;
                    logger.LogInformation("[StarterHunt] Stopping the {Starter} wave and moving on.", entry.Starter);
                    await wave.CancelAsync();
                }

                // After the park and the wave's stop, so a Discord failure or a slow send touches neither.
                await AlertParkedAsync(winner.HuntState.TargetPokemon!, winner.CopyHandle, alert, logger);
            }
        }

        // A failed alert is logged and the shiny stays parked.
        internal static async Task AlertParkedAsync(PersistPokemonData shiny, string copyHandle, Func<PersistPokemonData, Task> alert, ILogger logger)
        {
            try
            {
                await alert(new PersistPokemonData { PokemonData = shiny.PokemonData, Game = shiny.Game, Phase = shiny.Phase, GameFileName = copyHandle });
            }
            catch (ChannelClosedException ex)
            {
                logger.LogWarning(ex,
                    "[StarterHunt] The Discord alert for the shiny {Name} on {CopyHandle} was not sent; it stays parked.",
                    shiny.PokemonData.Name, copyHandle);
            }
        }

        private async Task<ParkedShiny?> RunOneAsync(StarterHuntEntry entry, int copyId, CancellationToken cancellationToken)
        {
            int position = ClaimPosition();
            IBot? bot = null;
            string? gameName = null;

            try
            {
                (gameName, bot, AbstractBotEvent<PokemonData?> hunt) = await open(entry, copyId, position);
                using var emulatorScope = logger.BeginScope("{emulator}", gameName);
                GameState huntState = new()
                {
                    Profile = bot.Profile,
                    Bot = bot,
                    Milestone = entry.PhaseName,
                    Target = new Target.ShinyTarget(),
                };

                PokemonData? shiny = await hunt.ExecuteWithResultAsync(huntState, cancellationToken);
                if (shiny is null)
                {
                    await bot.DisposeAsync();
                    ReleasePosition(position);
                    return null;
                }

                // The record reports the loss if the wait outlives the process. A failure is logged and swallowed: a
                // throw would hand the parked emulator to the cleanup below, which closes a live shiny.
                try
                {
                    await addPending(flavor, entry.PhaseName, new PendingShiny
                    {
                        Starter = entry.Starter,
                        RomHandle = gameName,
                        RecordingName = entry.RecordingName,
                        PID = shiny.PID,
                        Species = shiny.Species,
                        FoundUtc = DateTime.UtcNow,
                        PokemonData = shiny,
                    });
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex,
                        "[StarterHunt] Could not record the pending shiny on {GameName}. " +
                        "The emulator stays parked; a restart before Resume will not know about this one.",
                        gameName);
                }

                return new ParkedShiny(entry.Starter, entry.PhaseName, bot, hunt, huntState, gameName, position);
            }
            catch (StarterOnScreenException)
            {
                lock (gate) { leftOpen.Add(gameName!); }
                throw;
            }
            catch
            {
                // Cancelled or crashed, the emulator goes with its run: left open, it is frozen mid-battle with the
                // starter on screen, looking like a find nothing collected.
                if (bot is not null) await bot.DisposeAsync();
                ReleasePosition(position);
                throw;
            }
        }

        // One parked shiny per Resume, oldest first: its battle has been played out by hand.
        private async Task ResumeOldestAsync()
        {
            ParkedShiny? oldest;
            lock (gate) { oldest = parked.FirstOrDefault(); }
            if (oldest is null)
            {
                logger.LogInformation("[StarterHunt] Nothing is parked; nothing to resume.");
                return;
            }

            logger.LogInformation("[StarterHunt] Resuming {Starter} on {CopyHandle}: saving.", oldest.Starter, oldest.CopyHandle);
            if (oldest.HuntState.State.Peek() != EventState.Complete)
            {
                oldest.HuntState.State.Push(EventState.Resume);
                await oldest.Hunt.ExecuteWithResultAsync(oldest.HuntState, CancellationToken.None);
            }

            // The copy's save file is now the shiny, so it may never host a hunt again.
            await retire(flavor, oldest.CopyHandle);
            PokemonData? caught = oldest.HuntState.TargetPokemon?.PokemonData;
            await markCompleted(flavor, oldest.Milestone, new CompletedFind
            {
                Starter = oldest.Starter,
                CopyHandle = oldest.CopyHandle,
                RecordingName = oldest.HuntState.TargetPokemon?.GameFileName,
                PID = caught?.PID ?? 0,
                Species = caught?.Species ?? 0,
                CaughtUtc = DateTime.UtcNow,
            });

            await oldest.Bot.DisposeAsync();
            int remaining;
            lock (gate)
            {
                parked.Remove(oldest);
                positionsInUse.Remove(oldest.Position);
                remaining = parked.Count;
                resumeHappened.TrySetResult();
                resumeHappened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            logger.LogInformation("[StarterHunt] {Starter} saved on {CopyHandle}. {Remaining} still parked.", oldest.Starter, oldest.CopyHandle, remaining);
            SetDashboardState(remaining > 0 ? EventState.Waiting : EventState.Running);
        }

        private void ReportAndClearStalePending(StarterHuntGameState progress)
        {
            foreach (PendingShiny lost in progress.PendingShinies)
            {
                logger.LogInformation(
                    "[StarterHunt] Discarding a shiny {Starter} (PID {Pid:X8}) on {RomHandle} " +
                    "left unsaved by an earlier run; its emulator is gone.",
                    lost.Starter, lost.PID, lost.RomHandle);
            }
            progress.PendingShinies.Clear();
        }

        private int CountParked() { lock (gate) { return parked.Count; } }

        private int ClaimPosition()
        {
            lock (gate)
            {
                int position = 0;
                while (positionsInUse.Contains(position)) position++;
                positionsInUse.Add(position);
                return position;
            }
        }

        private void ReleasePosition(int position) { lock (gate) { positionsInUse.Remove(position); } }

        // Waiting is what surfaces the Resume button, so it is set exactly while at least one shiny is parked.
        private void SetDashboardState(EventState newState)
        {
            GameState? shared = sharedState;
            if (shared is null) return;
            lock (gate)
            {
                if (shared.State.Count > 0) shared.State.Pop();
                shared.State.Push(newState);
            }

            // The dashboard refetches its actions only when a state push arrives; without one the Resume button stays
            // hidden until the user switches tabs.
            _ = shared.RefreshDashboard!();
        }

        internal static Task<(IBotEvent Event, GameState State, string Name)> StartShinyStarterHuntAsync(HuntStart start)
        {
            NewEventArguments args = start.Args;
            IServiceProvider provider = start.Provider;
            if (start.Slots.Count != 0)
            {
                throw new InvalidOperationException("The shiny starter hunt manages its own emulators, so it has to be the only thing running.");
            }

            List<NewEventLegArguments> rawEntries;
            if (args.Legs is { Count: > 0 })
            {
                rawEntries = args.Legs;
            }
            else if (!string.IsNullOrWhiteSpace(args.GameName) && !string.IsNullOrWhiteSpace(args.Starter))
            {
                rawEntries = [new NewEventLegArguments { GameName = args.GameName, Starter = args.Starter, RecordingName = args.RecordingName }];
            }
            else
            {
                throw new ArgumentException("At least one starter entry (game + starter) is required for the shiny starter hunt.");
            }

            RomInfoService romInfoService = provider.GetRequiredService<RomInfoService>();
            GameProfiles profiles = provider.GetRequiredService<GameProfiles>();
            var roms = new List<RomInfo>();
            foreach (NewEventLegArguments raw in rawEntries)
            {
                if (string.IsNullOrWhiteSpace(raw.GameName)) throw new ArgumentException("Every starter entry must pick a game.");
                if (string.IsNullOrWhiteSpace(raw.Starter)) throw new ArgumentException("Every starter entry must pick a starter.");

                RomInfo rom = romInfoService.GetByHandle(raw.GameName)
                    ?? throw new ArgumentException($"No ROM named '{raw.GameName}' was found.");
                if (rom.Flavor is not { } flavor)
                {
                    throw new ArgumentException(
                        $"Shiny Starter Hunt needs {nameof(GameCapabilities.HasSoftResetStarterHunt)}; '{raw.GameName}' is {rom.DisplayName}, which has no game profile.");
                }
                start.RequireCapability(profiles.Get(flavor));
                roms.Add(rom);
            }
            if (roms.Select(r => r.Flavor).Distinct().Count() > 1)
            {
                throw new ArgumentException("One hunt takes its starters from one game: Ruby and Sapphire, Diamond and Pearl, or Platinum.");
            }

            RomInfo firstRom = roms[0];
            GameFlavor huntFlavor = firstRom.Flavor!.Value;
            GameProfile huntProfile = profiles.Get(huntFlavor);
            StarterHuntConfig config = StarterHuntConfig.Load(StarterHuntConfig.PathFor(huntFlavor));
            PokemonMetadataService metadata = provider.GetRequiredService<PokemonMetadataService>();
            List<StarterHuntEntry> entries = rawEntries.Select((raw, i) => MultiStarterHuntEvent.From(raw, roms[i], args.PhaseName, config,
                name => provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(huntFlavor, name)?.Location, huntProfile, metadata)).ToList();

            int budget = provider.GetRequiredService<IOptions<ApplicationSettings>>().Value.MaxEmulatorsFor(firstRom.Console.ToString());
            int requested = args.Emulators ?? 1;
            if (requested < 1 || requested > budget)
            {
                throw new ArgumentException($"Emulators must be between 1 and {budget} for {firstRom.Console}.");
            }

            var hunt = new MultiStarterHuntEvent(entries, requested, budget, huntFlavor, config, provider);

            var huntState = new GameState { Profile = huntProfile, RefreshDashboard = start.Refresh, Milestone = entries[0].PhaseName, Target = new ShinyTarget() };
            huntState.State.Push(EventState.Running);
            return Task.FromResult<(IBotEvent Event, GameState State, string Name)>((hunt, huntState, $"Shiny hunt: {string.Join(", ", entries.Select(e => e.Starter))}"));
        }

        // Throws an ArgumentException with Start's refusal; the box's game and starter are already checked present.
        internal static StarterHuntEntry From(NewEventLegArguments box, RomInfo rom, string? huntMilestone, StarterHuntConfig config,
            Func<string, string?> locationOf, GameProfile profile, PokemonMetadataService metadata)
        {
            string gameName = box.GameName!;
            string starter = box.Starter!;
            if (!config.StarterMacros.ContainsKey(starter))
            {
                string[] starters = config.StarterMacros.Keys.ToArray();
                string named = starters.Length == 1 ? starters[0] : $"{string.Join(", ", starters[..^1])} and {starters[^1]}";
                throw new ArgumentException($"{rom.Version} has {named}.");
            }
            string recordingName = string.IsNullOrWhiteSpace(box.RecordingName) ? gameName : box.RecordingName;
            bool requireFemale = box.RequireFemale ?? false;

            if (rom.Flavor == GameFlavor.RS)
            {
                if (!string.IsNullOrWhiteSpace(box.PhaseName) || !string.IsNullOrWhiteSpace(box.TrainerName)
                    || !string.IsNullOrWhiteSpace(box.TrainerGender) || !string.IsNullOrWhiteSpace(box.RivalName))
                {
                    throw new ArgumentException("Milestone per starter, trainer name, gender and rival name are for Diamond, Pearl and Platinum.");
                }
                if (string.IsNullOrWhiteSpace(huntMilestone)) throw new ArgumentException("A milestone must be chosen for the shiny starter hunt.");
                return new StarterHuntEntry(gameName, starter, recordingName, requireFemale, huntMilestone);
            }

            if (string.IsNullOrWhiteSpace(box.TrainerName)) throw new ArgumentException("Every Diamond, Pearl or Platinum starter needs a trainer name.");
            if (string.IsNullOrWhiteSpace(box.RivalName)) throw new ArgumentException("Every Diamond, Pearl or Platinum starter needs a rival name.");
            if (string.IsNullOrWhiteSpace(box.PhaseName)) throw new ArgumentException("Every Diamond, Pearl or Platinum starter needs a milestone.");
            if (!IsGameName(box.TrainerName)) throw new ArgumentException("TrainerName must be 1 to 7 letters or digits.");
            if (!IsGameName(box.RivalName)) throw new ArgumentException("RivalName must be 1 to 7 letters or digits.");
            string gender = string.IsNullOrEmpty(box.TrainerGender) ? "Boy" : box.TrainerGender;
            if (gender is not ("Boy" or "Girl")) throw new ArgumentException("TrainerGender must be Boy or Girl.");

            if (locationOf(box.PhaseName) is { } location)
            {
                StaticLocation place = MilestoneRows.FindMilestone(profile.Milestones, rom.Version, location)?.Static
                    ?? throw new ArgumentException("That milestone is not at a Diamond, Pearl or Platinum starter's place.");
                if (place.Species != metadata.GetPokemonMetadata(starter).Id)
                {
                    string species = metadata.GetPokemonMetadata(place.Species).PokemonName;
                    throw new ArgumentException($"That milestone is for {species} at {place.Name.Split(" - ")[0]}.");
                }
            }

            return new StarterHuntEntry(gameName, starter, recordingName, requireFemale, box.PhaseName, box.TrainerName, gender, box.RivalName);
        }

        private static bool IsGameName(string name) => name.Length is >= 1 and <= 7 && name.All(char.IsAsciiLetterOrDigit);
    }
}
