using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;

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

        private const string Y = "H.Y.4";
        private const string TouchCast = "S.224.64.5";
        private const string A = "H.A.4";
        private const string B = "H.B.4";
        private const string TurnUp = "H.Up.3";
        private const uint OtherTask = 0x0203FF45;
        private const uint EncounterTask = 0x020551B9;

        // One reading each: a frame with a Press holds until that press, and the last one holds for good.
        private sealed record Frame(
            string? Press = null, uint Task = 0, uint Item = OldRod, uint State = 0, uint Counter = 0, uint PrinterSlot = 0,
            uint? Printer = null, Direction Facing = Direction.Up, bool Battle = false);

        private static Frame Free(string? press = null, Direction facing = Direction.Up) => new(press, Facing: facing);

        private static Frame Fish(uint state, string? press = null, uint? printer = null, uint counter = 0) =>
            new(press, Table.FishingTask, State: state, Printer: printer, Counter: counter);

        private static Frame Refusal(string? press = null, uint? printer = null, uint state = 1, uint slot = 0) =>
            new(press, Table.RefusedItemTask, State: state, Printer: printer, PrinterSlot: slot);

        private static Frame[] Landing(string cast = Y) =>
        [
            Free(cast), Fish(2), Fish(4), Fish(5, A), Fish(7), Fish(8, printer: 0), Fish(8, A), new(Task: EncounterTask), new(Battle: true),
        ];

        private static Frame[] NoNibble() =>
            [Free(Y), Fish(2), Fish(13), Fish(14, printer: 0, counter: 3), Fish(14, counter: 9), Fish(14, printer: 0, counter: 16), Fish(14, B, counter: 16), Free()];

        private static Frame[] Refused(uint slot = 0) =>
        [
            Free(Y), Refusal(state: 0, slot: slot), Refusal(printer: 0, slot: slot), Refusal(B, printer: 3, slot: slot),
            Refusal(printer: 0, slot: slot), Refusal(B, slot: slot), Free(),
        ];

        private sealed class Water(params Frame[] frames)
        {
            private const uint FieldSystem = 0x02300000;
            private const uint AppSlots = 0x02301000;
            private const uint SaveData = 0x02310000;
            private const uint Task = 0x02320000;
            private const uint Work = 0x02321000;
            private const uint RodTask = 0x02322000;
            private const uint RodData = 0x02323000;
            private const uint PrinterTask = 0x02324000;
            private const uint PrinterData = 0x02325000;
            private const uint App = 0x02330000;
            private const int SnapshotBlocks = 16;

            private readonly FakeMemoryClient memory = new();
            private int at;
            private bool seen;

            public ushort[] Registered { get; init; } = [OldRod, 0];
            public Modality Rod { get; init; } = Modality.OldRod;
            public (int X, int Y) Tile { get; init; } = (467, 392);
            public Func<int, bool> Drops { get; init; } = _ => false;
            public CancellationToken Token { get; init; }
            public RecordingLogger<HgssFishingEncounterEventTests> Logger { get; } = new();
            public List<string> Macros { get; } = [];
            public GameState State { get; } = new() { Profile = FakeBot.DefaultProfile(), StartX = 467, StartY = 392, StartFacing = Direction.Up };

            public Task<string?> CastAsync(TimeSpan? stale = null)
            {
                State.State.Push(EventState.Encountering);
                Place(Table.Anchor, 0, FieldSystem);
                Place(FieldSystem, Table.AppSlotsOffset, AppSlots);
                Place(FieldSystem, Table.SaveDataOffset, SaveData);
                Place(FieldSystem, Table.MapReadyOffset, 1);
                Place(SaveData, Table.RegisteredItemsOffset, Registered[0] | (uint)Registered[1] << 16);
                Place(Table.TrainerX, 0, (uint)Tile.X << 16);
                Place(Table.TrainerY, 0, (uint)Tile.Y << 16);
                Place(Task, Table.ScriptEnvironmentOffset, Work);
                Place(RodTask, Table.TextPrinterTaskDataOffset, RodData);
                Place(PrinterTask, Table.TextPrinterTaskDataOffset, PrinterData);
                Place(App, Table.AppOverlayIdOffset, Table.BattleOverlayId);
                Show();
                FakeBot bot = new(System.Threading.Tasks.Task.CompletedTask)
                {
                    Overworld = new HgssOverworldReader(memory, Table),
                    Pressed = Press,
                    ChainBlocks = blocks =>
                    {
                        if (blocks.Count == SnapshotBlocks)
                        {
                            if (seen && frames[at].Press is null && at < frames.Length - 1)
                            {
                                at++;
                                Show();
                            }
                            seen = true;
                        }
                        return memory.ReadChainBlocksAsync(blocks).Result;
                    },
                };
                bot.State = new HgssFieldSystemStateReader(bot, Table);
                return HgssFishingEncounterEvent.RunCycleAsync(State, bot, Rod, stale ?? HgssFishingEncounterEvent.Stale, Logger, Token);
            }

            private void Press(string macro)
            {
                Macros.Add(macro);
                if (macro != frames[at].Press)
                {
                    throw new InvalidOperationException($"{macro} pressed at {frames[at]}.");
                }
                if (!Drops(Macros.Count - 1))
                {
                    at++;
                    seen = false;
                    Show();
                }
            }

            private void Show()
            {
                Frame frame = frames[at];
                Place(FieldSystem, Table.TaskManagerOffset, frame.Task == 0 ? 0 : Task);
                Place(FieldSystem, Table.FacingOffset, (uint)frame.Facing);
                Place(AppSlots, Table.SubAppOffset, frame.Battle ? App : 0);
                Place(Task, Table.TaskFunctionOffset, frame.Task);
                Place(Work, Table.FishingRodItemOffset, frame.Item);
                Place(Work, Table.FishingRodTaskOffset, frame.Task == Table.RefusedItemTask ? frame.PrinterSlot | frame.State << 16 : RodTask);
                Place(RodData, Table.FishingRodStateOffset, frame.State);
                Place(RodData, Table.FishingRodStateOffset + 4, frame.Counter);
                Place(Table.TextPrinterTasks, 4 * (int)frame.PrinterSlot, frame.Printer is null ? 0 : PrinterTask);
                Place(PrinterData, Table.TextPrinterStateOffset, frame.Printer ?? 0);
            }

            private void Place(uint address, int offset, uint value) => memory.Place((uint)(address + offset), BitConverter.GetBytes(value));
        }

        [Fact]
        public async Task OffTheStartTile_ParksWithThePosition()
        {
            Water water = new(Free()) { Tile = (467, 393) };

            string? park = await water.CastAsync();

            Assert.Equal("The player is at (467, 393), not on the start tile (467, 392).", park);
            Assert.Empty(water.Macros);
            Assert.Equal([EventState.Waiting], water.State.State);
        }

        [Fact]
        public async Task StartFacing_IsNotTurned()
        {
            Water water = new(NoNibble());

            Assert.Null(await water.CastAsync());
            Assert.Equal([Y, B], water.Macros);
        }

        [Fact]
        public async Task OtherFacing_TurnsThenCasts()
        {
            Water water = new([Free(TurnUp, Direction.Left), .. NoNibble()]);

            Assert.Null(await water.CastAsync());
            Assert.Equal([TurnUp, Y, B], water.Macros);
        }

        [Fact]
        public async Task DroppedTurn_IsSentAgain()
        {
            Water water = new([Free(TurnUp, Direction.Left), .. NoNibble()]) { Drops = n => n == 0 };

            Assert.Null(await water.CastAsync());
            Assert.Equal([TurnUp, TurnUp, Y, B], water.Macros);
        }

        [Fact]
        public async Task TurnThatNeverLands_ParksWithoutCasting()
        {
            Water water = new(Free(TurnUp, Direction.Left)) { Drops = _ => true };

            Assert.Contains("the turn from Left (H.Up.3 not taken after 3 presses)", await water.CastAsync());
            Assert.Equal([TurnUp, TurnUp, TurnUp], water.Macros);
            Assert.Equal([EventState.Waiting], water.State.State);
        }

        [Fact]
        public async Task StoppedRegistration_SaysToCloseTheBag()
        {
            Water water = new(Free(X)) { Registered = [0, 0], Drops = _ => true };

            Assert.EndsWith("If the bag or the start menu is open, close it before Resume.", await water.CastAsync());
            Assert.Equal([X, X, X], water.Macros);
        }

        [Fact]
        public async Task RodInSlot1_CastsWithY()
        {
            Water water = new(Landing());

            await water.CastAsync();

            Assert.Equal([Y, A, A], water.Macros);
        }

        [Fact]
        public async Task RodInSlot2_CastsWithTheTouch()
        {
            Water water = new(Landing(TouchCast)) { Registered = [468, OldRod] };

            await water.CastAsync();

            Assert.Equal([TouchCast, A, A], water.Macros);
        }

        [Theory]
        [InlineData(EncounterType.FishOldRod, Modality.OldRod)]
        [InlineData(EncounterType.FishGoodRod, Modality.GoodRod)]
        [InlineData(EncounterType.FishSuperRod, Modality.SuperRod)]
        [InlineData(EncounterType.Run, null)]
        [InlineData(EncounterType.Spin, null)]
        [InlineData(EncounterType.Headbutt, null)]
        public void EachEncounterType_NamesItsRod(EncounterType type, Modality? rod)
        {
            Assert.Equal(rod, EncounterParams.RodOf(type));
        }

        [Theory]
        [InlineData(Modality.OldRod, 445)]
        [InlineData(Modality.GoodRod, 446)]
        [InlineData(Modality.SuperRod, 447)]
        public async Task EachRod_WaitsForItsItemId(Modality rod, ushort item)
        {
            Water cast = new([Free(Y), .. NoNibble()[1..].Select(f => f with { Item = item })]) { Rod = rod, Registered = [item, 0] };
            Water other = new(Free(Y), Fish(5) with { Item = 444 }) { Rod = rod, Registered = [item, 0] };

            Assert.Null(await cast.CastAsync());
            Assert.Contains($"the cast of rod {item}, with rod 444 at state 5", await other.CastAsync(Short));
            Assert.Equal([Y], other.Macros);
        }

        [Fact]
        public async Task DroppedCast_IsSentAgain()
        {
            Water water = new(Landing()) { Drops = n => n == 0 };

            Assert.Null(await water.CastAsync());
            Assert.Equal([Y, Y, A, A], water.Macros);
        }

        [Fact]
        public async Task CastThatNeverStarts_Parks()
        {
            Water water = new(Free(Y)) { Drops = _ => true };

            Assert.Contains("H.Y.4 not taken after 3 presses", await water.CastAsync());
            Assert.Equal([Y, Y, Y], water.Macros);
            Assert.Equal([EventState.Waiting], water.State.State);
        }

        [Fact]
        public async Task RefusedRod_ClosesWithTwoBAndParks()
        {
            Water water = new(Refused());

            Assert.StartsWith("The game refused the rod; the usual cause is not facing water.", await water.CastAsync());
            Assert.Equal([Y, B, B], water.Macros);
            Assert.Equal([EventState.Waiting], water.State.State);
        }

        [Fact]
        public async Task RefusalPrinterInAnotherSlot_IsFollowed()
        {
            Water water = new(Refused(slot: 5));

            Assert.StartsWith("The game refused the rod", await water.CastAsync());
            Assert.Equal([Y, B, B], water.Macros);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public async Task DroppedRefusalB_IsSentAgain(int dropped)
        {
            Water water = new(Refused()) { Drops = n => n == dropped };

            Assert.StartsWith("The game refused the rod", await water.CastAsync());
            Assert.Equal([Y, B, B, B], water.Macros);
        }

        [Fact]
        public async Task OtherTaskAfterTheCast_ParksNamingItAndSendsNothing()
        {
            Water water = new(Free(Y), new(Task: OtherTask, Printer: 3));

            Assert.Contains("task 0x0203FF45", await water.CastAsync(Short));
            Assert.Equal([Y], water.Macros);
            Assert.Equal([EventState.Waiting], water.State.State);
        }

        [Fact]
        public async Task OtherTaskThenFishing_GoesOn()
        {
            Water water = new([Free(Y), new(Task: OtherTask), .. NoNibble()[1..]]);

            Assert.Null(await water.CastAsync());
            Assert.Equal([Y, B], water.Macros);
        }

        [Fact]
        public async Task HooksAtState5AndNowhereEarlier()
        {
            Water bite = new(Free(Y), Fish(0), Fish(2), Fish(4), Fish(5, A), Fish(7), Free());
            Water noBite = new(Free(Y), Fish(0), Fish(2), Fish(13), Free());

            Assert.Null(await bite.CastAsync());
            Assert.Null(await noBite.CastAsync());
            Assert.Equal([Y, A], bite.Macros);
            Assert.Equal([Y], noBite.Macros);
        }

        [Fact]
        public async Task DroppedHook_IsSentAgain()
        {
            Water water = new(Landing()) { Drops = n => n == 1 };

            Assert.Null(await water.CastAsync());
            Assert.Equal([Y, A, A, A], water.Macros);
            Assert.Equal([EventState.BattleStart], water.State.State);
        }

        [Fact]
        public async Task HookTooLate_ClosesTheMessageAndReturns()
        {
            Water water = new(Free(Y), Fish(5, A), Fish(11), Fish(14, printer: 0), Fish(14, B, counter: 16), Free());

            Assert.Null(await water.CastAsync());
            Assert.Equal([Y, A, B], water.Macros);
            Assert.Equal([EventState.Encountering], water.State.State);
        }

        [Fact]
        public async Task FieldFreeAfterTheHook_EndsTheCast()
        {
            Water water = new(Free(Y), Fish(5, A), Free());

            Assert.Null(await water.CastAsync());
            Assert.Equal([Y, A], water.Macros);
            Assert.Equal([EventState.Encountering], water.State.State);
        }

        [Fact]
        public async Task LandedMessage_WaitsForThePrinter()
        {
            Water water = new(Free(Y), Fish(5, A), Fish(8, printer: 0) with { PrinterSlot = 3 });

            Assert.Contains("rod 445 at state 8", await water.CastAsync(Short));
            Assert.Equal([Y, A], water.Macros);
        }

        [Fact]
        public async Task LandedMessage_HandsToBattleStart()
        {
            Water water = new(Landing());

            Assert.Null(await water.CastAsync());
            Assert.Equal([EventState.BattleStart], water.State.State);
            Assert.Equal("[Fishing] rod=OldRod slot=1 bite=True presses=H.Y.4 x1, H.A.4 x1, H.A.4 x1 end=battle", Assert.Single(water.Logger.Entries).Message);
        }

        [Fact]
        public async Task NoNibble_WaitsForTheCounterAndThePrinter()
        {
            Water water = new(NoNibble());

            Assert.Null(await water.CastAsync());
            Assert.Equal([Y, B], water.Macros);
            Assert.Equal([EventState.Encountering], water.State.State);
        }

        [Fact]
        public async Task StuckRodState_ParksNamingTheState()
        {
            Water water = new(Free(Y), Fish(4));

            Assert.Contains("a bite or the end of the cast, with rod 445 at state 4", await water.CastAsync(Short));
            Assert.Equal([Y], water.Macros);
            Assert.Equal([EventState.Waiting], water.State.State);
        }

        [Fact]
        public async Task Cancelled_StopsPressing()
        {
            using CancellationTokenSource stop = new(Short);
            Water water = new(Free(Y), Fish(4)) { Token = stop.Token };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => water.CastAsync());
            Assert.Equal([Y], water.Macros);
        }
    }
}
