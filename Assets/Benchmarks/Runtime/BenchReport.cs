using System;
using System.Globalization;
using System.Text;

namespace Flint.Benchmarks
{
    /// <summary>Where a benchmark ran. No name a person gave their device belongs here.</summary>
    public struct BenchEnvironment
    {
        /// <summary>The device model.</summary>
        public string Device;
        /// <summary>Operating system and version.</summary>
        public string Os;
        /// <summary>Processor.</summary>
        public string Cpu;
        /// <summary>Graphics processor.</summary>
        public string Gpu;
        /// <summary>Graphics API.</summary>
        public string Api;
        /// <summary>Unity version.</summary>
        public string Unity;
        /// <summary><c>macos</c>, <c>windows</c>, <c>android</c>, <c>ios</c> or <c>web</c>.</summary>
        public string Platform;
        /// <summary><c>Mono</c> or <c>IL2CPP</c>.</summary>
        public string Backend;
        /// <summary>Screen size and refresh rate.</summary>
        public string Screen;
        /// <summary>Whether jobs run as Burst code.</summary>
        public bool Burst;
        /// <summary>Whether this is a development build, which measures more and runs slower.</summary>
        public bool Development;
        /// <summary>Whether the garbage counter was seen to count an allocation made on purpose.</summary>
        public bool GcCounterProven;
    }

    /// <summary>The per frame series of one case. What was never measured is written as null.</summary>
    public sealed class BenchSamples
    {
        private readonly double[] simulation, prepare, render, frame, mainThread, presentWait, renderThread, gpu;
        private int count, timed, threaded, drawn;
        private long gcTotal, memory;
        private readonly double[] draws, vertices;
        private int gcFrames, drawFrames, vertexFrames;

        /// <summary>Room for <paramref name="capacity"/> frames.</summary>
        public BenchSamples(int capacity)
        {
            Capacity = capacity;
            simulation = new double[capacity];
            prepare = new double[capacity];
            render = new double[capacity];
            frame = new double[capacity];
            mainThread = new double[capacity];
            presentWait = new double[capacity];
            renderThread = new double[capacity];
            gpu = new double[capacity];
            draws = new double[capacity];
            vertices = new double[capacity];
        }

        /// <summary>Most frames.</summary>
        public int Capacity { get; }

        /// <summary>Records the times every player can take.</summary>
        public void Add(double simulationMs, double prepareMs, double renderMs, double frameMs)
        {
            simulation[count] = simulationMs;
            prepare[count] = prepareMs;
            render[count] = renderMs;
            frame[count] = frameMs;
            count++;
        }

        /// <summary>
        /// Records what Unity's frame timing reported for a frame. A negative render thread time and a GPU time that is
        /// not above zero mean the player does not have them.
        /// </summary>
        public void AddTiming(double mainThreadMs, double presentWaitMs, double renderThreadMs, double gpuMs)
        {
            if (timed == Capacity) return;
            mainThread[timed] = mainThreadMs;
            presentWait[timed] = presentWaitMs;
            timed++;
            if (renderThreadMs >= 0) renderThread[threaded++] = renderThreadMs;
            if (gpuMs > 0) gpu[drawn++] = gpuMs;
        }

        /// <summary>Records profiler counters; a negative value means the player has no such counter.</summary>
        public void AddCounters(long gcBytes, long drawCalls, long vertices, long memoryBytes)
        {
            if (gcBytes >= 0)
            {
                gcTotal += gcBytes;
                gcFrames++;
            }

            if (drawCalls >= 0 && drawFrames < Capacity) draws[drawFrames++] = drawCalls;
            if (vertices >= 0 && vertexFrames < Capacity) this.vertices[vertexFrames++] = vertices;
            memory = Math.Max(memory, memoryBytes);
        }

        /// <summary>A line for the player log.</summary>
        public string Summary() => string.Format(CultureInfo.InvariantCulture, "frame {0:F3} ms, prepare {1:F3} ms, main thread {2:F3} ms, gpu {3:F3} ms",
            SampleStats.From(frame, count).Median, SampleStats.From(prepare, count).Median,
            SampleStats.From(mainThread, timed).Median, SampleStats.From(gpu, drawn).Median);

