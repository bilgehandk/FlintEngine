using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core3D.Tests
{
    // Mesh components become culled, sorted instance matrices and colours.
    public sealed class MeshRenderQueueTests
    {
        private World world;
        private MeshTable table;
        private MeshRenderQueue queue;
        private ComponentStore<Mesh3D> meshes;
        private ComponentStore<Position3D> positions;
        private ComponentStore<Rotation3D> rotations;
        private ComponentStore<Scale3D> scales;
        private ComponentStore<Previous3D> previous;
        private MeshId cube, rod;
        private static readonly Camera3D Camera = Camera3D.Perspective(new float3(0, 0, -10), quaternion.identity, math.PI / 2, 1, 100);

        [SetUp]
        public void SetUp()
        {
            world = new World(2100);
            meshes = world.Register<Mesh3D>(2100);
            positions = world.Register<Position3D>(2100);
            rotations = world.Register<Rotation3D>(2100);
            scales = world.Register<Scale3D>(2100);
            previous = world.Register<Previous3D>(2100);
            table = new MeshTable(4);
            cube = table.Add(new MeshBounds { Extents = 0.5f });
            rod = table.Add(new MeshBounds { Center = new float3(2, 0, 0), Extents = new float3(2, 0.1f, 0.1f) });
            queue = new MeshRenderQueue(2100);
        }

        [TearDown]
        public void TearDown()
        {
            queue.Dispose();
            table.Dispose();
            world.Dispose();
        }

        private Entity Add(float3 at, MeshId mesh, int material = 0, uint color = uint.MaxValue)
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position3D { Value = at });
            meshes.Add(e, new Mesh3D { Mesh = mesh, Material = new MaterialId(material), Color = color });
            return e;
        }

        private void Prepare(float alpha = 1) =>
            queue.Prepare(meshes, positions, rotations, scales, table, Camera, 1, previous, alpha);

        private static void Near(float3 expected, float3 actual) =>
            Assert.IsTrue(math.all(math.abs(expected - actual) < 1e-4f), $"expected {expected}, was {actual}");

        private float3 Placed(int instance, float3 local) => math.transform(queue.Matrices[instance], local);

        [Test]
        public void AnInstance_CarriesPositionRotationScaleAndColor()
        {
            var e = Add(new float3(1, 2, 3), cube, color: 0xFF0080FFu);
            rotations.Add(e, new Rotation3D { Value = quaternion.RotateZ(math.PI / 2) });
            scales.Add(e, new Scale3D { Value = new float3(2, 1, 1) });

            Prepare();

            Assert.AreEqual(1, queue.InstanceCount);
            Near(new float3(1, 4, 3), Placed(0, new float3(1, 0, 0)));
            var color = queue.Colors[0];
            Assert.IsTrue(math.all(math.abs(color - new float4(1, 128 / 255f, 0, 1)) < 1e-4f), color.ToString());
        }

        [Test]
        public void WithoutRotationAndScale_OrWithZeroedOnes_AnInstanceIsUpright()
        {
            var e = Add(1, cube);
            rotations.Add(e, default);
            Add(2, cube);

            queue.Prepare(meshes, positions, null, null, table, Camera, 1);
            Near(new float3(2, 1, 1), Placed(0, new float3(1, 0, 0)));
            Prepare();
            Near(new float3(2, 1, 1), Placed(0, new float3(1, 0, 0)));
            Assert.AreEqual(2, queue.InstanceCount);
        }

        [Test]
        public void WhatTheCameraDoesNotSee_IsLeftOut_ByItsTurnedBounds()
        {
            Add(new float3(0, 0, -20), cube);
            // The rod reaches from x = -14 to -10 and misses the view, which ends at x = -10.1 here; turned around it reaches in.
            var away = Add(new float3(-14.5f, 0, 0), rod);
            var turned = Add(new float3(12, 0, 0), rod);
            rotations.Add(turned, new Rotation3D { Value = quaternion.RotateZ(math.PI) });

            Prepare();

            Assert.AreEqual(1, queue.InstanceCount);
            Near(new float3(12, 0, 0), Placed(0, 0));
            Assert.AreEqual(2, queue.CulledCount);
            world.DestroyEntity(away);
        }

        [Test]
        public void EntitiesWithoutAPlaceOrAKnownMesh_AreSkipped()
        {
            var lost = world.CreateEntity();
            meshes.Add(lost, new Mesh3D { Mesh = cube });
            Add(0, default);
            using var other = new MeshTable(8);
            for (var i = 0; i < 5; i++) other.Add(default);
            Add(0, other.Add(default));

            Prepare();

            Assert.AreEqual(0, queue.InstanceCount);
            Assert.AreEqual(0, queue.BatchCount);
            Assert.AreEqual(0, queue.CulledCount, "skipped, not culled");
        }

        [Test]
        public void Instances_AreGroupedByMaterialThenMesh_KeepingTheirOrder()
        {
            Add(new float3(1, 0, 0), rod, 1);
            Add(new float3(2, 0, 0), cube, 1);
            Add(new float3(3, 0, 0), rod, 0);
            Add(new float3(4, 0, 0), cube, 1);

            Prepare();

            Assert.AreEqual(3, queue.BatchCount);
            var first = queue.Batch(0);
            Assert.AreEqual((0, rod.Value, 0, 1), (first.Material.Value, first.Mesh.Value, first.Start, first.Count));
            var second = queue.Batch(1);
            Assert.AreEqual((1, cube.Value, 1, 2), (second.Material.Value, second.Mesh.Value, second.Start, second.Count));
            Near(new float3(2, 0, 0), Placed(1, 0));
            Near(new float3(4, 0, 0), Placed(2, 0));
            Assert.AreEqual(rod.Value, queue.Batch(2).Mesh.Value);
            Assert.Throws<ArgumentOutOfRangeException>(() => queue.Batch(3));
        }

        [Test]
        public void ABatch_HoldsNoMoreThanOneDrawCallTakes()
        {
            for (var i = 0; i < 2050; i++) Add(0, cube);

            Prepare();

            Assert.AreEqual(3, queue.BatchCount);
            Assert.AreEqual(MeshRenderQueue.MaxPerBatch, queue.Batch(0).Count);
            Assert.AreEqual(2050 - 2 * MeshRenderQueue.MaxPerBatch, queue.Batch(2).Count);
        }

        [Test]
        public void BetweenSteps_TheTransformIsInterpolated()
        {
            var e = Add(new float3(4, 0, 0), cube);
            scales.Add(e, new Scale3D { Value = 3 });
            rotations.Add(e, new Rotation3D { Value = quaternion.identity });
            previous.Add(e, default);
            new SnapshotTransformsJob
            {
                Positions = positions.View(), Rotations = rotations.View(), Scales = scales.View(), Previous = previous.View(),
            }.Run();
            positions.Get(e).Value = new float3(6, 0, 0);
            scales.Get(e).Value = 5;
            rotations.Get(e).Value = quaternion.RotateZ(math.PI / 2);

            Prepare(0.5f);

            Near(new float3(5, 0, 0), Placed(0, 0));
            Near(new float3(5, 0, 0) + 4 * math.normalize(new float3(1, 1, 0)), Placed(0, new float3(1, 0, 0)));
            Prepare(float.NaN);
            Near(new float3(6, 0, 0), Placed(0, 0));
            Prepare(-1);
            Near(new float3(4, 0, 0), Placed(0, 0));
        }

        [Test]
        public void ASnapshot_WithoutRotationOrScale_IsUpright()
        {
            var e = Add(1, cube);
            previous.Add(e, default);
            var nowhere = world.CreateEntity();
            previous.Add(nowhere, new Previous3D { Scale = 7 });

            new SnapshotTransformsJob { Positions = positions.View(), Previous = previous.View() }.Run();

            Assert.AreEqual(quaternion.identity, previous.Get(e).Rotation);
            Assert.AreEqual(new float3(1), previous.Get(e).Scale);
            Assert.AreEqual(new float3(7), previous.Get(nowhere).Scale, "left alone without a position");
        }

        [Test]
        public void ASmallQueue_Grows_AndADisposedOneRefuses()
        {
            var small = new MeshRenderQueue(1);
            Add(0, cube);
            Add(1, cube);

            small.Prepare(meshes, positions, rotations, scales, table, Camera, 1);

            Assert.AreEqual(2, small.InstanceCount);
            Assert.AreEqual(1, small.GrowthCount);
            small.Dispose();
            small.Dispose();
            Assert.AreEqual(0, small.InstanceCount);
            Assert.Throws<ObjectDisposedException>(() => small.Prepare(meshes, positions, rotations, scales, table, Camera, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MeshRenderQueue(-1));
        }

        [Test]
        public void ABlobShadow_LiesOnTheGround_UnderItsEntity()
        {
            var shadows = world.Register<BlobShadow3D>(16);
            var floating = Add(new float3(2, 3, 1), cube);
            shadows.Add(floating, new BlobShadow3D { Radius = 1.5f, Strength = 0.5f, Ground = -1 });
            var meshless = world.CreateEntity();
            positions.Add(meshless, new Position3D { Value = new float3(-2, 0, 0) });
            shadows.Add(meshless, new BlobShadow3D { Radius = 1, Strength = 2, Ground = 0 });
            queue.Shadows = new BlobShadows { Store = shadows, Quad = rod, Material = new MaterialId(7) };

            Prepare();

            Assert.AreEqual(3, queue.InstanceCount);
            var batch = queue.Batch(1);
            Assert.AreEqual((7, rod.Value, 1, 2), (batch.Material.Value, batch.Mesh.Value, batch.Start, batch.Count));
            Near(new float3(2, -1, 1), Placed(1, 0));
            Near(new float3(3.5f, -1, 2.5f), Placed(1, new float3(0.5f, 0, 0.5f)) );
            Assert.AreEqual(128 / 255f, queue.Colors[1].w, 1e-4f);
            Assert.AreEqual(1, queue.Colors[2].w, "no more than opaque");
            Assert.AreEqual(float3.zero, queue.Colors[1].xyz);
        }

        [Test]
        public void BlobShadows_ThatCannotBeSeen_AreLeftOut_AndTheOthersFollowBetweenSteps()
        {
            var shadows = world.Register<BlobShadow3D>(16);
            Entity Shadow(float3 at, float radius, float strength)
            {
                var e = world.CreateEntity();
                positions.Add(e, new Position3D { Value = at });
                shadows.Add(e, new BlobShadow3D { Radius = radius, Strength = strength });
                return e;
            }

            Shadow(0, 0, 1);
            Shadow(0, 1, 0);
            Shadow(new float3(500, 0, 0), 1, 1);
            shadows.Add(world.CreateEntity(), new BlobShadow3D { Radius = 1, Strength = 1 });
            var moving = Shadow(new float3(4, 0, 0), 1, 1);
            previous.Add(moving, new Previous3D { Position = new float3(2, 0, 0), Rotation = quaternion.identity, Scale = 1 });
            queue.Shadows = new BlobShadows { Store = shadows, Quad = rod };

            Prepare(0.5f);

            Assert.AreEqual(1, queue.InstanceCount);
            Assert.AreEqual(1, queue.CulledCount);
            Near(new float3(3, 0, 0), Placed(0, 0));
        }

        [Test]
        public void TheQueue_GrowsForShadows_AndCanBeEmptied()
        {
            var shadows = world.Register<BlobShadow3D>(16);
            var e = Add(0, cube);
            shadows.Add(e, new BlobShadow3D { Radius = 1, Strength = 1 });
            using var small = new MeshRenderQueue(1) { Shadows = new BlobShadows { Store = shadows, Quad = cube } };

            small.Prepare(meshes, positions, rotations, scales, table, Camera, 1);

            Assert.AreEqual(2, small.InstanceCount);
            Assert.AreEqual(1, small.GrowthCount);
            small.Clear();
            Assert.AreEqual((0, 0, 0), (small.InstanceCount, small.BatchCount, small.CulledCount));
        }

        [Test]
        public void TheTable_HandsOutMeshes_UpToItsRoom()
        {
            Assert.AreEqual(2, table.Count);
            Assert.AreEqual(new float3(2, 0, 0), table.Bounds(rod).Center);
            table.Add(default);
            table.Add(default);
            Assert.Throws<InvalidOperationException>(() => table.Add(default));
            Assert.Throws<ArgumentOutOfRangeException>(() => table.Bounds(default));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MeshTable(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MaterialId(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MaterialId(65536));
        }

        [Test]
        public void PreparingFrames_DoesNotAllocate()
        {
            for (var i = 0; i < 200; i++)
            {
                var e = Add(new float3(i % 10, i / 20, 0), i % 2 == 0 ? cube : rod, i % 3);
                previous.Add(e, default);
            }

            Prepare(0.5f);
            Action frame = () => Prepare(0.5f);

            AllocAssert.Zero(frame);
            Assert.AreEqual(0, queue.GrowthCount);
        }
    }
}
