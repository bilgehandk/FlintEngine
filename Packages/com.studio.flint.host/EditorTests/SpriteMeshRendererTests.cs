using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flint.Host.EditorTests
{
    public sealed unsafe class SpriteMeshRendererTests
    {
        private World world;
        private ComponentStore<Sprite2D> sprites;
        private ComponentStore<Position2D> positions;
        private SpriteTable table;
        private SpriteRenderQueue queue;
        private Material material;
        private SpriteMeshRenderer renderer;
        private SpriteId unit;
        private readonly Rect2D view = new Rect2D(new float2(-8, -4), new float2(8, 4));

        [SetUp]
        public void SetUp()
        {
            world = new World(20000);
            sprites = world.Register<Sprite2D>(20000);
            positions = world.Register<Position2D>(20000);
            table = new SpriteTable(1);
            unit = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f });
            queue = new SpriteRenderQueue(20000);
            material = new Material(Shader.Find(SpriteMeshRenderer.ShaderName));
            renderer = new SpriteMeshRenderer(material);
        }

        [TearDown]
        public void TearDown()
        {
            renderer.Dispose();
            UnityEngine.Object.DestroyImmediate(material);
            queue.Dispose();
            table.Dispose();
            world.Dispose();
        }

        private void Spawn(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, new Position2D { Value = new float2(i % 10 - 5, i % 6 - 3) });
                sprites.Add(e, new Sprite2D { Sprite = unit, Color = (uint)i, Scale = 1 });
            }
        }

        private void Prepare() => queue.Prepare(sprites, positions, table, view);

        [Test]
        public void Shader_IsFoundAndSupported()
        {
            var shader = Shader.Find(SpriteMeshRenderer.ShaderName);
            Assert.IsNotNull(shader);
            Assert.IsTrue(shader.isSupported);
        }

        [Test]
        public void Upload_WritesTheVertexStreamWithTheExpectedLayout()
        {
            Spawn(3);
            Prepare();
            renderer.Upload(queue);

            Assert.AreEqual(1, renderer.ChunkCount);
            var mesh = renderer.MeshAt(0);
            var attributes = mesh.GetVertexAttributes();
            Assert.AreEqual(3, attributes.Length);
            Assert.AreEqual(new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), attributes[0]);
            Assert.AreEqual(new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4), attributes[1]);
            Assert.AreEqual(new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2), attributes[2]);
            Assert.AreEqual(UnsafeUtility.SizeOf<SpriteVertex>(), mesh.GetVertexBufferStride(0));

            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                var uploaded = data[0].GetVertexData<SpriteVertex>();
                var expected = queue.ChunkVertices(0);
                for (var i = 0; i < expected.Length; i++)
                {
                    Assert.AreEqual(expected[i].Position, uploaded[i].Position, $"vertex {i}");
                    Assert.AreEqual(expected[i].Color, uploaded[i].Color, $"vertex {i}");
                    Assert.AreEqual(expected[i].Uv, uploaded[i].Uv, $"vertex {i}");
                }
            }
        }

        [Test]
        public void Upload_DrawsExactlyTheVisibleQuadsWithTheSharedIndexPattern()
        {
            Spawn(3);
            Prepare();
            renderer.Upload(queue);

            var mesh = renderer.MeshAt(0);
            var sub = mesh.GetSubMesh(0);
            Assert.AreEqual(18, sub.indexCount);
            Assert.AreEqual(0, sub.indexStart);
            Assert.AreEqual(MeshTopology.Triangles, sub.topology);
            Assert.AreEqual(IndexFormat.UInt16, mesh.indexFormat);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 2, 3, 0, 4, 5, 6, 6, 7, 4, 8, 9, 10, 10, 11, 8 }, mesh.GetIndices(0));
        }

        [Test]
        public void Upload_UsesTheViewAsBounds()
        {
            Spawn(1);
            Prepare();
            renderer.Upload(queue);

            var bounds = renderer.MeshAt(0).GetSubMesh(0).bounds;
            Assert.AreEqual(new Vector3(0, 0, 0), bounds.center);
            Assert.AreEqual(16, bounds.size.x, 1e-5f);
            Assert.AreEqual(8, bounds.size.y, 1e-5f);
            Assert.AreEqual(bounds, renderer.WorldBounds);
        }

        [Test]
        public void Upload_SplitsAtTheIndexLimitAndShrinksAgain()
        {
            Spawn(QuadIndices.MaxQuadsPerChunk + 1);
            Prepare();
            renderer.Upload(queue);
            Assert.AreEqual(2, renderer.ChunkCount);
            Assert.AreEqual(QuadIndices.MaxQuadsPerChunk * 6, renderer.MeshAt(0).GetSubMesh(0).indexCount);
            Assert.AreEqual(6, renderer.MeshAt(1).GetSubMesh(0).indexCount);

            while (sprites.Count > 0) world.DestroyEntity(sprites.View().Entities[sprites.Count - 1]);
            Spawn(1);
            Prepare();
            renderer.Upload(queue);
            Assert.AreEqual(1, renderer.ChunkCount);
            Assert.AreEqual(6, renderer.MeshAt(0).GetSubMesh(0).indexCount);
            Assert.Throws<ArgumentOutOfRangeException>(() => renderer.MeshAt(1));
        }

        [Test]
        public void Upload_EmptyQueue_HasNoChunks()
        {
            Prepare();
            renderer.Upload(queue);
            Assert.AreEqual(0, renderer.ChunkCount);
            renderer.Submit();
        }

        [Test]
        public void Upload_GrowsMeshesOnlyWhenNeeded()
        {
            Spawn(100);
            Prepare();
            renderer.Upload(queue);
            var growth = renderer.GrowthCount;
            Assert.Greater(growth, 0);

            renderer.Upload(queue);
            Spawn(10);
            Prepare();
            renderer.Upload(queue);
            Assert.AreEqual(growth, renderer.GrowthCount, "110 quads fit the power of two capacity reserved for 100");

            Spawn(100);
            Prepare();
            renderer.Upload(queue);
            Assert.AreEqual(growth + 1, renderer.GrowthCount);
        }

        [Test]
        public void Draw_InSteadyState_DoesNotAllocate()
        {
            Spawn(QuadIndices.MaxQuadsPerChunk + 10);
            Prepare();
            renderer.Draw(queue);
            Action draw = () => renderer.Draw(queue);
            AllocAssert.Zero(draw);
        }

        [Test]
        public void Dispose_DestroysMeshesAndRejectsFurtherUse()
        {
            Spawn(1);
            Prepare();
            renderer.Upload(queue);
            var mesh = renderer.MeshAt(0);
            renderer.Dispose();
            renderer.Dispose();
            Assert.IsTrue(mesh == null, "the mesh must be destroyed");
            Assert.Throws<ObjectDisposedException>(() => renderer.Upload(queue));
            Assert.Throws<ObjectDisposedException>(() => renderer.Submit());
        }

        [Test]
        public void Constructor_RejectsMissingMaterial()
        {
            Assert.Throws<ArgumentNullException>(() => new SpriteMeshRenderer(null));
        }
    }
}
