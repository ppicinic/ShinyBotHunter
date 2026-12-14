using ShinyBotHunter.Emulators;

namespace ShinyBotHunter.Service.Pointers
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

        // The player's facing (u8) at the dereferenced anchor + this; no decomp symbol; QA: hgss-navigate-heal-return
        public int FacingOffset => 0x1DC4;

        // The three starter previews, party-sized, at the dereferenced anchor + this; no symbol; QA: hgss-starter-fault
        public uint StarterPreviewOffset => 0x1BC00;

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

        // task function, [taskman + 4]; +0x08 is its state; QA: hgss-navigate-heal-return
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

        // evo.summary, the summary app's OverlayManager *, set only in state 23; QA: hgss-route33-evolve-learn-replace
        public int EvolutionSummaryOffset => 0x38;

        // OverlayManager.proc_state (u32); summary: 8 move list, 9 confirm; QA: hgss-route33-evolve-learn-replace
        public int OverlayProcStateOffset => 0x14;

        // evo.printer (u8), the text printer slot of the scene's message (evo + 0x65); QA: hgss-route33-evolve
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

        // task.env, the ScriptEnvironment while the task is Task_RunScripts (taskman + 0x0C); QA: hgss-heal-variants
        public int ScriptEnvironmentOffset => 0x0C;

        // env.check, the environment's magic (env + 0x00); QA: hgss-heal-variants
        public int ScriptEnvironmentCheckOffset => 0x00;

        // env.check's value, 222271 (0x3643F); constant; QA: hgss-heal-variants
        public uint ScriptEnvironmentMagic => 222271;

        // env.script (u16): 1 the map's NPC script, 2003 std_survive_poisoning (env + 0x0A); QA: hgss-heal-variants
        public int ScriptIdOffset => 0x0A;

        // env.textPrinterNum (u8), the printing native's slot, stale once done (env + 0x05); QA: hgss-heal-variants
        public int ScriptPrinterOffset => 0x05;

        // env.ctx[0], the first of three ScriptContext pointers, ctx[i] at + 4*i (env + 0x38); QA: hgss-heal-variants
        public int ScriptContextsOffset => 0x38;

        // ctx.mode (u8): 0 stopped, 1 running bytecode, 2 waiting in a native (ctx + 0x01); QA: hgss-heal-variants
        public int ScriptContextModeOffset => 0x01;

        // ctx.native, the native waited in while mode is 2, Thumb bit set (ctx + 0x04); QA: hgss-heal-variants
        public int ScriptContextNativeOffset => 0x04;

        // Task_RunScripts, the task function while a field script runs; ARM9 root, rev 0; QA: hgss-heal-variants
        public uint RunScriptsTask => 0x0203FF45;

        // The nurse's heal animation child task after Yes, no symbol; overlay root, rev 0; QA: hgss-heal-variants
        public uint HealAnimationTask => 0x0224BB91;

        // std_survive_poisoning, env.script of the "survived the poisoning" message; constant; QA: hgss-poison-walk
        public int SurvivePoisoningScript => 2003;

        // std_field_headbutt (constants/std_script.h:646), env.script of a headbutt tree; constant; QA: hgss-headbutt
        public int HeadbuttScript => 10014;

        // ov01_021EF348 (ScrCmd_NPCMsg), a message printing or at its arrow; ov 1 root, rev 0; QA: hgss-heal-variants
        public uint PrintingNative => 0x021EF349;

        // sub_020477C0 (ScrCmd_GetMenuChoice), a Yes/No or list menu is open; ARM9 root, rev 0; QA: hgss-heal-variants
        public uint MenuChoiceNative => 0x020477C1;

        // sub_02041074 (ScrCmd_WaitButton), waiting for A or B; ARM9 root, rev 0; QA: hgss-heal-variants
        public uint WaitButtonNative => 0x02041075;

        // WaitButtonOrDelay; ARM9 root, rev 0; decomp only; QA: hgss-heal-variants
        public uint WaitButtonOrDelayNative => 0x02041041;

        // WaitButtonOrDpad; ARM9 root, rev 0; decomp only; QA: hgss-heal-variants
        public uint WaitButtonOrDpadNative => 0x020410F1;

        // sub_020415E0 (ScrCmd_060), a sign awaiting a new A, B or d-pad key; ARM9 root, rev 0; QA: hgss-sign-walk
        public uint SignWaitNative => 0x020415E1;

        // sub_02041520 (TrainerTips), a sign printing, A/B ignored till its arrow; ARM9 root, rev 0; QA: hgss-sign-walk
        public uint SignPrintingNative => 0x02041521;

        // sTextPrinterTasks (SysTask *[8], text.c), NULL slot: no printer; ARM9 root, rev 0; QA: hgss-heal-variants
        public uint TextPrinterTasks => 0x021D1F74;

        // SysTask.data, the task's TextPrinter (task + 0x10); QA: hgss-heal-variants
        public int TextPrinterTaskDataOffset => 0x10;

        // TextPrinter.template.currentChar (u16 *), the next character, held at the arrow; QA: hgss-static-dialga
        public int TextPrinterCurrentCharOffset => 0x00;

        // TextPrinter.state (u8): 0, 4, 5, 6 drawing; 2, 3, 7, 8 at the arrow (printer + 0x28); QA: hgss-heal-variants
        public int TextPrinterStateOffset => 0x28;

        // FieldSystem.saveData, SaveData * (FS + 0x0C); QA: hgss-primo-egg-password
        public int SaveDataOffset => 0x0C;

        // PlayerProfile.id (u16), visible trainer ID, secret ID next (saveData + 0x84); QA: hgss-primo-egg-password
        public int TrainerIdOffset => 0x84;

        // Daycare.egg_cycles (u8), the egg step counter (saveData + 0x17E8); QA: hgss-primo-egg-hatch
        public int EggStepCounterOffset => 0x17E8;

        // env's specials, 14 x u16 from VAR_SPECIAL_x8000; 0x800C at + 0xA4 (env + 0x8C); QA: hgss-primo-egg-password
        public int ScriptSpecialVarsOffset => 0x8C;

        // scr_seq_T22PC0101_004, Primo's password script, env.script; constant; QA: hgss-primo-egg-password
        public int PrimoScript => 5;

        // std_hatch_egg (scr_seq_0003_021), env.script of the egg hatch; constant; QA: hgss-primo-egg-hatch
        public int HatchEggScript => 2021;

        // WaitABPress, the native "Oh?" waits in before the hatch; ARM9 root, rev 0; QA: hgss-primo-egg-hatch
        public uint WaitABPressNative => 0x02041001;

        // The live clock, 7 x u32, year since 2000 to second, on every screen; ARM9 root, rev 0; QA: hgss-rates-clock
        public uint LiveClock => 0x021D1058;

        // The clock's weekday (u32, 0 Sunday), then the hour (u32, 0 to 23) (clock + 0x0C); QA: hgss-rates-clock
        public int LiveClockWeekdayOffset => 0x0C;

        // SaveArrayHeader[] (include/save.h), the save section table (saveData + 0x23014); QA: hgss-rates-repel
        public int SaveSectionTableOffset => 0x23014;

        // One SaveArrayHeader: id u32, size u32, offset u32, checksum u16, slot u16; constant; QA: hgss-rates-repel
        public int SaveSectionEntrySize => 16;

        // The table's entries, ids 0 to 41, entry n id n; constant; QA: hgss-rates-repel
        public int SaveSectionCount => 42;

        // SaveArrayHeader.offset (u32), the section's place after the sections' start; QA: hgss-rates-repel
        public int SaveSectionOffsetField => 0x08;

        // The sections' start: a section's data is at saveData + 0x10 + its offset; QA: hgss-rates-repel
        public int SaveSectionDataOffset => 0x10;

        // The roamer section's id, RoamerSaveData (offset 0x68A4, size 0x6C on both versions); QA: hgss-rates-repel
        public int RoamerSection => 21;

        // RoamerSaveData.repelSteps (u8), 0 with no Repel, down one per step (section + 0x65); QA: hgss-rates-repel
        public int RepelStepsOffset => 0x65;

        // repelSteps' width, u8; constant; QA: hgss-rates-repel
        public int RepelStepsSize => 1;

        // std_repel_wore_off, env.script of "Repel's effect wore off...", in WaitABPressNative; QA: hgss-rates-repel
        public int RepelMessageScript => 2022;

        // OverlayManager.data, the easy-chat and hatch apps' blocks (app + 0x1C); QA: hgss-primo-egg-password
        public int AppDataOffset => 0x1C;

        // app.ovyId of the easy-chat app (overlay 102); constant; QA: hgss-primo-egg-password
        public uint EasyChatOverlayId => 102;

        // app.ovyId of the egg hatch app (overlay 95); constant; QA: hgss-primo-egg-hatch
        public uint HatchOverlayId => 95;

        // Easy-chat, the two chosen words (u16 ids, 0xFFFF empty), slot i at + 2i; QA: hgss-primo-egg-password
        public int EasyChatWordsOffset => 0x10;

        // Easy-chat, busy (u8), 1 while the list scrolls and drops presses (data + 0x1C); QA: hgss-primo-egg-password
        public int EasyChatBusyOffset => 0x1C;

        // Easy-chat, the current screen's handler (data + 0x20); QA: hgss-primo-egg-password
        public int EasyChatScreenOffset => 0x20;

        // Easy-chat, the question's step (u8), 1 while its Yes/No reads input; QA: hgss-primo-egg-password
        public int EasyChatQuestionStepOffset => 0x28;

        // Easy-chat override of + 0x20 (u32), else 0: 0x021E8D61 opening, the question; QA: hgss-primo-egg-password
        public int EasyChatQuestionOffset => 0x2C;

        // Easy-chat, slot screen row (u8): 0 the slots, 1 Confirm, 2 Cancel (data + 0x4C); QA: hgss-primo-egg-password
        public int EasyChatSlotRowOffset => 0x4C;

        // Easy-chat, slot screen column (u8), the first or second slot (data + 0x4E); QA: hgss-primo-egg-password
        public int EasyChatSlotColumnOffset => 0x4E;

        // Easy-chat, group grid cursor (u8), row x 3 + column, Left/Right wrap in a row; QA: hgss-primo-egg-password
        public int EasyChatGroupCursorOffset => 0x50;

        // Easy-chat, word list scroll in rows (u16) (data + 0x54); QA: hgss-primo-egg-password
        public int EasyChatListScrollOffset => 0x54;

        // Easy-chat, word list maximum scroll in rows (u16) (data + 0x56); QA: hgss-primo-egg-password
        public int EasyChatListMaxScrollOffset => 0x56;

        // Easy-chat, word list column (u8) (data + 0x5A); QA: hgss-primo-egg-password
        public int EasyChatListColumnOffset => 0x5A;

        // Easy-chat, word list on-screen row (u8), 0 to 4 (data + 0x5B); QA: hgss-primo-egg-password
        public int EasyChatListRowOffset => 0x5B;

        // Easy-chat, 12 x u32 words per grid group, 0 when locked (data + 0xA4); QA: hgss-primo-egg-password
        public int EasyChatGroupCountsOffset => 0xA4;

        // Easy-chat, 12 x u32 each group's start in the word area, in words (data + 0xD4); QA: hgss-primo-egg-password
        public int EasyChatGroupStartsOffset => 0xD4;

        // Easy-chat, the word area (u16 ids), unlocked groups' lists, alphabetical; QA: hgss-primo-egg-password
        public int EasyChatGroupWordsOffset => 0x104;

        // Easy-chat handler of the two slots, Confirm and Cancel; overlay 102 root, rev 0; QA: hgss-primo-egg-password
        public uint EasyChatSlotsScreen => 0x021E7AA5;

        // The "Is this your answer?" handler, set at + 0x2C by Confirm; ov 102 root, rev 0; QA: hgss-primo-egg-password
        public uint EasyChatQuestionScreen => 0x021E8D95;

        // Easy-chat screen handler of the group grid; overlay 102 root, rev 0; QA: hgss-primo-egg-password
        public uint EasyChatGroupScreen => 0x021E8241;

        // Easy-chat screen handler of a group's word list; overlay 102 root, rev 0; QA: hgss-primo-egg-password
        public uint EasyChatListScreen => 0x021E87B5;

        // Hatch data, the nickname Yes/No menu pointer; NULL before the question not checked; QA: hgss-primo-egg-hatch
        public int HatchYesNoOffset => 0x88;

        // The hatch Yes/No menu's cursor (u8): 1 Yes, 2 No (menu + 0x19); QA: hgss-primo-egg-hatch
        public int HatchYesNoCursorOffset => 0x19;

        // PartyMenu.partyMonIndex (u8), the highlighted slot 0-5, in the party menu's data; QA: hgss-pickup
        public int PartyMenuMonIndexOffset => 0xC65;

        // PartyMenuState 1, app.state of the party menu's list (pick a Pokémon); constant; QA: hgss-pickup
        public int PartyMenuList => 1;

        // PartyMenuState 2, app.state of the context menu (Summary, Switch, Item, Quit); constant; QA: hgss-pickup
        public int PartyMenuContextMenu => 2;

        // PartyMenuState 15, app.state of the Item sub-menu (Give / Take); constant; QA: hgss-pickup
        public int PartyMenuItemMenu => 15;

        // PartyMenuState 17, app.state of the "Received the X from Y." message; constant; QA: hgss-pickup
        public int PartyMenuTakeMessage => 17;

        // The start menu's task function (task + 0x04), symbol not traced; ARM9 root; QA: hgss-static-anchor-walk
        public uint StartMenuTask => 0x0203BEF1;

        // The start menu's state, a u16 in the start menu task's environment (task.env + 0x26); QA: hgss-static-shiny
        public int StartMenuStateOffset => 0x26;

        // Start menu state open and idle, the one taking keys (4, 5 in an app; 0x0F, 0x11 back); QA: hgss-static-shiny
        public int StartMenuIdle => 3;

        // Start menu state when saving: 6, then 7 after the Save touch, 3 after the write; QA: hgss-static-anchor-walk
        public int StartMenuSaving => 7;

        // SaveData.saveCounter (u32), one higher per save (saveData + 0x23010); QA: hgss-static-anchor-walk
        public int SaveCounterOffset => 0x23010;

        // SaveData.lastGoodSector (u16), flips 0 and 1 when a write ends; QA: hgss-static-anchor-walk
        public int LastGoodSectorOffset => 0x2330A;

        // The word whose list holds the save app's task at + 0x08; root; QA: hgss-static-anchor-walk
        public uint SaveAppTaskRoot => 0x021D1124;

        // The save app's task, [[SaveAppTaskRoot] + 0x08]; QA: hgss-static-anchor-walk
        public int SaveAppTaskOffset => 0x08;

        // The save app task's function (task + 0x14); QA: hgss-static-anchor-walk
        public int SaveAppTaskFunctionOffset => 0x14;

        // The save app task's function; symbol not traced; static ARM9 root; QA: hgss-static-anchor-walk
        public uint SaveAppTaskFunction => 0x0225D701;

        // TouchSaveAppData *, the save app's block (task + 0x10); QA: hgss-static-anchor-walk
        public int SaveAppDataOffset => 0x10;

        // TouchSaveAppData.state (block + 0x0C); QA: hgss-static-anchor-walk
        public int SaveAppStateOffset => 0x0C;

        // TouchSaveAppData.state at "Would you like to save the game?", Yes/No up; QA: hgss-static-anchor-walk
        public uint SaveAppAskSave => 4;

        // TouchSaveAppData.state at "There is already a saved file...", Yes/No up; QA: hgss-static-anchor-walk
        public uint SaveAppAskOverwrite => 7;

        // The party menu app's init function (app + 0x00); ARM9 root, English HeartGold; QA: hgss-static-dialga
        public uint PartyMenuInit => 0x02078E31;

        // The summary app's init function (app + 0x00); ARM9 root, English HeartGold; QA: hgss-static-dialga
        public uint SummaryInit => 0x02088299;

        // The summary's app.state once drawn; 0 and 1 load (about 1 s) and ignore a soft reset; QA: hgss-static-dialga
        public int SummaryShown => 2;

        // Layout flag, not an address.
        public PartyAddressing PartyAddressing => PartyAddressing.Anchor;

        // Layout flag, not an address.
        public PokemonScheme PokemonScheme => PokemonScheme.Gen4;
    }
}
