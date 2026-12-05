using System.Collections.Generic;
using System.Linq;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    // The queue can hand out one small record per sprite instead of four vertices. Expanding the records the way the
    // vertex shader does must give the vertices of the ordinary output.
    public sealed unsafe class SpriteInstanceOutputTests
    {
        private World world;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Position2D> positions;
        private ComponentStore<Tilt2D> tilts;
        private ComponentStore<Back2D> backs;
        private ComponentStore<Sliced2D> slices;
        private SpriteTable table;
        private SpriteStream stream;
        private SpriteRenderQueue vertices, instances;
        private readonly List<SpriteInfo> infos = new List<SpriteInfo>();
        private readonly List<SpriteId> ids = new List<SpriteId>();

        private static readonly Rect2D View = new Rect2D(-100, 100);

        private void Build(int components, int streamed, int pages = 2)
        {
            world = new World(components + 2);
            sprites = world.Register<Sprite2D>(components + 1);
            positions = world.Register<Position2D>(components + 1);
            tilts = world.Register<Tilt2D>(components);
            backs = world.Register<Back2D>(components);
            slices = world.Register<Sliced2D>(1);
            table = new SpriteTable(3);
            infos.Clear();
            ids.Clear();
            Define(new SpriteInfo { Uv = new float4(0, 0, 0.5f, 0.5f), Size = new float2(1, 2), Pivot = new float2(0.5f, 0) });
            Define(new SpriteInfo { Uv = new float4(0.5f, 0, 1, 1), Size = 3, Pivot = 0.25f, Page = pages - 1 });
            Define(new SpriteInfo { Uv = new float4(0, 0.5f, 0.5f, 1), Size = 1, Pivot = 0.5f });
            stream = new SpriteStream(streamed + 1);
            vertices = new SpriteRenderQueue(components + streamed + 9) { Tilts = tilts, Backs = backs, Slices = slices };
            instances = new SpriteRenderQueue(components + streamed + 9) { Tilts = tilts, Backs = backs, Slices = slices, WantsInstances = true };
            var random = new FlintRandom(11);
            for (var i = 0; i < components + streamed; i++)
            {
                var sprite = new Sprite2D
                {
                    Sprite = ids[i / 4000 % 2 == 0 ? 0 : 1],
                    Color = random.NextUInt(),
                    Scale = new float2(random.NextFloat(-2, 2), random.NextFloat(0.1f, 2)),
                    Rotation = i % 3 == 0 ? 0 : random.NextFloat(-3, 3),
                    Layer = (short)(random.NextInt(0, 3) - 1),
                    Flags = i % 2 == 0 ? SpriteFlags.YSort : SpriteFlags.None,
                };
                // Some are out of view.
                var position = new float2(i % 11 == 5 ? 500 : random.NextFloat(-90, 90), random.NextFloat(-90, 90));
                if (i >= components)
                {
                    stream.Add(sprite, position);
                    continue;
                }

                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = position });
                sprites.Add(e, sprite);
                if (i % 5 != 0) continue;
                tilts.Add(e, new Tilt2D { Angles = new float2(random.NextFloat(-3, 3), random.NextFloat(-3, 3)) });
                if (i % 10 == 0) backs.Add(e, new Back2D { Sprite = ids[2] });
            }
        }

        private void Define(SpriteInfo info)
        {
            infos.Add(info);
            ids.Add(table.Add(info));
        }

        [TearDown]
        public void TearDown()
        {
            vertices?.Dispose();
            instances?.Dispose();
            stream?.Dispose();
            table?.Dispose();
            world?.Dispose();
        }

        private void Prepare()
        {
            vertices.Prepare(sprites, positions, table, View, stream);
            instances.Prepare(sprites, positions, table, View, stream);
        }

        // What FlintSpriteCompact.shader does with a record.
        private void Check()
        {
            Prepare();
            Assert.IsTrue(instances.Instanced);
            Assert.IsFalse(vertices.Instanced);
            Assert.AreEqual(vertices.QuadCount, instances.QuadCount);
            for (var q = 0; q < vertices.QuadCount; q++)
            {
                var record = instances.Instances[q];
                var info = infos[(int)record.Sprite];
                var scale = (float2)record.Scale;
                var min = -info.Pivot * info.Size * scale;
                var max = (1 - info.Pivot) * info.Size * scale;
                var corners = new[] { min, new float2(min.x, max.y), max, new float2(max.x, min.y) };
                var uvs = new[] { info.Uv.xy, info.Uv.xw, info.Uv.zw, info.Uv.zy };
                math.sincos(record.Rotation, out var sin, out var cos);
                for (var c = 0; c < 4; c++)
                {
                    var corner = record.Position + new float2(cos, sin) * corners[c].x + new float2(-sin, cos) * corners[c].y;
                    var v = vertices.Vertices[q * 4 + c];
                    // The scale is kept in half precision: at most a two thousandth of the size of the sprite off.
                    if (math.any(math.abs(corner - v.Position.xy) > 0.004f) || math.any(uvs[c] != v.Uv) || record.Color != v.Color)
                        Assert.Fail($"quad {q} corner {c}: {corner} {uvs[c]} {record.Color}, expected {v.Position.xy} {v.Uv} {v.Color}");
                }
            }

            // The same runs of pages, without the splits that 16-bit indices ask for.
            var runs = new List<(int first, int count, int page)>();
            for (var i = 0; i < vertices.BatchCount; i++)
            {
                var b = vertices.Batch(i);
                var first = b.Chunk * QuadIndices.MaxQuadsPerChunk + b.FirstQuad;
                if (runs.Count > 0 && runs[runs.Count - 1].page == b.Page)
                    runs[runs.Count - 1] = (runs[runs.Count - 1].first, runs[runs.Count - 1].count + b.QuadCount, b.Page);
                else runs.Add((first, b.QuadCount, b.Page));
            }

            CollectionAssert.AreEqual(runs, Enumerable.Range(0, instances.BatchCount).Select(instances.Batch)
                .Select(b => (b.FirstQuad, b.QuadCount, b.Page)).ToArray());
        }

        [Test]
        public void ARecordIsTwentyFourBytes() => Assert.AreEqual(24, sizeof(SpriteInstance2D));

        [Test]
        public void TheTableCanBeReadAsAnArray()
        {
            Build(1, 0);
            var array = table.AsArray();
            Assert.AreEqual(infos.Count, array.Length);
            for (var i = 0; i < infos.Count; i++) Assert.AreEqual(infos[i].Uv, array[i].Uv);
        }

        [Test]
        public void SmallScene_RecordsExpandToTheVertices()
        {
            Build(600, 100);
            Check();
        }

        [Test]
        public void LargeScene_RecordsExpandToTheVertices()
        {
            Build(30000, 5000);
            Check();
        }

        [Test]
        public void OnePage_IsOneRun_HoweverManySprites()
        {
            Build(40000, 0, pages: 1);
            Check();
            Assert.AreEqual(1, instances.BatchCount);
            Assert.AreEqual(0, instances.ChunkCount);
        }

        [Test]
        public void ASlicedSprite_PutsTheWholeFrameBackIntoVertices()
        {
            Build(600, 100);
            slices.Add(sprites.EntityAt(1), new Sliced2D { Size = 4, Border = 0.25f });
            Prepare();
            Assert.IsFalse(instances.Instanced);
            Assert.AreEqual(vertices.QuadCount, instances.QuadCount);
            Assert.AreEqual(vertices.BatchCount, instances.BatchCount);
            for (var v = 0; v < vertices.QuadCount * 4; v++) Assert.AreEqual(vertices.Vertices[v].Position, instances.Vertices[v].Position);
        }

        [Test]
        public void APartOfAStreamedSprite_PutsTheWholeFrameBackIntoVertices()
        {
            Build(600, 100);
            stream.AddPart(new Sprite2D { Sprite = ids[0], Scale = 1, Color = uint.MaxValue }, 0, new float4(0, 0, 0.5f, 1));
            Prepare();
            Assert.IsFalse(instances.Instanced);
            Assert.AreEqual(vertices.QuadCount, instances.QuadCount);
        }

        [Test]
        public void RecordsArePreparedWithoutGarbage()
        {
            Build(20000, 2000);
            instances.Prepare(sprites, positions, table, View, stream);
            AllocAssert.Zero(() => instances.Prepare(sprites, positions, table, View, stream));
            Assert.AreEqual(0, instances.GrowthCount);
        }
    }
}
