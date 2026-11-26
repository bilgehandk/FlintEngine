using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    public sealed class HostLoopTests
    {
        private sealed class CountingApp : IFlintApp
        {
            public int Initialized, Steps, Renders;
            public float LastDelta, LastAlpha;
            public SpriteRenderQueue LastQueue;
            public List<string> Log;
            public void Initialize(World world) => Initialized++;
            public void FixedStep(World world, float deltaTime) { Steps++; LastDelta = deltaTime; }

            public void Render(World world, float alpha, SpriteRenderQueue sprites)
            {
                Renders++;
                LastAlpha = alpha;
                LastQueue = sprites;
                Log?.Add("render");
            }
        }

        private sealed class RecordingDrawer : ISpriteDrawer
        {
            public readonly List<string> Log = new List<string>();
            public SpriteRenderQueue LastQueue;
            public int Draws;

            public void Draw(SpriteRenderQueue queue)
            {
                Draws++;
                LastQueue = queue;
                Log.Add("draw");
            }
        }

        [Test]
        public void HostLoop_Frame_RunsFixedStepsThenRendersOnce()
        {
            var app = new CountingApp();
            using var loop = new HostLoop(app, 16);
            Assert.AreEqual(2, loop.Frame(2.5 / 60));
            Assert.AreEqual(1, app.Initialized);
            Assert.AreEqual(2, app.Steps);
            Assert.AreEqual(1, app.Renders);
            Assert.AreEqual(1f / 60, app.LastDelta, 1e-6f);
            Assert.AreEqual(0.5f, app.LastAlpha, 1e-4f);
            Assert.AreEqual(2, loop.Tick);
        }

        [Test]
        public void HostLoop_Frame_DrawsTheQueueTheAppPrepared()
        {
            var drawer = new RecordingDrawer();
            var app = new CountingApp { Log = drawer.Log };
            using var loop = new HostLoop(app, 16, drawer);
            loop.Frame(1.0 / 60);
            loop.Frame(1.0 / 60);
            Assert.AreEqual(2, drawer.Draws);
            Assert.AreSame(loop.Sprites, app.LastQueue);
            Assert.AreSame(loop.Sprites, drawer.LastQueue);
            CollectionAssert.AreEqual(new[] { "render", "draw", "render", "draw" }, drawer.Log);
        }

        [Test]
        public void HostLoop_Sprites_UsesTheRequestedCapacity()
        {
            using var loop = new HostLoop(new CountingApp(), 16, spriteCapacity: 8);
            var sprites = loop.World.Register<Sprite2D>(8);
            var positions = loop.World.Register<Position2D>(8);
            using var table = new SpriteTable(1);
            var id = table.Add(new SpriteInfo { Size = 1, Pivot = 0.5f });
            for (var i = 0; i < 8; i++)
            {
                var e = loop.World.CreateEntity();
                positions.Add(e, default);
                sprites.Add(e, new Sprite2D { Sprite = id, Scale = 1 });
            }

            loop.Sprites.Prepare(sprites, positions, table, new Rect2D(-1, 1));
            Assert.AreEqual(8, loop.Sprites.QuadCount);
            Assert.AreEqual(0, loop.Sprites.GrowthCount);
        }

        [Test]
        public void HostLoop_Dispose_ReleasesTheQueue()
        {
            var loop = new HostLoop(new CountingApp(), 16);
            var queue = loop.Sprites;
            loop.Dispose();
            Assert.Throws<ObjectDisposedException>(() => queue.ChunkVertices(0));
        }

        [Test]
        public void HostLoop_Constructor_RejectsBadArguments()
        {
            Assert.Throws<ArgumentNullException>(() => new HostLoop(null, 16));
            Assert.Throws<ArgumentOutOfRangeException>(() => new HostLoop(new CountingApp(), 16, spriteCapacity: -1));
        }

        [Test]
        public void HostLoop_Frame_DoesNotAllocate()
        {
            using var loop = new HostLoop(new CountingApp(), 16);
            Action frame = () => loop.Frame(1.0 / 60);
            AllocAssert.Zero(frame);
        }

        [Test]
        public void HostLoop_Constructor_PropagatesInitializeFailure()
        {
            Assert.Throws<InvalidOperationException>(() => new HostLoop(new FailingApp(), 16));
        }

        private sealed class FailingApp : IFlintApp
        {
            public void Initialize(World world) => throw new InvalidOperationException("boom");
            public void FixedStep(World world, float deltaTime) { }
            public void Render(World world, float alpha, SpriteRenderQueue sprites) { }
        }
    }
}
