using Microsoft.Extensions.Logging.Abstractions;
using PKHeX.Core;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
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
            public Game()
            {
                GameProfile hgss = HgssProfile.Create(new PokemonMetadataService(null!), Committed.Value.Maps, Committed.Value.Graph);
                GameProfile profile = new(hgss.Flavor, hgss.Capabilities, [0], hgss.Addresses, new MoveParser(), hgss.BattleParser, hgss.CreateOverworldReader,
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

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(new GameSnapshot(Screen, null, null, null, null));

            public void Place(uint address, uint value) => Memory.Place(address, BitConverter.GetBytes(value));

            public void SetFlag(int flag) => Memory.Place((uint)(SaveData + Table.EventFlagsOffset + (flag >> 3)), [(byte)(1 << (flag & 7))]);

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
    }
}
