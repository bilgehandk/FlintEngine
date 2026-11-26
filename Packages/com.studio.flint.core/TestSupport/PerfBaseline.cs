using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Flint.TestSupport
{
    /// <summary>Per-platform performance baselines stored as JSON under <c>Perf/baselines</c>.</summary>
    [Serializable]
    public sealed class PerfBaseline
    {
        /// <summary>One measured benchmark.</summary>
        [Serializable]
        public sealed class Entry
        {
            /// <summary>Benchmark name.</summary>
            public string name;
            /// <summary>Median in milliseconds.</summary>
            public double medianMs;
            /// <summary>95th percentile in milliseconds.</summary>
            public double p95Ms;
            /// <summary>99th percentile in milliseconds.</summary>
            public double p99Ms;
        }

        /// <summary>All benchmarks of one platform, sorted by name.</summary>
        public List<Entry> entries = new List<Entry>();

        /// <summary>Largest accepted slowdown relative to the baseline median.</summary>
        public const double AllowedRegression = 0.10;

        /// <summary>Returns the entry with the given name, or null.</summary>
        public Entry Find(string name) => entries.Find(e => e.name == name);

        /// <summary>Adds or replaces an entry.</summary>
        public void Put(string name, PerfStats stats)
        {
            entries.RemoveAll(e => e.name == name);
            entries.Add(new Entry { name = name, medianMs = stats.Median, p95Ms = stats.P95, p99Ms = stats.P99 });
            entries.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        }

        /// <summary>
        /// Returns a failure message when <paramref name="stats"/> breaks the budget or regresses
        /// against <paramref name="baseline"/>; otherwise null. A missing baseline only checks the budget.
        /// </summary>
        public static string Judge(string name, PerfStats stats, double budgetMs, Entry baseline)
        {
            if (stats.Median > budgetMs)
                return $"{name}: median {stats.Median:F4} ms exceeds the budget of {budgetMs:F4} ms.";
            if (baseline != null && stats.Median > baseline.medianMs * (1 + AllowedRegression))
                return $"{name}: median {stats.Median:F4} ms regressed more than {AllowedRegression:P0} against the baseline {baseline.medianMs:F4} ms.";
            return null;
        }

        /// <summary>Loads a baseline file, returning an empty baseline when it does not exist.</summary>
        public static PerfBaseline Load(string path) =>
            File.Exists(path) ? JsonUtility.FromJson<PerfBaseline>(File.ReadAllText(path)) : new PerfBaseline();

        /// <summary>Writes the baseline file, creating its folder.</summary>
        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(this, true) + "\n");
        }
    }
}
