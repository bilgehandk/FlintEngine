using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using Flint.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Benchmarks
{
    /// <summary>
    /// Runs every render path at every sprite count, measures frame timings and writes a JSON report, then quits.
    /// Command line: <c>-flintBenchOut path.json</c>, <c>-flintBenchFrames 300</c>.
    /// </summary>
    public sealed class BenchRunner : MonoBehaviour
    {
        private static readonly int[] Counts = { 10000, 50000, 100000 };
        private static readonly string[] Paths = { "mesh", "instanced", "spriterenderer" };

        [SerializeField] private Material meshMaterial;
        [SerializeField] private Material instancedMaterial;
        [SerializeField] private Camera viewCamera;
        [SerializeField, Min(1)] private int warmupFrames = 60;
        [SerializeField, Min(1)] private int measuredFrames = 300;

        private readonly FrameTiming[] timing = new FrameTiming[1];

        /// <summary>Assigns the scene references; used by the scene generator.</summary>
        public void Configure(Material mesh, Material instanced, Camera targetCamera)
        {
            meshMaterial = mesh;
            instancedMaterial = instanced;
            viewCamera = targetCamera;
        }

        private IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            // Standalone players pause without focus by default, which would stall the run.
            Application.runInBackground = true;
            var frames = ReadInt("-flintBenchFrames", measuredFrames);
            var output = ReadString("-flintBenchOut", Path.Combine(Application.persistentDataPath, "flint-bench.json"));
            var texture = BenchTexture.Create();
            meshMaterial.mainTexture = texture;
            instancedMaterial.mainTexture = texture;

            var report = new StringBuilder();
            report.Append("{\n  \"device\": ").Append(Quote(SystemInfo.deviceModel))
                .Append(",\n  \"cpu\": ").Append(Quote(SystemInfo.processorType))
                .Append(",\n  \"gpu\": ").Append(Quote(SystemInfo.graphicsDeviceName))
                .Append(",\n  \"api\": ").Append(Quote(SystemInfo.graphicsDeviceType.ToString()))
                .Append(",\n  \"unity\": ").Append(Quote(Application.unityVersion))
                .Append(",\n  \"screen\": ").Append(Quote($"{Screen.width}x{Screen.height}"))
                .Append(",\n  \"frames\": ").Append(frames)
                .Append(",\n  \"results\": [");

            var first = true;
            foreach (var count in Counts)
            foreach (var pathName in Paths)
            {
                var samples = new Samples(frames);
                yield return Measure(pathName, count, texture, samples);
                report.Append(first ? "\n" : ",\n").Append(samples.ToJson(pathName, count));
                first = false;
                Debug.Log($"FLINT_BENCH {pathName} {count}: {samples.Summary()}");
            }

            report.Append("\n  ]\n}\n");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            File.WriteAllText(output, report.ToString());
            Debug.Log($"FLINT_BENCH wrote {output}");
            Destroy(texture);
            Application.Quit();
        }

        private IEnumerator Measure(string pathName, int count, Texture2D texture, Samples samples)
        {
            var aspect = viewCamera.aspect;
            var view = Rect2D.FromCamera(float2.zero, viewCamera.orthographicSize, aspect);
            var world = new BenchWorld(count, view);
            var path = Create(pathName, world, texture);
            if (path == null)
            {
                samples.Unsupported = true;
                world.Dispose();
                yield break;
            }

            var watch = new System.Diagnostics.Stopwatch();
            for (var frame = 0; frame < warmupFrames + samples.Capacity; frame++)
            {
                watch.Restart();
                world.Step(1f / 60);
                var simulated = watch.Elapsed.TotalMilliseconds;
                path.Render();
                var rendered = watch.Elapsed.TotalMilliseconds - simulated;

                FrameTimingManager.CaptureFrameTimings();
                var hasTiming = FrameTimingManager.GetLatestTimings(1, timing) == 1;
                if (frame >= warmupFrames)
                    samples.Add(simulated, path.PrepareMs, rendered, Time.unscaledDeltaTime * 1000.0, hasTiming ? timing[0] : default, hasTiming);
                yield return null;
            }

            path.Dispose();
            world.Dispose();
            yield return null;
            GC.Collect();
        }

        private IRenderPath Create(string pathName, BenchWorld world, Texture2D texture)
        {
            switch (pathName)
            {
                case "mesh": return new MeshPath(world, meshMaterial);
                case "instanced": return InstancedPath.IsSupported ? new InstancedPath(world, instancedMaterial) : null;
                case "spriterenderer": return new SpriteRendererPath(world, texture);
                default: throw new ArgumentException(pathName, nameof(pathName));
            }
        }

        private static string ReadString(string name, string fallback)
        {
            var args = Environment.GetCommandLineArgs();
            var at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : fallback;
        }

        private static int ReadInt(string name, int fallback) =>
            int.TryParse(ReadString(name, null), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : fallback;

        private static string Quote(string value) => "\"" + (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        /// <summary>Per frame series of one scenario.</summary>
        private sealed class Samples
        {
            private readonly double[] simulation, prepare, render, frame, mainThread, renderThread, gpu;
            private int count, timed;

            public Samples(int capacity)
            {
                Capacity = capacity;
                simulation = new double[capacity];
                prepare = new double[capacity];
                render = new double[capacity];
                frame = new double[capacity];
                mainThread = new double[capacity];
                renderThread = new double[capacity];
                gpu = new double[capacity];
            }

            public int Capacity { get; }
            public bool Unsupported { get; set; }

            public void Add(double simulationMs, double prepareMs, double renderMs, double frameMs, FrameTiming frameTiming, bool hasTiming)
            {
                simulation[count] = simulationMs;
                prepare[count] = prepareMs;
                render[count] = renderMs;
                frame[count] = frameMs;
                count++;
                if (!hasTiming) return;
                mainThread[timed] = frameTiming.cpuMainThreadFrameTime;
                renderThread[timed] = frameTiming.cpuRenderThreadFrameTime;
                gpu[timed] = frameTiming.gpuFrameTime;
                timed++;
            }

            public string Summary() => Unsupported
                ? "unsupported"
                : $"prepare {SampleStats.From(prepare, count).Median:F3} ms, render cpu {SampleStats.From(render, count).Median:F3} ms, frame {SampleStats.From(frame, count).Median:F3} ms, gpu {SampleStats.From(gpu, timed).Median:F3} ms";

            public string ToJson(string pathName, int sprites)
            {
                var json = new StringBuilder();
                json.Append("    { \"path\": \"").Append(pathName).Append("\", \"sprites\": ").Append(sprites);
                if (Unsupported) return json.Append(", \"unsupported\": true }").ToString();
                Append(json, "simulationMs", simulation, count);
                Append(json, "prepareMs", prepare, count);
                Append(json, "renderCpuMs", render, count);
                Append(json, "frameMs", frame, count);
                Append(json, "mainThreadMs", mainThread, timed);
                Append(json, "renderThreadMs", renderThread, timed);
                Append(json, "gpuMs", gpu, timed);
                return json.Append(" }").ToString();
            }

            private static void Append(StringBuilder json, string name, double[] values, int length)
            {
                var stats = SampleStats.From(values, length);
                json.Append(", \"").Append(name).Append("\": { \"median\": ").Append(Number(stats.Median))
                    .Append(", \"p95\": ").Append(Number(stats.P95)).Append(", \"p99\": ").Append(Number(stats.P99)).Append(" }");
            }

            private static string Number(double value) => double.IsNaN(value) ? "null" : value.ToString("F4", CultureInfo.InvariantCulture);
        }
    }
}
