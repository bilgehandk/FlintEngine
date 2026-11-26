using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// Position at the start of the latest fixed step, used to draw between two steps.
    /// When teleporting an entity, set both this and <see cref="Position2D"/>.
    /// </summary>
    public struct PreviousPosition2D
    {
        /// <summary>Position in world units.</summary>
        public float2 Value;
    }

    /// <summary>Copies the position of every interpolated entity. Run it first in each fixed step.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct SnapshotPositionsJob : IJob
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.SnapshotPositions");

        /// <summary>Current positions.</summary>
        public ComponentView<Position2D> Positions;
        /// <summary>Snapshots to update.</summary>
        public ComponentView<PreviousPosition2D> Previous;

        /// <inheritdoc />
        public void Execute()
        {
            Marker.Begin();
            for (var i = 0; i < Previous.Count; i++)
            {
                var source = Positions.IndexOf(Previous.Entities[i]);
                if (source >= 0) Previous.Data[i].Value = Positions.Data[source].Value;
            }

            Marker.End();
        }
    }
}
