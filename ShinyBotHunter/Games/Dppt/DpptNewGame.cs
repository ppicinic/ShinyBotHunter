using System.Diagnostics;
using ShinyBotHunter.Bot;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Util;

namespace ShinyBotHunter.Games.Dppt
{
    /// <summary>
    /// A new game from Rowan's first box to free to move in the bedroom (FR-8). The text is fixed macros; state is read
    /// only for what the entry sets (the gender, both names and their yes/no answers) and for the check after each macro.
    /// Every press is gated on the byte it writes (research doc, "Making the save (T7a)" and "Making the save on Diamond
    /// and Pearl (T7b)").
    /// </summary>
    public sealed class DpptNewGame
    {
        // The intro work W = [[Anchor] + 0x1C] (pokeplatinum's RowanIntro): +0x0C state, +0x2C 1 while a yes/no or the
        // rival list waits, +0x40 the list menu (its cursor, u16, at +0x2E), +0x84 gender (0 boy, 1 girl).
        private const int IntroWork = 0x1C;
        private const int StateOffset = 0x0C;
        private const int WaitingOffset = 0x2C;
        private const int ListMenuOffset = 0x40;
        private const int ListCursorOffset = 0x2E;
        private const int GenderOffset = 0x84;

        // The intro's states (RowanIntro's RI_STATE_ values, seen on the emulator).
        private const uint FirstBox = 2;
        private const uint GenderChoice = 67;
        private const uint GenderYesNo = 73;
        private const uint NameKeyboard = 77;
        private const uint NameYesNo = 80;
        private const uint RivalList = 90;
        private const uint RivalKeyboard = 93;
        private const uint RivalYesNo = 96;

        // The name screen P = [NameScreen], read from its +0x1C: cursor column and row (u32), the page's keys (rows 1 to 5,
        // 13 u16 each, at +0x54), the name (u16 each, at +0xD8), its length (u16, at +0x158).
        private const int KeyboardFrom = 0x1C;
        private const int CursorXAt = 0x1C - KeyboardFrom;
        private const int CursorYAt = 0x20 - KeyboardFrom;
        private const int KeysAt = 0x54 - KeyboardFrom;
        private const int NameAt = 0xD8 - KeyboardFrom;
        private const int LengthAt = 0x158 - KeyboardFrom;
        private const int Columns = 13;
        private const int Keys = 5 * Columns;
        // OK is row 0's last column; the game puts the cursor there by itself once the seventh letter is in.
        private const int OkColumn = 12;
        private const int MaxLetters = 7;
        // A letter that needs more cursor presses than the grid can need is a stop.
        private const int PressesPerLetter = 34;

        // The yes/no and the rival list: YES and "New name" are the first entry.
        private const int FirstEntry = 0;

        // Free to move in the bedroom.
        private const int Bedroom = 415;

        // A press whose byte has not changed within DropWindow was dropped and is sent once more (rule 16): the slowest
        // byte is A on OK's, the intro state 80 frames after the press. Every wait runs out after Stale of nothing new
        // (research doc, "Making the save (T7a)").
        private static readonly TimeSpan DropWindow = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);

        // The macros, under Macro/Configs/Pt and Macro/Configs/DP.
        private const string IntroToGender = "NewGameIntroToGender";
        private const string Question = "NewGameQuestion";
        private const string GenderToName = "NewGameGenderToName";
        private const string NameToRival = "NewGameNameToRival";
        private const string RivalToBedroom = "NewGameRivalToBedroom";

        private const string A = "H.A.4";
        private const string Right = "H.Right.4";
        private const string Left = "H.Left.4";
        private const string Up = "H.Up.4";
        private const string Down = "H.Down.4";
        private const string Select = "H.Select.4";
        private const string Start = "H.Start.4";

        // The keyboard takes no press for up to 54 frames after it is seen empty, none for 24 frames after a Select while
        // the keys slide in, and the same key again only after 2 frames released; these waits, + 5, go in front of the
        // next press so it is not dropped.
        private const string Opened = "W.59;";
        private const string AfterSelect = "W.29;";
        private const string SameKey = "W.7;";

        private readonly IBot bot;
        private readonly ChainBlockRequest[] blocks;
        // Diamond and Pearl's keyboard also drops another key for 16 frames after an A, and A itself (a doubled letter) for
        // 15; Platinum's takes them at once.
        private readonly string afterA;
        private readonly TimeSpan dropWindow;
        private readonly TimeSpan stale;

