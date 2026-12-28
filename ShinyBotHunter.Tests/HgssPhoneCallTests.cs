using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using static ShinyBotHunter.Games.Hgss.HgssSession;

namespace ShinyBotHunter.Tests
{
    public class HgssPhoneCallTests
    {
        private static readonly HgssPointerService Table = new();
        private static readonly TimeSpan Confirm = TimeSpan.FromMilliseconds(50);
        private static readonly TimeSpan Stale = TimeSpan.FromMilliseconds(50);
        private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

        private const uint FieldSystem = 0x02300000;
        private const uint RingManager = 0x02310000;
        private const uint AppSlots = 0x02320000;
        private const uint App = 0x02330000;
        private const uint AppData = 0x02340000;
        private const uint PhoneApp = 0x02350000;
        private const uint PhoneData = 0x02360000;
        private const uint CallContext = 0x02370000;

        private const byte Gina = 49;
        private const ushort GinaScript = 257;

        private const string X = "H.X.4";
        private const string Touch = "S.40.160.4";
        private const string A = "H.A.4";
        private const string Close = "S.232.180.4";
        private const string B = "W.5;H.B.6";

        private static readonly PokegearRead NoApp = new(false, null, null, null, null);

        private sealed record Frame(GameSnapshot Snapshot, PokegearRead Gear)
        {
            public (bool Ringing, byte Caller)? Ring { get; init; } = (false, 255);
        }

        private static readonly GameSnapshot FreeField = new(GameScreen.FieldFree, null, null, null, null);
        private static readonly Frame Free = new(FreeField, NoApp);
        private static readonly Frame Script = new(new(GameScreen.FieldTask, null, 3, null, 0x0203FF45), NoApp);

        private static Frame Ringing(Frame frame, byte contact = Gina) => frame with { Ring = (true, contact) };

        private static Frame Menu(int state) => new(new(GameScreen.FieldTask, null, null, null, 0x0203BEF1, StartMenuState: state), NoApp);

        private static Frame Phone(int phoneState, int? callState = null, byte? caller = null, ushort? script = null, int? printer = null, uint? cursor = null)
            => new(new(GameScreen.OtherApp, null, null, null, null, TextPrinter: printer, AppInit: 0x021E642D, TextCursor: cursor),
                new(true, phoneState, callState, caller, script));

        private static Frame Printing(byte contact = Gina, ushort script = GinaScript) => Phone(6, 1, contact, script, printer: 1);

        private static Frame Arrow(int box, byte contact = Gina, ushort script = GinaScript) => Phone(6, 1, contact, script, printer: 2, cursor: (uint)(0x02280000 + box));

        private static Frame WaitingForButton(byte contact = Gina, ushort script = GinaScript) => Phone(6, 2, contact, script);

        private static readonly Frame ContactList = Phone(1);

        private static List<Frame[]> Call(int boxes, byte contact = Gina, ushort script = GinaScript)
        {
            Frame EndOf(int box) => box < boxes ? Arrow(box, contact, script) : WaitingForButton(contact, script);
            return
            [
                [Ringing(Free, contact)],
                [Ringing(Menu(1), contact), Ringing(Menu(3), contact)],
                [Menu(4), Phone(0), Phone(10), Printing(contact, script), EndOf(0)],
                .. Enumerable.Range(1, boxes).Select(box => new[] { Printing(contact, script), EndOf(box) }),
                [Phone(6, 3, contact, script), Phone(6, 0, contact, script), ContactList],
                [Phone(11), Menu(10), Menu(11), Free],
            ];
        }

        private static List<Frame[]> CallEndingAtAnIdleMenu() => [.. Call(1)[..^1], [Phone(11), Menu(15), Menu(17), Menu(3)], [Free]];

        // Every request, snapshot or chain, takes the stage's next frame, the last repeating; a press moves to the next
        // stage and records the frame it was sent at.
        private sealed class Game : IGameStateReader
        {
            private readonly List<Frame[]> stages;
            private int stage;
            private Queue<Frame> queue;

