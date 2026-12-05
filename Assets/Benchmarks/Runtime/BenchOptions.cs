using System;
using System.Globalization;

namespace Flint.Benchmarks
{
    /// <summary>
    /// What a benchmark player measures, from its command line: <c>-flintBenchOut</c>, <c>-flintBenchFrames</c>,
    /// <c>-flintBenchWarmup</c>, <c>-flintBenchSettle</c>, <c>-flintBenchCounts 1000,10000</c>, <c>-flintBenchPaths c1,c2,flintA</c>,
    /// <c>-flintBenchScenario mixed</c> and <c>-flintBenchRun 2</c>. Run number n starts with the n-th path.
    /// </summary>
    public sealed class BenchOptions
    {
        /// <summary>
        /// The ways of drawing: naive SpriteRenderers, optimized SpriteRenderers, a hand written job and mesh, Flint's
        /// mesh path and Flint's instancing path.
        /// </summary>
        public static readonly string[] AllPaths = { "c0", "c1", "c2", "flintA", "flintB", "flintC" };

        private static readonly int[] AllCounts = { 1000, 5000, 10000, 25000, 50000, 100000 };

        /// <summary>The result file.</summary>
        public string Output { get; private set; }
        /// <summary>Frames measured per case.</summary>
        public int Frames { get; private set; }
        /// <summary>Frames run before measuring.</summary>
        public int Warmup { get; private set; }
        /// <summary>Seconds the player waits after starting before it measures anything.</summary>
        public int SettleSeconds { get; private set; }
        /// <summary>Which independent run this is, from 1.</summary>
        public int Run { get; private set; }
        /// <summary>The scene: <c>sprites</c>, all moving, or <c>mixed</c> (<see cref="BenchWorld"/>).</summary>
        public string Scenario { get; private set; }
        /// <summary>Sprite counts.</summary>
        public int[] Counts { get; private set; }
        /// <summary>Paths, in the order they are measured.</summary>
        public string[] Paths { get; private set; }

        /// <summary>Reads the arguments. Throws <see cref="ArgumentException"/> for what cannot be measured.</summary>
        public static BenchOptions Parse(string[] arguments, string defaultOutput)
        {
            if (arguments == null) throw new ArgumentNullException(nameof(arguments));
            var counts = Value(arguments, "-flintBenchCounts");
            var paths = Value(arguments, "-flintBenchPaths");
            var options = new BenchOptions
            {
                Output = Value(arguments, "-flintBenchOut") ?? defaultOutput,
                Frames = Number(arguments, "-flintBenchFrames", 300),
                Warmup = Number(arguments, "-flintBenchWarmup", 60),
                SettleSeconds = Number(arguments, "-flintBenchSettle", 5),
                Run = Number(arguments, "-flintBenchRun", 1),
                Scenario = Value(arguments, "-flintBenchScenario") ?? "sprites",
                Counts = counts == null ? (int[])AllCounts.Clone() : Array.ConvertAll(counts.Split(','), Positive),
                Paths = paths == null ? (string[])AllPaths.Clone() : paths.Split(','),
            };
            if (options.Scenario != "sprites" && options.Scenario != "mixed")
                throw new ArgumentException($"There is no scenario '{options.Scenario}'.", nameof(arguments));
            foreach (var path in options.Paths)
                if (Array.IndexOf(AllPaths, path) < 0) throw new ArgumentException($"There is no path '{path}'.", nameof(arguments));
            var turned = new string[options.Paths.Length];
            for (var i = 0; i < turned.Length; i++) turned[i] = options.Paths[(i + options.Run - 1) % turned.Length];
            options.Paths = turned;
            return options;
        }

        /// <summary>
        /// The same arguments from a page address, for the Web, which has no command line:
        /// <c>?flintBenchCounts=1000,10000&amp;flintBenchRun=2</c>.
        /// </summary>
        public static string[] ArgumentsFromUrl(string url)
        {
            if (url == null) throw new ArgumentNullException(nameof(url));
            var arguments = new System.Collections.Generic.List<string>();
            var query = url.IndexOf('?');
            if (query < 0) return arguments.ToArray();
            foreach (var part in url.Substring(query + 1).Split('&'))
            {
                var at = part.IndexOf('=');
                if (at < 0 || !part.StartsWith("flintBench", StringComparison.Ordinal)) continue;
                arguments.Add("-" + part.Substring(0, at));
                arguments.Add(Uri.UnescapeDataString(part.Substring(at + 1)));
            }

            return arguments.ToArray();
        }

        private static string Value(string[] arguments, string name)
        {
            var at = Array.IndexOf(arguments, name);
            return at >= 0 && at + 1 < arguments.Length ? arguments[at + 1] : null;
        }

        private static int Number(string[] arguments, string name, int fallback)
        {
            var value = Value(arguments, name);
            return value == null ? fallback : Positive(value);
        }

        private static int Positive(string value) =>
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number > 0
                ? number
                : throw new ArgumentException($"'{value}' is not a positive number.");
    }
}
