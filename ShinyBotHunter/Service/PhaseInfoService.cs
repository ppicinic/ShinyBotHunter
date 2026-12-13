using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence.MongoDb;
using System.Text.Json;

namespace ShinyBotHunter.Service
{
    public class PhaseInfoService
    {
        public record GamePhase(GameFlavor game, string phase, string? gameFileName)
        {
            // A stored subscription has no such element and loads as a fixed card; a fixed card is saved without it.
            [BsonIgnoreIfDefault] public bool followsHunt { get; init; }
        }
        // Set once in the constructor; thread-safe for concurrent use.
        private PokemonMetadataService metadataService;
        // Guards phaseInfos, gamePhases and rates; held only for dictionary access and the copy, never across an await.
        private readonly object phasesLock = new();
        // Filled by InitAsync before the host starts, then read and written only under phasesLock. The editor sends no
        // Set, Pick or Clear during a Save, nor two Picks or Clears at once: both read, await Mongo, then write.
        private readonly Dictionary<GamePhase, PhaseInfo> phaseInfos = new Dictionary<GamePhase, PhaseInfo>();
        // As phaseInfos; a name is added only in the critical section that adds its phaseInfos entry.
        private readonly Dictionary<GameFlavor, List<string>> gamePhases = new Dictionary<GameFlavor, List<string>>();
        // Each game file's last rate inputs and whether its loop still runs: written by the bot loops, read by Seen on
        // requests, only under phasesLock. Memory only: empty after a restart.
        private readonly Dictionary<string, (RateInputs Inputs, bool Live)> rates = new();
        // Set once in the constructor; thread-safe for concurrent use.
        private IMongoCollection<PhaseInfo> phaseInfoCollection;

        public PhaseInfoService(PokemonMetadataService metadataService, MongoDbConnection mongoDbConnection)
        {
            this.metadataService = metadataService;
            phaseInfoCollection = mongoDbConnection.GetDatabase().GetCollection<PhaseInfo>("PhaseInfos");
        }

