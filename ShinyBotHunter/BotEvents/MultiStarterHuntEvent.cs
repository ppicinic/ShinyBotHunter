using ShinyBotHunter.Bot;
using ShinyBotHunter.Context;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using System.Threading.Channels;

namespace ShinyBotHunter.BotEvents
{
    /// <summary>
    /// Hunts a queue of Ruby/Sapphire starters across several emulators.
    ///
    /// Each starter gets a wave of emulators racing on freshly allocated ROM copies. When one finds a
    /// keeper, that emulator is parked mid-battle for the player, the rest of its wave is torn down,
    /// and the next starter's wave begins on new copies -- so a hunt can be several starters deep
    /// with several shinies parked before the player has touched any of them.
    ///
    /// Resume settles one parked shiny per press, oldest first: the battle has been played out by
    /// hand, so it saves, records, retires that copy and closes that emulator. The dashboard's
    /// Waiting/Resume surface stays up whenever at least one shiny is parked.
    ///
    /// The rule underneath all of it: a copy whose save is a shiny -- parked or already saved -- is
    /// never allocated to a hunt again. Retired copies are persisted; parked ones are excluded for as
    /// long as they are parked. Reusing one would eventually overwrite the save that is the entire
    /// point of the exercise. The HGSS hunt enforces this with its GameIds map; this is the same
    /// intent carried over.
    /// </summary>
    public class MultiStarterHuntEvent : AbstractBotEvent<PokemonData?>
    {
        private readonly BotFactory botFactory;
        private readonly StarterHuntStateStore stateStore;
        private readonly ShinyAlertService alerts;
        private readonly IServiceProvider provider;
        private readonly StarterHuntConfig config;
        private readonly int emulatorsPerWave;
        private readonly IReadOnlyList<StarterHuntEntry> queue;
        private readonly int emulatorBudget;
        private readonly GameFlavor flavor;
        private readonly ILogger<MultiStarterHuntEvent> logger;

        private sealed record ParkedShiny(
            string Starter, string Milestone, IBot Bot, StarterHuntEvent Hunt, GameState HuntState, string CopyHandle, int Position);

        private readonly object gate = new();
        private readonly List<ParkedShiny> parked = new();
        private readonly HashSet<int> positionsInUse = new();
        // Written and read under gate.
        private bool queueDone;

        // Owned by this hunt, so it gates this wave's emulators and nothing else on the machine.
        private readonly SemaphoreSlim launchGate;
        private GameState? sharedState;
        private TaskCompletionSource resumeHappened = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int[] BotPositions
        {
            get { lock (gate) { return positionsInUse.Count == 0 ? new[] { 0 } : positionsInUse.ToArray(); } }
        }

        /// <summary>
        /// True once the queue loop is over and no shiny is parked. It stays true: nothing parks after the queue
        /// loop and only Resume shrinks <see cref="parked"/>, so the main run is ending and its teardown removes
        /// the entry. Accepted leftover race: a Resume pressed while the last wave is still closing its losing
        /// emulators finds this false, and the hunt ends moments later.
        /// </summary>
        public bool QueueFinished
        {
            get { lock (gate) { return queueDone && parked.Count == 0; } }
        }

        public PokemonData? Result { get; private set; }

        public MultiStarterHuntEvent(IReadOnlyList<StarterHuntEntry> queue,
            int emulatorsPerWave, int emulatorBudget, GameFlavor flavor, StarterHuntConfig config, IServiceProvider provider)
        {
            this.queue = queue;
            this.emulatorsPerWave = emulatorsPerWave;
            this.emulatorBudget = emulatorBudget;
            this.flavor = flavor;
            this.config = config;
            this.provider = provider;
            this.botFactory = provider.GetRequiredService<BotFactory>();
            this.stateStore = provider.GetRequiredService<StarterHuntStateStore>();
            this.alerts = provider.GetRequiredService<ShinyAlertService>();
            this.logger = provider.GetRequiredService<ILogger<MultiStarterHuntEvent>>();

            config.Validate();
            launchGate = new SemaphoreSlim(config.ConcurrentLaunches, config.ConcurrentLaunches);
        }

        public override async Task<PokemonData?> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            // Re-entered by the dashboard's Resume. The main run below is still going (or waiting on
            // its parked shinies), so this call only settles one of them and returns.
            if (state.State.Count > 0 && state.State.Peek() == EventState.Resume)
            {
                await ResumeOldestAsync();
                return Result;
            }

