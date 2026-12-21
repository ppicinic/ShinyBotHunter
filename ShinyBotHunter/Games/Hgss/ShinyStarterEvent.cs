using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Hgss
{
    public sealed record StarterFind(PersistPokemonData Shiny, string? Stop, Func<Task<string?>> SaveAgain);

    public sealed class StarterLeftOpenException(string message, PokemonData? shiny) : InvalidOperationException(message)
    {
        public PokemonData? Shiny { get; } = shiny;
    }

    public class HgssShinyStarterEvent : AbstractBotEvent<StarterFind?>
    {
        // CreateNewSave's save stands here; free on it with no sub-app and no party, the starter screen never opened.
        private const ushort LabMap = 61;
        private static readonly (short X, short Y) LabTile = (8, 5);
        // The cursor changed 384 to 401 ms after a press (press-readings.md, "The HGSS starter hunt", R-c).
        private static readonly TimeSpan CursorConfirm = TimeSpan.FromSeconds(2);
        private const uint SelectEndCursor = 2;
        private const int CursorPresses = 2;
        private const byte AppHop = 2;

        private IBot bot;
        private GameFlavor flavor;
        private IPokemonParser parser;
        private PokemonPersistenceService encounterService;
        private ILogger<HgssShinyStarterEvent> logger;
        private readonly HgssPointerService a = HgssSession.Table;

        public HgssShinyStarterEvent(IPokemonParser parser, PokemonPersistenceService encounterService, IBot bot, GameFlavor flavor, ILogger<HgssShinyStarterEvent> logger)
        {
            this.logger = logger;
            this.bot = bot;
            this.flavor = flavor;
            this.parser = parser;
            this.encounterService = encounterService;
        }

        public int[] BotPositions { get { return []; } }

        private readonly record struct StarterRead(bool Ready, bool NoApp, byte? Party, string Seen);

        public override Task<StarterFind?> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken = default)
            => RunAsync(HgssStaticStart.IntroDeadline, HgssStaticStart.Stale, CursorConfirm, cancellationToken);

        internal async Task<StarterFind?> RunAsync(TimeSpan introDeadline, TimeSpan stale, TimeSpan cursorConfirm, CancellationToken cancellationToken)
        {
            PersistPokemonData? shinyPokemon = null;
            bool keepOpen = false;
            try
            {
                await bot.LaunchAsync();
                if (await HgssStaticStart.WaitForIntroAsync(bot, a, introDeadline, cancellationToken) is { } introStop)
                {
                    throw new InvalidOperationException(introStop);
                }
                uint ball = 0;
                while (shinyPokemon is null && !cancellationToken.IsCancellationRequested)
                {
                    var (opened, starters, last) = await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(flavor, "SelectStarterFull"),
                        () => WaitForStarterScreenAsync(stale, cancellationToken), cancellationToken);
                    if (!opened)
                    {
                        if (!await NeverOpenedAsync(last, cancellationToken))
                        {
                            keepOpen = true;
                            string stop = $"{bot.GameFileName}: SelectStarterFull did not end on the starter screen taking input with the cursor on Totodile " +
                                $"and three valid previews; the reads stayed the same for {stale.TotalSeconds:0.#} s, last seen {last.Seen}. " +
                                "The emulator is left open: a starter may be on screen.";
                            logger.LogError("[ShinyStarter] {Stop}", stop);
                            throw new StarterLeftOpenException(stop, starters.FirstOrDefault(s => s.IsShiny));
                        }
                        logger.LogWarning("[ShinyStarter] {Game}: SelectStarterFull never opened the starter screen ({Seen}); soft resetting.", bot.GameFileName, last.Seen);
                    }
                    else
                    {
                        DateTime now = DateTime.UtcNow;
                        List<PersistPokemonData> pokemonData = new List<PersistPokemonData>();
                        for (uint i = 0; i < starters.Length; i++)
                        {
                            PokemonData starter = starters[i];
                            PersistPokemonData persistPokemonData = new PersistPokemonData()
                            {
                                PokemonData = starter,
                                DateTime = now,
                                Game = flavor,
                                Phase = "1-1 Starters",
                                GameFileName = bot.GameFileName,
                            };
                            pokemonData.Add(persistPokemonData);
                            if (starter.IsShiny && shinyPokemon is null)
                            {
                                shinyPokemon = persistPokemonData;
                                ball = i;
                            }
                            logger.LogInformation("SPID: {Species}, PID: {Pid}", starter.Species, starter.PID);
                        }
                        await this.encounterService.AddEncounterAsync(pokemonData);
                    }
                    if (shinyPokemon is null && await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(flavor, "SoftReset"),
                        () => HgssStaticStart.WaitForIntroAsync(bot, a, introDeadline, cancellationToken), cancellationToken) is { } resetStop)
                    {
                        throw new InvalidOperationException(resetStop);
                    }
                }
                if (shinyPokemon is null)
                {
                    return null;
                }
                if (await TakeAndSaveAsync(shinyPokemon.PokemonData, ball, stale, cursorConfirm) is { } takeStop)
                {
                    keepOpen = true;
                    logger.LogError("[ShinyStarter] Shiny {Name} found on {Game} and left on screen: {Stop}", shinyPokemon.PokemonData.Name, bot.GameFileName, takeStop);
                    return Find(shinyPokemon, takeStop, stale);
                }
                await bot.FlushSave(CancellationToken.None);
                await this.encounterService.AddCaughtPokemonAsync(shinyPokemon);
                return Find(shinyPokemon, null, stale);
            }
            catch (Exception ex) when (shinyPokemon is not null && (ex is HttpRequestException or IOException or TaskCanceledException))
            {
                keepOpen = true;
                string stop = $"The emulator did not answer after the shiny was read ({ex.GetType().Name}: {ex.Message}).";
                logger.LogError(ex, "[ShinyStarter] Shiny {Name} found on {Game} and left on screen: {Stop}", shinyPokemon.PokemonData.Name, bot.GameFileName, stop);
                return Find(shinyPokemon, stop, stale);
            }
            finally
            {
                if (!keepOpen)
                {
                    await bot.DisposeAsync();
                }
            }
        }

        private StarterFind Find(PersistPokemonData shiny, string? stop, TimeSpan stale) => new(shiny, stop, () => SaveParkedAsync(shiny, stale));

        private async Task<string?> SaveParkedAsync(PersistPokemonData shiny, TimeSpan stale)
        {
            CancellationToken uncancellable = CancellationToken.None;
            try
            {
                var (taken, take) = await GameStateWait.TryUntilAsync(() => ReadTakeAsync(uncancellable),
                    t => t.Free && t.Party == 1 && t.Pid == shiny.PokemonData.PID, stale, changed: null, uncancellable);
                if (!taken)
                {
                    return $"{bot.GameFileName}: {shiny.PokemonData.Name} is not in the party (the field free, party 1, slot 1 PID {shiny.PokemonData.PID:X8}); " +
                        $"the reads stayed the same for {stale.TotalSeconds:0.#} s, last seen {take.Seen}. Nothing pressed.";
                }
                var (_, saveStop) = await HgssStaticStart.SaveAsync(bot, a, stale, HgssStaticStart.WriteStale, logger, uncancellable);
                if (saveStop is not null)
                {
                    return saveStop;
                }
                await bot.FlushSave(uncancellable);
                await this.encounterService.AddCaughtPokemonAsync(shiny);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
            {
                return $"The emulator did not answer while saving the shiny ({ex.GetType().Name}: {ex.Message}).";
            }
            await bot.DisposeAsync();
            return null;
        }

        private async Task<(bool Opened, PokemonData[] Starters, StarterRead Last)> WaitForStarterScreenAsync(TimeSpan stale, CancellationToken ct)
        {
            PokemonData[] starters = [];
            var (matched, last) = await GameStateWait.TryUntilAsync(async () =>
            {
                ChainBlockResult[] read = await bot.ReadChainBlocksAsync(new[]
                {
                    new ChainBlockRequest(a.Anchor, new[] { a.AppSlotsOffset, a.SubAppOffset, a.OverlayExecOffset }, 4),
                    new ChainBlockRequest(a.Anchor, new[] { a.AppSlotsOffset, a.SubAppOffset, a.OverlayProcStateOffset }, 4),
                    new ChainBlockRequest(a.Anchor, new[] { a.AppSlotsOffset, a.SubAppOffset, a.AppDataOffset, a.StarterCursorOffset }, 4),
                    new ChainBlockRequest(a.Anchor, new[] { (int)a.StarterPreviewOffset }, 3 * a.PartyPokemonSize),
                    new ChainBlockRequest(a.Anchor, new[] { a.PartySize }, 1),
                }, ct: ct);
                uint? exec = UInt(read[0]);
                uint? procState = UInt(read[1]);
                uint? cursor = UInt(read[2]);
                PokemonData?[] previews = read[3].Status != ChainBlockStatus.Ok ? [null, null, null]
                    : [.. Enumerable.Range(0, 3).Select(i => parser.Parse(read[3].Bytes[(i * a.PartyPokemonSize)..((i + 1) * a.PartyPokemonSize)]))];
                byte? party = read[4].Status == ChainBlockStatus.Ok ? read[4].Bytes[0] : null;
                bool valid = previews.All(p => p is { IsCorrupt: false });
                starters = valid ? previews.Select(p => p!).ToArray() : [];
                string seen = $"exec {Show(exec, read[0], "X8")}, proc_state {Show(procState, read[1])}, cursor {Show(cursor, read[2])}, previews " +
                    string.Join(" / ", previews.Select(p => p is null ? "none" : $"{p.Species} {p.PID:X8}{(p.IsCorrupt ? " corrupt" : "")}")) +
                    $", party {Show(party, read[4])}";
                return new StarterRead(exec == a.ChooseStarterMain && procState == a.ChooseStarterInput && cursor == SelectEndCursor && valid,
                    read[0] is { Status: ChainBlockStatus.NullPointer, Hop: AppHop }, party, seen);
            }, r => r.Ready, stale, changed: null, ct);
            return (matched, starters, last);
        }

        private async Task<bool> NeverOpenedAsync(StarterRead last, CancellationToken ct)
        {
            if (!last.NoApp || last.Party != 0)
            {
                return false;
            }
            GameSnapshot game = await bot.State.ReadAsync(ct);
            ushort map = await bot.Overworld.GetMapIdAsync(ct);
            (short X, short Y) tile = await bot.Overworld.GetPositionAsync(ct);
            return game.Screen == GameScreen.FieldFree && map == LabMap && tile == LabTile;
        }

        private async Task<string?> TakeAndSaveAsync(PokemonData shiny, uint ball, TimeSpan stale, TimeSpan cursorConfirm)
        {
            CancellationToken uncancellable = CancellationToken.None;
            uint? cursor = SelectEndCursor;
            string press = ball == 0 ? "T.Left" : "T.Right";
            int presses = 0;
            if (ball != SelectEndCursor)
            {
                (_, cursor, presses) = await GameStateWait.TryPressUntilAsync(bot, press, () => ReadCursorAsync(uncancellable), c => c == ball,
                    cursorConfirm, CursorPresses, uncancellable, dropped: c => c == SelectEndCursor);
            }
            if (cursor != ball)
            {
                return $"{bot.GameFileName}: the starter cursor read {cursor?.ToString() ?? "nothing"} after {presses} {press}, not {ball}, {shiny.Name}'s ball. Nothing taken.";
            }

            var (taken, take) = await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(flavor, "TakeStarter"),
                () => GameStateWait.TryUntilAsync(() => ReadTakeAsync(uncancellable), t => t.Free && t.Party == 1 && t.Pid == shiny.PID, stale, changed: null, uncancellable), uncancellable);
            if (!taken)
            {
                return $"{bot.GameFileName}: TakeStarter did not end with {shiny.Name} taken (the field free, party 1, slot 1 PID {shiny.PID:X8}); " +
                    $"the reads stayed the same for {stale.TotalSeconds:0.#} s, last seen {take.Seen}. Not saved.";
            }

            var (_, saveStop) = await HgssStaticStart.SaveAsync(bot, a, stale, HgssStaticStart.WriteStale, logger, uncancellable);
            return saveStop;
        }

        private async Task<uint?> ReadCursorAsync(CancellationToken ct)
            => UInt((await bot.ReadChainBlocksAsync(new[]
            {
                new ChainBlockRequest(a.Anchor, new[] { a.AppSlotsOffset, a.SubAppOffset, a.AppDataOffset, a.StarterCursorOffset }, 4),
            }, ct: ct))[0]);

        private async Task<(bool Free, byte? Party, uint? Pid, string Seen)> ReadTakeAsync(CancellationToken ct)
        {
            GameSnapshot game = await bot.State.ReadAsync(ct);
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(new[]
            {
                new ChainBlockRequest(a.Anchor, new[] { a.PartySize }, 1),
                new ChainBlockRequest(a.Anchor, new[] { a.PartySlots }, a.PartyPokemonSize),
            }, ct: ct);
            byte? party = read[0].Status == ChainBlockStatus.Ok ? read[0].Bytes[0] : null;
            PokemonData? slot = read[1].Status == ChainBlockStatus.Ok ? parser.Parse(read[1].Bytes) : null;
            uint? pid = slot is { IsCorrupt: false } ? slot.PID : null;
            return (game.Screen == GameScreen.FieldFree, party, pid, $"{game}, party {Show(party, read[0])}, slot 1 PID {(pid is null ? "unreadable" : $"{pid:X8}")}");
        }

        private static uint? UInt(ChainBlockResult read) => read.Status == ChainBlockStatus.Ok ? BitConverter.ToUInt32(read.Bytes, 0) : null;

        private static string Show<T>(T? value, ChainBlockResult read, string format = "") where T : struct, IFormattable
            => value is { } v ? (format.Length > 0 ? "0x" : "") + v.ToString(format, null) : $"{read.Status} at hop {read.Hop}";
    }
}
