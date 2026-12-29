using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;

namespace ShinyBotHunter.Tests
{
    // The macros and values are docs/research/hgss-fishing.md's, "Readings with no pause".
    public class HgssFishingEncounterEventTests
    {
        private static readonly HgssPointerService Table = new();
        private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);

        private const ushort OldRod = 445;
        private const string X = "H.X.4";
        private const string Bag = "S.40.115.5";
        private const string KeyItemsTab = "S.240.16.5";
        private const string PageBack = "S.20.180.5";
        private const string PageForward = "S.60.180.5";
        private const string ContextButton = "S.144.144.5";
        private const string Cancel = "S.224.180.5";
        private const string FirstPlace = "S.64.52.5";
        private const string SecondPlace = "S.192.52.5";
        private const string ThirdPlace = "S.64.96.5";

        private enum Screen { Field, Menu, List, Context }

        private sealed class Game
        {
            private const uint FieldSystem = 0x02300000;
            private const uint AppSlots = 0x02301000;
            private const uint SaveData = 0x02310000;
            private const uint Task = 0x02320000;
            private const uint TaskEnvironment = 0x02321000;
            private const uint App = 0x02330000;
            private const uint AppData = 0x02331000;
            private const uint View = 0x02332000;
            private const uint Busy = 0;

            private static readonly string[] Places = [FirstPlace, SecondPlace, ThirdPlace, "S.192.96.5", "S.64.136.5", "S.192.136.5"];

            private readonly FakeMemoryClient memory = new();
            private Screen screen = Screen.Field;
            private ushort selected;
            private int busyReads;

            public ushort[] KeyItems { get; init; } = [468, 465, OldRod];
            public List<ushort> Registered { get; init; } = [];
            public int Pocket { get; set; } = 7;
            public int Scroll { get; set; }
            public ushort? MenuItem { get; init; }
            public Func<int, bool> Drops { get; init; } = _ => false;
            public List<string> Macros { get; } = [];

            public Task<int> RegisterAsync(TimeSpan? stale = null, ILogger? logger = null)
            {
                Place(Table.Anchor, 0, FieldSystem);
                Place(FieldSystem, Table.AppSlotsOffset, AppSlots);
                Place(FieldSystem, Table.SaveDataOffset, SaveData);
                Place(FieldSystem, Table.MapReadyOffset, 1);
                Place(Task, Table.TaskFunctionOffset, Table.StartMenuTask);
                Place(Task, Table.ScriptEnvironmentOffset, TaskEnvironment);
                Place(App, 0, Table.BagInit);
                Place(App, Table.AppOverlayIdOffset, 0xFFFFFFFF);
                Place(App, Table.AppDataOffset, AppData);
                Place(AppData, Table.BagViewOffset, View);
                for (int i = 0; i < KeyItems.Length; i++)
                {
                    Place(SaveData, Table.KeyItemsPocketOffset + 4 * i, KeyItems[i] | 1u << 16);
                }
                Show();
                FakeBot bot = new(System.Threading.Tasks.Task.CompletedTask)
                {
                    Pressed = Press,
                    ChainBlocks = blocks =>
                    {
                        if (busyReads > 0 && --busyReads == 0)
                        {
                            Show();
                        }
                        return memory.ReadChainBlocksAsync(blocks).Result;
                    },
                };
                bot.State = new HgssFieldSystemStateReader(bot, Table);
                return HgssFishingEncounterEvent.RegisterRodAsync(
                    bot, OldRod, stale ?? HgssFishingEncounterEvent.Stale, logger ?? NullLogger.Instance, CancellationToken.None);
            }

            private void Press(string macro)
            {
                Macros.Add(macro);
                if (Drops(Macros.Count - 1))
                {
                    return;
                }
                switch (screen, macro)
                {
                    case (Screen.Field, X):
                        screen = Screen.Menu;
                        break;
                    case (Screen.Menu, Bag):
                        screen = Screen.List;
                        break;
                    case (Screen.List, KeyItemsTab):
                        Pocket = 7;
                        break;
                    case (Screen.List, PageBack):
                        Scroll -= 6;
                        break;
                    case (Screen.List, PageForward):
                        Scroll += 6;
                        break;
                    case (Screen.List, Cancel):
                        screen = Screen.Field;
                        break;
                    case (Screen.List, _) when Places.Contains(macro):
                        selected = MenuItem ?? KeyItems[Scroll + Array.IndexOf(Places, macro)];
                        screen = Screen.Context;
                        break;
                    case (Screen.Context, ContextButton):
                        if (!Registered.Remove(selected))
                        {
                            Registered.Add(selected);
                        }
                        screen = Screen.List;
                        break;
                    default:
                        throw new InvalidOperationException($"{macro} pressed at {screen}.");
                }
                Place(FieldSystem, Table.TaskManagerOffset, Task);
                Place(TaskEnvironment, Table.StartMenuStateOffset, Busy);
                Place(App, Table.AppStateOffset, Busy);
                busyReads = 3;
            }

            private void Show()
            {
                Place(FieldSystem, Table.TaskManagerOffset, screen == Screen.Menu ? Task : 0);
                Place(TaskEnvironment, Table.StartMenuStateOffset, (uint)Table.StartMenuIdle);
                Place(AppSlots, Table.SubAppOffset, screen is Screen.List or Screen.Context ? App : 0);
                Place(App, Table.AppStateOffset, screen == Screen.Context ? 4u : 1u);
                Place(View, Table.BagScrollOffset, (uint)Scroll);
                Place(View, Table.BagPocketOffset, (uint)Pocket | (uint)selected << 16);
                Place(SaveData, Table.RegisteredItemsOffset, Registered.ElementAtOrDefault(0) | (uint)Registered.ElementAtOrDefault(1) << 16);
            }

