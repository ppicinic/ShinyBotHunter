using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;

namespace ShinyBotHunter.Tests
{
    public class DpptStateReaderTests
    {
        // Where each struct of the chain sits in these tests; any in-range values work.
        private const uint Fs = 0x02100000;
        private const uint Slots = 0x02110000;
        private const uint Task = 0x02120000;
        private const uint TaskWork = 0x02130000;
        private const uint ScriptContext = 0x02140000;
        private const uint App = 0x02150000;
        private const uint AppWork = 0x02160000;
        private const uint BattleContext = 0x02170000;
        private const uint TopApp = 0x02190000;
        private const uint CommonContext = 0x021A0000;
        private const uint PrinterTask = 0x021B0000;
        private const uint Printer = 0x021C8000;
        private const uint ExperienceTask = 0x021D0000;
        private const uint AppData = 0x021E0000;
        private const uint Scene = 0x021F0000;
        private const uint Summary = 0x02200000;
        private const uint SummaryWork = 0x02210000;

        // Research "The pointer chain".
        private const uint Magic = 0x3643F;

        private static DpptPointerService TableOf(string table) => table == "Dp" ? DpptPointerService.Dp : DpptPointerService.Pt;

        // The message wait seen on each game, research "The pointer chain", "Script waits seen".
        private static uint MessageWait(string table) => table == "Dp" ? 0x0203A2F1u : 0x02040015u;

