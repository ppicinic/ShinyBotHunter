using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using PKHeX.Core;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using Move = PKHeX.Core.Move;

namespace ShinyBotHunter.Tests
{
    // The damage picker over the bundled calculator (Data/smogon-*.min.js), read from the app project's folder.
    public class SmogonDamageServiceTests
    {
        private const int Crunch = 242;
        private const int Headbutt = 29;
        private const int LifeOrb = 270;
        private const byte Normal = 0;
        private const byte Fighting = 1;
        private const byte Ground = 4;
        private const byte Rock = 5;
        private const byte Ghost = 7;
        private const byte Fire = 10;
        private const byte Water = 11;
        private const uint Clear = 0;
        private const uint Rain = 1;
        private const uint Sandstorm = 4;

        public SmogonDamageServiceTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private static SmogonDamageService Service()
        {
            PokemonMetadataService metadata = new(null!);
            // The move collection's classes are Gen 4's: Crunch is physical there, special by type in Gen 3.
            metadata.SeedMove(new PokemonMoveMetadata { Id = Crunch, Name = "Crunch", DamageClass = "physical" });
            metadata.SeedMove(new PokemonMoveMetadata { Id = Headbutt, Name = "Headbutt", DamageClass = "physical" });
            return new SmogonDamageService(metadata, NullLogger<SmogonDamageService>.Instance);
        }

        // A Machamp (Attack 130, Sp. Atk 65) with Crunch in slot 0 and Headbutt in slot 1 against a Rattata that no
        // move knocks out. Physical Crunch (Gen 4) beats Headbutt; special Crunch (Gen 3) does not.
        private static PokemonBattleState Machamp(byte crunchPp = 15, byte headbuttPp = 15)
        {
            PokemonData machamp = new() { Name = "Machamp", Move1 = Crunch, Move2 = Headbutt };
            PokemonData rattata = new() { Name = "Rattata" };
            return new PokemonBattleState
            {
                ActivePokemon = new BattlePokemon { Pokemon = machamp, Level = 50, HP = 150, MaxHP = 150, Move1PP = crunchPp, Move2PP = headbuttPp },
                EnemyPokemon = new BattlePokemon { Pokemon = rattata, Level = 50, HP = 9999, MaxHP = 9999 },
            };
        }

        [Fact]
        public async Task PickBestMove_WithoutAGeneration_IsGenerationFour()
        {
            await using SmogonDamageService service = Service();

            int byDefault = service.PickBestMove(Machamp());

            // HGSS's call passes no generation: its answer is the Gen 4 one.
            Assert.Equal(0, byDefault);
            Assert.Equal(service.PickBestMove(Machamp(), 4), byDefault);
            Assert.Equal(1, service.PickBestMove(Machamp(), 3));
        }

        [Fact]
        public async Task PickBestMove_SkipsMovesWithoutPp()
        {
            await using SmogonDamageService service = Service();

            Assert.Equal(1, service.PickBestMove(Machamp(crunchPp: 0)));
            Assert.Equal(-1, service.PickBestMove(Machamp(crunchPp: 0, headbuttPp: 0)));
        }

        private static BattlePokemon Battler(Species species, Ability ability, byte type, ushort attack = 50, ushort defense = 50, ushort spAttack = 50, ushort spDefense = 50)
        {
            return new BattlePokemon
            {
                Pokemon = new PokemonData { Gender = 1 },
                Species = (ushort)species,
                Ability = (byte)ability,
                Type1 = type,
                Type2 = type,
                Level = 50,
                HP = 100,
                MaxHP = 100,
                Attack = attack,
                Defense = defense,
                Speed = 50,
                SpAttack = spAttack,
                SpDefense = spDefense,
                StatStages = new sbyte[8],
            };
        }

        private static BattlePokemon MachampRead(Ability ability = Ability.NoGuard) => Battler(Species.Machamp, ability, Fighting, attack: 135);
        private static BattlePokemon SquirtleRead(Ability ability) => Battler(Species.Squirtle, ability, Water, spAttack: 55);
        private static BattlePokemon RattataRead() => Battler(Species.Rattata, Ability.RunAway, Normal, defense: 40, spDefense: 40);

        [Fact]
        public async Task HighestCriticalRoll_Stages()
        {
            await using SmogonDamageService service = Service();
            BattlePokemon machamp = MachampRead();
            BattlePokemon rattata = RattataRead();

            Assert.Equal(210, service.HighestCriticalRoll(machamp, rattata, Headbutt, Clear));
            (machamp.StatStages[1], rattata.StatStages[2]) = (-1, 1);
            Assert.Equal(210, service.HighestCriticalRoll(machamp, rattata, Headbutt, Clear));
            machamp.StatStages[1] = 2;
            Assert.Equal(418, service.HighestCriticalRoll(machamp, rattata, Headbutt, Clear));
        }

