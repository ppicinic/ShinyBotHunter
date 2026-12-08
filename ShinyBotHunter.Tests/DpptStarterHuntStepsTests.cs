using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Tests
{
    /// <summary>
    /// The save checks against the general blocks of the two spike saves, each put at 0x40000 in a 512KB file
    /// filled with 0xFF, as DpptSaveFileTests does.
    /// </summary>
    public class DpptStarterHuntStepsTests : IDisposable
    {
        private static readonly PokemonMetadataService Metadata = new(null!);

        private readonly string file = Path.Combine(Path.GetTempPath(), $"dppt-steps-{Guid.NewGuid()}.SaveRAM");

        public void Dispose() => File.Delete(file);

        private static DpptStarterHuntSteps Steps(GameFlavor flavor, string trainerName = "Spike", string gender = "Boy", string rivalName = "Barry")
        {
            var profile = flavor == GameFlavor.Pt ? DpptProfile.CreatePt(Metadata) : DpptProfile.CreateDp(Metadata);
            var entry = new StarterHuntEntry("copy", "Turtwig", "copy", false, "phase", trainerName, gender, rivalName);
            return new DpptStarterHuntSteps(new FakeBot(Task.CompletedTask, profile), entry);
        }

        private void WriteSpikeSave(GameFlavor flavor)
        {
            var save = new byte[512 * 1024];
            Array.Fill(save, (byte)0xFF);
            File.ReadAllBytes(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures",
                flavor == GameFlavor.Pt ? "pt-briefcase-general.bin" : "d-lakefront-general.bin")).CopyTo(save, 0x40000);
            File.WriteAllBytes(file, save);
        }

        private void WriteBlankSave()
        {
            var save = new byte[512 * 1024];
            Array.Fill(save, (byte)0xFF);
            File.WriteAllBytes(file, save);
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public void SaveDifference_TheSpikeSaveWithItsOwnNames_IsNull(GameFlavor flavor)
        {
            WriteSpikeSave(flavor);

            Assert.Null(Steps(flavor).SaveDifference(file));
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public void SaveDifference_TheSpikeSaveWithOtherNames_NamesWhatDiffers(GameFlavor flavor)
        {
            WriteSpikeSave(flavor);

            string? difference = Steps(flavor, trainerName: "Lucas", gender: "Girl").SaveDifference(file);

            Assert.Equal("trainer name \"Spike\", the entry has \"Lucas\"; gender boy, the entry has girl", difference);
        }

        [Fact]
        public void SaveDifference_BlankFile_SaysNoSave()
        {
            WriteBlankSave();

            Assert.Equal("the file holds no save", Steps(GameFlavor.DP).SaveDifference(file));
        }

        [Fact]
        public void SaveDifference_TheOtherFlavorsSave_SaysNoSave()
        {
            WriteSpikeSave(GameFlavor.Pt);

            Assert.Equal("the file holds no save", Steps(GameFlavor.DP).SaveDifference(file));
        }

        [Theory]
        [InlineData(GameFlavor.DP, GameFlavor.Pt, 51312)]
        [InlineData(GameFlavor.Pt, GameFlavor.DP, 28266)]
        [InlineData(GameFlavor.DP, GameFlavor.DP, 28266)]
        public void ReadTrainerId_ReadsBothLayouts(GameFlavor copy, GameFlavor save, int trainerId)
        {
            WriteSpikeSave(save);

            Assert.Equal((ushort)trainerId, Steps(copy).ReadTrainerId(file));
        }

        [Fact]
        public void ReadTrainerId_BlankFile_IsNull()
        {
            WriteBlankSave();

            Assert.Null(Steps(GameFlavor.Pt).ReadTrainerId(file));
        }

        [Fact]
        public async Task MakeSaveTakeStarterAndSaveAfterShiny_ThrowNamingTheirTasks()
        {
            var steps = Steps(GameFlavor.DP);

            Assert.Contains("#779", (await Assert.ThrowsAsync<NotSupportedException>(() => steps.MakeSaveAsync(CancellationToken.None))).Message);
            Assert.Contains("#780", (await Assert.ThrowsAsync<NotSupportedException>(() => steps.TakeStarterAsync(387, CancellationToken.None))).Message);
            Assert.Contains("#781", (await Assert.ThrowsAsync<NotSupportedException>(() => steps.SaveAfterShinyAsync(CancellationToken.None))).Message);
        }
    }
}