            sharedState = state;
            // Each entry's done record is kept under its own milestone; on Ruby and Sapphire every
            // entry carries the hunt's, so this is the one record it always was.
            var progressByMilestone = new Dictionary<string, StarterHuntGameState>();
            foreach (string milestone in queue.Select(e => e.PhaseName).Distinct())
            {
                StarterHuntGameState progress = await stateStore.LoadOrCreateAsync(flavor, milestone);
                ReportAndClearStalePending(progress);
                await stateStore.SaveAsync(progress);
                progressByMilestone[milestone] = progress;
            }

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
            lock (gate) { queueDone = true; }

            // Every starter is found or skipped; what remains is the player playing out the parked
            // battles. The event stays alive until the last Resume so those emulators stay owned.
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

            SetDashboardState(EventState.Complete);
            logger.LogInformation("[StarterHunt] Queue finished.");
            return Result;
        }

        /// <summary>Runs waves for one queue entry until an emulator parks with a keeper.</summary>
        private async Task HuntOneStarterAsync(StarterHuntEntry entry, CancellationToken cancellationToken)
        {
            // Parked emulators keep holding slots from the budget, so a deep queue narrows the waves
            // rather than exceeding what the machine was told it may run.
            int waveSize;
            while ((waveSize = Math.Min(emulatorsPerWave, emulatorBudget - CountParked())) < 1
                   && !cancellationToken.IsCancellationRequested)
            {
                logger.LogInformation("[StarterHunt] All emulator slots are held by parked shinies; resume one to continue.");
                await WaitForAResumeAsync(cancellationToken);
            }
            if (cancellationToken.IsCancellationRequested) return;

            // Never allocate a copy that is retired (its save is a caught shiny) or parked (its save
            // will be). This is the property the whole registry exists for.
            IReadOnlyList<string> retired = await stateStore.GetRetiredCopiesAsync(flavor);
            List<string> unavailable;
            lock (gate) { unavailable = retired.Concat(parked.Select(p => p.CopyHandle)).ToList(); }
            List<int> copyIds = StarterHuntStateStore.AllocateCopyIds(entry.RomHandle, waveSize, unavailable);

            logger.LogInformation(
                "[StarterHunt] Hunting {Starter} on {WaveSize} emulator(s) of {RomHandle}, copies [{Copies}].",
                entry.Starter, waveSize, entry.RomHandle, string.Join(", ", copyIds.Select(id => entry.RomHandle + id)));

            using var wave = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            // Runs queue on the launch gate, which lets only ConcurrentLaunches emulators boot at a
            // time. That replaced a fixed 5s stagger, which assumed a boot fits in five seconds and
            // at twenty emulators did not. The small delay that remains is a different thing: a run
            // does async work before it reaches the gate, so starting them all at once let them
            // arrive in whatever order those calls finished and the emulators tiled the screen in
            // no particular order.
            var runs = new List<Task<ParkedShiny?>>();
            foreach (int id in copyIds)
            {
                if (runs.Count > 0)
                {
                    await Task.Delay(config.LaunchOrderDelayMs, wave.Token);
                }
                runs.Add(RunOneAsync(entry, id, wave.Token));
            }

            // The first find ends the wave -- one starter, then the next. But a second emulator can
            // have found in the same instant, before the cancellation reached it, and in a real hunt
            // that is a genuine shiny: it parks too rather than being discarded or, worse, leaked as
            // a paused emulator nothing tracks. One find per STARTER is enforced by cancelling the
            // wave, not by throwing away concurrent winners.
            bool waveCancelled = false;
            while (runs.Count > 0)
            {
                Task<ParkedShiny?> finished = await Task.WhenAny(runs);
                runs.Remove(finished);

                ParkedShiny? winner = null;
                try { winner = await finished; }
                catch (OperationCanceledException) { continue; }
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
                await AlertParkedAsync(winner.HuntState.TargetPokemon!, winner.CopyHandle, alerts.NotifyTargetFoundAsync, logger);
            }
        }

        /// <summary>The Discord alert for one parked shiny, naming its copy; a failed alert is logged and the shiny stays parked.</summary>
        internal static async Task AlertParkedAsync(PersistPokemonData shiny, string copyHandle, Func<PersistPokemonData, string, Task> alert, ILogger logger)
        {
            try
            {
                await alert(shiny, $"found on {copyHandle}, waiting for its battle and Resume");
            }
            catch (ChannelClosedException ex)
            {
                logger.LogWarning(ex,
                    "[StarterHunt] The Discord alert for the shiny {Name} on {CopyHandle} was not sent; it stays parked.",
                    shiny.PokemonData.Name, copyHandle);
            }
        }

