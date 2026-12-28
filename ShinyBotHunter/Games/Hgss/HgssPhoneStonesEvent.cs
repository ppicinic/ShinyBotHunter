using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;

namespace ShinyBotHunter.Games.Hgss
{
    public class HgssPhoneStonesEvent : AbstractBotEvent<EventState>
    {
        private const byte Ethan = 3, Lyra = 4;
        private const string Other = "Other";
        private const string StartTalk = "T.A;W.20";

        private static readonly TimeSpan RingPoll = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan TurnConfirm = TimeSpan.FromSeconds(1);

        // The script task was read 1.1 s after the A (docs/research/phone-stones.md); an A sent again before then is doubled.
        private static readonly TimeSpan TalkConfirm = TimeSpan.FromSeconds(3);

        private static readonly StaticLocation Route35 = Place("the Route 35 anchor", 39, 378, 261, Direction.None);
        private static readonly StaticLocation Goldenrod = Place("the Goldenrod anchor", 76, 358, 382, Direction.None);

        private readonly List<Giver> givers = [];
        private readonly Func<EventLeg, MilestoneAnchor, Func<GameState, CancellationToken, Task<EventState>>> newWalk;
        private readonly Func<string, Task> notifyStop;
        private readonly ILogger<HgssPhoneStonesEvent> logger;
        private readonly TimeSpan poll;
        private readonly TimeSpan stale;

        // These, and each Giver's counts, are touched only by this event's one loop; Resume starts it after it returned: no lock.
        private Func<GameState, CancellationToken, Task<EventState>>? walk;
        private WalkTarget target = new();
        private Stopwatch walked = new();
        private (ushort Map, short X, short Y) walkedFrom;
        private Giver? goingTo;
        private string step = "";
        private string? unsaved;

        public HgssPhoneStonesEvent(IServiceProvider provider, int? leafStones, int? fireStones)
            : this(leafStones, fireStones, (leg, anchor) => new OrchestratorEvent(provider, leg.EncounterParams, anchor).ExecuteWithResultAsync,
                provider.GetRequiredService<ShinyAlertService>().NotifyStopAsync, provider.GetRequiredService<ILogger<HgssPhoneStonesEvent>>(),
                RingPoll, HgssFieldScript.ScriptStale)
        {
        }

        internal HgssPhoneStonesEvent(int? leafStones, int? fireStones,
            Func<EventLeg, MilestoneAnchor, Func<GameState, CancellationToken, Task<EventState>>> newWalk,
            Func<string, Task> notifyStop, ILogger<HgssPhoneStonesEvent> logger, TimeSpan poll, TimeSpan stale)
        {
            if (leafStones is { } leaf)
            {
                givers.Add(new(HgssPhoneStonesEstimate.Gina, HgssPhoneStonesEstimate.LeafStone, "Leaf Stone", Place("Gina", 38, 367, 429, Direction.Left), leaf));
            }
            if (fireStones is { } fire)
            {
                givers.Add(new(HgssPhoneStonesEstimate.Alan, HgssPhoneStonesEstimate.FireStone, "Fire Stone", Place("Alan", 40, 400, 248, Direction.Right), fire));
            }
            this.newWalk = newWalk;
            this.notifyStop = notifyStop;
            this.logger = logger;
            this.poll = poll;
            this.stale = stale;
        }

        internal static async Task<(IBotEvent Event, GameState State, string Name)> StartPhoneStonesAsync(HuntStart start)
        {
            IBot bot = start.Bot!;
            (int? leaf, int? fire) = (start.Args.LeafStones, start.Args.FireStones);
            await RefuseStartAsync(bot, bot.GameFileName, leaf, fire);
            var state = new GameState { Profile = bot.Profile, RefreshDashboard = start.Refresh, Bot = bot };
            state.State.Push(EventState.Running);
            return (new HgssPhoneStonesEvent(start.Provider, leaf, fire), state, HuntName(leaf, fire));
        }

