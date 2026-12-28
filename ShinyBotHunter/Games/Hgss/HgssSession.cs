using ShinyBotHunter.Emulators;
using ShinyBotHunter.Macro;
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
