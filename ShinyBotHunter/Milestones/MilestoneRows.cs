using PKHeX.Core;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Milestones
{
    public static class MilestoneRows
    {
        // A row whose species only another version has there is left out; with no location, version or data, all count.
        public static List<PhasePokemonInfo> Counted(PhaseInfo phase, IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones, RomVersion? version)
        {
            if (FindMilestone(milestones, version, phase.Location) is not { } here)
            {
                return phase.Pokemon;
            }
            var anyVersion = milestones!.Values.SelectMany(v => v).Where(m => m.Id == here.Id).SelectMany(m => m.Slots).Select(s => s.Species).ToHashSet();
            return phase.Pokemon.Where(r => here.Slots.Any(s => s.Species == r.SpeciesId) || !anyVersion.Contains(r.SpeciesId)).ToList();
        }

        public static HashSet<int> Wanted(PhaseInfo phase, IReadOnlyList<PhasePokemonInfo> rows, IEnumerable<CaughtPokemon> fileCaught,
            IEnumerable<int> species, PokemonMetadataService metadata)
        {
            return species.Where(s => IsTarget(phase, rows, fileCaught, ShinyOf(s, GoalPresets.Male), metadata)
                || IsTarget(phase, rows, fileCaught, ShinyOf(s, GoalPresets.Female), metadata)).ToHashSet();

            PokemonData ShinyOf(int s, byte gender) => new()
            {
                Name = metadata.GetPokemonMetadata(s).PokemonName,
                Species = (ushort)s,
                Gender = gender,
                FormCode = metadata.GetFormCode((ushort)s, gender, 0)
            };
        }

        internal static Milestone? FindMilestone(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>>? milestones, RomVersion? version, string? id)
            => id is not null && version is not null && milestones is not null && milestones.TryGetValue(version.Value, out var versionMilestones)
                ? versionMilestones.SingleOrDefault(m => m.Id == id)
                : null;

        internal static bool IsPhaseComplete(PhaseInfo phase, IReadOnlyList<PhasePokemonInfo> rows, IEnumerable<CaughtPokemon> fileCaught, PokemonMetadataService metadata)
            => MilestoneCount.Of(phase, rows, MilestoneCount.InputFor(phase, fileCaught), metadata).Zip(rows, (count, row) => count.Count >= row.Amount).All(done => done);

        internal static bool IsTarget(PhaseInfo phase, IReadOnlyList<PhasePokemonInfo> rows, IEnumerable<CaughtPokemon> fileCaught, PokemonData pokemon, PokemonMetadataService metadata)
        {
            var caught = MilestoneCount.InputFor(phase, fileCaught).ToList();
            var before = MilestoneCount.Of(phase, rows, caught, metadata);
            var after = MilestoneCount.Of(phase, rows, [.. caught, pokemon], metadata);
            return rows.Where((row, i) => before[i].Count < row.Amount && after[i].Count > before[i].Count).Any();
        }

        public static SlotCondition TimeOfDay(int hour) => hour switch
        {
            >= 4 and < 10 => SlotCondition.Morning,
            >= 10 and < 20 => SlotCondition.Day,
            _ => SlotCondition.Night
        };

        // On headbutt the condition is the kind of the tree last hunted at this location;
        // null with none, and when never seen on a timed milestone.
        internal static (IReadOnlyDictionary<int, (double Share, string? Reason)> Species, double Survive)? Shares(Milestone m,
            Func<Milestone, SlotCondition, int?, byte, int, bool, (IReadOnlyDictionary<int, double> Shares, double Survive)>? rates,
            (RateInputs Inputs, bool Live)? seen)
        {
            SlotCondition[] timed = [SlotCondition.Morning, SlotCondition.Day, SlotCondition.Night, SlotCondition.NightFishing];
            SlotCondition? kind = seen?.Inputs.TreeLocation == m.Id ? seen?.Inputs.TreeKind : null;
            if (rates is null || m.Modality is Modality.Static || (m.Modality is Modality.Headbutt && kind is null)
                || (seen is null && m.Slots.Any(s => timed.Contains(s.Condition))))
            {
                return null;
            }
            SlotCondition cond = kind ?? (seen?.Inputs.Hour is int h ? TimeOfDay(h) : SlotCondition.None);
            RateInputs? live = seen is { Live: true } l ? l.Inputs : null;
            var (shares, survive) = live is null
                ? rates(m, cond, null, 0, 1, false)
                : rates(m, cond, live.RepelLevel, live.LeadAbility, live.LeadLevel, live.LeadIsEgg);
            var plain = live?.RepelLevel is null ? shares : rates(m, cond, null, live.LeadAbility, live.LeadLevel, live.LeadIsEgg).Shares;
            int[] nightFishing = m.Slots.Where(s => s.Condition == SlotCondition.NightFishing).Select(s => s.Index).ToArray();
            return (m.Slots.GroupBy(s => s.Species).ToDictionary(g => g.Key, g =>
            {
                double share = shares.GetValueOrDefault(g.Key);
                return (share, share > 0 ? null : plain.GetValueOrDefault(g.Key) > 0 ? "blocked by Repel" : Reason(g.ToList(), cond, nightFishing));
            }), survive);
        }

        // GetGender makes a Pokémon female when its PID's low byte is below the ratio: female is ratio / 256, or 1 at 254.
        // The lead's Cute Charm, which changes the gender odds in the game, is not modelled.
        internal static double GenderFraction(PhasePokemonInfo row, PokemonMetadataService metadata)
        {
            ushort species = (ushort)row.SpeciesId;
            string male = metadata.GetFormCode(species, 1, 0), female = metadata.GetFormCode(species, 2, 0);
            byte gender = !row.RequireSpecificForm ? row.Gender
                : male == female ? GoalPresets.AnyGender
                : row.FormCode == female ? GoalPresets.Female
                : row.FormCode == male ? GoalPresets.Male : GoalPresets.AnyGender;
            var ratio = PersonalTable.HGSS[species];
            double femaleFraction = ratio.OnlyFemale ? 1 : ratio.Gender / 256.0;
            return gender switch
            {
                GoalPresets.Female => femaleFraction,
                GoalPresets.Male => 1 - femaleFraction,
                _ => 1
            };
        }

        // At night a None slot whose index has a NightFishing slot is replaced by it, as HgssRates takes rod slots.
        private static string? Reason(List<Slot> slots, SlotCondition cond, int[] nightFishing)
        {
            bool present = slots.Any(s => s.Condition == cond
                || (s.Condition == SlotCondition.None && !(cond == SlotCondition.Night && nightFishing.Contains(s.Index)))
                || (cond == SlotCondition.Night && s.Condition == SlotCondition.NightFishing));
            if (present)
            {
                return null;
            }
            var conditions = slots.Select(s => s.Condition).ToHashSet();
            var times = new[] { SlotCondition.Morning, SlotCondition.Day, SlotCondition.Night }
                .Where(t => conditions.Contains(t) || (t != SlotCondition.Night && conditions.Contains(SlotCondition.None))).ToList();
            if (times.Count > 0)
            {
                return $"{string.Join(" and ", times.Select(t => t.ToString().ToLowerInvariant()))} only";
            }
            return conditions.SetEquals([SlotCondition.NightFishing]) ? "night only" : null;
        }
    }
}
