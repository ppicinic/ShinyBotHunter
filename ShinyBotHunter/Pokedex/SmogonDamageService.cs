using Microsoft.ClearScript;
using Microsoft.ClearScript.V8;
using Newtonsoft.Json;
using PKHeX.Core;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Pokedex
{
    public class DamageResult : IComparable<DamageResult>
    {
        public string description { get; set; } = null!;
        // Always a flat array of per-roll totals: the JS wrapper collapses multi-hit and fixed-damage results.
        public int[] damageRolls { get; set; } = null!;
        public int minDamage { get; set; }
        public int maxDamage { get; set; }
        public int hits { get; set; } = 1;

        public double AverageDamage => damageRolls is null || damageRolls.Length == 0 ? 0 : damageRolls.Average();

        public int CompareTo(DamageResult? other)
        {
            if(other is null)
            {
                return 1;
            }
            return (int)(this.AverageDamage - other.AverageDamage);
        }
    }
    public class SmogonDamageService : IAsyncDisposable
    {
        private const int RainBits = 0x03;
        private const int SandstormBits = 0x0C;
        private const int SunBits = 0x30;
        private const int HailBits = 0xC0;
        private const uint ParalysisBit = 0x40;

        private static readonly GameStrings Strings = GameInfo.GetStrings("en");
        internal static readonly IReadOnlyList<string> MoveNames = Strings.movelist;
        internal static readonly IReadOnlyList<string> AbilityNames = Strings.abilitylist;
        internal static readonly IReadOnlyList<string> ItemNames = Strings.GetItemStrings(EntityContext.Gen4, GameVersion.HG);
        private static readonly string[] TypeNames =
        [
            "Normal", "Fighting", "Flying", "Poison", "Ground", "Rock", "Bug", "Ghost", "Steel",
            "???", "Fire", "Water", "Grass", "Electric", "Psychic", "Ice", "Dragon", "Dark",
        ];

        internal V8ScriptEngine engine;
        private PokemonMetadataService pokemonMetadataService;
        private readonly ILogger<SmogonDamageService> logger;
        public SmogonDamageService(PokemonMetadataService pokemonMetadataService, ILogger<SmogonDamageService> logger)
        {
            this.logger = logger;
            this.pokemonMetadataService = pokemonMetadataService;
            engine = new V8ScriptEngine();
            engine.Execute(@"
        var global = this;
        var window = this;
        
        // Mock Node.js module architecture
        var module = { exports: {} };
        var exports = module.exports;
        
        // Mock require to return the export system itself if modules look for internal paths
        function require(name) { 
            return exports; 
        }
    ");

            string dataJs = File.ReadAllText(".\\Data\\smogon-data.min.js");
            engine.Execute(dataJs);

            string calcJs = File.ReadAllText(".\\Data\\smogon-calc.min.js");
            engine.Execute(calcJs);

            engine.Execute("var calc = module.exports.calc || exports.calc || window.calc || this.calc;");

            engine.Execute(@"
                // result.damage comes back in three different shapes and only one of them used to
                // survive the trip into C#:
                //   number     - fixed damage moves (Seismic Toss, Dragon Rage, Sonic Boom)
                //   number[]   - the usual 16 damage rolls
                //   number[][] - multi-hit moves (Fury Swipes, Bullet Seed, ...), one roll array per hit
                // Flattening here means C# only ever sees a plain array of totals.
                function normalizeDamage(damage) {
                    if (typeof damage === 'number') return [damage];
                    if (!Array.isArray(damage) || damage.length === 0) return [0];
                    if (!Array.isArray(damage[0])) return damage;

                    // Multi-hit: the damage for a given roll is the sum of that roll across every
                    // hit, which is what makes the total comparable to the defender's HP.
                    var len = damage[0].length;
                    for (var h = 1; h < damage.length; h++) {
                        if (damage[h].length < len) len = damage[h].length;
                    }
                    var totals = new Array(len);
                    for (var i = 0; i < len; i++) {
                        var sum = 0;
                        for (var j = 0; j < damage.length; j++) sum += damage[j][i];
                        totals[i] = sum;
                    }
                    return totals;
                }

                function calculateDamage(genNum, attackerName, defenderName, moveName, options) {
                    const gen = calc.Generations.get(genNum);

                    const attacker = new calc.Pokemon(gen, attackerName, options?.attackerOpts || {});
                    const defender = new calc.Pokemon(gen, defenderName, options?.defenderOpts || {});
                    const move = new calc.Move(gen, moveName);
                    const field = new calc.Field(options?.fieldOpts || {});

                    const result = calc.calculate(gen, attacker, defender, move, field);
                    const rolls = normalizeDamage(result.damage);
                    const multiHit = Array.isArray(result.damage) && Array.isArray(result.damage[0]);

                    return JSON.stringify({
                        description: result.desc(),
                        damageRolls: rolls,
                        // From the rolls rather than by index: multi-hit totals are only sorted if the
                        // per-hit arrays were, and Math.min/max does not care either way.
                        minDamage: Math.min.apply(null, rolls),
                        maxDamage: Math.max.apply(null, rolls),
                        hits: multiHit ? result.damage.length : 1
                    });
                }

                // calc.calculate clones its battlers and works their stats out again, which would drop the live ones.
                function battlerAsRead(gen, read) {
                    const pokemon = new calc.Pokemon(gen, read.name, read);
                    // The live stages already hold the stage Download raised; the calculator would raise it again.
                    if (read.ability === 'Download') pokemon.ability = undefined;
                    pokemon.rawStats = read.stats;
                    pokemon.stats = Object.assign({}, read.stats);
                    pokemon.originalCurHP = read.hp;
                    pokemon.types = read.types;
                    pokemon.clone = () => pokemon;
                    return pokemon;
                }

                function attackIsMultiplied(attacker, isPhysical, field) {
                    return isPhysical
                        ? attacker.hasAbility('Huge Power', 'Pure Power', 'Hustle', 'Guts')
                            || attacker.hasAbility('Flower Gift') && field.hasWeather('Sun')
                            || attacker.hasItem('Choice Band')
                            || attacker.hasItem('Thick Club') && attacker.named('Cubone', 'Marowak')
                        : attacker.hasAbility('Solar Power') && field.hasWeather('Sun')
                            || attacker.hasItem('Choice Specs')
                            || attacker.hasItem('Soul Dew') && attacker.named('Latios', 'Latias')
                            || attacker.hasItem('Deep Sea Tooth') && attacker.named('Clamperl');
                }

                function defenseIsMultiplied(defender, isPhysical, field) {
                    return isPhysical
                        ? defender.hasAbility('Marvel Scale') && defender.status !== ''
                            || defender.hasItem('Metal Powder') && defender.named('Ditto')
                        : defender.hasAbility('Flower Gift') && field.hasWeather('Sun')
                            || defender.hasItem('Soul Dew') && defender.named('Latios', 'Latias')
                            || defender.hasItem('Deep Sea Scale') && defender.named('Clamperl')
                            || defender.hasType('Rock') && field.hasWeather('Sand');
                }

                // -1 when the calculator rounds in another order than the game: a stage and a multiplied stat, or Ice against Fire and a weak type.
                function highestCriticalRoll(json) {
                    const read = JSON.parse(json);
                    const gen = calc.Generations.get(4);
                    const attacker = battlerAsRead(gen, read.attacker);
                    const defender = battlerAsRead(gen, read.defender);
                    const move = new calc.Move(gen, read.move, { isCrit: true, hits: 5 });
                    const field = new calc.Field({ weather: read.weather });

                    const isPhysical = move.category === 'Physical';
                    const attackStage = attacker.boosts[isPhysical ? 'atk' : 'spa'];
                    const defenseStage = defender.boosts[isPhysical ? 'def' : 'spd'];
                    const neverCritical = defender.hasAbility('Battle Armor', 'Shell Armor');
                    if ((attackStage > 0 || neverCritical && attackStage < 0) && attackIsMultiplied(attacker, isPhysical, field)) return -1;
                    if ((defenseStage < 0 || neverCritical && defenseStage > 0) && defenseIsMultiplied(defender, isPhysical, field)) return -1;
                    if (move.type === 'Ice' && defender.hasType('Fire') && defender.hasType('Grass', 'Ground', 'Flying', 'Dragon')) return -1;

                    // A critical hit ignores a lowered attack and a raised defense; for Simple the calculator does not.
                    if (attacker.hasAbility('Simple')) {
                        attacker.boosts.atk = Math.max(0, attacker.boosts.atk);
                        attacker.boosts.spa = Math.max(0, attacker.boosts.spa);
                    }
                    if (defender.hasAbility('Simple')) {
                        defender.boosts.def = Math.min(0, defender.boosts.def);
                        defender.boosts.spd = Math.min(0, defender.boosts.spd);
                    }

                    return Math.max.apply(null, normalizeDamage(calc.calculate(gen, attacker, defender, move, field).damage));
                }

                function weightHectograms(name) {
                    return Math.round(new calc.Pokemon(calc.Generations.get(4), name).weightkg * 10);
                }
            ");
        }

        public int WeightHectograms(ushort species) => (int)engine.Script.weightHectograms(SpeciesName(species));

        public int? HighestCriticalRoll(BattlePokemon attacker, BattlePokemon defender, int moveId, uint? weather)
        {
            if (weather is null
                || MoveEffects.HasNoRoll(moveId)
                || (Ability)attacker.Ability is Ability.AngerPoint or Ability.RoughSkin or Ability.ColorChange
                || ItemNames[attacker.HeldItem] is "Metronome" or "Liechi Berry" or "Petaya Berry" or "Starf Berry" or "Jaboca Berry" or "Rowap Berry")
            {
                return null;
            }
            if (MoveEffects.HalvesHp(moveId))
            {
                return Math.Max(1, defender.HP / 2);
            }

            int asRead = Roll(attacker, attacker.HP, attacker.Status);
            int hitFirst = Roll(attacker, 1, attacker.Status == 0 ? ParalysisBit : attacker.Status);
            return asRead < 0 || hitFirst < 0 ? null : Math.Max(asRead, hitFirst);

            int Roll(BattlePokemon from, ushort hp, uint status) => (int)engine.Script.highestCriticalRoll(JsonConvert.SerializeObject(new
            {
                attacker = BattlerOptions(from, hp, status),
                defender = BattlerOptions(defender, defender.HP, defender.Status),
                move = MoveNames[moveId],
                weather = WeatherName(weather.Value)
            }));
        }

        private static object BattlerOptions(BattlePokemon pokemon, ushort hp, uint status) => new
        {
            name = SpeciesName(pokemon.Species),
            level = pokemon.Level,
            gender = pokemon.Pokemon.Gender switch { 1 => "M", 2 => "F", _ => "N" },
            ability = AbilityNames[pokemon.Ability],
            abilityOn = (Ability)pokemon.Ability == Ability.FlashFire,
            item = ItemNames[pokemon.HeldItem],
            status = StatusName(status),
            hp,
            types = new[] { TypeNames[pokemon.Type1], TypeNames[pokemon.Type2] }.Distinct(),
            stats = new { hp = pokemon.MaxHP, atk = pokemon.Attack, def = pokemon.Defense, spa = pokemon.SpAttack, spd = pokemon.SpDefense, spe = pokemon.Speed },
            boosts = new { atk = pokemon.StatStages[1], def = pokemon.StatStages[2], spe = pokemon.StatStages[3], spa = pokemon.StatStages[4], spd = pokemon.StatStages[5] }
        };

        private static string SpeciesName(ushort species) => (Species)species switch
        {
            Species.NidoranF => "Nidoran-F",
            Species.NidoranM => "Nidoran-M",
            Species.Giratina => "Giratina-Origin",
            _ => Strings.specieslist[species]
        };

        private static string StatusName(uint status) => status switch
        {
            _ when (status & 0x07) != 0 => "slp",
            _ when (status & 0x08) != 0 => "psn",
            _ when (status & 0x10) != 0 => "brn",
            _ when (status & 0x20) != 0 => "frz",
            _ when (status & ParalysisBit) != 0 => "par",
            _ when (status & 0x80) != 0 => "tox",
            _ => ""
        };

        private static string? WeatherName(uint weather) => weather switch
        {
            _ when (weather & RainBits) != 0 => "Rain",
            _ when (weather & SandstormBits) != 0 => "Sand",
            _ when (weather & SunBits) != 0 => "Sun",
            _ when (weather & HailBits) != 0 => "Hail",
            _ => null
        };

        public DamageResult GetDamageResult(int generation, string attacker, string defender, string move, dynamic options)
        {
            try
            {
                string result = engine.Script.calculateDamage(generation, attacker, defender, move, options);
                var toReturn = JsonConvert.DeserializeObject<DamageResult>(result)!;
                return toReturn;
            }catch(Exception e)
            {
                logger.LogWarning(e, "[Damage]");
                throw;
            }
        }

        // generation is the calculator's: 4 splits physical and special per move (HGSS), 3 by the move's type (RS).
        public int PickBestMove(PokemonBattleState state, int generation = 4)
        {
            var moves = state.Moves;
            var attacker = state.ActivePokemon;
            var defender = state.EnemyPokemon;
            DamageResult?[] result = new DamageResult?[4];
            DamageResult?[] ohkos = new DamageResult?[4];
            bool hasOhko = false;
            for (int i = 0; i < 4; i++)
            {
                if (moves[i].Id > 0 && moves[i].PP > 0 && pokemonMetadataService.GetPokemonMoveMetadata(moves[i].Id).IsDamageMove)
                {
                    var moveMetadata = pokemonMetadataService.GetPokemonMoveMetadata(moves[i].Id);
                    try
                    {
                        result[i] = GetDamageResult(generation, attacker.Pokemon.Name, defender.Pokemon.Name, moveMetadata.Name, new
                        {
                            attackerOpts = new
                            {
                                level = attacker.Level,
                                nature = PokemonData.NATURE_NAMES[attacker.Pokemon.Nature],
                                ivs = new
                                {
                                    hp = attacker.Pokemon.IVHp,
                                    atk = attacker.Pokemon.IVAtk,
                                    def = attacker.Pokemon.IVDef,
                                    spa = attacker.Pokemon.IVSpAtk,
                                    spd = attacker.Pokemon.IVSpDef,
                                    spe = attacker.Pokemon.IVSpe
                                },
                                evs = new
                                {
                                    hp = attacker.Pokemon.EVHP,
                                    atk = attacker.Pokemon.EVAtk,
                                    def = attacker.Pokemon.EVDef,
                                    spa = attacker.Pokemon.EVSpAtk,
                                    spd = attacker.Pokemon.EVSpDef,
                                    spe = attacker.Pokemon.EVSpeed
                                }
                            },
                            defenderOpts = new
                            {
                                level = defender.Level,
                                nature = moveMetadata.IsPhysicalMove ? "Bold" : "Calm",
                                ivs = new { hp = 31, atk = 31, def = 31, spa = 31, spd = 31, spe = 31 },
                                evs = new { hp = 0, atk = 0, def = 0, spa = 0, spd = 0, spe = 0 }
                            }
                        });
                    }
                    catch (Exception ex) when (ex is ScriptEngineException or JsonException)
                    {
                        // A move the calculator cannot handle must not end the run: its slot stays null and drops out;
                        // if every move fails the caller gets -1 and flees.
                        logger.LogWarning(ex, "[Damage] Skipping {Move}.", moveMetadata.Name);
                        continue;
                    }
                    if (result[i]!.minDamage > defender.HP)
                    {
                        ohkos[i] = result[i]!;
                        hasOhko = true;
                    }
                }
            }
            if (hasOhko)
            {
                double minDamage = double.MaxValue;
                int chosenMoveOhko = -1;
                for (int i = 0; i < 4; i++)
                {
                    if (ohkos[i] is not null)
                    {
                        logger.LogInformation("OHKO - {Slot} - {MinDamage}", i, ohkos[i]!.minDamage);
                        var damage = ohkos[i]!.AverageDamage;
                        if(damage < minDamage)
                        {
                            minDamage = damage;
                            chosenMoveOhko = i;
                        }
                    }
                }
                return chosenMoveOhko;
            }
            double maxDamage = 0;
            int chosenMove = -1;
            for(int i = 0; i < 4; i++)
            {
                if (result[i] is not null)
                {
                    double damage = result[i]!.AverageDamage;
                    if(damage > maxDamage)
                    {
                        chosenMove = i;
                        maxDamage = damage;
                    }
                }
            }
            return chosenMove;
        }

        public ValueTask DisposeAsync()
        {
            engine.Dispose();
            return ValueTask.CompletedTask;
        }
    }


}
