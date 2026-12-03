using Flint.Core;

namespace Game.Dash
{
    /// <summary>Comes down the road and is gone below the screen.</summary>
    public class Faller : FlintBehaviour
    {
        private const float Gone = -14;

        protected override void Update()
        {
            Position.y -= Game<DashGame>().Director.RoadSpeed * Time.deltaTime;
            if (Position.y < Gone) Destroy(Entity);
        }
    }

    /// <summary>A coin: a faller that spins.</summary>
    public sealed class CoinFaller : Faller
    {
        protected override void Start() => PlayAnimation("dash-coin");
    }
}
