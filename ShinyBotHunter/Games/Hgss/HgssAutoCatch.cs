using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using static ShinyBotHunter.Games.Hgss.HgssSession;

namespace ShinyBotHunter.Games.Hgss
{
    public enum CatchThrow { Bag, Contest }

    public enum CatchEndKind { Caught, Lost, NoneLeft, Parked }

    public record HgssCatchEnd(CatchEndKind End, string Sentence);

    // Every touch and the value that proves it: docs/research/bug-contest.md.
    public class HgssAutoCatch(SmogonDamageService damageService, ILogger logger)
    {
        private const string BagTouch = GameStateWait.BattleMenuWait + "S.40.175.5";
        private const string LastUsedItemTouch = "S.105.172.5";
        private const string PokeBallsTouch = "S.190.57.5";
        private const string NextPageTouch = "S.58.172.5";
        private const string UseTouch = "S.100.170.5";
        private const string BackTouch = "S.238.172.5";
        private const string PokedexPagePress = "H.A.4";
        private const string NoNicknameTouch = "S.128.142.5";
        private static readonly string[] BallSlotTouches = ["S.65.35.5", "S.190.35.5", "S.65.82.5", "S.190.82.5", "S.65.130.5", "S.190.130.5"];

        private const ushort SportBall = 499;

        private const byte MainMenu = 1;
        private const byte ActionChosen = 14;
        private const uint WaitingForChoice = 5;

        private const byte PocketsPage = 1;
        private const byte BallListPage = 2;
        private const byte ItemPage = 3;

        private const int PokedexPage = 13;
        private const int NicknameQuestion = 19;

        private const int PressAttempts = 3;
        private const int PokedexPageAttempts = 6;

        internal Func<IBot, CancellationToken, Task<CatchScreenRead>> ReadScreen { get; init; } = ReadCatchScreenAsync;
        internal Func<IBot, ushort, CancellationToken, Task<CatchConditions>> ReadConditions { get; init; } = ReadCatchConditionsAsync;
        internal TimeSpan Confirm { get; init; } = TimeSpan.FromSeconds(2);
        internal TimeSpan Stale { get; init; } = TimeSpan.FromSeconds(20);

        private readonly record struct CatchRead(CatchScreenRead Screen, GameSnapshot Game, string? Unread = null);

        internal async Task<HgssCatchEnd?> ThrowAsync(
            IBot bot, PokemonBattleState battle, CatchThrow throwWith, int turns, int throwNumber, CancellationToken ct)
        {
            BattlePokemon wild = battle.EnemyPokemon;
            CatchConditions conditions = await ReadConditions(bot, wild.Species, ct);

            BallChoice ball;
            if (throwWith == CatchThrow.Contest)
            {
                ball = Choose([(SportBall, 1)])!;
                await PressAsync(bot, BagTouch, "the Sport Ball to be thrown",
                    s => s.Screen.MenuState == ActionChosen || s.Screen.CatchState is not null, AtMenu, ct);
            }
            else
            {
                BattleBagRead bag = await PressInBagAsync(bot, BagTouch, "the bag to open", b => b.State == PocketsPage, AtMenu, ct);
                if (Choose(bag.Balls) is not { } best)
                {
                    return await BackOutAsync(bot, bag, "no ball is left to throw", ct);
                }
                ball = best;
                bag = await OpenBallAsync(bot, bag, ball.Ball, ct);
                ushort shown = bag.Balls.ElementAtOrDefault(BallSlotTouches.Length * bag.BallScroll + bag.BallSlot).Item;
                if (shown != ball.Ball)
                {
                    return await BackOutAsync(bot, bag, $"the bag showed {BallName(shown)}, not the chosen {BallName(ball.Ball)}", ct);
                }
                await PressAsync(bot, UseTouch, "the ball to be thrown",
                    s => s.Screen is { Bag: null, MenuState: ActionChosen }, s => s.Screen.Bag?.State == ItemPage, ct);
            }

            CatchRead result = await UntilAsync(bot, "the ball to catch or the turn to end", s => IsCaught(s) || IsNotCaught(s), ct);
            bool caught = IsCaught(result);
            logger.LogInformation("[AutoCatch] Throw {Number}: {Ball}, catch value {Value}, did not read: {Unread}; {Result}",
                throwNumber, BallName(ball.Ball), ball.Value, ball.Unread.Length == 0 ? "none" : string.Join(", ", ball.Unread), caught ? "caught" : "not caught");
            if (!caught)
            {
                return null;
            }
            await PassCatchScreensAsync(bot, throwWith, result, ct);
            return new(CatchEndKind.Caught, "");

            BallChoice? Choose((ushort Item, ushort Count)[] balls) => CatchValue.Best(balls, wild, battle.ActivePokemon,
                damageService.WeightHectograms(wild.Species), conditions.Terrain, conditions.Time, conditions.Fishing, conditions.SpeciesCaught, turns);
        }

