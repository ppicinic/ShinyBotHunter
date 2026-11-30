using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Factories;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Scripts.Maps;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;
using ShinyBotHunter.Util;

namespace ShinyBotHunter.Tests
{
    // FR-22 to FR-24 (#519): the anchor a hunt walks to, its tile check against the committed map data, and the way of hunting
    // it decides. In the collection because MapService opens maps.bin without read sharing, as MapServiceTests says.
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

            Assert.Equal(set, MilestoneAnchor.For(set, null, Route30, null, []));
        }

        [Fact]
        public void For_Generated_NoneSet()
        {
            Assert.Equal(new MilestoneAnchor(new Anchor(34, 556, 376, 4, 0), Direction.None), MilestoneAnchor.For(null, null, Route30, null, []));
        }

        // The acceptance "a custom milestone with no anchor starts where the bot stands": null, and UseAnchor changes nothing.
        [Fact]
        public void For_NoAnchor_IsNull()
        {
            var noGeneratedAnchor = SoulSilver.First(m => m.Modality == Modality.Land && m.Anchor is null);

            Assert.Null(MilestoneAnchor.For(null, null, null, null, []));
            Assert.Null(MilestoneAnchor.For(null, null, noGeneratedAnchor, null, []));
        }

        // FR-42: none of production's 20 phases has an anchor set, so each is hunted where the bot stands. A stored phase wins
        // over a generated milestone of its name, so generated is null for it.
        [Fact]
        public void For_ProductionPhases_NoAnchor()
        {
            var phases = BsonSerializer.Deserialize<List<PhaseInfo>>(
                File.ReadAllText(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "production-phases.json")));

            Assert.Equal(20, phases.Count);
            Assert.All(phases, p => Assert.Null(p.Anchor));
            Assert.All(phases, p => Assert.Null(p.Trees));
            Assert.All(phases, p => Assert.Null(MilestoneAnchor.For(p.Anchor, null, null, null, [])));
        }

        // E-1: a set anchor round-trips as { Anchor: { Map, X, Y, XRange, YRange }, Facing }, and E-10's choices as
        // [{ GameFile, Tree }]; none writes no element (FR-42).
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

        // The acceptance test: (550, 304) is the path just east of Route 30's grass column.
        [Fact]
        public void AnchorTileStop_NotOfTheKind_StopsWithSentence()
        {
            Assert.Equal("Route 30 - Grass: the anchor (550, 304) is not Grass.",
                BotService.AnchorTileStop(Route30, new Anchor(34, 550, 304, 0, 6), HgssMaps, Hgss.LandTileKind!(Route30)));
        }

        // Also shows GetMap(anchor.Map) reads the right map on both games; RS's reverse lookup maps every id to itself.
        [Fact]
        public void AnchorTileStop_EveryGeneratedAnchor_Passes()
        {
            var hgss = SoulSilver.Where(m => m.Modality == Modality.Land && m.Sound is null && m.Anchor is not null).ToList();
            var rs = Sapphire.Where(m => m.Anchor is not null).ToList();

            Assert.Equal(71, hgss.Count);
            Assert.Equal(24, rs.Count);
            Assert.All(hgss, m => Assert.Null(BotService.AnchorTileStop(m, m.Anchor!, HgssMaps, Hgss.LandTileKind!(m))));
            Assert.All(rs, m => Assert.Null(BotService.AnchorTileStop(m, m.Anchor!, RsMaps, Rs.LandTileKind!(m))));
        }

        // B1r's note on #519: an RS cave's encounter tiles are kind 3, so HGSS's rule (a cave's floor, kind 0) is not RS's.
        [Fact]
        public void AnchorTileStop_RsCave_IsKind3()
        {
            var meteorFalls = Sapphire.Single(m => m.Id == "6144-land");

            Assert.False(meteorFalls.HasGrass);
            Assert.Null(BotService.AnchorTileStop(meteorFalls, meteorFalls.Anchor!, RsMaps, Rs.LandTileKind!(meteorFalls)));
            Assert.Equal("Meteor Falls 1F 1R - Cave: the anchor (27, 17) is not Cave.",
                BotService.AnchorTileStop(meteorFalls, meteorFalls.Anchor!, RsMaps, Hgss.LandTileKind!(meteorFalls)));
            Assert.Equal(Constant.MAP_Grass, Rs.LandTileKind!(meteorFalls));
        }

        // A-4: a step with no type is hunted with its location's values.
        [Fact]
        public void LocationValues_GeneratedRun()
        {
            Assert.Equal((EncounterType.Run, 4, 0), BotService.LocationValues(Route30, null));
        }

        [Fact]
        public void LocationValues_SetAnchorWins()
        {
            var set = new MilestoneAnchor(new Anchor(34, 474, 294, 0, 1), Direction.Up);

            Assert.Equal((EncounterType.Run, 0, 1), BotService.LocationValues(Route30, set));
        }

        // E-5: a milestone with no location is hunted from its set anchor, Spin when both ranges are 0.
        [Fact]
        public void LocationValues_NoLocation_SetAnchor()
        {
            Assert.Equal((EncounterType.Spin, 0, 0), BotService.LocationValues(null, new MilestoneAnchor(new Anchor(34, 474, 294, 0, 0), Direction.Up)));
            Assert.Equal((EncounterType.Run, 3, 0), BotService.LocationValues(null, new MilestoneAnchor(new Anchor(34, 474, 294, 3, 0), Direction.Up)));
        }

        [Fact]
        public void LocationValues_SpinSpot()
        {
            var spinSpot = Sapphire.Single(m => m.Id == "16-land");

            Assert.Equal((EncounterType.Spin, 0, 0), BotService.LocationValues(spinSpot, null));
        }

        // E-9: a set anchor is not used at a headbutt location.
        [Fact]
        public void LocationValues_Headbutt()
        {
            var headbutt = SoulSilver.Single(m => m.Id == "34-headbutt");

            Assert.Equal((EncounterType.Headbutt, 0, 0), BotService.LocationValues(headbutt, null));
            Assert.Equal((EncounterType.Headbutt, 0, 0), BotService.LocationValues(headbutt, new MilestoneAnchor(new Anchor(34, 1, 2, 3, 0), Direction.Up)));
        }

        [Fact]
        public void LocationValues_NoSpot_Refused()
        {
            var noSpot = SoulSilver.First(m => m.Modality == Modality.Land && m.Anchor is null);

            var ex = Assert.Throws<ArgumentException>(() => BotService.LocationValues(noSpot, null));

            Assert.Equal($"{noSpot.Name}: no hunting spot; choose Run or Spin.", ex.Message);
        }

        // N-5: a sound entry is hunted at its plain entry's spot, with the same fill and refusals.
        [Fact]
        public void SoundEntry_HuntedAsItsPlainEntry()
        {
            var route32 = SoulSilver.Single(m => m.Id == "36-land");
            var sound = SoulSilver.Single(m => m.Id == "36-land-hoennsound");
            var set = new MilestoneAnchor(new Anchor(36, 460, 340, 0, 2), Direction.Up);
            var noSpot = SoulSilver.First(m => m.Sound == SlotCondition.HoennSound && m.Anchor is null);

            Assert.Equal((EncounterType.Run, 3, 0), BotService.LocationValues(sound, null));
            Assert.Equal(BotService.LocationValues(route32, null), BotService.LocationValues(sound, null));
            Assert.Equal(set, MilestoneAnchor.For(set, null, sound, null, []));
            Assert.Null(BotService.NoHuntYet(sound));
            Assert.NotNull(BotService.EncounterTypeRefusal(sound, EncounterType.Headbutt));
            Assert.Null(BotService.AnchorTileStop(sound, sound.Anchor!, HgssMaps, Hgss.LandTileKind!(sound)));
            var ex = Assert.Throws<ArgumentException>(() => BotService.LocationValues(noSpot, null));
            Assert.Equal($"{noSpot.Name}: no hunting spot; choose Run or Spin.", ex.Message);
        }

        [Fact]
        public void EncounterTypeRefusal_HeadbuttAtLand_RunOrSpinAtHeadbutt()
        {
            var headbutt = SoulSilver.Single(m => m.Id == "34-headbutt");

            Assert.Equal("Route 30 - Grass is not hunted with Headbutt.", BotService.EncounterTypeRefusal(Route30, EncounterType.Headbutt));
            Assert.Equal("Route 30 - Headbutt is not hunted with Run.", BotService.EncounterTypeRefusal(headbutt, EncounterType.Run));
            Assert.Equal("Route 30 - Headbutt is not hunted with Spin.", BotService.EncounterTypeRefusal(headbutt, EncounterType.Spin));
            Assert.Null(BotService.EncounterTypeRefusal(Route30, EncounterType.Run));
            Assert.Null(BotService.EncounterTypeRefusal(headbutt, EncounterType.Headbutt));
            // A custom phase has no kind, so any type hunts it.
            Assert.Null(BotService.EncounterTypeRefusal(null, EncounterType.Headbutt));
        }

        private static GameState Captured() => new() { StartMapId = 33, StartX = 10, StartY = 11, StartFacing = Direction.Down, BattleMode = BattleMode.Battle };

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
            var state = new GameState();
            state.State.Push(top);

            Assert.Equal(goesOn, OrchestratorEvent.AnchorWalkGoesOn(state, new Anchor(34, 547, 304, 0, 6), "Route 30 - Grass"));
            Assert.Equal([top], state.State);
        }

        // HGSS's navigator completes in place on no path; a hunt that never reached its anchor parks instead (FR-23).
        [Fact]
        public void AnchorWalkGoesOn_NoPath_ParksInsteadOfComplete()
        {
            var state = new GameState();
            state.State.Push(EventState.Complete);
            var output = new StringWriter();
            var console = Console.Out;
            Console.SetOut(output);
            try
            {
                Assert.False(OrchestratorEvent.AnchorWalkGoesOn(state, new Anchor(34, 547, 304, 0, 6), "Route 30 - Grass"));
            }
            finally
            {
                Console.SetOut(console);
            }

            Assert.Equal([EventState.Waiting], state.State);
            Assert.Contains("Route 30 - Grass: no path to the anchor (547, 304).", output.ToString());
        }

        // FR-21 (#567). Two regular trees: for a trainer ID ending in 0, tree 0 gives the common table and tree 1 the rare one
        // (sRareTreeLUT_2); tree 0's stand is the cheaper.
        private const int CommonSpecies = 1, RareSpecies = 2;
        private const uint OwnersId = 2318286077;
        private const string Handle = "HG-Headbutt";

        private static Milestone TwoTrees() => new([1], Modality.Headbutt, false,
            [new Slot(0, CommonSpecies, 1, 1, 100, SlotCondition.CommonTree), new Slot(1, RareSpecies, 1, 1, 100, SlotCondition.RareTree)],
            [new HeadbuttTree(false, [[0, 0]], new Anchor(1, 0, 1, 0, 0), Direction.Up, 10), new HeadbuttTree(false, [[5, 0]], new Anchor(1, 5, 1, 0, 0), Direction.Down, 20)]);

        [Fact]
        public void For_Headbutt_TheFilesTreeWithItsFacing()
        {
            Assert.Equal(new MilestoneAnchor(new Anchor(1, 0, 1, 0, 0), Direction.Up), MilestoneAnchor.For(null, null, TwoTrees(), 10, [CommonSpecies]));
        }

        // E-9: an anchor set on the milestone before it was attached to a headbutt location is not used there, whatever the ID.
        [Fact]
        public void For_Headbutt_SetAnchorIgnored()
        {
            var set = new MilestoneAnchor(new Anchor(1, 9, 9, 0, 0), Direction.Left);

            Assert.Null(MilestoneAnchor.For(set, null, TwoTrees(), null, []));
            for (uint digit = 0; digit < 10; digit++)
            {
                Assert.Equal(MilestoneAnchor.For(null, null, TwoTrees(), digit, []), MilestoneAnchor.For(set, null, TwoTrees(), digit, []));
            }
        }

        // E-11: the tree chosen for the file is used whatever the trainer ID, with no ID read, and its facing.
        [Fact]
        public void For_Headbutt_ChosenTreeWins_ForEveryTrainerId()
        {
            var chosen = new TreeChoice(Handle, 1);
            var stand = new MilestoneAnchor(new Anchor(1, 5, 1, 0, 0), Direction.Down);

            Assert.Equal(stand, MilestoneAnchor.For(null, chosen, TwoTrees(), null, []));
            for (uint digit = 0; digit < 10; digit++)
            {
                Assert.Equal(stand, MilestoneAnchor.For(null, chosen, TwoTrees(), digit, [RareSpecies]));
            }
        }

        // E-11: tree 1 gives the rare table at ID 10, and only the common species is still wanted; it is used all the same.
        [Fact]
        public void For_Headbutt_ChosenTreeUselessStillUsed()
        {
            Assert.Equal(5, MilestoneAnchor.For(null, new TreeChoice(Handle, 1), TwoTrees(), 10, [CommonSpecies])!.Anchor.X);
        }

        // B10: a stored index whose tree has no stand after a data change, or is past the list's end, is refused at Start.
        [Fact]
        public void For_Headbutt_ChosenTreeNoStand_Refused()
        {
            var trees = TwoTrees();
            var noStand = trees with { Name = "Violet City - Headbutt", Trees = [trees.Trees[0], trees.Trees[1] with { Anchor = null }] };

            Assert.Equal("Violet City - Headbutt: tree 2 chosen for HG-Headbutt has no stand; choose another in the Milestone Editor.",
                Assert.Throws<InvalidOperationException>(() => MilestoneAnchor.For(null, new TreeChoice(Handle, 1), noStand, 10, [])).Message);
            Assert.Equal("Violet City - Headbutt: tree 3 chosen for HG-Headbutt has no stand; choose another in the Milestone Editor.",
                Assert.Throws<InvalidOperationException>(() => MilestoneAnchor.For(null, new TreeChoice(Handle, 2), noStand, 10, [])).Message);
        }

        // No ID, no tree: hunted where the bot stands.
        [Fact]
        public void For_Headbutt_NoTrainerId_Null()
        {
            Assert.Null(MilestoneAnchor.For(null, null, TwoTrees(), null, []));
        }

        [Fact]
        public void For_Headbutt_CaughtTargetChangesTheKind()
        {
            Assert.Equal(0, MilestoneAnchor.For(null, null, TwoTrees(), 10, [CommonSpecies, RareSpecies])!.Anchor.X);
            Assert.Equal(new MilestoneAnchor(new Anchor(1, 5, 1, 0, 0), Direction.Down), MilestoneAnchor.For(null, null, TwoTrees(), 10, [RareSpecies]));
            // A hand-added species no tree has does not choose: alone it leaves the cheapest tree, beside a slot species that one's.
            const int handAdded = 58;
            Assert.Equal(0, MilestoneAnchor.For(null, null, TwoTrees(), 10, [handAdded])!.Anchor.X);
            Assert.Equal(5, MilestoneAnchor.For(null, null, TwoTrees(), 10, [handAdded, RareSpecies])!.Anchor.X);
        }

        [Fact]
        public void For_Land_Unchanged()
        {
            Assert.Equal(new MilestoneAnchor(new Anchor(34, 556, 376, 4, 0), Direction.None), MilestoneAnchor.For(null, null, Route30, OwnersId, [16]));
        }

        // FR-42: a saved milestone with no location (generated null) or a land location reads no trainer ID; only one at a
        // headbutt location does, in a single leg or as one stop of a plan, set anchor or not (E-9), unless a tree is chosen for
        // the file (E-11).
        [Fact]
        public void NeedsTrainerId_OnlyAGeneratedHeadbuttWithNoChosenTree()
        {
            var chosen = new TreeChoice(Handle, 0);

            Assert.True(BotService.NeedsTrainerId([(null, TwoTrees())]));
            Assert.True(BotService.NeedsTrainerId([(null, Route30), (null, null), (null, TwoTrees())]));
            Assert.False(BotService.NeedsTrainerId([(chosen, TwoTrees())]));
            Assert.False(BotService.NeedsTrainerId([(null, null)]));
            Assert.False(BotService.NeedsTrainerId([(null, Route30)]));
        }

        // E-3's refusals after the bot is found, each the exact sentence, in order.
        [Fact]
        public void AnchorRefusal_OtherGame()
        {
            Assert.Equal("Bot #2 plays RS; Route 30 is a HGSS milestone.",
                BotService.AnchorRefusal(2, GameFlavor.RS, Rs.Capabilities, GameFlavor.HGSS, "Route 30", Modality.Headbutt, EncounterType.Run, 0, 0));
        }

        [Fact]
        public void AnchorRefusal_Headbutt()
        {
            Assert.Equal("Azalea is at a headbutt location; pick a tree instead.",
                BotService.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities with { HasOverworldNavigation = false }, GameFlavor.HGSS, "Azalea", Modality.Headbutt, EncounterType.Spin, 0, 0));
        }

        [Fact]
        public void AnchorRefusal_CannotWalk()
        {
            Assert.Equal("HGSS cannot walk to an anchor.",
                BotService.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities with { HasOverworldNavigation = false }, GameFlavor.HGSS, "m", Modality.Land, EncounterType.Run, -1, 0));
        }

        [Fact]
        public void AnchorRefusal_RunWithNoRange()
        {
            Assert.Equal("A x or y range must be supplied for Run Encounter Event",
                BotService.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities, GameFlavor.HGSS, "m", null, EncounterType.Run, 0, 0));
        }

        [Fact]
        public void AnchorRefusal_NegativeOrBothRanges()
        {
            Assert.Equal("X and Y range must be non-negative values",
                BotService.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities, GameFlavor.HGSS, "m", Modality.Land, EncounterType.Run, -1, 2));
            Assert.Equal("Only x or y range must be supplied, not both.",
                BotService.AnchorRefusal(0, GameFlavor.RS, Rs.Capabilities, GameFlavor.RS, "m", Modality.Land, EncounterType.Run, 1, 2));
        }

        // Spin stores ranges 0 and 0, so its ranges are not checked.
        [Fact]
        public void AnchorRefusal_SpinOrOneRange_Null()
        {
            Assert.Null(BotService.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities, GameFlavor.HGSS, "m", Modality.Land, EncounterType.Spin, -1, 2));
            Assert.Null(BotService.AnchorRefusal(0, GameFlavor.HGSS, Hgss.Capabilities, GameFlavor.HGSS, "m", null, EncounterType.Run, 3, 0));
            Assert.Null(BotService.AnchorRefusal(0, GameFlavor.RS, Rs.Capabilities, GameFlavor.RS, "m", Modality.Land, EncounterType.Run, 0, 1));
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

            uint? id = await BotService.ReadTrainerIdAsync(memory, Table, CancellationToken.None);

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

            Assert.Null(await BotService.ReadTrainerIdAsync(memory, Table, CancellationToken.None));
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
            Assert.Equal((true, (string?)null), BotService.CrossCheckTrainerId(OwnersId, Party(12345u << 16 | 999, OwnersId)));
        }

        // A wrong high half: the party's own Pokémon has the visible ID but another full ID.
        [Fact]
        public void CrossCheckTrainerId_FullIdDiffers_RefusesNamingBoth()
        {
            uint party = 1u << 16 | 15613;

            Assert.Equal((true, "The trainer ID read as 2318286077, but a party Pokémon with the visible ID 15613 has the full ID 81149; "
                + "no headbutt tree can be chosen until the read is fixed."), BotService.CrossCheckTrainerId(OwnersId, Party(OwnersId, party)));
        }

        // Only traded Pokémon (another visible ID): nothing to compare, so Start goes on and logs it.
        [Fact]
        public void CrossCheckTrainerId_NoOwnPokemon_NotCompared()
        {
            Assert.Equal((false, (string?)null), BotService.CrossCheckTrainerId(OwnersId, Party(35374u << 16 | 15614, 7)));
        }
    }
}
