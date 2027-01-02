using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;

namespace ShinyBotHunter.Games.Hgss
{
    internal class HgssBugContestEvent(
        IReadOnlyDictionary<DayOfWeek, string> milestones, PokemonStateReader reader,
        Func<GameState, CancellationToken, Task<EventState>> walk,
        Func<GameState, HgssSession.BugContest, CancellationToken, Task<string?>> huntInside,
        Func<string, Task> notifyStop, ILogger<HgssBugContestEvent> logger) : AbstractBotEvent<EventState>
    {
        private const int ParkMap = 487;
        private const string StartTalk = "T.A;W.20";
        private const string NationalDexStop = "This save has the National Dex, and the hunt cannot run on it: its tables are not built.";

        private static readonly (int Map, int X, int Y) Guard = (102, 25, 3);
        private static readonly (int Map, int X, int Y) GoldenrodNurse = (185, 8, 13);
        private static readonly StaticLocation GuardSpot = new("the guard", "", StaticKind.Gift, 0, new Anchor(Guard.Map, Guard.X, Guard.Y, 0, 0), Direction.Left, true);
        private static readonly EventLeg WalkLeg = new(new ShinyTarget(), "Other", new EncounterParams(EncounterType.Spin), TrainType.None, null, null);
        private static readonly TimeSpan TurnConfirm = TimeSpan.FromSeconds(1);
        private static readonly DayOfWeek[] ContestDays = [DayOfWeek.Tuesday, DayOfWeek.Thursday, DayOfWeek.Saturday];

        // Touched only by this event's one loop; Resume starts it after it returned: no lock.
        private bool walking;
        private bool healTrip;
        private bool savedAtTheGuard;
        private string step = "";

        internal TimeSpan TalkConfirm { get; init; } = TimeSpan.FromSeconds(3);
        internal TimeSpan Stale { get; init; } = HgssFieldScript.ScriptStale;

        internal static string? HealReason(PokemonData lead)
        {
            if (lead.HP * 2 < lead.MaxHP)
            {
                return $"the lead has {lead.HP} of {lead.MaxHP} HP";
            }
            byte[] copyThatPk4Decrypts = lead.RawBytes!.ToArray();
            var pk = new PKHeX.Core.PK4(copyThatPk4Decrypts);
            int[] ups = [pk.Move1_PPUps, pk.Move2_PPUps, pk.Move3_PPUps, pk.Move4_PPUps];
            foreach (var (move, moveUps) in lead.Moves.Zip(ups))
            {
                string? kind = MoveEffects.IsFalseSwipe(move.Id) ? "False Swipe"
                    : MoveEffects.PutsToSleep(move.Id) ? "the sleep move"
                    : MoveEffects.Paralyzes(move.Id) ? "the paralysis move"
                    : null;
                int max = pk.GetMovePP((ushort)move.Id, moveUps);
                if (kind is not null && move.PP * 2 < max)
                {
                    return $"{kind} has {move.PP} of {max} PP";
                }
            }
            return null;
        }

        internal static string MilestoneFor(DayOfWeek day, IReadOnlyList<Milestone> generated, IEnumerable<PhaseInfo> saved, string gameFile)
        {
            Milestone contest = generated.Single(m => m.Day == day);
            List<PhaseInfo> made = saved.Where(p => p.Location == contest.Id).ToList();
            List<PhaseInfo> usable = made.Where(p => PhaseInfoService.OffFileRefusal(p, gameFile) is null).ToList();
            return usable switch
            {
                [var one] => one.Name,
                [var first, var second, ..] => throw new InvalidOperationException($"{first.Name} and {second.Name} are both made for {contest.Name}: archive one of them."),
                _ => throw new InvalidOperationException(PhaseInfoService.OffFileRefusal(made.FirstOrDefault(), gameFile)
                    ?? $"No milestone is made for {contest.Name}: make it in the Milestone Editor, New from game data."),
            };
        }

        internal static async Task<IReadOnlyDictionary<DayOfWeek, string>> RefuseStartAsync(IBot bot, PokemonStateReader reader,
            IReadOnlyList<Milestone> generated, IEnumerable<PhaseInfo> saved, IReadOnlyList<DayOfWeek> days, bool planStep, ILogger logger, CancellationToken ct)
        {
            if ((await bot.State.ReadAsync(ct)).Screen != GameScreen.FieldFree)
            {
                throw new InvalidOperationException(WildStart.StandInTheField);
            }
            if (await HgssSession.ReadNationalDexAsync(bot, ct) ?? throw Unread("The National Dex flag"))
            {
                throw new InvalidOperationException("Bug-Catching Contest does not run on a save with the National Dex yet: its tables are not built.");
            }
            var (read, contest) = await HgssSession.ReadBugContestAsync(bot, ct);
            if (!read)
            {
                throw Unread("The Bug-Catching Contest");
            }
            if (contest is not null)
            {
                throw new InvalidOperationException("A Bug-Catching Contest is already running: finish it or reset the game, then start again.");
            }
            if (!planStep)
            {
                if (days.Except(ContestDays).ToList() is [var day, ..])
                {
                    throw new InvalidOperationException($"The Bug-Catching Contest runs only on Tuesday, Thursday and Saturday; the game's clock says {day}.");
                }
                if (await HgssSession.ReadEventFlagAsync(bot, HgssSession.Table.BugContestDoneTodayFlag, ct) ?? throw Unread("Today's Bug-Catching Contest flag"))
                {
                    throw new InvalidOperationException("Today's Bug-Catching Contest is already done on this save and the game allows one a day: start on the next contest day, or from a save made before it.");
                }
            }
            Dictionary<DayOfWeek, string> milestones = days.ToDictionary(day => day, day => MilestoneFor(day, generated, saved, bot.GameFileName));
            PokemonState party = await ReadPartyAsync(bot, reader, ct);
            if (party.BoxesLoaded && party.BoxPokemon.All(box => box.All(slot => slot is not null)))
            {
                throw new InvalidOperationException("The party has six Pokémon and the PC is full, so the guard refuses: free a place first.");
            }
            if (!planStep && !await ReachesTheGuardAsync(bot, party, logger, ct))
            {
                throw new InvalidOperationException("No path from where the bot stands to the guard in the Route 35 gatehouse. The only HM the bot uses is Cut, with the move in the party and the Hive Badge.");
            }
            return milestones;
        }

        private static InvalidOperationException Unread(string what) => new($"{what} could not be read; try again once the game is in the field.");

        private static async Task<PokemonState> ReadPartyAsync(IBot bot, PokemonStateReader reader, CancellationToken ct)
        {
            string unread = WildStart.PartyUnreadable;
            try
            {
                PokemonState party = await reader.GetPartyState(bot);
                if (party.PartySize < PokemonStateReader.MaxPartySize)
                {
                    return party;
                }
                unread = Unread("The PC boxes").Message;
                return await reader.GetPokemonState(bot, ct);
            }
            catch (Exception ex) when (PokemonStateReader.IsPartyReadFailure(ex))
            {
                throw new InvalidOperationException(unread, ex);
            }
        }

        private static async Task<bool> ReachesTheGuardAsync(IBot bot, PokemonState party, ILogger logger, CancellationToken ct)
        {
            Stopwatch sinceStart = Stopwatch.StartNew();
            int map = await bot.Overworld.GetMapIdAsync(ct);
            var (x, y) = await bot.Overworld.GetPositionAsync(ct);
            if (!bot.Profile.Graph!.HasNodes(map))
            {
                return false;
            }
            Direction facing = await bot.Overworld.GetFacingAsync(ct);
            Capability capability = await HgssFieldMove.ReadCapabilityAsync(party, new HgssSession(bot), sinceStart, logger, ct);
            return await bot.Profile.Pathfinding!.FindNodePath(map, x, y, Guard.Map, Guard.X, Guard.Y, capability, (byte)facing) is not null;
        }

        public override async Task<EventState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            string? stop;
            Exception? cause = null;
            try
            {
                stop = await HuntAsync(state, cancellationToken);
            }
            catch (Exception ex) when (IsStop(ex, cancellationToken))
            {
                stop = $"{(ex is GameStateTimeoutException ? "" : $"{ex.GetType().Name}: ")}{ex.Message.TrimEnd('.')}.";
                cause = ex;
            }
            if (stop is not null)
            {
                await StopAsync(state, stop, cause, cancellationToken);
            }
            return state.State.Peek();
        }

