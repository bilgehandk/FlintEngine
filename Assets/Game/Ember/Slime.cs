using Flint.Core;
using Unity.Mathematics;

namespace Game.Ember
{
    // snippet:ember-behaviour-slime
    /// <summary>Roams in a straight line and bounces off the walls.</summary>
    public sealed class Slime : FlintBehaviour
    {
        /// <summary>World units per second the slime walks.</summary>
        public float2 Heading;

        protected override void Start() => PlayAnimation("slime");

        protected override void Update() => Velocity = Game<EmberGame>().Referee.Playing ? Heading : 0;

        protected override void OnWallHit(TileHits hits)
        {
            if ((hits & (TileHits.Left | TileHits.Right)) != 0) Heading.x = -Heading.x;
            if ((hits & (TileHits.Down | TileHits.Up)) != 0) Heading.y = -Heading.y;
        }
    }
    // endsnippet
}
