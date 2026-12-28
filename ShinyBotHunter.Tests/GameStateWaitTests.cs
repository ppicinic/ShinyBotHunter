using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;

namespace ShinyBotHunter.Tests
{
    // The waits run in real time with short windows; the asserts check results only, never durations.
    public class GameStateWaitTests
    {
        private sealed class ScriptedReader(Func<GameSnapshot> next) : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(next());
        }

        private sealed class ScriptedServer(Func<CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
        {
            public int Requests { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests++;
                return answer(cancellationToken);
            }
        }

        private sealed class ScriptedMemoryClient : BizHawkMemoryClient
        {
            public ScriptedMemoryClient(ScriptedServer server) : base(NullLogger<BizHawkMemoryClient>.Instance)
            {
                _http.Dispose();
                _http = new HttpClient(server) { BaseAddress = new Uri(_baseUrl), Timeout = TimeSpan.FromSeconds(15) };
            }
        }

        private sealed class ExceptionLogger : ILogger
        {
            public List<Exception?> Logged { get; } = [];

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Logged.Add(exception);
        }

        private static GameSnapshot Screen(GameScreen screen) => new(screen, null, null, null, null);

        private static GameSnapshot Script(int script) => new(GameScreen.BattleScript, null, script, null, null);

        [Fact]
        public async Task UntilReturnsOnMatch()
        {
            Queue<GameSnapshot> snapshots = new([Screen(GameScreen.FieldTask), Screen(GameScreen.FieldFree)]);
            ScriptedReader reader = new(() => snapshots.Count > 1 ? snapshots.Dequeue() : snapshots.Peek());

            GameSnapshot snapshot = await GameStateWait.UntilAsync(
                reader, "the free field", s => s.Screen == GameScreen.FieldFree, TimeSpan.FromMilliseconds(300), NullLogger.Instance, CancellationToken.None);

            Assert.Equal(Screen(GameScreen.FieldFree), snapshot);
        }

        [Fact]
        public async Task UntilThrowsWhenStale()
        {
            ScriptedReader reader = new(() => Screen(GameScreen.BattleTurn));

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => GameStateWait.UntilAsync(
                reader, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.FromMilliseconds(200), NullLogger.Instance, CancellationToken.None));

            Assert.Equal(Screen(GameScreen.BattleTurn), e.Last);
            Assert.Equal("the battle menu", e.WaitingFor);
        }