        private static bool IsStop(Exception ex, CancellationToken ct) => ex is TaskCanceledException
            ? !ct.IsCancellationRequested
            : ex is GameStateTimeoutException or InvalidOperationException || PokemonStateReader.IsPartyReadFailure(ex);

        private async Task StopAsync(GameState state, string seen, Exception? cause, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            walking = walking && state.TargetPokemon is not null;
            state.SwapState(EventState.Waiting);
            logger.LogWarning(cause, "[BugContest] stopped {Step}: {Seen}", step, seen);
            string next = seen == NationalDexStop
                ? "Stop the hunt: Resume would only reset the game, enter and stop again."
                : "The hunt is waiting: press Resume once the game stands in the field.";
            await OrchestratorEvent.TellAsync(notifyStop, $"{state.Bot.GameFileName}: Bug-Catching Contest stopped {step}. {seen} {next}", logger);
        }

        private async Task<string?> HuntAsync(GameState state, CancellationToken ct)
        {
            IBot bot = state.Bot;
            if (!walking)
            {
                bool resumed = state.State.Peek() == EventState.Resume;
                if (resumed && state.TargetPokemon is not null)
                {
                    state.SwapState(EventState.Waiting);
                    return null;
                }
                state.SwapState(EventState.Running);
                if (resumed && await ResumeAsync(bot, ct) is { } resumeStop) return resumeStop;
            }
            while (true)
            {
                if (!walking)
                {
                    step = "at the clock";
                    DayOfWeek today = (DayOfWeek)(await new HgssSession(bot).ReadClockAndRepelAsync(ct)).Weekday;
                    if (!milestones.ContainsKey(today))
                    {
                        logger.LogInformation("[BugContest] complete: the game's clock says {Today}", today);
                        state.SwapState(EventState.Complete);
                        return null;
                    }
                }
                if (!savedAtTheGuard)
                {
                    if (await PrepareAsync(state, ct) is { } prepareStop) return prepareStop;
                    if (state.State.Peek() == EventState.Waiting) return null;
                    continue;
                }
                var (contest, enterStop) = await EnterAsync(state, ct);
                if (contest is null) return enterStop;
                step = "in the contest";
                string? insideStop = await huntInside(state, contest, ct);
                ct.ThrowIfCancellationRequested();
                if (insideStop is not null) return insideStop;
                if (state.TargetPokemon is not null || state.State.Peek() == EventState.Waiting)
                {
                    state.SwapState(EventState.Waiting);
                    return null;
                }
                if (await ResetAsync(bot, ct) is { } resetStop) return resetStop;
            }
        }

