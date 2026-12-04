using Flint.Core;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core3D.Tests
{
    // The example of the 3D documentation page.
    public sealed class DocsExample3DTests
    {
        [Test]
        public void ATiltedCard_BecomesOneInstance()
        {
            // snippet:mesh-queue
            using var world = new World(64);
            var meshes = world.Register<Mesh3D>(64);
            var positions = world.Register<Position3D>(64);
            var rotations = world.Register<Rotation3D>(64);
            var scales = world.Register<Scale3D>(64);

            using var table = new MeshTable(8);
            var card = table.Add(new MeshBounds { Extents = new float3(0.7f, 1, 0.02f) });

            var entity = world.CreateEntity();
            positions.Add(entity, new Position3D { Value = new float3(0, 0, 0) });
            rotations.Add(entity, new Rotation3D { Value = quaternion.RotateY(math.radians(25)) });
            meshes.Add(entity, new Mesh3D { Mesh = card, Material = new MaterialId(0), Color = uint.MaxValue });

            using var queue = new MeshRenderQueue(64);
            var from = new float3(0, 6, -8);
            var camera = Camera3D.Perspective(from, Camera3D.LookAt(from, 0), math.radians(45), 0.3f, 100);
            queue.Prepare(meshes, positions, rotations, scales, table, camera, aspect: 16f / 9);

            // One batch per mesh and material; the host draws each with one instanced call.
            var batch = queue.Batch(0);
            var matrices = queue.Matrices.GetSubArray(batch.Start, batch.Count);

            var ray = camera.ScreenRay(new float2(0.5f, 0.5f), 16f / 9);   // what was tapped
            // endsnippet

            Assert.AreEqual(1, matrices.Length);
            Assert.IsTrue(math.all(math.abs(math.cross(ray.Direction, math.normalize(-from))) < 1e-4f));
        }
    }
}
