using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Pokemon;
using System.Threading.Channels;

namespace ShinyBotHunter.Tests
{
    internal class FakeBotFactory : BotFactory
    {
        private readonly Task launch;
        private readonly GameProfile? profile;

        public FakeBotFactory(IOptions<ApplicationSettings> settings, Task launch, GameProfile? profile) : base(settings, null!, null!, null!, null!)
        {
            this.launch = launch;
            this.profile = profile;
        }

        public List<int> Positions { get; } = new();
        public List<FakeBot> Bots { get; } = new();

        public override GameContext BuildGameContext(string sourceGame, int gameId, int displayPosition, bool? soundOn = null)
        {
            Positions.Add(displayPosition);
            return new GameContext { SourceGameName = sourceGame, DisplayPosition = displayPosition };
        }

        public override IBot CreateBot(GameContext context)
        {
            var bot = new FakeBot(launch, profile);
            Bots.Add(bot);
            return bot;
        }
    }

    // The gate serialises launches: two at once get different positions, and one past the emulator budget is refused
    // before anything is built. No sleeps: a launch is held open on a task the test completes.
    public class BotServiceConcurrencyTests
    {
        private class ThrowingEvent : IBotEvent
        {
            // Faults the returned task rather than throwing, because StartEvent calls this inline.
            public Task ExecuteAsync(GameState state, CancellationToken cancellationToken) =>
                Task.FromException(new InvalidOperationException("Event crashed"));
        }

        private class TimingOutEvent : IBotEvent
        {
            public Task ExecuteAsync(GameState state, CancellationToken cancellationToken) =>
                Task.FromException(FakeBot.HttpClientTimeoutAfterRetries());
        }

        private class BlockingEvent : IBotEvent
        {
            public Task ExecuteAsync(GameState state, CancellationToken cancellationToken) => Task.Delay(Timeout.Infinite, cancellationToken);
        }

        private class ScopeReadingEvent(RecordingLogger<BotEventRunner> logger) : IBotEvent
        {
            public List<object> ScopesAtStart { get; } = [];

            public Task ExecuteAsync(GameState state, CancellationToken cancellationToken)
            {
                ScopesAtStart.AddRange(logger.OpenScopes);
                return Task.CompletedTask;
            }
        }

        private static readonly NewEventArguments LaunchBot = new() { EventName = "Launch Bot", GameName = "fake.nds" };

        private static (BotService Service, FakeBotFactory Factory) Build(Task launch, GameProfile? profile = null)
        {
            var settings = Options.Create(new ApplicationSettings { MaxEmulators = new() { ["DS"] = 2 } });
            var factory = new FakeBotFactory(settings, launch, profile);
            // The launch and idle-cancel paths touch neither the hub, the provider nor the ROM index.
            return (new BotService(settings, factory, null!, null!, null!, null!, NullLogger<BotService>.Instance, NullLogger<BotEventRunner>.Instance), factory);
        }

        [Fact]
        public async Task TwoConcurrentLaunches_GetPositionsZeroAndOne()
        {
            var launch = new TaskCompletionSource();
            var (service, factory) = Build(launch.Task);

            Task<Dictionary<int, EmulatorState>> first = service.ExecuteNewBotOrSpecialEvent(LaunchBot);
            Task<Dictionary<int, EmulatorState>> second = service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            // The second call is waiting on the gate and has not computed a position yet.
            Assert.Equal([0], factory.Positions);

            launch.SetResult();
            await Task.WhenAll(first, second);

            Assert.Equal([0, 1], factory.Positions);
            Assert.Equal([0, 1], service.GetBotDashboardState().Keys.Order());
        }

        [Fact]
        public async Task LaunchPastMaxEmulators_IsRefusedBeforeAnyLaunch()
        {
            var (service, factory) = Build(Task.CompletedTask);
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var ex = await Assert.ThrowsAsync<Exception>(() => service.ExecuteNewBotOrSpecialEvent(LaunchBot));

            Assert.Contains("No open space", ex.Message);
            Assert.Equal(2, factory.Bots.Count);
        }

        [Fact]
        public async Task CancelOnIdleBot_DisposesItAndFreesThePosition()
        {
            var (service, factory) = Build(Task.CompletedTask);
            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);

            var state = await service.CancelBotOrEventAsync(0);

            Assert.True(factory.Bots[0].Disposed);
            Assert.Empty(state);

            await service.ExecuteNewBotOrSpecialEvent(LaunchBot);
            Assert.Equal([0, 0], factory.Positions);
        }

