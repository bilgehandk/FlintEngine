using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Host.EditorTests
{
    public sealed class SpriteInstanceRendererTests
    {
        private World world;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Position2D> positions;
        private SpriteTable table;
        private SpriteRenderQueue queue;
        private Material material;
        private SpriteInstanceRenderer renderer;
        private SpriteId unit, second;
        private readonly Rect2D view = new Rect2D(new float2(-8, -4), new float2(8, 4));

        // Torn pictures only show on a real device, so a platform writes into the GPU's memory once it was checked there.
        [TestCase(GraphicsDeviceType.Metal, RuntimePlatform.OSXPlayer, true)]
        [TestCase(GraphicsDeviceType.Metal, RuntimePlatform.OSXEditor, true)]
        [TestCase(GraphicsDeviceType.Metal, RuntimePlatform.IPhonePlayer, false)]
        [TestCase(GraphicsDeviceType.Metal, RuntimePlatform.tvOS, false)]
        [TestCase(GraphicsDeviceType.Direct3D11, RuntimePlatform.WindowsPlayer, false)]
        [TestCase(GraphicsDeviceType.Vulkan, RuntimePlatform.Android, false)]
        public void RecordsAreWrittenStraightIntoGpuMemory_OnlyWhereThatWasChecked(GraphicsDeviceType api, RuntimePlatform platform, bool direct) =>
            Assert.AreEqual(direct, SpriteInstanceRenderer.WritesDirectly(api, platform));

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !SpriteInstanceRenderer.IsSupported)
                Assert.Ignore("Needs a graphics device that reads buffers in vertex shaders.");
            world = new World(50001);
            sprites = world.Register<Sprite2D>(50001);
            positions = world.Register<Position2D>(50001);
            table = new SpriteTable(2);
            unit = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            second = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f, Page = 1 });
            queue = new SpriteRenderQueue(50001) { WantsInstances = true };
            material = new Material(Shader.Find(SpriteMeshRenderer.ShaderName));
            renderer = new SpriteInstanceRenderer(new[] { material, material });
        }

        [TearDown]
        public void TearDown()
        {
            renderer?.Dispose();
            if (material != null) UnityEngine.Object.DestroyImmediate(material);
            queue?.Dispose();
            table?.Dispose();
            world?.Dispose();
        }

        private void Spawn(int count, SpriteId sprite)
        {
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = new float2(i % 10 - 5, i % 6 - 3) });
                sprites.Add(e, new Sprite2D { Sprite = sprite, Color = (uint)i, Scale = 1 });
            }
        }

        private void Prepare() => queue.Prepare(sprites, positions, table, view);

        [Test]
        public void Draw_IssuesOneCallForEachRunOfAPage_HoweverLarge()
        {
            Spawn(20000, unit);
            Spawn(10, second);
            Prepare();
            renderer.Draw(queue);
            Assert.AreEqual(2, renderer.DrawCount);
        }

        [Test]
        public void Draw_AFrameInVertices_IsDrawnAsMeshes()
        {
            var slices = world.Register<Sliced2D>(1);
            queue.Slices = slices;
            Spawn(3, unit);
            slices.Add(sprites.EntityAt(0), new Sliced2D { Size = 2, Border = 0.25f });
            Prepare();
            Assert.IsFalse(queue.Instanced);
            renderer.Draw(queue);
            Assert.AreEqual(queue.BatchCount, renderer.DrawCount);
        }

        [Test]
        public void Draw_NothingInView_DrawsNothing()
        {
            Prepare();
            renderer.Draw(queue);
            Assert.AreEqual(0, renderer.DrawCount);
        }

        [Test]
        public void Draw_RejectsWhatItCannotDraw()
        {
            using var single = new SpriteInstanceRenderer(new[] { material });
            Spawn(1, second);
            Prepare();
            StringAssert.Contains("page 1", Assert.Throws<InvalidOperationException>(() => single.Draw(queue)).Message);
            Assert.Throws<ArgumentNullException>(() => single.Draw(null));
            single.Dispose();
            Assert.Throws<ObjectDisposedException>(() => single.Draw(queue));
        }

        // A game may put another picture into a page while it runs.
        [Test]
        public void Draw_FollowsThePictureAndQueueOfAPage()
        {
            Spawn(1, unit);
            Prepare();
            var other = new Texture2D(2, 2);
            try
            {
                material.mainTexture = other;
                material.renderQueue = 3100;
                renderer.Draw(queue);
                Assert.AreSame(other, renderer.MaterialOf(0).mainTexture);
                Assert.AreEqual(3100, renderer.MaterialOf(0).renderQueue);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(other);
            }
        }

        [Test]
        public void ALoopWithThisDrawer_AsksItsQueueForRecords()
        {
            using var loop = new HostLoop(new Nothing(), 16, renderer);
            Assert.IsTrue(loop.Sprites.WantsInstances);
        }

        private sealed class Nothing : IFlintApp
        {
            public void Initialize(World world) { }
            public void FixedStep(World world, in InputState input, float deltaTime) { }
            public void Render(World world, RenderFrame frame) { }
        }

        // Both ways of filling the GPU's buffer, over more frames than there are buffers.
        [TestCase(true)]
        [TestCase(false)]
        public void Draw_PutsTheRecordsOfTheFrameIntoTheBufferItDraws(bool direct)
        {
            using var uploading = new SpriteInstanceRenderer(new[] { material, material }, 0, direct);
            Spawn(70000, unit);
            for (var frame = 0; frame < 6; frame++)
            {
                positions.Get(sprites.EntityAt(frame)).Value = new float2(frame, -frame) * 0.5f;
                Prepare();
                uploading.Draw(queue);
                var uploaded = new SpriteInstance2D[queue.QuadCount];
                uploading.Records.GetData(uploaded);
                var expected = queue.InstanceArray();
                for (var i = 0; i < uploaded.Length; i++)
                    if (!uploaded[i].Position.Equals(expected[i].Position) || uploaded[i].Color != expected[i].Color)
                        Assert.Fail($"frame {frame} record {i}: {uploaded[i].Position}, expected {expected[i].Position}");
            }

            Action draw = () => uploading.Draw(queue);
            AllocAssert.Zero(draw);
        }

        [Test]
        public void Draw_DoesNotAllocate()
        {
            Spawn(100, unit);
            Spawn(100, second);
            Prepare();
            renderer.Draw(queue);
            Action draw = () => renderer.Draw(queue);
            AllocAssert.Zero(draw);
        }

        // Upload and submission on the main thread.
        [Test, Performance, Category("Performance")]
        public void Render_Draw50kInstanced()
        {
            Spawn(50000, unit);
            Prepare();
            PerfGate.Measure("render.draw.50k.instanced", 4.0, () => renderer.Draw(queue), samples: 100);
        }
    }
}
