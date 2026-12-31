using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Games.Hgss
{
    public class HgssFishingEncounterEvent(IBot bot, Modality rod, ILogger<HgssFishingEncounterEvent> logger) : AbstractBotEvent<bool>
    {
        internal static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);

        private const string Refused = "The game refused the rod; the usual cause is not facing water. Stop the hunt, face the water and Start it again.";
        private const string CloseBag = " If the bag or the start menu is open, close it before Resume.";

        private const int PressAttempts = 3;
        private const uint BagList = 1;
        private const uint BagContextMenu = 4;
        private const int KeyItemsPocket = 7;
        private const int ItemsPerPage = 6;
        private const uint RodBite = 5;
        private const uint RodLanded = 8;
        private const uint RodClosing = 14;
        private const uint ClosingCounterEnd = 16;
        private const int RefusalWaiting = 1;
        private const int PrinterArrow = 3;
        private const int PrinterUnread = -1;

        // The bag's six item places in pocket order (docs/research/hgss-fishing.md, "Registering the rod").
        private static readonly string[] ItemTouches =
            ["S.64.52.5", "S.192.52.5", "S.64.96.5", "S.192.96.5", "S.64.136.5", "S.192.136.5"];

        private static readonly HgssPointerService Table = HgssSession.Table;

        private static readonly ChainBlockRequest[] Blocks =
        [
            new(Table.Anchor, [Table.SaveDataOffset, Table.RegisteredItemsOffset], 4),
            new(Table.Anchor, [Table.AppSlotsOffset, Table.SubAppOffset, 0], Table.AppStateOffset + 4),
            new(Table.Anchor, [Table.AppSlotsOffset, Table.SubAppOffset, Table.AppDataOffset, Table.BagViewOffset, 0], Table.BagItemOffset + 2),
            new(Table.Anchor, [Table.TaskManagerOffset, Table.TaskFunctionOffset], 4),
            new(Table.Anchor, [Table.TaskManagerOffset, Table.ScriptEnvironmentOffset, Table.FishingRodItemOffset], 4),
            new(Table.Anchor, [Table.TaskManagerOffset, Table.ScriptEnvironmentOffset, Table.FishingRodTaskOffset, Table.TextPrinterTaskDataOffset, Table.FishingRodStateOffset], 8),
            new(Table.Anchor, [Table.TaskManagerOffset, Table.ScriptEnvironmentOffset, Table.RefusedItemPrinterOffset], 4),
            .. Enumerable.Range(0, Table.TextPrinterSlots).Select(slot => new ChainBlockRequest(
                Table.TextPrinterTasks + 4 * (uint)slot, [Table.TextPrinterTaskDataOffset, Table.TextPrinterStateOffset], 1)),
        ];

        private readonly record struct Reading(
            GameSnapshot Snapshot, ushort First, ushort Second, uint? BagState = null, int Scroll = 0, int Pocket = 0, int Item = 0,
            uint Task = 0, uint RodItem = 0, uint? RodState = null, bool CounterEnded = false, bool Printing = false,
            int? RefusalState = null, int? RefusalPrinter = null)
        {
            public int? SlotOf(ushort item) => First == item ? 1 : Second == item ? 2 : null;
        }

        public override async Task<bool> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
            => await RunCycleAsync(state, bot, rod, Stale, logger, cancellationToken) is null;

        // One cast. Null when it ended in a battle or in the free field, otherwise the reason the event parked.
        internal static async Task<string?> RunCycleAsync(
            GameState state, IBot bot, Modality rod, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            ushort item = ItemOf(rod);
            string advice = "";
            List<string> sent = [];
            bool bite = false;
            try
            {
                await WaitAsync(bot, "the field to be free", FieldFree, stale, ct);
                (short x, short y) = await bot.Overworld.GetPositionAsync(ct);
                if (x != state.StartX || y != state.StartY)
                {
                    return Park(state, $"The player is at ({x}, {y}), not on the start tile ({state.StartX}, {state.StartY}).", logger);
                }
                await TurnAsync(bot, state.StartFacing, stale, ct, sent);

                advice = CloseBag;
                int slot = await RegisterRodAsync(bot, item, stale, logger, ct);
                advice = "";

                Reading cast = await StepAsync(bot, $"the cast of rod {item}", slot == 1 ? "H.Y.4" : "S.224.64.5",
                    FieldFree, r => r.RodItem == item || RefusalAtArrow(r), stale, ct, sent);
                if (RefusalAtArrow(cast))
                {
                    await StepAsync(bot, "the refusal's second page", "H.B.4", RefusalAtArrow, RefusalPrinted, stale, ct, sent);
                    await StepAsync(bot, "the refusal to close", "H.B.4", RefusalPrinted, FieldFree, stale, ct, sent);
                    LogCast("refused");
                    return Park(state, Refused, logger);
                }

                Reading line = await WaitAsync(bot, "a bite or the end of the cast", r => Bite(r) || Ended(r), stale, ct);
                bite = Bite(line);
                if (bite)
                {
                    line = await StepAsync(bot, "the hook's result", "H.A.4", Bite, Ended, stale, ct, sent);
                }
                if (Landed(line))
                {
                    await StepAsync(bot, "the battle to start", "H.A.4", Landed,
                        r => !FieldFree(r) && HgssHeadbuttEncounterEvent.LeftTheScript(r.Snapshot), stale, ct, sent);
                    LogCast("battle");
                    state.SwapState(EventState.BattleStart);
                    return null;
                }
                if (Closing(line))
                {
                    await StepAsync(bot, "the message to close", "H.B.4", Closing, FieldFree, stale, ct, sent);
                }
                LogCast("nothing");
                return null;

                void LogCast(string end) => logger.LogInformation(
                    "[Fishing] rod={Rod} slot={Slot} bite={Bite} presses={Presses} end={End}",
                    rod, slot, bite, string.Join(", ", sent), end);
            }
            catch (GameStateTimeoutException ex)
            {
                return Park(state, ex.Message + advice, logger);
            }
        }

        internal static ushort ItemOf(Modality rod) => rod switch { Modality.OldRod => 445, Modality.GoodRod => 446, _ => 447 };

        private static bool Bite(Reading r) => r.RodState == RodBite;

        private static bool Landed(Reading r) => r.RodState == RodLanded && !r.Printing;

        private static bool Closing(Reading r) => r.RodState == RodClosing && r.CounterEnded && !r.Printing;

        private static bool Ended(Reading r) => Landed(r) || Closing(r) || FieldFree(r);

        private static bool RefusalAtArrow(Reading r) => r is { RefusalState: RefusalWaiting, RefusalPrinter: PrinterArrow };

        private static bool RefusalPrinted(Reading r) => r is { RefusalState: RefusalWaiting, RefusalPrinter: null };

        private static string Park(GameState state, string reason, ILogger logger)
        {
            logger.LogWarning("[Fishing] {Reason}", reason);
            state.SwapState(EventState.Waiting);
            return reason;
        }

        private static async Task TurnAsync(IBot bot, Direction wanted, TimeSpan stale, CancellationToken ct, List<string> sent)
        {
            Direction facing = await bot.Overworld.GetFacingAsync(ct);
            if (facing == wanted)
            {
                return;
            }
            string macro = $"H.{wanted}.3";
            var (turned, last, presses) = await GameStateWait.TryPressUntilAsync(bot, macro,
                async () => (Reading: await ReadAsync(bot, ct), Facing: await bot.Overworld.GetFacingAsync(ct)),
                r => r.Facing == wanted, TimeSpan.Zero, PressAttempts, ct, dropped: r => FieldFree(r.Reading) && r.Facing == facing);
            sent.Add($"{macro} x{presses}");
            if (!turned)
            {
                throw Missed($"the turn from {facing} ({macro} not taken after {presses} presses)", last.Reading);
            }
            await WaitAsync(bot, "the field to be free after the turn", FieldFree, stale, ct);
        }

        internal static async Task<int> RegisterRodAsync(IBot bot, ushort rod, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            Reading field = await WaitAsync(bot, "the field to be free", FieldFree, stale, ct);
            if (field.SlotOf(rod) is int registered)
            {
                return registered;
            }

            ushort[] keyItems = await ReadKeyItemsAsync(bot, ct);
            await StepAsync(bot, "the start menu", "H.X.4", FieldFree, MenuIdle, stale, ct);
            Reading bag = await StepAsync(bot, "the bag", "S.40.115.5", MenuIdle, AtList, stale, ct);
            if (bag.Pocket != KeyItemsPocket)
            {
                bag = await StepAsync(bot, "the Key Items pocket", "S.240.16.5",
                    r => AtList(r) && r.Pocket != KeyItemsPocket, r => AtList(r) && r.Pocket == KeyItemsPocket, stale, ct);
            }
            if (bag.First != 0 && bag.Second != 0)
            {
                ushort replaced = bag.First;
                bag = await ToggleItemAsync(bot, keyItems, replaced, bag, r => r.SlotOf(replaced) is null, stale, ct);
                logger.LogInformation("[Fishing] Both registered slots were taken; deselected item {Item} from slot 1 for rod {Rod}", replaced, rod);
            }
            await ToggleItemAsync(bot, keyItems, rod, bag, r => r.SlotOf(rod) is not null, stale, ct);
            Reading closed = await StepAsync(bot, "the bag to close", "S.224.180.5", AtList, FieldFree, stale, ct);
            return closed.SlotOf(rod)!.Value;
        }

        private static bool FieldFree(Reading r) => r.Snapshot.Screen == GameScreen.FieldFree;

        private static bool MenuIdle(Reading r) => r.Snapshot.StartMenuState == Table.StartMenuIdle;

        private static bool AtList(Reading r) => r.BagState == BagList;

        private static async Task<Reading> ToggleItemAsync(
            IBot bot, ushort[] keyItems, ushort item, Reading bag, Func<Reading, bool> changed, TimeSpan stale, CancellationToken ct)
        {
            int place = keyItems.TakeWhile(id => id != item).Count();
            int page = place - place % ItemsPerPage;
            while (bag.Scroll != page)
            {
                int from = bag.Scroll;
                (string arrow, int to) = from < page ? ("S.60.180.5", from + ItemsPerPage) : ("S.20.180.5", from - ItemsPerPage);
                bag = await StepAsync(bot, $"the bag's scroll {to}", arrow,
                    r => AtList(r) && r.Scroll == from, r => AtList(r) && r.Scroll == to, stale, ct);
            }

            bool ItemMenu(Reading r) => r.BagState == BagContextMenu && r.Item == item;
            await StepAsync(bot, $"item {item}'s menu", ItemTouches[place - page], AtList, ItemMenu, stale, ct);
            return await StepAsync(bot, $"item {item}'s registration to change", "S.144.144.5",
                ItemMenu, r => AtList(r) && changed(r), stale, ct);
        }

        private static async Task<Reading> StepAsync(
            IBot bot, string what, string macro, Func<Reading, bool> gate, Func<Reading, bool> then, TimeSpan stale, CancellationToken ct,
            List<string>? sent = null)
        {
            var (taken, last, presses) = await GameStateWait.TryPressUntilAsync(bot, macro, () => ReadAsync(bot, ct),
                r => !gate(r), TimeSpan.Zero, PressAttempts, ct, dropped: gate);
            sent?.Add($"{macro} x{presses}");
            return taken
                ? await WaitAsync(bot, what, then, stale, ct)
                : throw Missed($"{what} ({macro} not taken after {presses} presses)", last);
        }

        private static async Task<Reading> WaitAsync(IBot bot, string what, Func<Reading, bool> until, TimeSpan stale, CancellationToken ct)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync(() => ReadAsync(bot, ct), until, stale, null, ct);
            return matched ? last : throw Missed(what, last);
        }

        private static GameStateTimeoutException Missed(string what, Reading last)
        {
            string seen = last.BagState is uint state ? $"bag state {state}, pocket {last.Pocket}, scroll {last.Scroll}, item {last.Item}"
                : last.RodState is uint rod ? $"rod {last.RodItem} at state {rod}"
                : last.Task != 0 ? $"task 0x{last.Task:X8}"
                : "no bag";
            return new($"{what}, with {seen} and items {last.First} and {last.Second} registered", last.Snapshot);
        }

        private static async Task<Reading> ReadAsync(IBot bot, CancellationToken ct)
        {
            GameSnapshot snapshot = await bot.State.ReadAsync(ct);
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(Blocks, ct: ct);
            (byte[] pair, ChainBlockResult app, ChainBlockResult view) = (Bytes("The registered items", read[0]), read[1], read[2]);
            Reading reading = WithTask(new(snapshot, BitConverter.ToUInt16(pair, 0), BitConverter.ToUInt16(pair, 2)), read);
            if (app.Status != ChainBlockStatus.Ok || BitConverter.ToUInt32(app.Bytes, 0) != Table.BagInit || view.Status != ChainBlockStatus.Ok)
            {
                return reading;
            }
            return reading with
            {
                BagState = BitConverter.ToUInt32(app.Bytes, Table.AppStateOffset),
                Scroll = BitConverter.ToUInt16(view.Bytes, Table.BagScrollOffset),
                Pocket = view.Bytes[Table.BagPocketOffset],
                Item = BitConverter.ToUInt16(view.Bytes, Table.BagItemOffset),
            };
        }

        private static Reading WithTask(Reading reading, ChainBlockResult[] read)
        {
            (ChainBlockResult task, ChainBlockResult item, ChainBlockResult rod, ChainBlockResult refusal) = (read[3], read[4], read[5], read[6]);
            int?[] printers = read[7..].Select(PrinterState).ToArray();
            reading = reading with
            {
                Task = task.Status == ChainBlockStatus.Ok ? BitConverter.ToUInt32(task.Bytes, 0) : 0,
                Printing = printers.Any(printer => printer is not null),
            };
            if (reading.Task == Table.FishingTask && item.Status == ChainBlockStatus.Ok && rod.Status == ChainBlockStatus.Ok)
            {
                return reading with
                {
                    RodItem = BitConverter.ToUInt32(item.Bytes, 0),
                    RodState = BitConverter.ToUInt32(rod.Bytes, 0),
                    CounterEnded = BitConverter.ToUInt32(rod.Bytes, 4) >= ClosingCounterEnd,
                };
            }
            if (reading.Task == Table.RefusedItemTask && refusal.Status == ChainBlockStatus.Ok)
            {
                int state = BitConverter.ToUInt16(refusal.Bytes, 2);
                return reading with
                {
                    RefusalState = state,
                    RefusalPrinter = state == RefusalWaiting ? printers[BitConverter.ToUInt16(refusal.Bytes, 0)] : null,
                };
            }
            return reading;
        }

        private static int? PrinterState(ChainBlockResult printer) => printer switch
        {
            { Status: ChainBlockStatus.Ok } => printer.Bytes[0],
            { Status: ChainBlockStatus.NullPointer, Hop: 0 } => null,
            _ => PrinterUnread,
        };

        private static async Task<ushort[]> ReadKeyItemsAsync(IBot bot, CancellationToken ct)
        {
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(
                [new(Table.Anchor, [Table.SaveDataOffset, Table.KeyItemsPocketOffset], 4 * Table.KeyItemsPocketSlots)], ct: ct);
            return Bytes("The Key Items pocket", read[0]).Chunk(4).Select(slot => BitConverter.ToUInt16(slot, 0)).ToArray();
        }

        private static byte[] Bytes(string what, ChainBlockResult read) => read.Status == ChainBlockStatus.Ok
            ? read.Bytes
            : throw new InvalidOperationException($"{what} did not read: {read.Status} at hop {read.Hop}.");
    }
}
