using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.Tests
{
    // The offsets are docs/research/phone-stones.md's and bug-contest.md's, written out so that a wrong member of the table fails here.
    public class HgssSessionTests
    {
        private const uint Anchor = 0x021D4158;
        private const uint FieldSystem = 0x02300000;
        private const uint RingManager = 0x02310000;
        private const uint SaveData = 0x02320000;
        private const uint AppSlots = 0x02330000;
        private const uint App = 0x02340000;
        private const uint AppData = 0x02350000;
        private const uint PhoneApp = 0x02360000;
        private const uint PhoneData = 0x02370000;
        private const uint CallContext = 0x02380000;

        private static FakeMemoryClient FieldMemory()
        {
            FakeMemoryClient memory = new();
            PlacePointer(memory, Anchor, FieldSystem);
            PlacePointer(memory, FieldSystem + 0x114, RingManager);
            PlacePointer(memory, FieldSystem + 0x0C, SaveData);
            return memory;
        }

        private static void PlacePointer(FakeMemoryClient memory, uint at, uint target) => memory.Place(at, BitConverter.GetBytes(target));

        [Theory]
        [InlineData(0x00, 0xFF, false)]
        [InlineData(0x08, 0x31, false)]
        [InlineData(0x09, 0x31, true)]
        public async Task ReadRingAsync_ReadsTheFlagAndTheCaller(byte flags, byte caller, bool ringing)
        {
            FakeMemoryClient memory = FieldMemory();
            memory.Place(RingManager, [flags, 0x77, caller]);

            Assert.Equal((ringing, caller), await HgssSession.ReadRingAsync(memory, CancellationToken.None));
        }

        [Fact]
        public async Task ReadRegisteredContactsAsync_LeavesOutTheEmptySlots()
        {
            byte[] registered = [0x00, 0x01, 0x02, 0x04, 0x06, 0x07, 0x32, 0x31];
            FakeMemoryClient memory = FieldMemory();
            memory.Place(SaveData + 0xBAF0 + 0x60C, [.. registered[..7], .. Enumerable.Repeat((byte)0xFF, 67), registered[7]]);

            Assert.Equal(registered, await HgssSession.ReadRegisteredContactsAsync(memory, CancellationToken.None));
        }

        [Fact]
        public async Task ReadPhoneGiftAsync_ReadsThatContactsEntry()
        {
            const uint gifts = SaveData + 0xBAF0 + 0x4B8;
            FakeMemoryClient memory = FieldMemory();
            memory.Place(gifts + 4 * 49, [0x06, 0x00, 0x55, 0x00]);
            memory.Place(gifts + 4 * 50, [0x04, 0x00, 0x00, 0x00]);

            Assert.Equal((true, (ushort)85), await HgssSession.ReadPhoneGiftAsync(memory, 49, CancellationToken.None));
            Assert.Equal((false, (ushort)0), await HgssSession.ReadPhoneGiftAsync(memory, 50, CancellationToken.None));

            memory.Place(gifts + 4 * 50, [0x06, 0x00, 0x52, 0x00]);
            Assert.Equal((true, (ushort)82), await HgssSession.ReadPhoneGiftAsync(memory, 50, CancellationToken.None));
        }

        [Fact]
        public async Task ReadItemsPocketCountAsync_SumsThePocketOnly()
        {
            const uint pocket = SaveData + 0x654;
            FakeMemoryClient memory = FieldMemory();
            for (byte slot = 0; slot < 9; slot++) memory.Place((uint)(pocket + 4 * slot), [(byte)(slot + 1), 0, 5, 0]);
            memory.Place(pocket + 4 * 9, [82, 0, 1, 0]);
            memory.Place(SaveData + 0x8E8, [85, 0, 1, 0]);

            Assert.Equal(1, await HgssSession.ReadItemsPocketCountAsync(memory, 82, CancellationToken.None));
            Assert.Equal(0, await HgssSession.ReadItemsPocketCountAsync(memory, 85, CancellationToken.None));

            memory.Place(pocket + 4 * 164, [85, 0, 2, 0]);
            Assert.Equal(2, await HgssSession.ReadItemsPocketCountAsync(memory, 85, CancellationToken.None));
        }

        [Theory]
        [InlineData(new int[0], new int[0], new Modality[0])]
        [InlineData(new[] { 446 }, new[] { 3 }, new[] { Modality.GoodRod })]
        [InlineData(new[] { 447, 445, 446 }, new[] { 0, 1, 2 }, new[] { Modality.OldRod, Modality.GoodRod, Modality.SuperRod })]
        [InlineData(new[] { 447 }, new[] { 49 }, new[] { Modality.SuperRod })]
        [InlineData(new[] { 445 }, new[] { 50 }, new Modality[0])]
        public async Task ReadRodsInBagAsync_FindsTheRods(int[] items, int[] slots, Modality[] expected)
        {
            FakeMemoryClient memory = FieldMemory();
            memory.Place(SaveData + 0x8E8, new byte[4 * 51]);
            foreach ((int item, int slot) in items.Zip(slots))
            {
                memory.Place((uint)(SaveData + 0x8E8 + 4 * slot), BitConverter.GetBytes(item | 1 << 16));
            }

            Assert.Equal(expected, await HgssSession.ReadRodsInBagAsync(memory, CancellationToken.None));
        }

        [Theory]
        [InlineData(0x40, true)]
        [InlineData(0xBF, false)]
        public async Task ReadRadioTowerClearedAsync_ReadsItsBit(byte flags, bool cleared)
        {
            FakeMemoryClient memory = FieldMemory();
            memory.Place(SaveData + 0x10EC, [flags]);

            Assert.Equal(cleared, await HgssSession.ReadRadioTowerClearedAsync(memory, CancellationToken.None));
        }

        [Theory]
        [InlineData(0x996, 0x1206, 0x40)]
        [InlineData(0xAA7, 0x1228, 0x80)]
        public async Task ReadEventFlagAsync_ReadsItsBit(int flag, uint offset, byte bit)
        {
            Assert.Equal((0x996, 0xAA7), (HgssSession.Table.BugContestRunningFlag, HgssSession.Table.BugContestDoneTodayFlag));
            FakeMemoryClient memory = FieldMemory();
            memory.Place(SaveData + offset, [bit]);
            Assert.True(await HgssSession.ReadEventFlagAsync(memory, flag, CancellationToken.None));

            memory.Place(SaveData + offset, [(byte)~bit]);
            Assert.False(await HgssSession.ReadEventFlagAsync(memory, flag, CancellationToken.None));
        }

        private const uint Contest = 0x02364000;

        private static FakeMemoryClient ContestMemory(byte bits)
        {
            FakeMemoryClient memory = FieldMemory();
            PlacePointer(memory, FieldSystem + 0x118, Contest);
            memory.Place(Contest + 0x16, [4, bits]);
            memory.Place(Contest + 0x18, BitConverter.GetBytes((ushort)0x0114));
            memory.Place(Contest + 0x1C, BitConverter.GetBytes(19));
            return memory;
        }

        [Fact]
        public async Task ReadBugContestAsync_ReadsTheContest()
        {
            Assert.Equal((true, new HgssSession.BugContest(4, false, false, 0x0114, 19)),
                await HgssSession.ReadBugContestAsync(ContestMemory(bits: 0), CancellationToken.None));
        }

        [Theory]
        [InlineData(0x00, false, false)]
        [InlineData(0x01, true, false)]
        [InlineData(0x02, false, true)]
        [InlineData(0xFC, false, false)]
        public async Task ReadBugContestAsync_ReadsItsBits(byte bits, bool caught, bool nationalDex)
        {
            HgssSession.BugContest contest = (await HgssSession.ReadBugContestAsync(ContestMemory(bits), CancellationToken.None)).Contest!;

            Assert.Equal((caught, nationalDex), (contest.Caught, contest.NationalDex));
        }

        [Fact]
        public async Task ReadBugContestAsync_TellsNoContestFromAnUnreadChain()
        {
            FakeMemoryClient badContest = FieldMemory();
            PlacePointer(badContest, FieldSystem + 0x118, 0x01000000);

            Assert.Equal((true, null), await HgssSession.ReadBugContestAsync(FieldMemory(), CancellationToken.None));
            Assert.Equal((false, null), await HgssSession.ReadBugContestAsync(new FakeMemoryClient(), CancellationToken.None));
            Assert.Equal((false, null), await HgssSession.ReadBugContestAsync(badContest, CancellationToken.None));
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, true)]
        public async Task ReadNationalDexAsync_ReadsItsByte(byte value, bool nationalDex)
        {
            FakeMemoryClient memory = FieldMemory();
            memory.Place(SaveData + 0x15FF, [value]);

            Assert.Equal(nationalDex, await HgssSession.ReadNationalDexAsync(memory, CancellationToken.None));
        }

        private static FakeMemoryClient PokegearMemory(int phoneState)
        {
            FakeMemoryClient memory = FieldMemory();
            PlacePointer(memory, FieldSystem, AppSlots);
            PlacePointer(memory, AppSlots + 0x04, App);
            memory.Place(App, BitConverter.GetBytes(0x021E642Du));
            PlacePointer(memory, App + 0x1C, AppData);
            PlacePointer(memory, AppData + 0x70, PhoneApp);
            memory.Place(PhoneApp + 0x14, BitConverter.GetBytes(phoneState));
            PlacePointer(memory, AppData + 0x64, PhoneData);
            return memory;
        }

        [Fact]
        public async Task ReadPokegearAsync_ReadsTheCall()
        {
            FakeMemoryClient memory = PokegearMemory(phoneState: 6);
            PlacePointer(memory, PhoneData + 0xC4, CallContext);
            memory.Place(CallContext + 0x88, BitConverter.GetBytes(1));
            memory.Place(CallContext + 0xA0, [49]);
            memory.Place(CallContext + 0xA6, BitConverter.GetBytes((ushort)257));

            Assert.Equal(new HgssSession.PokegearRead(true, 6, 1, 49, 257), await HgssSession.ReadPokegearAsync(memory, CancellationToken.None));
        }

        [Fact]
        public async Task ReadPokegearAsync_ReadsTheContactListWithNoCall()
        {
            FakeMemoryClient memory = PokegearMemory(phoneState: 1);

            Assert.Equal(new HgssSession.PokegearRead(true, 1, null, null, null), await HgssSession.ReadPokegearAsync(memory, CancellationToken.None));
        }

        [Fact]
        public async Task ReadPokegearAsync_TellsNoAppAndAnotherAppFromAnUnreadChain()
        {
            FakeMemoryClient noApp = PokegearMemory(phoneState: 6);
            PlacePointer(noApp, AppSlots + 0x04, 0);
            FakeMemoryClient otherApp = PokegearMemory(phoneState: 6);
            otherApp.Place(App, BitConverter.GetBytes(0x02078E31u));

            Assert.Equal(new HgssSession.PokegearRead(false, null, null, null, null), await HgssSession.ReadPokegearAsync(noApp, CancellationToken.None));
            Assert.Equal(new HgssSession.PokegearRead(false, null, null, null, null), await HgssSession.ReadPokegearAsync(otherApp, CancellationToken.None));
            Assert.Equal(new HgssSession.PokegearRead(null, null, null, null, null), await HgssSession.ReadPokegearAsync(new FakeMemoryClient(), CancellationToken.None));
        }

        private static FakeMemoryClient CaughtMemory(uint state)
        {
            FakeMemoryClient memory = FieldMemory();
            PlacePointer(memory, FieldSystem, AppSlots);
            PlacePointer(memory, AppSlots + 0x04, App);
            memory.Place(App, BitConverter.GetBytes(0x021E5901u));
            PlacePointer(memory, App + 0x1C, AppData);
            memory.Place(AppData + 0x30, BitConverter.GetBytes(state));
            return memory;
        }

        [Theory]
        [InlineData(2, 0x02300100, true)]
        [InlineData(2, 0, false)]
        [InlineData(3, 0, false)]
        public async Task ReadBugContestCaughtAsync_ReadsTheStateAndThePrinter(uint state, uint printer, bool printing)
        {
            FakeMemoryClient memory = CaughtMemory(state);
            PlacePointer(memory, 0x021D1F74, printer);

            Assert.Equal((state, printing), await HgssSession.ReadBugContestCaughtAsync(memory, CancellationToken.None));
        }

        [Fact]
        public async Task ReadBugContestCaughtAsync_ScreenNotUp()
        {
            FakeMemoryClient noApp = CaughtMemory(state: 2);
            PlacePointer(noApp, AppSlots + 0x04, 0);
            FakeMemoryClient otherApp = CaughtMemory(state: 2);
            otherApp.Place(App, BitConverter.GetBytes(0x02078E31u));
            FakeMemoryClient noData = CaughtMemory(state: 2);
            PlacePointer(noData, App + 0x1C, 0);

            foreach (FakeMemoryClient memory in new[] { noApp, otherApp, noData })
            {
                Assert.Equal((null, false), await HgssSession.ReadBugContestCaughtAsync(memory, CancellationToken.None));
            }
        }

        private const uint TaskQueue = 0x02390000;
        private const uint TaskArray = TaskQueue + 0x2B4;
        private const uint ScreenData = 0x023A0000;
        private const uint ScreenArguments = 0x023B0000;
        private const uint BattleSystem = 0x023C0000;
        private const uint BattleContext = 0x023D0000;
        private const uint Getter = 0x023E0000;
        private const uint BagTask = 0x02222671;
        private const uint PartyListTask = 0x0221BE99;

        private static FakeMemoryClient BattleMemory(byte menuState, uint command, uint script = 0)
        {
            FakeMemoryClient memory = FieldMemory();
            PlacePointer(memory, FieldSystem, AppSlots);
            PlacePointer(memory, AppSlots + 0x04, App);
            PlacePointer(memory, App + 0x1C, BattleSystem);
            PlacePointer(memory, BattleSystem + 0x30, BattleContext);
            memory.Place(BattleContext, [menuState]);
            memory.Place(BattleContext + 0x08, BitConverter.GetBytes(command));
            memory.Place(BattleContext + 0xB0, BitConverter.GetBytes(script));
            PlacePointer(memory, 0x021D1124, TaskQueue);
            PlacePointer(memory, TaskQueue + 0x24, TaskArray);
            return memory;
        }

        private static void PlaceTask(FakeMemoryClient memory, uint entry, uint function)
        {
            PlacePointer(memory, TaskArray + entry * 0x1C + 0x10, ScreenData);
            PlacePointer(memory, TaskArray + entry * 0x1C + 0x14, function);
            PlacePointer(memory, ScreenData, ScreenArguments);
        }

        private static void PlaceBag(FakeMemoryClient memory, uint entry)
        {
            PlaceTask(memory, entry, BagTask);
            memory.Place(ScreenData + 0x114A, [2, 0, 1, 2]);
            ushort[] balls = [4, 52, 12, 6, 492, 1, 3, 130, 2, 97, 6, 5, 7, 5, 8, 5, 13, 5];
            memory.Place(ScreenData + 0x3C + 0x90 * 2, balls.SelectMany(BitConverter.GetBytes).ToArray());
            memory.Place(ScreenArguments + 0x1F, [2, 4, 0]);
            memory.Place(ScreenArguments + 0x29, [2]);
            memory.Place(ScreenArguments + 0x2E, [1]);
        }

        [Fact]
        public async Task CatchScreen_BagOpen()
        {
            FakeMemoryClient memory = BattleMemory(menuState: 8, command: 5);
            PlaceBag(memory, entry: 12);

            HgssSession.CatchScreenRead read = await HgssSession.ReadCatchScreenAsync(memory, CancellationToken.None);

            Assert.Equal(((byte?)8, (uint?)5, (int?)null, (int?)null), (read.MenuState, read.Command, read.Script, read.CatchState));
            Assert.Null(read.PartyList);
            HgssSession.BattleBagRead bag = read.Bag!;
            Assert.Equal((2, 1, 2), (bag.State, bag.Page, bag.Pocket));
            Assert.Equal((2, 1), (bag.BallSlot, bag.BallScroll));
            Assert.Equal((2, 4), (bag.LastUsedPocket, bag.LastUsedItem));
            Assert.Equal(9, bag.Balls.Length);
            Assert.Equal((4, 52), bag.Balls[0]);
            Assert.Equal((13, 5), bag.Balls[6 * bag.BallScroll + bag.BallSlot]);
        }

        [Fact]
        public async Task CatchScreen_BagInTheSecondBlock()
        {
            FakeMemoryClient memory = BattleMemory(menuState: 8, command: 5);
            PlaceBag(memory, entry: 100);

            Assert.Equal(2, (await HgssSession.ReadCatchScreenAsync(memory, CancellationToken.None)).Bag!.State);
        }

        [Fact]
        public async Task CatchScreen_PartyListOpen()
        {
            FakeMemoryClient memory = BattleMemory(menuState: 10, command: 5);
            PlaceTask(memory, 12, PartyListTask);
            memory.Place(ScreenData + 0x2078, [2, 0, 1]);
            memory.Place(ScreenArguments + 0x11, [3]);
            memory.Place(ScreenArguments + 0x2C, [3, 1, 2, 0, 4, 5]);

            HgssSession.CatchScreenRead read = await HgssSession.ReadCatchScreenAsync(memory, CancellationToken.None);

            Assert.Equal((2, 3), (read.PartyList!.State, read.PartyList.Slot));
            Assert.Equal(new byte[] { 3, 1, 2, 0, 4, 5 }, read.PartyList.Order);
            Assert.Null(read.Bag);
        }

        [Fact]
        public async Task CatchScreen_NeitherOpen()
        {
            FakeMemoryClient memory = BattleMemory(menuState: 1, command: 5);

            Assert.Equal(new HgssSession.CatchScreenRead(1, 5, null, null, null, null), await HgssSession.ReadCatchScreenAsync(memory, CancellationToken.None));
            Assert.Single(memory.ChainReads);
        }

        [Fact]
        public async Task CatchScreen_OutsideABattleIsAllNull()
        {
            FakeMemoryClient memory = BattleMemory(menuState: 1, command: 5);
            PlacePointer(memory, AppSlots + 0x04, 0);

            Assert.Equal(default, await HgssSession.ReadCatchScreenAsync(memory, CancellationToken.None));
        }

        [Fact]
        public async Task CatchScreen_BagClosedBetweenRequests()
        {
            FakeMemoryClient memory = BattleMemory(menuState: 8, command: 5);
            PlaceBag(memory, entry: 12);
            FakeBot bot = new(Task.CompletedTask)
            {
                ChainBlocks = blocks =>
                {
                    ChainBlockResult[] read = memory.ReadChainBlocksAsync(blocks).Result;
                    PlacePointer(memory, TaskArray + 12 * 0x1C + 0x14, 0);
                    return read;
                },
            };

            Assert.Null((await HgssSession.ReadCatchScreenAsync(bot, CancellationToken.None)).Bag);
            Assert.Equal(2, memory.ChainReads.Count);
        }

        [Theory]
        [InlineData(2, "first half of the task array")]
        [InlineData(3, "second half of the task array")]
        public async Task CatchScreen_ATaskArrayBlockThatDoesNotReadThrows(int block, string named)
        {
            FakeMemoryClient memory = BattleMemory(menuState: 8, command: 5);
            FakeBot bot = new(Task.CompletedTask)
            {
                ChainBlocks = blocks =>
                {
                    ChainBlockResult[] read = memory.ReadChainBlocksAsync(blocks).Result;
                    read[block] = new(ChainBlockStatus.ShortRead, 2, []);
                    return read;
                },
            };

            InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
                () => HgssSession.ReadCatchScreenAsync(bot, CancellationToken.None));
            Assert.Contains(named, thrown.Message);
        }

        [Theory]
        [InlineData(11, 13)]
        [InlineData(276, null)]
        public async Task CatchState_OnlyUnderTheBallThrow(int script, int? expected)
        {
            FakeMemoryClient memory = BattleMemory(menuState: 14, command: 22, (uint)script);
            PlacePointer(memory, BattleContext + 0x178, Getter);
            memory.Place(Getter + 0x28, [13]);

            HgssSession.CatchScreenRead read = await HgssSession.ReadCatchScreenAsync(memory, CancellationToken.None);

            Assert.Equal((script, expected), (read.Script, read.CatchState));
        }

        private const uint Pokedex = 0x023F0000;

        private static FakeMemoryClient ConditionsMemory()
        {
            FakeMemoryClient memory = BattleMemory(menuState: 1, command: 5);
            memory.Place(BattleSystem + 0x2400, [7]);
            memory.Place(BattleSystem + 0x2410, [3]);
            memory.Place(BattleSystem + 0x2478, [0x08]);
            memory.Place(BattleContext + 0x180, [0x02]);
            PlacePointer(memory, BattleSystem + 0x60, Pokedex);
            memory.Place(Pokedex + 0x04 + 3, [0x10]);
            return memory;
        }

        [Theory]
        [InlineData(28, false)]
        [InlineData(29, true)]
        [InlineData(30, false)]
        public async Task CatchConditions_Read(ushort species, bool caught)
        {
            Assert.Equal(new HgssSession.CatchConditions(7, 3, true, caught, 0x2),
                await HgssSession.ReadCatchConditionsAsync(ConditionsMemory(), species, CancellationToken.None));
        }

        [Fact]
        public async Task CatchConditions_ThatDoNotReadAreNull()
        {
            FakeMemoryClient noPokedex = ConditionsMemory();
            PlacePointer(noPokedex, BattleSystem + 0x60, 0);

            Assert.Equal(default, await HgssSession.ReadCatchConditionsAsync(FieldMemory(), 29, CancellationToken.None));
            Assert.Equal(new HgssSession.CatchConditions(7, 3, true, null, 0x2),
                await HgssSession.ReadCatchConditionsAsync(noPokedex, 29, CancellationToken.None));
        }

        [Fact]
        public async Task AChainThatDoesNotReadIsNull()
        {
            FakeMemoryClient noField = new();

            Assert.Null(await HgssSession.ReadRingAsync(noField, CancellationToken.None));
            Assert.Null(await HgssSession.ReadRegisteredContactsAsync(noField, CancellationToken.None));
            Assert.Null(await HgssSession.ReadPhoneGiftAsync(noField, 49, CancellationToken.None));
            Assert.Null(await HgssSession.ReadItemsPocketCountAsync(noField, 82, CancellationToken.None));
            Assert.Null(await HgssSession.ReadRodsInBagAsync(noField, CancellationToken.None));
            Assert.Null(await HgssSession.ReadRadioTowerClearedAsync(noField, CancellationToken.None));
            Assert.Null(await HgssSession.ReadEventFlagAsync(noField, 0x996, CancellationToken.None));
            Assert.Null(await HgssSession.ReadNationalDexAsync(noField, CancellationToken.None));
            Assert.Null(await HgssSession.ReadBugContestCaughtAsync(noField, CancellationToken.None));

            FakeMemoryClient badManager = FieldMemory();
            PlacePointer(badManager, FieldSystem + 0x114, 0x01000000);
            Assert.Null(await HgssSession.ReadRingAsync(badManager, CancellationToken.None));
        }
    }
}
