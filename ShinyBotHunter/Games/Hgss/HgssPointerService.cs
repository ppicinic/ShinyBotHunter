using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Games.Hgss
{
    // Roots (absolute addresses) are revision-dependent; offsets are revision-independent.
    public class HgssPointerService : IPointerService
    {
        // sFieldSysPtr, the FieldSystem pointer (FS); root; QA: hgss-route33
        public uint Anchor => 0x21D4158;

        // The player's x as 16.16 fixed point; no decomp symbol; root; QA: hgss-route33
        public uint TrainerX => 0x21DA6F4;

        // The player's y as 16.16 fixed point; no decomp symbol; root; QA: hgss-route33
        public uint TrainerY => 0x21DA6FC;

        // TrainerX: x as 16.16 fixed point, so the M action's upper half is the tile; root; QA: hgss-route33
        public uint RunWatchX => TrainerX;

        // TrainerY: y as 16.16 fixed point, so the M action's upper half is the tile; root; QA: hgss-route33
        public uint RunWatchY => TrainerY;

        // The map id (u16) at the dereferenced anchor + this; no decomp symbol; QA: hgss-route33
        public int MapIdOffset => -0x22DA4;

        // Player's facing (u8) at [anchor] + this; no symbol; QA: none yet: spin encounter, navigation, Togepi egg
        public int FacingOffset => 0x1DC4;

        // Starter app: previews [anchor]+this; ChooseStarter_Main; HANDLE_INPUT; curSelection data+this; IPKE, IPGE
        public uint StarterPreviewOffset => 0x1BC00;
        public uint ChooseStarterMain => 0x021E5A39;
        public uint ChooseStarterInput => 5;
        public int StarterCursorOffset => 0x394;

        // The active battler at the dereferenced anchor + this; no decomp symbol; offset; QA: hgss-route33
        public uint BattlePokemon => 0x25E2C;

        // The enemy battler at the dereferenced anchor + this; no decomp symbol; offset; QA: hgss-route33
        public uint BattleEnemyPokemon => 0x25EEC;
        // The battle party at the dereferenced anchor + this; no decomp symbol; offset; QA: hgss-route33
        public uint BattlePartyPokemon => 0x2AAB0;
        // The party count (u8) at the dereferenced anchor + this; no decomp symbol; offset; QA: hgss-route33
        public int PartySize => -0x23F44;

        // The foe count (u8) in BattleSetup, app.setup + this; no decomp symbol; offset; QA: hgss-route33
        public uint EnemyCount => 0xC14;

        // The foe's encrypted Pokemon data in BattleSetup, app.setup + this; no decomp symbol; offset; QA: hgss-route33
        public uint Enemy => 0xC18;

        // The first party slot at the dereferenced anchor + this; no decomp symbol; offset; QA: hgss-route33
        public int PartySlots => -0x23F40;

        // Bytes in a party-sized Pokemon, battle stats included; no decomp symbol; QA: hgss-route33
        public int PartyPokemonSize => 0xEC;

        // Bytes in a box-sized Pokemon, without the battle stats; no decomp symbol; QA: hgss-route33
        public int BoxPokemonSize => 136;

        // PC boxes from the dereferenced anchor: 18 boxes of 30 slots, 4096 bytes apart; no symbol; QA: hgss-route33
        public BoxLayout? BoxLayout { get; } = new(-0x148D8, 18, 30, 4096);

        // FieldSystem.sub0, the app slots block (FS + 0x00); QA: hgss-route33
        public int AppSlotsOffset => 0x00;

        // FieldSystem taskman, the top field task, NULL when none runs (FS + 0x10); QA: hgss-route33
        public int TaskManagerOffset => 0x10;

        // FieldSystem mapReady, field map up and running (FS + 0x6C); QA: hgss-route33
        public int MapReadyOffset => 0x6C;

        // sub0 mapApp, the field map app, NULL while a sub-app runs (sub0 + 0x00); QA: hgss-route33
        public int MapAppOffset => 0x00;

        // sub0 app, the launched sub-app, NULL on the field (sub0 + 0x04); QA: hgss-route33
        public int SubAppOffset => 0x04;

        // sub0 paused (sub0 + 0x08); QA: hgss-route33
        public int PausedOffset => 0x08;

        // task function, [taskman + 4]; +0x08 is its state; QA: hgss-nav-heal-return
        public int TaskFunctionOffset => 0x04;

        // app.ovyId, the sub-app's overlay id (app + 0x0C); QA: hgss-route33
        public int AppOverlayIdOffset => 0x0C;

        // app.state, the battle application state (app + 0x14): 13 at every battle end, 14 evolving; QA: hgss-route33
        public int AppStateOffset => 0x14;

        // app.setup, BattleSetup (app + 0x18); QA: hgss-route33
        public int AppSetupOffset => 0x18;

        // BattleSetup.evolutionTaskData, valid only while app.state is 14 (app.setup + 0x198); QA: hgss-route33-evolve
        public int EvolutionTaskOffset => 0x198;

        // evo.state (u8), the evolution scene state (evo + 0x64); QA: hgss-route33-evolve
        public int EvolutionStateOffset => 0x64;

        // evo.summary, summary app's OverlayManager *, state 23 only; observed; QA: hgss-route33-evolve-learn-replace
        public int EvolutionSummaryOffset => 0x38;

        // OverlayManager.proc_state (u32); summary: 8 moves, 9 confirm; observed; QA: hgss-route33-evolve-learn-replace
        public int OverlayProcStateOffset => 0x14;

        // evo.printer (u8), scene message's printer slot (evo + 0x65); observed; QA: hgss-route33-evolve-learn-replace
        public int EvolutionPrinterOffset => 0x65;

        // BS, the BattleSystem, valid while app.state is 4..9 (app + 0x1C); QA: hgss-route33
        public int BattleSystemOffset => 0x1C;

        // ctx, the BattleContext (BS + 0x30); QA: hgss-route33
        public int BattleContextOffset => 0x30;

        // ctx.sel (u8), the player menu state (ctx + 0x00); QA: hgss-route33
        public int MenuStateOffset => 0x00;

        // ctx.command, the server command (ctx + 0x08); QA: hgss-route33
        public int ServerCommandOffset => 0x08;

        // ctx.script narc, while command is 22 (ctx + 0xAC); QA: hgss-route33-train
        public int ScriptNarcOffset => 0xAC;

        // ctx.script file, while command is 22, constants/battle_subscript.h (ctx + 0xB0); QA: hgss-route33-train
        public int ScriptFileOffset => 0xB0;

        // ctx.getter, experience / level-up / move-learn work, NULL when idle (ctx + 0x178); QA: hgss-route33-train
        public int GetterOffset => 0x178;

        // getter.state (getter + 0x28); QA: hgss-route33-train
        public int GetterStateOffset => 0x28;

        // BS.outcome (u8): 1 won, 2 lost, 3 draw, 4 caught, 5 fled; 0x40/0x80 fleeing (BS + 0x2420); QA: hgss-route33
        public int OutcomeOffset => 0x2420;

        // app.ovyId of the battle application (overlay 12); constant; QA: hgss-route33
        public uint BattleOverlayId => 12;

        // task.env, the ScriptEnvironment under Task_RunScripts (taskman + 0x0C); observed; QA: hgss-nav-heals
        public int ScriptEnvironmentOffset => 0x0C;

        // env.check, the environment's magic (env + 0x00); observed; QA: hgss-nav-heals
        public int ScriptEnvironmentCheckOffset => 0x00;

        // env.check's value, 222271 (0x3643F); constant; observed; QA: hgss-nav-heals
        public uint ScriptEnvironmentMagic => 222271;

        // env.script (u16): 1 map NPC script, 2003 std_survive_poisoning (env + 0x0A); observed; QA: hgss-nav-heals
        public int ScriptIdOffset => 0x0A;

        // env.textPrinterNum (u8), printing native's slot, stale after (env + 0x05); observed; QA: hgss-nav-heals
        public int ScriptPrinterOffset => 0x05;

        // env.ctx[0], first of 3 ScriptContext pointers, ctx[i] at + 4*i (env + 0x38); observed; QA: hgss-nav-heals
        public int ScriptContextsOffset => 0x38;

        // ctx.mode (u8): 0 stopped, 1 bytecode, 2 waiting in a native (ctx + 0x01); observed; QA: hgss-nav-heals
        public int ScriptContextModeOffset => 0x01;

        // ctx.native, the native waited in at mode 2, Thumb bit set (ctx + 0x04); observed; QA: hgss-nav-heals
        public int ScriptContextNativeOffset => 0x04;

        // Task_RunScripts, task function while a field script runs; ARM9 root, rev 0; observed; QA: hgss-nav-heals
        public uint RunScriptsTask => 0x0203FF45;

        // Nurse's heal animation child task after Yes, no symbol; overlay root, rev 0; observed; QA: hgss-nav-heals
        public uint HealAnimationTask => 0x0224BB91;

        // std_survive_poisoning, env.script of "survived the poisoning"; constant; observed; QA: hgss-nav-poison-walk
        public int SurvivePoisoningScript => 2003;

        // std_field_headbutt (std_script.h:646), a headbutt tree's env.script; constant; observed; QA: hgss-headbutt
        public int HeadbuttScript => 10014;

        // std_field_cut, a Cut tree's env.script and its map object's script; constant; observed; QA: hgss-nav-cut
        public int CutScript => 10000;

        // FieldSystem.mapObjectManager, MapObjectManager * (FS + 0x3C); observed; QA: hgss-nav-cut
        public int MapObjectManagerOffset => 0x3C;

        // MapObjectManager's capacity (u32), the entries in its array, 64 (manager + 0x04); observed; QA: hgss-nav-cut
        public int MapObjectCapacityOffset => 0x04;

        // MapObjectManager's array, LocalMapObject * (manager + 0x124); observed; QA: hgss-nav-cut
        public int MapObjectArrayOffset => 0x124;

        // Bytes in one LocalMapObject; constant; observed; QA: hgss-nav-cut
        public int MapObjectSize => 0x12C;

        // LocalMapObject.flags (u32), bit 0 active (object + 0x00); observed; QA: hgss-nav-cut
        public int MapObjectFlagsOffset => 0x00;

        // LocalMapObject.scriptId (u32) (object + 0x20); observed; QA: hgss-nav-cut
        public int MapObjectScriptOffset => 0x20;

        // LocalMapObject's tile x (u32), the player's global x (object + 0x64); observed; QA: hgss-nav-cut
        public int MapObjectXOffset => 0x64;

        // LocalMapObject's tile y (u32), the player's global y (object + 0x6C); observed; QA: hgss-nav-cut
        public int MapObjectYOffset => 0x6C;

        // ov01_021EF348 (ScrCmd_NPCMsg), printing or at its arrow; ov 1 root, rev 0; observed; QA: hgss-nav-heals
        public uint PrintingNative => 0x021EF349;

        // sub_020477C0 (ScrCmd_GetMenuChoice), Yes/No or list menu; ARM9 root, rev 0; observed; QA: hgss-nav-heals
        public uint MenuChoiceNative => 0x020477C1;

        // sub_02041074 (ScrCmd_WaitButton), waiting for A or B; ARM9 root, rev 0; observed; QA: hgss-nav-heals
        public uint WaitButtonNative => 0x02041075;

        // WaitButtonOrDelay; ARM9 root, rev 0; decomp only; QA: hgss-nav-heals
        public uint WaitButtonOrDelayNative => 0x02041041;

        // WaitButtonOrDpad; ARM9 root, rev 0; decomp only; QA: hgss-nav-heals
        public uint WaitButtonOrDpadNative => 0x020410F1;

        // sub_020415E0 (ScrCmd_060), sign awaiting new A, B or d-pad; ARM9 root, rev 0; observed; QA: hgss-nav-sign
        public uint SignWaitNative => 0x020415E1;

        // sub_02041520 (TrainerTips), a sign printing, A/B ignored till its arrow; ARM9 root, rev 0; observed;
        // QA: hgss-nav-sign
        public uint SignPrintingNative => 0x02041521;

        // sTextPrinterTasks (SysTask *[8]), NULL slot: no printer; ARM9 root, rev 0; observed; QA: hgss-nav-heals
        public uint TextPrinterTasks => 0x021D1F74;

        // SysTask.data, the task's TextPrinter (task + 0x10); observed; QA: hgss-nav-heals
        public int TextPrinterTaskDataOffset => 0x10;

        // TextPrinter.template.currentChar (u16 *), next character, held at the arrow; observed; QA: hgss-static-dialga
        public int TextPrinterCurrentCharOffset => 0x00;

        // TextPrinter.state (u8): 0, 4, 5, 6 drawing; 2, 3, 7, 8 at the arrow (printer + 0x28); observed 0, 2, 6;
        // QA: hgss-nav-heals
        public int TextPrinterStateOffset => 0x28;

        // FieldSystem.saveData, SaveData * (FS + 0x0C); observed; QA: hgss-primo-egg-password
        public int SaveDataOffset => 0x0C;

        // PlayerProfile.id (u16), visible ID, secret ID next (saveData + 0x84); observed; QA: hgss-primo-egg-password
        public int TrainerIdOffset => 0x84;

        // PlayerProfile.johtoBadges (u8), bit 1 the Hive Badge (saveData + 0x8E); observed; QA: hgss-nav-cut
        public int JohtoBadgesOffset => 0x8E;

        // Daycare.egg_cycles (u8), the egg step counter (saveData + 0x17E8); observed; QA: hgss-primo-egg-hatch
        public int EggStepCounterOffset => 0x17E8;

        // Specials, 14 u16 from VAR_SPECIAL_x8000; 0x800C at + 0xA4 (env + 0x8C); observed; QA: hgss-primo-egg-password
        public int ScriptSpecialVarsOffset => 0x8C;

        // scr_seq_T22PC0101_004, Primo's password script, env.script; constant; observed; QA: hgss-primo-egg-password
        public int PrimoScript => 5;

        // std_hatch_egg (scr_seq_0003_021), env.script of the egg hatch; constant; observed; QA: hgss-primo-egg-hatch
        public int HatchEggScript => 2021;

        // WaitABPress, the native "Oh?" waits in before the hatch; ARM9 root, rev 0; observed; QA: hgss-primo-egg-hatch
        public uint WaitABPressNative => 0x02041001;

        // Live clock, 7 u32, year since 2000 to second, all screens; ARM9 root, rev 0; observed; QA: hgss-rates-clock
        public uint LiveClock => 0x021D1058;

        // Clock weekday (u32, 0 Sunday), then hour (u32, 0 to 23) (clock + 0x0C); observed; QA: hgss-rates-clock
        public int LiveClockWeekdayOffset => 0x0C;

        // SaveArrayHeader[] (include/save.h), the save section table (saveData + 0x23014), 42 entries, ids 0 to 41, entry n id n; an entry: id, size, offset u32; checksum, slot u16;
        // its offset (u32) is from the sections' start: a section's data is at saveData + 0x10 + its offset; entry size and count constant; all observed; QA: hgss-rates-repel
        public int SaveSectionTableOffset => 0x23014;
        public int SaveSectionEntrySize => 16;
        public int SaveSectionCount => 42;
        public int SaveSectionOffsetField => 0x08;
        public int SaveSectionDataOffset => 0x10;

        // Roamer section id, RoamerSaveData (offset 0x68A4, size 0x6C on both versions); observed; QA: hgss-rates-repel
        public int RoamerSection => 21;

        // RoamerSaveData.repelSteps (u8), 0 with no Repel, -1 per step (section + 0x65); observed; QA: hgss-rates-repel
        public int RepelStepsOffset => 0x65;

        // repelSteps' width, u8; constant; observed; QA: hgss-rates-repel
        public int RepelStepsSize => 1;

        // std_repel_wore_off, env.script of the Repel message, in WaitABPressNative; observed; QA: hgss-rates-repel
        public int RepelMessageScript => 2022;

        // OverlayManager.data, the easy-chat and hatch apps' blocks (app + 0x1C); observed; QA: hgss-primo-egg-password
        public int AppDataOffset => 0x1C;

        // app.ovyId of the easy-chat app (overlay 102); constant; observed; QA: hgss-primo-egg-password
        public uint EasyChatOverlayId => 102;

        // app.ovyId of the egg hatch app (overlay 95); constant; observed; QA: hgss-primo-egg-hatch
        public uint HatchOverlayId => 95;

        // Easy-chat, two chosen words (u16 ids, 0xFFFF empty), slot i at + 2i; observed; QA: hgss-primo-egg-password
        public int EasyChatWordsOffset => 0x10;

        // Easy-chat, busy (u8), 1 while scrolling, presses dropped (data + 0x1C); observed; QA: hgss-primo-egg-password
        public int EasyChatBusyOffset => 0x1C;

        // Easy-chat, the current screen's handler (data + 0x20); observed; QA: hgss-primo-egg-password
        public int EasyChatScreenOffset => 0x20;

        // Easy-chat, the question's step (u8), 1 while its Yes/No reads input; observed; QA: hgss-primo-egg-password
        public int EasyChatQuestionStepOffset => 0x28;

        // Override of + 0x20 (u32), else 0: 0x021E8D61 opening, the question; observed; QA: hgss-primo-egg-password
        public int EasyChatQuestionOffset => 0x2C;

        // Easy-chat slot row (u8): 0 slots, 1 Confirm, 2 Cancel (data + 0x4C); observed; QA: hgss-primo-egg-password
        public int EasyChatSlotRowOffset => 0x4C;

        // Easy-chat slot column (u8), first or second slot (data + 0x4E); observed; QA: hgss-primo-egg-password
        public int EasyChatSlotColumnOffset => 0x4E;

        // Easy-chat grid cursor (u8), row x 3 + column, Left/Right wrap in a row; observed; QA: hgss-primo-egg-password
        public int EasyChatGroupCursorOffset => 0x50;

        // Easy-chat, word list scroll in rows (u16) (data + 0x54); observed; QA: hgss-primo-egg-password
        public int EasyChatListScrollOffset => 0x54;

        // Easy-chat, word list maximum scroll in rows (u16) (data + 0x56); observed; QA: hgss-primo-egg-password
        public int EasyChatListMaxScrollOffset => 0x56;

        // Easy-chat, word list column (u8) (data + 0x5A); observed; QA: hgss-primo-egg-password
        public int EasyChatListColumnOffset => 0x5A;

        // Easy-chat, word list on-screen row (u8), 0 to 4 (data + 0x5B); observed; QA: hgss-primo-egg-password
        public int EasyChatListRowOffset => 0x5B;

        // Easy-chat, 12 x u32 words per grid group, 0 when locked (data + 0xA4); observed; QA: hgss-primo-egg-password
        public int EasyChatGroupCountsOffset => 0xA4;

        // Easy-chat 12 u32 group starts in the word area, in words (data + 0xD4); observed; QA: hgss-primo-egg-password
        public int EasyChatGroupStartsOffset => 0xD4;

        // Easy-chat word area (u16 ids), unlocked groups' lists, alphabetical; observed; QA: hgss-primo-egg-password
        public int EasyChatGroupWordsOffset => 0x104;

        // Easy-chat handler of the slots, Confirm, Cancel; ov 102 root, rev 0; observed; QA: hgss-primo-egg-password
        public uint EasyChatSlotsScreen => 0x021E7AA5;

        // "Is this your answer?" handler, + 0x2C by Confirm; ov 102 root, rev 0; observed; QA: hgss-primo-egg-password
        public uint EasyChatQuestionScreen => 0x021E8D95;

        // Easy-chat screen handler of the group grid; overlay 102 root, rev 0; observed; QA: hgss-primo-egg-password
        public uint EasyChatGroupScreen => 0x021E8241;

        // Easy-chat screen handler of a group's word list; ov 102 root, rev 0; observed; QA: hgss-primo-egg-password
        public uint EasyChatListScreen => 0x021E87B5;

        // Hatch data, nickname Yes/No menu pointer; pre-question NULL unchecked; observed; QA: hgss-primo-egg-hatch
        public int HatchYesNoOffset => 0x88;

        // The hatch Yes/No menu's cursor (u8): 1 Yes, 2 No (menu + 0x19); observed; QA: hgss-primo-egg-hatch
        public int HatchYesNoCursorOffset => 0x19;

        // PartyMenu.partyMonIndex (u8), the highlighted slot 0-5, in the party menu's data; observed; QA: hgss-pickup
        public int PartyMenuMonIndexOffset => 0xC65;

        // PartyMenuState 1, app.state of the party menu's list (pick a Pokémon); constant; observed; QA: hgss-pickup
        public int PartyMenuList => 1;

        // PartyMenuState 2, context menu app.state (Summary, Switch, Item, Quit); constant; observed; QA: hgss-pickup
        public int PartyMenuContextMenu => 2;

        // PartyMenuState 15, app.state of the Item sub-menu (Give / Take); constant; observed; QA: hgss-pickup
        public int PartyMenuItemMenu => 15;

        // PartyMenuState 17, app.state of the "Received the X from Y." message; constant; observed; QA: hgss-pickup
        public int PartyMenuTakeMessage => 17;

        // The start menu's task function (task + 0x04), symbol not traced; ARM9 root; observed HeartGold only;
        // QA: none yet: hgss-static-dialga
        public uint StartMenuTask => 0x0203BEF1;

        // Start menu state (u16) in its task's environment (task.env + 0x26); observed; QA: hgss-static-shiny
        public int StartMenuStateOffset => 0x26;

        // Start menu state idle, the one taking keys (4, 5 in an app; 0x0F, 0x11 back); observed; QA: hgss-static-shiny
        public int StartMenuIdle => 3;

        // Start menu saving: 6, 7 after Save touch, 3 after write; observed HeartGold only; QA: hgss-static-anchor-walk
        public int StartMenuSaving => 7;

        // SaveData.saveCounter (u32), one higher per save (saveData + 0x23010); observed HeartGold only;
        // QA: hgss-static-anchor-walk
        public int SaveCounterOffset => 0x23010;

        // SaveData.lastGoodSector (u16), flips 0/1 per write; observed HeartGold only; QA: hgss-static-anchor-walk
        public int LastGoodSectorOffset => 0x2330A;

        // gSystem.mainTaskQueue, SysTaskQueue * (ARM9 root), and its SysTasks, func 0 when free; observed; QA: hgss-static-anchor-walk, hgss-auto-catch
        public uint SaveAppTaskRoot => 0x021D1124;
        public int SysTaskArrayOffset => 0x24;
        public int SysTaskSize => 0x1C;
        public int SysTaskCount => 160;
        public int SaveAppTaskFunctionOffset => 0x14;
        public int SaveAppDataOffset => 0x10;

        // Save app, the queue's last task: place and func (ARM9 root, no symbol) seen once, data TouchSaveAppData * with its state seen in one session, 4 and 7 with Yes/No up; HeartGold only; QA: hgss-static-anchor-walk
        public int SaveAppTaskOffset => 0x08;
        public uint SaveAppTaskFunction => 0x0225D701;
        public int SaveAppStateOffset => 0x0C;
        public uint SaveAppAskSave => 4;
        public uint SaveAppAskOverwrite => 7;

        // App's init (app + 0x00); no symbol; ARM9 root, English HeartGold; observed; QA: none yet: hgss-static-dialga
        public uint PartyMenuInit => 0x02078E31;

        // App's init (app + 0x00); no symbol; ARM9 root, English HeartGold; observed; QA: none yet: hgss-static-dialga
        public uint SummaryInit => 0x02088299;

        // Summary app.state once drawn; 0, 1 load (~1 s), ignore soft reset; observed; QA: none yet: hgss-static-dialga
        public int SummaryShown => 2;

        // _02111868.overlayManager, OverlayManager *; ARM9 root; static-encounter-milestones 7a; QA: hgss-static-shiny
        public uint MainOverlayManager => 0x0211186C;

        // OverlayManager.exec, the app's main (+ 0x04); observed; static-encounter-milestones 7a; QA: hgss-static-shiny
        public int OverlayExecOffset => 0x04;

        // IntroMovie_Main, exec in the intro; ov 60 root; static-encounter-milestones 7a; QA: hgss-static-shiny
        public uint IntroMovieMain => 0x021E6C09;

        // skipAllowed (u8), 1: intro takes A (data + 0x628); static-encounter-milestones 7a; QA: hgss-static-shiny
        public int IntroSkipAllowedOffset => 0x628;

        // FieldSystem.phoneRingManager; its flags (u8) at + 0x00, bit 0 active (FS + 0x114); observed;
        // QA: hgss-phone-stones-call
        public int PhoneRingManagerOffset => 0x114;

        // The ring manager's callerId (u8), 255 none (manager + 0x02); observed; QA: hgss-phone-stones-call
        public int PhoneRingCallerOffset => 0x02;

        // SavePokegear (saveData + 0xBAF0); observed; QA: hgss-phone-stones-gina
        public int PokegearSaveOffset => 0xBAF0;

        // SavePokegear callPersistentState.rematches, 4 bytes per contact id: u16 flags (bit 1 hasGift), u16 giftItem
        // (pokegear + 0x4B8); observed; QA: hgss-phone-stones-gina
        public int PhoneGiftsOffset => 0x4B8;

        // SavePokegear.phoneContacts, u8 ids, 0xFF empty (pokegear + 0x60C); observed; QA: hgss-phone-stones-refused
        public int PhoneContactsOffset => 0x60C;

        // NUM_PHONE_CONTACTS, the entries in phoneContacts; constant; observed; QA: hgss-phone-stones-refused
        public int PhoneContactCount => 75;

        // Bag.items, the Items pocket, u16 item then u16 count (saveData + 0x654); observed; QA: hgss-phone-stones-gina
        public int ItemsPocketOffset => 0x654;

        // NUM_BAG_ITEMS, the slots in the Items pocket; constant; observed; QA: hgss-phone-stones-gina
        public int ItemsPocketSlots => 165;

        // SaveVarsFlags.flags, flag n is bit n & 7 of byte n >> 3 (saveData + 0x10D4), observed; FLAG_BEAT_RADIO_TOWER_ROCKETS, constant, observed 0 only, never seen set; QA: hgss-phone-stones-refused
        // Contest running (Save_VarsFlags_CheckBugContestFlag), then FLAG_DAILY_DID_BUG_CONTEST; constants; observed 0 and 1; QA: none yet: hgss-bug-contest-enter
        public int EventFlagsOffset => 0x10D4;
        public int RadioTowerFlag => 0xC6;
        public int BugContestRunningFlag => 0x996;
        public int BugContestDoneTodayFlag => 0xAA7;

        // FieldSystem's BugContest * (FS + 0x118), 0 outside a contest; in it the weekday it was entered on (u8), bits (u8: bit 0 caught, set as the "Caught!" screen is left, bit 1 National Dex),
        // Sport Balls (u16, written when a battle ends) and minutes (u32); observed, the National Dex bit 0 only; QA: none yet: hgss-bug-contest-enter
        public int BugContestOffset => 0x118;
        public int BugContestWeekdayOffset => 0x16;
        public int BugContestBitsOffset => 0x17;
        public int BugContestBallsOffset => 0x18;
        public int BugContestMinutesOffset => 0x1C;

        // Pokedex.nationalDex (u8), 1 with the National Dex (saveData + 0x15FF); decomp, observed 0 only; QA: none yet: hgss-bug-contest-enter
        public int NationalDexOffset => 0x15FF;

        // Contest "Caught!" app's init (app + 0x00), no symbol, overlay 111 root, rev 0; its state (u32, data + 0x30), 2 at the message, 3 after A; observed, one run per version; QA: none yet: a shiny caught in the contest
        public uint BugContestCaughtInit => 0x021E5901;
        public int BugContestCaughtStateOffset => 0x30;

        // The Pokégear app's init (app + 0x00); overlay root, rev 0; observed; QA: hgss-phone-stones-call
        public uint PokegearInit => 0x021E642D;

        // PokegearAppData.childApplication, OverlayManager * (data + 0x70); observed; QA: hgss-phone-stones-call
        public int PokegearChildOffset => 0x70;

        // PokegearAppData.childAppdata (data + 0x64); observed; QA: hgss-phone-stones-call
        public int PokegearChildDataOffset => 0x64;

        // PokegearPhoneAppData.callContext (child data + 0xC4); observed; QA: hgss-phone-stones-call
        public int PhoneCallContextOffset => 0xC4;

        // Call state.mainState (s32): 1 playing, 2 waiting for a button, 3 hang-up tone, 0 over (context + 0x88);
        // observed; QA: hgss-phone-stones-call
        public int PhoneCallStateOffset => 0x88;

        // Call state.callerID (u8) (context + 0xA0); observed; QA: hgss-phone-stones-call
        public int PhoneCallCallerOffset => 0xA0;

        // Call state.scriptID (u16) (context + 0xA6); observed; QA: hgss-phone-stones-call
        public int PhoneCallScriptOffset => 0xA6;

        // Bag app's init (app + 0x00), HeartGold and SoulSilver; root, rev 0; observed; QA: hgss-fishing
        public uint BagInit => 0x021F9381;

        // Bag app's view, pointer (data + 0x234); observed; QA: hgss-fishing
        public int BagViewOffset => 0x234;

        // Bag view's scroll of the open pocket (u16), 6 per page (view + 0x5E); observed; QA: hgss-fishing
        public int BagScrollOffset => 0x5E;

        // Bag view's open pocket (u8), 7 Key Items (view + 0x64); observed; QA: hgss-fishing
        public int BagPocketOffset => 0x64;

        // Bag view's selected item (u16) (view + 0x66); observed; QA: hgss-fishing
        public int BagItemOffset => 0x66;

        // Registered items, 2 u16, Y then the touch button (saveData + 0xDEC); observed; QA: hgss-fishing
        public int RegisteredItemsOffset => 0xDEC;

        // Key Items pocket, u16 item then u16 count (saveData + 0x8E8); observed; QA: hgss-fishing
        public int KeyItemsPocketOffset => 0x8E8;

        // The slots in the Key Items pocket; constant; from the spike's probe; QA: hgss-fishing
        public int KeyItemsPocketSlots => 50;

        // Task_OverworldFish, task function of a cast; overlay 1 root, rev 0; observed; QA: hgss-fishing
        public uint FishingTask => 0x021FC699;

        // The cast rod's item id (u32) in the fishing task's work (work + 0x04); observed; QA: hgss-fishing
        public int FishingRodItemOffset => 0x04;

        // The rod's SysTask * in the fishing task's work (work + 0x14); observed; QA: hgss-fishing
        public int FishingRodTaskOffset => 0x14;

        // Rod's state (u32, + 0x0C), then counter (u32, + 0x10), in SysTask data; observed; QA: hgss-fishing
        public int FishingRodStateOffset => 0x0C;

        // The entries in TextPrinterTasks; constant; observed; QA: hgss-fishing
        public int TextPrinterSlots => 8;

        // Task_PrintRegisteredKeyItemUseMessage, a refused rod; root, rev 0; observed; QA: hgss-fishing
        public uint RefusedItemTask => 0x0206518D;

        // Refusal's printer slot (u16, work + 0x14), then its state (u16, + 0x16); observed; QA: hgss-fishing
        public int RefusedItemPrinterOffset => 0x14;

        // Battle bag: task (overlay 8 root); in its data the state, page, pocket (u8) and item tables (u16 item, count);
        // at [data + 0x00] last used pocket and item, slot and scroll (+ pocket); observed; QA: hgss-auto-catch
        public uint BattleBagTask => 0x02222671;
        public int BattleScreenArgumentsOffset => 0x00;
        public int BattleBagStateOffset => 0x114A;
        public int BattleBagPageOffset => 0x114C;
        public int BattleBagPocketOffset => 0x114D;
        public int BattleBagItemsOffset => 0x3C;
        public int BattleBagPocketSize => 0x90;
        public int BattleBagBallsPocket => 2;
        public int BattleBagLastPocketOffset => 0x1F;
        public int BattleBagLastItemOffset => 0x20;
        public int BattleBagSlotOffset => 0x27;
        public int BattleBagScrollOffset => 0x2C;

        // Battle party list: task (overlay 8 root), state, slot (u8), order (u8[6], HeartGold only); observed; QA: hgss-auto-catch-faint
        public uint BattlePartyListTask => 0x0221BE99;
        public int BattlePartyListStateOffset => 0x2078;
        public int BattlePartyListSlotOffset => 0x11;
        public int BattlePartyListOrderOffset => 0x2C;

        // Battle conditions: terrain, time (s32), fishing (u32, bit 3), Pokedex * in BS; caught flags in the Pokedex;
        // weather (u32) in ctx; observed, terrain 7, time 3 and the fishing bit HeartGold only, a cave's values decomp only; QA: hgss-auto-catch
        public int BattleTerrainOffset => 0x2400;
        public int BattleTimeOffset => 0x2410;
        public int BattleFishingOffset => 0x2478;
        public uint BattleFishingBit => 0x08;
        public int BattlePokedexOffset => 0x60;
        public int PokedexCaughtOffset => 0x04;
        public int BattleWeatherOffset => 0x180;

        // ctx.script file of a thrown ball; constant; observed; QA: hgss-auto-catch
        public int BallThrowScript => 11;

        // Layout flag, not an address.
        public PartyAddressing PartyAddressing => PartyAddressing.Anchor;

        // Layout flag, not an address.
        public PokemonScheme PokemonScheme => PokemonScheme.Gen4;
    }
}
