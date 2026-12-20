using ShinyBotHunter.Dashboard;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Rs
{
    public static class RsProfile
    {
        private static readonly RsPointerService Table = new();

        private static IPointerService Addresses(string? gameCode, int revision) => revision is 1 or 2
            ? RsPointerService.For(gameCode)
            : throw new NotSupportedException($"RS revision {revision}: no address table. Hunts run on revisions 1 and 2.");

        public const string DataDirectory = ".\\data\\RS";

        internal const string NoTrainingAddresses = "Training needs a US Ruby or Sapphire ROM (game code AXVE or AXPE).";
        internal const string NotTheFirstObject = "The player is not the first object on this map, which the bot watches as it turns.";

        // RS plans over the maps alone (RouteSearch), so they carry elevation and events; no graph or pathfinding.
        public static GameProfile Create(PokemonMetadataService metadata, string bizHawkDirectory)
            => Create(metadata, new MapService(DataDirectory, withElevationAndEvents: true), MilestoneFile.Load(DataDirectory), bizHawkDirectory);

        internal static GameProfile Create(PokemonMetadataService metadata, MapService maps,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones = null, string bizHawkDirectory = "") => new(
            GameFlavor.RS,
            new GameCapabilities(
                HasOverworldNavigation: true,
                HasWildEncounters: true,
                HasTraining: true,
                HasEggs: false,
                CanReadBoxes: true,
                HasSoftResetStarterHunt: true,
                HasShinyStarterHunt: false,
                HasWishmakerJirachi: true,
                HasChainedEncounter: false,
                HasStaticEncounter: false,
                HasHeadbuttTrees: false,
                HasWildRunChecks: true),
            revisions: [1, 2],
            Addresses,
            new Gen3PokemonParser(metadata),
            battleParser: null,
            createOverworldReader: (memory, table) => new RsOverworldReader(memory, (RsPointerService)table),
            maps,
            createStateReader: (memory, table) => new RsStateReader(memory, (RsPointerService)table),
            createBattleEvent: provider => new RsBattleEvent(provider.GetRequiredService<PokemonPersistenceService>(), provider.GetRequiredService<ShinyAlertService>(), provider.GetRequiredService<LegalityService>(),
                metadata, p => provider.GetRequiredService<SmogonDamageService>().PickBestMove(p, 3),
                (p, m) => provider.GetRequiredService<DiscordBotService>().SendNewMoveDecisionAndWaitAsync(p, m), provider.GetRequiredService<ILogger<RsBattleEvent>>()),
            saveGame: async (provider, bot) =>
            {
                // The starter hunt's save step and its values; loaded per save, as the hunt loads it per start.
                StarterHuntConfig config = StarterHuntConfig.Load();
                await bot.FlushSave(CancellationToken.None);
                return await RsStarterHuntSteps.SaveAsync(bot, provider.GetRequiredService<RsStartMenuService>(), new RsSession(bot).Addresses, config,
                    GameContext.SaveRamFile(bizHawkDirectory, ConsoleType.GBA, bot.GameFileName), RsStarterHuntSteps.FieldStale,
                    RsStarterHuntSteps.BattleWait, RsStarterHuntSteps.SaveDeadline, CancellationToken.None);
            },
            // Above both wild lock-to-battle transitions, 1.4 s and 152 frames; a trainer's speech waits unpressed from
            // frame 148 to 180 on (rs-navigation-and-training.md, "A trainer's intro speech").
            seekLockHandOff: TimeSpan.FromSeconds(4),
            createNavigatorEvent: provider => new RsNavigatorEvent(provider.GetRequiredService<PokemonStateReader>(), provider.GetRequiredService<ILogger<RsNavigatorEvent>>()),
            // Every RS land encounter tile is kind 3, caves included (RsMapProcessor).
            landTileKind: _ => Constant.MAP_Grass,
            // Training reads the per-game part (the new-move questions, the nurse's wait for A or B, the switch's party
            // menu), which only the US tables have.
            trainingRefusal: table => table is RsPointerService { WaitForAorBPress: not null, DeleteMoveYesNo: not null, StopLearningYesNo: not null,
                PartyMenuMainCallback2: not null }
                ? null
                : NoTrainingAddresses,
            isPickupMember: HasPickupAbility,
            createPickupVisit: (provider, bot) => new RsPickupTakeEvent(bot, provider.GetRequiredService<PokemonStateReader>(), provider.GetRequiredService<PickupTally>(), provider.GetRequiredService<ILogger<RsPickupTakeEvent>>()),
            rates: RsRates.Compute,
            milestones: milestones,
            createStarterHuntSteps: (provider, bot, entry, config) => new RsStarterHuntSteps(bot, entry, config, provider.GetRequiredService<RsStartMenuService>(), provider.GetRequiredService<ILogger<RsStarterHuntSteps>>()),
            waitForIntro: (bot, ct) => RsStarterHuntSteps.WaitForIntroAsync(bot, RsStarterHuntSteps.LaunchDeadline, ct),
            rateInputs: async (bot, ct) =>
            {
                ChainBlockResult[] repel = await bot.ReadChainBlocksAsync([new(Table.RepelStepCount, [], 2)], ct: ct);
                return (null, null, BitConverter.ToUInt16(repel[0].Bytes, 0));
            },
            closeRepelMessage: RsNavigatorEvent.CloseRepelMessageAsync,
            wildStartRefusal: async (bot, ct) => await new RsSession(bot).ReadPlayerObjectIdAsync(ct) != 0 ? NotTheFirstObject : null);

        // The species with Pickup and the slot holding it (docs/research/rs-pickup.md); Ability is the ability slot.
        private static bool HasPickupAbility(PokemonData member) => !member.IsEgg && member.Species switch
        {
            263 or 264 or 52 or 216 or 231 => member.Ability == 0,
            190 => member.Ability == 1,
            _ => false,
        };
    }
}
