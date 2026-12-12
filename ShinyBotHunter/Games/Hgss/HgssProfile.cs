using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Scripts.Maps;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.BattlePokemonParser;
using ShinyBotHunter.Service.Pointers;
using ShinyBotHunter.Util;

namespace ShinyBotHunter.Games.Hgss
{
    public static class HgssProfile
    {
        private static readonly HgssPointerService Table = new();

        private static IPointerService Addresses(string? gameCode, int revision) => revision == 0
            ? Table
            : throw new NotSupportedException($"HGSS revision {revision}: no address table. Hunts run on revision 0.");

        public const string DataDirectory = ".\\data\\HGSS";

        // ABILITY_PICKUP, include/constants/abilities.h.
        private const byte AbilityPickup = 53;

        public static GameProfile Create(PokemonMetadataService metadata)
            => Create(metadata, new MapService(DataDirectory), new GraphService(DataDirectory), MilestoneFile.Load(DataDirectory));

        internal static GameProfile Create(PokemonMetadataService metadata, MapService maps, GraphService graph,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones = null) => new(
            GameFlavor.HGSS,
            new GameCapabilities(
                HasOverworldNavigation: true,
                HasWildEncounters: true,
                HasTraining: true,
                HasEggs: true,
                CanReadBoxes: true,
                HasSoftResetStarterHunt: false,
                HasShinyStarterHunt: true,
                HasWishmakerJirachi: false,
                HasChainedEncounter: true,
                HasStaticEncounter: true,
                HasHeadbuttTrees: true,
                HasWildRunChecks: false,
                HasHuntPlans: true),
            revisions: [0],
            Addresses,
            new HgssPokemonParser(metadata),
            new HgssBattlePokemonParser(),
            createOverworldReader: (memory, table) => new HgssOverworldReader(memory, (HgssPointerService)table),
            maps,
            graph,
            new PathfindingService(maps, graph, Table.TrainerX, Table.TrainerY, Table.Anchor, Table.MapIdOffset),
            createStateReader: (memory, table) => new HgssFieldSystemStateReader(memory, (HgssPointerService)table),
            createBattleEvent: provider => provider.GetRequiredService<BattleOrchestratorEvent>(),
            saveGame: async (provider, bot) =>
            {
                var (_, stop) = await HgssStaticStart.SaveAsync(bot, Table, HgssStaticStart.Stale, HgssStaticStart.WriteStale, CancellationToken.None);
                if (stop is not null)
                {
                    throw new InvalidOperationException($"{bot.GameFileName}: the save after the catch stopped. {stop} The Pokémon is caught, but its save was not confirmed and the catch is not recorded. The emulator is left open; save it by hand before closing anything.");
                }
            },
            createNavigatorEvent: provider => provider.GetRequiredService<NavigatorEvent>(),
            isPickupMember: member => member.Ability == AbilityPickup,
            // Loaded at the decision, as the Primo config is at its start, so a value can be corrected without a build.
            createPickupVisit: (provider, bot) => new PickupTakeEvent(bot, provider.GetRequiredService<PokemonStateReader>(),
                PickupConfig.Load(PickupConfig.DefaultPath), provider.GetRequiredService<PickupTally>()),
            // A land milestone with grass is hunted in its grass; one without is a cave, hunted on its floor.
            landTileKind: m => m.HasGrass ? Constant.MAP_Grass : Constant.MAP_Free,
            rates: HgssRates.Compute,
            milestones: milestones);
    }
}
