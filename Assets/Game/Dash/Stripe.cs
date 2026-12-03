using Flint.Core;
using Unity.Mathematics;

namespace Game.Dash
{
    /// <summary>A dash of the lane markings; below the screen it returns to the top.</summary>
    public sealed class Stripe : FlintBehaviour
    {
        private const float Length = 24;

        protected override void Update()
        {
            var y = Position.y - Game<DashGame>().Director.RoadSpeed * Time.deltaTime;
            // Teleported, so that nothing is drawn on the way back up.
            if (y < -Length * 0.5f) Scene.Teleport(Entity, new float2(Position.x, y + Length));
            else Position.y = y;
        }
    }
}
