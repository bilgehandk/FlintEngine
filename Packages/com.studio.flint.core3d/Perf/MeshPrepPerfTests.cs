using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core3D.Perf
{
    public sealed class MeshPrepPerfTests
    {
        // 5,000 turning, interpolated mesh instances of eight meshes and two materials, all in view.
        [Test, Performance, Category("Performance")]
        public void Prepare_5kMeshes()
        {
            const int count = 5000;
            using var world = new World(count);
            var meshes = world.Register<Mesh3D>(count);
            var positions = world.Register<Position3D>(count);
            var rotations = world.Register<Rotation3D>(count);
            var scales = world.Register<Scale3D>(count);
            var previous = world.Register<Previous3D>(count);
            using var table = new MeshTable(8);
            var ids = new MeshId[8];
            for (var i = 0; i < ids.Length; i++) ids[i] = table.Add(new MeshBounds { Extents = 0.5f });
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                var at = new float3(i % 100 - 50, i / 100 - 25, 0);
                meshes.Add(e, new Mesh3D { Mesh = ids[i % 8], Material = new MaterialId(i % 2), Color = uint.MaxValue });
                positions.Add(e, new Position3D { Value = at });
                rotations.Add(e, new Rotation3D { Value = quaternion.RotateY(i * 0.01f) });
                scales.Add(e, new Scale3D { Value = 1 });
                previous.Add(e, new Previous3D { Position = at, Rotation = quaternion.identity, Scale = 1 });
            }

            using var queue = new MeshRenderQueue(count);
            var camera = Camera3D.Perspective(new float3(0, 0, -80), quaternion.identity, math.PI / 2, 1, 200);
            Action step = () => queue.Prepare(meshes, positions, rotations, scales, table, camera, 2, previous, 0.5f);

            PerfGate.Measure("mesh.prepare.5k", 2.0, step, samples: 100);
            Assert.AreEqual(count, queue.InstanceCount);
        }
    }
}
