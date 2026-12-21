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
    }
}
