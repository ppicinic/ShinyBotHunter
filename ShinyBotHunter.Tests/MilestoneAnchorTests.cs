using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using PK4 = PKHeX.Core.PK4;

namespace ShinyBotHunter.Tests
{
    // In the collection because MapService opens maps.bin without read sharing, as MapServiceTests says.
    [Collection("macro-registry")]
    public class MilestoneAnchorTests
    {
        private static readonly string HgssDirectory = Path.Combine(RepoPaths.AppProject, "Data", "HGSS");
        private static readonly string RsDirectory = Path.Combine(RepoPaths.AppProject, "Data", "RS");

        private static readonly MapService HgssMaps = new(HgssDirectory);
        private static readonly MapService RsMaps = new(RsDirectory, withElevationAndEvents: true);
        private static readonly GameProfile Hgss = HgssProfile.Create(new PokemonMetadataService(null!), HgssMaps, new GraphService());
        private static readonly GameProfile Rs = RsProfile.Create(new PokemonMetadataService(null!), RsMaps);

        private static readonly IReadOnlyList<Milestone> SoulSilver = MilestoneFile.Load(HgssDirectory)[RomVersion.SoulSilver];
        private static readonly IReadOnlyList<Milestone> Sapphire = MilestoneFile.Load(RsDirectory)[RomVersion.Sapphire];

        private static Milestone Route30 => SoulSilver.Single(m => m.Id == "34-land");

        [Fact]
        public void For_SetOnTheMilestone_WinsOverGenerated()
        {
            var set = new MilestoneAnchor(new Anchor(34, 546, 300, 0, 0), Direction.Left);

            Assert.Equal(set, MilestoneAnchor.For(set, null, Route30));
        }

        [Fact]
        public void For_Generated_NoneSet()
        {
            Assert.Equal(new MilestoneAnchor(new Anchor(34, 556, 376, 4, 0), Direction.None), MilestoneAnchor.For(null, null, Route30));
        }

        [Fact]
        public void For_GeneratedRod_FacesTheWater()
        {
            Assert.Equal(new MilestoneAnchor(new Anchor(36, 467, 392, 0, 0), Direction.Up), MilestoneAnchor.For(null, null, SoulSilver.Single(m => m.Id == "36-oldrod")));
        }

        [Fact]
        public void For_SetOnARodMilestone_WinsOverGenerated()
        {
            var set = new MilestoneAnchor(new Anchor(36, 460, 340, 0, 0), Direction.Left);

            Assert.Equal(set, MilestoneAnchor.For(set, null, SoulSilver.Single(m => m.Id == "36-oldrod")));
        }

        [Fact]
        public void For_NoAnchor_IsNull()
        {
            var noGeneratedAnchor = SoulSilver.First(m => m.Modality == Modality.Land && m.Anchor is null);

            Assert.Null(MilestoneAnchor.For(null, null, null));
            Assert.Null(MilestoneAnchor.For(null, null, noGeneratedAnchor));
        }

        // A stored phase wins over a generated milestone of its name, so generated is null for it.
        [Fact]
        public void For_ProductionPhases_NoAnchor()
        {
            var phases = BsonSerializer.Deserialize<List<PhaseInfo>>(
                File.ReadAllText(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "production-phases.json")));

            Assert.Equal(20, phases.Count);
            Assert.All(phases, p => Assert.Null(p.Anchor));
            Assert.All(phases, p => Assert.Null(p.Trees));
            Assert.All(phases, p => Assert.Null(MilestoneAnchor.For(p.Anchor, null, null)));
        }

        [Fact]
        public void PhaseInfo_AnchorAndTrees_BsonRoundTrip_AbsentWhenNone()
        {
            var phase = new PhaseInfo { GameName = "HGSS", Name = "1-4 Route 30", Pokemon = [] };
            var set = PhaseInfoService.WithTrees(PhaseInfoService.WithAnchor(phase, new MilestoneAnchor(new Anchor(34, 546, 300, 2, 0), Direction.Right)),
                [new TreeChoice("HG-Headbutt", 3)]);

            var stored = set.ToBsonDocument();

            Assert.False(phase.ToBsonDocument().Contains("Anchor"));
            Assert.False(phase.ToBsonDocument().Contains("Trees"));
            Assert.Equal(new BsonArray { new BsonDocument { ["GameFile"] = "HG-Headbutt", ["Tree"] = 3 } }, stored["Trees"]);
            Assert.Equal(set.Trees, BsonSerializer.Deserialize<PhaseInfo>(stored).Trees);
            Assert.Equal(new BsonDocument { ["Map"] = 34, ["X"] = 546, ["Y"] = 300, ["XRange"] = 2, ["YRange"] = 0 }, stored["Anchor"]["Anchor"].AsBsonDocument);
            Assert.Equal(set.Anchor, BsonSerializer.Deserialize<PhaseInfo>(stored).Anchor);
        }

