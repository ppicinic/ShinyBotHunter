namespace ShinyBotHunter.Persistence
{
    // One row per distinct (phase, ROM copy, form, species) of a game; every count in the cache tree is a sum of these.
    public record CountRow(string Milestone, string GameFileName, string FormCode, int Species, long Encounters, long ShinyEncounters);

    // The phase count: encounters after the last shiny or, when the last row is that shiny (Held), after the shiny before it,
    // so the last shiny is included. GameFileName null is the phase across all ROM copies.
    public record ProgressRow(string Milestone, string? GameFileName, int SinceLastShiny, bool Held);
}