        internal static async Task RefuseStartAsync(IMemoryClient memory, string gameFile, int? leaf, int? fire)
        {
            if (leaf is null && fire is null)
            {
                throw new ArgumentException("Tick Leaf Stones, Fire Stones or both.");
            }
            if (leaf is < 1 or > 99 || fire is < 1 or > 99)
            {
                throw new ArgumentException("The amount of a ticked stone is 1 to 99.");
            }
            byte[]? registered = await HgssSession.ReadRegisteredContactsAsync(memory, CancellationToken.None);
            int? leafInBag = leaf is null ? null : await HgssSession.ReadItemsPocketCountAsync(memory, HgssPhoneStonesEstimate.LeafStone, CancellationToken.None);
            int? fireInBag = fire is null ? null : await HgssSession.ReadItemsPocketCountAsync(memory, HgssPhoneStonesEstimate.FireStone, CancellationToken.None);
            bool? radioTowerCleared = await HgssSession.ReadRadioTowerClearedAsync(memory, CancellationToken.None);
            if (registered is null || radioTowerCleared is null || leafInBag.HasValue != leaf.HasValue || fireInBag.HasValue != fire.HasValue)
            {
                throw new InvalidOperationException($"{gameFile}: the phone contacts and the bag could not be read. Try again once the game is in the field.");
            }
            bool wantsLeaf = leaf > leafInBag, wantsFire = fire > fireInBag;
            if (!wantsLeaf && !wantsFire)
            {
                string?[] held = [leafInBag is { } l ? Counted(l, "Leaf Stone") : null, fireInBag is { } f ? Counted(f, "Fire Stone") : null];
                throw new InvalidOperationException($"The bag already holds {string.Join(" and ", held.OfType<string>())}.");
            }
            if (wantsLeaf && !registered.Contains(HgssPhoneStonesEstimate.Gina))
            {
                throw new InvalidOperationException("Gina's number is not registered: she gives the Leaf Stones.");
            }
            if (wantsFire && !registered.Contains(HgssPhoneStonesEstimate.Alan))
            {
                throw new InvalidOperationException("Alan's number is not registered: he gives the Fire Stones.");
            }
            if (radioTowerCleared is true)
            {
                throw new InvalidOperationException("Phone Stones runs before the Radio Tower is cleared: after it these trainers call for rematches instead.");
            }
        }

        internal static string HuntName(int? leaf, int? fire)
        {
            string?[] asked = [leaf is null ? null : $"{leaf} Leaf", fire is null ? null : $"{fire} Fire"];
            return $"Phone Stones: {string.Join(", ", asked.OfType<string>())}";
        }

        private static string Counted(int count, string stone) => $"{count} {stone}{(count == 1 ? "" : "s")}";

        private static StaticLocation Place(string name, int map, int x, int y, Direction facing)
            => new(name, "", StaticKind.Gift, 0, new Anchor(map, x, y, 0, 0), facing, true);

        private sealed class Giver(byte contact, ushort item, string stone, StaticLocation place, int amount)
        {
            public byte Contact => contact;
            public ushort Item => item;
            public string Stone => stone;
            public StaticLocation Place => place;
            public int InBag { get; set; }
            public int? Saved { get; set; }
            public bool Wanted => Saved is not { } saved || saved < amount;
        }

        private sealed class WalkTarget : ITarget
        {
            public int Fled { get; private set; }

            public bool UsesMilestone => false;

            public Task<bool> IsTargetAsync(PokemonData pokemon)
            {
                if (!pokemon.IsShiny)
                {
                    Fled++;
                }
                return Task.FromResult(pokemon.IsShiny);
            }
        }

        public override async Task<EventState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            unsaved = null;
            string? stop;
            Exception? cause = null;
            try
            {
                stop = await HuntAsync(state, cancellationToken);
            }
            catch (Exception ex) when (state.TargetPokemon is null && IsStop(ex, cancellationToken))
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

        private bool IsStop(Exception ex, CancellationToken ct) => ex is TaskCanceledException
            ? !ct.IsCancellationRequested || unsaved is not null
            : ex is GameStateTimeoutException or InvalidOperationException || PokemonStateReader.IsPartyReadFailure(ex);

        private async Task StopAsync(GameState state, string seen, Exception? cause, CancellationToken ct)
        {
            if (unsaved is null)
            {
                ct.ThrowIfCancellationRequested();
            }
            walk = null;
            state.SwapState(EventState.Waiting);
            logger.LogWarning(cause, "[PhoneStones] stopped {Step}: {Seen}", step, seen);
            bool cancelled = ct.IsCancellationRequested;
            string stone = unsaved is null ? "" : $" {unsaved} in the bag and not on the save file: {(cancelled ? "" : "press Resume, or ")}save by hand.";
            string next = cancelled ? "The hunt was cancelled." : "The hunt is waiting: press Resume once the game stands in the field.";
            await OrchestratorEvent.TellAsync(notifyStop, $"{state.Bot.GameFileName}: Phone Stones stopped {step}. {seen}{stone} {next}", logger);
        }

