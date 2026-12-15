using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;

namespace ShinyBotHunter.Tests
{
    public class EventConfigFileTests
    {
        private static string WriteTemp(string json)
        {
            string path = Path.Combine(Path.GetTempPath(), $"EventConfig-{Guid.NewGuid():N}.json");
            File.WriteAllText(path, json);
            return path;
        }

        [Fact]
        public void MissingFileThrowsFileNotFoundWithTheGivenMessage()
        {
            string path = Path.Combine(Path.GetTempPath(), $"NoSuchEventConfig-{Guid.NewGuid():N}.json");

            var ex = Assert.Throws<FileNotFoundException>(() => EventConfigFile.Read<WishmakerJirachiConfig>(path, "not here"));

            Assert.Equal("not here", ex.Message);
            Assert.Equal(path, ex.FileName);
        }

        [Fact]
        public void CommentsTrailingCommasAndAnyCaseAreRead()
        {
            string path = WriteTemp("{ // note\n \"MINPLAYMS\": 3000, }");
            try
            {
                var config = EventConfigFile.Read<WishmakerJirachiConfig>(path, "not here");

                Assert.Equal(3000, config.MinPlayMs);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void AbsentKeyKeepsItsDefault()
        {
            string path = WriteTemp("{ // note\n \"MINPLAYMS\": 3000, }");
            try
            {
                var config = EventConfigFile.Read<WishmakerJirachiConfig>(path, "not here");

                Assert.Equal(20000, config.MaxPlayMs);
                Assert.Equal("ContinueGame", config.ContinueMacro);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void UnknownKeyIsIgnored()
        {
            string path = WriteTemp("{ \"noSuchKey\": 1 }");
            try
            {
                EventConfigFile.Read<WishmakerJirachiConfig>(path, "not here");
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void MalformedJsonIsRejectedNamingThePath()
        {
            string path = WriteTemp("{ \"minPlayMs\": }");
            try
            {
                var ex = Assert.Throws<InvalidOperationException>(() => EventConfigFile.Read<WishmakerJirachiConfig>(path, "not here"));

                Assert.StartsWith($"{path}: ", ex.Message);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void NullFileIsRejectedNamingThePath()
        {
            string path = WriteTemp("null");
            try
            {
                var ex = Assert.Throws<InvalidOperationException>(() => EventConfigFile.Read<WishmakerJirachiConfig>(path, "not here"));

                Assert.Equal($"{path}: the file holds no settings.", ex.Message);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void EveryConfigNamesItselfWhenItsFileIsMissing()
        {
            string path = Path.Combine(Path.GetTempPath(), $"NoSuchEventConfig-{Guid.NewGuid():N}.json");

            Assert.StartsWith("Egg hunt config not found at", Assert.Throws<FileNotFoundException>(() => EggHuntConfig.Load(path)).Message);
            Assert.StartsWith("Pickup config not found at", Assert.Throws<FileNotFoundException>(() => PickupConfig.Load(path)).Message);
            Assert.StartsWith("Primo egg config not found at", Assert.Throws<FileNotFoundException>(() => PrimoEggConfig.Load(path)).Message);
            Assert.StartsWith("Starter hunt config not found at", Assert.Throws<FileNotFoundException>(() => StarterHuntConfig.Load(path)).Message);
            Assert.StartsWith("Static encounter config not found at", Assert.Throws<FileNotFoundException>(() => StaticEncounterConfig.Load(path)).Message);
            Assert.StartsWith("Wishmaker Jirachi config not found at", Assert.Throws<FileNotFoundException>(() => WishmakerJirachiConfig.Load(path)).Message);
        }

        [Fact]
        public void EveryConfigNamesItsPathWhenItsJsonIsMalformed()
        {
            string path = WriteTemp("{ \"hatchLow\": }");
            try
            {
                Assert.StartsWith($"{path}: ", Assert.Throws<InvalidOperationException>(() => EggHuntConfig.Load(path)).Message);
                Assert.StartsWith($"{path}: ", Assert.Throws<InvalidOperationException>(() => PickupConfig.Load(path)).Message);
                Assert.StartsWith($"{path}: ", Assert.Throws<InvalidOperationException>(() => PrimoEggConfig.Load(path)).Message);
                Assert.StartsWith($"{path}: ", Assert.Throws<InvalidOperationException>(() => StarterHuntConfig.Load(path)).Message);
                Assert.StartsWith($"{path}: ", Assert.Throws<InvalidOperationException>(() => StaticEncounterConfig.Load(path)).Message);
                Assert.StartsWith($"{path}: ", Assert.Throws<InvalidOperationException>(() => WishmakerJirachiConfig.Load(path)).Message);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ShippedTogepiEggConfigLoads()
        {
            EggHuntConfig.Load(Path.Combine(RepoPaths.AppProject, EggHuntConfig.DefaultPath));
        }
    }
}