            public Game(List<Frame[]> stages)
            {
                this.stages = stages;
                queue = new(stages[0]);
                Last = stages[0][0];
                Place(FieldSystem, AppSlots);
                Place(App, Table.PokegearInit);
                Place(App + 0x1C, AppData);
                Place(AppData + 0x70, PhoneApp);
                Place(AppData + 0x64, PhoneData);
                Place(FieldSystem + 0x114, RingManager);
                Bot = new FakeBot(Task.CompletedTask)
                {
                    State = this,
                    Pressed = Press,
                    ChainBlocks = blocks =>
                    {
                        Next();
                        return Memory.ReadChainBlocksAsync(blocks).Result;
                    },
                };
            }

            public FakeMemoryClient Memory { get; } = new();
            public FakeBot Bot { get; }
            public RecordingLogger<Game> Logger { get; } = new();
            public List<(string Macro, Frame At)> Presses { get; } = [];
            public List<string> Macros => Presses.Select(p => p.Macro).ToList();
            private Frame Last { get; set; }

            public Task<(ushort? Script, string? Stop)> AnswerAsync(TimeSpan stale, byte contact = Gina, CancellationToken ct = default)
                => HgssPhoneCall.AnswerAsync(Bot, contact, stale, Confirm, Logger, ct);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                Next();
                return Task.FromResult(Last.Snapshot);
            }

            private void Press(string macro)
            {
                Presses.Add((macro, Last));
                if (stage < stages.Count - 1) queue = new(stages[++stage]);
            }

            private void Next()
            {
                Last = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                Place(Table.Anchor, Last.Ring is null ? 0 : FieldSystem);
                Memory.Place(RingManager, [(byte)(Last.Ring is (true, _) ? 9 : 0), 0, Last.Ring?.Caller ?? 0]);
                Place(AppSlots + 0x04, Last.Gear.Open is true ? App : 0);
                Place(PhoneApp + 0x14, (uint)(Last.Gear.PhoneState ?? 0));
                Place(PhoneData + 0xC4, Last.Gear.CallState is null ? 0 : CallContext);
                Place(CallContext + 0x88, (uint)(Last.Gear.CallState ?? 0));
                Memory.Place(CallContext + 0xA0, [Last.Gear.Caller ?? 0]);
                Memory.Place(CallContext + 0xA6, BitConverter.GetBytes(Last.Gear.Script ?? 0));
            }

            private void Place(uint address, uint value) => Memory.Place(address, BitConverter.GetBytes(value));
        }

        [Theory]
        [InlineData(49, 257, 3)]
        [InlineData(50, 266, 5)]
        [InlineData(1, 13, 0)]
        public async Task AnswersACall_OnePressPerGate(byte contact, ushort script, int boxes)
        {
            Game game = new(Call(boxes, contact, script));

            var answer = await game.AnswerAsync(Long, contact);

            Assert.Equal((script, null), answer);
            Assert.Equal(
                [
                    (X, Ringing(Free, contact)),
                    (Touch, Ringing(Menu(3), contact)),
                    .. Enumerable.Range(0, boxes).Select(box => (A, Arrow(box, contact, script))),
                    (A, WaitingForButton(contact, script)),
                    (Close, ContactList),
                ], game.Presses);
            Assert.DoesNotContain(game.Memory.ChainReads.SelectMany(r => r.Blocks), b => b.Hops[0] == Table.SaveDataOffset);
            Assert.DoesNotContain(game.Logger.Entries, e => e.Message.StartsWith("[PhoneStones]"));
        }

