using Microsoft.Extensions.Options;
using ShinyBotHunter.Bot;
using ShinyBotHunter.Context;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;
using System.Threading.Channels;

namespace ShinyBotHunter.BotEvents
{
    // A shiny parks the hunt and hands the emulator back for the battle to be played by hand; Resume saves and ends it.
    public class StarterHuntEvent : AbstractBotEvent<PokemonData?>
    {
        private readonly IBot bot;
        private readonly GameContext context;
        private readonly StarterHuntEntry entry;
        private readonly StarterHuntConfig config;
        // Shared with the other runs of this hunt and nothing else, so booting is serialised across the wave without
        // gating any other event's emulators.
        private readonly SemaphoreSlim launchGate;
        private readonly PokemonStateReader reader;
        private readonly PokemonPersistenceService persistence;
        private readonly LegalityService legality;
        private readonly ShinyAlertService alerts;
        private readonly IStarterHuntSteps steps;
        private readonly StarterSaveFiles saveFiles;
        private readonly ushort expectedSpecies;
        private readonly ILogger<StarterHuntEvent> logger;

        public PokemonData? Result { get; private set; }

        // The most recent attempt's verdict, so the keep decision does not re-analyse.
        private LegalityResult? lastVerdict;

        public StarterHuntEvent(IBot bot, GameContext context, StarterHuntEntry entry, StarterHuntConfig config, SemaphoreSlim launchGate, IServiceProvider provider)
        {
            this.bot = bot;
            this.context = context;
            this.entry = entry;
            this.config = config;
            this.launchGate = launchGate;
            this.reader = provider.GetRequiredService<PokemonStateReader>();
            this.persistence = provider.GetRequiredService<PokemonPersistenceService>();
            this.legality = provider.GetRequiredService<LegalityService>();
            this.alerts = provider.GetRequiredService<ShinyAlertService>();
            this.logger = provider.GetRequiredService<ILogger<StarterHuntEvent>>();
            var settings = provider.GetRequiredService<IOptions<ApplicationSettings>>().Value;

            // Fails here rather than mid-hunt: both are name lookups that resolve now or never.
            config.Validate();
            config.MacroForStarter(entry.Starter);
            // Resolved now, so a starter name the metadata does not know fails at the start, not after a battle.
            expectedSpecies = (ushort)provider.GetRequiredService<PokemonMetadataService>()
                .GetPokemonMetadata(entry.Starter).Id;
            steps = bot.Profile.CreateStarterHuntSteps!(provider, bot, entry, config);
            this.saveFiles = new StarterSaveFiles(bot, context, entry, config, provider.GetRequiredService<StarterHuntStateStore>(), steps, settings.ROMBaseDirectory, settings.BizHawkBaseDirectory, provider.GetRequiredService<ILogger<StarterSaveFiles>>());
        }

        public override async Task<PokemonData?> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            // Re-entered after the player finished the battle by hand.
            if (state.State.Count > 0 && state.State.Peek() == EventState.Resume)
            {
                await FinishShinyAsync(state, cancellationToken);
                return Result;
            }

            await saveFiles.EnsureSaveExistsAsync(LaunchAndWaitReadyAsync, cancellationToken);
            await LaunchAndWaitReadyAsync(cancellationToken);

            while (!cancellationToken.IsCancellationRequested)
            {
                PokemonData starter = await AttemptAsync(state.Milestone, cancellationToken);

                if (await ReportResetAsync(starter, entry, lastVerdict, alerts.NotifyStopAsync, logger))
                {
                    await steps.SoftResetAsync(cancellationToken);
                    continue;
                }

                Result = starter;
                state.TargetPokemon = new PersistPokemonData
                {
                    PokemonData = starter,
                    Game = bot.GameFlavor,
                    Phase = state.Milestone,
                    GameFileName = entry.RecordingName,
                    DateTime = DateTime.UtcNow,
                };

                // Parking on Waiting keeps this instance alive, so Resume re-enters it with the battle already won.
                logger.LogInformation("[StarterHunt] Shiny {Name} on {Recording}. {ParkInstruction}", starter.Name, entry.RecordingName, steps.ParkInstruction);
                state.State.Push(EventState.Waiting);
                return Result;
            }

            return null;
        }

