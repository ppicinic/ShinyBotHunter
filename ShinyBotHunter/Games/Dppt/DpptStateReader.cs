using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Games.Dppt
{
    /// <summary>
    /// The Diamond, Pearl and Platinum snapshot, from the chain in docs/research/dppt-starter.md, "The pointer chain". The
    /// chain's shape is the same on the three games; what differs is in <see cref="DpptPointerService"/>.
    /// </summary>
    public class DpptStateReader : IGameStateReader
    {
        // The layout the three games share, research "The pointer chain".
        // slots = [FS + 0x00]: +4 launched app, +8 paused.
        private const int SlotsOffset = 0x00;
        private const int LaunchedAppOffset = 0x04;
        private const int PausedOffset = 0x08;

        // task = [FS + 0x10], 0 when no task: +4 function, +0x0C its work.
        private const int TaskOffset = 0x10;
        private const int TaskFunctionOffset = 0x04;
        private const int TaskWorkOffset = 0x0C;

        // app = [slots + 4]: +0x0C overlay id, +0x14 state, +0x1C work.
        private const int AppOverlayIdOffset = 0x0C;
        private const int AppStateOffset = 0x14;
        private const int AppWorkOffset = 0x1C;

        // The starter choice's work: +0x00 step (3 choosing, 4 confirming, 5 done), +0x54 cursor (0 Turtwig, 1 Chimchar,
        // 2 Piplup).
        private const int StarterStepOffset = 0x00;
        private const int StarterCursorOffset = 0x54;

        // The battle, valid while the app state is 8 or 9: ctx = [work + 0x30], u8 +0x00 menu, +0x08 command.
        private const int BattleContextOffset = 0x30;
        private const int BattleMenuByteOffset = 0x00;
        private const int BattleCommandOffset = 0x08;
        private const uint BattleMain = 9;
        private const uint WaitingForPlayer = 5;
        private const byte FightBagPokemonRun = 1;

        // The start menu's work: u16 +0x28 cursor, u16 +0x2A state, u8[] +0x30 the items shown. The research gives no count
        // or end marker; pret/pokeplatinum's MAX_START_MENU_OPTIONS is 7, so all 7 are read. How many are shown, and what
        // fills the tail, is unconfirmed.
        private const int StartMenuCursorOffset = 0x28;
        private const int StartMenuStateOffset = 0x2A;
        private const int StartMenuItemsOffset = 0x30;
        private const int StartMenuItems = 7;

        // The field script's work: [+0x00] the magic, [+0x38] context 0; context: u8 +1 mode (2 waiting), [+4] the
        // function it waits in.
        private const uint ScriptMagic = 0x3643F;
        private const int ScriptMagicOffset = 0x00;
        private const int ScriptContextOffset = 0x38;
        private const int ScriptContextModeOffset = 0x01;
        private const int ScriptContextNativeOffset = 0x04;
        private const byte WaitingInNative = 2;

        // The map and tile from Anchor: u32 map, 4 bytes skipped, i32 x, i32 y (research "Memory").
        private const int MapOffset = 0x00;
        private const int TileXOffset = 0x08;
        private const int TileYOffset = 0x0C;

        // The trailing hop of a block that starts at the struct its last pointer names.
        private const int StructStart = 0;

        // Positions in blocks.
        private const int FsBlock = 0;
        private const int SlotsBlock = 1;
        private const int TaskBlock = 2;
        private const int TaskWorkBlock = 3;
        private const int ScriptContextBlock = 4;
        private const int AppBlock = 5;
        private const int AppWorkBlock = 6;
        private const int BattleContextBlock = 7;
        private const int PrinterBlock = 8;
        private const int TileBlock = 9;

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
                new(a.FieldSystem, [TaskOffset, TaskWorkOffset, StructStart], ScriptContextOffset + 4),
                new(a.FieldSystem, [TaskOffset, TaskWorkOffset, ScriptContextOffset, StructStart], ScriptContextNativeOffset + 4),
                new(a.FieldSystem, [SlotsOffset, LaunchedAppOffset, StructStart], AppWorkOffset + 4),
                new(a.FieldSystem, [SlotsOffset, LaunchedAppOffset, AppWorkOffset, StructStart], StarterCursorOffset + 4),
                new(a.FieldSystem, [SlotsOffset, LaunchedAppOffset, AppWorkOffset, BattleContextOffset, StructStart], BattleCommandOffset + 4),
                // Slot 0, as on HGSS, where every message observed used it.
                new(a.TextPrinterSlots, [StructStart], a.PrinterStateOffset + 1),
                new(a.Anchor, [a.MapAndTileOffset], TileYOffset + 4),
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

            // Before the menu: the opening script (command 21), Diamond's command 3 and Platinum's menu byte 2 just before
            // it, and the app states before 8 and after 9.
            GameSnapshot starting = Snapshot(GameScreen.BattleStarting) with { AppState = (int)state };
            if (state != BattleMain) return starting;
            if (!Ok(r[BattleContextBlock])) return Snapshot(GameScreen.Transitioning);
            byte[] ctx = r[BattleContextBlock].Bytes;
            return U32(ctx, BattleCommandOffset) == WaitingForPlayer && ctx[BattleMenuByteOffset] == FightBagPokemonRun
                ? Snapshot(GameScreen.BattleMenu)
                : starting;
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
                ChainBlockResult printer = r[PrinterBlock];
                ChainBlockResult context = r[ScriptContextBlock];
                if (!Ok(printer) && printer.Status != ChainBlockStatus.NullPointer) return Snapshot(GameScreen.Transitioning);
                if (!Ok(context) && context.Status != ChainBlockStatus.NullPointer) return Snapshot(GameScreen.Transitioning);
                task = task with
                {
                    TextPrinter = Ok(printer) ? printer.Bytes[addresses.PrinterStateOffset] : null,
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

        private static bool Ok(ChainBlockResult block) => block.Status == ChainBlockStatus.Ok;

        private static uint U32(byte[] bytes, int offset) => BitConverter.ToUInt32(bytes, offset);

        private static GameSnapshot Snapshot(GameScreen screen) => new(screen, null, null, null, null);
    }
}