        [Fact]
        public async Task ADroppedA_IsSentOnceMore()
        {
            List<Frame[]> stages = Call(3);
            stages.Insert(4, [Arrow(1)]);
            Game game = new(stages);

            var answer = await game.AnswerAsync(Long);

            Assert.Equal((GinaScript, null), answer);
            Assert.Equal([X, Touch, A, A, A, A, A, Close], game.Macros);
            Assert.Equal([Arrow(0), Arrow(1), Arrow(1), Arrow(2), WaitingForButton()], game.Presses[2..7].Select(p => p.At));
            Assert.Single(game.Logger.Entries, e => e.Message == "[PhoneStones] A at a box sent 2 times");
        }

        [Theory]
        [InlineData(0, "X")]
        [InlineData(1, "POKéGEAR")]
        [InlineData(3, "hang-up A")]
        [InlineData(4, "close icon")]
        [InlineData(5, "B")]
        public async Task ADroppedPress_IsSentOnceMore(int dropped, string press)
        {
            List<Frame[]> stages = CallEndingAtAnIdleMenu();
            Frame gate = stages[dropped][^1];
            stages.Insert(dropped + 1, [gate]);
            Game game = new(stages);
            List<string> macros = [X, Touch, A, A, Close, B];
            macros.Insert(dropped, macros[dropped]);

            var answer = await game.AnswerAsync(Long);

            Assert.Equal((GinaScript, null), answer);
            Assert.Equal(macros, game.Macros);
            Assert.Equal((gate, gate), (game.Presses[dropped].At, game.Presses[dropped + 1].At));
            Assert.Equal($"[PhoneStones] {press} sent 2 times", Assert.Single(game.Logger.Entries, e => e.Message.EndsWith("times")).Message);
        }

        [Fact]
        public async Task ALandedPress_IsNeverDoubled()
        {
            List<Frame[]> stages = Call(1);
            stages[2] = [.. Enumerable.Repeat(Menu(4), 6), .. stages[2]];
            stages[5] = [.. Enumerable.Repeat(Phone(11), 6), .. stages[5]];
            Game game = new(stages);

            var answer = await game.AnswerAsync(Long);

            Assert.Equal((GinaScript, null), answer);
            Assert.Equal([X, Touch, A, A, Close], game.Macros);
        }

        [Fact]
        public async Task RingOverBeforeX_PressesNothing()
        {
            Game game = new([[Free]]);

            Assert.Equal((null, null), await game.AnswerAsync(Stale));
            Assert.Empty(game.Macros);
        }

        [Fact]
        public async Task RingOverAfterADroppedX_IsNotPressedAgain()
        {
            Game game = new([[Ringing(Free)], [Free]]);

            Assert.Equal((null, null), await game.AnswerAsync(Stale));
            Assert.Equal([X], game.Macros);
        }

        [Fact]
        public async Task RingOverAtTheMenu_ClosesItWithB()
        {
            Game game = new([[Ringing(Free)], [Ringing(Menu(1)), Menu(3)], [Free]]);

            Assert.Equal((null, null), await game.AnswerAsync(Stale));
            Assert.Equal([X, B], game.Macros);
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData(1, 50)]
        public async Task PokegearWithoutTheCall_Stops(int? callState, int? caller)
        {
            Frame opened = Phone(1, callState, (byte?)caller, callState is null ? null : (ushort)266);
            Game game = new([.. Call(1)[..2], [Menu(4), opened]]);

            var answer = await game.AnswerAsync(Stale);

            Assert.Equal((null, $"Waited for contact 49's call after the POKéGEAR touch; the Pokégear stayed {opened.Gear}."), answer);
            Assert.Equal([X, Touch], game.Macros);
        }

        [Fact]
        public async Task AMenuThatClosesItself_GetsNoB()
        {
            Game game = new(Call(1));

            Assert.Equal((GinaScript, null), await game.AnswerAsync(Long));
            Assert.Equal([X, Touch, A, A, Close], game.Macros);
        }

