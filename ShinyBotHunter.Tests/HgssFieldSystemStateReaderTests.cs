using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;

namespace ShinyBotHunter.Tests
{
    public class HgssFieldSystemStateReaderTests
    {
        private static readonly HgssPointerService Table = new();

        // Where each struct of the chain sits in these tests; any in-range values work.
        private const uint Fs = 0x02100000;
        private const uint Sub0 = 0x02110000;
        private const uint App = 0x02120000;
        private const uint Bs = 0x02130000;
        private const uint Ctx = 0x02140000;
        private const uint Taskman = 0x02150000;
        private const uint Getter = 0x02160000;
        private const uint Setup = 0x02170000;
        private const uint Evo = 0x02180000;
        private const uint Env = 0x02190000;
        private const uint ScriptCtx0 = 0x021A0000;
        private const uint ScriptCtx1 = 0x021B0000;
        private const uint Summary = 0x021C0000;
        private const uint PrinterTask = 0x021D0000;
        private const uint Printer = 0x021E0000;

        private const uint OutOfRange = 0x02400000;

        // Values from pointer-discovery.md, "Field scripts".
        private const uint RunScripts = 0x0203FF45;
        private const uint Magic = 222271;
        private const uint Printing = 0x021EF349;
        private const uint WaitStd = 0x02040BCD;
        private const uint MenuChoice = 0x020477C1;
        private const uint HealAnimation = 0x0224BB91;
        private const uint StartMenu = 0x0203BEF1;

