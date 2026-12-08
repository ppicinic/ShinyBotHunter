namespace ShinyBotHunter.Games
{
    public readonly record struct GameSnapshot(
        GameScreen Screen,
        BattleOutcome? Outcome, int? Script, int? Prompt, uint? TaskFunction, uint? Native = null, int? SummaryState = null,
        int? TextPrinter = null, int? AppState = null, int? PartyMonIndex = null, uint? AppInit = null,
        int? StartMenuState = null, uint? TextCursor = null, int? Question = null, string? MenuEntries = null,
        (int Map, int X, int Y)? Tile = null)
    {
        // RenderText's waits for A or B at the arrow (pointer-discovery.md, "Text printer state (2026-10-24)"); 3, 7 and 8
        // are decomp only.
        public bool AtTextArrow() => TextPrinter is 2 or 3 or 7 or 8;
    }
    // null unless Screen carries it: Outcome on BattleOver; Script on BattleScript, and on FieldTask while a field script
    // runs (env.script); Prompt on the prompts and Evolution; TaskFunction on FieldTask; Native on FieldTask while the
    // field script's innermost live context waits in a native; SummaryState on Evolution at evo.state 23 (the summary
    // app's proc_state); TextPrinter on Evolution and on FieldTask while a field script runs, pr.state of the screen's
    // printer when its slot (evo.printer, env.printer) is 0 and not NULL, and on BattleMoveLearnPrompt and OtherApp, pr.state
    // of slot 0. AppState on OtherApp, app.state (the party menu's PartyMenuState); PartyMonIndex on OtherApp, the party
    // menu's partyMonIndex, null when [app + 0x1C] is NULL; AppInit on OtherApp, the word at app + 0x00 (the app's init
    // function). StartMenuState on FieldTask while the task function is the start menu's, the u16 at [taskman + 0x0C] +
    // 0x26 (3 idle). TextCursor wherever TextPrinter is at the arrow (AtTextArrow), the u32 at printer + 0x00 (the
    // printer's current character): different for every box, and it does not change while the printer waits at an arrow.
    // That list is HGSS's (HgssFieldSystemStateReader). On RS (RsStateReader): Outcome on every battle screen when
    // gBattleOutcome has a shared value; Prompt on BattleMenu, the action cursor; TextPrinter on BattleMessage, the battle
    // window's state. With trainingReads, also: Prompt on Evolution, the scene task's data[0]; Question on Evolution while
    // its move prompt waits (data[0] 21, data[8] 4), data[9]: 5 "Delete a move?", 10 "Stop learning?"; TextPrinter on
    // Evolution, the battle window's state, where the scene prints; PartyMonIndex on Evolution, data[12], the evolving
    // slot; on OtherApp for the battle party screen, TaskFunction (the list's or the popup's), and only once callback 2 is
    // CB2_PartyMenuMain PartyMonIndex (the party cursor) and AppState (gPaletteFade.active, 1 while it fades); on OtherApp for the forget-a-move screen, in battle or in the scene (data[0] 21, data[8] 6), Prompt (its
    // cursor), TaskFunction (the summary's input task or its destroy task while one is active, else null) and AppState
    // (gPaletteFade.active, 1 while the screen fades); on FieldTask, TextPrinter (the field message window's state),
    // Native (the field script's native) and TaskFunction (Task_HandleYesNoInput while that task is active); on FieldTask
    // while the start menu's input task takes keys under CB2_Overworld (its data[0] 1), TaskFunction (that task), Prompt
    // (the start cursor), MenuEntries (the start menu's action ids) and AppState (gPaletteFade.active); on OtherApp for
    // the field party screen
    // (callback 2 CB2_PartyMenuMain out of battle), TaskFunction (the list's, the Pokémon submenu's or the ITEM submenu's
    // task function while one is active, else null), TextPrinter (the menu window's state) while
    // gPartyMenuMessage_IsPrinting is 1, and with one of the tasks active PartyMonIndex (the party cursor) and AppState
    // (gPaletteFade.active), Prompt (sPokeMenuCursorPos) under either submenu and MenuEntries (the Pokémon submenu's entry
    // ids) under the Pokémon submenu; MenuEntries is the ids comma-separated in decimal; PartyMonIndex on BattleMenu (the battler's party slot); Prompt on BattleMoveList (the move cursor); Prompt (the
    // level-up box page, 1 or 2) and PartyMonIndex (the getter's slot) on BattleExpPrompt; Prompt (1), PartyMonIndex
    // (the getter's slot) and Question (5 "Delete a move?", 10 "Stop learning?") on BattleMoveLearnPrompt; Outcome and
    // PartyMonIndex (the fainted slot) on BattleScript, "Use next POKéMON?".
    // On DPPt (DpptStateReader): Tile (the save data's map, x and y) on FieldFree and FieldTask; TaskFunction on FieldTask,
    // with TextPrinter (printer slot 0's state, null when the slot is NULL) and Native (script context 0's waiting
    // function) under the script task, and Prompt (the cursor), StartMenuState and MenuEntries (all 7 item bytes; how many
    // are shown and what fills the tail is unconfirmed) under the start menu; Prompt (the cursor) and AppState (the step)
    // on StarterChoice; AppState on BattleStarting and OtherApp.
}
