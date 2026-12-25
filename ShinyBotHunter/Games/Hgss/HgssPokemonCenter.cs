using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Games.Hgss
{
    internal static class HgssPokemonCenter
    {
        // The tile below the nurse's counter. Every HGSS center reuses one interior layout (*PC0101), so this tile
        // is right in all of them, as the graph's entrance node at (8,19) is.
        private const int PokemonCenterHealX = 8;
        private const int PokemonCenterHealY = 13;

        // Faces the nurse and talks to her. The counter above the heal tile is a wall, so Up only turns.
        private const string StartNurseScriptMacro = "T.Up;W.5;T.A";

        // Only MapId, X and Y are read back; the id follows the pathfinder's ids for nodes outside the graph (-1, -2).
        internal static NodePoint BuildHealTileNode(int pokemonCenterMapId)
        {
            return new NodePoint()
            {
                Node = new Node()
                {
                    Id = -3,
                    MapId = pokemonCenterMapId,
                    X = PokemonCenterHealX,
                    Y = PokemonCenterHealY,
                },
            };
        }

        internal static async Task HealAtPokemonCenterAsync(GameState state, HgssSession session, ILogger logger, CancellationToken cancellationToken)
        {
            logger.LogInformation("[Navigator] Healing with the script press loop");
            var addresses = session.Addresses;
            // Retried rather than settled first: an A eaten by the last step's animation is pressed again.
            await GameStateWait.PressUntilAsync(state.Bot, state.Bot.State, StartNurseScriptMacro, "the nurse's script to start",
                s => s.Screen == GameScreen.FieldTask && s.TaskFunction == addresses.RunScriptsTask,
                HgssFieldScript.ScriptPressConfirm, HgssFieldScript.ScriptPressAttempts, cancellationToken, dropped: s => s.Screen == GameScreen.FieldFree);
            await HgssFieldScript.PressThroughScriptAsync(state.Bot, addresses, "the nurse's script", HgssFieldScript.ScriptStale, logger, cancellationToken);
            state.SwapState(EventState.ReturnToStart);
        }
    }
}
