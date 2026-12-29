using Microsoft.Extensions.Options;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Games.Dppt
{
    public static class DpptProfile
    {
        public static GameProfile CreateDp(PokemonMetadataService metadata) => Create(GameFlavor.DP, DpptPointerService.Dp, 5, metadata,
            MilestoneFile.LoadStatic(".\\data\\DP", [RomVersion.Diamond, RomVersion.Pearl]));

        public static GameProfile CreatePt(PokemonMetadataService metadata) => Create(GameFlavor.Pt, DpptPointerService.Pt, 1, metadata,
            MilestoneFile.LoadStatic(".\\data\\Pt", [RomVersion.Platinum]));

        private static GameProfile Create(GameFlavor flavor, DpptPointerService table, int testedRevision, PokemonMetadataService metadata,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones)
        {
            bool wild = flavor == GameFlavor.DP;
            return new(
                flavor,
                new GameCapabilities(
                    HasOverworldNavigation: false,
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
                trainingRefusal: wild ? _ => "Diamond and Pearl have no training yet." : null,
                isPickupMember: wild ? _ => false : null,
                milestones: milestones,
                createStarterHuntSteps: (provider, bot, entry, config) => new DpptStarterHuntSteps(bot, table, entry, config,
                    provider.GetRequiredService<ILogger<DpptStarterHuntSteps>>(), provider.GetRequiredService<ILogger<DpptNewGame>>()),
                rateInputs: wild ? (_, _) => Task.FromResult<(int?, int?, int?)>((null, null, null)) : null,
                closeRepelMessage: wild ? (_, _, _, _, _, _) => Task.FromResult<(bool, string?)>((false, null)) : null)
            {
                TellsSeekStops = wild,
            };
        }
    }
}
