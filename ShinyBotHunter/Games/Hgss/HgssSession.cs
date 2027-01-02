using ShinyBotHunter.Emulators;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Hgss
{
    public class HgssSession(IBot bot)
    {
        internal static readonly HgssPointerService Table = new();

        public HgssPointerService Addresses => Table;

        private readonly HgssFieldSystemStateReader reader = new(bot, Table);

        public Task<(int Weekday, int Hour, int? RepelSteps)> ReadClockAndRepelAsync(CancellationToken ct) => reader.ReadClockAndRepelAsync(ct);

        public Task<(bool Ended, string Seen)> ReadStepEndAsync(CancellationToken ct) => reader.ReadStepEndAsync(ct);

        // profile->id, 4 bytes at [[FieldSystem + 0x0C] + 0x84]: visible ID in the low half (observed), secret ID in
        // the high half (from the source, not observed). Null when the chain does not read, as at the title screen.
        internal static async Task<uint?> ReadTrainerIdAsync(IMemoryClient memory, CancellationToken ct)
        {
            ChainBlockResult read = (await memory.ReadChainBlocksAsync(
                new[] { new ChainBlockRequest(Table.Anchor, new[] { Table.SaveDataOffset, Table.TrainerIdOffset }, 4) }, ct: ct))[0];
            return read.Status == ChainBlockStatus.Ok ? BitConverter.ToUInt32(read.Bytes, 0) : null;
        }

        private const int ApiHawkMaxBlockLength = 0x1000;
        private const byte HiveBadgeBit = 0x02;

        public async Task<bool> HasHiveBadgeAsync(CancellationToken ct)
        {
            byte[][] badges = await ReadBlocksAsync("The Johto badges",
                [new(Table.Anchor, [Table.SaveDataOffset, Table.JohtoBadgesOffset], 1)], ct);
            return (badges[0][0] & HiveBadgeBit) != 0;
        }

        public async Task<bool> CutTreeStandsAsync(int x, int y, CancellationToken ct)
        {
            byte[][] capacity = await ReadBlocksAsync("The map objects' capacity",
                [new(Table.Anchor, [Table.MapObjectManagerOffset, Table.MapObjectCapacityOffset], 4)], ct);
            byte[][] objects = await ReadBlocksAsync("The map objects",
                Enumerable.Range(0, BitConverter.ToInt32(capacity[0], 0)).Chunk(ApiHawkMaxBlockLength / Table.MapObjectSize)
                    .Select(entries => new ChainBlockRequest(Table.Anchor,
                        [Table.MapObjectManagerOffset, Table.MapObjectArrayOffset, entries[0] * Table.MapObjectSize], entries.Length * Table.MapObjectSize))
                    .ToArray(), ct);
            return objects.SelectMany(block => block.Chunk(Table.MapObjectSize)).Any(o =>
                (o[Table.MapObjectFlagsOffset] & 1) != 0
                && BitConverter.ToUInt32(o, Table.MapObjectScriptOffset) == Table.CutScript
                && BitConverter.ToInt32(o, Table.MapObjectXOffset) == x
                && BitConverter.ToInt32(o, Table.MapObjectYOffset) == y);
        }

        private async Task<byte[][]> ReadBlocksAsync(string what, ChainBlockRequest[] request, CancellationToken ct)
        {
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(request, ct: ct);
            return read.FirstOrDefault(r => r.Status != ChainBlockStatus.Ok) is { } failed
                ? throw new InvalidOperationException($"{what} did not read: {failed.Status} at hop {failed.Hop}.")
                : read.Select(r => r.Bytes).ToArray();
        }

        internal static async Task<(bool Ringing, byte Caller)?> ReadRingAsync(IMemoryClient memory, CancellationToken ct)
            => await TryReadBlockAsync(memory, Table.PhoneRingCallerOffset + 1, ct, Table.PhoneRingManagerOffset, 0) is { } ring
                ? ((ring[0] & 1) != 0, ring[Table.PhoneRingCallerOffset])
                : null;

        internal static async Task<byte[]?> ReadRegisteredContactsAsync(IMemoryClient memory, CancellationToken ct)
            => (await TryReadBlockAsync(memory, Table.PhoneContactCount, ct, Table.SaveDataOffset, Table.PokegearSaveOffset + Table.PhoneContactsOffset))
                ?.Where(id => id != 0xFF).ToArray();

        internal static async Task<(bool Waiting, ushort Item)?> ReadPhoneGiftAsync(IMemoryClient memory, byte contact, CancellationToken ct)
            => await TryReadBlockAsync(memory, 4, ct, Table.SaveDataOffset, Table.PokegearSaveOffset + Table.PhoneGiftsOffset + 4 * contact) is { } gift
                ? ((gift[0] & 2) != 0, BitConverter.ToUInt16(gift, 2))
                : null;

        internal static async Task<int?> ReadItemsPocketCountAsync(IMemoryClient memory, ushort item, CancellationToken ct)
            => (await TryReadBlockAsync(memory, 4 * Table.ItemsPocketSlots, ct, Table.SaveDataOffset, Table.ItemsPocketOffset))
                ?.Chunk(4).Where(slot => BitConverter.ToUInt16(slot, 0) == item).Sum(slot => BitConverter.ToUInt16(slot, 2));

        internal static async Task<Modality[]?> ReadRodsInBagAsync(IMemoryClient memory, CancellationToken ct)
        {
            ushort[]? items = (await TryReadBlockAsync(memory, 4 * Table.KeyItemsPocketSlots, ct, Table.SaveDataOffset, Table.KeyItemsPocketOffset))
                ?.Chunk(4).Select(slot => BitConverter.ToUInt16(slot, 0)).ToArray();
            return items is null ? null
                : new[] { Modality.OldRod, Modality.GoodRod, Modality.SuperRod }.Where(rod => items.Contains(HgssFishingEncounterEvent.ItemOf(rod))).ToArray();
        }

        internal static Task<bool?> ReadRadioTowerClearedAsync(IMemoryClient memory, CancellationToken ct)
            => ReadEventFlagAsync(memory, Table.RadioTowerFlag, ct);

        internal static async Task<bool?> ReadEventFlagAsync(IMemoryClient memory, int flag, CancellationToken ct)
            => await TryReadBlockAsync(memory, 1, ct, Table.SaveDataOffset, Table.EventFlagsOffset + (flag >> 3)) is { } flags
                ? (flags[0] & (1 << (flag & 7))) != 0
                : null;

        internal sealed record BugContest(int Weekday, bool Caught, bool NationalDex, int SportBalls, int Minutes);

        internal static async Task<(bool Read, BugContest? Contest)> ReadBugContestAsync(IMemoryClient memory, CancellationToken ct)
        {
            ChainBlockResult read = (await memory.ReadChainBlocksAsync(
                [new(Table.Anchor, [Table.BugContestOffset, 0], Table.BugContestMinutesOffset + 4)], ct: ct))[0];
            if (read.Status != ChainBlockStatus.Ok)
            {
                return (read is { Status: ChainBlockStatus.NullPointer, Hop: 1 }, null);
            }
            byte bits = read.Bytes[Table.BugContestBitsOffset];
            return (true, new(
                read.Bytes[Table.BugContestWeekdayOffset],
                (bits & 1) != 0,
                (bits & 2) != 0,
                BitConverter.ToUInt16(read.Bytes, Table.BugContestBallsOffset),
                BitConverter.ToInt32(read.Bytes, Table.BugContestMinutesOffset)));
        }

        internal static async Task<bool?> ReadNationalDexAsync(IMemoryClient memory, CancellationToken ct)
            => await TryReadBlockAsync(memory, 1, ct, Table.SaveDataOffset, Table.NationalDexOffset) is { } read ? read[0] != 0 : null;

        internal static async Task<(uint? State, bool Printing)?> ReadBugContestCaughtAsync(IMemoryClient memory, CancellationToken ct)
        {
            ChainBlockResult[] read = await memory.ReadChainBlocksAsync(
            [
                new(Table.Anchor, [Table.AppSlotsOffset, Table.SubAppOffset, 0], 4),
                new(Table.Anchor, [Table.AppSlotsOffset, Table.SubAppOffset, Table.AppDataOffset, Table.BugContestCaughtStateOffset], 4),
                new(Table.TextPrinterTasks, [], 4),
            ], ct: ct);
            (ChainBlockResult app, ChainBlockResult state, ChainBlockResult printer) = (read[0], read[1], read[2]);
            if (printer.Status != ChainBlockStatus.Ok)
            {
                return null;
            }
            bool printing = BitConverter.ToUInt32(printer.Bytes, 0) != 0;
            if (app is { Status: ChainBlockStatus.NullPointer, Hop: 2 }
                || (app.Status == ChainBlockStatus.Ok && BitConverter.ToUInt32(app.Bytes, 0) != Table.BugContestCaughtInit))
            {
                return (null, printing);
            }
            return (app.Status, state) switch
            {
                (ChainBlockStatus.Ok, { Status: ChainBlockStatus.Ok }) => (BitConverter.ToUInt32(state.Bytes, 0), printing),
                (ChainBlockStatus.Ok, { Status: ChainBlockStatus.NullPointer, Hop: 3 }) => (null, printing),
                _ => null,
            };
        }

        internal readonly record struct PokegearRead(bool? Open, int? PhoneState, int? CallState, byte? Caller, ushort? Script);

        internal static async Task<PokegearRead> ReadPokegearAsync(IMemoryClient memory, CancellationToken ct)
        {
            ChainBlockResult[] read = await memory.ReadChainBlocksAsync(
            [
                new(Table.Anchor, [Table.AppSlotsOffset, Table.SubAppOffset, 0], 4),
                new(Table.Anchor, [Table.AppSlotsOffset, Table.SubAppOffset, Table.AppDataOffset, Table.PokegearChildOffset, Table.OverlayProcStateOffset], 4),
                new(Table.Anchor, [Table.AppSlotsOffset, Table.SubAppOffset, Table.AppDataOffset, Table.PokegearChildDataOffset, Table.PhoneCallContextOffset, Table.PhoneCallStateOffset],
                    Table.PhoneCallScriptOffset + 2 - Table.PhoneCallStateOffset),
            ], ct: ct);
            (ChainBlockResult app, ChainBlockResult phone, ChainBlockResult call) = (read[0], read[1], read[2]);
            bool? open = app.Status == ChainBlockStatus.Ok ? BitConverter.ToUInt32(app.Bytes, 0) == Table.PokegearInit
                : app is { Status: ChainBlockStatus.NullPointer, Hop: 2 } ? false
                : null;
            if (open is not true)
            {
                return new(open, null, null, null, null);
            }
            int? phoneState = phone.Status == ChainBlockStatus.Ok ? BitConverter.ToInt32(phone.Bytes, 0) : null;
            return call.Status == ChainBlockStatus.Ok
                ? new(open, phoneState, BitConverter.ToInt32(call.Bytes, 0),
                    call.Bytes[Table.PhoneCallCallerOffset - Table.PhoneCallStateOffset],
                    BitConverter.ToUInt16(call.Bytes, Table.PhoneCallScriptOffset - Table.PhoneCallStateOffset))
                : new(open, phoneState, null, null, null);
        }

        internal readonly record struct CatchScreenRead(
            byte? MenuState, uint? Command, int? Script, int? CatchState, BattleBagRead? Bag, BattlePartyListRead? PartyList);

        internal sealed record BattleBagRead(
            byte State, byte Page, byte Pocket, byte BallSlot, byte BallScroll, byte LastUsedPocket, ushort LastUsedItem, (ushort Item, ushort Count)[] Balls);

        internal sealed record BattlePartyListRead(byte State, byte Slot, byte[] Order);

        internal static async Task<CatchScreenRead> ReadCatchScreenAsync(IMemoryClient memory, CancellationToken ct)
        {
            int tasksPerBlock = Table.SysTaskCount / 2;
            ChainBlockResult[] read = await memory.ReadChainBlocksAsync(
            [
                BattleSystemBlock(Table.GetterOffset + 4, Table.BattleContextOffset, Table.MenuStateOffset),
                BattleSystemBlock(4, Table.BattleContextOffset, Table.GetterOffset, Table.GetterStateOffset),
                new(Table.SaveAppTaskRoot, [Table.SysTaskArrayOffset, 0], tasksPerBlock * Table.SysTaskSize),
                new(Table.SaveAppTaskRoot, [Table.SysTaskArrayOffset, tasksPerBlock * Table.SysTaskSize], tasksPerBlock * Table.SysTaskSize),
            ], ct: ct);
            (ChainBlockResult context, ChainBlockResult getter) = (read[0], read[1]);
            uint[] functions = new[] { Required("The first half of the task array", read[2]), Required("The second half of the task array", read[3]) }
                .SelectMany(half => half.Chunk(Table.SysTaskSize))
                .Select(task => BitConverter.ToUInt32(task, Table.SaveAppTaskFunctionOffset)).ToArray();
            BattleBagRead? bag = await ReadBattleBagAsync(memory, Array.IndexOf(functions, Table.BattleBagTask), ct);
            BattlePartyListRead? partyList = await ReadBattlePartyListAsync(memory, Array.IndexOf(functions, Table.BattlePartyListTask), ct);
            if (context.Status != ChainBlockStatus.Ok)
            {
                return new(null, null, null, null, bag, partyList);
            }
            uint command = BitConverter.ToUInt32(context.Bytes, Table.ServerCommandOffset);
            int? script = command == HgssFieldSystemStateReader.ScriptRunning ? BitConverter.ToInt32(context.Bytes, Table.ScriptFileOffset) : null;
            int? catchState = script == Table.BallThrowScript && getter.Status == ChainBlockStatus.Ok ? BitConverter.ToInt32(getter.Bytes, 0) : null;
            return new(context.Bytes[Table.MenuStateOffset], command, script, catchState, bag, partyList);
        }

        private static async Task<BattleBagRead?> ReadBattleBagAsync(IMemoryClient memory, int entry, CancellationToken ct)
        {
            byte[][]? read = await ReadTaskAsync(memory, entry, Table.BattleBagTask,
            [
                ("The battle bag's state", [Table.BattleBagStateOffset], Table.BattleBagPocketOffset + 1 - Table.BattleBagStateOffset),
                ("The battle bag's balls", [Table.BattleBagItemsOffset + Table.BattleBagBallsPocket * Table.BattleBagPocketSize], Table.BattleBagPocketSize),
                ("The battle bag's arguments", [Table.BattleScreenArgumentsOffset, 0], Table.BattleBagScrollOffset + Table.BattleBagBallsPocket + 1),
            ], ct);
            if (read is null)
            {
                return null;
            }
            (byte[] state, byte[] balls, byte[] arguments) = (read[0], read[1], read[2]);
            return new(
                state[0],
                state[Table.BattleBagPageOffset - Table.BattleBagStateOffset],
                state[Table.BattleBagPocketOffset - Table.BattleBagStateOffset],
                arguments[Table.BattleBagSlotOffset + Table.BattleBagBallsPocket],
                arguments[Table.BattleBagScrollOffset + Table.BattleBagBallsPocket],
                arguments[Table.BattleBagLastPocketOffset],
                BitConverter.ToUInt16(arguments, Table.BattleBagLastItemOffset),
                balls.Chunk(4).Select(ball => (Item: BitConverter.ToUInt16(ball, 0), Count: BitConverter.ToUInt16(ball, 2)))
                    .TakeWhile(ball => ball.Item != 0).ToArray());
        }

        private static async Task<BattlePartyListRead?> ReadBattlePartyListAsync(IMemoryClient memory, int entry, CancellationToken ct)
            => await ReadTaskAsync(memory, entry, Table.BattlePartyListTask,
            [
                ("The battle party list's state", [Table.BattlePartyListStateOffset], 1),
                ("The battle party list's slot", [Table.BattleScreenArgumentsOffset, Table.BattlePartyListSlotOffset], 1),
                ("The battle party list's order", [Table.BattleScreenArgumentsOffset, Table.BattlePartyListOrderOffset], PokemonStateReader.MaxPartySize),
            ], ct) is { } read ? new(read[0][0], read[1][0], read[2]) : null;

        private static async Task<byte[][]?> ReadTaskAsync(
            IMemoryClient memory, int entry, uint function, (string What, int[] Hops, int Length)[] blocks, CancellationToken ct)
        {
            if (entry < 0)
            {
                return null;
            }
            int task = entry * Table.SysTaskSize;
            ChainBlockResult[] read = await memory.ReadChainBlocksAsync(
            [
                new(Table.SaveAppTaskRoot, [Table.SysTaskArrayOffset, task + Table.SaveAppTaskFunctionOffset], 4),
                .. blocks.Select(b => new ChainBlockRequest(Table.SaveAppTaskRoot, [Table.SysTaskArrayOffset, task + Table.SaveAppDataOffset, .. b.Hops], b.Length)),
            ], ct: ct);
            return BitConverter.ToUInt32(Required("The task's function", read[0]), 0) == function
                ? blocks.Zip(read.Skip(1), (block, result) => Required(block.What, result)).ToArray()
                : null;
        }

        internal readonly record struct CatchConditions(int? Terrain, int? Time, bool? Fishing, bool? SpeciesCaught, uint? Weather);

        internal static async Task<CatchConditions> ReadCatchConditionsAsync(IMemoryClient memory, ushort species, CancellationToken ct)
        {
            int dexBit = species - 1;
            ChainBlockResult[] read = await memory.ReadChainBlocksAsync(
            [
                BattleSystemBlock(Table.BattleTimeOffset + 4 - Table.BattleTerrainOffset, Table.BattleTerrainOffset),
                BattleSystemBlock(4, Table.BattleFishingOffset),
                BattleSystemBlock(1, Table.BattlePokedexOffset, Table.PokedexCaughtOffset + (dexBit >> 3)),
                BattleSystemBlock(4, Table.BattleContextOffset, Table.BattleWeatherOffset),
            ], ct: ct);
            byte[]?[] bytes = read.Select(r => r.Status == ChainBlockStatus.Ok ? r.Bytes : null).ToArray();
            return new(
                bytes[0] is { } terrain ? BitConverter.ToInt32(terrain, 0) : null,
                bytes[0] is { } time ? BitConverter.ToInt32(time, Table.BattleTimeOffset - Table.BattleTerrainOffset) : null,
                bytes[1] is { } fishing ? (BitConverter.ToUInt32(fishing, 0) & Table.BattleFishingBit) != 0 : null,
                bytes[2] is { } caught ? (caught[0] & (1 << (dexBit & 7))) != 0 : null,
                bytes[3] is { } weather ? BitConverter.ToUInt32(weather, 0) : null);
        }

        private static ChainBlockRequest BattleSystemBlock(int length, params int[] hops)
            => new(Table.Anchor, [Table.AppSlotsOffset, Table.SubAppOffset, Table.BattleSystemOffset, .. hops], length);

        private static byte[] Required(string what, ChainBlockResult read)
            => read.Status == ChainBlockStatus.Ok ? read.Bytes
                : throw new InvalidOperationException($"{what} did not read: {read.Status} at hop {read.Hop}.");

        private static async Task<byte[]?> TryReadBlockAsync(IMemoryClient memory, int length, CancellationToken ct, params int[] hops)
        {
            ChainBlockResult read = (await memory.ReadChainBlocksAsync([new(Table.Anchor, hops, length)], ct: ct))[0];
            return read.Status == ChainBlockStatus.Ok ? read.Bytes : null;
        }

        public Task<string?> SoftResetAsync(string macro, Func<Task>? beforeIntro, CancellationToken ct)
            => GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, macro), async () =>
            {
                if (beforeIntro is not null)
                {
                    await beforeIntro();
                }
                return await HgssStaticStart.WaitForIntroAsync(bot, Table, HgssStaticStart.IntroDeadline, ct);
            }, ct);

        public Task ContinueAsync(string macro, ILogger logger, CancellationToken ct)
            => GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, macro), () => Overworld.WaitForReadyAsync(bot.State, logger, ct), ct);

        private const int BattlePokemonBlockSize = 0xC0;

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

        public Task<PokemonBattleState?> GetPokemonBattleState(ILogger logger, int timeoutMs = 1000, CancellationToken ct = default)
            => GetPokemonBattleState(bot, bot.Profile, Table, logger, timeoutMs, ct);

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
    }
}
