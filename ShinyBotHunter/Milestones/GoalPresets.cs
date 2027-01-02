using PKHeX.Core;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Milestones
{
    public enum GoalPreset
    {
        None,
        LivingDex,
        FemaleForms,
        VersionExclusives,
        LivingDexFemale
    }

    public record RowDefault(string Name, int Amount, List<CoverCap> CoveredBy, string? SpareFrom = null, byte? SpareGender = null);

    public static class GoalPresets
    {
        private const ushort Unown = 201;
        private const int UnownLetters = 28;
        internal const byte AnyGender = 0, Male = 1, Female = 2;

        // One Nincada gives both Ninjask and Shedinja, so Shedinja is never a further entry for it to fill.
        private const ushort Shedinja = 292;

        public static IReadOnlyList<GoalEntry> Entries(GoalPreset preset, RomVersion version,
            IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones, PokemonMetadataService metadata)
        {
            var (maxSpecies, other) = version switch
            {
                RomVersion.HeartGold => (PersonalTable.HGSS.MaxSpeciesID, RomVersion.SoulSilver),
                RomVersion.SoulSilver => (PersonalTable.HGSS.MaxSpeciesID, RomVersion.HeartGold),
                RomVersion.Ruby => (PersonalTable.RS.MaxSpeciesID, RomVersion.Sapphire),
                RomVersion.Sapphire => (PersonalTable.RS.MaxSpeciesID, RomVersion.Ruby),
                RomVersion.Diamond => (PersonalTable.DP.MaxSpeciesID, RomVersion.Pearl),
                RomVersion.Pearl => (PersonalTable.DP.MaxSpeciesID, RomVersion.Diamond),
                RomVersion.Platinum => (PersonalTable.Pt.MaxSpeciesID, RomVersion.Platinum),
                _ => throw new ArgumentOutOfRangeException(nameof(version), version, null)
            };
            var game = Flavor(version);
            var species = Enumerable.Range(1, maxSpecies).Select(s => (ushort)s);
            byte look = preset == GoalPreset.LivingDexFemale ? Female : Male;

            return preset switch
            {
                GoalPreset.None => [],

                // The other look is at 0, so it has no entry.
                GoalPreset.LivingDex or GoalPreset.LivingDexFemale => species.SelectMany(s => s == Unown
                    ? Enumerable.Range(0, UnownLetters).Select(i => new GoalEntry(Unown, metadata.GetFormCode(Unown, 0, i), 1))
                    : TwoLooks(game, s, metadata)
                        ? [new GoalEntry(s, null, Default(game, s, AnyGender, metadata).Amount),
                           new GoalEntry(s, metadata.GetFormCode(s, look, 0), Default(game, s, look, metadata).Amount)]
                        : [new GoalEntry(s, null, Default(game, s, AnyGender, metadata).Amount)]).ToList(),

                GoalPreset.FemaleForms when version is RomVersion.Ruby or RomVersion.Sapphire
                    => throw new ArgumentException($"{version} has no female forms preset"),

                GoalPreset.FemaleForms => species.Where(s => TwoLooks(game, s, metadata)).SelectMany(s => new[]
                {
                    new GoalEntry(s, metadata.GetFormCode(s, Female, 0), Default(game, s, Female, metadata).Amount),
                    new GoalEntry(s, metadata.GetFormCode(s, Male, 0), 0)
                }).ToList(),

                GoalPreset.VersionExclusives when version is RomVersion.Platinum
                    => throw new ArgumentException("Platinum has no version exclusives preset"),

                GoalPreset.VersionExclusives => SlotSpecies(milestones[version]).Except(SlotSpecies(milestones[other]))
                    .Order().Select(s => new GoalEntry(s, null, 1)).ToList(),

                _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null)
            };
        }

        internal static (int Amount, List<CoverCap> Caps) Default(GameFlavor game, int species, byte gender, PokemonMetadataService metadata)
        {
            var tree = EvolutionTree.GetEvolutionTree(LegalityService.ContextFor(game));
            var looksOnly = gender != AnyGender && TwoLooks(game, species, metadata);
            var filled = Fills(game, species).Where(f => CanBe(f, gender) && (!looksOnly || TwoLooks(game, f, metadata))).ToList();
            var caps = tree.Forward.GetForward((ushort)species, 0).ToArray().Select(e => new CoverCap(e.Species, filled.Intersect(Fills(game, e.Species)).Count()));
            return (filled.Count, caps.ToList());
        }

        internal static Dictionary<string, RowDefault> Defaults(GameFlavor game, PokemonMetadataService metadata)
        {
            var defaults = new Dictionary<string, RowDefault>();
            int maxSpecies = game == GameFlavor.RS ? PersonalTable.RS.MaxSpeciesID : PersonalTable.HGSS.MaxSpeciesID;
            var earlier = Enumerable.Range(1, maxSpecies)
                .SelectMany(s => Default(game, s, AnyGender, metadata).Caps.Select(c => (From: s, To: c.SpeciesId))).ToDictionary(l => l.To, l => l.From);
            for (int species = 1; species <= maxSpecies; species++)
            {
                byte[] genders = PersonalTable.HGSS[species].Genderless ? [AnyGender] : [AnyGender, Male, Female];
                foreach (byte gender in genders)
                {
                    var (amount, caps) = Default(game, species, gender, metadata);
                    byte[] caught = earlier.TryGetValue(species, out int from)
                        ? [.. new[] { Male, Female }.Where(g => CanBe(from, g) && (gender == AnyGender || gender == g))] : [];
                    var evolving = caught.Where(g => MilestoneCount.Moves(from, g, species)).ToList();
                    defaults[Key(species, gender)] = new RowDefault(metadata.GetPokemonMetadata(species).PokemonName, amount, caps,
                        evolving.Count > 0 ? Key(from, gender) : null, caught.Length == 2 && evolving.Count == 1 ? evolving[0] : null);
                }
            }
            return defaults;

            string Key(int species, byte gender) => gender == AnyGender ? CacheLoadRequest.SpeciesKey(species)
                : TwoLooks(game, species, metadata) ? metadata.GetFormCode((ushort)species, gender, 0) : CacheLoadRequest.GenderKey(species, gender);
        }

        internal static bool CanBe(int species, byte gender) => gender switch
        {
            Male => !PersonalTable.HGSS[species].OnlyFemale,
            Female => !PersonalTable.HGSS[species].OnlyMale,
            _ => true
        };

        internal static IEnumerable<(GoalEntry Entry, bool Hidden)> Rows(GoalPreset preset, RomVersion version, int species,
            IReadOnlyDictionary<string, int> amounts, PokemonMetadataService metadata)
        {
            var twoLooks = TwoLooks(Flavor(version), species, metadata);
            IEnumerable<string?> codes = preset is GoalPreset.LivingDex or GoalPreset.LivingDexFemale && species == Unown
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

        // Ruby and Sapphire show no female look, and the metadata's HasFemaleForm does not depend on the game.
        internal static bool TwoLooks(GameFlavor game, int species, PokemonMetadataService metadata)
            => game != GameFlavor.RS && metadata.GetPokemonMetadata(species).HasFemaleForm;

        internal static GameFlavor Flavor(RomVersion version) => version switch
        {
            RomVersion.HeartGold or RomVersion.SoulSilver => GameFlavor.HGSS,
            RomVersion.Ruby or RomVersion.Sapphire => GameFlavor.RS,
            RomVersion.Platinum => GameFlavor.Pt,
            _ => GameFlavor.DP
        };

        internal static List<int> Fills(GameFlavor game, int species)
            => [species, .. EvolutionTree.GetEvolutionTree(LegalityService.ContextFor(game)).Forward.GetEvolutions((ushort)species, 0)
                .Select(e => (int)e.Species).Where(s => s != Shedinja)];

        private static IEnumerable<int> SlotSpecies(IReadOnlyList<Milestone> milestones)
            => milestones.Where(m => m.Modality != Modality.BugContest).SelectMany(m => m.Slots).Select(s => s.Species).Distinct();
    }
}
