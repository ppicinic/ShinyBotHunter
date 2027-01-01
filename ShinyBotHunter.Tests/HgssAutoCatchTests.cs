using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using static ShinyBotHunter.Games.Hgss.HgssSession;
using Ability = PKHeX.Core.Ability;
using Move = PKHeX.Core.Move;
using Species = PKHeX.Core.Species;

namespace ShinyBotHunter.Tests
{
    public class HgssAutoCatchTests : IAsyncLifetime
    {
        private const ushort Master = 1, Great = 3, Poke = 4, Dive = 7, Premier = 12, Quick = 15, Lure = 494, Friend = 497, Moon = 498;

        private const string BagTouch = "W.10;S.40.175.5";
        private const string PokeBalls = "S.190.57.5";
        private const string LastUsed = "S.105.172.5";
        private const string NextPage = "S.58.172.5";
        private const string Slot0 = "S.65.35.5";
        private const string Slot1 = "S.190.35.5";
        private const string Slot3 = "S.190.82.5";
        private const string Use = "S.100.170.5";
        private const string Back = "S.238.172.5";
        private const string PressA = "H.A.4";
        private const string No = "S.128.142.5";
        private const string MoveOne = "W.10;S.MoveOne";
        private const string MoveTwo = "W.10;S.MoveTwo";
        private const string BackToMenu = "S.128.175.5";
        private const string PokemonButton = "W.10;S.215.175.5";
        private const string UseNext = "W.120;S.128.75.5";
        private const string Place2 = "S.64.70.5";
        private const string Shift = "S.128.105.5";

        private static readonly ushort[] GreatInSlot3 = [Poke, Premier, Friend, Great];
        private static readonly ushort[] GreatOnPage2 = [Poke, Premier, Friend, Lure, Dive, Moon, Great];

        private SmogonDamageService damage = null!;

        public Task InitializeAsync()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
            damage = new SmogonDamageService(new PokemonMetadataService(null!), NullLogger<SmogonDamageService>.Instance);
            return Task.CompletedTask;
        }

        public async Task DisposeAsync() => await damage.DisposeAsync();

        private sealed record Step(CatchScreenRead Screen, GameSnapshot Game, string? HeldUntil = null, string? Unread = null);

        // A step with a touch holds until that touch arrives; any other is read once. The first dropped touches are ignored.
        private sealed class ScriptedGame(Step[] steps, int dropped = 0) : IGameStateReader
        {
            private int index;
            private int toDrop = dropped;

            public List<string> Touches { get; } = [];

            public bool Finished => index == steps.Length - 1;

            public Task<CatchScreenRead> ReadScreenAsync()
            {
                Step current = steps[index];
                if (current.Unread is null) return Task.FromResult(current.Screen);
                if (!Finished) index++;
                return Task.FromException<CatchScreenRead>(new InvalidOperationException(current.Unread));
            }

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                GameSnapshot current = steps[index].Game;
                if (steps[index].HeldUntil is null && !Finished) index++;
                return Task.FromResult(current);
            }