        // (550, 304) is the path just east of Route 30's grass column.
        [Fact]
        public void AnchorTileStop_NotOfTheKind_StopsWithSentence()
        {
            Assert.Equal("Route 30 - Grass: the anchor (550, 304) is not Grass.",
                MilestoneFile.AnchorTileStop(Route30, new Anchor(34, 550, 304, 0, 6), HgssMaps, Hgss.LandTileKind!(Route30)));
        }

        // Also shows GetMap(anchor.Map) reads the right map on both games; RS's reverse lookup maps every id to itself.
        [Fact]
        public void AnchorTileStop_EveryGeneratedAnchor_Passes()
        {
            var hgss = SoulSilver.Where(m => m.Modality == Modality.Land && m.Sound is null && m.Anchor is not null).ToList();
            var rs = Sapphire.Where(m => m.Anchor is not null).ToList();

            Assert.Equal(71, hgss.Count);
            Assert.Equal(24, rs.Count);
            Assert.All(hgss, m => Assert.Null(MilestoneFile.AnchorTileStop(m, m.Anchor!, HgssMaps, Hgss.LandTileKind!(m))));
            Assert.All(rs, m => Assert.Null(MilestoneFile.AnchorTileStop(m, m.Anchor!, RsMaps, Rs.LandTileKind!(m))));
        }

        // An RS cave's encounter tiles are kind 3, so HGSS's rule (a cave's floor, kind 0) is not RS's.
        [Fact]
        public void AnchorTileStop_RsCave_IsKind3()
        {
            var meteorFalls = Sapphire.Single(m => m.Id == "6144-land");

            Assert.False(meteorFalls.HasGrass);
            Assert.Null(MilestoneFile.AnchorTileStop(meteorFalls, meteorFalls.Anchor!, RsMaps, Rs.LandTileKind!(meteorFalls)));
            Assert.Equal("Meteor Falls 1F 1R - Cave: the anchor (27, 17) is not Cave.",
                MilestoneFile.AnchorTileStop(meteorFalls, meteorFalls.Anchor!, RsMaps, Hgss.LandTileKind!(meteorFalls)));
            Assert.Equal(Constant.MAP_Grass, Rs.LandTileKind!(meteorFalls));
        }

        [Fact]
        public void LocationValues_GeneratedRun()
        {
            Assert.Equal((EncounterType.Run, 4, 0), WildStart.LocationValues(Route30, null));
        }

        [Fact]
        public void LocationValues_SetAnchorWins()
        {
            var set = new MilestoneAnchor(new Anchor(34, 474, 294, 0, 1), Direction.Up);

            Assert.Equal((EncounterType.Run, 0, 1), WildStart.LocationValues(Route30, set));
        }

        [Fact]
        public void LocationValues_NoLocation_SetAnchor()
        {
            Assert.Equal((EncounterType.Spin, 0, 0), WildStart.LocationValues(null, new MilestoneAnchor(new Anchor(34, 474, 294, 0, 0), Direction.Up)));
            Assert.Equal((EncounterType.Run, 3, 0), WildStart.LocationValues(null, new MilestoneAnchor(new Anchor(34, 474, 294, 3, 0), Direction.Up)));
        }

        [Fact]
        public void LocationValues_SpinSpot()
        {
            var spinSpot = Sapphire.Single(m => m.Id == "16-land");

            Assert.Equal((EncounterType.Spin, 0, 0), WildStart.LocationValues(spinSpot, null));
        }

        [Fact]
        public void LocationValues_Headbutt()
        {
            var headbutt = SoulSilver.Single(m => m.Id == "34-headbutt");

            Assert.Equal((EncounterType.Headbutt, 0, 0), WildStart.LocationValues(headbutt, null));
            Assert.Equal((EncounterType.Headbutt, 0, 0), WildStart.LocationValues(headbutt, new MilestoneAnchor(new Anchor(34, 1, 2, 3, 0), Direction.Up)));
        }

        [Theory]
        [InlineData("36-oldrod", EncounterType.FishOldRod)]
        [InlineData("36-goodrod", EncounterType.FishGoodRod)]
        [InlineData("36-superrod", EncounterType.FishSuperRod)]
        [InlineData("12-oldrod", EncounterType.FishOldRod)]
        public void LocationValues_Rod_IsItsFishingType(string id, EncounterType type)
        {
            Assert.Equal((type, 0, 0), WildStart.LocationValues(SoulSilver.Single(m => m.Id == id), null));
        }

        [Fact]
        public void LocationValues_NoSpot_Refused()
        {
            var noSpot = SoulSilver.First(m => m.Modality == Modality.Land && m.Anchor is null);

            var ex = Assert.Throws<ArgumentException>(() => WildStart.LocationValues(noSpot, null));

            Assert.Equal($"{noSpot.Name}: no hunting spot; choose Run or Spin.", ex.Message);
        }

