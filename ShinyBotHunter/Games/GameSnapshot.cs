namespace ShinyBotHunter.Games
{
    public readonly record struct GameSnapshot(
        GameScreen Screen,
        BattleOutcome? Outcome, int? Script, int? Prompt, uint? TaskFunction, uint? Native = null, int? SummaryState = null,
        int? TextPrinter = null, int? AppState = null, int? PartyMonIndex = null, uint? AppInit = null,
        int? StartMenuState = null, uint? TextCursor = null, int? Question = null, string? MenuEntries = null,
        (int Map, int X, int Y)? Tile = null, int? SummaryCursor = null)
    {
        // RenderText's waits for A or B at the arrow (pointer-discovery.md, "Text printer state (2026-10-24)");
        // 3, 7 and 8 are decomp only.
        public bool AtTextArrow() => TextPrinter is 2 or 3 or 7 or 8;
    }
    // Each field is null unless Screen carries it; which screens set which field is in each flavor's state reader
    // (HgssFieldSystemStateReader, RsStateReader, DpptStateReader) and docs/specs/hgss-state-reader.md.
}
