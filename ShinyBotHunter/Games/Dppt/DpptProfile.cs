using Microsoft.Extensions.Options;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Games.Dppt
{
    public static class DpptProfile
    {
        private const string DpDataDirectory = ".\\data\\DP";
        private const string PtDataDirectory = ".\\data\\Pt";
        private static readonly TimeSpan JournalConfirm = TimeSpan.FromSeconds(1);

        public static GameProfile CreateDp(PokemonMetadataService metadata)
        {
            var (maps, graph, pathfinding) = LoadMaps(GameFlavor.DP, DpptPointerService.Dp, DpDataDirectory);
            return CreateDp(metadata, maps, graph, pathfinding, MilestoneFile.Load(DpDataDirectory));
        }

        internal static GameProfile CreateDp(PokemonMetadataService metadata, MapService maps, GraphService? graph = null, PathfindingService? pathfinding = null,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones = null)
            => Create(GameFlavor.DP, DpptPointerService.Dp, 5, metadata, milestones ?? MilestoneFile.LoadStatic(DpDataDirectory, [RomVersion.Diamond, RomVersion.Pearl]), maps, graph, pathfinding);

        public static GameProfile CreatePt(PokemonMetadataService metadata)
        {
            var (maps, graph, pathfinding) = LoadMaps(GameFlavor.Pt, DpptPointerService.Pt, PtDataDirectory);
            return CreatePt(metadata, maps, graph, pathfinding, MilestoneFile.Load(PtDataDirectory));
        }

        internal static GameProfile CreatePt(PokemonMetadataService metadata, MapService maps, GraphService? graph = null, PathfindingService? pathfinding = null,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones = null)
            => Create(GameFlavor.Pt, DpptPointerService.Pt, 1, metadata, milestones ?? MilestoneFile.LoadStatic(PtDataDirectory, [RomVersion.Platinum]), maps, graph, pathfinding);

        private static (MapService Maps, GraphService Graph, PathfindingService Pathfinding) LoadMaps(GameFlavor flavor, DpptPointerService table, string directory)
        {
            MapService maps = new(directory, withEvents: true);
            GraphService graph = new(directory, withMapsWithoutNodes: true);
            return (maps, graph, new PathfindingService(maps, graph, table.RunWatchX, table.RunWatchY, table.Anchor, table.MapAndTileOffset,
                ":" + MacroRegistry.Instance.GetMacro(flavor, "RunHold")));
        }

        private static GameProfile Create(GameFlavor flavor, DpptPointerService table, int testedRevision, PokemonMetadataService metadata,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones, MapService maps, GraphService? graph, PathfindingService? pathfinding)
        {
            return new(
                flavor,
                new GameCapabilities(
                    HasOverworldNavigation: true,
                    HasWildEncounters: true,
                    HasTraining: false,
                    HasEggs: false,
                    CanReadBoxes: true,
                    HasSoftResetStarterHunt: true,
                    HasShinyStarterHunt: false,
                    HasWishmakerJirachi: false),
                revisions: [testedRevision],
                (_, revision) => revision == testedRevision
                    ? table
                    : throw new NotSupportedException($"{flavor} revision {revision}: no address table. Hunts run on revision {testedRevision}."),
                new Gen4PokemonParser(metadata),
                battleParser: null,
                createOverworldReader: (memory, table) => new DpptOverworldReader(memory, (DpptPointerService)table),
                maps,
                graph,
                pathfinding,
                createStateReader: (memory, table) => new DpptStateReader(memory, (DpptPointerService)table),
                createBattleEvent: provider => new DpptBattleEvent(provider.GetRequiredService<PokemonPersistenceService>(), provider.GetRequiredService<ShinyAlertService>(), metadata,
                    battle => provider.GetRequiredService<SmogonDamageService>().PickBestMove(battle, 4),
                    (learner, move) => provider.GetRequiredService<DiscordBotService>().SendNewMoveDecisionAndWaitAsync(learner, move),
                    table, provider.GetRequiredService<ILogger<DpptBattleEvent>>()),
                saveGame: (provider, bot) => DpptStarterHuntSteps.SaveAfterCatchAsync(bot, table,
                    GameContext.SaveRamFile(provider.GetRequiredService<IOptions<ApplicationSettings>>().Value.BizHawkBaseDirectory, ConsoleType.DS, bot.GameFileName),
                    provider.GetRequiredService<ILogger<DpptStarterHuntSteps>>(), CancellationToken.None),
                createNavigatorEvent: provider => new DpptNavigatorEvent(provider.GetRequiredService<ShinyAlertService>().NotifyStopAsync, table,
                    provider.GetRequiredService<ILogger<DpptNavigatorEvent>>()),
                trainingRefusal: _ => flavor == GameFlavor.Pt ? "Platinum has no training yet." : "Diamond and Pearl have no training yet.",
                isPickupMember: _ => false,
                milestones: milestones,
                landTileKind: milestone => milestone.HasGrass ? Constant.MAP_Grass : Constant.MAP_CaveFloor,
                createStarterHuntSteps: (provider, bot, entry, config) => new DpptStarterHuntSteps(bot, table, entry, config,
                    provider.GetRequiredService<ILogger<DpptStarterHuntSteps>>(), provider.GetRequiredService<ILogger<DpptNewGame>>()),
                rates: Gen4Rates.Compute,
                rateInputs: async (bot, ct) =>
                {
                    ChainBlockResult[] read = await bot.ReadChainBlocksAsync([new(table.ClockHour, [], 4), new(table.Anchor, [table.RepelSteps], 1)], ct: ct);
                    return (null, BitConverter.ToInt32(read[0].Bytes, 0), read[1].Status == ChainBlockStatus.Ok ? read[1].Bytes[0] : null);
                },
                isTrainerChallenge: s => DpptFieldScript.IsTrainerChallenge(s, table),
                isRepelMessage: DpptFieldScript.IsPoisonMessage,
                closeRepelMessage: async (bot, at, stale, _, logger, ct) =>
                {
                    if (!DpptFieldScript.IsPoisonMessage(at))
                    {
                        return (false, null);
                    }
                    await DpptFieldScript.PressThroughAsync(bot, table, "the poison message", stale, logger, ct);
                    return (true, null);
                })
            {
                TellsSeekStops = true,
                CloseJournal = (bot, logger, ct) => CloseJournalAsync(bot, JournalConfirm, logger, ct),
            };
        }

        internal static async Task CloseJournalAsync(IBot bot, TimeSpan confirm, ILogger logger, CancellationToken ct)
        {
            // State 1 takes input and START takes it to 4: seen on Diamond and Pearl (docs/research/dp-wild-hunt.md,
            // "The journal on Continue"); Platinum's is from the source.
            static bool JournalOpen(GameSnapshot s) => s is { Screen: GameScreen.OtherApp, AppState: 1 };

            GameSnapshot loaded = await GameStateWait.UntilAsync(bot.State, "the free field or the journal",
                s => s.Screen == GameScreen.FieldFree || JournalOpen(s), TimeSpan.FromSeconds(10), logger, ct);
            if (!JournalOpen(loaded))
            {
                return;
            }
            (_, int presses) = await GameStateWait.PressUntilAsync(bot, bot.State, "H.Start.4", "the journal to close",
                s => !JournalOpen(s), confirm, attempts: 2, ct, dropped: JournalOpen);
            logger.Log(presses == 1 ? LogLevel.Information : LogLevel.Warning, "[DpptLaunch] the journal closed (STARTs sent: {Presses})", presses);
        }
    }
}
