using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>A box that cannot move into solid tiles. Move it with <see cref="MoveAndSlideJob"/>.</summary>
    public struct TileBody2D
    {
        /// <summary>Half extents of the box, centered on the position.</summary>
        public float2 HalfSize;
        /// <summary>Sides that were blocked in the latest step.</summary>
        public TileHits Hits;
    }

    /// <summary>
    /// Moves every tile body by velocity times delta time, sliding along solid tiles. The velocity is not changed:
    /// the game decides what a hit means. Do not also run <see cref="IntegrateVelocityJob"/> over these entities, or
    /// they move twice and through walls.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct MoveAndSlideJob : IJob
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.MoveAndSlide");

        /// <summary>Bodies to move.</summary>
        public ComponentView<TileBody2D> Bodies;
        /// <summary>Positions to update.</summary>
        public ComponentView<Position2D> Positions;
        /// <summary>Velocities of the moving bodies.</summary>
        public ComponentView<Velocity2D> Velocities;
        /// <summary>The level.</summary>
        public TilemapView Map;
        /// <summary>Step length in seconds.</summary>
        public float DeltaTime;

        /// <inheritdoc />
        public void Execute()
        {
            Marker.Begin();
            for (var i = 0; i < Bodies.Count; i++)
            {
                ref var body = ref Bodies.Data[i];
                body.Hits = TileHits.None;
                var entity = Bodies.Entities[i];
                var position = Positions.IndexOf(entity);
                var velocity = Velocities.IndexOf(entity);
                if (position >= 0 && velocity >= 0)
                    body.Hits = Map.Move(ref Positions.Data[position].Value, body.HalfSize, Velocities.Data[velocity].Value * DeltaTime);
            }

            Marker.End();
        }
    }
}
