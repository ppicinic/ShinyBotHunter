using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents.StarterHunt;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Tests
{
    public class StarterSaveFilesTests
    {
        // Only the context and the BizHawk folder go into the path; the rest is never touched.
        private static string SaveRamFileFor(ConsoleType console, string sourceGameName)
        {
            var context = new GameContext { SourceGameName = sourceGameName, GameId = 3, ConsoleType = console };
            return new StarterSaveFiles(null!, context, null!, null!, null!, null!, @"X:\ROMs\", @"X:\BizHawk", NullLogger<StarterSaveFiles>.Instance).SaveRamFile;
        }

        [Fact]
        public void SaveRamFileIsInBizHawksFolderForTheConsole()
        {
            Assert.Equal(@"X:\BizHawk\NDS\SaveRAM\Platinum3.SaveRAM", SaveRamFileFor(ConsoleType.DS, "Platinum"));
            Assert.Equal(@"X:\BizHawk\GBA\SaveRAM\Sapphire3.SaveRAM", SaveRamFileFor(ConsoleType.GBA, "Sapphire"));
        }
    }
}
