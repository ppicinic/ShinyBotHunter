using Xunit.Sdk;

namespace ShinyBotHunter.Tests
{
    public class BaselineTests
    {
        private static readonly HashSet<string> None = new(StringComparer.Ordinal);

        [Fact]
        public void Update_NewLine_IsRefusedAndNothingWritten()
        {
            var dir = Directory.CreateTempSubdirectory();
            var path = Path.Combine(dir.FullName, "T.txt");
            File.WriteAllText(path, "a\n");

            var ex = Assert.Throws<FailException>(() => Baseline.Check(dir.FullName, true, "T", [("a", "why a"), ("b", "why b")], None));

            Assert.Contains("`b`", ex.Message);
            Assert.Contains("by hand", ex.Message);
            Assert.Contains("why b", ex.Message);
            Assert.Equal("a\n", File.ReadAllText(path));
            dir.Delete(true);
        }

        [Fact]
        public void Update_StaleLine_IsRemoved()
        {
            var dir = Directory.CreateTempSubdirectory();
            var path = Path.Combine(dir.FullName, "T.txt");
            File.WriteAllText(path, "a\nb\n");

            Baseline.Check(dir.FullName, true, "T", [("a", "why a")], None);

            Assert.Equal("a\n", File.ReadAllText(path));
            dir.Delete(true);
        }

        [Fact]
        public void Update_StaleAndNewLine_WritesNothing()
        {
            var dir = Directory.CreateTempSubdirectory();
            var path = Path.Combine(dir.FullName, "T.txt");
            File.WriteAllText(path, "a\nb\n");

            var ex = Assert.Throws<FailException>(() => Baseline.Check(dir.FullName, true, "T", [("a", "why a"), ("c", "why c")], None));

            Assert.Contains("`c`", ex.Message);
            Assert.Equal("a\nb\n", File.ReadAllText(path));
            dir.Delete(true);
        }

        [Fact]
        public void Update_RaisedCount_IsRefused()
        {
            var dir = Directory.CreateTempSubdirectory();
            var path = Path.Combine(dir.FullName, "T.txt");
            File.WriteAllText(path, "X.cs 5\n");

            var ex = Assert.Throws<FailException>(() =>
                Baseline.Check(dir.FullName, true, "T", [("X.cs 7", "X.cs has 7 comment lines; the limit is 5")], None));

            Assert.Contains("`X.cs 7`", ex.Message);
            Assert.Contains("has 7 comment lines; the limit is 5", ex.Message);
            Assert.Equal("X.cs 5\n", File.ReadAllText(path));
            dir.Delete(true);
        }

        [Fact]
        public void Update_LoweredCount_IsWritten()
        {
            var dir = Directory.CreateTempSubdirectory();
            var path = Path.Combine(dir.FullName, "T.txt");
            File.WriteAllText(path, "X.cs 5\nY.cs 4\n");

            Baseline.Check(dir.FullName, true, "T", [("X.cs 3", "lowered"), ("Y.cs 4", "same")], new HashSet<string>(StringComparer.Ordinal) { "X.cs 3" });

            Assert.Equal("X.cs 3\nY.cs 4\n", File.ReadAllText(path));
            dir.Delete(true);
        }

        [Fact]
        public void Update_NewKeyAboveAllowance_IsRefused()
        {
            var dir = Directory.CreateTempSubdirectory();
            var path = Path.Combine(dir.FullName, "T.txt");
            File.WriteAllText(path, "Y.cs 4\n");

            var ex = Assert.Throws<FailException>(() =>
                Baseline.Check(dir.FullName, true, "T", [("Y.cs 4", "same"), ("Z.cs 3", "Z.cs has 3 comment lines; the limit is 2")], None));

            Assert.Contains("`Z.cs 3`", ex.Message);
            Assert.Equal("Y.cs 4\n", File.ReadAllText(path));
            dir.Delete(true);
        }

        [Fact]
        public void Compare_NewAndStaleLines_BothFail()
        {
            var dir = Directory.CreateTempSubdirectory();
            var path = Path.Combine(dir.FullName, "T.txt");
            File.WriteAllText(path, "a\n");

            var ex = Assert.Throws<FailException>(() => Baseline.Check(dir.FullName, false, "T", [("b", "why b")], None));

            Assert.Contains("b: why b", ex.Message);
            Assert.Contains("`a` is in Baselines/T.txt but is no longer a violation", ex.Message);
            Assert.Equal("a\n", File.ReadAllText(path));
            dir.Delete(true);
        }
    }
}
