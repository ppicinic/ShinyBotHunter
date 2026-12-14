using ShinyBotHunter.Games;

namespace ShinyBotHunter.Util
{
    public static class Overworld
    {
        public static Task<GameSnapshot> WaitForReadyAsync(IGameStateReader game, ILogger logger, CancellationToken ct)
            => GameStateWait.UntilAsync(game, "the overworld ready", s => s.Screen == GameScreen.FieldFree, TimeSpan.FromSeconds(10), logger, ct);
    }
}
