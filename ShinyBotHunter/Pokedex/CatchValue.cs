using PKHeX.Core;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Pokedex
{
    public record BallChoice(ushort Ball, int Value, string[] Unread);

    public static class CatchValue
    {
        private enum Ball : ushort
        {
            Master = 1, Ultra = 2, Great = 3, Safari = 5, Net = 6, Dive = 7, Nest = 8, Repeat = 9, Timer = 10, Dusk = 13, Quick = 15,
            Fast = 492, Level = 493, Lure = 494, Heavy = 495, Love = 496, Moon = 498, Sport = 499,
        }

        // The game's own type numbers; PKHeX's Water is 10.
        private const byte BugType = 6;
        private const byte WaterType = 11;
        private const int CaveTerrain = 5;
        private const int WaterTerrain = 7;
        private const int Night = 3;
        private const int LateNight = 4;
        private const uint AsleepOrFrozen = 0x27;
        private const uint BurnedParalysedOrPoisoned = 0xD8;

        public static BallChoice? Best(IReadOnlyList<(ushort Item, ushort Count)> balls, BattlePokemon wild, BattlePokemon active,
            int weight, int? terrain, int? time, bool? fishing, bool? caught, int turns)
        {
            var conditions = new (string Name, bool Read)[]
            {
                ("terrain", terrain is not null), ("time", time is not null), ("fishing", fishing is not null), ("caught", caught is not null),
            };
            var unread = conditions.Where(c => !c.Read).Select(c => c.Name).ToArray();
            return balls.Where(b => b.Item != (ushort)Ball.Master)
                .Select(b => (b.Item, b.Count, Value: ValueOf((Ball)b.Item, wild, active, weight, terrain, time, fishing, caught, turns)))
                .OrderByDescending(b => Math.Min(b.Value, 255))
                .ThenByDescending(b => b.Count)
                .Select(b => new BallChoice(b.Item, b.Value, unread))
                .FirstOrDefault();
        }

        // BattleSystem_CalculateBallShakes, pokeheartgold src/battle/battle_command.c: its order and its integer divisions.
        private static int ValueOf(Ball ball, BattlePokemon wild, BattlePokemon active,
            int weight, int? terrain, int? time, bool? fishing, bool? caught, int turns)
        {
            var species = PersonalTable.HGSS[wild.Species];
            int rate = species.CatchRate;
            int mult = 10;
            switch (ball)
            {
                case Ball.Ultra:
                    mult = 20;
                    break;
                case Ball.Great or Ball.Safari or Ball.Sport:
                    mult = 15;
                    break;
                case Ball.Net when wild.Type1 is BugType or WaterType || wild.Type2 is BugType or WaterType:
                    mult = 30;
                    break;
                case Ball.Dive when terrain == WaterTerrain:
                    mult = 35;
                    break;
                case Ball.Nest:
                    mult = Math.Max(40 - wild.Level, 10);
                    break;
                case Ball.Repeat when caught == true:
                    mult = 30;
                    break;
                case Ball.Timer:
                    mult = Math.Min(turns + 10, 40);
                    break;
                case Ball.Dusk when time is Night or LateNight || terrain == CaveTerrain:
                    mult = 35;
                    break;
                case Ball.Quick when turns == 0:
                    mult = 40;
                    break;
                case Ball.Fast when species.SPE >= 100:
                    rate *= 4;
                    break;
                case Ball.Level when active.Level > wild.Level:
                    rate *= active.Level / 2 <= wild.Level ? 2 : active.Level / 4 <= wild.Level ? 4 : 8;
                    break;
                case Ball.Lure when fishing == true:
                    rate *= 3;
                    break;
                case Ball.Heavy:
                    rate += weight switch { >= 4096 => 40, >= 3072 => 30, >= 2048 => 20, _ => -20 };
                    break;
                case Ball.Love when wild.Species == active.Species && wild.Pokemon.Gender != active.Pokemon.Gender:
                    rate *= 8;
                    break;
                case Ball.Moon when wild.Species is (>= 29 and <= 36) or 39 or 40 or 173 or 174 or 300 or 301:
                    rate *= 4;
                    break;
            }
            if (ball > Ball.Safari)
            {
                rate = rate > 255 ? 255 : rate < 0 ? 1 : rate;
            }

            int value = rate * mult / 10 * (wild.MaxHP * 3 - wild.HP * 2) / (wild.MaxHP * 3);
            if ((wild.Status & AsleepOrFrozen) != 0)
            {
                value *= 2;
            }
            if ((wild.Status & BurnedParalysedOrPoisoned) != 0)
            {
                value = value * 15 / 10;
            }
            return value;
        }
    }
}
