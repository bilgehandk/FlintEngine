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

        // Pages 0 1 1 0 in draw order: three draws.
        private void SpawnPages(params int[] pages)
        {
            var second = table.Add(new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 1, Pivot = 0.5f, Page = 1 });
            foreach (var page in pages)
            {
                var e = world.CreateEntity();
                positions.Add(e, default);
                sprites.Add(e, new Sprite2D { Sprite = page == 0 ? unit : second, Scale = 1 });
            }
        }

        [Test]
        public void Upload_MultiplePages_IssuesOneSubMeshAndMaterialPerBatch()
        {
            var other = new Material(material);
            using var paged = new SpriteMeshRenderer(new[] { material, other });
            SpawnPages(0, 1, 1, 0);
            Prepare();
            paged.Upload(queue);

            Assert.AreEqual(3, paged.DrawCount);
            var mesh = paged.MeshAt(0);
            Assert.AreEqual(3, mesh.subMeshCount);
            Assert.AreEqual(0, mesh.GetSubMesh(0).indexStart);
            Assert.AreEqual(6, mesh.GetSubMesh(1).indexStart);
            Assert.AreEqual(12, mesh.GetSubMesh(1).indexCount);
            Assert.AreEqual(4, mesh.GetSubMesh(1).firstVertex);
            Assert.AreEqual(18, mesh.GetSubMesh(2).indexStart);
            Assert.AreSame(material, paged.MaterialOf(0));
            Assert.AreSame(other, paged.MaterialOf(1));
            Assert.AreSame(material, paged.MaterialOf(2));
            paged.Submit();
            UnityEngine.Object.DestroyImmediate(other);
        }

        // Transparent geometry is sorted back to front, so each later draw must sit closer to the camera.
        [Test]
        public void Upload_LaterDraws_HaveCloserBounds()
        {
            using var paged = new SpriteMeshRenderer(new[] { material, material });
            SpawnPages(0, 1, 0, 1, 0);
            Prepare();
            paged.Upload(queue);
            for (var i = 1; i < paged.DrawCount; i++)
                Assert.Less(paged.BoundsOf(i).center.z, paged.BoundsOf(i - 1).center.z, $"draw {i}");
            Assert.AreEqual(paged.WorldBounds.center.x, paged.BoundsOf(4).center.x);
        }

        [Test]
        public void Upload_ShrinkingBatchCount_DropsOldSubMeshes()
        {
            using var paged = new SpriteMeshRenderer(new[] { material, material });
            SpawnPages(0, 1, 0, 1);
            Prepare();
            paged.Upload(queue);
            world.DestroyEntity(sprites.EntityAt(1));
            world.DestroyEntity(sprites.EntityAt(1));
            world.DestroyEntity(sprites.EntityAt(1));
            Prepare();
            paged.Upload(queue);
            Assert.AreEqual(1, paged.DrawCount);
            Assert.AreEqual(1, paged.MeshAt(0).subMeshCount);
        }

        // Changing the number of sub meshes must not damage the shared index pattern.
        [Test]
        public void Upload_ChangingBatchCounts_KeepsTheIndexPattern()
        {
            using var paged = new SpriteMeshRenderer(new[] { material, material });
            SpawnPages(0, 1, 0, 1, 0, 1);
            Prepare();
            paged.Upload(queue);
            var all = new Entity[6];
            for (var i = 0; i < 6; i++) all[i] = sprites.EntityAt(i);
            for (var i = 1; i < 6; i++) world.DestroyEntity(all[i]);
            Prepare();
            paged.Upload(queue);
            world.DestroyEntity(all[0]);
            SpawnPages(0, 0, 1, 1, 0);
            Prepare();
            paged.Upload(queue);

            var mesh = paged.MeshAt(0);
            Assert.AreEqual(3, mesh.subMeshCount);
            var indices = mesh.GetIndices(2);
            CollectionAssert.AreEqual(new[] { 16, 17, 18, 18, 19, 16 }, indices);
        }

        [Test]
        public void Upload_PageWithoutAMaterial_Throws()
        {
            SpawnPages(1);
            Prepare();
            var error = Assert.Throws<InvalidOperationException>(() => renderer.Upload(queue));
            StringAssert.Contains("page 1", error.Message);
        }

        [Test]
        public void Draw_MultiplePages_DoesNotAllocate()
        {
            using var paged = new SpriteMeshRenderer(new[] { material, material });
            SpawnPages(0, 1, 0, 1, 1, 0);
            Prepare();
            paged.Draw(queue);
            Action draw = () => paged.Draw(queue);
            AllocAssert.Zero(draw);
        }

        [Test]
        public void Constructor_RejectsBadPageLists()
        {
            Assert.Throws<ArgumentNullException>(() => new SpriteMeshRenderer((Material[])null));
            Assert.Throws<ArgumentException>(() => new SpriteMeshRenderer(new Material[0]));
            Assert.Throws<ArgumentNullException>(() => new SpriteMeshRenderer(new[] { material, null }));
        }

        [Test]
        public void Constructor_RejectsMissingMaterial()
        {
            Assert.Throws<ArgumentNullException>(() => new SpriteMeshRenderer((Material)null));
        }
    }
}
