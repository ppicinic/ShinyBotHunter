using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Tests
{
    // RunMacro asks the registry for RunHold, so the working directory is the app project before anything touches
    // MacroRegistry.Instance.
    [Collection("macro-registry")]
    public class RunEncounterEventTests
    {
        private static readonly HgssPointerService Hgss = new();

        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);
        private static readonly GameSnapshot Battle = new(GameScreen.BattleTurn, null, null, null, null);

        public RunEncounterEventTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private sealed class ScriptedReader(params GameSnapshot[] snapshots) : IGameStateReader
        {
            private readonly Queue<GameSnapshot> queue = new(snapshots);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
        }

        internal sealed class FuncReader(Func<GameSnapshot> read) : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(read());
        }

        private static FakeBot HgssBot(int x, int y, Action<string>? pressed = null, GameProfile? profile = null)
        {
            FakeMemoryClient memory = new();
            memory.Place(Hgss.TrainerX, BitConverter.GetBytes((uint)x << 16));
            memory.Place(Hgss.TrainerY, BitConverter.GetBytes((uint)y << 16));
            return new FakeBot(Task.CompletedTask, profile)
            {
                State = new ScriptedReader(Free, Battle),
                Overworld = new HgssOverworldReader(memory, Hgss),
                Pressed = pressed ?? (_ => { }),
            };
        }

        private static GameState Encountering(int startX, int startY)
        {
            GameState state = new() { Profile = FakeBot.DefaultProfile(), StartX = startX, StartY = startY };
            state.State.Push(EventState.Encountering);
            return state;
        }

        // TrainerY 0x21DA6FC = 35497724, TrainerX 0x21DA6F4 = 35497716.
        [Theory]
        [InlineData(2, 0, "M.Up.18.35497724;M.Down.22.35497724")]
        [InlineData(0, 2, "M.Right.12.35497716;M.Left.8.35497716")]
        public void HgssRunMacroIsTodaysText(int yRange, int xRange, string expected)
        {
            string macro = RunEncounterEvent.RunMacro(new HgssPointerService(), GameFlavor.HGSS, new EncounterParams(EncounterType.Run, yRange, xRange), 10, 20);

            Assert.Equal(expected, macro);
        }

        // y is 0x02025734 = 33707828, x two bytes earlier = 33707826.
        [Theory]
        [InlineData(1, 0, "M.Up.3.33707828:H.B.1;M.Down.5.33707828")]
        [InlineData(0, 1, "M.Right.15.33707826:H.B.1;M.Left.13.33707826")]
        public void RsRunMacroHoldsBInTheFirstMove(int yRange, int xRange, string expected)
        {
            string macro = RunEncounterEvent.RunMacro(new RsPointerService(), GameFlavor.RS, new EncounterParams(EncounterType.Run, yRange, xRange), 14, 4);

            Assert.Equal(expected, macro);
        }

        // rs-wild-encounter.md, "The Run macro's first frame": a leading H.B.1 step overshoots the line.
        [Theory]
        [InlineData(1, 0)]
        [InlineData(0, 1)]
        public void RunHoldIsNeverALeadingStep(int yRange, int xRange)
        {
            string[] steps = RunEncounterEvent.RunMacro(new RsPointerService(), GameFlavor.RS, new EncounterParams(EncounterType.Run, yRange, xRange), 14, 4).Split(';');

            Assert.Equal(2, steps.Length);
            Assert.All(steps, step => Assert.StartsWith("M.", step));
            Assert.DoesNotContain("H.B.1", steps);
        }

        [Theory]
        [InlineData(1, 0, 14, 3, true)]
        [InlineData(1, 0, 14, 4, true)]
        [InlineData(1, 0, 14, 5, true)]
        [InlineData(1, 0, 14, 2, false)]
        [InlineData(1, 0, 14, 6, false)]
        [InlineData(1, 0, 13, 4, false)]
        [InlineData(0, 1, 13, 4, true)]
        [InlineData(0, 1, 15, 4, true)]
        [InlineData(0, 1, 16, 4, false)]
        [InlineData(0, 1, 14, 5, false)]
        public void OffTheLine(int yRange, int xRange, short x, short y, bool onLine)
        {
            string? stop = RunEncounterEvent.OffTheLine(new EncounterParams(EncounterType.Run, yRange, xRange), 14, 4, (x, y));

            Assert.Equal(onLine ? null : "The player is off the run line.", stop);
        }

        [Fact]
        public async Task HgssRunStartsTheLineAndWaitsForABattle()
        {
            FakeBot bot = HgssBot(10, 20);
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(["RP:M.Up.18.35497724;M.Down.22.35497724", "clear"], bot.Macros);
            Assert.Equal("M.Up.18.35497724;M.Down.22.35497724", state.EncounterMacros["Run"]);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        [Fact]
        public async Task RunLogsTheStartTileMacroAndSeek()
        {
            FakeBot bot = HgssBot(10, 20);
            GameState state = Encountering(10, 20);
            RecordingLogger<RunEncounterEvent> log = new();
            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), log).ExecuteWithResultAsync(state, CancellationToken.None);

            string text = string.Join(Environment.NewLine, log.Entries.Select(e => e.Message));
            Assert.Contains("[Run] from (10, 20) macro=M.Up.18.35497724;M.Down.22.35497724", text);
            Assert.Matches(@"\[Run\] seek: (\d+) ms from the macro to the field leaving free, (\d+) ms to the battle screen", text);
        }

        private static readonly GameSnapshot Lock = new(GameScreen.FieldTask, null, null, null, null);

        [Fact]
        public async Task RunLockWithNoBattleStops()
        {
            FakeBot bot = HgssBot(10, 20);
            bot.State = new ScriptedReader(Free, Lock);
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance) { NoBattleWithin = TimeSpan.FromMilliseconds(100) }
                .ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(["RP:M.Up.18.35497724;M.Down.22.35497724", "clear"], bot.Macros);
        }

        // Twenty locks add up to more than the bound, but none reaches it alone; the macro is not cleared or resent.
        [Fact]
        public async Task RunLockThatClearsGoesOnSeeking()
        {
            FakeBot bot = HgssBot(10, 20);
            bot.State = new ScriptedReader([Free, Free, .. Enumerable.Repeat<GameSnapshot[]>([Lock, Free], 20).SelectMany(r => r), Battle]);
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance) { NoBattleWithin = TimeSpan.FromMilliseconds(500) }
                .ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Equal(["RP:M.Up.18.35497724;M.Down.22.35497724", "clear"], bot.Macros);
        }

        // milestone-builder.md: std_repel_wore_off (2022) prints, then waits in WaitABPressNative with no printer;
        // one A takes ctx.mode 2 to 1, the native leaves the snapshot, and the field is free.
        private static readonly GameSnapshot RepelPrinting = new(GameScreen.FieldTask, null, 2022, null, 0x0203FF45, 0x021EF349, TextPrinter: 0);
        private static readonly GameSnapshot RepelWaiting = new(GameScreen.FieldTask, null, 2022, null, 0x0203FF45, 0x02041001);
        private static readonly GameSnapshot RepelTaken = new(GameScreen.Transitioning, null, null, null, null);

        // The message until takenAfter presses, then what one A gives: the freed environment, the free field, a battle.
        private static (FakeBot Bot, List<string> Presses) RepelBot(int takenAfter)
        {
            List<string> presses = [];
            FakeBot bot = HgssBot(10, 20, presses.Add);
            int reads = 0;
            int afterTaken = 0;
            bot.State = new FuncReader(() =>
            {
                reads++;
                if (presses.Count < takenAfter) return reads == 1 ? Free : reads == 2 ? RepelPrinting : RepelWaiting;
                afterTaken++;
                return afterTaken switch { 1 => RepelTaken, 2 => Free, _ => Battle };
            });
            return (bot, presses);
        }

        [Fact]
        public async Task Execute_RepelMessage_ClosedWithOneAAndTheRunResumes()
        {
            (FakeBot bot, List<string> presses) = RepelBot(takenAfter: 1);
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(["T.A;W.20"], presses);
            Assert.Equal(["RP:M.Up.18.35497724;M.Down.22.35497724", "clear", "RP:M.Up.18.35497724;M.Down.22.35497724", "clear"], bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        [Fact]
        public async Task Execute_RepelMessage_DroppedPressSentAgain()
        {
            (FakeBot bot, List<string> presses) = RepelBot(takenAfter: 2);
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance) { RepelPressConfirm = TimeSpan.FromMilliseconds(100) }
                .ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(["T.A;W.20", "T.A;W.20"], presses);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        [Fact]
        public async Task Execute_RepelMessage_PressNeverTaken_ParksNamingTheSnapshot()
        {
            (FakeBot bot, List<string> presses) = RepelBot(takenAfter: int.MaxValue);
            GameState state = Encountering(10, 20);
            RecordingLogger<RunEncounterEvent> log = new();
            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), log) { RepelPressConfirm = TimeSpan.FromMilliseconds(50) }
                .ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(3, presses.Count);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            var notClosed = Assert.Single(log.Entries, e => e.Message == "[Run] The Repel message did not close. ");
            Assert.Equal(LogLevel.Warning, notClosed.Level);
            Assert.Equal($"Waited for the Repel message to take the A; the game state stayed {RepelWaiting}", Assert.IsType<GameStateTimeoutException>(notClosed.Exception).Message);
        }

        [Fact]
        public async Task Execute_RepelMessage_NoPressBeforeTheWait()
        {
            List<string> presses = [];
            FakeBot bot = HgssBot(10, 20, presses.Add);
            bot.State = new ScriptedReader(Free, RepelPrinting);
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance) { RepelStale = TimeSpan.FromMilliseconds(100) }
                .ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Empty(presses);
            Assert.Equal(EventState.Waiting, state.State.Peek());
        }

        private static readonly GameSnapshot TrainerChallenge = new(GameScreen.FieldTask, null, 3739, null, 0x0203FF45);

        [Fact]
        public async Task HgssRun_TrainerChallenge_HandsOverToBattleStart()
        {
            List<string> presses = [];
            FakeBot bot = HgssBot(10, 20, presses.Add);
            bot.State = new ScriptedReader(Free, Free, TrainerChallenge);
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([EventState.BattleStart], state.State);
            Assert.Equal(["RP:M.Up.18.35497724;M.Down.22.35497724", "clear"], bot.Macros);
            Assert.Empty(presses);
        }

        [Fact]
        public async Task HgssRun_TrainerChallengeAtTheGuard_HandsOverWithoutRunning()
        {
            List<string> presses = [];
            FakeBot bot = HgssBot(10, 20, presses.Add);
            bot.State = new ScriptedReader(TrainerChallenge);
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([EventState.BattleStart], state.State);
            Assert.Empty(bot.Macros);
            Assert.Empty(presses);
        }

        // HGSS's script-2022 snapshot means nothing on RS: it is a lock like any other there, and nothing is pressed.
        [Fact]
        public async Task Execute_Rs_NoRepelStop()
        {
            FakeMemoryClient memory = new();
            memory.Place(0x02025734, [.. BitConverter.GetBytes((short)14), .. BitConverter.GetBytes((short)4)]);
            GameProfile rs = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()));
            List<string> presses = [];
            FakeBot bot = new(Task.CompletedTask, new GameProfile(rs.Flavor, rs.Capabilities, [0], (_, _) => new RsPointerService(), rs.Parser,
                rs.BattleParser, rs.CreateOverworldReader, rs.Maps, rs.Graph, rs.Pathfinding, rs.CreateStateReader, rs.CreateBattleEvent, rs.SaveGame,
                createNavigatorEvent: rs.CreateNavigatorEvent, createStarterHuntSteps: rs.CreateStarterHuntSteps, closeRepelMessage: rs.CloseRepelMessage, rateInputs: rs.RateInputs))
            {
                State = new ScriptedReader(Free, RepelWaiting),
                Overworld = new RsOverworldReader(memory, new RsPointerService()),
                Pressed = presses.Add,
            };
            GameState state = Encountering(14, 4);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 1), NullLogger<RunEncounterEvent>.Instance) { NoBattleWithin = TimeSpan.FromMilliseconds(100) }
                .ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Empty(presses);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(["RP:M.Up.3.33707828:H.B.1;M.Down.5.33707828", "clear"], bot.Macros);
        }

        // Sapphire rev 2, RsPointerService.For("AXPE") (milestone-builder.md, "The Repel message on Ruby and
        // Sapphire"): WaitForAorBPress + 1, IsFieldMessageBoxHidden + 1 and S_RepelWoreOff + 8.
        private const uint RsWaitForAorB = 0x080670E5;
        private const uint RsPrinting = 0x08064CA9;
        private const uint RsRepelReturn = 0x081C3394;
        private const string RsRunMacro = "RP:M.Up.3.33707828:H.B.1;M.Down.5.33707828";

        private static (byte Lock, byte Mode, uint Native, byte Depth, uint Stack0) RsAt(byte lockByte, byte mode, uint native, uint stack0 = RsRepelReturn)
            => (lockByte, mode, native, 1, stack0);

        private static readonly (byte Lock, byte Mode, uint Native, byte Depth, uint Stack0) RsWaiting = RsAt(1, 2, RsWaitForAorB);
        private static readonly (byte Lock, byte Mode, uint Native, byte Depth, uint Stack0) RsClosed = RsAt(0, 0, RsWaitForAorB);

        // An RS Run hunt from (14, 4). The seek sees the free field, then a lock; once a read has shown lock 0, the
        // field is free, then a battle. Events records each script read, each press and that free read.
        private static (FakeBot Bot, List<(string Event, int Macros)> Events) RsBot(
            Func<int, int, (byte Lock, byte Mode, uint Native, byte Depth, uint Stack0)> script, string? gameCode = "AXPE")
        {
            FakeMemoryClient memory = new();
            memory.Place(0x02025734, [.. BitConverter.GetBytes((short)14), .. BitConverter.GetBytes((short)4)]);
            GameProfile rs = RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()));
            RsPointerService addresses = RsPointerService.For(gameCode);
            List<(string, int)> events = [];
            int reads = 0;
            int presses = 0;
            int seekReads = 0;
            bool closed = false;
            bool freeSeen = false;
            FakeBot bot = null!;
            bot = new(Task.CompletedTask, new GameProfile(rs.Flavor, rs.Capabilities, [0], (_, _) => addresses, rs.Parser,
                rs.BattleParser, rs.CreateOverworldReader, rs.Maps, rs.Graph, rs.Pathfinding, rs.CreateStateReader, rs.CreateBattleEvent, rs.SaveGame,
                createNavigatorEvent: rs.CreateNavigatorEvent, createStarterHuntSteps: rs.CreateStarterHuntSteps, closeRepelMessage: rs.CloseRepelMessage, rateInputs: rs.RateInputs))
            {
                GameCode = gameCode,
                Overworld = new RsOverworldReader(memory, addresses),
                Pressed = macro =>
                {
                    presses++;
                    events.Add((macro, bot.Macros.Count));
                },
                ChainBlocks = blocks =>
                {
                    Assert.Equal([(0x030006A4u, 1), (0x030005B8u, 16)], blocks.Select(b => (b.Anchor, b.Length)));
                    (byte Lock, byte Mode, uint Native, byte Depth, uint Stack0) s = script(++reads, presses);
                    closed |= s.Lock == 0;
                    events.Add(($"read {reads}: lock {s.Lock} mode {s.Mode} native {s.Native:X8}", bot.Macros.Count));
                    byte[] context = new byte[16];
                    context[0] = s.Depth;
                    context[1] = s.Mode;
                    BitConverter.GetBytes(s.Native).CopyTo(context, 4);
                    BitConverter.GetBytes(s.Stack0).CopyTo(context, 0xC);
                    return [new(ChainBlockStatus.Ok, 0, [s.Lock]), new(ChainBlockStatus.Ok, 0, context)];
                },
            };
            bot.State = new FuncReader(() =>
            {
                if (!closed) return ++seekReads == 1 ? Free : Lock;
                if (freeSeen) return Battle;
                freeSeen = true;
                events.Add(("free", bot.Macros.Count));
                return Free;
            });
            return (bot, events);
        }

        private static async Task<string> ExecuteLogged(FakeBot bot, GameState state)
        {
            RecordingLogger<RunEncounterEvent> log = new();
            await RsRun(bot, log).ExecuteWithResultAsync(state, CancellationToken.None);
            return string.Join(Environment.NewLine, log.Entries.Select(e => e.Message));
        }

        private static RunEncounterEvent RsRun(FakeBot bot, ILogger<RunEncounterEvent> logger) => new(bot, new EncounterParams(EncounterType.Run, yRange: 1), logger)
        {
            LockedHandOff = TimeSpan.FromMilliseconds(1),
            RepelPressConfirm = TimeSpan.FromMilliseconds(50),
            RepelStale = TimeSpan.FromMilliseconds(100),
        };

        [Fact]
        public async Task Rs_RepelMessage_ClosedWithOneAAndTheRunResumes()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, presses) => presses == 0 ? RsWaiting : RsClosed);
            GameState state = Encountering(14, 4);

            string log = await ExecuteLogged(bot, state);

            Assert.Equal([
                ("read 1: lock 1 mode 2 native 080670E5", 2),
                ("read 2: lock 1 mode 2 native 080670E5", 2),
                ("T.A;W.20", 2),
                ("read 3: lock 0 mode 0 native 080670E5", 2),
                ("free", 2),
            ], events);
            Assert.Equal([RsRunMacro, "clear", RsRunMacro, "clear"], bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Contains("[Run] REPEL's effect wore off: closed with 1 A, confirmed by lock 0 (lock 0, mode 0, native 0x080670E5, depth 1, stack[0] 0x081C3394)", log);
        }

        // An A before the wait is eaten: none while the text prints, mode 2 and 1 with IsFieldMessageBoxHidden; the A
        // follows the first read at the wait.
        [Fact]
        public async Task Rs_RepelMessage_NoPressWhilePrinting()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((read, presses) =>
                presses > 0 ? RsClosed : read <= 5 ? RsAt(1, (byte)(read % 2 == 1 ? 2 : 1), RsPrinting) : RsWaiting);
            GameState state = Encountering(14, 4);

            await RsRun(bot, NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            int press = Assert.Single(Enumerable.Range(0, events.Count), i => events[i].Event == "T.A;W.20");
            Assert.Equal("read 6: lock 1 mode 2 native 080670E5", events[press - 1].Event);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        [Fact]
        public async Task Rs_RepelMessage_NeverAtTheWait_ParksWithNoPress()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, _) => RsAt(1, 2, RsPrinting));
            GameState state = Encountering(14, 4);

            string log = await ExecuteLogged(bot, state);

            Assert.DoesNotContain(events, e => e.Event == "T.A;W.20");
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal([RsRunMacro, "clear"], bot.Macros);
            Assert.Contains("[Run] The Repel message did not close. Waited for the Repel message to wait for A; the script state stayed lock 1, mode 2, native 0x08064CA9", log);
        }

        [Fact]
        public async Task Rs_OtherScriptAtWait_NoPress_TodaysPath()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, _) => RsAt(1, 2, RsWaitForAorB, 0x081C2E54));
            GameState state = Encountering(14, 4);

            string log = await ExecuteLogged(bot, state);

            Assert.Equal([("read 1: lock 1 mode 2 native 080670E5", 2)], events);
            Assert.Equal([RsRunMacro, "clear"], bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Contains("[Run] lock handed over: not the Repel message (lock 1, mode 2, native 0x080670E5, depth 1, stack[0] 0x081C2E54)", log);
        }

        [Fact]
        public async Task Rs_RepelMessage_DroppedPressSentAgain()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, presses) => presses < 2 ? RsWaiting : RsClosed);
            GameState state = Encountering(14, 4);

            await RsRun(bot, NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(2, events.Count(e => e.Event == "T.A;W.20"));
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        [Fact]
        public async Task Rs_RepelMessage_TakenButLockStays_OnePressThenParks()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, presses) => presses == 0 ? RsWaiting : RsAt(1, 1, RsWaitForAorB));
            GameState state = Encountering(14, 4);

            string log = await ExecuteLogged(bot, state);

            Assert.Equal(1, events.Count(e => e.Event == "T.A;W.20"));
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal([RsRunMacro, "clear"], bot.Macros);
            Assert.Contains("[Run] The Repel message did not close. Waited for the Repel message to take the A; the script state stayed lock 1, mode 1", log);
        }

        [Fact]
        public async Task Rs_RepelMessage_NeverTaken_ParksAfterThreeNamingTheRead()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, _) => RsWaiting);
            GameState state = Encountering(14, 4);

            string log = await ExecuteLogged(bot, state);

            Assert.Equal(3, events.Count(e => e.Event == "T.A;W.20"));
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal([RsRunMacro, "clear"], bot.Macros);
            Assert.Contains("[Run] The Repel message did not close. Waited for the Repel message to take the A; the script state stayed lock 1, mode 2, native 0x080670E5, depth 1, stack[0] 0x081C3394", log);
        }

        [Fact]
        public async Task Rs_NoScriptReadOnAnEncounter()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, _) => RsWaiting);
            bot.State = new ScriptedReader(Free, Lock, Lock, Battle);
            GameState state = Encountering(14, 4);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 1), NullLogger<RunEncounterEvent>.Instance) { LockedHandOff = TimeSpan.FromSeconds(4) }
                .ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Empty(events);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        [Fact]
        public async Task Rs_NoPerGamePart_NoReadNoPress()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, _) => RsWaiting, gameCode: null);
            GameState state = Encountering(14, 4);

            await RsRun(bot, NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Empty(events);
            Assert.Equal([RsRunMacro, "clear"], bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        [Fact]
        public async Task HgssRunOffTheLineParksWithoutPressing()
        {
            FakeBot bot = HgssBot(10, 23);
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public async Task HgssBattleUpBeforeTheLineReadGoesToTheBattle()
        {
            List<string> presses = [];
            FakeBot bot = HgssBot(0, 0, presses.Add);
            bot.State = new ScriptedReader(new GameSnapshot(GameScreen.BattleMenu, null, null, null, null));
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Empty(bot.Macros);
            Assert.Empty(presses);
        }

        [Fact]
        public async Task HgssRepelMessageUpAtTheGuardIsClosedThenTheLineRuns()
        {
            List<string> presses = [];
            FakeBot bot = HgssBot(10, 20, presses.Add);
            int reads = 0;
            int afterTaken = 0;
            bot.State = new FuncReader(() => presses.Count == 0
                ? (++reads == 1 ? RepelPrinting : RepelWaiting)
                : ++afterTaken switch { 1 => RepelTaken, 2 or 3 => Free, _ => Battle });
            GameState state = Encountering(10, 20);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(["T.A;W.20"], presses);
            Assert.Equal(["RP:M.Up.18.35497724;M.Down.22.35497724", "clear"], bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        [Fact]
        public async Task Rs_LockAtTheGuardThatIsTheRepelMessage_ClosedThenTheLineRuns()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, presses) => presses == 0 ? RsWaiting : RsClosed);
            int freeReads = 0;
            bot.State = new FuncReader(() => !events.Any(e => e.Event == "T.A;W.20") ? Lock : ++freeReads <= 2 ? Free : Battle);
            GameState state = Encountering(14, 4);

            await RsRun(bot, NullLogger<RunEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([
                ("read 1: lock 1 mode 2 native 080670E5", 0),
                ("read 2: lock 1 mode 2 native 080670E5", 0),
                ("T.A;W.20", 0),
                ("read 3: lock 0 mode 0 native 080670E5", 0),
            ], events);
            Assert.Equal([RsRunMacro, "clear"], bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        [Fact]
        public async Task Rs_LockAtTheGuardThatIsNotTheRepelMessage_GoesToTheBattleUnpressed()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, _) => RsAt(1, 2, RsWaitForAorB, 0x081C2E54));
            bot.State = new ScriptedReader(Lock);
            GameState state = Encountering(14, 4);

            string log = await ExecuteLogged(bot, state);

            Assert.Equal([("read 1: lock 1 mode 2 native 080670E5", 0)], events);
            Assert.Empty(bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Contains("[Run] lock handed over: not the Repel message (lock 1, mode 2, native 0x080670E5, depth 1, stack[0] 0x081C2E54)", log);
        }

        [Fact]
        public async Task Rs_LockAtTheGuardThatBecomesABattle_GoesToTheBattleUnread()
        {
            (FakeBot bot, List<(string Event, int Macros)> events) = RsBot((_, _) => RsWaiting);
            bot.State = new ScriptedReader(Lock, Lock, Battle);
            GameState state = Encountering(14, 4);

            await new RunEncounterEvent(bot, new EncounterParams(EncounterType.Run, yRange: 1), NullLogger<RunEncounterEvent>.Instance) { LockedHandOff = TimeSpan.FromSeconds(4) }
                .ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Empty(events);
            Assert.Empty(bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        private static GameProfile Telling => FakeBot.DefaultProfile() with { TellsSeekStops = true };

        private static IGameStateReader StopsAfter(int freeReads)
        {
            int reads = 0;
            return new FuncReader(() => ++reads <= freeReads ? Free : throw new GameStateTimeoutException("a scripted stop", Free));
        }

        private static async Task<List<string>> RunTold(FakeBot bot, IGameStateReader reader, GameState state, EventState endsOn)
        {
            List<string> told = [];
            bot.State = reader;

            await OrchestratorEvent.BuildEncounter(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLoggerFactory.Instance, s =>
            {
                told.Add(s);
                return Task.CompletedTask;
            }).ExecuteAsync(state, CancellationToken.None);

            Assert.Equal([endsOn], state.State);
            return told;
        }

        [Theory]
        [InlineData(10, 23, 0, 1, "fake.nds: the hunt stopped. The player is off the line the hunt runs on. The middle of the line is 3 tiles up from where the player stands: walk back to it, then press Resume.")]
        [InlineData(10, 23, 74, 1, "fake.nds: the hunt stopped. The player is on another map than the hunting spot, perhaps after a blackout: walk back to the hunting spot, then press Resume.")]
        [InlineData(10, 20, 0, 0, "fake.nds: the hunt stopped. The player cannot walk yet: a menu or a message is probably open. Close it, walk back to the hunting spot if the player has left it, then press Resume.")]
        [InlineData(10, 20, 0, 1, "fake.nds: the hunt stopped. The player cannot move, and no wild battle has started. The bot cannot tell why: most likely a trainer, a Repel that ran out, poison or a sign. Finish it by hand, walk back to the hunting spot if the player has left it, then press Resume.")]
        public async Task RunStops_ToldOnce(int x, int y, int startMapId, int freeReads, string expected)
        {
            GameState state = Encountering(10, 20);
            state.StartMapId = startMapId;

            List<string> told = await RunTold(HgssBot(x, y, profile: Telling), StopsAfter(freeReads), state, EventState.Waiting);

            Assert.Equal([expected], told);
        }

        [Theory]
        [InlineData(10, 23, 1)]
        [InlineData(10, 20, 0)]
        [InlineData(10, 20, 1)]
        public async Task HgssSeekStops_SendNothing(int x, int y, int freeReads)
        {
            Assert.Empty(await RunTold(HgssBot(x, y), StopsAfter(freeReads), Encountering(10, 20), EventState.Waiting));
        }

        [Theory]
        [InlineData(14, 9, 1)]
        [InlineData(14, 4, 0)]
        [InlineData(14, 4, 1)]
        public async Task RsSeekStops_SendNothing(short x, short y, int freeReads)
        {
            FakeMemoryClient memory = new();

            Assert.Empty(await RunTold(SpinEncounterEventTests.RsBot(x, y, 0x22, memory: memory), StopsAfter(freeReads), Encountering(14, 4), EventState.Waiting));
            Assert.DoesNotContain(memory.ByteReads, r => r.Address == new RsPointerService().PlayerLocation);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task BattleFound_TellsNothing(bool trainer)
        {
            ScriptedReader reader = new(Free, Free, trainer ? TrainerChallenge : Battle);

            Assert.Empty(await RunTold(HgssBot(10, 20, profile: Telling), reader, Encountering(10, 20), EventState.BattleStart));
        }

        private static (FakeBot Bot, List<(string Macro, GameSnapshot At)> Presses) DpptBot(GameFlavor flavor, params GameSnapshot[][] stages)
        {
            DpptPointerService table = flavor == GameFlavor.Pt ? DpptPointerService.Pt : DpptPointerService.Dp;
            PokemonMetadataService metadata = new(null!);
            MapService maps = new(new Dictionary<int, Map>());
            GameProfile dppt = flavor == GameFlavor.Pt ? DpptProfile.CreatePt(metadata, maps) : DpptProfile.CreateDp(metadata, maps);
            FakeMemoryClient memory = new();
            memory.Place((uint)table.MapAndTileOffset + 8, [.. BitConverter.GetBytes(10), .. BitConverter.GetBytes(20)]);
            Queue<GameSnapshot>[] queues = [.. stages.Select(stage => new Queue<GameSnapshot>(stage))];
            List<(string Macro, GameSnapshot At)> presses = [];
            GameSnapshot last = default;
            FakeBot bot = new(Task.CompletedTask, new GameProfile(dppt.Flavor, dppt.Capabilities, [0], (_, _) => table, dppt.Parser,
                dppt.BattleParser, dppt.CreateOverworldReader, dppt.Maps, dppt.Graph, dppt.Pathfinding, dppt.CreateStateReader, dppt.CreateBattleEvent, dppt.SaveGame,
                createNavigatorEvent: dppt.CreateNavigatorEvent, createStarterHuntSteps: dppt.CreateStarterHuntSteps, rateInputs: dppt.RateInputs,
                isRepelMessage: dppt.IsRepelMessage, closeRepelMessage: dppt.CloseRepelMessage, isTrainerChallenge: dppt.IsTrainerChallenge) { TellsSeekStops = true })
            {
                Overworld = new DpptOverworldReader(memory, table),
                Pressed = macro => presses.Add((macro, last)),
            };
            bot.State = new FuncReader(() =>
            {
                Queue<GameSnapshot> stage = queues[presses.Count];
                return last = stage.Count > 1 ? stage.Dequeue() : stage.Peek();
            });
            return (bot, presses);
        }

        private static string[] DpptRunMacro(FakeBot bot)
        {
            uint y = ((DpptPointerService)bot.Addresses).RunWatchY;
            return [$"RP:M.Up.18.{y}:H.B.1;M.Down.22.{y}", "clear"];
        }

        private static readonly GameSnapshot PoisonPrinting = new(GameScreen.FieldTask, null, 2003, null, null, 0x0203A2F1, TextPrinter: 0);
        private static readonly GameSnapshot PoisonArrow = PoisonPrinting with { TextPrinter = 2, TextCursor = 1 };
        private static readonly GameSnapshot PoisonClosing = PoisonPrinting with { TextPrinter = null };

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public async Task DpptRun_PoisonMessage_ClosedWithOneAAndTheRunResumes(GameFlavor flavor)
        {
            var (bot, presses) = DpptBot(flavor, [Free, Free, PoisonPrinting, PoisonPrinting, PoisonArrow], [PoisonClosing, Free, Free, Battle]);

            Assert.Empty(await RunTold(bot, bot.State, Encountering(10, 20), EventState.BattleStart));

            Assert.Equal([("H.A.4", PoisonArrow)], presses);
            Assert.Equal([.. DpptRunMacro(bot), .. DpptRunMacro(bot)], bot.Macros);
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public async Task DpptRun_PoisonMessageAtTheGuard_ClosedThenTheLineRuns(GameFlavor flavor)
        {
            var (bot, presses) = DpptBot(flavor, [PoisonPrinting, PoisonArrow], [PoisonClosing, Free, Free, Battle]);

            Assert.Empty(await RunTold(bot, bot.State, Encountering(10, 20), EventState.BattleStart));

            Assert.Equal([("H.A.4", PoisonArrow)], presses);
            Assert.Equal(DpptRunMacro(bot), bot.Macros);
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public async Task DpptRun_PoisonMessageDoesNotClose_ToldOnce(GameFlavor flavor)
        {
            var (bot, presses) = DpptBot(flavor, [Free, Free, PoisonArrow], [PoisonArrow], [PoisonArrow]);

            List<string> told = await RunTold(bot, bot.State, Encountering(10, 20), EventState.Waiting);

            Assert.Equal(["fake.nds: the hunt stopped. The player cannot walk yet: a menu or a message is probably open. Close it, walk back to the hunting spot if the player has left it, then press Resume."], told);
            Assert.Equal([("H.A.4", PoisonArrow), ("H.A.4", PoisonArrow)], presses);
            Assert.Equal(DpptRunMacro(bot), bot.Macros);
        }

        [Theory]
        [InlineData(GameFlavor.DP, 3850)]
        [InlineData(GameFlavor.Pt, 3928)]
        public async Task DpptRun_TrainerChallenge_HandsOverToBattleStart(GameFlavor flavor, int script)
        {
            var (bot, presses) = DpptBot(flavor, [Free, Free, TrainerChallenge with { Script = script }]);

            Assert.Empty(await RunTold(bot, bot.State, Encountering(10, 20), EventState.BattleStart));

            Assert.Empty(presses);
            Assert.Equal(DpptRunMacro(bot), bot.Macros);
        }

        [Fact]
        public async Task CancelledSeek_TellsNothing()
        {
            FakeBot bot = HgssBot(10, 20, profile: Telling);
            bot.State = new ScriptedReader(Free);
            List<string> told = [];
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(100));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OrchestratorEvent.BuildEncounter(bot, new EncounterParams(EncounterType.Run, yRange: 2), NullLoggerFactory.Instance, s =>
            {
                told.Add(s);
                return Task.CompletedTask;
            }).ExecuteAsync(Encountering(10, 20), cts.Token));

            Assert.Empty(told);
        }
    }
}
