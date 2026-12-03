using Flint.Core;
using Unity.Mathematics;

namespace Game.Dash
{
    /// <summary>The player: one lane to the left or right for a tap on that half of the screen, or a key.</summary>
    public sealed class Runner : FlintBehaviour
    {
        /// <summary>How far down the road the runner runs.</summary>
        public const float Line = -6.8f;
        private const float SideSpeed = 22;

        /// <summary>The lane the runner is in or moving to.</summary>
        public int Lane { get; private set; }

        private Director Director => Game<DashGame>().Director;

        protected override void Awake() => Lane = DashRules.Lanes / 2;

        protected override void Start() => PlayAnimation("dash-hero");

        // snippet:dash-runner
        protected override void Update()
        {
            if (Director.Phase != DashPhase.Playing) return;
            var tap = Input.GetButtonDown(InputButton.Pointer);
            var left = Input.GetButtonDown(InputButton.Left) || tap && Input.viewportPosition.x < 0.5f;
            var right = Input.GetButtonDown(InputButton.Right) || tap && Input.viewportPosition.x >= 0.5f;
            Lane = math.clamp(Lane + (right ? 1 : 0) - (left ? 1 : 0), 0, DashRules.Lanes - 1);
            var target = DashRules.LaneX(Lane);
            var step = SideSpeed * Time.deltaTime;
            Position.x += math.clamp(target - Position.x, -step, step);
        }

        protected override void OnTriggerEnter2D(Entity other)
        {
            if (Scene.CompareTag(other, "coin")) Director.Collect(other);
            else if (Scene.CompareTag(other, "wall")) Director.Crash(Position);
        }
        // endsnippet
    }
}
