using Newtonsoft.Json;
using PKHeX.Core;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using Move = PKHeX.Core.Move;

namespace ShinyBotHunter.Tests
{
    public class MoveEffectsTests
    {
        private const byte Normal = 0;
        private const byte Ground = 4;
        private const byte Ghost = 7;
        private const byte Grass = 12;
        private const byte Electric = 13;
        private const uint Sun = 0x10;

        public MoveEffectsTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private static Move[] MovesWhere(Func<int, bool> question) => Enumerable.Range(0, 468).Where(question).Select(id => (Move)id).ToArray();

        private static BattlePokemon Knowing(params (Move Move, byte PP)[] moves)
        {
            var slots = moves.Concat(new (Move Move, byte PP)[4]).Take(4).ToArray();
            return new BattlePokemon
            {
                MoveIds = slots.Select(slot => (ushort)slot.Move).ToArray(),
                Move1PP = slots[0].PP,
                Move2PP = slots[1].PP,
                Move3PP = slots[2].PP,
                Move4PP = slots[3].PP,
            };
        }

        private static int[] FileEffects() => JsonConvert.DeserializeObject<int[]>(File.ReadAllText(".\\Data\\HGSS\\move-effects.json"))!;

        [Fact]
        public void TheFileHasEveryMove()
        {
            int[] effects = FileEffects();

            Assert.Equal(468, effects.Length);
            Assert.Equal(101, effects[(int)Move.FalseSwipe]);
            Assert.Equal(7, effects[(int)Move.Explosion]);
            Assert.Equal(1, effects[(int)Move.Spore]);
            Assert.Equal(67, effects[(int)Move.ThunderWave]);
        }

        [Fact]
        public void AllowedEffects_AreExactlyThese()
        {
            int[] allowed = [0, 17, 31, 43, 68, 69, 70, 71, 72, 73, 78, 103, 138, 139, 140, 182, 204, 207, 218, 229, 271, 276];
            int[] effects = FileEffects();

            Move[] moves = MovesWhere(MoveEffects.CanWeakenWith);

            Assert.Equal(allowed, moves.Select(move => effects[(int)move]).Distinct().Order());
            Assert.Equal(Enumerable.Range(1, 467).Where(id => allowed.Contains(effects[id])).Select(id => (Move)id), moves);
            Assert.Equal(115, moves.Length);
            Assert.False(MoveEffects.CanWeakenWith(0));
        }

        [Theory]
        [InlineData(Move.Ember)]
        [InlineData(Move.PoisonSting)]
        [InlineData(Move.IceBeam)]
        [InlineData(Move.Thunderbolt)]
        [InlineData(Move.Wrap)]
        [InlineData(Move.Psybeam)]
        [InlineData(Move.FurySwipes)]
        [InlineData(Move.Fly)]
        [InlineData(Move.Outrage)]
        [InlineData(Move.HyperBeam)]
        [InlineData(Move.FutureSight)]
        [InlineData(Move.Payback)]
        [InlineData(Move.Surf)]
        [InlineData(Move.Uturn)]
        [InlineData(Move.Explosion)]
        [InlineData(Move.Guillotine)]
        [InlineData(Move.TakeDown)]
        [InlineData(Move.GigaDrain)]
        public void NotAllowed(Move move)
        {
            Assert.False(MoveEffects.CanWeakenWith((int)move));
        }

        [Fact]
        public void EndsTheBattle_IsTheSixMoves()
        {
            Assert.Equal(
                [Move.Whirlwind, Move.Roar, Move.Teleport, Move.PerishSong, Move.Memento, Move.HealingWish],
                MovesWhere(MoveEffects.EndsTheBattle));
        }

        [Theory]
        [InlineData(Normal, false)]
        [InlineData(Ghost, true)]
        public void CanFaintItself(byte type, bool withCurse)
        {
            Move[] expected =
            [
                Move.JumpKick, Move.TakeDown, Move.Thrash, Move.DoubleEdge, Move.Submission, Move.PetalDance, Move.SelfDestruct,
                Move.HighJumpKick, Move.Explosion, Move.Curse, Move.Outrage, Move.VoltTackle, Move.FlareBlitz, Move.BraveBird,
                Move.WoodHammer, Move.HeadSmash,
            ];

            Move[] moves = MovesWhere(id =>
            {
                BattlePokemon wild = Knowing((Move.Tackle, 10), ((Move)id, 10));
                wild.Type2 = type;
                return MoveEffects.CanFaintItself(wild);
            });

            Assert.Equal(expected.Where(move => withCurse || move != Move.Curse), moves);
        }

