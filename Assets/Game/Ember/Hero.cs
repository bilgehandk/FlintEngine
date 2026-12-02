using Flint.Core;
using Game.Arcade;
using Unity.Mathematics;

namespace Game.Ember
{
    // snippet:ember-behaviour-hero
    /// <summary>Walks with the keys or a dragged finger and dashes with the primary button or a tap.</summary>
    public sealed class Hero : FlintBehaviour
    {
        private float2 facing = new float2(1, 0);
        private float2 anchor;
        private bool steering;
        private float side = 1;

        private Referee Referee => Game<EmberGame>().Referee;

        protected override void Start() => PlayAnimation("hero");

        protected override void Update()
        {
            if (!Referee.Playing)
            {
                Velocity = 0;
                return;
            }

            var move = math.all(Input.Move == 0) ? Stick() : Input.Move;
            if (math.lengthsq(move) > 0) facing = math.normalize(move);
            if (move.x != 0) side = math.sign(move.x);

            if ((Input.GetGesture(GestureKind.Tap) || Input.GetButtonDown(InputButton.Primary)) && Referee.Rules.TryDash())
            {
                Set(Tween2D.Scale(1.4f, 1, ArcadeRules.DashSeconds, Ease.QuadOut));
                Burst("dash", Position);
            }

            Velocity = Referee.Rules.Dashing ? facing * 18 : move * 6;
            // Blinks while a hit still protects, and looks the way it last walked sideways.
            Sprite.Color = math.frac(Referee.Rules.Invulnerable * 5) > 0.5f ? 0x50FFFFFF : uint.MaxValue;
            Sprite.Scale.x = math.abs(Sprite.Scale.x) * side;
        }

        protected override void OnTriggerEnter2D(Entity other)
        {
            if (Scene.CompareTag(other, "coin")) Referee.Collect(other);
        }

        protected override void OnTriggerStay2D(Entity other)
        {
            if (Scene.CompareTag(other, "slime")) Referee.Hit(Position);
        }

        // A finger steers from where it went down, like a stick.
        private float2 Stick()
        {
            var finger = Input.viewportPosition * new float2(Scene.Aspect, 1);
            if (Input.GetButtonDown(InputButton.Pointer))
            {
                anchor = finger;
                steering = true;
            }

            steering &= Input.GetButton(InputButton.Pointer);
            var pull = finger - anchor;
            var length = math.length(pull);
            return steering && length > 0.02f ? pull / math.max(length, 0.08f) : 0;
        }
    }
    // endsnippet
}
