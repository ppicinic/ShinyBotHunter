using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Rs;

namespace ShinyBotHunter.Tests
{
    // The start menu's contents and cursor vary, so it is read; a menu the flow does not understand stops it instead of
    // pressing A on whatever is highlighted.
    public class RsStartMenuServiceTests
    {
        private const int Save = 5;

        private static RsStartMenuService.MenuState Menu(int cursor, params byte[] actions)
        {
            byte[] padded = new byte[10];
            actions.CopyTo(padded, 0);
            return new RsStartMenuService.MenuState(cursor, actions.Length, padded);
        }

        [Fact]
        public void MovesDownWhenTheTargetIsBelowTheCursor()
        {
            // POKEDEX, POKEMON, BAG, POKENAV, PLAYER, SAVE
            var menu = Menu(0, 0, 1, 2, 3, 4, 5);

            Assert.Equal(5, RsStartMenuService.StepsTo(menu, Save));
        }

        [Fact]
        public void MovesUpWhenTheCursorIsPastTheTarget()
        {
            // The cursor remembers where it was left, so it can start below SAVE.
            var menu = Menu(6, 0, 1, 2, 3, 4, 5, 6, 7);

            Assert.Equal(-1, RsStartMenuService.StepsTo(menu, Save));
        }

        [Fact]
        public void StaysPutWhenAlreadyOnTheTarget()
        {
            Assert.Equal(0, RsStartMenuService.StepsTo(Menu(5, 0, 1, 2, 3, 4, 5), Save));
        }

        [Fact]
        public void EarlyGameMenuIsShorterAndStillFound()
        {
            // Before the Pokedex and party exist the menu is only BAG, PLAYER, SAVE, OPTION, EXIT.
            var menu = Menu(0, 2, 4, 5, 6, 7);

            Assert.Equal(2, RsStartMenuService.StepsTo(menu, Save));
        }

        [Fact]
        public void MenuWithoutSaveIsRefusedRatherThanGuessedAt()
        {
            var menu = Menu(0, 0, 1, 2, 3);

            var ex = Assert.Throws<InvalidOperationException>(() => RsStartMenuService.StepsTo(menu, Save));
            Assert.Contains("no entry with action id 5", ex.Message);
            // The message carries the menu, so a wrong id is diagnosable from the log alone.
            Assert.Contains("cursor 0", ex.Message);
        }

        [Fact]
        public void UnopenedMenuIsRefused()
        {
            // A count of zero means the menu is not up; pressing A then would act on the overworld.
            var ex = Assert.Throws<InvalidOperationException>(() => RsStartMenuService.StepsTo(Menu(0), Save));

            Assert.Contains("not a menu that is open", ex.Message);
        }

        [Fact]
        public void CursorOutsideTheMenuIsRefused()
        {
            // Signals a read that landed mid-write rather than a real position.
            var menu = Menu(9, 0, 1, 2, 3, 4, 5);

            Assert.Throws<InvalidOperationException>(() => RsStartMenuService.StepsTo(menu, Save));
        }

        [Theory]
        [InlineData(3, "T.Down")]
        [InlineData(-2, "T.Up")]
        public void CursorMacroPressesTheRightDirection(int steps, string expectedButton)
        {
            string macro = RsStartMenuService.BuildCursorMacro(steps);

            Assert.Equal(Math.Abs(steps), macro.Split(';').Count(p => p == expectedButton));
        }

        [Fact]
        public void NoMovementProducesNoMacro()
        {
            Assert.Equal(string.Empty, RsStartMenuService.BuildCursorMacro(0));
        }

        private static readonly RsPointerService Sapphire = RsPointerService.For("AXPE");
        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);

        private static GameSnapshot StartMenu(int cursor, string entries = "0,1,2,3,4,5,6")
            => new(GameScreen.FieldTask, null, null, cursor, Sapphire.StartMenuInputTask, AppState: 0, MenuEntries: entries);

        private sealed class Scripted(Func<GameSnapshot> read) : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(read());
        }

        private static Task<GameSnapshot> OpenOn(FakeBot bot, Func<GameSnapshot> read, RsPointerService? addresses = null)
            => RsStartMenuService.OpenOnAsync(bot, new Scripted(read), addresses ?? Sapphire, Save, TimeSpan.FromMilliseconds(50),
                TimeSpan.FromMilliseconds(300), NullLogger.Instance, CancellationToken.None);

        [Fact]
        public async Task OpenOn_StartDroppedOnASecondOpen_SentOnceMoreAndConfirmedByTheInputTask()
        {
            var pressed = new List<string>();
            var bot = new FakeBot(Task.CompletedTask) { Pressed = pressed.Add };

            GameSnapshot menu = await OpenOn(bot, () => pressed.Count < 2 ? Free : StartMenu(5));

            Assert.Equal(["H.Start.2", "H.Start.2"], pressed);
            Assert.Equal(StartMenu(5), menu);
        }

        [Fact]
        public async Task OpenOn_StartNeverTaken_StopsAfterTheSecondStartNamingTheWait()
        {
            var pressed = new List<string>();
            var bot = new FakeBot(Task.CompletedTask) { Pressed = pressed.Add };

            var ex = await Assert.ThrowsAsync<GameStateTimeoutException>(() => OpenOn(bot, () => Free));

            Assert.Contains("the start menu taking keys after START", ex.WaitingFor);
            Assert.Equal(["H.Start.2", "H.Start.2"], pressed);
        }

        [Fact]
        public async Task OpenOn_CursorBelowTheEntry_OneUpPerRowEachConfirmed()
        {
            var pressed = new List<string>();
            var bot = new FakeBot(Task.CompletedTask) { Pressed = pressed.Add };

            GameSnapshot menu = await OpenOn(bot, () => pressed.Count == 0 ? Free : StartMenu(pressed.Count == 1 ? 6 : 5, "0,1,2,3,4,5,6,7"));

            Assert.Equal(["H.Start.2", "H.Up.2"], pressed);
            Assert.Equal(5, menu.Prompt);
        }

        [Fact]
        public async Task OpenOn_MenuWithoutTheEntry_ThrowsNamingTheEntriesAndMovesNoCursor()
        {
            var pressed = new List<string>();
            var bot = new FakeBot(Task.CompletedTask) { Pressed = pressed.Add };

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenOn(bot, () => pressed.Count == 0 ? Free : StartMenu(0, "0,1,2,3")));

            Assert.Contains("action id 5", ex.Message);
            Assert.Contains("entries [0,1,2,3]", ex.Message);
            Assert.Equal(["H.Start.2"], pressed);
        }

        [Fact]
        public async Task OpenOn_RomWithoutTheInputTask_RefusesBeforeAnyPress()
        {
            var pressed = new List<string>();
            var bot = new FakeBot(Task.CompletedTask) { Pressed = pressed.Add };

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenOn(bot, () => Free, RsPointerService.For(null)));

            Assert.Contains("US Ruby or Sapphire ROM", ex.Message);
            Assert.Empty(pressed);
        }

        [Fact]
        public async Task ReadsTheActionsArrayAtTheTableAddress()
        {
            // sCurrentStartMenuActions, ten entries. FakeMemoryClient records only multi-byte reads,
            // so the cursor and count bytes are not observed here.
            var memory = new FakeMemoryClient();

            await new RsStartMenuService(NullLogger<RsStartMenuService>.Instance).ReadAsync(memory, new RsPointerService());

            Assert.Equal((0x0202E8FEu, 10), Assert.Single(memory.ByteReads));
        }
    }
}