        // Null keeps the starter, "" is a plain reset, anything else is the line to log before the reset.
        internal static string? ResetLine(PokemonData starter, StarterHuntEntry entry, LegalityResult? verdict)
        {
            if (!starter.IsShiny)
            {
                return "";
            }

            // Gender comes from the same PID as shininess, so a hunt that needs a female (RS has no Ditto, and only a
            // female passes the species on at the daycare) folds it into the keep condition.
            if (IsNotFemaleDiscard(starter, entry))
            {
                // A deliberate discard of a real shiny, said as loudly as possible; the encounter row already has it.
                return $"[StarterHunt] {NotFemaleSentence(starter, entry)}";
            }

            // An illegal shiny is not kept: a catch no real game could produce corrupts the data the hunt collects, so
            // its row is marked as failed and it is hunted past.
            if (verdict is not null && !verdict.IsLegal)
            {
                return $"[StarterHunt] {entry.RecordingName}: skipping illegal shiny and continuing.";
            }

            return null;
        }

        internal static async Task<bool> ReportResetAsync(PokemonData starter, StarterHuntEntry entry, LegalityResult? verdict, Func<string, Task> tell, ILogger logger)
        {
            if (ResetLine(starter, entry, verdict) is not { } line)
            {
                return false;
            }
            if (line.Length > 0)
            {
                logger.LogInformation("{Line}", line);
            }

            // An illegal shiny never reaches Discord, whichever line it was logged under.
            if (IsNotFemaleDiscard(starter, entry) && (verdict is null || verdict.IsLegal))
            {
                try
                {
                    await tell(NotFemaleSentence(starter, entry));
                }
                catch (ChannelClosedException ex)
                {
                    logger.LogWarning(ex, "[StarterHunt] The not-female message was not sent; resetting anyway.");
                }
            }
            return true;
        }

        private static bool IsNotFemaleDiscard(PokemonData starter, StarterHuntEntry entry) =>
            starter.IsShiny && entry.RequireFemale && starter.Gender != 2;

        private static string NotFemaleSentence(PokemonData starter, StarterHuntEntry entry) =>
            $"!!! {entry.RecordingName}: SHINY {starter.Name} PID {starter.PID:X8} is " +
            "not female and RequireFemale is set. Resetting past it, as configured.";

        // Returns the Pokemon or throws, never a third outcome: a reset without knowing it could be over a shiny.
        private async Task<PokemonData> AttemptAsync(string milestone, CancellationToken cancellationToken)
        {
            if (!await steps.TakeStarterAsync(expectedSpecies, cancellationToken))
            {
                // Not a reason to reset: the Pokemon is created when the ball is chosen, so one exists whether or not
                // it reached the screen, and it could be the shiny. The read below decides.
                logger.LogInformation(
                    "[StarterHunt] {Recording}: the starter never appeared on the field; " +
                    "reading the party anyway before deciding.", entry.RecordingName);
            }

            PokemonData starter = await ReadStarterAsync(cancellationToken);

            // Analysed once and reused for the keep decision, so a shiny is never checked twice.
            if (config.LogLegalityForEveryEncounter || starter.IsShiny)
            {
                lastVerdict = legality.Analyze(RawOf(starter), bot.GameFlavor);
                string gender = starter.Gender switch { 1 => "M", 2 => "F", _ => "-" };
                string label = $"{entry.RecordingName} {starter.Name} ({gender}) PID {starter.PID:X8}{(starter.IsShiny ? " SHINY" : "")}";
                if (lastVerdict.IsLegal)
                {
                    logger.LogInformation("[StarterHunt] legality OK   {Label}", label);
                }
                else
                {
                    logger.LogInformation("[StarterHunt] legality FAIL {Label}{NewLine}{Report}", label, Environment.NewLine, lastVerdict.Report);
                }
            }
            else
            {
                lastVerdict = null;
            }

            await persistence.AddEncounterAsync(EncounterRow(starter, bot.GameFlavor, milestone, entry, lastVerdict));

            return starter;
        }

        internal static PersistPokemonData EncounterRow(PokemonData starter, GameFlavor flavor, string milestone, StarterHuntEntry entry, LegalityResult? verdict)
            // An illegal shiny is kept in the log but does not count as a shiny (docs/decisions/global.md).
            => new()
            {
                PokemonData = starter,
                Game = flavor,
                Phase = milestone,
                GameFileName = entry.RecordingName,
                DateTime = DateTime.UtcNow,
                LegalityFailed = starter.IsShiny && verdict is { IsLegal: false },
            };

