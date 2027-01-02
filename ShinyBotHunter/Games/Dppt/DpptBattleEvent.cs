using System.Diagnostics;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Dppt
{
    public class DpptBattleEvent : AbstractBotEvent<GameState>
    {
        // With no B the opening is one unchanged snapshot from state 9 to the menu: 12.9 s, and 1.9 s more for a shiny.
        private static readonly TimeSpan Stale = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ChecksumWindow = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan TouchConfirm = TimeSpan.FromSeconds(1);

        private const string LogName = "DpptBattle";
        private const byte MenuUp = 1;

        private const int UseNextPokemon = 231;
        private const int BattleLost = 5;
        private const int UseNextPokemonButtons = 16;
        private const int ChooseAPokemonCursor = 20;
        private const int MaxSwitches = 3;

        private static readonly int[] ScriptCursorHops = [0x00, 0x04, 0x1C, 0x30, 0xB4];
        private static readonly string[] MoveTouches = ["S.64.50.3", "S.192.50.3", "S.64.110.3", "S.192.110.3"];
        private static readonly string[] SwitchMacros = ["SwitchToPartySlotTwo", "SwitchToPartySlotThree", "SwitchToPartySlotFour", "SwitchToPartySlotFive", "SwitchToPartySlotSix"];

        private const string NotLogged = "The wild Pokémon was not logged, and it may be shiny. Resume will neither record nor save a catch: "
            + "if you catch it, save by hand before you press Resume.";

        private readonly PokemonPersistenceService persistence;
        private readonly ShinyAlertService alerts;
        private readonly PokemonMetadataService metadata;
        private readonly Func<PokemonBattleState, int> pickMove;
        private readonly Func<PokemonData, PokemonLevelUpMoveMetadata, Task<int>> decideMove;
        private readonly DpptPointerService addresses;
        private readonly ILogger<DpptBattleEvent> logger;

        public DpptBattleEvent(PokemonPersistenceService persistence, ShinyAlertService alerts, PokemonMetadataService metadata,
            Func<PokemonBattleState, int> pickMove, Func<PokemonData, PokemonLevelUpMoveMetadata, Task<int>> decideMove, DpptPointerService addresses,
            ILogger<DpptBattleEvent> logger)
        {
            this.persistence = persistence;
            this.alerts = alerts;
            this.metadata = metadata;
            this.pickMove = pickMove;
            this.decideMove = decideMove;
            this.addresses = addresses;
            this.logger = logger;
        }

        public override async Task<GameState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            await RunAsync(state, addresses, persistence.AddEncounterAsync, p => alerts.NotifyTargetFoundAsync(p),
                s => alerts.NotifyStopAsync(s), pickMove, metadata.GetPokemonMoveMetadata, decideMove, Stale, ChecksumWindow, TouchConfirm,
                DpptLevelUp.Stale, logger, cancellationToken);
            return state;
        }

        internal static async Task<string?> RunAsync(GameState state, DpptPointerService addresses,
            Func<PersistPokemonData, Task> addEncounter, Func<PersistPokemonData, Task> notifyTargetFound, Func<string, Task> notifyStop,
            Func<PokemonBattleState, int> pickMove, Func<int, PokemonMoveMetadata> moveMetadata,
            Func<PokemonData, PokemonLevelUpMoveMetadata, Task<int>> decideMove,
            TimeSpan stale, TimeSpan checksumWindow, TimeSpan touchConfirm, TimeSpan turnStale, ILogger logger, CancellationToken ct)
        {
            IBot bot = state.Bot;
            GameSnapshot start = await bot.State.ReadAsync(ct);
            if (DpptFieldScript.IsTrainerChallenge(start, addresses))
            {
                (int map, int x, int y) = start.Tile!.Value;
                return await StopAsync(state, $"a trainer challenged the player on {bot.Profile.Maps!.GetMapLookup(map).Place} ({x}, {y}).", notifyStop, logger);
            }

            Stopwatch battleTime = Stopwatch.StartNew();
            bool logged = false;
            string mashB = MacroRegistry.Instance.GetMacro(bot.GameFlavor, "MashB");
            try
            {
                GameSnapshot menu = await GameStateWait.RepeatUntilAsync(bot, mashB,
                    () => GameStateWait.UntilAsync(bot.State, "the battle menu", s => s.Screen == GameScreen.BattleMenu, stale, logger, ct));
                await bot.WaitForMacroAsync(ct);

                ChainBlockRequest[] setup =
                [
                    new(addresses.FieldSystem, addresses.BattleSetupFlagsHops, 4),
                    new(addresses.FieldSystem, addresses.WildPartyHops, 4 + addresses.PartyPokemonSize),
                ];
                PokemonData Wild(ChainBlockResult[] blocks) => bot.Profile.Parser.Parse(blocks[1].Bytes[4..])!;
                (bool read, ChainBlockResult[] battle) = await GameStateWait.TryUntilAsync(() => bot.ReadChainBlocksAsync(setup, ct: ct),
                    b => b.All(Ok) && (!IsOneWild(b) || !Wild(b).IsCorrupt), null, null, ct, deadline: checksumWindow);
                if (!read)
                {
                    string cause = !Ok(battle[0]) ? $"the setup flags did not read ({Failure(battle[0])})"
                        : !Ok(battle[1]) ? $"the wild party did not read ({Failure(battle[1])})"
                        : "its record failed its checksum";
                    return await StopAsync(state, $"the wild Pokémon could not be read in {checksumWindow.TotalSeconds:0} s: {cause}. {NotLogged}", notifyStop, logger);
                }
                if (!IsOneWild(battle))
                {
                    return await StopAsync(state, $"this is not a battle with one wild Pokémon: the setup flags read 0x{SetupFlags(battle):X} "
                        + $"and the wild party count reads {WildCount(battle)}. {NotLogged}", notifyStop, logger);
                }

                PokemonData wild = Wild(battle);
                logger.LogInformation("[DpptBattle] {Name} Lv {Level} PID {Pid:X8} shiny {IsShiny}", wild.Name, wild.Level, wild.PID, wild.IsShiny);
                bool isTarget = await OrchestratorEvent.LogEncounterAndAskTargetAsync(state, wild, addEncounter, notifyTargetFound, logger);
                logged = true;
                if (isTarget)
                {
                    logger.LogInformation("[DpptBattle] a target: waiting at the battle menu, nothing pressed");
                    return null;
                }

                if (state.TrainType != TrainType.None)
                {
                    return await TrainAsync(state, menu, addresses, notifyStop, pickMove, moveMetadata, decideMove, battleTime, checksumWindow, touchConfirm, turnStale, logger, ct);
                }

                (string? refused, string answered, int touches) = await TouchRunAsync(bot, addresses, touchConfirm, logger, ct);
                if (refused is not null)
                {
                    return await StopAsync(state, refused, notifyStop, logger);
                }

                GameSnapshot end = await GameStateWait.RepeatUntilAsync(bot, mashB,
                    () => GameStateWait.UntilAsync(bot.State, "the free field after Run",
                        s => s.Screen is GameScreen.FieldFree or GameScreen.BattleMenu, stale, logger, ct));
                await bot.WaitForMacroAsync(ct);
                if (end.Screen == GameScreen.BattleMenu)
                {
                    return await StopAsync(state, EscapeFailed(answered), notifyStop, logger);
                }
                logger.LogInformation("[DpptBattle] battle over: {Ms} ms, touches sent: {Touches}", battleTime.ElapsedMilliseconds, touches);
                state.SwapState(EventState.BattleComplete);
                return null;
            }
            catch (GameStateTimeoutException ex)
            {
                return await StopAsync(state, logged ? $"{ex.Message}." : $"{ex.Message}. {NotLogged}", notifyStop, logger);
            }
        }

        private static async Task<string?> TrainAsync(GameState state, GameSnapshot menu, DpptPointerService addresses, Func<string, Task> notifyStop,
            Func<PokemonBattleState, int> pickMove, Func<int, PokemonMoveMetadata> moveMetadata,
            Func<PokemonData, PokemonLevelUpMoveMetadata, Task<int>> decideMove, Stopwatch battleTime,
            TimeSpan readWindow, TimeSpan touchConfirm, TimeSpan turnStale, ILogger logger, CancellationToken ct)
        {
            IBot bot = state.Bot;
            int slot = state.TrainType == TrainType.Switch ? state.SwitchSlot!.Value - 1 : 0;
            bool switched = state.TrainType != TrainType.Switch;
            int switches = 0;

            async Task<(string? Run, int? Move)> DecideAsync()
            {
                if (state.BattleMode == BattleMode.Flee) return ("the hunt only runs from battles here", null);
                PokemonBattleState battle;
                try
                {
                    battle = await DpptBattleReader.ReadStateAsync(bot, addresses, readWindow, ct);
                }
                catch (GameStateTimeoutException ex)
                {
                    return (ex.Message, null);
                }
                if (slot >= battle.PartyPokemon.Count || battle.PartyPokemon[slot].HP == 0) return ($"party slot {slot + 1} is empty or fainted", null);
                BattlePokemon ours = battle.ActivePokemon;
                if (!switched)
                {
                    if (ours.PID != battle.PartyPokemon[slot].PID)
                    {
                        return switches < MaxSwitches ? (null, null) : ($"{switches} switches to slot {slot + 1} did not land", null);
                    }
                    switched = true;
                    logger.LogInformation("[DpptBattle] switched: battler 0 is {Name}, try {Try}", ours.Pokemon.Name, switches);
                }
                if (BattleReadiness.IsTooHurtToFight(ours.HP, ours.MaxHP)) return ($"{ours.Pokemon.Name} is at {ours.HP} of {ours.MaxHP} HP", null);
                if (!ours.Moves.Any(m => m.Id > 0 && m.PP > 0 && moveMetadata(m.Id).IsDamageMove)) return ($"{ours.Pokemon.Name} has no PP on a damaging move", null);
                int move = pickMove(battle);
                if (move == -1) return ("no move does damage", null);
                logger.LogInformation("[DpptBattle] move {Move} {Name}, HP {Hp}/{MaxHp}, wild HP {WildHp}", move + 1, moveMetadata(ours.Moves[move].Id).Name, ours.HP, ours.MaxHP, battle.EnemyPokemon.HP);
                return (null, move);
            }

            async Task<GameSnapshot> WaitForTurnAsync(string input)
            {
                try
                {
                    return await DpptLevelUp.RunAsync(bot, addresses,
                        s => s.Screen is GameScreen.FieldFree or GameScreen.BattleMenu || AsksForNextPokemon(s) || s is { Screen: GameScreen.BattleScript, Script: BattleLost },
                        moveMetadata, decideMove, turnStale, DpptLevelUp.Confirm, logger, ct);
                }
                catch (GameStateTimeoutException ex)
                {
                    throw new GameStateTimeoutException($"{ex.WaitingFor} after {input}", ex.Last);
                }
            }

            string menuWait = "W.25;";
            GameSnapshot end = menu;
            while (end.Screen == GameScreen.BattleMenu)
            {
                (string? run, int? move) = await DecideAsync();
                if (run is not null)
                {
                    logger.LogInformation("[DpptBattle] running: {Reason}", run);
                    (string? refused, string answered, _) = await TouchRunAsync(bot, addresses, touchConfirm, logger, ct);
                    if (refused is not null)
                    {
                        return await StopAsync(state, refused, notifyStop, logger);
                    }
                    end = await WaitForTurnAsync("the touch on RUN");
                    if (end.Screen == GameScreen.BattleMenu)
                    {
                        return await StopAsync(state, EscapeFailed(answered), notifyStop, logger);
                    }
                }
                else if (move is null)
                {
                    switches++;
                    logger.LogInformation("[DpptBattle] switch to slot {Slot}, try {Try}", slot + 1, switches);
                    end = await GameStateWait.PressThenAsync(bot, MacroRegistry.Instance.GetMacro(bot.GameFlavor, SwitchMacros[slot - 1]),
                        () => WaitForTurnAsync($"the switch to slot {slot + 1}"), ct);
                }
                else
                {
                    (GameSnapshot list, _) = await GameStateWait.PressConfirmedAsync(bot, bot.State, $"{menuWait}S.128.84.3", "the touch on FIGHT", "the move list", end,
                        s => s.Screen == GameScreen.BattleMoveList, touchConfirm, turnStale, logger, ct, LogName);
                    string what = $"the touch on move {move + 1}";
                    await GameStateWait.PressConfirmedAsync(bot, bot.State, GameStateWait.MenuWait + MoveTouches[move!.Value], what, "the move list closing", list,
                        s => s.Screen != GameScreen.BattleMoveList, touchConfirm, turnStale, logger, ct, LogName);
                    end = await WaitForTurnAsync(what);
                }
                menuWait = "W.12;";
            }

            if (AsksForNextPokemon(end))
            {
                if (state.State.Contains(EventState.GoToPokemonCenter))
                {
                    PokemonBattleState battle = await DpptBattleReader.ReadStateAsync(bot, addresses, readWindow, ct);
                    if (battle.PartyPokemon.Any(p => p.HP == 0 && p.PID != battle.ActivePokemon.PID))
                    {
                        return await StopAsync(state, "a second Pokémon fainted before the heal, and the game asks \"Use next Pokémon?\".", notifyStop, logger);
                    }
                }
                if (!await FleeAsync(bot, addresses, end, touchConfirm, turnStale, logger, ct))
                {
                    return await StopAsync(state, "our Pokémon fainted and the one Flee failed: the game shows \"Choose a Pokémon\".", notifyStop, logger,
                        "send out a Pokémon and finish the battle by hand");
                }
            }
            else if (end.Screen == GameScreen.BattleScript)
            {
                return await StopAsync(state, "the battle was lost: the game goes to a black screen and then to the last Pokémon Center.", notifyStop, logger,
                    "press A through the black screen and the nurse, and walk back to the hunting spot");
            }
            logger.LogInformation("[DpptBattle] battle over: {Ms} ms", battleTime.ElapsedMilliseconds);
            state.SwapState(EventState.BattleComplete);
            return null;
        }

        private static bool AsksForNextPokemon(GameSnapshot s) => s is { Screen: GameScreen.BattleScript, Script: UseNextPokemon };

        private static async Task<bool> FleeAsync(IBot bot, DpptPointerService addresses, GameSnapshot question, TimeSpan touchConfirm, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            await DpptLevelUp.WaitForBottomScreenAsync(bot, addresses, UseNextPokemonButtons, "the buttons at \"Use next Pokémon?\"", stale, ct);
            await GameStateWait.PressConfirmedAsync(bot, bot.State, "S.128.120.3", "the touch on Flee", "the question leaving", question,
                s => !AsksForNextPokemon(s), touchConfirm, stale, logger, ct, LogName);

            ChainBlockRequest[] cursor = [new(addresses.FieldSystem, ScriptCursorHops, 4)];
            var (ended, last) = await GameStateWait.TryUntilAsync(async () =>
            {
                GameSnapshot seen = await bot.State.ReadAsync(ct);
                if (!AsksForNextPokemon(seen)) return (Seen: seen, Failed: false);
                ChainBlockResult read = (await bot.ReadChainBlocksAsync(cursor, ct: ct))[0];
                return (Seen: seen, Failed: Ok(read) && BitConverter.ToInt32(read.Bytes, 0) == ChooseAPokemonCursor);
            }, r => r.Failed || r.Seen.Screen == GameScreen.FieldFree, stale, null, ct);
            return ended ? !last.Failed : throw new GameStateTimeoutException("the free field after the touch on Flee", last.Seen);
        }

        private static async Task<(string? Refused, string Answered, int Touches)> TouchRunAsync(IBot bot, DpptPointerService addresses, TimeSpan touchConfirm, ILogger logger, CancellationToken ct)
        {
            // The raw menu byte shows whether the touch landed; the snapshot also leaves the menu on the command or an unread block.
            ChainBlockRequest[] menu = [new(addresses.FieldSystem, addresses.BattleMenuHops, 1)];
            (bool taken, ChainBlockResult menuByte, int touches) = await GameStateWait.TryPressUntilAsync(bot,
                MacroRegistry.Instance.GetMacro(bot.GameFlavor, "BattleRun"), async () => (await bot.ReadChainBlocksAsync(menu, ct: ct))[0],
                b => Ok(b) && b.Bytes[0] != MenuUp, touchConfirm, attempts: 2, ct, dropped: b => Ok(b) && b.Bytes[0] == MenuUp);
            if (!taken)
            {
                return ($"the touch on RUN was not taken: the battle menu byte "
                    + $"{(Ok(menuByte) ? $"still reads {menuByte.Bytes[0]}" : $"did not read ({Failure(menuByte)})")} (touches sent: {touches}).", "", touches);
            }
            string answered = $"{(touches == 2 ? $"{MenuUp} -> {MenuUp}, then " : "")}{MenuUp} -> {menuByte.Bytes[0]}";
            logger.LogInformation("[DpptBattle] BattleRun taken: the menu byte {Answered} (touches sent: {Touches})", answered, touches);
            return (null, answered, touches);
        }

        private static string EscapeFailed(string answered) => $"the escape failed: the battle menu came back after the touch on RUN was taken ({answered}).";

        private static bool Ok(ChainBlockResult block) => block.Status == ChainBlockStatus.Ok;

        private static string Failure(ChainBlockResult block) => $"{block.Status} at hop {block.Hop}";

        private static uint SetupFlags(ChainBlockResult[] battle) => BitConverter.ToUInt32(battle[0].Bytes, 0);

        private static int WildCount(ChainBlockResult[] battle) => BitConverter.ToInt32(battle[1].Bytes, 0);

        private static bool IsOneWild(ChainBlockResult[] battle) => SetupFlags(battle) == 0 && WildCount(battle) == 1;

        private static async Task<string> StopAsync(GameState state, string reason, Func<string, Task> notifyStop, ILogger logger,
            string byHand = "finish the battle by hand")
        {
            string sentence = $"{state.Bot.GameFileName}: {reason} The hunt is waiting: {byHand}, then press Resume.";
            logger.LogWarning("[DpptBattle] stopped: {Sentence}", sentence);
            state.SwapState(EventState.Waiting);
            state.StoppedForTrainer = true;
            await OrchestratorEvent.TellAsync(notifyStop, sentence, logger);
            return sentence;
        }
    }
}
