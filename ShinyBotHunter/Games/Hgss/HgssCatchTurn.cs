using PKHeX.Core;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using MoveId = PKHeX.Core.Move;

namespace ShinyBotHunter.Games.Hgss
{
    public enum CatchAction { Park, Throw, Move, Switch }

    public record HgssCatchTurn(CatchAction Action, int Slot, string Why)
    {
        private const int NoSlot = -1;
        private const byte FlyingType = 2;
        private const byte GroundType = 4;
        private const byte RockType = 5;
        private const byte SteelType = 8;
        private const byte UnknownType = 9;
        private const byte IceType = 15;
        private const uint Asleep = 0x07;
        private const uint PoisonedOrBurned = 0x98;
        private const uint Sandstorm = 0x0C;
        private const uint Hail = 0xC0;
        private const uint BoundOrMeanLook = 7 << 13 | 1 << 26;
        private const uint Torment = 1u << 31;

        private static readonly IReadOnlySet<int> NoneRefused = new HashSet<int>();

        // On entry these change the roll worked out on the bench; two of them could switch in turn without end.
        private static readonly Ability[] ChangingTheRoll = [Ability.Download, Ability.Trace, Ability.Drizzle, Ability.Drought];

        private static readonly Ability[] BringingHurtfulWeather = [Ability.SandStream, Ability.SnowWarning];

        public static HgssCatchTurn Decide(
            PokemonBattleState battle, uint? weather, IReadOnlySet<int> refusedMoves, bool canSwitch, SmogonDamageService damage)
        {
            BattlePokemon active = battle.ActivePokemon;
            BattlePokemon wild = battle.EnemyPokemon;

            if (FirstSlot(SlotsWithPP(wild), slot => MoveEffects.EndsTheBattle(wild.MoveIds[slot])) is { } ending)
            {
                return new(CatchAction.Park, ending, "the wild Pokémon can end the battle");
            }

            var bench = battle.PartyPokemon
                .Select((data, index) => (Index: index, Data: data))
                .Where(entry => entry.Data.HP > 0 && !entry.Data.IsEgg && entry.Data != active.Pokemon)
                .Select(entry => (entry.Index, Pokemon: OnTheBench(entry.Data)))
                .ToList();
            if (active.HP == 0)
            {
                int tankiest = bench.MinBy(entry => (
                    BringingHurtfulWeather.Contains((Ability)entry.Pokemon.Ability),
                    (double?)StrongestHit(wild, entry.Pokemon, weather, damage) / entry.Pokemon.HP ?? double.PositiveInfinity)).Index;
                return new(CatchAction.Switch, tankiest, "the active Pokémon fainted; this one loses the smallest share of its HP");
            }

            int? hit = StrongestHit(wild, active, weather, damage);
            if (hit is null)
            {
                return new(CatchAction.Throw, NoSlot, "in danger: the weather or one of the wild Pokémon's moves cannot be calculated");
            }
            if (hit >= active.HP)
            {
                return new(CatchAction.Throw, NoSlot, $"in danger: a hit of up to {hit} at {active.HP} HP");
            }

            int[] usable = UsableSlots(active, refusedMoves);
            var replacements = bench.Where(entry =>
                canSwitch && !IsTrapped(active, wild)
                && !BringingHurtfulWeather.Contains((Ability)entry.Pokemon.Ability)
                && 2 * StrongestHit(wild, entry.Pokemon, weather, damage) < entry.Pokemon.HP);

            if (IsWorthDamaging(wild, weather))
            {
                if ((FalseSwipe(active, usable) ?? SafeAttack(active, usable)) is { } attack)
                {
                    return new(CatchAction.Move, attack, $"a safe attack at {wild.HP} HP");
                }
                var attackers = replacements.Where(entry => !ChangingTheRoll.Contains((Ability)entry.Pokemon.Ability));
                if ((wild.Status & Asleep) == 0 && (FirstWith(attackers, SafeAttack) ?? FirstWith(attackers, FalseSwipe)) is { } attacker)
                {
                    return new(CatchAction.Switch, attacker, $"it has a safe attack at {wild.HP} HP");
                }
            }
            if (wild.Status == 0)
            {
                if ((Sleep(active, usable) ?? Paralysis(active, usable)) is { } status)
                {
                    return new(CatchAction.Move, status, "the wild Pokémon has no status");
                }
                if ((FirstWith(replacements, Sleep) ?? FirstWith(replacements, Paralysis)) is { } statusUser)
                {
                    return new(CatchAction.Switch, statusUser, "it has a status move");
                }
            }
            return new(CatchAction.Throw, NoSlot, "nothing is left to do first");

            int? FalseSwipe(BattlePokemon ours, int[] slots) => FirstSlot(slots, slot =>
                MoveEffects.IsFalseSwipe(ours.MoveIds[slot]) && damage.HighestCriticalRoll(ours, wild, ours.MoveIds[slot], weather) != 0);

            int? SafeAttack(BattlePokemon ours, int[] slots) => MoveEffects.CanSpoilTheRoll(wild) ? null : slots
                .Where(slot => MoveEffects.CanWeakenWith(ours.MoveIds[slot]))
                .Select(slot => (Slot: (int?)slot, Roll: damage.HighestCriticalRoll(ours, wild, ours.MoveIds[slot], weather)))
                .Where(attack => attack.Roll > 0 && attack.Roll < wild.HP)
                .OrderByDescending(attack => attack.Roll)
                .Select(attack => attack.Slot)
                .FirstOrDefault();

            int? Sleep(BattlePokemon ours, int[] slots) => FirstSlot(slots, slot =>
                MoveEffects.PutsToSleep(ours.MoveIds[slot]) && MoveEffects.StatusCanLand(ours.MoveIds[slot], wild, weather));

            int? Paralysis(BattlePokemon ours, int[] slots) => FirstSlot(slots, slot =>
                MoveEffects.Paralyzes(ours.MoveIds[slot]) && MoveEffects.StatusCanLand(ours.MoveIds[slot], wild, weather));
        }

