using Microsoft.Extensions.Logging.Abstractions;
using PKHeX.Core;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using Move = PKHeX.Core.Move;

namespace ShinyBotHunter.Tests
{
    // The turn decision over the real damage service. Headbutt from Attack 135 on a Normal type of Defense 40 rolls up to 210.
    public class HgssCatchTurnTests : IAsyncLifetime
    {
        private const byte Normal = 0;
        private const byte Fighting = 1;
        private const byte Flying = 2;
        private const byte Ground = 4;
        private const byte Rock = 5;
        private const byte Ghost = 7;
        private const byte Steel = 8;
        private const byte Ice = 15;
        private const uint Clear = 0;
        private const uint Sandstorm = 0x04;
        private const uint Hail = 0x40;
        private const uint Asleep = 2;
        private const uint Bound = 1 << 13;
        private const uint MeanLook = 1 << 26;
        private const uint Torment = 1u << 31;
        private const ushort ChoiceBand = 220;

        private SmogonDamageService damage = null!;

        public Task InitializeAsync()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
            damage = new SmogonDamageService(new PokemonMetadataService(null!), NullLogger<SmogonDamageService>.Instance);
            return Task.CompletedTask;
        }

        public async Task DisposeAsync() => await damage.DisposeAsync();

        private static BattlePokemon Battler(Species species, byte type, ushort hp, params Move[] moves)
        {
            ushort[] ids = moves.Select(move => (ushort)move).Concat(new ushort[4]).Take(4).ToArray();
            return new BattlePokemon
            {
                Pokemon = new PokemonData { Species = (ushort)species, HP = hp, Gender = 1 },
                Species = (ushort)species,
                Ability = (byte)Ability.Pressure,
                Type1 = type,
                Type2 = type,
                Level = 50,
                HP = hp,
                MaxHP = hp,
                Attack = 135,
                Defense = 40,
                Speed = 50,
                SpAttack = 50,
                SpDefense = 40,
                StatStages = new sbyte[8],
                MoveIds = ids,
                Move1PP = 10,
                Move2PP = 10,
                Move3PP = 10,
                Move4PP = 10,
            };
        }

        private static BattlePokemon Lead(params Move[] moves) => Battler(Species.Machamp, Fighting, 300, moves);

        private static BattlePokemon Wild(ushort hp, params Move[] moves) => Battler(Species.Rattata, Normal, hp, moves);

        private static BattlePokemon WildMachamp(params Move[] moves) => Battler(Species.Machamp, Fighting, 300, moves);

        private static PokemonData Benched(Move move, ushort hp = 500) => new()
        {
            Species = (ushort)Species.Rattata,
            Gender = 1,
            Ability = (byte)Ability.Pressure,
            Level = 50,
            HP = hp,
            MaxHP = hp,
            Attack = 50,
            Defense = 40,
            Speed = 50,
            SpAttack = 50,
            SpDefense = 40,
            Move1 = (ushort)move,
            Move1PP = 10,
        };

        private HgssCatchTurn Decide(
            BattlePokemon lead, BattlePokemon wild, PokemonData[]? bench = null, uint? weather = Clear, bool canSwitch = true, params int[] refused)
        {
            PokemonBattleState battle = new() { ActivePokemon = lead, EnemyPokemon = wild, PartyPokemon = [lead.Pokemon, .. bench ?? []] };
            return HgssCatchTurn.Decide(battle, weather, refused.ToHashSet(), canSwitch, damage);
        }

        private static void AssertMove(int slot, HgssCatchTurn turn) => Assert.Equal((CatchAction.Move, slot), (turn.Action, turn.Slot));

        private static void AssertSwitch(int index, HgssCatchTurn turn) => Assert.Equal((CatchAction.Switch, index), (turn.Action, turn.Slot));

        private static void AssertThrow(HgssCatchTurn turn) => Assert.Equal(CatchAction.Throw, turn.Action);

        [Theory]
        [InlineData(Move.Teleport)]
        [InlineData(Move.Roar)]
        [InlineData(Move.Whirlwind)]
        [InlineData(Move.Memento)]
        [InlineData(Move.HealingWish)]
        [InlineData(Move.PerishSong)]
        public void AMoveThatEndsTheBattle_Parks(Move move)
        {
            foreach (bool canSwitch in new[] { true, false })
            {
                HgssCatchTurn turn = Decide(Lead(Move.FalseSwipe), Wild(300, Move.Growl, move), canSwitch: canSwitch);

                Assert.Equal((CatchAction.Park, 1), (turn.Action, turn.Slot));
            }
        }

