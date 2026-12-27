using PKHeX.Core;

namespace ShinyBotHunter.Pokedex
{
    public class PokemonMetadataService
    {
        private MongoDbMetadataDao _metadataDao;
        private Dictionary<int, PokemonMetadata> _metadata;
        private Dictionary<string, int> _nameLookup;
        private Dictionary<int, PokemonMoveMetadata> _moveMetadata;
        public PokemonMetadataService(MongoDbMetadataDao metadataDao)
        {
            this._metadataDao = metadataDao;
            this._metadata = new Dictionary<int, PokemonMetadata>();
            this._nameLookup = new Dictionary<string, int>();
            this._moveMetadata = new Dictionary<int, PokemonMoveMetadata>();
        }

        public async Task InitAsync()
        {
            var data = await _metadataDao.GetAllPokemonMetadata();
            foreach(var poke in data)
            {
                _metadata.Add(poke.Id, poke);
                _nameLookup.Add(poke.PokemonName, poke.Id);
            }
            var moveData = await _metadataDao.GetAllPokemonMoveMetadata();
            foreach(var move in moveData)
            {
                _moveMetadata.Add(move.Id, move);
            }
        }

        internal void Seed(PokemonMetadata poke)
        {
            _metadata.Add(poke.Id, poke);
            _nameLookup.Add(poke.PokemonName, poke.Id);
        }

        internal void SeedMove(PokemonMoveMetadata move)
        {
            _moveMetadata.Add(move.Id, move);
        }

        public PokemonMetadata GetPokemonMetadata(string name)
        {
            return _metadata[_nameLookup[name]];
        }

        public PokemonMoveMetadata GetPokemonMoveMetadata(int id)
        {
            return _moveMetadata[id];
        }

        public PokemonMetadata GetPokemonMetadata(int id)
        {
            return _metadata[id];
        }

        // Null, not a throw: a missing entry is a gap in the seeded data, not a bug worth aborting a read for.
        public PokemonMetadata? TryGetPokemonMetadata(int id)
        {
            return _metadata.TryGetValue(id, out var metadata) ? metadata : null;
        }

        internal byte GetGender(uint pid, ushort species)
        {
            byte threshold = PersonalTable.HGSS[species].Gender;
            if(threshold == 255) // Genderless always
            {
                return 0;
            }
            if(threshold == 254) // Female always
            {
                return 2;
            } 
            if(threshold == 0) // Male always
            {
                return 1;
            }
            byte pGender = (byte)(pid & 0xFF);
            byte male = 1;
            byte female = 2;
            return (pGender >= threshold) ? male : female;
        }

        internal string GetFormCode(ushort species, byte gender, int formIndex)
        {
            if(species == 201)
            {
                if(formIndex == 26)
                {
                    return "unown-exclamation";
                }
                else if(formIndex == 27)
                {
                    return "unown-question";
                }
                else
                {
                    char c = (char) ('a' + formIndex);
                    return $"unown-{c}";
                }
            }
            if (species == 487 && formIndex == 1)
            {
                return "giratina-origin";
            }
            if (_metadata[species].HasFemaleForm && gender == 2)
            {
                return _metadata[species].PokeApiName + ";f";
            }
            else
            {
                return _metadata[species].PokeApiName;
            }
        }

        // A goal row's name: an Unown letter row reads "Unown (A)"; every other row is the species name.
        internal string RowName(int species, string? formCode)
        {
            string name = _metadata[species].PokemonName;
            // Free text in the Goals tab's form field can carry a stored row's "unown": no letter, no form name.
            if (species != 201 || formCode is null || !formCode.StartsWith("unown-") || formCode.Length == "unown-".Length)
            {
                return name;
            }
            string letter = formCode["unown-".Length..] switch
            {
                "exclamation" => "!",
                "question" => "?",
                var c => c.ToUpperInvariant()
            };
            return $"{name} ({letter})";
        }
    }
}
