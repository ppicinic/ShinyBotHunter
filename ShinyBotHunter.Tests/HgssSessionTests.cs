using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.Tests
{
    // The offsets are docs/research/phone-stones.md's, written out so that a wrong member of the table fails here.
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

            FakeMemoryClient badManager = FieldMemory();
            PlacePointer(badManager, FieldSystem + 0x114, 0x01000000);
            Assert.Null(await HgssSession.ReadRingAsync(badManager, CancellationToken.None));
        }
    }
}
