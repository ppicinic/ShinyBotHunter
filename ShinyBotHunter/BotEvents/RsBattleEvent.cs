using System.Diagnostics;
using ShinyBotHunter.Bot;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.BattlePokemonParser;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.BotEvents
{
    // The readings: docs/research/rs-wild-encounter.md (the flee) and rs-navigation-and-training.md (training).
    public class RsBattleEvent : AbstractBotEvent<GameState>
    {
        internal const string NotWild = SpinEncounterEvent.NotAWildBattle;
        internal const string Fainted = "The first Pokémon fainted.";
        internal const string Trapped = "Could not run from this battle.";
        internal const string Corrupt = "The wild Pokémon's record failed its checksum for 2 s.";
        internal const string RunFailed = "A Pokémon fainted, and running from the battle failed after the fastest Pokémon left was sent out.";
        internal const string NoneAlive = "A Pokémon fainted, and the party menu read showed none able to battle.";

        // In order: the battle bit after the field leaves free; the snapshot unchanged in battle; re-reads of a record
        // failing its checksum; the cursor short of RUN before the missing press is sent.
        private static readonly TimeSpan BattleStartStale = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan Stale = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ChecksumWindow = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan CursorWait = TimeSpan.FromSeconds(1);

        // Presses on RUN in one battle before it counts as a trap: the escape chance rises with each try.
        internal const int MaxRunPresses = 12;

        // As HGSS's MaxSwitchAttempts; a try is action menu to action menu with 0x02024A6A off the battler's slot.
        private const int MaxSwitchTries = 3;

        // The two halves of BattleCursorToRun, each sent alone to a cursor the other already moved; a test pins them.
        internal const string Right = "H.Right.2";
        internal const string Down = "H.Down.2";

        internal const string Up = "H.Up.2";
        internal const string Left = "H.Left.2";
        internal const string B = "H.B.2";

        // gBattleTypeFlags: wild, trainer, Safari Zone.
        private const ushort WildBattle = 0x0004;
        private const ushort TrainerBattle = 0x0008;
        private const ushort SafariBattle = 0x0080;

        // gMain.inBattle's bit in the InBattle byte; the script status with no script running; trainer flag 0x500 + id.
        private const byte InBattleBit = 0x02;
        private const byte NoScript = 2;
        private const int TrainerFlagBase = 0x500;

        // The action cursor on FIGHT, on POKéMON and on RUN.
        private const int FightCursor = 0;
        private const int PokemonCursor = 2;
        private const int RunCursor = 3;

        // A party record's current HP: pokeruby struct Pokemon.hp, Gen3PokemonParser's HpOffset.
        private const int LeadHpOffset = 0x56;

        private readonly PokemonPersistenceService persistence;
        private readonly ShinyAlertService alerts;
        private readonly LegalityService legality;
        private readonly PokemonMetadataService metadata;
        private readonly Func<PokemonBattleState, int> pickMove;
        private readonly Func<PokemonData, PokemonLevelUpMoveMetadata, Task<int>> decideMove;
        private readonly ILogger<RsBattleEvent> logger;

        // pickMove and decideMove reach the damage calculator and Discord only when called: flee-only builds neither.
        public RsBattleEvent(PokemonPersistenceService persistence, ShinyAlertService alerts, LegalityService legality,
            PokemonMetadataService metadata, Func<PokemonBattleState, int> pickMove,
            Func<PokemonData, PokemonLevelUpMoveMetadata, Task<int>> decideMove, ILogger<RsBattleEvent> logger)
        {
            this.persistence = persistence;
            this.alerts = alerts;
            this.legality = legality;
            this.metadata = metadata;
            this.pickMove = pickMove;
            this.decideMove = decideMove;
            this.logger = logger;
        }

        public override async Task<GameState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            // The seek hands over a lock that has lasted SeekLockHandOff, so a lock that is not a trainer waits for the
            // battle bit only for what is left of 15 s from the lock.
            RsPointerService addresses = (RsPointerService)state.Bot.Addresses;
            IGameStateReader? trainingReader = state.BattleMode == BattleMode.Battle ? new RsStateReader(state.Bot, addresses, trainingReads: true) : null;
            await RunAsync(state, addresses, trainingReader, persistence.AddEncounterAsync, p => alerts.NotifyTargetFoundAsync(p),
                s => alerts.NotifyStopAsync(s),
                raw => legality.Analyze(raw, GameFlavor.RS), pickMove, metadata.GetPokemonMoveMetadata, decideMove,
                BattleStartStale, BattleStartStale - state.Bot.Profile.SeekLockHandOff!.Value,
                Stale, ChecksumWindow, CursorWait, logger, cancellationToken);
            return state;
        }

        // Null when the battle is over or parked on a target; otherwise the sentence it stopped with (Waiting).
        internal static async Task<string?> RunAsync(GameState state, RsPointerService addresses, IGameStateReader? trainingReader,
            Func<PersistPokemonData, Task> addEncounter, Func<PersistPokemonData, Task> notifyTargetFound,
            Func<string, Task> notifyStop,
            Func<byte[], LegalityResult> analyze, Func<PokemonBattleState, int> pickMove, Func<int, PokemonMoveMetadata> moveMetadata,
            Func<PokemonData, PokemonLevelUpMoveMetadata, Task<int>> decideMove,
            TimeSpan battleStart, TimeSpan afterHandOff, TimeSpan stale, TimeSpan checksumWindow,
            TimeSpan cursorWait, ILogger logger, CancellationToken ct)
        {
            IBot bot = state.Bot;
            // The entry, the trainer read, the hand-off and the battle type read go through the flee reader: its field
            // snapshot does not change while text prints, so it cannot restart their stale clocks.
            IGameStateReader reader = bot.State;
            GameSnapshot s;
            try
            {
                s = await GameStateWait.UntilAsync(reader, "the battle bit after the field left free",
                    x => x.Screen is not (GameScreen.Transitioning or GameScreen.FieldFree), battleStart, logger, ct);
                if (s.Screen == GameScreen.FieldTask)
                {
                    // A trainer's battle type is set only after a press at the speech, so it is read from the lock.
                    if (await ReadTrainerChallengeAsync(bot, addresses, logger, ct) is { } trainer)
                    {
                        return await TrainerStopAsync(state, trainer.Group, trainer.Number, $"trainer {trainer.Trainer}, {s}", notifyStop, logger);
                    }
                    s = await GameStateWait.UntilAsync(reader, "the battle bit after the field left free",
                        x => x.Screen is not (GameScreen.Transitioning or GameScreen.FieldFree or GameScreen.FieldTask), afterHandOff, logger, ct);
                }
            }
            catch (GameStateTimeoutException ex)
            {
                return Stop(state, NotWild, ex.Last.ToString(), logger);
            }
            Stopwatch battleTime = Stopwatch.StartNew();
            ChainBlockResult[] entry = await bot.ReadChainBlocksAsync(
                [new(addresses.BattleTypeFlags, [], 2), new(addresses.VBlankCounter, [], 4)], ct: ct);
            ushort flags = BitConverter.ToUInt16(entry[0].Bytes, 0);
            uint startFrame = BitConverter.ToUInt32(entry[1].Bytes, 0);
            if ((flags & TrainerBattle) != 0)
            {
                // The operator pressed at the speech before the hand-off. A trainer stop's own battle never gets here:
                // Resume after it waits for the free field.
                ChainBlockResult[] at = await bot.ReadChainBlocksAsync([new(addresses.PlayerLocation, [], 2)], ct: ct);
                return await TrainerStopAsync(state, at[0].Bytes[0], at[0].Bytes[1], $"battle type 0x{flags:X4}, {s}", notifyStop, logger);
            }
            if ((flags & WildBattle) == 0 || (flags & SafariBattle) != 0)
            {
                return Stop(state, NotWild, $"battle type 0x{flags:X4}, {s}", logger);
            }
            reader = trainingReader ?? reader;

            bool training = state.BattleMode == BattleMode.Battle;
            bool fleeing = !training;
            bool seenMenu = false;
            int runPresses = 0;
            int presses = 0;
            // Switched to until 0x02024A6A reads it at an action menu; one RunAsync is one battle (no SwitchPerformed).
            int? switchSlot = training && state.TrainType == TrainType.Switch ? state.SwitchSlot!.Value - 1 : null;
            bool switched = switchSlot is null;
            int switchTries = 0;
            // A faint with another alive (research "A battler faints: the readings"): the send-out, then one RUN.
            bool sentOut = false;
            int? runTriesBefore = null;
            try
            {
                while (true)
                {
                    // Before this battle's first menu the outcome can still be the last battle's. In the evolution
                    // scene only text waits and yes/no get presses, not its animation, first text (data[0] 2) or holds.
                    s = await GameStateWait.UntilAsync(reader,
                        "a battle message, the action menu, an evolution text wait or yes/no, Use next POKéMON?, the party menu after a faint, or the free field",
                        x => x.Screen is GameScreen.BattleMessage or GameScreen.BattleMenu or GameScreen.FieldFree or GameScreen.BattleExpPrompt
                                or GameScreen.BattleMoveLearnPrompt or GameScreen.BattleScript
                            || (x.Screen == GameScreen.Evolution && ((x.TextPrinter is int w && RsStateReader.ButtonWaits.Contains(w)) || x.Question is not null))
                            || (x.Screen == GameScreen.OtherApp && x.TaskFunction == addresses.BattlePartyMenuTask)
                            || (seenMenu && x.Outcome == BattleOutcome.Lost), stale, logger, ct);
                    Stopwatch since = Stopwatch.StartNew();
                    if (seenMenu && s.Outcome == BattleOutcome.Lost)
                    {
                        return Stop(state, Fainted, s.ToString(), logger);
                    }
                    if (s.Screen == GameScreen.FieldFree)
                    {
                        ChainBlockResult[] end = await bot.ReadChainBlocksAsync([new(addresses.VBlankCounter, [], 4)], ct: ct);
                        uint frames = BitConverter.ToUInt32(end[0].Bytes, 0) - startFrame;
                        logger.LogInformation("[RsBattle] battle over: {Frames} frames from the battle bit, {Ms} ms, "
                            + "{Presses} presses, {RunPresses} on RUN", frames, battleTime.ElapsedMilliseconds, presses, runPresses);
                        if (training)
                        {
                            ChainBlockResult[] party = await bot.ReadChainBlocksAsync(
                                [new(addresses.Anchor, [], 1), new(addresses.BattlePartyPokemon, [], 6 * Gen3PokemonParser.PartyBlockSize)], ct: ct);
                            for (int slot = 0; slot < party[0].Bytes[0]; slot++)
                            {
                                PokemonData p = bot.Profile.Parser.Parse(party[1].Bytes[(slot * Gen3PokemonParser.PartyBlockSize)..((slot + 1) * Gen3PokemonParser.PartyBlockSize)])!;
                                logger.LogInformation("[RsBattle] party after the battle: slot {Slot} {Name} ({Species}) Lv {Level} moves {Moves}",
                                    slot, p.Name, p.Species, p.Level, string.Join(",", p.Moves.Select(m => m.Id)));
                            }
                        }
                        state.SwapState(EventState.BattleComplete);
                        return null;
                    }
                    if (s.Screen == GameScreen.BattleScript)
                    {
                        // B is No, the game's own flee, confirmed by the script leaving the question. "Got away
                        // safely!" ends the battle; "Can't escape!" opens the party menu.
                        logger.LogInformation("[RsBattle] Use next POKéMON? for slot {Slot}: fleeing", s.PartyMonIndex);
                        (_, int no) = await PressConfirmedAsync(bot, reader, B, $"B (No) at Use next POKéMON? for slot {s.PartyMonIndex}",
                            "the script leaving Use next POKéMON?", s, x => x.Screen != GameScreen.BattleScript, cursorWait, stale, logger, ct);
                        presses += no;
                        fleeing = true;
                        continue;
                    }
                    if (s.Screen == GameScreen.OtherApp && s.TaskFunction == addresses.BattlePartyMenuTask)
                    {
                        // Only "Can't escape!" leads here, since SwitchAsync takes the menu it opens. "Go!" after the
                        // send-out clears by itself, with no free attack.
                        (int sent, string? noneAlive) = await SendOutFastestAsync(bot, reader, addresses, since, cursorWait, stale, logger, ct);
                        presses += sent;
                        if (noneAlive is not null)
                        {
                            // Resume waits for the free field, as after the run-failed stop.
                            string sentence = Stop(state, NoneAlive, noneAlive, logger);
                            state.StoppedForTrainer = true;
                            await notifyStop(sentence);
                            return sentence;
                        }
                        sentOut = true;
                        continue;
                    }
                    if (s.Screen == GameScreen.BattleMessage && runTriesBefore is int before && s.Outcome != BattleOutcome.Fled)
                    {
                        // The first message after the RUN that followed the send-out, outcome not 4: "Can't escape!".
                        // Nothing more is pressed; the operator finishes the battle.
                        byte after = (await bot.ReadChainBlocksAsync([new(addresses.RunTries, [], 1)], ct: ct))[0].Bytes[0];
                        string sentence = Stop(state, RunFailed, $"runTries {before} -> {after}{(after > before ? "" : " (did not rise)")}, {s}", logger);
                        // Resume waits for the free field first, as after a trainer stop.
                        state.StoppedForTrainer = true;
                        await notifyStop(sentence);
                        return sentence;
                    }
                    // The scene prints in the battle window, so its text waits are passed as a battle message's.
                    if (s.Screen == GameScreen.BattleMessage || (s.Screen == GameScreen.Evolution && s.Question is null))
                    {
                        int? window = s.TextPrinter;
                        string scene = s.Screen == GameScreen.Evolution ? $" in the evolution scene of slot {s.PartyMonIndex} at data[0] {s.Prompt}" : "";
                        presses += await PressAsync(bot, Macro("BattleAdvance"), ct);
                        GameSnapshot advanced = await GameStateWait.UntilAsync(reader, $"the battle window to leave {window}",
                            x => x.TextPrinter != window, stale, logger, ct);
                        logger.LogInformation("[RsBattle] BattleAdvance{Scene} at window {Window}, {Ms} ms: {Advanced}", scene, window, since.ElapsedMilliseconds, advanced);
                        continue;
                    }
                    if (s.Screen == GameScreen.BattleExpPrompt)
                    {
                        // One box per level and getter: page 1 is confirmed by page 2, page 2 by the counter leaving it
                        // (3, or 1 for the next box).
                        bool firstPage = s.Prompt == 1;
                        (_, int sent) = await PressConfirmedAsync(bot, reader, Macro("BattleConfirm"),
                            $"level-up box page {s.Prompt} for slot {s.PartyMonIndex}: BattleConfirm", firstPage ? "page 2" : "the box leaving page 2", s,
                            firstPage ? x => x.Screen == GameScreen.BattleExpPrompt && x.Prompt == 2 : x => !(x.Screen == GameScreen.BattleExpPrompt && x.Prompt == 2),
                            cursorWait, stale, logger, ct);
                        presses += sent;
                        continue;
                    }
                    if (s.Screen is GameScreen.BattleMoveLearnPrompt or GameScreen.Evolution)
                    {
                        // At the evolution scene's yes/no the learner is the evolving slot (data[12]) and B is sent
                        // only as the No. "Stop learning?" reached any way gets its Yes.
                        logger.LogInformation("[RsBattle] move prompt at {Snapshot}", s);
                        presses +=s.Question == RsStateReader.StopLearningQuestion
                            ? await StopLearningAsync(bot, reader, s, cursorWait, stale, logger, ct)
                            : await AnswerMovePromptAsync(bot, reader, addresses, s,
                                await AskMoveAsync(bot, addresses, s.PartyMonIndex!.Value, moveMetadata, decideMove, logger, ct), cursorWait, stale, logger, ct);
                        continue;
                    }

                    if (!switched && s.PartyMonIndex == switchSlot)
                    {
                        switched = true;
                        logger.LogInformation("[RsBattle] switch confirmed: 0x02024A6A reads {Slot} at the action menu, try {Try}", s.PartyMonIndex, switchTries);
                    }
                    else if (!switched && !fleeing && switchTries > 0)
                    {
                        logger.LogWarning("[RsBattle] switch try {Try} did not land: 0x02024A6A reads {Slot}", switchTries, s.PartyMonIndex);
                    }
                    bool toSwitch = !switched && !fleeing;
                    int? battler = !training ? null : toSwitch ? switchSlot : s.PartyMonIndex;
                    ChainBlockResult[] menu = await ReadMenuAsync(bot, addresses, battler, ct);
                    if (!seenMenu)
                    {
                        PokemonData wild = state.Bot.Profile.Parser.Parse(menu[0].Bytes)!;
                        if (wild.IsCorrupt && !(await GameStateWait.TryUntilAsync(async () =>
                            {
                                menu = await ReadMenuAsync(bot, addresses, battler, ct);
                                return wild = state.Bot.Profile.Parser.Parse(menu[0].Bytes)!;
                            }, w => !w.IsCorrupt, null, null, ct, deadline: checksumWindow)).Matched)
                        {
                            return Stop(state, Corrupt, s.ToString(), logger);
                        }
                        logger.LogInformation("[RsBattle] {Name} species {Species} Lv {Level} PV {Pid:X8} "
                            + "shiny value {ShinyValue} shiny {IsShiny}", wild.Name, wild.Species, wild.Level, wild.PID, wild.ShinyValue, wild.IsShiny);
                        // A GBA emulator can build a shiny no cartridge could (decisions/global.md): a shiny that
                        // fails PKHeX is logged as not shiny, is not a target, and is fled or fought like any other.
                        bool legal = true;
                        if (wild.IsShiny)
                        {
                            LegalityResult verdict = analyze(menu[0].Bytes);
                            legal = verdict.IsLegal;
                            if (legal)
                            {
                                logger.LogInformation("[RsBattle] legality OK   {Name} PV {Pid:X8}", wild.Name, wild.PID);
                            }
                            else
                            {
                                logger.LogInformation("[RsBattle] legality FAIL {Name} PV {Pid:X8}: logged as not shiny, {Action}{NewLine}{Report}",
                                    wild.Name, wild.PID, fleeing ? "running" : "fighting", Environment.NewLine, verdict.Report);
                            }
                        }
                        if (await OrchestratorEvent.LogEncounterAndAskTargetAsync(state, wild, addEncounter, notifyTargetFound, logger, legal))
                        {
                            logger.LogInformation("[RsBattle] a target: waiting at the action menu, nothing pressed");
                            return null;
                        }
                        seenMenu = true;
                    }
                    ushort leadHp = BitConverter.ToUInt16(menu[1].Bytes, training ? LeadHpOffset : 0);
                    if (toSwitch)
                    {
                        // HGSS's order (BattleOrchestratorEvent.DecideAction); the checks below apply once switched.
                        string? flee = leadHp == 0 ? $"the battler in slot {switchSlot} has fainted"
                            : switchTries == MaxSwitchTries ? $"the switch to slot {switchSlot} failed {MaxSwitchTries} times"
                            : null;
                        if (flee is null)
                        {
                            switchTries++;
                            presses += await SwitchAsync(bot, reader, addresses, s, switchSlot!.Value, switchTries, cursorWait, stale, logger, ct);
                            continue;
                        }
                        logger.LogInformation("[RsBattle] fleeing: {Flee}", flee);
                        fleeing = true;
                    }
                    else if (leadHp == 0)
                    {
                        return Stop(state, Fainted, s.ToString(), logger);
                    }
                    if (!fleeing)
                    {
                        // HGSS's order (BattleOrchestratorEvent.DecideAction); the party record has the live HP and PP.
                        PokemonData fighter = state.Bot.Profile.Parser.Parse(menu[1].Bytes)!;
                        PokemonData enemy = state.Bot.Profile.Parser.Parse(menu[0].Bytes)!;
                        string? flee = BattleReadiness.IsTooHurtToFight(fighter.HP, fighter.MaxHP) ? $"lead HP {fighter.HP}/{fighter.MaxHP} is too low"
                            : !fighter.Moves.Any(m => m.Id > 0 && m.PP > 0 && moveMetadata(m.Id).IsDamageMove) ? "no damaging PP"
                            : null;
                        int slot = -1;
                        if (flee is null)
                        {
                            slot = pickMove(new PokemonBattleState { ActivePokemon = ToBattlePokemon(fighter), EnemyPokemon = ToBattlePokemon(enemy) });
                            flee = slot == -1 ? "the picker found no move" : null;
                        }
                        if (flee is null)
                        {
                            Move move = fighter.Moves[slot];
                            string chosen = $"[RsBattle] move {slot} {moveMetadata(move.Id).Name} chosen by the damage picker, lead HP "
                                + $"{fighter.HP}/{fighter.MaxHP} PP {move.PP}, wild HP {enemy.HP}";
                            presses += await FightAsync(bot, reader, slot, chosen, cursorWait, stale, logger, ct);
                            continue;
                        }
                        logger.LogInformation("[RsBattle] fleeing: {Flee}", flee);
                        fleeing = true;
                    }
                    if (runPresses == MaxRunPresses)
                    {
                        return Stop(state, Trapped, s.ToString(), logger);
                    }
                    if (runPresses > 0)
                    {
                        logger.LogWarning("[RsBattle] escape failed (try {Try} of {MaxTries}), cursor {Cursor}, lead HP {LeadHp}", runPresses, MaxRunPresses, s.Prompt, leadHp);
                    }

                    if (s.Prompt != RunCursor)
                    {
                        int? from = s.Prompt;
                        presses += await PressAsync(bot, Macro("BattleCursorToRun"), ct);
                        // A cursor read a frame early is not a dropped press: the missing press goes only once the
                        // cursor has stayed short of RUN for cursorWait.
                        Stopwatch sinceCursor = Stopwatch.StartNew();
                        s = await GameStateWait.UntilAsync(reader, "the cursor on RUN",
                            x => x.Prompt == RunCursor || sinceCursor.Elapsed >= cursorWait, stale, logger, ct);
                        if (s.Prompt != RunCursor)
                        {
                            // Off the menu nothing is pressed; the wait below stops on the snapshot.
                            string? missing = s.Prompt switch
                            {
                                0 => Macro("BattleCursorToRun"),
                                1 => Down,
                                2 => Right,
                                _ => null,
                            };
                            logger.LogInformation("[RsBattle] cursor {Cursor} after BattleCursorToRun; sending {Missing}", s.Prompt?.ToString() ?? "", missing ?? "nothing");
                            if (missing is not null)
                            {
                                presses += await PressAsync(bot, missing, ct);
                            }
                            s = await GameStateWait.UntilAsync(reader, "the cursor on RUN after the missing press", x => x.Prompt == RunCursor, stale, logger, ct);
                        }
                        logger.LogInformation("[RsBattle] BattleCursorToRun from cursor {From}, {Ms} ms: {Snapshot}", from, since.ElapsedMilliseconds, s);
                        since.Restart();
                    }

                    // The cursor is on the snapshot only at the action menu, so s is the menu with the cursor on RUN.
                    if (sentOut)
                    {
                        runTriesBefore = (await bot.ReadChainBlocksAsync([new(addresses.RunTries, [], 1)], ct: ct))[0].Bytes[0];
                    }
                    presses += await PressAsync(bot, Macro("BattleConfirm"), ct);
                    runPresses++;
                    GameSnapshot left = await GameStateWait.UntilAsync(reader, "the screen to leave the action menu",
                        x => x.Screen != GameScreen.BattleMenu, stale, logger, ct);
                    logger.LogInformation("[RsBattle] BattleConfirm on RUN (try {Try}), {Ms} ms: {Left}", runPresses, since.ElapsedMilliseconds, left);
                }
            }
            catch (GameStateTimeoutException ex)
            {
                // The message names the snapshot that did not change.
                return Stop(state, ex.Message, null, logger);
            }
        }

        // The wild Pokémon's record and, on one frame, the lead's HP; in Battle mode the battler's whole party record.
        private static Task<ChainBlockResult[]> ReadMenuAsync(IBot bot, RsPointerService addresses, int? battler, CancellationToken ct)
            => bot.ReadChainBlocksAsync(
                [
                    new(addresses.EnemyParty, [], Gen3PokemonParser.PartyBlockSize),
                    battler is int slot
                        ? new(PartyRecord(addresses, slot), [], Gen3PokemonParser.PartyBlockSize)
                        : new(addresses.BattlePartyPokemon + LeadHpOffset, [], 2),
                ], ct: ct);

        internal static int? FastestAlive(IReadOnlyList<PokemonData> rows, IReadOnlyList<int> slots)
            => Enumerable.Range(0, rows.Count).Where(r => rows[r].HP > 0 && !rows[r].IsEgg)
                .OrderByDescending(r => rows[r].Speed).ThenBy(r => slots[r]).Cast<int?>().FirstOrDefault();

        private static uint PartyRecord(RsPointerService addresses, int slot)
            => (uint)(addresses.BattlePartyPokemon + slot * Gen3PokemonParser.PartyBlockSize);

        private static BattlePokemon ToBattlePokemon(PokemonData p) => new()
        {
            Pokemon = p, Species = p.Species, PID = p.PID, Level = p.Level, HP = p.HP, MaxHP = p.MaxHP,
            Move1PP = p.Move1PP, Move2PP = p.Move2PP, Move3PP = p.Move3PP, Move4PP = p.Move4PP,
        };

        // The cursor clears bits (Left, Up) before setting them (Right, Down), so it never crosses an empty slot: moves
        // fill from slot 0 and the game refuses Right or Down past the move count; gMoveSelectionCursor confirms each.
        private static async Task<int> FightAsync(IBot bot, IGameStateReader reader, int slot, string chosen, TimeSpan cursorWait,
            TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            GameSnapshot at = await GameStateWait.UntilAsync(reader, "the action cursor on FIGHT",
                x => x.Screen == GameScreen.BattleMenu && x.Prompt == FightCursor, stale, logger, ct);
            (GameSnapshot list, int presses) = await PressConfirmedAsync(bot, reader, Macro("BattleConfirm"), "BattleConfirm on FIGHT",
                "the move list", at, x => x.Screen == GameScreen.BattleMoveList, cursorWait, stale, logger, ct);
            logger.LogInformation("{Chosen}", chosen);
            while (list.Prompt != slot)
            {
                int from = list.Prompt!.Value;
                (string macro, string name, int next) = MoveCursorStep(from, slot);
                (list, int sent) = await PressConfirmedAsync(bot, reader, macro, $"{name} on the move list {from} -> {next}", $"cursor {next}",
                    list, x => x.Screen == GameScreen.BattleMoveList && x.Prompt == next, cursorWait, stale, logger, ct);
                presses += sent;
            }
            (_, int confirmed) = await PressConfirmedAsync(bot, reader, Macro("BattleConfirm"), $"BattleConfirm on move {slot}",
                "the screen leaving the move list", list, x => x.Screen != GameScreen.BattleMoveList, cursorWait, stale, logger, ct);
            return presses + confirmed;
        }

        // One switch try (research "The in-battle switch, read frame by frame").
        private static async Task<int> SwitchAsync(IBot bot, IGameStateReader reader, RsPointerService addresses, GameSnapshot at,
            int slot, int attempt, TimeSpan cursorWait, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            int presses = 0;
            GameSnapshot menu = at;
            while (menu.Prompt != PokemonCursor)
            {
                int from = menu.Prompt!.Value;
                (string macro, string name, int next) = MoveCursorStep(from, PokemonCursor);
                (menu, int sent) = await PressConfirmedAsync(bot, reader, macro, $"{name} on the action menu {from} -> {next}", $"cursor {next}",
                    menu, x => x.Screen == GameScreen.BattleMenu && x.Prompt == next, cursorWait, stale, logger, ct);
                presses += sent;
            }
            Stopwatch since = Stopwatch.StartNew();
            (_, int pokemon) = await PressConfirmedAsync(bot, reader, Macro("BattleConfirm"), $"BattleConfirm on POKéMON (switch try {attempt} of {MaxSwitchTries})",
                "the screen leaving the action menu", menu, x => x.Screen != GameScreen.BattleMenu, cursorWait, stale, logger, ct);
            // The party is not read while the menu is up, so the slot's row comes from gBattlePartyCurrentOrder, read
            // once; in the voluntary menu the order is still the identity (round six, B).
            GameSnapshot list = await GameStateWait.UntilAsync(reader, $"the party list to take keys (the switch to slot {slot})",
                x => PartyListTakesKeys(x, addresses), stale, logger, ct);
            logger.LogInformation("[RsBattle] switch try {Try} of {MaxTries} to slot {Slot}: the party list takes keys, "
                + "{Ms} ms after POKéMON: {List}", attempt, MaxSwitchTries, slot, since.ElapsedMilliseconds, list);
            byte[] order = (await bot.ReadChainBlocksAsync([new(addresses.BattlePartyCurrentOrder, [], 4)], ct: ct))[0].Bytes;
            int row = Enumerable.Range(0, 6).First(p => SlotOnRow(order, p) == slot);
            LogOrder(order, slot, row, logger);
            return presses + pokemon + await PartyWalkAsync(bot, reader, addresses, list, slot, row, "the switch", "SHIFT", cursorWait, stale, logger, ct);
        }

        // While a party task is up gPlayerParty is in the menu's row order: record r is party slot order[r].
        // Nobody alive in that read was seen once, cause not found: then nothing is pressed.
        private static async Task<(int Presses, string? NoneAlive)> SendOutFastestAsync(IBot bot, IGameStateReader reader, RsPointerService addresses,
            Stopwatch since, TimeSpan cursorWait, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            GameSnapshot list = await GameStateWait.UntilAsync(reader, "the party list to take keys (the send-out)",
                x => PartyListTakesKeys(x, addresses), stale, logger, ct);
            logger.LogInformation("[RsBattle] send-out of the fastest alive: the party list takes keys, {Ms} ms after the party menu: {List}", since.ElapsedMilliseconds, list);
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(
            [
                new(addresses.BattlePartyCurrentOrder, [], 4), new(addresses.Anchor, [], 1),
                new(addresses.BattlePartyPokemon, [], 6 * Gen3PokemonParser.PartyBlockSize),
            ], ct: ct);
            byte[] order = read[0].Bytes;
            PokemonData[] rows = [.. Enumerable.Range(0, read[1].Bytes[0]).Select(r => bot.Profile.Parser.Parse(
                read[2].Bytes[(r * Gen3PokemonParser.PartyBlockSize)..((r + 1) * Gen3PokemonParser.PartyBlockSize)])!)];
            int[] slots = [.. Enumerable.Range(0, rows.Length).Select(r => SlotOnRow(order, r))];
            string table = string.Join("; ", Enumerable.Range(0, rows.Length)
                .Select(r => $"row {r} slot {slots[r]} {rows[r].Name} HP {rows[r].HP} Speed {rows[r].Speed}"));
            logger.LogInformation("[RsBattle] the party menu after a faint, by row: {Table}", table);
            if (FastestAlive(rows, slots) is not int row)
            {
                return (0, table);
            }
            LogOrder(order, slots[row], row, logger);
            return (await PartyWalkAsync(bot, reader, addresses, list, slots[row], row, "the send-out", "SEND OUT", cursorWait, stale, logger, ct), null);
        }

        // The battle party list taking keys: the list's task, callback 2 CB2_PartyMenuMain and the fade off.
        private static bool PartyListTakesKeys(GameSnapshot x, RsPointerService addresses)
            => x.Screen == GameScreen.OtherApp && x.AppState == 0 && x.TaskFunction == addresses.BattlePartyMenuTask;

        // Row p of the battle party menu shows the party slot in nibble p of gBattlePartyCurrentOrder: byte p / 2, the
        // high nibble for even p; the menu's case byte follows the three bytes.
        private static int SlotOnRow(byte[] order, int row) => (order[row / 2] >> (row % 2 == 0 ? 4 : 0)) & 0xF;

        private static void LogOrder(byte[] order, int slot, int row, ILogger logger)
            => logger.LogInformation("[RsBattle] party menu order {Order0:X2} {Order1:X2} {Order2:X2}, case byte {CaseByte}: slot {Slot} is on row {Row}", order[0], order[1], order[2], order[3], slot, row);

        // Down alone reaches any row (last -> 7 -> 0). After the item nothing is pressed or read until the next screen:
        // "Go!" and the wild's move go by themselves; the party records are swapped for about 22 frames after SHIFT.
        private static async Task<int> PartyWalkAsync(IBot bot, IGameStateReader reader, RsPointerService addresses, GameSnapshot list,
            int slot, int row, string what, string item, TimeSpan cursorWait, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            bool TakesKeys(GameSnapshot x) => x.Screen == GameScreen.OtherApp && x.AppState == 0;
            int presses = 0;
            while (list.PartyMonIndex != row)
            {
                int from = list.PartyMonIndex!.Value;
                (list, int down) = await PressConfirmedAsync(bot, reader, Down, $"Down on the party list from {from}", $"the party cursor leaving {from}",
                    list, x => TakesKeys(x) && x.TaskFunction == addresses.BattlePartyMenuTask && x.PartyMonIndex != from, cursorWait, stale, logger, ct);
                presses += down;
            }
            (GameSnapshot popup, int slotA) = await PressConfirmedAsync(bot, reader, Macro("BattleConfirm"), $"BattleConfirm on party slot {slot}",
                $"the {item} submenu", list, x => TakesKeys(x) && x.TaskFunction == addresses.BattlePartyPopupTask, cursorWait, stale, logger, ct);
            (_, int chosen) = await PressConfirmedAsync(bot, reader, Macro("BattleConfirm"), $"BattleConfirm on {item} at {popup}", "the submenu closing",
                popup, x => !(x.Screen == GameScreen.OtherApp && x.TaskFunction == addresses.BattlePartyPopupTask), cursorWait, stale, logger, ct);

            Stopwatch afterItem = Stopwatch.StartNew();
            GameSnapshot back = await GameStateWait.UntilAsync(reader, $"the next action menu after {item} ({what} to slot {slot})",
                x => x.Screen != GameScreen.BattleTurn, stale, logger, ct);
            logger.LogInformation("[RsBattle] after {Item}, {Ms} ms: {Back}", item, afterItem.ElapsedMilliseconds, back);
            return presses + slotA + chosen;
        }

        // Read only while the prompt is up: gMoveToLearn goes stale after it. The question has no time bound and ends
        // on the answer or on Cancel; nothing is pressed while it waits.
        private static async Task<int> AskMoveAsync(IBot bot, RsPointerService addresses, int learnerSlot, Func<int, PokemonMoveMetadata> moveMetadata,
            Func<PokemonData, PokemonLevelUpMoveMetadata, Task<int>> decideMove, ILogger logger, CancellationToken ct)
        {
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(
                [new(addresses.MoveToLearn, [], 2), new(PartyRecord(addresses, learnerSlot), [], Gen3PokemonParser.PartyBlockSize)], ct: ct);
            ushort moveId = BitConverter.ToUInt16(read[0].Bytes, 0);
            PokemonData learner = bot.Profile.Parser.Parse(read[1].Bytes)!;
            string offered = $"slot {learnerSlot} {learner.Name} learning {moveMetadata(moveId).Name} ({moveId})";
            logger.LogInformation("[RsBattle] asking Discord: {Offered}; nothing is pressed until the answer", offered);
            int slot = await decideMove(learner, new PokemonLevelUpMoveMetadata { Id = moveId, Name = moveMetadata(moveId).Name, Level = learner.Level })
                .WaitAsync(ct);
            logger.LogInformation("[RsBattle] Delete a move? {Offered}: {Answer}",
                offered, slot == -1 ? "No" : $"Yes over slot {slot} {moveMetadata(learner.Moves[slot].Id).Name}");
            return slot;
        }

        // The forget-a-move screen takes a key only while the summary's input task runs and the fade is off; earlier it
        // is dropped. A on the slot is confirmed by the destroy task.
        private static async Task<int> AnswerMovePromptAsync(IBot bot, IGameStateReader reader, RsPointerService addresses, GameSnapshot at,
            int slot, TimeSpan cursorWait, TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            if (slot == -1)
            {
                (_, int no) = await PressConfirmedAsync(bot, reader, B, "B at Delete a move?", "the prompt leaving Delete a move?", at,
                    x => x.Question != RsStateReader.DeleteMoveQuestion, cursorWait, stale, logger, ct);
                GameSnapshot stop = await GameStateWait.UntilAsync(reader, "Stop learning?", x => x.Question == RsStateReader.StopLearningQuestion, stale, logger, ct);
                return no + await StopLearningAsync(bot, reader, stop, cursorWait, stale, logger, ct);
            }
            (_, int presses) = await PressConfirmedAsync(bot, reader, Macro("BattleConfirm"), "BattleConfirm (Yes) at Delete a move?",
                "the prompt leaving Delete a move?", at, x => x.Question != RsStateReader.DeleteMoveQuestion, cursorWait, stale, logger, ct);
            while (true)
            {
                GameSnapshot screen = await GameStateWait.UntilAsync(reader, "the forget-a-move screen taking input",
                    x => x.Screen == GameScreen.OtherApp && x.TaskFunction == addresses.SummaryMoveInputTask && x.AppState == 0, stale, logger, ct);
                int from = screen.Prompt!.Value;
                if (from == slot)
                {
                    (_, int a) = await PressConfirmedAsync(bot, reader, Macro("BattleConfirm"), $"BattleConfirm on forget slot {slot}",
                        "the summary task closing", screen, x => x.TaskFunction == addresses.SummaryDestroyTask || x.Screen != GameScreen.OtherApp,
                        cursorWait, stale, logger, ct);
                    GameSnapshot back = await GameStateWait.UntilAsync(reader, "the forget-a-move screen to close",
                        x => x.Screen != GameScreen.OtherApp, stale, logger, ct);
                    logger.LogInformation("[RsBattle] forget-a-move screen closed: {Back}", back);
                    return presses + a;
                }
                (_, int down) = await PressConfirmedAsync(bot, reader, Down, $"Down on the forget-a-move screen {from} -> {from + 1}",
                    "the cursor", screen, x => x.Screen == GameScreen.OtherApp && x.Prompt == from + 1, cursorWait, stale, logger, ct);
                presses += down;
            }
        }

        // Yes at "Stop learning?", whose cursor the game resets to Yes; confirmed by the prompt leaving.
        private static async Task<int> StopLearningAsync(IBot bot, IGameStateReader reader, GameSnapshot at, TimeSpan cursorWait,
            TimeSpan stale, ILogger logger, CancellationToken ct)
        {
            (_, int presses) = await PressConfirmedAsync(bot, reader, Macro("BattleConfirm"), "BattleConfirm (Yes) at Stop learning?",
                "the prompt leaving Stop learning?", at, x => x.Question != RsStateReader.StopLearningQuestion, cursorWait, stale, logger, ct);
            return presses;
        }

        // The move cursor's next press toward the slot: bit 0 is the column, bit 1 the row.
        private static (string Macro, string Name, int Next) MoveCursorStep(int from, int to)
            => (from & 1) > (to & 1) ? (Left, "Left", from & ~1)
            : (from & 2) > (to & 2) ? (Up, "Up", from & ~2)
            : (from & 1) < (to & 1) ? (Right, "Right", from | 1)
            : (Down, "Down", from | 2);

        // A snapshot still equal to at (screen and cursor) cursorWait after the press proves the key dropped, as each
        // confirming byte changes on the frame the key is read: sent once more, never a third; a changed one gets none.
        internal static async Task<(GameSnapshot Confirmed, int Presses)> PressConfirmedAsync(IBot bot, IGameStateReader reader,
            string macro, string what, string by, GameSnapshot at, Func<GameSnapshot, bool> confirmed, TimeSpan cursorWait,
            TimeSpan stale, ILogger logger, CancellationToken ct, string log = "RsBattle")
        {
            int presses = await PressAsync(bot, macro, ct);
            Stopwatch since = Stopwatch.StartNew();
            bool moved = false;
            GameSnapshot s = await GameStateWait.UntilAsync(reader, $"{by} after {what}",
                x => confirmed(x) || (moved |= x != at) || since.Elapsed >= cursorWait, stale, logger, ct);
            string dropped = "";
            if (!confirmed(s) && !moved)
            {
                presses += await PressAsync(bot, macro, ct);
                dropped = "; dropped, sent again";
            }
            if (!confirmed(s))
            {
                s = await GameStateWait.UntilAsync(reader, $"{by} after {what}", confirmed, stale, logger, ct);
            }
            logger.Log(dropped.Length == 0 ? LogLevel.Information : LogLevel.Warning, "[{Log}] {What}, {Ms} ms: confirmed by {By} ({Snapshot}){Dropped}", log, what, since.ElapsedMilliseconds, by, s, dropped);
            return (s, presses);
        }

        private static string Macro(string name) => MacroRegistry.Instance.GetMacro(GameFlavor.RS, name);

        private static async Task<int> PressAsync(IBot bot, string macro, CancellationToken ct)
        {
            bot.RunMacroString(macro);
            await bot.WaitForMacroAsync(ct);
            return macro.Split(';').Length;
        }

        // The rule in rs-navigation-and-training.md, "A trainer's intro speech"; the flags are read on the id's frame.
        internal static async Task<(byte Group, byte Number, ushort Trainer)?> ReadTrainerChallengeAsync(IBot bot, RsPointerService addresses, ILogger logger, CancellationToken ct)
        {
            ChainBlockResult[] read = await bot.ReadChainBlocksAsync(
            [
                new(addresses.FieldControlsLock, [], 1),
                new(addresses.InBattle, [], 1),
                new(addresses.ScriptContextStatus, [], 1),
                new(addresses.TrainerBattleOpponent, [], 2),
                new(addresses.EventFlags, [], addresses.EventFlagBytes),
                new(addresses.PlayerLocation, [], 2),
            ], ct: ct);
            ushort trainer = BitConverter.ToUInt16(read[3].Bytes, 0);
            int flag = TrainerFlagBase + trainer;
            // An id whose flag lies past the flags read (1024 and up) is not a trainer the game has a flag for.
            bool challenge = read[0].Bytes[0] != 0
                && (read[1].Bytes[0] & InBattleBit) == 0
                && read[2].Bytes[0] != NoScript
                && trainer != 0
                && (flag >> 3) < read[4].Bytes.Length
                && (read[4].Bytes[flag >> 3] & (1 << (flag & 7))) == 0;
            if (!challenge)
            {
                logger.LogInformation("[RsBattle] lock handed over: not a trainer (lock {Lock}, battle bit {BattleBit}, "
                    + "script status {ScriptStatus}, opponent {Opponent}, flag {Flag} {FlagState})",
                    read[0].Bytes[0], (read[1].Bytes[0] & InBattleBit) >> 1, read[2].Bytes[0], trainer, flag,
                    (flag >> 3) >= read[4].Bytes.Length ? "past the flags" : (read[4].Bytes[flag >> 3] & (1 << (flag & 7))) != 0 ? "set" : "clear");
            }
            return challenge ? (read[5].Bytes[0], read[5].Bytes[1], trainer) : null;
        }

        internal static string TrainerSentence(MapService maps, byte group, byte number) =>
            $"A trainer battle started on {maps.GetMapLookup((group << 8) | number).InternalName}.";

        private static async Task<string> TrainerStopAsync(GameState state, byte group, byte number, string seen, Func<string, Task> notifyStop, ILogger logger)
        {
            string sentence = Stop(state, TrainerSentence(state.Bot.Profile.Maps!, group, number), seen, logger);
            state.StoppedForTrainer = true;
            await notifyStop(sentence);
            return sentence;
        }

        private static string Stop(GameState state, string sentence, string? seen, ILogger logger)
        {
            logger.LogWarning("[RsBattle] stopped: {Sentence}{Seen}", sentence, seen is null ? "" : $" {seen}");
            state.SwapState(EventState.Waiting);
            return sentence;
        }
    }
}
