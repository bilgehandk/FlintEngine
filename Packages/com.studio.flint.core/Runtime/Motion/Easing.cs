using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>How a tween speeds up and slows down.</summary>
    public enum Ease
    {
        /// <summary>Constant speed.</summary>
        Linear,
        /// <summary>Starts slowly.</summary>
        QuadIn,
        /// <summary>Ends slowly.</summary>
        QuadOut,
        /// <summary>Slow at both ends.</summary>
        QuadInOut,
        /// <summary>Ends very softly.</summary>
        CubicOut,
        /// <summary>A wave from one end to the other.</summary>
        SineInOut,
        /// <summary>Overshoots a little and comes back.</summary>
        BackOut,
        /// <summary>Holds the start until the very end, then jumps.</summary>
        Step,
    }

    /// <summary>The easing curves. Usable from Burst jobs.</summary>
    public static class Easing
    {
        private const float Overshoot = 1.70158f;

        /// <summary>The curve at <paramref name="t"/>, clamped to [0, 1]; not a number counts as 0.</summary>
        public static float Apply(Ease ease, float t)
        {
            t = t > 0 ? math.min(t, 1) : 0;
            var back = t - 1;
            switch (ease)
            {
                case Ease.QuadIn: return t * t;
                case Ease.QuadOut: return t * (2 - t);
                case Ease.QuadInOut: return t < 0.5f ? 2 * t * t : 1 - 2 * back * back;
                case Ease.CubicOut: return 1 + back * back * back;
                case Ease.SineInOut: return 0.5f - 0.5f * math.cos(math.PI * t);
                case Ease.BackOut: return 1 + (Overshoot + 1) * back * back * back + Overshoot * back * back;
                case Ease.Step: return t < 1 ? 0 : 1;
                default: return t;
            }
        }
    }
}
