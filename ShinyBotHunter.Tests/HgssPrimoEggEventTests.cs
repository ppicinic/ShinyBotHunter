using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.Tests
{
    // Values from docs/research/primo-slugma-egg.md: trainer ID 60647, password 1085 1337 / 981 1062,
    // Primo's tile (12, 12) on map 158.
    [Collection("macro-registry")]
    public class HgssPrimoEggEventTests
    {
        private static readonly HgssPointerService Table = new();

        // Where the anchor, saveData, the task manager and the script environment point; any RAM values work.
        private const uint FieldSystem = 0x02300000;
        private const uint SaveData = 0x0227C254;
        private const uint TaskManager = 0x02310000;
        private const uint ScriptEnvironment = 0x02320000;

        private const uint RunScripts = 0x0203FF45;
        private const uint Printing = 0x021EF349;
        private const uint MenuChoice = 0x020477C1;
        private const uint Fade = 0x02041CA9;

        private static readonly StaticLocation Slugma = MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS")).Values.First()
            .Select(m => m.Static).OfType<StaticLocation>().Single(l => l.Kind == StaticKind.Egg);

        public HgssPrimoEggEventTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private sealed class ScriptedReader(params GameSnapshot[] snapshots) : IGameStateReader
        {
            private readonly Queue<GameSnapshot> queue = new(snapshots);

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
        }

        private static GameSnapshot Primo(uint? native, int? textPrinter = null)
            => new(GameScreen.FieldTask, null, Table.PrimoScript, null, RunScripts, native, TextPrinter: textPrinter);

        private static void Stand(FakeMemoryClient memory, int map, int x, int y, Direction facing)
        {
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)map));
            memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)facing]);
            memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)x << 16));
            memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)y << 16));
        }

        [Fact]
        public async Task TrainerIdIsReadThroughTheSaveData()
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place(FieldSystem + 0x0C, BitConverter.GetBytes(SaveData));
            memory.Place(SaveData + 0x84, BitConverter.GetBytes((ushort)60647));

            ushort id = await HgssPrimoEggEvent.ReadTrainerIdAsync(memory, Table, CancellationToken.None);

            Assert.Equal(60647, id);
            var (blocks, _) = Assert.Single(memory.ChainReads);
            ChainBlockRequest block = Assert.Single(blocks);
            Assert.Equal(Table.Anchor, block.Anchor);
            Assert.Equal([0x0C, 0x84], block.Hops);
        }

        [Fact]
        public async Task TrainerIdReadWithANullSaveDataNamesTheHop()
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => HgssPrimoEggEvent.ReadTrainerIdAsync(memory, Table, CancellationToken.None));

            Assert.Contains("NullPointer at hop 1", ex.Message);
        }

        [Fact]
        public async Task SpecialVariablesAreReadFromTheScriptEnvironment()
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place(FieldSystem + 0x10, BitConverter.GetBytes(TaskManager));
            memory.Place(TaskManager + 0x0C, BitConverter.GetBytes(ScriptEnvironment));
            memory.Place(ScriptEnvironment + 0x8C, [.. BitConverter.GetBytes((ushort)1085), .. BitConverter.GetBytes((ushort)1337),
                .. BitConverter.GetBytes((ushort)981), .. BitConverter.GetBytes((ushort)1062)]);
            memory.Place(ScriptEnvironment + 0xA4, BitConverter.GetBytes((ushort)5));

            ushort[] vars = await HgssPrimoEggEvent.ReadSpecialVarsAsync(memory, Table, CancellationToken.None);

            Assert.Equal(new ushort[] { 1085, 1337, 981, 1062, 0, 0, 0, 0, 0, 0, 0, 0, 5, 0 }, vars);
            Assert.Equal(5, vars[12]);
        }

        [Fact]
        public void WordsThatDoNotMatchStopNamingBoth()
        {
            ushort[] password = [1085, 1337, 981, 1062];
            ushort[] vars = [1085, 1337, 981, 1063, 0, 0, 0, 0, 0, 0, 0, 0, 5, 0];

            HgssPrimoEggEvent.CheckWords(vars, 1, password);
            var ex = Assert.Throws<InvalidOperationException>(() => HgssPrimoEggEvent.CheckWords(vars, 2, password));

            Assert.Equal("after prompt 2, 0x8002 and 0x8003 read 981, 1063; entered 981, 1062", ex.Message);
        }

        [Theory]
        [InlineData(1, null)]
        [InlineData(3, null)]
        [InlineData(5, null)]
        [InlineData(255, "refused")]
        [InlineData(0, "refused")]
        [InlineData(10, "already received")]
        [InlineData(6, "party is full")]
        [InlineData(7, "result 7")]
        public void OutcomeClassification(int result, string? reason)
        {
            string? refusal = HgssPrimoEggEvent.Refusal((ushort)result, 10);

            if (reason is null) Assert.Null(refusal);
            else Assert.Contains(reason, refusal);
        }

        [Fact]
        public async Task PrimosTextIsPressedThroughUntilTheEasyChatAppOpens()
        {
            ScriptedReader game = new(
                Primo(Printing, 0), Primo(Printing, 2), Primo(Printing), Primo(MenuChoice), Primo(Fade),
                new GameSnapshot(GameScreen.Transitioning, null, null, null, null),
                new GameSnapshot(GameScreen.OtherApp, null, null, null, null));
            List<string> presses = [];

            GameSnapshot end = await NavigatorEvent.PressThroughScriptAsync(game, Table, m => { presses.Add(m); return Task.CompletedTask; },
                "Primo's script", TimeSpan.FromSeconds(5), NullLogger.Instance, CancellationToken.None, HgssPrimoEggEvent.EasyChatOpened);

            Assert.Equal(["T.A;W.20", "W.5;T.A;W.20"], presses);
            Assert.Equal(GameScreen.OtherApp, end.Screen);
        }

        [Fact]
        public async Task AfterAPromptTheLoopStopsAtTheNextMessageWithoutAPress()
        {
            ScriptedReader game = new(
                new GameSnapshot(GameScreen.OtherApp, null, null, null, null),
                new GameSnapshot(GameScreen.Transitioning, null, null, null, null),
                Primo(Fade), Primo(Printing, 0));
            List<string> presses = [];

            GameSnapshot end = await NavigatorEvent.PressThroughScriptAsync(game, Table, m => { presses.Add(m); return Task.CompletedTask; },
                "Primo's script after prompt 1", TimeSpan.FromSeconds(5), NullLogger.Instance, CancellationToken.None, HgssPrimoEggEvent.AtMessage(Table));

            Assert.Empty(presses);
            Assert.Equal(Primo(Printing, 0), end);
        }

        [Fact]
        public async Task OnPrimosTileFacingUpIsTheStart()
        {
            FakeMemoryClient memory = new();
            Stand(memory, 158, 12, 12, Direction.Up);

            string? where = await HgssPrimoEggEvent.WrongPlaceAsync(new HgssOverworldReader(memory, Table), Slugma, CancellationToken.None);

            Assert.Null(where);
        }

        [Fact]
        public async Task WrongPlace_IsTheLocationsAnchor()
        {
            StaticLocation elsewhere = Slugma with { Anchor = new Anchor(158, 5, 7, 0, 0), Facing = Direction.Left };
            FakeMemoryClient there = new();
            Stand(there, 158, 5, 7, Direction.Left);
            FakeMemoryClient primosTile = new();
            Stand(primosTile, 158, 12, 12, Direction.Up);

            Assert.Null(await HgssPrimoEggEvent.WrongPlaceAsync(new HgssOverworldReader(there, Table), elsewhere, CancellationToken.None));
            Assert.Equal("map 158, tile (12, 12), facing up",
                await HgssPrimoEggEvent.WrongPlaceAsync(new HgssOverworldReader(primosTile, Table), elsewhere, CancellationToken.None));
        }

        [Theory]
        [InlineData(157, 12, 12, Direction.Up, "map 157, tile (12, 12), facing up")]
        [InlineData(158, 12, 13, Direction.Up, "map 158, tile (12, 13), facing up")]
        [InlineData(158, 12, 12, Direction.Left, "map 158, tile (12, 12), facing left")]
        public async Task WrongPlaceNamesWhereThePlayerIs(int map, int x, int y, Direction facing, string expected)
        {
            FakeMemoryClient memory = new();
            Stand(memory, map, x, y, facing);

            string? where = await HgssPrimoEggEvent.WrongPlaceAsync(new HgssOverworldReader(memory, Table), Slugma, CancellationToken.None);

            Assert.Equal(expected, where);
        }

        private static readonly GameSnapshot FieldFree = new(GameScreen.FieldFree, null, null, null, null);

        [Fact]
        public async Task TheWalkInGoesToTheAnchorThroughTheNavigator()
        {
            // Standing on the anchor, the navigator skips the walk, so Run there walks nowhere.
            FakeMemoryClient memory = new();
            Stand(memory, 158, 12, 12, Direction.Up);
            List<string> presses = [];
            FakeBot bot = new(Task.CompletedTask) { State = new ScriptedReader(FieldFree), Overworld = new HgssOverworldReader(memory, Table), Pressed = presses.Add };

            await HgssPrimoEggEvent.NavigateAsync(bot, new NavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<NavigatorEvent>.Instance),
                Slugma.Anchor.Map, Slugma.Anchor.X, Slugma.Anchor.Y, CancellationToken.None);

            Assert.Empty(presses);
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public async Task TheWalkGoesToTheConfigsLineThroughTheNavigator()
        {
            // The navigator only skips the walk when its destination is the player's tile; any other destination would
            // reach the test profile's empty map data and throw.
            FakeMemoryClient memory = new();
            Stand(memory, 73, 469, 258, Direction.Up);
            FakeBot bot = new(Task.CompletedTask) { State = new ScriptedReader(FieldFree), Overworld = new HgssOverworldReader(memory, Table) };

            await HgssPrimoEggEvent.WalkToLineAsync(bot, new NavigatorEvent(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<NavigatorEvent>.Instance), PrimoEggConfig.Load(PrimoEggConfig.DefaultPath), NullLogger.Instance,
                CancellationToken.None);

            Assert.Empty(bot.Macros);
        }

        // The gated save's presses (HgssStaticStart).
        private const string SaveTouch = "S.125.75.3";
        private const string SaveA = "W.5;H.A.6";
        private const string SaveB = "W.5;H.B.6";

        // Long enough for the scripted reads; a failed gate stops after it.
        private static readonly TimeSpan Stale = TimeSpan.FromMilliseconds(200);

        // Follows the presses as reading 3 has it: the touch opens menu 7 and app 4, the first A moves the app to 7,
        // the second A ups the counter, flips the sector, frees the app and idles the menu (3), and B frees the field.
        private sealed class SavingGame(bool takesSecondA = true) : IGameStateReader
        {
            private GameSnapshot snapshot = FieldFree;
            private uint counter = 22;
            private ushort sector = 1;
            private uint? app;

            public List<string> Presses { get; } = [];

            public FakeBot Bot => new(Task.CompletedTask) { State = this, Pressed = Press, ChainBlocks = _ => Read() };

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(snapshot);

            private void Press(string macro)
            {
                Presses.Add(macro);
                if (macro == SaveTouch)
                {
                    snapshot = Menu(7);
                    app = 4;
                }
                else if (macro == SaveA && app == 4) app = 7;
                else if (macro == SaveA && app == 7 && takesSecondA)
                {
                    counter++;
                    sector = 0;
                    app = null;
                    snapshot = Menu(3);
                }
                else if (macro == SaveB) snapshot = FieldFree;
            }

            private ChainBlockResult[] Read() =>
            [
                new(ChainBlockStatus.Ok, 2, BitConverter.GetBytes(counter)),
                new(ChainBlockStatus.Ok, 2, BitConverter.GetBytes(sector)),
                app is null ? new(ChainBlockStatus.NullPointer, 1, []) : new(ChainBlockStatus.Ok, 2, BitConverter.GetBytes(Table.SaveAppTaskFunction)),
                app is null ? new(ChainBlockStatus.NullPointer, 1, []) : new(ChainBlockStatus.Ok, 3, BitConverter.GetBytes(app.Value)),
            ];

            private static GameSnapshot Menu(int state) => new(GameScreen.FieldTask, null, null, null, Table.StartMenuTask, StartMenuState: state);
        }

        private static GameState Hatched()
        {
            GameState state = new() { Profile = FakeBot.DefaultProfile() };
            state.State.Push(EventState.Running);
            state.TargetPokemon = new PersistPokemonData { PokemonData = new PokemonData { PID = 0x00010001 }, Phase = "", GameFileName = "" };
            return state;
        }

        [Fact]
        public async Task SaveShiny_SavesThenRecordsAndCompletes()
        {
            SavingGame game = new();
            FakeBot bot = game.Bot;
            GameState state = Hatched();
            PersistPokemonData shiny = state.TargetPokemon!;
            List<(PersistPokemonData Caught, int PressesBefore)> caught = [];

            string? stop = await HgssPrimoEggEvent.SaveShinyAsync(state, bot, Table, p => { caught.Add((p, game.Presses.Count)); return Task.CompletedTask; },
                Stale, Stale, NullLogger.Instance);

            Assert.Null(stop);
            Assert.Equal([SaveTouch, SaveA, SaveA, SaveB], game.Presses);
            var (record, pressesBefore) = Assert.Single(caught);
            Assert.Same(shiny, record);
            Assert.Equal(4, pressesBefore);
            Assert.Equal(EventState.Complete, state.State.Peek());
            Assert.Null(state.TargetPokemon);
        }

        [Fact]
        public async Task SaveShiny_AFailedGateParksAndRecordsNothing()
        {
            SavingGame game = new(takesSecondA: false);
            FakeBot bot = game.Bot;
            GameState state = Hatched();
            int caught = 0;

            string? stop = await HgssPrimoEggEvent.SaveShinyAsync(state, bot, Table, _ => { caught++; return Task.CompletedTask; },
                Stale, Stale, NullLogger.Instance);

            Assert.StartsWith("Waited for the save counter to rise to 23 after the second A;", stop);
            Assert.Equal([SaveTouch, SaveA, SaveA], game.Presses);
            Assert.DoesNotContain(MacroRegistry.Instance.GetMacro(GameFlavor.HGSS, "SoftReset"), game.Presses);
            Assert.Equal(0, caught);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(0x00010001u, state.TargetPokemon!.PokemonData.PID);
        }

        [Fact]
        public async Task SaveShiny_TheEmulatorTimesOut_ParksAndRecordsNothing()
        {
            FakeBot bot = new(Task.CompletedTask) { ChainBlocks = _ => throw FakeBot.HttpClientTimeoutAfterRetries(), State = new ScriptedReader(FieldFree) };
            GameState state = Hatched();
            int caught = 0;

            string? stop = await HgssPrimoEggEvent.SaveShinyAsync(state, bot, Table, _ => { caught++; return Task.CompletedTask; },
                Stale, Stale, NullLogger.Instance);

            Assert.StartsWith("The emulator did not answer during the save (TaskCanceledException:", stop);
            Assert.Equal(0, caught);
            Assert.Equal(EventState.Waiting, state.State.Peek());
            Assert.Equal(0x00010001u, state.TargetPokemon!.PokemonData.PID);
        }

        [Fact]
        public async Task SaveShiny_OnResumeFromAFreeFieldIsTheSaveAlone()
        {
            SavingGame game = new();
            FakeBot bot = game.Bot;
            // Parked, then Resume: the top swapped from Waiting to Resume and to Running, the shiny kept.
            GameState state = Hatched();
            state.SwapState(EventState.Waiting);
            state.SwapState(EventState.Resume);
            state.SwapState(EventState.Running);
            int caught = 0;

            string? stop = await HgssPrimoEggEvent.SaveShinyAsync(state, bot, Table, _ => { caught++; return Task.CompletedTask; },
                Stale, Stale, NullLogger.Instance);

            Assert.Null(stop);
            Assert.Equal([SaveTouch, SaveA, SaveA, SaveB], game.Presses);
            Assert.Equal(1, caught);
            Assert.Equal(EventState.Complete, state.State.Peek());
        }

        [Fact]
        public async Task OnTheLineAfterTheWalkPasses()
        {
            FakeMemoryClient memory = new();
            Stand(memory, 73, 469, 258, Direction.Up);

            await HgssPrimoEggEvent.CheckOnLineAsync(new HgssOverworldReader(memory, Table), PrimoEggConfig.Load(PrimoEggConfig.DefaultPath),
                EventState.DecideOverworldAction, CancellationToken.None);
        }

        [Theory]
        // The route abandoned after the blocked-segment retries: the navigator still hands back DecideOverworldAction.
        [InlineData(EventState.DecideOverworldAction, 73, 489, 264,
            "The walk to the line stopped at map 73, tile (489, 264), the navigator in DecideOverworldAction; the line starts at map 73, tile (469, 258).")]
        // A stale-timeout the navigator parked on.
        [InlineData(EventState.Waiting, 73, 489, 264,
            "The walk to the line stopped at map 73, tile (489, 264), the navigator in Waiting; the line starts at map 73, tile (469, 258).")]
        // No path.
        [InlineData(EventState.Complete, 158, 12, 12,
            "The walk to the line stopped at map 158, tile (12, 12), the navigator in Complete; the line starts at map 73, tile (469, 258).")]
        public async Task AWalkTheNavigatorStoppedNamesWhereItEnded(EventState navigatorState, int map, int x, int y, string expected)
        {
            FakeMemoryClient memory = new();
            Stand(memory, map, x, y, Direction.Up);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => HgssPrimoEggEvent.CheckOnLineAsync(
                new HgssOverworldReader(memory, Table), PrimoEggConfig.Load(PrimoEggConfig.DefaultPath), navigatorState, CancellationToken.None));

            Assert.Equal(expected, ex.Message);
        }

        [Theory]
        [InlineData(4, true)]
        [InlineData(23, false)]
        public async Task PlanLeaves_AsksOnTheClockReadAfterTheReset_AndPressesNothing(int hour, bool picksAnother)
        {
            List<string> pressed = [];
            FakeBot bot = new(Task.CompletedTask)
            {
                ChainBlocks = _ => [new(ChainBlockStatus.Ok, 0, [.. BitConverter.GetBytes(4u), .. BitConverter.GetBytes((uint)hour)]), new(ChainBlockStatus.NullPointer, 0, [])],
                Pressed = pressed.Add,
            };
            bot.State = new HgssFieldSystemStateReader(bot, Table);
            List<(DayOfWeek, int)> asked = [];

            bool leaves = await HgssPrimoEggEvent.PlanLeavesAsync(bot, (weekday, h) => { asked.Add((weekday, h)); return picksAnother; }, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(picksAnother, leaves);
            Assert.Equal([(DayOfWeek.Thursday, hour)], asked);
            Assert.Empty(pressed);
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public void ParkOnFullParty_SixParksInWaitingAndNothingIsPressed()
        {
            GameState state = new() { Profile = FakeBot.DefaultProfile() };
            state.State.Push(EventState.Running);

            Assert.True(HgssPrimoEggEvent.ParkOnFullParty(state, 6, NullLogger.Instance));
            Assert.Equal([EventState.Waiting], state.State);
        }

        [Fact]
        public void ParkOnFullParty_FiveGoesOn()
        {
            GameState state = new() { Profile = FakeBot.DefaultProfile() };
            state.State.Push(EventState.Running);

            Assert.False(HgssPrimoEggEvent.ParkOnFullParty(state, 5, NullLogger.Instance));
            Assert.Equal([EventState.Running], state.State);
        }

        [Fact]
        public void PartyFull_IsStartsSentence()
        {
            Assert.Equal("Party is full (6/6). The egg needs a free party slot or the NPC will not hand it over. Deposit or release a pokemon before starting this hunt.",
                BotService.PartyFull(6));
        }

        // The fake parser reads the species from the first two bytes and the IV word, whose bit 30 is the egg flag,
        // from the next four.
        private sealed class SpeciesParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => new() { Species = BitConverter.ToUInt16(raw, 0), IVs = BitConverter.ToUInt32(raw, 2) };
        }

        private static byte[] Member(ushort species, bool egg = false) => [.. BitConverter.GetBytes(species), .. BitConverter.GetBytes(egg ? 1u << 30 : 0u)];

        private static FakeBot PartyBot(List<string> presses, params byte[][] party)
        {
            GameProfile profile = new(GameFlavor.HGSS, new GameCapabilities(false, false, false, false, true, false, false, false), [0], (_, _) => Table,
                new SpeciesParser(), battleParser: null);
            return new FakeBot(Task.CompletedTask, profile) { Pressed = presses.Add, PartyBlocks = party };
        }

        private static GameState RunningState()
        {
            GameState state = new() { Profile = FakeBot.DefaultProfile() };
            state.State.Push(EventState.Running);
            return state;
        }

        // The walk the start begins with; the tests that refuse prove it is never reached.
        private sealed class WalkReached : Exception;

        private static Task<string?> StartAsync(GameState state, FakeBot bot, bool inPlan, Action walked)
            => HgssPrimoEggEvent.StartAsync(state, bot, Table, new PokemonStateReader(), Slugma, inPlan, () =>
            {
                walked();
                throw new WalkReached();
            }, NullLogger.Instance, CancellationToken.None);

        [Fact]
        public async Task Start_SlugmaEggInParty_StopsWithTheSentence_AndNothingIsPressed()
        {
            List<string> presses = [];
            FakeBot bot = PartyBot(presses, Member(25), Member(218, egg: true));
            int walks = 0;

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(RunningState(), bot, inPlan: false, () => walks++));

            Assert.Equal(HgssPrimoEggEvent.Received, ex.Message);
            Assert.Empty(presses);
            Assert.Equal(0, walks);
        }

        [Fact]
        public async Task Start_HatchedSlugmaInAPlan_ParksInWaiting_NothingSaved()
        {
            List<string> presses = [];
            FakeBot bot = PartyBot(presses, Member(25), Member(218));
            GameState state = RunningState();
            int walks = 0;

            string? parked = await StartAsync(state, bot, inPlan: true, () => walks++);

            Assert.Equal(HgssPrimoEggEvent.Received, parked);
            Assert.Equal([EventState.Waiting], state.State);
            Assert.Empty(presses);
            Assert.Equal(0, walks);
        }

        [Fact]
        public async Task Start_FiveAndAnEggInAPlan_ParksWithTheReceivedSentenceNotPartyFull()
        {
            List<string> presses = [];
            FakeBot bot = PartyBot(presses, Member(25), Member(152), Member(155), Member(158), Member(161), Member(218, egg: true));
            int walks = 0;

            string? parked = await StartAsync(RunningState(), bot, inPlan: true, () => walks++);

            Assert.Equal(HgssPrimoEggEvent.Received, parked);
            Assert.Empty(presses);
            Assert.Equal(0, walks);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Start_FailedPartyRead_ThrowsAndNothingIsPressed(bool inPlan)
        {
            List<string> presses = [];
            FakeBot bot = PartyBot(presses);
            bot.PartyReadError = new InvalidOperationException("the party read failed");
            int walks = 0;

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(RunningState(), bot, inPlan, () => walks++));

            Assert.Equal("the party read failed", ex.Message);
            Assert.Empty(presses);
            Assert.Equal(0, walks);
        }

        [Fact]
        public async Task Start_NoSlugma_GoesOnToTheWalk()
        {
            List<string> presses = [];
            FakeBot bot = PartyBot(presses, Member(25), Member(152), Member(155), Member(158), Member(161));
            int walks = 0;

            await Assert.ThrowsAsync<WalkReached>(() => StartAsync(RunningState(), bot, inPlan: true, () => walks++));

            Assert.Equal(1, walks);
        }
    }
}