        [Fact]
        public void AMoveThatEndsTheBattle_WithoutPP_DoesNot()
        {
            BattlePokemon wild = Wild(300, Move.Growl, Move.Teleport);
            wild.Move2PP = 0;

            AssertMove(0, Decide(Lead(Move.FalseSwipe), wild));
        }

        [Fact]
        public void AnAttackIsSafeOnlyBelowItsHP()
        {
            AssertMove(0, Decide(Lead(Move.Headbutt), Wild(211, Move.Growl)));
            AssertThrow(Decide(Lead(Move.Headbutt), Wild(210, Move.Growl)));
            AssertMove(1, Decide(Lead(Move.Tackle, Move.Headbutt), Wild(211, Move.Growl)));
            AssertMove(0, Decide(Lead(Move.Tackle, Move.Headbutt), Wild(210, Move.Growl)));
        }

        [Fact]
        public void FalseSwipeGoesBeforeAStrongerSafeAttack()
        {
            AssertMove(1, Decide(Lead(Move.Headbutt, Move.FalseSwipe), Wild(300, Move.Growl)));
        }

        [Fact]
        public void FalseSwipeIsSkippedOnAGhost()
        {
            BattlePokemon gastly = Battler(Species.Gastly, Ghost, 900, Move.Growl);

            AssertThrow(Decide(Lead(Move.FalseSwipe), gastly));
            AssertMove(1, Decide(Lead(Move.FalseSwipe, Move.FeintAttack), gastly));
        }

        [Fact]
        public void AMoveItCannotCalculateIsNotUsed()
        {
            BattlePokemon lead = Lead(Move.Headbutt);
            lead.Ability = (byte)Ability.AngerPoint;

            AssertThrow(Decide(lead, Wild(300, Move.Growl)));
            AssertThrow(Decide(Lead(Move.Magnitude), Wild(999, Move.Growl)));
        }

        [Fact]
        public void AWildThatCanFaintItself_IsNotDamaged()
        {
            BattlePokemon lead = Lead(Move.FalseSwipe, Move.Spore);
            lead.HP = 999;

            AssertMove(1, Decide(lead, Wild(300, Move.TakeDown)));
        }

        [Fact]
        public void AWildThatCanSpoilTheRoll_IsOnlyFalseSwiped()
        {
            AssertMove(1, Decide(Lead(Move.Headbutt, Move.FalseSwipe), Wild(300, Move.Swagger)));
            AssertMove(1, Decide(Lead(Move.Headbutt, Move.Spore), Wild(300, Move.Swagger)));
        }

        [Fact]
        public void AWildWithNoPPLeft_IsNotDamaged()
        {
            BattlePokemon wild = Wild(300, Move.Growl);
            wild.Move1PP = 0;

            AssertMove(1, Decide(Lead(Move.FalseSwipe, Move.Spore), wild));
        }

        [Theory]
        [InlineData(6, 80, false)]
        [InlineData(7, 80, true)]
        [InlineData(2, 7, false)]
        [InlineData(3, 7, true)]
        public void OneAndASixteenthOfItsHPIsLowEnough(ushort hp, ushort maxHp, bool goesOn)
        {
            BattlePokemon wild = Wild(maxHp, Move.Growl);
            wild.HP = hp;

            Assert.Equal(goesOn ? CatchAction.Move : CatchAction.Throw, Decide(Lead(Move.FalseSwipe), wild).Action);
        }

        [Theory]
        [InlineData(0x08, Clear, Normal, false)]
        [InlineData(0x80, Clear, Normal, false)]
        [InlineData(0x10, Clear, Normal, false)]
        [InlineData(0, Sandstorm, Normal, false)]
        [InlineData(0, Hail, Normal, false)]
        [InlineData(0, Sandstorm, Rock, true)]
        [InlineData(0, Hail, Ice, true)]
        public void AWildThatLosesHPEachTurn_IsNotDamaged(uint status, uint weather, byte type, bool isDamaged)
        {
            BattlePokemon wild = Wild(300, Move.Growl);
            wild.Status = status;
            wild.Type2 = type;

            Assert.Equal(isDamaged ? CatchAction.Move : CatchAction.Throw, Decide(Lead(Move.FalseSwipe), wild, weather: weather).Action);
        }

