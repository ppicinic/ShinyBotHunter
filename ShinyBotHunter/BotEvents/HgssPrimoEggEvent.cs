using ShinyBotHunter.Bot;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;
using ShinyBotHunter.Util;

namespace ShinyBotHunter.BotEvents
{
    /// <summary>
    /// Soft-reset hunt for a shiny from Primo's egg in HGSS (docs/specs/primo-egg-hunt.md,
    /// docs/research/primo-slugma-egg.md): the password from the trainer ID, Primo's two easy-chat prompts, the walk
    /// to the pacing line through the navigator, the shared hatch step, then save on a shiny or soft reset and go again.
    /// </summary>
    public class HgssPrimoEggEvent : AbstractBotEvent<PokemonData?>
    {
        // ScriptEnvironment's special variables from 0x8000; 0x800C, the script's result, is index 12.
        private const int SpecialVarCount = 14;
        private const int ResultVar = 12;

        // The navigator's values for a field script: how long its snapshot may stay the same, and the start press's confirm.
        private static readonly TimeSpan ScriptStale = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan ScriptPressConfirm = TimeSpan.FromSeconds(1);
        private const int ScriptPressAttempts = 3;
        private const string StartScriptMacro = "T.A;W.20";

        // How long the sub-app's overlay may stay the same while the easy-chat app opens (R36).
        private static readonly TimeSpan EasyChatOpenStale = TimeSpan.FromSeconds(10);

        private readonly IBot bot;
        private readonly string phase;
        private readonly StaticLocation location;
        private readonly PrimoEggConfig config;
        private readonly HgssPointerService addresses;
        private readonly PokemonStateReader reader;
        private readonly PokemonPersistenceService persistenceService;
        private readonly ShinyAlertService shinyAlertService;
        private readonly BotService botService;
        // One per run, so its press cache lasts across cycles (FR-7); touched only by this event's own task.
        private readonly HgssEasyChatInput easyChat;
        private readonly HgssEggHatch hatch;
        private readonly NavigatorEvent navigator;
        private readonly ILogger<HgssPrimoEggEvent> logger;
        // A plan's hook (FR-29): true when the plan picks another step on this weekday and hour. Null outside a plan; set once here.
        private readonly Func<DayOfWeek, int, bool>? endsAt;

        public HgssPrimoEggEvent(IBot bot, string phase, StaticLocation location, PrimoEggConfig config, IServiceProvider provider, BotService botService,
            Func<DayOfWeek, int, bool>? endsAt = null)
        {
            this.endsAt = endsAt;
            this.bot = bot;
            this.phase = phase;
            this.location = location;
            this.config = config;
            this.botService = botService;
            this.addresses = (HgssPointerService)bot.Addresses;
            this.reader = provider.GetRequiredService<PokemonStateReader>();
            this.persistenceService = provider.GetRequiredService<PokemonPersistenceService>();
            this.shinyAlertService = provider.GetRequiredService<ShinyAlertService>();
            this.logger = provider.GetRequiredService<ILogger<HgssPrimoEggEvent>>();
            this.easyChat = new HgssEasyChatInput(bot, bot, addresses, provider.GetRequiredService<ILogger<HgssEasyChatInput>>());
            this.hatch = new HgssEggHatch(bot, addresses, reader, TimeSpan.FromMilliseconds(config.HatchStaleMs), provider.GetRequiredService<ILogger<HgssEggHatch>>());
            this.navigator = new NavigatorEvent(reader, shinyAlertService, provider.GetRequiredService<ILogger<NavigatorEvent>>());
        }