        // The pointer parameters say what each hop holds; the structs stay at the addresses above. The fake
        // answers a zero pointer with NullPointer and OutOfRange with OutOfRange. The defaults are the free field.
        private static FakeMemoryClient Memory(
            uint fs = Fs, uint sub0 = Sub0, uint app = 0, uint paused = 0,
            uint taskman = 0, uint mapReady = 1, uint taskFunction = 0,
            uint ovyId = 12, uint state = 9, uint bs = Bs, byte outcome = 0,
            uint ctx = Ctx, uint command = 0, byte sel = 0, uint script = 0,
            uint getter = 0, uint getterState = 0,
            uint setup = Setup, uint evo = Evo, byte evoState = 0, uint summary = 0, uint summaryState = 0,
            uint env = Env, uint envCheck = Magic, ushort scriptId = 0,
            uint scriptCtx0 = 0, byte mode0 = 0, uint native0 = 0,
            uint scriptCtx1 = 0, byte mode1 = 0, uint native1 = 0,
            uint printerTask = 0, byte printerState = 0, byte evoPrinter = 0, byte envPrinter = 0, byte partyMonIndex = 0,
            uint appInit = 0, ushort startMenuState = 0, uint printerCursor = 0)
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(fs));
            memory.Place(At(Fs, Table.AppSlotsOffset), BitConverter.GetBytes(sub0));
            memory.Place(At(Fs, Table.TaskManagerOffset), BitConverter.GetBytes(taskman));
            memory.Place(At(Fs, Table.MapReadyOffset), BitConverter.GetBytes(mapReady));
            memory.Place(At(Sub0, Table.SubAppOffset), BitConverter.GetBytes(app));
            memory.Place(At(Sub0, Table.PausedOffset), BitConverter.GetBytes(paused));
            memory.Place(At(Taskman, Table.TaskFunctionOffset), BitConverter.GetBytes(taskFunction));
            memory.Place(At(App, 0), BitConverter.GetBytes(appInit));
            memory.Place(At(App, Table.AppOverlayIdOffset), BitConverter.GetBytes(ovyId));
            memory.Place(At(App, Table.AppStateOffset), BitConverter.GetBytes(state));
            memory.Place(At(App, Table.AppSetupOffset), BitConverter.GetBytes(setup));
            memory.Place(At(App, Table.BattleSystemOffset), BitConverter.GetBytes(bs));
            memory.Place(At(Setup, Table.EvolutionTaskOffset), BitConverter.GetBytes(evo));
            memory.Place(At(Evo, Table.EvolutionStateOffset), [evoState]);
            memory.Place(At(Evo, Table.EvolutionSummaryOffset), BitConverter.GetBytes(summary));
            memory.Place(At(Summary, Table.OverlayProcStateOffset), BitConverter.GetBytes(summaryState));
            memory.Place(At(Bs, Table.BattleContextOffset), BitConverter.GetBytes(ctx));
            memory.Place(At(Bs, Table.OutcomeOffset), [outcome]);
            memory.Place(At(Ctx, Table.MenuStateOffset), [sel]);
            memory.Place(At(Ctx, Table.ServerCommandOffset), BitConverter.GetBytes(command));
            memory.Place(At(Ctx, Table.ScriptFileOffset), BitConverter.GetBytes(script));
            memory.Place(At(Ctx, Table.GetterOffset), BitConverter.GetBytes(getter));
            memory.Place(At(Getter, Table.GetterStateOffset), BitConverter.GetBytes(getterState));
            memory.Place(At(Taskman, Table.ScriptEnvironmentOffset), BitConverter.GetBytes(env));
            memory.Place(At(Env, Table.ScriptEnvironmentCheckOffset), BitConverter.GetBytes(envCheck));
            memory.Place(At(Env, Table.ScriptIdOffset), BitConverter.GetBytes(scriptId));
            memory.Place(At(Env, Table.ScriptContextsOffset), BitConverter.GetBytes(scriptCtx0));
            memory.Place(At(Env, Table.ScriptContextsOffset + 4), BitConverter.GetBytes(scriptCtx1));
            memory.Place(At(ScriptCtx0, Table.ScriptContextModeOffset), [mode0]);
            memory.Place(At(ScriptCtx0, Table.ScriptContextNativeOffset), BitConverter.GetBytes(native0));
            memory.Place(At(ScriptCtx1, Table.ScriptContextModeOffset), [mode1]);
            memory.Place(At(ScriptCtx1, Table.ScriptContextNativeOffset), BitConverter.GetBytes(native1));
            memory.Place(Table.TextPrinterTasks, BitConverter.GetBytes(printerTask));
            memory.Place(At(PrinterTask, Table.TextPrinterTaskDataOffset), BitConverter.GetBytes(Printer));
            memory.Place(At(Printer, Table.TextPrinterStateOffset), [printerState]);
            memory.Place(At(Printer, Table.TextPrinterCurrentCharOffset), BitConverter.GetBytes(printerCursor));
            memory.Place(At(Evo, Table.EvolutionPrinterOffset), [evoPrinter]);
            memory.Place(At(Env, Table.ScriptPrinterOffset), [envPrinter]);
            memory.Place(At(Env, Table.StartMenuStateOffset), BitConverter.GetBytes(startMenuState));
            // app + 0x1C is the BattleSystem in a battle and the app's data otherwise; the tests place both at Bs.
            memory.Place(At(Bs, Table.PartyMenuMonIndexOffset), [partyMonIndex]);
            return memory;
        }

        private static uint At(uint pointer, int offset) => (uint)(pointer + offset);

        private static async Task<GameSnapshot> SnapshotOf(FakeMemoryClient memory)
        {
            GameSnapshot snapshot = await new HgssFieldSystemStateReader(memory, Table).ReadAsync(CancellationToken.None);
            Assert.Equal(0, Assert.Single(memory.ChainReads).RetryFrames);
            Assert.Empty(memory.ByteReads);
            Assert.Empty(memory.UIntReads);
            Assert.Empty(memory.PointerReads);
            return snapshot;
        }

        [Fact]
        public async Task FieldFree()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory());

            Assert.Equal(new GameSnapshot(GameScreen.FieldFree, null, null, null, null), snapshot);
        }

        [Theory]
        [InlineData(0u, (ushort)0x8000, (ushort)0x8000, true, "free, fractions 0x8000 0x8000")]
        [InlineData(0u, (ushort)0x8000, (ushort)0x4000, false, "free, fractions 0x8000 0x4000")]
        [InlineData(0u, (ushort)0x4000, (ushort)0x8000, false, "free, fractions 0x4000 0x8000")]
        [InlineData(0u, (ushort)0x0000, (ushort)0x8000, false, "free, fractions 0x0000 0x8000")]
        [InlineData(0x020551B9u, (ushort)0x8000, (ushort)0x8000, false, "not free, fractions 0x8000 0x8000")]
        public async Task StepEndIsTheFreeFieldWithBothFractionsAtTheCentre(uint taskFunction, ushort fx, ushort fy, bool ended, string seen)
        {
            FakeMemoryClient memory = taskFunction == 0 ? Memory() : Memory(taskman: Taskman, taskFunction: taskFunction);
            memory.Place(Table.TrainerX, BitConverter.GetBytes(474u << 16 | fx));
            memory.Place(Table.TrainerY, BitConverter.GetBytes(294u << 16 | fy));

            (bool Ended, string Seen) step = await new HgssFieldSystemStateReader(memory, Table).ReadStepEndAsync(CancellationToken.None);

            Assert.Equal((ended, seen), step);
            Assert.Equal(3, Assert.Single(memory.ChainReads).Blocks.Count);
        }

        [Fact]
        public async Task FieldTask()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(taskman: Taskman, taskFunction: 0x020551B9));

            Assert.Equal(GameScreen.FieldTask, snapshot.Screen);
            Assert.Equal(0x020551B9u, snapshot.TaskFunction);
        }

        [Fact]
        public async Task FieldScript()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(taskman: Taskman, taskFunction: RunScripts, scriptId: 2003,
                scriptCtx0: ScriptCtx0, mode0: 2, native0: Printing));

            Assert.Equal(new GameSnapshot(GameScreen.FieldTask, null, 2003, null, RunScripts, Printing), snapshot);
        }

        [Fact]
        public async Task FieldScriptNativeIsTheInnermostContext()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(taskman: Taskman, taskFunction: RunScripts, scriptId: 1,
                scriptCtx0: ScriptCtx0, mode0: 2, native0: WaitStd, scriptCtx1: ScriptCtx1, mode1: 2, native1: MenuChoice));

            Assert.Equal(new GameSnapshot(GameScreen.FieldTask, null, 1, null, RunScripts, MenuChoice), snapshot);
        }

        [Fact]
        public async Task FieldScriptContextNotInANativeHasNoNative()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(taskman: Taskman, taskFunction: RunScripts, scriptId: 1,
                scriptCtx0: ScriptCtx0, mode0: 2, native0: WaitStd, scriptCtx1: ScriptCtx1, mode1: 1, native1: Printing));

            Assert.Equal(new GameSnapshot(GameScreen.FieldTask, null, 1, null, RunScripts, null), snapshot);
        }

        [Fact]
        public async Task ChildTaskHasNoScriptQualifiers()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(taskman: Taskman, taskFunction: HealAnimation, scriptId: 1,
                scriptCtx0: ScriptCtx0, mode0: 2, native0: WaitStd, scriptCtx1: ScriptCtx1, mode1: 2, native1: Printing));

            Assert.Equal(new GameSnapshot(GameScreen.FieldTask, null, null, null, HealAnimation), snapshot);
        }

        // The idle menu, then the two states while it returns from the party app.
        [Theory]
        [InlineData(3)]
        [InlineData(0x0F)]
        [InlineData(0x11)]
        public async Task StartMenuCarriesItsState(int state)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(taskman: Taskman, taskFunction: StartMenu, startMenuState: (ushort)state));

            Assert.Equal(new GameSnapshot(GameScreen.FieldTask, null, null, null, StartMenu, StartMenuState: state), snapshot);
        }

        [Theory]
        [InlineData(0x020551B9u)]
        [InlineData(HealAnimation)]
        [InlineData(RunScripts)]
        public async Task OtherTasksHaveNoStartMenuState(uint function)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(taskman: Taskman, taskFunction: function, scriptId: 1,
                scriptCtx0: ScriptCtx0, mode0: 2, native0: WaitStd, startMenuState: 3));

            Assert.Equal(GameScreen.FieldTask, snapshot.Screen);
            Assert.Equal(function, snapshot.TaskFunction);
            Assert.Null(snapshot.StartMenuState);
        }

        // The start menu's block is read on every snapshot; on any other screen what it returns changes nothing. On
        // the free field it is always NullPointer: it hops through the taskman word the free field needs at 0.
        [Theory]
        [InlineData("FieldFree", 0u, ChainBlockStatus.NullPointer)]
        [InlineData("ScriptTask", 0u, ChainBlockStatus.NullPointer)]
        [InlineData("ScriptTask", Env, ChainBlockStatus.Ok)]
        [InlineData("Battle", 0u, ChainBlockStatus.NullPointer)]
        [InlineData("Battle", Env, ChainBlockStatus.Ok)]
        [InlineData("OpenApp", 0u, ChainBlockStatus.NullPointer)]
        [InlineData("OpenApp", Env, ChainBlockStatus.Ok)]
        public async Task TheStartMenuBlockChangesNoOtherScreen(string screen, uint env, ChainBlockStatus startMenuBlock)
        {
            (FakeMemoryClient memory, GameSnapshot expected) = screen switch
            {
                "FieldFree" => (Memory(env: env, startMenuState: 0xBEEF),
                    new GameSnapshot(GameScreen.FieldFree, null, null, null, null)),
                // With the environment NULL the script is Transitioning.
                "ScriptTask" => (Memory(taskman: Taskman, taskFunction: RunScripts, env: env, scriptId: 2003,
                        scriptCtx0: ScriptCtx0, mode0: 2, native0: Printing, startMenuState: 0xBEEF),
                    env == 0
                        ? new GameSnapshot(GameScreen.Transitioning, null, null, null, null)
                        : new GameSnapshot(GameScreen.FieldTask, null, 2003, null, RunScripts, Printing)),
                "Battle" => (Memory(app: App, command: 5, sel: 1, taskman: Taskman, env: env, startMenuState: 0xBEEF),
                    new GameSnapshot(GameScreen.BattleMenu, null, null, null, null)),
                // The party menu over the start menu, whose task stays on.
                _ => (Memory(app: App, ovyId: 0xFFFFFFFF, state: 1, appInit: 0x02078E31, taskman: Taskman, taskFunction: StartMenu,
                        env: env, startMenuState: 0xBEEF),
                    new GameSnapshot(GameScreen.OtherApp, null, null, null, null, AppState: 1, PartyMonIndex: 0, AppInit: 0x02078E31)),
            };

            GameSnapshot snapshot = await SnapshotOf(memory);

            Assert.Equal(expected, snapshot);
            ChainBlockResult[] read = await memory.ReadChainBlocksAsync(memory.ChainReads[0].Blocks);
            Assert.Equal(startMenuBlock, read[15].Status);
        }

        [Fact]
        public async Task FieldScriptWithoutTheMagicIsTransitioning()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(taskman: Taskman, taskFunction: RunScripts, envCheck: 0, scriptId: 2003,
                scriptCtx0: ScriptCtx0, mode0: 2, native0: Printing));

            Assert.Equal(new GameSnapshot(GameScreen.Transitioning, null, null, null, null), snapshot);
        }

        [Theory]
        [InlineData(Taskman, 0u, 0u)]
        [InlineData(0u, 1u, 1u)]
        public async Task UnmatchedFieldStateIsTransitioning(uint taskman, uint mapReady, uint paused)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(taskman: taskman, mapReady: mapReady, paused: paused, taskFunction: 0x02055245));

            Assert.Equal(GameScreen.Transitioning, snapshot.Screen);
        }

        [Fact]
        public async Task OtherApp()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, ovyId: 3));

            Assert.Equal(GameScreen.OtherApp, snapshot.Screen);
        }

        [Fact]
        public async Task OtherAppCarriesThePartyMenuStateAndIndex()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, ovyId: 0xFFFFFFFF, state: 15, partyMonIndex: 3));

            Assert.Equal(new GameSnapshot(GameScreen.OtherApp, null, null, null, null, AppState: 15, PartyMonIndex: 3, AppInit: 0), snapshot);
        }

        [Fact]
        public async Task OtherAppCarriesTheAppInit()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, ovyId: 0xFFFFFFFF, state: 1, appInit: 0x12345678));

            Assert.Equal(GameScreen.OtherApp, snapshot.Screen);
            Assert.Equal(0x12345678u, snapshot.AppInit);
        }

        // sinjoh-static.md, "The summary screen": the summary and the context menu differ only by the init function.
        [Theory]
        [InlineData(0x02078E31u, 1)]
        [InlineData(0x02078E31u, 2)]
        [InlineData(0x02088299u, 2)]
        public async Task PartyMenuAndSummaryAreToldApart(uint appInit, int state)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, ovyId: 0xFFFFFFFF, state: (uint)state, appInit: appInit));

            Assert.Equal(GameScreen.OtherApp, snapshot.Screen);
            Assert.Equal(appInit, snapshot.AppInit);
            Assert.Equal(state, snapshot.AppState);
            Assert.Equal(0x02078E31u, Table.PartyMenuInit);
            Assert.Equal(0x02088299u, Table.SummaryInit);
        }

        [Fact]
        public async Task NoAppOpenHasNoAppInit()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(appInit: 0x02078E31));

            Assert.Equal(new GameSnapshot(GameScreen.FieldFree, null, null, null, null), snapshot);
        }

        [Fact]
        public async Task BattleHasNoAppInit()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, ovyId: 12, state: 9, command: 5, sel: 1, appInit: 0x02078E31));

            Assert.Equal(GameScreen.BattleMenu, snapshot.Screen);
            Assert.Null(snapshot.AppInit);
        }

        [Fact]
        public async Task OtherAppWithNullDataHasNoPartyMonIndex()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, ovyId: 0xFFFFFFFF, state: 1, bs: 0));

            Assert.Equal(GameScreen.OtherApp, snapshot.Screen);
            Assert.Equal(1, snapshot.AppState);
            Assert.Null(snapshot.PartyMonIndex);
        }

        [Fact]
        public async Task OtherAppWithDataOutOfRangeIsTransitioning()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, ovyId: 0xFFFFFFFF, state: 1, bs: OutOfRange));

            Assert.Equal(GameScreen.Transitioning, snapshot.Screen);
        }

        [Fact]
        public async Task OtherAppCarriesTheTextPrinter()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, ovyId: 0xFFFFFFFF, state: 17, printerTask: PrinterTask, printerState: 2));

            Assert.Equal(GameScreen.OtherApp, snapshot.Screen);
            Assert.Equal(17, snapshot.AppState);
            Assert.Equal(2, snapshot.TextPrinter);
            Assert.True(snapshot.AtTextArrow());
        }

        [Theory]
        [InlineData(3u)]
        [InlineData(8u)]
        public async Task BattleStarting(uint state)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, state: state));

            Assert.Equal(GameScreen.BattleStarting, snapshot.Screen);
        }

        // A summary app placed outside evo.state 23 is not read.
        [Theory]
        [InlineData(3)]
        [InlineData(21)]
        public async Task Evolution(byte evoState)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, state: 14, evoState: evoState, summary: Summary, summaryState: 8));

            Assert.Equal(GameScreen.Evolution, snapshot.Screen);
            Assert.Equal((int)evoState, snapshot.Prompt);
            Assert.Null(snapshot.SummaryState);
        }

        [Theory]
        [InlineData(8u)]
        [InlineData(9u)]
        public async Task EvolutionForgetMoveList(uint proc)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, state: 14, evoState: 23, summary: Summary, summaryState: proc));

            Assert.Equal(GameScreen.Evolution, snapshot.Screen);
            Assert.Equal(23, snapshot.Prompt);
            Assert.Equal((int)proc, snapshot.SummaryState);
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(6, false)]
        [InlineData(2, true)]
        public async Task EvolutionTextPrinter(byte printerState, bool atArrow)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, state: 14, evoState: 12, printerTask: PrinterTask, printerState: printerState));

            Assert.Equal(GameScreen.Evolution, snapshot.Screen);
            Assert.Equal((int)printerState, snapshot.TextPrinter);
            Assert.Equal(atArrow, snapshot.AtTextArrow());
        }

        [Fact]
        public async Task EvolutionPrinterSlotNullIsNoPrinter()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, state: 14, evoState: 12));

            Assert.Equal(GameScreen.Evolution, snapshot.Screen);
            Assert.Null(snapshot.TextPrinter);
            Assert.Null(snapshot.TextCursor);
        }

        [Fact]
        public async Task EvolutionPrinterInAnotherSlotIsNotReported()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, state: 14, evoState: 12, printerTask: PrinterTask, printerState: 2, evoPrinter: 1,
                printerCursor: 0x022A7966));

            Assert.Equal(GameScreen.Evolution, snapshot.Screen);
            Assert.Null(snapshot.TextPrinter);
            Assert.Null(snapshot.TextCursor);
        }

        [Fact]
        public async Task FieldScriptTextPrinter()
        {
            GameSnapshot slotZero = await SnapshotOf(Memory(taskman: Taskman, taskFunction: RunScripts, scriptId: 2003,
                scriptCtx0: ScriptCtx0, mode0: 2, native0: Printing, printerTask: PrinterTask, printerState: 2, printerCursor: 0x022A7966));
            GameSnapshot otherSlot = await SnapshotOf(Memory(taskman: Taskman, taskFunction: RunScripts, scriptId: 2003,
                scriptCtx0: ScriptCtx0, mode0: 2, native0: Printing, printerTask: PrinterTask, printerState: 2, envPrinter: 1, printerCursor: 0x022A7966));

            Assert.Equal(new GameSnapshot(GameScreen.FieldTask, null, 2003, null, RunScripts, Printing, TextPrinter: 2, TextCursor: 0x022A7966u), slotZero);
            Assert.Equal(new GameSnapshot(GameScreen.FieldTask, null, 2003, null, RunScripts, Printing), otherSlot);
        }

        [Theory]
        [InlineData(PrinterTask, 0)]
        [InlineData(0u, null)]
        public async Task BattleMoveLearnPromptTextPrinter(uint printerTask, int? expected)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 22, script: 276, getter: Getter, getterState: 34, printerTask: printerTask));

            Assert.Equal(GameScreen.BattleMoveLearnPrompt, snapshot.Screen);
            Assert.Equal(34, snapshot.Prompt);
            Assert.Equal(expected, snapshot.TextPrinter);
            Assert.Null(snapshot.TextCursor);
        }

        [Theory]
        [InlineData(PrinterTask, 0)]
        [InlineData(0u, null)]
        public async Task BattleMenuTextPrinter(uint printerTask, int? expected)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 5, sel: 1, printerTask: printerTask));

            Assert.Equal(GameScreen.BattleMenu, snapshot.Screen);
            Assert.Equal(expected, snapshot.TextPrinter);
            Assert.Null(snapshot.TextCursor);
        }

        // The current character beside the printer at the arrow on every screen with the printer; null while it draws.
        [Theory]
        [InlineData("Evolution", 2, 0x022A7966u)]
        [InlineData("Evolution", 0, null)]
        [InlineData("FieldScript", 2, 0x022A7966u)]
        [InlineData("FieldScript", 0, null)]
        [InlineData("BattleMenu", 2, 0x022A7966u)]
        [InlineData("BattleMenu", 0, null)]
        [InlineData("BattleMoveLearnPrompt", 2, 0x022A7966u)]
        [InlineData("BattleMoveLearnPrompt", 0, null)]
        [InlineData("OtherApp", 2, 0x022A7966u)]
        [InlineData("OtherApp", 0, null)]
        public async Task TextCursorBesideTheTextPrinter(string screen, byte printerState, uint? expected)
        {
            FakeMemoryClient memory = screen switch
            {
                "Evolution" => Memory(app: App, state: 14, evoState: 12, printerTask: PrinterTask, printerState: printerState, printerCursor: 0x022A7966),
                "FieldScript" => Memory(taskman: Taskman, taskFunction: RunScripts, scriptId: 2003, scriptCtx0: ScriptCtx0, mode0: 2, native0: Printing,
                    printerTask: PrinterTask, printerState: printerState, printerCursor: 0x022A7966),
                "BattleMenu" => Memory(app: App, command: 5, sel: 1, printerTask: PrinterTask, printerState: printerState, printerCursor: 0x022A7966),
                "BattleMoveLearnPrompt" => Memory(app: App, command: 22, script: 276, getter: Getter, getterState: 34, printerTask: PrinterTask,
                    printerState: printerState, printerCursor: 0x022A7966),
                _ => Memory(app: App, ovyId: 0xFFFFFFFF, state: 17, printerTask: PrinterTask, printerState: printerState, printerCursor: 0x022A7966),
            };

            GameSnapshot snapshot = await SnapshotOf(memory);

            Assert.Equal(screen == "FieldScript" ? GameScreen.FieldTask : Enum.Parse<GameScreen>(screen), snapshot.Screen);
            Assert.Equal((int)printerState, snapshot.TextPrinter);
            Assert.Equal(expected, snapshot.TextCursor);
        }

        [Fact]
        public async Task TextPrinterOnlyOnItsScreens()
        {
            GameSnapshot moveList = await SnapshotOf(Memory(app: App, command: 5, sel: 4, printerTask: PrinterTask, printerState: 2, printerCursor: 0x022A7966));
            GameSnapshot free = await SnapshotOf(Memory(printerTask: PrinterTask, printerState: 2, printerCursor: 0x022A7966));

            Assert.Equal(GameScreen.BattleMoveList, moveList.Screen);
            Assert.Null(moveList.TextPrinter);
            Assert.Null(moveList.TextCursor);
            Assert.Equal(GameScreen.FieldFree, free.Screen);
            Assert.Null(free.TextPrinter);
            Assert.Null(free.TextCursor);
        }

        // State 13 is the evolution check every battle end passes through, seen on a flee.
        [Theory]
        [InlineData(10u, 1, BattleOutcome.Won)]
        [InlineData(13u, 5, BattleOutcome.Fled)]
        public async Task BattleOverAfterMainState(uint state, byte outcome, BattleOutcome expected)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, state: state, outcome: outcome));

            Assert.Equal(GameScreen.BattleOver, snapshot.Screen);
            Assert.Equal(expected, snapshot.Outcome);
        }

        [Fact]
        public async Task BattleOverOnCommand45()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 45, outcome: 5));

            Assert.Equal(GameScreen.BattleOver, snapshot.Screen);
            Assert.Equal(BattleOutcome.Fled, snapshot.Outcome);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(0x45)]
        [InlineData(0x85)]
        [InlineData(6)]
        public async Task OutcomeOutsideOneToFiveIsNull(byte outcome)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 45, outcome: outcome));

            Assert.Equal(GameScreen.BattleOver, snapshot.Screen);
            Assert.Null(snapshot.Outcome);
        }

        [Fact]
        public async Task BattleScript()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 22, script: 6));

            Assert.Equal(GameScreen.BattleScript, snapshot.Screen);
            Assert.Equal(6, snapshot.Script);
        }

        [Fact]
        public async Task BattleMenu()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 5, sel: 1));

            Assert.Equal(GameScreen.BattleMenu, snapshot.Screen);
        }

        [Fact]
        public async Task BattleMoveList()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 5, sel: 4));

            Assert.Equal(GameScreen.BattleMoveList, snapshot.Screen);
        }

        [Fact]
        public async Task BattleMessage()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 5, sel: 15));

            Assert.Equal(GameScreen.BattleMessage, snapshot.Screen);
        }

        [Theory]
        [InlineData(11u)]
        [InlineData(13u)]
        public async Task BattleExpPrompt(uint getterState)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 8, getter: Getter, getterState: getterState));

            Assert.Equal(GameScreen.BattleExpPrompt, snapshot.Screen);
            Assert.Equal((int)getterState, snapshot.Prompt);
        }

        [Theory]
        [InlineData(21u)]
        [InlineData(23u)]
        [InlineData(34u)]
        public async Task BattleMoveLearnPrompt(uint getterState)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 8, getter: Getter, getterState: getterState));

            Assert.Equal(GameScreen.BattleMoveLearnPrompt, snapshot.Screen);
            Assert.Equal((int)getterState, snapshot.Prompt);
        }

        [Theory]
        [InlineData(8u, 0)]
        [InlineData(5u, 14)]
        public async Task BattleTurn(uint command, byte sel)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: command, sel: sel));

            Assert.Equal(GameScreen.BattleTurn, snapshot.Screen);
        }

        [Fact]
        public async Task OtherGetterStateFallsThrough()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 5, sel: 1, getter: Getter, getterState: 4));

            Assert.Equal(GameScreen.BattleMenu, snapshot.Screen);
        }

        [Fact]
        public async Task Command45BeatsScriptAndGetter()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 45, script: 6, getter: Getter, getterState: 11, outcome: 1));

            Assert.Equal(GameScreen.BattleOver, snapshot.Screen);
        }

        [Theory]
        [InlineData(11u, GameScreen.BattleExpPrompt)]
        [InlineData(13u, GameScreen.BattleExpPrompt)]
        [InlineData(21u, GameScreen.BattleMoveLearnPrompt)]
        [InlineData(34u, GameScreen.BattleMoveLearnPrompt)]
        public async Task GetterPromptBeatsScript(uint getterState, GameScreen expected)
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 22, script: 276, getter: Getter, getterState: getterState));

            Assert.Equal(expected, snapshot.Screen);
            Assert.Equal((int)getterState, snapshot.Prompt);
        }

        [Fact]
        public async Task ScriptWhenGetterIsNotAtAPrompt()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 22, script: 276, getter: Getter, getterState: 4));

            Assert.Equal(GameScreen.BattleScript, snapshot.Screen);
            Assert.Equal(276, snapshot.Script);
        }

        [Fact]
        public async Task GetterBeatsMenu()
        {
            GameSnapshot snapshot = await SnapshotOf(Memory(app: App, command: 5, sel: 1, getter: Getter, getterState: 21));

            Assert.Equal(GameScreen.BattleMoveLearnPrompt, snapshot.Screen);
        }

        [Theory]
        [InlineData("FieldFree", GameScreen.FieldFree)]
        [InlineData("FieldTask", GameScreen.FieldTask)]
        [InlineData("FieldScript", GameScreen.FieldTask)]
        [InlineData("BattleMenu", GameScreen.BattleMenu)]
        [InlineData("BattleMoveList", GameScreen.BattleMoveList)]
        [InlineData("BattleExpPrompt", GameScreen.BattleExpPrompt)]
        [InlineData("BattleOverOnCommand45", GameScreen.BattleOver)]
        [InlineData("BattleOverAfterMainState", GameScreen.BattleOver)]
        [InlineData("Evolution", GameScreen.Evolution)]
        public async Task OneRequestOnEveryScreen(string screen, GameScreen expected)
        {
            FakeMemoryClient memory = screen switch
            {
                "FieldFree" => Memory(),
                "FieldTask" => Memory(taskman: Taskman, taskFunction: 0x020551B9),
                "FieldScript" => Memory(taskman: Taskman, taskFunction: RunScripts, scriptId: 2003, scriptCtx0: ScriptCtx0, mode0: 2, native0: Printing),
                "BattleMenu" => Memory(app: App, command: 5, sel: 1),
                "BattleMoveList" => Memory(app: App, command: 5, sel: 4),
                "BattleExpPrompt" => Memory(app: App, command: 8, getter: Getter, getterState: 11),
                "BattleOverOnCommand45" => Memory(app: App, command: 45, outcome: 5),
                "BattleOverAfterMainState" => Memory(app: App, state: 10, outcome: 1),
                _ => Memory(app: App, state: 14),
            };

            GameSnapshot snapshot = await SnapshotOf(memory);

            Assert.Equal(expected, snapshot.Screen);
        }

        // The spec's block table, written out as literals so a mixed-up member shows here.
        [Fact]
        public async Task RequestIsTheSixteenBlocksOfTheWalk()
        {
            FakeMemoryClient memory = Memory();

            await SnapshotOf(memory);

            IReadOnlyList<ChainBlockRequest> blocks = memory.ChainReads[0].Blocks;
            Assert.Equal([.. Enumerable.Repeat(0x021D4158u, 13), 0x021D1F74u, 0x021D4158u, 0x021D4158u], blocks.Select(block => block.Anchor));
            Assert.Equal(
                new int[][]
                {
                    [0], [0, 0], [0x10, 0], [0, 4, 0], [0, 4, 0x1C, 0x30, 0], [0, 4, 0x1C, 0x30, 0x178, 0x28], [0, 4, 0x1C, 0x2420], [0, 4, 0x18, 0x198, 0],
                    [0x10, 0x0C, 0], [0x10, 0x0C, 0x38, 0], [0x10, 0x0C, 0x3C, 0], [0x10, 0x0C, 0x40, 0], [0, 4, 0x18, 0x198, 0x38, 0x14],
                    [0x10, 0], [0, 4, 0x1C, 0xC65], [0x10, 0x0C, 0x26],
                },
                blocks.Select(block => block.Hops));
            Assert.Equal([0x70, 12, 8, 0x20, 0x17C, 4, 1, 0x66, 0x0C, 8, 8, 8, 4, 0x29, 1, 2], blocks.Select(block => block.Length));
        }

        // ApiHawk's MaxChainBlocks: a request with more blocks is a 400 (docs/specs/hgss-state-reader.md, "Request").
        private const int ApiHawkMaxChainBlocks = 16;

        // The clock and the Repel counter are read at the decision, not here: the snapshot is at the limit.
        [Fact]
        public async Task SnapshotRequestStaysAtSixteenBlocks()
        {
            FakeMemoryClient memory = Memory();
            HgssFieldSystemStateReader reader = new(memory, Table);

            await reader.ReadClockAndRepelAsync(CancellationToken.None);
            await reader.ReadAsync(CancellationToken.None);

            int count = memory.ChainReads[1].Blocks.Count;
            Assert.Equal(16, count);
            Assert.True(count <= ApiHawkMaxChainBlocks);
        }

        // Where the save data and its roamer section sit in the decision read's tests; the offset is the research's.
        private const uint SaveData = 0x02200000;
        private const uint RoamerOffset = 0x68A4;

        // The decision read's memory: the clock, and the section table with the roamer entry at index 21 (entry n has
        // id n, unplaced entries read id 0). saveData 0 leaves FS + 0x0C NULL; fs 0 is the title screen.
        private static FakeMemoryClient DecisionMemory(uint weekday = 5, uint hour = 20, uint fs = Fs, uint saveData = SaveData, byte repelSteps = 150)
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.LiveClock + 0x0C, BitConverter.GetBytes(weekday));
            memory.Place(Table.LiveClock + 0x10, BitConverter.GetBytes(hour));
            memory.Place(Table.Anchor, BitConverter.GetBytes(fs));
            memory.Place(At(Fs, Table.SaveDataOffset), BitConverter.GetBytes(saveData));
            uint roamerEntry = At(SaveData, 0x23014 + 21 * 16);
            memory.Place(roamerEntry, BitConverter.GetBytes(21u));
            memory.Place(roamerEntry + 0x08, BitConverter.GetBytes(RoamerOffset));
            memory.Place(SaveData + 0x10 + RoamerOffset + 0x65, [repelSteps]);
            return memory;
        }

        [Fact]
        public async Task DecisionRead_CarriesTheLiveClock()
        {
            FakeMemoryClient memory = DecisionMemory(weekday: 5, hour: 20);

            (int weekday, int hour, _) = await new HgssFieldSystemStateReader(memory, Table).ReadClockAndRepelAsync(CancellationToken.None);

            Assert.Equal(5, weekday);
            Assert.Equal(20, hour);
            ChainBlockRequest clock = memory.ChainReads[0].Blocks[0];
            Assert.Equal(0x021D1058u + 0x0C, clock.Anchor);
            Assert.Empty(clock.Hops);
            Assert.Equal(8, clock.Length);
        }

        [Fact]
        public async Task DecisionRead_RepelOnTheFirstRead()
        {
            FakeMemoryClient memory = DecisionMemory(repelSteps: 150);

            (_, _, int? first) = await new HgssFieldSystemStateReader(memory, Table).ReadClockAndRepelAsync(CancellationToken.None);

            Assert.Equal(150, first);
            Assert.Equal(2, memory.ChainReads.Count);
            Assert.Equal(42 * 16, memory.ChainReads[0].Blocks[1].Length);
            ChainBlockRequest repel = Assert.Single(memory.ChainReads[1].Blocks);
            Assert.Equal((0x021D4158u, 1), (repel.Anchor, repel.Length));
            Assert.Equal([0x0C, 0x10 + (int)RoamerOffset + 0x65], repel.Hops);
        }

        [Fact]
        public async Task DecisionRead_RepelZeroWithNoRepel()
        {
            HgssFieldSystemStateReader reader = new(DecisionMemory(repelSteps: 0), Table);

            await reader.ReadClockAndRepelAsync(CancellationToken.None);
            (_, _, int? steps) = await reader.ReadClockAndRepelAsync(CancellationToken.None);

            Assert.Equal(0, steps);
        }

        // One read of the table per reader: the bot's reader is made once per Bot.
        [Fact]
        public async Task DecisionRead_SectionTableReadOncePerReader()
        {
            FakeMemoryClient memory = DecisionMemory();
            HgssFieldSystemStateReader reader = new(memory, Table);

            for (int i = 0; i < 5; i++) await reader.ReadClockAndRepelAsync(CancellationToken.None);

            Assert.Equal(6, memory.ChainReads.Count);
            Assert.All(memory.ChainReads.Skip(2), read => Assert.Equal(2, read.Blocks.Count));
            ChainBlockRequest table = memory.ChainReads[0].Blocks[1];
            Assert.Equal((0x021D4158u, 42 * 16), (table.Anchor, table.Length));
            Assert.Equal([0x0C, 0x23014], table.Hops);
            Assert.Single(memory.ChainReads[1].Blocks);
            Assert.All(memory.ChainReads.Skip(1), read =>
            {
                ChainBlockRequest repel = read.Blocks[^1];
                Assert.Equal((0x021D4158u, 1), (repel.Anchor, repel.Length));
                Assert.Equal([0x0C, 0x10 + (int)RoamerOffset + 0x65], repel.Hops);
            });
        }

        // FS + 0x0C NULL, then on the title screen the anchor itself NULL: no Repel steps, the clock still read, and
        // the table asked for again until the save is there.
        [Theory]
        [InlineData(Fs, 0u)]
        [InlineData(0u, SaveData)]
        public async Task DecisionRead_NoSaveData_TableAskedAgain(uint fs, uint saveData)
        {
            FakeMemoryClient memory = DecisionMemory(fs: fs, saveData: saveData);
            HgssFieldSystemStateReader reader = new(memory, Table);

            (int weekday, int hour, int? first) = await reader.ReadClockAndRepelAsync(CancellationToken.None);
            (_, _, int? second) = await reader.ReadClockAndRepelAsync(CancellationToken.None);
            memory.Place(Table.Anchor, BitConverter.GetBytes(Fs));
            memory.Place(At(Fs, Table.SaveDataOffset), BitConverter.GetBytes(SaveData));
            await reader.ReadClockAndRepelAsync(CancellationToken.None);
            (_, _, int? loaded) = await reader.ReadClockAndRepelAsync(CancellationToken.None);

            Assert.Equal((5, 20), (weekday, hour));
            Assert.Null(first);
            Assert.Null(second);
            Assert.Equal(42 * 16, memory.ChainReads[1].Blocks[1].Length);
            Assert.Equal(42 * 16, memory.ChainReads[2].Blocks[1].Length);
            Assert.Equal(150, loaded);
        }

        // A null pointer is a state where the chain allows one (no app, no task, no getter); everywhere
        // else, and for every out-of-range pointer, the snapshot is Transitioning.
        [Theory]
        [InlineData("fs", 0u, GameScreen.Transitioning)]
        [InlineData("fs", OutOfRange, GameScreen.Transitioning)]
        [InlineData("sub0", 0u, GameScreen.Transitioning)]
        [InlineData("sub0", OutOfRange, GameScreen.Transitioning)]
        [InlineData("app", 0u, GameScreen.FieldFree)]
        [InlineData("app", OutOfRange, GameScreen.Transitioning)]
        [InlineData("bs", 0u, GameScreen.Transitioning)]
        [InlineData("bs", OutOfRange, GameScreen.Transitioning)]
        [InlineData("bsAfterMainState", OutOfRange, GameScreen.BattleOver)]
        [InlineData("ctx", 0u, GameScreen.Transitioning)]
        [InlineData("ctx", OutOfRange, GameScreen.Transitioning)]
        [InlineData("taskman", 0u, GameScreen.FieldFree)]
        [InlineData("taskman", OutOfRange, GameScreen.Transitioning)]
        [InlineData("getter", 0u, GameScreen.BattleMenu)]
        [InlineData("getter", OutOfRange, GameScreen.Transitioning)]
        [InlineData("setup", 0u, GameScreen.Transitioning)]
        [InlineData("evo", 0u, GameScreen.Transitioning)]
        [InlineData("evo", OutOfRange, GameScreen.Transitioning)]
        [InlineData("evoAfterEvolution", OutOfRange, GameScreen.BattleOver)]
        [InlineData("evoInBattle", OutOfRange, GameScreen.BattleMenu)]
        [InlineData("summary", 0u, GameScreen.Transitioning)]
        [InlineData("summary", OutOfRange, GameScreen.Transitioning)]
        [InlineData("summaryOutsideList", OutOfRange, GameScreen.Evolution)]
        [InlineData("env", 0u, GameScreen.Transitioning)]
        [InlineData("env", OutOfRange, GameScreen.Transitioning)]
        [InlineData("scriptCtx", 0u, GameScreen.FieldTask)]
        [InlineData("scriptCtx1", OutOfRange, GameScreen.Transitioning)]
        [InlineData("printer", 0u, GameScreen.Evolution)]
        [InlineData("printer", OutOfRange, GameScreen.Transitioning)]
        [InlineData("printerInBattle", OutOfRange, GameScreen.BattleMoveList)]
        [InlineData("printerAtBattleMenu", OutOfRange, GameScreen.Transitioning)]
        [InlineData("printerAtMoveLearnPrompt", OutOfRange, GameScreen.Transitioning)]
        [InlineData("startMenuEnv", 0u, GameScreen.Transitioning)]
        [InlineData("startMenuEnv", OutOfRange, GameScreen.Transitioning)]
        public async Task BadPointerAtEachHop(string hop, uint pointer, GameScreen expected)
        {
            FakeMemoryClient memory = hop switch
            {
                "fs" => Memory(fs: pointer),
                "sub0" => Memory(sub0: pointer),
                "app" => Memory(app: pointer),
                "bs" => Memory(app: App, command: 5, sel: 1, bs: pointer),
                "bsAfterMainState" => Memory(app: App, state: 10, outcome: 1, bs: pointer),
                "ctx" => Memory(app: App, ctx: pointer),
                "taskman" => Memory(taskman: pointer),
                "setup" => Memory(app: App, state: 14, setup: pointer),
                "evo" => Memory(app: App, state: 14, evo: pointer),
                "evoAfterEvolution" => Memory(app: App, state: 13, evo: pointer),
                "evoInBattle" => Memory(app: App, command: 5, sel: 1, evo: pointer),
                "summary" => Memory(app: App, state: 14, evoState: 23, summary: pointer),
                "summaryOutsideList" => Memory(app: App, state: 14, evoState: 21, summary: pointer),
                "env" => Memory(taskman: Taskman, taskFunction: RunScripts, env: pointer, scriptCtx0: ScriptCtx0, mode0: 2, native0: Printing),
                // With 0, all three context pointers are NULL (ctx 2 is never placed).
                "scriptCtx" => Memory(taskman: Taskman, taskFunction: RunScripts, scriptCtx0: pointer, scriptCtx1: pointer),
                "scriptCtx1" => Memory(taskman: Taskman, taskFunction: RunScripts, scriptCtx0: ScriptCtx0, mode0: 2, native0: WaitStd, scriptCtx1: pointer),
                "printer" => Memory(app: App, state: 14, evoState: 12, printerTask: pointer),
                "printerInBattle" => Memory(app: App, command: 5, sel: 4, printerTask: pointer),
                "printerAtBattleMenu" => Memory(app: App, command: 5, sel: 1, printerTask: pointer),
                "startMenuEnv" => Memory(taskman: Taskman, taskFunction: StartMenu, env: pointer),
                "printerAtMoveLearnPrompt" => Memory(app: App, command: 22, script: 276, getter: Getter, getterState: 34, printerTask: pointer),
                _ => Memory(app: App, command: 5, sel: 1, getter: pointer, getterState: 11),
            };

            GameSnapshot snapshot = await SnapshotOf(memory);

            Assert.Equal(expected, snapshot.Screen);
            Assert.Null(snapshot.Outcome);
            Assert.Null(snapshot.Native);
        }
    }
}
