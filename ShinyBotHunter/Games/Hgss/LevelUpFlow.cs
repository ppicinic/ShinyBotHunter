using ShinyBotHunter.Discord;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Hgss
{
    public class LevelUpFlow
    {
        internal static readonly Dictionary<int, string> MoveShorthands = new Dictionary<int, string>()
        {
            { 0, "MoveOne" },
            { 1, "MoveTwo" },
            { 2, "MoveThree" },
            { 3, "MoveFour" },
        };

        private static readonly TimeSpan PromptStale = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan PromptPressConfirm = TimeSpan.FromMilliseconds(1000);
        private const int PromptPressAttempts = 3;

        // 1500 ms is twice the 0.7 s observed from Forget to the getter leaving 23, so a landed pair is not repeated;
        // 8 attempts (about 15 s with the macro) cover a screen load of over 4x the old macro's 165-frame wait.
        private static readonly TimeSpan ForgetScreenPressConfirm = TimeSpan.FromMilliseconds(1500);
        private const int ForgetScreenPressAttempts = 8;

        // The learned messages after the forget-move screen (25 → 27 → 29 → 36, about 11 s observed) read as one
        // unchanged BattleScript 276 snapshot; 30 s is about 3x.
        private static readonly TimeSpan LearnedMessagesStale = TimeSpan.FromSeconds(30);

        // The evolution scene states' presses: 1500 ms, 6 attempts (9 s, under the 15 s stale). A press while the
        // message still prints only speeds the text, and "evolved into" prints for over 3 s.
        private static readonly TimeSpan EvolutionPressConfirm = TimeSpan.FromMilliseconds(1500);
        private const int EvolutionPressAttempts = 6;

        // The getter state turns about 0.16 s before the question's printer exists (hgss-state-reader.md,
        // "Stale-timeouts"); past this the wait falls through, so a question printed between polls does not hold it.
        private static readonly TimeSpan QuestionPrintStart = TimeSpan.FromSeconds(1);

        // The getter's prompt states (hgss-state-reader.md, state table); the evolution scene's share 11, 13 and 21, so
        // each wait names the battle screens.
        private const int StatBoxesPrompt = 11;
        private const int StatBoxesTotalsPrompt = 13;
        private const int ForgetAMovePrompt = 21;
        private const int ChooseMoveToForgetPrompt = 23;
        private const int GiveUpLearningPrompt = 34;

        // The evolution scene's waiting states, evo.state (pointer-discovery.md, "Post-evolution move learning").
        private const int EvolutionWhatPrompt = 3;
        private const int EvolvedPrompt = 12;
        private const int WantsToLearnPrompt = 15;
        private const int KnowsFourMovesPrompt = 17;
        private const int EvolutionForgetAMovePrompt = 21;
        private const int EvolutionForgetMoveList = 23;
        private const int PoofPrompt = 26;
        private const int ForgotPrompt = 28;
        private const int AndPrompt = 30;
        private const int EvolutionLearnedPrompt = 37;
        private const int StopTeachingPrompt = 35;
        private const int DidNotLearnPrompt = 36;

        // The summary app's states at evo.state 23, sum.proc (pointer-discovery.md, "The forget-move list (yes path)").
        private const int SummaryMoveList = 8;
        private const int SummaryConfirm = 9;

        private readonly PokemonStateReader reader;
        private readonly PokemonMetadataService metadataService;
        private readonly DiscordBotService discordBotService;
        private readonly ILogger<LevelUpFlow> logger;

        public LevelUpFlow(PokemonStateReader reader, PokemonMetadataService metadataService, DiscordBotService discordBotService, ILogger<LevelUpFlow> logger)
        {
            this.reader = reader;
            this.metadataService = metadataService;
            this.discordBotService = discordBotService;
            this.logger = logger;
        }

        public async Task EvolutionInit(GameState state, CancellationToken ct)
        {
            logger.LogInformation("start evolution");
            List<WrappedEvolutionMetadata> evolutions = new List<WrappedEvolutionMetadata>();
            foreach(var pokemon in state.BattleState!.PartyPokemon)
            {
                if(pokemon.HP > 0 && state.PendingEvolutions.ContainsKey((pokemon.PID, pokemon.Species)))
                {
                    evolutions.Add(new WrappedEvolutionMetadata()
                    {
                        EvolutionDetails = state.PendingEvolutions[(pokemon.PID, pokemon.Species)],
                        Pokemon = pokemon,
                    });
                }
            }
            foreach(var evo in evolutions)
            {
                await EvolveAsync(state.Bot.State, Tap(state.Bot, ct), logger, ct);

                // Evolution keeps the level and moves, so evo.Pokemon is still right for the first move check.
                var metadata = metadataService.GetPokemonMetadata(evo.EvolutionDetails.EvolveToId);
                var newMoves = metadata.LevelUpMoves[state.Profile.Flavor]
                    .Where(x => x.Level == evo.Pokemon.Level || x.Level == 0).ToList();
                newMoves.RemoveAll(m => evo.Pokemon.Moves.Any(k => k.Id == m.Id));
                newMoves.Sort();

                await ProcessEvolutionMoveLearning(state, evo.Pokemon, newMoves, ct);

                // The party read, not the battle-state one: the enemy is gone, so its pointer chain has nothing.
                // Party only: the box dump would drag a 72KB read into the evolution flow.
                var freshParty = await reader.GetPartyState(state.Bot);
                state.BattleState!.PartyPokemon = freshParty.PartyPokemon.Take(freshParty.PartySize).Select(x => x!).ToList();
            }
            await GameStateWait.UntilAsync(state.Bot.State, "the evolution app to close",
                s => s.Screen is GameScreen.FieldFree or GameScreen.FieldTask, TimeSpan.FromSeconds(30), logger, ct);
            // The read inside the loop can come before the scene writes the species and the learned move; once the app
            // has closed, the party holds both. Ids, not names: an empty slot has no move metadata.
            var closedParty = await reader.GetPartyState(state.Bot);
            foreach (var evo in evolutions)
            {
                PokemonData evolved = closedParty.PartyPokemon.Take(closedParty.PartySize).Select(x => x!).First(x => x.PID == evo.Pokemon.PID);
                logger.LogInformation("[LevelUp] {Name} moves after the evolution: {Moves}", evolved.Name, string.Join(", ", evolved.Moves.Select(m => m.Id)));
            }
            logger.LogInformation("end evolution");
            state.PendingEvolutions = new Dictionary<(uint, ushort), EvolutionMetadata>();
            state.SwapState(EventState.EnemyFainted);
        }

        public async Task ProcessLevelUp(GameState state, HgssSession session, CancellationToken ct)
        {
            var newState = await session.GetPokemonBattleState(logger, ct: ct);
            logger.LogInformation("[LevelUp] fresh read: {Fresh}, prev party={PrevParty}", newState is null ? "null" : $"party={newState.PartyPokemon.Count}", state.BattleState!.PartyPokemon.Count);
            var levelUp = GetLevelUp(state.BattleState!, newState);
            state.BattleState = newState;
            await PassStatBoxesAsync(state.Bot.State, Tap(state.Bot, ct), logger, ct);
            if (levelUp is not null)
            {
                logger.LogInformation("[LevelUp] {Name} reached level {Level}", levelUp.Name, levelUp.Level);
                var metadata = metadataService.GetPokemonMetadata(levelUp.Species);
                var newMoves = metadata.LevelUpMoves[state.Profile.Flavor].Where(x => x.Level == levelUp.Level).ToList();
                // A move already known gives no prompt in game, so it must not reach the learn flow's macros.
                newMoves.RemoveAll(m => levelUp.Moves.Any(k => k.Id == m.Id));
                newMoves.Sort();
                logger.LogInformation("[LevelUp] moves to learn: {Moves}", newMoves.Count == 0 ? "none" : string.Join(", ", newMoves.Select(m => m.Name)));
                levelUp = await ProcessMoveLearning(state, session, levelUp, newMoves, ct);
                logger.LogInformation("[LevelUp] move learning done, checking evolutions");
                ProcessEvolutions(levelUp, metadata, state, state.BattleState!);
            }
            state.SwapState(EventState.EnemyFainted);
        }

        private async Task<PokemonData> ProcessMoveLearning(GameState state, HgssSession session, PokemonData pokemon, List<PokemonLevelUpMoveMetadata> newMoves, CancellationToken ct)
        {
            // Reads are safe in the battle's learn flow, unlike the evolution flow. pokemon is the object in
            // state.BattleState.PartyPokemon, so EvolutionInit sees what ApplyLearnedMove records on it.
            foreach(var newMove in newMoves)
            {
                // In battle the game works on the battle copy of the party; the field party is not synced until the
                // battle ends, so reading it here returns pre-battle data.
                var freshState = await session.GetPokemonBattleState(logger, ct: ct);
                if (freshState is not null)
                {
                    state.BattleState = freshState;
                    pokemon = state.BattleState.PartyPokemon.Where(x => x.PID == pokemon.PID).First();
                }
                // The game can learn a move into a free slot during the level-up dialogue, after ProcessLevelUp's
                // filter; only the fresh read knows, and a known move shows no prompt.
                if (pokemon.Moves.Any(m => m.Id == newMove.Id))
                {
                    logger.LogInformation("{Name} already knows {Move}, skipping learn flow", pokemon.Name, newMove.Name);
                    continue;
                }
                bool hasFourMoves = true;
                foreach(var knownMove in pokemon.Moves)
                {
                    if(knownMove.Id == 0)
                    {
                        hasFourMoves = false;
                    }
                }
                if (hasFourMoves)
                {
                    await GameStateWait.UntilAsync(state.Bot.State, "the forget-a-move prompt", s => s.Screen is GameScreen.BattleExpPrompt or GameScreen.BattleMoveLearnPrompt && s.Prompt == ForgetAMovePrompt, PromptStale, logger, ct);
                    logger.LogInformation("[LevelUp] asking Discord whether {Name} learns {Move}", pokemon.Name, newMove.Name);
                    int moveId = await discordBotService.SendNewMoveDecisionAndWaitAsync(pokemon, newMove);
                    if(moveId == -1)
                    {
                        await DeclineMoveAsync(state.Bot.State, Tap(state.Bot, ct), logger, ct);
                        logger.LogInformation("[LevelUp] {Name} will not learn {Move}", pokemon.Name, newMove.Name);
                    }
                    else
                    {
                        await ReplaceMoveAsync(state.Bot.State, Tap(state.Bot, ct), moveId, logger, ct);
                        logger.LogInformation("[LevelUp] {Name} forgot {Forgotten} and learned {Move}", pokemon.Name, metadataService.GetPokemonMoveMetadata(pokemon.Moves[moveId].Id).Name, newMove.Name);
                        ApplyLearnedMove(pokemon, moveId, newMove);
                    }
                }
                else
                {
                    // The game learns the move at getter 15 and prints it at 36, and neither waits for input in
                    // battle, so nothing is pressed; WaitForLevelUpOrField is the next wait.
                    logger.LogInformation("{Name} learned {Move} in an open move slot", pokemon.Name, newMove.Name);
                    ApplyLearnedMove(pokemon, FirstOpenMoveSlot(pokemon), newMove);
                }
            }
            // Read once the learns are done: the replace path waited out its messages, and a free slot is written at
            // getter 15. Ids, not names: an empty slot has no move metadata.
            var learned = await session.GetPokemonBattleState(logger, ct: ct);
            if (learned is not null)
            {
                PokemonData read = learned.PartyPokemon.First(x => x.PID == pokemon.PID);
                logger.LogInformation("[LevelUp] {Name} moves now: {Moves}", read.Name, string.Join(", ", read.Moves.Select(m => m.Id)));
            }
            return pokemon;
        }

        private async Task<PokemonData> ProcessEvolutionMoveLearning(GameState state, PokemonData pokemon, List<PokemonLevelUpMoveMetadata> newMoves, CancellationToken ct)
        {
            // No party reads inside the evolution menus; ApplyLearnedMove keeps pokemon.Moves current for each ask.
            foreach(var newMove in newMoves)
            {
                if (pokemon.Moves.Any(m => m.Id == newMove.Id))
                {
                    logger.LogInformation("{Name} already knows {Move}, skipping learn flow", pokemon.Name, newMove.Name);
                    continue;
                }
                bool hasFourMoves = true;
                foreach(var knownMove in pokemon.Moves)
                {
                    if(knownMove.Id == 0)
                    {
                        hasFourMoves = false;
                    }
                }
                if (!hasFourMoves)
                {
                    // An open slot means the game just learns the move: there is no "forget which?" prompt.
                    logger.LogInformation("{Name} learned {Move} in an open move slot", pokemon.Name, newMove.Name);
                    await PressAtEvolutionStateAsync(state.Bot.State, Tap(state.Bot, ct), "T.A", EvolutionLearnedPrompt, logger, ct);
                    ApplyLearnedMove(pokemon, FirstOpenMoveSlot(pokemon), newMove);
                    continue;
                }
                await ReachEvolutionForgetPromptAsync(state.Bot.State, Tap(state.Bot, ct), logger, ct);
                logger.LogInformation("[LevelUp] asking Discord whether {Name} learns {Move}", pokemon.Name, newMove.Name);
                int moveId = await discordBotService.SendNewMoveDecisionAndWaitAsync(pokemon, newMove);
                if(moveId == -1)
                {
                    await DeclineEvolutionMoveAsync(state.Bot.State, Tap(state.Bot, ct), logger, ct);
                    logger.LogInformation("[LevelUp] {Name} will not learn {Move}", pokemon.Name, newMove.Name);
                }
                else
                {
                    await ReplaceEvolutionMoveAsync(state.Bot.State, Tap(state.Bot, ct), moveId, logger, ct);
                    logger.LogInformation("[LevelUp] {Name} forgot {Forgotten} and learned {Move}", pokemon.Name, metadataService.GetPokemonMoveMetadata(pokemon.Moves[moveId].Id).Name, newMove.Name);
                    ApplyLearnedMove(pokemon, moveId, newMove);
                }
            }
            return pokemon;
        }

        internal static async Task PassStatBoxesAsync(IGameStateReader game, Func<string, Task> tap, ILogger logger, CancellationToken ct)
        {
            await PressAtPromptAsync(game, tap, GameStateWait.MenuWait + "T.A", StatBoxesPrompt, logger, ct);
            await GameStateWait.UntilAsync(game, $"prompt {StatBoxesTotalsPrompt}", s => s.Screen is GameScreen.BattleExpPrompt or GameScreen.BattleMoveLearnPrompt && s.Prompt == StatBoxesTotalsPrompt, PromptStale, logger, ct);
            await PressAtPromptAsync(game, tap, GameStateWait.MenuWait + "T.A", StatBoxesTotalsPrompt, logger, ct);
        }

        internal static async Task DeclineMoveAsync(IGameStateReader game, Func<string, Task> tap, ILogger logger, CancellationToken ct)
        {
            await PressAtYesNoAsync(game, tap, "S.DoNotLearn", ForgetAMovePrompt, logger, ct);
            await PressAtYesNoAsync(game, tap, "S.DoNotLearnComplete", GiveUpLearningPrompt, logger, ct);
        }

        // The screen's state cannot be read, so the slot-and-Forget pair must be safe to repeat: Forget at (32,172) is
        // in the confirm page's rect (y 152-191, x 0-207) and outside every list-page hitbox; (104,172) hits a row.
        internal static async Task ReplaceMoveAsync(IGameStateReader game, Func<string, Task> tap, int slot, ILogger logger, CancellationToken ct)
        {
            await PressAtYesNoAsync(game, tap, "S.NewMove", ForgetAMovePrompt, logger, ct);
            await GameStateWait.UntilAsync(game, $"prompt {ChooseMoveToForgetPrompt}", s => s.Screen is GameScreen.BattleExpPrompt or GameScreen.BattleMoveLearnPrompt && s.Prompt == ChooseMoveToForgetPrompt, PromptStale, logger, ct);
            await PressAtPromptAsync(game, tap, $"{GameStateWait.MenuWait}S.New{MoveShorthands[slot]};W.20;S.32.172.5", ChooseMoveToForgetPrompt,
                ForgetScreenPressConfirm, ForgetScreenPressAttempts, logger, ct);
            await GameStateWait.UntilAsync(game, "the learned messages", s => s is not { Screen: GameScreen.BattleScript, Script: 276 }, LearnedMessagesStale, logger, ct);
        }

        internal static async Task EvolveAsync(IGameStateReader game, Func<string, Task> tap, ILogger logger, CancellationToken ct)
        {
            await PressAtEvolutionStateAsync(game, tap, "T.A", EvolutionWhatPrompt, logger, ct);
            await PressAtEvolutionStateAsync(game, tap, "T.A", EvolvedPrompt, logger, ct);
        }

        internal static async Task ReachEvolutionForgetPromptAsync(IGameStateReader game, Func<string, Task> tap, ILogger logger, CancellationToken ct)
        {
            await PressAtEvolutionStateAsync(game, tap, "T.A", WantsToLearnPrompt, logger, ct);
            await PressAtEvolutionStateAsync(game, tap, "T.A", KnowsFourMovesPrompt, logger, ct);
            await GameStateWait.UntilAsync(game, $"evolution state {EvolutionForgetAMovePrompt}",
                s => s.Screen == GameScreen.Evolution && s.Prompt == EvolutionForgetAMovePrompt, PromptStale, logger, ct);
        }

        // The bottom button (keep old moves) at "should a move be deleted?", then Yes at "stop trying to teach?".
        internal static async Task DeclineEvolutionMoveAsync(IGameStateReader game, Func<string, Task> tap, ILogger logger, CancellationToken ct)
        {
            await PressAtPromptAsync(game, tap, GameStateWait.MenuWait + "S.125.125.5", EvolutionForgetAMovePrompt, logger, ct);
            await GameStateWait.UntilAsync(game, $"evolution state {StopTeachingPrompt}",
                s => s.Screen == GameScreen.Evolution && s.Prompt == StopTeachingPrompt, PromptStale, logger, ct);
            await PressAtPromptAsync(game, tap, GameStateWait.MenuWait + "T.A", StopTeachingPrompt, EvolutionPressConfirm, EvolutionPressAttempts, logger, ct);
            await PressAtEvolutionStateAsync(game, tap, "T.A", DidNotLearnPrompt, logger, ct);
        }

        // The top button (forget a move) at "should a move be deleted?", then the slot's row and Forget in the summary.
        internal static async Task ReplaceEvolutionMoveAsync(IGameStateReader game, Func<string, Task> tap, int slot, ILogger logger, CancellationToken ct)
        {
            await PressAtPromptAsync(game, tap, GameStateWait.MenuWait + "S.125.75.5", EvolutionForgetAMovePrompt, logger, ct);
            await GameStateWait.UntilAsync(game, "the forget-move list",
                s => s is { Screen: GameScreen.Evolution, Prompt: EvolutionForgetMoveList, SummaryState: SummaryMoveList }, PromptStale, logger, ct);

            // The row touch moves the app to the confirm in the same frame.
            string row = $"{GameStateWait.MenuWait}S.Evo{MoveShorthands[slot]}.5";
            int presses = 0;
            GameSnapshot left = await GameStateWait.PressUntilAsync(game, () => { presses++; return tap(row); },
                $"summary state {SummaryConfirm}", s => s is { Screen: GameScreen.Evolution, Prompt: EvolutionForgetMoveList, SummaryState: SummaryConfirm },
                PromptPressConfirm, PromptPressAttempts, ct,
                dropped: s => s is { Screen: GameScreen.Evolution, Prompt: EvolutionForgetMoveList, SummaryState: SummaryMoveList });
            logger.LogInformation("[LevelUp] {Macro} at summary state {SummaryState} after {Presses} press(es): {Left}", row, SummaryMoveList, presses, left);

            // The app fades out and frees itself (about 0.55 s) before evo.state leaves 23, so a retry lands only on
            // the button or the fade.
            presses = 0;
            string forget = GameStateWait.MenuWait + "S.64.168.5";
            left = await GameStateWait.PressUntilAsync(game, () => { presses++; return tap(forget); },
                $"evolution state {EvolutionForgetMoveList} to close", s => s is { Screen: GameScreen.Evolution, Prompt: not EvolutionForgetMoveList },
                EvolutionPressConfirm, EvolutionPressAttempts, ct,
                dropped: s => s is { Screen: GameScreen.Evolution, Prompt: EvolutionForgetMoveList, SummaryState: SummaryConfirm });
            logger.LogInformation("[LevelUp] {Macro} at summary state {SummaryState} after {Presses} press(es): {Left}", forget, SummaryConfirm, presses, left);

            await PressAtEvolutionStateAsync(game, tap, "T.A", PoofPrompt, logger, ct);
            await PressAtEvolutionStateAsync(game, tap, "T.A", ForgotPrompt, logger, ct);
            await PressAtEvolutionStateAsync(game, tap, "T.A", AndPrompt, logger, ct);
            await PressAtEvolutionStateAsync(game, tap, "T.A", EvolutionLearnedPrompt, logger, ct);
        }

        // Never pressed in the evolving animation (state 8): B there cancels it. A press while the text draws is lost,
        // so it waits for the arrow; the state leaves after a 30 or 40 frame countdown from the slot going NULL.
        private static async Task PressAtEvolutionStateAsync(IGameStateReader game, Func<string, Task> tap, string macro, int state, ILogger logger, CancellationToken ct)
        {
            GameSnapshot ready = await GameStateWait.UntilAsync(game, $"evolution state {state} at the arrow",
                s => s.Screen == GameScreen.Evolution && s.Prompt == state && (s.TextPrinter is null || s.AtTextArrow()), PromptStale, logger, ct);
            if (ready.TextPrinter is null)
            {
                await PressAtPromptAsync(game, tap, GameStateWait.MenuWait + macro, state, EvolutionPressConfirm, EvolutionPressAttempts, logger, ct);
                return;
            }
            int presses = 0;
            GameSnapshot left = await GameStateWait.PressUntilAsync(game, () => { presses++; return tap(macro); },
                $"evolution state {state}'s printer to close", s => s.Prompt != state || s.TextPrinter is null,
                PromptPressConfirm, PromptPressAttempts, ct, dropped: s => s.Prompt == state && s.AtTextArrow());
            logger.LogInformation("[LevelUp] {Macro} at prompt {Prompt} (printer {Printer}) after {Presses} press(es): {Left}", macro, state, ready.TextPrinter, presses, left);
            await GameStateWait.UntilAsync(game, $"evolution state {state} to end", s => s.Prompt != state, PromptStale, logger, ct);
        }

        private static Task PressAtPromptAsync(IGameStateReader game, Func<string, Task> tap, string macro, int prompt, ILogger logger, CancellationToken ct)
            => PressAtPromptAsync(game, tap, macro, prompt, PromptPressConfirm, PromptPressAttempts, logger, ct);

        // The battle's Yes/No menus (21, 34) are built only once the question has printed (ov12_0225FA44); a touch
        // while it draws only speeds the text, so the press waits for the printer to be seen and then to clear.
        private static async Task PressAtYesNoAsync(IGameStateReader game, Func<string, Task> tap, string macro, int prompt, ILogger logger, CancellationToken ct)
        {
            await GameStateWait.WaitForPrinterSeenThenClearedAsync(game, $"prompt {prompt}",
                s => s.Screen == GameScreen.BattleMoveLearnPrompt && s.Prompt == prompt, QuestionPrintStart, PromptStale, logger, ct);
            await PressAtPromptAsync(game, tap, GameStateWait.BattleMenuWait + macro, prompt, logger, ct);
        }

        private static async Task PressAtPromptAsync(
            IGameStateReader game, Func<string, Task> tap, string macro, int prompt, TimeSpan confirm, int attempts, ILogger logger, CancellationToken ct)
        {
            int presses = 0;
            GameSnapshot left = await GameStateWait.PressUntilAsync(game, () => { presses++; return tap(macro); },
                $"prompt {prompt} to close", s => s.Prompt != prompt, confirm, attempts, ct);
            logger.LogInformation("[LevelUp] {Macro} at prompt {Prompt} after {Presses} press(es): {Left}", macro, prompt, presses, left);
        }

        private static Func<string, Task> Tap(IBot bot, CancellationToken ct) => async macro =>
        {
            bot.RunMacroString(macro);
            await bot.WaitForMacroAsync(ct);
        };

        // Memory cannot confirm a learn while its dialogue or the evolution screen is up, so the decision is recorded.
        private static void ApplyLearnedMove(PokemonData pokemon, int slot, PokemonLevelUpMoveMetadata newMove)
        {
            if (slot == 0)
            {
                pokemon.Move1 = (ushort)newMove.Id;
            }
            else if (slot == 1)
            {
                pokemon.Move2 = (ushort)newMove.Id;
            }
            else if (slot == 2)
            {
                pokemon.Move3 = (ushort)newMove.Id;
            }
            else if (slot == 3)
            {
                pokemon.Move4 = (ushort)newMove.Id;
            }
        }

        private static int FirstOpenMoveSlot(PokemonData pokemon)
        {
            var moves = pokemon.Moves;
            for (int i = 0; i < moves.Length; i++)
            {
                if (moves[i].Id == 0)
                {
                    return i;
                }
            }
            return -1;
        }

        private void ProcessEvolutions(PokemonData levelUp, PokemonMetadata metadata, GameState state, PokemonBattleState battleState)
        {
            // The parser creates this key only for a pre-evolution, so a fully evolved Pokemon has none.
            if (!metadata.EvolutionDetails.TryGetValue(state.Profile.Flavor, out var evolutionDetails))
            {
                return;
            }
            foreach(var evoDetails in evolutionDetails)
            {
                if(WillEvolve(levelUp, evoDetails, battleState))
                {
                    if(state.PendingEvolutions.ContainsKey((levelUp.PID, levelUp.Species)))
                    {
                        state.PendingEvolutions[(levelUp.PID, levelUp.Species)] = evoDetails;
                    }
                    else
                    {
                        state.PendingEvolutions.Add((levelUp.PID, levelUp.Species), evoDetails);
                    }
                }
            }
        }

        internal static bool WillEvolve(PokemonData levelUp, EvolutionMetadata evolutionMetadata, PokemonBattleState battleState)
        {
            if(evolutionMetadata.MinLevel is not null && levelUp.Level < evolutionMetadata.MinLevel)
            {
                return false;
            }
            if(evolutionMetadata.HeldItemId is not null && levelUp.HeldItem != evolutionMetadata.HeldItemId)
            {
                return false;
            }
            if(evolutionMetadata.TyrogueValue is not null)
            {
                if(evolutionMetadata.TyrogueValue == -1 && levelUp.Attack < levelUp.Defense)
                {
                    return true;
                }
                else if(evolutionMetadata.TyrogueValue == 0 && levelUp.Attack == levelUp.Defense)
                {
                    return true;
                }
                else if(evolutionMetadata.TyrogueValue == 1 && levelUp.Attack > levelUp.Defense)
                {
                    return true;
                }
            }
            DateTime date = DateTime.Now;
            bool isNight = date.Hour >= 20 || date.Hour < 4;
            if (evolutionMetadata.IsDay is not null && evolutionMetadata.IsDay.Value && isNight)
            {
                return false;
            }
            if(evolutionMetadata.IsNight is not null && evolutionMetadata.IsNight.Value && !isNight)
            {
                return false;
            }
            if(evolutionMetadata.PartySpeciesId is not null && battleState.PartyPokemon.Where(x => x.Species == evolutionMetadata.PartySpeciesId.Value).Count() == 0)
            {
                return false;
            }
            if(evolutionMetadata.KnownMoveId is not null && levelUp.Moves.Where(x => x.Id == evolutionMetadata.KnownMoveId.Value).Count() == 0)
            {
                return false;
            }
            if(evolutionMetadata.Gender is not null && levelUp.Gender != evolutionMetadata.Gender.Value)
            {
                return false;
            }
            if(evolutionMetadata.MinHappiness is not null && levelUp.Happiness < evolutionMetadata.MinHappiness)
            {
                return false;
            }
            if(evolutionMetadata.MinBeauty is not null && levelUp.Beauty < evolutionMetadata.MinBeauty)
            {
                return false;
            }
            return true;
        }

        public async Task WaitForLevelUpOrField(GameState state, CancellationToken ct)
        {
            GameSnapshot next = await GameStateWait.UntilAsync(state.Bot.State, "level-up or field",
                s => s.Screen is GameScreen.BattleExpPrompt or GameScreen.FieldFree or GameScreen.FieldTask
                    || (s.Screen == GameScreen.Evolution && state.PendingEvolutions.Count > 0), PromptStale, logger, ct);
            if (next.Screen == GameScreen.BattleExpPrompt)
            {
                state.SwapState(EventState.LevelUp);
            }
            else if (next.Screen == GameScreen.Evolution)
            {
                state.SwapState(EventState.EvolutionInit);
            }
            else
            {
                state.SwapState(EventState.BattleComplete);
            }
            logger.LogInformation("{State}", state.State.Peek().ToString());
        }

        internal static PokemonData? GetLevelUp(PokemonBattleState oldState, PokemonBattleState? newState)
        {
            if(newState is null)
            {
                return null;
            }
            for(int i = 0; i < Math.Min(oldState.PartyPokemon.Count, newState.PartyPokemon.Count); i++)
            {
                if (newState.PartyPokemon[i].Level > oldState.PartyPokemon[i].Level)
                {
                    return newState.PartyPokemon[i];
                }
            }
            return null;
        }
    }
}
