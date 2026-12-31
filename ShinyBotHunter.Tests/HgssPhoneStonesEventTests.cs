using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class HgssPhoneStonesEventTests
    {
        private static readonly HgssPointerService Table = new();

        private const uint FieldSystem = 0x02300000, SaveData = 0x02310000, RingManager = 0x02350000, AppSlots = 0x02351000, App = 0x02352000,
            AppData = 0x02353000, PhoneApp = 0x02354000, PhoneData = 0x02355000, CallContext = 0x02356000, TaskList = 0x02357000,
            SaveAppTask = 0x02358000, SaveAppData = 0x02359000;

        private const byte Elm = 1, Ethan = 3, Lyra = 4, Gina = 49, Alan = 50;
        private const ushort LeafStone = 85, FireStone = 82;
        private const int Route35 = 39, Goldenrod = 76, Route34 = 38, Route36 = 40;
        private const string Talk = "T.A;W.20", SaveTouch = "S.125.75.3", Answer = "H.X.4";
        private const string PressResume = "The hunt is waiting: press Resume once the game stands in the field.";

        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);
        private static readonly GameSnapshot Busy = new(GameScreen.FieldTask, null, 2047, null, Table.RunScriptsTask);
        private static readonly GameSnapshot TalkButton = Busy with { Native = Table.WaitButtonNative };
        private static readonly GameSnapshot Phone = new(GameScreen.OtherApp, null, null, null, null, AppInit: Table.PokegearInit);

        private static GameSnapshot Menu(int state) => new(GameScreen.FieldTask, null, null, null, Table.StartMenuTask, StartMenuState: state);

        // Answers each macro with the next screen and bytes. Out of calls, it cancels the hunt after three quiet ring reads.
        private sealed class Game : IGameStateReader
        {
            private readonly FakeMemoryClient memory = new();
            private int phoneState, callState, ringReads;
            private byte? caller;
            private uint? saveApp;
            private uint counter = 22;
            private DateTime freeUntil;

            public Game(int? leaf = 1, int? fire = null)
            {
                Bot = new FakeBot(Task.CompletedTask, Profile(this))
                {
                    State = this,
                    Overworld = new HgssOverworldReader(memory, Table),
                    Pressed = Press,
                    ChainBlocks = Read,
                    Flushed = () => { Log.Add("flush"); return Task.CompletedTask; },
                    PartyBlocks = [[1]],
                };
                State = new GameState { Bot = Bot, Profile = Bot.Profile };
                State.State.Push(EventState.Running);
                Event = new HgssPhoneStonesEvent(leaf, fire, NewWalk, s => { Told.Add(s); return Task.CompletedTask; }, Logger,
                    TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(300));
                Stand(Route34, 1, 1);
            }

            public FakeBot Bot { get; }
            public GameState State { get; }
            public HgssPhoneStonesEvent Event { get; }
            public RecordingLogger<HgssPhoneStonesEvent> Logger { get; } = new();
            public CancellationTokenSource Cts { get; private set; } = new();
            public List<string> Log { get; } = [];
            public List<string> Told { get; } = [];
            public List<(EventLeg Leg, MilestoneAnchor Anchor)> Walks { get; } = [];
            public Queue<(byte Contact, bool Stone)> Calls { get; } = new();
            public Queue<Func<GameState, EventState>> WalkEnds { get; } = new();
            public Dictionary<ushort, int> Bag { get; } = new() { [LeafStone] = 0, [FireStone] = 0 };
            public HashSet<byte> Gifts { get; } = [];
            public GameSnapshot Screen { get; set; } = Free;
            public GameSnapshot TalkScreen { get; set; } = TalkButton;
            public TimeSpan TalkDelay { get; init; }
            public int SaveStops { get; set; }
            public Action<Game, string>? OnPress { get; init; }
            public string? Unread { get; set; }
            public Exception? ReadError { get; set; }
            public IServiceProvider? Services { get; init; }
            public Action<Game>? OnRingRead { get; init; }

            public List<string> Lines => Logger.Entries.Select(e => e.Message).Where(m => m.StartsWith("[PhoneStones]")).ToList();
            public List<int> WalkedTo => Walks.Select(w => w.Anchor.Anchor.Map).ToList();
            public int Count(string entry) => Log.Count(e => e == entry);

            public async Task<EventState> RunAsync()
            {
                Cts = new();
                try
                {
                    return await Event.ExecuteWithResultAsync(State, Cts.Token);
                }
                catch (OperationCanceledException) when (Cts.IsCancellationRequested)
                {
                    return EventState.None;
                }
            }

            public Task<EventState> ResumeAsync()
            {
                State.SwapState(EventState.Resume);
                return RunAsync();
            }

            public void Stand(int map, int x, int y)
            {
                memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)map));
                memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)x << 16));
                memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)y << 16));
            }

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                if (ReadError is not null) throw ReadError;
                return Task.FromResult(DateTime.UtcNow < freeUntil ? Free : Screen);
            }

            private Func<GameState, CancellationToken, Task<EventState>> NewWalk(EventLeg leg, MilestoneAnchor anchor)
            {
                Walks.Add((leg, anchor));
                int number = Walks.Count;
                Log.Add($"new {string.Join(",", State.State)} route:{State.NavigationPath is not null}");
                OrchestratorEvent? real = Services is null ? null : new(Services, leg.EncounterParams, anchor);
                return (state, ct) =>
                {
                    Log.Add($"walk {number}");
                    if (WalkEnds.TryDequeue(out var end)) return Task.FromResult(end(state));
                    if (real is not null) return real.ExecuteWithResultAsync(state, ct);
                    Arrive();
                    state.SwapState(EventState.Complete);
                    return Task.FromResult(EventState.Complete);
                };
            }

            public void Arrive()
            {
                Anchor at = Walks[^1].Anchor.Anchor;
                Stand(at.Map, at.X, at.Y);
                if (at.Map is Route35 or Goldenrod) NextRing();
            }

            public void NextRing()
            {
                caller = Calls.TryPeek(out var call) ? call.Contact : null;
                ringReads = 0;
            }

            private void EndCall()
            {
                if (Calls.Dequeue() is { Stone: true } call) Gifts.Add(call.Contact);
            }

            private void Press(string macro)
            {
                Log.Add(macro);
                switch (macro)
                {
                    case Answer: Screen = Menu(3); break;
                    case "S.40.160.4": (Screen, callState, phoneState) = (Phone, 1, 6); break;
                    case "H.A.4": (callState, phoneState) = (3, 1); EndCall(); break;
                    case "S.232.180.4": (Screen, callState, phoneState) = (Free, 0, 0); NextRing(); break;
                    case "H.Left.3" or "H.Right.3":
                        memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)(macro == "H.Left.3" ? Direction.Left : Direction.Right)]);
                        break;
                    case Talk when Screen == Free: (freeUntil, Screen) = (DateTime.UtcNow + TalkDelay, TalkScreen); TakeStone(); break;
                    case Talk: Screen = Free; break;
                    case SaveTouch when SaveStops > 0: SaveStops--; break;
                    case SaveTouch: (Screen, saveApp) = (Menu(Table.StartMenuSaving), Table.SaveAppAskSave); break;
                    case "W.5;H.A.6" when saveApp == Table.SaveAppAskSave: saveApp = Table.SaveAppAskOverwrite; break;
                    case "W.5;H.A.6": (Screen, saveApp, counter) = (Menu(3), null, counter + 1); break;
                    case "W.5;H.B.6": Screen = Free; break;
                }
                OnPress?.Invoke(this, macro);
            }

            private void TakeStone()
            {
                if (Gifts.Remove(Gina)) Bag[LeafStone]++;
                else if (Gifts.Remove(Alan)) Bag[FireStone]++;
            }

            private ChainBlockResult[] Read(IReadOnlyList<ChainBlockRequest> blocks)
            {
                if (ReadError is not null) throw ReadError;
                int[] hops = blocks[0].Hops;
                int gift = hops.Length < 2 || hops[0] != Table.SaveDataOffset ? -1 : hops[1] - Table.PokegearSaveOffset - Table.PhoneGiftsOffset;
                string what = hops[0] == Table.PhoneRingManagerOffset ? "ring"
                    : gift >= 0 && gift < 4 * Table.PhoneContactCount ? $"gift {gift / 4}"
                    : hops.Length > 1 && hops[1] == Table.ItemsPocketOffset ? "bag" : "";
                if (what.StartsWith("gift")) Log.Add(what);
                if (what == "ring") ReadRing();
                Place();
                if (what != "" && what == Unread) return [new ChainBlockResult(ChainBlockStatus.NullPointer, 1, [])];
                ChainBlockResult[] read = memory.ReadChainBlocksAsync(blocks).Result;
                if (callState == 1 && blocks.Count == 3) callState = 2;
                return read;
            }

            private void ReadRing()
            {
                OnRingRead?.Invoke(this);
                if (Screen != Free || ++ringReads <= 3) return;
                if (caller is Ethan or Lyra)
                {
                    EndCall();
                    NextRing();
                }
                else if (caller is null)
                {
                    Cts.Cancel();
                }
            }

            private void Place()
            {
                Place(Table.Anchor, FieldSystem);
                Place(FieldSystem + (uint)Table.SaveDataOffset, SaveData);
                Place(FieldSystem + (uint)Table.PhoneRingManagerOffset, RingManager);
                memory.Place(RingManager, [(byte)(caller is not null && callState == 0 ? 9 : 0), 0, caller ?? 255]);
                Place(FieldSystem, AppSlots);
                Place(AppSlots + 0x04, Screen == Phone ? App : 0);
                Place(App, Table.PokegearInit);
                Place(App + 0x1C, AppData);
                Place(AppData + 0x70, PhoneApp);
                Place(AppData + 0x64, PhoneData);
                Place(PhoneApp + 0x14, (uint)phoneState);
                Place(PhoneData + 0xC4, CallContext);
                Place(CallContext + 0x88, (uint)callState);
                memory.Place(CallContext + 0xA0, [caller ?? 0]);
                memory.Place(CallContext + 0xA6, BitConverter.GetBytes((ushort)257));
                foreach (var (contact, item) in new[] { (Gina, LeafStone), (Alan, FireStone) })
                {
                    bool waiting = Gifts.Contains(contact);
                    memory.Place((uint)(SaveData + Table.PokegearSaveOffset + Table.PhoneGiftsOffset + 4 * contact), [(byte)(waiting ? 2 : 0), 0, (byte)(waiting ? item : 0), 0]);
                }
                memory.Place((uint)(SaveData + Table.ItemsPocketOffset), [(byte)LeafStone, 0, (byte)Bag[LeafStone], 0, (byte)FireStone, 0, (byte)Bag[FireStone], 0]);
                Place((uint)(SaveData + Table.SaveCounterOffset), counter);
                memory.Place((uint)(SaveData + Table.LastGoodSectorOffset), BitConverter.GetBytes((ushort)(counter % 2)));
                Place(Table.SaveAppTaskRoot, TaskList);
                Place((uint)(TaskList + Table.SaveAppTaskOffset), saveApp is null ? 0 : SaveAppTask);
                Place((uint)(SaveAppTask + Table.SaveAppTaskFunctionOffset), Table.SaveAppTaskFunction);
                Place((uint)(SaveAppTask + Table.SaveAppDataOffset), SaveAppData);
                Place((uint)(SaveAppData + Table.SaveAppStateOffset), saveApp ?? 0);
            }

            private void Place(uint address, uint value) => memory.Place(address, BitConverter.GetBytes(value));
        }

        private sealed class OnePokemonParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => new() { PID = raw[0], Species = 16 };
        }

        private static GameProfile Profile(Game game)
        {
            GameProfile hgss = FakeBot.DefaultProfile();
            return new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, new OnePokemonParser(), hgss.BattleParser, hgss.CreateOverworldReader,
                hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent,
                (_, _) => { game.Log.Add("catch save"); return Task.FromResult<string?>(null); },
                createNavigatorEvent: _ => new HgssNavigatorEvent(new PokemonStateReader(), s => { game.Told.Add(s); return Task.CompletedTask; }, NullLogger<HgssNavigatorEvent>.Instance),
                rateInputs: (_, _) => Task.FromResult<(int?, int?, int?)>((1, 12, 0)), closeRepelMessage: hgss.CloseRepelMessage,
                createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);
        }

        private static PersistPokemonData Shiny(uint pid = 1) => new() { PokemonData = new() { PID = pid, Species = 16 }, Phase = "Other", GameFileName = "fake.nds" };

        private static EventState Trainer(GameState state)
        {
            state.StoppedForTrainer = true;
            state.State.Push(EventState.Waiting);
            return EventState.Waiting;
        }

        private static Func<GameState, EventState> Arrives(Game game, Action<GameState>? first = null) => state =>
        {
            first?.Invoke(state);
            game.Arrive();
            state.SwapState(EventState.Complete);
            return EventState.Complete;
        };

        private static void CancelAtTheTalk(Game game, string macro)
        {
            if (macro == Talk) game.Cts.Cancel();
        }

        [Fact]
        public async Task WaitsAtTheAnchorAsRunning()
        {
            EventState? top = null;
            Game game = new() { OnRingRead = g => top = g.State.State.Peek() };

            Assert.Equal(EventState.None, await game.RunAsync());

            Assert.Equal(EventState.Running, top);
            Assert.Equal(["new Init route:False", "walk 1"], game.Log);
            Assert.Empty(game.Told);
            EventLeg leg = Assert.Single(game.Walks).Leg;
            Assert.Equal(("Other", false), (leg.PhaseName, leg.Target.UsesMilestone));
        }

        [Theory]
        [InlineData(1, 1, 0, Route35, 378, 261)]
        [InlineData(1, null, 0, Goldenrod, 358, 382)]
        [InlineData(1, 1, 1, Goldenrod, 358, 382)]
        public async Task AnchorFor(int? leaf, int? fire, int fireInBag, int map, int x, int y)
        {
            Game game = new(leaf, fire);
            game.Bag[FireStone] = fireInBag;

            await game.RunAsync();

            Assert.Equal(new Anchor(map, x, y, 0, 0), Assert.Single(game.Walks).Anchor.Anchor);
        }

        [Theory]
        [InlineData(Gina)]
        [InlineData(Alan)]
        [InlineData(Elm)]
        public async Task AnswersEveryRingButTheFriends(byte contact)
        {
            Game game = new();
            game.Calls.Enqueue((contact, false));

            await game.RunAsync();

            Assert.Equal(1, game.Count(Answer));
            Assert.Empty(game.Told);
            Assert.Matches($@"^\[PhoneStones\] call from contact {contact}, script 257: {(contact == Gina ? "no stone waiting" : "no stone wanted from this caller")}, \d+ ms$", game.Lines[^1]);
        }

        [Theory]
        [InlineData(Lyra)]
        [InlineData(Ethan)]
        public async Task LeavesTheFriendsRingAlone(byte friend)
        {
            Game game = new();
            game.Calls.Enqueue((friend, false));
            game.Calls.Enqueue((Gina, false));

            await game.RunAsync();

            Assert.Equal(1, game.Count(Answer));
            Assert.Single(game.Lines, l => l.Contains("call from contact"));
            Assert.Empty(game.Told);
        }

        [Theory]
        [InlineData(false, "nobody rings")]
        [InlineData(true, "contact 1 rings")]
        public async Task AFieldThatStaysBusy_Stops(bool rings, string phone)
        {
            Game game = new() { OnRingRead = g => g.Screen = Busy };
            if (rings) game.Calls.Enqueue((Elm, false));

            Assert.Equal(EventState.Waiting, await game.RunAsync());

            Assert.Equal($"fake.nds: Phone Stones stopped at the wait for a call. The field was not free for 0.3 s; the game reads {Busy}, and {phone}. {PressResume}", Assert.Single(game.Told));
            Assert.Equal(["new Init route:False", "walk 1"], game.Log);
        }

        [Fact]
        public async Task AFieldBusyForAMoment_KeepsWaiting()
        {
            int reads = 0;
            Game game = new() { OnRingRead = g => g.Screen = ++reads is 2 or 3 ? Busy : Free };

            Assert.Equal(EventState.None, await game.RunAsync());

            Assert.True(reads > 3);
            Assert.Empty(game.Told);
        }

        [Theory]
        [InlineData(Alan)]
        [InlineData(Elm)]
        public async Task ReadsTheGiftOnlyAfterAnAnsweredCallOfAWantedGiver(byte other)
        {
            Game game = new(leaf: 2);
            game.Gifts.Add(Gina);
            game.Calls.Enqueue((other, true));
            game.Calls.Enqueue((Gina, false));

            await game.RunAsync();

            string gift = Assert.Single(game.Log, e => e.StartsWith("gift"));
            Assert.Equal("gift 49", gift);
            int second = game.Log.LastIndexOf(Answer);
            Assert.True(game.Log.IndexOf(gift) > game.Log.IndexOf("S.232.180.4", second));
            Assert.Equal([Goldenrod, Route34, Goldenrod], game.WalkedTo);
        }

        [Fact]
        public async Task ACallWithNoStone_WaitsAgain()
        {
            Game game = new();
            game.Calls.Enqueue((Gina, false));
            game.Calls.Enqueue((Gina, false));

            await game.RunAsync();

            Assert.Equal(2, game.Count(Answer));
            Assert.Single(game.Walks);
        }

        [Fact]
        public async Task ARingThatEnded_WaitsAgain()
        {
            int reads = 0;
            Game game = new() 
            {
                OnRingRead = g =>
                {
                    if (++reads != 2) return;
                    g.Calls.Clear();
                    g.NextRing();
                },
            };
            game.Calls.Enqueue((Gina, false));

            Assert.Equal(EventState.None, await game.RunAsync());

            Assert.Equal(0, game.Count(Answer));
            Assert.True(reads > 2);
            Assert.Empty(game.Told);
        }

        [Theory]
        [InlineData(1, null, "1 Leaf Stone is")]
        [InlineData(2, null, "2 Leaf Stones are")]
        [InlineData(null, 1, "1 Fire Stone is")]
        [InlineData(1, 1, "1 Leaf Stone and 1 Fire Stone are")]
        public async Task CollectsSavesAndPingsOnce(int? leaf, int? fire, string stones)
        {
            Game game = new(leaf, fire);
            if (leaf is null) game.Bag[LeafStone] = 7;
            if (fire is null) game.Bag[FireStone] = 7;
            for (int i = 0; i < leaf; i++) game.Calls.Enqueue((Gina, true));
            if (fire is not null) game.Calls.Enqueue((Alan, true));

            Assert.Equal(EventState.Complete, await game.RunAsync());

            Assert.Equal($"Phone Stones: {stones} in the bag on fake.nds.", Assert.Single(game.Told));
            int asked = (leaf ?? 0) + (fire ?? 0);
            Assert.Equal((asked, asked), (game.Count(SaveTouch), game.Count("flush")));
            Assert.Equal("walk 2", game.Log.Take(game.Log.IndexOf(SaveTouch)).Last(e => e.StartsWith("walk")));
            Assert.Equal([leaf is null ? "H.Right.3" : "H.Left.3", Talk, Talk, SaveTouch], game.Log.Skip(game.Log.IndexOf("walk 2") + 1).Take(4));
            Assert.Matches(@"^\[PhoneStones\] took a (Leaf|Fire) Stone: 1 in the bag, \d+ ms$", game.Lines.First(l => l.Contains("took")));
            Assert.Contains("[PhoneStones] saved, save 23", game.Lines);
        }

        [Fact]
        public async Task WalksBackAndChangesTheAnchorWhenFireIsComplete()
        {
            Game game = new(leaf: 1, fire: 1);
            game.Calls.Enqueue((Alan, true));

            await game.RunAsync();

            Assert.Equal([Route35, Route36, Goldenrod], game.WalkedTo);
        }

        [Fact]
        public async Task ATalkThatStartsLate_GetsOneA()
        {
            Game game = new() { TalkDelay = TimeSpan.FromSeconds(1.2) };
            game.Calls.Enqueue((Gina, true));

            Assert.Equal(EventState.Complete, await game.RunAsync());

            Assert.Equal(2, game.Count(Talk));
            Assert.Equal(1, game.Bag[LeafStone]);
        }

        [Fact]
        public async Task ACancelDuringTheTalk_StillSaves()
        {
            Game game = new(leaf: 2) { OnPress = CancelAtTheTalk };
            game.Calls.Enqueue((Gina, true));

            Assert.Equal(EventState.None, await game.RunAsync());

            Assert.Equal("flush", game.Log[^1]);
            Assert.Empty(game.Told);
        }

        [Theory]
        [InlineData(true, "at the save", "The Leaf Stone is in the bag")]
        [InlineData(false, "at the talk with Gina", "The Leaf Stone may be in the bag")]
        public async Task ACancelDuringTheTalk_ThenAStop_IsTold(bool savesStop, string step, string stone)
        {
            Game game = new() { OnPress = CancelAtTheTalk, SaveStops = savesStop ? 1 : 0, TalkScreen = savesStop ? TalkButton : Busy };
            game.Calls.Enqueue((Gina, true));

            await game.RunAsync();

            string told = Assert.Single(game.Told);
            Assert.StartsWith($"fake.nds: Phone Stones stopped {step}. ", told);
            Assert.EndsWith($" {stone} and not on the save file: save by hand. The hunt was cancelled.", told);
        }

        [Fact]
        public async Task ACountThatDidNotRise_Stops()
        {
            Game game = new();
            game.Calls.Enqueue((Gina, true));
            game.WalkEnds.Enqueue(Arrives(game));
            game.WalkEnds.Enqueue(Arrives(game, _ => game.Gifts.Clear()));

            Assert.Equal(EventState.Waiting, await game.RunAsync());

            Assert.StartsWith("fake.nds: Phone Stones stopped at the talk with Gina. The bag holds 0 Leaf Stones after the talk and held 0 before it.", Assert.Single(game.Told));
            Assert.Equal(0, game.Count(SaveTouch));
        }

        [Fact]
        public async Task AStoppedSave_IsSavedOnEveryResumeBeforeAnyWalk()
        {
            Game game = new(leaf: 2) { SaveStops = 2 };
            game.Calls.Enqueue((Gina, true));

            Assert.Equal(EventState.Waiting, await game.RunAsync());
            Assert.Equal(EventState.Waiting, await game.ResumeAsync());
            Assert.Equal(2, game.Walks.Count);
            Assert.Equal(EventState.None, await game.ResumeAsync());

            Assert.Equal(2, game.Told.Count);
            Assert.All(game.Told, t => Assert.EndsWith($" The Leaf Stone is in the bag and not on the save file: press Resume, or save by hand. {PressResume}", t));
            Assert.Equal((3, 1), (game.Count(SaveTouch), game.Count("flush")));
            Assert.True(game.Log.IndexOf("flush") < game.Log.IndexOf("walk 3"));
        }

        [Fact]
        public async Task ATalkThatStuckAfterTheStone_IsSavedOnResume()
        {
            Game game = new() { TalkScreen = Busy };
            game.Calls.Enqueue((Gina, true));

            Assert.Equal(EventState.Waiting, await game.RunAsync());
            Assert.Contains("stopped at the talk with Gina. Waited for Gina's script;", Assert.Single(game.Told));
            game.Screen = Free;

            Assert.Equal(EventState.Complete, await game.ResumeAsync());
            Assert.Equal((1, 2), (game.Count("flush"), game.Walks.Count));
        }

        [Fact]
        public async Task AStoneTakenByHand_IsSavedOnResumeAndItsTripDropped()
        {
            Game game = new(leaf: 2);
            game.Calls.Enqueue((Gina, true));
            game.WalkEnds.Enqueue(Arrives(game));
            game.WalkEnds.Enqueue(state =>
            {
                state.SwapState(EventState.Waiting);
                return EventState.Waiting;
            });
            Assert.Equal(EventState.Waiting, await game.RunAsync());
            game.Gifts.Clear();
            game.Bag[LeafStone] = 1;

            Assert.Equal(EventState.None, await game.ResumeAsync());

            Assert.Equal([Goldenrod, Route34, Goldenrod], game.WalkedTo);
            Assert.Equal(1, game.Count("flush"));
            Assert.True(game.Log.IndexOf("flush") < game.Log.IndexOf("walk 3"));
            Assert.Equal(0, game.Count(Talk));
        }

        [Fact]
        public async Task AStoneNotAskedFor_StartsNoSave()
        {
            Game game = new() { Unread = "ring" };
            await game.RunAsync();
            game.Unread = null;
            game.Bag[FireStone] = 1;

            Assert.Equal(EventState.None, await game.ResumeAsync());

            Assert.Equal(0, game.Count(SaveTouch));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ATrainerOrAShiny_AddsNoMessage_AndResumeRunsTheSameWalk(bool trainer)
        {
            Game game = new();
            game.Calls.Enqueue((Gina, true));
            game.WalkEnds.Enqueue(Arrives(game));
            game.WalkEnds.Enqueue(state =>
            {
                if (trainer) return Trainer(state);
                state.TargetPokemon = Shiny();
                state.State.Push(EventState.Waiting);
                return EventState.Waiting;
            });
            game.WalkEnds.Enqueue(Arrives(game, s => (s.StoppedForTrainer, s.TargetPokemon) = (false, null)));

            Assert.Equal(EventState.Waiting, await game.RunAsync());
            Assert.Empty(game.Told);
            Assert.Equal(EventState.Complete, await game.ResumeAsync());

            Assert.Equal(["walk 1", "walk 2", "walk 2"], game.Log.Where(e => e.StartsWith("walk")));
            Assert.Single(game.Told);
        }

        [Fact]
        public async Task AWalkThatThrowsWithAShinyPending_IsKept()
        {
            Game game = new();
            PersistPokemonData shiny = Shiny();
            game.WalkEnds.Enqueue(state => { state.TargetPokemon = shiny; throw new HttpRequestException("refused"); });
            PersistPokemonData? seen = null;
            game.WalkEnds.Enqueue(Arrives(game, s => (seen, s.TargetPokemon) = (s.TargetPokemon, null)));

            await Assert.ThrowsAsync<HttpRequestException>(game.RunAsync);
            await game.ResumeAsync();

            Assert.Same(shiny, seen);
            Assert.Single(game.Walks);
            Assert.Empty(game.Told);
        }

        [Theory]
        [InlineData(EventState.Waiting, true)]
        [InlineData(EventState.Complete, true)]
        [InlineData(EventState.Waiting, false)]
        [InlineData(EventState.Complete, false)]
        public async Task AWalkThatEndedElsewhere_StopsAndResumeGoesToTheSamePlace(EventState end, bool toGina)
        {
            Game game = new();
            game.Calls.Enqueue((Gina, true));
            if (toGina) game.WalkEnds.Enqueue(Arrives(game));
            game.WalkEnds.Enqueue(state =>
            {
                game.Stand(Route34, 378, 424);
                state.NavigationPath = [];
                state.SwapState(end);
                return end;
            });

            Assert.Equal(EventState.Waiting, await game.RunAsync());
            Assert.Equal($"fake.nds: Phone Stones stopped on the walk to {(toGina ? "Gina" : "the Goldenrod anchor")}. The player stands on map 38, tile (378, 424), " +
                $"and the game reads {Free}; the log says what the walk waited for. {PressResume}", Assert.Single(game.Told));
            int stopped = game.Walks.Count;
            Assert.Equal(EventState.Complete, await game.ResumeAsync());

            Assert.Equal(game.Walks[stopped - 1].Anchor, game.Walks[stopped].Anchor);
            Assert.All(game.Log.Where(e => e.StartsWith("new")), e => Assert.Equal("new Init route:False", e));
        }

        [Fact]
        public async Task AStopAfterATrainerStop_IsTold()
        {
            Game game = new();
            game.WalkEnds.Enqueue(Trainer);
            game.WalkEnds.Enqueue(_ => throw new IOException("reset"));
            game.WalkEnds.Enqueue(state => { state.SwapState(EventState.Waiting); return EventState.Waiting; });

            await game.RunAsync();
            await game.ResumeAsync();
            await game.ResumeAsync();

            Assert.Equal(2, game.Told.Count);
        }

        [Theory]
        [InlineData("fresh")]
        [InlineData("trainer")]
        [InlineData("caught shiny")]
        [InlineData("lost shiny")]
        public async Task EveryWalkEndsOnItsTile(string start)
        {
            IServiceProvider provider = new ServiceCollection().AddLogging()
                .AddSingleton(new PokemonStateReader()).AddSingleton(new PokemonMetadataService(null!)).AddSingleton(new LiveRates())
                .AddSingleton(new PokemonPersistenceService(null!, null!, null!)).AddSingleton(new PhaseInfoService(null!, null!)).BuildServiceProvider();
            Game game = new() { Services = provider };
            if (start == "fresh") game.Stand(Goldenrod, 358, 382);
            else game.WalkEnds.Enqueue(state =>
            {
                game.Arrive();
                (state.StartMapId, state.StartX, state.StartY) = (Goldenrod, 358, 382);
                state.SwapState(EventState.ReturnToStart);
                if (start == "trainer") return Trainer(state);
                state.TargetPokemon = Shiny(start == "caught shiny" ? 1u : 2u);
                state.State.Push(EventState.Waiting);
                return EventState.Waiting;
            });

            EventState end = await game.RunAsync();
            if (start != "fresh")
            {
                Assert.Equal(EventState.Waiting, end);
                end = await game.ResumeAsync();
            }

            Assert.Equal((EventState.None, EventState.Running), (end, game.State.State.Peek()));
            Assert.Null(game.State.TargetPokemon);
            Assert.Single(game.Walks);
            Assert.Empty(game.Told);
            Assert.Equal(start == "caught shiny" ? ["catch save", "flush"] : [], game.Log.Where(e => !e.StartsWith("new") && !e.StartsWith("walk")));
        }

        [Theory]
        [InlineData("ring", "at the wait for a call. The ring manager did not read; the game reads ")]
        [InlineData("gift 49", "in the call from contact 49. Gina's gift entry did not read. ")]
        [InlineData("bag", "at the bag. The Items pocket did not read. ")]
        public async Task AnUnreadChain_Stops(string chain, string told)
        {
            Game game = new() { Unread = chain };
            game.Calls.Enqueue((Gina, true));

            Assert.Equal(EventState.Waiting, await game.RunAsync());

            Assert.StartsWith($"fake.nds: Phone Stones stopped {told}", Assert.Single(game.Told));
        }

        [Fact]
        public async Task AnEmulatorThatStopsAnswering_Stops()
        {
            Game game = new() { OnRingRead = _ => throw FakeBot.HttpClientTimeoutAfterRetries() };

            Assert.Equal(EventState.Waiting, await game.RunAsync());

            Assert.StartsWith("fake.nds: Phone Stones stopped at the wait for a call. TaskCanceledException: The request was canceled", Assert.Single(game.Told));
        }

        [Fact]
        public async Task AnInvalidOperation_Stops()
        {
            InvalidOperationException error = new("The position did not read.");
            Game game = new() { OnPress = (g, macro) => g.ReadError = macro == Talk && g.Screen == Free ? error : null };
            game.Calls.Enqueue((Gina, true));
            game.WalkEnds.Enqueue(_ => throw error);

            Assert.Equal(EventState.Waiting, await game.RunAsync());
            Assert.Equal($"fake.nds: Phone Stones stopped on the walk to the Goldenrod anchor. InvalidOperationException: The position did not read. {PressResume}", Assert.Single(game.Told));
            Assert.Same(error, Assert.Single(game.Logger.Entries, e => e.Level == LogLevel.Warning).Exception);

            Assert.Equal(EventState.Waiting, await game.ResumeAsync());
            Assert.Contains("stopped at the talk with Gina. InvalidOperationException: The position did not read. The Leaf Stone may be in the bag", game.Told[^1]);
            game.ReadError = null;
            Assert.Equal(EventState.Complete, await game.ResumeAsync());
            Assert.Equal((1, 3), (game.Count("flush"), game.Walks.Count));
        }

        [Fact]
        public async Task AnotherException_LeavesTheEvent()
        {
            Game game = new();
            game.WalkEnds.Enqueue(_ => throw new ArgumentException("a bug"));

            await Assert.ThrowsAsync<ArgumentException>(game.RunAsync);

            Assert.Empty(game.Told);
        }

        [Fact]
        public async Task ResumeWithTheMenuOpen_PressesNothing()
        {
            Game game = new() { TalkScreen = Busy };
            game.Calls.Enqueue((Gina, true));
            await game.RunAsync();
            int before = game.Log.Count;
            game.Screen = Menu(3);

            Assert.Equal(EventState.Waiting, await game.ResumeAsync());

            Assert.Equal(before, game.Log.Count);
            Assert.Contains($"Waited for a free field to save from; the game state stayed {Menu(3)}", game.Told[^1]);
        }

        [Fact]
        public async Task TheWalkLineCountsBattlesFled()
        {
            Game game = new();
            game.WalkEnds.Enqueue(Arrives(game, state =>
            {
                foreach (uint pid in new uint[] { 0x10000000, 0, 0x20000000 }) state.Target.IsTargetAsync(new PokemonData { PID = pid });
            }));

            await game.RunAsync();

            Assert.Matches(@"^\[PhoneStones\] walk from map 38 \(1, 1\) to the Goldenrod anchor: \d+\.\d s, 2 battles fled$", game.Lines[0]);
        }

        [Fact]
        public void TheFollowsTheHuntCard_StaysWhereItIs()
        {
            Game game = new();
            game.State.Milestone = "Other";
            HgssNavigatorEvent another = new(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance);

            Assert.Null(BotService.FollowedMilestone(new BotAndOrEvent(game.Bot) { Event = game.Event, GameState = game.State }));
            Assert.Equal("Other", BotService.FollowedMilestone(new BotAndOrEvent(game.Bot) { Event = another, GameState = game.State }));
            Assert.Null(BotService.FollowedMilestone(new BotAndOrEvent { Event = another, GameState = game.State }));
        }

        private static FakeMemoryClient Save(string registered = "", byte leafInBag = 0, byte fireInBag = 0, bool cleared = false)
        {
            FakeMemoryClient memory = new();
            memory.Place(0x021D4158, BitConverter.GetBytes(FieldSystem));
            memory.Place(FieldSystem + 0x0C, BitConverter.GetBytes(SaveData));
            byte[] contacts = [1, registered.Contains("Gina") ? (byte)49 : (byte)0xFF, registered.Contains("Alan") ? (byte)50 : (byte)0xFF];
            memory.Place(SaveData + 0xBAF0 + 0x60C, [.. contacts, .. Enumerable.Repeat((byte)0xFF, 72)]);
            memory.Place(SaveData + 0x654, [85, 0, leafInBag, 0, 82, 0, fireInBag, 0]);
            memory.Place(SaveData + 0x10EC, [(byte)(cleared ? 0x40 : 0)]);
            return memory;
        }

        [Theory]
        [InlineData(null, null, "Tick Leaf Stones, Fire Stones or both.")]
        [InlineData(0, null, "The amount of a ticked stone is 1 to 99.")]
        [InlineData(100, null, "The amount of a ticked stone is 1 to 99.")]
        [InlineData(-1, null, "The amount of a ticked stone is 1 to 99.")]
        [InlineData(null, 0, "The amount of a ticked stone is 1 to 99.")]
        [InlineData(null, 100, "The amount of a ticked stone is 1 to 99.")]
        [InlineData(null, -1, "The amount of a ticked stone is 1 to 99.")]
        [InlineData(0, 1, "The amount of a ticked stone is 1 to 99.")]
        [InlineData(1, 0, "The amount of a ticked stone is 1 to 99.")]
        public async Task Start_RefusesTheAmounts(int? leaf, int? fire, string refusal)
        {
            FakeMemoryClient memory = Save("Gina Alan");

            var ex = await Assert.ThrowsAsync<ArgumentException>(() => HgssPhoneStonesEvent.RefuseStartAsync(memory, "fake.nds", leaf, fire));

            Assert.Equal(refusal, ex.Message);
            Assert.Empty(memory.ChainReads);
        }

        [Theory]
        [InlineData("", false, "Gina's number is not registered: she gives the Leaf Stones.")]
        [InlineData("Alan", true, "Gina's number is not registered: she gives the Leaf Stones.")]
        [InlineData("Gina", true, "Alan's number is not registered: he gives the Fire Stones.")]
        [InlineData("Gina Alan", true, "Phone Stones runs before the Radio Tower is cleared: after it these trainers call for rematches instead.")]
        public async Task Start_Refuses(string registered, bool cleared, string refusal)
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => HgssPhoneStonesEvent.RefuseStartAsync(Save(registered, cleared: cleared), "fake.nds", 1, 1));

            Assert.Equal(refusal, ex.Message);
        }

        [Fact]
        public async Task Start_AtTheTitleScreen_IsRefused()
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => HgssPhoneStonesEvent.RefuseStartAsync(new FakeMemoryClient(), "fake.nds", 1, null));

            Assert.Equal("fake.nds: the phone contacts and the bag could not be read. Try again once the game is in the field.", ex.Message);
        }

        [Fact]
        public Task Start_AMetKindNeedsNoGiver()
            => HgssPhoneStonesEvent.RefuseStartAsync(Save("Gina", fireInBag: 1), "fake.nds", 3, 1);

        [Fact]
        public async Task Start_AStoneNotAskedForNeedsNoGiver()
        {
            FakeMemoryClient memory = Save("Gina");

            await HgssPhoneStonesEvent.RefuseStartAsync(memory, "fake.nds", 3, null);

            Assert.Single(memory.ChainReads, r => r.Blocks[0].Hops[1] == 0x654);
        }

        [Theory]
        [InlineData(3, null, "Phone Stones: 3 Leaf", "3 Leaf Stones")]
        [InlineData(null, 1, "Phone Stones: 1 Fire", "1 Fire Stone")]
        [InlineData(3, 1, "Phone Stones: 3 Leaf, 1 Fire", "3 Leaf Stones and 1 Fire Stone")]
        public async Task Start_NamesOnlyTheStonesAskedFor(int? leaf, int? fire, string name, string held)
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => HgssPhoneStonesEvent.RefuseStartAsync(Save(leafInBag: 3, fireInBag: 1), "fake.nds", leaf, fire));

            Assert.Equal($"The bag already holds {held}.", ex.Message);
            Assert.Equal(name, HgssPhoneStonesEvent.HuntName(leaf, fire));
        }

        [Fact]
        public async Task Start_ReadsNoGift()
        {
            const int gifts = 0xBAF0 + 0x4B8;
            FakeMemoryClient memory = Save("Gina Alan");
            memory.Place(SaveData + gifts + 4 * 49, [2, 0, 85, 0]);

            await HgssPhoneStonesEvent.RefuseStartAsync(memory, "fake.nds", 1, 1);

            Assert.DoesNotContain(memory.ChainReads.SelectMany(r => r.Blocks), b => b.Hops[1] < gifts + 4 * 75 && b.Hops[1] + b.Length > gifts);
        }
    }
}
