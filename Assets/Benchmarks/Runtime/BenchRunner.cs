using System;
using System.Collections;
using System.IO;
using Flint.Core;
using Flint.Host;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Networking;

namespace Flint.Benchmarks
{
    /// <summary>
    /// Runs every render path at every sprite count, measures frame timings and counters, writes a JSON report and
    /// quits: exit code 0, or 1 when something threw. <see cref="BenchOptions"/> lists the command line.
    /// </summary>
    public sealed class BenchRunner : MonoBehaviour
    {
        [SerializeField] private Material meshMaterial;
        [SerializeField] private Material instancedMaterial;
        [SerializeField] private Camera viewCamera;

        private readonly FrameTiming[] timing = new FrameTiming[1];
        private ProfilerRecorder gc, draws, vertices, memory;
        private const int CanaryBytes = 1 << 16;
        private bool gcCounts;

        /// <summary>Assigns the scene references; used by the scene generator.</summary>
        public void Configure(Material mesh, Material instanced, Camera targetCamera)
        {
            meshMaterial = mesh;
            instancedMaterial = instanced;
            viewCamera = targetCamera;
        }

        private IEnumerator Start()
        {
            Application.logMessageReceived += QuitOnException;
            QualitySettings.vSyncCount = 0;
            // On a phone -1 would mean 30 frames a second.
            Application.targetFrameRate = Application.isMobilePlatform
                ? Mathf.CeilToInt((float)Screen.currentResolution.refreshRateRatio.value)
                : -1;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            // Standalone players pause without focus by default, which would stall the run.
            Application.runInBackground = true;
            var web = Application.platform == RuntimePlatform.WebGLPlayer;
            var options = BenchOptions.Parse(web ? BenchOptions.ArgumentsFromUrl(Application.absoluteURL) : Environment.GetCommandLineArgs(),
                Path.Combine(Application.persistentDataPath, "flint-bench.json"));
            var texture = BenchTexture.Create();
            meshMaterial.mainTexture = texture;
            instancedMaterial.mainTexture = texture;
            var energy = Environment.GetEnvironmentVariable("FLINT_ENERGY");
            if (energy != null)
            {
                var seconds = float.Parse(Environment.GetEnvironmentVariable("FLINT_ENERGY_SECONDS") ?? "900", System.Globalization.CultureInfo.InvariantCulture);
                yield return EnergyRun.Run(energy, seconds, world => Create("flintC", world, texture), viewCamera);
                Application.Quit(0);
                yield break;
            }

            gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            vertices = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
            memory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");

            // A new window animates and is paced by the display for a moment; the first case must not pay for that.
            yield return new WaitForSecondsRealtime(options.SettleSeconds);

            // A counter that reads zero proves nothing until it has been seen to count.
            var canary = new byte[CanaryBytes];
            yield return null;
            gcCounts = Read(gc) >= canary.Length;
            var environment = Describe();
            environment.GcCounterProven = gcCounts;
            var report = new BenchReport(environment, options.Frames, options.Run, options.Scenario);
            foreach (var count in options.Counts)
            foreach (var pathName in options.Paths)
            {
                var samples = new BenchSamples(options.Frames);
                if (pathName == "flintB" && !InstancedPath.IsSupported || pathName == "flintC" && !SpriteInstanceRenderer.IsSupported)
                {
                    report.AddUnsupported(pathName, count);
                    continue;
                }

                yield return Measure(pathName, count, texture, options, samples);
                report.Add(pathName, count, samples);
                Debug.Log($"FLINT_BENCH {pathName} {count}: {samples.Summary()}");
            }

            if (web)
            {
                // A browser keeps no file anyone can fetch: the page's own server takes the report (tools/serve_web.py).
                using var send = UnityWebRequest.Put(new Uri(new Uri(Application.absoluteURL), $"result?run={options.Run}"), report.ToJson());
                yield return send.SendWebRequest();
                Debug.Log(send.result == UnityWebRequest.Result.Success ? "FLINT_BENCH sent" : "FLINT_BENCH failed: " + send.error);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(options.Output)));
                File.WriteAllText(options.Output, report.ToJson());
                Debug.Log($"FLINT_BENCH wrote {options.Output}");
            }

