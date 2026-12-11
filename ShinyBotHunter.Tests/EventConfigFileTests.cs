using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Games;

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
    }
}
