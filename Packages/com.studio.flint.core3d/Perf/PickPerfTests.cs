using System;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core3D.Perf
{
    public sealed class PickPerfTests
    {
        // One tap against 5,000 turned and scaled meshes.
        [Test, Performance, Category("Performance")]
        public void Pick_Among5kMeshes()
        {
            const int count = 5000;
            using var world = new World(count);
            var meshes = world.Register<Mesh3D>(count);
            var positions = world.Register<Position3D>(count);
            var rotations = world.Register<Rotation3D>(count);
            var scales = world.Register<Scale3D>(count);
            using var table = new MeshTable(1);
            var cube = table.Add(new MeshBounds { Extents = 0.5f });
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                meshes.Add(e, new Mesh3D { Mesh = cube });
                positions.Add(e, new Position3D { Value = new float3(i % 100 - 50, i / 100 - 25, i % 7) });
                rotations.Add(e, new Rotation3D { Value = quaternion.RotateY(i * 0.01f) });
                scales.Add(e, new Scale3D { Value = 0.9f });
            }

            var ray = new Ray3D { Origin = new float3(0, 0, -80), Direction = new float3(0, 0, 1) };
            var hits = 0;
            Action pick = () => hits += MeshPicking.TryPick(world, table, ray, out _, out _) ? 1 : 0;

            PerfGate.Measure("mesh.pick.5k", 1.0, pick, samples: 100);
            Assert.Greater(hits, 0);
        }
    }
}