        [Fact]
        public async Task CrashedEvent_LeavesBotIdleWithNoGameState()
        {
            var slots = new EmulatorSlotRegistry(2);
            var notices = new List<string>();
            var runner = new BotEventRunner(slots, () => Task.CompletedTask, s => { notices.Add(s); return Task.CompletedTask; }, NullLogger<BotEventRunner>.Instance);
            var state = new GameState { Profile = FakeBot.DefaultProfile() };
            state.State.Push(EventState.LevelUp);
            var entry = new BotAndOrEvent(new FakeBot(Task.CompletedTask)) { GameState = state };
            slots.Entries[0] = entry;

            await slots.Gate.WaitAsync();
            runner.StartEvent(0, entry, new ThrowingEvent(), state, "Route 33", entry.Bot?.GameFileName, removeWhenDone: false);
            Task running = entry.EventTask!;
            slots.Gate.Release();
            await running;

            Assert.NotNull(entry.Bot);
            Assert.Null(entry.Event);
            Assert.Null(entry.EventTask);
            Assert.Null(entry.CancellationTokenSource);
            Assert.Null(entry.GameState);
            Assert.True(slots.Entries.ContainsKey(0));
            Assert.Empty(notices);
        }

        private static GameState WithTarget(EventState top)
        {
            var state = new GameState { Profile = FakeBot.DefaultProfile() };
            state.State.Push(top);
            state.TargetPokemon = new PersistPokemonData { PokemonData = new PokemonData { PID = 0x1234, Name = "Snorlax" }, Phase = "x", GameFileName = "fake.nds" };
            return state;
        }

        [Fact]
        public async Task CrashedEvent_WithAPendingTarget_ParksAndKeepsTheState()
        {
            var slots = new EmulatorSlotRegistry(2);
            var logger = new RecordingLogger<BotEventRunner>();
            var notices = new List<string>();
            var runner = new BotEventRunner(slots, () => Task.CompletedTask, s => { notices.Add(s); return Task.CompletedTask; }, logger);
            var state = WithTarget(EventState.Resume);
            PersistPokemonData target = state.TargetPokemon!;
            var ev = new TimingOutEvent();
            var entry = new BotAndOrEvent(new FakeBot(Task.CompletedTask)) { GameState = state };
            slots.Entries[0] = entry;

            await slots.Gate.WaitAsync();
            runner.StartEvent(0, entry, ev, state, "Route 33", entry.Bot?.GameFileName, removeWhenDone: false);
            Task running = entry.EventTask!;
            slots.Gate.Release();
            await running;

            Assert.Same(ev, entry.Event);
            Assert.Same(state, entry.GameState);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Same(target, state.TargetPokemon);
            Assert.Null(entry.EventTask);
            Assert.Equal([LogLevel.Error, LogLevel.Warning], logger.Entries.Select(e => e.Level));
            Assert.Equal("[BotService] fake.nds: event 'Route 33' stopped with Snorlax in the game and not recorded. Press Resume once the game stands in the field to record it.", logger.Entries[1].Message);
            Assert.Equal(["fake.nds: event 'Route 33' stopped with Snorlax in the game and not recorded. Press Resume once the game stands in the field to record it."], notices);
        }

        [Fact]
        public async Task CrashedEvent_WithAPendingTarget_ParksWhenTheNoticeCannotBeSent()
        {
            var slots = new EmulatorSlotRegistry(2);
            var logger = new RecordingLogger<BotEventRunner>();
            int refreshes = 0;
            var runner = new BotEventRunner(slots, () => { refreshes++; return Task.CompletedTask; }, _ => throw new ChannelClosedException(), logger);
            var state = WithTarget(EventState.Resume);
            PersistPokemonData target = state.TargetPokemon!;
            var ev = new TimingOutEvent();
            var entry = new BotAndOrEvent(new FakeBot(Task.CompletedTask)) { GameState = state };
            slots.Entries[0] = entry;

            await slots.Gate.WaitAsync();
            runner.StartEvent(0, entry, ev, state, "Route 33", entry.Bot?.GameFileName, removeWhenDone: false);
            Task running = entry.EventTask!;
            slots.Gate.Release();
            await running;

            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Same(target, state.TargetPokemon);
            Assert.Same(ev, entry.Event);
            Assert.Equal(1, refreshes);
            Assert.Equal([LogLevel.Error, LogLevel.Warning, LogLevel.Warning], logger.Entries.Select(e => e.Level));
            Assert.IsType<ChannelClosedException>(logger.Entries[2].Exception);
        }

