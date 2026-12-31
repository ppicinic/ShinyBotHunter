using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PKHeX.Core;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using System.Text.Json;

namespace ShinyBotHunter.Tests
{
    [Collection("macro-registry")]
    public class DpptProfileTests
    {
        private static readonly PokemonMetadataService Metadata = new(null!);
        private static readonly MapService NoMaps = new(new Dictionary<int, Map>());
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Generated = MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "DP"));
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> GeneratedPlatinum = MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "Pt"));

        public DpptProfileTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private static GameProfile Dp(PokemonMetadataService metadata) => DpptProfile.CreateDp(metadata, NoMaps, milestones: Generated);

        private static GameProfile Pt(PokemonMetadataService metadata) => DpptProfile.CreatePt(metadata, NoMaps, milestones: GeneratedPlatinum);

        [Fact]
        public void Addresses_TestedRevision_ReturnsTheTable()
        {
            Assert.Same(DpptPointerService.Dp, Dp(Metadata).Addresses(null, 5));
            Assert.Same(DpptPointerService.Pt, Pt(Metadata).Addresses(null, 1));
        }

        [Fact]
        public void Addresses_OtherRevision_ThrowsNamingFlavorAndRevision()
        {
            var dp = Assert.Throws<NotSupportedException>(() => Dp(Metadata).Addresses(null, 4));
            var pt = Assert.Throws<NotSupportedException>(() => Pt(Metadata).Addresses(null, 0));

            Assert.Contains("DP revision 4", dp.Message);
            Assert.Contains("Pt revision 0", pt.Message);
        }

        [Fact]
        public void Profiles_DeclareTheStarterHuntAndTheBoxRead_WithTheGen4Parser()
        {
            var shared = new GameCapabilities(
                HasOverworldNavigation: true,
                HasWildEncounters: true,
                HasTraining: false,
                HasEggs: false,
                CanReadBoxes: true,
                HasSoftResetStarterHunt: true,
                HasShinyStarterHunt: false,
                HasWishmakerJirachi: false);

            GameProfile dp = Dp(Metadata);
            GameProfile pt = Pt(Metadata);

            Assert.Equal(GameFlavor.DP, dp.Flavor);
            Assert.Equal(GameFlavor.Pt, pt.Flavor);
            Assert.Equal(shared, dp.Capabilities);
            Assert.Equal(shared, pt.Capabilities);
            Assert.IsType<Gen4PokemonParser>(dp.Parser);
            Assert.IsType<Gen4PokemonParser>(pt.Parser);
        }

        [Fact]
        public void Profiles_HaveTheWildPartsAndTheMaps()
        {
            GameProfile dp = Dp(Metadata);
            GameProfile pt = Pt(Metadata);
            var alerts = new ShinyAlertService(null!, Options.Create(new ApplicationSettings()), NullLogger<ShinyAlertService>.Instance);
            var provider = new ServiceCollection().AddLogging().AddSingleton(new PokemonPersistenceService(null!, null!, null!)).AddSingleton(alerts).BuildServiceProvider();

            foreach (var (profile, table) in new[] { (dp, DpptPointerService.Dp), (pt, DpptPointerService.Pt) })
            {
                Assert.IsType<DpptOverworldReader>(profile.CreateOverworldReader!(new FakeMemoryClient(), table));
                Assert.IsType<DpptBattleEvent>(profile.CreateBattleEvent!(provider));
                Assert.IsType<DpptNavigatorEvent>(profile.CreateNavigatorEvent!(provider));
                Assert.Same(NoMaps, profile.Maps);
                Assert.NotNull(profile.SaveGame);
                Assert.NotNull(profile.Rates);
                Assert.True(profile.TellsSeekStops);
                Assert.False(profile.IsPickupMember!(new PokemonData()));
                Assert.All(new object?[] { profile.SeekLockHandOff, profile.WildStartRefusal, profile.CreatePickupVisit }, Assert.Null);
            }
            Assert.Equal("Diamond and Pearl have no training yet.", dp.TrainingRefusal!(DpptPointerService.Dp));
            Assert.Equal("Platinum has no training yet.", pt.TrainingRefusal!(DpptPointerService.Pt));
            Assert.Equal(Constant.MAP_Grass, dp.LandTileKind!(dp.Milestones![RomVersion.Diamond].Single(m => m.Id == "342-land")));
            Assert.Equal(Constant.MAP_CaveFloor, dp.LandTileKind(dp.Milestones[RomVersion.Diamond].Single(m => m.Id == "198-land")));
            Assert.Equal(Constant.MAP_Grass, pt.LandTileKind!(pt.Milestones![RomVersion.Platinum].Single(m => m.Id == "342-land")));
            Assert.Equal(Constant.MAP_CaveFloor, pt.LandTileKind(pt.Milestones[RomVersion.Platinum].Single(m => m.Id == "198-land")));
        }

        [Theory]
        [InlineData("DP")]
        [InlineData("Pt")]
        public async Task FinishedHunt_WalksHomeFirst(string flavor)
        {
            GameProfile profile = flavor == "DP" ? Dp(Metadata) : Pt(Metadata);
            GameState state = new() { Bot = new FakeBot(Task.CompletedTask, profile), Profile = profile };
            state.State.Push(EventState.DecideOverworldAction);

            await OrchestratorEvent.FinishAsync(state);

            Assert.Equal([EventState.ReturnToStart], state.State);
            Assert.True(state.CompleteAfterReturn);
        }

        [Theory]
        [InlineData("DP")]
        [InlineData("Pt")]
        public void AnchorSetHere_IsNotRefused(string flavor)
        {
            GameProfile profile = flavor == "DP" ? Dp(Metadata) : Pt(Metadata);

            Assert.Null(WildStart.AnchorRefusal(0, profile.Flavor, profile.Capabilities, profile.Flavor, "Route 201", null, EncounterType.Run, 3, 0));
        }

        [Theory]
        [InlineData("DP", 0x021C4828u, 0x02106FACu, 0x145F4)]
        [InlineData("Pt", 0x021BF5E8u, 0x02101D2Cu, 0x15067)]
        public async Task RateInputs_ReadTheHourAndTheRepel(string flavor, uint hour, uint anchor, int repelSteps)
        {
            GameProfile profile = flavor == "DP" ? Dp(Metadata) : Pt(Metadata);
            List<IReadOnlyList<ChainBlockRequest>> requests = [];
            var bot = new FakeBot(Task.CompletedTask, profile)
            {
                ChainBlocks = blocks =>
                {
                    requests.Add(blocks);
                    return [new(ChainBlockStatus.Ok, 0, BitConverter.GetBytes(20)), new(ChainBlockStatus.Ok, 1, [100])];
                },
            };

            Assert.Equal((null, 20, 100), await profile.RateInputs!(bot, CancellationToken.None));

            IReadOnlyList<ChainBlockRequest> request = Assert.Single(requests);
            Assert.Equal([(hour, 4), (anchor, 1)], request.Select(b => (b.Anchor, b.Length)));
            Assert.Empty(request[0].Hops);
            Assert.Equal([repelSteps], request[1].Hops);
        }

        [Fact]
        public async Task Dp_RateInputs_RepelPointerNull_NoRepel()
        {
            GameProfile dp = Dp(Metadata);
            var bot = new FakeBot(Task.CompletedTask, dp)
            {
                ChainBlocks = _ => [new(ChainBlockStatus.Ok, 0, BitConverter.GetBytes(4)), new(ChainBlockStatus.NullPointer, 0, [])],
            };

            Assert.Equal((null, 4, null), await dp.RateInputs!(bot, CancellationToken.None));
        }

        private const int Zubat = 41, Geodude = 74, Onix = 95, Starly = 396, Bidoof = 399, Kricketot = 401, Shinx = 403, Budew = 406;

        private static (IReadOnlyDictionary<int, (double Share, string? Reason)> Species, double Survive) DiamondShares(
            string id, int hour, int? repelLevel = null, Ability lead = Ability.None, int leadLevel = 20)
        {
            GameProfile dp = Dp(Metadata);
            RateInputs seen = new(null, hour, repelLevel is null ? 0 : 100, repelLevel, (byte)lead, leadLevel, false);
            return MilestoneRows.Shares(dp.Milestones![RomVersion.Diamond].Single(m => m.Id == id), dp.Rates, (seen, true))!.Value;
        }

        private static void AssertShares((int Species, double Share)[] expected, IReadOnlyDictionary<int, (double Share, string? Reason)> actual)
            => Assert.All(expected, e => Assert.Equal(e.Share, actual[e.Species].Share, 6));

        [Fact]
        public void Dp_Route204South_FollowsTheClock()
        {
            var day = DiamondShares("345-land", hour: 10).Species;
            var night = DiamondShares("345-land", hour: 20).Species;

            AssertShares([(Starly, 0.35), (Bidoof, 0.25), (Budew, 0.25), (Shinx, 0.15)], day);
            Assert.Equal((0.0, "night only"), day[Zubat]);
            Assert.Equal((0.0, "morning and night only"), day[Kricketot]);
            AssertShares([(Starly, 0.25), (Bidoof, 0.25), (Budew, 0.15), (Shinx, 0.15), (Zubat, 0.10), (Kricketot, 0.10)], night);
        }

        [Fact]
        public void Dp_Route204South_RepelTrick()
        {
            var (species, survive) = DiamondShares("345-land", hour: 20, repelLevel: 5);

            AssertShares([(Starly, 0.25), (Bidoof, 0.25), (Budew, 0.25), (Shinx, 0.25)], species);
            Assert.Equal((0.0, "blocked by Repel"), species[Zubat]);
            Assert.Equal((0.0, "blocked by Repel"), species[Kricketot]);
            Assert.Equal(0.20, survive, 6);
        }

        [Fact]
        public void Dp_Route204South_KeenEye()
        {
            var (species, survive) = DiamondShares("345-land", hour: 10, lead: Ability.KeenEye, leadLevel: 9);

            AssertShares([(Starly, 1 / 3.0), (Bidoof, 0.25), (Budew, 0.25), (Shinx, 1 / 6.0)], species);
            Assert.Equal(0.60, survive, 6);
        }

        [Fact]
        public void Dp_OreburghMine_SumsASpeciesSlots()
        {
            AssertShares([(Geodude, 0.70), (Zubat, 0.20), (Onix, 0.10)], DiamondShares("198-land", hour: 10).Species);
            AssertShares([(Geodude, 28 / 58.0), (Zubat, 20 / 58.0), (Onix, 10 / 58.0)], DiamondShares("198-land", hour: 10, repelLevel: 7).Species);
        }

        [Fact]
        public void Pt_Route201_SharesFollowTheClockAndTheRepel()
        {
            GameProfile pt = Pt(Metadata);
            var route = pt.Milestones![RomVersion.Platinum].Single(m => m.Id == "342-land");
            IReadOnlyDictionary<int, (double Share, string? Reason)> Species(int hour, int? repelLevel = null)
                => MilestoneRows.Shares(route, pt.Rates, (new RateInputs(null, hour, repelLevel is null ? 0 : 100, repelLevel, (byte)Ability.None, 20, false), true))!.Value.Species;

            AssertShares([(Starly, 0.40), (Bidoof, 0.50), (Kricketot, 0.10)], Species(hour: 20));
            AssertShares([(Starly, 0.50), (Bidoof, 0.50), (Kricketot, 0)], Species(hour: 10));
            AssertShares([(Starly, 0.30), (Bidoof, 0.50), (Kricketot, 0.20)], Species(hour: 20, repelLevel: 3));
        }

        [Fact]
        public void Profiles_KnowPoisonAndTheirOwnTrainerScript()
        {
            GameSnapshot poison = new(GameScreen.FieldTask, null, 2003, null, null);
            GameSnapshot dpTrainer = poison with { Script = 3850 };
            GameSnapshot ptTrainer = poison with { Script = 3928 };

            Assert.All([Dp(Metadata), Pt(Metadata)], profile =>
            {
                Assert.True(profile.IsRepelMessage!(poison));
                Assert.False(profile.IsRepelMessage(poison with { Script = 1 }));
            });
            Assert.True(Dp(Metadata).IsTrainerChallenge!(dpTrainer));
            Assert.False(Dp(Metadata).IsTrainerChallenge!(ptTrainer));
            Assert.True(Pt(Metadata).IsTrainerChallenge!(ptTrainer));
            Assert.False(Pt(Metadata).IsTrainerChallenge!(dpTrainer));
        }

        [Fact]
        public async Task Dp_RepelClose_SaysNothing()
        {
            GameProfile dp = Dp(Metadata);
            var bot = new FakeBot(Task.CompletedTask, dp);

            Assert.Equal((false, null), await dp.CloseRepelMessage!(bot, default, TimeSpan.Zero, TimeSpan.Zero, NullLogger.Instance, CancellationToken.None));
        }

        [Theory]
        [InlineData("DP")]
        [InlineData("Pt")]
        public async Task SaveGame_ReadsTheCopysFileInTheBizHawkFolder(string flavor)
        {
            string bizHawk = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var provider = new ServiceCollection().AddLogging().AddSingleton(Options.Create(new ApplicationSettings { BizHawkBaseDirectory = bizHawk })).BuildServiceProvider();
            List<string> pressed = [];
            GameProfile profile = flavor == "DP" ? Dp(Metadata) : Pt(Metadata);
            var bot = new FakeBot(Task.CompletedTask, profile) { Pressed = pressed.Add, State = new FreeField() };

            string? stop = await profile.SaveGame!(provider, bot);

            Assert.Contains(Path.Combine(bizHawk, "NDS", "SaveRAM", "fake.nds.SaveRAM"), stop);
            Assert.Empty(pressed);
        }

        private sealed class FreeField : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(new GameSnapshot(GameScreen.FieldFree, null, null, null, null));
        }

        private static readonly GameSnapshot JournalOpen = new(GameScreen.OtherApp, null, null, null, null, AppState: 1);
        private static readonly GameSnapshot JournalClosing = JournalOpen with { AppState = 4 };
        private static readonly GameSnapshot Fading = new(GameScreen.Transitioning, null, null, null, null);
        private static readonly GameSnapshot Field = new(GameScreen.FieldFree, null, null, null, null);
        private static readonly TimeSpan ShortConfirm = TimeSpan.FromMilliseconds(50);

        private sealed class JournalGame(int startsToClose, params GameSnapshot[] afterwards) : IGameStateReader
        {
            private int starts;
            private int readsAfterwards;
            private GameSnapshot last;

            public List<string> Sent { get; } = [];
            public List<int?> StateAtEachStart { get; } = [];

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                last = starts < startsToClose ? JournalOpen : afterwards[Math.Min(readsAfterwards++, afterwards.Length - 1)];
                return Task.FromResult(last);
            }

            public void Press(string macro)
            {
                Sent.Add(macro);
                if (macro == "H.Start.4")
                {
                    starts++;
                    StateAtEachStart.Add(last.AppState);
                }
            }
        }

        private static FakeBot JournalBot(JournalGame game) => new(Task.CompletedTask, Dp(Metadata)) { State = game, Pressed = game.Press };

        private static async Task<Dictionary<int, EmulatorState>> LaunchAndContinueAsync(string flavor, JournalGame game)
        {
            var settings = Options.Create(new ApplicationSettings { MaxEmulators = new() { ["DS"] = 1 } });
            TaskCompletionSource launch = new();
            FakeBotFactory factory = new(settings, launch.Task, flavor == "DP" ? Dp(Metadata) : Pt(Metadata));
            BotService service = new(settings, factory, null!, null!, null!, null!, NullLogger<BotService>.Instance, NullLogger<BotEventRunner>.Instance);

            var launching = service.ExecuteNewBotOrSpecialEvent(new NewEventArguments { EventName = "Launch Bot + Continue", GameName = "fake.nds" });
            FakeBot bot = Assert.Single(factory.Bots);
            bot.State = game;
            bot.Pressed = game.Press;
            launch.SetResult();
            return await launching;
        }

        private const GameFlavor FakeFactoryFlavor = GameFlavor.HGSS;

        private static string ContinueGame => MacroRegistry.Instance.GetMacro(FakeFactoryFlavor, "ContinueGame");

        [Theory]
        [InlineData("DP")]
        [InlineData("Pt")]
        public async Task LaunchAndContinue_JournalOpen_SendsOneStart(string flavor)
        {
            JournalGame game = new(startsToClose: 1, JournalClosing, Fading, Field);

            var bots = await LaunchAndContinueAsync(flavor, game);

            Assert.Equal([ContinueGame, "H.Start.4"], game.Sent);
            Assert.Equal([1], game.StateAtEachStart);
            Assert.Equal([0], bots.Keys);
        }

        [Theory]
        [InlineData("DP")]
        [InlineData("Pt")]
        public async Task LaunchAndContinue_NoJournal_SendsNothingAfterContinue(string flavor)
        {
            JournalGame game = new(startsToClose: 0, Field);

            await LaunchAndContinueAsync(flavor, game);

            Assert.Equal([ContinueGame], game.Sent);
        }

        [Fact]
        public async Task CloseJournal_DroppedStart_IsSentAgainWhileTheStateReadsOne()
        {
            JournalGame game = new(startsToClose: 2, JournalClosing, Fading, Field);
            RecordingLogger<DpptProfileTests> logger = new();

            await DpptProfile.CloseJournalAsync(JournalBot(game), ShortConfirm, logger, CancellationToken.None);

            Assert.Equal(["H.Start.4", "H.Start.4"], game.Sent);
            Assert.Equal([1, 1], game.StateAtEachStart);
            Assert.Contains("STARTs sent: 2", Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning).Message);
        }

        [Fact]
        public async Task CloseJournal_StateLeftOne_SendsNoSecondStart()
        {
            JournalGame game = new(startsToClose: 1, [.. Enumerable.Repeat(JournalClosing, 6), Field]);
            FakeBot bot = JournalBot(game);
            RecordingLogger<DpptProfileTests> logger = new();

            await DpptProfile.CloseJournalAsync(bot, ShortConfirm, logger, CancellationToken.None);
            await Overworld.WaitForReadyAsync(bot.State, logger, CancellationToken.None);

            Assert.Equal(["H.Start.4"], game.Sent);
            Assert.DoesNotContain(logger.Entries, e => e.Level == LogLevel.Warning);
        }

        [Fact]
        public async Task CloseJournal_StateNeverLeavesOne_TimesOutNamingIt()
        {
            JournalGame game = new(startsToClose: int.MaxValue);

            var error = await Assert.ThrowsAsync<GameStateTimeoutException>(
                () => DpptProfile.CloseJournalAsync(JournalBot(game), ShortConfirm, NullLogger.Instance, CancellationToken.None));

            Assert.Contains("the journal to close", error.Message);
            Assert.Contains("AppState = 1", error.Message);
            Assert.Equal(["H.Start.4", "H.Start.4"], game.Sent);
        }

        [Fact]
        public void Profiles_HaveStarterHuntSteps()
        {
            var entry = new StarterHuntEntry("copy", "Turtwig", "copy", false, "phase", "Spike", "Boy", "Barry");
            foreach (GameProfile profile in new[] { Dp(Metadata), Pt(Metadata) })
            {
                Assert.IsType<DpptStarterHuntSteps>(profile.CreateStarterHuntSteps!(new ServiceCollection().AddLogging().BuildServiceProvider(), new FakeBot(Task.CompletedTask, profile), entry, new StarterHuntConfig()));
            }
        }

        [Fact]
        public void Profiles_ExposeTheStaticEntriesAsMilestones()
        {
            GameProfile dp = Dp(Metadata);
            GameProfile pt = Pt(Metadata);

            Assert.Equal([RomVersion.Diamond, RomVersion.Pearl], dp.Milestones!.Keys.Order());
            Assert.Equal([RomVersion.Platinum], pt.Milestones!.Keys);
            Assert.All(dp.Milestones.Values, m => Assert.Equal(
                ["Lake Verity - Turtwig", "Lake Verity - Chimchar", "Lake Verity - Piplup"], m.Where(x => x.Modality == Modality.Static).Select(x => x.Name)));
            Assert.All(dp.Milestones.Values, m => Assert.Contains(m, x => x.Id == "342-land"));
            Assert.Equal(["Route 201 - Turtwig", "Route 201 - Chimchar", "Route 201 - Piplup"], pt.Milestones[RomVersion.Platinum].Where(x => x.Modality == Modality.Static).Select(x => x.Name));
            Assert.Contains(pt.Milestones[RomVersion.Platinum], x => x.Id == "342-land");

            var metadata = new PokemonMetadataService(null!);
            metadata.Seed(new PokemonMetadata { Id = 390, PokemonName = "Chimchar", PokeApiName = "chimchar", HasFemaleForm = false });
            var row = Assert.Single(PhaseInfoService.Seed(dp.Milestones, "334-static-390", [RomVersion.Diamond, RomVersion.Pearl], GoalPreset.None, metadata));

            Assert.Equal(390, row.Entry.Species);
            Assert.Null(row.Version);
        }

        [Theory]
        [InlineData("DP", "dp-party-slot1.bin", 0xB9D06DB8u)]
        [InlineData("Pt", "pt-party-slot1.bin", 0x1E87716Cu)]
        public void PartyBlock_ParsesToTheSpeciesAndPersonalityReadAtCapture(string flavor, string file, uint pid)
        {
            // Party slot 1 as read from memory with Turtwig out in the first battle (research doc, "Sweeps and replays
            // for the macros (T5)").
            var metadata = new PokemonMetadataService(null!);
            metadata.Seed(new PokemonMetadata { Id = 387, PokemonName = "Turtwig", PokeApiName = "turtwig" });
            GameProfile profile = flavor == "DP" ? Dp(metadata) : Pt(metadata);
            byte[] raw = File.ReadAllBytes(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", file));

            var parsed = profile.Parser.Parse(raw);

            Assert.NotNull(parsed);
            Assert.False(parsed.IsCorrupt);
            Assert.Equal(387, parsed.Species);
            Assert.Equal(pid, parsed.PID);
        }

        [Theory]
        [InlineData("DP", "dp-party-slot1.bin", 0xB9D06DB8u, 0x02106FACu, 0x19318u)]
        [InlineData("Pt", "pt-party-slot1.bin", 0x1E87716Cu, 0x02101D2Cu, 0x19F24u)]
        public async Task BoxRead_FindsAPokemonInTheLastSlotOfTheLastBox(string flavor, string file, uint pid, uint anchor, uint storage)
        {
            const uint SaveBase = 0x02271000;
            const int BoxPokemonSize = 136;
            var metadata = new PokemonMetadataService(null!);
            metadata.Seed(new PokemonMetadata { Id = 387, PokemonName = "Turtwig", PokeApiName = "turtwig" });
            GameProfile profile = flavor == "DP" ? Dp(metadata) : Pt(metadata);
            byte[] boxed = File.ReadAllBytes(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", file))[..BoxPokemonSize];
            FakeMemoryClient memory = new(partySize: 0);
            memory.Place(anchor, BitConverter.GetBytes(SaveBase));
            memory.Place(SaveBase + storage + 539 * BoxPokemonSize, boxed);

            PokemonState state = await new PokemonStateReader().GetPokemonState(memory, profile, profile.Addresses(null, flavor == "DP" ? 5 : 1));

            Assert.Equal(18, state.BoxPokemon.Length);
            Assert.All(state.BoxPokemon, box => Assert.Equal(30, box.Length));
            Assert.Equal(pid, state.BoxPokemon[17][29]?.PID);
            Assert.Single(state.BoxPokemon.SelectMany(box => box), p => p is not null);
            Assert.Equal([(SaveBase + storage, 73440)], memory.ByteReads);
        }

        [Theory]
        [InlineData("DP", "Turtwig")]
        [InlineData("DP", "Chimchar")]
        [InlineData("DP", "Piplup")]
        [InlineData("Pt", "Turtwig")]
        [InlineData("Pt", "Chimchar")]
        [InlineData("Pt", "Piplup")]
        public void ShippedMilestones_NameTheirEntrysSpecies_AndResolveToIt(string flavor, string file)
        {
            var metadata = new PokemonMetadataService(null!);
            for (ushort id = 1; id <= 493; id++)
            {
                string name = SpeciesName.GetSpeciesName(id, (int)LanguageID.English);
                metadata.Seed(new PokemonMetadata { Id = id, PokemonName = name, PokeApiName = name.ToLowerInvariant() });
            }
            var phase = JsonSerializer.Deserialize<PhaseInfo>(File.ReadAllText(Path.Combine(RepoPaths.AppProject, "Phases", flavor, file + ".json")))!;
            PhaseInfoService.Normalize(phase, metadata);
            GameProfile profile = flavor == "DP" ? Dp(Metadata) : Pt(Metadata);

            Assert.Equal(flavor, phase.GameName);
            var row = Assert.Single(phase.Pokemon);
            Assert.Equal(1, row.Amount);
            foreach (var version in profile.Milestones!.Keys)
            {
                var milestone = MilestoneRows.FindMilestone(profile.Milestones, version, phase.Location);

                Assert.NotNull(milestone);
                Assert.Equal(phase.Name, milestone.Static!.Name);
                Assert.Equal(row.SpeciesId, milestone.Static.Species);
            }
        }
    }
}
