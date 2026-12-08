using ShinyBotHunter.Macro;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tests
{
    /// <summary>
    /// Pins the DPPt SaveRAM reading against the general blocks of the two spike saves, each put at
    /// 0x40000 in a 512KB image filled with 0xFF, which is how a first save leaves the file.
    /// </summary>
    public class DpptSaveFileTests
    {
        private const int SecondCopy = 0x40000;
        private const int FooterSize = 20;

        private static byte[] Fixture(GameFlavor flavor) =>
            File.ReadAllBytes(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures",
                flavor == GameFlavor.Pt ? "pt-briefcase-general.bin" : "d-lakefront-general.bin"));

        private static byte[] Image(GameFlavor flavor)
        {
            var save = new byte[512 * 1024];
            Array.Fill(save, (byte)0xFF);
            Fixture(flavor).CopyTo(save, SecondCopy);
            return save;
        }

        private static int TrainerNameOffset(GameFlavor flavor) => flavor == GameFlavor.Pt ? 0x68 : 0x64;

        [Fact]
        public void ReadsTheDiamondSpikeSave()
        {
            Assert.Equal(new DpptSaveFile.Save((1, 1), "Spike", false, "Barry", 2, 28266), DpptSaveFile.Read(Image(GameFlavor.DP), GameFlavor.DP));
        }

        [Fact]
        public void ReadsThePlatinumSpikeSave()
        {
            Assert.Equal(new DpptSaveFile.Save((1, 1), "Spike", false, "Barry", 2, 51312), DpptSaveFile.Read(Image(GameFlavor.Pt), GameFlavor.Pt));
        }

        [Fact]
        public void TheSpikeSavesHaveFastText()
        {
            // Both spike saves were saved with TEXT SPEED set to FAST, so FAST is the value they hold.
            Assert.Equal(2, DpptSaveFile.FastTextSpeed);
            Assert.Equal(DpptSaveFile.FastTextSpeed, DpptSaveFile.Read(Image(GameFlavor.DP), GameFlavor.DP)!.TextSpeed);
            Assert.Equal(DpptSaveFile.FastTextSpeed, DpptSaveFile.Read(Image(GameFlavor.Pt), GameFlavor.Pt)!.TextSpeed);
        }

        [Fact]
        public void IgnoresTheBlankFirstCopy()
        {
            byte[] save = Image(GameFlavor.DP);
            int blockSize = Fixture(GameFlavor.DP).Length;

            // The blank copy's counter reads higher than the real one; only its missing magic rules it out.
            Assert.Equal(0xFFFFFFFFu, BitConverter.ToUInt32(save, blockSize - FooterSize));
            Assert.Equal(1u, BitConverter.ToUInt32(save, SecondCopy + blockSize - FooterSize));
            Assert.Equal("Spike", DpptSaveFile.Read(save, GameFlavor.DP)!.TrainerName);
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public void PrefersTheCopyWithTheHigherSaveCounter(GameFlavor flavor)
        {
            byte[] block = Fixture(flavor);
            // "Lucas" in the game's characters.
            byte[] lucas = [0x36, 0x01, 0x59, 0x01, 0x47, 0x01, 0x45, 0x01, 0x57, 0x01, 0xFF, 0xFF];
            lucas.CopyTo(block, TrainerNameOffset(flavor));

            byte[] save = Image(flavor);
            BitConverter.GetBytes(2u).CopyTo(block, block.Length - FooterSize);
            block.CopyTo(save, 0);
            DpptSaveFile.Save? newer = DpptSaveFile.Read(save, flavor);
            Assert.Equal(("Lucas", 2u), (newer!.TrainerName, newer.Counters.Save));

            BitConverter.GetBytes(0u).CopyTo(block, block.Length - FooterSize);
            block.CopyTo(save, 0);
            DpptSaveFile.Save? older = DpptSaveFile.Read(save, flavor);
            Assert.Equal(("Spike", 1u), (older!.TrainerName, older.Counters.Save));
        }

        // The two footers of a file saved three times on the emulator (task #781, "The save after a shiny"): the save
        // counter stays 1 and the block counter rises, (1, 2) in the copy at 0 and (1, 3) at 0x40000.
        [Theory]
        [InlineData(GameFlavor.DP,
            "01 00 00 00 02 00 00 00 00 c1 00 00 23 06 06 20 00 00 d2 3c", "01 00 00 00 03 00 00 00 00 c1 00 00 23 06 06 20 00 00 c8 2e")]
        [InlineData(GameFlavor.Pt,
            "01 00 00 00 02 00 00 00 2c cf 00 00 23 06 06 20 00 00 d6 f6", "01 00 00 00 03 00 00 00 2c cf 00 00 23 06 06 20 00 00 d6 64")]
        public void WithEqualSaveCountersPrefersTheHigherBlockCounter(GameFlavor flavor, string older, string newer)
        {
            byte[] block = Fixture(flavor);
            byte[] save = Image(flavor);
            // "Lucas" in the game's characters, in the copy at 0.
            byte[] lucas = [0x36, 0x01, 0x59, 0x01, 0x47, 0x01, 0x45, 0x01, 0x57, 0x01, 0xFF, 0xFF];
            lucas.CopyTo(block, TrainerNameOffset(flavor));
            block.CopyTo(save, 0);
            Convert.FromHexString(older.Replace(" ", "")).CopyTo(save, block.Length - FooterSize);
            Convert.FromHexString(newer.Replace(" ", "")).CopyTo(save, SecondCopy + block.Length - FooterSize);

            DpptSaveFile.Save? read = DpptSaveFile.Read(save, flavor);
            Assert.Equal(("Spike", (1u, 3u)), (read!.TrainerName, read.Counters));

            Convert.FromHexString(newer.Replace(" ", "")).CopyTo(save, block.Length - FooterSize);
            Convert.FromHexString(older.Replace(" ", "")).CopyTo(save, SecondCopy + block.Length - FooterSize);
            read = DpptSaveFile.Read(save, flavor);
            Assert.Equal(("Lucas", (1u, 3u)), (read!.TrainerName, read.Counters));
        }

        [Fact]
        public void ReadsTheGirlGender()
        {
            byte[] save = Image(GameFlavor.DP);
            save[SecondCopy + 0x7C] = 1;
            Assert.True(DpptSaveFile.Read(save, GameFlavor.DP)!.Girl);
        }

        [Fact]
        public void ABlankFileHasNoSave()
        {
            var blank = new byte[512 * 1024];
            Array.Fill(blank, (byte)0xFF);
            Assert.Null(DpptSaveFile.Read(blank, GameFlavor.DP));
            Assert.Null(DpptSaveFile.Read([], GameFlavor.DP));
        }

        [Fact]
        public void ReadingWithTheOtherFlavorFindsNoSave()
        {
            // The footer sits at the end of the flavor's block size, so the other layout misses it.
            Assert.Null(DpptSaveFile.Read(Image(GameFlavor.DP), GameFlavor.Pt));
            Assert.Null(DpptSaveFile.Read(Image(GameFlavor.Pt), GameFlavor.DP));
        }

        [Fact]
        public void MissingSaveFileIsNotAnError()
        {
            Assert.Null(DpptSaveFile.ReadFromFile(Path.Combine(Path.GetTempPath(), $"no-such-{Guid.NewGuid()}.SaveRAM"), GameFlavor.DP));
        }

        [Fact]
        public void ReadsASaveFromAFileOnDisk()
        {
            string path = Path.Combine(Path.GetTempPath(), $"dppt-save-{Guid.NewGuid()}.SaveRAM");
            try
            {
                File.WriteAllBytes(path, Image(GameFlavor.Pt));
                Assert.Equal((ushort)51312, DpptSaveFile.ReadFromFile(path, GameFlavor.Pt)!.TrainerId);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ASaveMatchingTheEntryHasNoDifference()
        {
            DpptSaveFile.Save save = DpptSaveFile.Read(Image(GameFlavor.DP), GameFlavor.DP)!;
            Assert.Null(DpptSaveFile.Difference(save, "Spike", false, "Barry"));
        }

        [Theory]
        [InlineData("name", "trainer name \"Spike\", the entry has \"Lucas\"")]
        [InlineData("gender", "gender boy, the entry has girl")]
        [InlineData("rival", "rival name \"Barry\", the entry has \"Rvl\"")]
        [InlineData("speed", "text speed 1, not fast (2)")]
        public void DifferenceNamesEachFieldThatDiffers(string field, string expected)
        {
            var save = new DpptSaveFile.Save((1, 1), "Spike", false, "Barry", field == "speed" ? 1 : 2, 28266);
            string? difference = DpptSaveFile.Difference(
                save,
                field == "name" ? "Lucas" : "Spike",
                field == "gender",
                field == "rival" ? "Rvl" : "Barry");
            Assert.Equal(expected, difference);
        }

        [Fact]
        public void DifferenceNamesEveryField()
        {
            var save = new DpptSaveFile.Save((1, 1), "Spike", false, "Barry", 1, 28266);
            Assert.Equal(
                "trainer name \"Spike\", the entry has \"Lucas\"; gender boy, the entry has girl; rival name \"Barry\", the entry has \"Rvl\"; text speed 1, not fast (2)",
                DpptSaveFile.Difference(save, "Lucas", true, "Rvl"));
        }
    }
}