        [Theory]
        [InlineData(Ability.Simple, Ability.Simple, -1, 1)]
        [InlineData(Ability.Download, Ability.RunAway, 0, 0)]
        public async Task HighestCriticalRoll_StagesAreTheGames(Ability attackerAbility, Ability defenderAbility, sbyte attackStage, sbyte defenseStage)
        {
            await using SmogonDamageService service = Service();
            BattlePokemon machamp = MachampRead(attackerAbility);
            BattlePokemon rattata = RattataRead();
            rattata.Ability = (byte)defenderAbility;
            (machamp.StatStages[1], rattata.StatStages[2]) = (attackStage, defenseStage);

            Assert.Equal(210, service.HighestCriticalRoll(machamp, rattata, Headbutt, Clear));
        }

        [Fact]
        public async Task HighestCriticalRoll_StatusItemAndAbility()
        {
            await using SmogonDamageService service = Service();
            BattlePokemon burned = MachampRead();
            burned.Status = 0x10;
            BattlePokemon lifeOrb = MachampRead();
            lifeOrb.HeldItem = LifeOrb;

            Assert.Equal(106, service.HighestCriticalRoll(burned, RattataRead(), Headbutt, Clear));
            Assert.Equal(273, service.HighestCriticalRoll(lifeOrb, RattataRead(), Headbutt, Clear));
            Assert.Equal(314, service.HighestCriticalRoll(MachampRead(Ability.Guts), RattataRead(), Headbutt, Clear));
        }

        [Theory]
        [InlineData(Ability.RainDish, Move.WaterGun, Clear, 78)]
        [InlineData(Ability.RainDish, Move.WaterGun, Rain, 114)]
        [InlineData(Ability.Torrent, Move.WaterGun, Clear, 114)]
        public async Task HighestCriticalRoll_Squirtle(Ability ability, Move move, uint weather, int roll)
        {
            await using SmogonDamageService service = Service();

            Assert.Equal(roll, service.HighestCriticalRoll(SquirtleRead(ability), RattataRead(), (int)move, weather));
        }

        [Fact]
        public async Task HighestCriticalRoll_BulletSeedHitsFiveTimes()
        {
            await using SmogonDamageService service = Service();

            Assert.Equal(70, service.HighestCriticalRoll(SquirtleRead(Ability.RainDish), RattataRead(), (int)Move.BulletSeed, Clear));
        }

        [Fact]
        public async Task HighestCriticalRoll_TheDefenderDecides()
        {
            await using SmogonDamageService service = Service();
            BattlePokemon shellder = Battler(Species.Shellder, Ability.ShellArmor, Water, defense: 105);
            BattlePokemon gastly = Battler(Species.Gastly, Ability.Levitate, Ghost);
            BattlePokemon ditto = Battler(Species.Typhlosion, Ability.Blaze, Fire, defense: 75);
            ditto.Pokemon = new PokemonData { Name = "Ditto", Species = (ushort)Species.Ditto };
            (ditto.HP, ditto.MaxHP) = (30, 30);

            Assert.Equal(41, service.HighestCriticalRoll(MachampRead(), shellder, Headbutt, Clear));
            Assert.Equal(50, service.HighestCriticalRoll(MachampRead(), RattataRead(), (int)Move.SeismicToss, Clear));
            Assert.Equal(152, service.HighestCriticalRoll(MachampRead(), RattataRead(), (int)Move.Struggle, Clear));
            Assert.Equal(0, service.HighestCriticalRoll(MachampRead(), gastly, (int)Move.FalseSwipe, Clear));
            Assert.Equal(114, service.HighestCriticalRoll(MachampRead(), ditto, Headbutt, Clear));
        }

        [Theory]
        [InlineData(101, 50)]
        [InlineData(1, 1)]
        public async Task HighestCriticalRoll_SuperFangHalvesHp(ushort hp, int roll)
        {
            await using SmogonDamageService service = Service();
            BattlePokemon rattata = RattataRead();
            rattata.HP = hp;

            Assert.Equal(roll, service.HighestCriticalRoll(MachampRead(), rattata, (int)Move.SuperFang, Clear));
        }

