using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core3D.Tests
{
    // What a ray through the screen hits: planes, boxes and the meshes of a world.
    public sealed class PickingTests
    {
        private static Ray3D Ray(float3 from, float3 towards) => new Ray3D { Origin = from, Direction = math.normalize(towards) };

        [Test]
        public void APlane_IsHitInFront_NotBehind_NorAlongside()
        {
            var down = Ray(new float3(1, 5, 2), new float3(0, -1, 0));

            Assert.IsTrue(down.TryHitPlane(new float3(0, 1, 0), new float3(0, 1, 0), out var distance));
            Assert.AreEqual(4, distance, 1e-5f);
            Assert.AreEqual(new float3(1, 1, 2), down.At(distance));
            Assert.IsTrue(down.TryHitPlane(new float3(0, 1, 0), new float3(0, -1, 0), out _), "from either side");
            Assert.IsFalse(down.TryHitPlane(new float3(0, 9, 0), new float3(0, 1, 0), out _), "behind the start");
            Assert.IsFalse(down.TryHitPlane(0, new float3(1, 0, 0), out _), "alongside");
        }

        [Test]
        public void ABox_IsHitWhereTheRayEntersIt()
        {
            var ahead = Ray(new float3(0, 0, -10), new float3(0, 0, 1));

            Assert.IsTrue(ahead.TryHitBox(0, new float3(1, 1, 2), out var distance));
            Assert.AreEqual(8, distance, 1e-5f);
            Assert.IsTrue(ahead.TryHitBox(new float3(1, 0, 0), 1, out _), "along a face");
            Assert.IsFalse(ahead.TryHitBox(new float3(3, 0, 0), 1, out _), "beside it");
            Assert.IsFalse(ahead.TryHitBox(new float3(0, 0, -20), 1, out _), "behind");
            Assert.IsTrue(ahead.TryHitBox(new float3(0, 0, -10), 1, out distance));
            Assert.AreEqual(0, distance, "from inside");
            Assert.IsFalse(Ray(0, new float3(1, 1, 0)).TryHitBox(new float3(5, 1, 0), 1, out _), "passing by a corner");
            Assert.IsTrue(Ray(0, new float3(1, 1, 0)).TryHitBox(new float3(5, 5, 0), 1, out _));
        }

        private World world;
        private MeshTable table;
        private MeshId cube;
        private ComponentStore<Mesh3D> meshes;
        private ComponentStore<Position3D> positions;
        private ComponentStore<Rotation3D> rotations;
        private ComponentStore<Scale3D> scales;

        [SetUp]
        public void SetUp()
        {
            world = new World(16);
            meshes = world.Register<Mesh3D>(16);
            positions = world.Register<Position3D>(16);
            rotations = world.Register<Rotation3D>(16);
            scales = world.Register<Scale3D>(16);
            table = new MeshTable(2);
            cube = table.Add(new MeshBounds { Extents = 0.5f });
        }

        [TearDown]
        public void TearDown()
        {
            table.Dispose();
            world.Dispose();
        }

        private Entity Cube(float3 at, MeshId mesh = default, bool drawn = true)
        {
            var e = world.CreateEntity();
            positions.Add(e, new Position3D { Value = at });
            meshes.Add(e, new Mesh3D { Mesh = drawn && mesh.Value == 0 ? cube : mesh, Color = uint.MaxValue });
            return e;
        }

        private bool Pick(float3 from, float3 towards, out Entity entity, out float distance) =>
            MeshPicking.TryPick(world, table, Ray(from, towards), out entity, out distance);

        [Test]
        public void TheNearestMeshOnTheRay_IsPicked()
        {
            Cube(new float3(0, 0, 5));
            var near = Cube(new float3(0, 0, 2));
            Cube(new float3(3, 0, 0));
            Cube(0, default, drawn: false);

            Assert.IsTrue(Pick(new float3(0, 0, -5), new float3(0, 0, 1), out var hit, out var distance));

            Assert.AreEqual(near, hit);
            Assert.AreEqual(6.5f, distance, 1e-5f);
            Assert.IsFalse(Pick(new float3(0, 9, -5), new float3(0, 0, 1), out hit, out _));
            Assert.AreEqual(Entity.Null, hit);
        }

        [Test]
        public void TurnAndSize_AreTakenIntoAccount()
        {
            var long_ = Cube(0);
            scales.Add(long_, new Scale3D { Value = new float3(4, 1, 1) });
            var from = new float3(1.5f, 0, -5);
            var ahead = new float3(0, 0, 1);
            Assert.IsTrue(Pick(from, ahead, out _, out var distance));
            Assert.AreEqual(4.5f, distance, 1e-5f);

            // Turned a quarter about y, the long side lies along the ray.
            rotations.Add(long_, new Rotation3D { Value = quaternion.RotateY(math.PI / 2) });
            Assert.IsFalse(Pick(from, ahead, out _, out _));
            Assert.IsTrue(Pick(new float3(0, 0, -5), ahead, out _, out distance));
            Assert.AreEqual(3, distance, 1e-4f);

            scales.Get(long_).Value = new float3(4, 0, 1);
            Assert.IsFalse(Pick(new float3(0, 0, -5), ahead, out _, out _), "a flattened mesh has nothing to hit");
        }

        [Test]
        public void AWorldWithout3D_HasNothingToPick_AndUnknownMeshesAreSkipped()
        {
            using var flat = new World(2);
            Assert.IsFalse(MeshPicking.TryPick(flat, table, Ray(0, 1), out _, out _));
            using var other = new MeshTable(2);
            Cube(0);
            Assert.IsFalse(MeshPicking.TryPick(world, other, Ray(new float3(0, 0, -5), new float3(0, 0, 1)), out _, out _));
            Assert.Throws<ArgumentNullException>(() => MeshPicking.TryPick(null, table, Ray(0, 1), out _, out _));
            Assert.Throws<ArgumentNullException>(() => MeshPicking.TryPick(world, null, Ray(0, 1), out _, out _));
        }

        [Test]
        public void Picking_DoesNotAllocate()
        {
            for (var i = 0; i < 8; i++) Cube(new float3(i, 0, 0));
            var ray = Ray(new float3(3, 0, -5), new float3(0, 0, 1));
            MeshPicking.TryPick(world, table, ray, out _, out _);
            Action pick = () => MeshPicking.TryPick(world, table, ray, out _, out _);

            AllocAssert.Zero(pick);
        }
    }
}
