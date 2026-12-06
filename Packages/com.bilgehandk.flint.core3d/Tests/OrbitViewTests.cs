using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core3D.Tests
{
    // The camera that circles a point, as an editor turns it and as a scene without a camera is shown.
    public sealed class OrbitViewTests
    {
        private static void Near(float3 expected, float3 actual, float within = 1e-4f) =>
            Assert.Less(math.distance(expected, actual), within, $"expected {expected}, was {actual}");

        [Test]
        public void TheCamera_StandsAtItsDistance_AndLooksAtTheTarget()
        {
            var view = new OrbitView { Target = new float3(1, 2, 3), Distance = 10 };

            Near(new float3(1, 2, -7), view.Camera.Position);
            Near(new float3(0.5f, 0.5f, 10), view.Camera.WorldToScreen(view.Target, 2));
            view.Pitch = math.radians(90 - 60);
            Near(new float3(1, 2 + 5, 3 - 10 * math.cos(math.radians(30))), view.Camera.Position);
            Near(new float3(0.5f, 0.5f, 10), view.Camera.WorldToScreen(view.Target, 2));
        }

        [Test]
        public void Orbiting_TurnsAboutTheTarget_AndStopsShortOfThePoles()
        {
            var view = new OrbitView { Distance = 4 };

            view.Orbit(new float2(math.PI / 2, 0));
            Near(new float3(-4, 0, 0), view.Camera.Position);
            view.Orbit(new float2(0, 10));
            Assert.AreEqual(OrbitView.MaxPitch, view.Pitch);
            Near(new float3(0.5f, 0.5f, 4), view.Camera.WorldToScreen(0, 1), 1e-3f);
            view.Orbit(new float2(0, -20));
            Assert.AreEqual(-OrbitView.MaxPitch, view.Pitch);
        }

        [Test]
        public void Dollying_KeepsTheDistanceWithinItsLimits()
        {
            var view = new OrbitView { Distance = 4 };

            view.Dolly(0.5f);
            Assert.AreEqual(2, view.Distance);
            view.Dolly(0);
            view.Dolly(float.NaN);
            Assert.AreEqual(2, view.Distance);
            view.Dolly(1e-9f);
            Assert.AreEqual(OrbitView.MinDistance, view.Distance);
            view.Dolly(1e12f);
            Assert.AreEqual(OrbitView.MaxDistance, view.Distance);
        }

        [Test]
        public void Panning_LetsTheWorldFollowThePointer()
        {
            var view = new OrbitView { Distance = 10, Yaw = 0.7f, Pitch = 0.5f };
            var point = view.Target;

            // Pixels run to the right and down, over a view 600 pixels high.
            view.Pan(new float2(60, 30), 600);

            var seen = view.Camera.WorldToScreen(point, 1.5f);
            Near(new float3(0.5f + 60f / 900, 0.5f - 30f / 600, 10), seen, 1e-3f);
        }

        [Test]
        public void Framing_ShowsTheWholeBox_OnWideAndTallScreens()
        {
            foreach (var aspect in new[] { 0.4f, 1f, 2.5f })
            {
                var view = new OrbitView { Yaw = 0.4f, Pitch = 0.8f, Distance = 1 };
                var min = new float3(2, 0, -1);
                var max = new float3(8, 1, 5);

                view.Frame(min, max, aspect);

                Near(new float3(5, 0.5f, 2), view.Target);
                var reach = 0f;
                for (var corner = 0; corner < 8; corner++)
                {
                    var at = new float3((corner & 1) == 0 ? min.x : max.x, (corner & 2) == 0 ? min.y : max.y, (corner & 4) == 0 ? min.z : max.z);
                    var screen = view.Camera.WorldToScreen(at, aspect).xy;
                    Assert.IsTrue(math.all(screen > 0 & screen < 1), $"corner {corner} at {screen}, aspect {aspect}");
                    reach = math.max(reach, math.cmax(math.abs(screen - 0.5f)));
                }

                Assert.Greater(reach, 0.25f, "and not lost in the distance");
            }

            var point = new OrbitView { Distance = 100 };
            point.Frame(1, 1, 1);
            Assert.Less(point.Distance, 10, "a single point shows its surroundings");
        }

        [Test]
        public void TheExtentOfAWorld_HoldsItsTurnedAndScaledMeshes()
        {
            using var table = new MeshTable(4);
            var cube = table.Add(new MeshBounds { Center = new float3(0, 1, 0), Extents = 1 });
            using var world = new World(8);
            var meshes = world.Register<Mesh3D>(8);
            var positions = world.Register<Position3D>(8);
            Assert.IsFalse(MeshExtent.TryOf(world, table, out _, out _), "nothing to show");
            var plain = world.CreateEntity();
            positions.Add(plain, new Position3D { Value = new float3(5, 0, 0) });
            meshes.Add(plain, new Mesh3D { Mesh = cube });
            meshes.Add(world.CreateEntity(), new Mesh3D { Mesh = cube }); // nowhere
            Assert.IsTrue(MeshExtent.TryOf(world, table, out var min, out var max), "without turning and scaling");
            Near(new float3(4, 0, -1), min);
            Near(new float3(6, 2, 1), max);

            var rotations = world.Register<Rotation3D>(8);
            var scales = world.Register<Scale3D>(8);
            var turned = world.CreateEntity();
            positions.Add(turned, new Position3D { Value = new float3(-5, 0, 0) });
            meshes.Add(turned, new Mesh3D { Mesh = cube });
            rotations.Add(turned, new Rotation3D { Value = quaternion.RotateZ(math.PI / 2) });
            scales.Add(turned, new Scale3D { Value = new float3(2, 1, 3) });

            Assert.IsTrue(MeshExtent.TryOf(world, table, out min, out max));

            // Scaled to 4 wide and 2 high above its origin, then laid on its side towards -x.
            Near(new float3(-7, -2, -3), min);
            Near(new float3(6, 2, 3), max);
        }

        [Test]
        public void TheExtent_NeedsAWorldAndATable()
        {
            using var table = new MeshTable(1);
            using var world = new World(1);

            Assert.Throws<System.ArgumentNullException>(() => MeshExtent.TryOf(null, table, out _, out _));
            Assert.Throws<System.ArgumentNullException>(() => MeshExtent.TryOf(world, null, out _, out _));
        }
    }
}