        public override async Task<PokemonData?> ExecuteWithResultAsync(GameState gameState, CancellationToken cancellationToken)
        {
            PushRunningState(gameState);
            await botService.RefreshDashboardState();

            bool complete = false;
            try
            {
                // Resume after a parked shiny: the save alone, from the free field the operator left (FR-20a).
                if (gameState.TargetPokemon is { } unsaved)
                {
                    complete = await SaveShinyAsync(gameState, bot, addresses, persistenceService.AddCaughtPokemonAsync,
                        HgssStaticStart.Stale, HgssStaticStart.WriteStale, logger) is null;
                    await botService.RefreshDashboardState();
                    return complete ? unsaved.PokemonData : null;
                }
                await Overworld.WaitForReadyAsync(bot.State, logger, cancellationToken);
                if (await StartAsync(gameState, bot, addresses, reader, location, endsAt is not null, async () =>
                {
                    logger.LogInformation("[PrimoEgg] walking to the anchor at map {Map}, tile ({X}, {Y}) through the navigator", location.Anchor.Map, location.Anchor.X, location.Anchor.Y);
                    return $"the navigator in {await NavigateAsync(bot, navigator, location.Anchor.Map, location.Anchor.X, location.Anchor.Y, cancellationToken)}";
                }, logger, cancellationToken) is not null)
                {
                    return null;
                }
                ushort trainerId = await ReadTrainerIdAsync(bot, addresses, cancellationToken);
                ushort[] password = PrimoPassword.Encode(trainerId, config.Egg);
                logger.LogInformation("[PrimoEgg] trainer ID {TrainerId}, password {Word1} {Word2} / {Word3} {Word4}", trainerId, password[0], password[1], password[2], password[3]);

                while (!cancellationToken.IsCancellationRequested)
                {
                    uint eggPid = await GetEggAsync(password, cancellationToken);
                    await WalkToLineAsync(bot, navigator, config, logger, cancellationToken);
                    await hatch.PaceUntilHatchAsync(BuildPaceMacro(), cancellationToken);
                    PokemonData hatched = await hatch.HatchAsync(eggPid, cancellationToken);

                    var persistPokemon = new PersistPokemonData()
                    {
                        PokemonData = hatched,
                        DateTime = DateTime.UtcNow,
                        Game = bot.GameFlavor,
                        Phase = phase,
                        GameFileName = bot.GameFileName,
                    };
                    await persistenceService.AddEncounterAsync(persistPokemon);
                    logger.LogInformation("[PrimoEgg] Hatched {Name}, shinyValue={ShinyValue}, shiny={Shiny}", hatched.Name, hatched.ShinyValue, hatched.IsShiny);

                    if (hatched.IsShiny)
                    {
                        // The unsaved shiny, read by Resume. Written by this hunt's task before it parks, read by the Resume
                        // task. BotEventRunner starts that task only after this task's teardown has cleared EventTask under
                        // the slot gate, and ResumeAsync runs under the same gate, so the two never run at once and the gate
                        // orders the write before the read. No lock.
                        gameState.TargetPokemon = persistPokemon;
                        logger.LogInformation("[PrimoEgg] Shiny {Name}. Saving.", hatched.Name);
                        await shinyAlertService.NotifyTargetFoundAsync(persistPokemon, "hatched");
                        if (await SaveShinyAsync(gameState, bot, addresses, persistenceService.AddCaughtPokemonAsync,
                            HgssStaticStart.Stale, HgssStaticStart.WriteStale, logger) is not null)
                        {
                            return null;
                        }
                        complete = true;
                        await botService.RefreshDashboardState();
                        return hatched;
                    }

                    await SoftResetAsync(cancellationToken);
                    // FR-29: the plan is asked only here, back on the anchor after the reset and before Primo is talked to.
                    if (endsAt is not null && await PlanLeavesAsync(bot, endsAt, logger, cancellationToken))
                    {
                        CompleteState(gameState);
                        return null;
                    }
                }
            }
            finally
            {
                if (!complete)
                {
                    // Cancelled or thrown out of: nothing is driving the bot any more, so nothing stays held.
                    bot.ClearMacro();
                }
            }

            return null;
        }

        // -- The cycle ------------------------------------------------------------------------------