        [Fact]
        public void SoundEntry_HuntedAsItsPlainEntry()
        {
            var route32 = SoulSilver.Single(m => m.Id == "36-land");
            var sound = SoulSilver.Single(m => m.Id == "36-land-hoennsound");
            var set = new MilestoneAnchor(new Anchor(36, 460, 340, 0, 2), Direction.Up);
            var noSpot = SoulSilver.First(m => m.Sound == SlotCondition.HoennSound && m.Anchor is null);

            Assert.Equal((EncounterType.Run, 3, 0), WildStart.LocationValues(sound, null));
            Assert.Equal(WildStart.LocationValues(route32, null), WildStart.LocationValues(sound, null));
            Assert.Equal(set, MilestoneAnchor.For(set, null, sound));
            Assert.Null(Milestone.NoHuntYet(sound, fishing: false));
            Assert.NotNull(WildStart.EncounterTypeRefusal(sound, EncounterType.Headbutt));
            Assert.Null(MilestoneFile.AnchorTileStop(sound, sound.Anchor!, HgssMaps, Hgss.LandTileKind!(sound)));
            var ex = Assert.Throws<ArgumentException>(() => WildStart.LocationValues(noSpot, null));
            Assert.Equal($"{noSpot.Name}: no hunting spot; choose Run or Spin.", ex.Message);
        }

        [Fact]
        public void EncounterTypeRefusal_HeadbuttAtLand_RunOrSpinAtHeadbutt()
        {
            var headbutt = SoulSilver.Single(m => m.Id == "34-headbutt");

            Assert.Equal("Route 30 - Grass is not hunted with Headbutt.", WildStart.EncounterTypeRefusal(Route30, EncounterType.Headbutt));
            Assert.Equal("Route 30 - Headbutt is not hunted with Run.", WildStart.EncounterTypeRefusal(headbutt, EncounterType.Run));
            Assert.Equal("Route 30 - Headbutt is not hunted with Spin.", WildStart.EncounterTypeRefusal(headbutt, EncounterType.Spin));
            Assert.Null(WildStart.EncounterTypeRefusal(Route30, EncounterType.Run));
            Assert.Null(WildStart.EncounterTypeRefusal(headbutt, EncounterType.Headbutt));
            // A custom phase has no kind, so any type hunts it.
            Assert.Null(WildStart.EncounterTypeRefusal(null, EncounterType.Headbutt));
        }

        // Any type or none (a plan step) is refused; this is the sentence Start reaches, as NoHuntYet lets it through.
        [Fact]
        public void EncounterTypeRefusal_StaticLocation_EveryTypeRefused()
        {
            var dialga = SoulSilver.Single(m => m.Id == "522-static-483");

            foreach (var type in new EncounterType?[] { null, EncounterType.Run, EncounterType.Spin, EncounterType.Headbutt })
            {
                Assert.Equal("Sinjoh Ruins - Dialga is hunted with Static Encounter.", WildStart.EncounterTypeRefusal(dialga, type));
            }
            Assert.Null(Milestone.NoHuntYet(dialga, fishing: false));
        }

        [Fact]
        public void EncounterTypeRefusal_BugContest_EveryTypeRefused()
        {
            var tuesday = SoulSilver.Single(m => m.Id == "487-bugcontest-tuesday");

            Assert.All([null, .. Enum.GetValues<EncounterType>().Cast<EncounterType?>()], type =>
                Assert.Equal("National Park - Bug-Catching Contest (Tuesday) is hunted with Bug-Catching Contest.", WildStart.EncounterTypeRefusal(tuesday, type)));
            Assert.Null(Milestone.NoHuntYet(tuesday, fishing: false));
        }

        [Theory]
        [InlineData("36-oldrod", EncounterType.Run, "Run")]
        [InlineData("36-oldrod", EncounterType.Spin, "Spin")]
        [InlineData("36-oldrod", EncounterType.Headbutt, "Headbutt")]
        [InlineData("36-oldrod", EncounterType.FishGoodRod, "Fishing (Good Rod)")]
        [InlineData("36-goodrod", EncounterType.FishSuperRod, "Fishing (Super Rod)")]
        [InlineData("36-superrod", EncounterType.FishOldRod, "Fishing (Old Rod)")]
        [InlineData("36-land", EncounterType.FishOldRod, "Fishing (Old Rod)")]
        [InlineData("34-headbutt", EncounterType.FishGoodRod, "Fishing (Good Rod)")]
        public void RodMilestoneRefusal_EachMismatch(string id, EncounterType type, string named)
        {
            Milestone milestone = SoulSilver.Single(m => m.Id == id);

            Assert.Equal($"{milestone.Name} is not hunted with {named}.", WildStart.RodMilestoneRefusal(milestone.Name, milestone.Modality, type));
        }