        public async Task InitAsync()
        {
            IEnumerable<string> files = Directory.EnumerateFiles("./Phases/", "*.*", SearchOption.AllDirectories);
            List<PhaseInfo> phaseInfosToAdd = new List<PhaseInfo>();
            var phaseInfosDb = await phaseInfoCollection.Find(Builders<PhaseInfo>.Filter.Empty).ToListAsync();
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
                await phaseInfoCollection.InsertManyAsync(phaseInfosToAdd);
            }
            phaseInfosDb = await phaseInfoCollection.Find(Builders<PhaseInfo>.Filter.Empty).ToListAsync();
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
            var builder = Builders<PhaseInfo>.Filter;
            var filter = builder.Eq(x => x.Name, phaseInfo.Name) & builder.Eq(x => x.GameName, phaseInfo.GameName);
            var phaseInfosDb = await phaseInfoCollection.Find(filter).FirstOrDefaultAsync();
            // Only the anchor and tree routes write the anchor and the trees, so a Save keeps the stored ones and a new
            // milestone has neither.
            phaseInfo.Anchor = phaseInfosDb?.Anchor;
            phaseInfo.Trees = KeptTrees(phaseInfosDb, phaseInfo.Location);
            if (phaseInfosDb is null)
            {
                phaseInfo.Id = Guid.NewGuid();
                await phaseInfoCollection.InsertOneAsync(phaseInfo);
            }
            else
            {
                phaseInfo.Id = phaseInfosDb.Id;
                await phaseInfoCollection.ReplaceOneAsync(Builders<PhaseInfo>.Filter.Eq(x => x.Id, phaseInfo.Id), phaseInfo);
            }
            Normalize(phaseInfo, metadataService);
            lock (phasesLock)
            {
                var key = new GamePhase(phaseInfo.Game, phaseInfo.Name, null);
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

        // Writes only Location (never rows or amounts) and drops the tree choices in that write if the location
        // changes.
        public async Task<bool> SetLocationAsync(GameFlavor game, string name, string? location)
        {
            var key = new GamePhase(game, name, null);
            if (GetPhaseInfo(game, name) is not { } phase)
            {
                return false;
            }
            var builder = Builders<PhaseInfo>.Filter;
            var update = Builders<PhaseInfo>.Update.Set(x => x.Location, location);
            await phaseInfoCollection.UpdateOneAsync(builder.Eq(x => x.Name, name) & builder.Eq(x => x.GameName, game.ToString()),
                KeptTrees(phase, location) is null ? update.Unset(x => x.Trees) : update);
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
            var builder = Builders<PhaseInfo>.Filter;
            await phaseInfoCollection.UpdateOneAsync(builder.Eq(x => x.Name, name) & builder.Eq(x => x.GameName, game.ToString()),
                anchor is null ? Builders<PhaseInfo>.Update.Unset(x => x.Anchor) : Builders<PhaseInfo>.Update.Set(x => x.Anchor, anchor));
            lock (phasesLock)
            {
                // Re-read under the lock, as SetLocationAsync does.
                phaseInfos[key] = WithAnchor(phaseInfos[key], anchor);
            }
            return true;
        }

        // Writes only Trees, built from the cached entry; with no choice left the element is removed.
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
            var builder = Builders<PhaseInfo>.Filter;
            await phaseInfoCollection.UpdateOneAsync(builder.Eq(x => x.Name, name) & builder.Eq(x => x.GameName, game.ToString()),
                trees.Count == 0 ? Builders<PhaseInfo>.Update.Unset(x => x.Trees) : Builders<PhaseInfo>.Update.Set(x => x.Trees, trees));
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
            Trees = KeptTrees(phaseInfo, location)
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

        public void RecordLive(string gameFileName, RateInputs inputs)
        {
            lock (phasesLock)
            {
                rates[gameFileName] = (inputs, true);
            }
        }

        public void EndLive(string gameFileName)
        {
            lock (phasesLock)
            {
                if (rates.TryGetValue(gameFileName, out var seen))
                {
                    rates[gameFileName] = (seen.Inputs, false);
                }
            }
        }

        public (RateInputs Inputs, bool Live)? Seen(string gameFileName)
        {
            lock (phasesLock)
            {
                return rates.TryGetValue(gameFileName, out var seen) ? seen : null;
            }
        }

        private static readonly SlotCondition[] DayTimes = [SlotCondition.Morning, SlotCondition.Day, SlotCondition.Night];

        internal static Dictionary<RomVersion, Milestone> At(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones, string locationId)
            => milestones.Where(v => v.Value.Any(m => m.Id == locationId)).ToDictionary(v => v.Key, v => v.Value.Single(m => m.Id == locationId));

        internal static RomVersion? OnlyVersion(IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> milestones, Dictionary<RomVersion, Milestone> at, int species)
        {
            var have = milestones.Keys.Where(v => at.TryGetValue(v, out var m) && m.Slots.Any(s => s.Species == species)).ToList();
            return have.Count == 1 ? have[0] : null;
        }

        // At night a None slot whose index has a NightFishing slot is replaced by it, as HgssRates and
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
            var amounts = included.Any(m => m.Modality == Modality.Static)
                ? included[0].Slots.ToDictionary(s => CacheLoadRequest.SpeciesKey(s.Species), _ => preset == GoalPreset.LivingDex ? 1 : 0)
                : versions.SelectMany(v => GoalPresets.Entries(preset, v, milestones, metadata)).DistinctBy(e => e.Key).ToDictionary(e => e.Key, e => e.Amount);
            return included.SelectMany(m => m.Slots).Select(s => s.Species).Distinct().SelectMany(species =>
            {
                var version = OnlyVersion(milestones, at, species);
                var times = Times(included, species);
                return GoalPresets.Rows(preset, versions[0], species, amounts, metadata).Select(r => (r.Entry, r.Hidden, version, times));
            }).ToList();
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
                return metadataService.GetPokemonMetadata(pokemon.Name);
            }
            throw new ArgumentException("Pokemon phase info is corrupted");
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
    }

    public class PhasePokemonInfo
    {
        public string Name { get; set; } = "";
        public int SpeciesId { get; set; } = 0;
        public int Amount { get; set; } = 0;
        public string FormCode { get; set; } = "";
        public bool RequireSpecificForm { get; set; } = false;
        // Not drawn on the counts card; a row stored without it reads false, and false is never written.
        [BsonIgnoreIfDefault] public bool Hidden { get; set; }

        // Filled on the way out, never stored: it tells a male form from a genderless one, which the form code cannot
        // (GetFormCode only appends ";f").
        [BsonIgnore]
        public bool HasFemaleForm { get; set; } = false;
    }

}
