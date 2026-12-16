using ShinyBotHunter.Emulators;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Hgss
{
    public class HgssFieldSystemStateReader : IGameStateReader
    {
        // app.state, battle_022378C0.c:25-42 (pointer-discovery.md, "Where the game is").
        private const uint BattleMain = 9;
        private const uint EvolutionMain = 14;

        // ctx.command, constants/battle.h:594-642 (pointer-discovery.md, "Server command").
        private const uint WaitingForChoice = 5;
        private const uint ScriptRunning = 22;
        private const uint BattleDone = 45;

        // ctx.sel, battle_controller_player.c:243-262 (pointer-discovery.md, "Player menu state").
        private const byte MainMenu = 1;
        private const byte MoveList = 4;
        private const byte MessageShown = 15;

        // getter.state, battle_command.c:5871-5911 (pointer-discovery.md, "Experience, level-up and move learning").
        private const uint StatBoxes = 11;
        private const uint StatBoxesTotals = 13;
        private const uint ForgetAMove = 21;
        private const uint ChooseMoveToForget = 23;
        private const uint GiveUpLearning = 34;

        // evo.state: forget-move list, summary app running (pointer-discovery.md, "The forget-move list (yes path)").
        private const byte ForgetMoveList = 23;

        // env.ctx[0..2] and ctx.mode (pointer-discovery.md, "Field scripts").
        private const int ScriptContexts = 3;
        private const int ContextPointerSize = 4;
        private const byte WaitingInNative = 2;

        // The trailing hop of a block that starts at the struct its last pointer names.
        private const int StructStart = 0;

        private const int FsBlock = 0;
        private const int Sub0Block = 1;
        private const int TaskBlock = 2;
        private const int AppBlock = 3;
        private const int CtxBlock = 4;
        private const int GetterBlock = 5;
        private const int OutcomeBlock = 6;
        private const int EvoBlock = 7;
        private const int EnvBlock = 8;
        private const int FirstScriptContextBlock = 9;
        private const int SummaryBlock = 12;
        private const int PrinterBlock = 13;
        private const int PartyMenuBlock = 14;
        private const int StartMenuBlock = 15;

        // The one sTextPrinterTasks slot read; every message seen used it (pointer-discovery.md, "Text printer state").
        private const byte ReadPrinterSlot = 0;

        private readonly IMemoryClient memory;
        private readonly HgssPointerService addresses;
        private readonly ChainBlockRequest[] blocks;

        // The roamer section's offset past the sections' start (an offset: the save data moves across a soft reset).
        // Only ReadClockAndRepelAsync touches it, called by the decision on the bot loop's thread, one call at a time.
        private int? roamerSectionOffset;

        public HgssFieldSystemStateReader(IMemoryClient memory, HgssPointerService addresses)
        {
            this.memory = memory;
            this.addresses = addresses;
            HgssPointerService a = addresses;
            blocks =
            [
                new(a.Anchor, [StructStart], a.MapReadyOffset + 4),
                new(a.Anchor, [a.AppSlotsOffset, a.MapAppOffset], a.PausedOffset + 4),
                new(a.Anchor, [a.TaskManagerOffset, StructStart], a.TaskFunctionOffset + 4),
                new(a.Anchor, [a.AppSlotsOffset, a.SubAppOffset, StructStart], a.BattleSystemOffset + 4),
                new(a.Anchor, [a.AppSlotsOffset, a.SubAppOffset, a.BattleSystemOffset, a.BattleContextOffset, a.MenuStateOffset], a.GetterOffset + 4),
                new(a.Anchor, [a.AppSlotsOffset, a.SubAppOffset, a.BattleSystemOffset, a.BattleContextOffset, a.GetterOffset, a.GetterStateOffset], 4),
                new(a.Anchor, [a.AppSlotsOffset, a.SubAppOffset, a.BattleSystemOffset, a.OutcomeOffset], 1),
                new(a.Anchor, [a.AppSlotsOffset, a.SubAppOffset, a.AppSetupOffset, a.EvolutionTaskOffset, StructStart], a.EvolutionPrinterOffset + 1),
                new(a.Anchor, [a.TaskManagerOffset, a.ScriptEnvironmentOffset, StructStart], a.ScriptIdOffset + 2),
                new(a.Anchor, [a.TaskManagerOffset, a.ScriptEnvironmentOffset, a.ScriptContextsOffset, StructStart], a.ScriptContextNativeOffset + 4),
                new(a.Anchor, [a.TaskManagerOffset, a.ScriptEnvironmentOffset, a.ScriptContextsOffset + ContextPointerSize, StructStart], a.ScriptContextNativeOffset + 4),
                new(a.Anchor, [a.TaskManagerOffset, a.ScriptEnvironmentOffset, a.ScriptContextsOffset + 2 * ContextPointerSize, StructStart], a.ScriptContextNativeOffset + 4),
                new(a.Anchor, [a.AppSlotsOffset, a.SubAppOffset, a.AppSetupOffset, a.EvolutionTaskOffset, a.EvolutionSummaryOffset, a.OverlayProcStateOffset], 4),
                new(a.TextPrinterTasks, [a.TextPrinterTaskDataOffset, StructStart], a.TextPrinterStateOffset + 1),
                new(a.Anchor, [a.AppSlotsOffset, a.SubAppOffset, a.AppDataOffset, a.PartyMenuMonIndexOffset], 1),
                new(a.Anchor, [a.TaskManagerOffset, a.ScriptEnvironmentOffset, a.StartMenuStateOffset], 2),
            ];
        }

        // One request, every block from one frame; no retry count.
        public async Task<GameSnapshot> ReadAsync(CancellationToken ct)
            => Classify(await memory.ReadChainBlocksAsync(blocks, ct: ct));

        // Its own request: the snapshot's is at ApiHawk's 16 blocks. Until the roamer offset is known the second block
        // is the section table and RepelSteps is null; a table unread or without the roamer is read again.
        internal static Task<(int Weekday, int Hour, int? RepelSteps)> ReadClockAndRepelAsync(IBot bot, CancellationToken ct)
            => ((HgssFieldSystemStateReader)bot.State).ReadClockAndRepelAsync(ct);

        public async Task<(int Weekday, int Hour, int? RepelSteps)> ReadClockAndRepelAsync(CancellationToken ct)
        {
            HgssPointerService a = addresses;
            int? section = roamerSectionOffset;
            ChainBlockRequest[] request =
            [
                new(a.LiveClock + (uint)a.LiveClockWeekdayOffset, [], 8),
                section is int offset
                    ? new(a.Anchor, [a.SaveDataOffset, a.SaveSectionDataOffset + offset + a.RepelStepsOffset], a.RepelStepsSize)
                    : new(a.Anchor, [a.SaveDataOffset, a.SaveSectionTableOffset], a.SaveSectionCount * a.SaveSectionEntrySize),
            ];
            ChainBlockResult[] r = await memory.ReadChainBlocksAsync(request, ct: ct);
            if (!Ok(r[0])) throw new InvalidOperationException($"The live clock at 0x{request[0].Anchor:X8} did not read: {r[0].Status}.");
            int weekday = (int)U32(r[0].Bytes, 0);
            int hour = (int)U32(r[0].Bytes, 4);
            if (section is not null) return (weekday, hour, Ok(r[1]) ? r[1].Bytes[0] : null);
            if (Ok(r[1]))
            {
                for (int entry = 0; entry < a.SaveSectionCount; entry++)
                {
                    int at = entry * a.SaveSectionEntrySize;
                    if (U32(r[1].Bytes, at) == a.RoamerSection) roamerSectionOffset = (int)U32(r[1].Bytes, at + a.SaveSectionOffsetField);
                }
            }
            return (weekday, hour, null);
        }

        private const int BattlePokemonBlockSize = 108;

        private static int MillisecondsToFrames(int milliseconds)
        {
            int frames = milliseconds * 60 / 1000;
            return frames < 1 ? 1 : frames;
        }

        internal static ChainBlockRequest[] FoeBlocks(HgssPointerService hgss) =>
        [
            new(hgss.Anchor, [hgss.AppSlotsOffset, hgss.SubAppOffset, hgss.AppSetupOffset, (int)hgss.EnemyCount], 1),
            new(hgss.Anchor, [hgss.AppSlotsOffset, hgss.SubAppOffset, hgss.AppSetupOffset, (int)hgss.Enemy], hgss.PartyPokemonSize),
        ];

        public static Task<PokemonBattleState?> GetPokemonBattleState(IBot bot, ILogger logger, int timeoutMs = 1000, CancellationToken ct = default)
            => GetPokemonBattleState(bot, bot.Profile, (HgssPointerService)bot.Addresses, logger, timeoutMs, ct);

        public static async Task<PokemonBattleState?> GetPokemonBattleState(IMemoryClient bot, GameProfile profile, HgssPointerService addresses, ILogger logger, int timeoutMs = 1000, CancellationToken ct = default)
        {
            IPokemonParser parser = profile.Parser;
            IBattlePokemonParser battleParser = profile.BattleParser ?? throw new InvalidOperationException($"{profile.Flavor} has no battle parser.");
            int PokemonBlockSize = addresses.PartyPokemonSize;
            List<PokemonData> partyPokemon = new List<PokemonData>();
            byte[][] battleBlocks;
            try
            {
                battleBlocks = await bot.ReadValidatedPartyAsync(
                    anchorAddress: addresses.Anchor,
                    countOffset: addresses.PartySize,
                    slotsOffset: (int)addresses.BattlePartyPokemon,
                    slotSize: PokemonBlockSize,
                    slotStride: PokemonBlockSize,
                    maxSlots: PokemonStateReader.MaxPartySize,
                    maxRetryFrames: MillisecondsToFrames(timeoutMs),
                    ct: ct);
            }
            catch (PartyReadUnavailableException ex)
            {
                logger.LogWarning(ex, "[PokemonStateReader] Battle party unavailable.");
                return null;
            }
            foreach (var block in battleBlocks)
            {
                partyPokemon.Add(PokemonStateReader.ParseValidated(block, $"battle party slot {partyPokemon.Count + 1}", profile));
            }

            ChainBlockRequest[] foeBlocks = FoeBlocks(addresses);
            var (foeRead, foe) = await GameStateWait.TryUntilAsync(async () =>
            {
                ChainBlockResult block = (await bot.ReadChainBlocksAsync(foeBlocks, ct: ct))[1];
                return (Pokemon: block.Status == ChainBlockStatus.Ok ? parser.Parse(block.Bytes) : null, Block: block);
            }, f => f.Pokemon is not null && !f.Pokemon.IsCorrupt, null, null, ct,
                deadline: TimeSpan.FromSeconds(2), interval: TimeSpan.FromMilliseconds(100));
            if (!foeRead)
            {
                string seen = foe.Block.Status != ChainBlockStatus.Ok ? $"{foe.Block.Status} at hop {foe.Block.Hop}"
                    : foe.Pokemon is null ? "no Pokemon" : "parsed as corrupt";
                logger.LogWarning("[PokemonStateReader] Foe block unreadable for 2 s: {Seen}; no battle state.", seen);
                return null;
            }
            PokemonData enemyPokemon = foe.Pokemon!;
            var battleEnemyPokemonData = await bot.ReadBytesViaPointerAsync(addresses.Anchor, BattlePokemonBlockSize, ct, (int)addresses.BattleEnemyPokemon);
            var battlePokemonData = await bot.ReadBytesViaPointerAsync(addresses.Anchor, BattlePokemonBlockSize, ct, (int)addresses.BattlePokemon);
            var activePokemon = battleParser.ParseBattlePokemon(battlePokemonData, partyPokemon);
            if(activePokemon is null)
            {
                return null;
            }
            return new PokemonBattleState()
            {
                PartyPokemon = partyPokemon,
                EnemyPokemon = battleParser.ParseBattlePokemon(battleEnemyPokemonData, enemyPokemon),
                ActivePokemon = activePokemon
            };
        }

        private GameSnapshot Classify(ChainBlockResult[] r)
        {
            if (!Ok(r[FsBlock]) || !Ok(r[Sub0Block])) return Snapshot(GameScreen.Transitioning);
            byte[] fs = r[FsBlock].Bytes;
            byte[] sub0 = r[Sub0Block].Bytes;

            if (U32(sub0, addresses.SubAppOffset) == 0)
            {
                uint taskman = U32(fs, addresses.TaskManagerOffset);
                bool mapReady = U32(fs, addresses.MapReadyOffset) == 1;
                if (mapReady && taskman != 0)
                {
                    if (!Ok(r[TaskBlock])) return Snapshot(GameScreen.Transitioning);
                    uint function = U32(r[TaskBlock].Bytes, addresses.TaskFunctionOffset);
                    if (function == addresses.RunScriptsTask) return FieldScript(r, function);
                    // A child task on top of the script (the fade, the heal animation) carries only its function; the
                    // start menu's task also its state.
                    GameSnapshot task = Snapshot(GameScreen.FieldTask) with { TaskFunction = function };
                    if (function != addresses.StartMenuTask) return task;
                    return Ok(r[StartMenuBlock])
                        ? task with { StartMenuState = BitConverter.ToUInt16(r[StartMenuBlock].Bytes, 0) }
                        : Snapshot(GameScreen.Transitioning);
                }
                return mapReady && taskman == 0 && U32(sub0, addresses.PausedOffset) == 0
                    ? Snapshot(GameScreen.FieldFree)
                    : Snapshot(GameScreen.Transitioning);
            }

            if (!Ok(r[AppBlock])) return Snapshot(GameScreen.Transitioning);
            byte[] app = r[AppBlock].Bytes;
            if (U32(app, addresses.AppOverlayIdOffset) != addresses.BattleOverlayId) return OtherApp(app, r[PartyMenuBlock], r[PrinterBlock]);
            uint state = U32(app, addresses.AppStateOffset);
            if (state < BattleMain) return Snapshot(GameScreen.BattleStarting);
            if (state == EvolutionMain)
            {
                if (!Ok(r[EvoBlock])) return Snapshot(GameScreen.Transitioning);
                byte[] evo = r[EvoBlock].Bytes;
                if (!TryTextPrinter(r[PrinterBlock], evo[addresses.EvolutionPrinterOffset], out int? printer, out uint? cursor))
                    return Snapshot(GameScreen.Transitioning);
                byte evoState = evo[addresses.EvolutionStateOffset];
                GameSnapshot evolution = Snapshot(GameScreen.Evolution) with { Prompt = evoState, TextPrinter = printer, TextCursor = cursor };
                // The summary app runs only at 23; elsewhere evo.summary is NULL.
                if (evoState != ForgetMoveList) return evolution;
                return Ok(r[SummaryBlock])
                    ? evolution with { SummaryState = (int)U32(r[SummaryBlock].Bytes, 0) }
                    : Snapshot(GameScreen.Transitioning);
            }
            // 13 included: every battle end passes through the evolution check.
            if (state > BattleMain) return BattleOver(r[OutcomeBlock]);

            if (!Ok(r[CtxBlock])) return Snapshot(GameScreen.Transitioning);
            byte[] ctx = r[CtxBlock].Bytes;

            // The getter goes before the script because script 276 runs while the stat boxes and move-learn prompts
            // wait for input, and before the menu because the stat boxes appear while the command is not 5.
            uint command = U32(ctx, addresses.ServerCommandOffset);
            if (command == BattleDone) return BattleOver(r[OutcomeBlock]);
            if (U32(ctx, addresses.GetterOffset) != 0)
            {
                if (!Ok(r[GetterBlock])) return Snapshot(GameScreen.Transitioning);
                uint getterState = U32(r[GetterBlock].Bytes, 0);
                if (getterState is StatBoxes or StatBoxesTotals)
                    return Snapshot(GameScreen.BattleExpPrompt) with { Prompt = (int)getterState };
                if (getterState is ForgetAMove or ChooseMoveToForget or GiveUpLearning)
                    return TryTextPrinter(r[PrinterBlock], ReadPrinterSlot, out int? printer, out uint? cursor)
                        ? Snapshot(GameScreen.BattleMoveLearnPrompt) with { Prompt = (int)getterState, TextPrinter = printer, TextCursor = cursor }
                        : Snapshot(GameScreen.Transitioning);
            }
            if (command == ScriptRunning) return Snapshot(GameScreen.BattleScript) with { Script = (int)U32(ctx, addresses.ScriptFileOffset) };
            if (command == WaitingForChoice)
            {
                switch (ctx[addresses.MenuStateOffset])
                {
                    // "What will X do?" prints at sel 1 before the menu is built.
                    case MainMenu:
                        return TryTextPrinter(r[PrinterBlock], ReadPrinterSlot, out int? printer, out uint? cursor)
                            ? Snapshot(GameScreen.BattleMenu) with { TextPrinter = printer, TextCursor = cursor }
                            : Snapshot(GameScreen.Transitioning);
                    case MoveList: return Snapshot(GameScreen.BattleMoveList);
                    case MessageShown: return Snapshot(GameScreen.BattleMessage);
                }
            }
            return Snapshot(GameScreen.BattleTurn);
        }

        // Native comes from the innermost live context, the highest one whose pointer is set: the map's NPC script
        // waits in WaitStd in ctx 0 while the standard script it called (the nurse) works in ctx 1.
        private GameSnapshot FieldScript(ChainBlockResult[] r, uint function)
        {
            ChainBlockResult env = r[EnvBlock];
            if (!Ok(env) || U32(env.Bytes, addresses.ScriptEnvironmentCheckOffset) != addresses.ScriptEnvironmentMagic)
                return Snapshot(GameScreen.Transitioning);
            if (!TryTextPrinter(r[PrinterBlock], env.Bytes[addresses.ScriptPrinterOffset], out int? printer, out uint? cursor))
                return Snapshot(GameScreen.Transitioning);
            GameSnapshot script = Snapshot(GameScreen.FieldTask) with
            {
                TaskFunction = function,
                Script = BitConverter.ToUInt16(env.Bytes, addresses.ScriptIdOffset),
                TextPrinter = printer,
                TextCursor = cursor,
            };
            for (int i = ScriptContexts - 1; i >= 0; i--)
            {
                ChainBlockResult ctx = r[FirstScriptContextBlock + i];
                if (ctx.Status == ChainBlockStatus.NullPointer) continue;
                if (!Ok(ctx)) return Snapshot(GameScreen.Transitioning);
                return ctx.Bytes[addresses.ScriptContextModeOffset] == WaitingInNative
                    ? script with { Native = U32(ctx.Bytes, addresses.ScriptContextNativeOffset) }
                    : script;
            }
            return script;
        }

        private bool TryTextPrinter(ChainBlockResult block, byte slot, out int? printer, out uint? cursor)
        {
            printer = null;
            cursor = null;
            if (slot != ReadPrinterSlot || block.Status == ChainBlockStatus.NullPointer) return true;
            if (!Ok(block)) return false;
            printer = block.Bytes[addresses.TextPrinterStateOffset];
            if ((Snapshot(GameScreen.Transitioning) with { TextPrinter = printer }).AtTextArrow())
                cursor = U32(block.Bytes, addresses.TextPrinterCurrentCharOffset);
            return true;
        }

        // The party menu's reads (research/pickup.md, "The party menu"), on every other app: its ovyId, 0xFFFFFFFF,
        // does not identify it. The init function tells the party menu from the summary, both ovyId 0xFFFFFFFF.
        private GameSnapshot OtherApp(byte[] app, ChainBlockResult partyMenu, ChainBlockResult printerBlock)
        {
            if (!Ok(partyMenu) && partyMenu.Status != ChainBlockStatus.NullPointer) return Snapshot(GameScreen.Transitioning);
            if (!TryTextPrinter(printerBlock, ReadPrinterSlot, out int? printer, out uint? cursor)) return Snapshot(GameScreen.Transitioning);
            return Snapshot(GameScreen.OtherApp) with
            {
                AppState = (int)U32(app, addresses.AppStateOffset),
                PartyMonIndex = Ok(partyMenu) ? partyMenu.Bytes[0] : null,
                TextPrinter = printer,
                TextCursor = cursor,
                // app + 0x00, the app's init function
                AppInit = U32(app, 0),
            };
        }

        // Outcome is null when its block failed or the byte is outside 1 to 5 (the 0x40 and 0x80
        // flee-in-progress bits included).
        private static GameSnapshot BattleOver(ChainBlockResult outcome)
        {
            BattleOutcome? value = null;
            if (Ok(outcome) && outcome.Bytes[0] is >= (byte)BattleOutcome.Won and <= (byte)BattleOutcome.Fled)
            {
                value = (BattleOutcome)outcome.Bytes[0];
            }
            return Snapshot(GameScreen.BattleOver) with { Outcome = value };
        }

        private static bool Ok(ChainBlockResult block) => block.Status == ChainBlockStatus.Ok;

        private static uint U32(byte[] bytes, int offset) => BitConverter.ToUInt32(bytes, offset);

        private static GameSnapshot Snapshot(GameScreen screen) => new(screen, null, null, null, null);
    }
}
