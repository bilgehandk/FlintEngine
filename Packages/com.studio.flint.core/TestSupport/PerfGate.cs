using System;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using Unity.Burst;
using Unity.PerformanceTesting;
using UnityEngine;

namespace Flint.TestSupport
{
    /// <summary>
    /// Measures an action, reports it to the Unity Performance Testing package and enforces budget and baseline.
    /// Set the environment variable <c>FLINT_UPDATE_BASELINE=1</c> to record new baselines deliberately.
    /// </summary>
    public static class PerfGate
    {
        /// <summary>Platform key used for baseline file names.</summary>
        public static string PlatformKey =>
            $"{Application.platform}-{System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}".ToLowerInvariant();

        /// <summary>Runs the benchmark and asserts on the result.</summary>
        public static PerfStats Measure(string name, double budgetMs, Action action, int warmup = 20, int samples = 200)
        {
            for (var i = 0; i < warmup; i++) action();

            var group = new SampleGroup(name, SampleUnit.Millisecond);
            var values = new double[samples];
            var watch = new Stopwatch();
            for (var i = 0; i < samples; i++)
            {
                watch.Restart();
                action();
                watch.Stop();
                values[i] = watch.Elapsed.TotalMilliseconds;
                Unity.PerformanceTesting.Measure.Custom(group, values[i]);
            }

            var stats = PerfStats.From(values);
            TestContext.Progress.WriteLine($"FLINT_PERF {name}: {stats}");
            UnityEngine.Debug.Log($"FLINT_PERF {name}: {stats} (budget {budgetMs} ms)");

            // Without Burst the numbers are meaningless for budgets; correctness is covered elsewhere.
            if (!BurstCompiler.IsEnabled) Assert.Ignore("Performance gates only apply with Burst enabled.");

            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Perf", "baselines", PlatformKey + ".json"));
            var baseline = PerfBaseline.Load(path);
            var update = Environment.GetEnvironmentVariable("FLINT_UPDATE_BASELINE") == "1";
            var entry = update ? null : baseline.Find(name);

            var failure = PerfBaseline.Judge(name, stats, budgetMs, entry);
            Assert.IsNull(failure, failure);

            if (update)
            {
                baseline.Put(name, stats);
                baseline.Save(path);
            }
            else if (entry == null)
            {
                UnityEngine.Debug.LogWarning($"No baseline for '{name}' in {path}; only the budget was checked.");
            }

            return stats;
        }
    }
}
