namespace ShinyBotHunter.Milestones
{
    // As pokeruby's src/wild_encounter.c picks and cancels a wild Pokémon.
    public static class RsRates
    {
        // condition and the lead are unused: there is one species list, and the file's only lead abilities, Stench and Illuminate,
        // change the encounter rate, not the species.
        public static (IReadOnlyDictionary<int, double> Shares, double Survive) Compute(
            Milestone milestone, SlotCondition condition, int? repelLevel, byte leadAbility, int leadLevel, bool leadIsEgg)
        {
            // FishingWildEncounter never checks Repel (wild_encounter.c:314-334, :472, :502, :532, :598).
            int? repel = milestone.Modality is Modality.OldRod or Modality.GoodRod or Modality.SuperRod ? null : repelLevel;

            var masses = milestone.Slots.Select(s => s.Species).Distinct().ToDictionary(s => s, _ => 0.0);
            double survive = 0;
            foreach (Slot slot in milestone.Slots)
            {
                // Uniform level (ChooseWildMonLevel, :235-252); below the Repel level is cancelled, equal kept (IsWildLevelAllowedByRepel, :685-708).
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
