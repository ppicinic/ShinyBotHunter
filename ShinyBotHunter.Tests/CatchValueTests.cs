using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class CatchValueTests
    {
        private const ushort Master = 1, Ultra = 2, Great = 3, Poke = 4, Net = 6, Dive = 7, Nest = 8, Repeat = 9, Timer = 10, Premier = 12,
            Dusk = 13, Quick = 15, Fast = 492, Level = 493, Lure = 494, Heavy = 495, Love = 496, Friend = 497, Moon = 498, Sport = 499;
        private const int Grass = 2, Cave = 5, WaterTerrain = 7, Day = 1, Night = 3, LateNight = 4;
        private const byte Normal = 0, Flying = 2, Ground = 4, Rock = 5, Bug = 6, Steel = 8, Fire = 10, Water = 11, Ice = 15;
        private const ushort ScytherSpecies = 123;

        private static BattlePokemon Mon(ushort species, byte type1, byte type2, byte level = 20, byte gender = 0, ushort hp = 30, ushort maxHp = 60, uint status = 0) =>
            new() { Species = species, Type1 = type1, Type2 = type2, Level = level, HP = hp, MaxHP = maxHp, Status = status, Pokemon = new PokemonData { Gender = gender } };

        private static BattlePokemon Scyther(byte level = 20, ushort hp = 30, ushort maxHp = 60, uint status = 0) =>
            Mon(ScytherSpecies, Bug, Flying, level, hp: hp, maxHp: maxHp, status: status);

        private static readonly BattlePokemon Typhlosion = Mon(157, Fire, Fire);
        private static readonly BattlePokemon Snorlax = Mon(143, Normal, Normal);
        private static readonly BattlePokemon Magikarp = Mon(129, Water, Water);

        private static BallChoice? Best((ushort Item, ushort Count)[] balls, BattlePokemon wild) =>
            CatchValue.Best(balls, wild, Typhlosion, 560, Grass, Day, false, false, 5);

        private static int Value(ushort ball, BattlePokemon? wild = null, BattlePokemon? active = null, int weight = 560,
            int terrain = Grass, int time = Day, bool fishing = false, bool caught = false, int turns = 5) =>
            CatchValue.Best([(ball, 1)], wild ?? Scyther(), active ?? Typhlosion, weight, terrain, time, fishing, caught, turns)!.Value;

        public static TheoryData<string, int, int> BallValues => new()
        {
            { "Poke", 30, Value(Poke) },
            { "Great", 44, Value(Great) },
            { "Ultra", 60, Value(Ultra) },
            { "Sport", 44, Value(Sport) },
            { "Premier", 30, Value(Premier) },
            { "Friend", 30, Value(Friend) },
            { "Net, Bug", 90, Value(Net) },
            { "Net, Water", 380, Value(Net, Mon(54, Water, Water)) },
            { "Net, Fire", 30, Value(Net, Typhlosion) },
            { "Dive, water", 104, Value(Dive, terrain: WaterTerrain) },
            { "Dive, grass", 30, Value(Dive) },
            { "Nest, level 13", 80, Value(Nest, Scyther(13)) },
            { "Nest, level 20", 60, Value(Nest) },
            { "Nest, level 30", 30, Value(Nest, Scyther(30)) },
            { "Nest, level 35", 30, Value(Nest, Scyther(35)) },
            { "Nest, level 40", 30, Value(Nest, Scyther(40)) },
            { "Repeat, caught", 90, Value(Repeat, caught: true) },
            { "Repeat, not caught", 30, Value(Repeat) },
            { "Timer, turn 0", 30, Value(Timer, turns: 0) },
            { "Timer, turn 1", 32, Value(Timer, turns: 1) },
            { "Timer, turn 10", 60, Value(Timer, turns: 10) },
            { "Timer, turn 30", 120, Value(Timer, turns: 30) },
            { "Timer, turn 31", 120, Value(Timer, turns: 31) },
            { "Dusk, night", 104, Value(Dusk, time: Night) },
            { "Dusk, late night", 104, Value(Dusk, time: LateNight) },
            { "Dusk, cave by day", 104, Value(Dusk, terrain: Cave) },
            { "Dusk, grass by day", 30, Value(Dusk) },
            { "Quick, turn 0", 120, Value(Quick, turns: 0) },
            { "Quick, turn 1", 30, Value(Quick, turns: 1) },
            { "Fast, speed 105", 120, Value(Fast) },
            { "Fast, speed 100", 120, Value(Fast, Typhlosion) },
            { "Fast, speed 30", 16, Value(Fast, Snorlax) },
            { "Level, ours 20", 30, Value(Level, active: Mon(157, Fire, Fire, 20)) },
            { "Level, ours 21", 60, Value(Level, active: Mon(157, Fire, Fire, 21)) },
            { "Level, ours 41", 60, Value(Level, active: Mon(157, Fire, Fire, 41)) },
            { "Level, ours 42", 120, Value(Level, active: Mon(157, Fire, Fire, 42)) },
            { "Level, ours 83", 120, Value(Level, active: Mon(157, Fire, Fire, 83)) },
            { "Level, ours 84", 170, Value(Level, active: Mon(157, Fire, Fire, 84)) },
            { "Lure, fishing", 90, Value(Lure, fishing: true) },
            { "Lure, not fishing", 30, Value(Lure) },
            { "Heavy, Snorlax", 43, Value(Heavy, Snorlax, weight: 4600) },
            { "Heavy, Steelix", 36, Value(Heavy, Mon(208, Steel, Ground), weight: 4000) },
            { "Heavy, Onix", 43, Value(Heavy, Mon(95, Rock, Ground), weight: 2100) },
            { "Heavy, Scyther", 16, Value(Heavy) },
            { "Heavy, Articuno", 0, Value(Heavy, Mon(144, Ice, Flying), weight: 554) },
            { "Poke, Articuno", 2, Value(Poke, Mon(144, Ice, Flying)) },
            { "Love, other gender", 170, Value(Love, active: Mon(ScytherSpecies, Bug, Flying, gender: 1)) },
            { "Love, same gender", 30, Value(Love, active: Scyther()) },
            { "Love, other species", 30, Value(Love, active: Mon(157, Fire, Fire, gender: 1)) },
            { "Moon, Clefairy", 170, Value(Moon, Mon(35, Normal, Normal)) },
            { "Moon, Scyther", 30, Value(Moon) },
        };

        [Theory]
        [MemberData(nameof(BallValues))]
        public void EachBallsValue(string ball, int expected, int value)
        {
            Assert.True(expected == value, $"{ball}: expected {expected}, got {value}");
        }

        [Theory]
        [InlineData(Poke, 60, 60, 0x00, 15)]
        [InlineData(Poke, 30, 60, 0x03, 60)]
        [InlineData(Poke, 30, 60, 0x20, 60)]
        [InlineData(Poke, 30, 60, 0x40, 45)]
        [InlineData(Poke, 30, 60, 0x10, 45)]
        [InlineData(Poke, 30, 60, 0x08, 45)]
        [InlineData(Poke, 30, 60, 0x80, 45)]
        [InlineData(Great, 1, 39, 0x40, 97)]
        [InlineData(Ultra, 1, 60, 0x03, 178)]
        public void HpAndStatus(ushort ball, ushort hp, ushort maxHp, uint status, int expected)
        {
            Assert.Equal(expected, Value(ball, Scyther(hp: hp, maxHp: maxHp, status: status)));
        }

        [Fact]
        public void HighestValueWins()
        {
            Assert.Equal(Net, Best([(Ultra, 9), (Net, 1)], Scyther())!.Ball);
        }

        [Theory]
        [InlineData(9, 1, Ultra, 340)]
        [InlineData(1, 9, Net, 510)]
        public void CertainCatchesTie(ushort ultras, ushort nets, ushort ball, int value)
        {
            var best = Best([(Ultra, ultras), (Net, nets)], Magikarp)!;

            Assert.Equal((ball, value), (best.Ball, best.Value));
        }

        [Theory]
        [InlineData(3, 8, Premier)]
        [InlineData(3, 3, Poke)]
        public void ATieGoesToTheKindTheBagHoldsMostOf(ushort pokes, ushort premiers, ushort ball)
        {
            Assert.Equal(ball, Best([(Poke, pokes), (Premier, premiers)], Scyther())!.Ball);
        }

        [Fact]
        public void NeverTheMasterBall()
        {
            Assert.Equal(Poke, Best([(Master, 5), (Poke, 1)], Scyther())!.Ball);
            Assert.Null(Best([(Master, 5)], Scyther()));
            Assert.Null(Best([], Scyther()));
        }

        [Fact]
        public void UnreadConditionsAreNotMetAndAreNamed()
        {
            foreach (var ball in new[] { Dive, Repeat, Dusk, Lure })
            {
                var best = CatchValue.Best([(ball, 1)], Scyther(), Typhlosion, 560, null, null, null, null, 5)!;
                Assert.Equal(30, best.Value);
                Assert.Equal(["terrain", "time", "fishing", "caught"], best.Unread);
            }

            var inACave = CatchValue.Best([(Dusk, 1)], Scyther(), Typhlosion, 560, Cave, null, false, false, 5)!;
            Assert.Equal(104, inACave.Value);
            Assert.Equal(["time"], inACave.Unread);
        }
    }
}