        /// <summary>One emulator's hunt on its own freshly allocated copy.</summary>
        private async Task<ParkedShiny?> RunOneAsync(StarterHuntEntry entry, int copyId, CancellationToken cancellationToken)
        {
            int position = ClaimPosition();
            IBot? bot = null;

            try
            {
                GameContext context = botFactory.BuildGameContext(entry.RomHandle, copyId, position);
                using var emulatorScope = logger.BeginScope("{emulator}", context.GameName);
                bot = botFactory.CreateBot(context);

                var hunt = new StarterHuntEvent(bot, context, entry, config, launchGate, provider);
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

                // Persisted before the player touches it: the wait can outlive the process, and the
                // record is what reports the loss if it does. But the record is bookkeeping and the
                // shiny is the point -- a failure here is logged and swallowed, because letting it
                // throw handed the parked emulator to the cleanup path, which closed a live shiny
                // over a serialization error.
                try
                {
                    StarterHuntGameState progress = await stateStore.LoadOrCreateAsync(flavor, entry.PhaseName);
                    progress.PendingShinies.Add(new PendingShiny
                    {
                        Starter = entry.Starter,
                        RomHandle = context.GameName,
                        RecordingName = entry.RecordingName,
                        PID = shiny.PID,
                        Species = shiny.Species,
                        FoundUtc = DateTime.UtcNow,
                        PokemonData = shiny,
                    });
                    await stateStore.SaveAsync(progress);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex,
                        "[StarterHunt] Could not record the pending shiny on {GameName}. " +
                        "The emulator stays parked; a restart before Resume will not know about this one.",
                        context.GameName);
                }

                return new ParkedShiny(entry.Starter, entry.PhaseName, bot, hunt, huntState, context.GameName, position);
            }
            catch
            {
                // Cancelled or crashed, the emulator goes with its run. Cleaning up only on
                // cancellation is how every cancelled wave stranded its losers: a run that died on
                // any other exception left EmuHawk open and frozen mid-battle, starter on screen,
                // looking exactly like a find nothing ever collected.
                if (bot is not null) await bot.DisposeAsync();
                ReleasePosition(position);
                throw;
            }
        }

        /// <summary>
        /// Settles the oldest parked shiny: the player has played the battle out, so save, record,
        /// retire the copy and close that emulator. One per press; the Waiting surface stays up while
        /// more are parked.
        /// </summary>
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
            oldest.HuntState.State.Push(EventState.Resume);
            await oldest.Hunt.ExecuteWithResultAsync(oldest.HuntState, CancellationToken.None);

            // The copy's save file is now the shiny. From this moment it may never host a hunt.
            await stateStore.RetireCopyAsync(flavor, oldest.CopyHandle);
            PokemonData? caught = oldest.HuntState.TargetPokemon?.PokemonData;
            await stateStore.MarkStarterCompletedAsync(flavor, oldest.Milestone, new CompletedFind
            {
                Starter = oldest.Starter,
                CopyHandle = oldest.CopyHandle,
                RecordingName = oldest.HuntState.TargetPokemon?.GameFileName,
                PID = caught?.PID ?? 0,
                Species = caught?.Species ?? 0,
                CaughtUtc = DateTime.UtcNow,
            });
            StarterHuntGameState progress = await stateStore.LoadOrCreateAsync(flavor, oldest.Milestone);
            progress.PendingShinies.RemoveAll(p => string.Equals(p.RomHandle, oldest.CopyHandle, StringComparison.OrdinalIgnoreCase));
            await stateStore.SaveAsync(progress);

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

        private async Task WaitForAResumeAsync(CancellationToken cancellationToken)
        {
            Task waiter;
            lock (gate) { waiter = resumeHappened.Task; }
            await waiter.WaitAsync(cancellationToken);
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

        /// <summary>
        /// What the dashboard sees. Waiting is what surfaces the Resume button, so it is set exactly
        /// while at least one shiny is parked.
        /// </summary>
        private void SetDashboardState(EventState newState)
        {
            GameState? shared = sharedState;
            if (shared is null) return;
            lock (gate)
            {
                if (shared.State.Count > 0) shared.State.Pop();
                shared.State.Push(newState);
            }

            // Mutating the stack changes nothing on screen by itself. The dashboard refetches its
            // actions when a state push arrives, so a park that does not broadcast leaves the Resume
            // button invisible until the user happens to switch tabs -- pushing here is what makes
            // it appear the moment a shiny parks.
            var botService = provider.GetRequiredService<BotService>();
            var hub = provider.GetRequiredService<Microsoft.AspNetCore.SignalR.IHubContext<ElectronHub, IElectronClient>>();
            _ = hub.Clients.All.ReceiveDashboardState(botService.GetBotDashboardState());
        }
    }
}
