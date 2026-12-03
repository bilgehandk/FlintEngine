using Flint.Core;
using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;

namespace Game.Arcade
{
    /// <summary>Moves every body that has a velocity through the tile level; a tile in the way turns it round.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct RoamJob : IJob
    {
        /// <summary>The velocities, turned when a wall is hit.</summary>
        public ComponentView<Velocity2D> Velocities;
        /// <summary>Where the roamers are.</summary>
        public ComponentView<Position2D> Positions;
        /// <summary>The tile bodies that report wall hits.</summary>
        public ComponentView<TileBody2D> Bodies;
        /// <summary>The walls.</summary>
        public TilemapView Map;
        /// <summary>Seconds of this step.</summary>
        public float DeltaTime;

        /// <inheritdoc/>
        // snippet:ember-roam
        public void Execute()
        {
            for (var i = 0; i < Velocities.Count; i++)
            {
                var entity = Velocities.Entities[i];
                var p = Positions.IndexOf(entity);
                var b = Bodies.IndexOf(entity);
                if (p < 0 || b < 0) continue;
                var velocity = Velocities.Data[i].Value;
                var hits = Map.Move(ref Positions.Data[p].Value, Bodies.Data[b].HalfSize, velocity * DeltaTime);
                if ((hits & (TileHits.Left | TileHits.Right)) != 0) velocity.x = -velocity.x;
                if ((hits & (TileHits.Down | TileHits.Up)) != 0) velocity.y = -velocity.y;
                Velocities.Data[i].Value = velocity;
            }
        }
        // endsnippet
    }
}
