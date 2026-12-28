using ShinyBotHunter.Games.Hgss;

namespace ShinyBotHunter.Tests
{
    // The offsets are docs/research/phone-stones.md's, written out so that a wrong member of the table fails here.
    public class HgssSessionTests
    {
        private const uint Anchor = 0x021D4158;
        private const uint FieldSystem = 0x02300000;
        private const uint RingManager = 0x02310000;
        private const uint SaveData = 0x02320000;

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
            memory.Place(SaveData + 0xBAF0 + 0x60C, [.. registered, .. Enumerable.Repeat((byte)0xFF, 75 - registered.Length)]);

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
        [InlineData(0x40, true)]
        [InlineData(0xBF, false)]
        public async Task ReadRadioTowerClearedAsync_ReadsItsBit(byte flags, bool cleared)
        {
            FakeMemoryClient memory = FieldMemory();
            memory.Place(SaveData + 0x10EC, [flags]);

            Assert.Equal(cleared, await HgssSession.ReadRadioTowerClearedAsync(memory, CancellationToken.None));
        }

        [Fact]
        public async Task AChainThatDoesNotReadIsNull()
        {
            FakeMemoryClient noField = new();

            Assert.Null(await HgssSession.ReadRingAsync(noField, CancellationToken.None));
            Assert.Null(await HgssSession.ReadRegisteredContactsAsync(noField, CancellationToken.None));
            Assert.Null(await HgssSession.ReadPhoneGiftAsync(noField, 49, CancellationToken.None));
            Assert.Null(await HgssSession.ReadItemsPocketCountAsync(noField, 82, CancellationToken.None));
            Assert.Null(await HgssSession.ReadRadioTowerClearedAsync(noField, CancellationToken.None));

            FakeMemoryClient badManager = FieldMemory();
            PlacePointer(badManager, FieldSystem + 0x114, 0x01000000);
            Assert.Null(await HgssSession.ReadRingAsync(badManager, CancellationToken.None));
        }
    }
}
