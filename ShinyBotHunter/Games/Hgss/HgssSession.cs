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

        internal static async Task<bool?> ReadRadioTowerClearedAsync(IMemoryClient memory, CancellationToken ct)
            => await TryReadBlockAsync(memory, 1, ct, Table.SaveDataOffset, Table.EventFlagsOffset + (Table.RadioTowerFlag >> 3)) is { } flags
                ? (flags[0] & (1 << (Table.RadioTowerFlag & 7))) != 0
                : null;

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