        [Theory]
        [InlineData(Ability.NoGuard, 0, 0, 0, null)]
        [InlineData(Ability.AngerPoint, 0, 0, 0, Clear)]
        [InlineData(Ability.RoughSkin, 0, 0, 0, Clear)]
        [InlineData(Ability.ColorChange, 0, 0, 0, Clear)]
        [InlineData(Ability.NoGuard, 277, 0, 0, Clear)]
        [InlineData(Ability.NoGuard, 201, 0, 0, Clear)]
        [InlineData(Ability.NoGuard, 204, 0, 0, Clear)]
        [InlineData(Ability.NoGuard, 207, 0, 0, Clear)]
        [InlineData(Ability.NoGuard, 211, 0, 0, Clear)]
        [InlineData(Ability.NoGuard, 212, 0, 0, Clear)]
        [InlineData(Ability.Guts, 0, 1, 0, Clear)]
        [InlineData(Ability.NoGuard, 220, 1, 0, Clear)]
        [InlineData(Ability.NoGuard, 0, 0, -1, Sandstorm, Move.WaterGun)]
        [InlineData(Ability.NoGuard, 0, 0, 0, Clear, Move.Magnitude)]
        [InlineData(Ability.NoGuard, 0, 0, 0, Clear, Move.Metronome)]
        public async Task HighestCriticalRoll_IsNull(Ability ability, int item, sbyte attackStage, sbyte spDefenseStage, uint? weather, Move move = Move.Headbutt)
        {
            await using SmogonDamageService service = Service();
            BattlePokemon machamp = MachampRead(ability);
            machamp.HeldItem = (ushort)item;
            machamp.StatStages[1] = attackStage;
            BattlePokemon geodude = Battler(Species.Geodude, Ability.RockHead, Rock);
            geodude.StatStages[5] = spDefenseStage;

            Assert.Null(service.HighestCriticalRoll(machamp, geodude, (int)move, weather));
        }

        [Fact]
        public async Task HighestCriticalRoll_IsNull_WhenTheGameRoundsInAnotherOrder()
        {
            await using SmogonDamageService service = Service();
            BattlePokemon numel = Battler(Species.Numel, Ability.Oblivious, Fire);
            BattlePokemon krabby = Battler(Species.Krabby, Ability.ShellArmor, Water);
            BattlePokemon machamp = MachampRead(Ability.Guts);

            Assert.NotNull(service.HighestCriticalRoll(SquirtleRead(Ability.Torrent), numel, (int)Move.IcyWind, Clear));
            numel.Type2 = Ground;
            Assert.Null(service.HighestCriticalRoll(SquirtleRead(Ability.Torrent), numel, (int)Move.IcyWind, Clear));

            Assert.NotNull(service.HighestCriticalRoll(machamp, krabby, Headbutt, Clear));
            machamp.StatStages[1] = -1;
            Assert.NotNull(service.HighestCriticalRoll(machamp, RattataRead(), Headbutt, Clear));
            Assert.Null(service.HighestCriticalRoll(machamp, krabby, Headbutt, Clear));
        }

        [Fact]
        public async Task HighestCriticalRoll_WithNoneOfTheNullCases_IsANumber()
        {
            await using SmogonDamageService service = Service();
            BattlePokemon geodude = Battler(Species.Geodude, Ability.RockHead, Rock);

            Assert.NotNull(service.HighestCriticalRoll(MachampRead(), geodude, Headbutt, Clear));
            Assert.NotNull(service.HighestCriticalRoll(MachampRead(), geodude, (int)Move.WaterGun, Sandstorm));
        }

        [Fact]
        public async Task EverySpeciesHasARoll()
        {
            await using SmogonDamageService service = Service();

            for (int id = 1; id <= 493; id++)
            {
                BattlePokemon species = Battler((Species)id, Ability.RunAway, Water);

                Assert.True(service.HighestCriticalRoll(species, RattataRead(), Headbutt, Clear) > 0, $"attacker {id}");
                Assert.True(service.HighestCriticalRoll(MachampRead(), species, Headbutt, Clear) > 0, $"defender {id}");
            }
        }

        [Theory]
        [InlineData(Species.Snorlax, 4600)]
        [InlineData(Species.NidoranF, 70)]
        [InlineData(Species.Pikachu, 60)]
        public async Task WeightHectograms(Species species, int weight)
        {
            await using SmogonDamageService service = Service();

            Assert.Equal(weight, service.WeightHectograms((ushort)species));
        }

        [Fact]
        public async Task EveryMoveAndAbilityIsKnown()
        {
            await using SmogonDamageService service = Service();

            Assert.Empty(Enumerable.Range(1, 467).Select(id => SmogonDamageService.MoveNames[id]).Except(CalculatorNames(service, "moves")));
            Assert.Empty(Enumerable.Range(1, 123).Select(id => SmogonDamageService.AbilityNames[id]).Except(CalculatorNames(service, "abilities")));
        }

        [Fact]
        public async Task EveryItemThatChangesDamageIsKnown()
        {
            int[] ids =
            [
                112, 135, 136, .. Enumerable.Range(184, 17), 220, 222, 225, 226, 227, 233, .. Enumerable.Range(236, 16), 254, 257, 258,
                266, 267, 268, 270, 277, 278, .. Enumerable.Range(297, 19), 317, 318,
            ];
            await using SmogonDamageService service = Service();

            Assert.Equal(72, ids.Length);
            Assert.Empty(ids.Select(id => SmogonDamageService.ItemNames[id]).Except(CalculatorNames(service, "items")));
        }

        private static string[] CalculatorNames(SmogonDamageService service, string table)
        {
            string json = (string)service.engine.Evaluate($"JSON.stringify(Array.from(calc.Generations.get(4).{table}, entry => entry.name))");
            return JsonConvert.DeserializeObject<string[]>(json)!;
        }
    }
}
