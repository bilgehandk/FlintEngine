using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>World position.</summary>
    public struct Position2D
    {
        /// <summary>Position in world units.</summary>
        public float2 Value;
    }

    /// <summary>Linear velocity.</summary>
    public struct Velocity2D
    {
        /// <summary>World units per second.</summary>
        public float2 Value;
    }

    /// <summary>Adds velocity times delta time to the position of every entity that has both.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct IntegrateVelocityJob : IJob
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.IntegrateVelocity");

        /// <summary>Entities that move.</summary>
        public ComponentView<Velocity2D> Velocities;
        /// <summary>Positions to update.</summary>
        public ComponentView<Position2D> Positions;
        /// <summary>Step length in seconds.</summary>
        public float DeltaTime;

        /// <inheritdoc />
        public void Execute()
        {
            Marker.Begin();
            for (var i = 0; i < Velocities.Count; i++)
            {
                var target = Positions.IndexOf(Velocities.Entities[i]);
                if (target >= 0) Positions.Data[target].Value += Velocities.Data[i].Value * DeltaTime;
            }

            Marker.End();
        }
    }
}