        // The pointer parameters say what each hop holds; the structs stay at the addresses above. The fake answers a
        // zero pointer with NullPointer. The defaults are the free field.
        private static FakeMemoryClient Memory(
            DpptPointerService t,
            uint fs = Fs, uint launchedApp = 0, uint paused = 0, uint mapRunning = 1, uint task = 0,
            uint function = 0, uint magic = Magic, uint scriptContext = ScriptContext, byte mode = 0, uint native = 0,
            ushort cursor = 0, ushort startMenuState = 0, byte[]? items = null,
            uint overlay = 0, uint appState = 0, uint step = 0, uint starterCursor = 0,
            uint battleContext = BattleContext, byte menu = 0, uint command = 0,
            uint map = 0, int x = 0, int y = 0,
            ushort scriptId = 0, uint commonContext = 0, byte commonMode = 0, uint commonNative = 0,
            byte? printer = null, uint textCursor = 0,
            uint archive = 0, int file = 0, int? experienceState = null,
            byte? evolutionState = null, uint summary = 0, uint summaryState = 0, byte summaryCursor = 0)
        {
            bool dp = t == DpptPointerService.Dp;
            FakeMemoryClient memory = new();
            memory.Place(t.FieldSystem, BitConverter.GetBytes(fs));
            memory.Place(At(Fs, 0x00), BitConverter.GetBytes(Slots));
            memory.Place(At(Fs, 0x10), BitConverter.GetBytes(task));
            memory.Place(At(Fs, t.MapRunningOffset), BitConverter.GetBytes(mapRunning));
            memory.Place(At(Slots, 0x04), BitConverter.GetBytes(launchedApp));
            memory.Place(At(Slots, 0x08), BitConverter.GetBytes(paused));
            memory.Place(At(Task, 0x04), BitConverter.GetBytes(function));
            memory.Place(At(Task, 0x0C), BitConverter.GetBytes(TaskWork));
            memory.Place(At(TaskWork, 0x00), BitConverter.GetBytes(magic));
            memory.Place(At(TaskWork, 0x38), BitConverter.GetBytes(scriptContext));
            memory.Place(At(ScriptContext, 0x01), [mode]);
            memory.Place(At(ScriptContext, 0x04), BitConverter.GetBytes(native));
            memory.Place(At(TaskWork, 0x28), BitConverter.GetBytes(cursor));
            memory.Place(At(TaskWork, 0x2A), BitConverter.GetBytes(startMenuState));
            memory.Place(At(TaskWork, 0x30), items ?? []);
            memory.Place(At(App, 0x0C), BitConverter.GetBytes(overlay));
            memory.Place(At(App, 0x14), BitConverter.GetBytes(appState));
            memory.Place(At(App, 0x1C), BitConverter.GetBytes(AppWork));
            memory.Place(At(AppWork, 0x00), BitConverter.GetBytes(step));
            memory.Place(At(AppWork, 0x30), BitConverter.GetBytes(battleContext));
            memory.Place(At(AppWork, 0x54), BitConverter.GetBytes(starterCursor));
            memory.Place(At(BattleContext, 0x00), [menu]);
            memory.Place(At(BattleContext, 0x08), BitConverter.GetBytes(command));
            memory.Place(At(TaskWork, 0x0A), BitConverter.GetBytes(scriptId));
            memory.Place(At(TaskWork, 0x3C), BitConverter.GetBytes(commonContext));
            memory.Place(At(CommonContext, 0x01), [commonMode]);
            memory.Place(At(CommonContext, 0x04), BitConverter.GetBytes(commonNative));
            memory.Place(dp ? 0x021C5714u : 0x021C04E0u, BitConverter.GetBytes(printer is null ? 0u : PrinterTask));
            memory.Place(At(PrinterTask, 0x10), BitConverter.GetBytes(Printer));
            memory.Place(At(Printer, 0x00), BitConverter.GetBytes(textCursor));
            memory.Place(At(Printer, dp ? 0x24 : 0x28), [printer ?? 0]);
            memory.Place(At(BattleContext, 0xAC), BitConverter.GetBytes(archive));
            memory.Place(At(BattleContext, 0xB0), BitConverter.GetBytes(file));
            memory.Place(At(BattleContext, 0x178), BitConverter.GetBytes(experienceState is null ? 0u : ExperienceTask));
            memory.Place(At(ExperienceTask, 0x28), BitConverter.GetBytes(experienceState ?? 0));
            memory.Place(At(App, 0x18), BitConverter.GetBytes(AppData));
            memory.Place(At(AppData, 0x198), BitConverter.GetBytes(evolutionState is null ? 0u : Scene));
            memory.Place(At(Scene, 0x38), BitConverter.GetBytes(summary));
            memory.Place(At(Scene, 0x64), [evolutionState ?? 0]);
            memory.Place(At(Summary, 0x14), BitConverter.GetBytes(summaryState));
            memory.Place(At(Summary, 0x1C), BitConverter.GetBytes(SummaryWork));
            memory.Place(At(SummaryWork, dp ? 0x68D : 0x6A5), [summaryCursor]);
            memory.Place(t.Anchor, BitConverter.GetBytes(TopApp));
            memory.Place(At(TopApp, t.MapAndTileOffset), BitConverter.GetBytes(map));
            memory.Place(At(TopApp, t.MapAndTileOffset + 8), BitConverter.GetBytes(x));
            memory.Place(At(TopApp, t.MapAndTileOffset + 12), BitConverter.GetBytes(y));
            return memory;
        }

        private static uint At(uint pointer, int offset) => (uint)(pointer + offset);

        private static async Task<GameSnapshot> SnapshotOf(FakeMemoryClient memory, DpptPointerService t)
        {
            GameSnapshot snapshot = await new DpptStateReader(memory, t).ReadAsync(CancellationToken.None);
            Assert.Equal(0, Assert.Single(memory.ChainReads).RetryFrames);
            return snapshot;
        }

        private static GameSnapshot Screen(GameScreen screen) => new(screen, null, null, null, null);

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task ReadAsync_IsOneRequestOfFifteenBlocks(string table)
        {
            FakeMemoryClient memory = Memory(TableOf(table));

            await SnapshotOf(memory, TableOf(table));

            Assert.Equal(15, memory.ChainReads[0].Blocks.Count);
            Assert.Empty(memory.ByteReads);
            Assert.Empty(memory.UIntReads);
            Assert.Empty(memory.PointerReads);
        }

