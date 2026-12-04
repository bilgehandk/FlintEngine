using System;
using System.Linq;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class RectTests
    {
        [Test]
        public void Rect_FromCamera_UsesHalfHeightAndAspect()
        {
            var rect = Rect2D.FromCamera(new float2(10, 20), 5, 2);
            Assert.AreEqual(new float2(0, 15), rect.Min);
            Assert.AreEqual(new float2(20, 25), rect.Max);
        }

        [TestCase(0.5f, 0.5f, true)]
        [TestCase(1.0f, 0f, false)]
        [TestCase(-1.0f, 0f, false)]
        [TestCase(0f, 1.0f, false)]
        [TestCase(0f, -1.0f, false)]
        [TestCase(0.999f, -0.999f, true)]
        public void Rect_Overlaps_ExcludesTouchingEdges(float x, float y, bool expected)
        {
            var unit = new Rect2D(0, 1);
            var other = new Rect2D(new float2(x, y), new float2(x + 1, y + 1));
            Assert.AreEqual(expected, unit.Overlaps(other));
            Assert.AreEqual(expected, other.Overlaps(unit));
        }
    }

    public sealed unsafe class RadixSortTests
    {
        private static ulong[] Sorted(ulong[] keys, out int[] order)
        {
            var n = keys.Length;
            var items = new NativeArray<SortItem>(n, Allocator.Temp);
            var scratch = new NativeArray<SortItem>(n, Allocator.Temp);
            for (var i = 0; i < n; i++) items[i] = new SortItem { Key = keys[i], Index = i };
            var result = RadixSort.Sort((SortItem*)Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility.GetUnsafePtr(items),
                (SortItem*)Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility.GetUnsafePtr(scratch), n);
            var sorted = new ulong[n];
            order = new int[n];
            for (var i = 0; i < n; i++)
            {
                sorted[i] = result[i].Key;
                order[i] = result[i].Index;
            }

            return sorted;
        }

        [TestCase(0)]
        [TestCase(1)]
        public void RadixSort_TrivialSizes(int n)
        {
            Assert.AreEqual(n, Sorted(new ulong[n], out _).Length);
        }

        [Test]
        public void RadixSort_MatchesStableOracle(
            [Values(1, 2, 3, 4)] int seed,
            [Values(2, 3, 255, 4096)] int count,
            [Values(0xFUL, 0xFF00UL, 0xFFFFFFFFFFFFUL)] ulong mask)
        {
            var random = new FlintRandom((ulong)seed);
            var keys = new ulong[count];
            for (var i = 0; i < count; i++) keys[i] = (((ulong)random.NextUInt() << 32) | random.NextUInt()) & mask;

            // LINQ ordering is stable, which makes it the reference for equal keys too.
            var expected = Enumerable.Range(0, count).OrderBy(i => keys[i]).ToArray();
            var sorted = Sorted(keys, out var order);

            CollectionAssert.AreEqual(expected, order, $"seed {seed} count {count} mask {mask:x}");
            CollectionAssert.AreEqual(expected.Select(i => keys[i]).ToArray(), sorted);
        }
    }

    public sealed class QuadIndicesTests
    {
        [Test]
        public void QuadIndices_Fill_WritesPatternUpToTheLimit()
        {
            using var indices = new NativeArray<ushort>(QuadIndices.MaxQuadsPerChunk * 6, Allocator.Temp);
            QuadIndices.Fill(indices);
            CollectionAssert.AreEqual(new ushort[] { 0, 1, 2, 2, 3, 0, 4, 5, 6, 6, 7, 4 }, indices.Slice(0, 12).ToArray());
            Assert.AreEqual((QuadIndices.MaxQuadsPerChunk - 1) * 4, indices[indices.Length - 1]);
            Assert.LessOrEqual(QuadIndices.MaxQuadsPerChunk * 4, ushort.MaxValue + 1);
        }

        [TestCase(5)]
        [TestCase((16383 + 1) * 6)]
        public void QuadIndices_Fill_RejectsBadLengths(int length)
        {
            var indices = new NativeArray<ushort>(length, Allocator.Temp);
            Assert.Throws<ArgumentException>(() => QuadIndices.Fill(indices));
        }
    }

    public sealed unsafe class SpriteRenderQueueTests
    {
        private World world;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Position2D> positions;
        private SpriteTable table;
        private SpriteRenderQueue queue;
        private SpriteId unit;
        private readonly Rect2D view = new Rect2D(-10, 10);

        [SetUp]
        public void SetUp()
        {
            world = new World(64);
            sprites = world.Register<Sprite2D>(64);
            positions = world.Register<Position2D>(64);
            table = new SpriteTable(1);
            unit = table.Add(new SpriteInfo { Uv = new float4(0.25f, 0.5f, 0.75f, 1f), Size = new float2(2, 4), Pivot = new float2(0.5f, 0.25f) });
            queue = new SpriteRenderQueue(4);
        }

        [TearDown]
        public void TearDown()
        {
            queue.Dispose();
            table.Dispose();
            world.Dispose();
        }

        private Entity Spawn(float x, float y, uint color = 1, short layer = 0, SpriteFlags flags = SpriteFlags.None, float rotation = 0, float scaleX = 1)
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position2D { Value = new float2(x, y) });
            sprites.Add(e, new Sprite2D { Sprite = unit, Color = color, Scale = new float2(scaleX, 1), Rotation = rotation, Layer = layer, Flags = flags });
            return e;
        }

        private void Prepare() => queue.Prepare(sprites, positions, table, view);

        private uint[] DrawnColors() => Enumerable.Range(0, queue.QuadCount).Select(q => queue.Vertices[q * 4].Color).ToArray();

        private static void AreClose(float x, float y, float3 actual)
        {
            Assert.AreEqual(x, actual.x, 1e-5f, $"x of {actual}");
            Assert.AreEqual(y, actual.y, 1e-5f, $"y of {actual}");
            Assert.AreEqual(0f, actual.z);
        }

        [Test]
        public void SpriteTable_Add_ReturnsDistinctNonDefaultHandles()
        {
            var second = table.Add(default);
            Assert.AreEqual(1, unit.Value);
            Assert.AreEqual(2, second.Value);
            Assert.AreEqual(2, table.Count);
        }

        [Test]
        public void Queue_Empty_DrawsNothing()
        {
            Prepare();
            Assert.AreEqual(0, queue.QuadCount);
            Assert.AreEqual(0, queue.ChunkCount);
        }

        [Test]
        public void Queue_SingleSprite_WritesPositionsUvsAndColor()
        {
            Spawn(1, 2, 0xAABBCCDD);
            Prepare();
            Assert.AreEqual(1, queue.QuadCount);
            Assert.AreEqual(1, queue.ChunkCount);
            var v = queue.Vertices;
            // Clockwise: bottom left, top left, top right, bottom right.
            AreClose(0, 1, v[0].Position);
            AreClose(0, 5, v[1].Position);
            AreClose(2, 5, v[2].Position);
            AreClose(2, 1, v[3].Position);
            Assert.AreEqual(new float2(0.25f, 0.5f), v[0].Uv);
            Assert.AreEqual(new float2(0.25f, 1f), v[1].Uv);
            Assert.AreEqual(new float2(0.75f, 1f), v[2].Uv);
            Assert.AreEqual(new float2(0.75f, 0.5f), v[3].Uv);
            for (var i = 0; i < 4; i++) Assert.AreEqual(0xAABBCCDD, v[i].Color);
        }

        [Test]
        public void Queue_RotatedSprite_RotatesAroundPivot()
        {
            Spawn(0, 0, rotation: math.PI / 2);
            Prepare();
            AreClose(1, -1, queue.Vertices[0].Position);
            AreClose(-3, -1, queue.Vertices[1].Position);
            AreClose(-3, 1, queue.Vertices[2].Position);
        }

        [Test]
        public void Queue_NegativeScale_MirrorsAndStaysVisible()
        {
            Spawn(0, 0, scaleX: -1);
            Prepare();
            Assert.AreEqual(1, queue.QuadCount);
            AreClose(1, -1, queue.Vertices[0].Position);
            AreClose(-1, -1, queue.Vertices[3].Position);
        }

        [Test]
        public void Queue_Culls_UsingTransformedBounds()
        {
            Spawn(10.5f, 0, 1);                          // overlaps the right edge
            Spawn(11f, 0, 2);                            // touches the right edge only
            Spawn(12f, 0, 3);                            // outside unrotated (width 2)
            Spawn(12f, 0, 4, rotation: math.PI / 2);     // rotated it reaches x = 9
            Spawn(0, -13.5f, 5);                         // outside: top is -10.5
            Spawn(0, -12.5f, 6);                         // top is -9.5
            Prepare();
            CollectionAssert.AreEquivalent(new uint[] { 1, 4, 6 }, DrawnColors());
        }

        [Test]
        public void Queue_SkipsEntitiesWithoutPositionOrValidSprite()
        {
            var noPosition = world.CreateEntity();
            sprites.Add(noPosition, new Sprite2D { Sprite = unit, Scale = 1 });
            var noSprite = world.CreateEntity();
            positions.Add(noSprite, default);
            sprites.Add(noSprite, new Sprite2D { Scale = 1 });
            var unknown = world.CreateEntity();
            positions.Add(unknown, default);
            using (var other = new SpriteTable(4))
            {
                other.Add(default);
                sprites.Add(unknown, new Sprite2D { Sprite = other.Add(default), Scale = 1 });
            }

            Prepare();
            Assert.AreEqual(0, queue.QuadCount);
        }

        [Test]
        public void Queue_SortsByLayerThenYThenStorageOrder()
        {
            Spawn(0, 0, 1, layer: 1);
            Spawn(0, -5, 2, flags: SpriteFlags.YSort);
            Spawn(0, 5, 3, flags: SpriteFlags.YSort);
            Spawn(0, 0, 4, layer: -1);
            Spawn(0, -5, 5, flags: SpriteFlags.YSort);
            Spawn(0, 0, 6, layer: 1);
            Spawn(0, -0f, 7, flags: SpriteFlags.YSort);
            Spawn(0, 0f, 8, flags: SpriteFlags.YSort);
            Prepare();
            CollectionAssert.AreEqual(new uint[] { 4, 3, 7, 8, 2, 5, 1, 6 }, DrawnColors());
        }

        [Test]
        public void Queue_UnsortedSprites_DrawBelowYSortedOnesOfTheSameLayer()
        {
            Spawn(0, 0, 1, flags: SpriteFlags.YSort);
            Spawn(0, 0, 2);
            Prepare();
            CollectionAssert.AreEqual(new uint[] { 2, 1 }, DrawnColors());
        }

        [TestCase(16383, 1, 16383)]
        [TestCase(16384, 2, 1)]
        public void Queue_SplitsChunksAtTheIndexLimit(int count, int chunks, int last)
        {
            for (var i = 0; i < count; i++) Spawn(0, 0, (uint)i);
            Prepare();
            Assert.AreEqual(count, queue.QuadCount);
            Assert.AreEqual(chunks, queue.ChunkCount);
            Assert.AreEqual(last, queue.QuadsInChunk(chunks - 1));
            Assert.AreEqual(Math.Min(count, 16383), queue.QuadsInChunk(0));
            Assert.AreEqual((uint)(count - 1), queue.Vertices[count * 4 - 1].Color);
            Assert.Throws<ArgumentOutOfRangeException>(() => queue.QuadsInChunk(chunks));
        }

        [Test]
        public void Queue_GrowsOnlyBeyondCapacity()
        {
            for (var i = 0; i < 4; i++) Spawn(0, 0);
            Prepare();
            Assert.AreEqual(0, queue.GrowthCount);
            Spawn(0, 0);
            Prepare();
            Assert.AreEqual(1, queue.GrowthCount);
            Assert.AreEqual(5, queue.QuadCount);
        }

        [TestCase(5u)]
        [TestCase(6u)]
        public void Queue_RandomScene_MatchesManagedOracle(uint seed)
        {
            var random = new FlintRandom(seed);
            const int n = 2000;
            var expected = new System.Collections.Generic.List<(int layer, int sorted, float y, int order)>();
            for (var i = 0; i < n; i++)
            {
                var x = random.NextFloat(-20, 20);
                var y = random.NextFloat(-20, 20);
                var layer = (short)random.NextInt(-2, 3);
                var ySort = random.NextInt(0, 2) == 1;
                Spawn(x, y, (uint)i, layer, ySort ? SpriteFlags.YSort : SpriteFlags.None);
                // Unrotated 2x4 sprite with pivot (0.5, 0.25) spans x-1..x+1 and y-1..y+3.
                if (x + 1 > -10 && x - 1 < 10 && y + 3 > -10 && y - 1 < 10) expected.Add((layer, ySort ? 1 : 0, ySort ? y : 0, i));
            }

            Prepare();
            var order = expected.OrderBy(s => s.layer).ThenBy(s => s.sorted).ThenByDescending(s => s.y).ThenBy(s => s.order).Select(s => (uint)s.order).ToArray();
            CollectionAssert.AreEqual(order, DrawnColors(), $"seed {seed}");
        }

        [TestCase(0, 60, 1f, 4f)]
        [TestCase(60, 0, 2f, 2f)]
        [TestCase(0, 180, -2f, 4f)]
        [TestCase(180, 0, 2f, -4f)]
        public void Queue_Tilt_ShortensTheSideTurnedAwayAndMirrorsTheBack(float aboutX, float aboutY, float width, float height)
        {
            var tilts = world.Register<Tilt2D>(4);
            tilts.Add(Spawn(0, 0), new Tilt2D { Angles = math.radians(new float2(aboutX, aboutY)) });
            queue.Tilts = tilts;

            Prepare();

            // The unit sprite is 2 x 4 around the pivot (0.5, 0.25).
            AreClose(-0.5f * width, -0.25f * height, queue.Vertices[0].Position);
            AreClose(0.5f * width, 0.75f * height, queue.Vertices[2].Position);
        }

        [Test]
        public void Queue_Tilt_LeavesOtherSpritesAlone()
        {
            var tilts = world.Register<Tilt2D>(4);
            Spawn(0, 0);
            tilts.Add(Spawn(5, 0), new Tilt2D { Angles = new float2(0, 1) });
            queue.Tilts = tilts;

            Prepare();

            AreClose(-1, -1, queue.Vertices[0].Position);
            queue.Tilts = null;
            Prepare();
            AreClose(4, -1, queue.Vertices[4].Position);
        }

        [Test]
        public void World_TryStore_AnswersWithoutThrowing()
        {
            Assert.IsFalse(world.TryStore<Tilt2D>(out var missing));
            Assert.IsNull(missing);
            var tilts = world.Register<Tilt2D>(4);
            Assert.IsTrue(world.TryStore<Tilt2D>(out var found));
            Assert.AreSame(tilts, found);
        }

        [Test]
        public void Queue_Prepare_DoesNotAllocate()
        {
            var tilts = world.Register<Tilt2D>(64);
            for (var i = 0; i < 50; i++)
            {
                var spawned = Spawn(i % 10, i % 7, flags: SpriteFlags.YSort);
                if (i % 2 == 0) tilts.Add(spawned, new Tilt2D { Angles = 0.5f });
            }

            queue.Tilts = tilts;
            queue.Prepare(sprites, positions, table, view);
            Action prepare = Prepare;
            AllocAssert.Zero(prepare);
        }

        [Test]
        public void Queue_View_IsTheRectangleOfTheLastPreparation()
        {
            Assert.AreEqual(default(Rect2D), queue.View);
            Prepare();
            Assert.AreEqual(view, queue.View);
        }

        [Test]
        public void Queue_ChunkVertices_AreSlicesOfTheVertexStream()
        {
            for (var i = 0; i < 16384; i++) Spawn(0, 0, (uint)i);
            Prepare();
            var first = queue.ChunkVertices(0);
            var second = queue.ChunkVertices(1);
            Assert.AreEqual(16383 * 4, first.Length);
            Assert.AreEqual(4, second.Length);
            Assert.AreEqual(0u, first[0].Color);
            Assert.AreEqual(16383u, second[0].Color);
            Assert.AreEqual(16383u, second[3].Color);
            Assert.Throws<ArgumentOutOfRangeException>(() => queue.ChunkVertices(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => queue.ChunkVertices(-1));
        }

        [Test]
        public void Queue_ChunkVertices_DoNotAllocate()
        {
            Spawn(0, 0);
            Prepare();
            var sum = 0;
            Action read = () => sum += queue.ChunkVertices(0).Length;
            AllocAssert.Zero(read);
            Assert.Greater(sum, 0);
        }

#if ENABLE_UNITY_COLLECTIONS_CHECKS
        [Test]
        public void Queue_ChunkVertices_AreInvalidatedByGrowthAndDispose()
        {
            for (var i = 0; i < 4; i++) Spawn(0, 0);
            Prepare();
            var beforeGrowth = queue.ChunkVertices(0);
            Spawn(0, 0);
            Prepare();
            Assert.Catch<Exception>(() => _ = beforeGrowth[0]);

            var beforeDispose = queue.ChunkVertices(0);
            queue.Dispose();
            Assert.Catch<Exception>(() => _ = beforeDispose[0]);
            Assert.Throws<ObjectDisposedException>(() => queue.ChunkVertices(0));
        }
#endif

        [Test]
        public void Queue_UseAfterDispose_Throws()
        {
            var disposed = new SpriteRenderQueue(1);
            disposed.Dispose();
            disposed.Dispose();
            Assert.Throws<ObjectDisposedException>(() => disposed.Prepare(sprites, positions, table, view));
            var gone = new SpriteTable(1);
            gone.Dispose();
            gone.Dispose();
            Assert.Throws<ObjectDisposedException>(() => gone.Add(default));
        }
    }
}
