using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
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
            Move(Velocities, Positions, DeltaTime, 0, Velocities.Count);
            Marker.End();
        }

        // Handing out jobs costs more than moving fewer than this many.
        internal const int Spreads = 16384;
        private const int BlockSize = 8192;

        /// <summary>
        /// Runs the job and waits for it, spread over the job threads when enough entities move to pay for that. The
        /// positions are those of <c>Run</c>, to the bit. Call it from the main thread.
        /// </summary>
        public void RunOnAllCores() => RunOnAllCores(Spreads);

        internal void RunOnAllCores(int threshold)
        {
            if (Velocities.Count < threshold || JobsUtility.JobWorkerCount == 0)
            {
                this.Run();
                return;
            }

            new Blocks { Whole = this }.Schedule((Velocities.Count + BlockSize - 1) / BlockSize, 1).Complete();
        }

        // Each moving entity has its own position, so no two blocks write the same one.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Move(ComponentView<Velocity2D> velocities, ComponentView<Position2D> positions, float deltaTime, int from, int to)
        {
            for (var i = from; i < to; i++)
            {
                var target = positions.IndexOf(velocities.Entities[i]);
                if (target >= 0) positions.Data[target].Value += velocities.Data[i].Value * deltaTime;
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct Blocks : IJobParallelFor
        {
            public IntegrateVelocityJob Whole;

            public void Execute(int block)
            {
                Marker.Begin();
                Move(Whole.Velocities, Whole.Positions, Whole.DeltaTime, block * BlockSize, math.min((block + 1) * BlockSize, Whole.Velocities.Count));
                Marker.End();
            }
        }
    }
}
