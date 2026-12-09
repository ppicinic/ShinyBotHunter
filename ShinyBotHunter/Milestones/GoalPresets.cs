using PKHeX.Core;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Milestones
{
    public enum GoalPreset
    {
        None,
        LivingDex,
        FemaleForms,
        VersionExclusives
    }

    // FR-8's fills: each preset's default amounts over the whole dex of one version.
    public static class GoalPresets
    {
        private const ushort Unown = 201;
        private const int UnownLetters = 28;
        private const byte Male = 1, Female = 2;

        public static IReadOnlyList<GoalEntry> Entries(GoalPreset preset, RomVersion version,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones, PokemonMetadataService metadata)
        {
            var (tree, maxSpecies, other) = version switch
            {
                RomVersion.HeartGold => (EvolutionTree.GetEvolutionTree(EntityContext.Gen4), PersonalTable.HGSS.MaxSpeciesID, RomVersion.SoulSilver),
                RomVersion.SoulSilver => (EvolutionTree.GetEvolutionTree(EntityContext.Gen4), PersonalTable.HGSS.MaxSpeciesID, RomVersion.HeartGold),
                RomVersion.Ruby => (EvolutionTree.GetEvolutionTree(EntityContext.Gen3), PersonalTable.RS.MaxSpeciesID, RomVersion.Sapphire),
                RomVersion.Sapphire => (EvolutionTree.GetEvolutionTree(EntityContext.Gen3), PersonalTable.RS.MaxSpeciesID, RomVersion.Ruby),
                RomVersion.Diamond => (EvolutionTree.GetEvolutionTree(EntityContext.Gen4), PersonalTable.DP.MaxSpeciesID, RomVersion.Pearl),
                RomVersion.Pearl => (EvolutionTree.GetEvolutionTree(EntityContext.Gen4), PersonalTable.DP.MaxSpeciesID, RomVersion.Diamond),
                // Platinum has no paired version; its version exclusives preset is refused below.
                RomVersion.Platinum => (EvolutionTree.GetEvolutionTree(EntityContext.Gen4), PersonalTable.Pt.MaxSpeciesID, RomVersion.Platinum),
                _ => throw new ArgumentOutOfRangeException(nameof(version), version, null)
            };
            var species = Enumerable.Range(1, maxSpecies).Select(s => (ushort)s);

            return preset switch
            {
                GoalPreset.None => [],

                // Unown is one of each letter, not its line's size (Decided). A species with two looks also has its male form at the
                // number of its family with two looks; its female form is at 0, so it has no entry.
                GoalPreset.LivingDex => species.SelectMany(s => s == Unown
                    ? Enumerable.Range(0, UnownLetters).Select(i => new GoalEntry(Unown, metadata.GetFormCode(Unown, 0, i), 1))
                    : TwoLooks(version, s, metadata)
                        ? [new GoalEntry(s, null, Family(tree, s, maxSpecies).Count),
                           new GoalEntry(s, metadata.GetFormCode(s, Male, 0), Family(tree, s, maxSpecies).Count(f => TwoLooks(version, f, metadata)))]
                        : [new GoalEntry(s, null, Family(tree, s, maxSpecies).Count)]).ToList(),

                // Ruby and Sapphire have no female preset (Decided).
                GoalPreset.FemaleForms when version is RomVersion.Ruby or RomVersion.Sapphire
                    => throw new ArgumentException($"{version} has no female forms preset"),

                // The female form at the number of its family that have a female form, the male form a row at 0.
                GoalPreset.FemaleForms => species.Where(s => TwoLooks(version, s, metadata)).SelectMany(s => new[]
                {
                    new GoalEntry(s, metadata.GetFormCode(s, Female, 0),
                        Family(tree, s, maxSpecies).Count(f => TwoLooks(version, f, metadata))),
                    new GoalEntry(s, metadata.GetFormCode(s, Male, 0), 0)
                }).ToList(),

                // Platinum has no second version, so nothing is exclusive to it.
                GoalPreset.VersionExclusives when version is RomVersion.Platinum
                    => throw new ArgumentException("Platinum has no version exclusives preset"),

                GoalPreset.VersionExclusives => SlotSpecies(milestones[version]).Except(SlotSpecies(milestones[other]))
                    .Order().Select(s => new GoalEntry(s, null, 1)).ToList(),

                _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null)
            };
        }

        // One seeded species' rows at the preset's amounts, each with whether it is hidden on the card: Unown's 28 letters under Living
        // dex, else the any-form row, followed for a species with two looks by its male and female rows. Under Female forms the
        // any-form row of a species with two looks is hidden; under Version exclusives every male and female row is.
        internal static IEnumerable<(GoalEntry Entry, bool Hidden)> Rows(GoalPreset preset, RomVersion version, int species,
            IReadOnlyDictionary<string, int> amounts, PokemonMetadataService metadata)
        {
            var twoLooks = TwoLooks(version, species, metadata);
            IEnumerable<string?> codes = preset == GoalPreset.LivingDex && species == Unown
                ? Enumerable.Range(0, UnownLetters).Select(i => metadata.GetFormCode(Unown, 0, i))
                : twoLooks ? [null, metadata.GetFormCode((ushort)species, Male, 0), metadata.GetFormCode((ushort)species, Female, 0)] : [null];
            return codes.Select(code => new GoalEntry(species, code, amounts.GetValueOrDefault(code ?? CacheLoadRequest.SpeciesKey(species))))
                .Select(e => (e, preset switch
                {
                    GoalPreset.FemaleForms => e.FormCode is null && twoLooks,
                    GoalPreset.VersionExclusives => e.FormCode is not null,
                    _ => false
                })).ToList();
        }

        // A male and a female look: the Gen 4 games; Ruby and Sapphire have none, and the metadata's HasFemaleForm does not depend on the game.
        private static bool TwoLooks(RomVersion version, int species, PokemonMetadataService metadata)
            => version is not (RomVersion.Ruby or RomVersion.Sapphire) && metadata.GetPokemonMetadata(species).HasFemaleForm;

        // The species' whole evolution family within the version's dex: back to the base, then every evolution forward.
        private static List<ushort> Family(EvolutionTree tree, ushort species, int maxSpecies)
        {
            var root = tree.GetBaseSpeciesForm(species, 0);
            var family = new HashSet<ushort> { root.Item1 };
            var next = new Queue<(ushort Species, byte Form)>([root]);
            while (next.TryDequeue(out var node))
            {
                foreach (var evolution in tree.Forward.GetEvolutions(node.Species, node.Form))
                {
                    if (family.Add(evolution.Item1))
                        next.Enqueue(evolution);
                }
            }
            return family.Where(s => s <= maxSpecies).ToList();
        }

        private static IEnumerable<int> SlotSpecies(IReadOnlyList<Milestone> milestones)
            => milestones.SelectMany(m => m.Slots).Select(s => s.Species).Distinct();
    }
}
