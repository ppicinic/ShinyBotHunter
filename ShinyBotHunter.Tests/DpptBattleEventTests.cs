using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    [Collection("macro-registry")]
    public class DpptBattleEventTests
    {
        private const uint DpFieldSystem = 0x021C5A08;
        private const uint PtFieldSystem = 0x021C07DC;
        private const string FlagsHops = "0,4,24,0";
        private const string WildPartyHops = "0,4,24,8,4";
        private const string MenuHops = "0,4,28,48,0";
        private const string BattlersHops = "0,4,28,48,11584";
        private const string BattlePartyHops = "0,4,28,104,0";
        private const string CursorHops = "0,4,28,48,180";
        private const string BattleRun = "W.20;S.128.170.3";
        private const string Flee = "S.128.120.3";
        private const string FirstFight = "W.25;S.128.84.3";
        private const string LaterFight = "W.12;S.128.84.3";
        private const string MoveOne = "W.5;S.64.50.3";
        private const string SwitchToSlot2 = "W.25;S.216.170.3;W.80;S.192.32.3;W.20;S.128.80.3";
        private const ushort Bidoof = 399;
        private const int OreburghGate = 258;
        private const int Tackle = 33;
        private const int Leer = 43;

        private static readonly string[] Mashed = ["RP:H.B.3;W.1", "clear", "ended"];
        private static readonly string[] Touched = [BattleRun, "ended"];

        private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);

        private static readonly GameSnapshot Task1 = new(GameScreen.FieldTask, null, null, null, 0x0204AEA9);
        private static readonly GameSnapshot Opening = new(GameScreen.BattleStarting, null, null, null, null, AppState: 9);
        private static readonly GameSnapshot Menu = new(GameScreen.BattleMenu, null, null, null, null);
        private static readonly GameSnapshot Over = new(GameScreen.BattleOver, null, null, null, null, AppState: 13);
        private static readonly GameSnapshot MoveList = new(GameScreen.BattleMoveList, null, null, null, null);
        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);

        private static readonly byte[] Plain = Encode(0x30, 0);
        private static readonly byte[] Shiny = Encode(0x30, 0x30);
        private static readonly byte[] Corrupt = Encode(0x30, 0, corrupt: true);

        private static readonly ChainBlockResult Null = new(ChainBlockStatus.NullPointer, 2, []);

        public DpptBattleEventTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        // A level 3 Bidoof. PID 0x30 keeps the four blocks in order; it is shiny for OT 0x30 and not for OT 0.
        private static byte[] Encode(uint pid, uint otId, bool corrupt = false, ushort hp = 0)
        {
            byte[] raw = new byte[0xEC];
            BitConverter.GetBytes(pid).CopyTo(raw, 0x00);
            BitConverter.GetBytes(Bidoof).CopyTo(raw, 0x08);
            BitConverter.GetBytes(otId).CopyTo(raw, 0x0C);
            BitConverter.GetBytes((ushort)Tackle).CopyTo(raw, 0x28);
            BitConverter.GetBytes((ushort)Leer).CopyTo(raw, 0x2A);
            raw[0x8C] = 3;
            BitConverter.GetBytes(hp).CopyTo(raw, 0x8E);
            ushort checksum = 0;
            for (int i = 0x08; i < 0x88; i += 2)
            {
                checksum += BitConverter.ToUInt16(raw, i);
            }
            BitConverter.GetBytes(checksum).CopyTo(raw, 0x06);
            Encrypt(raw, 0x08, 0x88, checksum);
            Encrypt(raw, 0x88, 0xEC, pid);
            raw[0x20] ^= (byte)(corrupt ? 1 : 0);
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

        private static ChainBlockResult Read(params byte[] bytes) => new(ChainBlockStatus.Ok, 0, bytes);

        private static GameSnapshot Script(int file) => new(GameScreen.BattleScript, null, file, null, null);

        private static GameSnapshot Turn(int menuByte) => new(GameScreen.BattleTurn, null, null, menuByte, null);

        private static GameSnapshot StatBox(int prompt) => new(GameScreen.BattleExpPrompt, null, null, prompt, null);

        private static ChainBlockResult Party(byte[] pokemon, int count = 1) => Read([.. BitConverter.GetBytes(count), .. pokemon]);

        // Each stage's snapshots in turn, the last repeating; a press moves to the next stage, and one press too many throws.
        private sealed class StagedReader(GameSnapshot[][] stages) : IGameStateReader
        {
            private Queue<GameSnapshot> queue = new(stages[0]);

            public int Stage { get; private set; }

            public GameSnapshot Last { get; private set; }

            public void Advance() => queue = new(stages[++Stage]);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                Last = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                return Task.FromResult(Last);
            }
        }

        private sealed class Battle
        {
            private readonly DpptPointerService table;
            private readonly uint fieldSystem;

            public GameState State { get; }
            public List<(string Macro, GameScreen At, int Logged)> Presses { get; } = [];
            public List<string> Sent => ((FakeBot)State.Bot).Macros;
            public List<PersistPokemonData> Logged { get; } = [];
            public List<PersistPokemonData> Alerted { get; } = [];
            public List<string> StopMessages { get; } = [];
            public RecordingLogger<DpptBattleEvent> Logger { get; } = new();
            public ChainBlockResult Flags { get; init; } = Read(0, 0, 0, 0);
            public Queue<ChainBlockResult> Wild { get; init; } = new([Party(Plain)]);
            public ChainBlockResult[] MenuBytes { get; init; } = [];
            public ushort[] PartyHp { get; init; } = [20, 20];
            public Func<int, int> SlotOut { get; init; } = _ => 0;
            public byte Hp { get; init; } = 20;
            public byte TacklePp { get; init; } = 35;
            public bool Unreadable { get; init; }
            public int Pick { get; init; }
            public Queue<int> BottomScreen { get; init; } = new([16]);
            public Queue<int> Cursor { get; init; } = new([0]);
            public int StateReads { get; private set; }
            public List<int> MenuNumbers { get; } = [];

            public Battle(params GameSnapshot[][] stages) : this(GameFlavor.DP, stages)
            {
            }

            public Battle(GameFlavor flavor, params GameSnapshot[][] stages)
            {
                table = flavor == GameFlavor.Pt ? DpptPointerService.Pt : DpptPointerService.Dp;
                fieldSystem = flavor == GameFlavor.Pt ? PtFieldSystem : DpFieldSystem;
                PokemonMetadataService metadata = new(null!);
                metadata.Seed(new PokemonMetadata { Id = Bidoof, PokemonName = "Bidoof", PokeApiName = "bidoof" });
                StagedReader reader = new(stages);
                FakeBot bot = new(Task.CompletedTask, flavor == GameFlavor.Pt ? DpptProfile.CreatePt(metadata) : DpptProfile.CreateDp(metadata))
                {
                    ChainBlocks = blocks => [.. blocks.Select(block => Answer(block, reader.Stage))],
                    Pressed = macro =>
                    {
                        Presses.Add((macro, reader.Last.Screen, Logged.Count));
                        Sent.Add(macro);
                        reader.Advance();
                    },
                    MacroDone = () =>
                    {
                        Sent.Add("ended");
                        return Task.CompletedTask;
                    },
                    State = reader,
                };
                State = new() { Bot = bot, Profile = bot.Profile, Target = new ShinyTarget(), Milestone = "Route 201" };
                State.State.Push(EventState.ReturnToStart);
                State.State.Push(EventState.BattleStart);
            }

            private ChainBlockResult Answer(ChainBlockRequest block, int touches)
            {
                Assert.Equal(fieldSystem, block.Anchor);
                return (string.Join(',', block.Hops), block.Length) switch
                {
                    (FlagsHops, 4) => Flags,
                    (WildPartyHops, 240) => Wild.Count > 1 ? Wild.Dequeue() : Wild.Peek(),
                    (MenuHops, 1) => MenuBytes[Presses.Count(p => p.Macro.EndsWith("S.128.170.3")) - 1],
                    (BattlersHops, 0x180) => Battlers(touches),
                    (BattlePartyHops, 8 + 6 * 0xEC) => Read([0, 0, 0, 0, .. BitConverter.GetBytes(PartyHp.Length), .. PartyHp.SelectMany((hp, slot) => Encode(Pid(slot), 0, hp: hp)), .. new byte[(6 - PartyHp.Length) * 0xEC]]),
                    (CursorHops, 4) => Read(BitConverter.GetBytes(Cursor.Count > 1 ? Cursor.Dequeue() : Cursor.Peek())),
                    ("0,4,28,412,1695" or "0,4,28,412,1675", 1) => MenuNumber(),
                    _ => throw new InvalidOperationException($"unexpected read {block}"),
                };
            }

            private static uint Pid(int slot) => 0x100u + (uint)slot;

            private ChainBlockResult Battlers(int touches)
            {
                StateReads++;
                if (Unreadable) return Null;
                byte[] both = new byte[0x180];
                BitConverter.GetBytes(Bidoof).CopyTo(both, 0x00);
                both[0x2C] = TacklePp;
                both[0x2D] = 30;
                both[0x4C] = Hp;
                both[0x50] = 20;
                BitConverter.GetBytes(Pid(SlotOut(touches))).CopyTo(both, 0x68);
                return Read(both);
            }

            private ChainBlockResult MenuNumber()
            {
                MenuNumbers.Add(BottomScreen.Count > 1 ? BottomScreen.Dequeue() : BottomScreen.Peek());
                return Read((byte)MenuNumbers[^1]);
            }

            public Battle Training(BattleMode mode, int? switchSlot = null)
            {
                State.TrainType = switchSlot is null ? TrainType.Standard : TrainType.Switch;
                State.SwitchSlot = switchSlot;
                State.BattleMode = mode;
                return this;
            }

            public void AssertComplete(string? sentence, params string[] macros)
            {
                Assert.Null(sentence);
                Assert.Empty(StopMessages);
                Assert.Equal([EventState.BattleComplete, EventState.ReturnToStart], State.State);
                AssertSent(macros);
            }

            public void AssertSent(params string[] macros) => Assert.Equal([.. Mashed, .. macros.SelectMany(m => (string[])[m, "ended"])], Sent);

            public Task<string?> RunAsync(TimeSpan? stale = null, TimeSpan? checksum = null, TimeSpan? confirm = null, CancellationToken ct = default, TimeSpan? turn = null)
                => DpptBattleEvent.RunAsync(State, table,
                    p => { Logged.Add(p); return Task.CompletedTask; },
                    p => { Alerted.Add(p); return Task.CompletedTask; },
                    s => { StopMessages.Add(s); return Task.CompletedTask; },
                    _ => Pick, id => new PokemonMoveMetadata { Id = id, Name = $"Move {id}", DamageClass = id == Tackle ? "physical" : "status" },
                    (_, _) => throw new InvalidOperationException("no move is offered here"),
                    stale ?? Long, checksum ?? Long, confirm ?? Long, turn ?? Long, Logger, ct);

            public void AssertStopped(string? sentence, int presses, int logged)
            {
                Assert.NotNull(sentence);
                Assert.StartsWith("fake.nds: ", sentence);
                Assert.Equal([sentence], StopMessages);
                Assert.Equal([EventState.Waiting, EventState.ReturnToStart], State.State);
                Assert.True(State.StoppedForTrainer);
                Assert.Equal(presses, Presses.Count);
                Assert.Equal(logged, Logged.Count);
                Assert.Empty(Alerted);
                Assert.Equal(logged == 0, sentence.Contains("The wild Pokémon was not logged, and it may be shiny. "
                    + "Resume will neither record nor save a catch: if you catch it, save by hand before you press Resume."));
            }
        }

        [Fact]
        public async Task NotATarget_OneTouchThenComplete()
        {
            Battle battle = new([Task1, Opening, Menu], [Opening, Task1, Free]) { MenuBytes = [Read(12)] };

            string? stop = await battle.RunAsync();

            Assert.Null(stop);
            Assert.Equal([(BattleRun, GameScreen.BattleMenu, 1)], battle.Presses);
            Assert.Equal([.. Mashed, .. Touched, .. Mashed], battle.Sent);
            Assert.Equal(0x30u, Assert.Single(battle.Logged).PokemonData.PID);
            Assert.Empty(battle.Alerted);
            Assert.Empty(battle.StopMessages);
            Assert.Equal([EventState.BattleComplete, EventState.ReturnToStart], battle.State.State);
            Assert.Contains(battle.Logger.Entries, e => e.Message.EndsWith("the menu byte 1 -> 12 (touches sent: 1)"));
        }

        [Theory]
        [InlineData(GameFlavor.DP, 3850)]
        [InlineData(GameFlavor.Pt, 3928)]
        public async Task TrainerChallenge_ParksToldOnceAndPressesNothing(GameFlavor flavor, int script)
        {
            Battle battle = new(flavor, [Task1 with { Script = script, Tile = (OreburghGate, 24, 22) }]);

            string? stop = await battle.RunAsync();

            Assert.Equal("fake.nds: a trainer challenged the player on Oreburgh Gate 1F (24, 22). The hunt is waiting: finish the battle by hand, then press Resume.", stop);
            Assert.Equal([stop], battle.StopMessages);
            Assert.Empty(battle.Sent);
            Assert.Empty(battle.Logged);
            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], battle.State.State);
            Assert.True(battle.State.StoppedForTrainer);
        }

        [Fact]
        public async Task DroppedThenTaken_TwoTouches()
        {
            Battle battle = new([Menu], [Menu], [Opening, Task1, Free]) { MenuBytes = [Read(1), Read(12)] };

            string? stop = await battle.RunAsync(confirm: TimeSpan.Zero);

            Assert.Null(stop);
            Assert.Equal([(BattleRun, GameScreen.BattleMenu, 1), (BattleRun, GameScreen.BattleMenu, 1)], battle.Presses);
            Assert.Equal([.. Mashed, .. Touched, .. Touched, .. Mashed], battle.Sent);
            Assert.Equal([EventState.BattleComplete, EventState.ReturnToStart], battle.State.State);
            Assert.Contains(battle.Logger.Entries, e => e.Message.EndsWith("the menu byte 1 -> 1, then 1 -> 12 (touches sent: 2)"));
        }

        [Fact]
        public async Task DroppedTwice_Stops()
        {
            Battle battle = new([Menu], [Menu], [Menu]) { MenuBytes = [Read(1), Read(1)] };

            string? stop = await battle.RunAsync(confirm: TimeSpan.Zero);

            battle.AssertStopped(stop, presses: 2, logged: 1);
            Assert.Contains("the battle menu byte still reads 1 (touches sent: 2).", stop);
            Assert.Equal([.. Mashed, .. Touched, .. Touched], battle.Sent);
        }

        [Fact]
        public async Task MenuByteUnreadableAfterTheTouch_IsNotTouchedAgain()
        {
            Battle battle = new([Menu], [Opening]) { MenuBytes = [Null] };

            string? stop = await battle.RunAsync(confirm: TimeSpan.Zero);

            battle.AssertStopped(stop, presses: 1, logged: 1);
            Assert.Contains("the battle menu byte did not read (NullPointer at hop 2) (touches sent: 1).", stop);
            Assert.Equal([.. Mashed, .. Touched], battle.Sent);
        }

        [Fact]
        public async Task MenuComesBackAfterATakenTouch_Stops()
        {
            Battle battle = new([Menu], [Opening, Menu]) { MenuBytes = [Read(12)] };

            string? stop = await battle.RunAsync();

            battle.AssertStopped(stop, presses: 1, logged: 1);
            Assert.Contains("the escape failed: the battle menu came back after the touch on RUN was taken (1 -> 12).", stop);
            Assert.Equal([.. Mashed, .. Touched, .. Mashed], battle.Sent);
        }

        [Fact]
        public async Task FieldNeverFreeAfterRun_StopsNamingTheSnapshot()
        {
            Battle battle = new([Menu], [Task1]) { MenuBytes = [Read(12)] };

            string? stop = await battle.RunAsync(stale: TimeSpan.Zero);

            battle.AssertStopped(stop, presses: 1, logged: 1);
            Assert.Contains($"Waited for the free field after Run; the game state stayed {Task1}", stop);
            Assert.Equal([.. Mashed, .. Touched, Mashed[0], "clear"], battle.Sent);
        }

        [Fact]
        public async Task ShinyTarget_LogsAlertsAndParks_NothingPressedAtTheMenu()
        {
            Battle battle = new([Task1, Opening, Menu]) { Wild = new([Party(Shiny)]) };

            string? stop = await battle.RunAsync();

            Assert.Null(stop);
            PersistPokemonData logged = Assert.Single(battle.Logged);
            Assert.True(logged.PokemonData.IsShiny);
            Assert.Same(logged, Assert.Single(battle.Alerted));
            Assert.Same(logged, battle.State.TargetPokemon);
            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], battle.State.State);
            Assert.False(battle.State.StoppedForTrainer);
            Assert.Equal(Mashed, battle.Sent);
            Assert.Empty(battle.StopMessages);
        }

        [Fact]
        public async Task CorruptThenGood_IsReadAgainAndLoggedOnce()
        {
            Battle battle = new([Menu]) { Wild = new([Party(Corrupt), Party(Shiny)]) };

            string? stop = await battle.RunAsync();

            Assert.Null(stop);
            PokemonData logged = Assert.Single(battle.Logged).PokemonData;
            Assert.Equal((0x30u, (ushort)399, (byte)3), (logged.PID, logged.Species, logged.Level));
        }

        [Theory]
        [InlineData(true, "its record failed its checksum")]
        [InlineData(false, "the wild party did not read (NullPointer at hop 2)")]
        public async Task NotReadInTheWindow_StopsWithoutFleeing(bool corrupt, string cause)
        {
            Battle battle = new([Menu]) { Wild = new([corrupt ? Party(Corrupt) : Null]) };

            string? stop = await battle.RunAsync(checksum: TimeSpan.Zero);

            battle.AssertStopped(stop, presses: 0, logged: 0);
            Assert.Contains(cause, stop);
            Assert.Equal(Mashed, battle.Sent);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(0, 2)]
        [InlineData(0, 0)]
        public async Task NotOneWildPokemon_StopsAtTheMenu(byte flags, int count)
        {
            Battle battle = new([Menu]) { Flags = Read(flags, 0, 0, 0), Wild = new([Party(Plain, count)]) };

            string? stop = await battle.RunAsync();

            battle.AssertStopped(stop, presses: 0, logged: 0);
            Assert.Contains($"the setup flags read 0x{flags} and the wild party count reads {count}.", stop);
            Assert.Equal(Mashed, battle.Sent);
        }

        [Fact]
        public async Task OpeningNeverReachesTheMenu_StopsNamingTheSnapshot()
        {
            Battle battle = new([Opening]);

            string? stop = await battle.RunAsync(stale: TimeSpan.Zero);

            battle.AssertStopped(stop, presses: 0, logged: 0);
            Assert.Contains($"Waited for the battle menu; the game state stayed {Opening}", stop);
            Assert.Equal([Mashed[0], "clear"], battle.Sent);
        }

        [Fact]
        public async Task CancelledInTheOpening_ClearsTheB()
        {
            Battle battle = new([Task1, Opening]);
            using CancellationTokenSource cts = new();
            await cts.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => battle.RunAsync(ct: cts.Token));

            Assert.Equal([EventState.BattleStart, EventState.ReturnToStart], battle.State.State);
            Assert.Equal([Mashed[0], "clear"], battle.Sent);
            Assert.Empty(battle.StopMessages);
        }

        [Fact]
        public async Task Platinum_NotATarget_OneTouchAfterTwentyFiveFramesThenComplete()
        {
            Battle battle = new(GameFlavor.Pt, [Task1, Opening, Menu], [Opening, Task1, Free]) { MenuBytes = [Read(16)] };

            string? stop = await battle.RunAsync();

            Assert.Null(stop);
            Assert.Equal([("W.25;S.128.170.3", GameScreen.BattleMenu, 1)], battle.Presses);
            Assert.Equal([.. Mashed, "W.25;S.128.170.3", "ended", .. Mashed], battle.Sent);
            Assert.Equal(Bidoof, Assert.Single(battle.Logged).PokemonData.Species);
            Assert.Empty(battle.Alerted);
            Assert.Empty(battle.StopMessages);
            Assert.Equal([EventState.BattleComplete, EventState.ReturnToStart], battle.State.State);
            Assert.Contains(battle.Logger.Entries, e => e.Message.EndsWith("the menu byte 1 -> 16 (touches sent: 1)"));
        }

        [Fact]
        public async Task Platinum_ShinyTarget_ParksWithNothingPressedAtTheMenu()
        {
            Battle battle = new(GameFlavor.Pt, [Task1, Opening, Menu]) { Wild = new([Party(Shiny)]) };

            string? stop = await battle.RunAsync();

            Assert.Null(stop);
            PersistPokemonData logged = Assert.Single(battle.Logged);
            Assert.True(logged.PokemonData.IsShiny);
            Assert.Same(logged, Assert.Single(battle.Alerted));
            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], battle.State.State);
            Assert.Equal(Mashed, battle.Sent);
            Assert.Empty(battle.StopMessages);
        }

        [Fact]
        public async Task WalkInATrainingHunt_RunsWithNoB()
        {
            Battle battle = new Battle([Menu], [Script(3), Over, Free]) { MenuBytes = [Read(12)] }.Training(BattleMode.Flee);

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, BattleRun);
            Assert.Equal(0, battle.StateReads);
        }

        [Fact]
        public async Task TargetWithATrainMode_ParksUntouched()
        {
            Battle battle = new Battle([Task1, Opening, Menu]) { Wild = new([Party(Shiny)]) }.Training(BattleMode.Battle);

            string? stop = await battle.RunAsync();

            Assert.Null(stop);
            Assert.Single(battle.Alerted);
            Assert.Equal([EventState.Waiting, EventState.ReturnToStart], battle.State.State);
            Assert.Equal(Mashed, battle.Sent);
        }

        [Fact]
        public async Task RunFails_ParksOnce()
        {
            Battle battle = new Battle([Menu], [Script(8), Turn(0), Menu]) { MenuBytes = [Read(12)] }.Training(BattleMode.Flee);

            string? stop = await battle.RunAsync();

            battle.AssertStopped(stop, presses: 1, logged: 1);
            Assert.Contains("the escape failed: the battle menu came back after the touch on RUN was taken (1 -> 12).", stop);
            battle.AssertSent(BattleRun);
        }

        [Fact]
        public async Task FaintAfterRun_231ForAFrameAfterTheEscape_IsNotAFailedFlee()
        {
            Battle battle = new Battle(GameFlavor.Pt, [Menu], [Script(8), Script(231)], [Script(3), Script(231), Script(231), Over, Free])
            {
                MenuBytes = [Read(16)],
                Cursor = new([0, 34]),
            }.Training(BattleMode.Flee);

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, "W.25;S.128.170.3", Flee);
        }

        [Fact]
        public async Task Faint_FleeFails_ParksOnce()
        {
            Battle battle = new Battle([Menu], [Script(8), Script(231)], [Script(8), Script(231)])
            {
                MenuBytes = [Read(12)],
                Cursor = new([0, 30, 20]),
            }.Training(BattleMode.Flee);

            string? stop = await battle.RunAsync();

            battle.AssertStopped(stop, presses: 2, logged: 1);
            Assert.EndsWith("the game shows \"Choose a Pokémon\". The hunt is waiting: send out a Pokémon and finish the battle by hand, then press Resume.", stop);
            battle.AssertSent(BattleRun, Flee);
        }

        [Theory]
        [InlineData(20, true)]
        [InlineData(0, false)]
        public async Task FaintOnTheWalkToHeal_FirstFlees_SecondParksUntouched(ushort otherHp, bool flees)
        {
            Battle battle = new Battle([Menu], [Script(8), Script(231)], [Script(3), Over, Free])
            {
                MenuBytes = [Read(12)],
                Hp = 0,
                PartyHp = [0, otherHp],
            }.Training(BattleMode.Flee);
            battle.State.State.Pop();
            battle.State.State.Push(EventState.GoToPokemonCenter);
            battle.State.State.Push(EventState.BattleStart);

            string? stop = await battle.RunAsync();

            Assert.Equal([flees ? EventState.BattleComplete : EventState.Waiting, EventState.GoToPokemonCenter, EventState.ReturnToStart], battle.State.State);
            Assert.Equal(flees, stop is null);
            Assert.Equal(flees ? 0 : 1, battle.StopMessages.Count);
            battle.AssertSent(flees ? [BattleRun, Flee] : [BattleRun]);
        }

        [Theory]
        [InlineData(0, "W.5;S.64.50.3")]
        [InlineData(1, "W.5;S.192.50.3")]
        [InlineData(2, "W.5;S.64.110.3")]
        [InlineData(3, "W.5;S.192.110.3")]
        public async Task Standard_FightsTurnByTurnToTheField(int pick, string move)
        {
            Battle battle = new Battle([Menu], [Turn(2), MoveList], [Turn(13), Menu], [MoveList], [Turn(13), Script(6), Script(276), Script(4), Over, Free]) { Pick = pick }
                .Training(BattleMode.Battle);

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, FirstFight, move, LaterFight, move);
        }

        [Fact]
        public async Task ShinyThatIsNoTarget_IsFought()
        {
            Battle battle = new Battle([Menu], [MoveList], [Turn(13), Free]) { Wild = new([Party(Shiny)]) }.Training(BattleMode.Battle);
            battle.State.Target = new NoTarget();

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, FirstFight, MoveOne);
            Assert.True(Assert.Single(battle.Logged).PokemonData.IsShiny);
        }

        [Fact]
        public async Task Fight_DroppedTouch_IsSentOnceMore()
        {
            Battle battle = new Battle([Menu], [Menu], [MoveList], [MoveList], [Turn(13), Free]).Training(BattleMode.Battle);

            string? stop = await battle.RunAsync(confirm: TimeSpan.Zero);

            battle.AssertComplete(stop, FirstFight, FirstFight, MoveOne, MoveOne);
        }

        [Fact]
        public async Task Fight_NoMoveList_ParksWithNoMoveTouched()
        {
            Battle battle = new Battle([Menu], [Turn(13), Menu]).Training(BattleMode.Battle);

            string? stop = await battle.RunAsync(turn: Short);

            battle.AssertStopped(stop, presses: 1, logged: 1);
            Assert.Contains("Waited for the move list after the touch on FIGHT", stop);
            battle.AssertSent(FirstFight);
        }

        [Fact]
        public async Task LevelUpAfterTheFaint_IsAnswered()
        {
            Battle battle = new Battle([Menu], [MoveList], [Turn(13), Script(6), Script(276), StatBox(11)], [StatBox(13)], [Script(276), Script(4), Over, Free])
                .Training(BattleMode.Battle);

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, FirstFight, MoveOne, "T.A", "T.A");
        }

        [Fact]
        public async Task BothFaint_IsComplete()
        {
            Battle battle = new Battle([Menu], [MoveList], [Turn(13), Script(6), Script(276), Script(4), Over, Free]) { Hp = 6, PartyHp = [6, 20] }.Training(BattleMode.Battle);

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, FirstFight, MoveOne);
            Assert.Empty(battle.MenuNumbers);
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public async Task Faint_OneFleeOnceTheButtonsAreUp_ThenComplete(GameFlavor flavor)
        {
            Battle battle = new Battle(flavor, [Menu], [MoveList], [Turn(13), Script(6), Script(231)], [Script(3), Over, Free]) { BottomScreen = new([11, 0, 16]) }
                .Training(BattleMode.Battle);

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, FirstFight, MoveOne, Flee);
            Assert.Equal([11, 0, 16], battle.MenuNumbers);
        }

        [Theory]
        [InlineData(0, FirstFight, MoveOne)]
        [InlineData(-1, BattleRun)]
        public async Task BattleLost_ParksOnce(int pick, params string[] macros)
        {
            GameSnapshot[] lost = [Script(6), Script(5)];
            Battle battle = (pick == -1 ? new Battle([Menu], lost) { Pick = pick, MenuBytes = [Read(12)] } : new Battle([Menu], [MoveList], lost)).Training(BattleMode.Battle);

            string? stop = await battle.RunAsync();

            battle.AssertStopped(stop, presses: macros.Length, logged: 1);
            Assert.Contains("the battle was lost", stop);
            Assert.EndsWith("walk back to the hunting spot, then press Resume.", stop);
            battle.AssertSent(macros);
        }

        [Theory]
        [InlineData(5, 35, 20, 0, "is at 5 of 20 HP")]
        [InlineData(20, 0, 20, 0, "has no PP on a damaging move")]
        [InlineData(20, 35, 0, 0, "party slot 1 is empty or fainted")]
        [InlineData(20, 35, 20, -1, "no move does damage")]
        public async Task Runs_When(byte hp, byte tacklePp, ushort partyHp, int pick, string reason)
        {
            Battle battle = new Battle([Menu], [Script(3), Over, Free]) { Hp = hp, TacklePp = tacklePp, PartyHp = [partyHp, 20], Pick = pick, MenuBytes = [Read(12)] }
                .Training(BattleMode.Battle);

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, BattleRun);
            Assert.Contains(battle.Logger.Entries, e => e.Message.EndsWith(reason));
        }

        [Fact]
        public async Task Runs_WhenTheBattleStateDoesNotRead()
        {
            Battle battle = new Battle([Menu], [Script(3), Over, Free]) { Unreadable = true, MenuBytes = [Read(12)] }.Training(BattleMode.Battle);

            string? stop = await battle.RunAsync(checksum: TimeSpan.Zero);

            battle.AssertComplete(stop, BattleRun);
        }

        [Theory]
        [InlineData(2, "S.192.32.3")]
        [InlineData(4, "S.192.80.3")]
        public async Task Switch_OneMacroThenTheBattlerFights(int slot, string cell)
        {
            Battle battle = new Battle([Menu], [Turn(9), Script(9), Menu], [MoveList], [Turn(13), Script(276), Free])
            {
                PartyHp = [20, 20, 20, 20],
                SlotOut = presses => presses == 0 ? 0 : slot - 1,
            }.Training(BattleMode.Battle, slot);

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, $"W.25;S.216.170.3;W.80;{cell};W.20;S.128.80.3", LaterFight, MoveOne);
            Assert.Equal([$"[DpptBattle] switch to slot {slot}, try 1", "[DpptBattle] switched: battler 0 is Bidoof, try 1", "[DpptBattle] move 1 Move 33, HP 20/20, wild HP 0"],
                battle.Logger.Entries.Select(e => e.Message).Where(m => m.StartsWith("[DpptBattle] switch") || m.StartsWith("[DpptBattle] move")));
        }

        [Fact]
        public async Task Switch_MenuBackThreeTimes_Runs()
        {
            GameSnapshot[] back = [Turn(13), Menu];
            Battle battle = new Battle([Menu], back, back, back, [Script(3), Over, Free]) { MenuBytes = [Read(12)] }.Training(BattleMode.Battle, 2);

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, SwitchToSlot2, SwitchToSlot2, SwitchToSlot2, BattleRun);
        }

        [Theory]
        [InlineData(GameFlavor.DP, 9)]
        [InlineData(GameFlavor.Pt, 10)]
        public async Task Switch_PartyScreenStaysUp_ParksAfterOneMacro(GameFlavor flavor, int menuByte)
        {
            Battle battle = new Battle(flavor, [Menu], [Turn(menuByte)]).Training(BattleMode.Battle, 2);

            string? stop = await battle.RunAsync(turn: Short);

            battle.AssertStopped(stop, presses: 1, logged: 1);
            Assert.Contains($"after the switch to slot 2; the game state stayed {Turn(menuByte)}", stop);
            battle.AssertSent(SwitchToSlot2);
        }

        [Theory]
        [InlineData(2, "party slot 2 is empty or fainted")]
        [InlineData(3, "party slot 3 is empty or fainted")]
        public async Task Switch_BattlerFaintedOrMissing_Runs(int slot, string reason)
        {
            Battle battle = new Battle([Menu], [Script(3), Over, Free]) { PartyHp = [20, 0], MenuBytes = [Read(12)] }.Training(BattleMode.Battle, slot);

            string? stop = await battle.RunAsync();

            battle.AssertComplete(stop, BattleRun);
            Assert.Contains(battle.Logger.Entries, e => e.Message.EndsWith(reason));
        }
    }
}
