using Newtonsoft.Json;
using PKHeX.Core;
using ShinyBotHunter.Pokemon;
using MoveId = PKHeX.Core.Move;

namespace ShinyBotHunter.Pokedex
{
    // Each list was checked against the move's script in the pret/pokeheartgold decompilation (8946577).
    public static class MoveEffects
    {
        private const uint Sun = 0x30;
        private const byte GroundType = 4;
        private const byte GhostType = 7;

        private enum Effect : ushort
        {
            Hit = 0,
            Sleep = 1,
            Explosion = 7,
            MirrorMove = 9,
            NeverMisses = 17,
            Bide = 26,
            Thrash = 27,
            ForceSwitch = 28,
            Conversion = 30,
            Flinch = 31,
            OneHitKo = 38,
            SuperFang = 40,
            HighCritical = 43,
            JumpKick = 45,
            RecoilQuarter = 48,
            Transform = 57,
            Paralyze = 67,
            LowerAttack = 68,
            LowerDefense = 69,
            LowerSpeed = 70,
            LowerSpAttack = 71,
            LowerSpDefense = 72,
            LowerAccuracy = 73,
            VitalThrow = 78,
            Substitute = 79,
            Metronome = 83,
            Psywave = 88,
            Counter = 89,
            Encore = 90,
            PainSplit = 91,
            Conversion2 = 93,
            SleepTalk = 97,
            FalseSwipe = 101,
            Priority = 103,
            TripleKick = 104,
            Curse = 109,
            PerishSong = 114,
            Rollout = 117,
            Swagger = 118,
            FuryCutter = 119,
            Present = 122,
            Magnitude = 126,
            HiddenPower = 135,
            RainDance = 136,
            SunnyDay = 137,
            RaiseOwnDefense = 138,
            RaiseOwnAttack = 139,
            RaiseOwnStats = 140,
            BellyDrum = 142,
            PsychUp = 143,
            MirrorCoat = 144,
            Teleport = 153,
            BeatUp = 154,
            SpitUp = 161,
            Swallow = 162,
            Flatter = 166,
            Memento = 168,
            SmellingSalts = 171,
            NaturePower = 173,
            RolePlay = 178,
            Assist = 180,
            Superpower = 182,
            Revenge = 185,
            Endeavor = 189,
            SkillSwap = 191,
            RecoilThird = 198,
            Overheat = 204,
            SkyUppercut = 207,
            Camouflage = 213,
            Roost = 214,
            HammerArm = 218,
            GyroBall = 219,
            HealingWish = 220,
            NaturalGift = 222,
            MetalBurst = 227,
            CloseCombat = 229,
            Payback = 230,
            Assurance = 231,
            Fling = 233,
            TrumpCard = 235,
            PowerTrick = 238,
            MeFirst = 241,
            Copycat = 242,
            GuardSwap = 244,
            HeartSwap = 250,
            FlareBlitz = 253,
            VoltTackle = 262,
            RecoilHalf = 269,
            SeedFlare = 271,
            ChargeBeam = 276,
        }

        private static readonly Effect[] EffectOf = JsonConvert.DeserializeObject<Effect[]>(File.ReadAllText(".\\Data\\HGSS\\move-effects.json"))!;

        private static readonly HashSet<Effect> Weakening =
        [
            Effect.Hit, Effect.NeverMisses, Effect.Flinch, Effect.HighCritical, Effect.VitalThrow, Effect.Priority,
            Effect.LowerAttack, Effect.LowerDefense, Effect.LowerSpeed, Effect.LowerSpAttack, Effect.LowerSpDefense, Effect.LowerAccuracy,
            Effect.RaiseOwnDefense, Effect.RaiseOwnAttack, Effect.RaiseOwnStats, Effect.Superpower, Effect.Overheat,
            Effect.SkyUppercut, Effect.HammerArm, Effect.CloseCombat, Effect.SeedFlare, Effect.ChargeBeam,
        ];

        private static readonly HashSet<Effect> EndingTheBattle =
            [Effect.ForceSwitch, Effect.PerishSong, Effect.Teleport, Effect.Memento, Effect.HealingWish];

