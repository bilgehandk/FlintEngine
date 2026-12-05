using System.Linq;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Benchmarks.Tests
{
    public sealed unsafe class BenchmarkTests
    {
        private readonly Rect2D view = new Rect2D(new float2(-20, -10), new float2(20, 10));

        [Test]
        public void BenchWorld_Step_KeepsEverySpriteInsideTheView()
        {
            using var world = new BenchWorld(2000, view, 3);
            for (var i = 0; i < 600; i++) world.Step(1f / 60);
            var positions = world.Positions.View();
            for (var i = 0; i < positions.Count; i++)
            {
                var p = positions.Data[i].Value;
                Assert.IsTrue(math.all(p >= view.Min & p <= view.Max), $"sprite {i} left the view at {p}");
            }
        }

        [Test]
        public void BenchWorld_SameSeed_SameScene()
        {
            using var a = new BenchWorld(500, view, 9);
            using var b = new BenchWorld(500, view, 9);
            a.Step(0.5f);
            b.Step(0.5f);
            Assert.AreEqual(a.World.ComputeHash(), b.World.ComputeHash());
        }

        [Test]
        public void MixedScene_IsMostlyScenery_WithMoversAndAnimatedSprites()
        {
            using var world = new BenchWorld(1000, view, 3, mixed: true);
            Assert.AreEqual(1000, world.Sprites.Count);
            Assert.AreEqual(300, world.Velocities.Count, "three in ten move");
            Assert.AreEqual(200, world.Animations.Count, "two in ten stand and animate");
        }

        [Test]
        public void MixedScene_Step_MovesTheMovers_ChangesFrames_AndLeavesTheSceneryAlone()
        {
            using var world = new BenchWorld(1000, view, 3, mixed: true);
            var positions = world.Positions.View();
            var sprites = world.Sprites.View();
            var before = new float2[1000];
            var first = new int[1000];
            for (var i = 0; i < 1000; i++)
            {
                before[i] = positions.Data[i].Value;
                first[i] = sprites.Data[i].Sprite.Value;
            }

            var seen = new System.Collections.Generic.HashSet<int>[1000];
            for (var step = 0; step < 60; step++)
            {
                world.Step(1f / 60);
                for (var i = 0; i < 1000; i++) (seen[i] ??= new System.Collections.Generic.HashSet<int>()).Add(sprites.Data[i].Sprite.Value);
            }

            for (var i = 0; i < 1000; i++)
            {
                var p = positions.Data[i].Value;
                Assert.IsTrue(math.all(p >= view.Min & p <= view.Max), $"sprite {i} left the view at {p}");
                if (i < 300) Assert.IsFalse(p.Equals(before[i]), $"mover {i} stands still");
                else Assert.AreEqual(before[i], p, $"sprite {i} moved");
                Assert.AreEqual(i >= 300 && i < 500 ? 4 : 1, seen[i].Count, $"frames of sprite {i}");
                if (i >= 500) Assert.AreEqual(first[i], sprites.Data[i].Sprite.Value);
            }
        }

        [Test]
        public void ExpertPath_BuildsTheVerticesFlintBuilds_InTheMixedScene()
        {
            using var world = new BenchWorld(1003, view, 5, mixed: true);
            using var queue = new SpriteRenderQueue(world.Count);
            using var expert = new ExpertQuads(world);
            // Scenery is written once, so only several steps show whether the rest is kept up to date.
            for (var step = 0; step < 20; step++)
            {
                world.Step(1f / 60);
                expert.Write();
            }

            queue.Prepare(world.Sprites, world.Positions, world.Table, world.View);
            var vertices = expert.Write();
            Assert.AreEqual(world.Count * 4, queue.QuadCount * 4);
            for (var i = 0; i < vertices.Length; i++)
            {
                Assert.AreEqual(queue.Vertices[i].Color, vertices[i].Color, $"vertex {i}");
                Assert.Less(math.distance(queue.Vertices[i].Position, vertices[i].Position), 1e-4f, $"vertex {i}");
                Assert.AreEqual(queue.Vertices[i].Uv, vertices[i].Uv, $"vertex {i}");
            }
        }

        [Test]
        public void Options_ReadTheScenario()
        {
            Assert.AreEqual("sprites", BenchOptions.Parse(new[] { "player" }, "a.json").Scenario);
            Assert.AreEqual("mixed", BenchOptions.Parse(new[] { "-flintBenchScenario", "mixed" }, "a.json").Scenario);
            Assert.Throws<System.ArgumentException>(() => BenchOptions.Parse(new[] { "-flintBenchScenario", "other" }, "a.json"));
        }

        [Test]
        public void Report_NamesTheScenario()
        {
            var report = new BenchReport(new BenchEnvironment { Platform = "macos" }, frames: 1, run: 1, scenario: "mixed");
            report.AddUnsupported("flintB", 10);
            Assert.AreEqual("mixed", UnityEngine.JsonUtility.FromJson<Report>(report.ToJson()).results[0].scenario);
        }

        [Test]
        public void SpriteInstanceWriter_MatchesTheMeshPathOrderAndPlacement()
        {
            using var world = new BenchWorld(3000, view, 4);
            using var queue = new SpriteRenderQueue(world.Count);
            using var writer = new SpriteInstanceWriter(world.Count);
            var smaller = new Rect2D(view.Min * 0.5f, view.Max * 0.5f);
            queue.Prepare(world.Sprites, world.Positions, world.Table, smaller);
            writer.Prepare(world.Sprites, world.Positions, world.Table, smaller);

            Assert.Less(writer.Count, world.Count, "the smaller view must cull something");
            Assert.AreEqual(queue.QuadCount, writer.Count);
            Assert.AreEqual(writer.Count, writer.AsArray().Length);
            for (var i = 0; i < writer.Count; i++)
            {
                // Unit sprite with a centered pivot: the bottom left vertex is half a unit from the position.
                var corner = queue.Vertices[i * 4].Position.xy;
                Assert.AreEqual(queue.Vertices[i * 4].Color, writer[i].Color, $"instance {i}");
                Assert.AreEqual(corner.x + 0.5f, writer[i].Position.x, 1e-4f, $"instance {i}");
                Assert.AreEqual(corner.y + 0.5f, writer[i].Position.y, 1e-4f, $"instance {i}");
                Assert.AreEqual(0u, writer[i].Sprite);
            }

            Assert.Throws<System.ArgumentOutOfRangeException>(() => _ = writer[writer.Count]);
        }

        [Test]
        public void SpriteInstanceWriter_RejectsMoreSpritesThanItsCapacity()
        {
            using var world = new BenchWorld(10, view);
            using var writer = new SpriteInstanceWriter(5);
            Assert.Throws<System.InvalidOperationException>(() => writer.Prepare(world.Sprites, world.Positions, world.Table, view));
        }

        [Test]
        public void SpriteInstance_IsThirtyTwoBytes()
        {
            Assert.AreEqual(32, sizeof(SpriteInstance));
        }

        [Test]
        public void Options_ByDefaultMeasureEveryPathAtEveryCount()
        {
            var options = BenchOptions.Parse(new[] { "player" }, "fallback.json");
            CollectionAssert.AreEqual(new[] { 1000, 5000, 10000, 25000, 50000, 100000 }, options.Counts);
            CollectionAssert.AreEqual(new[] { "c0", "c1", "c2", "flintA", "flintB", "flintC" }, options.Paths);
            Assert.AreEqual("fallback.json", options.Output);
            Assert.AreEqual(300, options.Frames);
            Assert.AreEqual(60, options.Warmup);
            Assert.AreEqual(5, options.SettleSeconds, "a new window is not measured while it settles");
            Assert.AreEqual(1, options.Run);
        }

        [Test]
        public void Options_ReadTheCommandLine_AndEachRunStartsAtAnotherPath()
        {
            var options = BenchOptions.Parse(new[]
            {
                "player", "-flintBenchOut", "a.json", "-flintBenchFrames", "20", "-flintBenchWarmup", "5", "-flintBenchSettle", "2",
                "-flintBenchCounts", "10,20", "-flintBenchPaths", "c1,c2,flintA", "-flintBenchRun", "2",
            }, "fallback.json");
            Assert.AreEqual("a.json", options.Output);
            Assert.AreEqual(20, options.Frames);
            Assert.AreEqual(5, options.Warmup);
            Assert.AreEqual(2, options.SettleSeconds);
            CollectionAssert.AreEqual(new[] { 10, 20 }, options.Counts);
            // Heat builds up during a run, so no path is always measured first.
            CollectionAssert.AreEqual(new[] { "c2", "flintA", "c1" }, options.Paths);
            Assert.AreEqual(2, options.Run);
        }

        [Test]
        public void Options_OnTheWebComeFromTheAddress()
        {
            var arguments = BenchOptions.ArgumentsFromUrl("http://localhost:8766/index.html?flintBenchPaths=c1%2Cc2&flintBenchCounts=10,20&flintBenchRun=2&other=1&flag");
            var options = BenchOptions.Parse(arguments, "a.json");
            CollectionAssert.AreEqual(new[] { "c2", "c1" }, options.Paths);
            CollectionAssert.AreEqual(new[] { 10, 20 }, options.Counts);
            CollectionAssert.IsEmpty(BenchOptions.ArgumentsFromUrl("http://localhost/index.html"));
        }

        [TestCase("-flintBenchPaths", "c9")]
        [TestCase("-flintBenchCounts", "ten")]
        [TestCase("-flintBenchCounts", "0")]
        [TestCase("-flintBenchFrames", "-1")]
        public void Options_RefuseWhatCannotBeMeasured(string name, string value) =>
            Assert.Throws<System.ArgumentException>(() => BenchOptions.Parse(new[] { name, value }, "a.json"));

        [System.Serializable] private sealed class Stat { public double median, p95, p99; }
        [System.Serializable] private sealed class Row { public string path, scenario; public int sprites, drawCalls; public bool unsupported; public double gcBytesPerFrame, peakMemoryMb; public Stat frameMs, mainThreadMs, presentWaitMs; }
        [System.Serializable] private sealed class Report { public string device, os, unity, platform, backend; public bool burst, development, gcCounterProven; public int frames, run; public Row[] results; }

        [Test]
        public void Report_WritesWhatTheReportToolReads()
        {
            var report = new BenchReport(new BenchEnvironment
            {
                Device = "Pixel \"6a\"", Os = "Android 15", Unity = "6000.3.7f1", Platform = "android", Backend = "IL2CPP", Burst = true, GcCounterProven = true,
            }, frames: 2, run: 3);
            var samples = new BenchSamples(3);
            samples.Add(1, 2, 3, 4);
            samples.Add(1, 2, 3, 6);
            samples.AddTiming(5, 1, 2, 3);
            samples.AddCounters(gcBytes: 10, drawCalls: 7, vertices: 40, memoryBytes: 3 * 1024 * 1024);
            samples.AddCounters(gcBytes: 30, drawCalls: 14, vertices: 80, memoryBytes: 2 * 1024 * 1024);
            samples.AddCounters(gcBytes: 20, drawCalls: 7, vertices: 40, memoryBytes: 2 * 1024 * 1024);
            report.Add("flintA", 10, samples);
            report.AddUnsupported("flintB", 10);
            var empty = new BenchSamples(1);
            empty.Add(1, 1, 1, 1);
            report.Add("c2", 10, empty);
            var json = report.ToJson();
            var read = UnityEngine.JsonUtility.FromJson<Report>(json);
            Assert.AreEqual("Pixel \"6a\"", read.device);
            Assert.AreEqual("android", read.platform);
            Assert.IsTrue(read.burst);
            Assert.IsTrue(read.gcCounterProven);
            Assert.AreEqual(3, read.run);
            Assert.AreEqual(4, read.results[0].frameMs.median);
            Assert.AreEqual(5, read.results[0].mainThreadMs.median);
            Assert.AreEqual(1, read.results[0].presentWaitMs.median);
            Assert.AreEqual(20, read.results[0].gcBytesPerFrame);
            Assert.AreEqual(7, read.results[0].drawCalls, "a frame that counts twice does not decide");
            Assert.AreEqual(3, read.results[0].peakMemoryMb);
            Assert.IsTrue(read.results[1].unsupported);
            // What a player cannot measure is null, never zero.
            StringAssert.Contains("\"gcBytesPerFrame\": null", json);
            StringAssert.Contains("\"drawCalls\": null", json);
            StringAssert.Contains("\"mainThreadMs\": { \"median\": null", json);
        }

        [Test]
        public void Report_ATimeThePlayerDoesNotHaveIsNull_NotZero()
        {
            var report = new BenchReport(new BenchEnvironment { Platform = "web" }, frames: 2, run: 1);
            var samples = new BenchSamples(2);
            samples.Add(1, 1, 1, 1);
            // A browser has no render thread and gives no GPU time: Unity reports zero for it.
            samples.AddTiming(5, 0, -1, 0);
            samples.AddTiming(5, 0, -1, 0);
            report.Add("c2", 10, samples);
            var json = report.ToJson();
            StringAssert.Contains("\"gpuMs\": { \"median\": null", json);
            StringAssert.Contains("\"renderThreadMs\": { \"median\": null", json);
            StringAssert.Contains("\"mainThreadMs\": { \"median\": 5", json);
        }

        [Test]
        public void ExpertPath_BuildsTheVerticesFlintBuilds()
        {
            using var world = new BenchWorld(1003, view, 5);
            using var queue = new SpriteRenderQueue(world.Count);
            using var expert = new ExpertQuads(world);
            queue.Prepare(world.Sprites, world.Positions, world.Table, world.View);
            var vertices = expert.Write();
            Assert.AreEqual(world.Count * 4, vertices.Length);
            for (var i = 0; i < vertices.Length; i++)
            {
                Assert.AreEqual(queue.Vertices[i].Color, vertices[i].Color, $"vertex {i}");
                Assert.Less(Unity.Mathematics.math.distance(queue.Vertices[i].Position, vertices[i].Position), 1e-4f, $"vertex {i}");
                Assert.AreEqual(queue.Vertices[i].Uv, vertices[i].Uv, $"vertex {i}");
            }
        }

        [TestCase(true, 200, 1)]
        [TestCase(false, 200, 64)]
        [TestCase(false, 20, 20)]
        public void RendererBaselines_DifferInTheHierarchy(bool underOneRoot, int count, int roots)
        {
            var texture = BenchTexture.Create();
            using var world = new BenchWorld(count, view, 5);
            try
            {
                using var path = new SpriteRendererPath(world, texture, underOneRoot);
                Assert.AreEqual(underOneRoot ? "c0" : "c1", path.Name);
                world.Step(0.1f);
                path.Render();
                var renderers = UnityEngine.Object.FindObjectsByType<UnityEngine.SpriteRenderer>(UnityEngine.FindObjectsSortMode.None);
                Assert.AreEqual(count, renderers.Length);
                var found = new System.Collections.Generic.HashSet<UnityEngine.Transform>();
                foreach (var renderer in renderers)
                {
                    Assert.AreNotSame(renderer.transform, renderer.transform.root, "every sprite hangs under a group");
                    found.Add(renderer.transform.root);
                }

                // Unity moves each root's children on one thread: one root serializes the job, one per sprite drowns it.
                Assert.AreEqual(roots, found.Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }

            Assert.IsEmpty(UnityEngine.Object.FindObjectsByType<UnityEngine.Transform>(UnityEngine.FindObjectsSortMode.None)
                .Where(t => t.name == "s" || t.name == "SpriteRenderer baseline"));
        }

        [Test]
        public void BurstProbe_SaysWhetherJobsAreCompiled() =>
            Assert.AreEqual(Unity.Burst.BurstCompiler.IsEnabled, BurstProbe.IsCompiled());

        [Test]
        public void SampleStats_UsesNearestRank()
        {
            var samples = new double[] { 5, 1, 4, 2, 3, 99 };
            var stats = SampleStats.From(samples, 5);
            Assert.AreEqual(3, stats.Median);
            Assert.AreEqual(5, stats.P95);
            Assert.IsNaN(SampleStats.From(samples, 0).Median);
        }
    }
}
