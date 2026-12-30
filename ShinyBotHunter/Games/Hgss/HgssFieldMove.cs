using System.Diagnostics;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Hgss
{
    internal static class HgssFieldMove
    {
        internal static readonly TimeSpan Stale = TimeSpan.FromSeconds(15);

        // A one-frame A did not start a field-move script (docs/research/pathfinder-maps-flags-hms.md).
        private const string HeldA = "H.A.4";
        private const int PressAttempts = 3;
        private const int MoveCut = 15;

        internal static async Task<Capability> ReadCapabilityAsync(PokemonState? party, HgssSession session, Stopwatch sinceStart, ILogger logger, CancellationToken ct)
        {
            bool knowsCut = party is not null && party.PartyPokemon.Any(p => p is { IsEgg: false } && p.Moves.Any(m => m.Id == MoveCut));
            bool? hiveBadge = knowsCut ? await session.HasHiveBadgeAsync(ct) : null;
            Capability capability = new() { CanCut = hiveBadge == true };
            logger.LogInformation("[Navigator] Cut is {Available} (party move: {PartyMove}, Hive Badge: {HiveBadge}), read in {Ms} ms",
                capability.CanCut ? "available" : "not available",
                party is null ? "party not read" : knowsCut ? "yes" : "no",
                hiveBadge switch { null => "not read", true => "yes", false => "no" }, sinceStart.ElapsedMilliseconds);
            return capability;
        }

        internal static async Task<(bool Gone, string? Stop)> CutAsync(
            IBot bot, HgssSession session, (int X, int Y) tree, Direction direction,
            TimeSpan confirm, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            // Before any press: a direction pressed toward a free tile can step into it.
            if (!await session.CutTreeStandsAsync(tree.X, tree.Y, ct))
            {
                logger.LogInformation("[Navigator] Cut: no tree stands at ({X}, {Y}); nothing pressed", tree.X, tree.Y);
                return (true, null);
            }
            (int x, int y) = await bot.Overworld.GetPositionAsync(ct);
            (int X, int Y) ahead = direction switch
            {
                Direction.Up => (x, y - 1),
                Direction.Down => (x, y + 1),
                Direction.Left => (x - 1, y),
                _ => (x + 1, y),
            };
            string facing = direction.ToString().ToLowerInvariant();
            if (ahead != tree)
            {
                return (false, $"Cut: the tree at ({tree.X}, {tree.Y}) is not one step {facing} of the player at ({x}, {y}).");
            }

            Direction before = await bot.Overworld.GetFacingAsync(ct);
            if (before != direction)
            {
                var (turned, last, turns) = await GameStateWait.TryPressUntilAsync(bot, $"H.{direction}.4",
                    () => bot.Overworld.GetFacingAsync(ct), f => f == direction, confirm, PressAttempts, ct, dropped: f => f == before);
                if (!turned)
                {
                    return (false, $"Cut: the turn to face {facing} at the tree at ({tree.X}, {tree.Y}) was not taken after {turns} press(es); " +
                        $"facing {last.ToString().ToLowerInvariant()}.");
                }
            }

            Stopwatch sinceA = Stopwatch.StartNew();
            var (_, started, presses) = await GameStateWait.TryPressUntilAsync(bot, HeldA, () => bot.State.ReadAsync(ct),
                s => s.Screen is not (GameScreen.FieldFree or GameScreen.Transitioning),
                confirm, PressAttempts, ct, dropped: s => s.Screen == GameScreen.FieldFree);
            if (started.Screen == GameScreen.FieldFree)
            {
                return (false, new GameStateTimeoutException("the Cut script to start", started).Message);
            }
            if (started.TaskFunction != session.Addresses.RunScriptsTask || HgssFieldScript.IsTrainerChallenge(started, session.Addresses))
            {
                logger.LogInformation("[Navigator] Cut: the field was left before the Cut script started: {Seen}", started);
                return (false, null);
            }
            if (started.Script != session.Addresses.CutScript)
            {
                return (false, $"Cut: the A at the tree at ({tree.X}, {tree.Y}) started script {started.Script}, not {session.Addresses.CutScript}.");
            }
            try
            {
                await HgssFieldScript.PressThroughScriptAsync(bot, session.Addresses, "the Cut script", stale, logger, ct);
            }
            catch (GameStateTimeoutException ex)
            {
                return (false, ex.Message);
            }
            if (await session.CutTreeStandsAsync(tree.X, tree.Y, ct))
            {
                return (false, $"Cut was refused: its script ended and the tree at ({tree.X}, {tree.Y}) still stands.");
            }
            logger.LogInformation("[Navigator] Cut: the tree at ({X}, {Y}) is cut in {Ms} ms, {Presses} A to start", tree.X, tree.Y, sinceA.ElapsedMilliseconds, presses);
            return (true, null);
        }
    }
}
