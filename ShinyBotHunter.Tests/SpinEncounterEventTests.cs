using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Tests
{
    // The Spin macros come from the registry, so the working directory has to be the app project before anything
    // touches MacroRegistry.Instance (see MacroTests).
    [Collection("macro-registry")]
    public class SpinEncounterEventTests
    {
        private static readonly HgssPointerService Hgss = new();
        private const uint AnchorTarget = 0x02300000;

        private const uint RsPosition = 0x02025734; // gSaveBlock1.pos
        private const uint RsFacing = 0x030048B8;   // gObjectEvents[0] + 0x18

        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);
        private static readonly GameSnapshot Battle = new(GameScreen.BattleTurn, null, null, null, null);

        public SpinEncounterEventTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private sealed class ScriptedReader(params GameSnapshot[] snapshots) : IGameStateReader
        {
            private readonly Queue<GameSnapshot> queue = new(snapshots);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
        }

        private static GameState Encountering(int startX, int startY)
        {
            GameState state = new() { Profile = FakeBot.DefaultProfile(), StartX = startX, StartY = startY };
            state.State.Push(EventState.Encountering);
            return state;
        }

        private static FakeBot HgssBot(int x, int y, Direction facing, GameProfile? profile = null)
        {
            FakeMemoryClient memory = new();
            memory.Place(Hgss.Anchor, BitConverter.GetBytes(AnchorTarget));
            memory.Place((uint)(AnchorTarget + Hgss.FacingOffset), [(byte)facing]);
            memory.Place(Hgss.TrainerX, BitConverter.GetBytes((uint)x << 16));
            memory.Place(Hgss.TrainerY, BitConverter.GetBytes((uint)y << 16));
            return new FakeBot(Task.CompletedTask, profile) { State = new ScriptedReader(Free, Battle), Overworld = new HgssOverworldReader(memory, Hgss) };
        }

        internal static FakeBot RsBot(short x, short y, byte facing, Action? chainRead = null, FakeMemoryClient? memory = null)
        {
            memory ??= new();
            memory.Place(RsPosition, [.. BitConverter.GetBytes(x), .. BitConverter.GetBytes(y)]);
            memory.Place(RsFacing, [facing]);
            return new FakeBot(Task.CompletedTask, RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>())))
            {
                ChainBlocks = _ =>
                {
                    chainRead?.Invoke();
                    return [];
                },
                State = new ScriptedReader(Free, Battle),
                Overworld = new RsOverworldReader(memory, new RsPointerService()),
            };
        }

        [Theory]
        [InlineData(Direction.Up, "T.Left;W.5;T.Down;W.5;T.Right;W.5;T.Up;W.5")]
        [InlineData(Direction.Left, "T.Down;W.5;T.Right;W.5;T.Up;W.5;T.Left;W.5")]
        [InlineData(Direction.Down, "T.Right;W.5;T.Up;W.5;T.Left;W.5;T.Down;W.5")]
        [InlineData(Direction.Right, "T.Up;W.5;T.Left;W.5;T.Down;W.5;T.Right;W.5")]
        public async Task HgssSpinMacroIsTodaysText(Direction facing, string expected)
        {
            FakeBot bot = HgssBot(10, 20, facing);
            GameState state = Encountering(10, 20);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.True(found);
            Assert.Equal(["RP:" + expected, "clear"], bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        // rs-wild-encounter.md, "A full circle": the facing nibble is 2 up, 3 left, 1 down, 4 right.
        [Theory]
        [InlineData((byte)0x22, "M.Left.51.50350262;M.Down.17.50350262;M.Right.68.50350262;M.Up.34.50350262")]
        [InlineData((byte)0x33, "M.Down.17.50350262;M.Right.68.50350262;M.Up.34.50350262;M.Left.51.50350262")]
        [InlineData((byte)0x11, "M.Right.68.50350262;M.Up.34.50350262;M.Left.51.50350262;M.Down.17.50350262")]
        [InlineData((byte)0x44, "M.Up.34.50350262;M.Left.51.50350262;M.Down.17.50350262;M.Right.68.50350262")]
        public async Task RsSpinMacroIsTheResearchDocText(byte facing, string expected)
        {
            FakeBot bot = RsBot(14, 4, facing);
            GameState state = Encountering(14, 4);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.True(found);
            Assert.Equal(["RP:" + expected, "clear"], bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
        }

        [Fact]
        public async Task RsPlayerOffTheStartTileStopsWithoutTurning()
        {
            FakeBot bot = RsBot(14, 5, 0x22);
            GameState state = Encountering(14, 4);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.False(found);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Empty(bot.Macros);
            Assert.Equal("The player moved while turning.", SpinEncounterEvent.MovedWhileTurning);
        }

        private const string HgssUpSpin = "T.Left;W.5;T.Down;W.5;T.Right;W.5;T.Up;W.5";
        private const string RsUpSpin = "M.Left.51.50350262;M.Down.17.50350262;M.Right.68.50350262;M.Up.34.50350262";

        private static GameSnapshot At(GameScreen screen) => new(screen, null, null, null, null);

        [Theory]
        [InlineData(true, GameScreen.FieldTask)]
        [InlineData(false, GameScreen.FieldTask)]
        [InlineData(false, GameScreen.Transitioning)]
        [InlineData(false, GameScreen.OtherApp)]
        public async Task LockWithNoBattleStops(bool rs, GameScreen screen)
        {
            FakeBot bot = rs ? RsBot(14, 4, 0x22) : HgssBot(14, 4, Direction.Up);
            bot.State = new ScriptedReader(Free, At(screen));
            GameState state = Encountering(14, 4);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance) { NoBattleWithin = TimeSpan.FromMilliseconds(100) }.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.False(found);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(["RP:" + (rs ? RsUpSpin : HgssUpSpin), "clear"], bot.Macros);
            Assert.Equal("Something other than a wild battle started.", SpinEncounterEvent.NotAWildBattle);
        }

        // pointer-discovery.md: the encounter task 020551B9, then the load, then the battle app.
        [Fact]
        public async Task HgssEncounterHandsOverThroughTheFieldTaskAndLoad()
        {
            FakeBot bot = HgssBot(10, 20, Direction.Up);
            bot.State = new ScriptedReader(Free, Free, new GameSnapshot(GameScreen.FieldTask, null, null, null, 0x020551B9),
                At(GameScreen.Transitioning), At(GameScreen.BattleStarting));
            GameState state = Encountering(10, 20);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.True(found);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Equal(["RP:" + HgssUpSpin, "clear"], bot.Macros);
        }

        private static readonly GameSnapshot TrainerChallenge = new(GameScreen.FieldTask, null, 3739, null, 0x0203FF45);

        [Fact]
        public async Task HgssSpin_TrainerChallenge_HandsOverToBattleStart()
        {
            FakeBot bot = HgssBot(10, 20, Direction.Up);
            bot.State = new ScriptedReader(Free, Free, TrainerChallenge);
            GameState state = Encountering(10, 20);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.True(found);
            Assert.Equal([EventState.BattleStart], state.State);
            Assert.Equal(["RP:" + HgssUpSpin, "clear"], bot.Macros);
        }

        [Fact]
        public async Task HgssSpin_TrainerChallengeAtTheGuard_HandsOverWithoutTurning()
        {
            FakeBot bot = HgssBot(10, 20, Direction.Up);
            bot.State = new ScriptedReader(TrainerChallenge);
            GameState state = Encountering(10, 20);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.True(found);
            Assert.Equal([EventState.BattleStart], state.State);
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public async Task RsEncounterHandsOverAfterTheLock()
        {
            int chainReads = 0;
            FakeBot bot = RsBot(14, 4, 0x22, () => chainReads++);
            bot.State = new ScriptedReader(Free, Free, At(GameScreen.FieldTask), Battle);
            GameState state = Encountering(14, 4);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance) { LockedHandOff = TimeSpan.FromSeconds(4) }.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.True(found);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Equal(["RP:" + RsUpSpin, "clear"], bot.Macros);
            Assert.Equal(0, chainReads);
        }

        [Fact]
        public async Task Seek_LockHeldPastTheHandOff_ReturnsAsABattle()
        {
            ScriptedReader game = new(Free, At(GameScreen.FieldTask));

            (TimeSpan locked, GameSnapshot at) = await SpinEncounterEvent.SeekAsync(game, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(50), NullLogger.Instance, CancellationToken.None);

            Assert.InRange(locked, TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(5));
            Assert.Equal(At(GameScreen.FieldTask), at);
        }

        // Run's stop at the Repel message: the field task matching stopAt ends the seek at once, before the deadline.
        [Fact]
        public async Task Seek_StopAt_ReturnsTheSnapshotBeforeTheDeadline()
        {
            GameSnapshot message = new(GameScreen.FieldTask, null, 2022, null, 0x0203FF45, 0x02041001);
            ScriptedReader game = new(Free, At(GameScreen.FieldTask), message);
            System.Diagnostics.Stopwatch elapsed = System.Diagnostics.Stopwatch.StartNew();

            (_, GameSnapshot at) = await SpinEncounterEvent.SeekAsync(game, TimeSpan.FromSeconds(10), null, NullLogger.Instance, CancellationToken.None, s => s.Script == 2022);

            Assert.Equal(message, at);
            Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(5));
        }

        [Fact]
        public async Task Seek_NullHandOff_LockStillTimesOut()
        {
            ScriptedReader game = new(Free, At(GameScreen.FieldTask));

            GameStateTimeoutException ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() =>
                SpinEncounterEvent.SeekAsync(game, TimeSpan.FromMilliseconds(100), null, NullLogger.Instance, CancellationToken.None));

            Assert.Equal("a battle within 0.1 s of the field leaving free", ex.WaitingFor);
        }

        // The hand-off clears the repeat macro and goes to BattleStart; RsBattleEvent reads what locked the field.
        [Fact]
        public async Task RsSpin_LockPastTheHandOff_HandsOverToBattleStart()
        {
            int chainReads = 0;
            FakeBot bot = RsBot(14, 4, 0x22, () => chainReads++);
            bot.State = new ScriptedReader(Free, Free, At(GameScreen.FieldTask));
            GameState state = Encountering(14, 4);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance) { LockedHandOff = TimeSpan.FromMilliseconds(50) }.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.True(found);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Equal(["RP:" + RsUpSpin, "clear"], bot.Macros);
            Assert.Equal(0, chainReads);
        }

        [Fact]
        public void BuildEncounter_HandOffIsTheProfiles()
        {
            Assert.Equal(TimeSpan.FromSeconds(4), RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>())).SeekLockHandOff);
            SpinEncounterEvent rsSpin = (SpinEncounterEvent)OrchestratorEvent.BuildEncounter(RsBot(14, 4, 0x22), new EncounterParams(EncounterType.Spin), NullLoggerFactory.Instance, _ => Task.CompletedTask);
            SpinEncounterEvent hgssSpin = (SpinEncounterEvent)OrchestratorEvent.BuildEncounter(HgssBot(14, 4, Direction.Up), new EncounterParams(EncounterType.Spin), NullLoggerFactory.Instance, _ => Task.CompletedTask);
            RunEncounterEvent hgssRun = (RunEncounterEvent)OrchestratorEvent.BuildEncounter(HgssBot(14, 4, Direction.Up), new EncounterParams(EncounterType.Run, yRange: 2), NullLoggerFactory.Instance, _ => Task.CompletedTask);

            Assert.Equal(TimeSpan.FromSeconds(4), rsSpin.LockedHandOff);
            Assert.Null(hgssSpin.LockedHandOff);
            Assert.Null(hgssRun.LockedHandOff);
        }

        [Fact]
        public async Task SpinLogsTheSeekInTwoParts()
        {
            FakeBot bot = RsBot(14, 4, 0x22);
            bot.State = new ScriptedReader(Free, Free, At(GameScreen.FieldTask), Battle);
            GameState state = Encountering(14, 4);
            RecordingLogger<SpinEncounterEvent> log = new();

            await new SpinEncounterEvent(bot, log).ExecuteWithResultAsync(state, CancellationToken.None);

            string text = string.Join(Environment.NewLine, log.Entries.Select(e => e.Message));
            Assert.Matches(@"\[Spin\] seek: (\d+) ms from the macro to the field leaving free, (\d+) ms to the battle screen", text);
            Assert.Contains("[Spin] facing=", text);
            Assert.Contains("[Spin] Found battle after ", text);
        }

        // Twenty locks add up to more than the bound, but none reaches it alone: each FieldFree resets the clock, and
        // the macro is neither cleared nor sent again.
        [Fact]
        public async Task LockThatClearsGoesOnSeeking()
        {
            FakeBot bot = RsBot(14, 4, 0x22);
            bot.State = new ScriptedReader([Free, Free, .. Enumerable.Repeat<GameSnapshot[]>([At(GameScreen.FieldTask), Free], 20).SelectMany(r => r), Battle]);
            GameState state = Encountering(14, 4);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance) { NoBattleWithin = TimeSpan.FromMilliseconds(500) }.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.True(found);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Equal(["RP:" + RsUpSpin, "clear"], bot.Macros);
        }

        [Fact]
        public async Task FreeFieldIsUnbounded()
        {
            FakeBot bot = RsBot(14, 4, 0x22);
            bot.State = new ScriptedReader(Free);
            GameState state = Encountering(14, 4);
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(300));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance) { NoBattleWithin = TimeSpan.FromMilliseconds(50) }.ExecuteWithResultAsync(state, cts.Token));

            Assert.Equal(EventState.Encountering, state.State.Peek());
            Assert.Equal(["RP:" + RsUpSpin, "clear"], bot.Macros);
        }

        [Fact]
        public async Task HgssPlayerOffTheStartTileStops()
        {
            FakeBot bot = HgssBot(11, 20, Direction.Up);
            GameState state = Encountering(10, 20);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.False(found);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public async Task HgssBattleUpBeforeTheTileReadGoesToTheBattle()
        {
            FakeBot bot = new(Task.CompletedTask) { State = new ScriptedReader(At(GameScreen.BattleMenu)) };
            GameState state = Encountering(10, 20);

            bool found = await new SpinEncounterEvent(bot, NullLogger<SpinEncounterEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.True(found);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Empty(bot.Macros);
        }

        private static GameProfile Telling => FakeBot.DefaultProfile() with { TellsSeekStops = true };

        private static IGameStateReader StopsAfter(int freeReads)
        {
            int reads = 0;
            return new RunEncounterEventTests.FuncReader(() => ++reads <= freeReads ? Free : throw new GameStateTimeoutException("a scripted stop", Free));
        }

        private static async Task<List<string>> SpinTold(FakeBot bot, IGameStateReader reader, GameState state, EventState endsOn)
        {
            List<string> told = [];
            bot.State = reader;

            await OrchestratorEvent.BuildEncounter(bot, new EncounterParams(EncounterType.Spin), NullLoggerFactory.Instance, s =>
            {
                told.Add(s);
                return Task.CompletedTask;
            }).ExecuteAsync(state, CancellationToken.None);

            Assert.Equal([endsOn], state.State);
            return told;
        }

        [Theory]
        [InlineData(11, 22, 0, 1, "fake.nds: the hunt stopped. The player is not on the tile the hunt turns on. That tile is 1 tile left and 2 tiles up from where the player stands: walk back to it, then press Resume.")]
        [InlineData(11, 22, 74, 1, "fake.nds: the hunt stopped. The player is on another map than the hunting spot, perhaps after a blackout: walk back to the hunting spot, then press Resume.")]
        [InlineData(10, 20, 0, 0, "fake.nds: the hunt stopped. The player cannot walk yet: a menu or a message is probably open. Close it, walk back to the hunting spot if the player has left it, then press Resume.")]
        [InlineData(10, 20, 0, 1, "fake.nds: the hunt stopped. The player cannot move, and no wild battle has started. The bot cannot tell why: most likely a trainer, a Repel that ran out, poison or a sign. Finish it by hand, walk back to the hunting spot if the player has left it, then press Resume.")]
        public async Task SpinStops_ToldOnce(int x, int y, int startMapId, int freeReads, string expected)
        {
            GameState state = Encountering(10, 20);
            state.StartMapId = startMapId;

            List<string> told = await SpinTold(HgssBot(x, y, Direction.Up, Telling), StopsAfter(freeReads), state, EventState.Waiting);

            Assert.Equal([expected], told);
        }

        [Theory]
        [InlineData(11, 22, 1)]
        [InlineData(10, 20, 0)]
        [InlineData(10, 20, 1)]
        public async Task HgssSeekStops_SendNothing(int x, int y, int freeReads)
        {
            Assert.Empty(await SpinTold(HgssBot(x, y, Direction.Up), StopsAfter(freeReads), Encountering(10, 20), EventState.Waiting));
        }

        [Theory]
        [InlineData(14, 5, 1)]
        [InlineData(14, 4, 0)]
        [InlineData(14, 4, 1)]
        public async Task RsSeekStops_SendNothing(short x, short y, int freeReads)
        {
            FakeMemoryClient memory = new();

            Assert.Empty(await SpinTold(RsBot(x, y, 0x22, memory: memory), StopsAfter(freeReads), Encountering(14, 4), EventState.Waiting));
            Assert.DoesNotContain(memory.ByteReads, r => r.Address == new RsPointerService().PlayerLocation);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task BattleFound_TellsNothing(bool trainer)
        {
            ScriptedReader reader = new(Free, Free, trainer ? TrainerChallenge : Battle);

            Assert.Empty(await SpinTold(HgssBot(10, 20, Direction.Up, Telling), reader, Encountering(10, 20), EventState.BattleStart));
        }

        [Fact]
        public async Task CancelledSeek_TellsNothing()
        {
            FakeBot bot = HgssBot(10, 20, Direction.Up, Telling);
            bot.State = new ScriptedReader(Free);
            List<string> told = [];
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(100));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OrchestratorEvent.BuildEncounter(bot, new EncounterParams(EncounterType.Spin), NullLoggerFactory.Instance, s =>
            {
                told.Add(s);
                return Task.CompletedTask;
            }).ExecuteAsync(Encountering(10, 20), cts.Token));

            Assert.Empty(told);
        }

        [Theory]
        [InlineData(11, 20, "1 tile left")]
        [InlineData(8, 20, "2 tiles right")]
        [InlineData(10, 21, "1 tile up")]
        [InlineData(10, 17, "3 tiles down")]
        [InlineData(11, 22, "1 tile left and 2 tiles up")]
        public void WayBack(short x, short y, string expected)
        {
            Assert.Equal(expected, SpinEncounterEvent.WayBack(10, 20, (x, y)));
        }
    }
}
