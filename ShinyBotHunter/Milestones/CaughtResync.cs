using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Milestones
{
    // From is null for a new record; CaughtAs is null when it is the same as From.
    public record ResyncChange(string? From, string To, string? CaughtAs, string Milestone, string Pid);

    public record ResyncDraft(IReadOnlyList<ResyncChange> Changes, int Matching, int NotFound, bool Stored = false);

    public static class CaughtResync
    {
        private const ushort Nincada = 290, Shedinja = 292;

        internal static (ResyncDraft Draft, List<CaughtPokemon> Records) Draft(GameFlavor game, string gameFileName,
            IEnumerable<CaughtPokemon> caught, IEnumerable<PokemonData> seen)
        {
            var seenByPid = seen.ToLookup(p => p.PID);
            // The caught list has no order of its own, and a commit compares two drafts line by line.
            var ofFile = caught.Where(r => r.GameFileName == gameFileName)
                .OrderBy(r => r.Phase, StringComparer.Ordinal).ThenBy(r => r.Pokemon.PID).ThenBy(r => r.Id).ToList();
            var shedinjaPids = ofFile.Where(r => r.Pokemon.Species == Shedinja).Select(r => r.Pokemon.PID).ToHashSet();
            var changes = new List<ResyncChange>();
            var records = new List<CaughtPokemon>();
            int matching = 0, notFound = 0;
            foreach (var record in ofFile)
            {
                uint pid = record.Pokemon.PID;
                var fills = GoalPresets.Fills(game, record.Pokemon.Species);
                var found = seenByPid[pid].Where(p => fills.Contains(p.Species)).ToList();
                if (found.Count == 0)
                {
                    notFound++;
                }
                else if (found.Any(p => p.Species == record.Pokemon.Species))
                {
                    matching++;
                }
                else
                {
                    Add(record, record.Id, record.Pokemon.EvolvedInto(found[0]), record.Pokemon.Name, record.Original?.Name);
                }
                if (record.AsCaught.Species == Nincada && seenByPid[pid].FirstOrDefault(p => p.Species == Shedinja) is { } shedinja && shedinjaPids.Add(pid))
                {
                    Add(record, Guid.NewGuid(), record.AsCaught.EvolvedInto(shedinja), null, record.AsCaught.Name);
                }
            }
            return (new ResyncDraft(changes, matching, notFound), records);

            void Add(CaughtPokemon record, Guid id, PokemonData pokemon, string? from, string? caughtAs)
            {
                changes.Add(new ResyncChange(from, pokemon.Name, caughtAs, record.Phase, pokemon.PID.ToString("X8")));
                records.Add(new CaughtPokemon
                {
                    Pokemon = pokemon,
                    Original = record.AsCaught,
                    Game = record.Game,
                    Id = id,
                    Phase = record.Phase,
                    GameFileName = record.GameFileName
                });
            }
        }

        internal static async Task<ResyncDraft> CommitAsync(ResyncDraft draft, List<CaughtPokemon> records, List<ResyncChange>? reviewed,
            Func<List<CaughtPokemon>, Task> store)
        {
            if (reviewed is null || !draft.Changes.SequenceEqual(reviewed))
            {
                return draft;
            }
            await store(records);
            return draft with { Stored = true };
        }
    }
}