        private async Task<string?> ResumeAsync(IBot bot, CancellationToken ct)
        {
            step = "at Resume";
            GameSnapshot game = await bot.State.ReadAsync(ct);
            if (game.Screen != GameScreen.FieldFree) return $"The field is not free: the game reads {game}.";
            var (read, contest) = await HgssSession.ReadBugContestAsync(bot, ct);
            if (!read) return "The contest could not be read.";
            if (contest is null)
            {
                savedAtTheGuard = false;
                return null;
            }
            // The bit is still 0 on the "Caught!" screen: the target and the free field protect a catch before it.
            if (contest.Caught) return "The Pokémon caught in this contest is not saved: retire from the start menu, go through the judging and save in the gatehouse.";
            var at = await WhereAsync(bot, ct);
            if (!savedAtTheGuard || at.Map != ParkMap)
            {
                return $"A contest is running and the player stands on map {at.Map}, tile ({at.X}, {at.Y}); the hunt resets only a contest it entered from its own save, in the park.";
            }
            return await ResetAsync(bot, ct);
        }

        private async Task<string?> PrepareAsync(GameState state, CancellationToken ct)
        {
            IBot bot = state.Bot;
            if (!walking)
            {
                StartWalk(state, EventState.ReturnToStart, null);
            }
            while (true)
            {
                if (await WalkAsync(state, ct) is { } walkStop) return walkStop;
                if (state.State.Peek() == EventState.Waiting) return null;
                step = "at the lead's check";
                if (HealReason((await reader.GetPartyState(bot)).PartyPokemon[0]!) is not { } reason) break;
                if (healTrip) return $"Back from the Pokémon Center, {reason}.";
                logger.LogInformation("[BugContest] heal trip: {Reason}", reason);
                Capability theNavigatorCutsNothingOnAGivenPath = new();
                var path = await bot.Profile.Pathfinding!.FindNodePath(Guard.Map, Guard.X, Guard.Y, GoldenrodNurse.Map, GoldenrodNurse.X, GoldenrodNurse.Y,
                    theNavigatorCutsNothingOnAGivenPath, (byte)await bot.Overworld.GetFacingAsync(ct));
                StartWalk(state, EventState.GoToPokemonCenter, path!.ToList());
            }
            step = "at the save";
            switch (await HgssSession.ReadEventFlagAsync(bot, HgssSession.Table.BugContestDoneTodayFlag, ct))
            {
                case null: return "Today's contest flag could not be read.";
                case true: return "Today's contest is already done, and a save now would keep it so.";
            }
            if (await HgssStaticStart.TurnAsync(bot, GuardSpot, TurnConfirm, Stale, logger, ct) is { } turnStop) return turnStop;
            if ((await HgssStaticStart.SaveAsync(bot, HgssSession.Table, Stale, HgssStaticStart.WriteStale, logger, ct)).Stop is { } saveStop) return saveStop;
            savedAtTheGuard = true;
            await bot.FlushSave(ct);
            return null;
        }