        internal void Write(StringBuilder json)
        {
            Series(json, "simulationMs", simulation, count);
            Series(json, "prepareMs", prepare, count);
            Series(json, "renderCpuMs", render, count);
            Series(json, "frameMs", frame, count);
            Series(json, "mainThreadMs", mainThread, timed);
            Series(json, "presentWaitMs", presentWait, timed);
            Series(json, "renderThreadMs", renderThread, threaded);
            Series(json, "gpuMs", gpu, drawn);
            Single(json, "gcBytesPerFrame", gcFrames == 0 ? double.NaN : (double)gcTotal / gcFrames);
            // The median: a counter read across a frame boundary now and then holds two frames.
            Single(json, "drawCalls", SampleStats.From(draws, drawFrames).Median);
            Single(json, "vertices", SampleStats.From(vertices, vertexFrames).Median);
            Single(json, "peakMemoryMb", memory <= 0 ? double.NaN : memory / (1024.0 * 1024));
        }

        private static void Single(StringBuilder json, string name, double value) =>
            json.Append(", \"").Append(name).Append("\": ").Append(Number(value));

        private static void Series(StringBuilder json, string name, double[] values, int length)
        {
            var stats = SampleStats.From(values, length);
            json.Append(", \"").Append(name).Append("\": { \"median\": ").Append(Number(stats.Median))
                .Append(", \"p95\": ").Append(Number(stats.P95)).Append(", \"p99\": ").Append(Number(stats.P99)).Append(" }");
        }

        private static string Number(double value) => double.IsNaN(value) ? "null" : value.ToString("0.####", CultureInfo.InvariantCulture);
    }

    /// <summary>The result file of one run, as <c>tools/perf_report.py</c> reads it.</summary>
    public sealed class BenchReport
    {
        private readonly StringBuilder json = new StringBuilder();
        private readonly string scenario;
        private bool first = true;

        /// <summary>Starts a report on the scene <paramref name="scenario"/>.</summary>
        public BenchReport(BenchEnvironment environment, int frames, int run, string scenario = "sprites")
        {
            this.scenario = scenario;
            json.Append('{');
            Member("device", environment.Device);
            Member("os", environment.Os);
            Member("cpu", environment.Cpu);
            Member("gpu", environment.Gpu);
            Member("api", environment.Api);
            Member("unity", environment.Unity);
            Member("platform", environment.Platform);
            Member("backend", environment.Backend);
            Member("screen", environment.Screen);
            json.Append("\n  \"burst\": ").Append(environment.Burst ? "true" : "false")
                .Append(",\n  \"development\": ").Append(environment.Development ? "true" : "false")
                .Append(",\n  \"gcCounterProven\": ").Append(environment.GcCounterProven ? "true" : "false")
                .Append(",\n  \"frames\": ").Append(frames)
                .Append(",\n  \"run\": ").Append(run)
                .Append(",\n  \"results\": [");
        }

        /// <summary>Adds a measured case.</summary>
        public void Add(string path, int sprites, BenchSamples samples)
        {
            Begin(path, sprites);
            samples.Write(json);
            json.Append(" }");
        }

        /// <summary>Notes a case this device cannot run.</summary>
        public void AddUnsupported(string path, int sprites)
        {
            Begin(path, sprites);
            json.Append(", \"unsupported\": true }");
        }

        /// <summary>The file text.</summary>
        public string ToJson() => json + "\n  ]\n}\n";

        private void Begin(string path, int sprites)
        {
            json.Append(first ? "\n    { \"path\": \"" : ",\n    { \"path\": \"").Append(path)
                .Append("\", \"scenario\": \"").Append(scenario).Append("\", \"sprites\": ").Append(sprites);
            first = false;
        }

        private void Member(string name, string value)
        {
            json.Append("\n  \"").Append(name).Append("\": \"");
            foreach (var c in value ?? string.Empty)
            {
                if (c == '"' || c == '\\') json.Append('\\');
                json.Append(c < ' ' ? ' ' : c);
            }

            json.Append("\",");
        }
    }
}
