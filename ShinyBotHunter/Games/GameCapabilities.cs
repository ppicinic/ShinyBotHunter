namespace ShinyBotHunter.Games
{
    public sealed record GameCapabilities(
        bool HasOverworldNavigation,   // map, position, facing, and a navigator that walks to a Pokémon Center and back
        bool HasWildEncounters,        // the spin and run loops and a battle that can be fled
        bool HasTraining,              // overworld navigation: train modes and healing
        bool HasEggs,
        bool CanReadBoxes,
        bool HasSoftResetStarterHunt,
        bool HasShinyStarterHunt,      // HGSS starter hunt
        bool HasWishmakerJirachi,      // RS Wishmaker Jirachi hunt over the Colosseum Bonus Disc
        bool HasChainedEncounter = false,
        bool HasStaticEncounter = false,   // Static Encounter: the graph and pathfinding walk to the spot
        bool HasHeadbuttTrees = false,
        bool HasWildRunChecks = false,     // the RS checks and speed lines at a Wild Encounter's Run
        bool HasHuntPlans = false);        // the saved plans of the Plan action, which need the in-game clock
}
