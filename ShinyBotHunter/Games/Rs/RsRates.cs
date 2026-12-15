using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.Games.Rs
{
    // As pokeruby's src/wild_encounter.c picks and cancels a wild Pokémon.
    public static class RsRates
    {
        // condition, lead unused: one species list; the only lead abilities (Stench, Illuminate) change the rate.
        public static (IReadOnlyDictionary<int, double> Shares, double Survive) Compute(
            Milestone milestone, SlotCondition condition, int? repelLevel, byte leadAbility, int leadLevel, bool leadIsEgg)
        {
            // Land, surf and rock smash pass checkRepel TRUE (wild_encounter.c:314-334, :472, :502, :532);
            // FishingWildEncounter (:598) never does.
            int? repel = milestone.Modality is Modality.OldRod or Modality.GoodRod or Modality.SuperRod ? null : repelLevel;

            var masses = milestone.Slots.Select(s => s.Species).Distinct().ToDictionary(s => s, _ => 0.0);
            double survive = 0;
            foreach (Slot slot in milestone.Slots)
            {
                // Level uniform in range (:235-252); below the Repel level is cancelled, equal kept (:685-708).
                int range = slot.MaxLevel - slot.MinLevel + 1;
                int kept = repel is int r ? Math.Clamp(slot.MaxLevel - Math.Max(r, slot.MinLevel) + 1, 0, range) : range;
                double mass = slot.Weight / 100.0 * kept / range;
                masses[slot.Species] += mass;
                survive += mass;
            }
            // A cancelled encounter is no encounter, not a reroll.
            return (masses.ToDictionary(m => m.Key, m => survive == 0 ? 0 : m.Value / survive), survive);
        }
    }
}