        private static int? FirstSlot(int[] slots, Func<int, bool> fits) => slots.Where(fits).Cast<int?>().FirstOrDefault();

        private static int? FirstWith(IEnumerable<(int Index, BattlePokemon Pokemon)> bench, Func<BattlePokemon, int[], int?> role) =>
            bench.Where(entry => role(entry.Pokemon, UsableSlots(entry.Pokemon, NoneRefused)) is not null)
                .Select(entry => (int?)entry.Index).FirstOrDefault();

        private static int[] SlotsWithPP(BattlePokemon pokemon) =>
            Enumerable.Range(0, 4).Where(slot => pokemon.MoveIds[slot] != 0 && pokemon.MovePP[slot] > 0).ToArray();

        // FIGHT attacks by itself while encored, and with Struggle when no slot is left, so those slots must not count.
        private static int[] UsableSlots(BattlePokemon ours, IReadOnlySet<int> refusedMoves)
        {
            bool isChoiceLocked = ours.MoveNoChoice != 0
                && SmogonDamageService.ItemNames[ours.HeldItem] is "Choice Band" or "Choice Scarf" or "Choice Specs";
            int[] slots = SlotsWithPP(ours).Where(slot =>
            {
                ushort move = ours.MoveIds[slot];
                return move != ours.DisabledMove
                    && (ours.EncoredMove == 0 || move == ours.EncoredMove)
                    && (!isChoiceLocked || move == ours.MoveNoChoice)
                    && (ours.TauntTurns == 0 || MoveEffects.IsFalseSwipe(move) || MoveEffects.CanWeakenWith(move));
            }).ToArray();
            bool mayStruggle = (ours.Status2 & Torment) != 0 && slots.Length < 2;
            return mayStruggle ? [] : slots.Where(slot => !refusedMoves.Contains(slot)).ToArray();
        }

        private static int? StrongestHit(BattlePokemon wild, BattlePokemon ours, uint? weather, SmogonDamageService damage)
        {
            int[] moves = SlotsWithPP(wild).Select(slot => (int)wild.MoveIds[slot]).DefaultIfEmpty((int)MoveId.Struggle).ToArray();
            int?[] rolls = moves.Select(move => damage.HighestCriticalRoll(wild, ours, move, weather)).ToArray();
            return rolls.Contains(null) ? null : rolls.Max();
        }

        private static bool IsWorthDamaging(BattlePokemon wild, uint? weather)
        {
            bool losesHpByItself = (wild.Status & PoisonedOrBurned) != 0
                || ((weather & Sandstorm) != 0 && !HasType(wild, RockType) && !HasType(wild, GroundType) && !HasType(wild, SteelType))
                || ((weather & Hail) != 0 && !HasType(wild, IceType));
            int leftoversHeal = Math.Max(1, wild.MaxHP / 16);
            return !losesHpByItself && wild.HP > 1 + leftoversHeal && !MoveEffects.CanFaintItself(wild);
        }

        private static bool IsTrapped(BattlePokemon ours, BattlePokemon wild) =>
            (ours.Status2 & BoundOrMeanLook) != 0
            || (Ability)wild.Ability switch
            {
                Ability.ShadowTag => (Ability)ours.Ability != Ability.ShadowTag,
                Ability.MagnetPull => HasType(ours, SteelType),
                Ability.ArenaTrap => !HasType(ours, FlyingType) && (Ability)ours.Ability != Ability.Levitate,
                _ => false
            };

        private static bool HasType(BattlePokemon pokemon, byte type) => pokemon.Type1 == type || pokemon.Type2 == type;

        private static BattlePokemon OnTheBench(PokemonData data)
        {
            PersonalInfo4 species = PersonalTable.HGSS.GetFormEntry(data.Species, (byte)data.FormIndex);
            return new BattlePokemon
            {
                Pokemon = data,
                Species = data.Species,
                Level = data.Level,
                HP = data.HP,
                MaxHP = data.MaxHP,
                Attack = data.Attack,
                Defense = data.Defense,
                Speed = data.Speed,
                SpAttack = data.SpAttack,
                SpDefense = data.SpDefense,
                MoveIds = [data.Move1, data.Move2, data.Move3, data.Move4],
                Move1PP = data.Move1PP,
                Move2PP = data.Move2PP,
                Move3PP = data.Move3PP,
                Move4PP = data.Move4PP,
                Status = data.Status,
                Ability = data.Ability,
                HeldItem = data.HeldItem,
                StatStages = new sbyte[8],
                Type1 = GameType(species.Type1),
                Type2 = GameType(species.Type2),
            };
        }

        private static byte GameType(byte pkhexType) => (byte)(pkhexType < UnknownType ? pkhexType : pkhexType + 1);
    }
}