        [Fact]
        public void SleepGoesBeforeParalysis()
        {
            AssertMove(1, Decide(Lead(Move.ThunderWave, Move.Spore), Wild(300, Move.Growl)));
            AssertMove(0, Decide(Lead(Move.ThunderWave), Wild(300, Move.Growl)));
        }

        [Fact]
        public void AMissRepeatsTheMove()
        {
            BattlePokemon lead = Lead(Move.Spore);

            AssertMove(0, Decide(lead, Wild(300, Move.Growl)));
            lead.Move1PP--;
            AssertMove(0, Decide(lead, Wild(300, Move.Growl)));
            lead.Move1PP = 0;
            AssertThrow(Decide(lead, Wild(300, Move.Growl)));
        }

        [Theory]
        [InlineData(Move.Spore, Ability.Insomnia, Normal)]
        [InlineData(Move.Glare, Ability.Limber, Normal)]
        [InlineData(Move.ThunderWave, Ability.Pressure, Ground)]
        public void AnImmuneWildIsNotGivenTheMove(Move move, Ability ability, byte type)
        {
            BattlePokemon wild = Wild(300, Move.Growl);
            (wild.Ability, wild.Type2) = ((byte)ability, type);

            AssertThrow(Decide(Lead(move), wild, [Benched(move)]));
        }

        [Theory]
        [InlineData(Asleep)]
        [InlineData(0x40)]
        [InlineData(0x20)]
        [InlineData(0x08)]
        [InlineData(0x10)]
        public void AnyStatusStopsTheStatusStep(uint status)
        {
            BattlePokemon wild = Wild(300, Move.Growl);
            wild.Status = status;

            AssertThrow(Decide(Lead(Move.Spore), wild, [Benched(Move.ThunderWave)]));
        }

        [Fact]
        public void AWildThatWoke_IsPutBackToSleep()
        {
            BattlePokemon lead = Lead(Move.FalseSwipe, Move.Spore);
            BattlePokemon wild = Wild(300, Move.Growl);
            (wild.HP, wild.Status) = (1, Asleep);

            AssertThrow(Decide(lead, wild));
            wild.Status = 0;
            AssertMove(1, Decide(lead, wild));
        }

        [Fact]
        public void InDanger_OnlyThrows()
        {
            BattlePokemon lead = Battler(Species.Rattata, Normal, 211, Move.FalseSwipe);

            AssertMove(0, Decide(lead, WildMachamp(Move.Headbutt), [Benched(Move.FalseSwipe)]));
            lead.HP = 210;
            AssertThrow(Decide(lead, WildMachamp(Move.Headbutt), [Benched(Move.FalseSwipe)]));
        }

        [Fact]
        public void AMoveItCannotCalculate_IsDanger()
        {
            BattlePokemon wild = Wild(300, Move.Growl, Move.Magnitude);

            AssertThrow(Decide(Lead(Move.FalseSwipe), wild));
            wild.Move2PP = 0;
            AssertMove(0, Decide(Lead(Move.FalseSwipe), wild));
        }

        [Fact]
        public void WeatherNotRead_OnlyThrows()
        {
            AssertThrow(Decide(Lead(Move.FalseSwipe, Move.Spore), Wild(300, Move.Growl), weather: null));
        }

        [Fact]
        public void AFaint_SwitchesToTheSmallestShareLost()
        {
            BattlePokemon fainted = Lead(Move.FalseSwipe);
            fainted.HP = fainted.Pokemon.HP = 0;
            PokemonData mostHp = Benched(Move.Growl, 500);
            PokemonData tankiest = Benched(Move.Growl, 300);
            tankiest.Defense = 200;
            PokemonData notCalculated = Benched(Move.Growl, 900);
            (notCalculated.Species, notCalculated.Ability) = ((ushort)Species.Krabby, (byte)Ability.ShellArmor);
            BattlePokemon wild = Wild(300, Move.Headbutt);
            (wild.Ability, wild.StatStages[1]) = ((byte)Ability.Guts, -1);

            AssertSwitch(3, Decide(fainted, wild, [notCalculated, mostHp, tankiest]));
            AssertSwitch(2, Decide(fainted, wild, [notCalculated, mostHp]));
            AssertSwitch(1, Decide(fainted, wild, [notCalculated]));
            AssertSwitch(1, Decide(fainted, wild, [mostHp, mostHp]));
        }

