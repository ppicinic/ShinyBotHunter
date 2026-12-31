using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    [Collection("macro-registry")]
    public class DpptLevelUpTests
    {
        private const int Keep = -1;
        private const ushort Piplup = 393;
        private const ushort Starly = 396;

        private const string KeepTouch = "W.5;S.DoNotLearn";
        private const string GiveUpTouch = "W.5;S.DoNotLearnComplete";
        private const string ForgetTouch = "W.5;S.NewMove";
        private const string PairOverSlot0 = "W.40;S.NewMoveOne;W.20;S.32.172.3";

        private static readonly TimeSpan Long = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);

        private static readonly GameSnapshot Gains = new(GameScreen.BattleExpPrompt, null, null, 11, null);
        private static readonly GameSnapshot Totals = new(GameScreen.BattleExpPrompt, null, null, 13, null);
        private static readonly GameSnapshot ForgetAMove = new(GameScreen.BattleMoveLearnPrompt, null, null, 21, null);
        private static readonly GameSnapshot ForgetList = new(GameScreen.BattleMoveLearnPrompt, null, null, 23, null);
        private static readonly GameSnapshot GiveUp = new(GameScreen.BattleMoveLearnPrompt, null, null, 34, null);
        private static readonly GameSnapshot Experience = Script(276);
        private static readonly GameSnapshot Closing = new(GameScreen.BattleOver, null, null, null, null, AppState: 13);
        private static readonly GameSnapshot Menu = new(GameScreen.BattleMenu, null, null, null, null);
        private static readonly GameSnapshot Field = new(GameScreen.FieldFree, null, null, null, null);

        public DpptLevelUpTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private static GameSnapshot Evolution(int state, int? printer = null) => new(GameScreen.Evolution, null, null, state, null, TextPrinter: printer);

        private static GameSnapshot Arrow(int state) => Evolution(state, printer: 2);

        private static GameSnapshot List(int cursor, int summaryState = 9) => Evolution(23) with { SummaryState = summaryState, SummaryCursor = cursor };

        private static GameSnapshot Script(int file) => new(GameScreen.BattleScript, null, file, null, null);

        // A prompt holds until a press; any other step is read once, then the game moves on. The last step stays.
        private sealed class Game(params GameSnapshot[] steps) : IGameStateReader
        {
            private static readonly byte[][] Party = [Encode(1, Piplup, 8, [55, 45, 33, 1]), Encode(2, Starly, 5, [33, 45, 10, 43])];
            private int index;

            public string Title { get; init; } = "Dp";
            public int Swallowed { get; set; }
            public Queue<int> BottomScreen { get; init; } = new();
            public Queue<(int Slot, int Move)> Offers { get; init; } = new([(0, 145)]);
            public Queue<int> Answers { get; init; } = new();
            public Func<Task<int>>? Decide { get; init; }
            public Func<GameSnapshot, bool> Until { get; init; } = s => s.Screen == GameScreen.FieldFree;
            public TimeSpan Stale { get; init; } = Long;

            public int Reads { get; private set; }
            public List<string> Macros { get; } = [];
            public List<GameSnapshot> PressedAt { get; } = [];
            public List<string> NumbersAndMacros { get; } = [];
            public List<(ushort Species, int Level, int Move, string Name)> Asked { get; } = [];

            public void MoveOn() => index = Math.Min(index + 1, steps.Length - 1);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                Reads++;
                GameSnapshot current = steps[index];
                if (!Holds(current)) MoveOn();
                return Task.FromResult(current);
            }

            public Task<GameSnapshot> RunAsync(CancellationToken ct = default)
            {
                PokemonMetadataService metadata = new(null!);
                foreach (int id in (int[])[Piplup, Starly])
                {
                    metadata.Seed(new PokemonMetadata { Id = id, PokemonName = $"Pokemon {id}", PokeApiName = $"pokemon-{id}" });
                }
                FakeBot bot = new(Task.CompletedTask, Title == "Dp" ? DpptProfile.CreateDp(metadata) : DpptProfile.CreatePt(metadata))
                {
                    ChainBlocks = blocks => blocks.Count == 1 ? [MenuNumber(blocks[0])] : Learner(blocks.Count),
                    Pressed = Press,
                    State = this,
                };
                return DpptLevelUp.RunAsync(bot, Title == "Dp" ? DpptPointerService.Dp : DpptPointerService.Pt, Until,
                    id => new PokemonMoveMetadata { Id = id, Name = $"Move {id}" }, DecideAsync, Stale, Short, NullLogger.Instance, ct);
            }

            private static bool Holds(GameSnapshot s) => s.Screen is GameScreen.BattleExpPrompt or GameScreen.BattleMoveLearnPrompt
                || (s.Screen == GameScreen.Evolution && s.Prompt != 8 && (s.Prompt is 21 or 35 || s.SummaryState == 9 || s.AtTextArrow()));

            private void Press(string macro)
            {
                Macros.Add(macro);
                NumbersAndMacros.Add(macro);
                PressedAt.Add(steps[index]);
                if (Swallowed > 0) Swallowed--;
                else MoveOn();
            }

            private Task<int> DecideAsync(PokemonData learner, PokemonLevelUpMoveMetadata move)
            {
                Asked.Add((learner.Species, move.Level, move.Id, move.Name));
                return Decide?.Invoke() ?? Task.FromResult(Answers.Dequeue());
            }

            private ChainBlockResult MenuNumber(ChainBlockRequest block)
            {
                Assert.Equal(Title == "Dp" ? 0x021C5A08u : 0x021C07DCu, block.Anchor);
                Assert.Equal([0x00, 0x04, 0x1C, 0x19C, Title == "Dp" ? 0x69F : 0x68B], block.Hops);
                int number = BottomScreen.Count > 0 ? BottomScreen.Dequeue() : steps[index].Prompt == 21 ? 14 : 15;
                NumbersAndMacros.Add($"{number}");
                return Ok((byte)number);
            }

            private ChainBlockResult[] Learner(int blocks)
            {
                (int slot, int move) = Offers.Dequeue();
                if (blocks == 2) return [Ok(Party[slot]), Ok(BitConverter.GetBytes((ushort)move))];
                return
                [
                    Ok(BitConverter.GetBytes(1 << slot)),
                    Ok([.. BitConverter.GetBytes(move), 0, 0, 0, 0, .. BitConverter.GetBytes(slot)]),
                    Ok([0, 0, 0, 0, .. BitConverter.GetBytes(Party.Length), .. Party.SelectMany(p => p)]),
                ];
            }

            private static ChainBlockResult Ok(params byte[] bytes) => new(ChainBlockStatus.Ok, 0, bytes);
        }

        private static byte[] Encode(uint pid, ushort species, byte level, ushort[] moves)
        {
            byte[] raw = new byte[0xEC];
            BitConverter.GetBytes(pid).CopyTo(raw, 0x00);
            BitConverter.GetBytes(species).CopyTo(raw, 0x08);
            for (int i = 0; i < moves.Length; i++) BitConverter.GetBytes(moves[i]).CopyTo(raw, 0x28 + 2 * i);
            raw[0x8C] = level;
            ushort checksum = 0;
            for (int i = 0x08; i < 0x88; i += 2) checksum += BitConverter.ToUInt16(raw, i);
            BitConverter.GetBytes(checksum).CopyTo(raw, 0x06);
            Encrypt(raw, 0x08, 0x88, checksum);
            Encrypt(raw, 0x88, 0xEC, pid);
            return raw;
        }

        private static void Encrypt(byte[] raw, int from, int to, uint seed)
        {
            for (int i = from; i < to; i += 2)
            {
                seed = seed * 0x41C64E6D + 0x6073;
                BitConverter.GetBytes((ushort)(BitConverter.ToUInt16(raw, i) ^ (seed >> 16))).CopyTo(raw, i);
            }
        }

        [Fact]
        public async Task TwoLevels_PassesEachStatBoxOnce()
        {
            Game game = new(Script(6), Experience, Gains, Totals, Experience, Gains, Totals, Experience, Script(4), Closing, Field);

            Assert.Equal(Field, await game.RunAsync());

            Assert.Equal(["T.A", "T.A", "T.A", "T.A"], game.Macros);
            Assert.Equal([Gains, Totals, Gains, Totals], game.PressedAt);
        }

        [Fact]
        public async Task OpenSlotInBattle_PressesNothingMore()
        {
            Game game = new(Gains, Totals, Experience, Closing, Field);

            await game.RunAsync();

            Assert.Equal(["T.A", "T.A"], game.Macros);
            Assert.Empty(game.Asked);
        }

        [Fact]
        public async Task Keep_TouchesKeepThenGiveUp()
        {
            Game game = new(ForgetAMove, Experience, GiveUp, Experience, Field) { Answers = new([Keep]) };

            await game.RunAsync();

            Assert.Equal([KeepTouch, GiveUpTouch], game.Macros);
        }

        [Theory]
        [InlineData(0, "NewMoveOne")]
        [InlineData(1, "NewMoveTwo")]
        [InlineData(2, "NewMoveThree")]
        [InlineData(3, "NewMoveFour")]
        public async Task Forget_TouchesForgetThenThePair(int slot, string cell)
        {
            Game game = new(ForgetAMove, Experience, ForgetList, Experience, Field) { Answers = new([slot]) };

            await game.RunAsync();

            Assert.Equal([ForgetTouch, $"W.40;S.{cell};W.20;S.32.172.3"], game.Macros);
        }

        [Fact]
        public async Task TwoLearners_AreAskedInTurn()
        {
            Game game = new(Gains, Totals, ForgetAMove, Experience, GiveUp, Experience, Gains, Totals, ForgetAMove, Experience, ForgetList, Experience, Field)
            {
                Offers = new([(0, 145), (1, 98)]),
                Answers = new([Keep, 0]),
            };

            await game.RunAsync();

            Assert.Equal([(Piplup, 8, 145, "Move 145"), (Starly, 5, 98, "Move 98")], game.Asked);
            Assert.Equal(["T.A", "T.A", KeepTouch, GiveUpTouch, "T.A", "T.A", ForgetTouch, PairOverSlot0], game.Macros);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Buttons_NoTouchUntilTheBottomScreenReads(string title)
        {
            Game game = new(ForgetAMove, Experience, GiveUp, Field) { Title = title, Answers = new([Keep]), BottomScreen = new([11, 11, 14, 0, 15]) };

            await game.RunAsync();

            Assert.Equal(["11", "11", "14", KeepTouch, "0", "15", GiveUpTouch], game.NumbersAndMacros);
        }

        [Fact]
        public async Task Question_NothingPressedWhileOpen()
        {
            TaskCompletionSource<int> answer = new();
            Game game = new(ForgetAMove, Experience, GiveUp, Field) { Stale = 5 * Short, Decide = () => answer.Task };

            Task<GameSnapshot> run = game.RunAsync();
            int reads = game.Reads;
            await Task.Delay(8 * Short);

            Assert.False(run.IsCompleted);
            Assert.Equal(reads, game.Reads);
            Assert.Empty(game.Macros);

            answer.SetResult(Keep);
            await run;
            Assert.Equal([KeepTouch, GiveUpTouch], game.Macros);
        }

        [Fact]
        public async Task Question_CancelEndsIt()
        {
            using CancellationTokenSource stop = new();
            Game game = new(ForgetAMove, Field) { Decide = () => new TaskCompletionSource<int>().Task };

            Task<GameSnapshot> run = game.RunAsync(stop.Token);
            stop.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
            Assert.Empty(game.Macros);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Question_ScreenChangedWhileOpen_SendsNothing(bool evolution)
        {
            Game game = null!;
            game = new(evolution ? Evolution(21) : ForgetAMove, evolution ? Evolution(22) : Experience, Closing, Field)
            {
                Decide = () =>
                {
                    game.MoveOn();
                    return Task.FromResult(1);
                },
            };

            Assert.Equal(Field, await game.RunAsync());

            Assert.Empty(game.Macros);
            Assert.Single(game.Asked);
        }

        [Fact]
        public async Task DroppedPress_IsSentOnceMore()
        {
            Game game = new(Gains, Totals, Field) { Swallowed = 1 };

            await game.RunAsync();

            Assert.Equal([Gains, Gains, Totals], game.PressedAt);
        }

        [Fact]
        public async Task TakenPressThatLeavesLate_IsNotSentAgain()
        {
            Game game = new([Arrow(12), .. Enumerable.Repeat(Evolution(12, printer: 0), 10), Evolution(13), Closing, Field]);

            await game.RunAsync();

            Assert.Equal([Arrow(12)], game.PressedAt);
        }

        [Fact]
        public async Task Pair_IsSentOnce()
        {
            Game game = new(ForgetAMove, Experience, ForgetList) { Answers = new([0]), Stale = 5 * Short };

            GameStateTimeoutException thrown = await Assert.ThrowsAsync<GameStateTimeoutException>(() => game.RunAsync());

            Assert.Equal(ForgetList, thrown.Last);
            Assert.Equal([ForgetTouch, PairOverSlot0], game.Macros);
        }

        [Fact]
        public async Task Evolution_OpenSlot_PassesItsMessages()
        {
            Game game = new(Closing, Arrow(3), Evolution(8), Arrow(12), Arrow(37), Evolution(40), Closing, Field);

            await game.RunAsync();

            Assert.Equal([Arrow(3), Arrow(12), Arrow(37)], game.PressedAt);
            Assert.Equal(["T.A", "T.A", "T.A"], game.Macros);
            Assert.Empty(game.Asked);
        }

        [Fact]
        public async Task Evolution_Declined_IsBThenA()
        {
            Game game = new(Arrow(15), Arrow(17), Evolution(21), Evolution(35), Arrow(36), Closing, Field) { Offers = new([(1, 98)]), Answers = new([Keep]) };

            await game.RunAsync();

            Assert.Equal(["T.A", "T.A", "T.B", "T.A", "T.A"], game.Macros);
            Assert.Equal([(Starly, 5, 98, "Move 98")], game.Asked);
        }

        [Fact]
        public async Task Evolution_Replaced_MovesDownToTheSlot()
        {
            GameSnapshot[] prompts = [Evolution(21), List(0), List(1), List(2), Arrow(26), Arrow(28), Arrow(30), Arrow(37)];
            Game game = new([.. prompts, Closing, Field]) { Answers = new([2]) };

            await game.RunAsync();

            Assert.Equal(["T.A", "T.Down", "T.Down", "T.A", "T.A", "T.A", "T.A", "T.A"], game.Macros);
            Assert.Equal(prompts, game.PressedAt);
        }

        [Fact]
        public async Task Evolution_NoPressWhileTheMessagePrintsNorInTheAnimation()
        {
            Game game = new(Evolution(3), Evolution(3, printer: 0), Arrow(3), Evolution(8), Arrow(8), Evolution(12, printer: 0), Arrow(12), Closing, Field);

            await game.RunAsync();

            Assert.Equal([Arrow(3), Arrow(12)], game.PressedAt);
        }

        [Fact]
        public async Task Evolution_ListLoading_GarbageCursorIsNotUsed()
        {
            Game game = new(Evolution(21), Evolution(22), List(252, summaryState: 3), List(0), Closing, Field) { Answers = new([0]) };

            await game.RunAsync();

            Assert.Equal([Evolution(21), List(0)], game.PressedAt);
            Assert.Equal(["T.A", "T.A"], game.Macros);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(231)]
        [InlineData(5)]
        public async Task Until_EndsAtTheMenuAndAtTheCallersScripts(int? script)
        {
            GameSnapshot end = script is { } file ? Script(file) : Menu;
            Game game = new(Script(6), Gains, Totals, Experience, end) { Until = s => s == end };

            Assert.Equal(end, await game.RunAsync());

            Assert.Equal(["T.A", "T.A"], game.Macros);
        }

        [Fact]
        public async Task StuckScreen_ThrowsNamingIt()
        {
            Game game = new(ForgetList) { Stale = Short };

            GameStateTimeoutException thrown = await Assert.ThrowsAsync<GameStateTimeoutException>(() => game.RunAsync());

            Assert.Equal(ForgetList, thrown.Last);
            Assert.Empty(game.Macros);
        }
    }
}