        private void StartWalk(GameState state, EventState first, List<NodePoint>? path)
        {
            ChainedOrchestratorEvent.ApplyLeg(state, WalkLeg);
            (state.StartMapId, state.StartX, state.StartY) = Guard;
            state.StoppedForTrainer = false;
            state.CompleteAfterReturn = true;
            state.NavigationPath = path;
            state.State.Clear();
            state.State.Push(first);
            healTrip = first == EventState.GoToPokemonCenter;
            walking = true;
        }

        private async Task<string?> WalkAsync(GameState state, CancellationToken ct)
        {
            step = healTrip ? "on the heal trip" : "on the walk to the guard";
            EventState end = await walk(state, ct);
            ct.ThrowIfCancellationRequested();
            if (state.TargetPokemon is not null) return null;
            if (state.StoppedForTrainer)
            {
                bool theStopClearedTheGivenPath = healTrip;
                walking = !theStopClearedTheGivenPath;
                return null;
            }
            walking = false;
            var at = await WhereAsync(state.Bot, ct);
            if (end != EventState.Complete || at != Guard)
            {
                return $"The walk ended {end} on map {at.Map}, tile ({at.X}, {at.Y}), and the game reads {await state.Bot.State.ReadAsync(ct)}; the log says what the walk waited for.";
            }
            state.SwapState(EventState.Running);
            if (state.RefreshDashboard is { } refresh)
            {
                await refresh();
            }
            return null;
        }

        private async Task<(HgssSession.BugContest? Contest, string? Stop)> EnterAsync(GameState state, CancellationToken ct)
        {
            IBot bot = state.Bot;
            step = "at the entry";
            var at = await WhereAsync(bot, ct);
            Direction facing = await bot.Overworld.GetFacingAsync(ct);
            if (at != Guard || facing != Direction.Left)
            {
                return (null, $"The player stands on map {at.Map}, tile ({at.X}, {at.Y}), facing {facing.ToString().ToLowerInvariant()}, not before the guard.");
            }
            Stopwatch entry = Stopwatch.StartNew();
            await GameStateWait.PressUntilAsync(bot, bot.State, StartTalk, "the guard's script to start",
                s => s.Screen == GameScreen.FieldTask && s.TaskFunction == HgssSession.Table.RunScriptsTask,
                TalkConfirm, HgssFieldScript.ScriptPressAttempts, ct, dropped: s => s.Screen == GameScreen.FieldFree);
            await HgssFieldScript.PressThroughScriptAsync(bot, HgssSession.Table, "the guard's script", Stale, logger, ct, yesAtEveryMenu: true);

            int map = await bot.Overworld.GetMapIdAsync(ct);
            var (read, contest) = await HgssSession.ReadBugContestAsync(bot, ct);
            bool? running = await HgssSession.ReadEventFlagAsync(bot, HgssSession.Table.BugContestRunningFlag, ct);
            if (map != ParkMap || contest is null || running is not true)
            {
                string seen = contest is not null ? "a contest" : read ? "no contest" : "the contest not read";
                return (null, $"The guard's script ended on map {map} with {seen} and its running flag {running?.ToString() ?? "not read"}.");
            }
            if (contest.NationalDex) return (null, NationalDexStop);
            state.Milestone = milestones[(DayOfWeek)contest.Weekday];
            logger.LogInformation("[BugContest] entered {Weekday}'s contest: {Seconds:0.0} s", (DayOfWeek)contest.Weekday, entry.Elapsed.TotalSeconds);
            return (contest, null);
        }

        private async Task<string?> ResetAsync(IBot bot, CancellationToken ct)
        {
            step = "at the soft reset";
            Stopwatch reset = Stopwatch.StartNew();
            HgssSession session = new(bot);
            if (await session.SoftResetAsync("SoftResetHeld", null, ct) is { } introStop) return introStop;
            await session.ContinueAsync("ContinueGameWithRandom", logger, ct);
            var at = await WhereAsync(bot, ct);
            if (at != Guard) return $"After the soft reset the player stands on map {at.Map}, tile ({at.X}, {at.Y}), not at the guard.";
            logger.LogInformation("[BugContest] reset: {Seconds:0.0} s to the free field", reset.Elapsed.TotalSeconds);
            return null;
        }

        private static async Task<(int Map, int X, int Y)> WhereAsync(IBot bot, CancellationToken ct)
        {
            int map = await bot.Overworld.GetMapIdAsync(ct);
            var (x, y) = await bot.Overworld.GetPositionAsync(ct);
            return (map, x, y);
        }
    }
}