            public void Touch(string macro)
            {
                Touches.Add(macro);
                if (toDrop > 0) toDrop--;
                else if (steps[index].HeldUntil == macro) index++;
            }
        }

        private static GameSnapshot Game(GameScreen screen, BattleOutcome? outcome = null) => new(screen, outcome, null, null, null);

        private static Step Menu(string? heldUntil = null) => new(new(1, 5, null, null, null, null), Game(GameScreen.BattleMenu), heldUntil);

        private static Step Turn(byte? menuState) => new(new(menuState, 5, null, null, null, null), Game(GameScreen.BattleTurn));

        private static Step Thrown(int? catchState = null, string? heldUntil = null) =>
            new(new(14, 22, 11, catchState, null, null), Game(GameScreen.BattleScript), heldUntil);

        private static Step Outside(GameScreen screen, BattleOutcome? outcome = null) => new(default, Game(screen, outcome));

        private static readonly Step BagUnread = new(default, default, Unread: "The battle bag's state did not read");
        private static readonly Step BattleOver = Outside(GameScreen.BattleOver, BattleOutcome.Caught);
        private static readonly Step Field = Outside(GameScreen.FieldFree);

        private static Step Bag(ushort[] balls, byte state, string heldUntil, byte scroll = 0, byte slot = 0, ushort lastUsed = 0) =>
            new(new(8, 5, null, null, new(state, (byte)(state - 1), 2, slot, scroll, 2, lastUsed, [.. balls.Select(b => (b, (ushort)5))]), null),
                Game(GameScreen.BattleTurn), heldUntil);

        private static readonly Step[] BrokeFree = [Thrown(1), Thrown(2), Thrown(31), Thrown(32), Menu()];

        private static readonly PokemonBattleState Battle = new()
        {
            EnemyPokemon = new() { Species = 123, Level = 20, HP = 30, MaxHP = 60, Pokemon = new PokemonData { Gender = 0 } },
            ActivePokemon = new() { Species = 157, Level = 20, HP = 60, MaxHP = 60, Pokemon = new PokemonData { Gender = 0 } },
        };

        private async Task<HgssCatchEnd?> ThrowAsync(ScriptedGame game, CatchThrow throwWith, TimeSpan? confirm = null, TimeSpan? stale = null,
            int? terrain = 2, RecordingLogger<HgssAutoCatch>? logger = null)
        {
            FakeBot bot = new(Task.CompletedTask) { Pressed = game.Touch, State = game };
            HgssAutoCatch autoCatch = new(damage, logger ?? new RecordingLogger<HgssAutoCatch>())
            {
                ReadScreen = (_, _) => game.ReadScreenAsync(),
                ReadConditions = (_, _, _) => Task.FromResult(new CatchConditions(terrain, 1, false, false, 0)),
                Confirm = confirm ?? TimeSpan.FromSeconds(2),
                Stale = stale ?? TimeSpan.FromSeconds(20),
            };
            return await autoCatch.ThrowAsync(bot, Battle, throwWith, turns: 5, throwNumber: 2, CancellationToken.None);
        }

        private static ScriptedGame Contest(params Step[] afterTheThrow) => new([Menu(BagTouch), .. afterTheThrow]);

        [Fact]
        public async Task BagThrow_FullPath()
        {
            ScriptedGame game = new(
            [
                Menu(BagTouch), Turn(8), Bag(GreatInSlot3, 1, PokeBalls, lastUsed: Poke), Bag(GreatInSlot3, 2, Slot3), Bag(GreatInSlot3, 3, Use, slot: 3),
                Turn(8), .. BrokeFree,
            ]);

            Assert.Null(await ThrowAsync(game, CatchThrow.Bag));
            Assert.Equal([BagTouch, PokeBalls, Slot3, Use], game.Touches);
        }

        [Fact]
        public async Task BagThrow_LastUsedButton()
        {
            ScriptedGame game = new(
                [Menu(BagTouch), Bag(GreatOnPage2, 1, LastUsed, lastUsed: Great), Bag(GreatOnPage2, 3, Use, scroll: 1, lastUsed: Great), .. BrokeFree]);

            Assert.Null(await ThrowAsync(game, CatchThrow.Bag));
            Assert.Equal([BagTouch, LastUsed, Use], game.Touches);
        }

        [Fact]
        public async Task BagThrow_SecondPage()
        {
            ScriptedGame game = new(
            [
                Menu(BagTouch), Bag(GreatOnPage2, 1, PokeBalls), Bag(GreatOnPage2, 2, NextPage), Bag(GreatOnPage2, 2, Slot0, scroll: 1),
                Bag(GreatOnPage2, 3, Use, scroll: 1), .. BrokeFree,
            ]);

            Assert.Null(await ThrowAsync(game, CatchThrow.Bag));
            Assert.Equal([BagTouch, PokeBalls, NextPage, Slot0, Use], game.Touches);
        }

        [Fact]
        public async Task BagThrow_OpensOnTheSecondPage_WrapsBack()
        {
            ushort[] balls = [.. GreatInSlot3, Lure, Dive, Moon];
            ScriptedGame game = new(
            [
                Menu(BagTouch), Bag(balls, 1, PokeBalls, scroll: 1), Bag(balls, 2, NextPage, scroll: 1), Bag(balls, 2, Slot3),
                Bag(balls, 3, Use, slot: 3), .. BrokeFree,
            ]);

            Assert.Null(await ThrowAsync(game, CatchThrow.Bag));
            Assert.Equal([BagTouch, PokeBalls, NextPage, Slot3, Use], game.Touches);
        }

        [Fact]
        public async Task BagThrow_AnotherItemShown_BacksOutAndParks()
        {
            ScriptedGame game = new(
            [
                Menu(BagTouch), Bag(GreatInSlot3, 1, LastUsed, lastUsed: Great), Bag(GreatInSlot3, 3, Back, slot: 1), Bag(GreatInSlot3, 2, Back),
                Bag(GreatInSlot3, 1, Back), Turn(8), Turn(2), Menu(),
            ]);

            Assert.Equal(new HgssCatchEnd(CatchEndKind.Parked, "the bag showed Premier Ball, not the chosen Great Ball"), await ThrowAsync(game, CatchThrow.Bag));
            Assert.Equal([BagTouch, LastUsed, Back, Back, Back], game.Touches);
        }

        [Fact]
        public async Task BagThrow_OnlyAMasterBall_BacksOutAndParks()
        {
            ScriptedGame game = new([Menu(BagTouch), Bag([Master], 1, Back), Turn(8), Menu()]);

            Assert.Equal(new HgssCatchEnd(CatchEndKind.Parked, "no ball is left to throw"), await ThrowAsync(game, CatchThrow.Bag));
            Assert.Equal([BagTouch, Back], game.Touches);
        }

        [Fact]
        public async Task ContestThrow_OneTouch()
        {
            ScriptedGame game = Contest(BrokeFree);

            Assert.Null(await ThrowAsync(game, CatchThrow.Contest));
            Assert.Equal([BagTouch], game.Touches);
        }

        private static ScriptedGame CaughtInTheBag(params Step[] afterUse) => new(
            [Menu(BagTouch), Bag(GreatInSlot3, 1, LastUsed, lastUsed: Great), Bag(GreatInSlot3, 3, Use, slot: 3), Thrown(1), Thrown(10), .. afterUse]);

        [Fact]
        public async Task Caught_NewSpecies()
        {
            ScriptedGame game = CaughtInTheBag(Thrown(13, PressA), Thrown(14), Thrown(17), Thrown(19, No), Thrown(22), Thrown(33), BattleOver, Field);

            Assert.Equal(new HgssCatchEnd(CatchEndKind.Caught, ""), await ThrowAsync(game, CatchThrow.Bag));
            Assert.Equal([BagTouch, LastUsed, Use, PressA, No], game.Touches);
            Assert.True(game.Finished);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Caught_AlreadyInThePokedex_WithAndWithoutState25(bool partyFull)
        {
            Step[] sentToThePc = partyFull ? [Thrown(25)] : [];
            ScriptedGame game = CaughtInTheBag([Thrown(16), Thrown(17), Thrown(19, No), Thrown(22), .. sentToThePc, Thrown(33), BattleOver, Field]);

            Assert.Equal(CatchEndKind.Caught, (await ThrowAsync(game, CatchThrow.Bag))!.End);
            Assert.Equal([BagTouch, LastUsed, Use, No], game.Touches);
            Assert.True(game.Finished);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ContestCatch_HasNoNicknameQuestion(bool newSpecies)
        {
            Step[] states = newSpecies ? [Thrown(13, PressA), Thrown(23)] : [Thrown(22)];
            ScriptedGame game = Contest([Thrown(10), .. states, BattleOver, Outside(GameScreen.Transitioning), Outside(GameScreen.OtherApp)]);

            Assert.Equal(CatchEndKind.Caught, (await ThrowAsync(game, CatchThrow.Contest))!.End);
            Assert.Equal(newSpecies ? [BagTouch, PressA] : [BagTouch], game.Touches);
            Assert.True(game.Finished);
        }

        [Fact]
        public async Task Caught_SeenOnlyByTheOutcome()
        {
            ScriptedGame game = Contest(Thrown(1), Thrown(), BattleOver, Outside(GameScreen.OtherApp));

            Assert.Equal(CatchEndKind.Caught, (await ThrowAsync(game, CatchThrow.Contest))!.End);
        }

        [Theory]
        [InlineData(GameScreen.BattleOver, BattleOutcome.Fled)]
        [InlineData(GameScreen.FieldTask, null)]
        public async Task TheBattleEndsWithNoCatch_AnswersNull(GameScreen screen, BattleOutcome? outcome)
        {
            ScriptedGame game = Contest(Thrown(1), Outside(screen, outcome));

            Assert.Null(await ThrowAsync(game, CatchThrow.Contest));
            Assert.Equal([BagTouch], game.Touches);
        }

        [Fact]
        public async Task AnUnreadScreenIsNotAnEnd()
        {
            Step unread = Outside(GameScreen.Transitioning);
            ScriptedGame game = new(
            [
                Menu(BagTouch), unread, Bag(GreatInSlot3, 1, LastUsed, lastUsed: Great), Bag(GreatInSlot3, 3, Use, slot: 3), unread, Thrown(1), unread,
                Outside(GameScreen.BattleOver), Thrown(13, PressA), unread, Thrown(13, PressA), Thrown(14), unread, Thrown(19, No), unread, Field,
            ]);

            Assert.Equal(CatchEndKind.Caught, (await ThrowAsync(game, CatchThrow.Bag, confirm: TimeSpan.Zero))!.End);
            Assert.Equal([BagTouch, LastUsed, Use, PressA, PressA, No], game.Touches);
        }

        [Fact]
        public async Task ADroppedTouchIsSentAgain()
        {
            ScriptedGame game = new([Menu(BagTouch), .. BrokeFree], dropped: 1);

            Assert.Null(await ThrowAsync(game, CatchThrow.Contest, confirm: TimeSpan.Zero));
            Assert.Equal([BagTouch, BagTouch], game.Touches);
        }

        [Fact]
        public async Task ATouchThatMovedTheScreenIsNotSentAgain()
        {
            ScriptedGame game = new([Menu(BagTouch), Turn(8), Turn(8), Bag([Master], 1, Back), Menu()]);

            await ThrowAsync(game, CatchThrow.Bag, confirm: TimeSpan.Zero);

            Assert.Equal([BagTouch, Back], game.Touches);
        }

        [Fact]
        public async Task ATouchWhoseFirstReadsFailIsSentOnce()
        {
            ScriptedGame game = new([Menu(BagTouch), BagUnread, BagUnread, Bag([Master], 1, Back), BagUnread, BagUnread, Menu()]);

            Assert.Equal(CatchEndKind.Parked, (await ThrowAsync(game, CatchThrow.Bag, confirm: TimeSpan.Zero))!.End);
            Assert.Equal([BagTouch, Back], game.Touches);
        }

        [Fact]
        public async Task ABagThatNeverReads_ThrowsWithWhatItSaw()
        {
            ScriptedGame game = new([Menu(BagTouch), BagUnread]);

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => ThrowAsync(game, CatchThrow.Bag, confirm: TimeSpan.Zero));

            Assert.Equal("the bag to open (last seen: The battle bag's state did not read)", e.WaitingFor);
            Assert.Equal([BagTouch], game.Touches);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(5)]
        public async Task ALostAAtThePokedexPageIsSentAgain(int lost)
        {
            ScriptedGame game = new([Thrown(13, PressA), Thrown(23), Outside(GameScreen.OtherApp)], dropped: lost + 1);

            Assert.Equal(CatchEndKind.Caught, (await ThrowAsync(game, CatchThrow.Contest, confirm: TimeSpan.Zero))!.End);
            Assert.Equal([BagTouch, .. Enumerable.Repeat(PressA, lost + 1)], game.Touches);
        }

        [Fact]
        public async Task ATouchThatNeverLands_ThrowsWithWhatItSaw()
        {
            ScriptedGame game = new([Menu(BagTouch)], dropped: int.MaxValue);

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(() => ThrowAsync(game, CatchThrow.Bag, confirm: TimeSpan.Zero));

            Assert.Contains("the bag to open", e.WaitingFor);
            Assert.Contains("MenuState = 1", e.WaitingFor);
            Assert.Equal([BagTouch, BagTouch, BagTouch], game.Touches);
        }

        [Fact]
        public async Task AThrowThatNeverEnds_ThrowsWithWhatItSaw()
        {
            ScriptedGame game = Contest(Thrown(5));

            GameStateTimeoutException e = await Assert.ThrowsAsync<GameStateTimeoutException>(
                () => ThrowAsync(game, CatchThrow.Contest, stale: TimeSpan.FromMilliseconds(100)));

            Assert.Contains("CatchState = 5", e.WaitingFor);
        }

        [Fact]
        public async Task OneLogLineAThrow()
        {
            RecordingLogger<HgssAutoCatch> logger = new();

            await ThrowAsync(Contest(BrokeFree), CatchThrow.Contest, terrain: null, logger: logger);

            Assert.Equal(["[AutoCatch] Throw 2: Sport Ball, catch value 44, did not read: terrain; not caught"], logger.Entries.Select(e => e.Message));
        }

        private static readonly Step MoveUsed = Turn(14);
        private static readonly Step Fled = Outside(GameScreen.BattleOver, BattleOutcome.Fled);
        private static readonly Step FaintQuestion = new(new(14, 22, 231, null, null, null), Game(GameScreen.BattleScript));

        private static Step MoveList(string? heldUntil = null) => new(new(4, 5, null, null, null, null), Game(GameScreen.BattleMoveList), heldUntil);

        private static Step PartyList(byte state, string? heldUntil, byte slot = 0) =>
            new(new(14, 22, 231, null, null, new(state, slot, [2, 1, 0, 3, 4, 5])), Game(GameScreen.BattleScript), heldUntil);

        private static PokemonData InParty(Move move, uint pid, ushort hp = 500) => new()
        {
            Species = (ushort)Species.Rattata, PID = pid, Gender = 1, Ability = (byte)Ability.Pressure, Level = 50, HP = hp, MaxHP = 500,
            Attack = 50, Defense = 40, Speed = 50, SpAttack = 50, SpDefense = 40, Move1 = (ushort)move, Move1PP = 10,
        };

        private static BattlePokemon Battler(PokemonData data, params Move[] moves) => new()
        {
            Pokemon = data, Species = data.Species, PID = data.PID, Ability = data.Ability, Level = 50, HP = data.HP, MaxHP = 500,
            Attack = 50, Defense = 40, Speed = 50, SpAttack = 50, SpDefense = 40, StatStages = new sbyte[8],
            MoveIds = [.. moves.Select(move => (ushort)move).Concat(new ushort[4]).Take(4)], Move1PP = 10, Move2PP = 10, Move3PP = 10, Move4PP = 10,
        };

        private static PokemonBattleState Fight(Move[] ours, Move wild = Move.Tackle, ushort hp = 500, params PokemonData[] bench)
        {
            PokemonData active = InParty(ours[0], pid: 0xAC, hp);
            return new()
            {
                PartyPokemon = [.. bench, active],
                ActivePokemon = Battler(active, ours),
                EnemyPokemon = Battler(InParty(wild, pid: 0xF0), wild),
            };
        }

        private static readonly PokemonBattleState OnlyThrows = Fight([Move.Splash]);

        private async Task<HgssCatchEnd> RunAsync(ScriptedGame game, CatchThrow throwWith, PokemonBattleState?[] battles, TimeSpan? confirm = null,
            TimeSpan? stale = null, RecordingLogger<HgssAutoCatch>? logger = null, CancellationToken ct = default)
        {
            Queue<PokemonBattleState?> reads = new(battles);
            FakeBot bot = new(Task.CompletedTask) { Pressed = game.Touch, State = game };
            HgssAutoCatch autoCatch = new(damage, logger ?? new RecordingLogger<HgssAutoCatch>())
            {
                ReadScreen = (_, _) => game.ReadScreenAsync(),
                ReadBattle = (_, _) => Task.FromResult(reads.Count > 1 ? reads.Dequeue() : reads.Peek()),
                ReadConditions = (_, _, _) => Task.FromResult(new CatchConditions(2, 1, false, false, 0)),
                Confirm = confirm ?? TimeSpan.FromSeconds(2),
                Stale = stale ?? TimeSpan.FromSeconds(20),
            };
            GameState state = new() { Bot = bot, Profile = bot.Profile };
            HgssCatchEnd end = await autoCatch.RunAsync(state, throwWith, ct);
            Assert.Equal(battles.Any(battle => battle is not null), state.BattleState is not null);
            return end;
        }

        [Fact]
        public async Task FailedBall_ThenCaught()
        {
            ushort[] balls = [Quick, Great];
            ScriptedGame game = new(
            [
                Menu(BagTouch), Bag(balls, 1, PokeBalls), Bag(balls, 2, Slot0), Bag(balls, 3, Use), .. BrokeFree[..^1],
                Menu(BagTouch), Bag(balls, 1, PokeBalls), Bag(balls, 2, Slot1), Bag(balls, 3, Use, slot: 1), Thrown(1), Thrown(19, No), BattleOver, Field,
            ]);

            Assert.Equal(new HgssCatchEnd(CatchEndKind.Caught, ""), await RunAsync(game, CatchThrow.Bag, [OnlyThrows]));
            Assert.Equal([BagTouch, PokeBalls, Slot0, Use, BagTouch, PokeBalls, Slot1, Use, No], game.Touches);
        }

        [Fact]
        public async Task RefusedMove_GoesBackAndDecidesAgain()
        {
            RecordingLogger<HgssAutoCatch> logger = new();
            Step refused = new(new(15, 5, null, null, null, null), Game(GameScreen.BattleMessage));
            ScriptedGame game = new(
            [
                Menu(MoveOne), MoveList(MoveOne), refused, refused, MoveList(BackToMenu), Turn(2),
                Menu(MoveTwo), MoveList(MoveTwo), MoveUsed, Menu(MoveOne), MoveList(MoveOne), MoveUsed, Fled,
            ]);

            await RunAsync(game, CatchThrow.Bag, [Fight([Move.Strength, Move.Headbutt])], logger: logger);

            Assert.Equal([MoveOne, MoveOne, BackToMenu, MoveTwo, MoveTwo, MoveOne, MoveOne], game.Touches);
            Assert.Equal(["Turn 1", "Turn 1", "Turn 2"], logger.Entries.Select(e => e.Message.Split(' ', 2)[1].Split(':')[0]));
        }

        [Fact]
        public async Task Encore_NeedsOneTouch()
        {
            PokemonBattleState battle = Fight([Move.Headbutt]);
            battle.ActivePokemon.EncoredMove = (ushort)Move.Headbutt;
            ScriptedGame game = new([Menu(MoveOne), MoveUsed, Fled]);

            await RunAsync(game, CatchThrow.Bag, [battle]);

            Assert.Equal([MoveOne], game.Touches);
        }

        private static readonly PokemonData[] Bench = [InParty(Move.Spore, pid: 0xB0), InParty(Move.Splash, pid: 0xB1)];

        private static readonly PokemonBattleState SporeIsOut = new()
        {
            PartyPokemon = [.. Bench, InParty(Move.Splash, pid: 0xAC)],
            ActivePokemon = Battler(Bench[0], Move.Spore),
            EnemyPokemon = Battler(InParty(Move.Tackle, pid: 0xF0), Move.Tackle),
        };

        [Fact]
        public async Task Switch_TouchesTheDisplayedSlot()
        {
            RecordingLogger<HgssAutoCatch> logger = new();
            PokemonBattleState before = Fight([Move.Splash], bench: Bench);
            ScriptedGame game = new(
            [
                Menu(PokemonButton), PartyList(0, null), PartyList(1, Place2), PartyList(2, Shift, slot: 2), BagUnread, MoveUsed, MoveUsed,
                Menu(MoveOne), MoveList(MoveOne), MoveUsed, Fled,
            ]);

            await RunAsync(game, CatchThrow.Bag, [before, before, SporeIsOut], logger: logger);

            Assert.Equal([PokemonButton, Place2, Shift, MoveOne, MoveOne], game.Touches);
            Assert.StartsWith("[AutoCatch] Turn 2: ours 500/500 HP, wild 500/500 HP, status 0x0; Move 0: ", logger.Entries[^1].Message);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Faint_SwitchesAndGoesOn(bool listAlreadyOpen)
        {
            RecordingLogger<HgssAutoCatch> logger = new();
            Step[] question = listAlreadyOpen ? [] : [FaintQuestion with { HeldUntil = UseNext }];
            ScriptedGame game = new(
            [
                .. question, PartyList(1, Place2), PartyList(2, Shift, slot: 2), FaintQuestion, FaintQuestion, FaintQuestion, Turn(0),
                Menu(MoveOne), MoveList(MoveOne), MoveUsed, Fled,
            ]);
            PokemonData[] bench = [Bench[0], InParty(Move.Splash, pid: 0xB1, hp: 10)];

            await RunAsync(game, CatchThrow.Bag, [Fight([Move.Splash], hp: 0, bench: bench), SporeIsOut], logger: logger);

            Assert.Equal([.. listAlreadyOpen ? [] : new[] { UseNext }, Place2, Shift, MoveOne, MoveOne], game.Touches);
            Assert.StartsWith("[AutoCatch] Turn 1: ours 500/500 HP", logger.Entries[^1].Message);
        }

        [Fact]
        public async Task ALostUseNextTouchIsNotSentAgain()
        {
            ScriptedGame game = new([FaintQuestion with { HeldUntil = UseNext }], dropped: 1);

            HgssCatchEnd end = await RunAsync(game, CatchThrow.Bag, [Fight([Move.Splash], hp: 0, bench: Bench)],
                confirm: TimeSpan.Zero, stale: TimeSpan.FromMilliseconds(100));

            Assert.Equal(CatchEndKind.Parked, end.End);
            Assert.Equal([UseNext], game.Touches);
        }

        [Theory]
        [InlineData(CatchThrow.Bag, false)]
        [InlineData(CatchThrow.Contest, true)]
        public async Task Faint_WithNobodyToSendOut_IsNoneLeft(CatchThrow throwWith, bool hasABench)
        {
            ScriptedGame game = new([FaintQuestion]);

            HgssCatchEnd end = await RunAsync(game, throwWith, [Fight([Move.Splash], hp: 0, bench: hasABench ? Bench : [])]);

            Assert.Equal(new HgssCatchEnd(CatchEndKind.NoneLeft, "no Pokémon was left to fight"), end);
            Assert.Empty(game.Touches);
        }

        [Fact]
        public async Task RefusedSwitch_Parks()
        {
            ScriptedGame game = new([Menu(PokemonButton), PartyList(1, Place2), PartyList(2, "never", slot: 2)]);

            HgssCatchEnd end = await RunAsync(game, CatchThrow.Bag, [Fight([Move.Splash], bench: Bench)], confirm: TimeSpan.Zero);

            Assert.Equal(CatchEndKind.Parked, end.End);
            Assert.Contains("the party list to close", end.Sentence);
            Assert.Equal([PokemonButton, Place2, Shift, Shift, Shift], game.Touches);
        }

        [Fact]
        public async Task AWildWithTeleport_ParksWithNoPress()
        {
            ScriptedGame game = new([Menu()]);

            Assert.Equal(new HgssCatchEnd(CatchEndKind.Parked, "the wild Pokémon knows Teleport"),
                await RunAsync(game, CatchThrow.Bag, [Fight([Move.Headbutt], wild: Move.Teleport)]));
            Assert.Empty(game.Touches);
        }

        [Theory]
        [InlineData(GameScreen.BattleExpPrompt, null, CatchEndKind.Lost, "the wild Pokémon fainted")]
        [InlineData(GameScreen.BattleOver, BattleOutcome.Won, CatchEndKind.Lost, "the wild Pokémon fainted")]
        [InlineData(GameScreen.BattleOver, BattleOutcome.Lost, CatchEndKind.NoneLeft, "no Pokémon was left to fight")]
        [InlineData(GameScreen.BattleOver, BattleOutcome.Draw, CatchEndKind.NoneLeft, "no Pokémon was left to fight")]
        [InlineData(GameScreen.BattleOver, BattleOutcome.Fled, CatchEndKind.Lost, "the battle ended without a catch")]
        [InlineData(GameScreen.FieldFree, null, CatchEndKind.Lost, "the battle ended without a catch")]
        [InlineData(GameScreen.FieldTask, null, CatchEndKind.Lost, "the battle ended without a catch")]
        public async Task EndsWithoutACatch(GameScreen screen, BattleOutcome? outcome, CatchEndKind kind, string sentence)
        {
            Step[] notAnEnd =
            [
                Thrown() with { Game = Game(GameScreen.BattleExpPrompt) }, Outside(GameScreen.BattleExpPrompt), Outside(GameScreen.BattleOver), Outside(GameScreen.Transitioning),
            ];
            Step last = new(new(14, 22, 276, null, null, null), Game(screen, outcome));
            ScriptedGame game = new([Menu(MoveOne), MoveList(MoveOne), MoveUsed, .. notAnEnd, last]);

            Assert.Equal(new HgssCatchEnd(kind, sentence), await RunAsync(game, CatchThrow.Bag, [Fight([Move.Headbutt])]));
            Assert.Equal([MoveOne, MoveOne], game.Touches);
            Assert.True(game.Finished);
        }

        [Fact]
        public async Task ABallThrownByHandCatches_IsCaughtOnTheField()
        {
            ScriptedGame game = new([Menu(MoveOne), MoveList(MoveOne), MoveUsed, Thrown(10), Thrown(19), BattleOver, Outside(GameScreen.Transitioning), Field]);

            Assert.Equal(new HgssCatchEnd(CatchEndKind.Caught, ""), await RunAsync(game, CatchThrow.Bag, [Fight([Move.Headbutt])]));
            Assert.Equal([MoveOne, MoveOne], game.Touches);
            Assert.True(game.Finished);
        }

        [Fact]
        public async Task LastSportBallFails_IsLost()
        {
            ScriptedGame game = Contest(Thrown(1), Thrown(31), Thrown(32), Fled);

            Assert.Equal(new HgssCatchEnd(CatchEndKind.Lost, "the battle ended without a catch"), await RunAsync(game, CatchThrow.Contest, [OnlyThrows]));
            Assert.Equal([BagTouch], game.Touches);
        }

        [Fact]
        public async Task BattleUnreadable_Parks()
        {
            ScriptedGame game = new([Menu()]);

            HgssCatchEnd end = await RunAsync(game, CatchThrow.Bag, [null]);

            Assert.Equal(CatchEndKind.Parked, end.End);
            Assert.Contains("the battle to read", end.Sentence);
            Assert.Empty(game.Touches);
        }

        [Theory]
        [InlineData(5, "the ball to catch or the turn to end")]
        [InlineData(14, "the nickname question or the battle to close")]
        public async Task StaleTurn_ParksWithWhatItSaw(int stuckAt, string waitedFor)
        {
            ScriptedGame game = Contest(stuckAt == 5 ? [Thrown(5)] : [Thrown(13, PressA), Thrown(14)]);

            HgssCatchEnd end = await RunAsync(game, CatchThrow.Contest, [OnlyThrows], stale: TimeSpan.FromMilliseconds(100));

            Assert.Equal(CatchEndKind.Parked, end.End);
            Assert.Contains(waitedFor, end.Sentence);
            Assert.Contains($"CatchState = {stuckAt}", end.Sentence);
        }

        [Fact]
        public async Task Cancelled_Throws()
        {
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(100));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(new([MoveUsed]), CatchThrow.Bag, [OnlyThrows], ct: cts.Token));
        }

        [Fact]
        public async Task LostConnection_Throws()
        {
            HgssAutoCatch autoCatch = new(damage, NullLogger.Instance) { ReadScreen = (_, _) => Task.FromException<CatchScreenRead>(new HttpRequestException()) };
            FakeBot bot = new(Task.CompletedTask);

            await Assert.ThrowsAsync<HttpRequestException>(() => autoCatch.RunAsync(new() { Bot = bot, Profile = bot.Profile }, CatchThrow.Bag, CancellationToken.None));
        }
    }
}