        private async Task<BattleBagRead> OpenBallAsync(IBot bot, BattleBagRead bag, ushort ball, CancellationToken ct)
        {
            if (bag.LastUsedItem == ball)
            {
                return await PressInBagAsync(bot, LastUsedItemTouch, "the last used ball's page",
                    b => b.State == ItemPage, s => s.Screen.Bag?.State == PocketsPage, ct);
            }

            (int page, int slot) = Math.DivRem(Array.FindIndex(bag.Balls, b => b.Item == ball), BallSlotTouches.Length);
            bag = await PressInBagAsync(bot, PokeBallsTouch, "the ball pocket's list",
                b => b.State == BallListPage && b.Pocket == Table.BattleBagBallsPocket, s => s.Screen.Bag?.State == PocketsPage, ct);
            while (bag.BallScroll != page)
            {
                byte from = bag.BallScroll;
                bag = await PressInBagAsync(bot, NextPageTouch, "the ball pocket's next page",
                    b => b.State == BallListPage && b.BallScroll != from,
                    s => s.Screen.Bag is { State: BallListPage } b && b.BallScroll == from, ct);
            }
            return await PressInBagAsync(bot, BallSlotTouches[slot], $"the page of the ball in slot {slot}",
                b => b.State == ItemPage && b.BallSlot == slot, s => s.Screen.Bag?.State == BallListPage, ct);
        }

        private async Task<HgssCatchEnd> BackOutAsync(IBot bot, BattleBagRead? bag, string sentence, CancellationToken ct)
        {
            while (bag is not null)
            {
                byte from = bag.State;
                bag = (await PressAsync(bot, BackTouch, $"the bag to go back from state {from}",
                    s => from == PocketsPage ? AtMenu(s) : s.Screen.Bag?.State == from - 1,
                    s => s.Screen.Bag?.State == from, ct)).Screen.Bag;
            }
            return new(CatchEndKind.Parked, sentence);
        }

        private async Task PassCatchScreensAsync(IBot bot, CatchThrow throwWith, CatchRead last, CancellationToken ct)
        {
            if (last.Screen.CatchState == PokedexPage)
            {
                await PressAsync(bot, PokedexPagePress, "the Pokédex page to close",
                    s => HasLeft(s, PokedexPage), s => s.Screen.CatchState == PokedexPage, ct, PokedexPageAttempts);
            }
            last = await UntilAsync(bot, "the nickname question or the battle to close", s => s.Screen.CatchState == NicknameQuestion || IsClosed(s), ct);
            if (last.Screen.CatchState == NicknameQuestion)
            {
                await PressAsync(bot, NoNicknameTouch, "the nickname question to close",
                    s => HasLeft(s, NicknameQuestion), s => s.Screen.CatchState == NicknameQuestion, ct);
            }
            await UntilAsync(bot, "the battle to close", IsClosed, ct);

            bool IsClosed(CatchRead s) => IsOnField(s.Game) || (throwWith == CatchThrow.Contest && s.Game.Screen == GameScreen.OtherApp);
        }

        private static bool AtMenu(CatchRead s) => s.Screen is { Bag: null, MenuState: MainMenu, Command: WaitingForChoice };

        private static bool IsOnField(GameSnapshot game) => game.Screen is GameScreen.FieldFree or GameScreen.FieldTask;

        private static bool IsCaught(CatchRead s) =>
            s.Screen.CatchState is PokedexPage or (>= NicknameQuestion and <= 25) or 33 || s.Game.Outcome == BattleOutcome.Caught;

        private static bool IsNotCaught(CatchRead s) =>
            s.Screen.CatchState is >= 29 and <= 32
            || s.Game.Screen == GameScreen.BattleMenu
            || s.Game is { Screen: GameScreen.BattleOver, Outcome: not null }
            || IsOnField(s.Game);

        // A catch state that did not read is null too, so null alone does not prove the state was left.
        private static bool HasLeft(CatchRead s, int state) =>
            (s.Screen.CatchState is { } now && now != state) || s.Game.Screen is GameScreen.BattleOver or GameScreen.OtherApp || IsOnField(s.Game);

        private static string BallName(ushort item) => SmogonDamageService.ItemNames[item];

        private async Task<BattleBagRead> PressInBagAsync(IBot bot, string touch, string waitingFor,
            Func<BattleBagRead, bool> landed, Func<CatchRead, bool> dropped, CancellationToken ct) =>
            (await PressAsync(bot, touch, waitingFor, s => s.Screen.Bag is { } bag && landed(bag), dropped, ct)).Screen.Bag!;

        private async Task<CatchRead> PressAsync(IBot bot, string press, string waitingFor,
            Func<CatchRead, bool> landed, Func<CatchRead, bool> dropped, CancellationToken ct, int attempts = PressAttempts)
        {
            var (matched, last, _) = await GameStateWait.TryPressUntilAsync(bot, press, () => ReadAsync(bot, ct), landed, Confirm, attempts, ct, dropped);
            return matched ? last : throw TimedOut(waitingFor, last);
        }

        private async Task<CatchRead> UntilAsync(IBot bot, string waitingFor, Func<CatchRead, bool> until, CancellationToken ct)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync(() => ReadAsync(bot, ct), until, Stale, null, ct);
            return matched ? last : throw TimedOut(waitingFor, last);
        }

        private async Task<CatchRead> ReadAsync(IBot bot, CancellationToken ct)
        {
            CatchScreenRead screen;
            try
            {
                screen = await ReadScreen(bot, ct);
            }
            catch (InvalidOperationException ex) when (ex.GetType() == typeof(InvalidOperationException))
            {
                return new(default, default, ex.Message);
            }
            return new(screen, await bot.State.ReadAsync(ct));
        }

        private static GameStateTimeoutException TimedOut(string waitingFor, CatchRead last) => new($"{waitingFor} (last seen: {last.Unread ?? last.Screen.ToString()})", last.Game);
    }
}