        [Fact]
        public async Task AnIdleMenuAfterThePokegear_GetsOneB()
        {
            Game game = new(CallEndingAtAnIdleMenu());

            Assert.Equal((GinaScript, null), await game.AnswerAsync(Long));
            Assert.Equal([X, Touch, A, A, Close, B], game.Macros);
            Assert.Equal(Menu(3), game.Presses[5].At);
            Assert.Single(game.Logger.Entries, e => e.Message == "[PhoneStones] the start menu is idle: closing it with B");
        }

        private static readonly Dictionary<string, (int LandedPresses, Frame Stuck, string[] Macros)> StuckStepByWaitedFor = new()
        {
            ["a free field to answer contact 49 from"] = (0, Ringing(Script), []),
            ["the start menu after X"] = (1, Ringing(Script), [X]),
            ["the start menu to be idle after X"] = (1, Ringing(Menu(1)), [X]),
            ["POKéGEAR to be taken"] = (1, Ringing(Menu(3)), [X, Touch, Touch, Touch]),
            ["the call's next box or its end"] = (2, Printing(), [X, Touch]),
            ["A at a box to be taken"] = (2, Arrow(0), [X, Touch, A, A, A]),
            ["hang-up A to be taken"] = (3, WaitingForButton(), [X, Touch, A, A, A, A]),
            ["the contact list after the hang-up"] = (4, Phone(6, 0, Gina, GinaScript), [X, Touch, A, A]),
            ["close icon to be taken"] = (4, ContactList, [X, Touch, A, A, Close, Close, Close]),
            ["the field free or the start menu idle"] = (5, Menu(11), [X, Touch, A, A, Close]),
            ["B to be taken"] = (5, Menu(3), [X, Touch, A, A, Close, B, B, B]),
            ["the field free after B"] = (6, Script, [X, Touch, A, A, Close, B]),
        };

        public static TheoryData<string> StuckStepNames => [.. StuckStepByWaitedFor.Keys];

        [Theory]
        [MemberData(nameof(StuckStepNames))]
        public async Task AStuckStep_StopsNamingTheStepAndWhatItSaw(string waitedFor)
        {
            var (landed, stuck, macros) = StuckStepByWaitedFor[waitedFor];
            Game game = new([.. CallEndingAtAnIdleMenu()[..landed], [stuck]]);

            var (script, stop) = await game.AnswerAsync(Stale);

            Assert.Null(script);
            Assert.StartsWith($"Waited for {waitedFor}; the ", stop);
            Assert.Contains(stop!.Contains("; the Pokégear") ? stuck.Gear.ToString() : stuck.Snapshot.ToString(), stop);
            Assert.Equal(macros, game.Macros);
        }

        [Fact]
        public async Task AnXDroppedThreeTimes_Stops()
        {
            Game game = new([[Ringing(Free)]]);

            Assert.Equal((null, $"Waited for the start menu after X; the game state stayed {FreeField}."), await game.AnswerAsync(Stale));
            Assert.Equal([X, X, X], game.Macros);
        }

        [Fact]
        public async Task AnUnreadRing_Stops()
        {
            Game beforeX = new([[Free with { Ring = null }]]);
            Game atTheMenu = new([[Ringing(Free)], [Menu(3) with { Ring = null }]]);

            Assert.Equal((null, "The ring manager did not read before X, with contact 49 ringing."), await beforeX.AnswerAsync(Stale));
            Assert.Empty(beforeX.Macros);
            Assert.Equal((null, "The ring manager did not read before the POKéGEAR touch, with contact 49 ringing."), await atTheMenu.AnswerAsync(Stale));
            Assert.Equal([X], atTheMenu.Macros);
        }

        [Fact]
        public async Task Cancel_Throws()
        {
            Game game = new([.. Call(1)[..2], [Menu(4), Printing()]]);
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(300));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => game.AnswerAsync(Long, ct: cts.Token));
            Assert.Equal([X, Touch], game.Macros);
        }
    }
}
