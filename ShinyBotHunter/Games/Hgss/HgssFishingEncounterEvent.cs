using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Games.Hgss
{
    internal static class HgssFishingEncounterEvent
    {
        internal static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);

        private const int PressAttempts = 3;
        private const uint BagList = 1;
        private const uint BagContextMenu = 4;
        private const int KeyItemsPocket = 7;
        private const int ItemsPerPage = 6;

        // The bag's six item places in pocket order (docs/research/hgss-fishing.md, "Registering the rod").
        private static readonly string[] ItemTouches =
            ["S.64.52.5", "S.192.52.5", "S.64.96.5", "S.192.96.5", "S.64.136.5", "S.192.136.5"];

        private static readonly HgssPointerService Table = HgssSession.Table;

        private static readonly ChainBlockRequest[] Blocks =
        [
            new(Table.Anchor, [Table.SaveDataOffset, Table.RegisteredItemsOffset], 4),
            new(Table.Anchor, [Table.AppSlotsOffset, Table.SubAppOffset, 0], Table.AppStateOffset + 4),
            new(Table.Anchor, [Table.AppSlotsOffset, Table.SubAppOffset, Table.AppDataOffset, Table.BagViewOffset, 0], Table.BagItemOffset + 2),
        ];

        private readonly record struct Reading(
            GameSnapshot Snapshot, ushort First, ushort Second, uint? BagState = null, int Scroll = 0, int Pocket = 0, int Item = 0)
        {
            public int? SlotOf(ushort item) => First == item ? 1 : Second == item ? 2 : null;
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
            IBot bot, string what, string macro, Func<Reading, bool> gate, Func<Reading, bool> then, TimeSpan stale, CancellationToken ct)
        {
            var (taken, last, presses) = await GameStateWait.TryPressUntilAsync(bot, macro, () => ReadAsync(bot, ct),
                r => !gate(r), TimeSpan.Zero, PressAttempts, ct, dropped: gate);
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
            string bag = last.BagState is uint state ? $"bag state {state}, pocket {last.Pocket}, scroll {last.Scroll}, item {last.Item}" : "no bag";
            return new($"{what}, with {bag} and items {last.First} and {last.Second} registered", last.Snapshot);
        }

        private static async Task<Reading> ReadAsync(IBot bot, CancellationToken ct)
        {
            GameSnapshot snapshot = await bot.State.ReadAsync(ct);
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(Blocks, ct: ct);
            (byte[] pair, ChainBlockResult app, ChainBlockResult view) = (Bytes("The registered items", read[0]), read[1], read[2]);
            Reading reading = new(snapshot, BitConverter.ToUInt16(pair, 0), BitConverter.ToUInt16(pair, 2));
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
