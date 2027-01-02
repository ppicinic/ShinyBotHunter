using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;
using System.Threading.Channels;

namespace ShinyBotHunter.Tests
{
    // Values from pointer-discovery.md, "Field scripts". In the collection because the walk tests' MapService opens
    // maps.bin without read sharing.
    [Collection("macro-registry")]
    public class HgssNavigatorEventTests
    {
        private static readonly HgssPointerService Table = new();
        private static readonly TimeSpan Stale = TimeSpan.FromMilliseconds(200);

        private const uint RunScripts = 0x0203FF45;
        private const uint Printing = 0x021EF349;
        private const uint MenuChoice = 0x020477C1;
        private const uint Movement = 0x02041CA9;
        private const uint WaitStd = 0x02040BCD;
        private const uint TouchMenuHide = 0x020476E9;
        private const uint TouchMenuShow = 0x02047745;
        private const uint FadeTask = 0x02205B15;
        private const uint HealAnimationTask = 0x0224BB91;

        private const string A = "T.A;W.20";
        private const string B = "T.B;W.20";
        private const string Yes = "W.5;T.A;W.20";

        private sealed class ScriptedReader(params GameSnapshot[] snapshots) : IGameStateReader
        {
            private readonly Queue<GameSnapshot> queue = new(snapshots);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
        }

        private static GameSnapshot Script(uint? native, int script = 1, int? textPrinter = null, uint? textCursor = null)
            => new(GameScreen.FieldTask, null, script, null, RunScripts, native, TextPrinter: textPrinter, TextCursor: textCursor);

        // One box of the printing native: drawing, at the arrow, then the slot NULL.
        private static GameSnapshot[] Box(int script = 1) => [Script(Printing, script, 0), Script(Printing, script, 2), Script(Printing, script)];

        private static GameSnapshot ChildTask(uint function) => new(GameScreen.FieldTask, null, null, null, function);

        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);

        private static Task PressThrough(ScriptedReader reader, List<string> presses, bool yesAtEveryMenu = false)
            => HgssFieldScript.PressThroughScriptAsync(new FakeBot(Task.CompletedTask) { State = reader, Pressed = presses.Add }, Table, "the script", Stale, NullLogger.Instance, CancellationToken.None, yesAtEveryMenu: yesAtEveryMenu);

        // The Pokerus heal trace (pointer-discovery.md): the last three boxes are the closing and Pokerus boxes.
        [Fact]
        public async Task HealPressesAUntilTheMenuThenOneYesThenB()
        {
            ScriptedReader reader = new(
            [
                .. Box(), Script(TouchMenuHide), Script(MenuChoice), Script(Movement), .. Box(), Script(null),
                ChildTask(FadeTask), ChildTask(HealAnimationTask), Script(Movement), .. Box(), .. Box(), .. Box(),
                Script(TouchMenuShow), Free,
            ]);

            List<string> presses = [];
            await PressThrough(reader, presses);

            Assert.Equal([A, Yes, B, B, B, B], presses);
        }

        [Fact]
        public async Task PoisonScriptPressesOnceAtTheArrow()
        {
            ScriptedReader reader = new(Script(Printing, 2003, 0), Script(Printing, 2003, 2), Script(Printing, 2003), Free);

            List<string> presses = [];
            await PressThrough(reader, presses);

            Assert.Equal([A], presses);
        }

        [Fact]
        public async Task NothingIsPressedWhilePrintingDraws()
        {
            ScriptedReader reader = new(Script(Printing, 1, 0), Script(Printing, 1, 6), Script(Printing, 1, 0), Script(Printing), Free);

            List<string> presses = [];
            await PressThrough(reader, presses);

            Assert.Empty(presses);
        }

        // Between boxes the printer goes back to drawing; 3 is the arrow that scrolls.
        [Fact]
        public async Task MultiBoxMessageGetsOnePressPerArrow()
        {
            ScriptedReader reader = new(
                Script(Printing, 1, 0), Script(Printing, 1, 2), Script(Printing, 1, 0), Script(Printing, 1, 3), Script(Printing), Free);

            List<string> presses = [];
            await PressThrough(reader, presses);

            Assert.Equal([A, A], presses);
        }

        [Fact]
        public async Task NextBoxAtItsArrowConfirmsThePressAtOnce()
        {
            ScriptedReader reader = new(
                Script(Printing, 1, 3, 0x022A7966), Script(Printing, 1, 2, 0x022A798E), Script(Printing, 1, 2, 0x022A798E), Script(Printing), Free);

            List<string> presses = [];
            await PressThrough(reader, presses);

            Assert.Equal([A, A], presses);
        }

        [Fact]
        public async Task ArrowThatDoesNotClearIsRetriedThenThrows()
        {
            List<string> presses = [];
            ScriptedReader reader = new(Script(Printing, 1, 2, 0x022A7966));

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => PressThrough(reader, presses));

