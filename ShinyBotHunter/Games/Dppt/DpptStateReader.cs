using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Games.Dppt
{
    // The chains in docs/research/dppt-starter.md, "The pointer chain", and dppt-training.md, "Memory": the same shape
    // on the three games; what differs is in DpptPointerService.
    public class DpptStateReader : IGameStateReader
    {
        // slots = [FS + 0x00]: +4 launched app, +8 paused.
        private const int SlotsOffset = 0x00;
        private const int LaunchedAppOffset = 0x04;
        private const int PausedOffset = 0x08;

        // task = [FS + 0x10], 0 when no task: +4 function, +0x0C its work.
        private const int TaskOffset = 0x10;
        private const int TaskFunctionOffset = 0x04;
        private const int TaskWorkOffset = 0x0C;

        // app = [slots + 4]: +0x0C overlay id, +0x14 state, +0x18 data ([data + 0x198] the evolution scene), +0x1C work.
        private const int AppOverlayIdOffset = 0x0C;
        private const int AppStateOffset = 0x14;
        private const int AppDataOffset = 0x18;
        private const int AppWorkOffset = 0x1C;
        private const uint EvolutionMain = 14;
        private const int EvolutionSceneOffset = 0x198;
        private const int EvolutionSummaryOffset = 0x38;
        private const int EvolutionStateOffset = 0x64;
        private const byte ForgetMoveList = 23;

        // The starter choice's work: +0x00 step (3 choosing, 4 confirming, 5 done), +0x54 cursor (0 Turtwig, 1
        // Chimchar, 2 Piplup).
        private const int StarterStepOffset = 0x00;
        private const int StarterCursorOffset = 0x54;

        // The battle, valid while the app state is 8 or 9: ctx = [work + 0x30]; the experience task = [ctx + 0x178], 0 when none.
        private const int BattleContextOffset = 0x30;
        private const int BattleMenuByteOffset = 0x00;
        private const int BattleCommandOffset = 0x08;
        private const int BattleScriptArchiveOffset = 0xAC;
        private const int BattleScriptFileOffset = 0xB0;
        private const int ExperienceTaskOffset = 0x178;
        private const int ExperienceStateOffset = 0x28;
        private const uint BattleMain = 9;
        private const uint WaitingForPlayer = 5;
        private const uint ScriptRunning = 21;
        private const byte FightBagPokemonRun = 1;
        private const uint NoArchive = 0;
        private const uint SubscriptArchive = 1;
        private const int OpeningScript = 0;
        private const int ExperienceScript = 276;

        private const int StatBoxGains = 11;
        private const int StatBoxTotals = 13;
        private const int ForgetAMove = 21;
        private const int ChooseMoveToForget = 23;
        private const int GiveUpLearning = 34;

        // The start menu's work: u16 +0x28 cursor, u16 +0x2A state, u8[] +0x30 the items, all 7
        // (MAX_START_MENU_OPTIONS): 5 before the first battle, 6 after, 0 filling the tail ("The save after a shiny").
        private const int StartMenuCursorOffset = 0x28;
        private const int StartMenuStateOffset = 0x2A;
        private const int StartMenuItemsOffset = 0x30;
        private const int StartMenuItems = 7;

        // The field script's work: the magic, u16 the script id, [+0x38] context 0, [+0x3C] context 1, which runs the
        // common script context 0 waits for; context: u8 +1 mode (2 waiting), [+4] the function it waits in.
        private const uint ScriptMagic = 0x3643F;
        private const int ScriptMagicOffset = 0x00;
        private const int ScriptIdOffset = 0x0A;
        private const int ScriptContextOffset = 0x38;
        private const int CommonScriptContextOffset = 0x3C;
        private const int ScriptContextModeOffset = 0x01;
        private const int ScriptContextNativeOffset = 0x04;
        private const byte WaitingInNative = 2;

        private const int PrinterOffset = 0x10;
        private const int PrinterCursorOffset = 0x00;

        // The map and tile from Anchor: u32 map, 4 bytes skipped, i32 x, i32 y (research "Memory").
        private const int MapOffset = 0x00;
        private const int TileXOffset = 0x08;
        private const int TileYOffset = 0x0C;

        // The trailing hop of a block that starts at the struct its last pointer names.
        private const int StructStart = 0;

        private const int FsBlock = 0;
        private const int SlotsBlock = 1;
        private const int TaskBlock = 2;
        private const int TaskWorkBlock = 3;
        private const int ScriptContextBlock = 4;
        private const int AppBlock = 5;
        private const int AppWorkBlock = 6;
        private const int BattleContextBlock = 7;
        private const int TileBlock = 8;
        private const int CommonScriptContextBlock = 9;
        private const int PrinterBlock = 10;
        private const int ExperienceBlock = 11;
        private const int EvolutionBlock = 12;
        private const int SummaryStateBlock = 13;
        private const int SummaryCursorBlock = 14;

        private readonly IMemoryClient memory;
        private readonly DpptPointerService addresses;
        private readonly ChainBlockRequest[] blocks;

        public DpptStateReader(IMemoryClient memory, DpptPointerService addresses)
        {
            this.memory = memory;
            this.addresses = addresses;
            DpptPointerService a = addresses;
            blocks =
            [
                new(a.FieldSystem, [StructStart], a.MapRunningOffset + 4),
                new(a.FieldSystem, [SlotsOffset, StructStart], PausedOffset + 4),
                new(a.FieldSystem, [TaskOffset, StructStart], TaskWorkOffset + 4),
                new(a.FieldSystem, [TaskOffset, TaskWorkOffset, StructStart], CommonScriptContextOffset + 4),
                new(a.FieldSystem, [TaskOffset, TaskWorkOffset, ScriptContextOffset, StructStart], ScriptContextNativeOffset + 4),
                new(a.FieldSystem, [SlotsOffset, LaunchedAppOffset, StructStart], AppWorkOffset + 4),
                new(a.FieldSystem, [SlotsOffset, LaunchedAppOffset, AppWorkOffset, StructStart], StarterCursorOffset + 4),
                new(a.FieldSystem, [SlotsOffset, LaunchedAppOffset, AppWorkOffset, BattleContextOffset, StructStart], BattleScriptFileOffset + 4),
                new(a.Anchor, [a.MapAndTileOffset], TileYOffset + 4),
                new(a.FieldSystem, [TaskOffset, TaskWorkOffset, CommonScriptContextOffset, StructStart], ScriptContextNativeOffset + 4),
                new(a.TextPrinters, [PrinterOffset, StructStart], a.TextPrinterStateOffset + 1),
                new(a.FieldSystem, [SlotsOffset, LaunchedAppOffset, AppWorkOffset, BattleContextOffset, ExperienceTaskOffset, ExperienceStateOffset], 4),
                new(a.FieldSystem, [SlotsOffset, LaunchedAppOffset, AppDataOffset, EvolutionSceneOffset, StructStart], EvolutionStateOffset + 1),
                new(a.FieldSystem, [SlotsOffset, LaunchedAppOffset, AppDataOffset, EvolutionSceneOffset, EvolutionSummaryOffset, AppStateOffset], 4),
                new(a.FieldSystem, [SlotsOffset, LaunchedAppOffset, AppDataOffset, EvolutionSceneOffset, EvolutionSummaryOffset, AppWorkOffset, a.SummaryCursorOffset], 1),
            ];
        }

        // One request, every block from one frame; no retry frames, as on HGSS.
        public async Task<GameSnapshot> ReadAsync(CancellationToken ct)
            => Classify(await memory.ReadChainBlocksAsync(blocks, ct: ct));

        private GameSnapshot Classify(ChainBlockResult[] r)
        {
            // On the title screen and across a reset the field system is NULL.
            if (!Ok(r[FsBlock]) || !Ok(r[SlotsBlock])) return Snapshot(GameScreen.Transitioning);
            byte[] fs = r[FsBlock].Bytes;
            byte[] slots = r[SlotsBlock].Bytes;

            if (U32(slots, LaunchedAppOffset) != 0) return App(r);

            bool mapRunning = U32(fs, addresses.MapRunningOffset) == 1;
            bool hasTask = U32(fs, TaskOffset) != 0;
            if (mapRunning && hasTask) return FieldTask(r);
            if (mapRunning && U32(slots, PausedOffset) == 0) return OnTile(Snapshot(GameScreen.FieldFree), r[TileBlock]);
            return Snapshot(GameScreen.Transitioning);
        }

        private GameSnapshot App(ChainBlockResult[] r)
        {
            if (!Ok(r[AppBlock])) return Snapshot(GameScreen.Transitioning);
            byte[] app = r[AppBlock].Bytes;
            uint overlay = U32(app, AppOverlayIdOffset);
            uint state = U32(app, AppStateOffset);

            if (overlay == addresses.StarterChoiceOverlayId)
            {
                if (!Ok(r[AppWorkBlock])) return Snapshot(GameScreen.Transitioning);
                byte[] work = r[AppWorkBlock].Bytes;
                return Snapshot(GameScreen.StarterChoice) with
                {
                    Prompt = (int)U32(work, StarterCursorOffset),
                    AppState = (int)U32(work, StarterStepOffset),
                };
            }
            if (overlay != addresses.BattleOverlayId) return Snapshot(GameScreen.OtherApp) with { AppState = (int)state };

            if (state == EvolutionMain) return Evolution(r);
            if (state > BattleMain) return Snapshot(GameScreen.BattleOver) with { AppState = (int)state };

            GameSnapshot starting = Snapshot(GameScreen.BattleStarting) with { AppState = (int)state };
            if (state != BattleMain) return starting;
            if (!Ok(r[BattleContextBlock])) return Snapshot(GameScreen.Transitioning);
            byte[] ctx = r[BattleContextBlock].Bytes;
            byte menu = ctx[BattleMenuByteOffset];
            uint command = U32(ctx, BattleCommandOffset);
            uint archive = U32(ctx, BattleScriptArchiveOffset);
            int file = (int)U32(ctx, BattleScriptFileOffset);

            if (archive == SubscriptArchive && file == ExperienceScript && Ok(r[ExperienceBlock]))
            {
                int prompt = (int)U32(r[ExperienceBlock].Bytes, 0);
                if (prompt is StatBoxGains or StatBoxTotals) return Snapshot(GameScreen.BattleExpPrompt) with { Prompt = prompt };
                if (prompt is ForgetAMove or ChooseMoveToForget or GiveUpLearning)
                    return Snapshot(GameScreen.BattleMoveLearnPrompt) with { Prompt = prompt };
            }
            if (command == WaitingForPlayer && menu == FightBagPokemonRun) return Snapshot(GameScreen.BattleMenu);
            // The archive and the file name a script: a move's own (archive 0) and its effect's (30) reuse the file
            // numbers. Until the first turn's scripts the last one is the opening's, or 0 and 0 before it loads.
            if (archive is (NoArchive or SubscriptArchive) && file == OpeningScript && menu < addresses.MoveListMenuByte) return starting;
            if (command == ScriptRunning && archive == SubscriptArchive && file != OpeningScript)
                return Snapshot(GameScreen.BattleScript) with { Script = file };
            if (command == WaitingForPlayer && menu == addresses.MoveListMenuByte) return Snapshot(GameScreen.BattleMoveList);
            return Snapshot(GameScreen.BattleTurn) with { Prompt = menu };
        }

        private GameSnapshot Evolution(ChainBlockResult[] r)
        {
            if (!Ok(r[EvolutionBlock]) || !OkOrNull(r[PrinterBlock])) return Snapshot(GameScreen.Transitioning);
            byte state = r[EvolutionBlock].Bytes[EvolutionStateOffset];
            GameSnapshot evolution = WithPrinter(Snapshot(GameScreen.Evolution) with { Prompt = state }, r[PrinterBlock]);
            if (state != ForgetMoveList) return evolution;
            return evolution with
            {
                SummaryState = Ok(r[SummaryStateBlock]) ? (int)U32(r[SummaryStateBlock].Bytes, 0) : null,
                SummaryCursor = Ok(r[SummaryCursorBlock]) ? r[SummaryCursorBlock].Bytes[0] : null,
            };
        }

        private GameSnapshot FieldTask(ChainBlockResult[] r)
        {
            if (!Ok(r[TaskBlock])) return Snapshot(GameScreen.Transitioning);
            uint function = U32(r[TaskBlock].Bytes, TaskFunctionOffset);
            GameSnapshot task = Snapshot(GameScreen.FieldTask) with { TaskFunction = function };

            if (function == addresses.ScriptTask)
            {
                ChainBlockResult work = r[TaskWorkBlock];
                if (!Ok(work) || U32(work.Bytes, ScriptMagicOffset) != ScriptMagic) return Snapshot(GameScreen.Transitioning);
                ChainBlockResult common = r[CommonScriptContextBlock];
                ChainBlockResult context = common.Status == ChainBlockStatus.NullPointer ? r[ScriptContextBlock] : common;
                if (!OkOrNull(context) || !OkOrNull(r[PrinterBlock])) return Snapshot(GameScreen.Transitioning);
                task = WithPrinter(task, r[PrinterBlock]) with
                {
                    Script = BitConverter.ToUInt16(work.Bytes, ScriptIdOffset),
                    Native = Ok(context) && context.Bytes[ScriptContextModeOffset] == WaitingInNative
                        ? U32(context.Bytes, ScriptContextNativeOffset)
                        : null,
                };
            }
            else if (function == addresses.StartMenuTask)
            {
                if (!Ok(r[TaskWorkBlock])) return Snapshot(GameScreen.Transitioning);
                byte[] work = r[TaskWorkBlock].Bytes;
                task = task with
                {
                    Prompt = BitConverter.ToUInt16(work, StartMenuCursorOffset),
                    StartMenuState = BitConverter.ToUInt16(work, StartMenuStateOffset),
                    MenuEntries = string.Join(',', work[StartMenuItemsOffset..(StartMenuItemsOffset + StartMenuItems)]),
                };
            }
            return OnTile(task, r[TileBlock]);
        }

        // The save data's map and tile; a block that does not read leaves no field screen to report.
        private static GameSnapshot OnTile(GameSnapshot snapshot, ChainBlockResult tile)
        {
            if (!Ok(tile)) return Snapshot(GameScreen.Transitioning);
            byte[] b = tile.Bytes;
            return snapshot with { Tile = ((int)U32(b, MapOffset), BitConverter.ToInt32(b, TileXOffset), BitConverter.ToInt32(b, TileYOffset)) };
        }

        private GameSnapshot WithPrinter(GameSnapshot snapshot, ChainBlockResult printer)
        {
            if (!Ok(printer)) return snapshot;
            GameSnapshot printing = snapshot with { TextPrinter = printer.Bytes[addresses.TextPrinterStateOffset] };
            return printing.AtTextArrow() ? printing with { TextCursor = U32(printer.Bytes, PrinterCursorOffset) } : printing;
        }

        private static bool Ok(ChainBlockResult block) => block.Status == ChainBlockStatus.Ok;

        private static bool OkOrNull(ChainBlockResult block) => block.Status is ChainBlockStatus.Ok or ChainBlockStatus.NullPointer;

        private static uint U32(byte[] bytes, int offset) => BitConverter.ToUInt32(bytes, offset);

        private static GameSnapshot Snapshot(GameScreen screen) => new(screen, null, null, null, null);
    }
}