        private async Task<string?> HuntAsync(GameState state, CancellationToken ct)
        {
            IBot bot = state.Bot;
            if (walk is null)
            {
                state.SwapState(EventState.Running);
                if (await CheckBagAsync(bot, ct) is { } bagStop) return bagStop;
            }
            while (true)
            {
                if (givers.All(g => !g.Wanted))
                {
                    string stones = string.Join(" and ", givers.Select(g => Counted(g.InBag, g.Stone)));
                    string verb = givers is [{ InBag: 1 }] ? "is" : "are";
                    await OrchestratorEvent.TellAsync(notifyStop, $"Phone Stones: {stones} {verb} in the bag on {bot.GameFileName}.", logger);
                    state.SwapState(EventState.Complete);
                    return null;
                }
                if (await WalkAsync(state, ct) is { } walkStop) return walkStop;
                if (walk is not null) return null;
                if (goingTo is { } giver)
                {
                    goingTo = null;
                    if (await CollectAsync(bot, giver, ct) is { } collectStop) return collectStop;
                }
                else
                {
                    (goingTo, string? waitStop) = await WaitForStoneAsync(bot, ct);
                    if (waitStop is not null) return waitStop;
                }
            }
        }

        private async Task<string?> CheckBagAsync(IBot bot, CancellationToken ct)
        {
            step = "at the bag";
            if (await ReadBagAsync(bot, ct) is { } stop) return stop;
            if (goingTo is { } next && next.InBag > next.Saved)
            {
                goingTo = null;
            }
            if (givers.FirstOrDefault(g => g.InBag > g.Saved) is { } risen) return await SaveAsync(bot, risen, ct);
            givers.ForEach(g => g.Saved = g.InBag);
            return null;
        }

        private async Task<string?> ReadBagAsync(IBot bot, CancellationToken ct)
        {
            foreach (Giver giver in givers)
            {
                if (await HgssSession.ReadItemsPocketCountAsync(bot, giver.Item, ct) is not { } count) return "The Items pocket did not read.";
                giver.InBag = count;
            }
            return null;
        }

        private async Task<string?> WalkAsync(GameState state, CancellationToken ct)
        {
            IBot bot = state.Bot;
            StaticLocation place = goingTo?.Place ?? (givers.Any(g => g.Contact == HgssPhoneStonesEstimate.Alan && g.Wanted) ? Route35 : Goldenrod);
            step = $"on the walk to {place.Name}";
            if (walk is null)
            {
                walkedFrom = await WhereAsync(bot, ct);
                target = new WalkTarget();
                walked = new Stopwatch();
                EventLeg leg = new(target, Other, new EncounterParams(EncounterType.Spin), TrainType.None, null, null);
                ChainedOrchestratorEvent.ApplyLeg(state, leg);
                (state.StartMapId, state.StartX, state.StartY, state.StartFacing) = (-1, -1, -1, Direction.None);
                state.StoppedForTrainer = false;
                state.State.Clear();
                state.State.Push(EventState.Init);
                walk = newWalk(leg, new MilestoneAnchor(place.Anchor, place.Facing));
            }
            walked.Start();
            EventState end;
            try
            {
                end = await walk(state, ct);
            }
            finally
            {
                walked.Stop();
            }
            ct.ThrowIfCancellationRequested();
            if (state.StoppedForTrainer || state.TargetPokemon is not null) return null;
            walk = null;
            var (map, x, y) = await WhereAsync(bot, ct);
            if (end != EventState.Complete || (map, x, y) != (place.Anchor.Map, place.Anchor.X, place.Anchor.Y))
            {
                return $"The player stands on map {map}, tile ({x}, {y}), and the game reads {await bot.State.ReadAsync(ct)}; the log says what the walk waited for.";
            }
            state.SwapState(EventState.Running);
            if (state.RefreshDashboard is { } refresh)
            {
                await refresh();
            }
            logger.LogInformation("[PhoneStones] walk from map {Map} ({X}, {Y}) to {Place}: {Seconds:0.0} s, {Fled} battles fled",
                walkedFrom.Map, walkedFrom.X, walkedFrom.Y, place.Name, walked.Elapsed.TotalSeconds, target.Fled);
            return null;
        }

        private static async Task<(ushort Map, short X, short Y)> WhereAsync(IBot bot, CancellationToken ct)
        {
            ushort map = await bot.Overworld.GetMapIdAsync(ct);
            (short x, short y) = await bot.Overworld.GetPositionAsync(ct);
            return (map, x, y);
        }

