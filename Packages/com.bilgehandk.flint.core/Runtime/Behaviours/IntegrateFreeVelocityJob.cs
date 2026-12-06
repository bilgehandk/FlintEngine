using Unity.Burst;
using Unity.Jobs;
using Unity.Profiling;

namespace Flint.Core
{
    // Moves what has a velocity but no tile body; bodies are moved by MoveAndSlideJob.
    [BurstCompile(CompileSynchronously = true)]
    internal unsafe struct IntegrateFreeVelocityJob : IJob
    {
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.IntegrateFreeVelocity");

        public ComponentView<Velocity2D> Velocities;
        public ComponentView<Position2D> Positions;
        public ComponentView<TileBody2D> Bodies;
        public float DeltaTime;

        public void Execute()
        {
            Marker.Begin();
            for (var i = 0; i < Velocities.Count; i++)
            {
                var entity = Velocities.Entities[i];
                if (Bodies.IndexOf(entity) >= 0) continue;
                var target = Positions.IndexOf(entity);
                if (target >= 0) Positions.Data[target].Value += Velocities.Data[i].Value * DeltaTime;
            }

            Marker.End();
        }
    }
}