        [Fact]
        public void RodMilestoneRefusal_OwnRodNoTypeOrNoRod_Null()
        {
            Assert.Null(WildStart.RodMilestoneRefusal("m", Modality.OldRod, EncounterType.FishOldRod));
            Assert.Null(WildStart.RodMilestoneRefusal("m", Modality.GoodRod, EncounterType.FishGoodRod));
            Assert.Null(WildStart.RodMilestoneRefusal("m", Modality.SuperRod, EncounterType.FishSuperRod));
            Assert.Null(WildStart.RodMilestoneRefusal("m", Modality.OldRod, null));
            Assert.Null(WildStart.RodMilestoneRefusal("m", Modality.Land, EncounterType.Run));
            Assert.Null(WildStart.RodMilestoneRefusal("m", Modality.Headbutt, EncounterType.Headbutt));
        }

        [Fact]
        public void RodMilestoneRefusal_NoGeneratedLocation_AnyTypeAccepted()
        {
            Assert.All(Enum.GetValues<EncounterType>(), type => Assert.Null(WildStart.RodMilestoneRefusal(null, null, type)));
        }

        private static FakeBot HgssBotAt(int map, int x, int y, Direction facing, bool cut = false, bool badge = false)
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)map));
            memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)facing]);
            memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)x << 16));
            memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)y << 16));
            memory.Place((uint)(FieldSystem + Table.SaveDataOffset), BitConverter.GetBytes(SaveData));
            memory.Place((uint)(SaveData + Table.JohtoBadgesOffset), [(byte)(badge ? 0x02 : 0)]);
            PK4 member = new() { PID = 1, Species = 155, Move1 = (ushort)(cut ? 15 : 33) };
            member.RefreshChecksum();
            byte[] block = member.Data.ToArray();
            PKHeX.Core.PokeCrypto.Encrypt45(block);
            PokemonMetadataService metadata = new(null!);
            metadata.Seed(new PokemonMetadata { Id = 155, PokemonName = "Cyndaquil", PokeApiName = "cyndaquil" });
            GameProfile profile = HgssProfile.Create(metadata, HgssMaps, new GraphService(HgssDirectory));
            return new FakeBot(Task.CompletedTask, profile)
            {
                Overworld = new HgssOverworldReader(memory, Table),
                ChainBlocks = blocks => memory.ReadChainBlocksAsync(blocks).Result,
                PartyBlocks = [block],
            };
        }

        private static Task<string?> FishingSpot(FakeBot bot, Milestone milestone, MilestoneAnchor? anchor)
            => new WildStart(new ServiceCollection().AddSingleton<PokemonStateReader>().BuildServiceProvider(), NullLogger.Instance)
                .FishingSpotRefusalAsync(bot, milestone, anchor);

        private static Milestone Route32OldRod => SoulSilver.Single(m => m.Id == "36-oldrod");

        private static Task<string?> FishingSpot(Milestone milestone, MilestoneAnchor? anchor)
            => FishingSpot(HgssBotAt(36, 474, 294, Direction.Down), milestone, anchor);

        [Fact]
        public async Task FishingSpot_GeneratedAnchor_IsAccepted()
        {
            Assert.Null(await FishingSpot(Route32OldRod, MilestoneAnchor.For(null, null, Route32OldRod)));
        }

        [Fact]
        public async Task FishingSpot_NoAnchor_Refused()
        {
            Milestone route4 = SoulSilver.Single(m => m.Id == "12-oldrod");

            Assert.Equal($"{route4.Name}: no fishing spot; stand facing its water and set the anchor in the Milestone Editor.",
                await FishingSpot(route4, MilestoneAnchor.For(null, null, route4)));
        }

        [Fact]
        public async Task FishingSpot_AnotherMap_Refused()
        {
            Assert.Equal("Route 32 - Old Rod: the anchor (546, 300) is on map 34, which is not part of this location.",
                await FishingSpot(Route32OldRod, new MilestoneAnchor(new Anchor(34, 546, 300, 0, 0), Direction.Left)));
        }

        [Fact]
        public async Task FishingSpot_NotFacingWater_Refused()
        {
            Assert.Equal("Route 32 - Old Rod: the anchor (474, 294) facing Left does not face water.",
                await FishingSpot(Route32OldRod, new MilestoneAnchor(new Anchor(36, 474, 294, 0, 0), Direction.Left)));
        }

        [Fact]
        public async Task FishingSpot_FacingOffTheMap_Refused()
        {
            Assert.Equal("Route 32 - Old Rod: the anchor (0, 0) facing Left does not face water.",
                await FishingSpot(Route32OldRod, new MilestoneAnchor(new Anchor(36, 0, 0, 0, 0), Direction.Left)));
        }

        [Fact]
        public async Task FishingSpot_NoPath_Refused()
        {
            Milestone well = SoulSilver.Single(m => m.Id == "177-oldrod");

            Assert.Equal($"{well.Name}: no path from where the bot stands to the anchor (21, 20). The only HM the bot uses is Cut, with the move in the party and the Hive Badge. Standing on the anchor, the hunt can start.",
                await FishingSpot(well, MilestoneAnchor.For(null, null, well)));
        }

        [Fact]
        public async Task FishingSpot_BotOnAMapWithNoNodes_Refused()
        {
            FakeBot bot = HgssBotAt(357, 10, 10, Direction.Down);

            Assert.Equal("Route 32 - Old Rod: no path from where the bot stands to the anchor (467, 392). The only HM the bot uses is Cut, with the move in the party and the Hive Badge. Standing on the anchor, the hunt can start.",
                await FishingSpot(bot, Route32OldRod, MilestoneAnchor.For(null, null, Route32OldRod)));
            Assert.Equal(0, bot.PartyReads);
        }

        [Fact]
        public async Task FishingSpot_OnTheAnchor_NeedsNoPath()
        {
            Milestone well = SoulSilver.Single(m => m.Id == "177-oldrod");
            FakeBot bot = HgssBotAt(177, 21, 20, Direction.Left);

            Assert.Null(await FishingSpot(bot, well, MilestoneAnchor.For(null, null, well)));
            Assert.Equal(0, bot.PartyReads);
        }

        [Theory]
        [InlineData(true, true, true)]
        [InlineData(false, true, false)]
        [InlineData(true, false, false)]
        public async Task FishingSpot_PathOnlyThroughACutTree_NeedsTheMoveAndTheHiveBadge(bool cut, bool badge, bool accepted)
        {
            Milestone vermilion = SoulSilver.Single(m => m.Id == "54-oldrod");

            Assert.Equal(accepted ? null : "Vermilion City - Old Rod: no path from where the bot stands to the anchor (1297, 299). The only HM the bot uses is Cut, with the move in the party and the Hive Badge. Standing on the anchor, the hunt can start.",
                await FishingSpot(HgssBotAt(16, 1380, 242, Direction.Down, cut, badge), vermilion, MilestoneAnchor.For(null, null, vermilion)));
        }

        [Fact]
        public async Task FishingSpot_PartyNotRead_CountsAsNoCut()
        {
            Milestone vermilion = SoulSilver.Single(m => m.Id == "54-oldrod");
            FakeBot bot = HgssBotAt(16, 1380, 242, Direction.Down, cut: true, badge: true);
            bot.PartyReadError = new HttpRequestException("refused");

            Assert.StartsWith("Vermilion City - Old Rod: no path from where the bot stands", await FishingSpot(bot, vermilion, MilestoneAnchor.For(null, null, vermilion)));
        }

        private static GameState Captured() => new() { Profile = FakeBot.DefaultProfile(), StartMapId = 33, StartX = 10, StartY = 11, StartFacing = Direction.Down, BattleMode = BattleMode.Battle };

        [Fact]
        public void UseAnchor_SetsStartTile_GeneratedKeepsFacing()
        {
            var state = Captured();

            Assert.True(OrchestratorEvent.UseAnchor(state, new MilestoneAnchor(new Anchor(34, 547, 304, 0, 6), Direction.None)));

            Assert.Equal((34, 547, 304, Direction.Down, BattleMode.Flee), (state.StartMapId, state.StartX, state.StartY, state.StartFacing, state.BattleMode));
        }

        [Fact]
        public void UseAnchor_Replacement_SetsFacing()
        {
            var state = Captured();

            Assert.True(OrchestratorEvent.UseAnchor(state, new MilestoneAnchor(new Anchor(34, 546, 300, 0, 0), Direction.Left)));

            Assert.Equal((34, 546, 300, Direction.Left, BattleMode.Flee), (state.StartMapId, state.StartX, state.StartY, state.StartFacing, state.BattleMode));
        }

        [Fact]
        public void UseAnchor_Null_ChangesNothing()
        {
            var state = Captured();

            Assert.False(OrchestratorEvent.UseAnchor(state, null));

            Assert.Equal((33, 10, 11, Direction.Down, BattleMode.Battle), (state.StartMapId, state.StartX, state.StartY, state.StartFacing, state.BattleMode));
        }

        [Theory]
        [InlineData(EventState.ReturnToStart, true)]
        [InlineData(EventState.BattleStart, true)]
        [InlineData(EventState.DecideOverworldAction, false)]
        [InlineData(EventState.Waiting, false)]
        public void AnchorWalkGoesOn_UntilTheWalkEnds(EventState top, bool goesOn)
        {
            var state = new GameState { Profile = FakeBot.DefaultProfile() };
            state.State.Push(top);

            Assert.Equal(goesOn, OrchestratorEvent.AnchorWalkGoesOn(state, new Anchor(34, 547, 304, 0, 6), "Route 30 - Grass", NullLogger.Instance));
            Assert.Equal([top], state.State);
        }

        // HGSS's navigator completes in place on no path; a hunt that never reached its anchor parks instead.
        [Fact]
        public void AnchorWalkGoesOn_NoPath_ParksInsteadOfComplete()
        {
            var state = new GameState { Profile = FakeBot.DefaultProfile() };
            state.State.Push(EventState.Complete);
            var logger = new RecordingLogger<OrchestratorEvent>();

            Assert.False(OrchestratorEvent.AnchorWalkGoesOn(state, new Anchor(34, 547, 304, 0, 6), "Route 30 - Grass", logger));

            Assert.Equal([EventState.Waiting], state.State);
            (LogLevel level, string message, _) = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Warning, level);
            Assert.Contains("Route 30 - Grass: no path to the anchor (547, 304).", message);
        }

        // Two regular trees: for a trainer ID ending in 0, tree 0 gives the common table and tree 1 the rare one
        // (sRareTreeLUT_2); tree 0's stand is the cheaper.
        private const int CommonSpecies = 1, RareSpecies = 2;
        private const uint OwnersId = 2318286077;
        private const string Handle = "HG-Headbutt";

        private static Milestone TwoTrees() => new([1], Modality.Headbutt, false,
            [new Slot(0, CommonSpecies, 1, 1, 100, SlotCondition.CommonTree), new Slot(1, RareSpecies, 1, 1, 100, SlotCondition.RareTree)],
            [new HeadbuttTree(false, [[0, 0]], new Anchor(1, 0, 1, 0, 0), Direction.Up, 10), new HeadbuttTree(false, [[5, 0]], new Anchor(1, 5, 1, 0, 0), Direction.Down, 20)]);

        [Fact]
        public void For_Headbutt_SetAnchorIgnored()
        {
            var set = new MilestoneAnchor(new Anchor(1, 9, 9, 0, 0), Direction.Left);

            Assert.Null(MilestoneAnchor.For(set, null, TwoTrees()));
        }

        [Fact]
        public void For_Headbutt_ChosenTree_ItsStandAndFacing()
        {
            Assert.Equal(new MilestoneAnchor(new Anchor(1, 5, 1, 0, 0), Direction.Down), MilestoneAnchor.For(null, new TreeChoice(Handle, 1), TwoTrees()));
        }

        // A stored tree index with no stand after a data change, or past the list's end, is refused at Start.
        [Fact]
        public void For_Headbutt_ChosenTreeNoStand_Refused()
        {
            var trees = TwoTrees();
            var noStand = trees with { Name = "Violet City - Headbutt", Trees = [trees.Trees[0], trees.Trees[1] with { Anchor = null }] };

            Assert.Equal("Violet City - Headbutt: tree 2 chosen for HG-Headbutt has no stand; choose another in the Milestone Editor.",
                Assert.Throws<InvalidOperationException>(() => MilestoneAnchor.For(null, new TreeChoice(Handle, 1), noStand)).Message);
            Assert.Equal("Violet City - Headbutt: tree 3 chosen for HG-Headbutt has no stand; choose another in the Milestone Editor.",
                Assert.Throws<InvalidOperationException>(() => MilestoneAnchor.For(null, new TreeChoice(Handle, 2), noStand)).Message);
        }

        [Fact]
        public void For_StaticLocation_DataAnchorWinsOverSet()
        {
            var slugma = SoulSilver.Single(m => m.Id == "158-static-218");
            var set = new MilestoneAnchor(new Anchor(158, 5, 5, 0, 0), Direction.Left);
            var expected = new MilestoneAnchor(new Anchor(158, 12, 12, 0, 0), Direction.Up);

            Assert.Equal(expected, MilestoneAnchor.For(set, null, slugma));
            Assert.Equal(expected, MilestoneAnchor.For(null, null, slugma));
        }

        // No tree chosen, no anchor: Start headbutts the tree the bot faces.
        [Fact]
        public void For_Headbutt_NoneChosen_Null()
        {
            Assert.Null(MilestoneAnchor.For(null, null, TwoTrees()));
        }

        [Fact]
        public void For_Land_Unchanged()
        {
            Assert.Equal(new MilestoneAnchor(new Anchor(34, 556, 376, 4, 0), Direction.None), MilestoneAnchor.For(null, null, Route30));
        }

        [Fact]
        public void HeadbuttStartRefusals_Sentences()
        {
            Assert.Equal("Violet City - Headbutt: no tree is chosen for HG-Headbutt2 and the bot is not facing one of its trees; choose a tree in the Milestone Editor or stand facing one.",
                HeadbuttTrees.NoTreeFaced("Violet City - Headbutt", "HG-Headbutt2"));
            Assert.Equal("Violet City - Headbutt: no tree is chosen for HG-Headbutt2, and a plan walks between its steps; choose a tree in the Milestone Editor.",
                HeadbuttTrees.PlanStepNeedsTree("Violet City - Headbutt", "HG-Headbutt2"));
        }

        [Fact]
        public void AnchorRefusal_OtherGame()
        {
            Assert.Equal("Bot #2 plays RS; Route 30 is a HGSS milestone.",
                WildStart.AnchorRefusal(2, GameFlavor.RS, Rs.Capabilities, GameFlavor.HGSS, "Route 30", Modality.Headbutt, EncounterType.Run, 0, 0));
        }

        [Fact]
        public void AnchorRefusal_Headbutt()
        {
            Assert.Equal("Azalea is at a headbutt location; pick a tree instead.",
                WildStart.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities with { HasOverworldNavigation = false }, GameFlavor.HGSS, "Azalea", Modality.Headbutt, EncounterType.Spin, 0, 0));
        }

        [Fact]
        public void AnchorRefusal_Static()
        {
            Assert.Equal("Violet City - Primo's Slugma Egg is at a static location; its anchor is the game data's.",
                WildStart.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities, GameFlavor.HGSS, "Violet City - Primo's Slugma Egg", Modality.Static, EncounterType.Spin, 0, 0));
        }

        [Fact]
        public void AnchorRefusal_CannotWalk()
        {
            Assert.Equal("HGSS cannot walk to an anchor.",
                WildStart.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities with { HasOverworldNavigation = false }, GameFlavor.HGSS, "m", Modality.Land, EncounterType.Run, -1, 0));
        }

        [Fact]
        public void AnchorRefusal_RunWithNoRange()
        {
            Assert.Equal("A x or y range must be supplied for Run Encounter Event",
                WildStart.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities, GameFlavor.HGSS, "m", null, EncounterType.Run, 0, 0));
        }

        [Fact]
        public void AnchorRefusal_NegativeOrBothRanges()
        {
            Assert.Equal("X and Y range must be non-negative values",
                WildStart.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities, GameFlavor.HGSS, "m", Modality.Land, EncounterType.Run, -1, 2));
            Assert.Equal("Only x or y range must be supplied, not both.",
                WildStart.AnchorRefusal(0, GameFlavor.RS, Rs.Capabilities, GameFlavor.RS, "m", Modality.Land, EncounterType.Run, 1, 2));
        }

        // Spin stores ranges 0 and 0, so its ranges are not checked.
        [Fact]
        public void AnchorRefusal_SpinOrOneRange_Null()
        {
            Assert.Null(WildStart.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities, GameFlavor.HGSS, "m", Modality.Land, EncounterType.Spin, -1, 2));
            Assert.Null(WildStart.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities, GameFlavor.HGSS, "m", null, EncounterType.Run, 3, 0));
            Assert.Null(WildStart.AnchorRefusal(0, GameFlavor.RS, Rs.Capabilities, GameFlavor.RS, "m", Modality.Land, EncounterType.Run, 0, 1));
        }

        [Fact]
        public void AnchorRefusal_RodTakesOnlyItsType()
        {
            static string? Refusal(GameProfile game, Modality? modality, EncounterType type, int xRange = 0)
                => WildStart.AnchorRefusal(0, game.Flavor, game.Capabilities, game.Flavor, "m", modality, type, xRange, 0);

            Assert.Null(Refusal(Hgss, Modality.OldRod, EncounterType.FishOldRod));
            Assert.Equal("m is not hunted with Fishing (Good Rod).", Refusal(Hgss, Modality.OldRod, EncounterType.FishGoodRod));
            Assert.Equal("m is not hunted with Spin.", Refusal(Hgss, Modality.OldRod, EncounterType.Spin));
            Assert.Equal("m is not hunted with Fishing (Old Rod).", Refusal(Hgss, Modality.Land, EncounterType.FishOldRod));
            Assert.Null(Refusal(Rs, Modality.OldRod, EncounterType.Spin));
        }

        [Fact]
        public void AnchorRefusal_NoLocation_TakesAnyFishingType()
        {
            Assert.All(WildStart.FishingTypes, type => Assert.Null(WildStart.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities, GameFlavor.HGSS, "m", null, type, 0, 0)));
        }

        private static readonly HgssPointerService Table = new();
        private const uint FieldSystem = 0x02300000;
        private const uint SaveData = 0x0227C254;

        [Fact]
        public async Task ReadTrainerId_FourBytesThroughTheSaveData()
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place(FieldSystem + 0x0C, BitConverter.GetBytes(SaveData));
            memory.Place(SaveData + 0x84, BitConverter.GetBytes((ushort)15613));
            memory.Place(SaveData + 0x86, BitConverter.GetBytes((ushort)35374));

            uint? id = await HgssSession.ReadTrainerIdAsync(memory, CancellationToken.None);

            Assert.Equal(OwnersId, id);
            var (blocks, _) = Assert.Single(memory.ChainReads);
            ChainBlockRequest block = Assert.Single(blocks);
            Assert.Equal(Table.Anchor, block.Anchor);
            Assert.Equal([0x0C, 0x84], block.Hops);
            Assert.Equal(4, block.Length);
        }

        // The title screen: no save data, no ID, no exception.
        [Fact]
        public async Task ReadTrainerId_NullSaveData_Null()
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));

            Assert.Null(await HgssSession.ReadTrainerIdAsync(memory, CancellationToken.None));
        }

        private static PokemonState Party(params uint[] otIds)
        {
            var party = new PokemonState { PartySize = otIds.Length };
            for (int i = 0; i < otIds.Length; i++) party.PartyPokemon[i] = new PokemonData { OTId = otIds[i] };
            return party;
        }

        [Fact]
        public void CrossCheckTrainerId_OwnPokemonMatches_Compared()
        {
            Assert.Equal((true, (string?)null), HeadbuttTrees.CrossCheckTrainerId(OwnersId, Party(12345u << 16 | 999, OwnersId)));
        }

        // A wrong high half: the party's own Pokémon has the visible ID but another full ID.
        [Fact]
        public void CrossCheckTrainerId_FullIdDiffers_RefusesNamingBoth()
        {
            uint party = 1u << 16 | 15613;

            Assert.Equal((true, "The trainer ID read as 2318286077, but a party Pokémon with the visible ID 15613 has the full ID 81149; "
                + "no headbutt tree can be chosen until the read is fixed."), HeadbuttTrees.CrossCheckTrainerId(OwnersId, Party(OwnersId, party)));
        }

        // Only traded Pokémon (another visible ID): nothing to compare, so Start goes on and logs it.
        [Fact]
        public void CrossCheckTrainerId_NoOwnPokemon_NotCompared()
        {
            Assert.Equal((false, (string?)null), HeadbuttTrees.CrossCheckTrainerId(OwnersId, Party(35374u << 16 | 15614, 7)));
        }

        private static Milestone AzaleaTown => SoulSilver.Single(m => m.Id == "74-headbutt");

        // The trainer ID chain reads the owner's ID, or does not read; reads[0] counts the ID requests.
        private static FakeBot IdBot(int[] reads, bool readable = true) => new(Task.CompletedTask)
        {
            ChainBlocks = blocks => blocks.Select(b =>
            {
                if (b.Hops.SequenceEqual([0x0C, 0x84])) reads[0]++;
                return readable
                    ? new ChainBlockResult(ChainBlockStatus.Ok, 2, BitConverter.GetBytes(OwnersId))
                    : new ChainBlockResult(ChainBlockStatus.NullPointer, 0, []);
            }).ToArray(),
        };

        // A chosen tree: no facing read (the bot has no Overworld, which would throw) and one ID read.
        [Fact]
        public async Task HuntedTreeKind_Chosen_OneIdReadNoOverworldRead()
        {
            int[] reads = [0];

            var kind = await WildStart.HuntedTreeKindAsync(IdBot(reads), AzaleaTown, new TreeChoice("fake.nds", 0), Party(OwnersId), planStep: false, NullLogger.Instance);

            Assert.Equal(SlotCondition.CommonTree, kind);
            Assert.Equal(1, reads[0]);
        }

        [Fact]
        public async Task HuntedTreeKind_Faced_OneIdRead()
        {
            int[] reads = [0];
            FakeBot bot = IdBot(reads);
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)74));
            memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)Direction.Down]);
            memory.Place(Table.TrainerX, BitConverter.GetBytes(426u << 16));
            memory.Place(Table.TrainerY, BitConverter.GetBytes(464u << 16));
            bot.Overworld = new HgssOverworldReader(memory, Table);

            var kind = await WildStart.HuntedTreeKindAsync(bot, AzaleaTown, null, Party(OwnersId), planStep: false, NullLogger.Instance);

            Assert.Equal(SlotCondition.CommonTree, kind);
            Assert.Equal(1, reads[0]);
        }

        // For this ID, Azalea Town's third tree gives nothing.
        [Fact]
        public async Task HuntedTreeKind_TreeGivesNothing_Null()
        {
            int[] reads = [0];

            Assert.Null(await WildStart.HuntedTreeKindAsync(IdBot(reads), AzaleaTown, new TreeChoice("fake.nds", 2), Party(OwnersId), planStep: false, NullLogger.Instance));
            Assert.Equal(1, reads[0]);
        }

        [Fact]
        public async Task HuntedTreeKind_IdUnreadable_RefusesWithTheSentence()
        {
            int[] reads = [0];

            var refused = await Assert.ThrowsAsync<InvalidOperationException>(
                () => WildStart.HuntedTreeKindAsync(IdBot(reads, readable: false), AzaleaTown, new TreeChoice("fake.nds", 0), Party(OwnersId), planStep: false, NullLogger.Instance));

            Assert.Equal(HeadbuttTrees.TrainerIdUnreadable, refused.Message);
        }

        [Fact]
        public async Task HuntedTreeKind_PlanStepNoChosenTree_RefusedWithoutARead()
        {
            int[] reads = [0];

            var refused = await Assert.ThrowsAsync<InvalidOperationException>(
                () => WildStart.HuntedTreeKindAsync(IdBot(reads), AzaleaTown, null, Party(OwnersId), planStep: true, NullLogger.Instance));

            Assert.Equal(HeadbuttTrees.PlanStepNeedsTree(AzaleaTown.Name, "fake.nds"), refused.Message);
            Assert.Equal(0, reads[0]);
        }
    }
}