            Assert.Equal([A, A, A], presses);
            Assert.Equal("the script box", e.WaitingFor);
        }

        [Theory]
        [InlineData(0x02041075u)]
        [InlineData(0x02041041u)]
        [InlineData(0x020410F1u)]
        public async Task WaitButtonNativesArePressedLikePrinting(uint native)
        {
            ScriptedReader reader = new(Script(native), Free);

            List<string> presses = [];
            await PressThrough(reader, presses);

            Assert.Equal([A], presses);
        }

        [Fact]
        public async Task NothingIsPressedOutsideThePressNatives()
        {
            ScriptedReader reader = new(
                Script(Movement), Script(WaitStd), Script(TouchMenuHide), Script(TouchMenuShow), Script(null),
                ChildTask(FadeTask), ChildTask(HealAnimationTask), new GameSnapshot(GameScreen.Transitioning, null, null, null, null), Free);

            List<string> presses = [];
            await PressThrough(reader, presses);

            Assert.Empty(presses);
        }

        [Fact]
        public async Task MenuAfterTheYesGetsB()
        {
            ScriptedReader reader = new(Script(MenuChoice), Script(Movement), Script(Movement), Script(MenuChoice), Free);

            List<string> presses = [];
            await PressThrough(reader, presses);

            Assert.Equal([Yes, "W.5;T.B;W.20"], presses);
        }

        [Fact]
        public async Task MenuAfterTheYesHeld_IsPressedThreeTimesWithBThenThrows()
        {
            ScriptedReader reader = new(Script(MenuChoice), Script(Movement), Script(MenuChoice));

            List<string> presses = [];
            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => PressThrough(reader, presses));

            Assert.Equal([Yes, "W.5;T.B;W.20", "W.5;T.B;W.20", "W.5;T.B;W.20"], presses);
            Assert.Equal("the script button", e.WaitingFor);
        }

        [Fact]
        public async Task YesAtEveryMenuAnswersBothMenusAndPressesAAtEveryMessage()
        {
            ScriptedReader reader = new(
            [
                .. Box(), Script(TouchMenuHide), Script(MenuChoice), Script(TouchMenuShow),
                .. Box(), Script(TouchMenuHide), Script(MenuChoice), Script(TouchMenuShow),
                .. Box(), Script(Movement), Free,
            ]);

            List<string> presses = [];
            await PressThrough(reader, presses, yesAtEveryMenu: true);

            Assert.Equal([A, Yes, A, Yes, A], presses);
        }

        [Fact]
        public async Task YesAtEveryMenuPressesAAtARefusalAfterTheYes()
        {
            ScriptedReader reader = new([Script(MenuChoice), Script(TouchMenuShow), .. Box(), Script(0x02041075), Free]);

            List<string> presses = [];
            await PressThrough(reader, presses, yesAtEveryMenu: true);

            Assert.Equal([Yes, A, A], presses);
        }

        [Fact]
        public async Task WaitButtonThatNeverClears_IsPressedThreeTimesThenThrows()
        {
            ScriptedReader reader = new(Script(0x02041075));

            List<string> presses = [];
            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => PressThrough(reader, presses));

            Assert.Equal([A, A, A], presses);
            Assert.Equal("the script button", e.WaitingFor);
        }

        [Fact]
        public async Task WaitButtonTaken_IsPressedOnce()
        {
            ScriptedReader reader = new(Script(0x02041075), Script(Movement), Script(Movement), Script(Movement), Free);

            List<string> presses = [];
            await PressThrough(reader, presses);

            Assert.Equal([A], presses);
        }

        [Fact]
        public async Task HealAnimationMarksTheYesWhenTheMenuWasMissed()
        {
            ScriptedReader reader = new(
                Script(Printing, 1, 2), Script(Printing), ChildTask(HealAnimationTask), Script(Printing, 1, 2), Free);

            List<string> presses = [];
            await PressThrough(reader, presses);

            Assert.Equal([A, B], presses);
        }

        [Fact]
        public async Task UnchangedScriptThrowsWhenStale()
        {
            ScriptedReader reader = new(Script(Movement));

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => PressThrough(reader, []));

            Assert.Equal("the script", e.WaitingFor);
            Assert.Equal(Script(Movement), e.Last);
        }

        // The headbutt trace (research/headbutt.md): the question, touch menu hide, Yes/No, "used Headbutt.", the
        // swap's natives and tasks, then the encounter task and the screen leaving the field.
        private static GameSnapshot[] HeadbuttScript(GameSnapshot end) =>
        [
            .. Box(10014), Script(TouchMenuHide, 10014), Script(MenuChoice, 10014), .. Box(10014),
            Script(0x020492F1, 10014), Script(0x020408D9, 10014), ChildTask(0x0224E0ED), ChildTask(0x022507E9), ChildTask(0x020551B9),
            new GameSnapshot(GameScreen.Transitioning, null, null, null, null), end,
        ];

        private static Task<GameSnapshot> PressThroughHeadbutt(ScriptedReader reader, List<string> presses)
            => HgssFieldScript.PressThroughScriptAsync(new FakeBot(Task.CompletedTask) { State = reader, Pressed = presses.Add }, Table, "the headbutt script", Stale, NullLogger.Instance, CancellationToken.None, HgssHeadbuttEncounterEvent.LeftTheScript);

        [Fact]
        public async Task HeadbuttLoopEndsOnTheBattleScreen()
        {
            GameSnapshot battle = new(GameScreen.BattleStarting, null, null, null, null);
            ScriptedReader reader = new(HeadbuttScript(battle));

            List<string> presses = [];
            GameSnapshot end = await PressThroughHeadbutt(reader, presses);

            Assert.Equal([A, Yes, B], presses);
            Assert.Equal(battle, end);
        }

        [Fact]
        public async Task HeadbuttLoopEndsOnFieldFreeWithNoBattle()
        {
            ScriptedReader reader = new(HeadbuttScript(Free));

            List<string> presses = [];
            GameSnapshot end = await PressThroughHeadbutt(reader, presses);

            Assert.Equal([A, Yes, B], presses);
            Assert.Equal(Free, end);
        }

        [Fact]
        public async Task YesThatDoesNotLandIsRetriedThenThrows()
        {
            List<string> presses = [];
            ScriptedReader reader = new(Script(MenuChoice));

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => PressThrough(reader, presses));

            Assert.Equal([Yes, Yes, Yes], presses);
            Assert.Equal("the script Yes", e.WaitingFor);
        }

        // The sign natives (research/hgss-signs.md).
        private const uint SignWait = 0x020415E1;
        private const uint SignPrinting = 0x02041521;
        private const uint SlideIn = 0x02041455;

        public static TheoryData<GameSnapshot, bool> SignSnapshots => new()
        {
            { Script(SignWait, 9), true },
            { Script(SignPrinting, 10), true },
            { Script(SlideIn, 9), false },
            { Script(null, 9), false },
            { Script(Printing, 2003, 2), false },
            { Script(Printing, 1, 2), false },
            { RepelPrinting, false },
            { RepelWaiting, false },
            { Script(MenuChoice), false },
            { Script(0x02041075), false },
            { new GameSnapshot(GameScreen.FieldTask, null, 9, null, FadeTask, SignWait), false },
            { new GameSnapshot(GameScreen.Transitioning, null, null, null, null), false },
            { Free, false },
        };

        [Theory]
        [MemberData(nameof(SignSnapshots))]
        public void IsSignOnlyAtTheTwoSignNatives(GameSnapshot snapshot, bool sign)
        {
            Assert.Equal(sign, HgssFieldScript.IsSign(snapshot, Table));
        }

        [Fact]
        public async Task HeldWatchEndsOnASign()
        {
            ScriptedReader reader = new(Script(null, 9), Script(SlideIn, 9), Script(SlideIn, 9), Script(null, 9), Script(SignWait, 9));

            GameSnapshot end = await HgssFieldScript.WaitForFieldFreeOrSignAsync(reader, Table, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(Script(SignWait, 9), end);
        }

        // Youngster Joey's challenge on Route 30 (milestone-builder.md, "HeartGold and SoulSilver: a trainer's
        // challenge during a navigator walk"): the approach script: its first native, no native, printing, the arrow.
        private const int TrainerApproach = 3739;
        private static readonly GameSnapshot ChallengeStep = Script(0x02046D41, TrainerApproach);
        private static readonly GameSnapshot ChallengeQuiet = Script(null, TrainerApproach);
        private static readonly GameSnapshot ChallengeArrow = Script(Printing, TrainerApproach, 2, 0x022A860E);

        public static TheoryData<GameSnapshot, bool> ChallengeSnapshots => new()
        {
            { ChallengeStep, true },
            { ChallengeQuiet, true },
            { Script(Printing, TrainerApproach, 0), true },
            { ChallengeArrow, true },
            { Script(Printing, 3007, 2), false },
            { Script(null, 3), false },
            { RepelPrinting, false },
            { Script(Printing, 2003, 2), false },
            { new GameSnapshot(GameScreen.FieldTask, null, null, null, 0x020551B9), false },
            { Free, false },
        };

        [Theory]
        [MemberData(nameof(ChallengeSnapshots))]
        public void IsTrainerChallengeOnlyOnTheApproachScript(GameSnapshot snapshot, bool challenge)
        {
            Assert.Equal(challenge, HgssFieldScript.IsTrainerChallenge(snapshot, Table));
        }

        [Fact]
        public async Task HeldWatchEndsOnATrainerChallenge()
        {
            ScriptedReader reader = new(ChallengeStep, ChallengeQuiet, ChallengeArrow);

            GameSnapshot end = await HgssFieldScript.WaitForFieldFreeOrSignAsync(reader, Table, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(ChallengeStep, end);
        }

        [Fact]
        public async Task HeldWatchEndsOnTheFreeFieldThroughAWarp()
        {
            ScriptedReader reader = new(
                ChildTask(FadeTask), new GameSnapshot(GameScreen.Transitioning, null, null, null, null), ChildTask(FadeTask), Free);

            GameSnapshot end = await HgssFieldScript.WaitForFieldFreeOrSignAsync(reader, Table, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(Free, end);
        }

        private static Task CloseSign(ScriptedReader reader, List<string> presses)
            => HgssFieldScript.CloseSignAsync(new FakeBot(Task.CompletedTask) { State = reader, Pressed = presses.Add }, Table, Stale, NullLogger.Instance, CancellationToken.None);

        [Fact]
        public async Task BoardIsClosedWithOneBAtTheWaitNative()
        {
            ScriptedReader reader = new(
                Script(null), Script(SlideIn), Script(null), Script(SignWait), Script(null), Script(WaitStd), Script(null), Free);

            List<string> presses = [];
            await CloseSign(reader, presses);

            Assert.Equal([B], presses);
        }

        [Fact]
        public async Task TextSignGetsOneBAtItsArrowThenOneAtTheWait()
        {
            ScriptedReader reader = new(
                Script(SlideIn), Script(SignPrinting, 10, 0), Script(SignPrinting, 10, 2, 0x022A7966),
                Script(SignPrinting, 10), Script(SignWait, 10), Script(null, 10), Free);

            List<string> presses = [];
            await CloseSign(reader, presses);

            Assert.Equal([B, B], presses);
        }

        public static TheoryData<GameSnapshot> NoKeyStates => new()
        {
            Script(SlideIn),
            Script(null),
            Script(SignPrinting, 10, 0),
        };

        [Theory]
        [MemberData(nameof(NoKeyStates))]
        public async Task NothingIsPressedWithoutAKeyState(GameSnapshot held)
        {
            List<string> presses = [];
            ScriptedReader reader = new(held);

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => CloseSign(reader, presses));

            Assert.Empty(presses);
            Assert.Equal("the sign to take a key", e.WaitingFor);
            Assert.Equal(held, e.Last);
        }

        [Fact]
        public async Task BThatDoesNotCloseTheBoardIsRetriedThenThrows()
        {
            List<string> presses = [];
            ScriptedReader reader = new(Script(SignWait));

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => CloseSign(reader, presses));

            Assert.Equal([B, B, B], presses);
            Assert.Equal("the sign close", e.WaitingFor);
            Assert.Equal(Script(SignWait), e.Last);
        }

        [Fact]
        public void StuckTilePenaltyAddsToTheTileItIsGiven()
        {
            GameState state = new() { Profile = FakeBot.DefaultProfile() };

            int first = HgssNavigatorEvent.AddStuckTilePenalty(state, 73, 488, 264);
            int second = HgssNavigatorEvent.AddStuckTilePenalty(state, 73, 488, 264);

            Assert.Equal(25, first);
            Assert.Equal(50, second);
            Assert.Equal([73], state.TilePenalties.Keys);
            Assert.Equal([(488, 264)], state.TilePenalties[73].Keys);
        }

        private static HgssOverworldReader StandingOn(int mapId, int x, int y)
        {
            const uint anchorTarget = 0x02300000;
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(anchorTarget));
            memory.Place((uint)(anchorTarget + Table.MapIdOffset), BitConverter.GetBytes((ushort)mapId));
            memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)x << 16));
            memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)y << 16));
            return new HgssOverworldReader(memory, Table);
        }

        private static Task WaitForGatehouse(HgssOverworldReader overworld, List<string> presses)
            => HgssSegmentWalk.WaitForWarpAsync(new FakeBot(Task.CompletedTask) { State = new ScriptedReader(Free), Overworld = overworld, Pressed = presses.Add }, [97], 1, 7, Stale, NullLogger.Instance, CancellationToken.None);

        [Fact]
        public async Task DoorWaitNamesTheNextNodesMap()
        {
            List<string> presses = [];

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => WaitForGatehouse(StandingOn(73, 511, 270), presses));

            Assert.Equal("the warp to map 97 (still on map 73)", e.WaitingFor);
            Assert.Empty(presses);
        }

        [Fact]
        public async Task DoorWaitEndsOnTheNextNodesMap()
        {
            List<string> presses = [];

            await WaitForGatehouse(StandingOn(97, 1, 7), presses);

            Assert.Equal(["W.60"], presses);
        }

        [Fact]
        public async Task StallOnAFreeFieldReturnsNullAfterTheStallTimeout()
        {
            FakeBot bot = new(Task.CompletedTask) { State = new ScriptedReader(Free), Overworld = StandingOn(73, 488, 264) };
            Stopwatch elapsed = Stopwatch.StartNew();

            GameSnapshot? end = await HgssSegmentWalk.WaitForStallAsync(bot, Table, NullLogger.Instance, CancellationToken.None);

            Assert.Null(end);
            Assert.True(elapsed.Elapsed >= TimeSpan.FromMilliseconds(2500), $"returned after {elapsed.Elapsed}");
        }

        // "Repel's effect wore off..." (milestone-builder.md, "HeartGold: the message during a navigator walk").
        private static readonly GameSnapshot RepelPrinting = Script(Printing, 2022, 0);
        private static readonly GameSnapshot RepelWaiting = Script(0x02041001, 2022);
        private static readonly GameSnapshot RepelTaken = new(GameScreen.Transitioning, null, null, null, null);
        private static readonly GameSnapshot Battle = new(GameScreen.BattleTurn, null, null, null, null);

        private sealed class FuncReader(Func<GameSnapshot> read) : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(read());
        }

        [Fact]
        public async Task HeldWatchEndsOnTheRepelMessageWhilePrinting()
        {
            ScriptedReader reader = new(ChildTask(FadeTask), RepelPrinting, RepelWaiting);

            GameSnapshot end = await HgssFieldScript.WaitForFieldFreeOrSignAsync(reader, Table, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(RepelPrinting, end);
        }

        private static Task CloseRepel(IGameStateReader reader, List<string> presses, TimeSpan confirm)
            => HgssFieldScript.CloseRepelMessageAsync(new FakeBot(Task.CompletedTask) { State = reader, Pressed = presses.Add }, Table, Stale, confirm,
                NullLogger.Instance, CancellationToken.None);

        [Fact]
        public async Task RepelMessageGetsOneAAtItsWaitAndNoneWhilePrinting()
        {
            List<string> presses = [];

            await CloseRepel(new ScriptedReader(RepelPrinting, RepelWaiting, RepelTaken, Free), presses, TimeSpan.FromSeconds(1));

            Assert.Equal([A], presses);
        }

        [Fact]
        public async Task RepelMessageThatNeverWaitsStopsNamingWhatItSaw()
        {
            List<string> presses = [];

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(
                () => CloseRepel(new ScriptedReader(RepelPrinting), presses, TimeSpan.FromSeconds(1)));

            Assert.Equal("the Repel message to wait for A", e.WaitingFor);
            Assert.Equal(RepelPrinting, e.Last);
            Assert.Empty(presses);
        }

        [Fact]
        public async Task RepelPressDroppedIsSentOnceMore()
        {
            List<string> presses = [];
            int afterTaken = 0;
            FuncReader reader = new(() => presses.Count < 2 ? RepelWaiting : ++afterTaken == 1 ? RepelTaken : Free);

            await CloseRepel(reader, presses, TimeSpan.FromMilliseconds(100));

            Assert.Equal([A, A], presses);
        }

        [Fact]
        public async Task RepelPressNeverTakenStopsAfterThreeNamingTheWait()
        {
            List<string> presses = [];

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(
                () => CloseRepel(new ScriptedReader(RepelWaiting), presses, TimeSpan.FromMilliseconds(50)));

            Assert.Equal([A, A, A], presses);
            Assert.Equal("the Repel message to take the A", e.WaitingFor);
            Assert.Equal(RepelWaiting, e.Last);
        }

        // The research's Route 32 segment on the committed maps: (474, 294) up to (474, 292), then left to (471, 292).
        private static readonly string DataDirectory = Path.Combine(RepoPaths.AppProject, "Data", "HGSS");
        private const int Route32 = 36;

        // Where the field system points; any RAM value works.
        private const uint FieldSystem = 0x02300000;

        private static FakeMemoryClient OnRoute32(int x, int y)
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            OnMap(memory, Route32);
            MoveTo(memory, x, y);
            return memory;
        }

        private static void OnMap(FakeMemoryClient memory, int mapId)
            => memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)mapId));

        private static void MoveTo(FakeMemoryClient memory, int x, int y)
        {
            memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)x << 16));
            memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)y << 16));
        }

        private static ChainBlockResult[] StepEnd(bool free, ushort fx, ushort fy)
        {
            byte[] fs = new byte[Table.MapReadyOffset + 4];
            BitConverter.GetBytes(1u).CopyTo(fs, Table.MapReadyOffset);
            BitConverter.GetBytes(free ? 0u : 0x02150000u).CopyTo(fs, Table.TaskManagerOffset);
            byte[] position = new byte[12];
            BitConverter.GetBytes(fx).CopyTo(position, 0);
            BitConverter.GetBytes(fy).CopyTo(position, 8);
            return [new(ChainBlockStatus.Ok, 0, fs), new(ChainBlockStatus.Ok, 2, new byte[Table.PausedOffset + 4]), new(ChainBlockStatus.Ok, 0, position)];
        }

        private static readonly Func<IReadOnlyList<ChainBlockRequest>, ChainBlockResult[]> Settled = _ => StepEnd(true, 0x8000, 0x8000);

        private static FakeBot Route32Bot(FakeMemoryClient memory, RepelWalk walk, Func<FakeBot, Task>? macroDone = null,
            Func<IReadOnlyList<ChainBlockRequest>, ChainBlockResult[]>? stepEnd = null, GraphService? graph = null)
        {
            GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(DataDirectory), graph ?? new GraphService());
            FakeBot bot = null!;
            bot = new FakeBot(Task.CompletedTask, hgss)
            {
                State = new FuncReader(walk.Read),
                Overworld = new HgssOverworldReader(memory, Table),
                Pressed = walk.Pressed,
                MacroDone = () => macroDone is null ? Task.CompletedTask : macroDone(bot),
                ChainBlocks = stepEnd ?? Settled,
            };
            return bot;
        }

        // A return to start along the nodes, so no graph search runs.
        private static GameState Returning(FakeBot bot, params (int X, int Y)[] nodes)
        {
            GameState state = new()
            {
                Bot = bot,
                Profile = bot.Profile,
                NavigationPath = nodes.Select(n => new NodePoint { Node = new Node { MapId = Route32, X = n.X, Y = n.Y } }).ToList(),
            };
            state.State.Push(EventState.ReturnToStart);
            return state;
        }

        // The facing is never placed, so it reads 0 as in the walk.
        private static string Segment(FakeBot bot, int fromX, int fromY, int toX, int toY)
            => bot.Profile.Pathfinding!.Pathfind(Route32, fromX, fromY, toX, toY, new Capability(), 0)!;

        // Each segment macro moves the trainer to the next of tiles. On segment boxWith the box prints twice, waits
        // for an A, then the freed environment, then the free field (with BattleNext, a battle after the next send).
        private sealed class RepelWalk((int X, int Y)[] tiles, FakeMemoryClient memory, int boxWith)
        {
            private enum Phase { Free, Box, Taken, After }

            // No lock: the racers read concurrently while a macro runs and only advance boxReads, where a lost
            // increment changes nothing; every other change is made by a press, after the racers are cancelled.
            private Phase phase = Phase.Free;
            private int boxReads;
            private int segments;

            public List<string> Presses { get; } = [];
            public bool BattleNext { get; init; }
            public int Segments => segments;

            public void Pressed(string macro)
            {
                Presses.Add(macro);
                if (macro == A)
                {
                    if (phase == Phase.Box) phase = Phase.Taken;
                    return;
                }
                segments++;
                MoveTo(memory, tiles[segments].X, tiles[segments].Y);
                if (segments == boxWith) phase = Phase.Box;
            }

            public GameSnapshot Read()
            {
                switch (phase)
                {
                    case Phase.Box:
                        return boxReads++ < 2 ? RepelPrinting : RepelWaiting;
                    case Phase.Taken:
                        phase = Phase.After;
                        return RepelTaken;
                    case Phase.After:
                        return BattleNext && segments > boxWith ? Battle : Free;
                    default:
                        return Free;
                }
            }
        }

        [Fact]
        public async Task WalkClosesTheRepelMessageAtArrivalThenHandsBack()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            RepelWalk walk = new([(474, 294), (471, 292)], memory, boxWith: 1);
            FakeBot bot = Route32Bot(memory, walk);
            GameState state = Returning(bot, (474, 294), (471, 292));

            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([Segment(bot, 474, 294, 471, 292), A], walk.Presses);
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
            Assert.Null(state.NavigationPath);
            Assert.Equal(((short)471, (short)292), await bot.Overworld.GetPositionAsync(CancellationToken.None));
        }

        [Fact]
        public async Task WalkClosesTheRepelMessageAtASegmentsEndBeforeTheNext()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            RepelWalk walk = new([(474, 294), (474, 292), (471, 292)], memory, boxWith: 1);
            FakeBot bot = Route32Bot(memory, walk);
            GameState state = Returning(bot, (474, 294), (474, 292), (471, 292));

            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([Segment(bot, 474, 294, 474, 292), A, Segment(bot, 474, 292, 471, 292)], walk.Presses);
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
            Assert.Empty(state.TilePenalties);
        }

        [Fact]
        public async Task BattleOnTheFirstStepAfterTheCloseIsTheWalksBattle()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            RepelWalk walk = new([(474, 294), (474, 292), (471, 292)], memory, boxWith: 1) { BattleNext = true };
            // The second segment's macro holds until it is cleared.
            FakeBot bot = Route32Bot(memory, walk, b => walk.Segments == 2 && b.Macros.Count == 0 ? new TaskCompletionSource().Task : Task.CompletedTask);
            GameState state = Returning(bot, (474, 294), (474, 292), (471, 292));

            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([Segment(bot, 474, 294, 474, 292), A, Segment(bot, 474, 292, 471, 292)], walk.Presses);
            Assert.Equal(["clear"], bot.Macros);
            Assert.Equal(EventState.BattleStart, state.State.Peek());
            Assert.Equal(1, state.NavigationPathIndex);
        }

        [Fact]
        public async Task WarpWaitRunsBeforeTheSegmentEndCheck()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            List<string> presses = [];
            string? last = null;
            int fadeReads = 0, afterA = 0;
            GameSnapshot Read() => last switch
            {
                null => Free,
                "W.60" => RepelWaiting,
                A => afterA++ == 0 ? RepelTaken : Free,
                _ => fadeReads++ < 5 ? ChildTask(FadeTask) : Free,
            };
            GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(DataDirectory), new GraphService());
            FakeBot bot = new(Task.CompletedTask, hgss)
            {
                State = new FuncReader(Read),
                Overworld = new HgssOverworldReader(memory, Table),
                ChainBlocks = Settled,
                Pressed = macro =>
                {
                    presses.Add(macro);
                    last = macro;
                    if (macro.StartsWith("M."))
                    {
                        MoveTo(memory, 471, 292);
                        OnMap(memory, 37);
                    }
                },
            };
            GameState state = Returning(bot, (474, 294), (471, 292));
            RecordingLogger<HgssNavigatorEvent> log = new();
            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, log).ExecuteWithResultAsync(state, CancellationToken.None);

            string[] lines = log.Entries.Select(e => e.Message).ToArray();
            int warpSawTheFade = Array.FindIndex(lines, l => l.Contains("[Navigator] Warp to map 37: on map 37, ") && l.Contains("Screen = FieldTask"));
            int lastWarpLine = Array.FindLastIndex(lines, l => l.Contains("[Navigator] Warp to map 37: "));
            int firstEndLine = Array.FindIndex(lines, l => l.Contains("the field after the segment") || l.Contains("Repel message seen"));
            Assert.Equal([Segment(bot, 474, 294, 471, 292), "W.60", A], presses);
            Assert.True(warpSawTheFade >= 0, "the warp wait did not see the transition");
            Assert.True(firstEndLine > lastWarpLine, "the segment's end was read before the warp wait ended");
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
        }

        [Fact]
        public async Task WalkRetriesTheSegmentFromTheTileAfterTheRepelMessage()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            RepelWalk walk = new([(474, 294), (474, 293), (471, 292)], memory, boxWith: 1);
            // The first segment's macro holds until it is cleared; every wait after that is done at once.
            FakeBot bot = Route32Bot(memory, walk, b => b.Macros.Count > 0 ? Task.CompletedTask : new TaskCompletionSource().Task);
            GameState state = Returning(bot, (474, 294), (471, 292));

            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([Segment(bot, 474, 294, 471, 292), A, Segment(bot, 474, 293, 471, 292)], walk.Presses);
            Assert.Equal(["clear"], bot.Macros);
            Assert.Empty(state.TilePenalties);
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
        }

        [Fact]
        public async Task SignAtTheSegmentsEndIsClosedPenalisedAndPassed()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            List<string> presses = [];
            string? last = null;
            int sends = 0;
            GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(DataDirectory), new GraphService());
            FakeBot bot = null!;
            bot = new FakeBot(Task.CompletedTask, hgss)
            {
                State = new FuncReader(() => last is null || last == B || sends > 4 ? Free : Script(SignWait, 9)),
                Overworld = new HgssOverworldReader(memory, Table),
                ChainBlocks = Settled,
                MacroDone = () => sends <= 3 && bot.Macros.Count < sends ? new TaskCompletionSource().Task : Task.CompletedTask,
                Pressed = macro =>
                {
                    presses.Add(macro);
                    last = macro;
                    if (!macro.StartsWith("M."))
                        return;
                    sends++;
                    if (sends == 4)
                        MoveTo(memory, 474, 292);
                    if (sends == 5)
                        MoveTo(memory, 471, 292);
                },
            };
            GameState state = Returning(bot, (474, 294), (474, 292), (471, 292));
            RecordingLogger<HgssNavigatorEvent> log = new();

            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, log).ExecuteWithResultAsync(state, CancellationToken.None);

            string first = Segment(bot, 474, 294, 474, 292);
            Assert.Equal([first, B, first, B, first, B, first, B, Segment(bot, 474, 292, 471, 292)], presses);
            Assert.Equal(["clear", "clear", "clear"], bot.Macros);
            Assert.Equal(75, state.TilePenalties[Route32][(474, 294)]);
            Assert.Equal(25, state.TilePenalties[Route32][(474, 292)]);
            Assert.DoesNotContain(log.Entries, e => e.Message.Contains("abandoning the route"));
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
            Assert.Null(state.NavigationPath);
        }

        [Fact]
        public async Task FourthSignOnOneSegmentAbandonsTheRoute()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            List<string> presses = [];
            string? last = null;
            int sends = 0;
            GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(DataDirectory), new GraphService());
            FakeBot bot = null!;
            bot = new FakeBot(Task.CompletedTask, hgss)
            {
                State = new FuncReader(() => last is null || last == B ? Free : Script(SignWait, 9)),
                Overworld = new HgssOverworldReader(memory, Table),
                ChainBlocks = Settled,
                MacroDone = () => bot.Macros.Count < sends ? new TaskCompletionSource().Task : Task.CompletedTask,
                Pressed = macro =>
                {
                    presses.Add(macro);
                    last = macro;
                    if (macro.StartsWith("M."))
                        sends++;
                },
            };
            GameState state = Returning(bot, (474, 294), (471, 292));
            RecordingLogger<HgssNavigatorEvent> log = new();

            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, log).ExecuteWithResultAsync(state, new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token);

            string segment = Segment(bot, 474, 294, 471, 292);
            Assert.Equal([segment, B, segment, B, segment, B, segment, B], presses);
            Assert.Equal(["clear", "clear", "clear", "clear"], bot.Macros);
            Assert.Equal(75, state.TilePenalties[Route32][(474, 294)]);
            Assert.Contains((LogLevel.Warning, "[Navigator] Segment 0 blocked 3 times; abandoning the route."), log.Entries.Select(e => (e.Level, e.Message)));
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
            Assert.Null(state.NavigationPath);
        }

        private sealed class HpStatusPidParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => new PokemonData
            {
                HP = BitConverter.ToUInt16(raw, 0),
                MaxHP = BitConverter.ToUInt16(raw, 2),
                Level = raw[4],
                Status = raw[5],
                PID = BitConverter.ToUInt32(raw, 6),
            };
        }

        private static byte[] Member(ushort hp, byte status) => [.. BitConverter.GetBytes(hp), .. BitConverter.GetBytes((ushort)30), 10, status, .. BitConverter.GetBytes(1u)];

        private sealed class PoisonWalk
        {
            private readonly FakeMemoryClient memory;
            private int segments;
            private int scriptReads;

            public PoisonWalk(FakeMemoryClient memory)
            {
                this.memory = memory;
                GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(DataDirectory), new GraphService());
                GameProfile profile = new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, new HpStatusPidParser(), hgss.BattleParser,
                    hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent, hgss.SaveGame,
                    createNavigatorEvent: hgss.CreateNavigatorEvent,
                    rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage, createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                    createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);
                Bot = new FakeBot(Task.CompletedTask, profile)
                {
                    State = new FuncReader(Read),
                    Overworld = new HgssOverworldReader(memory, Table),
                    Pressed = Pressed,
                    MacroDone = HeldUntilTheClear,
                    PartyBlocks = [Member(6, 0x08)],
                    ChainBlocks = Settled,
                };
            }

            public FakeBot Bot { get; }
            public List<string> Presses { get; } = [];

            private void Pressed(string macro)
            {
                Presses.Add(macro);
                segments++;
                if (segments == 1)
                    Bot.PartyBlocks = [Member(1, 0)];
                else
                    MoveTo(memory, 474, 292);
            }

            private Task HeldUntilTheClear() => Bot.Macros.Count > 0 ? Task.CompletedTask : new TaskCompletionSource().Task;

            private GameSnapshot Read()
                => Bot.Macros.Count == 0 || segments > 1 || scriptReads++ > 0 ? Free : Script(null, Table.SurvivePoisoningScript);
        }

        [Fact]
        public async Task WalkClearsAConfirmedPoisonEventThenWalksTheSegmentAgain()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            PoisonWalk walk = new(memory);
            FakeBot bot = walk.Bot;
            GameState state = Returning(bot, (474, 294), (474, 292));

            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([Segment(bot, 474, 294, 474, 292), Segment(bot, 474, 294, 474, 292)], walk.Presses);
            Assert.Equal(["clear"], bot.Macros);
            Assert.Equal(6, bot.PartyReads);
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
            Assert.Equal(((short)474, (short)292), await bot.Overworld.GetPositionAsync(CancellationToken.None));
        }

        private const string TrainerSentence = "A trainer battle started on R32.";

        // Each segment macro moves the player to the next of tiles. From a segment in challengeOn the approach script
        // is up: one read with no native, then the speech at its arrow, until the test sets Beaten.
        private sealed class TrainerWalk((int X, int Y)[] tiles, FakeMemoryClient memory, params int[] challengeOn)
        {
            // No lock: the racers read concurrently while a macro runs and only advance challengeReads, where a lost
            // increment changes nothing; segments and Beaten change on a press or in the test, after the racers cancel.
            private int segments;
            private int challengeReads;

            public List<string> Presses { get; } = [];
            public bool Beaten { get; set; }

            public void Pressed(string macro)
            {
                Presses.Add(macro);
                segments++;
                MoveTo(memory, tiles[segments].X, tiles[segments].Y);
                if (challengeOn.Contains(segments))
                {
                    Beaten = false;
                    challengeReads = 0;
                }
            }

            public GameSnapshot Read()
                => !challengeOn.Contains(segments) || Beaten ? Free : challengeReads++ == 0 ? ChallengeQuiet : ChallengeArrow;
        }

        private static FakeBot TrainerBot(FakeMemoryClient memory, TrainerWalk walk, Func<FakeBot, Task>? macroDone = null)
        {
            GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(DataDirectory), new GraphService());
            FakeBot bot = null!;
            bot = new FakeBot(Task.CompletedTask, hgss)
            {
                State = new FuncReader(walk.Read),
                Overworld = new HgssOverworldReader(memory, Table),
                Pressed = walk.Pressed,
                MacroDone = () => macroDone is null ? Task.CompletedTask : macroDone(bot),
                ChainBlocks = Settled,
            };
            return bot;
        }

        private static async Task<RecordingLogger<HgssNavigatorEvent>> NavigateLogged(Func<string, Task> notifyStop, GameState state)
        {
            RecordingLogger<HgssNavigatorEvent> log = new();
            await new HgssNavigatorEvent(new PokemonStateReader(), notifyStop, log).ExecuteWithResultAsync(state, CancellationToken.None);
            return log;
        }

        [Fact]
        public async Task WalkStopsForATrainerMidSegmentPressingNothing()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            TrainerWalk walk = new([(474, 294), (474, 293)], memory, 1);
            FakeBot bot = TrainerBot(memory, walk, b => b.Macros.Count > 0 ? Task.CompletedTask : new TaskCompletionSource().Task);
            GameState state = Returning(bot, (474, 294), (471, 292));
            List<string> sent = [];

            RecordingLogger<HgssNavigatorEvent> log = await NavigateLogged(s => { sent.Add(s); return Task.CompletedTask; }, state);

            Assert.Equal([Segment(bot, 474, 294, 471, 292)], walk.Presses);
            Assert.Equal(["clear"], bot.Macros);
            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], state.State);
            Assert.True(state.StoppedForTrainer);
            Assert.Null(state.NavigationPath);
            Assert.Empty(state.TilePenalties);
            Assert.Equal([TrainerSentence], sent);
            Assert.Contains((LogLevel.Warning, $"[Navigator] stopped: {TrainerSentence} (474, 293), {ChallengeArrow}"), log.Entries.Select(e => (e.Level, e.Message)));
        }

        [Fact]
        public async Task WalkStopsForATrainerOnTheSegmentsLastStep()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            TrainerWalk walk = new([(474, 294), (471, 292)], memory, 1);
            FakeBot bot = TrainerBot(memory, walk);
            GameState state = Returning(bot, (474, 294), (471, 292));
            List<string> sent = [];

            await new HgssNavigatorEvent(new PokemonStateReader(), s => { sent.Add(s); return Task.CompletedTask; }, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([Segment(bot, 474, 294, 471, 292)], walk.Presses);
            Assert.Empty(bot.Macros);
            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], state.State);
            Assert.True(state.StoppedForTrainer);
            Assert.Null(state.NavigationPath);
            Assert.Empty(state.TilePenalties);
            Assert.Equal([TrainerSentence], sent);
        }

        [Fact]
        public async Task HealTripStopForATrainerKeepsTheLegUnderWaiting()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            TrainerWalk walk = new([(474, 294), (471, 292)], memory, 1);
            FakeBot bot = TrainerBot(memory, walk);
            GameState state = Returning(bot, (474, 294), (471, 292));
            state.SwapState(EventState.GoToPokemonCenter);
            List<string> sent = [];

            await new HgssNavigatorEvent(new PokemonStateReader(), s => { sent.Add(s); return Task.CompletedTask; }, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([EventState.Waiting, EventState.GoToPokemonCenter], state.State);
            Assert.Null(state.NavigationPath);
            Assert.Equal([TrainerSentence], sent);
        }

        [Fact]
        public async Task ResumeAfterAWalkTrainerStopHandsBackTheLegUnplanned()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            TrainerWalk walk = new([(474, 294), (471, 292)], memory, 1);
            FakeBot bot = TrainerBot(memory, walk);
            GameState state = Returning(bot, (474, 294), (471, 292));
            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);
            walk.Beaten = true;
            state.SwapState(EventState.Resume);

            await OrchestratorEvent.ResumeAsync(state, () => Task.FromResult(true), Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Equal([EventState.ReturnToStart], state.State);
            Assert.Null(state.NavigationPath);
            Assert.False(state.StoppedForTrainer);
        }

        [Fact]
        public async Task ResumeDuringTheSpeechParksAgainWithNoSecondMessage()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            TrainerWalk walk = new([(474, 294), (471, 292)], memory, 1);
            FakeBot bot = TrainerBot(memory, walk);
            GameState state = Returning(bot, (474, 294), (471, 292));
            List<string> sent = [];
            await new HgssNavigatorEvent(new PokemonStateReader(), s => { sent.Add(s); return Task.CompletedTask; }, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);
            state.SwapState(EventState.Resume);

            await OrchestratorEvent.ResumeAsync(state, () => Task.FromResult(true), Stale, NullLogger.Instance, CancellationToken.None);

            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], state.State);
            Assert.True(state.StoppedForTrainer);
            Assert.Single(walk.Presses);
            Assert.Empty(bot.Macros);
            Assert.Equal([TrainerSentence], sent);
        }

        // The test's graph is empty, so the route the leg plans at Resume is set as the planner would give it.
        [Fact]
        public async Task SecondTrainerAfterResumeIsANewStopWithItsOwnMessage()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            TrainerWalk walk = new([(474, 294), (474, 292), (471, 292)], memory, 1, 2);
            FakeBot bot = TrainerBot(memory, walk);
            GameState state = Returning(bot, (474, 294), (474, 292), (471, 292));
            List<string> sent = [];
            HgssNavigatorEvent navigator = new(new PokemonStateReader(), s => { sent.Add(s); return Task.CompletedTask; }, NullLogger<HgssNavigatorEvent>.Instance);
            await navigator.ExecuteWithResultAsync(state, CancellationToken.None);
            walk.Beaten = true;
            state.SwapState(EventState.Resume);
            await OrchestratorEvent.ResumeAsync(state, () => Task.FromResult(true), Stale, NullLogger.Instance, CancellationToken.None);
            state.NavigationPath = [new NodePoint { Node = new Node { MapId = Route32, X = 474, Y = 292 } }, new NodePoint { Node = new Node { MapId = Route32, X = 471, Y = 292 } }];

            await navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([Segment(bot, 474, 294, 474, 292), Segment(bot, 474, 292, 471, 292)], walk.Presses);
            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], state.State);
            Assert.True(state.StoppedForTrainer);
            Assert.Equal([TrainerSentence, TrainerSentence], sent);
        }

        [Fact]
        public async Task FailedTrainerMessageIsLoggedAndTheWalkStillParks()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            TrainerWalk walk = new([(474, 294), (471, 292)], memory, 1);
            FakeBot bot = TrainerBot(memory, walk);
            GameState state = Returning(bot, (474, 294), (471, 292));

            RecordingLogger<HgssNavigatorEvent> log = await NavigateLogged(_ => throw new ChannelClosedException("the queue is closed"), state);

            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], state.State);
            Assert.True(state.StoppedForTrainer);
            var notSent = Assert.Single(log.Entries, e => e.Message == $"[Navigator] The trainer stop's message was not sent: {TrainerSentence}");
            Assert.Equal(LogLevel.Warning, notSent.Level);
            Assert.Equal("the queue is closed", Assert.IsType<ChannelClosedException>(notSent.Exception).Message);
        }

        private const uint EncounterTask = 0x020551B9;

        private static Task<GameSnapshot> WaitSettled(IGameStateReader reader, Func<IReadOnlyList<ChainBlockRequest>, ChainBlockResult[]> stepEnd)
            => HgssSegmentWalk.WaitForSegmentSettledAsync(reader, new HgssSession(new FakeBot(Task.CompletedTask) { ChainBlocks = stepEnd }), Stale,
                NullLogger.Instance, CancellationToken.None);

        [Theory]
        [InlineData((ushort)0x8000, (ushort)0x4000)]
        [InlineData((ushort)0x4000, (ushort)0x8000)]
        public async Task LastStepDownOrRightArrivesWhenTheFractionSettles(ushort fx, ushort fy)
        {
            int stepReads = 0;

            GameSnapshot end = await WaitSettled(new ScriptedReader(Free), _ => ++stepReads == 1 ? StepEnd(true, fx, fy) : StepEnd(true, 0x8000, 0x8000));

            Assert.Equal(Free, end);
            Assert.Equal(2, stepReads);
        }

        [Fact]
        public async Task LastStepUpOrLeftArrivesOnTheFirstRead()
        {
            int stepReads = 0;

            GameSnapshot end = await WaitSettled(new ScriptedReader(Free), _ => { stepReads++; return StepEnd(true, 0x8000, 0x8000); });

            Assert.Equal(Free, end);
            Assert.Equal(1, stepReads);
        }

        [Fact]
        public async Task EncounterStartIsABattleNotAnArrival()
        {
            GameSnapshot starting = new(GameScreen.BattleStarting, null, null, null, null);

            GameSnapshot end = await WaitSettled(new ScriptedReader(Free, ChildTask(EncounterTask), starting), _ => StepEnd(false, 0x8000, 0x8000));

            Assert.Equal(starting, end);
        }

        [Fact]
        public async Task UnsettledStepStopsAfterTheStaleNamingWhatItSaw()
        {
            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(
                () => WaitSettled(new ScriptedReader(Free), _ => StepEnd(true, 0x8000, 0x4000)));

            Assert.Equal("the field after the segment (step: free, fractions 0x8000 0x4000)", e.WaitingFor);
            Assert.Equal(Free, e.Last);
        }

        [Fact]
        public async Task StepEndIsReadOnlyAfterTheMacrosReply()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            RepelWalk walk = new([(474, 294), (471, 292)], memory, boxWith: 0);
            List<string> order = [];
            FakeBot bot = Route32Bot(memory, walk, async _ =>
            {
                await Task.Delay(100);
                order.Add("reply");
            }, _ =>
            {
                order.Add(walk.Segments == 0 ? "step before the send" : "step");
                return StepEnd(true, 0x8000, 0x8000);
            });
            GameState state = Returning(bot, (474, 294), (471, 292));

            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(["reply", "step"], order);
            Assert.Equal([Segment(bot, 474, 294, 471, 292)], walk.Presses);
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
        }

        [Fact]
        public async Task EncounterOnTheLastStepIsTheWalksBattle()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            RepelWalk walk = new([(474, 294), (471, 292)], memory, boxWith: 0);
            int stepReads = 0;
            int afterStep = 0;
            FakeBot bot = Route32Bot(memory, walk, stepEnd: _ => ++stepReads == 1 ? StepEnd(true, 0x8000, 0x4000) : StepEnd(false, 0x8000, 0x8000));
            bot.State = new FuncReader(() => stepReads < 2 ? Free
                : ++afterStep <= 3 ? ChildTask(EncounterTask) : new GameSnapshot(GameScreen.BattleStarting, null, null, null, null));
            GameState state = Returning(bot, (474, 294), (471, 292));
            RecordingLogger<HgssNavigatorEvent> log = new();

            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, log).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([EventState.BattleStart, EventState.ReturnToStart], state.State);
            Assert.Equal([Segment(bot, 474, 294, 471, 292)], walk.Presses);
            Assert.Empty(bot.Macros);
            Assert.Equal(1, state.NavigationPathIndex);
            Assert.NotNull(state.NavigationPath);
            Assert.Contains(log.Entries, e => e.Message.StartsWith("[Navigator] Battle at the segment's end: "));
        }

        [Fact]
        public async Task ReturnAfterALastStepBattleArrivesWithoutWalking()
        {
            FakeMemoryClient memory = OnRoute32(471, 292);
            RepelWalk walk = new([(471, 292)], memory, boxWith: 0);
            FakeBot bot = Route32Bot(memory, walk);
            GameState state = Returning(bot, (474, 294), (471, 292));
            state.NavigationPathIndex = 1;

            await new HgssNavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance).ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
            Assert.Empty(walk.Presses);
            Assert.Empty(bot.Macros);
            Assert.Null(state.NavigationPath);
        }

        [Fact]
        public async Task StaleTimeoutOnTheWalkBackDropsTheRouteAndTheNextHealTripPlansFromThePlayer()
        {
            FakeMemoryClient memory = OnRoute32(474, 294);
            RepelWalk walk = new([(474, 294), (471, 292), (471, 291)], memory, boxWith: 0);
            FakeBot bot = Route32Bot(memory, walk, b => walk.Segments == 2 && b.Macros.Count == 0 ? new TaskCompletionSource().Task : Task.CompletedTask,
                _ => throw new GameStateTimeoutException("the field after the segment", Free), new GraphService(DataDirectory));
            bot.State = new FuncReader(() => walk.Segments == 2 ? Battle : Free);
            GameState state = Returning(bot, (474, 294), (471, 292));
            HgssNavigatorEvent navigator = new(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance);

            await navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([EventState.Waiting], state.State);
            Assert.Null(state.NavigationPath);

            state.SwapState(EventState.Resume);
            await OrchestratorEvent.ResumeAsync(state, () => Task.FromResult(true), Stale, NullLogger.Instance, CancellationToken.None);
            Assert.Equal([EventState.DecideOverworldAction], state.State);

            state.SwapState(EventState.GoToPokemonCenter);
            await navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([EventState.BattleStart, EventState.GoToPokemonCenter], state.State);
            Assert.NotNull(state.NavigationPath);
            Assert.Equal((471, 292), (state.NavigationPath[0].Node.X, state.NavigationPath[0].Node.Y));
            Assert.Equal((8, 13), (state.NavigationPath[^1].Node.X, state.NavigationPath[^1].Node.Y));
        }

        private const int Route35 = 39;
        private const string TurnDown = "H.Down.4";
        private const string HeldA = "H.A.4";
        private static readonly (int X, int Y) CutTree = (380, 265);

        private sealed class OneMemberParser(PokemonData member) : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => member;
        }

        private sealed class CutWalk
        {
            private const uint AppSlots = 0x02340000;
            private const uint MapApp = 0x02348000;
            private const uint SaveData = 0x02310000;
            private const uint ObjectManager = 0x02320000;
            private const uint ObjectArray = 0x02330000;

            private ScriptedReader screen = new(Free);

            public CutWalk(int x, int y, bool move = true, bool badge = true, bool egg = false)
            {
                Memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
                Memory.Place((uint)(FieldSystem + Table.MapReadyOffset), BitConverter.GetBytes(1u));
                Memory.Place((uint)(FieldSystem + Table.AppSlotsOffset), BitConverter.GetBytes(AppSlots));
                Memory.Place((uint)(AppSlots + Table.MapAppOffset), BitConverter.GetBytes(MapApp));
                Memory.Place((uint)(FieldSystem + Table.SaveDataOffset), BitConverter.GetBytes(SaveData));
                Memory.Place((uint)(SaveData + Table.JohtoBadgesOffset), [(byte)(badge ? 0x02 : 0xFD)]);
                Memory.Place((uint)(FieldSystem + Table.MapObjectManagerOffset), BitConverter.GetBytes(ObjectManager));
                Memory.Place((uint)(ObjectManager + Table.MapObjectCapacityOffset), BitConverter.GetBytes(1));
                Memory.Place((uint)(ObjectManager + Table.MapObjectArrayOffset), BitConverter.GetBytes(ObjectArray));
                Memory.Place((uint)(ObjectArray + Table.MapObjectScriptOffset), BitConverter.GetBytes(Table.CutScript));
                Memory.Place((uint)(ObjectArray + Table.MapObjectXOffset), BitConverter.GetBytes(CutTree.X));
                Memory.Place((uint)(ObjectArray + Table.MapObjectYOffset), BitConverter.GetBytes(CutTree.Y));
                OnMap(Memory, Route35);
                StandAt(x, y);
                Memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)Direction.Down]);
                TreeStands(true);

                PokemonData member = new() { HP = 20, MaxHP = 30, Level = 10, PID = 1, Move2 = (ushort)(move ? 15 : 33), IVs = egg ? 1u << 30 : 0 };
                GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), new MapService(DataDirectory), new GraphService(DataDirectory));
                GameProfile profile = new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, new OneMemberParser(member), hgss.BattleParser,
                    hgss.CreateOverworldReader, hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent, hgss.SaveGame,
                    createNavigatorEvent: hgss.CreateNavigatorEvent,
                    rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage, createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                    createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);
                Bot = new FakeBot(Task.CompletedTask, profile)
                {
                    State = new FuncReader(() => screen.ReadAsync(CancellationToken.None).Result),
                    Overworld = new HgssOverworldReader(Memory, Table),
                    ChainBlocks = blocks => Memory.ReadChainBlocksAsync(blocks).Result,
                    PartyBlocks = [[0]],
                    MacroDone = () => Holds && Bot!.Macros.Count < Walks ? new TaskCompletionSource().Task : Task.CompletedTask,
                    Pressed = Press,
                };
                Navigator = new HgssNavigatorEvent(new PokemonStateReader(), s => { Notified.Add(s); return Task.CompletedTask; }, Log);
            }

            public FakeMemoryClient Memory { get; } = new();
            public FakeBot Bot { get; }
            public HgssNavigatorEvent Navigator { get; }
            public RecordingLogger<HgssNavigatorEvent> Log { get; } = new();
            public List<string> Presses { get; } = [];
            public List<string> Notified { get; } = [];
            public int Walks { get; private set; }

            public bool Holds { get; init; }
            public bool Stuck { get; init; }
            public bool Refused { get; init; }
            public GameSnapshot? AfterFirstWalk { get; init; }
            public GameSnapshot[]? AfterFirstA { get; init; }
            public (int Map, int X, int Y)? WarpsTo { get; init; }

            public string[] Lines(string containing) => Log.Entries.Select(e => e.Message).Where(m => m.Contains(containing)).ToArray();

            public GameState Returning(int mapId, int x, int y)
            {
                GameState state = new() { Bot = Bot, Profile = Bot.Profile, StartMapId = mapId, StartX = x, StartY = y };
                state.State.Push(EventState.ReturnToStart);
                return state;
            }

            public string Plan(int fromX, int fromY, int toX, int toY, bool cleared = false)
                => Bot.Profile.Pathfinding!.PlanWalk(Route35, fromX, fromY, toX, toY, new Capability { CanCut = true }, (byte)Direction.Down, clearedTree: cleared ? CutTree : null).Macro!;

            public void TreeStands(bool stands) => Memory.Place((uint)(ObjectArray + Table.MapObjectFlagsOffset), BitConverter.GetBytes(stands ? 1u : 0u));

            public void FieldIsFree() => screen = new(Free);

            private void StandAt(int x, int y)
            {
                Memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)x << 16 | 0x8000));
                Memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)y << 16 | 0x8000));
            }

            private void Press(string macro)
            {
                Presses.Add(macro);
                switch (macro)
                {
                    case TurnDown:
                        Memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)Direction.Down]);
                        break;
                    case HeldA when AfterFirstA is not null && Presses.Count(p => p == HeldA) == 1:
                        screen = new(AfterFirstA);
                        break;
                    case HeldA:
                        screen = new(Script(Printing, Table.CutScript, 0), Script(MenuChoice, Table.CutScript));
                        break;
                    case Yes:
                        screen = new(Script(Printing, Table.CutScript, 0), Script(Printing, Table.CutScript, 2, 0x02350000));
                        break;
                    case B:
                        TreeStands(Refused);
                        FieldIsFree();
                        break;
                    case A:
                        screen = new(RepelTaken, Free);
                        break;
                    case not "W.60":
                        Walk(macro);
                        break;
                }
            }

            private void Walk(string macro)
            {
                Walks++;
                if (Walks == 1 && AfterFirstWalk is { } seen)
                    screen = new(seen);
                if (Stuck)
                    return;
                foreach (string[] step in macro.Split(';').Select(s => s.Split('.')))
                {
                    (short x, short y) = Bot.Overworld.GetPositionAsync(CancellationToken.None).Result;
                    int target = int.Parse(step[2]);
                    Direction direction = Enum.Parse<Direction>(step[1]);
                    Memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)direction]);
                    if (direction is Direction.Left or Direction.Right)
                        StandAt(target, y);
                    else
                        StandAt(x, target);
                    if (step.Length > 4)
                    {
                        OnMap(Memory, WarpsTo!.Value.Map);
                        StandAt(WarpsTo.Value.X, WarpsTo.Value.Y);
                    }
                }
            }
        }

        [Theory]
        [InlineData(true, true, false, "[Navigator] Cut is available (party move: yes, Hive Badge: yes)", 2, 62)]
        [InlineData(true, false, false, "[Navigator] Cut is not available (party move: yes, Hive Badge: no)", 10, 395)]
        [InlineData(false, true, false, "[Navigator] Cut is not available (party move: no, Hive Badge: not read)", 10, 395)]
        [InlineData(true, true, true, "[Navigator] Cut is not available (party move: no, Hive Badge: not read)", 10, 395)]
        public async Task CutIsUsedOnlyWithTheMoveOnAHatchedMemberAndTheHiveBadge(bool move, bool badge, bool egg, string line, int nodes, int cost)
        {
            CutWalk walk = new(378, 261, move, badge, egg) { Holds = true, Stuck = true, AfterFirstWalk = Battle };
            GameState state = walk.Returning(Route35, 366, 268);

            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.StartsWith($"{line}, read in ", Assert.Single(walk.Lines("Cut is")));
            Assert.Equal((nodes, cost), (state.NavigationPath!.Count, state.NavigationPath[^1].Cost));
            Assert.Equal(move && !egg, walk.Memory.ChainReads.Any(r => r.Blocks.Any(b => b.Hops.Contains(Table.JohtoBadgesOffset))));
        }

        [Fact]
        public async Task WalkCutsTheTreeThenGoesOnThroughItsTile()
        {
            CutWalk walk = new(378, 261);
            GameState state = walk.Returning(Route35, 366, 268);

            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([walk.Plan(378, 261, 366, 268), HeldA, Yes, B, walk.Plan(380, 264, 366, 268, cleared: true)], walk.Presses);
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
            Assert.Null(state.NavigationPath);
            Assert.Equal(((short)366, (short)268), await walk.Bot.Overworld.GetPositionAsync(CancellationToken.None));
        }

        [Fact]
        public async Task WalkGoesThroughAFallenTreeWithNoA()
        {
            CutWalk walk = new(378, 261);
            walk.TreeStands(false);
            GameState state = walk.Returning(Route35, 366, 268);

            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([walk.Plan(378, 261, 366, 268), walk.Plan(380, 264, 366, 268, cleared: true)], walk.Presses);
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
        }

        [Fact]
        public async Task FallenTreeWhoseTileStaysBlockedEndsAtTheBlockLimitWithNoA()
        {
            CutWalk walk = new(380, 264) { Holds = true, Stuck = true };
            walk.TreeStands(false);
            GameState state = walk.Returning(Route35, 366, 268);

            await walk.Navigator.ExecuteWithResultAsync(state, new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token);

            Assert.Equal(Enumerable.Repeat(walk.Plan(380, 264, 366, 268, cleared: true), 4), walk.Presses);
            Assert.Contains((LogLevel.Warning, "[Navigator] Segment 0 blocked 3 times; abandoning the route."), walk.Log.Entries.Select(e => (e.Level, e.Message)));
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
            Assert.Null(state.NavigationPath);
        }

        [Fact]
        public async Task BattleBeforeTheTreeKeepsTheSegmentAndTheCapability()
        {
            CutWalk walk = new(378, 261) { AfterFirstWalk = Battle };
            GameState state = walk.Returning(Route35, 366, 268);

            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([EventState.BattleStart, EventState.ReturnToStart], state.State);
            Assert.Equal(0, state.NavigationPathIndex);
            Assert.Equal([walk.Plan(378, 261, 366, 268)], walk.Presses);

            state.State.Pop();
            walk.FieldIsFree();
            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([walk.Plan(378, 261, 366, 268), HeldA, Yes, B, walk.Plan(380, 264, 366, 268, cleared: true)], walk.Presses);
            Assert.Single(walk.Lines("Cut is"));
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
        }

        [Fact]
        public async Task BattleOnTheTurnToTheTreeIsTheWalksBattleThenTheTreeIsCut()
        {
            CutWalk walk = new(380, 264)
            {
                AfterFirstA = [ChildTask(EncounterTask), new(GameScreen.Transitioning, null, null, null, null), new(GameScreen.BattleStarting, null, null, null, null)],
            };
            walk.Memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)Direction.Right]);
            GameState state = walk.Returning(Route35, 366, 268);

            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([TurnDown, HeldA], walk.Presses);
            Assert.Equal([EventState.BattleStart, EventState.ReturnToStart], state.State);
            Assert.NotNull(state.NavigationPath);
            Assert.Equal(0, state.NavigationPathIndex);

            state.State.Pop();
            walk.FieldIsFree();
            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([TurnDown, HeldA, HeldA, Yes, B, walk.Plan(380, 264, 366, 268, cleared: true)], walk.Presses);
            Assert.Single(walk.Lines("Cut is"));
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
        }

        [Fact]
        public async Task TrainersChallengeAtTheTreeIsATrainerStop()
        {
            CutWalk walk = new(380, 264) { AfterFirstA = [ChallengeQuiet, ChallengeArrow] };
            GameState state = walk.Returning(Route35, 366, 268);

            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([HeldA], walk.Presses);
            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], state.State);
            Assert.True(state.StoppedForTrainer);
            Assert.Null(state.NavigationPath);
            Assert.Equal(["A trainer battle started on R35."], walk.Notified);
        }

        [Fact]
        public async Task RepelMessageBeforeTheTreeIsClosedThenTheTreeIsCut()
        {
            CutWalk walk = new(378, 261) { AfterFirstWalk = RepelWaiting };
            GameState state = walk.Returning(Route35, 366, 268);

            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([walk.Plan(378, 261, 366, 268), A, HeldA, Yes, B, walk.Plan(380, 264, 366, 268, cleared: true)], walk.Presses);
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
        }

        [Fact]
        public async Task TreeOnTheWayToAWarp_WaitsForTheWarpOnlyAfterTheSecondWalk()
        {
            CutWalk walk = new(378, 261) { WarpsTo = (101, 5, 2) };
            GameState state = walk.Returning(101, 5, 7);

            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            string[] lines = walk.Lines("[Navigator]");
            int cut = Array.FindIndex(lines, l => l.Contains("the tree at (380, 265) is cut"));
            int firstWarpLine = Array.FindIndex(lines, l => l.Contains("Warp to map"));
            Assert.Equal([walk.Plan(378, 261, 366, 268), HeldA, Yes, B], walk.Presses.Take(4));
            Assert.Equal(["W.60", "M.Down.7.35497724"], walk.Presses.Skip(5));
            Assert.InRange(cut, 0, firstWarpLine - 1);
            Assert.Single(walk.Lines("Portal crossed"));
            Assert.Equal(EventState.DecideOverworldAction, state.State.Peek());
        }

        [Fact]
        public async Task CutStopParksWithItsSentenceAndDropsTheRoute()
        {
            CutWalk walk = new(378, 261) { Refused = true };
            GameState state = walk.Returning(Route35, 366, 268);

            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            string[] cut = [HeldA, Yes, B];
            Assert.Equal([walk.Plan(378, 261, 366, 268), .. cut], walk.Presses);
            Assert.Equal([EventState.Waiting], state.State);
            Assert.Null(state.NavigationPath);
            Assert.Contains((LogLevel.Warning, "[Navigator] stopped: Cut was refused: its script ended and the tree at (380, 265) still stands."),
                walk.Log.Entries.Select(e => (e.Level, e.Message)));
            Assert.Empty(walk.Notified);

            state.SwapState(EventState.Resume);
            await OrchestratorEvent.ResumeAsync(state, () => Task.FromResult(true), Stale, NullLogger.Instance, CancellationToken.None);
            Assert.Equal([EventState.DecideOverworldAction], state.State);

            state.SwapState(EventState.ReturnToStart);
            await walk.Navigator.ExecuteWithResultAsync(state, CancellationToken.None);

            Assert.Equal([walk.Plan(378, 261, 366, 268), .. cut, .. cut], walk.Presses);
            Assert.Equal(2, walk.Lines("Cut is").Length);
        }
    }
}
