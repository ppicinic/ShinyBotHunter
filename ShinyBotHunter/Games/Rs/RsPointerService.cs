using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Games.Rs
{
    // The RAM table is the same for Ruby and Sapphire at every revision, as Gen 3 never moves the party; the per-game
    // ROM addresses differ between the games, picked by For (pret symbols 78b1990, rs-navigation-and-training.md).
    public class RsPointerService : IPointerService
    {
        private static readonly RsPointerService Shared = new();
        private static readonly RsPointerService Sapphire = new()
        {
            WaitForAorBPress = 0x080670E5, DeleteMoveYesNo = 0x081D8ED2, StopLearningYesNo = 0x081D8EE1,
            UseNextPokemonYesNo = 0x081D8C56, PartyMenuMainCallback2 = 0x0806AF01, StartMenuInputTask = 0x080712D9,
            OverworldCallback2 = 0x080543C9,
            RepelWoreOffReturn = 0x081C3394,
        };
        private static readonly RsPointerService Ruby = new()
        {
            WaitForAorBPress = 0x080670E1, DeleteMoveYesNo = 0x081D8F42, StopLearningYesNo = 0x081D8F51,
            UseNextPokemonYesNo = 0x081D8CC6, PartyMenuMainCallback2 = 0x0806AEFD, StartMenuInputTask = 0x080712D5,
            OverworldCallback2 = 0x080543C5,
            RepelWoreOffReturn = 0x081C3404,
        };

        // "AXPE" Sapphire, "AXVE" Ruby, rev 1 and rev 2 alike; any other code or null: Shared, per-game part null.
        public static RsPointerService For(string? gameCode) => gameCode switch
        {
            "AXPE" => Sapphire,
            "AXVE" => Ruby,
            _ => Shared,
        };

        // WaitForAorBPress, the field script native waiting for A or B, Thumb bit; observed Sapphire 1.2 and Ruby 1.2,
        // 1.1 decomp only; QA: rs-train-heal
        public uint? WaitForAorBPress { get; private init; }

        // BattleScript_AskToLearnMove + 0x11, the "Delete a move?" yes/no, no Thumb bit;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only; QA: none yet: rs-train-learn-slot1
        public uint? DeleteMoveYesNo { get; private init; }

        // BattleScript_AskToLearnMove + 0x20, the "Stop learning?" yes/no, no Thumb bit;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only; QA: none yet: rs-train-learn-refuse
        public uint? StopLearningYesNo { get; private init; }

        // BattleScript_FaintedMonTryChooseAnother - 0x14, the "Use next POKéMON?" yes/no;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only; QA: none yet: rs-train-switch-battler-spent fainted
        public uint? UseNextPokemonYesNo { get; private init; }

        // CB2_PartyMenuMain, party menu callback 2; its list takes keys with fade off;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only; QA: none yet: rs-train-switch
        public uint? PartyMenuMainCallback2 { get; private init; }

        // sub_80712B4, the start menu's input task function, Thumb bit; observed Sapphire 1.2 and Ruby 1.2,
        // 1.1 decomp only; QA: none yet: rs-pickup-take
        public uint? StartMenuInputTask { get; private init; }

        // CB2_Overworld, callback 2 in the field, Thumb bit set; observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only;
        // QA: none yet: rs-pickup-take
        public uint? OverworldCallback2 { get; private init; }

        // S_RepelWoreOff + 8, stack[0] at depth 1 while the Repel message waits for A;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 symbols only; QA: none yet: rs-rates-repel
        public uint? RepelWoreOffReturn { get; private init; }

        // gPlayerPartyCount; the party, gPlayerParty, is a fixed 0x10 beyond it; root; QA: none yet: RS starter hunt
        public uint Anchor => 0x03004350;

        // gPlayerPartyCount; offset; QA: none yet: RS starter hunt
        public int PartySize => 0;

        // gPlayerParty; offset; QA: none yet: RS starter hunt
        public int PartySlots => 0x10;

        // A party-sized Gen 3 pokemon: 80 bytes stored + 20 of battle stats; no symbol; QA: none yet: RS starter hunt
        public int PartyPokemonSize => 100;

        // A box-sized one omits the battle stats; no symbol; QA: none yet: RS starter hunt
        public int BoxPokemonSize => 80;

        // Layout flag: the party is at Anchor itself; dereferencing it would read the party's first bytes as a pointer.
        public PartyAddressing PartyAddressing => PartyAddressing.Absolute;

        // Layout flag, not an address.
        public PokemonScheme PokemonScheme => PokemonScheme.Gen3;

        // gEnemyPartyCount (0x030045B8); offset; QA: none yet: RS starter hunt
        public uint EnemyCount => 0;

        // gEnemyParty (0x030045C0), 8 bytes after gEnemyPartyCount; offset; QA: none yet: RS starter hunt
        public uint Enemy => 0x8;

        // gBattleMons, the in-battle mirrors rather than the stored structures; root; QA: none yet: RS starter hunt
        public uint BattlePokemon => 0x02024A80;

        // No symbol; root; QA: none yet: RS starter hunt
        public uint BattleEnemyPokemon => 0x02024AE4;

        // gPlayerParty; root; QA: none yet: RS starter hunt
        public uint BattlePartyPokemon => 0x03004360;

        // gBattleCommunication; [0] a yes/no's state: 0 drawing the box, 1 reading keys; root;
        // observed Sapphire 1.2 and Ruby 1.2; QA: none yet: RS starter hunt, rs-train-switch-battler-spent fainted
        public uint BattleCommunication => 0x02024D1E;

        // gActionSelectionCursor; root; QA: none yet: RS starter hunt
        public uint ActionSelectionCursor => 0x02024E60;

        // sStartMenuCursorPos; root; QA: none yet: RS starter hunt
        public uint StartMenuCursorPos => 0x0202E8FC;

        // sNumStartMenuActions; root; QA: none yet: RS starter hunt
        public uint StartMenuActionCount => 0x0202E8FD;

        // sCurrentStartMenuActions; root; QA: none yet: RS starter hunt
        public uint StartMenuActions => 0x0202E8FE;

        // sLockFieldControls (u8), 0 in the free field; root; observed; QA: none yet: rs-wild-sapphire
        public uint FieldControlsLock => 0x030006A4;

        // gMain.callback1 (u32), 0 on the title and the Continue menu; root; observed; QA: none yet: rs-wild-sapphire
        public uint Callback1 => 0x03001770;

        // gMain.inBattle, bit 1 of the byte at gMain + 0x43D; root; observed; QA: none yet: rs-wild-sapphire
        public uint InBattle => 0x03001BAD;

        // gBattlerControllerFuncs[0] (u32), player controller function; root; observed; QA: none yet: rs-wild-sapphire
        public uint PlayerControllerFunction => 0x03004330;

        // HandleInputChooseAction, action menu controller, ROM below 0x0803FBDC, same in all six English ROMs;
        // constant; observed; QA: none yet: rs-wild-sapphire
        public uint HandleInputChooseAction => 0x0802C099;

        // HandleInputChooseMove, move list controller, ROM below 0x0803FBDC, same in all six English ROMs; constant;
        // observed; QA: none yet: rs-wild-sapphire
        public uint HandleInputChooseMove => 0x0802C68D;

        // Battle Window 0x03004210 + 0x16 (u16): 0 idle, 3 printing, 8 waiting for a button (5, 9 decomp only); root;
        // observed; QA: none yet: rs-wild-sapphire
        public uint BattleWindowState => 0x03004226;

        // gBattleOutcome (u8): 1 won, 4 ran (observed); 2 lost, 3 drew, 6 mon fled, 7 caught (decomp only); root;
        // observed; QA: none yet: rs-wild-sapphire
        public uint BattleOutcome => 0x02024D26;

        // gBattleTypeFlags (u16), 0x0004 in a wild battle; root; observed; QA: none yet: rs-wild-sapphire
        public uint BattleTypeFlags => 0x020239F8;

        // gEnemyParty[0], 100 bytes, the encounter's wild Pokémon; root; observed; QA: none yet: rs-wild-sapphire
        public uint EnemyParty => 0x030045C0;

        // gMain.vblankCounter1 (u32), frames since boot; root; observed; QA: none yet: rs-wild-speed
        public uint VBlankCounter => 0x03001790;

        // gSaveBlock1.pos, s16 x then s16 y; root; observed; QA: none yet: rs-wild-sapphire
        public uint PlayerPosition => 0x02025734;

        // gSaveBlock1.location, u8 group then u8 number; root; observed; QA: none yet: rs-wild-sapphire
        public uint PlayerLocation => 0x02025738;

        // gPlayerAvatar.objectEventId (u8), 0x0202E858 + 5; root; observed; QA: none yet: rs-wild-sapphire
        public uint PlayerObjectId => 0x0202E85D;

        // gObjectEvents[0] + 0x18, facing in the low nibble: 1 down, 2 up, 3 left, 4 right; root; observed;
        // QA: none yet: rs-wild-sapphire
        public uint PlayerFacing => 0x030048B8;

        // gSaveBlock1.pos - 2: M reads the upper half of four bytes, so x's watch is 2 bytes early; root; observed;
        // QA: none yet: rs-wild-sapphire
        public uint RunWatchX => 0x02025732;

        // gSaveBlock1.pos, x's address: upper half of its 4 bytes is y; root; observed; QA: none yet: rs-wild-sapphire
        public uint RunWatchY => 0x02025734;

        // gPokemonStorage.boxes (0x020300A4), 14 x 30 BoxPokemon, unpadded, from Anchor; decomp only;
        // QA: none yet: W12 full-party catch
        public BoxLayout? BoxLayout { get; } = new(0x020300A4 - 0x03004350, 14, 30, 30 * 80);

        // gSaveBlock1 + 0x1220, the event flags: flag n is bit n & 7 of byte n >> 3; root; observed;
        // QA: none yet: rs-nav-heal-return
        public uint EventFlags => 0x02026954;

        // EventFlags' length in bytes (FLAGS_COUNT, include/constants/global.h:46); QA: none yet: rs-nav-heal-return
        public int EventFlagBytes => 0x120;

        // The byte that holds event flag `flag`; the flag is bit flag & 7 of it.
        public uint EventFlagByte(int flag) => EventFlags + (uint)(flag >> 3);

        // gSaveBlock1 + 0x1340, script variables, u16s from 0x4000; root; observed; QA: none yet: rs-nav-heal-return
        public uint Vars => 0x02026A74;

        // Vars' length in bytes: VARS_COUNT 256 u16s (include/constants/global.h:47); QA: none yet: rs-nav-heal-return
        public int VarBytes => 0x200;

        // gSaveBlock1 + 0x1382, VAR_REPEL_STEP_COUNT (u16): 0 with no Repel, one down per step; root;
        // observed Ruby 1.2 and Sapphire 1.0; QA: none yet: rs-rates-repel
        public uint RepelStepCount => 0x02026AB6;

        // gTrainerBattleOpponent (u16), the trainer id from the approach's first locked frame; root;
        // observed Sapphire 1.2 and Ruby 1.2; QA: none yet: rs-nav-trainer
        public uint TrainerBattleOpponent => 0x0202FF5E;

        // gFieldMessageBoxWindow + 0x16 (u16), as BattleWindowState: 8 waiting for a button (5, 9 decomp only); root;
        // observed; QA: none yet: rs-nav-heal-return
        public uint FieldMessageWindowState => 0x0202E892;

        // sGlobalScriptContext + 4, nativePtr (u32) after three u8s and padding; root; observed;
        // QA: none yet: rs-nav-heal-return
        public uint ScriptNative => 0x030005BC;

        // sGlobalScriptContextStatus (u8): 0 running, 1 stopped in a waitstate, 2 no script; root;
        // observed Sapphire 1.2 and Ruby 1.2; QA: none yet: rs-nav-trainer
        public uint ScriptContextStatus => 0x030005B0;

        // sGlobalScriptContext + 1, mode (u8): 2 while a native is polled, 1 bytecode, 0 no script; root;
        // observed Sapphire 1.2 and Ruby 1.2; QA: none yet: rs-nav-heal-return
        public uint ScriptContextMode => 0x030005B9;

        // sGlobalScriptContext: stackDepth (u8) + 0, mode + 1, nativePtr + 4, stack[0] (u32) + 0xC; root;
        // observed Sapphire 1.2 and Ruby 1.2; QA: none yet: rs-rates-repel
        public uint ScriptContext => 0x030005B8;

        // gPlayerAvatar + 2, runningState (u8): 2 moving, 1 turning in place, 0 at rest; root; observed Sapphire 1.2;
        // QA: none yet: rs-train-heal
        public uint PlayerRunningState => 0x0202E85A;

        // gPlayerAvatar + 3, tileTransitionState (u8): 1 stepping, 2 one frame, 0 still or turning; root;
        // observed Sapphire 1.2; QA: none yet: rs-nav-heal-return
        public uint PlayerTileTransition => 0x0202E85B;

        // Task_HandleYesNoInput, the field Yes/No task's function; constant; observed Sapphire 1.2 and Ruby 1.2;
        // QA: none yet: rs-nav-heal-return
        public uint TaskHandleYesNoInput => 0x080B5505;

        // gTasks, 16 tasks of 0x28 bytes (0x280); root; observed; QA: none yet: rs-nav-heal-return
        public uint Tasks => 0x03004B20;

        // gMain + 4, callback2 (u32); root; observed; QA: none yet: rs-train-learn-slot1
        public uint Callback2 => 0x03001774;

        // BattleMainCB2, callback2 during a battle, ROM below 0x0803FBDC; constant; observed;
        // QA: none yet: rs-train-learn-slot1
        public uint BattleMainCallback2 => 0x0800F809;

        // MainCB2_Intro, callback 2 in the intro; rev 1 equal to rev 2, rev 0 0813b798 + 1; constant;
        // observed Sapphire 1.2 and Ruby 1.2; QA: none yet: rs-starter
        public uint IntroCallback2 => 0x0813B7B9;

        // gIntroFrameCounter (s32), the intro's frame count, stale after the intro; root;
        // observed Sapphire 1.2 and Ruby 1.2; QA: none yet: rs-starter
        public uint IntroFrameCounter => 0x03005ED0;

        // gMoveSelectionCursor[0] (u8), the move list cursor; root; decomp only; QA: none yet: rs-train
        public uint MoveSelectionCursor => 0x02024E64;

        // gBattleStruct->expGetterMonId (u8): gSharedMem (0x02000000) + 0x16018; root; observed;
        // QA: none yet: rs-train-two-levelup
        public uint ExpGetterMonId => 0x02016018;

        // gBattleStruct->atk5A_StateTracker (u8): 1 at "Delete a move?", 3 on the forget screen; root; observed;
        // QA: none yet: rs-train-learn-slot1
        public uint MoveLearnPromptState => 0x0201601A;

        // gBattleStruct->atk6C_statetracker (u8): 1, 2: level-up box pages; root; observed; QA: none yet: rs-train
        public uint LevelUpBoxState => 0x0201609C;

        // pssData.selectedMoveIndex (u8): gSharedMem + 0x18000 + 0x79, the forget-a-move cursor; root; observed;
        // QA: none yet: rs-train-learn-slot1
        public uint ForgetMoveCursor => 0x02018079;

        // Task_EvolutionScene, the evolution scene's task function, same in both games;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only; QA: none yet: rs-train-evolve
        public uint TaskEvolutionScene => 0x0811242D;

        // gBattlerPartyIndexes[0] (u16), the player battler's party slot; root; observed; QA: none yet: rs-train-switch
        public uint ActiveBattlerPartyIndex => 0x02024A6A;

        // HandleBattlePartyMenu, the battle party list's task function; constant; observed Sapphire 1.2 and Ruby 1.2;
        // QA: none yet: rs-train-switch
        public uint BattlePartyMenuTask => 0x08095139;

        // Task_HandlePopupMenuInput, the task's function once SHIFT / SUMMARY / CANCEL is up; constant;
        // observed Sapphire 1.2 and Ruby 1.2; QA: none yet: rs-train-switch
        public uint BattlePartyPopupTask => 0x08095429;

        // gSprites, 65 x 0x44 bytes, data[0] at + 0x2E; root, base decomp only, data[0] observed;
        // QA: none yet: rs-train-switch
        public uint Sprites => 0x02020004;

        // gBattlescriptCurrInstr (u32), the battle script pointer, held on a yes/no while it waits; root; observed;
        // QA: none yet: rs-train-learn-refuse
        public uint BattlescriptCurrInstr => 0x02024C10;

        // gMoveToLearn (u16), the move offered, meaningful only while the prompt is up; root; observed;
        // QA: none yet: rs-train-learn-slot1
        public uint MoveToLearn => 0x02024E82;

        // sub_809E260, the summary's input task on the forget-a-move screen; constant; observed;
        // QA: none yet: rs-train-learn-slot1
        public uint SummaryMoveInputTask => 0x0809E281;

        // SummaryScreen_DestroyTask, the task function from the frame the forget screen takes A; constant; observed;
        // QA: none yet: rs-train-learn-slot1
        public uint SummaryDestroyTask => 0x0809E15D;

        // gPaletteFade + 7, active in bit 7; the forget screen ignores keys while it is set; root; observed;
        // QA: none yet: rs-train-learn-slot1
        public uint PaletteFadeActive => 0x0202F38F;

        // gBattlePartyCurrentOrder, 3 bytes, row p's slot in nibble p (high for even p), case byte at + 3; root;
        // observed; QA: none yet: rs-train-switch-battler-spent fainted-run
        public uint BattlePartyCurrentOrder => 0x02038470;

        // gBattleStruct->runTries (u8): gSharedMem + 0x16078, + 1 at each Run the game takes; root; observed;
        // QA: none yet: rs-train-switch-battler-spent fainted-stop
        public uint RunTries => 0x02016078;

        // HandleDefaultPartyMenu, the field party list's task function; constant; observed Sapphire 1.2 and Ruby 1.2,
        // 1.1 decomp only; QA: none yet: rs-pickup-take
        public uint FieldPartyMenuTask => 0x08089CF5;

        // sub_8089D94, the task's function while the Pokémon submenu takes keys; observed Sapphire 1.2 and Ruby 1.2,
        // 1.1 decomp only; QA: none yet: rs-pickup-take
        public uint PokemonMenuTask => 0x08089DB5;

        // sub_808A060, the task's function while the ITEM submenu takes keys; constant;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only; QA: none yet: rs-pickup-take
        public uint PokemonItemMenuTask => 0x0808A081;

        // gPartyMenuMessage_IsPrinting (u8), 1 while the party menu prints its message; root;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only; QA: none yet: rs-pickup-take
        public uint PartyMenuMessagePrinting => 0x0202E8F6;

        // gMenuWindow (0x0202E908) + 0x16, state (u16) of the party menu message's window; root;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only; QA: none yet: rs-pickup-take
        public uint MenuWindowState => 0x0202E91E;

        // sPokeMenuCursorPos (u8), the cursor of the Pokémon submenu and of the ITEM submenu; root;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only; QA: none yet: rs-pickup-take
        public uint PokemonMenuCursorPos => 0x0202FFA8;

        // sPokeMenuOptionsNo (u8), the Pokémon submenu's entry count; root; observed Sapphire 1.2 and Ruby 1.2,
        // 1.1 decomp only; QA: none yet: rs-pickup-take
        public uint PokemonMenuActionCount => 0x0202FFA9;

        // sPokeMenuOptionsOrder (u8[8]), the Pokémon submenu's entry ids in order; root;
        // observed Sapphire 1.2 and Ruby 1.2, 1.1 decomp only; QA: none yet: rs-pickup-take
        public uint PokemonMenuActions => 0x0202FFAA;

        public uint SummaryMainCallback2 => 0x0809D865;
    }
}
