using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Macro;

namespace ShinyBotHunter.Tests
{
    // Macros are hand-edited text, so a typo, a duplicate name or a reference to a missing macro shows only when a hunt
    // runs it; loading the registry catches all three.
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
        [InlineData(GameFlavor.DP, "SwitchToPartySlotTwo")]
        [InlineData(GameFlavor.DP, "SwitchToPartySlotThree")]
        [InlineData(GameFlavor.DP, "SwitchToPartySlotFour")]
        [InlineData(GameFlavor.DP, "SwitchToPartySlotFive")]
        [InlineData(GameFlavor.DP, "SwitchToPartySlotSix")]
        [InlineData(GameFlavor.Pt, "SoftReset")]
        [InlineData(GameFlavor.Pt, "ContinueGame")]
        [InlineData(GameFlavor.Pt, "ContinueGameWithRandom")]
        [InlineData(GameFlavor.Pt, "SelectStarterTurtwig")]
        [InlineData(GameFlavor.Pt, "SelectStarterChimchar")]
        [InlineData(GameFlavor.Pt, "SelectStarterPiplup")]
        [InlineData(GameFlavor.Pt, "SaveGame")]
        [InlineData(GameFlavor.Pt, "SwitchToPartySlotTwo")]
        [InlineData(GameFlavor.Pt, "SwitchToPartySlotThree")]
        [InlineData(GameFlavor.Pt, "SwitchToPartySlotFour")]
        [InlineData(GameFlavor.Pt, "SwitchToPartySlotFive")]
        [InlineData(GameFlavor.Pt, "SwitchToPartySlotSix")]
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

        // Diamond's chain to YES, the scene and the starter's macro joined as the steps send them, is one box longer
        // for a boy: Dawn's line takes two boxes (research doc, "Diamond and Pearl: one list per gender (T5c)").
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

        [Theory]
        [InlineData("Up")]
        [InlineData("Left")]
        [InlineData("Down")]
        [InlineData("Right")]
        public void DpSpinMacros_AreATapThenFiveFrames(string direction)
        {
            Assert.Equal($"T.{direction};W.5", MacroRegistry.Instance.GetMacro(GameFlavor.DP, "Spin" + direction));
        }

        [Fact]
        public void DpBattleRun_WaitsTwentyFramesThenTouchesRun()
        {
            Assert.Equal("W.20;S.128.170.3", MacroRegistry.Instance.GetMacro(GameFlavor.DP, "BattleRun"));
        }

        [Fact]
        public void DpMashB_HoldsTwoFramesInFour()
        {
            Assert.Equal("H.B.3;W.1", MacroRegistry.Instance.GetMacro(GameFlavor.DP, "MashB"));
        }

        [Theory]
        [InlineData(0, 3, "M.Right.147.35450736:H.B.1;M.Left.141.35450736")]
        [InlineData(3, 0, "M.Up.841.35450744:H.B.1;M.Down.847.35450744")]
        public void DpRunMacro_JoinsTheHoldToTheFirstMove(int yRange, int xRange, string expected)
        {
            string macro = RunEncounterEvent.RunMacro(DpptPointerService.Dp, GameFlavor.DP, new EncounterParams(EncounterType.Run, yRange, xRange), 144, 844);

            Assert.Equal(expected, macro);
        }

        [Theory]
        [InlineData("SpinUp", "T.Up;W.5")]
        [InlineData("SpinLeft", "T.Left;W.5")]
        [InlineData("SpinDown", "T.Down;W.5")]
        [InlineData("SpinRight", "T.Right;W.5")]
        [InlineData("RunHold", "H.B.1")]
        [InlineData("MashB", "H.B.3;W.1")]
        [InlineData("BattleRun", "W.25;S.128.170.3")]
        public void PtWildMacros_AreTheMeasuredStrings(string name, string expected)
        {
            Assert.Equal(expected, MacroRegistry.Instance.GetMacro(GameFlavor.Pt, name));
        }

        [Theory]
        [InlineData(0, 3, "M.Right.147.35413220:H.B.1;M.Left.141.35413220")]
        [InlineData(3, 0, "M.Up.841.35413228:H.B.1;M.Down.847.35413228")]
        public void PtRunMacro_JoinsTheHoldToTheFirstMove(int yRange, int xRange, string expected)
        {
            string macro = RunEncounterEvent.RunMacro(DpptPointerService.Pt, GameFlavor.Pt, new EncounterParams(EncounterType.Run, yRange, xRange), 144, 844);

            Assert.Equal(expected, macro);
        }

        [Theory]
        [InlineData("Two", "S.192.32.3")]
        [InlineData("Three", "S.64.72.3")]
        [InlineData("Four", "S.192.80.3")]
        [InlineData("Five", "S.64.120.3")]
        [InlineData("Six", "S.192.128.3")]
        public void DpptSwitchMacros_AreTheMeasuredOnes(string slot, string cell)
        {
            string expected = $"W.25;S.216.170.3;W.80;{cell};W.20;S.128.80.3";

            Assert.Equal(expected, MacroRegistry.Instance.GetMacro(GameFlavor.DP, "SwitchToPartySlot" + slot));
            Assert.Equal(expected, MacroRegistry.Instance.GetMacro(GameFlavor.Pt, "SwitchToPartySlot" + slot));
        }
    }
}
