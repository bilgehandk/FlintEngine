using System;
using Flint.Core;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core3D
{
    /// <summary>Which mesh of a world is under a ray, such as the one through a tapped screen point.</summary>
    public static unsafe class MeshPicking
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Pick3D");

        /// <summary>
        /// The nearest entity whose <see cref="Mesh3D"/> the ray hits, tested against the box around the mesh, turned and
        /// scaled with the entity. The transforms are those of now, without interpolation. Allocates nothing.
        /// </summary>
        public static bool TryPick(World world, MeshTable table, in Ray3D ray, out Entity entity, out float distance)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (table == null) throw new ArgumentNullException(nameof(table));
            entity = Entity.Null;
            distance = 0;
            if (!world.TryStore<Mesh3D>(out var meshes) || !world.TryStore<Position3D>(out var positions)) return false;
            world.TryStore<Rotation3D>(out var rotations);
            world.TryStore<Scale3D>(out var scales);
            using (Marker.Auto())
            {
                var found = new Hit { Index = -1, Distance = float.MaxValue };
                var view = meshes.View();
                new PickMeshesJob
                {
                    Meshes = view,
                    Positions = positions.View(),
                    Rotations = rotations == null ? default : rotations.View(),
                    Scales = scales == null ? default : scales.View(),
                    Table = table.Pointer,
                    TableCount = table.Count,
                    Ray = ray,
                    Found = &found,
                }.Run();
                if (found.Index < 0) return false;
                entity = view.Entities[found.Index];
                distance = found.Distance;
                return true;
            }
        }

        private struct Hit
        {
            public int Index;
            public float Distance;
        }

        [BurstCompile]
        private struct PickMeshesJob : IJob
        {
            public ComponentView<Mesh3D> Meshes;
            public ComponentView<Position3D> Positions;
            public ComponentView<Rotation3D> Rotations;
            public ComponentView<Scale3D> Scales;
            [NativeDisableUnsafePtrRestriction] public MeshBounds* Table;
            public int TableCount;
            public Ray3D Ray;
            [NativeDisableUnsafePtrRestriction] public Hit* Found;

            public void Execute()
            {
                for (var i = 0; i < Meshes.Count; i++)
                {
                    var mesh = Meshes.Data[i].Mesh.Value - 1;
                    if ((uint)mesh >= (uint)TableCount) continue;
                    var entity = Meshes.Entities[i];
                    var at = Positions.IndexOf(entity);
                    if (at < 0) continue;
                    Transforms.Read(entity, Rotations, Scales, out var rotation, out var scale);
                    if (math.any(scale == 0)) continue;
                    // The ray in the mesh's own space. Its direction is not made one unit long, so distances stay the world's.
                    var back = math.conjugate(rotation);
                    var local = new Ray3D
                    {
                        Origin = math.mul(back, Ray.Origin - Positions.Data[at].Value) / scale,
                        Direction = math.mul(back, Ray.Direction) / scale,
                    };
                    if (!local.TryHitBox(Table[mesh].Center, Table[mesh].Extents, out var distance) || distance >= Found->Distance) continue;
                    Found->Index = i;
                    Found->Distance = distance;
                }
            }
        }
    }
}