        // The tiles read on the spike's save tiles, research "Memory".
        [Theory]
        [InlineData("Dp", 334u, 81, 845)]
        [InlineData("Pt", 342u, 113, 854)]
        public async Task FieldFree_CarriesMapAndTile(string table, uint map, int x, int y)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, map: map, x: x, y: y), t);

            Assert.Equal(Screen(GameScreen.FieldFree) with { Tile = ((int)map, x, y) }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task FieldMapNotRunning_IsTransitioning(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, mapRunning: 0), t);

            Assert.Equal(Screen(GameScreen.Transitioning), snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Paused_IsTransitioning(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, paused: 1), t);

            Assert.Equal(Screen(GameScreen.Transitioning), snapshot);
        }

        // The title screen.
        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task NoFieldSystem_IsTransitioning(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, fs: 0), t);

            Assert.Equal(Screen(GameScreen.Transitioning), snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task ScriptTask_WaitingForA_CarriesFunctionAndNative(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, task: Task, function: t.ScriptTask, mode: 2, native: MessageWait(table),
                scriptId: 3, map: 1, x: 2, y: 3), t);

            Assert.Equal(Screen(GameScreen.FieldTask) with
            {
                TaskFunction = t.ScriptTask,
                Script = 3,
                Native = MessageWait(table),
                Tile = (1, 2, 3),
            }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task ScriptTask_ContextNotWaiting_HasNoNative(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, task: Task, function: t.ScriptTask, mode: 0, native: MessageWait(table)), t);

            Assert.Equal(GameScreen.FieldTask, snapshot.Screen);
            Assert.Null(snapshot.Native);
        }

        [Theory]
        [InlineData("Dp", 0x0229859Cu)]
        [InlineData("Pt", 0x022A8502u)]
        public async Task ScriptTask_AtArrow_CarriesIdPrinterAndCursor(string table, uint textCursor)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, task: Task, function: t.ScriptTask, mode: 2, native: MessageWait(table),
                scriptId: 2003, printer: 2, textCursor: textCursor, map: 1, x: 2, y: 3), t);

            Assert.Equal(Screen(GameScreen.FieldTask) with
            {
                TaskFunction = t.ScriptTask,
                Script = 2003,
                Native = MessageWait(table),
                TextPrinter = 2,
                TextCursor = textCursor,
                Tile = (1, 2, 3),
            }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task ScriptTask_Printing_HasNoCursor(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, task: Task, function: t.ScriptTask, printer: 0, textCursor: 0x02290000), t);

            Assert.Equal(0, snapshot.TextPrinter);
            Assert.Null(snapshot.TextCursor);
        }

        [Theory]
        [InlineData("Dp", 0x02039CC9u)]
        [InlineData("Pt", 0x0203F9EDu)]
        public async Task ScriptTask_CommonScript_NativeIsContextOnes(string table, uint commonWait)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, task: Task, function: t.ScriptTask, mode: 2, native: commonWait,
                commonContext: CommonContext, commonMode: 2, commonNative: MessageWait(table)), t);

            Assert.Equal(MessageWait(table), snapshot.Native);
        }

        [Theory]
        [InlineData("Dp", 0x02039CC9u)]
        [InlineData("Pt", 0x0203F9EDu)]
        public async Task ScriptTask_CommonScriptNotWaiting_HasNoNative(string table, uint commonWait)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, task: Task, function: t.ScriptTask, mode: 2, native: commonWait,
                commonContext: CommonContext, commonMode: 1, commonNative: MessageWait(table)), t);

            Assert.Equal(GameScreen.FieldTask, snapshot.Screen);
            Assert.Null(snapshot.Native);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task ScriptTask_WrongMagic_IsTransitioning(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, task: Task, function: t.ScriptTask, magic: 0, mode: 2, native: MessageWait(table)), t);

            Assert.Equal(Screen(GameScreen.Transitioning), snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task StartMenu_CarriesCursorStateAndEntries(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, task: Task, function: t.StartMenuTask, cursor: 3, startMenuState: 1,
                items: [0, 1, 2, 4, 5, 6, 7], map: 1, x: 2, y: 3), t);

            Assert.Equal(Screen(GameScreen.FieldTask) with
            {
                TaskFunction = t.StartMenuTask,
                Prompt = 3,
                StartMenuState = 1,
                MenuEntries = "0,1,2,4,5,6,7",
                Tile = (1, 2, 3),
            }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task OtherTask_CarriesItsFunctionOnly(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, task: Task, function: 0x02050001, mode: 2, native: MessageWait(table),
                cursor: 3, startMenuState: 1, items: [4], map: 1, x: 2, y: 3), t);

            Assert.Equal(Screen(GameScreen.FieldTask) with { TaskFunction = 0x02050001, Tile = (1, 2, 3) }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task StarterChoice_CarriesCursorAndStep(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.StarterChoiceOverlayId, step: 3, starterCursor: 2), t);

            Assert.Equal(Screen(GameScreen.StarterChoice) with { Prompt = 2, AppState = 3 }, snapshot);
        }

        [Theory]
        [InlineData("Dp", 1u, 21u)]
        [InlineData("Dp", 0u, 0u)]
        [InlineData("Pt", 1u, 21u)]
        [InlineData("Pt", 0u, 0u)]
        public async Task Battle_OpeningScript_IsBattleStarting(string table, uint archive, uint command)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: command, menu: 0, archive: archive), t);

            Assert.Equal(Screen(GameScreen.BattleStarting) with { AppState = 9 }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Battle_CommandThree_IsBattleStarting(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 3, menu: 1), t);

            Assert.Equal(Screen(GameScreen.BattleStarting) with { AppState = 9 }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Battle_MenuByteTwo_IsBattleStarting(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 5, menu: 2), t);

            Assert.Equal(Screen(GameScreen.BattleStarting) with { AppState = 9 }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Battle_StateEight_IsBattleStarting(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 8, command: 5, menu: 1), t);

            Assert.Equal(Screen(GameScreen.BattleStarting) with { AppState = 8 }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Battle_StateNineCommandFiveMenuOne_IsBattleMenu(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 5, menu: 1), t);

            Assert.Equal(Screen(GameScreen.BattleMenu), snapshot);
        }

        [Theory]
        [InlineData("Dp", 3)]
        [InlineData("Pt", 4)]
        public async Task Battle_MoveList(string table, byte menu)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 5, menu: menu, archive: 1), t);

            Assert.Equal(Screen(GameScreen.BattleMoveList), snapshot);
        }

        [Theory]
        [InlineData("Dp", 9)]
        [InlineData("Pt", 10)]
        public async Task Battle_PartyScreen(string table, byte menu)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 5, menu: menu, archive: 1), t);

            Assert.Equal(Screen(GameScreen.BattleTurn) with { Prompt = menu }, snapshot);
        }

        [Theory]
        [InlineData("Dp", 13)]
        [InlineData("Pt", 14)]
        public async Task Battle_ChoiceMade(string table, byte menu)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 22, menu: menu, archive: 1), t);

            Assert.Equal(Screen(GameScreen.BattleTurn) with { Prompt = menu }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Battle_BetweenTurns_IsBattleTurn(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 4, menu: 0, archive: 1, file: 293), t);

            Assert.Equal(Screen(GameScreen.BattleTurn) with { Prompt = 0 }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Battle_MenuAfterALevelUp_IsBattleMenu(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 5, menu: 1, archive: 1, file: 276), t);

            Assert.Equal(Screen(GameScreen.BattleMenu), snapshot);
        }

        [Theory]
        [InlineData("Dp", 6)]
        [InlineData("Dp", 9)]
        [InlineData("Dp", 231)]
        [InlineData("Dp", 276)]
        [InlineData("Dp", 4)]
        [InlineData("Pt", 6)]
        [InlineData("Pt", 9)]
        [InlineData("Pt", 231)]
        [InlineData("Pt", 276)]
        [InlineData("Pt", 4)]
        public async Task Battle_ScriptRunning_CarriesItsFile(string table, int file)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 21, menu: 13, archive: 1, file: file), t);

            Assert.Equal(Screen(GameScreen.BattleScript) with { Script = file }, snapshot);
        }

        [Theory]
        [InlineData("Dp", 0u)]
        [InlineData("Dp", 30u)]
        [InlineData("Pt", 0u)]
        [InlineData("Pt", 30u)]
        public async Task Battle_MovesOwnScript_IsBattleTurn(string table, uint archive)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 21, menu: 13, archive: archive, file: 4), t);

            Assert.Equal(Screen(GameScreen.BattleTurn) with { Prompt = 13 }, snapshot);
        }

        [Theory]
        [InlineData("Dp", 11, GameScreen.BattleExpPrompt)]
        [InlineData("Dp", 13, GameScreen.BattleExpPrompt)]
        [InlineData("Dp", 21, GameScreen.BattleMoveLearnPrompt)]
        [InlineData("Dp", 23, GameScreen.BattleMoveLearnPrompt)]
        [InlineData("Dp", 34, GameScreen.BattleMoveLearnPrompt)]
        [InlineData("Pt", 11, GameScreen.BattleExpPrompt)]
        [InlineData("Pt", 13, GameScreen.BattleExpPrompt)]
        [InlineData("Pt", 21, GameScreen.BattleMoveLearnPrompt)]
        [InlineData("Pt", 23, GameScreen.BattleMoveLearnPrompt)]
        [InlineData("Pt", 34, GameScreen.BattleMoveLearnPrompt)]
        public async Task Battle_ExperienceTask_IsItsPrompt(string table, int state, GameScreen screen)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 21, menu: 13, archive: 1, file: 276, experienceState: state), t);

            Assert.Equal(Screen(screen) with { Prompt = state }, snapshot);
        }

        [Theory]
        [InlineData("Dp", 15)]
        [InlineData("Dp", 36)]
        [InlineData("Pt", 15)]
        [InlineData("Pt", 36)]
        public async Task Battle_ExperienceTaskElsewhere_IsScript276(string table, int state)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 21, menu: 13, archive: 1, file: 276, experienceState: state), t);

            Assert.Equal(Screen(GameScreen.BattleScript) with { Script = 276 }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Battle_CatchTask_IsNotAnExperiencePrompt(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, command: 21, menu: 13, archive: 1, file: 11, experienceState: 13), t);

            Assert.Equal(Screen(GameScreen.BattleScript) with { Script = 11 }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Battle_ContextUnreadable_IsTransitioning(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 9, battleContext: 0), t);

            Assert.Equal(Screen(GameScreen.Transitioning), snapshot);
        }

        [Theory]
        [InlineData("Dp", 13u)]
        [InlineData("Dp", 15u)]
        [InlineData("Pt", 13u)]
        [InlineData("Pt", 15u)]
        public async Task Battle_States13And15_AreBattleOver(string table, uint state)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: state), t);

            Assert.Equal(Screen(GameScreen.BattleOver) with { AppState = (int)state }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Evolution_CarriesStatePrinterAndCursor(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 14, evolutionState: 12, printer: 2, textCursor: 0x022A7FA0), t);

            Assert.Equal(Screen(GameScreen.Evolution) with { Prompt = 12, TextPrinter = 2, TextCursor = 0x022A7FA0 }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Evolution_ForgetList_CarriesSummaryStateAndCursor(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 14, evolutionState: 23, summary: Summary, summaryState: 9, summaryCursor: 1), t);

            Assert.Equal(Screen(GameScreen.Evolution) with { Prompt = 23, SummaryState = 9, SummaryCursor = 1 }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Evolution_ForgetListLoading_StaysEvolution(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 14, evolutionState: 23), t);

            Assert.Equal(Screen(GameScreen.Evolution) with { Prompt = 23 }, snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task Evolution_SceneUnreadable_IsTransitioning(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: t.BattleOverlayId, appState: 14), t);

            Assert.Equal(Screen(GameScreen.Transitioning), snapshot);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task OtherOverlay_IsOtherApp(string table)
        {
            DpptPointerService t = TableOf(table);

            GameSnapshot snapshot = await SnapshotOf(Memory(t, launchedApp: App, overlay: 3, appState: 4), t);

            Assert.Equal(Screen(GameScreen.OtherApp) with { AppState = 4 }, snapshot);
        }
    }
}