        [Fact]
        public void SwitchesInTheOrderOfRoles()
        {
            PokemonData[] bench = [Benched(Move.ThunderWave), Benched(Move.Spore), Benched(Move.FalseSwipe), Benched(Move.Headbutt), Benched(Move.Headbutt)];

            foreach (int expected in new[] { 4, 5, 3, 2, 1 })
            {
                AssertSwitch(expected, Decide(Lead(Move.Growl), Wild(300, Move.Growl), bench));
                AssertThrow(Decide(Lead(Move.Growl), Wild(300, Move.Growl), bench, canSwitch: false));
                bench[expected - 1].HP = 0;
            }
            AssertThrow(Decide(Lead(Move.Growl), Wild(300, Move.Growl), bench));
        }

        [Theory]
        [InlineData(420, CatchAction.Throw)]
        [InlineData(421, CatchAction.Switch)]
        public void NoSwitchToOneThatCannotTakeTwoHits(ushort hp, CatchAction action)
        {
            BattlePokemon lead = Lead(Move.Growl);
            lead.HP = 999;

            Assert.Equal(action, Decide(lead, WildMachamp(Move.Headbutt), [Benched(Move.FalseSwipe, hp)]).Action);
            Assert.Equal(action, Decide(lead, WildMachamp(Move.Headbutt), [Benched(Move.Spore, hp)]).Action);
        }

        [Fact]
        public void NoSwitchForDamageWhileItSleeps()
        {
            BattlePokemon wild = Wild(300, Move.Growl);
            wild.Status = Asleep;

            AssertThrow(Decide(Lead(Move.Growl), wild, [Benched(Move.FalseSwipe)]));
            AssertMove(0, Decide(Lead(Move.FalseSwipe), wild));
        }

        [Theory]
        [InlineData(Bound, Ability.Pressure, Ability.Pressure, Normal, true)]
        [InlineData(MeanLook, Ability.Pressure, Ability.Pressure, Normal, true)]
        [InlineData(0, Ability.ShadowTag, Ability.Pressure, Normal, true)]
        [InlineData(0, Ability.ShadowTag, Ability.ShadowTag, Normal, false)]
        [InlineData(0, Ability.MagnetPull, Ability.Pressure, Steel, true)]
        [InlineData(0, Ability.MagnetPull, Ability.Pressure, Normal, false)]
        [InlineData(0, Ability.ArenaTrap, Ability.Pressure, Normal, true)]
        [InlineData(0, Ability.ArenaTrap, Ability.Pressure, Flying, false)]
        [InlineData(0, Ability.ArenaTrap, Ability.Levitate, Normal, false)]
        public void NoSwitchWhenTrapped(uint status2, Ability wildAbility, Ability ability, byte type, bool isTrapped)
        {
            BattlePokemon lead = Lead(Move.Growl);
            (lead.Status2, lead.Ability, lead.Type2) = (status2, (byte)ability, type);
            BattlePokemon wild = Wild(300, Move.Growl);
            wild.Ability = (byte)wildAbility;

            Assert.Equal(isTrapped ? CatchAction.Throw : CatchAction.Switch, Decide(lead, wild, [Benched(Move.FalseSwipe)]).Action);
        }

        [Fact]
        public void NotACandidate()
        {
            PokemonData egg = Benched(Move.FalseSwipe);
            egg.IVs = 1 << 30;
            PokemonData withoutPP = Benched(Move.FalseSwipe);
            withoutPP.Move1PP = 0;

            AssertThrow(Decide(Lead(Move.Growl), Wild(300, Move.Growl), [egg, Benched(Move.FalseSwipe, 0), withoutPP]));
        }

        [Theory]
        [InlineData(Ability.Download)]
        [InlineData(Ability.Trace)]
        [InlineData(Ability.Drizzle)]
        [InlineData(Ability.Drought)]
        public void AnAbilityThatChangesTheRollOnEntry_IsNotForDamage(Ability ability)
        {
            PokemonData attacker = Benched(Move.Headbutt);
            PokemonData falseSwipe = Benched(Move.FalseSwipe);
            PokemonData sleep = Benched(Move.Spore);
            attacker.Ability = falseSwipe.Ability = sleep.Ability = (byte)ability;

            AssertSwitch(3, Decide(Lead(Move.Growl), Wild(300, Move.Growl), [attacker, falseSwipe, sleep]));
        }

