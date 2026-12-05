using System;
using System.Collections.Generic;
using System.Linq;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // Scenes large enough for the preparation to be spread over several threads. The expected draw order is worked out
    // here with a stable sort, so that how the work is divided cannot show in the result.
    public sealed unsafe class LargeSceneRenderingTests
    {
        private struct Expected
        {
            public uint Color;
            public float2 Position;
            public short Layer;
            public bool YSort;
            public int Page;
        }

        private World world;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Position2D> positions;
        private SpriteTable table;
        private SpriteRenderQueue queue;
        private SpriteStream stream;
        private List<Expected> visible;

        private static readonly Rect2D View = new Rect2D(-100, 100);

        private void Build(int components, int streamed, Func<int, bool> hidden)
        {
            world = new World(components + 1);
            sprites = world.Register<Sprite2D>(components);
            positions = world.Register<Position2D>(components);
            table = new SpriteTable(2);
            var pages = new[]
            {
                table.Add(new SpriteInfo { Uv = new float4(0, 0, 0.5f, 1), Size = 1, Pivot = 0.5f }),
                table.Add(new SpriteInfo { Uv = new float4(0.5f, 0, 1, 1), Size = 1, Pivot = 0.5f, Page = 1 }),
            };
            queue = new SpriteRenderQueue(components + streamed);
            stream = new SpriteStream(streamed);
            visible = new List<Expected>(components + streamed);
            var random = new FlintRandom(7);
            for (var i = 0; i < components + streamed; i++)
            {
                var out_ = hidden(i);
                var expected = new Expected
                {
                    Color = (uint)(i + 1),
                    Position = new float2(out_ ? 500 : random.NextFloat(-90, 90), random.NextFloat(-90, 90)),
                    Layer = (short)(random.NextInt(0, 3) - 1),
                    YSort = random.NextInt(0, 2) == 0,
                    // Long runs of one page, so that a batch reaches across many sprites.
                    Page = i / 3000 % 2,
                };
                var sprite = new Sprite2D
                {
                    Sprite = pages[expected.Page], Color = expected.Color, Scale = 1, Layer = expected.Layer,
                    Flags = expected.YSort ? SpriteFlags.YSort : SpriteFlags.None,
                };
                if (i < components)
                {
                    var e = world.CreateEntity();
                    positions.Add(e, new Position2D { Value = expected.Position });
                    sprites.Add(e, sprite);
                }
                else stream.Add(sprite, expected.Position);

                if (!out_) visible.Add(expected);
            }
        }

        [TearDown]
        public void TearDown()
        {
            stream?.Dispose();
            queue?.Dispose();
            table?.Dispose();
            world?.Dispose();
        }

        private void Check()
        {
            queue.Prepare(sprites, positions, table, View, stream);

            var order = visible.OrderBy(s => s.Layer).ThenBy(s => s.YSort).ThenByDescending(s => s.YSort ? s.Position.y : 0).ToArray();
            Assert.AreEqual(order.Length, queue.QuadCount);
            for (var q = 0; q < order.Length; q++)
            {
                var v = queue.Vertices + q * 4;
                if (v[0].Color != order[q].Color || math.any(v[0].Position.xy != order[q].Position - 0.5f)
                    || math.any(v[2].Position.xy != order[q].Position + 0.5f) || v[3].Color != order[q].Color)
                    Assert.Fail($"quad {q}: expected sprite {order[q].Color}, got {v[0].Color} at {v[0].Position}");
            }

            var batches = new List<(int chunk, int first, int count, int page)>();
            for (var q = 0; q < order.Length; q++)
            {
                var chunk = q / QuadIndices.MaxQuadsPerChunk;
                var last = batches.Count - 1;
                if (last >= 0 && batches[last].chunk == chunk && batches[last].page == order[q].Page)
                    batches[last] = (chunk, batches[last].first, batches[last].count + 1, order[q].Page);
                else batches.Add((chunk, q % QuadIndices.MaxQuadsPerChunk, 1, order[q].Page));
            }

            var actual = Enumerable.Range(0, queue.BatchCount).Select(queue.Batch)
                .Select(b => (b.Chunk, b.FirstQuad, b.QuadCount, b.Page)).ToArray();
            CollectionAssert.AreEqual(batches, actual);
        }

        [Test]
        public void LargeScene_IsDrawnInOrder_WithOneBatchForEachRunOfAPage()
        {
            Build(18000, 7000, i => i % 7 == 3);
            Check();
        }

        // Whole stretches of the storage have nothing to draw.
        [Test]
        public void LargeScene_WithLongHiddenStretches_LeavesNoGaps()
        {
            Build(20000, 5000, i => i / 2500 % 2 == 0 || i >= 22000);
            Check();
        }

        [Test]
        public void LargeScene_WithNothingInView_DrawsNothing()
        {
            Build(9000, 100, i => true);
            Check();
            Assert.AreEqual(0, queue.BatchCount);
        }

        [Test]
        public void LargeScene_IsPreparedAgainWithoutGarbage()
        {
            Build(18000, 7000, i => i % 7 == 3);
            AllocAssert.Zero(() => queue.Prepare(sprites, positions, table, View, stream));
            Assert.AreEqual(0, queue.GrowthCount);
        }
    }
}
