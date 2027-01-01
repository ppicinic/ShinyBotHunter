namespace ShinyBotHunter.Games
{
    public sealed record GameCapabilities(
        bool HasOverworldNavigation,   // map, position, facing, and a navigator that walks to the start tile
        bool HasWildEncounters,        // the spin and run loops and a battle that can be fled
        bool HasTraining,
        bool HasEggs,
        bool CanReadBoxes,
        bool HasSoftResetStarterHunt,
        bool HasShinyStarterHunt,      // HGSS starter hunt
        bool HasWishmakerJirachi,      // RS Wishmaker Jirachi hunt over the Colosseum Bonus Disc
        bool HasChainedEncounter = false,
        bool HasStaticEncounter = false,
        bool HasHeadbuttTrees = false,
        bool HasWildRunChecks = false,     // the RS checks and speed lines at a Wild Encounter's Run
        bool HasHuntPlans = false,         // the saved plans of the Plan action, which need the in-game clock
        bool HasPhoneStones = false,
        bool HasFishing = false,
        bool HasAutoCatch = false);
}