        [Theory]
        [InlineData(Ability.SandStream)]
        [InlineData(Ability.SnowWarning)]
        public void AnAbilityThatBringsHurtfulWeather_IsForNoRole_AndTheLastTankiest(Ability ability)
        {
            PokemonData[] bench = [Benched(Move.Headbutt), Benched(Move.FalseSwipe), Benched(Move.Spore)];
            Array.ForEach(bench, data => data.Ability = (byte)ability);
            BattlePokemon fainted = Lead(Move.Growl);
            fainted.HP = fainted.Pokemon.HP = 0;
            BattlePokemon notCalculated = Wild(300, Move.Magnitude);

            AssertThrow(Decide(Lead(Move.Growl), Wild(300, Move.Growl), bench));
            AssertSwitch(4, Decide(fainted, Wild(300, Move.Headbutt), [.. bench, Benched(Move.Growl, 1)]));
            AssertSwitch(4, Decide(fainted, notCalculated, [.. bench, Benched(Move.Growl)]));
            AssertSwitch(1, Decide(fainted, Wild(300, Move.Headbutt), bench));
        }

        [Fact]
        public void TheBenchHasTheGamesTypes()
        {
            BattlePokemon lead = Lead(Move.Growl);
            lead.HP = 999;
            PokemonData gastly = Benched(Move.Spore, 10);
            gastly.Species = (ushort)Species.Gastly;
            PokemonData vulpix = Benched(Move.Spore, 60);
            vulpix.Species = (ushort)Species.Vulpix;

            AssertSwitch(1, Decide(lead, Wild(300, Move.Headbutt), [gastly]));
            AssertSwitch(1, Decide(lead, Wild(300, Move.Ember), [vulpix]));
            AssertThrow(Decide(lead, Wild(300, Move.Ember), [Benched(Move.Spore, 60)]));
        }

        [Fact]
        public void ARefusedMoveIsLeftOut()
        {
            BattlePokemon lead = Lead(Move.FalseSwipe, Move.Headbutt, Move.Spore);

            AssertMove(1, Decide(lead, Wild(300, Move.Growl), refused: 0));
            AssertMove(2, Decide(lead, Wild(300, Move.Growl), refused: [0, 1]));
            AssertThrow(Decide(lead, Wild(300, Move.Growl), refused: [0, 1, 2]));
        }

        [Fact]
        public void ADisabledMoveIsLeftOut()
        {
            BattlePokemon lead = Lead(Move.FalseSwipe, Move.Headbutt);
            lead.DisabledMove = (ushort)Move.FalseSwipe;

            AssertMove(1, Decide(lead, Wild(300, Move.Growl)));
        }

        [Fact]
        public void ATauntedLeadUsesNoStatusMove()
        {
            BattlePokemon lead = Lead(Move.Spore, Move.Headbutt);
            lead.TauntTurns = 2;

            AssertMove(1, Decide(lead, Wild(300, Move.Growl)));
            AssertThrow(Decide(lead, Wild(210, Move.Growl)));
        }

        [Fact]
        public void AnEncoredLeadHasOnlyThatMove()
        {
            BattlePokemon lead = Lead(Move.FalseSwipe, Move.Spore);
            lead.EncoredMove = (ushort)Move.Spore;

            AssertMove(1, Decide(lead, Wild(300, Move.Growl)));
            lead.EncoredMove = (ushort)Move.Headbutt;
            AssertThrow(Decide(lead, Wild(300, Move.Growl)));
        }

        [Fact]
        public void AChoiceLockedLeadWithNoPP_DoesNotMove()
        {
            BattlePokemon lead = Lead(Move.FalseSwipe, Move.Spore);
            (lead.HeldItem, lead.MoveNoChoice) = (ChoiceBand, (ushort)Move.FalseSwipe);

            AssertMove(0, Decide(lead, Wild(300, Move.Growl)));
            lead.Move1PP = 0;
            AssertThrow(Decide(lead, Wild(300, Move.Growl)));
            lead.HeldItem = 0;
            AssertMove(1, Decide(lead, Wild(300, Move.Growl)));
        }

        [Fact]
        public void ATormentedLeadWithOneMove_DoesNotMove()
        {
            BattlePokemon lead = Lead(Move.FalseSwipe, Move.Spore);
            lead.Status2 = Torment;

            AssertMove(0, Decide(lead, Wild(300, Move.Growl)));
            AssertMove(1, Decide(lead, Wild(300, Move.Growl), refused: 0));
            lead.Move2PP = 0;
            AssertThrow(Decide(lead, Wild(300, Move.Growl)));
        }
    }
}
