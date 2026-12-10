using ShinyBotHunter.Macro;

namespace ShinyBotHunter.Tests
{
    /// <summary>
    /// Compiles every macro on disk.
    ///
    /// Macros are recorded by hand and edited as text, so a typo, a duplicate name or a reference to
    /// a macro that no longer exists is easy to introduce and invisible until a hunt runs the broken
    /// one -- by which point the emulator is mashing buttons against the wrong screen. Loading the
    /// registry is enough to catch all three.
    /// </summary>
    [Collection("macro-registry")]
    public class MacroTests
    {
        public MacroTests()
        {
            // MacroRegistry resolves its config path against the working directory and caches after
            // first use, so this has to happen before anything touches Instance.
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        [Theory]
        [InlineData(GameFlavor.HGSS, "ContinueGame")]
        [InlineData(GameFlavor.HGSS, "SoftReset")]
        [InlineData(GameFlavor.HGSS, "CreateNewSave")]
        [InlineData(GameFlavor.RS, "ContinueGame")]
        [InlineData(GameFlavor.RS, "ContinueGameWithRandom")]
        [InlineData(GameFlavor.RS, "SoftReset")]
        [InlineData(GameFlavor.RS, "CreateNewSave")]
        [InlineData(GameFlavor.RS, "CreateNewSavePart1")]
        [InlineData(GameFlavor.RS, "CreateNewSavePart2")]
        [InlineData(GameFlavor.RS, "SetOTName")]
        [InlineData(GameFlavor.RS, "SelectStarterTreecko")]
        [InlineData(GameFlavor.RS, "SelectStarterTorchic")]
        [InlineData(GameFlavor.RS, "SelectStarterMudkip")]
        [InlineData(GameFlavor.RS, "MashB")]
        [InlineData(GameFlavor.RS, "SaveGame")]
        [InlineData(GameFlavor.DP, "SoftReset")]
        [InlineData(GameFlavor.DP, "ContinueGame")]
        [InlineData(GameFlavor.DP, "ContinueGameWithRandom")]
        [InlineData(GameFlavor.DP, "SaveGame")]
        [InlineData(GameFlavor.DP, "SceneToStarterPickBoy")]
        [InlineData(GameFlavor.DP, "SceneToStarterPickGirl")]
        [InlineData(GameFlavor.DP, "SelectStarterTurtwig")]
        [InlineData(GameFlavor.DP, "SelectStarterChimchar")]
        [InlineData(GameFlavor.DP, "SelectStarterPiplup")]
        [InlineData(GameFlavor.DP, "NewGameIntroToGender")]
        [InlineData(GameFlavor.DP, "NewGameQuestion")]
        [InlineData(GameFlavor.DP, "NewGameGenderToName")]
        [InlineData(GameFlavor.DP, "NewGameNameToRival")]
        [InlineData(GameFlavor.DP, "NewGameRivalToBedroom")]
        [InlineData(GameFlavor.Pt, "SoftReset")]
        [InlineData(GameFlavor.Pt, "ContinueGame")]
        [InlineData(GameFlavor.Pt, "ContinueGameWithRandom")]
        [InlineData(GameFlavor.Pt, "SelectStarterTurtwig")]
        [InlineData(GameFlavor.Pt, "SelectStarterChimchar")]
        [InlineData(GameFlavor.Pt, "SelectStarterPiplup")]
        [InlineData(GameFlavor.Pt, "SaveGame")]
        public void EveryExpectedMacroCompiles(GameFlavor flavor, string name)
        {
            string macro = MacroRegistry.Instance.GetMacro(flavor, name);

            Assert.False(string.IsNullOrWhiteSpace(macro), $"{flavor}/{name} compiled to nothing.");
        }

        [Fact]
        public void CompositeMacros_InlineTheirParts()
        {
            string composite = MacroRegistry.Instance.GetMacro(GameFlavor.RS, "CreateNewSave");
            string part1 = MacroRegistry.Instance.GetMacro(GameFlavor.RS, "CreateNewSavePart1");
            string name = MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SetOTName");

            // A composite is its parts spliced together, so it must be longer than any one of them
            // and must actually contain them -- a silently empty splice would still "compile".
            Assert.Contains(part1, composite);
            Assert.Contains(name, composite);
        }

        [Fact]
        public void RsSoftReset_UsesTheGbaComboNotTheDsOne()
        {
            string macro = MacroRegistry.Instance.GetMacro(GameFlavor.RS, "SoftReset");

            Assert.Contains("A", macro);
            Assert.Contains("Select", macro);
            // L and R are the DS combo; pressing them on GBA would not reset anything.
            Assert.DoesNotContain(".L.", macro);
            Assert.DoesNotContain(".R.", macro);
        }

        [Theory]
        [InlineData(GameFlavor.DP)]
        [InlineData(GameFlavor.Pt)]
        public void DpptContinueWithRandom_IsContinueGameWithTheRandomWaitBeforeTheLoadPress(GameFlavor flavor)
        {
            string continueGame = MacroRegistry.Instance.GetMacro(flavor, "ContinueGame");
            string withRandom = MacroRegistry.Instance.GetMacro(flavor, "ContinueGameWithRandom");

            Assert.Equal(continueGame, withRandom.Replace("W.R[0,120];", ""));
            // The random wait sits directly before the last A, the CONTINUE press that loads the save.
            string afterRandom = withRandom[(withRandom.IndexOf("W.R[0,120];") + "W.R[0,120];".Length)..];
            Assert.StartsWith("H.A.4;", afterRandom);
            Assert.DoesNotContain("H.A.4", afterRandom["H.A.4;".Length..]);
        }

        // Diamond's chain to YES, the scene and the starter's macro joined as the steps send them, is one box longer for a
        // boy: Dawn's line takes two boxes (research doc, "Diamond and Pearl: one list per gender (T5c)"). The step up, then
        // A only, ending on YES with nothing after it.
        [Theory]
        [InlineData("Turtwig", 0)]
        [InlineData("Chimchar", 1)]
        [InlineData("Piplup", 2)]
        public void DpSceneAndSelectStarter_BoyHasOneBoxMoreThanGirl(string starter, int rights)
        {
            foreach (var (gender, a) in new[] { ("Girl", 28), ("Boy", 29) })
            {
                string[] steps = (MacroRegistry.Instance.GetMacro(GameFlavor.DP, "SceneToStarterPick" + gender) + ";"
                    + MacroRegistry.Instance.GetMacro(GameFlavor.DP, "SelectStarter" + starter)).Split(';');

                Assert.Equal(["W.5", "H.Up.12"], steps[..2]);
                Assert.Equal("H.A.4", steps[^1]);
                Assert.Equal(1, steps.Count(s => s == "H.Up.12"));
                Assert.Equal(a, steps.Count(s => s == "H.A.4"));
                Assert.Equal(rights, steps.Count(s => s == "H.Right.4"));
                Assert.All(steps.Where(s => !s.StartsWith("W.")), s => Assert.Contains(s, new[] { "H.Up.12", "H.A.4", "H.Right.4" }));
            }
        }
    }
}
