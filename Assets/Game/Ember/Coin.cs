using Flint.Core;

namespace Game.Ember
{
    /// <summary>The coin only has to look alive; the hero collects it.</summary>
    public sealed class Coin : FlintBehaviour
    {
        protected override void Start()
        {
            PlayAnimation("coin");
            var pulse = Tween2D.Scale(1, 1.25f, 0.4f, Ease.SineInOut);
            pulse.Mode = TweenMode.PingPong;
            Set(pulse);
        }
    }
}
