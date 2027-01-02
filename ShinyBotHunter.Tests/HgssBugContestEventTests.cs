using Microsoft.Extensions.Logging.Abstractions;
using PKHeX.Core;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    // In the collection because MapService opens maps.bin without read sharing.
    [Collection("macro-registry")]
    public class HgssBugContestEventTests
    {
        private static readonly HgssPointerService Table = new();
        private static readonly string DataDirectory = Path.Combine(RepoPaths.AppProject, "Data", "HGSS");
        private static readonly Lazy<(MapService Maps, GraphService Graph)> Committed = new(() => (new(DataDirectory), new(DataDirectory)));
        private static readonly Lazy<IReadOnlyList<Milestone>> Generated = new(() => MilestoneFile.Load(DataDirectory)[RomVersion.HeartGold]);

        private const uint FieldSystem = 0x02300000, SaveData = 0x02310000, Contest = 0x02320000;
        private const ushort Cut = 15, Tackle = 33, SleepPowder = 79, ThunderWave = 86, FalseSwipe = 206;
        private const string TuesdayContest = "National Park - Bug-Catching Contest (Tuesday)";
        private const string NoPath = "No path from where the bot stands to the guard in the Route 35 gatehouse. The only HM the bot uses is Cut, with the move in the party and the Hive Badge.";

        public HgssBugContestEventTests() => Directory.SetCurrentDirectory(RepoPaths.AppProject);

        private static PokemonData Lead(ushort hp, ushort maxHp, ushort move, byte pp, int ups)
        {
            var pk = new PK4 { Species = 123, PID = 0x12345678, Move1 = Tackle, Move2 = move, Move2_PPUps = ups };
            pk.RefreshChecksum();
            byte[] block = pk.Data.ToArray();
            PokeCrypto.Encrypt45(block);
            return new() { HP = hp, MaxHP = maxHp, Move1 = Tackle, Move1PP = 1, Move2 = move, Move2PP = pp, RawBytes = block };
        }

        [Theory]
        [InlineData(50, 100, FalseSwipe, 20, 0, null)]
        [InlineData(49, 100, FalseSwipe, 20, 0, "the lead has 49 of 100 HP")]
        [InlineData(50, 101, FalseSwipe, 20, 0, "the lead has 50 of 101 HP")]
        [InlineData(100, 100, FalseSwipe, 19, 0, "False Swipe has 19 of 40 PP")]
        [InlineData(100, 100, FalseSwipe, 32, 3, null)]
        [InlineData(100, 100, FalseSwipe, 31, 3, "False Swipe has 31 of 64 PP")]
        [InlineData(100, 100, SleepPowder, 8, 0, null)]
        [InlineData(100, 100, SleepPowder, 7, 0, "the sleep move has 7 of 15 PP")]
        [InlineData(100, 100, SleepPowder, 12, 3, null)]
        [InlineData(100, 100, SleepPowder, 11, 3, "the sleep move has 11 of 24 PP")]
        [InlineData(100, 100, ThunderWave, 10, 0, null)]
        [InlineData(100, 100, ThunderWave, 9, 0, "the paralysis move has 9 of 20 PP")]
        [InlineData(100, 100, Cut, 0, 0, null)]
        public void HealReason_Thresholds(ushort hp, ushort maxHp, ushort move, byte pp, int ups, string? reason)
        {
            PokemonData lead = Lead(hp, maxHp, move, pp, ups);
            byte[] raw = lead.RawBytes!.ToArray();

            Assert.Equal(reason, HgssBugContestEvent.HealReason(lead));

            Assert.Equal(raw, lead.RawBytes);
        }

        private static PhaseInfo Saved(string name, string day = "tuesday", bool archived = false, params string[] files)
            => new() { GameName = "HGSS", Name = name, Location = $"487-bugcontest-{day}", Archived = archived, GameFiles = [.. files] };

        private static string MilestoneFor(params PhaseInfo[] saved) => HgssBugContestEvent.MilestoneFor(DayOfWeek.Tuesday, Generated.Value, saved, "fake.nds");

        private static void AssertMilestoneRefused(string sentence, params PhaseInfo[] saved)
            => Assert.Equal(sentence, Assert.Throws<InvalidOperationException>(() => MilestoneFor(saved)).Message);

        [Fact]
        public void MilestoneFor_One()
            => Assert.Equal("Bugs", MilestoneFor(Saved("Thursday bugs", "thursday"), Saved("Bugs", files: "fake.nds")));

        [Fact]
        public void MilestoneFor_None()
            => AssertMilestoneRefused($"No milestone is made for {TuesdayContest}: make it in the Milestone Editor, New from game data.", Saved("Thursday bugs", "thursday"));

        [Fact]
        public void MilestoneFor_Two()
            => AssertMilestoneRefused($"Bugs and More bugs are both made for {TuesdayContest}: archive one of them.", Saved("Bugs"), Saved("More bugs"));

        [Fact]
        public void MilestoneFor_OneArchivedOfTwo()
            => Assert.Equal("More bugs", MilestoneFor(Saved("Bugs", archived: true), Saved("More bugs")));

        [Fact]
        public void MilestoneFor_OnlyOneOffThisFile()
        {
            AssertMilestoneRefused("Bugs is archived.", Saved("Bugs", archived: true));
            AssertMilestoneRefused("Bugs is not ticked for fake.nds.", Saved("Bugs", files: "other.nds"));
        }

        private sealed class MoveParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => new() { Species = 123, Move1 = raw[0] };
        }

        // A free field on Goldenrod's street with one Pokémon that knows Tackle, no contest and every flag clear.
        private sealed class Game : IGameStateReader
        {
            public Game(IPokemonParser? parser = null)
            {
                GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), Committed.Value.Maps, Committed.Value.Graph);
                GameProfile profile = new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, parser ?? new MoveParser(), hgss.BattleParser, hgss.CreateOverworldReader,
                    hgss.Maps, hgss.Graph, hgss.Pathfinding, hgss.CreateStateReader, hgss.CreateBattleEvent, hgss.SaveGame,
                    createNavigatorEvent: hgss.CreateNavigatorEvent, rateInputs: hgss.RateInputs, closeRepelMessage: hgss.CloseRepelMessage,
                    createHeadbuttEncounter: hgss.CreateHeadbuttEncounter, readTrainerId: hgss.ReadTrainerId,
                    createFishingEncounter: hgss.CreateFishingEncounter, readRodsInBag: hgss.ReadRodsInBag, readWalkCapability: hgss.ReadWalkCapability);
                Bot = new FakeBot(Task.CompletedTask, profile)
                {
                    State = this,
                    Overworld = new HgssOverworldReader(Memory, Table),
                    ChainBlocks = blocks => Memory.ReadChainBlocksAsync(blocks).Result,
                    PartyBlocks = [[(byte)Tackle]],
                    Memory = (_, length) => { BoxReads++; return Boxes(length); },
                    Flushed = () => { Flushes++; return Task.CompletedTask; },
                };
                Place(Table.Anchor, FieldSystem);
                Place(FieldSystem + (uint)Table.SaveDataOffset, SaveData);
                Stand(76, 358, 382);
            }

            public FakeBot Bot { get; }
            public FakeMemoryClient Memory { get; } = new();
            public GameScreen Screen { get; init; } = GameScreen.FieldFree;
            public Func<int, byte[]> Boxes { get; init; } = length => new byte[length];
            public int BoxReads { get; private set; }
            public int Flushes { get; private set; }

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(new GameSnapshot(Screen, null, null, null, null));

            public void Place(uint address, uint value) => Memory.Place(address, BitConverter.GetBytes(value));

            public void SetFlag(int flag, bool on = true)
                => Memory.Place((uint)(SaveData + Table.EventFlagsOffset + (flag >> 3)), [(byte)(on ? 1 << (flag & 7) : 0)]);

            public void Stand(int map, int x, int y)
            {
                Memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)map));
                Place(Table.TrainerX, (uint)x << 16);
                Place(Table.TrainerY, (uint)y << 16);
            }

            public Task<IReadOnlyDictionary<DayOfWeek, string>> StartAsync(bool planStep = false, params DayOfWeek[] days)
                => HgssBugContestEvent.RefuseStartAsync(Bot, new PokemonStateReader(), Generated.Value, [Saved("Bugs"), Saved("Thursday bugs", "thursday")],
                    days.Length == 0 ? [DayOfWeek.Tuesday] : days, planStep, NullLogger.Instance, CancellationToken.None);

            public async Task AssertRefusedAsync(string sentence, bool planStep = false, params DayOfWeek[] days)
                => Assert.Equal(sentence, (await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(planStep, days))).Message);
        }

        [Fact]
        public async Task RefuseStart_NothingInTheWay_GivesTheDaysMilestone()
            => Assert.Equal(new Dictionary<DayOfWeek, string> { [DayOfWeek.Tuesday] = "Bugs" }, await new Game().StartAsync());

        [Fact]
        public async Task RefuseStart_FieldNotFree()
            => await new Game { Screen = GameScreen.FieldTask }.AssertRefusedAsync(WildStart.StandInTheField);

        [Fact]
        public async Task RefuseStart_NationalDex()
        {
            Game game = new();
            game.Memory.Place((uint)(SaveData + Table.NationalDexOffset), [1]);

            await game.AssertRefusedAsync("Bug-Catching Contest does not run on a save with the National Dex yet: its tables are not built.");
        }

        [Fact]
        public async Task RefuseStart_AContestIsRunning()
        {
            Game game = new();
            game.Place((uint)(FieldSystem + Table.BugContestOffset), Contest);

            await game.AssertRefusedAsync("A Bug-Catching Contest is already running: finish it or reset the game, then start again.");
        }

        [Fact]
        public async Task RefuseStart_NotAContestDay()
            => await new Game().AssertRefusedAsync("The Bug-Catching Contest runs only on Tuesday, Thursday and Saturday; the game's clock says Friday.", days: DayOfWeek.Friday);

        [Fact]
        public async Task RefuseStart_DoneToday()
        {
            Game game = new();
            game.SetFlag(Table.BugContestDoneTodayFlag);

            await game.AssertRefusedAsync("Today's Bug-Catching Contest is already done on this save and the game allows one a day: start on the next contest day, or from a save made before it.");
        }

        [Fact]
        public async Task RefuseStart_NoMilestone()
            => await new Game().AssertRefusedAsync("No milestone is made for National Park - Bug-Catching Contest (Saturday): make it in the Milestone Editor, New from game data.",
                days: DayOfWeek.Saturday);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task RefuseStart_PartyOfSixAndThePcFull(bool planStep)
        {
            Game game = new() { Boxes = length => Enumerable.Repeat((byte)1, length).ToArray() };
            game.Bot.PartyBlocks = Enumerable.Repeat(new[] { (byte)Tackle }, 6).ToArray();

            await game.AssertRefusedAsync("The party has six Pokémon and the PC is full, so the guard refuses: free a place first.", planStep);
        }

        [Fact]
        public async Task RefuseStart_PartyOfSixAndAPlaceInThePc()
        {
            Game game = new()
            {
                Boxes = length =>
                {
                    byte[] boxes = Enumerable.Repeat((byte)1, length).ToArray();
                    Array.Clear(boxes, 17 * 4096 + 29 * 136, 136);
                    return boxes;
                }
            };
            game.Bot.PartyBlocks = Enumerable.Repeat(new[] { (byte)Tackle }, 6).ToArray();

            Assert.Single(await game.StartAsync());
            Assert.Equal(1, game.BoxReads);
        }

        [Fact]
        public async Task RefuseStart_FiveInTheParty_TheBoxesAreNotRead()
        {
            Game game = new();
            game.Bot.PartyBlocks = Enumerable.Repeat(new[] { (byte)Tackle }, 5).ToArray();

            await game.StartAsync();

            Assert.Equal(0, game.BoxReads);
        }

        [Fact]
        public async Task RefuseStart_NoPathToTheGuard()
        {
            Game mapWithNoWayOut = new();
            mapWithNoWayOut.Stand(0, 1, 1);
            await mapWithNoWayOut.AssertRefusedAsync(NoPath);

            Game behindACutTree = new();
            behindACutTree.Stand(106, 37, 10);
            await behindACutTree.AssertRefusedAsync(NoPath);

            behindACutTree.Bot.PartyBlocks = [[(byte)Cut]];
            behindACutTree.Memory.Place((uint)(SaveData + Table.JohtoBadgesOffset), [0x02]);
            Assert.Single(await behindACutTree.StartAsync());
        }

        [Fact]
        public async Task RefuseStart_OnTheGuardsTile()
        {
            Game game = new();
            game.Stand(102, 25, 3);

            Assert.Single(await game.StartAsync());
        }

        [Fact]
        public async Task RefuseStart_AsAPlanStep_TheDayTheDoneFlagAndThePathAreNotAsked()
        {
            Game game = new();
            game.SetFlag(Table.BugContestDoneTodayFlag);
            game.Stand(0, 1, 1);

            Assert.Equal(new Dictionary<DayOfWeek, string> { [DayOfWeek.Tuesday] = "Bugs", [DayOfWeek.Thursday] = "Thursday bugs" },
                await game.StartAsync(planStep: true, DayOfWeek.Tuesday, DayOfWeek.Thursday));
        }

        [Fact]
        public async Task RefuseStart_AReadThatFails()
        {
            Game noSave = new();
            noSave.Place(FieldSystem + (uint)Table.SaveDataOffset, 0);
            await noSave.AssertRefusedAsync("The National Dex flag could not be read; try again once the game is in the field.");

            Game badContest = new();
            badContest.Place((uint)(FieldSystem + Table.BugContestOffset), 0x08000000);
            await badContest.AssertRefusedAsync("The Bug-Catching Contest could not be read; try again once the game is in the field.");

            Game noParty = new();
            noParty.Bot.PartyReadError = new PartyReadUnavailableException("no party");
            await noParty.AssertRefusedAsync(WildStart.PartyUnreadable);

            Game noBoxes = new() { Boxes = _ => throw new IOException("no boxes") };
            noBoxes.Bot.PartyBlocks = Enumerable.Repeat(new[] { (byte)Tackle }, 6).ToArray();
            await noBoxes.AssertRefusedAsync("The PC boxes could not be read; try again once the game is in the field.");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task CommittedMaps_ReachTheGuardAndTheCenter(bool canCut)
        {
            PathfindingService paths = new(Committed.Value.Maps, Committed.Value.Graph, Table.TrainerX, Table.TrainerY, Table.Anchor, Table.MapIdOffset);
            Capability capability = new() { CanCut = canCut };
            (int Map, int X, int Y) goldenrod = (76, 358, 382), guard = (102, 25, 3), center = (185, 8, 13);

            foreach (var (from, to) in new[] { (goldenrod, guard), (guard, center), (center, guard) })
            {
                var route = await paths.FindNodePath(from.Map, from.X, from.Y, to.Map, to.X, to.Y, capability, (byte)Direction.None);

                Assert.NotNull(route);
                Assert.Equal((to.X, to.Y), (route.Last().Node.X, route.Last().Node.Y));
            }
        }

        private const uint OverlayManager = 0x02330000, IntroData = 0x02340000, TaskList = 0x02357000, SaveAppTask = 0x02358000, SaveAppData = 0x02359000;
        private const string Talk = "T.A;W.20", Yes = "W.5;T.A;W.20", No = "W.5;T.B;W.20", SaveTouch = "S.125.75.3";
        private const string PressResume = "The hunt is waiting: press Resume once the game stands in the field.";
        private static readonly (int Map, int X, int Y) Guard = (102, 25, 3), Nurse = (185, 8, 13), Park = (487, 40, 86);
        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);
        private static readonly GameSnapshot Battle = new(GameScreen.BattleMenu, null, null, null, null);
        private static readonly GameSnapshot CaughtScreen = new(GameScreen.OtherApp, null, null, null, null, AppInit: Table.BugContestCaughtInit);
        private static readonly GameSnapshot Moving = new(GameScreen.FieldTask, null, 2, null, Table.RunScriptsTask);
        private static readonly GameSnapshot Question = Moving with { Native = Table.MenuChoiceNative };
        private static readonly GameSnapshot TimeUp = Moving with { Script = 10400, Native = Table.PrintingNative, TextPrinter = 2 };

        private static string Reset => MacroRegistry.Instance.GetMacro(GameFlavor.HGSS, "SoftResetHeld");
        private static string Continue => MacroRegistry.Instance.GetMacro(GameFlavor.HGSS, "ContinueGameWithRandom");

        private static GameSnapshot StartMenu(int state) => new(GameScreen.FieldTask, null, null, null, Table.StartMenuTask, StartMenuState: state);

        private static PersistPokemonData Shiny() => new() { PokemonData = new() { PID = 1, Species = 123 }, Phase = "Bugs", GameFileName = "fake.nds" };

        private sealed class LeadParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => Lead(raw[0], 100, FalseSwipe, 40, 0);
        }

        private sealed record Walk(EventState First, bool CompleteAfterReturn, (int Map, int X, int Y) Start, (int Map, int X, int Y)? PathEnd, EventLeg Leg);

        private sealed class Hunt : IGameStateReader
        {
            private readonly Game game = new(new LeadParser());
            private readonly Queue<GameSnapshot> next = new();
            private GameSnapshot screen = Free;
            private uint counter = 50;

            public Hunt()
            {
                game.Bot.State = this;
                game.Bot.Pressed = Press;
                State = new GameState { Bot = game.Bot, Profile = game.Bot.Profile };
                State.State.Push(EventState.Running);
                Event = new(new Dictionary<DayOfWeek, string> { [DayOfWeek.Tuesday] = "Bugs", [DayOfWeek.Thursday] = "Thursday bugs" }, new PokemonStateReader(),
                    WalkAsync, InsideAsync, sentence => { Told.Add(sentence); return Task.CompletedTask; }, Logger)
                { TalkConfirm = TimeSpan.FromMilliseconds(50), Stale = TimeSpan.FromMilliseconds(300) };
                Today(DayOfWeek.Tuesday);
                PartyHp(100);
                PlaceSave(null);
                game.Place(Table.MainOverlayManager, OverlayManager);
                game.Place((uint)(OverlayManager + Table.OverlayExecOffset), Table.IntroMovieMain);
                game.Place((uint)(OverlayManager + Table.AppDataOffset), IntroData);
                game.Memory.Place((uint)(IntroData + Table.IntroSkipAllowedOffset), [1]);
            }

            public GameState State { get; }
            public HgssBugContestEvent Event { get; }
            public RecordingLogger<HgssBugContestEvent> Logger { get; } = new();
            public CancellationTokenSource Cts { get; } = new();
            public List<string> Pressed { get; } = [];
            public List<string> Told { get; } = [];
            public List<Walk> Walks { get; } = [];
            public List<string> Milestones { get; } = [];
            public Queue<Func<GameState, EventState>> WalkEnds { get; } = new();
            public Queue<Func<GameState, string?>> Contests { get; } = new();
            public Func<string, bool> Dropped { get; set; } = _ => false;
            public Action Entered { get; set; } = () => { };
            public Action Restarted { get; set; } = () => { };
            public DayOfWeek EnteredOn { get; set; } = DayOfWeek.Tuesday;
            public byte HealedHp { get; set; } = 100;
            public int PartyReads => game.Bot.PartyReads;
            public int Flushes => game.Flushes;
            public int Saves => (int)counter - 50;
            public int Count(string macro) => Pressed.Count(p => p == macro);

            public void Today(DayOfWeek day) => game.Place(Table.LiveClock + (uint)Table.LiveClockWeekdayOffset, (uint)day);
            public void PartyHp(byte hp) => game.Bot.PartyBlocks = [[hp]];
            public void SetFlag(int flag, bool on = true) => game.SetFlag(flag, on);
            public void Show(GameSnapshot shown) => screen = shown;

            public void Stand((int Map, int X, int Y) at, Direction facing = Direction.Up)
            {
                game.Stand(at.Map, at.X, at.Y);
                game.Memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)facing]);
            }

            public void PlaceContest(uint pointer = Contest, byte bits = 0)
            {
                game.Place((uint)(FieldSystem + Table.BugContestOffset), pointer);
                game.Memory.Place((uint)(Contest + Table.BugContestWeekdayOffset), [(byte)EnteredOn, bits]);
            }

            public async Task<EventState> RunAsync() => await Event.ExecuteWithResultAsync(State, Cts.Token);

            public Task<EventState> ResumeAsync()
            {
                State.SwapState(EventState.Resume);
                return RunAsync();
            }

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                GameSnapshot read = screen;
                if (next.TryDequeue(out var following)) screen = following;
                return Task.FromResult(read);
            }

            public EventState Arrive(GameState state)
            {
                if (Walks[^1].First == EventState.GoToPokemonCenter) PartyHp(HealedHp);
                Stand(Guard);
                state.SwapState(EventState.Complete);
                return EventState.Complete;
            }

            private Task<EventState> WalkAsync(GameState state, CancellationToken ct)
            {
                var end = state.NavigationPath?[^1].Node;
                Walks.Add(new(state.State.Peek(), state.CompleteAfterReturn, (state.StartMapId, state.StartX, state.StartY),
                    end is null ? null : (Committed.Value.Maps.GetGameMapIds(end.MapId).Single(), end.X, end.Y), new(state.Target, state.Milestone, null!, state.TrainType, null, null)));
                return Task.FromResult(WalkEnds.TryDequeue(out var ended) ? ended(state) : Arrive(state));
            }

            private Task<string?> InsideAsync(GameState state, HgssSession.BugContest contest, CancellationToken ct)
            {
                Milestones.Add(state.Milestone);
                if (Contests.TryDequeue(out var ended)) return Task.FromResult(ended(state));
                Today(DayOfWeek.Wednesday);
                return Task.FromResult<string?>(null);
            }

            private void Press(string macro)
            {
                Pressed.Add(macro);
                if (Dropped(macro)) return;
                if (macro == Reset)
                {
                    PlaceContest(0);
                    SetFlag(Table.BugContestRunningFlag, false);
                    screen = new(GameScreen.OtherApp, null, null, null, null);
                }
                else if (macro == Continue)
                {
                    screen = Free;
                    Stand(Guard, Direction.Left);
                    Restarted();
                }
                else if (macro == Talk && screen == Free) Ask(Question);
                else if (macro == Yes && Count(Yes) % 2 == 1) Ask(Question);
                else if (macro == Yes)
                {
                    PlaceContest();
                    SetFlag(Table.BugContestRunningFlag);
                    Stand(Park);
                    Entered();
                    Ask(Free);
                }
                else if (macro == No) Ask(Free);
                else if (macro == "H.Left.3") Stand(Guard, Direction.Left);
                else if (macro == SaveTouch) (screen, _) = (StartMenu(Table.StartMenuSaving), PlaceSave(Table.SaveAppAskSave));
                else if (macro == "W.5;H.A.6" && screen == StartMenu(Table.StartMenuSaving) && Count(macro) % 2 == 1) PlaceSave(Table.SaveAppAskOverwrite);
                else if (macro == "W.5;H.A.6")
                {
                    counter++;
                    PlaceSave(null);
                    screen = StartMenu(Table.StartMenuIdle);
                }
                else if (macro == "W.5;H.B.6") screen = Free;
            }

            private void Ask(GameSnapshot following)
            {
                screen = Moving;
                next.Enqueue(following);
            }

            private bool PlaceSave(uint? app)
            {
                game.Place((uint)(SaveData + Table.SaveCounterOffset), counter);
                game.Memory.Place((uint)(SaveData + Table.LastGoodSectorOffset), BitConverter.GetBytes((ushort)(counter % 2)));
                game.Place(Table.SaveAppTaskRoot, TaskList);
                game.Place((uint)(TaskList + Table.SaveAppTaskOffset), app is null ? 0 : SaveAppTask);
                game.Place((uint)(SaveAppTask + Table.SaveAppTaskFunctionOffset), Table.SaveAppTaskFunction);
                game.Place((uint)(SaveAppTask + Table.SaveAppDataOffset), SaveAppData);
                game.Place((uint)(SaveAppData + Table.SaveAppStateOffset), app ?? 0);
                return true;
            }

            public async Task AssertStopsAsync(string stoppedAt, string next = PressResume, bool resume = false)
            {
                int told = Told.Count;

                Assert.Equal(EventState.Waiting, resume ? await ResumeAsync() : await RunAsync());

                Assert.Equal(told + 1, Told.Count);
                Assert.StartsWith($"fake.nds: Bug-Catching Contest stopped {stoppedAt}", Told[^1]);
                Assert.EndsWith(" " + next, Told[^1]);
                Assert.Contains(Logger.Entries, e => e.Message.StartsWith("[BugContest] stopped "));
            }

            public async Task AssertResumeStopsWithNoPressAsync(string seen)
            {
                int pressed = Pressed.Count, walks = Walks.Count;

                await AssertStopsAsync($"at Resume. {seen}", resume: true);

                Assert.Equal((pressed, walks), (Pressed.Count, Walks.Count));
            }

            public async Task StopInsideAsync()
            {
                Contests.Enqueue(_ => "Something stood in the way.");
                await AssertStopsAsync("in the contest. Something stood in the way.");
                Assert.Equal(0, Count(Reset));
            }
        }

        private static EventState Parks(GameState state, bool trainer)
        {
            state.StoppedForTrainer = trainer;
            state.TargetPokemon = trainer ? null : Shiny();
            state.State.Push(EventState.Waiting);
            return EventState.Waiting;
        }

        [Fact]
        public async Task Prepare_AHealthyLead_SavesOnceWithNoTrip()
        {
            Hunt hunt = new();

            Assert.Equal(EventState.Complete, await hunt.RunAsync());

            Assert.Equal(EventState.ReturnToStart, Assert.Single(hunt.Walks).First);
            Assert.Equal((1, 1), (hunt.Saves, hunt.Flushes));
            Assert.Equal("H.Left.3", hunt.Pressed[0]);
            Assert.Empty(hunt.Told);
        }

        [Fact]
        public async Task Prepare_ALowLead_MakesOneTripAndThenSaves()
        {
            Hunt hunt = new();
            hunt.PartyHp(49);

            Assert.Equal(EventState.Complete, await hunt.RunAsync());

            Assert.Equal([EventState.ReturnToStart, EventState.GoToPokemonCenter], hunt.Walks.Select(w => w.First));
            Assert.Equal(1, hunt.Saves);
        }

        [Fact]
        public async Task Prepare_StillLow_StopsWithNoSave()
        {
            Hunt hunt = new() { HealedHp = 49 };
            hunt.PartyHp(49);

            await hunt.AssertStopsAsync("at the lead's check. Back from the Pokémon Center, the lead has 49 of 100 HP.");

            Assert.Equal(2, hunt.Walks.Count);
            Assert.Empty(hunt.Pressed);
        }

        [Fact]
        public async Task Prepare_DoneToday_StopsWithNoSave()
        {
            Hunt hunt = new();
            hunt.SetFlag(Table.BugContestDoneTodayFlag);

            await hunt.AssertStopsAsync("at the save. Today's contest is already done, and a save now would keep it so.");

            Assert.Empty(hunt.Pressed);
        }

        [Fact]
        public async Task Prepare_AWalkThatEndsOnAnotherTile_Stops()
        {
            Hunt hunt = new();
            hunt.WalkEnds.Enqueue(state => { state.SwapState(EventState.Complete); return EventState.Complete; });

            await hunt.AssertStopsAsync("on the walk to the guard. The walk ended Complete on map 76, tile (358, 382), and the game reads");

            Assert.Empty(hunt.Pressed);
        }

        [Fact]
        public async Task Prepare_AWalkThatEndsOtherThanCompleteOnTheGuardsTile_Stops()
        {
            Hunt hunt = new();
            hunt.WalkEnds.Enqueue(state => { hunt.Stand(Guard); state.SwapState(EventState.Waiting); return EventState.Waiting; });

            await hunt.AssertStopsAsync("on the walk to the guard. The walk ended Waiting on map 102, tile (25, 3), and the game reads");

            Assert.Empty(hunt.Pressed);
        }

        [Fact]
        public async Task EachWalk_StartsReadyToComplete()
        {
            Hunt hunt = new();
            hunt.PartyHp(49);
            hunt.WalkEnds.Enqueue(state => { state.CompleteAfterReturn = false; return hunt.Arrive(state); });

            await hunt.RunAsync();

            Assert.Equal(2, hunt.Walks.Count);
            Assert.All(hunt.Walks, walk =>
            {
                Assert.Equal((true, Guard), (walk.CompleteAfterReturn, walk.Start));
                Assert.Equal(("Other", TrainType.None), (walk.Leg.PhaseName, walk.Leg.TrainType));
                Assert.IsType<ShinyTarget>(walk.Leg.Target);
            });
            Assert.Equal([null, Nurse], hunt.Walks.Select(w => w.PathEnd));
        }

        [Fact]
        public async Task HealTrip_TrainerStop_GoesToGoldenrodAgain()
        {
            Hunt hunt = new();
            hunt.PartyHp(49);
            hunt.WalkEnds.Enqueue(hunt.Arrive);
            hunt.WalkEnds.Enqueue(state => { state.NavigationPath = null; return Parks(state, trainer: true); });

            Assert.Equal(EventState.Waiting, await hunt.RunAsync());
            Assert.Equal(EventState.Complete, await hunt.ResumeAsync());

            Assert.Equal([EventState.ReturnToStart, EventState.GoToPokemonCenter, EventState.ReturnToStart, EventState.GoToPokemonCenter], hunt.Walks.Select(w => w.First));
            Assert.All(hunt.Walks.Where(w => w.First == EventState.GoToPokemonCenter), w => Assert.Equal(Nurse, w.PathEnd));
            Assert.Empty(hunt.Told);
        }

        [Fact]
        public async Task HealTrip_Shiny_CarriesOnTheSameWalk()
        {
            Hunt hunt = new();
            hunt.PartyHp(49);
            hunt.WalkEnds.Enqueue(hunt.Arrive);
            hunt.WalkEnds.Enqueue(state => Parks(state, trainer: false));
            hunt.WalkEnds.Enqueue(state =>
            {
                state.TargetPokemon = null;
                hunt.PartyHp(100);
                return hunt.Arrive(state);
            });

            Assert.Equal(EventState.Waiting, await hunt.RunAsync());
            Assert.Empty(hunt.Pressed);
            Assert.Equal(EventState.Complete, await hunt.ResumeAsync());

            Assert.Equal([EventState.ReturnToStart, EventState.GoToPokemonCenter, EventState.Resume], hunt.Walks.Select(w => w.First));
            Assert.Equal(Nurse, hunt.Walks[^1].PathEnd);
            Assert.Empty(hunt.Told);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Resume_ParkedWalk_CarriesOn(bool trainer)
        {
            Hunt hunt = new();
            hunt.WalkEnds.Enqueue(state => Parks(state, trainer));
            hunt.WalkEnds.Enqueue(state => { (state.TargetPokemon, state.StoppedForTrainer) = (null, false); return hunt.Arrive(state); });

            Assert.Equal(EventState.Waiting, await hunt.RunAsync());
            Assert.Equal(EventState.Complete, await hunt.ResumeAsync());

            Assert.Equal([EventState.ReturnToStart, EventState.Resume], hunt.Walks.Select(w => w.First));
            Assert.Empty(hunt.Told);
        }

        [Fact]
        public async Task TheWalkThrowsWithAShiny_ParksWithOneMessageAndKeepsTheWalk()
        {
            Hunt hunt = new();
            PersistPokemonData shiny = Shiny();
            hunt.WalkEnds.Enqueue(state =>
            {
                Parks(state, trainer: false);
                state.TargetPokemon = shiny;
                throw new InvalidOperationException("The alert failed.");
            });
            hunt.WalkEnds.Enqueue(state => { state.TargetPokemon = null; return hunt.Arrive(state); });

            await hunt.AssertStopsAsync("on the walk to the guard. InvalidOperationException: The alert failed.");
            Assert.Same(shiny, hunt.State.TargetPokemon);
            Assert.Empty(hunt.Pressed);
            Assert.Equal(EventState.Complete, await hunt.ResumeAsync());

            Assert.Equal([EventState.ReturnToStart, EventState.Resume], hunt.Walks.Select(w => w.First));
        }

        [Fact]
        public async Task TheDayEndedDuringThePreparation_CompletesBeforeTheEntry()
        {
            Hunt hunt = new();
            hunt.WalkEnds.Enqueue(state => { hunt.Today(DayOfWeek.Wednesday); return hunt.Arrive(state); });

            Assert.Equal(EventState.Complete, await hunt.RunAsync());

            Assert.Equal((0, 0), (hunt.Count(Talk), hunt.Milestones.Count));
            Assert.Empty(hunt.Told);
        }

        [Fact]
        public async Task ADayWithoutAMilestone_CompletesWithNoWalk()
        {
            Hunt hunt = new();
            hunt.Today(DayOfWeek.Saturday);

            Assert.Equal(EventState.Complete, await hunt.RunAsync());

            Assert.Empty(hunt.Walks);
        }

        [Fact]
        public async Task Enter_SaysYesAtBothMenus_AndCountsOnTheContestsWeekday()
        {
            Hunt hunt = new() { EnteredOn = DayOfWeek.Thursday };

            await hunt.RunAsync();

            Assert.Equal((1, 2, 0), (hunt.Count(Talk), hunt.Count(Yes), hunt.Count(No)));
            Assert.Equal(["Thursday bugs"], hunt.Milestones);
            Assert.Contains(hunt.Logger.Entries, e => e.Message.StartsWith("[BugContest] entered Thursday's contest: "));
        }

        [Theory]
        [InlineData("no contest", "The guard's script ended on map 487 with no contest and its running flag True.")]
        [InlineData("not read", "The guard's script ended on map 487 with the contest not read and its running flag True.")]
        [InlineData("flag clear", "The guard's script ended on map 487 with a contest and its running flag False.")]
        [InlineData("another map", "The guard's script ended on map 102 with a contest and its running flag True.")]
        public async Task Enter_NotInside_Stops(string wrong, string seen)
        {
            Hunt hunt = new();
            hunt.Entered = wrong switch
            {
                "no contest" => () => hunt.PlaceContest(0),
                "not read" => () => hunt.PlaceContest(0x08000000),
                "flag clear" => () => hunt.SetFlag(Table.BugContestRunningFlag, false),
                _ => () => hunt.Stand(Guard),
            };

            await hunt.AssertStopsAsync($"at the entry. {seen}");

            Assert.Equal((0, 0), (hunt.Milestones.Count, hunt.Count(Reset)));
        }

        [Fact]
        public async Task Enter_NationalDex_AsksToStopTheHunt()
        {
            Hunt hunt = new();
            hunt.Entered = () => hunt.PlaceContest(bits: 2);

            await hunt.AssertStopsAsync("at the entry. This save has the National Dex, and the hunt cannot run on it: its tables are not built.",
                "Stop the hunt: Resume would only reset the game, enter and stop again.");

            Assert.Empty(hunt.Milestones);
        }

        [Fact]
        public async Task TheContestOver_ResetsAndEntersAgain()
        {
            Hunt hunt = new();
            hunt.Contests.Enqueue(_ => null);

            Assert.Equal(EventState.Complete, await hunt.RunAsync());

            Assert.Equal((1, 1, 2, 2), (hunt.Saves, hunt.PartyReads, hunt.Count(Talk), hunt.Count(Reset)));
            Assert.Equal(["Bugs", "Bugs"], hunt.Milestones);
        }

        [Fact]
        public async Task TheDayChanged_EndsAfterTheReset()
        {
            Hunt hunt = new();

            Assert.Equal(EventState.Complete, await hunt.RunAsync());

            Assert.Equal([Reset, Continue], hunt.Pressed[^2..]);
            Assert.Equal(EventState.Complete, hunt.State.State.Peek());
            Assert.Empty(hunt.Told);
        }

        [Theory]
        [InlineData(EventState.Waiting)]
        [InlineData(EventState.Running)]
        public async Task TheContestReturnsWithATarget_Parks(EventState top)
        {
            Hunt hunt = new();
            PersistPokemonData shiny = Shiny();
            hunt.Contests.Enqueue(state => { state.TargetPokemon = shiny; state.SwapState(top); return null; });

            Assert.Equal(EventState.Waiting, await hunt.RunAsync());

            Assert.Equal(0, hunt.Count(Reset));
            Assert.Same(shiny, hunt.State.TargetPokemon);
            Assert.Empty(hunt.Told);
        }

        [Fact]
        public async Task TheContestReturnsOnWaiting_Parks()
        {
            Hunt hunt = new();
            hunt.Contests.Enqueue(state => { state.SwapState(EventState.Waiting); return null; });

            Assert.Equal(EventState.Waiting, await hunt.RunAsync());

            Assert.Equal(0, hunt.Count(Reset));
            Assert.Empty(hunt.Told);
        }

        [Fact]
        public async Task TheContestReturnsASentenceWithATarget_StopsWithOneMessage()
        {
            Hunt hunt = new();
            PersistPokemonData shiny = Shiny();
            hunt.Contests.Enqueue(state => { state.TargetPokemon = shiny; state.SwapState(EventState.Waiting); return "Auto-catch stopped."; });

            await hunt.AssertStopsAsync("in the contest. Auto-catch stopped.");

            Assert.Equal(0, hunt.Count(Reset));
            Assert.Same(shiny, hunt.State.TargetPokemon);
        }

        [Theory]
        [InlineData(typeof(InvalidOperationException))]
        [InlineData(typeof(HttpRequestException))]
        [InlineData(typeof(TaskCanceledException))]
        public async Task TheContestThrowsWithATarget_ParksWithOneMessage(Type thrown)
        {
            Hunt hunt = new();
            PersistPokemonData shiny = Shiny();
            hunt.Contests.Enqueue(state => { state.TargetPokemon = shiny; throw (Exception)Activator.CreateInstance(thrown, "No answer.")!; });

            await hunt.AssertStopsAsync($"in the contest. {thrown.Name}: No answer.");

            Assert.Equal(0, hunt.Count(Reset));
            Assert.Same(shiny, hunt.State.TargetPokemon);
        }

        [Fact]
        public async Task CancelledInTheContest_NeverResets()
        {
            Hunt hunt = new();
            hunt.Contests.Enqueue(_ => { hunt.Cts.Cancel(); return null; });

            await Assert.ThrowsAnyAsync<OperationCanceledException>(hunt.RunAsync);

            Assert.Equal(0, hunt.Count(Reset));
            Assert.Empty(hunt.Told);
        }

        [Fact]
        public async Task Resume_WithATarget_PressesNothing()
        {
            Hunt hunt = new();
            hunt.Contests.Enqueue(state => { state.TargetPokemon = Shiny(); state.SwapState(EventState.Waiting); return null; });
            await hunt.RunAsync();
            int pressed = hunt.Pressed.Count;

            Assert.Equal(EventState.Waiting, await hunt.ResumeAsync());

            Assert.Equal(pressed, hunt.Pressed.Count);
            Assert.NotNull(hunt.State.TargetPokemon);
            Assert.Empty(hunt.Told);
        }

        public static TheoryData<string> NotFree => ["a battle", "a script", "Caught!"];

        [Theory]
        [MemberData(nameof(NotFree))]
        public async Task Resume_NotOnTheFreeField_StopsAgain(string shown)
        {
            Hunt hunt = new();
            await hunt.StopInsideAsync();
            GameSnapshot screen = shown switch { "a battle" => Battle, "a script" => TimeUp, _ => CaughtScreen };
            hunt.Show(screen);

            await hunt.AssertResumeStopsWithNoPressAsync($"The field is not free: the game reads {screen}.");
        }

        [Fact]
        public async Task Resume_ContestNotRead_Stops()
        {
            Hunt hunt = new();
            await hunt.StopInsideAsync();
            hunt.PlaceContest(0x08000000);

            await hunt.AssertResumeStopsWithNoPressAsync("The contest could not be read.");
        }

        [Fact]
        public async Task Resume_Caught_Stops()
        {
            Hunt hunt = new();
            await hunt.StopInsideAsync();
            hunt.PlaceContest(bits: 1);

            await hunt.AssertResumeStopsWithNoPressAsync("The Pokémon caught in this contest is not saved: retire from the start menu, go through the judging and save in the gatehouse.");
        }

        [Fact]
        public async Task Resume_ContestWithoutOurSave_Stops()
        {
            Hunt hunt = new();
            hunt.WalkEnds.Enqueue(_ => throw new InvalidOperationException("The position did not read."));
            await hunt.AssertStopsAsync("on the walk to the guard. InvalidOperationException: The position did not read.");
            hunt.PlaceContest();
            hunt.Stand(Park);

            await hunt.AssertResumeStopsWithNoPressAsync("A contest is running and the player stands on map 487, tile (40, 86);");
        }

        [Fact]
        public async Task Resume_OurContestOnAnotherMap_Stops()
        {
            Hunt hunt = new();
            await hunt.StopInsideAsync();
            hunt.Stand((96, 46, 50));

            await hunt.AssertResumeStopsWithNoPressAsync("A contest is running and the player stands on map 96, tile (46, 50);");
        }

        [Fact]
        public async Task Resume_InOurContest_Resets()
        {
            Hunt hunt = new();
            await hunt.StopInsideAsync();

            Assert.Equal(EventState.Complete, await hunt.ResumeAsync());

            Assert.Equal((1, 1, 2, 2), (hunt.Walks.Count, hunt.Saves, hunt.Count(Talk), hunt.Count(Reset)));
        }

        [Fact]
        public async Task Resume_NoContest_PreparesAndSavesAgain()
        {
            Hunt hunt = new();
            await hunt.StopInsideAsync();
            hunt.PlaceContest(0);

            Assert.Equal(EventState.Complete, await hunt.ResumeAsync());

            Assert.Equal((2, 2), (hunt.Walks.Count, hunt.Saves));
        }

        [Theory]
        [InlineData("a dropped A", "at the entry. Waited for the guard's script to start;")]
        [InlineData("a stale script", "at the entry. Waited for the guard's script")]
        [InlineData("a save", "at the save. Waited for the start menu to open the save after the Save touch;")]
        [InlineData("a reset not answered", "at the soft reset. HttpRequestException: No answer.")]
        [InlineData("a reset to another tile", "at the soft reset. After the soft reset the player stands on map 102, tile (25, 4), not at the guard.")]
        public async Task EachStop_IsOneMessage(string what, string stoppedAt)
        {
            Hunt hunt = new();
            hunt.Dropped = what switch
            {
                "a dropped A" => macro => macro == Talk,
                "a stale script" => macro =>
                {
                    if (macro == Talk) hunt.Show(Moving);
                    return macro == Talk;
                },
                "a save" => macro => macro == SaveTouch,
                "a reset not answered" => macro => macro == Reset ? throw new HttpRequestException("No answer.") : false,
                _ => _ => false,
            };
            if (what == "a reset to another tile") hunt.Restarted = () => hunt.Stand((102, 25, 4));

            await hunt.AssertStopsAsync(stoppedAt);

            Assert.Equal(what == "a dropped A" ? 3 : what == "a save" ? 0 : 1, hunt.Count(Talk));
        }
    }
}