        // Primo's conversation, from the first A to the egg in the party (FR-5). Returns the egg's PID.
        private async Task<uint> GetEggAsync(ushort[] password, CancellationToken ct)
        {
            Func<string, Task> press = async macro =>
            {
                bot.RunMacroString(macro);
                await bot.WaitForMacroAsync(ct);
            };
            await GameStateWait.PressUntilAsync(bot.State, () => press(StartScriptMacro), "Primo's script to start",
                s => s.Screen == GameScreen.FieldTask && s.Script == addresses.PrimoScript, ScriptPressConfirm, ScriptPressAttempts, ct);

            await PromptAsync(1, "Primo's script", password, press, ct);
            ushort[] vars = await PromptAsync(2, "Primo's script after prompt 1", password, press, ct);
            string? refusal = Refusal(vars[ResultVar], config.Egg);
            if (refusal is not null)
                throw new InvalidOperationException($"Primo gave no egg: {refusal}.");
            logger.LogInformation("[PrimoEgg] outcome {Outcome} (party count)", vars[ResultVar]);

            await NavigatorEvent.PressThroughScriptAsync(bot.State, addresses, press, "Primo's script after the egg", ScriptStale, logger, ct);

            PokemonState party = await reader.GetPartyState(bot);
            for (int i = 0; i < party.PartySize; i++)
            {
                PokemonData mon = party.PartyPokemon[i]!;
                if (!mon.IsEgg || mon.Species != config.EggSpecies) continue;
                logger.LogInformation("[PrimoEgg] egg in slot {Slot}, pid={Pid:X8}", i + 1, mon.PID);
                return mon.PID;
            }
            string species = string.Join(", ", Enumerable.Range(0, party.PartySize).Select(i => party.PartyPokemon[i]!.Species));
            throw new InvalidOperationException($"No species {config.EggSpecies} egg in the party after Primo's script; the party holds species {species}.");
        }

        // Presses through Primo's text to the easy-chat app, enters the prompt's two words, confirms, and stops at the next
        // message. Returns the special variables, once the prompt's two words are checked.
        private async Task<ushort[]> PromptAsync(int prompt, string waitingFor, ushort[] password, Func<string, Task> press, CancellationToken ct)
        {
            await NavigatorEvent.PressThroughScriptAsync(bot.State, addresses, press, waitingFor, ScriptStale, logger, ct, EasyChatOpened);
            await WaitForEasyChatAsync(ct);
            int first = 2 * (prompt - 1);
            await easyChat.EnterAsync(0, password[first], ct);
            await easyChat.EnterAsync(1, password[first + 1], ct);
            await easyChat.ConfirmAsync(ct);
            await NavigatorEvent.PressThroughScriptAsync(bot.State, addresses, press, $"Primo's script after prompt {prompt}", ScriptStale, logger, ct, AtMessage(addresses));
            ushort[] vars = await ReadSpecialVarsAsync(bot, addresses, ct);
            CheckWords(vars, prompt, password);
            logger.LogInformation("[PrimoEgg] after prompt {Prompt}: 0x{FirstVar:X4}={FirstValue} 0x{SecondVar:X4}={SecondValue}", prompt, 0x8000 + first, vars[first], 0x8001 + first, vars[first + 1]);
            return vars;
        }

        // Polls the sub-app's overlay id until it is the easy-chat app's; throws naming what it saw when that stays the same (R36).
        private async Task WaitForEasyChatAsync(CancellationToken ct)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync<(uint? Overlay, string Seen)>(async () =>
            {
                ChainBlockResult read = (await bot.ReadChainBlocksAsync(new[]
                {
                    new ChainBlockRequest(addresses.Anchor, new[] { addresses.AppSlotsOffset, addresses.SubAppOffset, addresses.AppOverlayIdOffset }, 4),
                }, ct: ct))[0];
                return read.Status == ChainBlockStatus.Ok
                    ? (BitConverter.ToUInt32(read.Bytes, 0), $"overlay {BitConverter.ToUInt32(read.Bytes, 0)}")
                    : (null, $"{read.Status} at hop {read.Hop}");
            }, v => v.Overlay == addresses.EasyChatOverlayId, EasyChatOpenStale, null, ct);
            if (!matched)
            {
                throw new InvalidOperationException(
                    $"Waited for the easy-chat app (overlay {addresses.EasyChatOverlayId}) to open; the sub-app stayed {last.Seen} for {EasyChatOpenStale.TotalSeconds:0} s");
            }
        }