            private void Place(uint address, int offset, uint value) => memory.Place((uint)(address + offset), BitConverter.GetBytes(value));
        }

        [Theory]
        [InlineData(1, new ushort[] { OldRod, 468 })]
        [InlineData(2, new ushort[] { 468, OldRod })]
        public async Task RodAlreadyRegistered_PressesNothing(int slot, ushort[] registered)
        {
            Game game = new() { Registered = [.. registered] };

            Assert.Equal(slot, await game.RegisterAsync());
            Assert.Empty(game.Macros);
        }

        [Theory]
        [InlineData(1, new ushort[0])]
        [InlineData(2, new ushort[] { 468 })]
        public async Task FreeSlot_RegistersTheRod(int slot, ushort[] registered)
        {
            Game game = new() { Registered = [.. registered], Pocket = 0 };

            Assert.Equal(slot, await game.RegisterAsync());
            Assert.Equal([X, Bag, KeyItemsTab, ThirdPlace, ContextButton, Cancel], game.Macros);
        }

        [Fact]
        public async Task BagOnKeyItems_SkipsTheTab()
        {
            Game game = new();

            await game.RegisterAsync();

            Assert.Equal([X, Bag, ThirdPlace, ContextButton, Cancel], game.Macros);
        }

        [Fact]
        public async Task BothSlotsTaken_DeselectsTheFirstAndLogsIt()
        {
            Game game = new() { Registered = [465, 468] };
            RecordingLogger<HgssFishingEncounterEventTests> logger = new();

            Assert.Equal(2, await game.RegisterAsync(logger: logger));
            Assert.Equal([X, Bag, SecondPlace, ContextButton, ThirdPlace, ContextButton, Cancel], game.Macros);
            Assert.Equal([468, OldRod], game.Registered);
            Assert.Equal("[Fishing] Both registered slots were taken; deselected item 465 from slot 1 for rod 445", Assert.Single(logger.Entries).Message);
        }

        [Fact]
        public async Task RodOnALaterPage_PagesForward()
        {
            Game game = new() { KeyItems = [.. Enumerable.Range(1, 12).Select(id => (ushort)id), OldRod] };

            await game.RegisterAsync();

            Assert.Equal([X, Bag, PageForward, PageForward, FirstPlace, ContextButton, Cancel], game.Macros);
        }

        [Fact]
        public async Task BagLeftOnALaterPage_PagesBack()
        {
            Game game = new() { Scroll = 12 };

            await game.RegisterAsync();

            Assert.Equal([X, Bag, PageBack, PageBack, ThirdPlace, ContextButton, Cancel], game.Macros);
        }

        [Theory]
        [InlineData(0, "S.64.52.5")]
        [InlineData(1, "S.192.52.5")]
        [InlineData(2, "S.64.96.5")]
        [InlineData(3, "S.192.96.5")]
        [InlineData(4, "S.64.136.5")]
        [InlineData(5, "S.192.136.5")]
        public async Task ItemTouch_FollowsThePocketOrder(int place, string touch)
        {
            Game game = new() { KeyItems = [.. Enumerable.Range(0, 6).Select(i => i == place ? OldRod : (ushort)(i + 1))] };

            await game.RegisterAsync();

            Assert.Equal([X, Bag, touch, ContextButton, Cancel], game.Macros);
        }

        private static readonly string[] EveryPress =
            [X, Bag, KeyItemsTab, PageBack, FirstPlace, ContextButton, PageForward, FirstPlace, ContextButton, Cancel];

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        [InlineData(7)]
        [InlineData(8)]
        [InlineData(9)]
        public async Task DroppedBagPress_IsSentAgain(int dropped)
        {
            Game game = new() { KeyItems = [1, 2, 3, 4, 5, 6, OldRod], Registered = [1, 2], Pocket = 0, Scroll = 6, Drops = n => n == dropped };

            Assert.Equal(2, await game.RegisterAsync());
            Assert.Equal([.. EveryPress[..(dropped + 1)], .. EveryPress[dropped..]], game.Macros);
        }

        [Fact]
        public async Task PressThatNeverLands_StopsAfterThree()
        {
            Game game = new() { Drops = n => n >= 3 };

            var stop = await Assert.ThrowsAsync<GameStateTimeoutException>(() => game.RegisterAsync());

            Assert.Equal([X, Bag, ThirdPlace, ContextButton, ContextButton, ContextButton], game.Macros);
            Assert.Contains("S.144.144.5 not taken after 3 presses", stop.Message);
            Assert.Contains("bag state 4, pocket 7, scroll 0, item 445", stop.Message);
        }

        [Fact]
        public async Task AnotherItemsMenu_NeverTouchesRegister()
        {
            Game game = new() { MenuItem = 465 };

            var stop = await Assert.ThrowsAsync<GameStateTimeoutException>(() => game.RegisterAsync(Short));

            Assert.Equal([X, Bag, ThirdPlace], game.Macros);
            Assert.Contains("item 445's menu, with bag state 4, pocket 7, scroll 0, item 465", stop.Message);
        }
    }
}
