using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Godot;

namespace Flint.Benchmarks.GodotEngine
{
    /// <summary>
    /// The Godot counterpart of the Unity <c>BenchRunner</c>: runs the paths at the sprite counts, measures the time
    /// from one frame to the next, writes a report in the same format and quits. It takes the same command line
    /// (<c>-flintBenchOut</c>, <c>-flintBenchFrames</c>, <c>-flintBenchWarmup</c>, <c>-flintBenchSettle</c>,
    /// <c>-flintBenchCounts</c>, <c>-flintBenchPaths godotNodes,godotMulti</c>, <c>-flintBenchScenario</c>, <c>-flintBenchRun</c>)
    /// after <c>--</c>.
    /// </summary>
    public partial class BenchMain : Node2D
    {
        private const int CanaryBytes = 1 << 16;

        private string[] arguments, paths;
        private string output, scenario;
        private int[] counts;
        private int frames, warmup, run;
        private double settle;

        private IEnumerator<bool> steps;
        private long lastFrame;
        private double interval;
        private Texture2D texture;
        // Keeps the allocation made on purpose from being optimised away.
        private byte[] canary;

        /// <inheritdoc />
        public override void _Ready()
        {
            arguments = OS.GetCmdlineUserArgs();
            output = Value("-flintBenchOut") ?? "flint-bench-godot.json";
            frames = Number("-flintBenchFrames", 300);
            warmup = Number("-flintBenchWarmup", 60);
            settle = Number("-flintBenchSettle", 5);
            run = Number("-flintBenchRun", 1);
            scenario = Value("-flintBenchScenario") ?? "sprites";
            counts = Array.ConvertAll((Value("-flintBenchCounts") ?? "1000,5000,10000,25000,50000,100000").Split(','),
                c => int.Parse(c, CultureInfo.InvariantCulture));
            paths = (Value("-flintBenchPaths") ?? "godotNodes,godotMulti").Split(',');
            Engine.MaxFps = 0;
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            var half = new Vector2(BenchScene.HalfWidth, BenchScene.HalfHeight);
            var camera = new Camera2D { Zoom = GetViewportRect().Size / (half * 2) };
            AddChild(camera);
            camera.MakeCurrent();
            texture = Disc();
            lastFrame = Stopwatch.GetTimestamp();
            steps = Run().GetEnumerator();
        }

        /// <inheritdoc />
        public override void _Process(double delta)
        {
            var now = Stopwatch.GetTimestamp();
            interval = (now - lastFrame) * 1000.0 / Stopwatch.Frequency;
            lastFrame = now;
            try
            {
                if (steps != null && !steps.MoveNext()) steps = null;
            }
            catch (Exception e)
            {
                steps = null;
                GD.Print("FLINT_BENCH failed: " + e);
                GetTree().Quit(1);
            }
        }

        // One element for each frame.
        private IEnumerable<bool> Run()
        {
            // A new window animates and is paced by the display for a moment; the first case must not pay for that.
            for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < settle;) yield return true;

            // A counter that reads zero proves nothing until it has been seen to count.
            var before = GC.GetTotalAllocatedBytes(true);
            canary = new byte[CanaryBytes];
            var counts_ = GC.GetTotalAllocatedBytes(true) - before >= canary.Length;
            var report = new BenchReport(Describe(counts_), frames, run, scenario);
            foreach (var count in counts)
            foreach (var name in paths)
            {
                var samples = new BenchSamples(frames);
                var scene = new BenchScene(count, mixed: scenario == "mixed");
                var path = Create(name, scene);
                var watch = new Stopwatch();
                var allocated = GC.GetTotalAllocatedBytes();
                for (var frame = 0; frame < warmup + frames; frame++)
                {
                    watch.Restart();
                    scene.Step(1f / 60);
                    var simulated = watch.Elapsed.TotalMilliseconds;
                    path.Render();
                    var rendered = watch.Elapsed.TotalMilliseconds - simulated;
                    var total = GC.GetTotalAllocatedBytes();
                    if (frame >= warmup)
                    {
                        samples.Add(simulated, rendered, rendered, interval);
                        samples.AddCounters(counts_ ? total - allocated : -1,
                            (long)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame), -1, 0);
                    }

                    allocated = total;
                    yield return true;
                }

                // Proof that the sprites were on the screen, kept next to the report.
                if (Value("-flintBenchShots") is { } shots)
                    GetViewport().GetTexture().GetImage().SavePng(Path.Combine(shots, $"{name}-{count}.png"));
                path.Dispose();
                report.Add(name, count, samples);
                GD.Print($"FLINT_BENCH {name} {count}: {samples.Summary()}");
                yield return true;
                GC.Collect();
            }

            File.WriteAllText(output, report.ToJson());
            GD.Print("FLINT_BENCH wrote the report");
            GetTree().Quit();
        }

        private IBenchPath Create(string name, BenchScene scene) => name switch
        {
            "godotNodes" => new SpriteNodesPath(scene, this, texture),
            "godotMulti" => new MultiMeshPath(scene, this, texture),
            _ => throw new ArgumentException($"There is no path '{name}'."),
        };

        private static BenchEnvironment Describe(bool gcCounts)
        {
            var window = DisplayServer.WindowGetSize();
            return new BenchEnvironment
            {
                Device = OS.GetModelName(),
                Os = $"{OS.GetName()} {OS.GetVersion()}",
                Cpu = OS.GetProcessorName(),
                Gpu = RenderingServer.GetVideoAdapterName(),
                Api = $"{RenderingServer.GetCurrentRenderingDriverName()} {RenderingServer.GetCurrentRenderingMethod()}",
                Unity = "Godot " + Engine.GetVersionInfo()["string"].AsString().Split('-')[0],
                Platform = OS.GetName() == "macOS" ? "macos" : OS.GetName().ToLowerInvariant(),
                Backend = ".NET " + System.Environment.Version.Major,
                Screen = $"{window.X}x{window.Y}@{DisplayServer.ScreenGetRefreshRate():0}",
                Burst = false,
                Development = OS.IsDebugBuild(),
                GcCounterProven = gcCounts,
            };
        }

        // The soft disc of the Unity BenchTexture, pixel for pixel.
        private static Texture2D Disc()
        {
            const int size = 32;
            var data = new byte[size * size * 4];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var dx = (x + 0.5f) / size * 2 - 1;
                var dy = (y + 0.5f) / size * 2 - 1;
                var alpha = Math.Clamp((1 - MathF.Sqrt(dx * dx + dy * dy)) * 8, 0, 1);
                var at = (y * size + x) * 4;
                data[at] = data[at + 1] = data[at + 2] = 255;
                data[at + 3] = (byte)(alpha * 255);
            }

            return ImageTexture.CreateFromImage(Image.CreateFromData(size, size, false, Image.Format.Rgba8, data));
        }

        private string Value(string name)
        {
            var at = Array.IndexOf(arguments, name);
            return at >= 0 && at + 1 < arguments.Length ? arguments[at + 1] : null;
        }

        private int Number(string name, int fallback) =>
            Value(name) is { } value ? int.Parse(value, CultureInfo.InvariantCulture) : fallback;
    }
}
