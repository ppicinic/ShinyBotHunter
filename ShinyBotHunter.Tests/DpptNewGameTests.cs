using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tests
{
    /// <summary>
    /// The new game on Platinum against a small model of the intro and the keyboard: the model answers the three chain
    /// blocks DpptNewGame reads (the intro work, the list cursor, the name screen) and changes them on each press, as the
    /// game does (research doc, "Making the save (T7a)").
    /// </summary>
    [Collection("macro-registry")]
    public class DpptNewGameTests
    {
        private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(30);
        private static readonly TimeSpan Stale = TimeSpan.FromMilliseconds(200);

        public DpptNewGameTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private static string Macro(string name) => MacroRegistry.Instance.GetMacro(GameFlavor.Pt, name);

        private static ushort Code(char c) => c switch
        {
            >= 'A' and <= 'Z' => (ushort)(0x12B + c - 'A'),
            >= 'a' and <= 'z' => (ushort)(0x145 + c - 'a'),
            _ => (ushort)(0x121 + c - '0'),
        };

        // The intro and the keyboard. Pages: 0 UPPER, 1 lower, 2 Others; rows 1 to 3 hold the letters, row 5 the digits,
        // other cells a space. Every press string is logged, and each keyboard's presses apart. Drop makes the game ignore
        // a press, Land puts the cursor elsewhere, AddLetters says what one A adds.
        private sealed class Game : IGameStateReader
        {
            public uint State = 2, Waiting, Gender, Keyboard;
            public int List, X, Y = 1, Page, Length, ReadsBeforeWaiting;
            public ushort[] Name = new ushort[7];
            public bool Field;
            public uint IntroToGenderEnd = 67;
            public List<string> Sent = new();
            public Dictionary<uint, List<string>> Keys = new() { [77] = new(), [93] = new() };
            public Dictionary<uint, ushort[]> Typed = new();
            public List<uint> WaitingAtA = new();
            public Func<string, bool> Drop = _ => false;
            public Func<string, int, int, (int X, int Y)?> Land = (_, _, _) => null;
            public Func<ushort, ushort[]> AddLetters = c => [c];

            public ushort Key(int x, int y)
            {
                if (Page == 2) return 0x1E0;
                string row = y switch { 1 => "ABCDEFGHIJ", 2 => "KLMNOPQRST", 3 => "UVWXYZ", 5 => "0123456789", _ => "" };
                if (x >= row.Length) return 0x1DE;
                return Code(Page == 1 ? char.ToLowerInvariant(row[x]) : row[x]);
            }

            public void Press(string macro)
            {
                Sent.Add(macro);
                if (macro == Macro("NewGameIntroToGender")) { State = IntroToGenderEnd; return; }
                // The yes/no state comes first; the menu waits (+0x2C = 1) only from the second read on.
                if (macro == Macro("NewGameQuestion")) { State++; Waiting = 0; ReadsBeforeWaiting = 2; List = 0; return; }
                if (macro == Macro("NewGameGenderToName")) { Open(77); return; }
                if (macro == Macro("NewGameNameToRival")) { State = 90; Waiting = 1; List = 0; return; }
                if (macro == Macro("NewGameRivalToBedroom")) { Field = true; return; }
                string key = macro[(macro.LastIndexOf(';') + 1)..];
                if (State is 77 or 93) Keys[State].Add(key);
                if (Drop(key)) return;
                switch (key, State)
                {
                    case ("H.Right.4", 67): Gender = 1; return;
                    case ("H.A.4", 67): State = 72; return;
                    case ("H.A.4", 73 or 80 or 96): WaitingAtA.Add(Waiting); State = State == 73 ? 75u : State + 1; Waiting = 0; return;
                    case ("H.A.4", 90): Waiting = 0; Open(93); return;
                }
                switch (key)
                {
                    case "H.Start.4": (X, Y) = (12, 0); break;
                    case "H.Select.4": Page = (Page + 1) % 3; break;
                    case "H.A.4" when (X, Y) == (12, 0): Typed[State] = Name[..Length]; State = State == 77 ? 79u : 95u; break;
                    case "H.A.4":
                        foreach (ushort c in AddLetters(Key(X, Y))) Name[Length++] = c;
                        if (Length == 7) (X, Y) = (12, 0);
                        break;
                    default:
                        (int dx, int dy) = key switch { "H.Right.4" => (1, 0), "H.Left.4" => (-1, 0), "H.Down.4" => (0, 1), _ => (0, -1) };
                        (X, Y) = Land(key, X, Y) ?? ((X + dx + 13) % 13, (Y + dy + 6) % 6);
                        break;
                }
            }

            private void Open(uint keyboard)
            {
                State = Keyboard = keyboard;
                (X, Y, Page, Length) = (0, 1, 0, 0);
                Name = new ushort[7];
            }

            public ChainBlockResult[] Read(IReadOnlyList<ChainBlockRequest> blocks)
            {
                if (ReadsBeforeWaiting > 0 && --ReadsBeforeWaiting == 0) Waiting = 1;
                var work = new byte[blocks[0].Length];
                BitConverter.GetBytes(State).CopyTo(work, 0x0C);
                BitConverter.GetBytes(Waiting).CopyTo(work, 0x2C);
                BitConverter.GetBytes(Gender).CopyTo(work, 0x84);
                var keyboard = new byte[blocks[2].Length];
                BitConverter.GetBytes(X).CopyTo(keyboard, 0);
                BitConverter.GetBytes(Y).CopyTo(keyboard, 4);
                for (int i = 0; i < 65; i++) BitConverter.GetBytes(Key(i % 13, i / 13 + 1)).CopyTo(keyboard, 0x38 + 2 * i);
                for (int i = 0; i < 7; i++) BitConverter.GetBytes(Name[i]).CopyTo(keyboard, 0xBC + 2 * i);
                BitConverter.GetBytes((ushort)Length).CopyTo(keyboard, 0x13C);
                return
                [
                    new(Field ? ChainBlockStatus.NullPointer : ChainBlockStatus.Ok, 0, work),
                    new(ChainBlockStatus.Ok, 0, BitConverter.GetBytes((ushort)List)),
                    new(ChainBlockStatus.Ok, 0, keyboard),
                ];
            }

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(Field
                ? new GameSnapshot(GameScreen.FieldFree, null, null, null, null, Tile: (415, 4, 6))
                : new GameSnapshot(GameScreen.Transitioning, null, null, null, null));
        }

        private static (DpptNewGame NewGame, Game Game) Make(DpptPointerService? table = null)
        {
            var game = new Game();
            var bot = new FakeBot(Task.CompletedTask, DpptProfile.CreatePt(new PokemonMetadataService(null!)))
            {
                ChainBlocks = game.Read,
                Pressed = game.Press,
                State = game,
            };
            return (new DpptNewGame(bot, table ?? DpptPointerService.Pt, Window, Stale, NullLogger<DpptNewGame>.Instance), game);
        }

        private static Task Play(DpptNewGame newGame, string trainer = "A", bool girl = false, string rival = "K")
            => newGame.PlayToBedroomAsync(trainer, girl, rival, CancellationToken.None);

        [Fact]
        public async Task TypeName_MixedCaseAndDigit_BufferAndLengthMatch()
        {
            var (newGame, game) = Make();

            await Play(newGame, trainer: "Ab7");

            Assert.Equal(new ushort[] { 0x12B, 0x146, 0x128 }, game.Typed[77]);
            Assert.Equal(new ushort[] { 0x135 }, game.Typed[93]);
            Assert.Single(game.Keys[77], k => k == "H.Select.4");
            Assert.True(game.Field);
        }

        [Fact]
        public async Task TypeName_FirstPressIsStartAfterTheKeyboardsWait_AndAfterSelectTheSlidesWait()
        {
            var (newGame, game) = Make();

            await Play(newGame, trainer: "ab");

            int open = game.Sent.IndexOf(Macro("NewGameGenderToName"));
            Assert.Equal(new[] { "W.59;H.Start.4", "H.Select.4", "W.29;H.Down.4" }, game.Sent.Skip(open + 1).Take(3));
        }

        [Fact]
        public async Task TypeName_TheSameKeyAgain_WaitsForItsRelease()
        {
            var (newGame, game) = Make();

            await Play(newGame, trainer: "AJ");

            // After A, nine Rights to J: the first right away, the other eight after the release wait.
            int a = game.Sent.IndexOf("H.A.4", game.Sent.IndexOf("W.59;H.Start.4"));
            Assert.Equal(new[] { "H.Right.4" }.Concat(Enumerable.Repeat("W.7;H.Right.4", 8)).Append("H.A.4"), game.Sent.Skip(a + 1).Take(10));
        }

        [Fact]
        public async Task TypeName_OnDiamond_AnotherKeyAfterAWaitsForTheKeyboard()
        {
            var (newGame, game) = Make(DpptPointerService.Dp);

            await Play(newGame, trainer: "AJ");

            // Diamond's keyboard drops another key for 16 frames after an A: the first Right waits 21; the same key and
            // A again keep their own waits.
            int a = game.Sent.IndexOf("H.A.4", game.Sent.IndexOf("W.59;H.Start.4"));
            Assert.Equal(new[] { "W.21;H.Right.4" }.Concat(Enumerable.Repeat("W.7;H.Right.4", 8)).Append("H.A.4").Append("W.21;H.Start.4"),
                game.Sent.Skip(a + 1).Take(11));
        }

        // A doubled letter: Diamond's keyboard drops an A for 15 frames after an A, so the second waits 21 as another key does;
        // Platinum's takes it after the same key's release wait.
        [Theory]
        [InlineData(false, "W.21;H.A.4")]
        [InlineData(true, "W.7;H.A.4")]
        public async Task TypeName_ADoubledLetter_WaitsForTheKeyboard(bool platinum, string second)
        {
            var (newGame, game) = Make(platinum ? DpptPointerService.Pt : DpptPointerService.Dp);

            await Play(newGame, trainer: "AA");

            int a = game.Sent.IndexOf("H.A.4", game.Sent.IndexOf("W.59;H.Start.4"));
            Assert.Equal(second, game.Sent[a + 1]);
            Assert.Equal(new ushort[] { 0x12B, 0x12B }, game.Typed[77]);
        }

        [Fact]
        public async Task TypeName_NeverWraps()
        {
            var (newGame, game) = Make();

            await Play(newGame, trainer: "AJ", rival: "A0");

            // Start, Down to (12, 1), twelve Lefts to A; then A to J is nine Rights, and A to 0 four Downs.
            Assert.Equal(new[] { "H.Start.4", "H.Down.4" }.Concat(Enumerable.Repeat("H.Left.4", 12)).Append("H.A.4")
                .Concat(Enumerable.Repeat("H.Right.4", 9)).Append("H.A.4"), game.Keys[77].Take(25));
            Assert.Equal(Enumerable.Repeat("H.Down.4", 4).Append("H.A.4"), game.Keys[93].Skip(15).Take(5));
        }

        [Fact]
        public async Task TypeName_DroppedPress_IsSentOnceMore()
        {
            var (newGame, game) = Make();
            bool dropped = false;
            game.Drop = key => key == "H.Right.4" && !dropped && (dropped = true);

            await Play(newGame, trainer: "AJ");

            Assert.Equal(10, game.Keys[77].Count(k => k == "H.Right.4"));
            Assert.Equal(new ushort[] { 0x12B, 0x134 }, game.Typed[77]);
        }

        [Fact]
        public async Task TypeName_CursorLandsElsewhere_ReplansFromTheBytes()
        {
            var (newGame, game) = Make();
            // The second Down (from row 1) lands two rows down: taken, so never sent again; the rest is planned from row 3.
            bool landed = false;
            game.Land = (key, x, y) => key == "H.Down.4" && y == 1 && !landed && (landed = true) ? (x, 3) : null;

            await Play(newGame, trainer: "0");

            // From OK (12, 0) to 0 (0, 5): Down to row 1, the Down that lands on row 3, two Downs, twelve Lefts.
            Assert.Equal(4, game.Keys[77].Count(k => k == "H.Down.4"));
            Assert.Equal(12, game.Keys[77].Count(k => k == "H.Left.4"));
            Assert.Equal(new ushort[] { 0x121 }, game.Typed[77]);
        }

        [Fact]
        public async Task TypeName_DoubledLetter_Stops()
        {
            var (newGame, game) = Make();
            game.AddLetters = c => [c, c];

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => Play(newGame));

            Assert.Contains("A on 'A' should make the name 1 letters ending in 012B", stop.Message);
            Assert.Contains("length 2 name [012B 012B", stop.Message);
            Assert.Single(game.Keys[77], k => k == "H.A.4");
        }

        [Fact]
        public async Task TypeName_WrongLetter_Stops()
        {
            var (newGame, game) = Make();
            game.AddLetters = _ => [0x12C];

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => Play(newGame));

            Assert.Contains("ending in 012B", stop.Message);
            Assert.Contains("length 1 name [012C", stop.Message);
        }

        [Fact]
        public async Task TypeName_SevenLetters_OkComesByItself_ShorterNames_PressStart()
        {
            var (newGame, game) = Make();

            await Play(newGame, trainer: "AAAAAAA", rival: "A");

            Assert.Equal(new[] { "H.A.4", "H.A.4" }, game.Keys[77].TakeLast(2));
            Assert.Single(game.Keys[77], k => k == "H.Start.4");
            Assert.Equal(new[] { "H.A.4", "H.Start.4", "H.A.4" }, game.Keys[93].TakeLast(3));
            Assert.Equal(7, game.Typed[77].Length);
        }

        [Fact]
        public async Task Gender_Girl_RightUntilTheByteIsOne_ThenA()
        {
            var (newGame, game) = Make();

            await Play(newGame, girl: true);

            Assert.Equal(new[] { "H.Right.4", "H.A.4" }, game.Sent.Skip(1).Take(2));
            Assert.Equal(1u, game.Gender);
        }

        [Fact]
        public async Task Gender_Boy_OnlyA()
        {
            var (newGame, game) = Make();

            await Play(newGame);

            Assert.Equal("H.A.4", game.Sent[1]);
            Assert.Equal(0u, game.Gender);
        }

        [Fact]
        public async Task YesNo_AOnlyOnceTheMenuWaits()
        {
            var (newGame, game) = Make();

            await Play(newGame);

            // One A per yes/no (73, 80, 96), each sent once the menu read waiting: none while it read 0.
            Assert.Equal(new uint[] { 1, 1, 1 }, game.WaitingAtA);
        }

        [Fact]
        public async Task YesNo_NotOnYes_StopsWithNoPress()
        {
            var game = new Game();
            var bot = new FakeBot(Task.CompletedTask, DpptProfile.CreatePt(new PokemonMetadataService(null!)))
            {
                ChainBlocks = game.Read,
                Pressed = m => { game.Press(m); if (m == Macro("NewGameQuestion")) game.List = 1; },
                State = game,
            };

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => Play(new DpptNewGame(bot, DpptPointerService.Pt, Window, Stale, NullLogger<DpptNewGame>.Instance)));

            Assert.Contains("the yes/no at intro state 73 is not on YES; nothing was pressed", stop.Message);
            Assert.Equal(73u, game.State);
        }

        [Fact]
        public async Task RivalList_AOnNewName_ThenTheRivalsKeyboard()
        {
            var (newGame, game) = Make();

            await Play(newGame, rival: "K");

            int list = game.Sent.IndexOf(Macro("NewGameNameToRival"));
            Assert.Equal("H.A.4", game.Sent[list + 1]);
            Assert.Equal(new ushort[] { 0x135 }, game.Typed[93]);
        }

        [Fact]
        public async Task PlayToBedroom_SendsThePtMacrosInOrder()
        {
            var (newGame, game) = Make();
            var names = new[] { "NewGameIntroToGender", "NewGameQuestion", "NewGameGenderToName", "NewGameNameToRival", "NewGameRivalToBedroom" };

            await Play(newGame);

            Assert.Equal(new[] { "NewGameIntroToGender", "NewGameQuestion", "NewGameGenderToName", "NewGameQuestion",
                "NewGameNameToRival", "NewGameQuestion", "NewGameRivalToBedroom" },
                game.Sent.SelectMany(m => names.Where(n => Macro(n) == m)));
        }

        [Fact]
        public async Task MacroEndsElsewhere_StopsNamingTheState()
        {
            var (newGame, game) = Make();
            game.IntroToGenderEnd = 60;

            var stop = await Assert.ThrowsAsync<InvalidOperationException>(() => Play(newGame));

            Assert.Contains("waited for the boy or girl choice after NewGameIntroToGender", stop.Message);
            Assert.Contains("state 60", stop.Message);
            Assert.Single(game.Sent);
        }
    }
}
