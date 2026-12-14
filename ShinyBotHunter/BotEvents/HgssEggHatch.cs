using System.Diagnostics;
using ShinyBotHunter.Bot;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.BotEvents
{
    // Paces until the game starts the hatch script, then answers it from memory; every press is confirmed by the next
    // read (docs/research/primo-slugma-egg.md, "Counting to the hatch", "The hatch").
    public class HgssEggHatch
    {
        private static readonly TimeSpan CounterLogInterval = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan PressConfirm = TimeSpan.FromSeconds(1);
        private const int PressAttempts = 3;
        private const string A = "H.A.4";

        private readonly IBot bot;
        private readonly HgssPointerService addresses;
        private readonly PokemonStateReader party;
        private readonly TimeSpan stale;
        private readonly ILogger<HgssEggHatch> logger;

        public HgssEggHatch(IBot bot, HgssPointerService addresses, PokemonStateReader party, TimeSpan stale, ILogger<HgssEggHatch> logger)
        {
            this.bot = bot;
            this.addresses = addresses;
            this.party = party;
            this.stale = stale;
            this.logger = logger;
        }

        // Paces until field script 2021 starts; a step counter unchanged for stale means something is in the way.
        public async Task PaceUntilHatchAsync(string pacingMacro, CancellationToken ct)
        {
            bot.RunRepeatMacro(pacingMacro);
            try
            {
                GameSnapshot snapshot = default;
                Stopwatch sinceLog = Stopwatch.StartNew();
                var (hatching, counter) = await GameStateWait.TryUntilAsync<byte?>(async () =>
                {
                    snapshot = await bot.State.ReadAsync(ct);
                    return snapshot.Script == addresses.HatchEggScript ? null : await ReadCounterAsync(ct);
                }, c => c is null, stale, c =>
                {
                    if (c is null || sinceLog.Elapsed < CounterLogInterval) return;
                    logger.LogInformation("[EggHatch] day care step counter {Counter}", c);
                    sinceLog.Restart();
                }, ct);
                if (!hatching)
                {
                    throw new GameStateTimeoutException(
                        $"script {addresses.HatchEggScript} while pacing; the day care step counter stayed {counter} for {stale.TotalSeconds:0.###} s",
                        snapshot);
                }
            }
            finally
            {
                bot.ClearMacro();
                await bot.WaitForMacroAsync();
            }
        }

        public async Task<PokemonData> HatchAsync(uint eggPid, CancellationToken ct)
        {
            uint hatchApp = addresses.HatchOverlayId;
            await WaitAsync("\"Oh?\" (script 2021 at WaitABPress)",
                v => v.Snapshot.Script == addresses.HatchEggScript && v.Snapshot.Native == addresses.WaitABPressNative, ct);

            await PressAsync(A, "the A at \"Oh?\" to be taken", v => v.Snapshot.Native != addresses.WaitABPressNative, ct);
            await WaitAsync($"the hatch app (overlay {hatchApp}) to open", v => v.Overlay == hatchApp, ct);

            var view = await WaitAsync("the nickname question's Yes/No", v => v.Overlay == hatchApp && v.Cursor is 1 or 2, ct);
            if (view.Cursor == 1)
            {
                await PressAsync(GameStateWait.MenuWait + "H.Down.4", "the cursor on No", v => v.Cursor == 2, ct);
            }

            await PressAsync(GameStateWait.MenuWait + A, "the A on No to be taken", v => v.Cursor != 2 || v.Overlay != hatchApp, ct);
            await WaitAsync($"the hatch app (overlay {hatchApp}) to close", v => v.Overlay != hatchApp, ct);
            await WaitAsync("the field to be free after the hatch", v => v.Snapshot.Screen == GameScreen.FieldFree, ct);

            PokemonState state = await party.GetPartyState(bot);
            for (int i = 0; i < state.PartySize; i++)
            {
                PokemonData mon = state.PartyPokemon[i]!;
                if (mon.PID != eggPid) continue;
                if (mon.IsEgg)
                    throw new InvalidOperationException($"Party slot {i + 1} (pid {eggPid:X8}) is still an egg after the hatch script ended");
                logger.LogInformation("[EggHatch] slot {Slot}: {Name} (species {Species}), pid {Pid:X8}", i + 1, mon.Name, mon.Species, mon.PID);
                return mon;
            }
            throw new InvalidOperationException($"No party slot holds pid {eggPid:X8} after the hatch script ended");
        }

        // Day care step counter, followed from FieldSystem through saveData each read (saveData moves between boots).
        private async Task<byte> ReadCounterAsync(CancellationToken ct)
        {
            ChainBlockResult read = (await bot.ReadChainBlocksAsync(
                new[] { new ChainBlockRequest(addresses.Anchor, new[] { addresses.SaveDataOffset, addresses.EggStepCounterOffset }, 1) }, ct: ct))[0];
            if (read.Status != ChainBlockStatus.Ok)
                throw new InvalidOperationException($"[EggHatch] the day care step counter read failed: {read.Status} at hop {read.Hop}");
            return read.Bytes[0];
        }

        private async Task<(GameSnapshot Snapshot, uint? Overlay, byte? Cursor)> ReadViewAsync(CancellationToken ct)
        {
            GameSnapshot snapshot = await bot.State.ReadAsync(ct);
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(new ChainBlockRequest[]
            {
                new(addresses.Anchor, new[] { addresses.AppSlotsOffset, addresses.SubAppOffset, addresses.AppOverlayIdOffset }, 4),
                new(addresses.Anchor, new[] { addresses.AppSlotsOffset, addresses.SubAppOffset, addresses.AppDataOffset,
                    addresses.HatchYesNoOffset, addresses.HatchYesNoCursorOffset }, 1),
            }, ct: ct);
            uint? overlay = read[0].Status == ChainBlockStatus.Ok ? BitConverter.ToUInt32(read[0].Bytes, 0) : null;
            byte? cursor = read[1].Status == ChainBlockStatus.Ok ? read[1].Bytes[0] : null;
            return (snapshot, overlay, cursor);
        }

        private async Task<(GameSnapshot Snapshot, uint? Overlay, byte? Cursor)> WaitAsync(
            string waitingFor, Func<(GameSnapshot Snapshot, uint? Overlay, byte? Cursor), bool> until, CancellationToken ct)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync(() => ReadViewAsync(ct), until, stale, null, ct);
            return matched ? last : throw new GameStateTimeoutException($"{waitingFor} ({Describe(last)})", last.Snapshot);
        }

        private async Task PressAsync(
            string macro, string waitingFor, Func<(GameSnapshot Snapshot, uint? Overlay, byte? Cursor), bool> taken, CancellationToken ct)
        {
            var (matched, last) = await GameStateWait.TryPressUntilAsync(() => ReadViewAsync(ct), async () =>
            {
                bot.RunMacroString(macro);
                await bot.WaitForMacroAsync(ct);
            }, taken, PressConfirm, PressAttempts, ct);
            if (!matched)
                throw new GameStateTimeoutException($"{waitingFor} after {PressAttempts} presses of {macro} ({Describe(last)})", last.Snapshot);
            logger.LogInformation("[EggHatch] {Macro}: {View}, {Snapshot}", macro, Describe(last), last.Snapshot);
        }

        private static string Describe((GameSnapshot Snapshot, uint? Overlay, byte? Cursor) view) =>
            $"overlay {view.Overlay?.ToString() ?? "none"}, cursor {view.Cursor?.ToString() ?? "none"}";
    }
}
