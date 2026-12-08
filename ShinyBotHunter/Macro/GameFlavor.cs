namespace ShinyBotHunter.Macro
{
    /// <summary>
    /// Append-only. Values are persisted (Postgres <c>encounters.Game</c>, Mongo documents), so
    /// inserting or reordering members rewrites the meaning of existing rows.
    /// </summary>
    public enum GameFlavor
    {
        HGSS,
        /// <summary>Ruby and Sapphire. Paired like HGSS: same macros, same RAM map.</summary>
        RS,
        /// <summary>Diamond and Pearl. Paired like HGSS: same macros, same RAM map.</summary>
        DP,
        /// <summary>Platinum. Its own flavor: its RAM map differs from Diamond and Pearl's.</summary>
        Pt,
    }
}