        // Back to the save facing Primo; anywhere else stops the hunt with where the player is (FR-11).
        private async Task SoftResetAsync(CancellationToken ct)
        {
            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.SoftResetMacro));
            await bot.WaitForMacroAsync(ct);
            if (await HgssStaticStart.WaitForIntroAsync(bot, addresses, HgssStaticStart.IntroDeadline, ct) is { } introStop)
            {
                throw new InvalidOperationException(introStop);
            }

            bot.RunMacroString(MacroRegistry.Instance.GetMacro(bot.GameFlavor, config.ContinueMacro));
            await bot.WaitForMacroAsync(ct);
            await Overworld.WaitForReadyAsync(bot.State, logger, ct);

            string? where = await WrongPlaceAsync(bot.Overworld, location, ct);
            if (where is not null)
            {
                throw new InvalidOperationException(
                    $"After the soft reset the player is on {where}, not facing Primo on map {location.Anchor.Map}, tile ({location.Anchor.X}, {location.Anchor.Y}).");
            }
        }

        // The Togepi hunt's pacing macro over this config's line: the M command holds a direction until the coordinate lands.
        private string BuildPaceMacro()
        {
            if (config.IsVerticalCorridor)
            {
                return $"M.Up.{config.HatchLow}.{addresses.TrainerY};M.Down.{config.HatchHigh}.{addresses.TrainerY}";
            }
            return $"M.Left.{config.HatchLow}.{addresses.TrainerX};M.Right.{config.HatchHigh}.{addresses.TrainerX}";
        }

        // The dashboard decides which actions a slot offers from the top of this stack.
        private static void PushRunningState(GameState gameState)
        {
            if (gameState.State.Count == 0)
            {
                gameState.State.Push(EventState.Running);
            }
            else
            {
                gameState.SwapState(EventState.Running);
            }
        }

        private static void CompleteState(GameState gameState)
        {
            if (gameState.State.Count == 0)
            {
                gameState.State.Push(EventState.Complete);
            }
            else
            {
                gameState.SwapState(EventState.Complete);
            }
        }

        // -- Steps, internal for the tests --------------------------------------------------------

        // The visible trainer ID, [[FieldSystem + 0x0C] + 0x84] (read table R31).
        internal static async Task<ushort> ReadTrainerIdAsync(IMemoryClient memory, HgssPointerService addresses, CancellationToken ct)
        {
            ChainBlockResult read = (await memory.ReadChainBlocksAsync(
                new[] { new ChainBlockRequest(addresses.Anchor, new[] { addresses.SaveDataOffset, addresses.TrainerIdOffset }, 2) }, ct: ct))[0];
            if (read.Status != ChainBlockStatus.Ok)
                throw new InvalidOperationException($"[PrimoEgg] the trainer ID read failed: {read.Status} at hop {read.Hop}");
            return BitConverter.ToUInt16(read.Bytes, 0);
        }

        // The script's special variables 0x8000 to 0x800D, from the running script's environment (read table R33).
        internal static async Task<ushort[]> ReadSpecialVarsAsync(IMemoryClient memory, HgssPointerService addresses, CancellationToken ct)
        {
            ChainBlockResult read = (await memory.ReadChainBlocksAsync(new[]
            {
                new ChainBlockRequest(addresses.Anchor,
                    new[] { addresses.TaskManagerOffset, addresses.ScriptEnvironmentOffset, addresses.ScriptSpecialVarsOffset }, 2 * SpecialVarCount),
            }, ct: ct))[0];
            if (read.Status != ChainBlockStatus.Ok)
                throw new InvalidOperationException($"[PrimoEgg] the script's special variables read failed: {read.Status} at hop {read.Hop}");
            ushort[] vars = new ushort[SpecialVarCount];
            for (int i = 0; i < SpecialVarCount; i++) vars[i] = BitConverter.ToUInt16(read.Bytes, 2 * i);
            return vars;
        }

        // Prompt 1 writes 0x8000 and 0x8001, prompt 2 writes 0x8002 and 0x8003; both must hold the words entered.
        internal static void CheckWords(ushort[] vars, int prompt, ushort[] password)
        {
            int first = 2 * (prompt - 1);
            if (vars[first] == password[first] && vars[first + 1] == password[first + 1]) return;
            throw new InvalidOperationException(
                $"after prompt {prompt}, 0x{0x8000 + first:X4} and 0x{0x8001 + first:X4} read {vars[first]}, {vars[first + 1]}; " +
                $"entered {password[first]}, {password[first + 1]}");
        }

        // 0x800C after the password check (scr_seq_0860_T22PC0101.s): 1 to 5 is the party count after the egg; anything
        // else is why there is no egg. The already-received branch leaves the egg type in 0x800C, so it is the config's egg.
        internal static string? Refusal(ushort result, int egg)
        {
            if (result is >= 1 and <= 5) return null;
            if (result is 255 or 0) return "Primo refused the password";
            if (result == egg) return "this save already received the egg (FLAG_GOT_SLUGMA_EGG_FROM_PRIMO is set)";
            if (result == 6) return "the party is full";
            return $"Primo's script ended with result {result}";
        }

        // Where Primo's text ends: the easy-chat app has replaced the field.
        internal static bool EasyChatOpened(GameSnapshot snapshot) => snapshot.Screen == GameScreen.OtherApp;

        // Where the text after a prompt is stopped: the next message, before any press. The variables are only certain to
        // be written once the script has moved on, and on the egg-given path 0x800C holds the party count only until
        // CloseMsg after message 18, the first message after prompt 2.
        internal static Func<GameSnapshot, bool> AtMessage(HgssPointerService addresses) => s => s.Native == addresses.PrintingNative;

        // Null on the location's anchor and facing, otherwise where the player is.
        internal static async Task<string?> WrongPlaceAsync(IOverworldReader overworld, StaticLocation location, CancellationToken ct)
        {
            ushort map = await overworld.GetMapIdAsync(ct);
            (short x, short y) = await overworld.GetPositionAsync(ct);
            Direction facing = await overworld.GetFacingAsync(ct);
            if (map == location.Anchor.Map && x == location.Anchor.X && y == location.Anchor.Y && facing == location.Facing) return null;
            return $"map {map}, tile ({x}, {y}), facing {facing.ToString().ToLowerInvariant()}";
        }

        // The shiny's gated save (FR-20, FR-20a) from a free field, on the shiny branch and on Resume; uncancellable, as the
        // save it replaced was. A gate that fails parks the hunt in Waiting with the shiny kept and nothing recorded or reset,
        // so Resume saves again. Null when saved, recorded and complete; otherwise the sentence.
        internal static async Task<string?> SaveShinyAsync(GameState state, IBot bot, HgssPointerService a, Func<PersistPokemonData, Task> addCaught,
            TimeSpan stale, TimeSpan writeStale, ILogger logger)
        {
            var (_, stop) = await HgssStaticStart.SaveAsync(bot, a, stale, writeStale, logger, CancellationToken.None);
            if (stop is not null)
            {
                bot.ClearMacro();
                logger.LogWarning("[PrimoEgg] parked: {Stop}", stop);
                state.SwapState(EventState.Waiting);
                return stop;
            }
            await addCaught(state.TargetPokemon!);
            await bot.FlushSave(CancellationToken.None);
            state.TargetPokemon = null;
            CompleteState(state);
            return null;
        }

        // #723: a party that already holds Primo's egg, or what hatched from it, means this game has had it, and saving it keeps
        // that. Start's refusal, the event's stop and a plan step's park.
        internal const string Received = "The party holds a Slugma or a Slugma egg, so this game has already had Primo's egg and the bot will not save it. " +
            "Close the emulator (Cancel on its entry until it closes), start it again with Launch Bot + Continue to load the last save, and press Run. " +
            "A Slugma that is not Primo's goes in the PC first.";

        // The sentence when any party member is the species, egg or hatched; otherwise null.
        internal static string? AlreadyReceived(PokemonState party, int species)
            => Enumerable.Range(0, party.PartySize).Any(i => party.PartyPokemon[i]!.Species == species) ? Received : null;

        // Everything before the first cycle, from one party read: a game that already had the egg stops at Run and parks a
        // plan's step in Waiting; then FR-28's full party, plan only; then the walk in, the turn and the save (FR-17, FR-19),
        // with no reset before the first cycle (FR-20). Nothing is pressed before the walk. Null when saved on the anchor,
        // otherwise the sentence a plan's step parked with; a failed read and the start's stop throw.
        internal static async Task<string?> StartAsync(GameState state, IBot bot, HgssPointerService a, PokemonStateReader reader, StaticLocation location, bool inPlan,
            Func<Task<string>> walk, ILogger logger, CancellationToken ct)
        {
            PokemonState party = await reader.GetPartyState(bot);
            if (AlreadyReceived(party, location.Species) is { } received)
            {
                if (!inPlan)
                {
                    throw new InvalidOperationException(received);
                }
                logger.LogWarning("[PrimoEgg] parked: {Received}", received);
                state.SwapState(EventState.Waiting);
                return received;
            }
            // FR-28: a plan's step reads the party when it begins; with no free slot it parks before anything is saved.
            if (inPlan && ParkOnFullParty(state, party.PartySize, logger))
            {
                return BotService.PartyFull(party.PartySize);
            }
            if (await HgssStaticStart.RunAsync(bot, a, location, walk, logger, ct) is { } startStop)
            {
                throw new InvalidOperationException(startStop);
            }
            return null;
        }

        // FR-28: a full party parks the plan's step in Waiting with Start's sentence; nothing is pressed. True when parked.
        internal static bool ParkOnFullParty(GameState state, int partySize, ILogger logger)
        {
            if (partySize < 6)
            {
                return false;
            }
            logger.LogWarning("[PrimoEgg] parked: {Stop}", BotService.PartyFull(partySize));
            state.SwapState(EventState.Waiting);
            return true;
        }

        // FR-29 and FR-30: the live clock read after the reset, asked of the plan; presses nothing. True when another step is picked.
        internal static async Task<bool> PlanLeavesAsync(IBot bot, Func<DayOfWeek, int, bool> endsAt, ILogger logger, CancellationToken ct)
        {
            var (weekday, hour, _) = await ((HgssFieldSystemStateReader)bot.State).ReadClockAndRepelAsync(ct);
            if (!endsAt((DayOfWeek)weekday, hour))
            {
                return false;
            }
            logger.LogInformation("[PrimoEgg] after the reset the clock reads {Weekday} {Hour}h; the plan picks another step", (DayOfWeek)weekday, hour);
            return true;
        }

        // From Primo's tile to the pacing line (FR-8): the heal flow's return walk, with the line's tile as its destination.
        internal static async Task WalkToLineAsync(IBot bot, NavigatorEvent navigator, PrimoEggConfig config, ILogger logger, CancellationToken ct)
        {
            logger.LogInformation("[PrimoEgg] walking to the line at map {Map}, tile ({X}, {Y}) through the navigator", config.LineMapId, config.LineX, config.LineY);
            EventState navigatorState = await NavigateAsync(bot, navigator, config.LineMapId, config.LineX, config.LineY, ct);
            await CheckOnLineAsync(bot.Overworld, config, navigatorState, ct);
            logger.LogInformation("[PrimoEgg] on the line at map {Map}, tile ({X}, {Y})", config.LineMapId, config.LineX, config.LineY);
        }

        // The heal flow's return walk to a tile, through the navigator; the state the navigator handed back. A walk to the
        // player's own tile presses nothing.
        internal static async Task<EventState> NavigateAsync(IBot bot, NavigatorEvent navigator, int map, int x, int y, CancellationToken ct)
        {
            GameState walk = new() { Bot = bot, Profile = bot.Profile, StartMapId = map, StartX = x, StartY = y };
            walk.State.Push(EventState.ReturnToStart);
            await navigator.ExecuteWithResultAsync(walk, ct);
            return walk.State.Peek();
        }

        // The navigator hands back DecideOverworldAction for an abandoned route too, so the walk is confirmed by position.
        internal static async Task CheckOnLineAsync(IOverworldReader overworld, PrimoEggConfig config, EventState navigatorState, CancellationToken ct)
        {
            ushort map = await overworld.GetMapIdAsync(ct);
            (short x, short y) = await overworld.GetPositionAsync(ct);
            if (map == config.LineMapId && x == config.LineX && y == config.LineY) return;
            throw new InvalidOperationException(
                $"The walk to the line stopped at map {map}, tile ({x}, {y}), the navigator in {navigatorState}; " +
                $"the line starts at map {config.LineMapId}, tile ({config.LineX}, {config.LineY}).");
        }
    }
}
