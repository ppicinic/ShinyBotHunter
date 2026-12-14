namespace ShinyBotHunter.GameIdentity
{
    // Append-only: values are persisted (Postgres encounters.Game, Mongo), so reordering rewrites existing rows.
    public enum GameFlavor
    {
        HGSS,
        RS,
        DP,
        // Its own flavor: Platinum's RAM map differs from Diamond and Pearl's.
        Pt,
    }
}
