using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Games.Dppt
{
    /// <summary>The Diamond/Pearl and Platinum profiles: they differ only in flavor, address table and tested revision.</summary>
    public static class DpptProfile
    {
        public static GameProfile CreateDp(PokemonMetadataService metadata) => Create(GameFlavor.DP, DpptPointerService.Dp, 5, metadata,
            MilestoneFile.LoadStatic(".\\data\\DP", [RomVersion.Diamond, RomVersion.Pearl]));

        public static GameProfile CreatePt(PokemonMetadataService metadata) => Create(GameFlavor.Pt, DpptPointerService.Pt, 1, metadata,
            MilestoneFile.LoadStatic(".\\data\\Pt", [RomVersion.Platinum]));

        private static GameProfile Create(GameFlavor flavor, DpptPointerService table, int testedRevision, PokemonMetadataService metadata,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones) => new(
            flavor,
            new GameCapabilities(
                HasOverworldNavigation: false,
                HasWildEncounters: false,
                HasTraining: false,
                HasEggs: false,
                CanReadBoxes: false,
                HasSoftResetStarterHunt: true,
                HasShinyStarterHunt: false,
                HasWishmakerJirachi: false),
            revisions: [testedRevision],
            (_, revision) => revision == testedRevision
                ? table
                : throw new NotSupportedException($"{flavor} revision {revision}: no address table. Hunts run on revision {testedRevision}."),
            new HgssPokemonParser(metadata),
            createStateReader: (memory, table) => new DpptStateReader(memory, (DpptPointerService)table),
            battleParser: null,
            milestones: milestones,
            createStarterHuntSteps: (provider, bot, entry, config) => new DpptStarterHuntSteps(bot, table, entry, config,
                provider.GetRequiredService<ILogger<DpptStarterHuntSteps>>(), provider.GetRequiredService<ILogger<DpptNewGame>>()));
    }
}