        [Fact]
        public async Task CancelWithAPendingTarget_ParksThenASecondCancelDiscards()
        {
            var slots = new EmulatorSlotRegistry(2);
            var notices = new List<string>();
            var runner = new BotEventRunner(slots, () => Task.CompletedTask, s => { notices.Add(s); return Task.CompletedTask; }, NullLogger<BotEventRunner>.Instance);
            var state = WithTarget(EventState.Resume);
            var entry = new BotAndOrEvent(new FakeBot(Task.CompletedTask)) { GameState = state };
            slots.Entries[0] = entry;

            await slots.Gate.WaitAsync();
            runner.StartEvent(0, entry, new BlockingEvent(), state, "Route 33", entry.Bot?.GameFileName, removeWhenDone: false);
            slots.Gate.Release();
            await runner.CancelAsync(0);

            Assert.NotNull(entry.Event);
            Assert.Same(state, entry.GameState);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(["fake.nds: event 'Route 33' stopped with Snorlax in the game and not recorded. Press Resume once the game stands in the field to record it."], notices);

            await runner.CancelAsync(0);

            Assert.Null(entry.Event);
            Assert.Null(entry.GameState);
            Assert.True(slots.Entries.ContainsKey(0));
            Assert.Single(notices);
        }

        [Fact]
        public async Task CrashedRemoveWhenDoneEvent_WithATarget_IsStillRemoved()
        {
            var slots = new EmulatorSlotRegistry(2);
            var notices = new List<string>();
            var runner = new BotEventRunner(slots, () => Task.CompletedTask, s => { notices.Add(s); return Task.CompletedTask; }, NullLogger<BotEventRunner>.Instance);
            var state = WithTarget(EventState.Running);
            var entry = new BotAndOrEvent(new FakeBot(Task.CompletedTask)) { GameState = state };
            slots.Entries[0] = entry;

            await slots.Gate.WaitAsync();
            runner.StartEvent(0, entry, new TimingOutEvent(), state, "Wishmaker", entry.Bot?.GameFileName, removeWhenDone: true);
            Task running = entry.EventTask!;
            slots.Gate.Release();
            await running;

            Assert.False(slots.Entries.ContainsKey(0));
            Assert.Empty(notices);
        }

        [Fact]
        public async Task StartEvent_RunsTheEventInsideItsScope()
        {
            var slots = new EmulatorSlotRegistry(2);
            var logger = new RecordingLogger<BotEventRunner>();
            var runner = new BotEventRunner(slots, () => Task.CompletedTask, _ => Task.CompletedTask, logger);
            var state = new GameState { Profile = FakeBot.DefaultProfile() };
            var entry = new BotAndOrEvent(new FakeBot(Task.CompletedTask)) { GameState = state };
            slots.Entries[0] = entry;
            var ev = new ScopeReadingEvent(logger);

            await slots.Gate.WaitAsync();
            runner.StartEvent(0, entry, ev, state, "Route 33", entry.Bot?.GameFileName, removeWhenDone: false);
            Task running = entry.EventTask!;
            slots.Gate.Release();
            await running;

            object scope = Assert.Single(ev.ScopesAtStart);
            var values = Assert.IsAssignableFrom<IReadOnlyList<KeyValuePair<string, object?>>>(scope).ToDictionary(p => p.Key, p => p.Value);
            Assert.Equal("Route 33", values["event"]);
            Assert.Equal("fake.nds", values["emulator"]);
            Assert.Equal(state.Profile.Flavor, values["flavor"]);
            Assert.Equal($"Route 33 on fake.nds ({state.Profile.Flavor})", scope.ToString());
        }

        [Fact]
        public async Task ACrashIsOneErrorWithTheException()
        {
            var slots = new EmulatorSlotRegistry(2);
            var logger = new RecordingLogger<BotEventRunner>();
            var runner = new BotEventRunner(slots, () => Task.CompletedTask, _ => Task.CompletedTask, logger);
            var state = new GameState { Profile = FakeBot.DefaultProfile() };
            state.State.Push(EventState.LevelUp);
            var entry = new BotAndOrEvent(new FakeBot(Task.CompletedTask)) { GameState = state };
            slots.Entries[0] = entry;

            await slots.Gate.WaitAsync();
            runner.StartEvent(0, entry, new ThrowingEvent(), state, "Route 33", entry.Bot?.GameFileName, removeWhenDone: false);
            Task running = entry.EventTask!;
            slots.Gate.Release();
            await running;

            var (level, message, exception) = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Error, level);
            Assert.Equal("[BotService] Event 'Route 33' crashed. State: LevelUp", message);
            Assert.Equal("Event crashed", Assert.IsType<InvalidOperationException>(exception).Message);
        }

        [Fact]
        public void LaunchBesideEntryKeyedAtZeroReportingOne_GetsPositionTwo()
        {
            // A hunt keyed at 0 whose copy at 0 was parked, so it reports only position 1.
            var slots = new EmulatorSlotRegistry(3);
            slots.Entries[0] = new BotAndOrEvent { BotPosition = 1 };

            var (occupied, next) = slots.AllocatePosition();

            Assert.Equal(2, next);
            Assert.Equal([0, 1], occupied);
        }
    }
}
