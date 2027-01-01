using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using static ShinyBotHunter.Games.Hgss.HgssSession;

namespace ShinyBotHunter.Tests
{
    public class HgssAutoCatchTests : IAsyncLifetime
    {
        private const ushort Master = 1, Great = 3, Poke = 4, Dive = 7, Premier = 12, Lure = 494, Friend = 497, Moon = 498;

        private const string BagTouch = "W.10;S.40.175.5";
        private const string PokeBalls = "S.190.57.5";
        private const string LastUsed = "S.105.172.5";
        private const string NextPage = "S.58.172.5";
        private const string Slot0 = "S.65.35.5";
        private const string Slot3 = "S.190.82.5";
        private const string Use = "S.100.170.5";
        private const string Back = "S.238.172.5";
        private const string PressA = "H.A.4";
        private const string No = "S.128.142.5";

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
    }
}
