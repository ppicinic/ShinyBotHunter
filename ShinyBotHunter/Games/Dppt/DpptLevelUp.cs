using ShinyBotHunter.Emulators;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Dppt
{
    internal static class DpptLevelUp
    {
        // The messages after a battle Forget are one unchanged script 276 for 1954 frames (33 s) at text speed SLOW, 1151 at FAST; measured on Platinum.
        internal static readonly TimeSpan Stale = TimeSpan.FromSeconds(60);
        internal static readonly TimeSpan Confirm = TimeSpan.FromSeconds(2);

        private const int ForgetAMove = 21;
        private const int ChooseMoveToForget = 23;
        private const int GiveUpLearning = 34;
        private const int StopTeaching = 35;
        private const int SummaryMoveList = 9;

        private const int ForgetButtons = 14;
        private const int GiveUpButtons = 15;

        private const int Keep = -1;
        private const string LogName = "DpptLevelUp";

        private static readonly string[] MoveCells = ["NewMoveOne", "NewMoveTwo", "NewMoveThree", "NewMoveFour"];

        internal static async Task<GameSnapshot> RunAsync(IBot bot, DpptPointerService addresses, Func<GameSnapshot, bool> until,
            Func<int, PokemonMoveMetadata> moveMetadata, Func<PokemonData, PokemonLevelUpMoveMetadata, Task<int>> decideMove,
            TimeSpan stale, TimeSpan confirm, ILogger logger, CancellationToken ct)
        {
            while (true)
            {
                GameSnapshot at = await GameStateWait.UntilAsync(bot.State, "the next prompt or the end of the level-up", s => until(s) || WaitsForPress(s), stale, logger, ct);
                if (until(at)) return at;

                int slot = Keep;
                if (at.Prompt == ForgetAMove)
                {
                    slot = await AskMoveAsync(bot, addresses, at.Screen, moveMetadata, decideMove, confirm, logger, ct);
                    GameSnapshot answered = await bot.State.ReadAsync(ct);
                    if (!SamePrompt(answered, at))
                    {
                        logger.LogWarning("[DpptLevelUp] the question was gone when the answer came, nothing pressed: {Snapshot}", answered);
                        continue;
                    }
                    at = answered;
                }
                if (at.Screen == GameScreen.BattleMoveLearnPrompt)
                {
                    await WaitForBottomScreenAsync(bot, addresses, at.Prompt == ForgetAMove ? ForgetButtons : GiveUpButtons, $"the buttons at prompt {at.Prompt}", stale, ct);
                }
                string macro = Press(at, slot);
                await GameStateWait.PressConfirmedAsync(bot, bot.State, macro, $"{macro} at {at.Screen} {at.Prompt}", "the prompt leaving", at,
                    s => !SamePrompt(s, at), confirm, stale, logger, ct, LogName);
                if (slot != Keep)
                {
                    await (at.Screen == GameScreen.Evolution
                        ? ForgetInEvolutionAsync(bot, slot, stale, confirm, logger, ct)
                        : ForgetInBattleAsync(bot, slot, stale, logger, ct));
                }
            }
        }

        internal static async Task WaitForBottomScreenAsync(IBot bot, DpptPointerService addresses, int screen, string waitingFor, TimeSpan stale, CancellationToken ct)
        {
            ChainBlockRequest[] request = [new(addresses.FieldSystem, [0x00, 0x04, 0x1C, 0x19C, addresses.BottomScreenOffset], 1)];
            var (matched, last) = await GameStateWait.TryUntilAsync(async () =>
            {
                ChainBlockResult read = (await bot.ReadChainBlocksAsync(request, ct: ct))[0];
                return read.Status == ChainBlockStatus.Ok ? (sbyte)read.Bytes[0] : (int?)null;
            }, number => number == screen, stale, null, ct);
            if (!matched)
            {
                throw new GameStateTimeoutException($"{waitingFor} (the bottom screen's menu number reads {last?.ToString() ?? "nothing"}, not {screen})", await bot.State.ReadAsync(ct));
            }
        }

        private static bool WaitsForPress(GameSnapshot s) => s.Screen switch
        {
            GameScreen.BattleExpPrompt => true,
            GameScreen.BattleMoveLearnPrompt => s.Prompt is ForgetAMove or GiveUpLearning,
            GameScreen.Evolution => s.Prompt is ForgetAMove or StopTeaching
                || (s.Prompt is 3 or 12 or 15 or 17 or 26 or 28 or 30 or 36 or 37 && s.AtTextArrow()),
            _ => false,
        };

        private static bool SamePrompt(GameSnapshot s, GameSnapshot at) => s.Screen == at.Screen && s.Prompt == at.Prompt;

        // W.5: Diamond and Pearl drop a touch on the first frame the buttons at 34 read. W.40: the forget list takes its first touch from frame 34.
        private static string Press(GameSnapshot at, int slot) => (at.Screen, at.Prompt) switch
        {
            (GameScreen.BattleMoveLearnPrompt, ForgetAMove) => GameStateWait.MenuWait + (slot == Keep ? "S.DoNotLearn" : "S.NewMove"),
            (GameScreen.BattleMoveLearnPrompt, _) => GameStateWait.MenuWait + "S.DoNotLearnComplete",
            (GameScreen.Evolution, ForgetAMove) when slot == Keep => "T.B",
            _ => "T.A",
        };

        private static async Task ForgetInBattleAsync(IBot bot, int slot, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            GameSnapshot list = await GameStateWait.UntilAsync(bot.State, "the forget list",
                s => s is { Screen: GameScreen.BattleMoveLearnPrompt, Prompt: ChooseMoveToForget }, stale, logger, ct);
            await GameStateWait.PressThenUntilAsync(bot, bot.State, $"W.40;S.{MoveCells[slot]};W.20;S.32.172.3", $"the forget list to close after slot {slot}",
                s => !SamePrompt(s, list), stale, logger, ct);
        }

        private static async Task ForgetInEvolutionAsync(IBot bot, int slot, TimeSpan stale, TimeSpan confirm, ILogger logger, CancellationToken ct)
        {
            GameSnapshot list = await GameStateWait.UntilAsync(bot.State, "the evolution's forget list",
                s => s is { Screen: GameScreen.Evolution, Prompt: ChooseMoveToForget, SummaryState: SummaryMoveList }, stale, logger, ct);
            while (list.SummaryCursor!.Value != slot)
            {
                int next = list.SummaryCursor.Value + 1;
                (list, _) = await GameStateWait.PressConfirmedAsync(bot, bot.State, "T.Down", "Down on the evolution's forget list", $"cursor {next}", list,
                    s => s.SummaryCursor == next, confirm, stale, logger, ct, LogName);
            }
            await GameStateWait.PressConfirmedAsync(bot, bot.State, "T.A", $"A on the evolution's forget list, slot {slot}", "the list closing", list,
                s => !SamePrompt(s, list), confirm, stale, logger, ct, LogName);
        }

        private static async Task<int> AskMoveAsync(IBot bot, DpptPointerService addresses, GameScreen screen, Func<int, PokemonMoveMetadata> moveMetadata,
            Func<PokemonData, PokemonLevelUpMoveMetadata, Task<int>> decideMove, TimeSpan window, ILogger logger, CancellationToken ct)
        {
            (PokemonData learner, int moveId) = await (screen == GameScreen.Evolution
                ? DpptBattleReader.ReadEvolutionLearnerAsync(bot, addresses, window, ct)
                : DpptBattleReader.ReadBattleLearnerAsync(bot, addresses, window, ct));
            string move = moveMetadata(moveId).Name;
            logger.LogInformation("[DpptLevelUp] asking Discord whether {Name} learns {Move} ({Id}); nothing is pressed until the answer", learner.Name, move, moveId);
            int slot = await decideMove(learner, new PokemonLevelUpMoveMetadata { Id = moveId, Name = move, Level = learner.Level }).WaitAsync(ct);
            logger.LogInformation("[DpptLevelUp] {Name} and {Move}: {Answer}", learner.Name, move,
                slot == Keep ? "keep the old moves" : $"forget {moveMetadata(learner.Moves[slot].Id).Name} (slot {slot})");
            return slot;
        }
    }
}