        private static readonly HashSet<Effect> FaintingItself =
        [
            Effect.Explosion, Effect.RecoilQuarter, Effect.RecoilThird, Effect.FlareBlitz, Effect.VoltTackle, Effect.RecoilHalf,
            Effect.JumpKick, Effect.Thrash,
        ];

        private static readonly HashSet<Effect> SpoilingTheRoll =
        [
            Effect.Conversion, Effect.Transform, Effect.Substitute, Effect.Encore, Effect.PainSplit, Effect.Conversion2, Effect.Swagger,
            Effect.RainDance, Effect.SunnyDay, Effect.BellyDrum, Effect.PsychUp, Effect.SpitUp, Effect.Swallow, Effect.Flatter,
            Effect.RolePlay, Effect.Superpower, Effect.SkillSwap, Effect.Camouflage, Effect.Roost, Effect.CloseCombat,
            Effect.PowerTrick, Effect.GuardSwap, Effect.HeartSwap,
        ];

        private static readonly HashSet<Effect> WithoutARoll =
        [
            Effect.Bide, Effect.OneHitKo, Effect.Psywave, Effect.Counter, Effect.TripleKick, Effect.Rollout, Effect.FuryCutter,
            Effect.Present, Effect.Magnitude, Effect.HiddenPower, Effect.MirrorCoat, Effect.BeatUp, Effect.SpitUp, Effect.SmellingSalts,
            Effect.Revenge, Effect.Endeavor, Effect.GyroBall, Effect.NaturalGift, Effect.MetalBurst, Effect.Payback, Effect.Assurance,
            Effect.Fling, Effect.TrumpCard,
            Effect.MirrorMove, Effect.Metronome, Effect.SleepTalk, Effect.NaturePower, Effect.Assist, Effect.MeFirst, Effect.Copycat,
        ];

        public static bool CanWeakenWith(int moveId) => moveId != 0 && Weakening.Contains(EffectOf[moveId]);

        public static bool IsFalseSwipe(int moveId) => EffectOf[moveId] == Effect.FalseSwipe;

        public static bool EndsTheBattle(int moveId) => EndingTheBattle.Contains(EffectOf[moveId]);

        public static bool PutsToSleep(int moveId) => EffectOf[moveId] == Effect.Sleep;

        public static bool Paralyzes(int moveId) => EffectOf[moveId] == Effect.Paralyze;

        public static bool HasNoRoll(int moveId) => WithoutARoll.Contains(EffectOf[moveId]);

        public static bool HalvesHp(int moveId) => EffectOf[moveId] == Effect.SuperFang;

        public static bool CanFaintItself(BattlePokemon wild)
        {
            var effects = UsableEffects(wild);
            return effects.Count == 0
                || effects.Exists(FaintingItself.Contains)
                || (effects.Contains(Effect.Curse) && HasType(wild, GhostType));
        }

        public static bool CanSpoilTheRoll(BattlePokemon wild) => UsableEffects(wild).Exists(SpoilingTheRoll.Contains);

        public static bool StatusCanLand(int moveId, BattlePokemon target, uint? weather)
        {
            var ability = (Ability)target.Ability;
            if (ability == Ability.LeafGuard && weather is { } read && (read & Sun) != 0)
            {
                return false;
            }
            if (PutsToSleep(moveId))
            {
                bool isSound = (MoveId)moveId is MoveId.Sing or MoveId.GrassWhistle;
                return ability is not (Ability.Insomnia or Ability.VitalSpirit) && !(isSound && ability == Ability.Soundproof);
            }
            bool isBlocked = (MoveId)moveId == MoveId.ThunderWave
                && (HasType(target, GroundType) || ability is Ability.VoltAbsorb or Ability.MotorDrive);
            return ability != Ability.Limber && !isBlocked;
        }

        private static bool HasType(BattlePokemon pokemon, byte type) => pokemon.Type1 == type || pokemon.Type2 == type;

        private static List<Effect> UsableEffects(BattlePokemon pokemon) =>
            pokemon.MoveIds.Zip(pokemon.MovePP).Where(move => move.First != 0 && move.Second > 0).Select(move => EffectOf[move.First]).ToList();
    }
}
