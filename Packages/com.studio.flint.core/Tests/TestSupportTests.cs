using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class TestSupportTests
    {
        private static object sink;

        [Test]
        public void AllocAssert_Count_DetectsAllocations()
        {
            // Positive control: without it a broken counter would make every zero-alloc test pass.
            Action allocate = () => sink = new byte[128];
            allocate();
            Assert.AreEqual(50, AllocAssert.Count(allocate, 50));
        }

        [Test]
        public void AllocAssert_Count_IsZeroForCleanAction()
        {
            var x = 0;
            Action clean = () => x++;
            clean();
            Assert.AreEqual(0, AllocAssert.Count(clean, 50));
        }

        [Test]
        public void PerfStats_From_UsesNearestRankPercentiles()
        {
            var samples = new double[100];
            for (var i = 0; i < 100; i++) samples[i] = 100 - i;
            var stats = PerfStats.From(samples);
            Assert.AreEqual(50.5, stats.Mean, 1e-9);
            Assert.AreEqual(50, stats.Median);
            Assert.AreEqual(95, stats.P95);
            Assert.AreEqual(99, stats.P99);
        }

        [Test]
        public void PerfStats_From_SingleSampleAndEmpty()
        {
            Assert.AreEqual(3, PerfStats.From(new[] { 3.0 }).P99);
            Assert.Throws<ArgumentException>(() => PerfStats.From(new double[0]));
        }

        [TestCase(1.10, 2.0, 1.0, false)]
        [TestCase(1.11, 2.0, 1.0, true)]
        [TestCase(0.50, 2.0, 1.0, false)]
        [TestCase(2.50, 2.0, 3.0, true)]
        public void PerfBaseline_Judge_EnforcesBudgetAndRegression(double median, double budget, double baselineMs, bool fails)
        {
            var stats = PerfStats.From(new[] { median });
            var entry = new PerfBaseline.Entry { name = "x", medianMs = baselineMs };
            Assert.AreEqual(fails, PerfBaseline.Judge("x", stats, budget, entry) != null);
        }

        [Test]
        public void PerfBaseline_Judge_MissingBaselineOnlyChecksBudget()
        {
            Assert.IsNull(PerfBaseline.Judge("x", PerfStats.From(new[] { 1.0 }), 2, null));
        }

        [Test]
        public void PerfBaseline_Judge_MessagesTellRegressionFromBudget()
        {
            // tools/perf_gate.py measures a regression again, never a broken budget: it relies on these words.
            var stats = PerfStats.From(new[] { 3.0 });
            var entry = new PerfBaseline.Entry { name = "x", medianMs = 1 };
            StringAssert.IsMatch(@"^[^\n]*: median [\d.,]+ ms regressed more than [^\n]{1,8} against the baseline ",
                PerfBaseline.Judge("x", stats, 4, entry));
            var overBudget = PerfBaseline.Judge("x", stats, 2, entry);
            StringAssert.Contains("exceeds the budget", overBudget);
            StringAssert.DoesNotContain("regressed", overBudget);
        }

        [Test]
        public void PerfBaseline_SaveLoad_RoundTripsSortedEntries()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "flint-baseline-" + Guid.NewGuid(), "b.json");
            var baseline = new PerfBaseline();
            baseline.Put("b", PerfStats.From(new[] { 2.0 }));
            baseline.Put("a", PerfStats.From(new[] { 1.0 }));
            baseline.Put("b", PerfStats.From(new[] { 4.0 }));
            baseline.Save(path);
            try
            {
                var loaded = PerfBaseline.Load(path);
                Assert.AreEqual(2, loaded.entries.Count);
                Assert.AreEqual("a", loaded.entries[0].name);
                Assert.AreEqual(4.0, loaded.Find("b").medianMs);
                Assert.IsEmpty(PerfBaseline.Load(path + ".missing").entries);
            }
            finally
            {
                System.IO.Directory.Delete(System.IO.Path.GetDirectoryName(path), true);
            }
        }
    }
}