        public DpptNewGame(IBot bot, DpptPointerService addresses) : this(bot, addresses, DropWindow, Stale) { }

        internal DpptNewGame(IBot bot, DpptPointerService addresses, TimeSpan dropWindow, TimeSpan stale)
        {
            this.bot = bot;
            this.dropWindow = dropWindow;
            this.stale = stale;
            afterA = addresses.NameScreenIgnoresAfterA == 0 ? "" : $"W.{addresses.NameScreenIgnoresAfterA + 5};";
            blocks =
            [
                new(addresses.Anchor, [IntroWork, 0], GenderOffset + 4),
                new(addresses.Anchor, [IntroWork, ListMenuOffset, ListCursorOffset], 2),
                new(addresses.NameScreen, [KeyboardFrom], LengthAt + 2),
            ];
        }

        /// <summary>From Rowan's first box to free to move in the bedroom; every stop names the bytes it saw.</summary>
        public async Task PlayToBedroomAsync(string trainerName, bool girl, string rivalName, CancellationToken ct)
        {
            Stopwatch since = Stopwatch.StartNew();
            await UntilAsync("Rowan's first box", x => x.State == FirstBox, ct);
            Intro s = await MacroAsync(IntroToGender, "the boy or girl choice", x => x.State == GenderChoice, ct);
            if (girl)
            {
                s = await PressAsync(Right, "Right at the boy or girl choice", s, x => x.Gender != s.Gender, ct);
                if (s.Gender != 1) throw Stop($"Right at the boy or girl choice left the gender at {s.Gender}", s);
            }
            await PressAsync(A, "A at the boy or girl choice", s, x => x.State != GenderChoice, ct);
            await YesAsync(GenderYesNo, ct);
            await MacroAsync(GenderToName, "the trainer's keyboard", x => Empty(x, NameKeyboard), ct);
            await TypeAsync(trainerName, NameKeyboard, ct);
            await YesAsync(NameYesNo, ct);
            s = await MacroAsync(NameToRival, "the rival list on New name", x => x.State == RivalList && x.Waiting == 1, ct);
            if (s.ListCursor != FirstEntry) throw Stop("the rival list is not on New name; nothing was pressed", s);
            await PressAsync(A, "A on New name", s, x => x.State != RivalList, ct);
            await UntilAsync("the rival's keyboard", x => Empty(x, RivalKeyboard), ct);
            await TypeAsync(rivalName, RivalKeyboard, ct);
            await YesAsync(RivalYesNo, ct);

            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, RivalToBedroom));
            await bot.WaitForMacroAsync(ct);
            try
            {
                await GameStateWait.UntilAsync(bot.State, $"free to move in the bedroom (map {Bedroom})",
                    x => x.Screen == GameScreen.FieldFree && x.Tile?.Map == Bedroom, stale, ct);
            }
            catch (GameStateTimeoutException timeout)
            {
                throw new InvalidOperationException(
                    $"{bot.GameFileName}: {RivalToBedroom} ran; waited for free to move in the bedroom (map {Bedroom}); " +
                    $"the game stayed {timeout.Last}.", timeout);
            }
            Console.WriteLine($"[NewGame] {bot.GameFileName}: free to move in the bedroom {since.Elapsed.TotalSeconds:F1} s after Rowan's first box.");
        }

        // The question before a yes/no is a macro (the page waits for a press, and B on the yes/no answers No, so the macro
        // presses once the page has printed and never during it); then A on YES.
        private async Task YesAsync(uint yesNo, CancellationToken ct)
        {
            Intro s = await MacroAsync(Question, $"the yes/no at intro state {yesNo}", x => x.State == yesNo && x.Waiting == 1, ct);
            if (s.ListCursor != FirstEntry) throw Stop($"the yes/no at intro state {yesNo} is not on YES; nothing was pressed", s);
            await PressAsync(A, $"A on YES at intro state {yesNo}", s, x => x.State != yesNo, ct);
        }

        // Types a name of 1 to 7 letters (A to Z, a to z, 0 to 9), then OK, until the intro leaves the keyboard. The
        // keyboard's first press only shows the cursor, except Start, which also puts it on OK: so the first press is Start.
        private async Task TypeAsync(string name, uint keyboard, CancellationToken ct)
        {
            Intro s = await ReadAsync(ct);
            string last = Start;
            async Task<Intro> Key(string key, string what, Func<Intro, bool> taken)
            {
                string wait = last == Select ? AfterSelect : last == A && afterA != "" ? afterA : last == key ? SameKey : "";
                last = key;
                return await PressAsync(wait + key, what, s, taken, ct);
            }

            (int x0, int y0) = (s.Keyboard!.X, s.Keyboard.Y);
            s = await PressAsync(Opened + Start, "Start on the new keyboard", s, x => (x.Keyboard!.X, x.Keyboard.Y) != (x0, y0), ct);
            if (!OnOk(s.Keyboard!)) throw Stop("Start on the new keyboard did not put the cursor on OK", s);
            for (int n = 0; n < name.Length; n++)
            {
                ushort code = Code(name[n]);
                for (int selects = 0; Array.IndexOf(s.Keyboard!.Keys, code) < 0; selects++)
                {
                    if (selects == 2) throw Stop($"no page of the keyboard shows '{name[n]}'", s);
                    ushort first = s.Keyboard.Keys[0];
                    s = await Key(Select, $"Select for '{name[n]}'", x => x.Keyboard!.Keys[0] != first);
                }

                // Row first, then column, one step at a time toward the key: never through a wrap, since a wrap through
                // row 0 moves the column. A press that lands elsewhere is taken; the next is planned from where it landed.
                int index = Array.IndexOf(s.Keyboard!.Keys, code);
                (int column, int row) = (index % Columns, index / Columns + 1);
                for (int moves = 0; (s.Keyboard!.X, s.Keyboard.Y) != (column, row); moves++)
                {
                    if (moves == PressesPerLetter) throw Stop($"the cursor did not reach '{name[n]}' at ({column}, {row}) in {moves} presses", s);
                    (int x, int y) = (s.Keyboard.X, s.Keyboard.Y);
                    string key = y < row ? Down : y > row ? Up : x < column ? Right : Left;
                    s = await Key(key, $"{key} toward '{name[n]}' from ({x}, {y})", k => (k.Keyboard!.X, k.Keyboard.Y) != (x, y));
                }

                // A doubled or a wrong letter is a stop, never undone or sent again.
                s = await Key(A, $"A on '{name[n]}'", k => k.Keyboard!.Length != n);
                if (s.Keyboard!.Length != n + 1 || s.Keyboard.Name[n] != code)
                    throw Stop($"A on '{name[n]}' should make the name {n + 1} letters ending in {code:X4}", s);
            }

            // With the seventh letter in, the game puts the cursor on OK by itself (16 frames later); otherwise Start does.
            if (name.Length == MaxLetters)
            {
                s = await UntilAsync("the cursor on OK after the seventh letter", x => OnOk(x.Keyboard!), ct);
            }
            else
            {
                (int x1, int y1) = (s.Keyboard!.X, s.Keyboard.Y);
                s = await Key(Start, "Start", x => (x.Keyboard!.X, x.Keyboard.Y) != (x1, y1));
                if (!OnOk(s.Keyboard!)) throw Stop("Start did not put the cursor on OK", s);
            }
            await Key(A, $"A on OK for '{name}'", x => x.State != keyboard);
        }

        private static bool OnOk(Keyboard k) => (k.X, k.Y) == (OkColumn, 0);

        // The keyboard set up: the name empty, the cursor on A and the UPPER page loaded. The rival's work reads all zero for
        // its first frames, cursor (0, 0) included.
        private static bool Empty(Intro x, uint keyboard)
            => x.State == keyboard && x.Keyboard is { Length: 0, X: 0, Y: 1 } k && k.Keys[0] == Code('A');

        // Runs a macro, then waits for its end state; a macro that ends elsewhere is a stop naming the bytes.
        private async Task<Intro> MacroAsync(string macro, string what, Func<Intro, bool> end, CancellationToken ct)
        {
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, macro));
            await bot.WaitForMacroAsync(ct);
            return await UntilAsync($"{what} after {macro}", end, ct);
        }

        // These two are not GameStateWait and RsBattleEvent.PressConfirmedAsync: the intro's bytes are not a GameSnapshot, and
        // the intro stays out of DpptStateReader, since nothing but this class reads it.
        // Sends one press and waits for the byte it writes (taken). Unchanged after the drop window, the press was dropped
        // and is sent once more; unchanged after that, it is a stop.
        private async Task<Intro> PressAsync(string press, string what, Intro at, Func<Intro, bool> taken, CancellationToken ct)
        {
            for (int sent = 1; ; sent++)
            {
                bot.RunMacroString(press);
                await bot.WaitForMacroAsync(ct);
                Stopwatch since = Stopwatch.StartNew();
                Intro now = await ReadAsync(ct);
                while (!taken(now) && since.Elapsed < dropWindow)
                {
                    await Task.Delay(Constant.PollIntervalMs, ct);
                    now = await ReadAsync(ct);
                }
                if (taken(now)) return now;
                if (sent == 2) throw Stop($"{what} was sent twice and its byte did not change", now);
                Console.WriteLine($"[NewGame] {bot.GameFileName}: {what}: no change within {dropWindow.TotalMilliseconds:F0} ms ({at}); dropped, sent again.");
            }
        }

        // Polls until done; throws once the bytes have stood still for the stale time.
        private async Task<Intro> UntilAsync(string what, Func<Intro, bool> done, CancellationToken ct)
        {
            Intro last = await ReadAsync(ct);
            Stopwatch unchanged = Stopwatch.StartNew();
            while (!done(last))
            {
                if (unchanged.Elapsed >= stale) throw Stop($"waited for {what}", last);
                await Task.Delay(Constant.PollIntervalMs, ct);
                Intro next = await ReadAsync(ct);
                if (next.ToString() != last.ToString()) unchanged.Restart();
                last = next;
            }
            return last;
        }

        private async Task<Intro> ReadAsync(CancellationToken ct)
        {
            ChainBlockResult[] r = await bot.ReadChainBlocksAsync(blocks, ct: ct);
            byte[] w = r[0].Bytes;
            bool intro = r[0].Status == ChainBlockStatus.Ok;
            Keyboard? keyboard = null;
            if (r[2].Status == ChainBlockStatus.Ok)
            {
                byte[] k = r[2].Bytes;
                keyboard = new(
                    BitConverter.ToInt32(k, CursorXAt),
                    BitConverter.ToInt32(k, CursorYAt),
                    BitConverter.ToUInt16(k, LengthAt),
                    Enumerable.Range(0, MaxLetters).Select(i => BitConverter.ToUInt16(k, NameAt + 2 * i)).ToArray(),
                    Enumerable.Range(0, Keys).Select(i => BitConverter.ToUInt16(k, KeysAt + 2 * i)).ToArray());
            }
            return new Intro(
                intro ? BitConverter.ToUInt32(w, StateOffset) : null,
                intro ? BitConverter.ToUInt32(w, WaitingOffset) : null,
                intro ? BitConverter.ToUInt32(w, GenderOffset) : null,
                r[1].Status == ChainBlockStatus.Ok ? BitConverter.ToUInt16(r[1].Bytes, 0) : null,
                keyboard);
        }

        private InvalidOperationException Stop(string what, Intro seen) => new($"{bot.GameFileName}: {what}; the intro read {seen}.");

        private static ushort Code(char c) => c switch
        {
            >= 'A' and <= 'Z' => (ushort)(0x12B + c - 'A'),
            >= 'a' and <= 'z' => (ushort)(0x145 + c - 'a'),
            _ => (ushort)(0x121 + c - '0'),
        };

        // One poll. A block that does not read is null: the intro work exists only while the intro runs, and the name
        // screen's bytes mean something only at the two keyboard states.
        private sealed record Intro(uint? State, uint? Waiting, uint? Gender, int? ListCursor, Keyboard? Keyboard)
        {
            public override string ToString() =>
                $"state {State?.ToString() ?? "-"}, waiting {Waiting?.ToString() ?? "-"}, gender {Gender?.ToString() ?? "-"}, " +
                $"list {ListCursor?.ToString() ?? "-"}, keyboard {Keyboard?.ToString() ?? "-"}";
        }

        private sealed record Keyboard(int X, int Y, int Length, ushort[] Name, ushort[] Keys)
        {
            public override string ToString() =>
                $"cursor ({X}, {Y}) length {Length} name [{string.Join(' ', Name.Select(c => c.ToString("X4")))}] first key {Keys[0]:X4}";
        }
    }
}
