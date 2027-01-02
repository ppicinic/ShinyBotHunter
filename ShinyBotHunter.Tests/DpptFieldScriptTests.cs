using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;

namespace ShinyBotHunter.Tests
{
    public class DpptFieldScriptTests
    {
        private const string A = "H.A.4";
        private const string YesAfterTheBoxTakesIt = "W.5;H.A.4";
        private const int Nurse = 1, Poison = 2003;

        private static readonly GameSnapshot FieldFree = new(GameScreen.FieldFree, null, null, null, null);
        private static readonly GameSnapshot HealingMachine = new(GameScreen.FieldTask, null, null, null, 0x0224C301);

        private static GameSnapshot Script(int id, uint? native = null, int? printer = null, uint? cursor = null)
            => new(GameScreen.FieldTask, null, id, null, 0x02038D49, native, TextPrinter: printer, TextCursor: cursor);

        // One stage of reads per press sent so far, each repeating its last read.
        private sealed class Talk : IGameStateReader
        {
            private readonly Queue<GameSnapshot>[] stages;

            public FakeBot Bot { get; }
            public List<string> Sent { get; } = [];

            public Talk(params GameSnapshot[][] stages)
            {
                this.stages = [.. stages.Select(stage => new Queue<GameSnapshot>(stage))];
                Bot = new FakeBot(Task.CompletedTask) { State = this, Pressed = Sent.Add };
            }

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                Queue<GameSnapshot> stage = stages[Sent.Count];
                return Task.FromResult(stage.Count > 1 ? stage.Dequeue() : stage.Peek());
            }

            public Task<GameSnapshot> PressThroughAsync(DpptPointerService table, TimeSpan stale)
                => DpptFieldScript.PressThroughAsync(Bot, table, "the script", stale, NullLogger.Instance, CancellationToken.None);
        }

        [Fact]
        public void IsTrainerChallenge_OnlyOnTheOneScript()
        {
            Assert.True(DpptFieldScript.IsTrainerChallenge(Script(3850), DpptPointerService.Dp));
            Assert.True(DpptFieldScript.IsTrainerChallenge(Script(3928), DpptPointerService.Pt));
            Assert.False(DpptFieldScript.IsTrainerChallenge(Script(3928), DpptPointerService.Dp));
            Assert.False(DpptFieldScript.IsTrainerChallenge(Script(3850), DpptPointerService.Pt));
            Assert.False(DpptFieldScript.IsTrainerChallenge(Script(3001), DpptPointerService.Dp));
            Assert.False(DpptFieldScript.IsTrainerChallenge(Script(Poison), DpptPointerService.Dp));
            Assert.False(DpptFieldScript.IsTrainerChallenge(Script(3850) with { Screen = GameScreen.BattleScript }, DpptPointerService.Dp));
        }

        [Fact]
        public void IsPoisonMessage_OnlyOn2003()
        {
            Assert.True(DpptFieldScript.IsPoisonMessage(Script(Poison)));
            Assert.False(DpptFieldScript.IsPoisonMessage(Script(Nurse)));
            Assert.False(DpptFieldScript.IsPoisonMessage(Script(Poison) with { Screen = GameScreen.BattleScript }));
            Assert.False(DpptFieldScript.IsPoisonMessage(FieldFree));
        }

        [Theory]
        [InlineData(false, 0x0203A2F1u, 0x0203AB01u, 0x0203B159u, 0x0203A4E1u)]
        [InlineData(true, 0x02040015u, 0x02040825u, 0x02040F0Du, 0x02040205u)]
        public async Task Nurse_SevenPresses(bool platinum, uint printing, uint yesNo, uint movement, uint lastWait)
        {
            GameSnapshot Printing() => Script(Nurse, printing, printer: 0);
            GameSnapshot Arrow(uint cursor) => Script(Nurse, printing, printer: 2, cursor);
            Talk talk = new(
                [Script(Nurse), Printing(), Arrow(1)],
                [Printing(), Arrow(2)],
                [Printing(), Script(Nurse, yesNo)],
                [Script(Nurse, movement), HealingMachine, Script(Nurse, movement), Printing(), Arrow(3)],
                [Printing(), Arrow(4)],
                [Script(Nurse, movement), Script(Nurse), Script(Nurse, lastWait)],
                [Script(Nurse), FieldFree]);

            GameSnapshot end = await talk.PressThroughAsync(platinum ? DpptPointerService.Pt : DpptPointerService.Dp, TimeSpan.FromSeconds(20));

            Assert.Equal([A, A, YesAfterTheBoxTakesIt, A, A, A], talk.Sent);
            Assert.Equal(FieldFree, end);
        }

        [Fact]
        public async Task Poison_TwoMessages_TwoPresses()
        {
            Talk talk = new([Script(Poison, 0x0203A2F1, 2, 1)], [Script(Poison, 0x0203A2F1, 2, 2)], [FieldFree]);

            await talk.PressThroughAsync(DpptPointerService.Dp, TimeSpan.FromSeconds(20));

            Assert.Equal([A, A], talk.Sent);
        }

        [Fact]
        public async Task DroppedPress_IsSentOnceMore()
        {
            GameSnapshot arrow = Script(Poison, 0x0203A2F1, 2, 1);
            Talk talk = new([arrow], [arrow], [FieldFree]);

            await talk.PressThroughAsync(DpptPointerService.Dp, TimeSpan.FromSeconds(20));

            Assert.Equal([A, A], talk.Sent);
        }

        [Fact]
        public async Task NothingToPress_TimesOut()
        {
            Talk talk = new([Script(Nurse, 0x0203B159)]);

            await Assert.ThrowsAsync<GameStateTimeoutException>(() => talk.PressThroughAsync(DpptPointerService.Dp, TimeSpan.Zero));

            Assert.Empty(talk.Sent);
        }

        [Fact]
        public async Task AnotherScript_GetsNoPress()
        {
            GameSnapshot trainer = Script(3850, 0x0203A2F1, 2, 7);
            Talk talk = new([Script(Poison, 0x0203A2F1, 2, 1)], [trainer]);

            GameStateTimeoutException stop = await Assert.ThrowsAsync<GameStateTimeoutException>(() => talk.PressThroughAsync(DpptPointerService.Dp, TimeSpan.Zero));

            Assert.Equal([A], talk.Sent);
            Assert.Equal(trainer, stop.Last);
        }
    }
}
