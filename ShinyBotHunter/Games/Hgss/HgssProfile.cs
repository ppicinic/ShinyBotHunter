using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Games.Hgss
{
    public static class HgssProfile
    {
        private static readonly HgssPointerService Table = HgssSession.Table;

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
                HasHuntPlans: true,
                HasPhoneStones: true,
                HasFishing: true,
                HasAutoCatch: true),
            revisions: [0],
            Addresses,
            new Gen4PokemonParser(metadata),
            new Gen4BattlePokemonParser(),
            createOverworldReader: (memory, table) => new HgssOverworldReader(memory, (HgssPointerService)table),
            maps,
            graph,
            new PathfindingService(maps, graph, Table.TrainerX, Table.TrainerY, Table.Anchor, Table.MapIdOffset),
            createStateReader: (memory, table) => new HgssFieldSystemStateReader(memory, (HgssPointerService)table),
            createBattleEvent: provider => provider.GetRequiredService<HgssBattleOrchestratorEvent>(),
            saveGame: async (provider, bot) =>
                (await HgssStaticStart.SaveAsync(bot, Table, HgssStaticStart.Stale, HgssStaticStart.WriteStale, provider.GetRequiredService<ILogger<OrchestratorEvent>>(), CancellationToken.None)).Stop,
            createNavigatorEvent: provider => provider.GetRequiredService<HgssNavigatorEvent>(),
            isPickupMember: member => member.Ability == AbilityPickup,
            // Loaded at the decision, as the Primo config is at its start, so a value can be corrected without a build.
            createPickupVisit: (provider, bot) => new HgssPickupTakeEvent(bot, provider.GetRequiredService<PokemonStateReader>(),
                PickupConfig.Load(PickupConfig.DefaultPath), provider.GetRequiredService<PickupTally>(), provider.GetRequiredService<ILogger<HgssPickupTakeEvent>>()),
            // A land milestone with grass is hunted in its grass; one without is a cave, hunted on its floor.
            landTileKind: m => m.HasGrass ? Constant.MAP_Grass : Constant.MAP_Free,
            rates: Gen4Rates.Compute,
            milestones: milestones,
            waitForIntro: (bot, ct) => HgssStaticStart.WaitForIntroAsync(bot, Table, HgssStaticStart.IntroDeadline, ct),
            rateInputs: async (bot, ct) => await ((HgssFieldSystemStateReader)bot.State).ReadClockAndRepelAsync(ct),
            isRepelMessage: s => HgssFieldScript.IsRepelMessage(s, Table),
            closeRepelMessage: async (bot, at, stale, pressConfirm, logger, ct) =>
            {
                if (!HgssFieldScript.IsRepelMessage(at, Table))
                {
                    return (false, null);
                }
                await HgssFieldScript.CloseRepelMessageAsync(bot, Table, stale, pressConfirm, logger, ct);
                return (true, null);
            },
            createHeadbuttEncounter: (bot, loggers) => new HgssHeadbuttEncounterEvent(bot, loggers.CreateLogger<HgssHeadbuttEncounterEvent>()),
            readTrainerId: HgssSession.ReadTrainerIdAsync,
            isTrainerChallenge: s => HgssFieldScript.IsTrainerChallenge(s, Table),
            createFishingEncounter: (bot, rod, loggers) => new HgssFishingEncounterEvent(bot, rod, loggers.CreateLogger<HgssFishingEncounterEvent>()),
            readRodsInBag: HgssSession.ReadRodsInBagAsync,
            readWalkCapability: (bot, party, sinceStart, logger, ct) => HgssFieldMove.ReadCapabilityAsync(party, new HgssSession(bot), sinceStart, logger, ct));
    }
}