            gc.Dispose();
            draws.Dispose();
            vertices.Dispose();
            memory.Dispose();
            Destroy(texture);
            Application.logMessageReceived -= QuitOnException;
            Application.Quit(0);
        }

        private IEnumerator Measure(string pathName, int count, Texture2D texture, BenchOptions options, BenchSamples samples)
        {
            var view = Rect2D.FromCamera(float2.zero, viewCamera.orthographicSize, viewCamera.aspect);
            var world = new BenchWorld(count, view, mixed: options.Scenario == "mixed");
            var path = Create(pathName, world, texture);
            var watch = new System.Diagnostics.Stopwatch();
            var web = Application.platform == RuntimePlatform.WebGLPlayer;
            var sinceLast = System.Diagnostics.Stopwatch.StartNew();
            for (var frame = 0; frame < options.Warmup + options.Frames; frame++)
            {
                // A browser's frame clock follows the display even when frames do not: time them ourselves there.
                var interval = web ? sinceLast.Elapsed.TotalMilliseconds : Time.unscaledDeltaTime * 1000.0;
                sinceLast.Restart();
                watch.Restart();
                world.Step(1f / 60);
                var simulated = watch.Elapsed.TotalMilliseconds;
                path.Render();
                var rendered = watch.Elapsed.TotalMilliseconds - simulated;

                FrameTimingManager.CaptureFrameTimings();
                var hasTiming = FrameTimingManager.GetLatestTimings(1, timing) == 1;
                if (frame >= options.Warmup)
                {
                    samples.Add(simulated, path.PrepareMs, rendered, interval);
                    if (hasTiming)
                        samples.AddTiming(timing[0].cpuMainThreadFrameTime, timing[0].cpuMainThreadPresentWaitTime,
                            web ? -1 : timing[0].cpuRenderThreadFrameTime, timing[0].gpuFrameTime);
                    samples.AddCounters(gcCounts ? Read(gc) : -1, Read(draws), Read(vertices), Read(memory));
                }

                yield return null;
            }

            path.Dispose();
            world.Dispose();
            yield return null;
            GC.Collect();
        }

        // -1 when this player does not have the counter.
        private static long Read(ProfilerRecorder recorder) => recorder.Valid ? recorder.LastValue : -1;

        private IRenderPath Create(string pathName, BenchWorld world, Texture2D texture)
        {
            switch (pathName)
            {
                case "c0": return new SpriteRendererPath(world, texture, true);
                case "c1": return new SpriteRendererPath(world, texture, false);
                case "c2": return new ExpertMeshPath(world, meshMaterial);
                case "flintA": return new MeshPath(world, meshMaterial);
                case "flintB": return new InstancedPath(world, instancedMaterial);
                case "flintC": return new CompactPath(world, meshMaterial);
                default: throw new ArgumentException(pathName, nameof(pathName));
            }
        }

        private static BenchEnvironment Describe()
        {
            var platform = Application.platform == RuntimePlatform.Android ? "android"
                : Application.platform == RuntimePlatform.IPhonePlayer ? "ios"
                : Application.platform == RuntimePlatform.WebGLPlayer ? "web"
                : Application.platform == RuntimePlatform.WindowsPlayer ? "windows"
                : Application.platform == RuntimePlatform.OSXPlayer ? "macos" : "editor";
#if ENABLE_IL2CPP
            const string backend = "IL2CPP";
#else
            const string backend = "Mono";
#endif
            return new BenchEnvironment
            {
                Device = SystemInfo.deviceModel, Os = SystemInfo.operatingSystem, Cpu = SystemInfo.processorType,
                Gpu = SystemInfo.graphicsDeviceName, Api = SystemInfo.graphicsDeviceType.ToString(), Unity = Application.unityVersion,
                Platform = platform, Backend = backend, Burst = BurstProbe.IsCompiled(), Development = Debug.isDebugBuild,
                Screen = $"{Screen.width}x{Screen.height}@{Screen.currentResolution.refreshRateRatio.value:0}",
            };
        }

        private static void QuitOnException(string message, string trace, LogType type)
        {
            if (type != LogType.Exception) return;
            Debug.Log("FLINT_BENCH failed: " + message);
            Application.Quit(1);
        }
    }
}
