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

        public static GameProfile CreateDp(PokemonMetadataService metadata)
        {
            DpptPointerService table = DpptPointerService.Dp;
            MapService maps = new(DpDataDirectory, withEvents: true);
            GraphService graph = new(DpDataDirectory, withMapsWithoutNodes: true);
            return CreateDp(metadata, maps, graph, new PathfindingService(maps, graph, table.RunWatchX, table.RunWatchY, table.Anchor, table.MapAndTileOffset,
                ":" + MacroRegistry.Instance.GetMacro(GameFlavor.DP, "RunHold")), MilestoneFile.Load(DpDataDirectory));
        }

        internal static GameProfile CreateDp(PokemonMetadataService metadata, MapService maps, GraphService? graph = null, PathfindingService? pathfinding = null,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones = null)
            => Create(GameFlavor.DP, DpptPointerService.Dp, 5, metadata, milestones ?? MilestoneFile.LoadStatic(DpDataDirectory, [RomVersion.Diamond, RomVersion.Pearl]), maps, graph, pathfinding);

        public static GameProfile CreatePt(PokemonMetadataService metadata) => Create(GameFlavor.Pt, DpptPointerService.Pt, 1, metadata,
            MilestoneFile.LoadStatic(".\\data\\Pt", [RomVersion.Platinum]));

        private static GameProfile Create(GameFlavor flavor, DpptPointerService table, int testedRevision, PokemonMetadataService metadata,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones, MapService? maps = null, GraphService? graph = null, PathfindingService? pathfinding = null)
        {
            bool wild = flavor == GameFlavor.DP;
            return new(
                flavor,
                new GameCapabilities(
                    HasOverworldNavigation: wild,
                    HasWildEncounters: wild,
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
                createOverworldReader: wild ? (memory, table) => new DpptOverworldReader(memory, (DpptPointerService)table) : null,
                maps,
                graph,
                pathfinding,
                createStateReader: (memory, table) => new DpptStateReader(memory, (DpptPointerService)table),
                createBattleEvent: wild
                    ? provider => new DpptBattleEvent(provider.GetRequiredService<PokemonPersistenceService>(), provider.GetRequiredService<ShinyAlertService>(),
                        table, provider.GetRequiredService<ILogger<DpptBattleEvent>>())
                    : null,
                saveGame: wild
                    ? (provider, bot) => DpptStarterHuntSteps.SaveAfterCatchAsync(bot, table,
                        GameContext.SaveRamFile(provider.GetRequiredService<IOptions<ApplicationSettings>>().Value.BizHawkBaseDirectory, ConsoleType.DS, bot.GameFileName),
                        provider.GetRequiredService<ILogger<DpptStarterHuntSteps>>(), CancellationToken.None)
                    : null,
                createNavigatorEvent: wild
                    ? provider => new DpptNavigatorEvent(provider.GetRequiredService<ShinyAlertService>().NotifyStopAsync, table,
                        provider.GetRequiredService<ILogger<DpptNavigatorEvent>>())
                    : null,
                trainingRefusal: wild ? _ => "Diamond and Pearl have no training yet." : null,
                isPickupMember: wild ? _ => false : null,
                milestones: milestones,
                landTileKind: wild ? milestone => milestone.HasGrass ? Constant.MAP_Grass : Constant.MAP_CaveFloor : null,
                createStarterHuntSteps: (provider, bot, entry, config) => new DpptStarterHuntSteps(bot, table, entry, config,
                    provider.GetRequiredService<ILogger<DpptStarterHuntSteps>>(), provider.GetRequiredService<ILogger<DpptNewGame>>()),
                rates: wild ? Gen4Rates.Compute : null,
                rateInputs: wild
                    ? async (bot, ct) =>
                    {
                        ChainBlockResult[] read = await bot.ReadChainBlocksAsync([new(table.ClockHour, [], 4), new(table.Anchor, [table.RepelSteps], 1)], ct: ct);
                        return (null, BitConverter.ToInt32(read[0].Bytes, 0), read[1].Status == ChainBlockStatus.Ok ? read[1].Bytes[0] : null);
                    }
                    : null,
                closeRepelMessage: wild ? (_, _, _, _, _, _) => Task.FromResult<(bool, string?)>((false, null)) : null)
            {
                TellsSeekStops = wild,
            };
        }
    }
}
