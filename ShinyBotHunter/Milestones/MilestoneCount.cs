using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Milestones
{
    public record CoverCap(int SpeciesId, int UpTo);

    public static class MilestoneCount
    {
        private const int Wurmple = 265;

        internal static IEnumerable<PokemonData> InputFor(PhaseInfo phase, IEnumerable<CaughtPokemon> caught)
            => caught.Select(c => phase.EvolutionsCover ? c.Pokemon : c.AsCaught);

        public static List<RowCount> Of(PhaseInfo phase, IReadOnlyList<PhasePokemonInfo> rows, IEnumerable<PokemonData> caught, PokemonMetadataService metadata)
        {
            var shiny = caught.Where(p => p.IsShiny).ToList();
            var genders = rows.Select(r => phase.EvolutionsCover ? GenderOf(r, phase.Game, metadata) : null).ToList();
            var placed = genders.Where((_, i) => rows[i].Amount > 0).OfType<byte>().Distinct().ToDictionary(g => g, g => Place(phase.Game, g,
                rows.Where((_, i) => genders[i] == g).ToList(),
                shiny.Where(p => g == GoalPresets.AnyGender || p.Gender == g).ToList(), metadata));
            return rows.Select((row, i) => row.Amount > 0 && genders[i] is { } gender
                ? Split(row, placed[gender])
                : new RowCount(shiny.Count(p => row.RequireSpecificForm ? p.FormCode == row.FormCode
                    : p.Name == row.Name && (row.Gender == GoalPresets.AnyGender || p.Gender == row.Gender)), 0, 0)).ToList();
        }

        private static byte? GenderOf(PhasePokemonInfo row, GameFlavor game, PokemonMetadataService metadata)
        {
            if (!row.RequireSpecificForm)
            {
                return row.Gender;
            }
            if (!GoalPresets.TwoLooks(game, row.SpeciesId, metadata))
            {
                return null;
            }
            return row.FormCode == metadata.GetFormCode((ushort)row.SpeciesId, GoalPresets.Female, 0) ? GoalPresets.Female : GoalPresets.Male;
        }

        private static RowCount Split(PhasePokemonInfo row, Dictionary<int, Slots> line)
        {
            var own = line[row.SpeciesId];
            var steps = own.Counted.Take(row.Amount).Select(p => line[p.Species].Becomes - own.Becomes).ToList();
            return new RowCount(steps.Count(s => s == 0), steps.Count(s => s < 0), steps.Count(s => s > 0));
        }

        // Fills as many slots as any placement could: a slot with no free catch takes a placed one whose slot can be filled by another.
        private static Dictionary<int, Slots> Place(GameFlavor game, byte gender, List<PhasePokemonInfo> rows, List<PokemonData> caught, PokemonMetadataService metadata)
        {
            var line = new Dictionary<int, Slots>();
            rows.Where(r => r.Amount > 0).ToList().ForEach(r => Add(r.SpeciesId));
            var fits = caught.SelectMany(p => Reach(p, Add(p.Species), 0)).ToLookup(f => f.Slots, f => (f.Pokemon, f.Steps));
            var open = line.Values.OrderByDescending(s => s.Becomes).ThenByDescending(s => s.HasRow).ThenBy(s => s.Species)
                .SelectMany(s => Enumerable.Repeat(s, s.Own)).ToList();
            var slotOf = new Dictionary<PokemonData, int>();
            for (int slot = 0; slot < open.Count; slot++)
            {
                Fill(slot, []);
            }
            foreach (var (pokemon, slot) in slotOf)
            {
                open[slot].Filled.Add(pokemon);
            }
            return line;

            Slots Add(int species)
            {
                if (line.TryGetValue(species, out var known))
                {
                    return known;
                }
                var row = rows.FirstOrDefault(r => r.SpeciesId == species && r.Amount > 0);
                var stored = (row ?? rows.FirstOrDefault(r => r.SpeciesId == species))?.CoveredBy;
                var (amount, caps) = GoalPresets.Default(game, species, gender, metadata);
                var links = caps.Select(c => (Next: Add(c.SpeciesId),
                    Cap: stored is { } own ? own.FirstOrDefault(o => o.SpeciesId == c.SpeciesId)?.UpTo ?? 0 : c.UpTo)).ToList();
                bool someStay = new[] { GoalPresets.Male, GoalPresets.Female }.Any(g => (gender == GoalPresets.AnyGender || gender == g)
                    && GoalPresets.CanBe(species, g) && !caps.Any(c => Moves(species, g, c.SpeciesId)));
                int ownSlots = (row?.Amount ?? amount) - links.Sum(l => Math.Min(l.Cap, l.Next.Held));
                return line[species] = new Slots(species, row is not null, Math.Max(someStay ? 1 : 0, ownSlots), links);
            }

            bool Fill(int slot, HashSet<PokemonData> tried)
            {
                foreach (var (pokemon, _) in fits[open[slot]].OrderBy(f => slotOf.ContainsKey(f.Pokemon)).ThenBy(f => f.Steps))
                {
                    if (tried.Add(pokemon) && (!slotOf.TryGetValue(pokemon, out int held) || Fill(held, tried)))
                    {
                        slotOf[pokemon] = slot;
                        return true;
                    }
                }
                return false;
            }
        }

        private static IEnumerable<(PokemonData Pokemon, Slots Slots, int Steps)> Reach(PokemonData pokemon, Slots slots, int steps)
            => [(pokemon, slots, steps), .. slots.Links.Where(l => l.Cap > 0 && Moves(pokemon.Species, pokemon.Gender, l.Next.Species))
                .SelectMany(l => Reach(pokemon, l.Next, steps + 1))];

        // The game never shows which of Silcoon and Cascoon a Wurmple becomes.
        internal static bool Moves(int species, byte gender, int next) => species != Wurmple && GoalPresets.CanBe(next, gender);

        private sealed class Slots(int species, bool hasRow, int own, List<(Slots Next, int Cap)> links)
        {
            public int Species => species;
            public bool HasRow => hasRow;
            public int Own => own;
            public List<(Slots Next, int Cap)> Links => links;
            public List<PokemonData> Filled { get; } = [];
            public int Becomes { get; } = 1 + links.Sum(l => l.Next.Becomes);
            public int Held => own + links.Sum(l => Math.Min(l.Cap, l.Next.Held));
            public IEnumerable<PokemonData> Counted => Filled.Concat(links.SelectMany(l => l.Next.Counted.Take(l.Cap)));
        }
    }
}
