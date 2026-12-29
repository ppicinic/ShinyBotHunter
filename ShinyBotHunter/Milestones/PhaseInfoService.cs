using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence;
using System.Text.Json;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Milestones
{
    public class PhaseInfoService
    {
        // Set once in the constructor; thread-safe for concurrent use.
        private PokemonMetadataService metadataService;
        // Guards phaseInfos, gamePhases and WithFormMetadata's writes onto the cached rows; never held across an await.
        private readonly object phasesLock = new();
        // Filled by InitAsync before the host starts, then read and written only under phasesLock. The editor sends no
        // Set, Pick or Clear during a Save, nor two Picks or Clears at once: both read, await Mongo, then write.
        private readonly Dictionary<GamePhase, PhaseInfo> phaseInfos = new Dictionary<GamePhase, PhaseInfo>();
        // As phaseInfos; a name is added only in the critical section that adds its phaseInfos entry.
        private readonly Dictionary<GameFlavor, List<string>> gamePhases = new Dictionary<GameFlavor, List<string>>();
        // Set once in the constructor; thread-safe for concurrent use.
        private readonly PhaseInfoStore store;

        public PhaseInfoService(PokemonMetadataService metadataService, PhaseInfoStore store)
        {
            this.metadataService = metadataService;
            this.store = store;
        }

        public async Task InitAsync()
        {
            IEnumerable<string> files = Directory.EnumerateFiles("./Phases/", "*.*", SearchOption.AllDirectories);
            List<PhaseInfo> phaseInfosToAdd = new List<PhaseInfo>();
            var phaseInfosDb = await store.LoadAllAsync();
            foreach (var file in files)
            {
                string json = File.ReadAllText(file);
                var phaseInfo = JsonSerializer.Deserialize<PhaseInfo>(json);
                phaseInfo!.IsStatic = true;
                if(phaseInfosDb.Where(x => x.Name == phaseInfo!.Name && x.GameName == phaseInfo.GameName).Count() == 0)
                {
                    phaseInfo.Id = Guid.NewGuid();
                    phaseInfosToAdd.Add(phaseInfo);
                }
            }
            if (phaseInfosToAdd.Count() > 0)
            {
                await store.InsertManyAsync(phaseInfosToAdd);
            }
            phaseInfosDb = await store.LoadAllAsync();
            foreach (var phaseInfo in phaseInfosDb)
            {
                
                if(phaseInfo is not null)
                {
                    Normalize(phaseInfo, metadataService);
                    phaseInfos.Add(new GamePhase(phaseInfo.Game, phaseInfo.Name, null), phaseInfo);
                    if (!gamePhases.ContainsKey(phaseInfo.Game))
                    {
                        gamePhases.Add(phaseInfo.Game, new List<string>());
                    }
                    gamePhases[phaseInfo.Game].Add(phaseInfo.Name);
                }
            }
        }

        public async Task<PhaseInfo> AddOrUpdatePhaseInfoAsync(PhaseInfo phaseInfo)
        {
            Normalize(phaseInfo, metadataService);
            var key = new GamePhase(phaseInfo.Game, phaseInfo.Name, null);
            var phaseInfosDb = await store.FindAsync(phaseInfo.GameName, phaseInfo.Name);
            // Only the anchor and tree routes write the anchor and the trees, so a Save keeps the stored ones and a new
            // milestone has neither.
            phaseInfo.Anchor = phaseInfosDb?.Anchor;
            phaseInfo.Trees = KeptTrees(phaseInfosDb, phaseInfo.Location);
            if (phaseInfosDb is null)
            {
                phaseInfo.Id = Guid.NewGuid();
                await store.InsertAsync(phaseInfo);
            }
            else
            {
                phaseInfo.Id = phaseInfosDb.Id;
                await store.ReplaceAsync(phaseInfo);
            }
            lock (phasesLock)
            {
                if (phaseInfos.ContainsKey(key))
                {
                    phaseInfos[key] = phaseInfo;
                }
                else 
                {
                    phaseInfos.Add(key, phaseInfo);
                    if (!gamePhases.ContainsKey(phaseInfo.Game))
                    {
                        gamePhases.Add(phaseInfo.Game, new List<string>());
                    }
                    gamePhases[phaseInfo.Game].Add(phaseInfo.Name);
                }
            }
            return phaseInfo;
        }

        public PhaseInfo? GetPhaseInfo(GameFlavor game, string phase)
        {
            PhaseInfo? info;
            lock (phasesLock)
            {
                phaseInfos.TryGetValue(new GamePhase(game, phase, null), out info);
            }
            return info;
        }

        public PhaseInfo WithFormMetadata(PhaseInfo phaseInfo)
        {
            lock (phasesLock)
            {
                foreach (var pokemon in phaseInfo.Pokemon)
                {
                    pokemon.HasFemaleForm = metadataService.GetPokemonMetadata(pokemon.SpeciesId).HasFemaleForm;
                }
            }
            return phaseInfo;
        }

        internal static string? OffFileRefusal(PhaseInfo? phase, string gameFileName) => phase switch
        {
            { Archived: true } => $"{phase.Name} is archived.",
            { GameFiles.Count: > 0 } when !phase.GameFiles.Contains(gameFileName) => $"{phase.Name} is not ticked for {gameFileName}.",
            _ => null,
        };

        public async Task<bool> SetLocationAsync(GameFlavor game, string name, string? location)
        {
            var key = new GamePhase(game, name, null);
            if (GetPhaseInfo(game, name) is not { } phase)
            {
                return false;
            }
            await store.SetLocationAsync(game.ToString(), name, location, dropTrees: KeptTrees(phase, location) is null);
            lock (phasesLock)
            {
                // Re-read under the lock, so a save that landed during the write keeps its rows.
                phaseInfos[key] = WithLocation(phaseInfos[key], location);
            }
            return true;
        }

        // Writes only Anchor; cleared, the element is removed, so the document reads as never set.
        public async Task<bool> SetAnchorAsync(GameFlavor game, string name, MilestoneAnchor? anchor)
        {
            var key = new GamePhase(game, name, null);
            if (GetPhaseInfo(game, name) is null)
            {
                return false;
            }
            await store.SetAnchorAsync(game.ToString(), name, anchor);
            lock (phasesLock)
            {
                // Re-read under the lock, as SetLocationAsync does.
                phaseInfos[key] = WithAnchor(phaseInfos[key], anchor);
            }
            return true;
        }

        public async Task<bool> SetTreeAsync(GameFlavor game, string name, string gameFile, int? tree)
        {
            var key = new GamePhase(game, name, null);
            if (GetPhaseInfo(game, name) is not { } phase)
            {
                return false;
            }
            var trees = (phase.Trees ?? []).Where(t => t.GameFile != gameFile).ToList();
            if (tree is { } index)
            {
                trees.Add(new TreeChoice(gameFile, index));
            }
            await store.SetTreesAsync(game.ToString(), name, trees.Count == 0 ? null : trees);
            lock (phasesLock)
            {
                // Re-read under the lock, as SetLocationAsync does.
                phaseInfos[key] = WithTrees(phaseInfos[key], trees.Count == 0 ? null : trees);
            }
            return true;
        }

        // A tree choice is an index into one location's tree list, so it is kept only while the location stays the
        // same. The milestone's own Anchor is a tile and is kept.
        internal static List<TreeChoice>? KeptTrees(PhaseInfo? stored, string? location) => stored?.Location == location ? stored?.Trees : null;

        // A copy with Location replaced, and the tree choices only while it is the same; the cached instance is shared
        // with concurrent readers, so it is never written in place.
        internal static PhaseInfo WithLocation(PhaseInfo phaseInfo, string? location) => new()
        {
            GameName = phaseInfo.GameName,
            Name = phaseInfo.Name,
            Pokemon = phaseInfo.Pokemon,
            Id = phaseInfo.Id,
            IsStatic = phaseInfo.IsStatic,
            Location = location,
            GameFiles = phaseInfo.GameFiles,
            Archived = phaseInfo.Archived,
            Anchor = phaseInfo.Anchor,
            Trees = KeptTrees(phaseInfo, location),
            EvolutionsCover = phaseInfo.EvolutionsCover
        };

        // A copy with Anchor replaced, for the same reason.
        internal static PhaseInfo WithAnchor(PhaseInfo phaseInfo, MilestoneAnchor? anchor)
        {
            var copy = WithLocation(phaseInfo, phaseInfo.Location);
            copy.Anchor = anchor;
            return copy;
        }

        // A copy with Trees replaced, for the same reason.
        internal static PhaseInfo WithTrees(PhaseInfo phaseInfo, List<TreeChoice>? trees)
        {
            var copy = WithLocation(phaseInfo, phaseInfo.Location);
            copy.Trees = trees;
            return copy;
        }

        public Dictionary<GameFlavor, PhaseInfo[]> GetAllPhases(IEnumerable<GameFlavor> games)
        {
            Dictionary<GameFlavor, PhaseInfo[]> result = new Dictionary<GameFlavor, PhaseInfo[]>();
            lock (phasesLock)
            {
                foreach (GameFlavor game in games)
                {
                    List<PhaseInfo> toReturn = new List<PhaseInfo>();
                    // A flavor with no phase JSON is normal, not an error: this is called with every enum member.
                    if (gamePhases.TryGetValue(game, out var phaseNames))
                    {
                        foreach (var phaseName in phaseNames)
                        {
                            toReturn.Add(phaseInfos[new GamePhase(game, phaseName, null)]);
                        }
                    }
                    result.Add(game, toReturn.ToArray());
                }
            }
            return result;
        }

        private static readonly SlotCondition[] DayTimes = [SlotCondition.Morning, SlotCondition.Day, SlotCondition.Night];

        internal static Dictionary<RomVersion, Milestone> At(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones, string locationId)
            => milestones.Where(v => v.Value.Any(m => m.Id == locationId)).ToDictionary(v => v.Key, v => v.Value.Single(m => m.Id == locationId));

        internal static RomVersion? OnlyVersion(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones, Dictionary<RomVersion, Milestone> at, int species)
        {
            var have = milestones.Keys.Where(v => at.TryGetValue(v, out var m) && m.Slots.Any(s => s.Species == species)).ToList();
            return have.Count == 1 ? have[0] : null;
        }

        // At night a None slot whose index has a NightFishing slot is replaced by it, as Gen4Rates and
        // MilestoneRows.Reason treat it; tree slots are all day.
        internal static SlotCondition[] Times(IEnumerable<Milestone> milestones, int species)
            => DayTimes.Where(t => milestones.Any(m => m.Slots.Any(s => s.Species == species && s.Condition switch
            {
                SlotCondition.Morning or SlotCondition.Day or SlotCondition.Night => s.Condition == t,
                SlotCondition.NightFishing => t == SlotCondition.Night,
                SlotCondition.None => t != SlotCondition.Night || !m.Slots.Any(o => o.Index == s.Index && o.Condition == SlotCondition.NightFishing),
                _ => true
            }))).ToArray();

        // Not drawn now: on a file whose version has the location, a row only the other version has there, which never
        // comes back; else a row not meetable now. A null version counts every row.
        internal static bool HiddenNow(RomVersion? only, RomVersion? version, SlotCondition[] times, SlotCondition? now)
            => (version is not null && only is not null && only != version) || (now is { } t && times.Length > 0 && !times.Contains(t));

        // A static location's one species is 1 under the living dex, else 0: the game gives it once per save.
        internal static List<(GoalEntry Entry, bool Hidden, RomVersion? Version, SlotCondition[] Times)> Seed(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones,
            string locationId, IReadOnlyList<RomVersion> versions, GoalPreset preset, PokemonMetadataService metadata)
        {
            var at = At(milestones, locationId);
            var included = versions.Where(at.ContainsKey).Select(v => at[v]).ToList();
            bool isStatic = included.Any(m => m.Modality == Modality.Static);
            bool livingDex = preset is GoalPreset.LivingDex or GoalPreset.LivingDexFemale;
            var amounts = isStatic
                ? included[0].Slots.ToDictionary(s => CacheLoadRequest.SpeciesKey(s.Species), _ => livingDex ? 1 : 0)
                : versions.SelectMany(v => GoalPresets.Entries(preset, v, milestones, metadata)).DistinctBy(e => e.Key).ToDictionary(e => e.Key, e => e.Amount);
            var met = included.SelectMany(m => m.Slots).Select(s => s.Species).Distinct().ToList();
            var rows = met.SelectMany(species =>
            {
                var version = OnlyVersion(milestones, at, species);
                var times = Times(included, species);
                return GoalPresets.Rows(preset, versions[0], species, amounts, metadata).Select(r => (r.Entry, r.Hidden, version, times));
            }).ToList();
            if (livingDex && !isStatic)
            {
                rows.AddRange(met.SelectMany(s => GoalPresets.Fills(GoalPresets.Flavor(versions[0]), s))
                    .Except(at.Values.SelectMany(m => m.Slots).Select(s => s.Species))
                    .Select(s => (new GoalEntry(s, null, 0), true, (RomVersion?)null, Array.Empty<SlotCondition>())));
            }
            return rows;
        }

        internal static void Normalize(PhaseInfo phaseInfo, PokemonMetadataService metadataService)
        {
            foreach (var pokemon in phaseInfo.Pokemon)
            {
                var metadata = GetMetadata(pokemon, metadataService);
                pokemon.Name = metadata.PokemonName;
                pokemon.SpeciesId = metadata.Id;
                if (String.IsNullOrEmpty(pokemon.FormCode))
                {
                    pokemon.FormCode = metadata.PokeApiName;
                }
            }
        }

        private static PokemonMetadata GetMetadata(PhasePokemonInfo pokemon, PokemonMetadataService metadataService)
        {
            if(pokemon.SpeciesId != 0)
            {
                return metadataService.GetPokemonMetadata(pokemon.SpeciesId);
            }
            if (!String.IsNullOrWhiteSpace(pokemon.Name))
            {
                try
                {
                    return metadataService.GetPokemonMetadata(pokemon.Name);
                }
                catch (KeyNotFoundException e)
                {
                    throw new ArgumentException($"\"{pokemon.Name}\" is not a Pokémon name.", e);
                }
            }
            throw new ArgumentException("A Pokémon row has no name and no species.");
        }
    }

    public class PhaseInfo
    {
        public string GameName { get; set; } = "";
        public string Name { get; set; } = "";
        public GameFlavor Game { get
            {
                return Enum.Parse<GameFlavor>(GameName);
            } 
        }
        public List<PhasePokemonInfo> Pokemon { get; set; } = null!;
        [BsonGuidRepresentation(GuidRepresentation.Standard)]
        public Guid Id { get; set; }
        public bool IsStatic { get; set; } = false;
        // A generated milestone id ("34-land") or null; a document stored without these three reads as their defaults.
        public string? Location { get; set; }
        // The game files it is offered on; empty is every file.
        public List<string> GameFiles { get; set; } = new();
        // Hidden from the launch form only.
        public bool Archived { get; set; }
        // The anchor set on this milestone, for every game file; null when none is set, and then not written.
        [BsonIgnoreIfNull] public MilestoneAnchor? Anchor { get; set; }
        // At most one headbutt tree per game file; null when none is chosen, and then not written.
        [BsonIgnoreIfNull] public List<TreeChoice>? Trees { get; set; }
        [BsonIgnoreIfDefault] public bool EvolutionsCover { get; set; }
    }

    public class PhasePokemonInfo
    {
        public string Name { get; set; } = "";
        public int SpeciesId { get; set; } = 0;
        public int Amount { get; set; } = 0;
        public string FormCode { get; set; } = "";
        public bool RequireSpecificForm { get; set; } = false;
        // 0 any, 1 male, 2 female; set only where the species has one look in this game, else the form row says it.
        [BsonIgnoreIfDefault] public byte Gender { get; set; }
        // Not drawn on the counts card; a row stored without it reads false, and false is never written.
        [BsonIgnoreIfDefault] public bool Hidden { get; set; }
        [BsonIgnoreIfNull] public List<CoverCap>? CoveredBy { get; set; }

        // Filled on the way out, never stored: it tells a male form from a genderless one, which the form code cannot.
        [BsonIgnore]
        public bool HasFemaleForm { get; set; } = false;
    }

}
