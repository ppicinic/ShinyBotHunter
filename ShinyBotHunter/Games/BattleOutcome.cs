namespace ShinyBotHunter.Games
{
    // Numbered as the HGSS outcome byte numbers it (hgss-state-reader.md, OutcomeOffset).
    public enum BattleOutcome
    {
        Won = 1,
        Lost = 2,
        Draw = 3,
        Caught = 4,
        Fled = 5,
    }
}
