using Flint.Core;
using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;

namespace Game
{
    /// <summary>Moves everything that has a velocity and reflects it at the arena walls.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct BounceJob : IJob
    {
        /// <summary>The velocities, turned at the walls.</summary>
        public ComponentView<Velocity2D> Velocities;
        /// <summary>The positions, moved by the velocities.</summary>
        public ComponentView<Position2D> Positions;
        /// <summary>Half the size of the box the entities stay in.</summary>
        public float2 Limit;
        /// <summary>Seconds of this step.</summary>
        public float DeltaTime;

        /// <inheritdoc/>
        public void Execute()
        {
            for (var i = 0; i < Velocities.Count; i++)
            {
                var p = Positions.IndexOf(Velocities.Entities[i]);
                if (p < 0) continue;
                var velocity = Velocities.Data[i].Value;
                var position = Positions.Data[p].Value + velocity * DeltaTime;
                velocity = math.select(velocity, -math.abs(velocity), position > Limit);
                velocity = math.select(velocity, math.abs(velocity), position < -Limit);
                Positions.Data[p].Value = math.clamp(position, -Limit, Limit);
                Velocities.Data[i].Value = velocity;
            }
        }
    }
}