        // A memory read succeeding proves the tool is listening and the core is running. A macro sent earlier does not
        // fail: its presses land somewhere unintended and the run walks off its route.
        private async Task WaitUntilEmulatorReadyAsync(CancellationToken cancellationToken)
        {
            string lastProblem = "no attempt completed";

            var (answered, _) = await GameStateWait.TryUntilAsync(async () =>
            {
                try
                {
                    await bot.ReadUShortAsync(bot.Addresses.Anchor);
                    return true;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
                {
                    lastProblem = ex.Message;
                    return false;
                }
            }, a => a, stale: null, changed: null, cancellationToken, TimeSpan.FromMilliseconds(config.LaunchReadyTimeoutMs));

            if (!answered)
            {
                throw new TimeoutException(
                    $"Emulator for {entry.RecordingName} was not responding {config.LaunchReadyTimeoutMs}ms after " +
                    $"launch, so no macro was sent ({lastProblem}).");
            }
            await steps.AfterLaunchAsync(cancellationToken);
        }

        // The battle flag turns on before the party settles, and a stale read can pass the checksum (blind to which
        // substructure is which), so a species other than the one chosen means the read was too early.
        private async Task<PokemonData> ReadStarterAsync(CancellationToken cancellationToken)
        {
            string lastProblem = "no attempt completed";

            var (_, starter) = await GameStateWait.TryUntilAsync<PokemonData?>(async () =>
            {
                try
                {
                    PokemonState party = await reader.GetPartyState(bot);
                    PokemonData? first = party.PartySize > 0 ? party.PartyPokemon[0] : null;

                    if (first is null || first.IsCorrupt)
                    {
                        lastProblem = "party empty or undecodable";
                    }
                    else if (first.Species != expectedSpecies)
                    {
                        lastProblem = $"read {first.Name} ({first.Species}) but {entry.Starter} ({expectedSpecies}) was chosen";
                    }
                    else
                    {
                        return first;
                    }
                }
                catch (PartyReadUnavailableException ex)
                {
                    lastProblem = ex.Message;
                }
                return null;
            }, p => p is not null, stale: null, changed: null, cancellationToken, TimeSpan.FromMilliseconds(config.StarterReadTimeoutMs));

            if (starter is not null)
            {
                return starter;
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Never reset on this: the unread Pokemon could be the shiny, and a reset would destroy it with no record.
            string diagnostic = await DescribePartyMemoryAsync(bot, bot.Addresses);
            throw new InvalidOperationException(
                $"Could not read the starter on {entry.RecordingName} within {config.StarterReadTimeoutMs}ms " +
                $"({lastProblem}). Refusing to reset, because the pokemon on screen may be a shiny and " +
                $"resetting would lose it. Party memory at the time: {diagnostic}");
        }

        internal static async Task<string> DescribePartyMemoryAsync(IMemoryClient memory, IPointerService addresses)
        {
            try
            {
                // Anchor addressing (Diamond, Pearl, Platinum) points at the block the party sits in; absolute (Ruby,
                // Sapphire) is the party's own address.
                byte count;
                byte[] head;
                if (addresses.PartyAddressing == PartyAddressing.Anchor)
                {
                    count = await memory.ReadByteViaPointerAsync(addresses.Anchor, addresses.PartySize);
                    head = await memory.ReadBytesViaPointerAsync(addresses.Anchor, 32, CancellationToken.None, addresses.PartySlots);
                }
                else
                {
                    count = await memory.ReadByteAsync((uint)(addresses.Anchor + addresses.PartySize));
                    head = await memory.ReadBytesAsync((uint)(addresses.Anchor + addresses.PartySlots), 32);
                }
                return $"count={count} slot0[0..31]={Convert.ToHexString(head)}";
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
            {
                return $"unavailable ({ex.Message})";
            }
        }

        private async Task FinishShinyAsync(GameState state, CancellationToken cancellationToken)
        {
            await steps.SaveAfterShinyAsync(saveFiles.SaveRamFile, cancellationToken);

            // A save is believed only once its file exists: one trusted on faith can fail unnoticed until the shiny
            // is gone.
            if (!File.Exists(saveFiles.SaveRamFile))
            {
                throw new InvalidOperationException(
                    $"No save appeared at {saveFiles.SaveRamFile} after saving. The shiny is still on the " +
                    "paused emulator; save manually before closing anything.");
            }

            if (state.TargetPokemon is not null)
            {
                await persistence.AddCaughtPokemonAsync(state.TargetPokemon);
                Result = state.TargetPokemon.PokemonData;
            }

            state.SwapState(EventState.Complete);
            logger.LogInformation("[StarterHunt] {Recording}: saved and recorded.", entry.RecordingName);
        }

        // The gate is held across the launch and the first answer: an emulator started but not yet answering is the
        // one still competing for the machine.
        private async Task LaunchAndWaitReadyAsync(CancellationToken cancellationToken)
        {
            await launchGate.WaitAsync(cancellationToken);
            try
            {
                await bot.LaunchAsync();
                await WaitUntilEmulatorReadyAsync(cancellationToken);
            }
            finally
            {
                launchGate.Release();
            }
        }

        // Legality analysis reads bytes, not a parsed model; handing it the original avoids two decoders disagreeing.
        private static byte[] RawOf(PokemonData data) => data.RawBytes ?? Array.Empty<byte>();
    }
}