        [Fact]
        public void CanSpoilTheRoll()
        {
            Move[] expected =
            [
                Move.Transform, Move.Conversion, Move.Substitute, Move.Conversion2, Move.BellyDrum, Move.Swagger, Move.PainSplit, Move.Encore,
                Move.RainDance, Move.SunnyDay, Move.PsychUp, Move.SpitUp, Move.Swallow, Move.Flatter, Move.RolePlay, Move.Superpower,
                Move.SkillSwap, Move.Camouflage, Move.Roost, Move.CloseCombat, Move.PowerTrick, Move.GuardSwap, Move.HeartSwap,
            ];

            Move[] moves = MovesWhere(id => MoveEffects.CanSpoilTheRoll(Knowing(((Move)id, 10))));

            Assert.Equal(expected, moves);
            Assert.All(moves, move => Assert.False(MoveEffects.CanFaintItself(Knowing((move, 10)))));
        }

        [Fact]
        public void AMoveWithoutPp_DoesNotCount()
        {
            Assert.False(MoveEffects.CanFaintItself(Knowing((Move.TakeDown, 0), (Move.Tackle, 10))));
            Assert.False(MoveEffects.CanSpoilTheRoll(Knowing((Move.Swagger, 0), (Move.Tackle, 10))));
        }

        [Fact]
        public void NoPpLeft_CanFaintItself()
        {
            Assert.True(MoveEffects.CanFaintItself(Knowing((Move.Tackle, 0), (Move.Growl, 0), (Move.Gust, 0), (Move.Peck, 0))));
        }

        [Fact]
        public void SleepAndParalysis()
        {
            Assert.Equal(
                [Move.Sing, Move.SleepPowder, Move.Hypnosis, Move.LovelyKiss, Move.Spore, Move.GrassWhistle, Move.DarkVoid],
                MovesWhere(MoveEffects.PutsToSleep));
            Assert.Equal([Move.StunSpore, Move.ThunderWave, Move.Glare], MovesWhere(MoveEffects.Paralyzes));
        }

        [Theory]
        [InlineData(Move.Spore, Ability.Insomnia, Normal, 0u, false)]
        [InlineData(Move.Spore, Ability.VitalSpirit, Normal, 0u, false)]
        [InlineData(Move.Sing, Ability.Soundproof, Normal, 0u, false)]
        [InlineData(Move.GrassWhistle, Ability.Soundproof, Normal, 0u, false)]
        [InlineData(Move.Spore, Ability.Soundproof, Normal, 0u, true)]
        [InlineData(Move.Spore, Ability.Limber, Normal, 0u, true)]
        [InlineData(Move.Glare, Ability.Limber, Normal, 0u, false)]
        [InlineData(Move.Glare, Ability.Insomnia, Normal, 0u, true)]
        [InlineData(Move.ThunderWave, Ability.Static, Ground, 0u, false)]
        [InlineData(Move.ThunderWave, Ability.VoltAbsorb, Normal, 0u, false)]
        [InlineData(Move.ThunderWave, Ability.MotorDrive, Normal, 0u, false)]
        [InlineData(Move.StunSpore, Ability.VoltAbsorb, Ground, 0u, true)]
        [InlineData(Move.Spore, Ability.LeafGuard, Normal, Sun, false)]
        [InlineData(Move.Glare, Ability.LeafGuard, Normal, Sun, false)]
        [InlineData(Move.Spore, Ability.LeafGuard, Normal, 0u, true)]
        [InlineData(Move.SleepPowder, Ability.Overgrow, Grass, 0u, true)]
        [InlineData(Move.StunSpore, Ability.Overgrow, Grass, 0u, true)]
        [InlineData(Move.ThunderWave, Ability.Static, Electric, 0u, true)]
        [InlineData(Move.Glare, Ability.Levitate, Ghost, 0u, true)]
        public void StatusCanLand(Move move, Ability ability, byte type, uint weather, bool lands)
        {
            BattlePokemon target = new() { Ability = (byte)ability, Type1 = type, Type2 = type };

            Assert.Equal(lands, MoveEffects.StatusCanLand((int)move, target, weather));
        }
    }
}
