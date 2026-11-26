using System;

namespace Flint.Benchmarks
{
    /// <summary>Median and tail percentiles of a sample series, nearest-rank method (same as the test perf gate).</summary>
    public readonly struct SampleStats
    {
        /// <summary>50th percentile.</summary>
        public readonly double Median;
        /// <summary>95th percentile.</summary>
        public readonly double P95;
        /// <summary>99th percentile.</summary>
        public readonly double P99;

        private SampleStats(double median, double p95, double p99)
        {
            Median = median;
            P95 = p95;
            P99 = p99;
        }

        /// <summary>Computes the statistics of the first <paramref name="count"/> samples; NaN when there are none.</summary>
        public static SampleStats From(double[] samples, int count)
        {
            if (samples == null) throw new ArgumentNullException(nameof(samples));
            if ((uint)count > (uint)samples.Length) throw new ArgumentOutOfRangeException(nameof(count));
            if (count == 0) return new SampleStats(double.NaN, double.NaN, double.NaN);
            var sorted = new double[count];
            Array.Copy(samples, sorted, count);
            Array.Sort(sorted);
            return new SampleStats(Rank(sorted, 50), Rank(sorted, 95), Rank(sorted, 99));
        }

        private static double Rank(double[] sorted, int percentile)
        {
            var rank = (percentile * sorted.Length + 99) / 100;
            return sorted[Math.Max(rank, 1) - 1];
        }
    }
}