        private async Task<(Giver? Next, string? Stop)> WaitForStoneAsync(IBot bot, CancellationToken ct)
        {
            while (true)
            {
                step = "at the wait for a call";
                Stopwatch busy = Stopwatch.StartNew();
                var (_, last) = await GameStateWait.TryUntilAsync(async () =>
                {
                    var ring = await HgssSession.ReadRingAsync(bot, ct);
                    GameSnapshot game = await bot.State.ReadAsync(ct);
                    if (game.Screen == GameScreen.FieldFree)
                    {
                        busy.Restart();
                    }
                    return (Ring: ring, Game: game, Stuck: busy.Elapsed >= stale);
                }, v => v.Ring is null || v.Stuck || (v.Ring is (true, not (Ethan or Lyra)) && v.Game.Screen == GameScreen.FieldFree),
                    null, null, ct, interval: poll);
                if (last.Ring is not { } ringing) return (null, $"The ring manager did not read; the game reads {last.Game}.");
                if (last.Stuck)
                {
                    string phone = ringing.Ringing ? $"contact {ringing.Caller} rings" : "nobody rings";
                    return (null, $"The field was not free for {stale.TotalSeconds:0.#} s; the game reads {last.Game}, and {phone}.");
                }

                step = $"in the call from contact {ringing.Caller}";
                Stopwatch call = Stopwatch.StartNew();
                var (script, callStop) = await HgssPhoneCall.AnswerAsync(bot, ringing.Caller, stale, HgssFieldScript.ScriptPressConfirm, logger, ct);
                if (callStop is not null) return (null, callStop);
                if (script is null) continue;
                long ms = call.ElapsedMilliseconds;

                Giver? giver = givers.FirstOrDefault(g => g.Contact == ringing.Caller && g.Wanted);
                bool waiting = false;
                if (giver is not null)
                {
                    if (await HgssSession.ReadPhoneGiftAsync(bot, giver.Contact, ct) is not { } gift) return (null, $"{giver.Place.Name}'s gift entry did not read.");
                    waiting = gift == (true, giver.Item);
                }
                logger.LogInformation("[PhoneStones] call from contact {Contact}, script {Script}: {Gift}, {Ms} ms", ringing.Caller, script,
                    giver is null ? "no stone wanted from this caller" : waiting ? $"a {giver.Stone} is waiting" : "no stone waiting", ms);
                if (waiting) return (giver, null);
            }
        }

        private async Task<string?> CollectAsync(IBot bot, Giver giver, CancellationToken ct)
        {
            string name = giver.Place.Name;
            step = $"at the talk with {name}";
            if (await HgssStaticStart.TurnAsync(bot, giver.Place, TurnConfirm, stale, logger, ct) is { } turnStop) return turnStop;

            unsaved = $"The {giver.Stone} may be";
            Stopwatch talk = Stopwatch.StartNew();
            await GameStateWait.PressUntilAsync(bot, bot.State, StartTalk, $"{name}'s script to start",
                s => s.Screen == GameScreen.FieldTask && s.TaskFunction == HgssSession.Table.RunScriptsTask,
                TalkConfirm, HgssFieldScript.ScriptPressAttempts, CancellationToken.None, dropped: s => s.Screen == GameScreen.FieldFree);
            long ms = talk.ElapsedMilliseconds;
            await HgssFieldScript.PressThroughScriptAsync(bot, HgssSession.Table, $"{name}'s script", stale, logger, CancellationToken.None);

            if (await ReadBagAsync(bot, CancellationToken.None) is { } bagStop) return bagStop;
            if (giver.InBag != giver.Saved + 1) return $"The bag holds {giver.InBag} {giver.Stone}s after the talk and held {giver.Saved} before it.";
            logger.LogInformation("[PhoneStones] took a {Stone}: {Count} in the bag, {Ms} ms", giver.Stone, giver.InBag, ms);
            return await SaveAsync(bot, giver, ct);
        }

        private async Task<string?> SaveAsync(IBot bot, Giver risen, CancellationToken ct)
        {
            step = "at the save";
            unsaved = $"The {risen.Stone} is";
            var (counter, stop) = await HgssStaticStart.SaveAsync(bot, HgssSession.Table, stale, HgssStaticStart.WriteStale, logger, CancellationToken.None);
            if (stop is not null) return stop;
            await bot.FlushSave(CancellationToken.None);
            givers.ForEach(g => g.Saved = g.InBag);
            unsaved = null;
            logger.LogInformation("[PhoneStones] saved, save {Counter}", counter);
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }
}
