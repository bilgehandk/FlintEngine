using System;
using Flint.Core;
using Unity.Mathematics;

namespace Game.Gems
{
    /// <summary>Roams and turns back at walls.</summary>
    [Serializable]
    public sealed class Bouncer : FlintBehaviour
    {
        /// <summary>World units per second it moves until a wall turns it.</summary>
        public float2 heading = new float2(2, 1.5f);

        protected override void Start() => Velocity = heading;

        protected override void OnWallHit(TileHits hits)
        {
            if ((hits & (TileHits.Left | TileHits.Right)) != 0) heading.x = -heading.x;
            if ((hits & (TileHits.Down | TileHits.Up)) != 0) heading.y = -heading.y;
            Velocity = heading;
        }
    }
}
