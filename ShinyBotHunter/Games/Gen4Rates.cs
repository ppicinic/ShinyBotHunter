using PKHeX.Core;
using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.Games
{
    // As FieldSystem_GenerateRegularEncounter (pokeheartgold src/field/encounter_check.c) and Diamond's ov06_0223CA6C pick and cancel. Diamond drops Magnet Pull's pick on water and rods, where no slot is Steel.
    public static class Gen4Rates
    {
        // condition: time of day (evening counts as day), or the headbutt tree kind. repelLevel: null with no Repel.
        // Lead: party slot 0, fainted or not. The radio is not read: MilestoneFile.Load makes each sound a milestone.
        public static (IReadOnlyDictionary<int, double> Shares, double Survive) Compute(
            Milestone milestone, SlotCondition condition, int? repelLevel, byte leadAbility, int leadLevel, bool leadIsEgg)
        {
            Slot[] slots = Applicable(milestone, condition);
            // An egg lead reads as NUM_ABILITIES, which no ability rule matches (encounter_check.c:1380-1381); the contest looks at none (:977).
            Ability ability = leadIsEgg || milestone.Modality == Modality.BugContest ? Ability.None : (Ability)leadAbility;
            // Only the land and surf check, the contest's too, sets the Repel flag (encounter_check.c:239-242); others clear it (:1384).
            int? repel = milestone.Modality is Modality.Land or Modality.Surf or Modality.BugContest ? repelLevel : null;

            double[] picks = Picks(slots, ability);
            var masses = slots.Select(s => s.Species).Distinct().ToDictionary(s => s, _ => 0.0);
            double survive = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                double mass = picks[i]
                    * Levels(slots, i, milestone.Modality, ability).Sum(l => l.Chance * Kept(l.Level, ability, leadLevel, repel));
                masses[slots[i].Species] += mass;
                survive += mass;
            }
            // A cancelled encounter is no encounter, not a reroll (encounter_check.c:918-926).
            return (masses.ToDictionary(m => m.Key, m => survive == 0 ? 0 : m.Value / survive), survive);
        }

        private static Slot[] Applicable(Milestone milestone, SlotCondition condition) => (milestone.Modality switch
        {
            Modality.Land or Modality.Headbutt => milestone.Slots.Where(s => s.Condition == condition),
            Modality.Surf or Modality.RockSmash or Modality.BugContest => milestone.Slots.Where(s => s.Condition == SlotCondition.None),
            // At night the night-fishing species takes its index (encounter_check.c:140-150).
            Modality.OldRod or Modality.GoodRod or Modality.SuperRod => milestone.Slots
                .Where(s => s.Condition == SlotCondition.None)
                .Select(s => condition == SlotCondition.Night
                    ? milestone.Slots.FirstOrDefault(n => n.Index == s.Index && n.Condition == SlotCondition.NightFishing) ?? s
                    : s),
            _ => throw new ArgumentOutOfRangeException(nameof(milestone), milestone.Modality, null)
        }).OrderBy(s => s.Index).ToArray();

        // Magnet Pull or Static: half the time a uniform pick among the typed slots, unless none or all are typed
        // (encounter_check.c:884-909, :1089-1110). The game reads base form types, so the species indexes the table.
        private static double[] Picks(Slot[] slots, Ability ability)
        {
            double[] picks = slots.Select(s => s.Weight / 100.0).ToArray();
            byte? type = ability switch
            {
                Ability.MagnetPull => (byte)MoveType.Steel,
                Ability.Static => (byte)MoveType.Electric,
                _ => null
            };
            if (type is null)
                return picks;
            bool[] typed = slots.Select(s => PersonalTable.HGSS[s.Species].Type1 == type || PersonalTable.HGSS[s.Species].Type2 == type).ToArray();
            int count = typed.Count(t => t);
            if (count == 0 || count == slots.Length)
                return picks;
            return picks.Select((p, i) => 0.5 * p + (typed[i] ? 0.5 / count : 0)).ToArray();
        }

        // Land: one level, or with Hustle, Vital Spirit or Pressure half the time the species' top level (:1359-1373).
        // Others: uniform in range, and with those abilities half the time the top of it (encounter_check.c:742-764).
        private static IEnumerable<(int Level, double Chance)> Levels(Slot[] slots, int i, Modality modality, Ability ability)
        {
            Slot slot = slots[i];
            bool hustle = ability is Ability.Hustle or Ability.VitalSpirit or Ability.Pressure;
            if (modality == Modality.Land)
            {
                int top = slots.Where(s => s.Species == slot.Species).Max(s => s.MaxLevel);
                return hustle ? [(slot.MaxLevel, 0.5), (top, 0.5)] : [(slot.MaxLevel, 1.0)];
            }
            int range = slot.MaxLevel - slot.MinLevel + 1;
            double share = hustle ? 0.5 / range : 1.0 / range;
            return Enumerable.Range(slot.MinLevel, range)
                .Select(level => (level, level == slot.MaxLevel && hustle ? share + 0.5 : share));
        }

        // Keen Eye or Intimidate, then Repel (encounter_check.c:921-926); the lead-level-5 guard (:1153) never matters.
        private static double Kept(int level, Ability ability, int leadLevel, int? repel)
        {
            if (repel > level)
                return 0;
            return ability is Ability.KeenEye or Ability.Intimidate && level <= leadLevel - 5 ? 0.5 : 1;
        }
    }
}
