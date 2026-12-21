using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.StarterHunt;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class MultiStarterHuntEventTests
    {
        private const string D1 = "Pokemon Diamond1";
        private const string D2 = "Pokemon Diamond2";
        private const string D3 = "Pokemon Diamond3";
        private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(5);
        private static readonly StarterHuntEntry Turtwig = new("Pokemon Diamond", "Turtwig", "Diamond", false, "1-1 Turtwig");
        private static readonly StarterHuntEntry Chimchar = new("Pokemon Diamond", "Chimchar", "Diamond", false, "1-2 Chimchar");
        private static readonly PokemonData ShinyTurtwig = new() { Species = 387, Name = "Turtwig", PID = 0x1234ABCD };

        private static MultiStarterHuntEvent Hunter(int emulatorsPerWave, int budget, FakeStarterQueue fake, params StarterHuntEntry[] queue) =>
            new(queue, emulatorsPerWave, budget, GameFlavor.DP, new StarterHuntConfig { LaunchOrderDelayMs = 0 },
                fake.Open, fake.Load, fake.Save, fake.Retired, fake.AddPending, fake.Retire, fake.MarkCompleted, fake.Alert, fake.NotifyStop, fake.Logger);

        private static Task Resume(MultiStarterHuntEvent hunter)
        {
            GameState resume = new() { Profile = FakeBot.DefaultProfile() };
            resume.State.Push(EventState.Resume);
            return hunter.ExecuteWithResultAsync(resume, CancellationToken.None);
        }

        [Fact]
        public async Task TwoFindsInOneWaveParkBothAndRecordEachPendingShiny()
        {
            FakeStarterQueue fake = new();
            TaskCompletionSource<PokemonData?> sameInstant = new(TaskCreationOptions.RunContinuationsAsynchronously);
            fake.For(Turtwig, D1).Result = sameInstant;
            fake.For(Turtwig, D2).Result = sameInstant;
            MultiStarterHuntEvent hunter = Hunter(2, 4, fake, Turtwig);

            var run = hunter.ExecuteWithResultAsync(fake.Shown, CancellationToken.None);
            await fake.For(Turtwig, D1).Started.Task.WaitAsync(HangGuard);
            await fake.For(Turtwig, D2).Started.Task.WaitAsync(HangGuard);
            sameInstant.SetResult(ShinyTurtwig);
            await fake.AlertsSeen(2).WaitAsync(HangGuard);

            Assert.False(hunter.QueueFinished);
            Assert.Equal([0, 1], hunter.BotPositions.Order());
            Assert.Equal([("1-1 Turtwig", D1), ("1-1 Turtwig", D2)], fake.Pending.Select(p => (p.Milestone, p.Shiny.RomHandle)).Order());
            Assert.All(fake.Pending, p => Assert.Equal(ShinyTurtwig.PID, p.Shiny.PID));
            Assert.False(fake.For(Turtwig, D1).Bot.Disposed);
            Assert.False(fake.For(Turtwig, D2).Bot.Disposed);

            await Resume(hunter).WaitAsync(HangGuard);
            await Resume(hunter).WaitAsync(HangGuard);
            await run.WaitAsync(HangGuard);

            List<(string Kind, string Detail)> calls = fake.Calls;
            Assert.Equal([("save", "1-1 Turtwig")], calls.Where(c => c.Kind == "save"));
            Assert.True(calls.IndexOf(("save", "1-1 Turtwig")) < calls.FindIndex(c => c.Kind == "open"));
            Assert.Equal([D1, D2], fake.Completions.Select(c => c.Find.CopyHandle).Order());
            Assert.Equal(2, fake.Alerts.Count);
            Assert.Equal([D1, D2], fake.Alerts.Select(a => a.GameFileName).Order());
            Assert.True(hunter.QueueFinished);
        }

        [Fact]
        public async Task AResumeSavesRetiresCompletesAndClosesTheOldest()
        {
            FakeStarterQueue fake = new();
            MultiStarterHuntEvent hunter = Hunter(1, 2, fake, Turtwig, Chimchar);

            var run = hunter.ExecuteWithResultAsync(fake.Shown, CancellationToken.None);
            await fake.For(Turtwig, D1).Started.Task.WaitAsync(HangGuard);
            fake.For(Turtwig, D1).Result.SetResult(ShinyTurtwig);
            await fake.For(Chimchar, D2).Started.Task.WaitAsync(HangGuard);
            Assert.Equal([0, 1], hunter.BotPositions.Order());
            Assert.False(fake.For(Turtwig, D1).Bot.Disposed);
            Assert.DoesNotContain(fake.Calls, c => c.Kind == "resume");

            await Resume(hunter).WaitAsync(HangGuard);

            Assert.Equal([("resume", D1), ("retire", D1), ("complete", D1)], fake.Calls.Where(c => c.Kind is "resume" or "retire" or "complete"));
            (string milestone, CompletedFind find) = Assert.Single(fake.Completions);
            Assert.Equal("1-1 Turtwig", milestone);
            Assert.Equal(("Turtwig", ShinyTurtwig.PID, ShinyTurtwig.Species), (find.Starter, find.PID, find.Species));
            Assert.True(fake.For(Turtwig, D1).Bot.Disposed);
            Assert.Equal([1], hunter.BotPositions);

            fake.For(Chimchar, D2).Result.SetResult(null);
            await run.WaitAsync(HangGuard);

            Assert.True(fake.For(Chimchar, D2).Bot.Disposed);
            Assert.True(hunter.QueueFinished);
        }

        [Fact]
        public async Task AFaultedRunClosesItsEmulatorAndTheWaveCarriesOn()
        {
            FakeStarterQueue fake = new();
            MultiStarterHuntEvent hunter = Hunter(2, 4, fake, Turtwig);

            var run = hunter.ExecuteWithResultAsync(fake.Shown, CancellationToken.None);
            await fake.For(Turtwig, D1).Started.Task.WaitAsync(HangGuard);
            await fake.For(Turtwig, D2).Started.Task.WaitAsync(HangGuard);
            fake.For(Turtwig, D1).Result.SetException(new InvalidOperationException("The emulator closed the connection."));
            fake.For(Turtwig, D2).Result.SetResult(ShinyTurtwig);
            await fake.AlertsSeen(1).WaitAsync(HangGuard);
            await Resume(hunter).WaitAsync(HangGuard);
            await run.WaitAsync(HangGuard);

            Assert.True(fake.For(Turtwig, D1).Bot.Disposed);
            Assert.Equal([D2], fake.Pending.Select(p => p.Shiny.RomHandle));
            Assert.Equal([D2], fake.Completions.Select(c => c.Find.CopyHandle));
        }

        [Fact]
        public async Task AQueueFaultWithAShinyParkedKeepsItForResume()
        {
            InvalidOperationException storeDown = new("The database is unreachable.");
            TaskCompletionSource queueStopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeStarterQueue fake = new(line =>
            {
                if (line.Contains("The queue stopped")) queueStopped.TrySetResult();
            });
            fake.FailRetiredOnCall(2, storeDown);
            MultiStarterHuntEvent hunter = Hunter(1, 2, fake, Turtwig, Chimchar);

            var run = hunter.ExecuteWithResultAsync(fake.Shown, CancellationToken.None);
            await fake.For(Turtwig, D1).Started.Task.WaitAsync(HangGuard);
            fake.For(Turtwig, D1).Result.SetResult(ShinyTurtwig);
            await queueStopped.Task.WaitAsync(HangGuard);

            Assert.False(run.IsCompleted);
            Assert.False(fake.For(Turtwig, D1).Bot.Disposed);
            Assert.Single(fake.Alerts);
            Assert.Equal([0], hunter.BotPositions);

            await Resume(hunter).WaitAsync(HangGuard);

            Assert.Equal([D1], fake.Completions.Select(c => c.Find.CopyHandle));
            Assert.True(fake.For(Turtwig, D1).Bot.Disposed);
            Assert.Same(storeDown, await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(HangGuard)));
        }

        [Fact]
        public async Task AStarterOnScreenFaultLeavesTheWindowOpenAndTheOthersHuntOn()
        {
            FakeStarterQueue fake = new();
            MultiStarterHuntEvent hunter = Hunter(2, 3, fake, Turtwig, Chimchar);
            string sentence = $"{D1} stopped and its window is left open: the starter on screen may be a shiny.";

            var run = hunter.ExecuteWithResultAsync(fake.Shown, CancellationToken.None);
            await fake.For(Turtwig, D1).Started.Task.WaitAsync(HangGuard);
            await fake.For(Turtwig, D2).Started.Task.WaitAsync(HangGuard);
            fake.For(Turtwig, D1).Result.SetException(new StarterOnScreenException(sentence, new InvalidOperationException("Could not read the starter.")));
            fake.For(Turtwig, D2).Result.SetResult(ShinyTurtwig);
            await fake.For(Chimchar, D3).Started.Task.WaitAsync(HangGuard);

            Assert.Equal([sentence], fake.Stops);
            Assert.False(fake.For(Turtwig, D1).Bot.Disposed);
            Assert.Equal([0, 1, 2], hunter.BotPositions.Order());
            Assert.Contains(("open", $"{D3} at 2"), fake.Calls);
            Assert.Equal([D2], fake.Pending.Select(p => p.Shiny.RomHandle));

            fake.For(Chimchar, D3).Result.SetResult(null);
            await Resume(hunter).WaitAsync(HangGuard);
            await run.WaitAsync(HangGuard);

            Assert.False(fake.For(Turtwig, D1).Bot.Disposed);
            Assert.True(fake.For(Chimchar, D3).Bot.Disposed);
            Assert.Equal([D2], fake.Completions.Select(c => c.Find.CopyHandle));
            Assert.Single(fake.Stops);
        }

        [Fact]
        public async Task AResumeAfterAStoreFaultSavesOnceAndCompletes()
        {
            FakeStarterQueue fake = new();
            fake.FailNextRetire(new InvalidOperationException("The database is unreachable."));
            MultiStarterHuntEvent hunter = Hunter(1, 1, fake, Turtwig);

            var run = hunter.ExecuteWithResultAsync(fake.Shown, CancellationToken.None);
            await fake.For(Turtwig, D1).Started.Task.WaitAsync(HangGuard);
            fake.For(Turtwig, D1).Result.SetResult(ShinyTurtwig);
            await fake.AlertsSeen(1).WaitAsync(HangGuard);

            await Assert.ThrowsAsync<InvalidOperationException>(() => Resume(hunter).WaitAsync(HangGuard));
            Assert.False(fake.For(Turtwig, D1).Bot.Disposed);
            await Resume(hunter).WaitAsync(HangGuard);
            await run.WaitAsync(HangGuard);

            Assert.Equal([("resume", D1), ("retire", D1), ("retire", D1), ("complete", D1)], fake.Calls.Where(c => c.Kind is "resume" or "retire" or "complete"));
            Assert.True(fake.For(Turtwig, D1).Bot.Disposed);
            Assert.True(hunter.QueueFinished);
        }

        [Fact]
        public async Task AResumeAsTheFullBudgetIsReportedIsNotLost()
        {
            MultiStarterHuntEvent? hunter = null;
            Task? resume = null;
            FakeStarterQueue fake = new(line =>
            {
                if (line.Contains("All emulator slots are held")) resume ??= Resume(hunter!);
            });
            hunter = Hunter(1, 1, fake, Turtwig, Chimchar);

            var run = hunter.ExecuteWithResultAsync(fake.Shown, CancellationToken.None);
            await fake.For(Turtwig, D1).Started.Task.WaitAsync(HangGuard);
            fake.For(Turtwig, D1).Result.SetResult(ShinyTurtwig);
            await fake.For(Chimchar, D2).Started.Task.WaitAsync(HangGuard);
            fake.For(Chimchar, D2).Result.SetResult(null);
            await run.WaitAsync(HangGuard);
            await resume!.WaitAsync(HangGuard);

            Assert.Equal([D1], fake.Completions.Select(c => c.Find.CopyHandle));
            Assert.True(hunter.QueueFinished);
        }

        private sealed class Placement
        {
            public FakeBot Bot { get; } = new(Task.CompletedTask);
            public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<PokemonData?> Result { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private sealed class FakeStarterHunt(StarterHuntEntry entry, string handle, Placement placement, FakeStarterQueue fake) : AbstractBotEvent<PokemonData?>
        {
            public override async Task<PokemonData?> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
            {
                if (state.State.TryPeek(out EventState top) && top == EventState.Resume)
                {
                    fake.Record("resume", handle);
                    state.SwapState(EventState.Complete);
                    return state.TargetPokemon?.PokemonData;
                }

                using CancellationTokenRegistration stop = cancellationToken.Register(() => placement.Result.TrySetCanceled(cancellationToken));
                placement.Started.TrySetResult();
                PokemonData? shiny = await placement.Result.Task;
                if (shiny is not null)
                {
                    state.TargetPokemon = new PersistPokemonData { PokemonData = shiny, Phase = entry.PhaseName, GameFileName = entry.RecordingName };
                    state.State.Push(EventState.Waiting);
                }
                return shiny;
            }
        }

        private sealed class FakeStarterQueue
        {
            // Guarded by sync: runs and Resumes call in from pool threads; the properties hand out copies.
            private readonly Lock sync = new();
            private readonly Dictionary<(string Starter, string Handle), Placement> placements = [];
            private readonly List<(string Kind, string Detail)> calls = [];
            private readonly List<(string Milestone, PendingShiny Shiny)> pending = [];
            private readonly List<(string Milestone, CompletedFind Find)> completions = [];
            private readonly List<string> retired = [];
            private readonly List<PersistPokemonData> alerts = [];
            private readonly List<(int Count, TaskCompletionSource Seen)> alertWaits = [];
            private readonly List<string> stops = [];
            private int retiredCalls;
            private (int Call, Exception Fault)? retiredFault;
            private Exception? retireFault;

            public FakeStarterQueue(Action<string>? heard = null)
            {
                Shown = new() { Profile = FakeBot.DefaultProfile(), RefreshDashboard = () => Task.CompletedTask };
                Logger = new() { Heard = heard };
            }

            public GameState Shown { get; }

            public RecordingLogger<MultiStarterHuntEvent> Logger { get; }

            public List<string> Stops
            {
                get { lock (sync) { return [.. stops]; } }
            }

            public List<(string Kind, string Detail)> Calls
            {
                get { lock (sync) { return [.. calls]; } }
            }

            public List<(string Milestone, PendingShiny Shiny)> Pending
            {
                get { lock (sync) { return [.. pending]; } }
            }

            public List<(string Milestone, CompletedFind Find)> Completions
            {
                get { lock (sync) { return [.. completions]; } }
            }

            public List<PersistPokemonData> Alerts
            {
                get { lock (sync) { return [.. alerts]; } }
            }

            public Placement For(StarterHuntEntry entry, string handle)
            {
                lock (sync)
                {
                    if (!placements.TryGetValue((entry.Starter, handle), out Placement? placement))
                    {
                        placement = new Placement();
                        placements[(entry.Starter, handle)] = placement;
                    }
                    return placement;
                }
            }

            public void Record(string kind, string detail)
            {
                lock (sync)
                {
                    calls.Add((kind, detail));
                }
            }

            public Task<(string GameName, IBot Bot, AbstractBotEvent<PokemonData?> Hunt)> Open(StarterHuntEntry entry, int copyId, int position)
            {
                string handle = entry.RomHandle + copyId;
                Record("open", $"{handle} at {position}");
                Placement placement = For(entry, handle);
                return Task.FromResult<(string, IBot, AbstractBotEvent<PokemonData?>)>((handle, placement.Bot, new FakeStarterHunt(entry, handle, placement, this)));
            }

            public Task<StarterHuntGameState> Load(GameFlavor game, string milestone)
            {
                Record("load", milestone);
                return Task.FromResult(new StarterHuntGameState { Name = milestone, Game = game });
            }

            public Task Save(StarterHuntGameState state)
            {
                Record("save", state.Name);
                return Task.CompletedTask;
            }

            public void FailRetiredOnCall(int call, Exception fault)
            {
                lock (sync) { retiredFault = (call, fault); }
            }

            public void FailNextRetire(Exception fault)
            {
                lock (sync) { retireFault = fault; }
            }

            public Task<IReadOnlyList<string>> Retired(GameFlavor game)
            {
                lock (sync)
                {
                    retiredCalls++;
                    if (retiredFault is { } failing && failing.Call == retiredCalls)
                    {
                        return Task.FromException<IReadOnlyList<string>>(failing.Fault);
                    }
                    return Task.FromResult<IReadOnlyList<string>>([.. retired]);
                }
            }

            public Task AddPending(GameFlavor game, string milestone, PendingShiny shiny)
            {
                lock (sync)
                {
                    calls.Add(("pending", shiny.RomHandle));
                    pending.Add((milestone, shiny));
                }
                return Task.CompletedTask;
            }

            public Task Retire(GameFlavor game, string copyHandle)
            {
                lock (sync)
                {
                    calls.Add(("retire", copyHandle));
                    if (retireFault is { } fault)
                    {
                        retireFault = null;
                        return Task.FromException(fault);
                    }
                    retired.Add(copyHandle);
                }
                return Task.CompletedTask;
            }

            public Task MarkCompleted(GameFlavor game, string milestone, CompletedFind find)
            {
                lock (sync)
                {
                    calls.Add(("complete", find.CopyHandle));
                    completions.Add((milestone, find));
                }
                return Task.CompletedTask;
            }

            public Task Alert(PersistPokemonData shiny)
            {
                lock (sync)
                {
                    alerts.Add(shiny);
                    foreach (var wait in alertWaits.Where(w => alerts.Count >= w.Count))
                    {
                        wait.Seen.TrySetResult();
                    }
                }
                return Task.CompletedTask;
            }

            public Task NotifyStop(string sentence)
            {
                lock (sync)
                {
                    stops.Add(sentence);
                }
                return Task.CompletedTask;
            }

            public Task AlertsSeen(int count)
            {
                lock (sync)
                {
                    if (alerts.Count >= count)
                    {
                        return Task.CompletedTask;
                    }
                    TaskCompletionSource seen = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    alertWaits.Add((count, seen));
                    return seen.Task;
                }
            }
        }
    }
}
