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
        private const string BattleRun = "W.20;S.128.170.3";
        private const ushort Bidoof = 399;

        private static readonly string[] Mashed = ["RP:H.B.3;W.1", "clear", "ended"];
        private static readonly string[] Touched = [BattleRun, "ended"];

        private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

        private static readonly GameSnapshot Task1 = new(GameScreen.FieldTask, null, null, null, 0x0204AEA9);
        private static readonly GameSnapshot Opening = new(GameScreen.BattleStarting, null, null, null, null, AppState: 9);
        private static readonly GameSnapshot Menu = new(GameScreen.BattleMenu, null, null, null, null);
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
        private static byte[] Encode(uint pid, uint otId, bool corrupt = false)
        {
            byte[] raw = new byte[0xEC];
            BitConverter.GetBytes(pid).CopyTo(raw, 0x00);
            BitConverter.GetBytes(Bidoof).CopyTo(raw, 0x08);
            BitConverter.GetBytes(otId).CopyTo(raw, 0x0C);
            raw[0x8C] = 3;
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
                    (MenuHops, 1) => MenuBytes[touches - 1],
                    _ => throw new InvalidOperationException($"unexpected read {block}"),
                };
            }

            public Task<string?> RunAsync(TimeSpan? stale = null, TimeSpan? checksum = null, TimeSpan? confirm = null, CancellationToken ct = default)
                => DpptBattleEvent.RunAsync(State, table,
                    p => { Logged.Add(p); return Task.CompletedTask; },
                    p => { Alerted.Add(p); return Task.CompletedTask; },
                    s => { StopMessages.Add(s); return Task.CompletedTask; },
                    stale ?? Long, checksum ?? Long, confirm ?? Long, Logger, ct);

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
    }
}