        [Fact]
        public async Task UntilWithoutStaleRunsUntilCancelled()
        {
            ScriptedReader reader = new(() => Screen(GameScreen.FieldFree));
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(300));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GameStateWait.UntilAsync(
                reader, "a battle", s => s.Screen == GameScreen.BattleStarting, null, NullLogger.Instance, cts.Token));
        }

        [Fact]
        public async Task StaleCountsSameScriptAsUnchanged()
        {
            ScriptedReader same = new(() => Script(6));
            await Assert.ThrowsAsync<GameStateTimeoutException>(() => GameStateWait.UntilAsync(
                same, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.FromMilliseconds(200), NullLogger.Instance, CancellationToken.None));

            // Twenty polls are well past the stale window, but every one is a different script.
            int script = 0;
            ScriptedReader changing = new(() => Script(script++));
            GameSnapshot snapshot = await GameStateWait.UntilAsync(
                changing, "script 20", s => s.Script == 20, TimeSpan.FromMilliseconds(300), NullLogger.Instance, CancellationToken.None);

            Assert.Equal(Script(20), snapshot);
        }

        // The menu's message is not up at the first read, then draws, then is gone; the wait returns at the gone read.
        [Fact]
        public async Task PrinterSeenThenClearedReturnsAfterTheDraw()
        {
            GameSnapshot menu = Screen(GameScreen.BattleMenu);
            Queue<GameSnapshot> snapshots = new([menu, menu with { TextPrinter = 0 }, menu with { TextPrinter = 0 }, menu with { Script = 1 }]);
            ScriptedReader reader = new(() => snapshots.Count > 1 ? snapshots.Dequeue() : snapshots.Peek());

            GameSnapshot snapshot = await GameStateWait.WaitForPrinterSeenThenClearedAsync(
                reader, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(1), NullLogger.Instance, CancellationToken.None);

            Assert.Equal(menu with { Script = 1 }, snapshot);
        }

        // A message that printed between two polls is never seen; the wait falls through once the bound has passed.
        [Fact]
        public async Task PrinterNeverSeenFallsThroughAfterTheBound()
        {
            ScriptedReader reader = new(() => Screen(GameScreen.BattleMenu));

            GameSnapshot snapshot = await GameStateWait.WaitForPrinterSeenThenClearedAsync(
                reader, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(5), NullLogger.Instance, CancellationToken.None);

            Assert.Equal(Screen(GameScreen.BattleMenu), snapshot);
        }

        [Fact]
        public async Task ZeroWindowWithNoPrinterReturnsTheFirstScreenSnapshot()
        {
            int reads = 0;
            ScriptedReader reader = new(() => { reads++; return Screen(GameScreen.BattleMenu); });

            GameSnapshot snapshot = await GameStateWait.WaitForPrinterSeenThenClearedAsync(
                reader, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.Zero, TimeSpan.FromSeconds(5), NullLogger.Instance, CancellationToken.None);

            Assert.Equal(Screen(GameScreen.BattleMenu), snapshot);
            Assert.Equal(2, reads);
        }

        [Fact]
        public async Task ZeroWindowStillWaitsForAPrinterThatIsUp()
        {
            GameSnapshot menu = Screen(GameScreen.BattleMenu);
            Queue<GameSnapshot> snapshots = new([menu with { TextPrinter = 0 }, menu with { TextPrinter = 0 }, menu with { Script = 1 }]);
            ScriptedReader reader = new(() => snapshots.Count > 1 ? snapshots.Dequeue() : snapshots.Peek());

            GameSnapshot snapshot = await GameStateWait.WaitForPrinterSeenThenClearedAsync(
                reader, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.Zero, TimeSpan.FromSeconds(5), NullLogger.Instance, CancellationToken.None);

            Assert.Equal(menu with { Script = 1 }, snapshot);
        }

        // The caller saw the menu before the window passed; with no printer each step returns at its first read.
        [Fact]
        public async Task PrinterWindowFromEarlierStartFallsThroughAtOnce()
        {
            int reads = 0;
            ScriptedReader reader = new(() => { reads++; return Screen(GameScreen.BattleMenu); });
            Stopwatch menuSince = Stopwatch.StartNew();
            await Task.Delay(150);

            GameSnapshot snapshot = await GameStateWait.WaitForPrinterSeenThenClearedAsync(
                reader, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(5), NullLogger.Instance, CancellationToken.None, menuSince);

            Assert.Equal(Screen(GameScreen.BattleMenu), snapshot);
            Assert.Equal(2, reads);
        }

        [Fact]
        public async Task PrinterWindowFromEarlierStartStillWaitsForThePrinter()
        {
            GameSnapshot menu = Screen(GameScreen.BattleMenu);
            Queue<GameSnapshot> snapshots = new([menu with { TextPrinter = 0 }, menu with { TextPrinter = 0 }, menu with { Script = 1 }]);
            ScriptedReader reader = new(() => snapshots.Count > 1 ? snapshots.Dequeue() : snapshots.Peek());
            Stopwatch menuSince = Stopwatch.StartNew();
            await Task.Delay(150);

            GameSnapshot snapshot = await GameStateWait.WaitForPrinterSeenThenClearedAsync(
                reader, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(5), NullLogger.Instance, CancellationToken.None, menuSince);

            Assert.Equal(menu with { Script = 1 }, snapshot);
        }

        [Fact]
        public async Task PrinterWindowWithoutStartCountsFromFirstScreenSnapshot()
        {
            int reads = 0;
            int menuReads = 0;
            ScriptedReader reader = new(() =>
            {
                if (++reads <= 3) return Screen(GameScreen.BattleTurn);
                menuReads++;
                return Screen(GameScreen.BattleMenu);
            });

            GameSnapshot snapshot = await GameStateWait.WaitForPrinterSeenThenClearedAsync(
                reader, "the battle menu", s => s.Screen == GameScreen.BattleMenu, TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(5), NullLogger.Instance, CancellationToken.None);

            Assert.Equal(Screen(GameScreen.BattleMenu), snapshot);
            Assert.True(menuReads > 2);
        }

        [Fact]
        public async Task AnswersWithin_AServerThatNeverAnswers_IsFalseAtTheDeadlineAfterOneAttempt()
        {
            ScriptedServer server = new(ct => new TaskCompletionSource<HttpResponseMessage>().Task.WaitAsync(ct));
            await using ScriptedMemoryClient memory = new(server);
            ExceptionLogger logger = new();

            bool answers = await GameStateWait.AnswersWithinAsync(memory, new HgssPointerService(), "fake.nds", TimeSpan.FromMilliseconds(300), logger);

            Assert.False(answers);
            Assert.Equal(1, server.Requests);
            Assert.IsType<TaskCanceledException>(Assert.Single(logger.Logged));
        }

        [Fact]
        public async Task AnswersWithin_AServerThatAlwaysAnswers504_StopsRetryingAtTheDeadline()
        {
            ScriptedServer server = new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.GatewayTimeout)));
            await using ScriptedMemoryClient memory = new(server);

            bool answers = await GameStateWait.AnswersWithinAsync(memory, new HgssPointerService(), "fake.nds", TimeSpan.FromMilliseconds(500), NullLogger.Instance);

            Assert.False(answers);
            Assert.True(server.Requests < 11);
        }

        [Fact]
        public async Task AnswersWithin_AnAnswer_IsTrue()
        {
            FakeMemoryClient memory = new();
            HgssPointerService addresses = new();

            bool answers = await GameStateWait.AnswersWithinAsync(memory, addresses, "fake.nds", TimeSpan.FromSeconds(5), NullLogger.Instance);

            Assert.True(answers);
            Assert.Equal([(addresses.Anchor, 1)], memory.ByteReads);
        }

        [Fact]
        public async Task PressRetriesThenThrows()
        {
            int presses = 0;
            ScriptedReader reader = new(() => Screen(GameScreen.BattleMenu));

            await Assert.ThrowsAsync<GameStateTimeoutException>(() => GameStateWait.PressUntilAsync(
                reader, () => { presses++; return Task.CompletedTask; }, "the battle to end",
                s => s.Screen == GameScreen.BattleOver, TimeSpan.FromMilliseconds(100), 3, CancellationToken.None));

            Assert.Equal(3, presses);
        }

        [Fact]
        public async Task PressReturnsWhenSecondPressLands()
        {
            int presses = 0;
            ScriptedReader reader = new(() => presses >= 2 ? Screen(GameScreen.BattleOver) : Screen(GameScreen.BattleMenu));

            GameSnapshot snapshot = await GameStateWait.PressUntilAsync(
                reader, () => { presses++; return Task.CompletedTask; }, "the battle to end",
                s => s.Screen == GameScreen.BattleOver, TimeSpan.FromMilliseconds(100), 3, CancellationToken.None);

            Assert.Equal(Screen(GameScreen.BattleOver), snapshot);
            Assert.Equal(2, presses);
        }

        [Fact]
        public async Task TryUntilOverAReadReturnsTheFirstMatch()
        {
            Queue<int> reads = new([1, 2, 3]);

            var (matched, last) = await GameStateWait.TryUntilAsync(
                () => Task.FromResult(reads.Count > 1 ? reads.Dequeue() : reads.Peek()), v => v == 3, TimeSpan.FromMilliseconds(300), null, CancellationToken.None);

            Assert.True(matched);
            Assert.Equal(3, last);
        }

        [Fact]
        public async Task TryUntilOverAReadReturnsTheLastReadWhenStale()
        {
            var (matched, last) = await GameStateWait.TryUntilAsync(
                () => Task.FromResult(7), v => v == 3, TimeSpan.FromMilliseconds(200), null, CancellationToken.None);

            Assert.False(matched);
            Assert.Equal(7, last);
        }

        [Fact]
        public async Task TryUntilWithADeadlineReturnsTheLastReadWhenItPasses()
        {
            int reads = 0;

            var (matched, last) = await GameStateWait.TryUntilAsync(
                () => Task.FromResult(new byte[] { (byte)++reads }), _ => false, null, null, CancellationToken.None,
                deadline: TimeSpan.FromMilliseconds(150));

            Assert.False(matched);
            Assert.Equal(reads, last[0]);
        }

        [Fact]
        public async Task TryUntilWithAnIntervalPausesThatLongBetweenReads()
        {
            int reads = 0;
            Stopwatch elapsed = Stopwatch.StartNew();

            var (matched, _) = await GameStateWait.TryUntilAsync(
                () => Task.FromResult(++reads), v => v == 3, null, null, CancellationToken.None,
                interval: TimeSpan.FromMilliseconds(50));

            Assert.True(matched);
            Assert.Equal(3, reads);
            Assert.True(elapsed.Elapsed >= TimeSpan.FromMilliseconds(100));
        }

        [Fact]
        public async Task TryUntilOverAReadReportsOnlyChanges()
        {
            Queue<int> reads = new([1, 1, 2, 2, 3]);
            List<int> changes = [];

            await GameStateWait.TryUntilAsync(
                () => Task.FromResult(reads.Count > 1 ? reads.Dequeue() : reads.Peek()), v => v == 3, TimeSpan.FromMilliseconds(300), changes.Add, CancellationToken.None);

            Assert.Equal([2, 3], changes);
        }

        [Fact]
        public async Task TryPressUntilOverAReadPressesUntilTaken()
        {
            int presses = 0;

            var (matched, last) = await GameStateWait.TryPressUntilAsync(
                () => Task.FromResult(presses), () => { presses++; return Task.CompletedTask; }, v => v >= 2,
                TimeSpan.FromMilliseconds(100), 3, CancellationToken.None);

            Assert.True(matched);
            Assert.Equal(2, last);
            Assert.Equal(2, presses);
        }

        [Fact]
        public async Task TryPressUntilOverAReadReturnsNotTakenAfterTheAttempts()
        {
            int presses = 0;

            var (matched, last) = await GameStateWait.TryPressUntilAsync(
                () => Task.FromResult(presses), () => { presses++; return Task.CompletedTask; }, v => v > 3,
                TimeSpan.FromMilliseconds(100), 3, CancellationToken.None);

            Assert.False(matched);
            Assert.Equal(3, last);
            Assert.Equal(3, presses);
        }

        [Fact]
        public async Task PressTakenLateIsNotSentTwice()
        {
            int presses = 0;
            Stopwatch sincePress = new();

            var (matched, last) = await GameStateWait.TryPressUntilAsync(
                () => Task.FromResult(presses == 0 ? 0 : sincePress.ElapsedMilliseconds < 250 ? 1 : 2),
                () => { presses++; sincePress.Restart(); return Task.CompletedTask; }, v => v == 2,
                TimeSpan.FromMilliseconds(100), 5, CancellationToken.None, dropped: v => v == 0);

            Assert.True(matched);
            Assert.Equal(2, last);
            Assert.Equal(1, presses);
        }

        [Fact]
        public async Task PressDroppedIsSentAgain()
        {
            int presses = 0;

            var (matched, last) = await GameStateWait.TryPressUntilAsync(
                () => Task.FromResult(presses >= 2 ? 2 : 0), () => { presses++; return Task.CompletedTask; }, v => v == 2,
                TimeSpan.FromMilliseconds(100), 3, CancellationToken.None, dropped: v => v == 0);

            Assert.True(matched);
            Assert.Equal(2, last);
            Assert.Equal(2, presses);
        }

        [Fact]
        public async Task PressInBetweenSendsNothing()
        {
            int presses = 0;
            int reads = 0;

            var (matched, last) = await GameStateWait.TryPressUntilAsync(
                () => Task.FromResult<int?>(presses == 0 ? 0 : ++reads % 2 == 0 ? null : 1),
                () => { presses++; return Task.CompletedTask; }, v => v == 2,
                TimeSpan.FromMilliseconds(100), 3, CancellationToken.None, dropped: v => v == 0);

            Assert.False(matched);
            Assert.True(last is null or 1);
            Assert.Equal(1, presses);
        }

        [Fact]
        public async Task PressInBetweenThenBackToOldIsSentAtTheWindowEnd()
        {
            int presses = 0;
            Stopwatch sincePress = new();

            var (matched, last) = await GameStateWait.TryPressUntilAsync(
                () => Task.FromResult(presses switch { 0 => 0, 1 => sincePress.ElapsedMilliseconds < 50 ? 1 : 0, _ => 2 }),
                () => { presses++; sincePress.Restart(); return Task.CompletedTask; }, v => v == 2,
                TimeSpan.FromMilliseconds(150), 3, CancellationToken.None, dropped: v => v == 0);

            Assert.True(matched);
            Assert.Equal(2, last);
            Assert.Equal(2, presses);
        }

        [Fact]
        public async Task EvolutionArrowSecondPageIsPressedOncePerArrow()
        {
            const int state = 12;
            int presses = 0;
            Stopwatch sincePress = new();
            GameSnapshot Page(int? printer) => new(GameScreen.Evolution, null, null, state, null, TextPrinter: printer);
            ScriptedReader reader = new(() => presses switch
            {
                0 => Page(2),
                1 => sincePress.ElapsedMilliseconds < 250 ? Page(0) : Page(2),
                _ => Page(null),
            });

            GameSnapshot left = await GameStateWait.PressUntilAsync(reader, () => { presses++; sincePress.Restart(); return Task.CompletedTask; },
                "the printer to close", s => s.Prompt != state || s.TextPrinter is null,
                TimeSpan.FromMilliseconds(100), 5, CancellationToken.None, dropped: s => s.Prompt == state && s.AtTextArrow());

            Assert.Equal(Page(null), left);
            Assert.Equal(2, presses);
        }

        [Fact]
        public async Task PressCancelledStopsWaiting()
        {
            int presses = 0;
            using CancellationTokenSource cts = new();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GameStateWait.TryPressUntilAsync(
                () => Task.FromResult(0), () => { presses++; cts.Cancel(); return Task.CompletedTask; }, v => v == 2,
                TimeSpan.FromMilliseconds(100), 3, cts.Token, dropped: v => v == 0));

            Assert.Equal(1, presses);
        }

        [Theory]
        [InlineData(GameScreen.BattleMenu, 3)]
        [InlineData(GameScreen.BattleTurn, 1)]
        public async Task PressUntilExhaustedNamesWhatItSaw(GameScreen stuck, int expectedPresses)
        {
            int presses = 0;
            ScriptedReader reader = new(() => Screen(stuck));

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => GameStateWait.PressUntilAsync(
                reader, () => { presses++; return Task.CompletedTask; }, "the move list",
                s => s.Screen == GameScreen.BattleMoveList, TimeSpan.FromMilliseconds(100), 3, CancellationToken.None,
                dropped: s => s.Screen == GameScreen.BattleMenu));

            Assert.Equal(Screen(stuck), e.Last);
            Assert.Equal(expectedPresses, presses);
        }

        [Fact]
        public async Task PressThenUntil_SendsOnce_ThrowsNamingTheLastRead()
        {
            List<string> pressed = [];
            FakeBot bot = new(Task.CompletedTask) { Pressed = pressed.Add };
            ScriptedReader reader = new(() => Screen(GameScreen.BattleMenu));

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => GameStateWait.PressThenUntilAsync(
                bot, reader, "H.A.2", "the screen to leave the action menu", s => s.Screen != GameScreen.BattleMenu,
                TimeSpan.FromMilliseconds(200), NullLogger.Instance, CancellationToken.None));

            Assert.Equal(["H.A.2"], pressed);
            Assert.Equal(Screen(GameScreen.BattleMenu), e.Last);
            Assert.Equal("the screen to leave the action menu", e.WaitingFor);
        }

        [Fact]
        public async Task PressThen_SendsOnceThenChecks()
        {
            List<string> pressed = [];
            FakeBot bot = new(Task.CompletedTask) { Pressed = pressed.Add };
            List<string> atCheck = [];

            int checkedValue = await GameStateWait.PressThenAsync(bot, "T.A", () =>
            {
                atCheck.AddRange(pressed);
                return Task.FromResult(7);
            });

            Assert.Equal(["T.A"], atCheck);
            Assert.Equal(7, checkedValue);

            pressed.Clear();
            await Assert.ThrowsAsync<GameStateTimeoutException>(() => GameStateWait.PressThenAsync(bot, "T.B",
                () => Task.FromException(new GameStateTimeoutException("the menu", Screen(GameScreen.FieldFree))), CancellationToken.None));

            Assert.Equal(["T.B"], pressed);
        }

        [Fact]
        public async Task TryPressUntil_WithBot_DroppedSendsAgainAndCounts()
        {
            List<string> pressed = [];
            FakeBot bot = new(Task.CompletedTask) { Pressed = pressed.Add };

            var (matched, last, presses) = await GameStateWait.TryPressUntilAsync(bot, "T.A",
                () => Task.FromResult(pressed.Count >= 2 ? 2 : 0), v => v == 2, TimeSpan.FromMilliseconds(100), 3, CancellationToken.None,
                dropped: v => v == 0);

            Assert.True(matched);
            Assert.Equal(2, last);
            Assert.Equal(2, presses);
            Assert.Equal(["T.A", "T.A"], pressed);

            pressed.Clear();
            var (inBetween, _, onePress) = await GameStateWait.TryPressUntilAsync(bot, "T.A",
                () => Task.FromResult(pressed.Count == 0 ? 0 : 1), v => v == 2, TimeSpan.FromMilliseconds(100), 3, CancellationToken.None,
                dropped: v => v == 0);

            Assert.False(inBetween);
            Assert.Equal(1, onePress);
            Assert.Equal(["T.A"], pressed);
        }

        [Fact]
        public async Task TryPressUntil_WithBot_WaitsForReadyBeforeEachSend()
        {
            List<string> calls = [];
            FakeBot bot = new(Task.CompletedTask) { Pressed = calls.Add };

            var (matched, _, presses) = await GameStateWait.TryPressUntilAsync(bot, "H.Up.3",
                () => Task.FromResult(calls.Count(c => c == "H.Up.3")), v => v == 2, TimeSpan.FromMilliseconds(100), 3, CancellationToken.None,
                ready: () =>
                {
                    calls.Add("ready");
                    return Task.CompletedTask;
                });

            Assert.True(matched);
            Assert.Equal(2, presses);
            Assert.Equal(["ready", "H.Up.3", "ready", "H.Up.3"], calls);
        }

        [Fact]
        public async Task Walk_HandsTheRaceTheMacroEnd_ClearsNothing()
        {
            TaskCompletionSource walked = new();
            List<string> pressed = [];
            FakeBot bot = new(Task.CompletedTask) { Pressed = pressed.Add, MacroDone = () => walked.Task };
            bool endedAtRace = true;

            string stop = await GameStateWait.WalkAsync(bot, "H.Up.16", macroEnded =>
            {
                endedAtRace = macroEnded.IsCompleted;
                return Task.FromResult("a battle");
            }, CancellationToken.None);

            Assert.Equal("a battle", stop);
            Assert.False(endedAtRace);
            Assert.Equal(["H.Up.16"], pressed);
            Assert.Empty(bot.Macros);
        }

        [Theory]
        [InlineData(false, "match")]
        [InlineData(false, "timeout")]
        [InlineData(false, "cancel")]
        [InlineData(true, "match")]
        [InlineData(true, "timeout")]
        [InlineData(true, "cancel")]
        public async Task Seek_And_RepeatUntil_RecordRepeatThenClear(bool repeatUntil, string outcome)
        {
            FakeBot bot = new(Task.CompletedTask);
            Func<Task<int>> until = outcome switch
            {
                "match" => () => Task.FromResult(1),
                "timeout" => () => Task.FromException<int>(new GameStateTimeoutException("the battle menu", Screen(GameScreen.BattleTurn))),
                _ => () => Task.FromCanceled<int>(new CancellationToken(true)),
            };

            Task<int> run = repeatUntil ? GameStateWait.RepeatUntilAsync(bot, "T.B;W.5", until) : GameStateWait.SeekAsync(bot, "T.B;W.5", until);
            if (outcome == "match")
            {
                Assert.Equal(1, await run);
            }
            else if (outcome == "timeout")
            {
                await Assert.ThrowsAsync<GameStateTimeoutException>(() => run);
            }
            else
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
            }

            Assert.Equal(["RP:T.B;W.5", "clear"], bot.Macros);
        }
    }
}
