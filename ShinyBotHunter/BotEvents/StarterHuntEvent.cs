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
    /// <summary>
    /// Soft-reset hunt for a shiny Ruby/Sapphire starter on one emulator.
    ///
    /// Ruby and Sapphire do not show the starter when it is chosen -- the pokemon is not revealed
    /// until the Zigzagoon battle is under way -- so unlike the HGSS hunt there is nothing to inspect
    /// before committing. The bot picks the configured ball, advances into the battle, and only then
    /// reads what it got. That is also the only version of this a player could perform, which is the
    /// rule the bot is held to.
    ///
    /// A shiny does not end the hunt on its own: the event parks and hands the emulator back so the
    /// battle can be played manually, then saves and finishes when it is resumed.
    /// </summary>
    public class StarterHuntEvent : AbstractBotEvent<PokemonData?>
    {
        private readonly IBot bot;
        private readonly GameContext context;
        private readonly StarterHuntEntry entry;
        private readonly StarterHuntConfig config;
        // Shared with the other runs of this hunt and nothing else, so booting is serialised across
        // the wave without gating any other event's emulators.
        private readonly SemaphoreSlim launchGate;
        private readonly PokemonStateReader reader;
        private readonly PokemonPersistenceService persistence;
        private readonly LegalityService legality;
        private readonly ShinyAlertService alerts;
        private readonly IStarterHuntSteps steps;
        private readonly StarterSaveFiles saveFiles;
        private readonly ushort expectedSpecies;
        private readonly ILogger<StarterHuntEvent> logger;

        /// <summary>The shiny that ended the hunt, once one has been found and kept.</summary>
        public PokemonData? Result { get; private set; }

        /// <summary>Verdict from the most recent attempt, so the keep decision does not re-analyse.</summary>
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

            // Fails here rather than mid-hunt: both are name lookups that either resolve now or never.
            config.Validate();
            config.MacroForStarter(entry.Starter);
            // Resolved now so a starter name the metadata does not know fails at the start rather
            // than after the first battle.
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
                // Throws rather than returning nothing, so reaching here means the pokemon is known.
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

                // Hand the emulator back rather than finishing. Parking on Waiting is what keeps this
                // instance alive so Resume re-enters it with the battle already won.
                logger.LogInformation("[StarterHunt] Shiny {Name} on {Recording}. {ParkInstruction}", starter.Name, entry.RecordingName, steps.ParkInstruction);
                state.State.Push(EventState.Waiting);
                return Result;
            }

            return null;
        }

        /// <summary>
        /// The keep decision: null keeps the starter, "" is a plain reset, anything else is the line to log before
        /// the reset.
        /// </summary>
        internal static string? ResetLine(PokemonData starter, StarterHuntEntry entry, LegalityResult? verdict)
        {
            if (!starter.IsShiny)
            {
                return "";
            }

            // Gender is decided by the same PID as shininess, so a hunt that needs a female
            // (RS has no Ditto, and only a female passes the species on at the daycare) has to
            // fold it into the keep condition rather than fix it afterwards.
            if (IsNotFemaleDiscard(starter, entry))
            {
                // A deliberate discard of a real shiny, so it is said as loudly as possible. The
                // encounter row already recorded it, PID and all.
                return $"[StarterHunt] {NotFemaleSentence(starter, entry)}";
            }

            // An illegal shiny is not kept: a catch no real game could have produced corrupts
            // exactly the data the hunt exists to collect, so its row is marked as failed and it is hunted past.
            if (verdict is not null && !verdict.IsLegal)
            {
                return $"[StarterHunt] {entry.RecordingName}: skipping illegal shiny and continuing.";
            }

            return null;
        }

        /// <summary>
        /// Logs the reset line and, for a legal shiny reset past under RequireFemale, sends it to Discord through
        /// <paramref name="tell"/>. True when the starter is reset, false when it is kept.
        /// </summary>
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

        /// <summary>
        /// One reset cycle: continue, take the ball, advance into the battle, read what came out.
        ///
        /// Either returns the pokemon that was obtained or throws. There is deliberately no third
        /// outcome: anything that resets without knowing what the pokemon was could be resetting over
        /// a shiny, and no record of it would survive.
        /// </summary>
        private async Task<PokemonData> AttemptAsync(string milestone, CancellationToken cancellationToken)
        {
            if (!await steps.TakeStarterAsync(expectedSpecies, cancellationToken))
            {
                // Not a reason to reset on its own. The pokemon is created when the ball is chosen,
                // so one exists whether or not it made it onto the screen -- and it could be the
                // shiny. The read below decides; this only says the battle did not look right.
                logger.LogInformation(
                    "[StarterHunt] {Recording}: the starter never appeared on the field; " +
                    "reading the party anyway before deciding.", entry.RecordingName);
            }

            PokemonData starter = await ReadStarterAsync(cancellationToken);

            // Analysed once and reused for the keep decision, so a shiny is never checked twice.
            // A shiny is always checked; everything else only while QA logging is on.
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

        /// <summary>The attempt's encounter row.</summary>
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

        /// <summary>
        /// Waits for the emulator to actually be running the game before any macro is sent.
        ///
        /// This used to be a fixed wall-clock delay, which is only ever a guess at how long BizHawk
        /// takes to start and load a ROM -- and the guess gets worse the more emulators start at once.
        /// A macro that begins early does not fail: every press lands somewhere unintended, the run
        /// walks off its route, and it can end up in a battle it was never meant to be in.
        ///
        /// A memory read succeeding proves both that the tool is listening and that the core is
        /// running, which is the thing actually being waited for.
        /// </summary>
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

        /// <summary>
        /// Reads the starter, retrying until the game agrees with what was selected.
        ///
        /// The battle flag turns on before the pokemon is out of its ball, and the party is not
        /// settled at that point: most reads fail validation outright, and one decoded stale memory
        /// that happened to pass the checksum and reported a Nidorino in a Mudkip hunt. The checksum
        /// cannot catch that on its own -- it sums all four substructures, so it is blind to which
        /// one is which -- but the hunt knows which ball it chose, and a species that is not the one
        /// selected means the read was too early rather than that the game handed over something
        /// else.
        /// </summary>
        /// <returns>The starter. Never returns without one; it throws instead.</returns>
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
                        // Reported rather than accepted: taking it would file a species the player
                        // never chose, and quietly poison the encounter data.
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

            // Never reset on this. A reset says "that one was not a target", and an unreadable party
            // does not say that -- the pokemon sitting there could be the shiny this hunt exists to
            // find, and resetting would destroy it with no record that it ever existed. Unknown is
            // not the same as uninteresting, so the hunt stops and says so instead.
            string diagnostic = await DescribePartyMemoryAsync(bot, bot.Addresses);
            throw new InvalidOperationException(
                $"Could not read the starter on {entry.RecordingName} within {config.StarterReadTimeoutMs}ms " +
                $"({lastProblem}). Refusing to reset, because the pokemon on screen may be a shiny and " +
                $"resetting would lose it. Party memory at the time: {diagnostic}");
        }

        /// <summary>
        /// Dumps the party memory a failed read was looking at, so the cause is diagnosable from the
        /// log rather than by reproducing it.
        /// </summary>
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

        /// <summary>
        /// Saves the game after the player has finished the battle, then flushes so the save reaches
        /// disk rather than sitting in the emulator.
        /// </summary>
        private async Task FinishShinyAsync(GameState state, CancellationToken cancellationToken)
        {
            await steps.SaveAfterShinyAsync(saveFiles.SaveRamFile, cancellationToken);

            // The save either produced this copy's file or it did not; saying "saved" on faith is how
            // a failed save went unnoticed until the shiny was gone.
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

        /// <summary>
        /// Boots the emulator and waits for it to answer, one wave member at a time. The gate is held
        /// across both because an emulator that has been started but has not yet answered is exactly
        /// the one still competing for the machine.
        /// </summary>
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

        /// <summary>
        /// The block the pokemon was decoded from. Legality analysis reads bytes rather than a parsed
        /// model, so handing it the original avoids two decoders disagreeing.
        /// </summary>
        private static byte[] RawOf(PokemonData data) => data.RawBytes ?? Array.Empty<byte>();
    }
}
