using System;

namespace Flint.TestSupport
{
    /// <summary>Summary statistics of a set of timing samples, in milliseconds.</summary>
    public readonly struct PerfStats
    {
        /// <summary>Arithmetic mean.</summary>
        public readonly double Mean;
        /// <summary>50th percentile.</summary>
        public readonly double Median;
        /// <summary>95th percentile.</summary>
        public readonly double P95;
        /// <summary>99th percentile.</summary>
        public readonly double P99;

        private PerfStats(double mean, double median, double p95, double p99)
        {
            Mean = mean;
            Median = median;
            P95 = p95;
            P99 = p99;
        }

        /// <summary>Computes statistics with the nearest-rank percentile method.</summary>
        public static PerfStats From(double[] samples)
        {
            if (samples == null || samples.Length == 0) throw new ArgumentException("At least one sample is required.", nameof(samples));
            var sorted = (double[])samples.Clone();
            Array.Sort(sorted);
            var sum = 0.0;
            foreach (var s in sorted) sum += s;
            return new PerfStats(sum / sorted.Length, Rank(sorted, 50), Rank(sorted, 95), Rank(sorted, 99));
        }

        private static double Rank(double[] sorted, int percentile)
        {
            var rank = (percentile * sorted.Length + 99) / 100;
            return sorted[Math.Max(rank, 1) - 1];
        }

        /// <inheritdoc />
        public override string ToString() => $"mean={Mean:F4} ms, median={Median:F4} ms, p95={P95:F4} ms, p99={P99:F4} ms";
    }
}
